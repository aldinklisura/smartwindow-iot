@echo off
title Smart Window server
cd /d "%~dp0"

rem --- javni link za druge (Cloudflare Tunnel); adresa se prikazuje na dashboardu u bocnoj traci ---
set "PATH=%PATH%;%LOCALAPPDATA%\Microsoft\WinGet\Links;%ProgramFiles(x86)%\cloudflared;%ProgramFiles%\cloudflared"
del /q tunnel.log >nul 2>&1
where cloudflared >nul 2>&1
if errorlevel 1 goto notunnel
start "Javni link (tunel)" /min cmd /c "cloudflared tunnel --url http://localhost:5131 --logfile tunnel.log"
goto run
:notunnel
echo [!] cloudflared nije pronadjen - javni link nece biti dostupan. Instalacija: winget install --id Cloudflare.cloudflared

:run
start "" cmd /c "timeout /t 6 >nul & start http://localhost:5131"
dotnet run --urls "http://0.0.0.0:5131"
pause
