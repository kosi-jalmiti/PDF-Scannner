# PDF Scanner

A small Windows desktop app that scans a document from the default (or a chosen)
scanner and saves it as a **searchable PDF** – the scanned page image with an
invisible, selectable/searchable OCR text layer on top. The ONLY App that can
scan an ID Card front and back on the same page. No need to manually crop and
edit

See [docs/overview.md](docs/overview.md) for a sketch of the window layout.

## Features

- Detects WIA scanners automatically and pre-selects the first one.
- Two ways to scan:
  - **Scan** – silent capture using the settings in the toolbar
    (colour mode, resolution, flatbed vs. document feeder, duplex, page size).
  - **Scan with Windows dialog…** – falls back to the built-in Windows
    "scan using…" dialog for drivers that behave better with their own UI.
- Multi‑page document feeder (ADF) support – keeps pulling pages until the
  feeder is empty.
- **Import images…** – add existing PNG/JPG/TIFF/BMP files (multi‑page TIFFs are
  split into pages).
- **Bind multiple PDFs together** – two ways, depending on what you need:
  - **Import PDF…** – rasterises the pages of one or more existing PDFs into the
    working page set, alongside freshly scanned pages, so they can be reordered,
    rotated, and (re‑)OCR'd together into one output file.
  - **File ▸ Combine PDF Files…** – a lossless merge of whole PDFs (their pages
    are copied through untouched, no re‑rendering or OCR) with a reorder step
    before saving. Use this to just staple finished PDFs together.
- Page management: reorder (buttons or drag), rotate, delete, preview.
- Save as:
  - **Searchable PDF** (default) – OCR via Tesseract, one invisible text layer
    per page.
  - **Image‑only PDF** – uncheck *Make searchable (run OCR)* for a fast
    image‑only file.
- OCR languages: English is bundled; more can be downloaded on demand from the
  `tessdata_fast` project (**Add language…**), e.g. `deu`, `fra`, `spa`,
  `chi_sim`.
- Optional automatic page‑orientation correction (Tesseract OSD).

## Install

Grab or build `dist\PDFScannerSetup.exe` (see [Installer](#installer) below)
and run it. It installs for the current user only — **no admin rights, no UAC
prompt** — into `%LOCALAPPDATA%\Programs\PDF Scanner`, adds a Start Menu
shortcut and an optional desktop shortcut, and registers a normal uninstaller
in "Apps & features". If the .NET 8 Desktop Runtime isn't already on the
machine, the installer detects that and offers to open the download page
before continuing.

## Requirements

- Windows 10 / 11 (x64).
- A scanner with a WIA driver (virtually all consumer scanners / multifunction
  printers). The **Windows Image Acquisition (WIA)** service must be running.
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
  to run a framework‑dependent build, or build a self‑contained copy (below).
- To build: the .NET 8 SDK.

## Build & run

```powershell
# from the repo root
dotnet build src/PdfScanner/PdfScanner.csproj -c Release
dotnet run   --project src/PdfScanner/PdfScanner.csproj -c Release
```

### Self‑contained single‑folder build (no runtime install needed)

```powershell
dotnet publish src/PdfScanner/PdfScanner.csproj -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=false -o publish
# run publish\PdfScanner.exe
```

The `tessdata\` folder (OCR models + `pdf.ttf`) is copied next to the executable
automatically. On first run those files are also copied to
`%LOCALAPPDATA%\PdfScanner\tessdata\`, which is where downloaded language packs
are stored.

## Installer

[`installer/PdfScanner.iss`](installer/PdfScanner.iss) is an
[Inno Setup](https://jrsoftware.org/isinfo.php) script that packages a
framework‑dependent publish of the app (~11 MB compressed; it relies on the
.NET 8 Desktop Runtime already being on the machine rather than bundling the
~150 MB runtime). Build it with:

```powershell
winget install JRSoftware.InnoSetup   # one-time, if not already installed
installer\build-installer.ps1         # publish + compile -> dist\PDFScannerSetup.exe
```

`build-installer.ps1` reads the version from `PdfScanner.csproj` so the
installer version never drifts from the app's. Pass `-SelfContained` to bundle
the .NET runtime instead (bigger download, works with zero prerequisites, no
runtime-check dialog).

Installer behaviour, if you're changing the script:
- **Per-user install only** (`PrivilegesRequired=lowest`, no overrides) so there
  is never a UAC prompt or an "all users vs. just me" dialog. Installs to
  `%LOCALAPPDATA%\Programs\PDF Scanner` with a per-user uninstaller.
- The `[Code]` section checks for `...\dotnet\shared\Microsoft.WindowsDesktop.App\8.*`
  before installing and offers to open the runtime download page if it's
  missing (only relevant for the framework-dependent build).
- `AppId` is a **fixed GUID** (`{9ED23F00-8405-4C20-82B2-B47FE8DB767C}`) so
  re-running the installer with a newer `Version` upgrades in place instead of
  creating a second Add/Remove Programs entry — keep it stable across releases.
- The x86 copies of Tesseract's native libraries (this app is x64-only) are
  excluded from the package to save space.

## Packaging a release

The [`Makefile`](Makefile) (GNU make; recipes call PowerShell, so it works from
any shell) builds the installer and then packages it:

```powershell
make package     # build dist\PDFScannerSetup.exe, then both archives (default)
make source      # release\PDF-Scanner-<version>-src.zip   – source only
make binary      # release\PDF-Scanner-<version>-setup.zip – installer + README + notices
make clean       # remove bin, obj, publish, dist, release
```

The source archive leaves out build output (`bin/`, `obj/`, `publish/`,
`dist/`, `release/`), IDE and tool state (`.vs/`, `.vscode/`, `.idea/`,
`.claude/`, `*.user`, `*.suo`) and scratch files (`*.log`, `*.tmp`, test PDFs).
`make binary` refuses to package a `dist\` installer whose version doesn't
match the project version. The logic lives in
[`installer/package.ps1`](installer/package.ps1).

## Command‑line helpers

The executable is a GUI app, but a few headless switches help with
troubleshooting (output is written to the parent console):

```powershell
PdfScanner.exe --list-scanners   # list the WIA scanners Windows can see
PdfScanner.exe --self-test       # OCR a test image, write a searchable + image PDF,
                                  # then re-import and merge them (exercises the binder too)
PdfScanner.exe --ui-shot out.png [--with-pages]   # render the main window to a PNG
PdfScanner.exe --help
```

## How it works

| Concern            | Implementation |
|--------------------|----------------|
| Scanning           | WIA automation layer (`wiaaut.dll`) via COM late binding – no interop assembly. All WIA calls run on a dedicated STA thread. |
| Image handling     | `System.Drawing` (Windows‑only) for re‑encoding, rotation, thumbnails, TIFF splitting. Pages are stored as PNG in a per‑run temp folder. |
| OCR + searchable PDF | [`Tesseract`](https://www.nuget.org/packages/Tesseract) 5.2 wrapper around libtesseract 5. `ResultRenderer.CreatePdfRenderer` writes the image + invisible text layer, using `pdf.ttf` for the glyphless font. |
| Image‑only PDF     | [`PdfSharp`](https://www.nuget.org/packages/PdfSharp) 6 – each page image embedded as JPEG (`DCTDecode`), page sized to pixels ÷ DPI. |
| Import PDF (rasterise) | [`Docnet.Core`](https://www.nuget.org/packages/Docnet.Core) (PDFium) renders each page to a bitmap at the chosen DPI so it can join the working page set. |
| Combine PDF Files (lossless) | `PdfSharp`'s `PdfReader.Open(..., Import)` copies pages from each input PDF into one output document untouched. |
| Language data      | `<lang>.traineddata` / `osd.traineddata` from `tessdata_fast`. |

## Project layout

```
src/PdfScanner/
  Program.cs                 entry point + headless switches
  app.manifest
  Assets/icon.ico             app / shortcut / installer icon
  App/                       Workspace (temp folder), ErrorBox, Diagnostics
  Scanning/                  WiaScanner (COM), ScanModels
  Imaging/                   ImageOps (System.Drawing helpers), PdfRasterizer (Docnet/PDFium)
  Ocr/                       TessdataManager (data files), OcrPdfBuilder (Tesseract)
  Pdf/                       ImagePdfWriter (PdfSharp, no OCR), PdfMerger (lossless combine)
  UI/                        MainForm, StaTask, LanguagePrompt, FileOrderDialog, SaveCompleteDialog
tessdata/                    eng.traineddata, osd.traineddata, pdf.ttf (bundled)
installer/                   PdfScanner.iss (Inno Setup script) + build-installer.ps1
```

## Notes & limitations

- Duplex and exact page‑size support depend on the scanner driver; unsupported
  settings are ignored rather than failing the scan.
- The "Scan with Windows dialog" path captures one page at a time.
- OCR speed is roughly 1–3 seconds per page at 300 dpi on a typical laptop.
- Tesseract's native libraries are 64‑bit only, so the app is x64‑only.
