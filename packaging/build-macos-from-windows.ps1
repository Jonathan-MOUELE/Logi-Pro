param(
    [string]$Arch = "osx-arm64", # osx-arm64 (Apple Silicon M1-M4) or osx-x64 (Intel Mac)
    [switch]$SkipRestore = $false
)

$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir = Join-Path $Root "dist\$Arch"
$AppBundle = Join-Path $DistDir "OpenCraft Studio.app"
$Contents = Join-Path $AppBundle "Contents"
$MacOsBin = Join-Path $Contents "MacOS"
$Resources = Join-Path $Contents "Resources"
$TempCli = Join-Path $DistDir "_cli_tmp"

if (Test-Path $AppBundle) { Remove-Item -Recurse -Force $AppBundle }
New-Item -ItemType Directory -Force -Path $MacOsBin, $Resources | Out-Null

$restoreFlag = if ($SkipRestore) { "--no-restore" } else { "--verbosity:minimal" }

Write-Host "Cross-publishing OpenCraft Studio for macOS ($Arch)..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "src\OpenCraft.Desktop\OpenCraft.Desktop.csproj") `
    $restoreFlag --disable-build-servers -m:1 `
    -c Release -r $Arch --self-contained true `
    -o $MacOsBin
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet publish (Join-Path $Root "src\OpenCraft.Cli\OpenCraft.Cli.csproj") `
    $restoreFlag --disable-build-servers -m:1 `
    -c Release -r $Arch --self-contained true `
    -p:PublishSingleFile=true `
    -o $TempCli
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $TempCli "opencraft-cli") (Join-Path $MacOsBin "opencraft-cli") -Force
Remove-Item -Recurse -Force $TempCli
Get-ChildItem $AppBundle -Recurse -Filter "*.pdb" | Remove-Item -Force

Copy-Item (Join-Path $Root "packaging\macos\Info.plist") (Join-Path $Contents "Info.plist") -Force

# Copy Assets/Previews & Presets inside Resources as well as MacOS so both bundle lookups succeed
$samplesSrc = Join-Path $MacOsBin "Assets\Previews"
if (Test-Path $samplesSrc) {
    $resSamples = Join-Path $Resources "Assets\Previews"
    New-Item -ItemType Directory -Force -Path $resSamples | Out-Null
    Copy-Item "$samplesSrc\*" $resSamples -Force
}

$winPresets = Join-Path $Root "dist\win-x64\Presets"
$macPresets = Join-Path $MacOsBin "Presets"
if (Test-Path $winPresets) {
    New-Item -ItemType Directory -Force -Path $macPresets | Out-Null
    Copy-Item "$winPresets\*" $macPresets -Recurse -Force
}

$presetsSrc = Join-Path $MacOsBin "Presets"
if (Test-Path $presetsSrc) {
    $resPresets = Join-Path $Resources "Presets"
    New-Item -ItemType Directory -Force -Path $resPresets | Out-Null
    Copy-Item "$presetsSrc\*" $resPresets -Recurse -Force
}

$launcherScript = @"
#!/bin/bash
DIR="`$(cd "`$(dirname "`$0")" && pwd)"
APP="`$DIR/OpenCraft Studio.app"
xattr -dr com.apple.quarantine "`$APP" 2>/dev/null || true
chmod +x "`$APP/Contents/MacOS/OpenCraftStudio" "`$APP/Contents/MacOS/opencraft-cli"
open "`$APP"
"@
[System.IO.File]::WriteAllText((Join-Path $DistDir "Lancer_OpenCraft_Mac.command"), ($launcherScript -replace "`r`n", "`n"))

$installMacScript = @"
#!/bin/bash
DIR="`$(cd "`$(dirname "`$0")" && pwd)"
SRC_APP="`$DIR/OpenCraft Studio.app"
DST_APP="/Applications/OpenCraft Studio.app"
rm -rf "`$DST_APP"
cp -R "`$SRC_APP" "`$DST_APP"
xattr -dr com.apple.quarantine "`$DST_APP" 2>/dev/null || true
chmod +x "`$DST_APP/Contents/MacOS/OpenCraftStudio" "`$DST_APP/Contents/MacOS/opencraft-cli"
"`$DST_APP/Contents/MacOS/opencraft-cli" init-workspace
open "`$DST_APP"
"@
[System.IO.File]::WriteAllText((Join-Path $DistDir "Installer_OpenCraft_Mac.command"), ($installMacScript -replace "`r`n", "`n"))

$uninstallMacScript = @"
#!/bin/bash
rm -rf "/Applications/OpenCraft Studio.app"
echo "OpenCraft Studio supprime de /Applications (vos projets Drafts sont conserves)."
"@
[System.IO.File]::WriteAllText((Join-Path $DistDir "Desinstaller_OpenCraft_Mac.command"), ($uninstallMacScript -replace "`r`n", "`n"))

Write-Host "macOS bundle ready: $AppBundle" -ForegroundColor Green
