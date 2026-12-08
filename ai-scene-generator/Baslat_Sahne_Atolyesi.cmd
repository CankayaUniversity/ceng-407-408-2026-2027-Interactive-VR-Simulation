@echo off
setlocal
title Sahne Atolyesi
cd /d "%~dp0"

rem Yerel modeller bu klasorde. Claude anahtari kodda DEGIL: "ant auth login", sistem ortam degiskeni
rem ANTHROPIC_API_KEY ya da git'e girmeyen web\.env.local dosyasi kullanilir. Anahtar yoksa site yerel anlatimla calisir.
set "HF_HOME=%~dp0models\hf"
set "HF_HUB_OFFLINE=1"
set "HF_HUB_DISABLE_TELEMETRY=1"
set "OLLAMA_MODELS=%~dp0models\ollama"
set "OLLAMA_HOST=127.0.0.1:11434"

powershell -NoProfile -Command "try { Invoke-WebRequest http://127.0.0.1:11434/api/tags -UseBasicParsing -TimeoutSec 2 | Out-Null; exit 0 } catch { exit 1 }"
if errorlevel 1 (
  echo Ollama baslatiliyor...
  start "" /min "%~dp0ollama\ollama.exe" serve
)

echo Sahne Atolyesi aciliyor: http://127.0.0.1:7862
start "" http://127.0.0.1:7862
".venv\Scripts\python.exe" -m web.server
pause
