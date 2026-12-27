#define MyAppName "Hotspot Manager"
#define MyAppVersion "1.0.1"
#define MyAppPublisher "Hotspot Manager"
#define MyAppExeName "HotspotManager.exe"

[Setup]
AppId={{A8D3C3C8-8CA2-4D9B-9A2E-7B7E9AFB2C13}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Hotspot Manager
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=Setup
SetupIconFile=..\Assets\mobile-hotspot.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Hotspot Manager"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Hotspot Manager"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Hotspot Manager"; WorkingDir: "{app}"; Verb: "runas"; Flags: postinstall shellexec nowait skipifsilent
