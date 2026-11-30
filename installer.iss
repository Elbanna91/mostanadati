; Installer for "مستنداتي" (My Documents). Build with:  ISCC.exe installer.iss
#define AppName "مستنداتي"
#define AppVersion "2.0.2"
#define AppExe "Mostanadati.exe"

[Setup]
; same AppId as "أوراق العيلة" 1.x, so installing this upgrades it in place
AppId={{7C4E2B1A-5D8F-4A3B-9E61-2F0C8D4B7A15}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=HassanElbanna
AppCopyright=© 2026 HassanElbanna. All rights reserved.
VersionInfoCompany=HassanElbanna
VersionInfoCopyright=© 2026 HassanElbanna. All rights reserved.
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\FamilyDocs
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
; installs for the current user only – no admin password needed
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\Installer
OutputBaseFilename=Mostanadati-Setup-{#AppVersion}
SetupIconFile=app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=yes

[Languages]
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; leftovers of version 1.x ("أوراق العيلة")
Type: files; Name: "{app}\FamilyDocs.exe"
Type: files; Name: "{app}\FamilyDocs-Guide.pdf"
Type: filesandordirs; Name: "{autoprograms}\أوراق العيلة"
Type: files; Name: "{autodesktop}\أوراق العيلة.lnk"

[Files]
Source: "publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Guide\Mostanadati-Guide-ar.pdf"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Guide\Mostanadati-Guide-en.pdf"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\دليل الاستخدام"; Filename: "{app}\Mostanadati-Guide-ar.pdf"; Languages: arabic
Name: "{group}\User guide"; Filename: "{app}\Mostanadati-Guide-en.pdf"; Languages: english
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; the app adds this value itself (reminder at Windows start-up); remove it on uninstall
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "FamilyDocsReminder"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Note: documents are kept in %LOCALAPPDATA%\FamilyDocs and are NOT deleted on uninstall.
