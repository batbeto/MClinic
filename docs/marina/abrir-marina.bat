@echo off
rem Abre a pagina de teste da Marina em http://localhost:8765 (assim o navegador libera o microfone)
rem no Microsoft Edge, que tem as vozes naturais femininas Francisca e Thalita.
cd /d "%~dp0"
start "Marina - servidor local (feche esta janela para parar)" powershell -NoProfile -ExecutionPolicy Bypass -Command "$l=New-Object Net.HttpListener; $l.Prefixes.Add('http://localhost:8765/'); $l.Start(); Write-Host 'Marina em http://localhost:8765 - feche esta janela para parar'; while($l.IsListening){ $c=$l.GetContext(); $b=[IO.File]::ReadAllBytes((Join-Path '%~dp0' 'Marina-teste-de-voz.html')); $c.Response.ContentType='text/html; charset=utf-8'; $c.Response.OutputStream.Write($b,0,$b.Length); $c.Response.Close() }"
timeout /t 2 >nul
start "" msedge "http://localhost:8765/"
if errorlevel 1 start "" "http://localhost:8765/"
