# Blissful Plugin Build & Deploy Script
$ErrorActionPreference = "Stop"

Write-Host "===> Building Blissful (Release)..." -ForegroundColor Cyan
dotnet build --configuration Release

if ($LASTEXITCODE -ne 0) {
    Write-Host "===> Build failed with errors. Aborting copy." -ForegroundColor Red
    exit $LASTEXITCODE
}

# Locate the newest compiled Blissful.dll inside bin\Release
$latestDll = Get-ChildItem -Path "bin\Release" -Recurse -Filter "Blissful.dll" |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if (-not $latestDll) {
    Write-Host "===> Could not find Blissful.dll anywhere under bin\Release!" -ForegroundColor Red
    exit 1
}

$buildOutputDir = $latestDll.DirectoryName
$devPluginsDir = "$env:APPDATA\XIVLauncher\devplugins\Blissful"

Write-Host "===> Source folder:      $buildOutputDir" -ForegroundColor Yellow
Write-Host "===> Destination folder: $devPluginsDir" -ForegroundColor Yellow

# Create destination devplugins folder if it doesn't exist
if (-not (Test-Path -Path $devPluginsDir)) {
    New-Item -ItemType Directory -Force -Path $devPluginsDir | Out-Null
}

# Copy all compiled files (.dll, .json manifest, .pdb) to devplugins
Copy-Item -Path "$buildOutputDir\*" -Destination $devPluginsDir -Recurse -Force

# Verify the destination file timestamp
$copiedDll = Get-Item "$devPluginsDir\Blissful.dll"
Write-Host "===> Deployed Blissful.dll ($($copiedDll.LastWriteTime))" -ForegroundColor Green