# AllianceCapital V1: Windows 11 x64 build and candidate installer.
# Run from the extracted project: powershell -ExecutionPolicy Bypass -File .\BUILD_WINDOWS.ps1
# No application is installed and no existing installer or user data is deleted.
[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'AllianceCapital-Delivery'),
    [string]$InnoCompiler = (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$oldScratch = $env:ALLIANCE_SCRATCH
$root = $PSScriptRoot
Push-Location $root
try {
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'A 64-bit Windows 11 x64 machine is required.' }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET SDK 10.0.403 is required.' }
    if (-not (Get-Command python -ErrorAction SilentlyContinue)) { throw 'Python 3 is required for the publish preflight.' }
    if (-not (Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) { throw "Inno Setup compiler not found: $InnoCompiler" }
    $OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
    if (-not (Test-Path -LiteralPath $OutputDirectory)) { New-Item -ItemType Directory -Path $OutputDirectory -ErrorAction Stop | Out-Null }
    if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) { throw 'OutputDirectory must be a directory.' }
    $installer = Join-Path $OutputDirectory 'AllianceCapital-Gestion-1.0.0-win-x64-CANDIDATE.exe'
    if (Test-Path -LiteralPath $installer) { throw "Refusing to overwrite existing installer: $installer" }
    foreach ($path in @($OutputDirectory, [System.IO.Path]::GetTempPath())) {
        $driveRoot = [System.IO.Path]::GetPathRoot($path)
        try { $drive = [System.IO.DriveInfo]::new($driveRoot); $available = $drive.AvailableFreeSpace }
        catch { throw "Cannot check free disk space for $path. Use a local drive with at least 500 MB free." }
        if ($available -lt 500000000) { throw "At least 500 MB free is required on $driveRoot." }
    }
    $work = Join-Path ([System.IO.Path]::GetTempPath()) ('AllianceCapital-build-' + [guid]::NewGuid().ToString('N'))
    $publish = Join-Path $work 'publish'
    New-Item -ItemType Directory -Path $publish -ErrorAction Stop | Out-Null
    $env:ALLIANCE_SCRATCH = Join-Path $work 'work'
    Write-Host 'Checking SDK selected by global.json...'
    & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Compatible SDK unavailable; install SDK 10.0.403.' }
    Write-Host 'Building Release and running all solution tests...'
    & dotnet build AllianceCapital.sln -c Release -p:EnableWindowsTargeting=true -m:1 -nodeReuse:false -warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & dotnet test AllianceCapital.sln -c Release -p:EnableWindowsTargeting=true -m:1 -nodeReuse:false --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Test suite failed; no installer was generated.' }
    Write-Host 'Publishing self-contained Windows x64 application...'
    & dotnet publish src/AllianceCapital.Desktop/AllianceCapital.Desktop.csproj -c Release -r win-x64 --self-contained true -p:EnableWindowsTargeting=true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:AllianceDemo=false -o $publish -m:1 -nodeReuse:false -warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    & python packaging/verify_publish.py $publish
    if ($LASTEXITCODE -ne 0) { throw 'Static publish preflight failed.' }
    if (Test-Path -LiteralPath $installer) { throw 'Installer output appeared during the build; refusing to overwrite it.' }
    Write-Host 'Compiling candidate installer with Inno Setup...'
    & $InnoCompiler "/DPublishDir=$publish" "/DInstallerOutput=$OutputDirectory" 'packaging\AllianceCapital.iss'
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'Installer compilation failed.' }
    Write-Host 'Candidate installer created:'
    Get-Item -LiteralPath $installer | Select-Object FullName, Length | Format-List
    Get-FileHash -LiteralPath $installer -Algorithm SHA256 | Format-List
    Write-Host 'The installer is NOT certified: execute Windows installation, data-preservation, UI and workflow tests before distribution.'
    Write-Host "Temporary build files remain at: $work"
}
finally {
    $env:ALLIANCE_SCRATCH = $oldScratch
    Pop-Location
}
