; Inno Setup for CrashScope.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{10FA1155-B963-54EA-9C55-FCE21BBE8328}
AppName=CrashScope
AppVersion={#AppVersion}
AppVerName=CrashScope {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/crashscope/
AppSupportURL=https://github.com/polemarxos/CrashScope/issues
DefaultDirName={autopf}\CrashScope
DefaultGroupName=CrashScope
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=CrashScope-Setup-{#AppVersion}
SetupIconFile=..\CrashScope\app.ico
UninstallDisplayIcon={app}\CrashScope.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
; Files the app made itself (update leftovers, downloaded tools, settings, logs)
Type: files; Name: "{app}\CrashScope*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"

[Icons]
Name: "{group}\CrashScope"; Filename: "{app}\CrashScope.exe"
Name: "{group}\{cm:UninstallProgram,CrashScope}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\CrashScope"; Filename: "{app}\CrashScope.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\CrashScope.exe"; Description: "{cm:LaunchProgram,CrashScope}"; Flags: nowait postinstall skipifsilent shellexec
