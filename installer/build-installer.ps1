<#
.SYNOPSIS
  Publishes PDF Scanner and compiles the Inno Setup installer.

.DESCRIPTION
  1. dotnet publish (framework-dependent, win-x64) -> ..\publish
  2. ISCC.exe PdfScanner.iss                        -> ..\dist\PDFScannerSetup.exe

  The installer version is read from the .csproj so it never drifts from the
  app's own AssemblyVersion.

.PARAMETER SelfContained
  Publish a self-contained build instead (bundles the .NET runtime, ~150 MB+
  larger, no prerequisite check needed). Off by default.
#>
[CmdletBinding()]
param(
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root 'src\PdfScanner\PdfScanner.csproj'
$publishDir = Join-Path $root 'publish'
$distDir = Join-Path $root 'dist'
$iss = Join-Path $PSScriptRoot 'PdfScanner.iss'

# --- resolve dotnet & ISCC -------------------------------------------------
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
if (-not (Test-Path $dotnet)) { throw "dotnet.exe not found. Install the .NET 8 SDK." }

$iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty Source
if (-not $iscc) {
    $candidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    )
    $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) {
    throw "ISCC.exe (Inno Setup 6 compiler) not found. Install it: winget install JRSoftware.InnoSetup"
}

# --- read the app version from the csproj ----------------------------------
[xml]$proj = Get-Content $csproj
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { $version = '1.0.0' }
Write-Host "App version: $version" -ForegroundColor Cyan

# --- publish -----------------------------------------------------------
Write-Host "Publishing ($(if ($SelfContained) {'self-contained'} else {'framework-dependent'}))..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

$publishArgs = @(
    'publish', $csproj,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', $(if ($SelfContained) { 'true' } else { 'false' }),
    '-o', $publishDir,
    '-p:PublishReadyToRun=false'
)
& $dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

# --- compile the installer -----------------------------------------------
Write-Host "Compiling installer..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

# ISCC's final EndUpdateResource step (stamping the icon/version into Setup.exe)
# occasionally loses a race with on-access antivirus scanning -> "error 110".
# It always succeeds on retry, so retry a few times.
$compiled = $false
for ($attempt = 1; $attempt -le 4; $attempt++) {
    & $iscc "/DMyAppVersion=$version" $iss
    if ($LASTEXITCODE -eq 0) { $compiled = $true; break }
    Write-Host "ISCC attempt $attempt failed (exit $LASTEXITCODE) - retrying..." -ForegroundColor Yellow
    Start-Sleep -Seconds 5
}
if (-not $compiled) { throw "ISCC failed after 4 attempts." }

$setup = Join-Path $distDir 'PDFScannerSetup.exe'
if (Test-Path $setup) {
    $size = (Get-Item $setup).Length / 1MB
    Write-Host ("Done: {0}  ({1:N1} MB)" -f $setup, $size) -ForegroundColor Green
} else {
    throw "Expected output not found: $setup"
}
