; Econcenter — Implantador do Banco (rodar SÓ no computador SERVIDOR)
; Compilar: publicar o Implantador e depois abrir este arquivo no Inno Setup 6.
;   dotnet publish src/Econcenter.Implantador -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o installer/publish/implantador
; Fase 1b: incluir o instalador oficial do PostgreSQL e um assistente de 6 passos (tela ImplantadorBanco do protótipo).

#define Versao "0.1.0"
; Porta do PostgreSQL no SERVIDOR (mude se usar outra, ex.: 5433)
#define PortaBanco "5432"

[Setup]
AppName=Econcenter — Implantador do Banco
AppVersion={#Versao}
AppPublisher=Econcenter
DefaultDirName={autopf}\Econcenter\Implantador
DisableProgramGroupPage=yes
OutputDir=saida
OutputBaseFilename=Econcenter-ImplantadorBanco-{#Versao}
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
; SignTool=assinatura  ← configurar certificado de assinatura de código antes de entregar

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "publish\implantador\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Dirs]
Name: "C:\Econcenter"; Permissions: users-modify
Name: "{commonappdata}\Econcenter"

[Run]
; Libera o PostgreSQL só na rede privada (perfil "private")
Filename: "netsh"; Parameters: "advfirewall firewall add rule name=""Econcenter PostgreSQL"" dir=in action=allow protocol=TCP localport={#PortaBanco} profile=private"; Flags: runhidden
; Compartilha a pasta de imagens e PDFs como \\SERVIDOR\Econcenter
Filename: "net"; Parameters: "share Econcenter=C:\Econcenter /grant:Todos,CHANGE"; Flags: runhidden
Filename: "{app}\Econcenter.Implantador.exe"; Description: "Implantar/atualizar o banco agora"; Flags: postinstall nowait
