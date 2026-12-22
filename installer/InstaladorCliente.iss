; =====================================================================
; Econcenter — Instalador do Cliente (cada computador da clínica)
; Gerado por tools/publicar-instaladores.ps1. Manualmente:
;   dotnet publish src/Econcenter.Desktop -c Release -r win-x64 --self-contained -o installer/publish/cliente
;   ISCC installer/InstaladorCliente.iss
; Antes de compilar, copie o config.ini que o Implantador gerou no SERVIDOR (C:\Econcenter\Instaladores\config.ini)
; para installer/config.ini: ele vai junto como "config-instalacao.ini" e o assistente do primeiro uso encontra o
; servidor sozinho. Cada computador grava o PRÓPRIO config.ini (com o nome dele) e cifra a senha (DPAPI).
; WebView2: coloque o "Evergreen Bootstrapper" (MicrosoftEdgeWebview2Setup.exe) em installer/redist;
; ele só roda se o WebView2 ainda não estiver instalado.
; =====================================================================

#ifndef Versao
  #define Versao "1.0.0"
#endif

[Setup]
AppName=Econcenter
AppVersion={#Versao}
AppPublisher=Adalberto Maia da Silva · CNPJ 65.479.772/0001-01
AppCopyright=Adalberto Maia da Silva · Caicó/RN
DefaultDirName={autopf}\Econcenter
DefaultGroupName=Econcenter
OutputDir=saida
OutputBaseFilename=Econcenter-Cliente-{#Versao}
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
UninstallDisplayName=Econcenter
#ifdef Assinar
SignTool=econsign
SignedUninstaller=yes
#endif

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "publish\cliente\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
; Arquivo de conexão do SERVIDOR: vai junto, mas quem grava o config.ini deste computador é o assistente do 1º uso
Source: "config.ini"; DestDir: "{app}"; DestName: "config-instalacao.ini"; Flags: ignoreversion skipifsourcedoesntexist
; V022: certificado da autoridade da clínica (o Implantador gera junto do config.ini). Sem ele o app não conecta (TLS VerifyFull).
Source: "servidor-ca.crt"; DestDir: "{commonappdata}\Econcenter"; Flags: ignoreversion
; App Android do celular da Dra. (tools\gerar-apk.ps1): o programa oferece para baixar no Wi-Fi da clínica
Source: "redist\Econcenter-Celular.apk"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "redist\MicrosoftEdgeWebview2Setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall skipifsourcedoesntexist; Check: PrecisaWebView2

[Dirs]
; O assistente grava aqui o config.ini deste computador (sem precisar abrir como administrador)
Name: "{commonappdata}\Econcenter"; Permissions: users-modify

[Icons]
Name: "{group}\Econcenter"; Filename: "{app}\Econcenter.exe"
Name: "{autodesktop}\Econcenter"; Filename: "{app}\Econcenter.exe"

[Run]
Filename: "{tmp}\MicrosoftEdgeWebview2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Instalando o componente de tela (WebView2)…"; Flags: skipifdoesntexist; Check: PrecisaWebView2
; Celular da Dra. no Wi-Fi da clínica: libera só a rede privada (casa/trabalho) nas portas 8443 (página) e 8480 (certificado)
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Econcenter - celular da Dra."""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Econcenter - celular da Dra."" dir=in action=allow protocol=TCP localport=8443,8480 profile=private,domain"; StatusMsg: "Liberando o celular da Dra. no Wi-Fi da clínica…"; Flags: runhidden waituntilterminated
Filename: "{app}\Econcenter.exe"; Description: "Abrir o Econcenter e ligar ao servidor"; Flags: postinstall nowait

[Code]
// WebView2 instalado? (chave do Evergreen Runtime, máquina ou usuário)
function PrecisaWebView2: Boolean;
var v: String;
begin
  Result := not (RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', v) and (v <> '') and (v <> '0.0.0.0'))
        and not (RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', v) and (v <> '') and (v <> '0.0.0.0'));
end;
