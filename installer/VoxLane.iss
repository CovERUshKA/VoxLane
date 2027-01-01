; Standard Inno Setup wizard. Build with ../Build-Setup.ps1.
[Setup]
AppId={{F960BE8F-201E-4800-B732-9AFDDB27040A}
AppName=VoxLane
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppPublisher=CovERUshKA
AppPublisherURL=https://github.com/CovERUshKA/VoxLane
AppSupportURL=https://github.com/CovERUshKA/VoxLane/issues
DefaultDirName={localappdata}\Programs\VoxLane Desktop
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
AllowNetworkDrive=no
AllowRootDirectory=no
RestartApplications=no
UninstallDisplayIcon={app}\VoxLane.exe
SetupIconFile=..\VoxLane\VoxLane.ico
OutputBaseFilename=VoxLane-Setup
Compression=lzma2/normal
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "ptBR"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "zhCN"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "VoxLane.exe"

[Icons]
Name: "{userprograms}\VoxLane"; Filename: "{app}\VoxLane.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\VoxLane"; Filename: "{app}\VoxLane.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\VoxLane.exe"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,VoxLane}"; Flags: nowait postinstall skipifsilent

[CustomMessages]
en.Legacy=The folder %1 is reserved for the MSI edition. If installed, update it from the app or uninstall it first. Choose a different folder.
ru.Legacy=Папка %1 зарезервирована для MSI. Если эта версия VoxLane установлена, обновите её из приложения или удалите перед переходом на новый установщик. Выберите другую папку.
de.Legacy=Dieser Ordner ist für die MSI-Version von VoxLane reserviert. Aktualisieren Sie diese über die App oder deinstallieren Sie sie und wählen Sie einen anderen Ordner.
fr.Legacy=Ce dossier est réservé à la version MSI de VoxLane. Mettez-la à jour depuis l’application ou désinstallez-la et choisissez un autre dossier.
es.Legacy=Esta carpeta está reservada para la versión MSI de VoxLane. Actualícela desde la aplicación o desinstálela y elija otra carpeta.
ptBR.Legacy=Esta pasta está reservada para a versão MSI do VoxLane. Atualize pelo aplicativo ou desinstale essa versão e escolha outra pasta.
uk.Legacy=Цю папку зарезервовано для версії VoxLane з MSI. Оновіть її в програмі або видаліть і виберіть іншу папку.
ja.Legacy=このフォルダーは VoxLane の MSI 版専用です。アプリから更新するか、MSI 版をアンインストールし、別のフォルダーを選択してください。
ko.Legacy=이 폴더는 VoxLane MSI 버전 전용입니다. 앱에서 업데이트하거나 MSI 버전을 제거한 후 다른 폴더를 선택하세요.
zhCN.Legacy=此文件夹为 VoxLane 的 MSI 版保留。请在应用内更新，或卸载 MSI 版后选择其他文件夹。

[Code]
// UpdateInstaller.Managed reserves this path for Windows Installer.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if (CompareText(RemoveBackslashUnlessRoot(ExpandFileName(WizardDirValue)),
                  ExpandConstant('{localappdata}\Programs\VoxLane')) = 0) or
     RegValueExists(HKCU, 'Software\CovERUshKA\Installer\VoxLane', 'ProductCode') then
    Result := FmtMessage(CustomMessage('Legacy'), [ExpandConstant('{localappdata}\Programs\VoxLane')]);
end;

// Remove only the startup command pointing at this particular copy.
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Key, Command: String;
begin
  if Step <> usPostUninstall then Exit;
  Key := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if RegQueryStringValue(HKCU, Key, 'VoxLane', Command) and
     (CompareText(Command, ExpandConstant('"{app}\VoxLane.exe" --tray')) = 0) then
    RegDeleteValue(HKCU, Key, 'VoxLane');
end;
