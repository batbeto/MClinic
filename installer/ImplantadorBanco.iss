; =====================================================================
; Econcenter — Implantador do Banco (rodar SÓ no computador SERVIDOR)
; Gerado por tools/publicar-instaladores.ps1 (publica, assina e compila). Manualmente:
;   dotnet publish src/Econcenter.Implantador -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
;       -p:IncludeNativeLibrariesForSelfExtract=true -o installer/publish/implantador
;   ISCC installer/ImplantadorBanco.iss
; PostgreSQL: coloque o instalador oficial (postgresql-16.x-windows-x64.exe, EnterpriseDB) em installer/redist.
; Ele vai junto e o assistente instala sozinho quando o servidor ainda não tem PostgreSQL.
; =====================================================================

#ifndef Versao
  #define Versao "1.0.0"
#endif

[Setup]
AppName=Econcenter — Implantador do Banco
AppVersion={#Versao}
AppPublisher=Adalberto Maia da Silva · CNPJ 65.479.772/0001-01
AppCopyright=Adalberto Maia da Silva · Caicó/RN
DefaultDirName={autopf}\Econcenter\Implantador
DisableProgramGroupPage=yes
OutputDir=saida
OutputBaseFilename=Econcenter-ImplantadorBanco-{#Versao}
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
UninstallDisplayName=Econcenter — Implantador do Banco
#ifdef Assinar
SignTool=econsign
SignedUninstaller=yes
#endif

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "publish\implantador\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "redist\postgresql-*-windows-x64.exe"; DestDir: "{app}\redist"; Flags: ignoreversion skipifsourcedoesntexist

[Dirs]
Name: "C:\Econcenter"
Name: "C:\Econcenter\Instaladores"; Permissions: admins-full

[Icons]
Name: "{commonprograms}\Econcenter\Implantador do Banco"; Filename: "{app}\Econcenter.Implantador.exe"

[Run]
; O assistente de 6 passos instala o PostgreSQL (se precisar), cria/atualiza o banco, libera a rede,
; o firewall (só rede privada) e a pasta compartilhada, e gera o config.ini em C:\Econcenter\Instaladores.
Filename: "{app}\Econcenter.Implantador.exe"; Description: "Abrir o assistente do banco agora"; Flags: postinstall nowait runascurrentuser
