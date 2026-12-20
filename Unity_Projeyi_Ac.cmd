@echo off
setlocal
set "UNITY_REL=Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe"
set "WORKPLACE_UNITY_EDITOR=%ProgramFiles%\%UNITY_REL%"
rem Unity Hub may have been told to install editors elsewhere: ask its secondaryInstallPath.json.
if not exist "%WORKPLACE_UNITY_EDITOR%" if exist "%APPDATA%\UnityHub\secondaryInstallPath.json" (
  for /f "usebackq delims=" %%P in (`powershell -NoProfile -Command "(Get-Content -Raw '%APPDATA%\UnityHub\secondaryInstallPath.json' | ConvertFrom-Json)"`) do (
    if exist "%%P\6000.6.7f1\Editor\Unity.exe" set "WORKPLACE_UNITY_EDITOR=%%P\6000.6.7f1\Editor\Unity.exe"
  )
)
if not "%~1"=="" set "WORKPLACE_UNITY_EDITOR=%~1"
if not exist "%WORKPLACE_UNITY_EDITOR%" (
  echo Unity Editor 6000.6.7f1 bulunamadi.
  echo Once Unity Hub kurulumu ve Editor kurulumunu tamamlayin.
  echo Belgeler: docs\DESKTOP_APP.md
  pause
  exit /b 1
)
start "Unity - Dryrun" "%WORKPLACE_UNITY_EDITOR%" -projectPath "%~dp0."
