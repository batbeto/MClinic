# Gerar os instaladores

```powershell
powershell -ExecutionPolicy Bypass -File tools/publicar-instaladores.ps1 -Versao 1.0.0
```

Saem em `installer/saida`:

| Arquivo | Onde roda | O que faz |
|---|---|---|
| `Econcenter-ImplantadorBanco-<versão>.exe` | só no SERVIDOR | Assistente de 6 passos: PostgreSQL, banco, rede, firewall, pasta compartilhada, administrador e `config.ini` |
| `Econcenter-Cliente-<versão>.exe` | cada computador | Copia o aplicativo (com o .NET) e o atalho; no 1º uso, o assistente de 5 passos liga o computador ao SERVIDOR |

## Antes de gerar (arquivos que não vão para o Git)
- `installer/redist/postgresql-16.x-windows-x64.exe` — instalador oficial do PostgreSQL (EnterpriseDB). Opcional:
  sem ele, o assistente usa um PostgreSQL já instalado.
- `installer/redist/MicrosoftEdgeWebview2Setup.exe` — "Evergreen Bootstrapper" do WebView2 (Microsoft). Só roda se o
  computador ainda não tiver o WebView2.
- `installer/config.ini` — o `config.ini` gerado pelo Implantador no SERVIDOR (`C:\Econcenter\Instaladores`). Vai junto
  do Instalador do Cliente como `config-instalacao.ini`; cada computador grava o próprio `config.ini`, com o nome
  dele, e cifra a senha. **Tem a senha do banco: não compartilhe o instalador fora da clínica.**

## Assinatura de código
Com um certificado de "Assinatura de código" (A1 importado ou token A3) no Windows:
```powershell
powershell -ExecutionPolicy Bypass -File tools/publicar-instaladores.ps1 -Versao 1.0.0 -Certificado <impressão digital SHA-1>
```
Assina os dois `.exe` dos programas e os dois instaladores (com carimbo de tempo). Sem certificado, o Windows mostra
"Editor desconhecido" ao instalar.

Precisa do **Inno Setup 6** e do **Windows SDK** (signtool) instalados.
