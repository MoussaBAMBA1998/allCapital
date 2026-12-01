# AllianceCapital — résumé complet du projet

## 1. Vue d’ensemble

AllianceCapital est une application Windows 11 x64 hors ligne destinée à la gestion commerciale d’une activité de vente de motos et de suivi des paiements. Elle gère les clients, les témoins, le stock de motos, les contrats, les paiements, les échéances, les rappels, les remises administratives, les demandes de correction et les journaux d’audit.

L’application est construite en C# avec .NET 10, WinForms et SQLite. Elle ne dépend pas d’un serveur distant pour fonctionner. Les montants sont des entiers en FCFA. La branche de développement livrée est `alliance-capital/evolutions-metier`.

## 2. Architecture technique

Le dépôt est organisé en quatre couches.

- `AllianceCapital.Domain` contient les règles pures de paiement, contrats, échéanciers, rappels, statuts et rôles. Cette couche ne connaît ni WinForms ni SQLite.
- `AllianceCapital.Application` contient les cas d’utilisation, validations, autorisations et contrats de services.
- `AllianceCapital.Infrastructure` contient SQLite, les dépôts, les migrations, le stockage des documents, les sauvegardes et les journaux.
- `AllianceCapital.Desktop` contient la composition de l’application, la connexion et les écrans WinForms.

Les écrans appellent les services applicatifs. Les calculs financiers et les règles de calendrier restent dans les couches métier et application.

## 3. Comptes, connexion et rôles

L’application possède deux rôles.

- **Standard** peut consulter et gérer les opérations quotidiennes autorisées, créer et modifier les fiches, enregistrer les paiements, suivre les rappels et demander des corrections.
- **Administrateur** possède toutes les permissions Standard et peut approuver ou rejeter les corrections, annuler un contrat selon les règles, modifier ses propres accès et réinitialiser le compte Standard.

Lors de la première initialisation, les mots de passe des comptes sont saisis par l’utilisateur. L’application ne dépend pas d’un mot de passe de production prédéfini. Les mots de passe sont protégés par PBKDF2-SHA256 avec sel aléatoire et coût élevé.

Les sessions sont des jetons aléatoires conservés en mémoire, avec expiration, déconnexion et révocation après changement de mot de passe. Une limitation des échecs de connexion ralentit les tentatives répétées.

Le compte administrateur possède deux moyens de récupération. Il s’agit d’une phrase de récupération et d’un code généré. Les secrets ne sont pas stockés en clair. Une récupération impose aussi de définir de nouveaux moyens de récupération.

## 4. Clients et témoins

Une fiche client contient les informations obligatoires suivantes.

- prénom et nom du client
- deux numéros de téléphone
- adresse ou localité
- prénom et nom du témoin
- deux numéros de téléphone du témoin
- CNIB du client et du témoin lorsque disponibles
- localisation du client et du témoin
- photo du domicile à la création

Les numéros prennent en charge plusieurs pays et indicatifs. Les numéros existants non conformes peuvent être conservés lors d’une modification sans changement, tandis qu’un nouveau numéro est validé.

Les clients peuvent être recherchés par référence courte, référence historique, nom, prénom ou téléphone. La référence d’affichage courte suit le format `CLI-0001` sans modifier la référence historique stockée.

La fiche client permet de modifier les données, afficher la photo du domicile, consulter les contrats liés, ouvrir les paiements d’un contrat et consulter l’état des plaques et du récépissé.

## 5. Stock de motos

Une moto contient la marque, le modèle, le numéro de châssis, le prix de référence, la date d’entrée et une observation facultative.

Les états supportés sont les suivants.

- `Available` — disponible
- `Reserved` — réservée
- `SoldAwaitingDelivery` — vendue, remise en attente
- `Delivered` — remise

Le châssis est unique. L’écran permet de rechercher, créer, modifier et consulter une moto. Il affiche aussi le contrat et le client associés lorsqu’une affectation active existe.

La création d’un contrat change le stock en `SoldAwaitingDelivery`. La remise physique change ensuite le stock en `Delivered`. Une annulation autorisée restitue la moto en `Available` dans la même transaction que l’annulation du contrat.

## 6. Contrats

Un contrat relie un client, une moto, un prix accepté, une date, une durée et des conditions. La référence courte suit le format `CTR-0001` et ne remplace jamais la référence historique.

Deux types de contrats commerciaux sont proposés.

- **Crédit** avec une somme initiale obligatoire, comprise entre 1 FCFA et le prix du contrat, et une durée de 1 à 12 mois. La valeur proposée par défaut dans le formulaire est de 3 mois et reste modifiable.
- **Tempérament** avec un choix de 6 ou 12 mois.

Le formulaire calcule une proposition d’échéances sans modifier la règle métier. Les montants sont répartis en FCFA entiers. Le premier montant absorbe le reliquat éventuel afin que la somme des échéances soit exactement égale au montant financé.

La remise de la moto est distincte du règlement financier.

- Pour un crédit, la somme initiale doit être intégralement encaissée avant la remise.
- Pour un contrat à tempérament, le contrat doit être entièrement payé avant la remise.
- La date de remise ne peut pas précéder la date du contrat et doit respecter la durée négociée.
- Une correction de remise passe par une demande administrative approuvable.
- Une annulation est réservée à l’administrateur, exige un motif, est bloquée si un paiement existe et exige la vérification du retour physique si la moto a été remise.

Dans la liste des contrats, le double-clic ou la touche Entrée ouvre les paramètres du contrat. La fenêtre présente le client, la moto, le type, la durée, les dates, les conditions, le statut financier, le prix, le montant versé, le reste et la distinction entre échéancier et remise physique.

## 7. Échéanciers et paiements

Les paiements sont enregistrés avec un identifiant d’opération, un montant, une date effective, un mode de paiement, une référence de transaction et une observation.

Avant l’enregistrement, l’écran affiche le client, le contrat, le prix total, le total déjà versé et le reste à payer. Le montant doit être positif et ne peut pas dépasser le solde restant. L’écriture du paiement et son événement d’audit sont atomiques. Une opération répétée ne crée pas un second paiement.

Les paiements sont immuables. Une correction ne modifie pas silencieusement l’historique. Elle crée une demande administrativement traçable. Une approbation annule le paiement d’origine selon le mécanisme prévu, crée le remplacement et conserve les valeurs anciennes et nouvelles.

L’échéancier fixe conserve les montants et les dates calculés au moment où le premier paiement valide ancre le cycle. Les paiements sont affectés chronologiquement aux échéances. Les paiements partiels et les avances sont pris en compte. Un paiement en avance peut solder une échéance avant sa date sans déplacer le calendrier initial.

Chaque ligne affiche le numéro, la date d’échéance, le montant prévu, le montant payé, le reste et un statut tel que `À venir`, `Partiellement payée`, `En retard`, `Soldée` ou `Payée d’avance`.

## 8. Rappels et relances

Le calendrier des rappels conserve les occurrences individuelles et empêche les doublons. Le cycle est ancré sur le premier paiement validé et garde le calendrier initial.

Pour une échéance, les rappels sont générés à J-15, J-7, J-2, J, J+1 puis chaque semaine après l’échéance tant que le reliquat est impayé. Le rappel explicite prévu au 10 décembre est traité comme une date de rappel planifiée dans ce cycle.

Un paiement complet ou une annulation arrête la génération future. Les rappels historiques déjà enregistrés restent consultables. Ouvrir le tableau de bord ne traite jamais automatiquement un rappel.

L’écran des rappels permet de filtrer les rappels à traiter, les retards, les rappels traités ou tous les rappels. Une confirmation explicite est requise pour marquer une occurrence comme traitée. Le nom du client, le téléphone, la moto, le contrat, le motif, la date prévue, l’échéance et le montant restant sont visibles.

## 9. Plaques et récépissé

Chaque contrat possède trois suivis indépendants.

- plaque provisoire
- récépissé de dépôt
- plaque définitive

Pour chaque pièce, l’utilisateur peut cocher `Remis` et choisir la date de remise. La date ne peut pas être dans le futur. Les modifications et suppressions de remise restent auditables via les services et le stockage SQLite.

Le suivi est disponible dans l’onglet `Plaque et récépissé` des contrats et dans la fiche client associée.

## 10. Demandes de correction et approbations

Les demandes sont persistées avec leur type, leur cible, les anciennes valeurs, les nouvelles valeurs, le motif, le demandeur, le décideur, la date et le statut.

Les types actuellement couverts sont la correction de paiement et la correction de remise. L’écran permet de consulter les détails, approuver et rejeter. Un rejet exige un motif. L’approbation est réservée à l’administrateur. Les valeurs originales ne sont pas supprimées de l’historique.

## 11. Dépenses

Le service de dépenses prend en charge une date, une catégorie, un montant, une description et une association facultative à une moto ou un contrat. Les écritures sont auditées et protégées contre les modifications et suppressions directes.

La correction de dépenses et les rapports de dépenses ne sont pas exposés comme parcours complet dans l’interface actuelle. Le service et les tables de correction constituent une base technique séparée.

## 12. Documents

Le service documentaire permet d’associer un document à un client, une moto ou un contrat, de suivre sa remise, sa date de remise et ses notes, puis de produire une prévisualisation sûre.

Les formats gérés par les validations sont PDF, JPG, JPEG et PNG. La taille, le nom et le contenu sont contrôlés avant stockage. Les documents sont conservés lorsque l’enregistrement métier associé est archivé.

## 13. Tableau de bord

Le tableau de bord propose une vue mensuelle et une vue annuelle avec sélection de mois et d’année. Les indicateurs financiers utilisent les dates effectives des paiements.

Les indicateurs comprennent les encaissements du jour, les encaissements de la période, le reste total, les montants échus impayés, le taux de recouvrement, la valeur des nouveaux contrats, les clients, nouveaux clients, nouveaux contrats, contrats actifs, contrats soldés, contrats en retard, motos disponibles et motos sous contrat actif.

Les graphiques hors ligne affichent l’évolution des encaissements, l’activité commerciale, la situation des contrats, la situation du stock et l’ancienneté des impayés par tranches de 1 à 7, 8 à 30, 31 à 60 et plus de 60 jours.

Les priorités opérationnelles restent actuelles même lors de la consultation d’une période historique. Elles couvrent les contrats en retard, les échéances des 7 prochains jours, les rappels non traités, les corrections en attente, les plaques et les récépissés.

## 14. Base SQLite et intégrité

La base normale se trouve sous `%LOCALAPPDATA%\AllianceCapital\alliancecapital.db`. Le schéma est versionné et migre de manière additive jusqu’à la version actuelle 8.

Les principales tables sont `accounts`, `clients`, `motorcycles`, `contracts`, `payments`, `payment_reversals`, `reminders`, `follow_ups`, `expenses`, `document_types`, `documents`, `approval_requests`, `document_handovers` et `audit_events`.

Les contraintes importantes comprennent l’unicité des châssis, l’unicité d’une moto dans les contrats actifs, les identifiants d’opération de paiement uniques, les occurrences de rappel uniques, les clés étrangères, les contrôles de montants positifs et les déclencheurs d’immuabilité des paiements et audits.

La compatibilité des anciennes bases est couverte par des tests de migration. Une base réelle doit néanmoins être sauvegardée et sa migration qualifiée sur une copie avant toute mise à jour.

## 15. Mode TEST isolé

Une compilation avec `-p:AllianceDemo=true` active le profil TEST. L’application utilise exclusivement `%LOCALAPPDATA%\AllianceCapital-V1-DOCUMENTS-TEST\alliancecapital.db` et son dossier de documents.

Le mode TEST ne résout jamais le chemin `%LOCALAPPDATA%\AllianceCapital\alliancecapital.db`. Il refuse les liens symboliques, points de jonction et alias de fichiers. Il possède une instance unique et un verrou de profil.

Au premier lancement, l’utilisateur peut créer ses propres comptes de test sur une base vide ou choisir les données fictives prédéfinies. Les comptes de démonstration sont `admin` / `Test-Admin-2027!` et `standard` / `Test-Standard-2027!`. Ces comptes sont réservés aux données fictives du profil TEST.

`--reset-demo` demande confirmation, archive l’ancien profil TEST puis crée une nouvelle démonstration. `--init-demo` permet de recréer une base TEST vide avec création des comptes. Les données du profil normal ne sont jamais réinitialisées par ces options.

## 16. Sauvegarde et récupération

Les services techniques de sauvegarde produisent des archives chiffrées avec un mot de passe administrateur. Une archive peut être vérifiée avant restauration. Une restauration est précédée d’un contrôle, d’une confirmation administrateur et d’une copie de sécurité.

La perte du mot de passe de sauvegarde rend l’archive irrécupérable. Les prototypes de sauvegarde non intégrés au parcours utilisateur restent séparés du fonctionnement principal et ne sont pas activés automatiquement.

## 17. Interface et design

L’interface utilise WinForms avec `Segoe UI`, une navigation latérale persistante, des formulaires DPI-aware, des cartes, des sections, des tableaux alternés et des actions accessibles au clavier.

L’identité visuelle combine le bleu marine `#183962`, le bleu profond `#102A47`, les surfaces chaudes et blanches, ainsi que l’orange signature `#E58A2B`, `#984C10`, `#FFF1DF` et `#F0A44F`. L’orange est limité aux accents de navigation, onglets, focus et actions principales. Le vert, le rouge et l’avertissement conservent leur sens métier.

Les écrans clients, contrats, échéanciers, paiements, rappels, stock, remises, demandes, connexion et récupération utilisent les composants partagés de thème. Le logo officiel est embarqué comme ressource et n’est pas recoloré.

## 18. Tests et validation

La suite couvre les règles de paiement, échéanciers fixes et historiques, avances, paiements partiels, corrections, annulations, rappels, migrations SQLite, comptes, récupération, documents, stock, clients, dépenses, tableaux de bord et profils TEST.

La dernière validation Linux a produit 191 tests d’infrastructure réussis et 17 tests de domaine réussis. Deux tests spécifiques à Windows sont ignorés sous Linux. Les compilations Release et TEST Windows x64 ont réussi sans avertissement.

La validation graphique réelle sous Windows 11 reste nécessaire aux résolutions 1366×768 et 1920×1080, avec les facteurs 100 %, 125 %, 150 % et 200 %. Elle doit confirmer le placement des boutons, les textes longs, les grands montants en FCFA, le clavier et les écrans modaux.

## 19. Commandes PowerShell

```powershell
git switch alliance-capital/evolutions-metier
git pull --ff-only origin alliance-capital/evolutions-metier

dotnet build .\AllianceCapital.sln -c Release
dotnet test .\AllianceCapital.sln -c Release

$testOut = Join-Path $env:TEMP ("AllianceCapital-TEST-" + [guid]::NewGuid().ToString("N"))
dotnet build .\src\AllianceCapital.Desktop\AllianceCapital.Desktop.csproj `
    -c Release -r win-x64 -p:AllianceDemo=true --artifacts-path $testOut
$testExe = Join-Path $testOut "bin\AllianceCapital.Desktop\release_win-x64\AllianceCapital.Desktop.exe"
Start-Process -FilePath $testExe
```

Le projet ne génère pas encore d’installeur de production. Les bases client, les documents réels et les identifiants réels ne doivent pas être commités dans Git.
