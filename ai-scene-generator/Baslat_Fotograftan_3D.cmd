@echo off
setlocal
title Fotograftan 3D Ortam
cd /d "%~dp0"

rem Python ortami ve Ollama burada; internet gerekmez.
set "HF_HUB_OFFLINE=1"
set "HF_HUB_DISABLE_TELEMETRY=1"
set "GRADIO_ANALYTICS_ENABLED=False"
set "OLLAMA_HOST=127.0.0.1:11434"

echo Arayuz aciliyor: http://127.0.0.1:7861
echo Kapatmak icin bu pencereyi kapatin.
".venv\Scripts\python.exe" app.py
pause
