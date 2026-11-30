; Quotations Server — installs the central Quotation Server as a Windows Service (files, folders and the service
; keep the TSQuotation names, so an update finds the same database, settings and service; the installer files are
; named Quotation-…).
; Build: ISCC.exe /DAppVersion=0.9.0 TSQuotationServer.iss   (after installer\publish.ps1)
#ifndef AppVersion
  #define AppVersion "0.9.0"
#endif
#define ServiceName "TSQuotationServer"

[Setup]
AppId={{7C1B1E7A-5D41-4B2E-9C11-2D5A1F0E0A01}
AppName=Quotations Server
AppVersion={#AppVersion}
AppPublisher=Mohamed
DefaultDirName={autopf}\TSQuotation\Server
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\publish\installers
OutputBaseFilename=QuotationServer-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\Quotation.Desktop\Assets\app.ico
UninstallDisplayIcon={app}\TSQuotation.Server.exe
UninstallDisplayName=Quotations Server

[Files]
Source: "..\publish\server\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion; Excludes: "appsettings.json"
; Keep an existing configuration on upgrade.
Source: "..\publish\server\appsettings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "..\publish\simulator\TallySimulator.exe"; DestDir: "{app}\tools"; Flags: ignoreversion
Source: "..\docs\SETUP.md"; DestDir: "{app}"; Flags: ignoreversion isreadme
; The client installer of the same version: client PCs download it from the server and update themselves.
Source: "..\publish\installers\Quotation-Setup-{#AppVersion}.exe"; DestDir: "{app}\client"; DestName: "Quotation-Setup.exe"; Flags: ignoreversion
; Round 44 (MU-1): the Mac app of the same version (only when it was built with the Mac app): Macs update themselves too.
Source: "..\mac-update\Quotations-mac-arm64.zip"; DestDir: "{app}\client"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\mac-update\Quotations-mac-x64.zip"; DestDir: "{app}\client"; Flags: ignoreversion skipifsourcedoesntexist

[InstallDelete]
; The client installer had the old name before; only the new "Quotation-Setup.exe" is handed out now.
Type: files; Name: "{app}\client\TSQuotation-Setup.exe"
; MU-1: an older Mac app is never handed out with a newer version number (a build without the Mac app carries none).
Type: files; Name: "{app}\client\Quotations-mac-arm64.zip"
Type: files; Name: "{app}\client\Quotations-mac-x64.zip"

[Dirs]
; Database, PDFs, logs and backups. Never removed on uninstall.
Name: "{commonappdata}\TSQuotation"; Permissions: system-full admins-full; Flags: uninsneveruninstall

[Run]
Filename: "{sys}\sc.exe"; Parameters: "create {#ServiceName} binPath= ""{app}\TSQuotation.Server.exe"" start= delayed-auto DisplayName= ""Quotations Server"""; Flags: runhidden waituntilterminated; Check: not ServiceExists
; The name shown in Windows Services (also for a service created under the old name).
Filename: "{sys}\sc.exe"; Parameters: "config {#ServiceName} DisplayName= ""Quotations Server"""; Flags: runhidden waituntilterminated
; An existing service may have been set to Manual (e.g. while troubleshooting): always start with Windows again.
Filename: "{sys}\sc.exe"; Parameters: "config {#ServiceName} start= delayed-auto"; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "description {#ServiceName} ""Central quotation server (TallyPrime integration, numbering, PDF, AI, Gmail)"""; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "failure {#ServiceName} reset= 86400 actions= restart/60000/restart/60000/restart/60000"; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""TS Quotation Server"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Quotations Server"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Quotations Server"" dir=in action=allow protocol=TCP localport=5080 profile=domain,private"; Flags: runhidden waituntilterminated
; Phones and Macs find this PC by its name: a small question on UDP 5080 that the server answers
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Quotations Server finder"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Quotations Server finder"" dir=in action=allow protocol=UDP localport=5080 profile=domain,private"; Flags: runhidden waituntilterminated
Filename: "{sys}\sc.exe"; Parameters: "start {#ServiceName}"; Flags: runhidden waituntilterminated; StatusMsg: "Starting the Quotation Server…"

[UninstallDelete]
Type: files; Name: "{app}\client\version.txt"
Type: files; Name: "{app}\client\Quotations-mac-*.zip"

[UninstallRun]
Filename: "{sys}\sc.exe"; Parameters: "stop {#ServiceName}"; Flags: runhidden waituntilterminated; RunOnceId: "StopService"
Filename: "{sys}\sc.exe"; Parameters: "delete {#ServiceName}"; Flags: runhidden waituntilterminated; RunOnceId: "DeleteService"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Quotations Server"""; Flags: runhidden waituntilterminated; RunOnceId: "DeleteFirewall"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""TS Quotation Server"""; Flags: runhidden waituntilterminated; RunOnceId: "DeleteOldFirewall"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Quotations Server finder"""; Flags: runhidden waituntilterminated; RunOnceId: "DeleteFinderFirewall"

[Code]
function ServiceExists: Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\sc.exe'), 'query {#ServiceName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function ServiceStopped: Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'), '/C "' + ExpandConstant('{sys}\sc.exe') + ' query {#ServiceName} | find "STOPPED""', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode, Waited: Integer;
begin
  // Stop the running server so its files can be replaced during an upgrade. The server may need a while to
  // finish a request to Tally, so wait until Windows reports it stopped (up to a minute).
  if ServiceExists then
  begin
    Exec(ExpandConstant('{sys}\sc.exe'), 'stop {#ServiceName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Waited := 0;
    while (not ServiceStopped) and (Waited < 60000) do
    begin
      Sleep(1000);
      Waited := Waited + 1000;
    end;
  end;
  // A server still running (service stuck, or started by hand) and the Tally simulator would keep their files locked.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TSQuotation.Server.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TallySimulator.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(1500);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Client PCs compare this with their own version (automatic updates).
  if CurStep = ssPostInstall then
    SaveStringToFile(ExpandConstant('{app}\client\version.txt'), '{#AppVersion}', False);
end;
