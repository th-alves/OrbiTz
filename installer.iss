; Instalador do TzOrbity — compile com Inno Setup (https://jrsoftware.org/isinfo.php)
; Antes: dotnet publish -c Release -o publish
[Setup]
AppName=TzOrbity
AppVersion=2.4.0
AppPublisher=Thigas
DefaultDirName={autopf}\TzOrbity
DefaultGroupName=TzOrbity
OutputBaseFilename=TzOrbity-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayName=TzOrbity
CloseApplications=yes

[Files]
Source: "publish\TzOrbity.exe"; DestDir: "{app}"; Flags: ignoreversion
; Sons reais de ambientação (o mixer procura em <pasta do app>\Sounds)
Source: "publish\Sounds\*.mp3"; DestDir: "{app}\Sounds"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "STATUS.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\TzOrbity"; Filename: "{app}\TzOrbity.exe"
Name: "{group}\Desinstalar TzOrbity"; Filename: "{uninstallexe}"
Name: "{userstartup}\TzOrbity"; Filename: "{app}\TzOrbity.exe"; Tasks: autostart

[Tasks]
Name: "autostart"; Description: "Iniciar o TzOrbity com o Windows"; Flags: unchecked

[Run]
Filename: "{app}\TzOrbity.exe"; Description: "Abrir o TzOrbity"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "taskkill"; Parameters: "/F /IM TzOrbity.exe"; Flags: runhidden; RunOnceId: "KillTzOrbity"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\TzOrbity"
