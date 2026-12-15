#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\Lighthouse-v0.1.0-portable"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{C4F1A28B-3D91-4E5F-9A12-7B8C4E91D302}
AppName=Lighthouse
AppVersion={#AppVersion}
AppPublisher=Lighthouse
DefaultDirName={autopf}\Lighthouse
DefaultGroupName=Lighthouse
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutputDir}
OutputBaseFilename=Lighthouse-v{#AppVersion}-Setup
SetupIconFile=..\src\Lighthouse.App\Assets\Lighthouse.ico
UninstallDisplayIcon={app}\Lighthouse.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "assocmmap"; Description: "Associate .mmap mind map files with Lighthouse"; GroupDescription: "File Associations:"; Flags: unchecked

[Dirs]
Name: "{app}\plugins"

[Files]
Source: "{#SourceDir}\Lighthouse.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Lighthouse"; Filename: "{app}\Lighthouse.exe"
Name: "{autodesktop}\Lighthouse"; Filename: "{app}\Lighthouse.exe"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.mmap"; ValueType: string; ValueName: ""; ValueData: "Lighthouse.MindMap"; Flags: uninsdeletevalue; Tasks: assocmmap
Root: HKA; Subkey: "Software\Classes\Lighthouse.MindMap"; ValueType: string; ValueName: ""; ValueData: "Lighthouse Mind Map"; Flags: uninsdeletekey; Tasks: assocmmap
Root: HKA; Subkey: "Software\Classes\Lighthouse.MindMap\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Lighthouse.exe,0"; Tasks: assocmmap
Root: HKA; Subkey: "Software\Classes\Lighthouse.MindMap\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Lighthouse.exe"" ""%1"""; Tasks: assocmmap

[Run]
Filename: "{app}\Lighthouse.exe"; Description: "{cm:LaunchProgram,Lighthouse}"; Flags: nowait postinstall skipifsilent
