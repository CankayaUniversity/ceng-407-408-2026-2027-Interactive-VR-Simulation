# Workspace layout: one place for inputs, outputs, builds and tools

Status: draft after EGM review (Stages 5-9, reports in `docs/designs/reviews/2026-12-18-workspace-layout/`)
Scope: the `interactive-vr-simulation` repo and the folder around it, `E:\Ders\Bitirme`.

## Terms

| Term | Meaning |
|---|---|
| Studio | Workplace Studio, the Unity desktop app (`Assets/_Project/Desktop`). Core = its engine-free C# assembly; Runtime = its Unity adapters. |
| Scene engine | The Python photo-to-3D generator (`ai-scene-generator/`). Studio starts it as a child process. Never "the engine" alone, to avoid confusion with Unity. |
| Atelier | The scene engine's job flow: one job folder per generated scene (photo, request, stage shots, `scene.py`, `out\scene.glb`). |
| `source\` | A folder inside each Studio project holding what the scene was built from: photos, stage shots 1-7, `scene.py`, `build.json`. It lets a scene be revised later. |
| Backfill | `SourceLocator.Backfill`: copies `source\` files for older projects from scene-engine output. |
| Piko | Studio's AI assistant (Gemini chat and voice). |
| HUD tour | A scripted Studio run that takes screenshots (`desktop-tools/Run-HudTour.ps1`). |
| Launcher | `WorkplaceStudio_EnSonSurum.exe` (`desktop-tools/Launcher`): opens the newest Studio build and offers to rebuild. |
| Hosts | Helper executables Studio starts: `PikoVoiceHost`, `HotspotVideoHost`. |
| MSIX redirect | Processes started from an MSIX-packaged app (here: the AI assistant app used for development) have their `%LOCALAPPDATA%` writes redirected to a per-package folder. Studio, started normally, never sees those files. Observed on this machine. |
| graphify | The code-graph tool used for navigation; it indexes the repo except paths in `.graphifyignore`. |

## 1. Problem

Generated files land in many places. No file records which tool wrote it, and no rule says which outputs are safe to delete.

| Today | Written or read by | Problem |
|---|---|---|
| `ai3d\output\<env_id>\` (45 scenes), `ai3d\output\_atelier\<job>\`, `ai3d\output\_uploads\` | `photo2scene/pipeline.py`, `web/atelier.py`, `web/server.py`, `web/engine.py`; read by `Core/SourceLocator.cs` | Output sits next to the code, in a copy outside git. |
| `ai3d\samples\uretilen_<time>.jpg` | `app.py` | Generated photos mixed with input samples. |
| `ai3d\blender\out\` | `blender/living_room.py`, `bedroom.py`, `atelier_kit.py` | Default output inside the code folder. |
| `ai3d\models\` (about 18 GB) | `photo2scene/__init__.py` (`HF_HOME`), `web/engine.py`, `Baslat_*.cmd` (`OLLAMA_MODELS`) | Downloaded models inside the code copy that is being retired. |
| `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\Projects\` | `photo2scene/pipeline.py`, `web/jobs.py`, `blender/to_studio.py` | The scene engine hard-codes Studio's folder and ignores `WORKPLACE_STUDIO_DATA`, which Studio honours. Under the MSIX redirect, Studio cannot see these writes. |
| `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json` | `Core/TrainingData.cs` (`PikoAiConfig`) | Hard-coded; holds the Gemini key in plain text. |
| `%LOCALAPPDATA%\SahneAtolyesi\` (keys, `settings.json`) | `web/keystore.py` | A second vendor folder. |
| `<repo>\Builds\` (player, hosts, test results, HUD tour) | `DesktopBuild.cs`, `WebGLBuildTool.cs`, `desktop-tools/*.ps1`, `desktop-tests/Program.cs`, Launcher | Builds, test results and screenshots in one folder. |
| `<repo>\WorkplaceStudio_EnSonSurum.exe` | `desktop-tools/Build-Launcher.ps1` | Build output in the repo root. |
| `E:\Ders\Bitirme\.tools\` (sherpa-onnx, dotnet) | `Get-PikoVoice.ps1`; read by `DesktopBuild.cs`, `Build-Launcher.ps1` | Downloaded tools outside any defined folder. |
| `E:\Ders\Simulation\...` | `Assets/Models/Cockpit/generate_cockpit.py` (input textures and output) | Dead absolute paths to an old project location. |
| `E:\Ders\Bitirme\*.jpg`, `*.png`, `*.jpeg`, `*.dll.*` | manual copies | Input photos, one-off renders and backups share the root. |
| `E:\Ders\Bitirme\ai3d\` and `ai-scene-generator\` | Unity accepts either (`Core/SceneEngine.cs`, `FolderNames`) | Two copies of the scene-engine source; nothing records which is current. |

The exact list of writes, with file and line, is the `## Side Effects` section of each directory `README.md`.

## 2. Goals, non-goals and decisions

**Goal (testable):** after migration, no program writes outside `workspace\`, the secret folder, or the "stays" list in section 3, and every folder in `workspace\` is marked keep or disposable.

**Non-goals:** deleting or pruning uploads and job folders; a setup script for teammates (a clone without a workspace keeps the current locations, see rule 3); moving Unity-owned folders (`Library\`, `Logs\`); changing how Studio projects are stored inside a project folder.

**Decisions by the project owner (2026-12-18):**
1. One workspace for generated files, input photos, Studio data, models, builds, test results and downloaded tools; every reader is changed.
2. The git copy `ai-scene-generator` is the only scene-engine source; `ai3d` is retired.
3. One DPAPI-encrypted secret store outside the workspace for every API key; no plain-text keys on Windows.

**Alternatives for the open layout choices:**
- Workspace inside the repo (gitignored) instead of beside it: rejected, because the repo would carry 18 GB of models and graphify, search and `git status` would all have to skip it.
- `models\` beside the scene engine like `.venv\`: rejected, because the models are data, not program files, and must survive deleting and recreating the engine folder.
- Secrets in Windows Credential Manager instead of DPAPI files: rejected; the Python side already uses DPAPI files, so only the folder and format change.

## 3. Layout

```text
E:\Ders\Bitirme\workspace\                  (BITIRME_WORKSPACE points here)
  .bitirme-workspace          marker, empty                           keep
  inputs\photos\              was E:\Ders\Bitirme\*.jpg, *.jpeg       keep (owner's photos; no code reads it)
  studio\                     Studio data root                        keep
    Projects\                 was %LOCALAPPDATA%\Cengaverler\WorkplaceStudio\Projects\
    Thumbnails\, PikoVoice\, Library\, recent.json, studio-settings.json, scene-engine.json,
    piko-ai.json (model only), scene-engine-settings.json (was SahneAtolyesi\settings.json)
  engine\                                                             disposable
    scenes\<env_id>\          was ai3d\output\<env_id>\
    jobs\<job>\               was ai3d\output\_atelier\<job>\
    uploads\                  was ai3d\output\_uploads\
    generated\                was ai3d\samples\uretilen_*.jpg
    blender\                  was ai3d\blender\out\
  models\                     was ai3d\models\                        disposable (downloads again)
  builds\                                                             disposable
    WorkplaceStudio_EnSonSurum.exe, repo-path.txt   Launcher, was <repo>\ root
    <OutputFolder>\           was <repo>\Builds\<OutputFolder>\ (WorkplaceStudio-Windows, -Latest)
    WebGL\                    was <repo>\Builds\WebGL\
    hosts\                    was <repo>\Builds\PikoVoiceHost\, HotspotVideoHost\
  test-results\                                                       disposable
    unity\                    was <repo>\Builds\DesktopTests\
    desktop-core\             was <repo>\Builds\DesktopCoreTests\
    hud-tour\<name>\          was <repo>\Builds\HudTour\
    hud-tour-data\            was <repo>\Builds\HudTourData\
  tools\                      was E:\Ders\Bitirme\.tools\             disposable (downloads again)
  archive\                    was E:\Ders\Bitirme\*.dll.*, *.png      keep (manual backups and one-off renders)

%LOCALAPPDATA%\Cengaverler\Secrets\<provider>.key    provider = gemini | claude
```

Stays where it is:
- Source code, tests, `samples\` (read-only sample photos), `desktop-content\`.
- Unity-owned `Library\` and `Logs\` (the Editor writes its own logs there; build and test logs stay there too, see section 9).
- The scene engine's `.venv\` (recreated in the git copy, never copied: it holds absolute paths) and `ollama\` (program files, copied).
- .NET `bin\` and `obj\` folders, `node_modules\`.
- `Assets\StreamingAssets\WorkplaceStudio\`, `Assets\_Project\Desktop\Resources\` (build inputs Unity needs inside the project).
- `research\monocular-3d-reconstruction\.local\` (gitignored render cache of a research tool; disposable).

The player keeps its own copy of `HotspotVideoHost\` beside `WorkplaceStudio.exe`, because `YoutubeVideoHost.cs` starts it relative to the player.

## 4. Rules for code

### 4.1 Lookup rules

Every value resolves by the first rule that applies:

| Value | Rule 1: env var | Rule 2: marker found | Rule 3: no workspace |
|---|---|---|---|
| Workspace root | `BITIRME_WORKSPACE` (the `workspace` folder itself) | the folder that contains `.bitirme-workspace` | none |
| Studio data root | `WORKPLACE_STUDIO_DATA`, else `<BITIRME_WORKSPACE>\studio` | `<ws>\studio` | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` |
| Studio projects | `WORKPLACE_STUDIO_PROJECTS`, else `<data root>\Projects` | `<data root>\Projects` | `<data root>\Projects` |
| Scene-engine output | `<BITIRME_WORKSPACE>\engine\...` | `<ws>\engine\...` | `<scene engine>\output\...` (current location) |
| Models, tools, builds, test results | `<BITIRME_WORKSPACE>\...` | `<ws>\...` | current locations |
| Secret folder | none | none | always `%LOCALAPPDATA%\Cengaverler\Secrets` |

Rule 2 walks up from a start folder: if a folder contains `.bitirme-workspace`, that folder is the workspace; if it contains `workspace\.bitirme-workspace`, its `workspace` subfolder is. The start folder comes from the caller, never the process path (in the Unity Editor the process is `Unity.exe`):
- Studio Runtime: `Directory.GetParent(Application.dataPath)` (the project folder in the Editor, the build folder in a player; the scene engine is found from the same folder, `DesktopPhotoScene.cs:62`).
- Python: the `ai-scene-generator` folder.
- PowerShell: the repo root.

Each program logs the chosen root and rule once at start. A Studio that finds no marker on a machine that has one (for example a build copied elsewhere) uses rule 3; the log line shows this.

**Studio passes its answer to the scene engine.** At both process starts in `DesktopPhotoScene.cs` (status: lines 115-119; run/revise: lines 269-276), Studio sets `BITIRME_WORKSPACE` (when it has one), `WORKPLACE_STUDIO_DATA` and `WORKPLACE_STUDIO_PROJECTS` from its own resolved values. The scene engine never computes Studio's folders when Studio started it.

**Job folders.** The scene engine already returns `job_dir` (`web/atelier.py:151`, `web/revise.py:149`; emitted at `web/jobs.py:136`) and `SceneEngine` stores it as `JobFolder` (`SceneEngine.cs:138`). The fallback that builds `output\_atelier\<job>` (`DesktopPhotoScene.cs:428-429`) is deleted. `web/engine.py` (`OUTPUT`, `with_paths`) builds stage-image paths from `paths.py`, so `SceneSource.SaveFromJob` keeps finding them after the move. After migration step 5, C# holds no copy of the scene-engine folder layout.

### 4.2 Where the lookup lives

- **Python, `ai-scene-generator/paths.py`:** `workspace() -> Path | None`, `studio_data() -> Path`, `studio_projects() -> Path`, `engine_dir(kind) -> Path` with `kind` in `scenes, jobs, uploads, generated, blender`, `models_dir() -> Path`, `secrets_dir() -> Path`. Each call reads the environment at call time. Module-level constants (`pipeline.OUTPUT`, `pipeline.STUDIO_PROJECTS`, `atelier.JOBS`, `server.OUTPUT/UPLOADS`, `engine.OUTPUT`, `keystore.DIR`) become calls; `revise.prepare(jobs_root=None)` defaults to `engine_dir("jobs")`. Callers: `photo2scene/pipeline.py`, `photo2scene/__init__.py`, `web/server.py`, `web/engine.py`, `web/atelier.py`, `web/revise.py`, `web/jobs.py`, `web/keystore.py`, `blender/to_studio.py`, `app.py`, `cli.py`.
- **Blender scripts** (`living_room.py`, `bedroom.py`, `atelier_kit.py`) run in Blender's Python: they keep taking the output folder after `--`; when it is missing they add their parent folder to `sys.path` and call `engine_dir("blender")`.
- **`Baslat_*.cmd`:** delete the `set HF_HOME`, `set OLLAMA_MODELS` and `ollama serve` lines; `web/engine.py` starts Ollama with `models_dir()` values.
- **C# Core, `StudioPaths`:** new `StudioPaths.Configure(string startFolder)` and `StudioPaths.Workspace` (null with no workspace). Runtime calls `Configure` first in `DesktopBootstrap.Awake`. When `Configure` was never called (EditMode tests, `desktop-tests`), rule 2 is skipped. `PikoAiConfig` reads `piko-ai.json` from `StudioPaths.DataRoot`.
- **C# Runtime:** `PikoPracticeVoice.cs` (Editor path to `PikoVoiceHost.exe`) uses `StudioPaths.Workspace\builds\hosts\`, else the old `Builds\` path.
- **C# Editor:** `DesktopBuild.cs` and `WebGLBuildTool.cs` run in `-batchmode` without Runtime, so they do no lookup: `Build-Windows.ps1` passes absolute builds and tools folders (`-workplaceOutputFolder` with a full path, `WORKPLACE_PIKO_VOICE_SOURCE`), and with no argument they keep the current `Builds\` and `..\.tools` paths.
- **PowerShell, `desktop-tools/Workspace.ps1`:** dot-sourced by `Build-Windows.ps1`, `Build-Launcher.ps1`, `Get-PikoVoice.ps1`, `Run-HudTour.ps1`, `Test-Unity.ps1`, `Test-Core.ps1`; sets `$Workspace`, `$StudioProjects`, `$BuildsDir`, `$TestResultsDir`, `$ToolsDir`. `Run-HudTour.ps1` copies samples from `$StudioProjects` and drops its `E:\Ders\Bitirme\ai3d` default. `Build-Launcher.ps1` writes the Launcher exe and `repo-path.txt` to `$BuildsDir`.
- **Launcher (`desktop-tools/Launcher/Program.cs`):** no lookup copy. It finds builds in its own folder, reads the repo path from `repo-path.txt` for the rebuild offer, writes rebuilds to its own folder (lines 18, 194, 210) and points to `<repo>\Logs\desktop-build.log` (line 212). With no `repo-path.txt` it keeps its current walk-up behaviour.
- **`desktop-tests/Program.cs`:** temporary files go to `test-results\desktop-core\`, else `%TEMP%`.
- **Scene-engine web UI:** `web/static/js/app.js:595,599` shows the output folder from the server instead of the text `ai3d/output/`; `web/server.py:277` keeps hiding `uretilen_` files from old copies.

### 4.3 Old locations are read, never written

From migration step 1 until step 5, readers also look in the old location when the new one has nothing: scene lists in `web/server.py`, the `Builds\` and `.tools\` readers, `web/keystore.py` and `PikoAiConfig` key reads. Writers use only the new location.

### 4.4 Secrets

- Format, shared by both runtimes: DPAPI, current user, flag `CRYPTPROTECT_UI_FORBIDDEN` (`0x1`), no description, entropy = UTF-8 bytes of `Cengaverler/<provider>-key/v1`, payload = UTF-8 bytes of the key with no newline, written atomically (temporary file, then replace).
- Python: `web/keystore.py` uses `secrets_dir()` and the new entropy. On a non-Windows dev machine it keeps today's plain file with mode 600 (documented exception; Studio is Windows-only).
- C#: Core defines `ISecretStore { string Read(string provider); void Write(string provider, string key); void Delete(string provider); }`. Runtime implements it with `CryptProtectData` / `CryptUnprotectData` (P/Invoke to `crypt32.dll`), so Core keeps `noEngineReferences`. Runtime sets the static `PikoAiConfig.Secrets` at startup. `PikoAiConfig.StoreKey(string key)` and `HasStoredKey()` replace the file-path versions (callers `Studio/SettingsWindow.cs:109,118`). `desktop-tests` uses an in-memory store; `StudioCoreTests.cs:507-518` are rewritten for it.
- Key migration runs only when the new key file is missing and the old file has no `.migrated` sibling; after copying, it writes that sibling, so a deleted key does not come back. Sources: `SahneAtolyesi\<provider>_key.bin` (old entropy) and the `apiKey` field of `piko-ai.json`. If the store already holds a key, the store wins; the plain-text key is still removed from `piko-ai.json`.
- "Remove key" in Studio also deletes `piko-ai.json.bak` and clears a plain `apiKey` still in `piko-ai.json` (owner, 2026-12-20); if that fails, Studio says a copy remains. In every other case the backup stays.
- `SahneAtolyesi\settings.json` moves to `<studio data>\scene-engine-settings.json` by the same rule.
- Env keys (`GEMINI_API_KEY`, `PIKO_API_KEY`) keep their current precedence in each runtime and are never written.
- As a result, Piko and the scene engine share one Gemini key.
- The secret folder is under `%LOCALAPPDATA%` because DPAPI ties keys to one Windows user anyway and the scene engine already keeps keys there. Saving a key from a process under the MSIX redirect writes to the redirected copy; this is documented, not detected.

### 4.5 No absolute paths in code

One Python test, `ai-scene-generator/tests/test_no_absolute_paths.py`, scans `ai-scene-generator`, `Assets/_Project`, `Assets/Models`, `desktop-tools` and `desktop-tests` for `*.py`, `*.cs`, `*.ps1` and `*.cmd` files with the regex `(?i)\b[c-z]:[\\/]|[\\/]users[\\/]` and fails on a hit. Excluded: the test itself and the lookup fixture. `generate_cockpit.py` takes its texture and output folders as arguments.

## 5. Migration

Before steps 3-5: close Studio, the scene-engine web server and `ollama serve`.

| Step | Action | Check | Undo |
|---|---|---|---|
| 1a | Lookup rules (4.1, 4.2), every writer switched, `paths.py`, `Workspace.ps1`, grep test. No marker exists, so every program still resolves to the current locations. | Lookup fixture and grep test pass; Studio and scene engine run as before. | Revert the commit. |
| 1b | Secret store and key migration (4.4). | Key tests pass; Piko and the scene engine work with the migrated key. | Revert the commit; the key stays in the store, and a backup `piko-ai.json.bak` is written before the first rewrite. |
| 2 | Backfill: open Studio once against the real data (`FindOlderSources` runs on every scene-list refresh), then list projects without `source\build.json` with `Get-ChildItem <Projects> -Directory \| ? { -not (Test-Path "$_\source\build.json") }`. | The list is empty, or the owner accepts the listed projects as having no `source\`. | Nothing to undo (only adds files). |
| 3 | Copy each row of the table below, verify, create the marker, smoke-test. Old copies stay. | Per tree: file count and total size match. Smoke test: Studio shows every scene; one photo-to-scene run from Studio writes only into `workspace\`. | Delete the marker: every program goes back to the old copies. |
| 4 | Scene-engine merge: diff `ai3d` against `ai-scene-generator` (excluding `output`, `models`, `.venv`, `ollama`) and port differences; carry over git-ignored `web/.env.local`; recreate `.venv`, copy `ollama\`; point `Fotograftan 3D Ortam.lnk` and `Baslat_*.cmd` at the git copy; rewrite `studio\scene-engine.json` to the git copy; remove `"ai3d"` from `SceneEngine.FolderNames` and update `desktop-tests/Program.cs:919-924`; remove the `Run-HudTour.ps1 -SceneEngine` default. | Diff is empty after porting; one Atelier run from Studio. | Point the shortcuts and `scene-engine.json` back to `ai3d`. |
| 5 | After the owner confirms the step 3 and 4 checks: delete the old copies and `ai3d`; remove the read fallbacks (4.3), `FindOlderSources` with its call and fields in `DesktopStudioHost.cs`, the `SourceLocator` scene-engine-output reads, and the Backfill note in `Run-HudTour.ps1:33-34`. | Studio, scene engine, build and HUD tour all run. | None: this step deletes data. |
| 6 | `.graphifyignore`: index `ai-scene-generator`, ignore `workspace\`; run `graphify update .`. | Graph builds. | Revert the file. |

Step 3 copies:

| From | To |
|---|---|
| `ai3d\output\<env_id>\` and `ai-scene-generator\output\<env_id>\` (if present) | `engine\scenes\` |
| `ai3d\output\_atelier\` | `engine\jobs\` |
| `ai3d\output\_uploads\` | `engine\uploads\` |
| `ai3d\samples\uretilen_*.jpg` | `engine\generated\` |
| `ai3d\blender\out\` | `engine\blender\` |
| `ai3d\models\` | `models\` |
| `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\` (including `Library\`; copied by the owner in a normal terminal, because of the MSIX redirect) | `studio\` |
| `SahneAtolyesi\settings.json` | `studio\scene-engine-settings.json` |
| `<repo>\Builds\<OutputFolder>\`, `WebGL\`, host folders | `builds\` |
| `<repo>\Builds\DesktopTests\`, `DesktopCoreTests\`, `HudTour\`, `HudTourData\` | `test-results\` |
| `<repo>\WorkplaceStudio_EnSonSurum.exe` | `builds\` |
| `E:\Ders\Bitirme\.tools\` | `tools\` |
| root `*.jpg`, `*.jpeg` | `inputs\photos\` |
| root `*.dll.*`, `*.png` | `archive\` |

## 6. Tests

- **Lookup fixture**, `desktop-tests/workspace-lookup-cases.json`: each case is `{name, env, tree, start, expect: {workspace, studioData, studioProjects, rule}}`; the runner clears the three env vars before each case. It includes an Editor case (start = project folder) and a "marker elsewhere" case. Runners: `tests/test_paths.py` (Python), `desktop-tests` (Core), `desktop-tools/Test-WorkspaceLookup.ps1` (plain script, non-zero exit on failure). Any difference on a fixture case fails a test.
- **Python write scope:** `tests/test_revise.py` runs with `BITIRME_WORKSPACE` set to a temp folder and asserts that no file is written outside it.
- **Secrets:** Python writes `gemini.key` and C# (EditMode test, real `crypt32`) reads it, and the reverse; migration from `SahneAtolyesi` and from `piko-ai.json`, including "delete, restart, key stays deleted".
- **Hand-off:** an EditMode test starts the scene engine's `status` command and checks that the child sees the three env vars.
- **Grep test** (4.5).
- **Manual:** the step 3 and 4 checks; a Windows build still contains Piko's voice; a listing of `E:\Ders\Bitirme` and `git status` show no new files outside `workspace\`, the secret folder or the "stays" list.

## 7. Files

New: `ai-scene-generator/paths.py`, `tests/test_paths.py`, `tests/test_no_absolute_paths.py`, `desktop-tools/Workspace.ps1`, `desktop-tools/Test-WorkspaceLookup.ps1`, `desktop-tests/workspace-lookup-cases.json`, Core `ISecretStore`, Runtime DPAPI store.
Changed: the Python callers listed in 4.2, three Blender scripts, `Baslat_*.cmd`, `web/static/js/app.js`; `StudioPaths.cs`, `TrainingData.cs` (`PikoAiConfig`), `SceneEngine.cs`, `SourceLocator.cs`, `DesktopBootstrap.cs`, `DesktopPhotoScene.cs`, `DesktopStudioHost.cs`, `PikoPracticeVoice.cs`, `Studio/SettingsWindow.cs`, `DesktopBuild.cs`, `WebGLBuildTool.cs`; the six `desktop-tools` scripts, `Launcher/Program.cs`; `desktop-tests/Program.cs`, `StudioCoreTests.cs`; `generate_cockpit.py`; `.graphifyignore`.

## 8. Documentation that follows

After the code change: `docs/FILE_LAYOUT.md` (section 3 for users), a setup and run guide in the root `README.md` (env vars, marker, first run), and updated directory READMEs.

## 9. Decided after review

- Build and test logs stay in `<repo>\Logs\` with the Unity Editor's own logs, so all logs are in one place (owner, 2026-12-18).

## 10. Implementation notes (steps 1a and 1b)

Where the code differs from the text above, and why:

- Exe name: `Dryrun.exe`. `studio\Library\` (`StudioPaths.Library`) is part of the Studio data root and follows it.
- Unity-side hooks: `StudioPaths.PassTo(ProcessStartInfo)` sets the three env vars on a child process. It is used for the scene engine (both starts) and also for the two helper hosts (`PikoVoiceHost`, `HotspotVideoHost`), which take their `PikoVoice\` and `YouTube\` cache folders from `WORKPLACE_STUDIO_DATA` when set, else the old LocalAppData folder. The design did not list the hosts; without this their caches would stay outside `studio\`.
- `desktop-tools\Workspace.ps1` defines more variables than the five named in 4.2 (hosts, launcher, one folder per test-result kind, home screens), because the old and new folder names differ. `Show-HomeScreens.ps1` is switched too.
- `desktop-tests/Program.cs`: with no workspace the temporary folder stays `Builds\DesktopCoreTests` (not `%TEMP%`), so behaviour without a marker is unchanged. `Test-Core.ps1` passes the folder as the second argument.
- `DesktopBuild.cs` takes a full path in `-workplaceOutputFolder` and a new `-workplaceHostsFolder`; `WebGLBuildTool.cs` takes `-workplaceWebGLFolder`. No script uses the last one yet.
- `Run-HudTour.ps1` no longer defaults `-SceneEngine`; Studio finds an engine by walking up from the app folder.
- Python `engine_dir("generated")` without a workspace is `samples\` (where `uretilen_*.jpg` is written today). `ensure_ollama` moved to `photo2scene/vlm.py` because the `.cmd` launchers no longer start Ollama; `web.server` and `app.py` call it at start.
- Secrets: each runtime migrates its own old file. Python migrates `SahneAtolyesi\<provider>_key.bin` and `settings.json` (marker: `<file>.migrated`); C# migrates the `apiKey` of `piko-ai.json` (backup `piko-ai.json.bak`, marker `piko-ai.json.migrated`). Core cannot decrypt the old Python files (no crypt32 in Core, `ISecretStore` has no raw call), so C# never reads `SahneAtolyesi`. If both runtimes hold a different Gemini key, whichever starts first fills the store; the other key is dropped.
- The secret store and `scene-engine-settings.json` move at once, with no marker needed (the secret folder never depends on the workspace; `studio_data()` without a workspace is the old Studio folder).
- Unchanged for later steps: `SceneEngine.FolderNames`, `DesktopStudioHost.FindOlderSources`, `.graphifyignore`.
