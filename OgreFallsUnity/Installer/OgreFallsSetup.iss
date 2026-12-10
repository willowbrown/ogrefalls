; Inno Setup script for the Unity build of OgreFalls (the raylib one is publish/OgreFallsSetup.iss).
; Build the Windows player first (OgreFalls > Build Players, into Builds/Windows), then compile this:
;   ISCC.exe OgreFallsUnity\Installer\OgreFallsSetup.iss
; The installer goes to Builds/Installer. Non-commercial use only.

#define MyAppName "OgreFalls"
#define MyAppVersion "7.0.0-preview24"
#define MyAppPublisher "Wil Brown 2027"
#define MyAppExeName "OgreFalls.exe"
#define Build "..\Builds\Windows"
#define DoubleAmp(Value) StringChange(Value, "&", "&&")

[Setup]
; The same AppId as 6.0.1, so this upgrades an installed 6.0.1 in place. Saves live in %LOCALAPPDATA%\OgreFalls and
; are never touched.
AppId={{AF1616DF-077A-4CBF-A9F2-6EBF0A9A7C96}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\..\OgreFalls\icon.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
; Installs for everyone (asks for admin). /CURRENTUSER on the command line installs for you alone (used for testing).
PrivilegesRequiredOverridesAllowed=commandline
OutputDir=..\Builds\Installer
OutputBaseFilename=OgreFalls-Setup
SolidCompression=yes
Compression=lzma2/max
WizardStyle=modern dynamic

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; What the raylib 6.0.1 left behind when upgrading over it.
Type: files; Name: "{app}\raylib.dll"
Type: files; Name: "{app}\icon.png"
Type: files; Name: "{app}\OgreFalls.pdb"

[Files]
Source: "{#Build}\*"; DestDir: "{app}"; Excludes: "OgreFalls_BackUpThisFolder_ButDontShipItWithYourGame,*.png"; Flags: ignoreversion recursesubdirs createallsubdirs
; The shortcuts start the game through this (see the note inside it): started straight from a .lnk, it freezes.
Source: "OgreFalls-Launch.vbs"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{sys}\wscript.exe"; Parameters: """{app}\OgreFalls-Launch.vbs"""; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{sys}\wscript.exe"; Parameters: """{app}\OgreFalls-Launch.vbs"""; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{sys}\wscript.exe"; Parameters: """{app}\OgreFalls-Launch.vbs"""; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,{#DoubleAmp(MyAppName)}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
