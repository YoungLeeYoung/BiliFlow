[Setup]
AppId=BiliFlow.Windows
AppName=BiliFlow
AppVersion={#ProductVersion}
DefaultDirName={localappdata}\Programs\BiliFlow
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\BiliFlow.App.exe
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[INI]
Filename: "{app}\installed.ini"; Section: "BiliFlow"; Key: "Version"; String: "{#ProductVersion}"

[UninstallDelete]
Type: files; Name: "{app}\installed.ini"

[Icons]
Name: "{userprograms}\BiliFlow"; Filename: "{app}\BiliFlow.App.exe"
