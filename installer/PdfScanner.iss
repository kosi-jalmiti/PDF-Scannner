; PDF Scanner installer (Inno Setup 6).
;
; Build:
;   1. dotnet publish ..\src\PdfScanner\PdfScanner.csproj -c Release -r win-x64 ^
;        --self-contained false -o ..\publish
;   2. "C:\...\Inno Setup 6\ISCC.exe" PdfScanner.iss
;   Output: ..\dist\PDFScannerSetup.exe
;
; See build-installer.ps1 in this folder to do both steps in one go.

#define MyAppName "PDF Scanner"
; Overridable from the command line: ISCC /DMyAppVersion=1.2.3 PdfScanner.iss
; (build-installer.ps1 does this automatically, reading the .csproj version).
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppPublisher "PDF Scanner"
#define MyAppExeName "PdfScanner.exe"
#define MyAppURL "https://github.com/"
; Fixed GUID - keep this the same across versions so upgrades install in
; place instead of creating a second Add/Remove Programs entry.
; (doubled "{{" is Inno's escape for a literal "{" - see AppId below)
#define MyAppId "{{9ED23F00-8405-4C20-82B2-B47FE8DB767C}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Always a per-user install: no admin rights, no UAC prompt, no "all users vs
; me" dialog. Installs under %LOCALAPPDATA%\Programs and registers a per-user
; uninstaller. (Same model as VS Code's "User Installer".)
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=PDFScannerSetup
SetupIconFile=..\src\PdfScanner\Assets\icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
; Everything from the framework-dependent publish output, except the
; x86 native libraries (this app is x64-only) and debug symbols.
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "x86\*,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet8DesktopInstalled(): Boolean;
var
  FindRec: TFindRec;
  BasePath: String;
begin
  Result := False;
  BasePath := ExpandConstant('{commonpf64}') + '\dotnet\shared\Microsoft.WindowsDesktop.App';
  if DirExists(BasePath) then
  begin
    if FindFirst(BasePath + '\8.*', FindRec) then
    begin
      try
        Result := True;
      finally
        FindClose(FindRec);
      end;
    end;
  end;
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if not IsDotNet8DesktopInstalled() then
  begin
    if MsgBox(
      'PDF Scanner needs the .NET 8 Desktop Runtime (x64), which was not found on ' +
      'this computer.' + #13#10 + #13#10 +
      'Open the download page now? After installing it, run this setup again.' + #13#10 +
      '(Choose No to install PDF Scanner anyway - it will not start until the ' +
      'runtime is installed.)',
      mbConfirmation, MB_YESNO) = IDYES then
    begin
      ShellExec('open',
        'https://dotnet.microsoft.com/download/dotnet/8.0/runtime?cid=getdotnetcore&os=windows&arch=x64',
        '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
      Result := False;
    end;
  end;
end;
