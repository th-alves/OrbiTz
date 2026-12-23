; Instalador do OrbiTz — compile com Inno Setup (https://jrsoftware.org/isinfo.php)
; Antes: dotnet publish -c Release -o publish
[Setup]
AppName=OrbiTz
AppVersion=2.4.0
AppPublisher=Thigas
DefaultDirName={autopf}\OrbiTz
DefaultGroupName=OrbiTz
OutputBaseFilename=OrbiTz-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
UninstallDisplayName=OrbiTz
CloseApplications=yes

[Files]
Source: "publish\OrbiTz.exe"; DestDir: "{app}"; Flags: ignoreversion
; Sons reais de ambientação (o mixer procura em <pasta do app>\Sounds)
Source: "publish\Sounds\*.mp3"; DestDir: "{app}\Sounds"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "STATUS.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\OrbiTz"; Filename: "{app}\OrbiTz.exe"
Name: "{group}\Desinstalar OrbiTz"; Filename: "{uninstallexe}"
Name: "{userstartup}\OrbiTz"; Filename: "{app}\OrbiTz.exe"; Tasks: autostart

[Tasks]
Name: "autostart"; Description: "Iniciar o OrbiTz com o Windows"; Flags: unchecked

[Run]
Filename: "{app}\OrbiTz.exe"; Description: "Abrir o OrbiTz"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "taskkill"; Parameters: "/F /IM OrbiTz.exe"; Flags: runhidden; RunOnceId: "KillOrbiTz"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\OrbiTz"
