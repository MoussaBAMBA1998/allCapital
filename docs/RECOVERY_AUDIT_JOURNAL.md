# Journal de récupération séparé — contrat de données et sécurité

**Un prototype isolé existe, mais aucun journal de récupération n'est connecté à l'application.** Politique décidée :
les événements enregistrés après la sauvegarde sélectionnée restent consultables dans ce journal
séparé ; ils ne sont jamais insérés artificiellement dans l'audit historique de la base restaurée.
Le journal est indépendant de l'archive métier choisie, mais partage le catalogue de contrôle
local avec le sélecteur pour permettre une transaction de bascule atomique.

## 1. Périmètre et capture sans perte silencieuse

À la mise en maintenance, geler l'état P et produire un snapshot SQLite cohérent. Exporter
**toutes les lignes** `audit_events` de P, avec leur ID, acteur, date, action, entité et
`details` exacts, types et null conservés, et les identités de comptes observées dans P. Le
contenu original de `details` n'est pas réécrit. Tout est conservé, pas seulement un delta
estimé ; les événements sauvegarde/restauration déjà présents sont inclus. Les enregistrements
recopiés sont étiquetés « copie de l'audit de P », pas nouveaux actes métier.

Pour annoter « commun avec la sauvegarde » : comparer par ID ET tous les champs typés exacts
l'intégralité des lignes de l'audit candidat avec P, en ordre ID croissant ; ce n'est un préfixe
que si toutes les lignes du candidat correspondent exactement aux premières lignes de P.
Si tel est le cas, annoter les lignes restantes comme « supplémentaires dans P au moment de la
capture », sans en déduire de date certaine. Sinon conserver et afficher **tout P**, origine
indéterminée/divergente, sans prétendre reconnaître les événements postérieurs. Les archives
anciennes n'ont pas de borne de capture authentifiée ni d'ID de génération. Des horloges ou IDs
peuvent être réinitialisés, les branches divergent après restauration ; ni `occurred_at` ni
`MAX(id)` seuls ne prouvent une filiation. L'import n'est pas conditionné à cette classification.

Les événements de business déjà absents de l'audit source, ou dont les détails n'ont jamais été
collectés, ne peuvent pas être reconstitués ; la copie de sécurité intégrale contient l'état
métier et les documents disponibles au gel, mais ce n'est pas une liste d'actions. Une analyse
exhaustive de couverture des opérations actuelles est bloquante avant activation ; ne pas
promettre la conservation d'un événement qui n'a jamais été enregistré. Un changement d'audit
future doit être dans la même transaction que son opération métier.

## 2. Catalogue logique — schéma cible version 1

Stockage physique : `control/control.db` SQLite, jamais remplacé par la base métier. Les
colonnes descriptives/PII ci-dessous sont dans un **payload chiffré** ; seules les colonnes
techniques minimales nécessaires aux transactions, à l'ordre et aux contrôles sont visibles.
Schéma conceptuel précis à implémenter, sans prétendre que ces tables existent déjà :

| Objet | Clé et champs | Contraintes |
|---|---|---|
| `control_meta` | `profile_id` UUID, `format=1`, `key_epoch`, `head_seq`, `head_mac` | un profil ; vérifié sous verrou ; profils et versions inconnus refusés |
| `selector` | singleton, `sealed_generation_id`, `workspace_id`, `revision`, `selector_mac` | paire indivisible ; `revision` monotone ; MAC lié au profil, à la révision et aux IDs |
| `generation` | `generation_id` UUID, type, `manifest_digest`, état scellé, chemin dérivé | ID jamais réutilisé ; chemin reconstruit, pas fourni par l'archive |
| `restore_op` | `op_id` UUID, `prev_gen`, `target_gen`, `phase`, `source_sha256`, `safety_sha256`, `import_count`, `import_digest` | phases monotones ; toutes références obligatoires avant `READY` ; op_id stable au retry |
| `journal_event` | `seq` entier croissant, `event_id` UUID, `op_id` nullable, `kind`, `key_epoch`, `nonce`, `ciphertext`, `tag`, `prev_mac`, `mac` | `seq` et `event_id` uniques ; ordre transactionnel ; tag et chaîne vérifiés |
| `imported_audit_key` | `op_id`, `origin_generation`, `original_event_id`, `canonical_row_digest`, `journal_event_id` | UNIQUE `(op_id,origin_generation,original_event_id)` ; clé de reprise, comparaison d'empreinte obligatoire |
| `phase_receipt` | `op_id`, `phase`, `proof_digest`, `event_id` | UNIQUE `(op_id,phase)` ; un retry identique réutilise la preuve, différent => maintenance |

`journal_event` chiffré contient version, type, séquence, UUID d'événement et d'opération,
heure UTC observée et, si connue, origine et niveau de fiabilité, statut, détails bornés,
empreintes SHA-256 du fichier chiffré source et sécurité, IDs P/T et identité de l'acteur.
Pour un événement copié : ID événement et génération d'origine, champs typés originaux intacts,
empreinte canonique, nom/rôle de compte P seulement si résolution fiable à la capture. Sinon
`actor_resolution=unknown` et l'ID brut est conservé sans nom inventé. `system-recovery` est un
acteur technique distinct. Aucun mot de passe, phrase secrète, clé, jeton de session, contenu
documentaire ou dump brut d'exception dans les nouveaux messages de diagnostic. Le champ
`details` historique peut déjà contenir des données personnelles : le traiter comme sensible,
ne pas le masquer ou le modifier pendant la conservation ; consultation limitée à l'admin.

Types minimums : `RestoreAttemptStarted`, `SourceValidated`, `SafetyVerified`,
`AuditCaptureStarted`, `AuditRowCaptured`, `AuditCaptureCompleted`, `TargetPrepared`,
`SwitchCommitted`, `RecoveryStarted`, `RollbackCommitted`, `RestoreCompleted`,
`RestoreFailed`, `RecoveryNeedsIntervention`, ainsi que création/vérification de sauvegarde et
leurs issues. Une erreur d'authentification n'établit pas une identité ; elle peut être journalisée
comme `unverified` sans prétendre identifier un utilisateur. Ne jamais persister le mot de passe.

Sérialisation canonique v1 à spécifier et tester par vecteurs : champs fixes en ordre défini,
entiers signés 64 bits big-endian, UUID 16 octets, booléens un octet, null distinct d'une valeur
vide, chaînes UTF-8 exactes préfixées par longueur 32 bits, octets préfixés par longueur ; aucune
normalisation, conversion en fuseau ou parsing/réémission de `details` d'origine. Limites de
chaque champ et longueur totale vérifiées avant allocation. La première entrée contient une
valeur de genèse liée au `profile_id`. La comparaison de lignes utilise SHA-256 de cette
représentation canonique avec domaine distinct et confirmation des octets lors de capture.

## 3. Confidentialité, intégrité et vérification indépendante

Créer une clé racine aléatoire de 256 bits par profil (CSPRNG), distincte des clés et phrases
des sauvegardes. Dériver par HKDF-SHA-256 avec domaines/version/profil/époque séparés une clé
AES-256-GCM pour les payloads et une clé HMAC-SHA-256 de chaîne/sélecteur. AAD AEAD : profil,
version, époque, séquence, event_id, op_id, kind et précédent MAC. Chaque nonce GCM de 96 bits
est aléatoire ; imposer un plafond de 1 000 000 événements par clé et faire tourner l'époque
avant la limite, sans réutilisation délibérée et en testant l'unicité en base ; en cas de
collision, tirer une nouvelle valeur. Ne pas réécrire un enregistrement sous un nonce déjà
utilisé. Chaîne `mac_i = HMAC(K_chain, domain || header_canonique || ciphertext || tag ||
mac_(i-1))` ; `head_seq/head_mac`, insertion, clés d'idempotence, état d'opération et sélecteur
sont mis à jour dans une même transaction quand applicables. Vérifier tag, séquence sans trou,
chaîne depuis la genèse, tête, contraintes, preuve des imports et MAC du sélecteur avant usage.
Un mismatch => maintenance ; ne jamais « réparer » en tronquant silencieusement.

Clé racine protégée localement par DPAPI **CurrentUser**, pas `LOCAL_MACHINE`, et fichier à ACL
SID du compte Windows + SYSTEM. Le même utilisateur Windows peut normalement déprotéger la clé ;
DPAPI et ACL ne protègent pas contre du code malveillant sous ce même compte ou un administrateur
Windows/SYSTEM. Les autorisations applicatives Standard/Administrateur sont donc une protection
contre les usages normaux de l'application, pas une frontière cryptographique entre deux rôles
partageant le même compte Windows. Ajouter explicitement cette limite à l'interface et au guide.

Pour récupération après perte de profil ou de machine, chaque sauvegarde V2 et copie de sécurité
inclut un snapshot cohérent du journal, sa tête et la clé racine **enveloppée dans l'enveloppe
chiffrée par la phrase secrète de cette sauvegarde**, jamais en clair à l'extérieur. Ne pas se
contenter du blob DPAPI non portable. Une clé, une phrase ou la sauvegarde de secours perdue peut
rendre le journal irrécupérable : avertissement explicite, aucune récupération magique. Il faut
versionner l'enveloppe et authentifier ses composants. L'ancien `ACBKUP01` ne contient pas ces
éléments : ne pas annoncer une couverture du journal pour les archives existantes.

Une vérification indépendante peut utiliser une future fonction de vérification hors application,
par lecture seule, phrase de sauvegarde et enveloppe de clé, pour recalculer tags et chaîne depuis
la genèse ; le vérificateur reçoit donc une clé symétrique et peut techniquement fabriquer des
entrées. Ce n'est pas une signature publique ni une preuve contre le détenteur de clé. Vérifier
contre une tête précédente mémorisée sur un support séparé détecte recul/troncature jusqu'à cet
ancrage ; un attaquant qui restaure ensemble catalogue, tête et clé à une ancienne version peut
passer tous les contrôles **sans ancrage externe récent**. Chaque sauvegarde V2 exporte donc la
tête authentifiée et un relevé séparé chiffré, avec `profile_id`, séquence et MAC ; conserver
au moins une copie hors machine, manuellement. Un témoin externe est facultatif : son absence ne bloque pas le fonctionnement normal ou la
restauration. Lorsqu'un témoin est utilisé, une contradiction vérifiée exige maintenance. Sans
borne externe récente, un retour cohérent de tout le journal peut rester indétectable. La période entre le dernier ancrage et la panne
ou attaque peut être perdue ou indétectable ; aucun système purement local n'offre de preuve
absolue anti-retour ni de disponibilité après perte de tous les supports.

## 4. Idempotence, interruption et garanties de conservation

Un `RestoreAttemptStarted` est écrit avant les actions et non après réussite. Après capture du
snapshot P, importer par lots déterministes ; chaque lot transactionnel écrit événements et
`imported_audit_key`. Au retry, une même clé + empreinte identique => aucune insertion ;
empreinte différente => maintenance. `AuditCaptureCompleted` n'est admis qu'après comparaison
exacte, nombre et digest de toutes les lignes, y compris zéro, et vérification de l'ensemble
importé. Conserver snapshot P et copie chiffrée jusqu'à fin et au-delà ; ne pas basculer sur
la base d'une importation partielle. Un événement d'étape est unique par `(op_id,phase)` ; la
transaction du sélecteur inclut le reçu de bascule et son événement. Reprise incomplète : entrée
`RecoveryStarted` idempotente par identifiant de tentative de reprise et état détecté ; pas de
création répétée d'un résultat final pour un même op_id.

Ne pas écraser le journal local par celui d'une archive source. Si contrôle actuel manque ou est
corrompu, conserver tous artefacts et entrer en maintenance ; rétablissement depuis la meilleure
copie vérifiée, comparée aux ancrages disponibles, **avec indication explicite de la fenêtre non
couverte**. Une copie antérieure n'a pas les événements ultérieurs ; ne pas la déclarer complète.
Si divergence de branches entre plusieurs exports, conserver les deux chaînes sous identités
séparées et demander intervention ; ne jamais fusionner silencieusement ni choisir la plus récente
sur une horloge. Aucune promesse de consultation pendant coupure d'alimentation ou si la clé,
le support et toutes ses copies sont détruits ; les données durablement écrites doivent redevenir
consultables après une reprise vérifiée, sinon maintenance et diagnostic.

## 5. Rétention, sauvegarde et consultation

Rétention V1 : pas de purge automatique des événements, têtes, générations précédentes ou copies
de sécurité de restauration ; avertir avant saturation et refuser l'opération plutôt que supprimer.
Des suppressions manuelles/archivages doivent attendre une future procédure formalisée, autorisée,
auditée et testée. Chaque sauvegarde V2 prend un snapshot cohérent du catalogue/journal sous
verrou et l'inclut avec son enveloppe de clé, plus base/documents cohérents ; la capture des deux
stockages se fait en maintenance sans écritures, et le reçu de publication postérieur figure dans
le journal local et dans la **sauvegarde suivante**, pas magiquement dans celle déjà publiée.
La copie de sécurité de restauration suit la même règle et reste distincte de la source.

Consultation prévue : service `RecoveryJournalQuery` vérifiant `RequireAdministrator` pour chaque
requête/pagination/export et état d'intégrité ; UI masque l'entrée Standard, mais cela ne remplace
pas le contrôle service. Deux onglets clairement distincts « Audit historique de la base active »
et « Journal de récupération — hors base restaurée ». Afficher origine/ID de génération, rôle et
identité observés, heure observée, ordre local, type, statut et niveau de vérification. Signaler
les lignes copiées et les dates incertaines, les lacunes et les doublons de provenance. Pas de tri
fusionné laissant croire à un ordre global prouvé. Ne jamais afficher un journal non vérifié comme
valide. En maintenance, lecture sous verrou par authentification fiable sur P vérifié ; si elle
n'est pas disponible, accès de secours après rétablissement de la clé et preuve d'identité, sans
contournement automatique du rôle. Écrans futurs conformes au design system existant.
