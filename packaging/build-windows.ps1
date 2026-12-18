param(
    [string]$Configuration = "Release",
    [switch]$SelfContained = $true,
    [switch]$SkipRestore = $false
)

$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$OutDir = Join-Path $Root "dist\win-x64"
$InstallerOut = Join-Path $Root "dist\win-x64-installer"
$PayloadZip = Join-Path $Root "dist\win-x64-payload.zip"

if (Test-Path $OutDir) { Remove-Item -Recurse -Force $OutDir }
if (Test-Path $InstallerOut) { Remove-Item -Recurse -Force $InstallerOut }
if (Test-Path $PayloadZip) { Remove-Item -Force $PayloadZip }
New-Item -ItemType Directory -Force -Path $OutDir, $InstallerOut | Out-Null

$scFlag = if ($SelfContained) { "true" } else { "false" }
$restoreFlag = if ($SkipRestore) { "--no-restore" } else { "--verbosity:minimal" }

Write-Host "Publishing OpenCraft Studio Desktop (win-x64, self-contained=$scFlag)..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "src\OpenCraft.Desktop\OpenCraft.Desktop.csproj") `
    $restoreFlag --disable-build-servers -m:1 `
    -c $Configuration -r win-x64 --self-contained $scFlag `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -o $OutDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Publishing OpenCraft CLI (win-x64, self-contained=$scFlag)..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "src\OpenCraft.Cli\OpenCraft.Cli.csproj") `
    $restoreFlag --disable-build-servers -m:1 `
    -c $Configuration -r win-x64 --self-contained $scFlag `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -o $OutDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $Root "LICENSE") (Join-Path $OutDir "LICENSE") -Force
Copy-Item (Join-Path $Root "README.md") (Join-Path $OutDir "README.md") -Force
Get-ChildItem $OutDir -Recurse -Filter "*.pdb" | Remove-Item -Force

$PrevAppData = $env:APPDATA
$TmpAppData = Join-Path $Root "dist\_setup_tmp"
New-Item -ItemType Directory -Force -Path $TmpAppData | Out-Null
$env:APPDATA = $TmpAppData

Write-Host "Populating full Presets directory (LUTs .cube, TextTemplates, Transitions .sksl, OFL Fonts)..." -ForegroundColor Cyan
& (Join-Path $OutDir "opencraft-cli.exe") init-workspace --presets-dir (Join-Path $OutDir "Presets") --drafts-dir (Join-Path $TmpAppData "Drafts") --config-dir $TmpAppData
if ($LASTEXITCODE -ne 0) { $env:APPDATA = $PrevAppData; exit $LASTEXITCODE }

Write-Host "Packing OpenCraftPayload.zip for Windows Setup Installer..." -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($OutDir, $PayloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "Publishing standalone Windows Installer (OpenCraftStudio-Setup.exe)..." -ForegroundColor Cyan
dotnet publish (Join-Path $Root "src\OpenCraft.Installer\OpenCraft.Installer.csproj") `
    $restoreFlag --disable-build-servers -m:1 `
    -c $Configuration -r win-x64 --self-contained $scFlag `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
    -o $InstallerOut
$instExit = $LASTEXITCODE
$env:APPDATA = $PrevAppData
if (Test-Path $TmpAppData) { Remove-Item -Recurse -Force $TmpAppData }
if ($instExit -ne 0) { exit $instExit }

Get-ChildItem $InstallerOut -Recurse -Filter "*.pdb" | Remove-Item -Force

Write-Host "Windows build ready in: $OutDir" -ForegroundColor Green
Write-Host "  Portable  : $OutDir\OpenCraftStudio.exe"
Write-Host "  Installer : $InstallerOut\OpenCraftStudio-Setup.exe"
