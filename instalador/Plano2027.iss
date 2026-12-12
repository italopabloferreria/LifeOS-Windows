#define AppName "LifeOS"
#define AppExe "Plano2027.App.exe"
#ifndef Stage
  #error Execute build-installer.ps1
#endif
#define AppVersion GetVersionNumbersString(Stage + "\" + AppExe)
[Setup]
AppId={{6BA4E3C7-9B80-44D9-92BC-E4B6F78FF952}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Instalador do LifeOS
VersionInfoProductName={#AppName}
DefaultDirName={localappdata}\Programs\LifeOS
DisableDirPage=no
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=LifeOS
SetupIconFile=..\src\Plano2027.App\lifeos.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
Uninstallable=yes
CreateUninstallRegKey=yes
UninstallDisplayName=LifeOS
UninstallDisplayIcon={app}\{#AppExe}
RestartApplications=no
[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
[Tasks]
Name: "desktopicon"; Description: "Criar atalho na Área de Trabalho"; GroupDescription: "Atalhos adicionais:"
[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
[Icons]
Name: "{group}\LifeOS"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; IconFilename: "{app}\{#AppExe}"
Name: "{autodesktop}\LifeOS"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; IconFilename: "{app}\{#AppExe}"; Tasks: desktopicon
[Run]
Filename: "{app}\{#AppExe}"; Description: "Abrir LifeOS"; Flags: postinstall nowait skipifsilent
[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Bin, Data: String;
begin
  Result := '';
  Bin := AddBackslash(ExpandFileName(WizardDirValue));
  Data := AddBackslash(ExpandConstant('{userappdata}\LifeOS'));
  if (Pos(Lowercase(Data), Lowercase(Bin)) = 1) or
     (Pos(Lowercase(Bin), Lowercase(Data)) = 1) or
     FileExists(Bin + 'plano2027.sqlite') or FileExists(Bin + 'dados\plano2027.sqlite') then
    Result := 'Escolha uma pasta de instalação diferente da pasta de dados.';
end;
