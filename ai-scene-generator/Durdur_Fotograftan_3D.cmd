@echo off
rem Arayuzu ve bu klasorun Ollama kopyasini kapatir; dosyalara dokunmaz.
powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='python.exe'\" | Where-Object { $_.CommandLine -match 'app.py' -and $_.ExecutablePath -like '%~dp0*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }; Get-Process ollama -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '%~dp0*' } | Stop-Process -Force"
echo Kapatildi.
timeout /t 2 >nul
