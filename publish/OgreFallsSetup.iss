; Inno Setup script for OgreFalls, modelled on EmberDeepSetup.iss.
; Build the release first (see the publish command in the README / chat), then compile this in Inno Setup.
; Non-commercial use only.

#define MyAppName "OgreFalls"
#define MyAppVersion "6.0.1"
#define MyAppPublisher "Wil Brown 2027"
#define MyAppExeName "OgreFalls.exe"
#define DoubleAmp(Value) StringChange(Value, "&", "&&")

[Setup]
; NOTE: The value of AppId uniquely identifies this application. Do not use the same AppId value in installers for other applications.
AppId={{AF1616DF-077A-4CBF-A9F2-6EBF0A9A7C96}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=F:\source\repos\OgreFalls\OgreFalls\icon.ico
; The game is a 64-bit build.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
OutputDir=F:\source\repos\OgreFalls\publish\Output
OutputBaseFilename=OgreFalls-Setup-{#MyAppVersion}
SolidCompression=yes
WizardStyle=modern dynamic

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "F:\source\repos\OgreFalls\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; The game window loads its icon from this file at runtime.
Source: "F:\source\repos\OgreFalls\publish\icon.png"; DestDir: "{app}"; Flags: ignoreversion
; The native Raylib library is not bundled into the single-file exe, so it must sit beside it.
Source: "F:\source\repos\OgreFalls\publish\raylib.dll"; DestDir: "{app}"; Flags: ignoreversion
; NOTE: Don't use "Flags: ignoreversion" on any shared system files.

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#DoubleAmp(MyAppName)}}"; Flags: nowait postinstall skipifsilent
