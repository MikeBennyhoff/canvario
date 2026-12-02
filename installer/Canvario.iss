; Inno Setup 6 script for the Canvario viewer. Built by tools\Publish-Viewer.ps1 -Installer, which passes AppVersion, SourceDir and OutputDir.
; Per-user install (no administrator needed). The installer is NOT signed, so Windows SmartScreen will warn: see docs\signing.md.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #error SourceDir must point at the published app folder (use tools\Publish-Viewer.ps1).
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

[Setup]
AppId={{8F2C5A4E-3B71-4C6A-9D0E-5A1F7C2B6E10}
AppName=Canvario – The Open Canvas Editor
AppVersion={#AppVersion}
AppPublisher=BPS (Bennyhoff Products and Services)
AppPublisherURL=https://bps-corp.com
DefaultDirName={autopf}\Canvario
DefaultGroupName=Canvario
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Canvario-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\assets\icons\editor.ico
WizardImageFile=..\assets\installer\editor-wizard-100.bmp,..\assets\installer\editor-wizard-150.bmp,..\assets\installer\editor-wizard-200.bmp
WizardSmallImageFile=..\assets\installer\editor-small-100.bmp,..\assets\installer\editor-small-150.bmp,..\assets\installer\editor-small-200.bmp
UninstallDisplayIcon={app}\Canvario.exe
LicenseFile=..\LICENSE
DisableProgramGroupPage=yes

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Canvario - The Open Canvas Editor"; Filename: "{app}\Canvario.exe"
Name: "{autodesktop}\Canvario - The Open Canvas Editor"; Filename: "{app}\Canvario.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Run]
Filename: "{app}\Canvario.exe"; Description: "Start Canvario – The Open Canvas Editor"; Flags: nowait postinstall skipifsilent
