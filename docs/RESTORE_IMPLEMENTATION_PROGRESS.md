# Sauvegarde et restauration V1 — état d'implémentation partiel

## Non livré

La restauration n'est **pas implémentée ni activée**. Ne pas utiliser les nouveaux composants
avec des données réelles. Aucun écran administrateur n'a été ajouté ; le tableau de bord et le
module Documents acceptés n'ont pas été modifiés. L'architecture complète, les critères de
sûreté et la matrice restent applicables sous réserve de la décision utilisateur : le témoin
externe est **facultatif**, pas une condition du fonctionnement normal ou de la restauration.

## Travail ajouté dans cette phase

- `RecoveryJournalService` et contrat typé, avec contrôle Administrateur au niveau du service
  de lecture. Il n'est pas branché à la navigation ; le dépôt infrastructure n'est pas lui-même
  une frontière de sécurité de rôle.
- `EncryptedRecoveryJournal`, prototype isolé SQLite WAL / synchronous FULL : événement chiffré
  AES-256-GCM, chaîne HMAC-SHA-256, clé racine de 256 bits fournie par l'appelant, dérivation
  HMAC par domaine, relecture de tous les événements et comparaison du schéma, en-tête et chaîne.
  Les identifiants, les séquences, nonces et tailles d'événements restent visibles ; les détails
  typés sont chiffrés. Identifiant d'événement identique et contenu identique : sans doublon ;
  réutilisation différente : refus. Aucun champ de mot de passe/phrase/clé n'est prévu, mais
  l'appelant doit éviter d'introduire des secrets dans le nom d'administrateur.
- Témoin facultatif d'une **tête du journal**, HMAC symétrique, vérifiable contre toute chaîne
  qui la contient ; ce n'est ni une signature publique ni un témoin de sélection de génération.
  Sans témoin externe plus récent, remplacer l'ensemble du journal par une copie plus ancienne
  cohérente peut être indétectable. Le témoin ne protège pas les événements ultérieurs, ni contre
  la compromission de la clé ou le retour coordonné de toutes les copies.
- Tests unitaires, et `tests/journal_process_test.py` avec un exécutable de test sur données
  fictives : arrêt forcé **après commit** et ajouts simultanés depuis deux processus Linux.
  Ils ne simulent pas une coupure électrique ou un arrêt à chaque étape de restauration.

## Blocages de sécurité précis

1. La clé du prototype reste fournie en mémoire : des primitives DPAPI CurrentUser et une
   enveloppe portable protégée par phrase secrète ont été ajoutées, mais aucun stockage durable
   avec ACL, branchement au journal, export de secours ni procédure de récupération complète
   n'existe. La primitive DPAPI n'a pas été exécutée sur Windows. Un journal réel serait
   irrécupérable si sa clé et son enveloppe de secours étaient perdues. Ne pas le connecter
   à des données réelles.
2. Il n'y a ni catalogue de contrôle et sélecteur autoritaire, ni journal transactionnel de
   restauration, ni verrou global de maintenance, ni migration de l'organisation actuelle, ni
   validation de générations, ni moteur de reprise/rollback. Les applications existantes ouvrent
   toujours les chemins actuels et l'ancien binaire ne respecte pas un futur verrou.
3. Le prototype ne capture pas l'audit métier existant ni les opérations de sauvegarde ; il ne
   réalise pas l'enregistrement automatiquement, ni la conservation du journal dans les
   sauvegardes. Il ne peut donc pas encore préserver les événements récents promis.
4. L'interface Administrateur de consultation et de restauration, le contrôle du cycle complet
   d'autorisation et la révocation des sessions après bascule ne sont pas intégrés.
5. Le témoin ne lie pas un sélecteur. La chaîne locale détecte les modifications et suppressions
   qui ne s'accompagnent pas d'un retour cohérent de l'ensemble des données ; sans témoin plus
   récent elle ne peut pas prouver l'absence de ce retour. Les secrets et le même compte Windows
   doivent être protégés au niveau OS ; aucune revue indépendante n'a eu lieu.
6. La vérification relit le journal entier en mémoire à chaque ajout ; aucune rotation ni
   pagination sécurisée n'est prévue. La limite d'un million d'entrées n'est pas une garantie
   acceptable de consommation mémoire. Les paramètres cryptographiques et le format ne sont
   pas encore alignés avec le modèle cible documenté (HKDF et sérialisation canonique) et ne
   constituent pas un format public final.
7. Aucun test complet de terminaison forcée à chaque étape, de WAL/SHM de restauration,
   d'espace insuffisant, d'ACL/NTFS et de récupération au démarrage sur Windows 11 n'a été fait.
   Réussir la compilation croisée et les tests Linux ne démontre pas une protection contre les
   pertes d'alimentation et ne constitue pas une validation Windows.

Ces éléments sont des raisons de conserver la restauration désactivée, et non des restrictions
à contourner. Le témoin externe reste facultatif ; la mise en maintenance reste obligatoire si
un état disponible ou une preuve vérifiée est incohérent.

## Phase de finalisation — travail partiel sur les clés

`RecoveryKeyProtection` fournit la génération aléatoire d'une clé de 256 bits, des primitives
DPAPI liées à l'utilisateur Windows et une enveloppe de secours portable avec la primitive
AES-GCM/PBKDF2 existante. Les enveloppes lient la clé à l'identifiant de profil ; une mauvaise
phrase, une altération ou un profil différent est rejeté. Ces fonctions ne stockent rien sur
disque, ne modifient pas les archives et ne sont pas intégrées à l'application. La perte de la
phrase de secours et de la clé DPAPI empêche la récupération ; aucune promesse contraire.
Le test Windows DPAPI est explicitement ignoré lors de l'exécution Linux.

Dernière compilation sous Linux en ciblage Windows : 0 avertissement, 0 erreur. Tests :
10 domaine + 111 infrastructure réussis, 0 échec et 1 test Windows ignoré. Ces résultats
ne valident ni le système de restauration absent, ni DPAPI sur Windows. Une preuve Windows 11
et les essais de reprise réellement interrompue restent bloquants. Aucun nouveau paquet.
