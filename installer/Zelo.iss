; Instalador do Zelo (Inno Setup 6). Gerado pelo GitHub Actions:
;   iscc /DAppVersion=0.2.0 /DSourceExe=out\completo\Zelo.exe installer\Zelo.iss
; Instala em Arquivos de Programas, cria atalho no Iniciar (e na área de trabalho, se pedido)
; e desinstala pelo "Aplicativos instalados" do Windows. Os dados em %LOCALAPPDATA%\Zelo ficam,
; a não ser que a pessoa marque para apagar na desinstalação.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\out\completo\Zelo.exe"
#endif

[Setup]
AppId={{DD1018FE-FE07-4931-A467-91F0A855BAD4}
AppName=Zelo
AppVersion={#AppVersion}
AppVerName=Zelo {#AppVersion}
AppPublisher=Nyxz
AppPublisherURL=https://nyxz.vip/zelo/
AppSupportURL=https://github.com/ryuudevoper/Zelo
AppCopyright=Copyright © 2026 RyuuDev
DefaultDirName={autopf}\Zelo
DefaultGroupName=Zelo
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=Zelo-{#AppVersion}-setup
SetupIconFile=..\src\Zelo\Assets\zelo.ico
UninstallDisplayIcon={app}\Zelo.exe
UninstallDisplayName=Zelo
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
LicenseFile=..\LICENSE

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos:"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Zelo"; Filename: "{app}\Zelo.exe"
Name: "{autodesktop}\Zelo"; Filename: "{app}\Zelo.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Zelo.exe"; Description: "Abrir o Zelo"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
; Remove a manutenção semanal, se ela foi agendada
Filename: "schtasks.exe"; Parameters: "/Delete /F /TN ""Zelo\Manutenção semanal"""; Flags: runhidden; RunOnceId: "RemoverTarefa"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // Na desinstalação silenciosa (winget, linha de comando) não pergunta e mantém os dados
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    if MsgBox('Apagar também as configurações, o registro de ações e o histórico do Zelo (pasta %LOCALAPPDATA%\Zelo)?',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{localappdata}\Zelo'), True, True, True);
end;
