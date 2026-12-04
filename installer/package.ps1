<#
.SYNOPSIS
  Packages PDF Scanner into release archives.

.DESCRIPTION
  Source : release\PDF-Scanner-<version>-src.zip
           The source tree only. Build output, installer output, IDE/tool state
           and scratch files are left out (the same rules as .gitignore).
  Binary : release\PDF-Scanner-<version>-setup.zip
           dist\PDFScannerSetup.exe + README.md + THIRD-PARTY-NOTICES.txt.
           Build the installer first (make installer / build-installer.ps1).

  Usually run through the Makefile:  make package | make source | make binary

.PARAMETER Part
  Source, Binary or All (default).
#>
[CmdletBinding()]
param(
    [ValidateSet('Source', 'Binary', 'All')]
    [string]$Part = 'All'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$releaseDir = Join-Path $root 'release'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

# --- version from the csproj (same source as build-installer.ps1) ----------
[xml]$proj = Get-Content (Join-Path $root 'src\PdfScanner\PdfScanner.csproj')
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { $version = '1.0.0' }
$baseName = "PDF-Scanner-$version"

# --- what is NOT source -----------------------------------------------------
# Folder names excluded wherever they appear.
$excludedDirsAnywhere = @('bin', 'obj', '.vs', '.idea', '.vscode', 'TestResults', '.claude', '.git')
# Top-level folders that hold generated output.
$excludedDirsTop = @('publish', 'dist', 'release')
# File name patterns.
$excludedFiles = @('*.user', '*.suo', '*.log', '*.tmp', '*.bak', '*~', 'Thumbs.db', '.DS_Store')

function Test-IsSource([string]$relative) {
    $parts = $relative -split '/'
    # @() matters: a one-element slice would otherwise unroll to a bare string,
    # and $dirs[0] would then be its first character.
    $dirs = @(if ($parts.Count -gt 1) { $parts[0..($parts.Count - 2)] })
    $name = $parts[-1]

    if ($dirs.Count -gt 0 -and $excludedDirsTop -contains $dirs[0]) { return $false }
    foreach ($d in $dirs) { if ($excludedDirsAnywhere -contains $d) { return $false } }
    foreach ($pattern in $excludedFiles) { if ($name -like $pattern) { return $false } }
    # Scratch / test PDFs; PDFs under docs/ are real documentation.
    if ($name -like '*.pdf' -and $dirs[0] -ne 'docs') { return $false }
    return $true
}

function New-Zip([string]$zipPath, [object[]]$entries) {
    # entries: @{ Path = <file on disk>; Name = <entry name, forward slashes> }
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($e in $entries) {
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $e.Path, $e.Name, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
    finally {
        $zip.Dispose()
    }
    $size = (Get-Item $zipPath).Length / 1MB
    Write-Host ("  {0}  ({1} files, {2:N1} MB)" -f $zipPath, $entries.Count, $size) -ForegroundColor Green
}

New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

# --- source archive ----------------------------------------------------------
if ($Part -in 'Source', 'All') {
    Write-Host "Packaging source $version..." -ForegroundColor Cyan
    $entries = foreach ($file in Get-ChildItem -Path $root -Recurse -File -Force) {
        $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
        if (Test-IsSource $relative) {
            @{ Path = $file.FullName; Name = "$baseName/$relative" }
        }
    }
    New-Zip (Join-Path $releaseDir "$baseName-src.zip") @($entries)
}

# --- binary archive ------------------------------------------------------------
if ($Part -in 'Binary', 'All') {
    Write-Host "Packaging binary $version..." -ForegroundColor Cyan
    $setup = Join-Path $root 'dist\PDFScannerSetup.exe'
    if (-not (Test-Path $setup)) {
        throw "dist\PDFScannerSetup.exe not found. Build it first: make installer"
    }

    # Refuse to ship an installer built from an older version number.
    $setupVersion = (Get-Item $setup).VersionInfo.ProductVersion
    if ($setupVersion -and -not $setupVersion.StartsWith($version)) {
        throw "dist\PDFScannerSetup.exe is version $setupVersion but the project is $version. Rebuild it: make installer"
    }

    $entries = @(
        @{ Path = $setup; Name = "$baseName/PDFScannerSetup.exe" }
        @{ Path = (Join-Path $root 'README.md'); Name = "$baseName/README.md" }
        @{ Path = (Join-Path $root 'THIRD-PARTY-NOTICES.txt'); Name = "$baseName/THIRD-PARTY-NOTICES.txt" }
    )
    New-Zip (Join-Path $releaseDir "$baseName-setup.zip") $entries
}
