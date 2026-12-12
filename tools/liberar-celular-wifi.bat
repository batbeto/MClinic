@echo off
rem Libera o celular da Dra. no Wi-Fi da clinica neste computador (portas 8443 e 8480, so rede privada).
rem Clique com o botao direito e escolha "Executar como administrador". O instalador novo ja faz isso sozinho.
netsh advfirewall firewall delete rule name="Econcenter - celular da Dra." >nul 2>&1
netsh advfirewall firewall add rule name="Econcenter - celular da Dra." dir=in action=allow protocol=TCP localport=8443,8480 profile=private,domain
if errorlevel 1 (echo Precisa executar como administrador.) else (echo Pronto: o celular ja pode falar com este computador no Wi-Fi da clinica.)
pause
