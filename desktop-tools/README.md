# desktop-tools

## Overview
Build, content-preparation and test scripts for the Unity desktop app (Workplace Studio
for Windows), plus three small .NET Framework 4.8 helper programs. Scripts resolve the
repository root as the parent of this folder (`$repoRoot = Split-Path -Parent $PSScriptRoot`;
`path.resolve(<script dir>, '..')`; Python `Path(__file__).resolve().parent.parent`).
Unity Editor `6000.6.7f1` is expected at
`C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe` unless `-UnityEditor` is given.

## Interface
- `Build-Windows.ps1 [-UnityEditor <path>] [-OutputFolder <name>]`: runs `Prepare-DesktopContent.ps1`, then Unity batchmode `-executeMethod WorkplaceStudio.Desktop.Editor.DesktopBuild.BuildWindows -workplaceOutputFolder <name>`. `OutputFolder` defaults to `WorkplaceStudio-Windows` and must match `^[A-Za-z0-9_-]+$` (`Build-Windows.ps1:1-21`).
- `Build-Launcher.ps1 [-Dotnet <path>]`: builds `Launcher/` and copies the exe to the repo root. It uses the portable `../.tools/dotnet/dotnet.exe` (the folder above the repo) when that exists, otherwise `dotnet` (`Build-Launcher.ps1:1-15`).
- `Prepare-DesktopContent.ps1 [-ProjectRoot <path>]`: copies SHA-256-verified GLBs listed in `Assets/_Project/Desktop/Resources/DesktopCatalogue.json`, plus `web-editor/public/guides/piko/piko.glb`, into `Assets/StreamingAssets/WorkplaceStudio/` (`Prepare-DesktopContent.ps1:1-32`).
- `Get-PikoVoice.ps1`: downloads and unpacks sherpa-onnx v2.0.3 (win-x64) and the Kokoro multi-lang v1.0 model (about 365 MB). It needs `python` on PATH (`Get-PikoVoice.ps1:1-20`).
- `Run-HudTour.ps1 -Name <id> [-Only studio|thumbnails|scene|cockpit|library|device-thumbnails] [-Width 1440] [-Height 900] [-Exe <path>] [-SceneEngine E:\Ders\Bitirme\ai3d] [-TimeoutSeconds 360]`: runs the built app with `--hud-tour <out> --fps-log` on isolated data, then lists the PNG screenshots and `Frame time:` log lines (`Run-HudTour.ps1`).
- `Test-Core.ps1 [-ProjectRoot <path>]`: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- <root>` (`Test-Core.ps1:1-4`).
- `Test-Unity.ps1 [-UnityEditor <path>] [-Filter WorkplaceStudio.Tests]`: Unity EditMode tests. It excludes category `LiveGemini` unless `PIKO_TEST_LIVE_CHAT=1`, and builds PikoVoiceHost first when `WORKPLACE_TEST_PIKO_VOICE=1` (`Test-Unity.ps1:1-37`).
- `export-content.mjs`: transpiles `web-editor/src/features/environments/registry.ts` with `web-editor`'s `typescript` package and writes the desktop catalogue (`export-content.mjs:1-54`).
- `prepare-unity-assets.mjs`: creates the desktop scene, URP pipeline copies and deterministic `.meta` GUIDs (`sha256('WorkplaceStudioDesktop/' + relative path)`, first 32 hex characters) under `Assets/_Project/Desktop` (`prepare-unity-assets.mjs:1-77`).
- `verify-desktop.mjs`: read-only asset checks for unique `.meta` GUIDs, scene/pipeline references, catalogue `sourceCommit` and model hashes, pinned `com.unity.cloud.gltfast` / `com.unity.nuget.newtonsoft-json`, and `GLTFAST_KEEP_MESH_DATA;GLTFAST_SAFE` defines (`verify-desktop.mjs:1-45`).
- `create-nursing-room.py`: Blender 5.1/5.2 script, `blender --background --python desktop-tools/create-nursing-room.py`. It builds the Nursing Skills Room and registers it in the catalogue (`create-nursing-room.py:1-266`).
- Child programs:
  - HotspotVideoHost: [./HotspotVideoHost/README.md](./HotspotVideoHost/README.md) - WebView2 YouTube player child window driven over stdin/stdout.
  - Launcher: [./Launcher/README.md](./Launcher/README.md) - `WorkplaceStudio_EnSonSurum.exe`; opens the newest build under `Builds/` and offers to rebuild when sources are newer.
  - PikoVoiceHost: [./PikoVoiceHost/README.md](./PikoVoiceHost/README.md) - Kokoro/sherpa-onnx TTS with a Windows SAPI fallback; one-shot, `--wav` and `--serve` modes.

## Invariants
- `Prepare-DesktopContent.ps1` verifies each source GLB's SHA-256 against the catalogue (`:12-13`). It never overwrites a differing destination unless the source is native `desktop-content/` (`$RefreshGenerated`, `:14-18`, `:27-29`). It rejects destinations that escape `Assets/StreamingAssets/WorkplaceStudio/` (`:9-10`).
- Catalogue `modelUrl` values starting with `desktop-content/` resolve from the repo root; all others resolve under `web-editor/public/` (`Prepare-DesktopContent.ps1:26-28`, `verify-desktop.mjs:29`).
- `export-content.mjs` keeps existing `desktop-content/` catalogue entries and pins `sourceCommit: '8f1c2d68193d802edfafd7663a6f105f1ea33731'` (`export-content.mjs:30`, `:51`). `verify-desktop.mjs:27` asserts the same value.
- `export-content.mjs` requires real GLBs (glTF magic), not Git LFS pointers (`:34`).
- `prepare-unity-assets.mjs` only creates missing files: `.meta`, renderer/pipeline assets and the scene are never overwritten (`:11`, `:27`, `:38`).
- `create-nursing-room.py` replaces any catalogue entry with `environmentId == 'nursing-skills-room'` and inserts the new project first (`:264`).
- `Run-HudTour.ps1` isolates app data with `WORKPLACE_STUDIO_DATA` / `WORKPLACE_STUDIO_PROJECTS`, set at process scope only and restored after launch. For `-Only cockpit` and `-Only library`, it also copies the `-v2` Pist 27 scene and defaults `-TimeoutSeconds` to `720`. A run passes only if the app writes `done.txt` before the timeout.
- `Test-Unity.ps1` deletes the previous results XML before running, so a stale report cannot pass (`:17-18`).

## Side Effects
- WRITE: desktop-tools/Build-Launcher.ps1:10 | `dotnet build` Release output and intermediates | `desktop-tools/Launcher/bin/Release/net48/` and `desktop-tools/Launcher/obj/`
- WRITE: desktop-tools/Build-Launcher.ps1:14 | Copy-Item (overwrite) of `WorkplaceStudio_EnSonSurum.exe` | repo root `WorkplaceStudio_EnSonSurum.exe`
- WRITE: desktop-tools/Build-Windows.ps1:8 | runs Prepare-DesktopContent.ps1 (its writes are listed below) | `Assets/StreamingAssets/WorkplaceStudio/`
- WRITE: desktop-tools/Build-Windows.ps1:14 | New-Item log folder | `Logs/`
- WRITE: desktop-tools/Build-Windows.ps1:16-17 | Unity `-logFile` build log | `Logs/desktop-build.log`
- WRITE: desktop-tools/Build-Windows.ps1:16-19 | Windows player built by the Unity editor method `DesktopBuild.BuildWindows` (outside this folder) | `Builds/<OutputFolder>/` (default `Builds/WorkplaceStudio-Windows/WorkplaceStudio.exe`; the Launcher uses `Builds/WorkplaceStudio-Windows-Latest/`)
- WRITE: desktop-tools/Get-PikoVoice.ps1:5-6 | New-Item voice download folder | `../.tools/sherpa-onnx/` (outside the repo, `E:/Ders/Bitirme/.tools/sherpa-onnx/`)
- WRITE: desktop-tools/Get-PikoVoice.ps1:15 | Invoke-WebRequest archives `sherpa-onnx-v2.0.3-win-x64-shared-MT-Release.tar.bz2` and `kokoro-multi-lang-v1_0.tar.bz2`, skipped if present | `E:/Ders/Bitirme/.tools/sherpa-onnx/<archive>`
- WRITE: desktop-tools/Get-PikoVoice.ps1:17 | python `tarfile.extractall(filter='data')` unpacks both archives | `E:/Ders/Bitirme/.tools/sherpa-onnx/`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1:7 | New-Item content root | `Assets/StreamingAssets/WorkplaceStudio/`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1:20-21 | New-Item parent + Copy-Item of each catalogue GLB | `Assets/StreamingAssets/WorkplaceStudio/<modelFile>` (e.g. `environments/<id>/environment.glb`)
- WRITE: desktop-tools/Prepare-DesktopContent.ps1:16 | Copy-Item -Force refresh of a changed `desktop-content/` GLB | `Assets/StreamingAssets/WorkplaceStudio/<modelFile>`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1:31 | Piko model copy from `web-editor/public/guides/piko/piko.glb` | `Assets/StreamingAssets/WorkplaceStudio/guides/piko.glb`
- WRITE: desktop-tools/Run-HudTour.ps1:25 | Remove-Item -Recurse -Force of previous tour data | `Builds/HudTourData/` (deleted)
- WRITE: desktop-tools/Run-HudTour.ps1:26 | New-Item isolated projects folder | `Builds/HudTourData/Projects/`
- WRITE: desktop-tools/Run-HudTour.ps1:30 | Copy-Item -Recurse of three sample scenes (`ai-roma-gladyator-arenasi-atolye-2319bb`, `ai-arena-ee3fe7`, `ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1`) from `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/` | `Builds/HudTourData/Projects/<sample>/`
- WRITE: desktop-tools/Run-HudTour.ps1:37 | Remove-Item -Recurse -Force of previous run output | `Builds/HudTour/<Name>/` (deleted)
- WRITE: desktop-tools/Run-HudTour.ps1:38 | New-Item run output folder | `Builds/HudTour/<Name>/`
- WRITE: desktop-tools/Run-HudTour.ps1:40-42 | app writes PNG screenshots, `done.txt` and the `-logFile` `player.log` | `Builds/HudTour/<Name>/`
- WRITE: desktop-tools/Run-HudTour.ps1:47-48 | app settings and scenes redirected by env vars during the tour (`SourceLocator.Backfill` fills each copy's `source/`, `:33-34`) | `Builds/HudTourData/` and `Builds/HudTourData/Projects/`
- WRITE: desktop-tools/Test-Core.ps1:3 | `dotnet run` build output of the test project, plus whatever the tests write (outside this folder) | `desktop-tests/bin/`, `desktop-tests/obj/`
- WRITE: desktop-tools/Test-Unity.ps1:11 | `dotnet build` of PikoVoiceHost (only if `WORKPLACE_TEST_PIKO_VOICE=1`) | `Builds/PikoVoiceHost/` (plus `desktop-tools/PikoVoiceHost/obj/`)
- WRITE: desktop-tools/Test-Unity.ps1:16 | New-Item results and log folders | `Builds/DesktopTests/`, `Logs/`
- WRITE: desktop-tools/Test-Unity.ps1:18 | Remove-Item of the stale report | `Builds/DesktopTests/editmode-results.xml` (deleted)
- WRITE: desktop-tools/Test-Unity.ps1:20-22 | Unity `-testResults` NUnit XML and `-logFile` | `Builds/DesktopTests/editmode-results.xml`, `Logs/desktop-tests.log`
- WRITE: desktop-tools/export-content.mjs:52 | mkdir -p | `Assets/_Project/Desktop/Resources/`
- WRITE: desktop-tools/export-content.mjs:53 | catalogue JSON (`formatVersion`, `sourceCommit`, environments with editor zones and hotspots) | `Assets/_Project/Desktop/Resources/DesktopCatalogue.json`
- WRITE: desktop-tools/prepare-unity-assets.mjs:11 | deterministic `.meta` files for every file and folder without one (via `walk`, `:74`) | `Assets/_Project/Desktop/**.meta`
- WRITE: desktop-tools/prepare-unity-assets.mjs:31 | renamed URP renderer/pipeline assets copied from `Assets/_Project/Settings/URP_Renderer.asset` / `URP_Settings.asset` (if missing) | `Assets/_Project/Desktop/Resources/DesktopRenderer.asset`, `Assets/_Project/Desktop/Resources/DesktopPipeline.asset`
- WRITE: desktop-tools/prepare-unity-assets.mjs:36 | mkdir -p | `Assets/_Project/Desktop/Scenes/`
- WRITE: desktop-tools/prepare-unity-assets.mjs:38 | minimal scene YAML with a `DesktopBootstrap` GameObject (if missing) | `Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity`
- WRITE: desktop-tools/prepare-unity-assets.mjs:76 | folder `.meta` (if `Assets/StreamingAssets` exists and has none) | `Assets/StreamingAssets.meta`
- WRITE: desktop-tools/create-nursing-room.py:11 | mkdir -p | `desktop-content/nursing-room/`
- WRITE: desktop-tools/create-nursing-room.py:232 | editable Blender source | `desktop-content/nursing-room/nursing-room.blend`
- WRITE: desktop-tools/create-nursing-room.py:233 | runtime GLB export | `desktop-content/nursing-room/nursing-room.glb`
- WRITE: desktop-tools/create-nursing-room.py:262 | project JSON (zones, hotspots, equipment, bed exercises, model SHA-256) | `desktop-content/nursing-room/project-template.json`
- WRITE: desktop-tools/create-nursing-room.py:265 | rewrites the catalogue in place with the nursing-room entry first | `Assets/_Project/Desktop/Resources/DesktopCatalogue.json`
- Reads: `create-nursing-room.py:151` imports `desktop-content/nursing-room/source/patient-monitor.glb` and `infusion-pump.glb`; `:12` resets the Blender session to factory settings.
- Process launches: Unity.exe batchmode build (`Build-Windows.ps1:17`) and tests (`Test-Unity.ps1:22`), hidden and waited; `dotnet` (`Build-Launcher.ps1:10`, `Test-Core.ps1:3`, `Test-Unity.ps1:11`); `python` (`Get-PikoVoice.ps1:17`); the built `WorkplaceStudio.exe` (`Run-HudTour.ps1:50`), force-stopped on timeout (`:61`).
- Network: `Get-PikoVoice.ps1:8-10` downloads from `github.com/k2-fsa/sherpa-onnx/releases`.
- Env vars read: `WORKPLACE_TEST_PIKO_VOICE`, `PIKO_TEST_LIVE_CHAT` (`Test-Unity.ps1:9`, `:21`). Set for the child process only: `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS`, `WORKPLACE_SCENE_ENGINE` (`Run-HudTour.ps1:47-49`).

## Verification
- Run: `powershell -File desktop-tools/Test-Core.ps1`
- Run: `node desktop-tools/verify-desktop.mjs` (read-only asset checks)
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (needs Unity 6000.6.7f1)
- Run: `dotnet build desktop-tools/Launcher/WorkplaceStudioLauncher.csproj`, `dotnet build desktop-tools/HotspotVideoHost/HotspotVideoHost.csproj`, `dotnet build desktop-tools/PikoVoiceHost/PikoVoiceHost.csproj`
