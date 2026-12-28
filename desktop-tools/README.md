# desktop-tools

## Overview
Build, content-preparation and test scripts for the Unity desktop app (Dryrun
for Windows), plus three small .NET Framework 4.8 helper programs. Scripts resolve the
repository root as the parent of this folder (`$repoRoot = Split-Path -Parent $PSScriptRoot`;
`path.resolve(<script dir>, '..')`; Python `Path(__file__).resolve().parent.parent`).
Unity Editor `6000.6.7f1` is expected at
`%ProgramFiles%\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe` unless `-UnityEditor` is given.
PowerShell scripts dot-source `Workspace.ps1`, so builds, hosts, launcher, test results, tours, and tools resolve under `<workspace>` when `BITIRME_WORKSPACE` or a `.bitirme-workspace` marker is found, and keep their current repo/`..\.tools` locations otherwise.

## Interface
- `Workspace.ps1`: dot-sourced workspace lookup (`Get-WorkspaceLookup -Start <path>`); sets `$Workspace`, `$WorkspaceRule`, `$StudioData`, `$StudioProjects`, `$BuildsDir`, `$HostsDir`, `$LauncherDir`, `$TestResultsDir`, `$UnityTestsDir`, `$CoreTestsDir`, `$HudTourDir`, `$HudTourDataDir`, `$HomeScreensDir`, and `$ToolsDir`.
- `Test-WorkspaceLookup.ps1`: runs `desktop-tests/workspace-lookup-cases.json` against `Get-WorkspaceLookup` and exits 1 on any mismatch (`Test-WorkspaceLookup.ps1`).
- `Build-Windows.ps1 [-UnityEditor <path>] [-OutputFolder <name>]`: runs `Prepare-DesktopContent.ps1`, then Unity batchmode `-executeMethod WorkplaceStudio.Desktop.Editor.DesktopBuild.BuildWindows -workplaceOutputFolder <BuildsDir>\<name> -workplaceHostsFolder <HostsDir>` (and defaults `WORKPLACE_PIKO_VOICE_SOURCE` to `$ToolsDir\sherpa-onnx` for the process). `OutputFolder` defaults to `WorkplaceStudio-Windows` and must match `^[A-Za-z0-9_-]+$` (`Build-Windows.ps1`).
- `Build-Launcher.ps1 [-Dotnet <path>]`: builds `Launcher/` and copies the exe to `$LauncherDir` (`<workspace>\builds\` or repo root), writing `repo-path.txt` beside it when `$Workspace` is set. It uses the portable `$ToolsDir\dotnet\dotnet.exe` when that exists, otherwise `dotnet` (`Build-Launcher.ps1`).
- `Prepare-DesktopContent.ps1 [-ProjectRoot <path>]`: copies SHA-256-verified GLBs listed in `Assets/_Project/Desktop/Resources/DesktopCatalogue.json`, plus `web-editor/public/guides/piko/piko.glb`, into `Assets/StreamingAssets/WorkplaceStudio/` (`Prepare-DesktopContent.ps1`).
- `Get-PikoVoice.ps1`: downloads and unpacks sherpa-onnx v2.0.3 (win-x64) and the Kokoro multi-lang v1.0 model (about 365 MB) into `$ToolsDir\sherpa-onnx` (`<workspace>\tools\sherpa-onnx` or `..\.tools\sherpa-onnx`). It needs `python` on PATH (`Get-PikoVoice.ps1`).
- `Get-VideoTools.ps1`: downloads and unpacks COLMAP 4.2.1 (`colmap-x64-windows-nocuda.zip`, 128 MB) and Brush 0.3.0 (`brush-app-x86_64-pc-windows-msvc.zip`, 159 MB) into `$ToolsDir\colmap` and `$ToolsDir\brush` (`<workspace>\tools\` or `..\.tools\`), checking each archive against a fixed SHA-256 first (`Get-VideoTools.ps1`).
- `Run-HudTour.ps1 -Name <id> [-Only studio|thumbnails|scene|cockpit|library|device-thumbnails|panels|splat] [-SplatProject <folder>] [-LibraryModel <glb>] [-Theme light|dark] [-Width 1440] [-Height 900] [-Exe <path>] [-SceneEngine <path>] [-TimeoutSeconds 360]`: runs the built app (`$BuildsDir/WorkplaceStudio-Windows/Dryrun.exe` by default) with `--hud-tour <out> --fps-log` (plus `--splat-project <folder>` when `-Only splat`, and `--theme <Theme>` when set) on isolated data in `$HudTourDataDir`, copying samples from `$StudioProjects` and optionally setting `WORKPLACE_SCENE_ENGINE` when `-SceneEngine` is non-empty, then lists the PNG screenshots and `Frame time:` log lines (`Run-HudTour.ps1`).
- `Show-HomeScreens.ps1 [-Match <pattern>] [-Theme light|dark] [-HomeLine 0..5] [-Source <path>] [-TimeoutSeconds 90]`: captures the home-screen opening descent and first tour stop across every catalogue scene and `<Source>\Projects\` user scene (default `$StudioData`), stitching them into `$HomeScreensDir\sheet.png` to inspect `HomeFraming` and `HomeTitle`; paired with the `.claude/skills/home-title/SKILL.md` workflow (`Show-HomeScreens.ps1`).
- `Test-Core.ps1 [-ProjectRoot <path>]`: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- <root> <CoreTestsDir>` (`Test-Core.ps1`).
- `Test-Unity.ps1 [-UnityEditor <path>] [-Filter WorkplaceStudio.Tests]`: Unity EditMode tests writing results to `$UnityTestsDir\editmode-results.xml`. It excludes category `LiveGemini` unless `PIKO_TEST_LIVE_CHAT=1`, and builds PikoVoiceHost into `$HostsDir\PikoVoiceHost` first when `WORKPLACE_TEST_PIKO_VOICE=1` (`Test-Unity.ps1`).
- `export-content.mjs`: transpiles `web-editor/src/features/environments/registry.ts` with `web-editor`'s `typescript` package and writes the desktop catalogue (`export-content.mjs:1-54`).
- `prepare-unity-assets.mjs`: creates the desktop scene, URP pipeline copies and deterministic `.meta` GUIDs (`sha256('WorkplaceStudioDesktop/' + relative path)`, first 32 hex characters) under `Assets/_Project/Desktop` (`prepare-unity-assets.mjs:1-77`).
- `verify-desktop.mjs`: read-only asset checks for unique `.meta` GUIDs, scene/pipeline references, catalogue `sourceCommit` and model hashes, pinned `com.unity.cloud.gltfast` / `com.unity.nuget.newtonsoft-json`, and `GLTFAST_KEEP_MESH_DATA;GLTFAST_SAFE` defines (`verify-desktop.mjs:1-45`).
- `create-nursing-room.py`: Blender 5.1/5.2 script, `blender --background --python desktop-tools/create-nursing-room.py`. It builds the Nursing Skills Room and registers it in the catalogue (`create-nursing-room.py:1-266`).
- Child programs:
  - HotspotVideoHost: [./HotspotVideoHost/README.md](./HotspotVideoHost/README.md) - WebView2 YouTube player child window driven over stdin/stdout.
  - Launcher: [./Launcher/README.md](./Launcher/README.md) - `WorkplaceStudio_EnSonSurum.exe`; opens the newest build under `Builds/` (or its own folder) and offers to rebuild when sources are newer.
  - PikoVoiceHost: [./PikoVoiceHost/README.md](./PikoVoiceHost/README.md) - Kokoro/sherpa-onnx TTS with a Windows SAPI fallback; one-shot, `--wav` and `--serve` modes.

## Invariants
- `Prepare-DesktopContent.ps1` verifies each source GLB's SHA-256 against the catalogue. It never overwrites a differing destination unless the source is native `desktop-content/` (`$RefreshGenerated`, `:14-18`, `:27-29`). It rejects destinations that escape `Assets/StreamingAssets/WorkplaceStudio/`.
- Catalogue `modelUrl` values starting with `desktop-content/` resolve from the repo root; all others resolve under `web-editor/public/` (`Prepare-DesktopContent.ps1`, `verify-desktop.mjs:29`).
- `export-content.mjs` keeps existing `desktop-content/` catalogue entries and pins `sourceCommit: '8f1c2d68193d802edfafd7663a6f105f1ea33731'` (`export-content.mjs:30`, `:51`). `verify-desktop.mjs:27` asserts the same value.
- `export-content.mjs` requires real GLBs (glTF magic), not Git LFS pointers.
- `prepare-unity-assets.mjs` only creates missing files: `.meta`, renderer/pipeline assets and the scene are never overwritten (`:11`, `:27`, `:38`).
- `create-nursing-room.py` replaces any catalogue entry with `environmentId == 'nursing-skills-room'` and inserts the new project first.
- `Run-HudTour.ps1` isolates app data with `WORKPLACE_STUDIO_DATA` / `WORKPLACE_STUDIO_PROJECTS`, set at process scope only and restored after launch. For `-Only cockpit` and `-Only library`, it also copies the `-v2` Pist 27 scene and defaults `-TimeoutSeconds` to `720`. For `-Only splat`, `-SplatProject <folder>` is required and passed as `--splat-project`; to write the synthetic room project, set `SPLAT_ROOM_OUT` to the parent folder and run `powershell -File desktop-tools/Test-Unity.ps1 -Filter WorkplaceStudio.Tests.SplatRoomFixtureTests.WriteTourProject`. A run passes only if the app writes `done.txt` before the timeout.
- `Show-HomeScreens.ps1` requires `$BuildsDir/WorkplaceStudio-Windows/Dryrun.exe` and aborts if `Dryrun` is running. It reads `Assets/_Project/Desktop/Resources/DesktopCatalogue.json` and `<Source>/Projects/*/project.json`, isolates data via process-scoped `WORKPLACE_STUDIO_DATA` / `WORKPLACE_STUDIO_PROJECTS` without modifying `<Source>`, and kills each 1920×1080 `--hud-tour-only studio` run once `studio-01-home.png` appears (or at `TimeoutSeconds`).
- `Test-Unity.ps1` deletes the previous results XML before running, so a stale report cannot pass.

## Side Effects
- WRITE: desktop-tools/Build-Launcher.ps1 | `dotnet build` Release output and intermediates | `desktop-tools/Launcher/bin/Release/net48/` and `desktop-tools/Launcher/obj/`
- WRITE: desktop-tools/Build-Launcher.ps1 | Copy-Item (overwrite) of `WorkplaceStudio_EnSonSurum.exe` (and `repo-path.txt` when `$Workspace` is set) | `$LauncherDir/WorkplaceStudio_EnSonSurum.exe` (`<workspace>/builds/` or repo root)
- WRITE: desktop-tools/Build-Windows.ps1 | runs Prepare-DesktopContent.ps1 (its writes are listed below) | `Assets/StreamingAssets/WorkplaceStudio/`
- WRITE: desktop-tools/Build-Windows.ps1 | New-Item log folder | `Logs/`
- WRITE: desktop-tools/Build-Windows.ps1 | Unity `-logFile` build log | `Logs/desktop-build.log`
- WRITE: desktop-tools/Build-Windows.ps1 | Windows player and hosts built by the Unity editor method `DesktopBuild.BuildWindows` (outside this folder) | `$BuildsDir/<OutputFolder>/` (default `<OutputFolder>` = `WorkplaceStudio-Windows`) and `$HostsDir/{HotspotVideoHost,PikoVoiceHost}/`
- WRITE: desktop-tools/Get-PikoVoice.ps1 | New-Item voice download folder | `$ToolsDir/sherpa-onnx/` (`<workspace>/tools/sherpa-onnx/` or `../.tools/sherpa-onnx/`)
- WRITE: desktop-tools/Get-PikoVoice.ps1 | Invoke-WebRequest archives `sherpa-onnx-v2.0.3-win-x64-shared-MT-Release.tar.bz2` and `kokoro-multi-lang-v1_0.tar.bz2`, skipped if present | `$ToolsDir/sherpa-onnx/<archive>`
- WRITE: desktop-tools/Get-PikoVoice.ps1 | python `tarfile.extractall(filter='data')` unpacks both archives | `$ToolsDir/sherpa-onnx/`
- WRITE: desktop-tools/Get-VideoTools.ps1 | New-Item archive download cache | `$ToolsDir/dl/` (`<workspace>/tools/dl/` or `../.tools/dl/`)
- WRITE: desktop-tools/Get-VideoTools.ps1 | Invoke-WebRequest archives `colmap-x64-windows-nocuda.zip` (128 MB) and `brush-app-x86_64-pc-windows-msvc.zip` (159 MB), skipped if present and deleted on SHA-256 mismatch | `$ToolsDir/dl/<archive>`
- WRITE: desktop-tools/Get-VideoTools.ps1 | Expand-Archive unpacks both tools (replaces an existing folder if its executable is missing) | `$ToolsDir/colmap/`, `$ToolsDir/brush/`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1 | New-Item content root | `Assets/StreamingAssets/WorkplaceStudio/`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1 | New-Item parent + Copy-Item of each catalogue GLB | `Assets/StreamingAssets/WorkplaceStudio/<modelFile>` (e.g. `environments/<id>/environment.glb`)
- WRITE: desktop-tools/Prepare-DesktopContent.ps1 | Copy-Item -Force refresh of a changed `desktop-content/` GLB | `Assets/StreamingAssets/WorkplaceStudio/<modelFile>`
- WRITE: desktop-tools/Prepare-DesktopContent.ps1 | Piko model copy from `web-editor/public/guides/piko/piko.glb` | `Assets/StreamingAssets/WorkplaceStudio/guides/piko.glb`
- WRITE: desktop-tools/Run-HudTour.ps1 | Remove-Item -Recurse -Force of previous tour data | `$HudTourDataDir/` (deleted)
- WRITE: desktop-tools/Run-HudTour.ps1 | New-Item isolated projects folder | `$HudTourDataDir/Projects/`
- WRITE: desktop-tools/Run-HudTour.ps1 | Copy-Item -Recurse of three sample scenes (`ai-roma-gladyator-arenasi-atolye-2319bb`, `ai-arena-ee3fe7`, `ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1`), plus `ai-pist-27*-v2` for `-Only cockpit` and `-Only library`, from `$StudioProjects`; `scenes/training-room` and `scenes/hasan-room-4` for `-Only library` | `$HudTourDataDir/Projects/<sample>/`
- WRITE: desktop-tools/Run-HudTour.ps1 | Remove-Item -Recurse -Force of previous run output | `$HudTourDir/<Name>/` (deleted)
- WRITE: desktop-tools/Run-HudTour.ps1 | New-Item run output folder | `$HudTourDir/<Name>/`
- WRITE: desktop-tools/Run-HudTour.ps1 | app writes PNG screenshots, `done.txt` and the `-logFile` `player.log` | `$HudTourDir/<Name>/`
- WRITE: desktop-tools/Run-HudTour.ps1 | app settings and scenes redirected by env vars during the tour | `$HudTourDataDir/` and `$HudTourDataDir/Projects/`
- WRITE: desktop-tools/Show-HomeScreens.ps1 | Remove-Item -Recurse -Force of previous output | `$HomeScreensDir/` (deleted)
- WRITE: desktop-tools/Show-HomeScreens.ps1 | New-Item + Copy-Item of `<Source>/Projects/*` | `$HomeScreensDir/data/Projects/`
- WRITE: desktop-tools/Show-HomeScreens.ps1 | `[IO.File]::WriteAllText` per-scene `recent.json` (`key`, `openedUtc`) | `$HomeScreensDir/data/recent.json`
- WRITE: desktop-tools/Show-HomeScreens.ps1 | `Dryrun.exe` (`--hud-tour`, `-logFile`) writes tour shots and log | `$HomeScreensDir/tour-<name>/` (`studio-00-descent.png`, `studio-01-home.png`, `player.log`)
- WRITE: desktop-tools/Show-HomeScreens.ps1 | `System.Drawing.Bitmap` stitches `800×450` descent + home pairs into one contact sheet | `$HomeScreensDir/sheet.png`
- WRITE: desktop-tools/Test-Core.ps1 | `dotnet run` build output of the test project, plus whatever the tests write under `$CoreTestsDir` | `desktop-tests/bin/`, `desktop-tests/obj/`, `$CoreTestsDir/`
- WRITE: desktop-tools/Test-Unity.ps1 | `dotnet build` of PikoVoiceHost (only if `WORKPLACE_TEST_PIKO_VOICE=1`) | `$HostsDir/PikoVoiceHost/` (plus `desktop-tools/PikoVoiceHost/obj/`)
- WRITE: desktop-tools/Test-Unity.ps1 | New-Item results and log folders | `$UnityTestsDir/`, `Logs/`
- WRITE: desktop-tools/Test-Unity.ps1 | Remove-Item of the stale report | `$UnityTestsDir/editmode-results.xml` (deleted)
- WRITE: desktop-tools/Test-Unity.ps1 | Unity `-testResults` NUnit XML and `-logFile` | `$UnityTestsDir/editmode-results.xml`, `Logs/desktop-tests.log`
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
- Process launches: Unity.exe batchmode build (`Build-Windows.ps1`) and tests (`Test-Unity.ps1`), hidden and waited; `dotnet` (`Build-Launcher.ps1`, `Test-Core.ps1`, `Test-Unity.ps1`); `python` (`Get-PikoVoice.ps1`); the built `Dryrun.exe` (`Run-HudTour.ps1`, `Show-HomeScreens.ps1`), force-stopped on timeout (or once `studio-01-home.png` exists in `Show-HomeScreens.ps1`).
- Network: `Get-PikoVoice.ps1` downloads from `github.com/k2-fsa/sherpa-onnx/releases`; `Get-VideoTools.ps1` downloads from `github.com/colmap/colmap/releases` and `github.com/ArthurBrussee/brush/releases`.
- Env vars read: `BITIRME_WORKSPACE`, `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (`Workspace.ps1`), `WORKPLACE_TEST_PIKO_VOICE`, `PIKO_TEST_LIVE_CHAT` (`Test-Unity.ps1`). Set for the child process only: `WORKPLACE_PIKO_VOICE_SOURCE` (`Build-Windows.ps1`, if unset), `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS`, and optional `WORKPLACE_SCENE_ENGINE` (`Run-HudTour.ps1`), `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (`Show-HomeScreens.ps1`).
- `Test-WorkspaceLookup.ps1` creates and removes temporary trees under `%TEMP%\ws-lookup-<guid>`.

## Verification
- Run: `powershell -File desktop-tools/Test-Core.ps1`
- Run: `powershell -File desktop-tools/Test-WorkspaceLookup.ps1`
- Run: `node desktop-tools/verify-desktop.mjs` (read-only asset checks)
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (needs Unity 6000.6.7f1)
- Run: `dotnet build desktop-tools/Launcher/WorkplaceStudioLauncher.csproj`, `dotnet build desktop-tools/HotspotVideoHost/HotspotVideoHost.csproj`, `dotnet build desktop-tools/PikoVoiceHost/PikoVoiceHost.csproj`
