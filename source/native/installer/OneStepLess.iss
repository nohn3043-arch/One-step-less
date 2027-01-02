; One Step Less - Inno Setup 安装脚本
; 自包含目录版打包，支持自选安装目录
#define MyAppName "One Step Less"
#define MyAppVersion "1.3.11.0"
#define MyAppPublisher "One Step Less"
#define MyAppExeName "OneStepLess.exe"
#define PublishDir "C:\Users\q3265\Documents\github\One-step-less\source\native\publish-win-x64"
#define IconFile "C:\Users\q3265\Documents\github\One-step-less\source\native\OneStepLess\Assets\logo.ico"

[Setup]
AppId={{3BBA4241-40AD-4251-9BB3-E567E5CF16E2}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
; 允许用户自选安装目录（默认显示选择目录页）
DisableDirPage=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=C:\Users\q3265\Documents\github\One-step-less\dist
OutputBaseFilename=OneStepLess-Setup-{#MyAppVersion}
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
CloseApplications=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall

[Code]
// 安装前检测 WebView2 运行时
function WebView2RuntimeInstalled(): Boolean;
var
  Keys: array[0..2] of String;
  I: Integer;
  pv: String;
begin
  Keys[0] := 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Keys[1] := 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Keys[2] := 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Result := False;
  for I := 0 to 2 do
  begin
    if RegQueryStringValue(HKLM, Keys[I], 'pv', pv) and (pv <> '') and (pv <> '0.0.0.0') then
    begin
      Result := True;
      Exit;
    end;
    if RegQueryStringValue(HKCU, Keys[I], 'pv', pv) and (pv <> '') and (pv <> '0.0.0.0') then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure InitializeWizard();
begin
  // 无操作，预留
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not WebView2RuntimeInstalled() then
  begin
    MsgBox('检测到本机尚未安装 Microsoft Edge WebView2 运行时。' + #13#10 +
           'One Step Less 的内置网页功能需要它。' + #13#10#13#10 +
           '安装完成后，请前往下面的官方页面下载并安装 "Evergreen Standalone Installer"：' + #13#10 +
           'https://developer.microsoft.com/microsoft-edge/webview2/' + #13#10#13#10 +
           '（若已安装可忽略此提示）', mbInformation, MB_OK);
  end;
end;