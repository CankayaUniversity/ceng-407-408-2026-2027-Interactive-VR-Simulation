@echo off
setlocal
title Sahne Atolyesi
cd /d "%~dp0"

rem Tamamen yerel calisir. Claude anahtari kodda DEGIL: "ant auth login", sistem ortam degiskeni
rem ANTHROPIC_API_KEY ya da git'e girmeyen web\.env.local dosyasi kullanilir. Anahtar yoksa site yerel anlatimla calisir.
set "HF_HUB_OFFLINE=1"
set "HF_HUB_DISABLE_TELEMETRY=1"
set "OLLAMA_HOST=127.0.0.1:11434"

echo Sahne Atolyesi aciliyor: http://127.0.0.1:7862
start "" http://127.0.0.1:7862
".venv\Scripts\python.exe" -m web.server
pause
