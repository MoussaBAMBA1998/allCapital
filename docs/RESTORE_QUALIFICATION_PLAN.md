# Plan de réalisation et de qualification — restauration V1

## 1. Constat des tests existants

Dernière exécution **avant cette phase de documentation** : compilation .NET 10 de la solution
sur Linux avec ciblage Windows, 0 erreur/avertissement ; 10 tests domaine et 96 infrastructure,
soit **106 réussis**, aucun échec ni test ignoré. Aucun test ni compilation n'est exécuté dans
cette phase de conception ; le code source et les tests sont inchangés. Ces résultats sont un
historique, pas une nouvelle exécution ni une validation Windows.

Tests existants dans `BackupTests` et primitives : phrase incorrecte/falsification, pièce
absente ou modifiée, archive authentifiée avec pièce manquante ou entrée dupliquée, schéma
modifié, clés étrangères, version et noms de fichier, fichier destination préexistant,
instantané WAL, contrôle rôle Standard pour création/vérification et prévalidation, copie de
sécurité prévalidée et échec de sa création, nouvelle tentative sur le même nom. Les tests
existants n'exécutent aucune restauration, bascule, journal externe ni démarrage récupérable.
Ils ne prouvent pas les règles d'activation ni la résistance aux pannes.

## 2. Étapes d'implémentation et portes bloquantes

1. **Fondations isolées, sans activation** : modèles/format du catalogue et du journal, encodage
   canonique, crypto, clé de secours et chaîne ; sélecteur transactionnel et modèle d'états.
   Tests de vecteurs et corruption, absence de secrets, contrôle service, tests de concurrence
   et reprise sans toucher aux données de production. Pas de chemin UI de restauration.
2. **Gestionnaire de profil et bootstrap** : verrou à durée de vie du processus, démarrage
   fail-closed avant `Initialize`, chemins basés sur une paire sélectionnée, révocation globale
   des sessions, isolation demo/reset et migration contrôlée vers scellé + travail. Tests sur
   profils fictifs et processus concurrents. Préserver l'ancien profil et ne pas faire démarrer
   la nouvelle architecture tant que migration et récupération ne sont pas démontrées.
3. **Sauvegarde V2 et capture audit** : journaux/clefs portables, copie de sécurité complète,
   vérification stricte et métier, import intégral idempotent d'audit, journalisation des
   tentatives et séparation des vues. Étudier toutes les opérations pour vérifier leur couverture
   audit et corriger les manques sans altérer les règles métier. Refuser les archives V1 qui ne
   satisfont pas les nouvelles validations ; ne pas les réécrire en leur attribuant une
   provenance imaginaire.
4. **Moteur de restauration hors UI** : uniquement sur répertoires de tests, prépare scellé et
   workspace et exécute la transaction de sélection, reprise et rollback contraints. Harness
   multi-processus avec barrières stables avant/après tous les points de coupure ; aucun service
   public ne doit l'activer sur les données réelles pendant cette étape.
5. **Robustesse Windows et revue sécurité** : tests réels NTFS, verrouillages, ACL, réparseurs,
   DPAPI, défaillances I/O, récupération clé et interruption, inspection de durabilité et
   audit indépendant. Consigner modèles système et limites matérielles. Tout défaut bloquant
   => restauration non exposée.
6. **UI administrateur** : seulement après succès des portes précédentes, créer écrans WinForms
   cohérents avec design system, navigation/dashboard acceptés, confirmation explicite,
   avertissements sur comptes restaurés, capacité, perte de phrase secrète et événements non
   présents dans la base restaurée. Deux vues d'audit séparées. Contrôles de rôle dans services.
7. **Validation utilisateur Windows 11** : préparer un paquet distinct seulement si la capacité
   le permet sans supprimer les deux archives protégées. Effectuer le parcours sur profil fictif
   isolé, puis décision de livraison. Tant que la stratégie de package et validation n'est pas
   possible, déclarer le jalon incomplet ; aucune destruction pour libérer de la place.

## 3. Tests automatiques à écrire — unités et intégration

- Sérialisation canonique : vecteurs stables et interopérables, null/vides, UTF-8, grandes et
  petites valeurs, champs historiques exacts ; rejet versions, longueurs et compteurs invalides.
- Crypto : tests HKDF/AES-GCM/HMAC avec vecteurs connus ; clé et domaines distincts, compteur
  d'époque, nonces et collisions simulées, corruption d'en-tête, AAD, ordre, entrée, tag,
  réordonnancement, insertion et troncature. Test retour arrière de tout le catalogue :
  détectable seulement en présence d'un ancrage plus récent, sinon risque explicitement montré.
- Journal : blocage d'un résultat lorsqu'un début manque ; import partiel de milliers de lignes,
  IDs identiques et données différentes, répétitions, origine incertaine, branches divergentes,
  séquences et clés uniques, timestamps contradictoires, conservation des octets et acteur inconnu.
  Vérifier que l'audit historique T n'est jamais modifié par l'import externe.
- Préparation : source erronée/modifiée, ZIP avec entrées supplémentaires/doubles et variantes
  Windows, traversées, ADS, bombes et tailles mensongères ; schéma/triggers/index/foreign keys,
  règles métier, valeurs limites, documents associés, hash/tailles et UUID minuscules.
- S et source : panne de création, remplissage, chemin identique/alias, reparseur et hardlink,
  mauvais mot de passe, corruption au repos et au reread ; prouver qu'aucune bascule n'est
  possible sans S et export d'audit vérifiés. Comparer octets des documents et associations
  du snapshot, pas seulement des compteurs.
- Auth : contrôle Standard au service et UI, expiration, révocation de toutes sessions, comptes
  différents entre P/T, acteur absent ou réutilisé, reprise technique, échec d'authentification
  sans fausse identité ; aucun secret dans logs, exceptions, rapports et journal.
- Reprise : tester modèle de tous états, phases interdites, preuve absente, fichier endommagé,
  sélecteur et reçu contradictoires, boucle de récupération, timeout, disque plein, répétitions,
  non-exposition et interdiction rollback après exposition. Vérifier conservation des données
  P et T, non-suppression des copies et maintenance pour états ambigus.
- Règles métier régressives : paiements entiers FCFA, interdiction surpaiement/crédit/remboursement,
  corrections/approbations, annulations administrateur, stock, rappels et documents inchangés.

## 4. Harnais processus et points d'arrêt

Lancer l'application de test dans un **processus enfant** contrôlé, avec profil et données
fictifs sur volume isolé ; l'enfant signale chaque barrière, le parent force sa terminaison,
redémarre un nouveau processus et vérifie le sélecteur, les fichiers, leur contenu, les deux
audits, les reçus et le mode UI/maintenance. Répéter toutes les coupures avant ET après :

1. prise de verrou, création d'op_id et tentative ;
2. chaque écriture/flush/fermeture et validation de source et S ;
3. chaque lot de capture d'audit et reçu final ;
4. création, écriture, flush et relecture de chaque base, pièce et manifeste T et workT ;
5. écritures et commit SQLite des reçus et juste avant/après transaction de sélecteur ;
6. validation startup T, reçu final, révocation des sessions, début d'exposition ;
7. chaque étape de reprise, y compris reprise interrompue plusieurs fois ;
8. sauvegarde ordinaire et publication/changement d'audit, y compris processus tué entre
   publication de ciphertext et événement : résultat incomplet ou maintenance, jamais succès
   inventé. Ce cas est actuellement connu comme non résolu par le backend V1.

Tester deux enfants concurrents, verrou détenu et abandonné, processus avec handle DB/doc ouvert,
base WAL non checkpointée, fichiers manquants ou échangés entre signalisations, corruption
catalogue/WAL, import partiel, manque de place et échec injection par couche I/O, ainsi que
redémarrages répétés. Une simulation par exception synchrone complète mais ne remplace pas ces
interruptions réelles. Un kill de processus ne simule pas la perte de cache OS ou de courant.

## 5. Qualification Windows 11 — exécution réelle requise

- Enregistrer édition/build Windows 11, version .NET packagée, NTFS local, chiffrement du volume,
  compte/SID, droits, stockage/firmware, antivirus/filtres, politiques, emplacement et espace.
  Valider que profil, staging, scellés et journal ont les ACL attendues ; tenter accès depuis un
  autre compte, depuis Standard dans l'application et via réparseur/jonction/hardlink. Vérifier
  le comportement DPAPI, changement et perte du profil et récupération par clé enveloppée.
- Exécuter le harnais multiprocessus, kill, redémarrages et verrouillages réels ; tester absence
  de droits, quota/disque plein, source et destination sur volumes différents, débranchement de
  support externe, activité antivirus, deux sessions Windows, migration et ancien exécutable.
  Évaluer explicitement l'impossibilité d'empêcher un binaire non coopérant avec mêmes droits.
- Sur machine/VM dédiée avec instantanés fictifs et sans données de production : forcer arrêt de
  l'OS à chaque barrière ; utiliser un dispositif de test de coupure de courant ou couche bloc
  appropriée pour perdre des écritures non durables, puis vérifier preuves et maintenance. Les
  résultats ne généralisent pas aux contrôleurs/SSD/cache qui mentent sur les flushs.
- Vérifier parcours manuel : deux rôles, confirmation et warnings, mauvais mot de passe et
  archives incomplètes, archive valide avec documents, copie sécurité avant bascule, comptes
  restaurés, re-login, deux vues d'audit avec détails exacts, échec lisible et reprise guidée.
  Régression du dashboard et du module Documents acceptés, sans les modifier.
- Aucun test purement C# ne démontre atomique et durable la publication de noms de répertoire
  NTFS ou le comportement de tous supports après coupure ; exiger revue de la documentation et
  test des configurations cibles. Si les garanties ne peuvent pas être démontrées pour une
  configuration, limiter son support, bloquer en maintenance ou documenter intervention.

## 6. Risques/points techniques à fermer avant activation

- Prouver les barrières effectives SQLite/NTFS, la fiabilité du stockage et la détection de tous
  états contradictoires ; une restauration cohérente du contrôle entier sans témoin plus récent
  est indétectable. Témoin externe facultatif ; limites sans témoin clairement signalées.
- Compléter l'audit des opérations métier ; aucun journal de récupération ne peut inventer des
  événements ou détails historiquement absents. Comparer des archives anciennes sans preuve de
  filiation ; exporter tout l'audit courant en conservant l'incertitude.
- Migration et protection contre ancien binaire/non-coopérant, canaux handle et protections
  réparseurs/ACL ; s'assurer que tous les points d'entrée passent par le verrou et le sélecteur.
- Définir et tester concrètement encodage binaire, protocole d'import, enveloppe de clé portable,
  bootstrap du premier ancrage, rotation d'époque et compatibilité V1/V2 ; ces choix sont des
  contrats de conception, pas des composants déjà validés.
- Procédure d'intervention lorsque P et son compte administrateur sont irrécupérables : ne pas
  contourner automatiquement l'identité ni écraser les preuves. Absence de clés/phrases/copies
  ou compte cible peut rendre l'accès impossible ; conserver et escalader.
- Chiffrage du volume, fuite par pagefile/dumps, accès même compte Windows, coût des copies,
  capacité 128 MiB actuelle, conformité et conservation sans purge (saturation à gérer).

## Résultats du prototype de journal isolé

Un composant expérimental chiffre des événements avec AES-GCM et vérifie une chaîne HMAC,
mais ne possède ni gestion de clé persistante, ni intégration démarrage, ni capture audit métier.
Les tests de ce composant ne prouvent pas la restauration. Un essai Linux en processus distincts
a tué un processus après commit du journal, puis vérifié la relecture, et a exécuté deux ajouts
concurrents. Cela ne teste ni interruption durant un commit ni crash de restauration.
Le témoin expérimental authentifie une tête de journal, pas un sélecteur ; il est facultatif.
