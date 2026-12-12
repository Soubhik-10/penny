#ifndef AppVersion
  #define AppVersion "1.3.0"
#endif
#ifndef PublishDir
  #define PublishDir SourcePath + "..\artifacts\publish"
#endif

[Setup]
AppId={{D405C237-58A6-4AE2-948F-56D00AE59778}
AppName=Penny
AppVersion={#AppVersion}
AppPublisher=Penny
AppPublisherURL=https://github.com/Soubhik-10/penny
DefaultDirName={localappdata}\Programs\Penny
DefaultGroupName=Penny
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=yes
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir=..\artifacts
OutputBaseFilename=Penny-Setup
UninstallDisplayIcon={app}\Penny.exe
SetupIconFile=..\assets\penny.ico
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\Penny.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePath}\installed.flag"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Penny"; Filename: "{app}\Penny.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Penny"; Filename: "{app}\Penny.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Penny.exe"; Description: "Open Penny"; Flags: nowait postinstall skipifsilent

; App data is under LocalAppData\Penny\Data and is never removed by this installer.
