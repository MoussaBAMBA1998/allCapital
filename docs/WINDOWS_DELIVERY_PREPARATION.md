# AllianceCapital Gestion — préparation Windows 11 x64

État : **configuration candidate, publication croisée temporaire, aucune installation ni validation Windows**. Ce document ne constitue pas une livraison de production. La bannière de développement reste présente dans le formulaire de connexion. Les limitations de sécurité, validation et sauvegarde du rapport `V1_SOURCE_CLEANUP_AUDIT.md` restent applicables.

## Environnement inspecté

- Debian Linux x64 ; SDK .NET 10.0.403 en scratch, pas de Windows 11, Wine, `ISCC` ou `makensis` disponibles. Inno Setup ne peut pas être compilé ou exécuté ici.
- L'espace persistant restant est d'environ 4,56 Mo sous la limite conservatrice de 128 000 000 octets. `/var/tmp` est temporaire et **ne constitue pas une destination de livraison**. Aucun emplacement externe persistant n'a été fourni.
- Trois anciens paquets Windows protégés vérifiés inchangés. Aucun package précédent n'a été utilisé comme source de données.

## Publication croisée exécutée

Dans `AllianceCapital/` sous Linux, avec les variables scratch suivantes :

```bash
export PATH=/var/tmp/ac-security/sdk:$PATH
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export NUGET_PACKAGES=/var/tmp/ac-security/packages
export NUGET_HTTP_CACHE_PATH=/var/tmp/ac-security/http
export DOTNET_CLI_HOME=/var/tmp/ac-security/home
export ALLIANCE_SCRATCH=/var/tmp/ac-windows-prep/work
export TMPDIR=/var/tmp/ac-windows-prep
mkdir -p /var/tmp/ac-windows-prep/{work,publish}
dotnet publish src/AllianceCapital.Desktop/AllianceCapital.Desktop.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:EnableWindowsTargeting=true -p:PublishSingleFile=false \
  -p:PublishTrimmed=false -p:AllianceDemo=false \
  -o /var/tmp/ac-windows-prep/publish -m:1 -nodeReuse:false -warnaserror
python3 packaging/verify_publish.py /var/tmp/ac-windows-prep/publish
```

La publication a réussi. Répertoire temporaire `/var/tmp/ac-windows-prep/publish` : **288 fichiers, 237 859 303 octets** ; exécutable temporaire `AllianceCapital.Desktop.exe`, SHA-256 `1e322edaa6ccbbcc02829dc2397a21944b655299d5849e3c689fabf21ffe9d54`. Ce hash n'est **pas** celui d'un installateur, et la publication peut disparaître à tout moment. Le runtimeconfig indique `includedFrameworks` Microsoft.NETCore.App et Microsoft.WindowsDesktop.App **10.0.14** ; présence vérifiée de `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll`, `System.Windows.Forms.dll`, `e_sqlite3.dll`, `pdfium.dll`, `libSkiaSharp.dll`, `PDFtoImage.dll` et `PhoneNumbers.dll`. PE x64 vérifié statiquement pour l'exécutable et les principales bibliothèques natives ; absence vérifiée de base `.db`/`.sqlite` et données de test dans le répertoire publié. Les imports directs des principales bibliothèques ont été inspectés ; cela ne prouve pas qu'aucune dépendance dynamique ou composante Windows manque. Le précontrôle Python a également été exercé sur des fichiers temporaires : ensemble requis accepté, fichier `.db` ajouté rejeté, runtimeconfig sans frameworks inclus rejeté. La configuration Inno a été inspectée statiquement mais pas compilée. Il faut lancer et tester sur Windows 11.

## Logo et configuration d'installation

- Original fourni `uploads/alliance_capital.png` : octets JPEG, SHA-256 `5ece0d716a30d60c66d07d6fad33736566c5fc4cf56dbe78816a2f49c341097e`. La copie incorporée `src/AllianceCapital.Desktop/Assets/AllianceCapital-original.jpg` est identique octet pour octet.
- ICO `src/AllianceCapital.Desktop/Assets/AllianceCapital.ico` : SHA-256 `6174ac4513c2f27048567023f96209e4bcb69ccc31eddcc9e526665229ed27b9` ; 7 tailles carrées 16 à 256 px, pixels vérifiés égaux au redimensionnement proportionnel Lanczos depuis l'original. Les sept images de l'ICO sont présentes octet pour octet dans les ressources de l'exécutable publié. Aucun jugement visuel Windows ni test de raccourci n'a été effectué.
- Approche proposée : Inno Setup 6.3 ou supérieur, configuration **non compilée** `packaging/AllianceCapital.iss`. Elle prévoit un installateur EXE pour Windows 11 x64, des raccourcis bureau et menu Démarrer pointant explicitement vers l'ICO fidèle, l'icône de l'installateur, une entrée de désinstallation, et un `AppId` stable pour les mises à jour ultérieures. Le nom du fichier reste `CANDIDATE` tant que la qualification n'est pas terminée. Aucune signature Authenticode n'est configurée.
- La configuration installe les binaires par utilisateur dans `%LOCALAPPDATA%\Programs\AllianceCapital Gestion` ; le code applicatif utilise `%LOCALAPPDATA%\AllianceCapital` pour SQLite et documents. Il n'y a aucun `[InstallDelete]`, `[UninstallDelete]`, copie de base fictive ni reset dans la configuration. C'est une propriété de la configuration, **pas une preuve de préservation lors d'une installation ou désinstallation réelle**. Le profil de l'utilisateur Windows qui exécute l'application détermine ses données. Les prototypes de sauvegarde/restauration ne sont pas raccordés à l'application.

## Procédure candidate sur Windows 11

Prérequis : Windows 11 x64 réel, SDK 10.0.403, Python 3 pour le contrôle statique, Inno Setup 6.3+ (`ISCC.exe`), accès aux dépendances NuGet, et une destination persistante de capacité suffisante. Réserver **au moins 500 Mo** pour la publication non compressée et les fichiers de travail, plus suffisamment pour l'installateur et l'espace temporaire de compilation ; le volume final est inconnu. Ne pas écraser un fichier déjà existant. Exemple PowerShell depuis la racine du dépôt, après avoir choisi un vrai répertoire persistant :

```powershell
$ErrorActionPreference = 'Stop'
$work = Join-Path $env:TEMP ('AllianceCapital-stage-' + [guid]::NewGuid())
$publish = Join-Path $work 'publish'
$env:ALLIANCE_SCRATCH = Join-Path $work 'build'
$artifact = 'D:\AllianceCapital-Delivery' # remplacer par un dossier réellement persistant
if (!(Test-Path -LiteralPath $artifact -PathType Container)) { throw 'Destination persistante absente' }
$outFile = Join-Path $artifact 'AllianceCapital-Gestion-1.0.0-win-x64-CANDIDATE.exe'
if (Test-Path -LiteralPath $outFile) { throw 'Refus d’écraser un fichier existant' }
New-Item -ItemType Directory -Path $publish -ErrorAction Stop | Out-Null

dotnet publish src/AllianceCapital.Desktop/AllianceCapital.Desktop.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:EnableWindowsTargeting=true -p:PublishSingleFile=false `
  -p:PublishTrimmed=false -p:AllianceDemo=false `
  -o $publish -m:1 -nodeReuse:false -warnaserror
if ($LASTEXITCODE -ne 0) { throw 'Publication échouée' }
python packaging/verify_publish.py $publish
if ($LASTEXITCODE -ne 0) { throw 'Contrôle statique échoué' }

$iscc = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' # adapter à l’installation réelle
if (!(Test-Path -LiteralPath $iscc -PathType Leaf)) { throw 'Compilateur Inno Setup absent' }
& $iscc "/DPublishDir=$publish" "/DInstallerOutput=$artifact" 'packaging\AllianceCapital.iss'
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $outFile -PathType Leaf)) { throw 'Compilation installateur échouée' }
Get-Item -LiteralPath $outFile | Select-Object FullName, Length
Get-FileHash -LiteralPath $outFile -Algorithm SHA256
```

Le script de précontrôle ne remplace pas une revue exhaustive des dépendances et ne garantit pas l'absence de répertoires piégés par jonctions Windows ; utiliser un répertoire neuf contrôlé. Vérifier le nom et le hash du fichier final réellement créé. Ne pas distribuer tant que les tests suivants n'ont pas réussi.

## Qualification Windows indispensable

1. Sur un compte Windows propre : installation, entrée Applications installées, icône de l'installateur et de l'application, raccourcis Bureau/Démarrer, initialisation et connexion des deux rôles ; confirmer qu'aucun runtime .NET préinstallé n'est requis.
2. Effectuer les parcours clients, stock, contrats, paiements, corrections et validations, documents PDF/JPG/PNG et aperçu, rappels, dépenses, audit et mots de passe ; vérifier le refus de dépassement de 1 FCFA et les permissions.
3. Vérifier chaque écran et dialogue à 100 %, 125 %, 150 % et 200 % d'échelle réelle.
4. Avec données fictives identifiables : fermer/rouvrir, installer une mise à jour de même AppId, désinstaller, constater explicitement que base SQLite et documents restent inchangés, réinstaller, se reconnecter et vérifier contenu, références et intégrité SQLite/foreign keys. Tester également l'échec et interruption d'installation sur copies de données.
5. Vérifier l'icône des raccourcis et l'empreinte du fichier final ; envisager une signature Authenticode légitime avant distribution. Tester également le comportement sans accès administrateur système.

Ces essais ne sont pas faits dans l'environnement actuel.
