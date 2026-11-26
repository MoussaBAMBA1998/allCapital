# Sauvegarde et restauration — état partiel

**Non prêt pour exploitation. Aucun écran ni flux de restauration n'est connecté.** Le
paquet Windows testé précédemment ne contient pas ce travail. `BackupService` et
`SqliteBackupRepository` sont des composants backend seulement ; ne pas les présenter comme
un système de sauvegarde/restauration complet et ne pas y confier de données réelles.

## Composants ajoutés

- `BackupService` contrôle une session administrateur pour la création et la vérification.
- Le dépôt prend le même verrou que les imports documentaires, utilise l'API de sauvegarde
  SQLite vers une base en mémoire et capture les fichiers documentaires référencés pendant le
  verrouillage. Chaque taille et SHA-256 est vérifié. Les documents manquants, modifiés, avec
  métadonnées invalides ou clés étrangères cassées font échouer l'opération.
- Une archive ZIP est construite en mémoire, chiffrée à l'aide de l'enveloppe AES-256-GCM
  existante et du PBKDF2-HMAC-SHA-256 à 600 000 itérations, sel et nonce aléatoires. La
  vérification authentifie l'enveloppe puis contrôle la structure, les limites, les tables,
  l'intégrité SQLite, les clés étrangères et la correspondance de toutes les pièces. Aucun
  fichier temporaire non chiffré n'est intentionnellement créé. Les données en mémoire peuvent
  cependant être copiées par le runtime ou paginées par le système d'exploitation.
- Le fichier temporaire de destination contient déjà les octets chiffrés ; il est relu et
  vérifié avant renommage sans écrasement. Une création est inscrite dans l'audit après
  publication ; un échec de l'audit entraîne une tentative de suppression du résultat.
  Une coupure entre publication et audit, ou une suppression impossible, peut laisser un
  fichier chiffré sans événement d'audit : ce cas n'est pas encore résolu.
- La limite actuelle est de 128 MiB pour l'enveloppe, avec une réserve pour la structure ZIP.
  Plusieurs copies en mémoire peuvent être nécessaires ; les grosses bases peuvent échouer ou
  consommer beaucoup de mémoire. La phrase secrète n'est pas enregistrée par ces composants ;
  si elle est perdue, l'archive est irrécupérable.

## Limites empêchant la livraison

- La restauration n'existe pas : pas de copie de sécurité préalable, remplacement coordonné
  des documents et de la base, journal de reprise après interruption, annulation/reprise,
  gestion de concurrence globale ou révocation des sessions. Une restauration naïve d'une
  ancienne base supprimerait les événements d'audit plus récents de la base active. La politique
  approuvée les conserve dans un journal de récupération séparé consultable par l'Administrateur,
  sans fusion artificielle dans l'audit historique restauré. Cette architecture est conçue mais
  n'est ni implémentée ni testée. Ne pas activer la restauration avant démonstration des garanties.
- Il n'y a ni interface, ni contrôle visuel, ni avertissement de perte de phrase secrète pour
  l'utilisateur final. Les tests contrôlent l'autorisation dans le service, pas une interface.
- Les tests backend ne simulent pas une panne électrique, une interruption à chaque étape,
  ou un environnement NTFS avec fichiers verrouillés. Les ACL Windows, le fonctionnement
  réel sur clé USB et l'interface future n'ont pas été validés.
- Le schéma est comparé aux objets construits à partir des migrations V1 à V3, notamment les
  déclencheurs et index ; tout objet supplémentaire ou définition différente est rejeté. Cette
  comparaison stricte peut également refuser une base équivalente issue d'une future migration.
  Elle ne constitue pas une validation complète des invariants métier ni une preuve de sûreté
  face à une base SQLite hostile.
- Le verrou documentaire protège les imports qui utilisent le dépôt actuel, pas un processus
  externe ayant accès au même profil Windows. Aucun test de sécurité indépendant n'a eu lieu.
- Les fichiers temporaires chiffrés laissés par un arrêt brutal ne sont pas encore nettoyés
  automatiquement. L'état de sécurité et les délais de conservation des supports sont à gérer
  dans le futur flux final.

## Tests exécutés

Vérification de création incluant un document, archive chiffrée, audit, comptes et rôles,
phrase incorrecte, falsification, pièce manquante/modifiée, clé étrangère invalide, version
incompatible, fichier préexistant, rejet de déclencheur supplémentaire, entrée documentaire manquante dans une
archive authentifiée et capture de transactions WAL. Ces tests ne prouvent pas une restauration.

## Préparation expérimentale de restauration

`RestorePreflightService` vérifie d'abord le candidat sous contrôle administrateur, puis crée
et revérifie une copie de sécurité chiffrée à un chemin distinct non écrasable. Il ne restaure
rien, ne met pas l'application en maintenance et son résultat ne peut pas être réutilisé comme
autorisation de restauration : l'état courant et le fichier candidat peuvent ensuite changer.
Les tests couvrent l'échec de la copie, une répétition sur le même nom et le refus Standard.
Consulter `RESTORE_RECOVERY_DESIGN.md` pour les étapes restantes et le plan de qualification.
Aucun test de terminaison forcée ou de panne d'alimentation n'a encore été effectué.

## Phase d'architecture du journal séparé — 9 novembre 2026

La politique de conservation séparée des événements récents est approuvée. Les documents
`RESTORE_ARCHITECTURE_V1.md`, `RECOVERY_AUDIT_JOURNAL.md`, `RESTORE_FAILURE_MATRIX.md` et
`RESTORE_QUALIFICATION_PLAN.md` définissent l'architecture cible et ses limites. Ils ne créent
aucun journal, sélecteur, migration ou moteur de restauration, et aucune interface n'est activée.
Les archives actuelles n'ont pas de borne d'audit fiable ; le design exige d'exporter tout l'audit
courant au lieu de deviner un delta. Une copie de sécurité conserve également l'état métier récent.
Le dernier résultat de tests disponible reste 106 réussis sous Linux ; aucun test n'a été relancé
pendant cette phase documentaire. Les risques matériels et de retour arrière non détecté sans
ancrage externe restent explicitement bloquants pour toute affirmation de garantie absolue.

## Phase d'implémentation suivante — progrès partiel

Un prototype isolé de journal chiffré et un contrôle de lecture Administrateur ont été ajoutés,
sans intégration à l'application ou à l'audit métier. Le témoin externe est désormais facultatif
selon la décision utilisateur ; l'absence de témoin récent limite la détection d'un retour
cohérent en arrière. La restauration, le catalogue, les protections de clé et les interfaces
restent non implémentés. Voir `RESTORE_IMPLEMENTATION_PROGRESS.md`.

## Finalisation — primitives de clé non intégrées

Primitives de protection DPAPI utilisateur courant et enveloppe de secours portable ajoutées,
sans stockage ni connexion au journal ou aux données réelles. La branche Windows n'a pas été
exécutée ici. Le moteur de restauration, la reprise et l'interface restent désactivés ; détails
et limites dans `RESTORE_IMPLEMENTATION_PROGRESS.md`.
