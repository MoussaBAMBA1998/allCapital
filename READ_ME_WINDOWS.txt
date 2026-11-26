ALLIANCECAPITAL V1 - WINDOWS SOURCE TRANSFER

This ZIP contains source, tests, migrations, official logo, installer configuration,
and the script BUILD_WINDOWS.ps1. No built installer or test/user database is included.
The installer configuration and script have NOT been executed on Windows 11.

Requirements: Windows 11 x64, .NET SDK 10.0.403 (per global.json), Python 3,
Inno Setup 6.3 or later, access to NuGet, and at least 500 MB free on the temp
and destination drives. More space may be needed during restore and compression.
The build is not an offline or fully reproducible build: NuGet restore is required.

Extract the ZIP to an empty folder. Open PowerShell in the extracted AllianceCapital
folder and run:

  powershell -ExecutionPolicy Bypass -File .\BUILD_WINDOWS.ps1

By default the candidate installer is written under Documents\AllianceCapital-Delivery.
To choose another local persistent folder and the Inno compiler location:

  powershell -ExecutionPolicy Bypass -File .\BUILD_WINDOWS.ps1 -OutputDirectory 'D:\AllianceCapital-Delivery' -InnoCompiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'

The script refuses to overwrite an existing candidate installer, runs the complete
solution tests, publishes a self-contained Windows x64 application, checks required
files, and invokes Inno Setup. It prints the actual file path, size and SHA-256 only
if successful. It does not run the installer or remove existing user data. The script
is unverified on Windows; if any command fails, retain its output and stop.

See docs\WINDOWS_DELIVERY_PREPARATION.md for the qualification checklist and
limitations; docs\V1_SOURCE_CLEANUP_AUDIT.md is the latest security/source audit.
The original logo is included both as the exact source asset in src and, with its
supplied filename, in reference\alliance_capital.png. Backup/restore code remains
experimental and disconnected; it must not be activated. The resulting installer
is a CANDIDATE until Windows tests (including preservation) have actually passed.
