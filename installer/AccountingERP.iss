; Inno Setup 6 script for AccountingERP.
; ASCII only on purpose: Inno reads a script without a UTF-8 BOM as ANSI, so every Persian text lives in Persian.isl.
; Built by CI:  ISCC /DAppVersion=0.2.0 [/DHaveX86=1] installer\AccountingERP.iss
; Needs ..\publish\win-x64 (and ..\publish\win-x86 when HaveX86 is defined), both produced by "dotnet publish".

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define AppName "AccountingERP"
#define AppExe "AccountingERP.exe"

[Setup]
AppId={{046E3413-0DCF-42FD-BE0E-7F07BD6E2AAC}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=AccountingERP-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
SetupLogging=yes
UninstallDisplayIcon={app}\{#AppExe}
CloseApplications=yes
RestartApplications=no
; Per-user install by default (no administrator rights needed); /ALLUSERS on the command line installs for everybody.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
; Windows 7 with Service Pack 1 (6.1.7601) or newer. .NET 10 officially supports Windows 10 and 11 only, but version 0.1.0
; was seen running on a Windows 7 computer, so older systems get a warning instead of being blocked.
MinVersion=6.1.7601
ArchitecturesInstallIn64BitMode=x64compatible
; Without the 32-bit build the installer refuses 32-bit Windows instead of installing something that cannot start.
#ifndef HaveX86
ArchitecturesAllowed=x64compatible
#endif

[Languages]
Name: "fa"; MessagesFile: "compiler:Default.isl,Persian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; The matching build is installed: 64-bit Windows gets win-x64, 32-bit Windows gets win-x86.
#ifdef HaveX86
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Excludes: "START-HERE-FA.txt"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: Is64BitInstallMode
Source: "..\publish\win-x86\*"; DestDir: "{app}"; Excludes: "START-HERE-FA.txt"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: not Is64BitInstallMode
#else
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Excludes: "START-HERE-FA.txt"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif

[Icons]
Name: "{group}\{cm:ShortcutName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{cm:ShortcutName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
{ Total physical memory and core count, shown to the person installing. They are information only: the program measures the
  machine itself every time it starts, which stays right when memory is added or the data is moved to another computer. }
type
  TMemoryStatusEx = record
    dwLength: Cardinal;
    dwMemoryLoad: Cardinal;
    ullTotalPhys: Int64;
    ullAvailPhys: Int64;
    ullTotalPageFile: Int64;
    ullAvailPageFile: Int64;
    ullTotalVirtual: Int64;
    ullAvailVirtual: Int64;
    ullAvailExtendedVirtual: Int64;
  end;

function GlobalMemoryStatusEx(var Buffer: TMemoryStatusEx): Integer;
  external 'GlobalMemoryStatusEx@kernel32.dll stdcall';

function TotalMemoryMb(): Int64;
var
  Status: TMemoryStatusEx;
begin
  Result := 0;
  try
    Status.dwLength := 64;
    if GlobalMemoryStatusEx(Status) <> 0 then
      Result := Status.ullTotalPhys div 1048576;
  except
    Result := 0;
  end;
end;

function ProcessorCount(): Integer;
begin
  Result := StrToIntDef(GetEnv('NUMBER_OF_PROCESSORS'), 0);
end;

function InitializeSetup(): Boolean;
var
  MemoryMb: Int64;
  Version: TWindowsVersion;
begin
  Result := True;
  GetWindowsVersionEx(Version);
  if Version.Major < 10 then
    SuppressibleMsgBox(CustomMessage('OldWindowsNote'), mbInformation, MB_OK, IDOK);
  MemoryMb := TotalMemoryMb();
  if (MemoryMb > 0) and (MemoryMb < 1536) then
    SuppressibleMsgBox(FmtMessage(CustomMessage('LowMemoryWarning'), [IntToStr(MemoryMb)]), mbInformation, MB_OK, IDOK);
end;

procedure InitializeWizard();
var
  MemoryMb: Int64;
begin
  MemoryMb := TotalMemoryMb();
  if MemoryMb > 0 then
    WizardForm.WelcomeLabel2.Caption := WizardForm.WelcomeLabel2.Caption + #13#10#13#10 +
      FmtMessage(CustomMessage('HardwareLine'), [IntToStr((MemoryMb + 512) div 1024), IntToStr(ProcessorCount())]);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    SuppressibleMsgBox(CustomMessage('KeptDataNote'), mbInformation, MB_OK, IDOK);
end;
