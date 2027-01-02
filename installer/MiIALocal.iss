; Compilar con Inno Setup 7. El modelo y los motores se descargan desde la app.
#ifndef AppSource
  #error AppSource debe apuntar a la publicación win-x64 autocontenida
#endif
#ifndef SetupOutput
  #define SetupOutput "..\artifacts"
#endif
#ifndef AppVersionText
  #define AppVersionText "0.5.58-dev"
#endif
[Setup]
#ifdef ForjaAMD
AppId={{038317EC-06EC-4CE2-B10C-D658C752BD63}
AppName=Forja 50 AMD
DefaultGroupName=Forja 50 AMD
OutputBaseFilename=Forja-50-AMD-{#AppVersionText}-Setup
UninstallDisplayIcon={app}\Forja 50 AMD.exe
#else
AppId={{9AD610A8-C95C-460B-B5BD-2F45CC736DC0}
AppName=Forja 50
DefaultGroupName=Forja 50
OutputBaseFilename=Forja-50-{#AppVersionText}-Setup
UninstallDisplayIcon={app}\Forja 50.exe
#endif
AppVersion={#AppVersionText}
AppPublisher=Forja 50
DefaultDirName={code:DefaultInstallDir}
UsePreviousAppDir=no
UsePreviousGroup=no
UsePreviousTasks=no
DisableWelcomePage=yes
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#SetupOutput}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
SetupLogging=yes
SetupIconFile=..\src\MiIALocal.Desktop\Assets\app.ico
[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"
[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Excludes: "portable.flag,datos\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifdef ForjaAMD
[Icons]
Name: "{group}\Forja 50 AMD"; Filename: "{app}\Forja 50 AMD.exe"
Name: "{autodesktop}\Forja 50 AMD"; Filename: "{app}\Forja 50 AMD.exe"; Check: CreateDesktopShortcut
[Run]
Filename: "{app}\Forja 50 AMD.exe"; Flags: nowait; Check: LaunchAfterInstall
#else
[InstallDelete]
; Previous executable name is removed only within the selected app directory.
Type: files; Name: "{app}\Mi IA Local.exe"
Type: files; Name: "{app}\Mi IA Local.dll"
Type: files; Name: "{app}\Mi IA Local.deps.json"
Type: files; Name: "{app}\Mi IA Local.runtimeconfig.json"
Type: files; Name: "{userprograms}\Mi IA Local\Mi IA Local.lnk"
Type: dirifempty; Name: "{userprograms}\Mi IA Local"
Type: files; Name: "{autodesktop}\Mi IA Local.lnk"
[Icons]
Name: "{group}\Forja 50"; Filename: "{app}\Forja 50.exe"
Name: "{autodesktop}\Forja 50"; Filename: "{app}\Forja 50.exe"; Check: CreateDesktopShortcut
[Run]
Filename: "{app}\Forja 50.exe"; Flags: nowait; Check: LaunchAfterInstall
#endif
; La limpieza siempre es optativa. La desinstalación silenciosa conserva los datos.
[Code]
var
  CleanupRequested: Boolean;
  DesktopShortcutCheck: TNewCheckBox;
  LaunchCheck: TNewCheckBox;
  DownloadHint: TNewStaticText;
  PreviousInstallDir: String;
  AppUpdate: Boolean;

function OpenProcess(Access: LongWord; Inherit: Boolean; ProcessId: LongWord): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Timeout: LongWord): LongWord;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function InitializeSetup: Boolean;
var
  ParentId: Integer;
  Parent: THandle;
begin
  Result := True;
  ParentId := StrToIntDef(ExpandConstant('{param:FORJAUPDATE|0}'), 0);
  AppUpdate := WizardSilent and (ParentId > 0);
  if not AppUpdate then Exit;
  { Only wait for the instance that requested this update. Never close other apps. }
  Parent := OpenProcess($00100000, False, ParentId);
  if Parent <> 0 then
  begin
    Result := WaitForSingleObject(Parent, 30000) = 0;
    CloseHandle(Parent);
  end;
end;

function RegisteredInstallDir: String;
begin
  Result := '';
#ifdef ForjaAMD
  RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{038317EC-06EC-4CE2-B10C-D658C752BD63}_is1', 'InstallLocation', Result);
#else
  RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{9AD610A8-C95C-460B-B5BD-2F45CC736DC0}_is1', 'InstallLocation', Result);
#endif
end;

function IsLegacyDefault(Dir: String): Boolean;
begin
#ifdef ForjaAMD
  Result := False;
#else
  Result := CompareText(RemoveBackslashUnlessRoot(Dir), ExpandConstant('{localappdata}\Programs\Mi IA Local')) = 0;
#endif
end;

function DefaultInstallDir(Param: String): String;
var
  Previous: String;
begin
  Previous := RegisteredInstallDir;
#ifdef ForjaAMD
  Result := ExpandConstant('{localappdata}\Programs\Forja 50 AMD');
#else
  Result := ExpandConstant('{localappdata}\Programs\Forja 50');
#endif
  { Preserve custom locations; the old default is the one being renamed. }
  if (Previous <> '') and not IsLegacyDefault(Previous) then Result := Previous;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
#ifdef ForjaAMD
  if FileExists(AddBackslash(WizardDirValue) + 'Forja 50.exe') or FileExists(AddBackslash(WizardDirValue) + 'Mi IA Local.exe') then
#else
  if FileExists(AddBackslash(WizardDirValue) + 'Forja 50 AMD.exe') then
#endif
    Result := 'Elegí una carpeta distinta para cada edición de Forja.';
end;

procedure RegisterExtraCloseApplicationsResources;
begin
  if IsLegacyDefault(PreviousInstallDir) then
    RegisterExtraCloseApplicationsResource(AddBackslash(PreviousInstallDir) + 'Mi IA Local.exe');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Uninstaller: String;
  ExitCode: Integer;
begin
  if (CurStep = ssInstall) and IsLegacyDefault(PreviousInstallDir) and
    (CompareText(RemoveBackslashUnlessRoot(WizardDirValue), RemoveBackslashUnlessRoot(PreviousInstallDir)) <> 0) then
  begin
    { Restart Manager has already dealt with open program files. Silent uninstall
      preserves model data and removes only files tracked by the old installer. }
    Uninstaller := AddBackslash(PreviousInstallDir) + 'unins000.exe';
    if not FileExists(Uninstaller) then
      RaiseException('No se encontró el desinstalador anterior. Desinstalá la versión anterior conservando sus datos y volvé a instalar Forja 50.');
    if not Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', PreviousInstallDir, SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      RaiseException('No se pudo actualizar la carpeta anterior. Cerrá Forja 50 y volvé a intentar.');
    if ExitCode <> 0 then RaiseException('La versión anterior no pudo retirarse. Sus datos se conservaron.');
  end;
end;

procedure InitializeWizard;
begin
  PreviousInstallDir := RegisteredInstallDir;
  { Older in-app updaters pass /DIR with the old default explicitly. }
  if IsLegacyDefault(WizardDirValue) then
    WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\Forja 50');
  DesktopShortcutCheck := TNewCheckBox.Create(WizardForm);
  DesktopShortcutCheck.Parent := WizardForm.SelectDirPage;
  DesktopShortcutCheck.Left := WizardForm.DirEdit.Left;
  DesktopShortcutCheck.Top := WizardForm.DirEdit.Top + WizardForm.DirEdit.Height + ScaleY(24);
  DesktopShortcutCheck.Width := WizardForm.DirEdit.Width + WizardForm.DirBrowseButton.Width;
  DesktopShortcutCheck.Height := ScaleY(22);
  DesktopShortcutCheck.Caption := 'Crear un acceso directo en el escritorio';
  DesktopShortcutCheck.Checked := True;
  if AppUpdate then
#ifdef ForjaAMD
    DesktopShortcutCheck.Checked := FileExists(ExpandConstant('{autodesktop}\Forja 50 AMD.lnk'));
#else
    DesktopShortcutCheck.Checked := FileExists(ExpandConstant('{autodesktop}\Forja 50.lnk'));
#endif
  DesktopShortcutCheck.TabOrder := WizardForm.DirBrowseButton.TabOrder + 1;

  LaunchCheck := TNewCheckBox.Create(WizardForm);
  LaunchCheck.Parent := WizardForm.SelectDirPage;
  LaunchCheck.Left := DesktopShortcutCheck.Left;
  LaunchCheck.Top := DesktopShortcutCheck.Top + ScaleY(28);
  LaunchCheck.Width := DesktopShortcutCheck.Width;
  LaunchCheck.Height := ScaleY(22);
  LaunchCheck.Caption := 'Abrir Forja al terminar';
  LaunchCheck.Checked := True;
  LaunchCheck.TabOrder := DesktopShortcutCheck.TabOrder + 1;

  DownloadHint := TNewStaticText.Create(WizardForm);
  DownloadHint.Parent := WizardForm.SelectDirPage;
  DownloadHint.Left := DesktopShortcutCheck.Left;
  DownloadHint.Top := LaunchCheck.Top + ScaleY(32);
  DownloadHint.Width := DesktopShortcutCheck.Width;
  DownloadHint.Height := ScaleY(44);
  DownloadHint.WordWrap := True;
  DownloadHint.Caption := 'El modelo de IA se descarga después desde Forja. Podés elegir otra carpeta para guardarlo; no se descargará ni iniciará automáticamente.';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := PageID = wpSelectTasks;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  if CurPageID = wpSelectDir then
  begin
    if DesktopShortcutCheck.Checked then
      WizardSelectTasks('desktopicon')
    else
      WizardSelectTasks('!desktopicon');
  end;
  Result := True;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectDir then
  begin
#ifdef ForjaAMD
    WizardForm.PageNameLabel.Caption := 'Instalar Forja 50 AMD';
#else
    WizardForm.PageNameLabel.Caption := 'Instalar Forja 50';
#endif
    WizardForm.PageDescriptionLabel.Caption := 'Elegí la carpeta y las opciones de instalación.';
    WizardForm.SelectDirBrowseLabel.Caption := 'Podés cambiar la carpeta con Examinar. Cuando esté todo listo, pulsá Instalar.';
    WizardForm.NextButton.Caption := '&Instalar';
  end;
end;

function LaunchAfterInstall: Boolean;
begin
  Result := AppUpdate or ((not WizardSilent) and LaunchCheck.Checked);
end;

function CreateDesktopShortcut: Boolean;
begin
  if AppUpdate then Result := DesktopShortcutCheck.Checked
  else Result := WizardIsTaskSelected('desktopicon');
end;

function InitializeUninstall: Boolean;
begin
  Result := True;
  CleanupRequested := False;
#ifdef ForjaAMD
  if not UninstallSilent and DirExists(ExpandConstant('{localappdata}\Forja 50 AMD')) then
#else
  if not UninstallSilent and (DirExists(ExpandConstant('{localappdata}\Forja 50')) or
    DirExists(ExpandConstant('{localappdata}\MiIALocal'))) then
#endif
    CleanupRequested := MsgBox(
      '¿Querés eliminar también los datos descargados por Forja?' + #13#10#13#10 +
      'Se abrirá Administrar almacenamiento para elegir modelos, motores, caché, conversaciones y ajustes.' + #13#10 +
      'Los archivos importados y los repositorios están protegidos. Podés cerrar esa ventana para conservar los datos.' + #13#10#13#10 +
      'Si elegís No, se conservarán todos los datos de Forja.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  Executed: Boolean;
begin
  if (CurUninstallStep = usUninstall) and CleanupRequested then
  begin
#ifdef ForjaAMD
    Executed := Exec(ExpandConstant('{app}\Forja 50 AMD.exe'), '--uninstall-cleanup',
#else
    Executed := Exec(ExpandConstant('{app}\Forja 50.exe'), '--uninstall-cleanup',
#endif
      ExpandConstant('{app}'), SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode);
    if (not Executed) or (ResultCode <> 0) then
      MsgBox('No se pudo completar la limpieza. Si Forja sigue abierta, cerrala y usá Administrar almacenamiento antes de desinstalar. Los datos restantes se conservan.', mbInformation, MB_OK);
  end;
end;
