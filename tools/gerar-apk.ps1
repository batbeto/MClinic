# Gera o app Android do celular da Dra. (Econcenter-Celular.apk) e põe onde o instalador e o programa o encontram.
#   powershell -ExecutionPolicy Bypass -File tools/gerar-apk.ps1
# Na primeira vez instala o necessário: o workload "android" do .NET (o Windows pede permissão de administrador uma vez),
# o Android SDK e o Java em %LOCALAPPDATA% (caminho sem espaços). Leva alguns minutos e baixa cerca de 1 GB.
# Assinatura: chave de depuração deste computador (%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore).
# Para atualizar o app no celular sem desinstalar, gere sempre neste mesmo computador.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $raiz 'src\Econcenter.Celular\Econcenter.Celular.csproj'
$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$jdk = Join-Path $env:LOCALAPPDATA 'dotnet-android\jdk'

$workloads = (dotnet workload list) -join "`n"
if ($workloads -notmatch '(?m)^\s*android\s') {
    Write-Host '=== Instalando o workload android do .NET (o Windows vai pedir permissão) ==='
    $p = Start-Process dotnet -ArgumentList 'workload', 'install', 'android' -Verb RunAs -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw 'Não consegui instalar o workload android do .NET.' }
}

Write-Host '=== Android SDK e Java (só baixa na primeira vez) ==='
dotnet build $proj -t:InstallAndroidDependencies -f net10.0-android "-p:AndroidSdkDirectory=$sdk" "-p:JavaSdkDirectory=$jdk" -p:AcceptAndroidSDKLicenses=True -nologo -v:m
if ($LASTEXITCODE -ne 0) { throw 'Não consegui instalar o Android SDK e o Java.' }

Write-Host '=== Gerando o APK ==='
$inicio = Get-Date
dotnet publish $proj -c Release -f net10.0-android "-p:AndroidSdkDirectory=$sdk" "-p:JavaSdkDirectory=$jdk" -nologo -v:m
if ($LASTEXITCODE -ne 0) { throw 'A geração do APK falhou.' }
$apk = Get-ChildItem (Join-Path $raiz 'src\Econcenter.Celular\bin\Release') -Recurse -Filter '*-Signed.apk' |
    Where-Object { $_.LastWriteTime -ge $inicio.AddMinutes(-1) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $apk) { throw 'Não achei o APK assinado.' }

$redist = Join-Path $raiz 'installer\redist'
New-Item -ItemType Directory -Force $redist | Out-Null
Copy-Item $apk.FullName (Join-Path $redist 'Econcenter-Celular.apk') -Force
# o programa (Debug, Release ou publicado) também oferece o app no Wi-Fi da clínica
Get-ChildItem (Join-Path $raiz 'src\Econcenter.Desktop\bin') -Recurse -Filter 'Econcenter.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { Copy-Item $apk.FullName (Join-Path $_.DirectoryName 'Econcenter-Celular.apk') -Force }
$pub = Join-Path $raiz 'installer\publish\cliente'
if (Test-Path $pub) { Copy-Item $apk.FullName (Join-Path $pub 'Econcenter-Celular.apk') -Force }
Write-Host ('Pronto: installer\redist\Econcenter-Celular.apk ({0:N1} MB)' -f ($apk.Length / 1MB))
