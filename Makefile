# PDF Scanner - build & packaging
#
#   make package    build the installer, then package source + binary (default)
#   make installer  publish the app and compile dist/PDFScannerSetup.exe
#   make source     package the source only   -> release/PDF-Scanner-<ver>-src.zip
#   make binary     package dist/ only        -> release/PDF-Scanner-<ver>-setup.zip
#   make clean      remove all generated output (bin, obj, publish, dist, release)
#
# The source archive leaves out build output, installer output, IDE/tool state
# and scratch files (same rules as .gitignore). The version comes from
# src/PdfScanner/PdfScanner.csproj.
#
# Requires: GNU make, Windows PowerShell, the .NET 8 SDK and Inno Setup 6.
# The real work is done by the scripts in installer/ so the recipes stay
# shell-neutral (they work whether make runs them through cmd.exe or sh).

POWERSHELL := powershell -NoProfile -ExecutionPolicy Bypass
PACKAGE    := $(POWERSHELL) -File installer/package.ps1

.PHONY: all package installer source binary clean help

all: package

## Build the installer first, then package both archives from it.
package: installer
	$(PACKAGE) -Part All

installer:
	$(POWERSHELL) -File installer/build-installer.ps1

source:
	$(PACKAGE) -Part Source

## Packages whatever is in dist/ now (fails if it is missing or out of date).
binary:
	$(PACKAGE) -Part Binary

clean:
	$(POWERSHELL) -Command "Remove-Item -Recurse -Force -ErrorAction SilentlyContinue release, publish, dist, src/PdfScanner/bin, src/PdfScanner/obj; exit 0"

help:
	@echo make package   - build installer, then package source + binary (default)
	@echo make installer - publish + compile dist/PDFScannerSetup.exe
	@echo make source    - release/PDF-Scanner-VERSION-src.zip
	@echo make binary    - release/PDF-Scanner-VERSION-setup.zip
	@echo make clean     - remove bin, obj, publish, dist, release
