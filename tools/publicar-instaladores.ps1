# Publica o Implantador e o aplicativo, assina os .exe (se houver certificado) e compila os dois instaladores (Inno Setup 6).
#
#   powershell -ExecutionPolicy Bypass -File tools/publicar-instaladores.ps1 -Versao 1.0.0
#   powershell -ExecutionPolicy Bypass -File tools/publicar-instaladores.ps1 -Versao 1.0.0 -Certificado <impressão digital SHA-1>
#
# Assinatura de código: o certificado (A1 ou token A3 de "Code Signing") precisa estar no repositório do Windows
# (Pessoal). Sem -Certificado, os instaladores saem sem assinatura e o Windows mostra "Editor desconhecido".
# Saída: installer/saida/Econcenter-ImplantadorBanco-<versão>.exe e Econcenter-Cliente-<versão>.exe
param(
    [string]$Versao = '1.0.0',
    [string]$Certificado = '',
    [string]$Carimbo = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$inst = Join-Path $raiz 'installer'

function Assinar([string[]]$arquivos) {
    if (-not $Certificado) { return }
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $signtool) { throw 'signtool.exe não encontrado (instale o Windows SDK).' }
    foreach ($a in $arquivos) {
        & $signtool.FullName sign /sha1 $Certificado /fd sha256 /tr $Carimbo /td sha256 /d 'Econcenter' $a
        if ($LASTEXITCODE -ne 0) { throw "Falhou ao assinar $a" }
    }
}

Write-Host "`n=== Publicando o Implantador ===" -ForegroundColor Cyan
dotnet publish (Join-Path $raiz 'src\Econcenter.Implantador') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=$Versao -o (Join-Path $inst 'publish\implantador')
if ($LASTEXITCODE -ne 0) { throw 'Publicação do Implantador falhou.' }

Write-Host "`n=== Publicando o aplicativo ===" -ForegroundColor Cyan
dotnet publish (Join-Path $raiz 'src\Econcenter.Desktop') -c Release -r win-x64 --self-contained -p:Version=$Versao `
    -o (Join-Path $inst 'publish\cliente')
if ($LASTEXITCODE -ne 0) { throw 'Publicação do aplicativo falhou.' }

Assinar @((Join-Path $inst 'publish\implantador\Econcenter.Implantador.exe'), (Join-Path $inst 'publish\cliente\Econcenter.exe'))

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { Write-Warning 'Inno Setup 6 não encontrado: os arquivos publicados estão em installer\publish. Instale o Inno Setup e rode de novo.'; exit 0 }

$extra = @("/DVersao=$Versao")
if ($Certificado) {
    $signtool = (Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName -Descending | Select-Object -First 1).FullName
    $extra += '/DAssinar'
    $extra += "/Seconsign=`"$signtool`" sign /sha1 $Certificado /fd sha256 /tr $Carimbo /td sha256 /d `$qEconcenter`$q `$f"
}
foreach ($iss in 'ImplantadorBanco.iss', 'InstaladorCliente.iss') {
    Write-Host "`n=== Compilando $iss ===" -ForegroundColor Cyan
    & $iscc @extra (Join-Path $inst $iss)
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup falhou em $iss" }
}
if (-not (Test-Path (Join-Path $inst 'config.ini'))) {
    Write-Warning 'installer\config.ini não existe: o Instalador do Cliente vai pedir o config.ini do pendrive no primeiro uso.'
}
Write-Host "`nPronto: $(Join-Path $inst 'saida')" -ForegroundColor Green
