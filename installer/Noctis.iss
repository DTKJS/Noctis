; Noctis Installer Script (Inno Setup 6.7+)
; Clean, zero-telemetry, per-user Windows x64 installer with optional full data cleanup on uninstall.

#define MyAppName "Noctis"
#define MyAppDisplayName "Noctis 翻译"
#define MyAppVersion "1.1.0"
#define MyAppExeName "Noctis.exe"

[Setup]
AppId={{B48C2E6F-9A7D-4E53-9F61-82C1D63B40A9}
AppName={#MyAppDisplayName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppDisplayName} {#MyAppVersion}
AppPublisher=Noctis
DefaultDirName={localappdata}\Programs\Noctis
DefaultGroupName={#MyAppDisplayName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=Noctis-Setup-{#MyAppVersion}
SetupIconFile=..\src\Noctis\Assets\noctis.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppDisplayName}
InfoBeforeFile=PRIVACY.txt
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dark
CloseApplications=yes
RestartApplications=no
AllowNoIcons=yes

[Languages]
Name: "zhcn"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=安装 — %1
UninstallAppTitle=卸载 %1
UninstallAppFullTitle=卸载 %1
ButtonBack=< 上一步(&B)
ButtonNext=下一步(&N) >
ButtonInstall=立即安装(&I)
ButtonFinish=完成(&F)
ButtonCancel=取消
ButtonYes=是(&Y)
ButtonNo=否(&N)
ButtonBrowse=浏览(&R)...
WelcomeLabel1=欢迎使用 [name] 安装向导
WelcomeLabel2=本程序将在您的电脑上安装 [name/ver]（极简暗黑桌面翻译器）。%n%n内置完整运行环境，无需额外安装 .NET，无需管理员权限。
WizardInfoBefore=隐私与数据安全说明
InfoBeforeLabel=安装前请阅读以下隐私与数据安全原则：
InfoBeforeClickLabel=阅读完成后，点击「下一步」继续安装。
WizardSelectDir=选择安装位置
SelectDirLabel3=安装程序将把 [name] 安装到以下文件夹：
SelectDirBrowseLabel=点击「下一步」继续，或点击「浏览」选择其他文件夹。
WizardSelectTasks=选择附加任务
SelectTasksLabel2=请选择安装 [name] 时希望执行的附加操作：
WizardReady=准备安装
ReadyLabel1=安装程序已准备好在您的电脑上安装 [name]。
ReadyLabel2a=点击「安装」开始，或点击「上一步」查看和修改设置。
WizardInstalling=正在安装
InstallingLabel=正在安装 [name]，请稍候…
FinishedHeadingLabel=[name] 安装完成
FinishedLabelNoIcons=[name] 已成功安装到您的电脑。
FinishedLabel=[name] 已成功安装到您的电脑，您可以点击下方完成并立即启动。
ClickFinish=点击「完成」退出安装向导。
RunEntryShellExec=立即启动 %1
ConfirmUninstall=确定要彻底卸载 %1 及其组件吗？
UninstalledAll=%1 已成功从您的电脑中卸载。

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式："
Name: "autostart"; Description: "开机自动启动 Noctis"; GroupDescription: "启动选项："; Flags: unchecked

[Files]
Source: "payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Noctis"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动 {#MyAppDisplayName}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir, LocalDataDir: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    AppDataDir := ExpandConstant('{userappdata}\Noctis');
    LocalDataDir := ExpandConstant('{localappdata}\Noctis');
    if DirExists(AppDataDir) or DirExists(LocalDataDir) then
    begin
      if MsgBox('是否同时彻底删除本地保存的配置文件、API 密钥与缓存数据？' + #13#10 +
                '（选择「否」将保留配置，方便以后重装。）',
                mbConfirmation, MB_YESNO) = IDYES then
      begin
        if DirExists(AppDataDir) then DelTree(AppDataDir, True, True, True);
        if DirExists(LocalDataDir) then DelTree(LocalDataDir, True, True, True);
      end;
    end;
  end;
end;
