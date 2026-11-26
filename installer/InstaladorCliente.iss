; Econcenter — Instalador do Cliente (cada computador da clínica)
;   dotnet publish src/Econcenter.Desktop -c Release -r win-x64 --self-contained -o installer/publish/cliente
; Coloque o config.ini gerado pelo Implantador ao lado deste .iss antes de compilar,
; ou deixe o instalador pedir o arquivo (página "Arquivo de conexão").

#define Versao "0.1.0"

[Setup]
AppName=Econcenter
AppVersion={#Versao}
AppPublisher=Econcenter
DefaultDirName={autopf}\Econcenter
DefaultGroupName=Econcenter
OutputDir=saida
OutputBaseFilename=Econcenter-Cliente-{#Versao}
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
; SignTool=assinatura

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "publish\cliente\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
; Não sobrescreve um config.ini que já esteja funcionando
Source: "config.ini"; DestDir: "{commonappdata}\Econcenter"; Flags: onlyifdoesntexist skipifsourcedoesntexist

[Icons]
Name: "{group}\Econcenter"; Filename: "{app}\Econcenter.exe"
Name: "{autodesktop}\Econcenter"; Filename: "{app}\Econcenter.exe"

[Run]
; WebView2 já vem no Windows 10/11 atualizados; fase 1b: incluir o bootstrapper por garantia
Filename: "{app}\Econcenter.exe"; Description: "Abrir o Econcenter"; Flags: postinstall nowait
