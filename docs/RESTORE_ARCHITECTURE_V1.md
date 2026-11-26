# AllianceCapital V1 — architecture de restauration et de reprise

**Statut : conception, 9 novembre 2026. Aucun remplacement ni écran de restauration n'est
implémenté ou activé.** La politique approuvée est de conserver les événements postérieurs à
la sauvegarde dans un journal de récupération distinct ; ils ne sont pas fusionnés dans
`audit_events` de la base restaurée. Voir [modèle de journal](RECOVERY_AUDIT_JOURNAL.md),
[matrice de pannes](RESTORE_FAILURE_MATRIX.md) et [qualification](RESTORE_QUALIFICATION_PLAN.md).

## 1. Constat précis dans le code

- `Program` ouvre directement `%LOCALAPPDATA%/AllianceCapital[/...]/alliancecapital.db`,
  initialise SQLite avant l'authentification et construit les dépôts avec un chemin fixe.
  En démonstration seulement, un mutex `Local` protège une session et `--reset-demo` peut
  remplacer la base avant son ouverture. Ce chemin de reset devra lui aussi passer par le
  coordinateur, ou être désactivé pour les données migrées. Le paquet accepté ne change pas.
- `Database` ouvre en `ReadWriteCreate`, pool par défaut ; les migrations 1–3 créent comptes,
  métier et `audit_events`. Ses deux triggers interdisent UPDATE et DELETE des événements,
  mais ne constituent pas une signature contre une personne qui modifie le fichier ou le
  schéma. Une ouverture qui crée une base absente est interdite en phase de récupération.
- `SqliteDocumentRepository` lie une pièce à exactement un client, une moto ou un contrat,
  stocke nom GUID `.dat`, taille et SHA-256 et utilise `documents/.lock` pour l'import et
  sa récupération, pas pour toutes les écritures métier. `RecoverLocked` supprime les fichiers
  qu'il juge orphelins : ne jamais le lancer sur une génération gelée ou avant la décision de
  reprise. WAL/SHM/journal SQLite font partie de l'état courant tant qu'il n'est pas figé.
- Les sessions en mémoire contiennent une identité de compte locale à la base, expirent et
  peuvent être déconnectées individuellement ; il n'existe pas encore de révocation globale.
  L'ID d'un compte de l'ancienne base n'identifie pas nécessairement un compte de la cible.
- `BackupService` applique le contrôle Administrateur. `RestorePreflightService` vérifie puis
  crée une copie sans verrou global ; ses résultats périmables ne sont jamais une preuve ou
  autorisation pour une future bascule. L'enveloppe `ACBKUP01` existante chiffre jusqu'à
  128 MiB en mémoire par AES-256-GCM / PBKDF2-HMAC-SHA-256 à 600 000 tours. Les archives
  actuelles n'ont ni ID de génération, ni date de capture certifiée, ni borne d'audit liée.
  Le dépôt vérifie schéma exact V3, intégrité, clés étrangères et documents référencés ; il ne
  vérifie pas encore tous les invariants métier ni un journal externe.
- La création de sauvegarde actuelle publie le fichier puis écrit `BackupCreated` dans SQLite :
  une coupure entre les deux peut laisser une archive sans événement. Aucune architecture ne
  peut reconstruire rétrospectivement un événement qui n'a pas été enregistré. De même, seules
  les informations effectivement présentes dans `audit_events` sont préservables en tant
  qu'événements : par exemple `ClientUpdated` contient `{}` et la création automatique de
  rappels n'est pas auditée comme opération explicite. Ne pas promettre les détails absents.

## 2. Invariants impératifs

I1. Un seul processus de l'application possède le bail exclusif du profil de données ; tous
les chemins de lecture ET d'écriture passent par le sélecteur vérifié. L'ancien exécutable
ou un autre logiciel SQLite ne respecte pas ce protocole : il doit être arrêté et son accès
au profil retiré au déploiement ; une détection applicative ne prouve pas son absence.

I2. Le sélecteur unique est une ligne transactionnelle du **catalogue de contrôle** SQLite,
indépendant des bases métier, située avec le journal externe. Il référence ensemble un ID de
génération scellée et l'unique espace de travail de cette génération, jamais deux pointeurs
indépendants. Aucune ouverture métier avant contrôle et reprise sous verrou. Ni la dernière
modification de fichier ni l'ordre alphabétique ne décident du choix.

I3. Une **génération scellée** est une base SQLite figée, ses seules pièces référencées et un
manifeste à empreintes, en lecture seule par protocole. Les activités normales ont besoin
d'écrire : elles utilisent donc une **copie de travail privée** portant le même ID et dérivée
de cette génération, pas la base scellée. La copie active est mutable ; prétendre qu'elle est
immuable serait faux. Les générations précédentes et candidates scellées ne sont jamais
modifiées. La copie de travail précédente est gelée sous verrou jusqu'à décision ; elle n'est
pas effacée à la bascule. Les empreintes du manifeste scellé ne servent pas à prétendre que la
copie active, qui évolue, est toujours identique à sa base initiale.

I4. Avant toute publication de cible, archivage chiffré et relu de l'état courant complet,
préservation du journal externe et export vérifié de **tous** les événements de l'état courant.
Toute comparaison avec la source sert seulement à annoter la provenance, jamais à écarter des
événements en cas de doute. Les données métier récentes restent dans la copie de sécurité et
l'ancienne génération : les préserver dans l'audit ne les réintroduit pas dans la base cible.

I5. Opération, étapes et événements journalisés avec identifiants stables ; aucune suppression
ou écrasement de la source, de l'état précédent, de la cible ou de la copie de sécurité lors
d'une reprise ambiguë. Toute intégrité, clé, verrou, journal ou référence douteuse => maintenance.

I6. Toute bascule invalide les sessions et les objets de dépôt ; nouveau processus ou nouvelle
composition complète, puis authentification par les comptes **de la génération sélectionnée**.
Un ID de compte est toujours accompagné de son ID de génération d'origine ; aucune fusion.

## 3. Stockage et verrouillage proposés

Sous le profil privé, local **NTFS uniquement pour la première livraison de la restauration** :

```text
control/control.db                # sélecteur + transaction + journal de récupération logique
control/key.dpapi                 # clé protégée pour ce profil Windows (et enveloppes de secours)
locks/profile.lock                # fichier créé de manière contrôlée ; handle gardé ouvert
sealed/<generation-id>/           # base figée, documents, manifeste (jamais ouvert en écriture)
work/<generation-id>/             # base mutable + documents, correspondant à un seul scellé
staging/<operation-id>/           # préparation privée ; non sélectionnable
safety/<operation-id>.acbackup    # copie chiffrée, immuable, avec journal et enveloppe de clé
```

`profile.lock` est ouvert par handle exclusif sans partage, conservé pendant **toute la vie de
chaque instance**, y compris démarrage, UI, maintenance et fermeture des connexions. Le nom
est lié au profil réel, pas à la session `Local`. Vérifier la sécurité de l'annuaire et
l'identité volume/fichier du handle ; si le fichier ou un ancêtre est un réparseur, si l'identité
change ou si le verrou est inaccessible : refuser. Un mutex global supplémentaire ne remplace
pas ce verrou. Tous les accès via l'application doivent passer par le même coordinateur ; les
processus tiers privilégiés ou même utilisateur malveillant restent hors de la garantie.
Aucun changement de génération avec des connexions ouvertes : bloquer nouvelles opérations,
terminer transactions en cours, fermer écrans et connexions, purger les pools SQLite et vérifier
les handles/locks. Si une connexion ne se ferme pas, abandonner avant bascule ; ne jamais effacer
les sidecars pour forcer le passage. Désactiver les versions anciennes pointant vers l'ancien
emplacement et avertir que leur exécution peut contourner le protocole.

Le catalogue de contrôle utilise SQLite local en `journal_mode=WAL`, `synchronous=FULL` sur
chaque connexion, `foreign_keys=ON`, contrôle d'intégrité, version de schéma connue et
transactions strictes. Il contient le sélecteur et le journal de récupération **logiquement
séparé** ; il n'est jamais remplacé par une base de l'archive choisie. Conserver aussi les
sidecars nécessaires ; ne pas copier `control.db` à chaud comme simple fichier. La bascule
est UNE transaction du catalogue qui compare l'ancien sélecteur, enregistre la décision et
l'événement puis change la paire scellé/travail. Aucun changement n'est fait dans l'historique
métier restauré. SQLite fournit une atomicité conditionnelle à ses hypothèses VFS/matériel,
non une preuve de persistance physique universelle. Une réussite de commit ne suffit pas à
valider les fichiers externes ou leur nommage.

## 4. Format et validation de la cible

Sous verrou, lire une seule copie des octets chiffrés source, taille bornée, et conserver une
copie non écrasable ; SHA-256 du **chiffrement exact**, vérification AEAD avant décompression.
Une archive historique V1 est éligible uniquement si toutes les validations actuelles et les
contrôles métier nouveaux réussissent ; elle reçoit un nouvel ID de génération **local**, pas
une prétendue identité originale. Version inconnue, règle métier non démontrable ou limite
128 MiB dépassée => refus, sans bascule. Les futurs formats devront lier cryptographiquement
manifeste, instantané, ID origine et borne d'audit ; ne pas réinterpréter une archive V1.

Avant la moindre modification des données actives ou du sélecteur : intégrité SQLite et FK,
schéma exact de version supportée y compris triggers/index, deux comptes valides et rôles,
contraintes métier de paiements/solde/stock/contrats/approbations, nombres et bornes contrôlés,
chaque association documentaire exactement une cible existante, taille et SHA-256 de chaque
fichier et ensemble exact des entrées. Toute erreur est un refus. Les changements propres au
catalogue de contrôle, la création de la copie de sécurité et des espaces isolés ne modifient
pas l'état métier actif.

Ne jamais utiliser `ExtractToDirectory` sur des noms non fiables. Énumérer, refuser doublons
binaires et ambiguïtés Windows (casse, séparateurs, Unicode, espaces/points finaux, ADS `:`,
chemins absolus, `..`, noms réservés, liens/réparseurs et entrées non régulières). Autoriser
strictement `database.sqlite` et `documents/<32 hex minuscules>.dat`, déduits des métadonnées
validées. Écrire via handles sous racine privée contrôlée, pas de suivis de réparseurs, comparer
identités de fichiers/volumes et éviter les hardlinks/alias ; exiger créations exclusives et
refuser toute situation non prouvable sûre. Comptabiliser longueurs non compressées et réellement
lues, nombre d'entrées et limite mémoire ; refuser tout excès et erreurs d'entier.

Le staging déchiffré et les générations scellées exigent ACL explicites pour le SID Windows du
profil et SYSTEM, sans héritage non maîtrisé ; inspecter aussi les ancêtres et réparseurs à
chaque ouverture par handle. Un compte Windows local privilégié ou du code exécuté dans le
même compte peut contourner l'ACL : ne pas le qualifier d'adversaire exclu par cryptographie.
La copie active actuelle est déjà en clair ; staging et checkpoints le sont aussi. Exiger un
volume chiffré par une protection système appropriée lorsque la confidentialité physique est
requise ; suppression sécurisée des SSD, fichiers d'échange et dumps non garantie.

Avant préparation, calculer par volume l'espace pour archive chiffrée de sécurité, source
immuable, génération scellée + copie de travail complète, ancienne génération conservée,
export de tous les événements, catalogue/WAL, métadonnées et marge (au minimum le plus grand
des deux : 10 % du besoin calculé ou 256 MiB). Vérifier libre effectif et quota, puis vérifier
chaque écriture : prévision et réservation ne garantissent pas l'absence de disque plein ou
concurrence. Pas d'écrasement ni nettoyage automatique des seules copies ; si insuffisant,
refuser avant bascule. Évaluer séparément destination externe de sauvegarde.

## 5. États et décision de reprise

La transaction possède un UUID créé avant travail, la génération précédente P et cible T,
empreintes source et sécurité, étapes monotones et événements idempotents. La transition du
sélecteur est le **seul point de décision logique**, atomique avec `SwitchCommitted` dans le
catalogue. Les étapes précédentes ne rendent jamais T visible. Le diagramme complet :

```text
RUN(P) --verrou + auth--> PREPARE(op,P)
  --> SOURCE_VALIDATED --> SAFETY_VERIFIED --> AUDIT_CAPTURED
  --> TARGET_SEALED --> WORK_VERIFIED --> READY_TO_SWITCH
  --> [transaction unique: select=(T,workT) + SwitchCommitted] --> SWITCHED
  --> STARTUP_VERIFY_T --> OPTIONAL_WITNESS_CHECK --> COMPLETED --> LOGIN(T) --> RUN(T)
            | avant transaction: annuler ou reprendre sous verrou => RUN(P)
            | après transaction: valider T ; si doute => MAINTENANCE, préserver P et T
            +--> échec / journal ambigu / preuve manquante => MAINTENANCE
MAINTENANCE --preuves suffisantes + action idempotente--> reprise ou retour P journalisé
MAINTENANCE --preuve insuffisante--> intervention administrateur, aucune ouverture métier
```

Transitions et barrières : `PREPARE` consigne tentative et identité avant l'action ;
`SOURCE_VALIDATED` n'est admis qu'après validation de la copie source ; `SAFETY_VERIFIED`
après création, flush, réouverture et contrôle intégral de la copie courante et son empreinte ;
`AUDIT_CAPTURED` après export complet de l'audit courant et contrôle ligne/empreinte/comptage,
plus enregistrement de la tête du journal antérieure ; `TARGET_SEALED` après manifeste et
vérification de T ; `WORK_VERIFIED` après copie indépendante de T, toutes pièces, ACL et
identités vérifiées ; `READY_TO_SWITCH` uniquement si toutes preuves concordent et verrou tenu.
Chaque étape et chaque résultat sont validés transactionnellement avant d'avancer. Les fichiers
externes n'étant pas dans cette transaction, au redémarrage ils sont **toujours revérifiés**.

Au démarrage, avant `Database.Initialize` ou tout reset, acquérir le verrou puis ouvrir le
catalogue sans création implicite, vérifier intégrité/chaîne/clefs/version et inspecter
sélecteur, étape et preuves. Si sélecteur P, que P et sécurité sont valides, reprise ou abandon
idempotent de la préparation est permis ; si sélecteur T + `SwitchCommitted`, vérifier T et sa
copie de travail, terminer seulement si toutes preuves concordent. Avant exposition, comparer la
copie au manifeste de T ; après exposition, elle a légitimement changé et doit être contrôlée
par intégrité SQLite, associations, empreintes des documents référencés et les reçus courants,
sans prétendre qu'elle est encore identique au scellé initial. Un statut/selector
contradictoire, une tête de journal douteuse, un fichier absent, ou une identité de volume
inattendue => maintenance. Une fois le travail T exposé aux utilisateurs, un retour automatique
à P perdrait leurs opérations : interdit ; une nouvelle restauration explicite et une nouvelle
copie de sécurité seraient nécessaires. Avant exposition, un retour à P peut être décidé par
transaction de contrôle avec entrée `RollbackCommitted`, si P et ses preuves sont vérifiés.
La reprise elle-même suit les mêmes règles et peut être interrompue n'importe où.

Le témoin externe authentifié est **facultatif** pour la restauration et le fonctionnement
normal, conformément à la décision de l'utilisateur. S'il est utilisé, il est conservé sur un
support distinct et comparé sans servir de second sélecteur. En cas de contradiction vérifiée,
rester en maintenance et préserver les preuves. Le composant expérimental actuel ne représente
que la tête du journal, pas la sélection de génération ; il n'est pas intégré au démarrage. Sans
témoin plus récent, une copie ancienne mais cohérente de tout le journal peut être indétectable ;
une borne ne couvre pas les événements suivants. Une perte ou manipulation simultanée des deux
supports ne peut pas être exclue localement. Ces limites doivent être signalées explicitement.

L'heure murale n'est pas un ordre fiable. Utiliser séquence locale transactionnelle et UUID ;
les timestamps UTC avec offset et origine sont des éléments descriptifs, pas des preuves
cryptographiques de temps. En cas d'interruption avant l'écriture d'une tentative (échec de
verrou, panne disque, processus tué), elle peut être impossible à enregistrer : afficher la
limite, ne pas inventer un résultat. Une tentative reconnue durablement mais sans résultat est
présentée comme **issue inconnue/interrompue**.

## 6. Migration depuis chemins fixes

Étape réservée à une future version, sous le même verrou. Avant toute modification, refuser si
un autre processus tient des handles ; ouvrir l'ancien profil existant sans `ReadWriteCreate`,
contrôler réparseurs et ACL, geler les écritures et utiliser le backup SQLite en ligne plutôt
que copier une base WAL seule. Capturer documents sous leur verrou ; valider et créer une
sauvegarde chiffrée vérifiée plus un jeu scellé initial et une copie de travail. Importer
l'audit complet dans le journal externe comme provenance initiale, sans l'effacer de la base.
Créer contrôle/sélecteur et preuves, puis transaction d'activation. L'ancien emplacement reste
intact et isolé ; jamais suppression automatique. Si contrôle manquant mais ancien profil existe,
le démarrage ordinaire n'initialise pas une base vide : maintenance ou migration guidée.
Bootstrap interrompu : distinguer explicitement profil neuf, migration non engagée et catalogue
endommagé ; ne jamais choisir une génération par heuristique. Interdire ancien programme/reset
sur le même dossier avant la mise en production ; ce point nécessite procédure de déploiement.

## 7. Identité, consultation et limites Windows

L'acteur de tentative est l'identité authentifiée avant bascule, copiée avec son ID de génération,
nom et rôle observés, pas une FK vers les comptes de T. En cas de reprise automatique, acteur
`system-recovery`, sans attribuer à un humain. Pour intervention en maintenance, authentifier
contre la copie vérifiée de P en lecture seule, ou utiliser une procédure d'urgence distincte
nécessitant l'enveloppe de clé et une authentification administrateur fiable ; si impossible,
préserver les données et rester bloqué. La possession d'une phrase de sauvegarde seule ne
prouve pas l'identité d'un administrateur. Après succès, tous les tokens sont révoqués avant
réouverture ; un administrateur doit connaître les identifiants restaurés, sinon récupération
administrative hors application, sans réinitialisation silencieuse.

Les futurs écrans sont strictement Administrateur au niveau UI **et** service, avec deux vues
clairement séparées : historique de la base sélectionnée et journal de récupération externe ;
chaque ligne indique génération/provenance et état de vérification, aucun tableau fusionné
prétendant à une chronologie unique. Ne pas modifier le dashboard accepté.

Les tests Windows peuvent démontrer le comportement sur configurations documentées, pas sur
tous contrôleurs, filtres et caches. Flush/rename/commit ne prouvent pas à eux seuls la
persistance des répertoires après coupure ; détection et maintenance sont obligatoires quand
les preuves ne concordent. Si le disque ment sur les flushs ou si toutes les copies sont perdues,
aucune garantie locale n'est possible : copie chiffrée vérifiée hors machine et onduleur sont
des précautions opérationnelles, pas une synchronisation. Voir la matrice.

## Références techniques

- SQLite, atomicité et hypothèses de stockage : https://sqlite.org/atomiccommit.html
- SQLite, `synchronous`/WAL : https://www.sqlite.org/pragma.html#pragma_synchronous
- Windows, cache et write-through : https://learn.microsoft.com/en-us/windows/win32/fileio/file-caching
- Windows, DPAPI et limites de portée : https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata
