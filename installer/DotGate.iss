; ドットゲートのインストーラーです。package.ps1 から、版の番号とフォルダーを受け取って作ります。
#ifndef AppVersion
  #error package.ps1 から作ってください。
#endif

[Setup]
AppId={{7C1E1B0E-52D4-4C1B-9B0C-6B0D6F0A9E37}
AppName=ドットゲート
AppVersion={#AppVersion}
AppVerName=ドットゲート {#AppVersion}
AppPublisher=レミィログ
VersionInfoVersion={#AppVersion}
; 自分のユーザーだけに入れるので、管理者の許可は要りません。
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\DotGate
; 記録のフォルダーなどと混ざらないように、入れる場所は固定します。
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; アプリが開いている間は、入れ替えも削除もしません。
AppMutex=Local\DotGate
CloseApplications=no
SetupIconFile=..\src\GameLauncher\DotGate.ico
UninstallDisplayIcon={app}\DotGate.exe
OutputDir={#OutputDir}
OutputBaseFilename=DotGate-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

; 既定の Segoe UI には日本語の文字がなく、環境によっては四角になります。
; そのため、Windows に入っている日本語の画面用フォントを、直接指定します。
[LangOptions]
DialogFontName=Yu Gothic UI
WelcomeFontName=Yu Gothic UI

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\ドットゲート"; Filename: "{app}\DotGate.exe"
Name: "{autodesktop}\ドットゲート"; Filename: "{app}\DotGate.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\DotGate.exe"; Description: "{cm:LaunchProgram,ドットゲート}"; Flags: nowait postinstall skipifsilent

; 削除するのは、入れたファイルだけです。登録内容と記録には触れません。
