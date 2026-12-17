# Cria/atualiza os bancos de DESENVOLVIMENTO no PostgreSQL local (porta 5433, ver CLAUDE.md).
#   1) econcenter        -> banco usado pelo app; gera C:\ProgramData\Econcenter\config.ini
#   2) econcenter_teste  -> banco dos testes de integração (dotnet test)
# Pede a senha do postgres e as senhas do administrador; nada fica gravado neste script.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $raiz 'src\Econcenter.Implantador'

$config = 'C:\ProgramData\Econcenter\config.ini'
# Se o config.ini já existe, só atualiza a estrutura: mantém a senha do app (não pergunta nada além do postgres).
$manter = @()
if (Test-Path $config) { $manter = @('--nova-senha-app', 'nao') }

Write-Host "`n=== Banco do app: econcenter ===" -ForegroundColor Cyan
dotnet run --project $proj -- --host localhost --porta 5433 --banco econcenter --servidor localhost `
    --admin-nome Administrador --admin-login admin --saida $config @manter
if ($LASTEXITCODE -ne 0) { throw 'Implantador falhou no banco econcenter.' }

Write-Host "`n=== Banco dos testes: econcenter_teste ===" -ForegroundColor Cyan
dotnet run --project $proj -- --host localhost --porta 5433 --banco econcenter_teste --nova-senha-app nao `
    --admin-nome 'Administrador (testes)' --admin-login admin --usuario-testes-senha 'testes-econcenter-local'
if ($LASTEXITCODE -ne 0) { throw 'Implantador falhou no banco econcenter_teste.' }

Write-Host "`nPronto. Agora rode: dotnet test" -ForegroundColor Green
