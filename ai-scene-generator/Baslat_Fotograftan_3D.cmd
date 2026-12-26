@echo off
setlocal
title Fotograftan 3D Ortam
cd /d "%~dp0"

rem Python ortami ve Ollama burada; internet yalniz modeller ilk kez inerken gerekir.
set "HF_HUB_DISABLE_TELEMETRY=1"
set "GRADIO_ANALYTICS_ENABLED=False"
set "OLLAMA_HOST=127.0.0.1:11434"

echo Opening the interface: http://127.0.0.1:7861
echo Close this window to stop it.
".venv\Scripts\python.exe" app.py
pause
