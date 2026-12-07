@echo off
setlocal
title Fotograftan 3D Ortam
cd /d "%~dp0"

rem Her sey bu klasorde: Python ortami, modeller, Ollama. Internet gerekmez.
set "HF_HOME=%~dp0models\hf"
set "HF_HUB_OFFLINE=1"
set "HF_HUB_DISABLE_TELEMETRY=1"
set "GRADIO_ANALYTICS_ENABLED=False"
set "OLLAMA_MODELS=%~dp0models\ollama"
set "OLLAMA_HOST=127.0.0.1:11434"

rem Ollama calismiyorsa bu klasordeki kopyayi arka planda baslat.
powershell -NoProfile -Command "try { Invoke-WebRequest http://127.0.0.1:11434/api/tags -UseBasicParsing -TimeoutSec 2 | Out-Null; exit 0 } catch { exit 1 }"
if errorlevel 1 (
  echo Ollama baslatiliyor...
  start "" /min "%~dp0ollama\ollama.exe" serve
)

echo Arayuz aciliyor: http://127.0.0.1:7861
echo Kapatmak icin bu pencereyi kapatin.
".venv\Scripts\python.exe" app.py
pause
