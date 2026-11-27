# AllianceCapital V1 — work in progress

New Windows 11 x64 offline application. There is no legacy application or production database. This is **not yet a usable application**; the desktop project has initial login, customer, motorcycle, contract and payment screens, not yet run on Windows. Do not use it with real financial data.

Implemented so far: four-layer solution skeleton, domain rules, first SQLite schema and initialization, two-account credential bootstrap and authentication primitives, a transactionally recorded payment use case, in-memory authorization sessions, initial customer and motorcycle services, and contract creation, delivery and cancellation services. See `docs/DECISIONS_AND_AUDIT.md` and `docs/ARCHITECTURE.md` for precise scope and limitations.

Build: `dotnet build AllianceCapital.sln` on Windows with .NET SDK 10.0.403. On Linux cross-build use `dotnet build AllianceCapital.sln -p:EnableWindowsTargeting=true`. Tests: `dotnet test tests/AllianceCapital.Domain.Tests` and `dotnet test tests/AllianceCapital.Infrastructure.Tests`. Windows desktop execution and Windows 11 validation have not been performed.

## Mode TEST Windows

Depuis la racine du dépôt dans PowerShell :

```powershell
$testOut = Join-Path $env:TEMP ("AllianceCapital-TEST-" + [guid]::NewGuid().ToString("N"))
dotnet build .\src\AllianceCapital.Desktop\AllianceCapital.Desktop.csproj -c Release -r win-x64 -p:AllianceDemo=true --artifacts-path $testOut
if ($LASTEXITCODE -ne 0) { throw "Échec de la compilation TEST." }
$testExe = Join-Path $testOut "bin\AllianceCapital.Desktop\release_win-x64\AllianceCapital.Desktop.exe"
Start-Process -FilePath $testExe
```

Le premier lancement propose de créer vos comptes sur une base vide ou d’utiliser les exemples fictifs. La base TEST se trouve dans
`%LOCALAPPDATA%\AllianceCapital-V1-DOCUMENTS-TEST\alliancecapital.db`.
Les comptes de la base fictive neuve sont `admin` / `Test-Admin-2027!` et
`standard` / `Test-Standard-2027!`. Les lancements suivants conservent les données TEST.

Pour recréer la démonstration, fermez l'instance TEST puis exécutez
`Start-Process -FilePath $testExe -ArgumentList '--reset-demo'`.
Après confirmation, l'ancienne base TEST et ses documents sont archivés dans un
sous-dossier `archive-*` du profil TEST.

Pour ouvrir la création des comptes sur une base TEST vide, fermez l’instance TEST puis
exécutez `Start-Process -FilePath $testExe -ArgumentList '--init-demo'`. Si un profil TEST
existe déjà, il est archivé après confirmation.
