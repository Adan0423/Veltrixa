; Veltrixa - Instalador para Windows x64.
; build_installer.ps1 proporciona PublishDir y la version del proyecto.

#define MyAppName "Veltrixa"
#ifndef MyAppVersion
  #error "Falta MyAppVersion. Ejecuta build_installer.ps1."
#endif
#define MyAppPublisher "Adan0423"
#define MyAppExeName "Veltrixa.exe"
#ifndef PublishDir
  #error "Ejecuta build_installer.ps1 o proporciona /DPublishDir=<carpeta publicada>."
#endif

[Setup]
; Se conserva el identificador para reconocer instalaciones anteriores.
AppId={{D37E88A1-8E24-4C21-99B7-1A86105D12F1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppVersion}
VersionInfoDescription=Instalador de Veltrixa
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputBaseFilename=Veltrixa_Setup_v{#MyAppVersion}_x64
OutputDir=dist
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=Assets\app_icon-v2.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
PrivilegesRequired=admin
WizardStyle=modern
CloseApplications=yes
RestartApplications=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\service\Manage-StandbyService.ps1"; Flags: dontcopy
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
function RunServiceManager(const ScriptPath, Action, ServicePath: String; var ResultCode: Integer): Boolean;
var
  Parameters: String;
begin
  ResultCode := -1;
  Parameters := '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ScriptPath + '" ' + Action;
  if ServicePath <> '' then
    Parameters := Parameters + ' -ServicePath "' + ServicePath + '"';
  Result := Exec(
    ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ScriptPath: String;
  ResultCode: Integer;
begin
  ExtractTemporaryFile('Manage-StandbyService.ps1');
  ScriptPath := ExpandConstant('{tmp}\Manage-StandbyService.ps1');
  if RunServiceManager(ScriptPath, 'Stop', '', ResultCode) then
    Result := ''
  else
    Result := 'No se pudo detener el servicio de memoria Standby antes de actualizar Veltrixa.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ScriptPath: String;
  ServicePath: String;
  ResultCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    ScriptPath := ExpandConstant('{app}\service\Manage-StandbyService.ps1');
    ServicePath := ExpandConstant('{app}\service\Veltrixa.StandbyService.exe');
    if not RunServiceManager(ScriptPath, 'Install', ServicePath, ResultCode) then
      RaiseException('No se pudo instalar o configurar el servicio Standby (código ' + IntToStr(ResultCode) + ').');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ScriptPath: String;
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    ScriptPath := ExpandConstant('{app}\service\Manage-StandbyService.ps1');
    if FileExists(ScriptPath) and not RunServiceManager(ScriptPath, 'Uninstall', '', ResultCode) then
      RaiseException('No se pudo detener y eliminar el servicio Standby (código ' + IntToStr(ResultCode) + ').');
  end;
end;
