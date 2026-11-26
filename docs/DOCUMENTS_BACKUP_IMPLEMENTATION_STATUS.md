# Documents et sauvegardes — état d'implémentation

## État réel

Cette étape n'est pas terminée. Aucun écran documentaire, import, stockage documentaire,
aperçu, sauvegarde applicative ou restauration n'est activé. Ne pas utiliser la classe
`EncryptedBackupEnvelope` comme un système de sauvegarde complet. Le paquet Windows conservé
est celui de l'étape précédente ; il ne contient pas ces fonctionnalités. La sauvegarde source
ZIP du développeur n'est pas une sauvegarde applicative chiffrée et ne doit contenir aucune
information réelle sensible.

## Élément implémenté

L'enveloppe interne traite un tableau d'octets en mémoire, limité à 128 MiB. AES-256-GCM
fournit confidentialité et authentification ; PBKDF2-HMAC-SHA-256 (600 000 itérations) dérive
une clé depuis une phrase secrète de 12 à 1024 caractères. Sel aléatoire 128 bits, nonce
aléatoire 96 bits, tag 128 bits. Les paramètres et la longueur du contenu sont authentifiés ;
les paramètres d'entrée et les longueurs sont bornés. Les octets de clé temporaires et le
résultat d'un déchiffrement échoué sont effacés. Les tableaux en mémoire, la phrase secrète
.NET et les copies éventuelles restent soumis au cycle de vie mémoire et au système d'exploitation.
Cette primitive ne crée aucun fichier et ne contrôle pas les autorisations : ces responsabilités
incombent au futur workflow. Une phrase secrète perdue rend la sauvegarde correspondante
irrécupérable. Une phrase longue et imprévisible reste nécessaire contre les attaques hors ligne.
Ce format expérimental n'est pas une norme d'archive interopérable ni un format stabilisé.

## Travaux bloquants avant activation

- Concevoir et tester le cycle de vie atomique des documents et de leurs références, y compris
  annulation d'import et reprise après arrêt ; appliquer et vérifier la protection des données
  sur Windows et les autorisations des deux rôles. Définir limites et validation par analyseurs
  PDF et images maintenus, ainsi qu'un aperçu isolé sans contenu actif ni exécution externe.
- Constituer un instantané SQLite cohérent et inclure les documents, sans copie en clair dans
  des emplacements temporaires non protégés ; garantir l'absence d'archives non chiffrées.
- Authentifier et valider intégralement une archive avant toute modification ; vérifier la base,
  les associations et tous les documents ; protéger contre les tailles et chemins malveillants.
- Produire et vérifier une copie de sécurité chiffrée avant remplacement ; gérer l'arrêt brutal,
  les fichiers SQLite annexes, la concurrence, le redémarrage, la reprise et les échecs à chaque
  étape sans perdre le dernier état cohérent. Journaliser sauvegarde et restauration et empêcher
  les sessions antérieures de conserver des droits après restauration.
- Ajouter les interfaces intégrées, l'historique, le contrôle administrateur et les tests
  d'intégration, de corruption, d'interruption et de rollback ; valider visuellement sous Windows.

## Avancement expérimental — instantané SQLite uniquement

`DatabaseSnapshotPrototype` utilise l'API de sauvegarde SQLite vers une base en mémoire,
contrôle l'intégrité et les clés étrangères, sérialise et chiffre avec l'enveloppe existante,
puis authentifie et relit le résultat. Il refuse explicitement les bases contenant des lignes
`documents` : cela empêche de considérer un instantané incomplet comme une sauvegarde avec
pièces jointes. Les tests incluent le mode WAL, une clé étrangère cassée, un contenu chiffré
altéré, un mauvais mot de passe et une image de base endommagée. L'étape n'écrit pas de fichier
clair et n'est pas appelée par le bureau ; la mémoire du processus et la pagination éventuelle
de l'OS ne sont pas des zones de stockage chiffrées garanties. L'image SQLite et son contenu
sont chargés en mémoire ; la limite de l'enveloppe est 128 MiB et la copie mémoire initiale
peut consommer davantage avant le contrôle. Ce prototype n'a pas fait l'objet d'un audit de
sécurité, d'un test sur Windows ou d'une qualification en situation de panne.

Il ne s'agit **ni d'une sauvegarde applicative complète ni d'une restauration**. Il ne gère ni
autorisation ni audit ni fichier de destination ni interface, ni documents. Aucun changement de
schéma ou de logique métier n'a été effectué. La restauration reste désactivée : notamment,
remplacer une ancienne base supprimerait l'historique d'audit plus récent, et le remplacement
coordonné de la base et des pièces, la copie de sécurité chiffrée, la reprise après interruption,
l'exclusion des opérations et la révocation des sessions n'ont pas été démontrés. Les permissions
réelles des fichiers privés sous Windows et l'aperçu sécurisé des PDF et images restent également
à implémenter et à tester. Le paquet Windows antérieur, validé manuellement par l'utilisateur,
est conservé sans modification ; aucun nouveau paquet ne satisfait encore les critères de livraison.

## Candidat Documents ultérieur

Du code documentaire a depuis été raccordé au projet de bureau ; l'état et ses limites
figurent dans `DOCUMENTS_IMPLEMENTATION_REVIEW.md`. Le candidat n'a pas été exécuté sur
Windows et le paquet utilisateur précédemment validé reste intact. Le prototype de copie
SQLite et toute sauvegarde/restauration applicative restent déconnectés.

## Sauvegarde backend ultérieure

Un composant expérimental de création et vérification de sauvegardes base + documents a été
ajouté et testé sous Linux, mais n'est relié ni à une interface ni à une restauration. Voir
`BACKUP_MILESTONE_STATUS.md` pour les limites bloquantes et les détails d'audit. Le paquet
Windows validé par l'utilisateur reste inchangé.
