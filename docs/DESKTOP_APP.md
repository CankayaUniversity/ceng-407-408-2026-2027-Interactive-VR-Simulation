# Dryrun: desktop application

Dryrun is a Windows desktop application for walking through 3D workplace rooms and practicing tasks. You can follow guided trainings with Piko, take exams, and build scenes from room photos.

- [What Dryrun is for](#what-dryrun-is-for)
- [What you need](#what-you-need)
- [Install and start](#install-and-start)
- [Main tasks](#main-tasks)
- [Settings and keys](#settings-and-keys)
- [Where files are stored](#where-files-are-stored)
- [The scene engine](#the-scene-engine)
- [Build from source](#build-from-source)
- [Run the tests](#run-the-tests)
- [Command-line flags and environment variables](#command-line-flags-and-environment-variables)
- [Troubleshooting](#troubleshooting)
- [Related documents](#related-documents)

## What Dryrun is for

Dryrun lets you walk through a 3D room, train with the robot Piko, and take an exam. A trainer can build a scene from one room photo, capture a real room from a phone video, edit points, and draft training steps with Piko.

The app includes three built-in scenes: Nursing Skills Room, Boeing 737-800 Cockpit, and Charité Hospital · Operating Room. Dryrun does not support VR headsets yet.

Dryrun was formerly named Workplace Studio, which remains in code namespaces, `WorkplaceStudio`, `WorkplaceStudio-Windows`, and `WorkplaceStudio_EnSonSurum.exe`.

Dryrun has four parts: the Unity 6 app, the Python scene engine, the Launcher, and two .NET Framework 4.8 helpers (`PikoVoiceHost` and `HotspotVideoHost`) that ship with the app.

Scene cards show one kind: `Team`, `Team · copy`, `Detailed`, `Quick`, `Captured room`, or `Imported`. A broken scene shows `Needs repair`.

## What you need

For the Windows app itself:

- 64-bit Windows.
- Minimum RAM, GPU, and disk space for the app alone are not measured.
- Microsoft Edge WebView2 runtime for `HotspotVideoHost` to play YouTube links. Which Windows versions include it is not verified.
- No Node.js, Git, or Unity on the end user's PC.

You only need the scene engine when creating or revising scenes from photos, or when building a room from a video:

- Windows, Python 3.12, an NVIDIA GPU (CUDA 12.4 wheels), and about 18 GB of disk space.
- Detailed mode also needs Claude Code signed in (run `claude`, then `/login`) and Blender 5.2.
- Quick mode needs Ollama in the engine's `ollama` folder and the `qwen2.5vl:3b` model.
- Rooms from a video need COLMAP and Brush, which `desktop-tools\Get-VideoTools.ps1` downloads (about 290 MB). They use the graphics card; measured on a card with 6 GB of memory.

## Install and start

### From a build folder

1. Get the complete build folder `WorkplaceStudio-Windows` from a teammate, or build it yourself ([Build from source](#build-from-source)).
2. Keep `Dryrun.exe`, `Dryrun_Data`, `HotspotVideoHost`, `PikoVoiceHost.exe`, `PikoVoiceHost.exe.config`, `README.txt`, and `PikoVoice` together. Copying `Dryrun.exe` alone fails.
3. Double-click `Dryrun.exe` to open Dryrun in a resizable 1440 x 900 window.

You can also run `Unity_Uygulama_Baslat.cmd` from the repository root. It starts `WorkplaceStudio_EnSonSurum.exe` if present next to it, or `Builds\WorkplaceStudio-Windows\Dryrun.exe`. If neither file exists, it prints a Turkish message and stops.

A build includes `PikoVoice` only when Piko's voice files exist at build time. Run `desktop-tools\Get-PikoVoice.ps1` before building to download sherpa-onnx v2.0.3 and the Kokoro model (about 365 MB; requires `python`). Without `PikoVoice`, Piko uses the built-in Windows voice.

### From the Launcher

1. Make sure `dotnet` is available to compile the `net48` Launcher project.
2. Run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Build-Launcher.ps1` from the repository root.
3. Verify that `WorkplaceStudio_EnSonSurum.exe` appears in the repository root (or in `<workspace>\builds` when a workspace exists).
4. Double-click `WorkplaceStudio_EnSonSurum.exe` to launch the newest complete build under `Builds\`.

If source files changed after the build, a Turkish dialog asks to build `Builds\WorkplaceStudio-Windows-Latest` first. The Launcher does not offer a build while the project is open in the Unity Editor.

The Launcher prints messages in Turkish and accepts `--no-build` and `--dry-run`.

![Dryrun home screen on first start](assets/dryrun-home-light.png)

On first start, the top bar displays **Dryrun**, **Scenes**, **Create**, **?**, and the Settings gear. The home screen shows a slogan, "Practice in a walkable copy of the real room.", and **Create scene**. It also shows **Recent scenes** (up to 8 cards), **All scenes →**, and **Ask Piko** at the bottom right.

After you open a scene once, a **Continue** card appears showing `<Title> · <n> areas`. The camera tours up to 6 points unless you disable it or enable **Reduce motion** in Settings. While a build runs, **Create scene** shows progress such as `Building · 40%`, `Building · I Form`, or `Building · step 3 of 5`.

## Main tasks

### Open a scene

1. Click **Scenes** in the top bar or **All scenes →** on the home screen.
2. Optional: type in **Search by name**, or press `Ctrl+F` or `/` to focus it.
3. Click a scene card, or focus a card and press `Enter`.
4. To load a scene outside the Projects folder, click **Open a project folder** and select `project.json`.
5. Click **Scenes**, click **×**, or press `Esc` to close the library.

Empty searches show `No scenes yet.` or `No scene is called “<text>”.`

Each readable scene's **⋯** menu offers **Watch build** and **Edit points**. Detailed and Quick scenes with a source photo also offer **Revise** and **Rebuild**.

User scenes also offer **Rename** and **Delete**. Clicking **Delete** moves the scene to `Projects\.trash` and shows an **Undo** toast for 8 seconds. Dryrun deletes trash older than 30 days at startup.

Unreadable scenes show `Needs repair` and open a dialog stating why, such as a missing model file.

### Walk in a scene

![Inside a Dryrun scene](assets/dryrun-scene-light.png)

The bottom bar displays **Points**, **List**, **Overview**, **Editor**, **⋯**, and **Home**. **Training** appears only when the scene has trainings with steps.

1. Right-click in the scene to capture the mouse; the bottom bar changes to `Esc · release cursor`.
2. Press `WASD` to walk and hold `Shift` to walk faster.
3. Click **⋯** and pick **Spectator** to fly; hold `Shift` to fly up and `Ctrl` to fly down.
4. Press `E` or left-click while captured to inspect equipment.
5. Press `Esc` to release the mouse, then `Esc` again to close the top menu, drawer, or point card.

Click **List** to search `Find an area or point`, or click **Points** to toggle point dots. Point cards show `POINT <n> OF <m>`, title, description, `‹ <n> / <m> ›`, and **×**. Some points also offer **Practice controls** or videos with **Enlarge video** and **Open on YouTube**.

Walk speed and eye height are not re-verified for the desktop app.

### Do a training and an exam

1. Enter a scene; if a runnable default training exists, its start card opens.
2. Otherwise, click **Training** in the bottom bar and pick a training from **Trainings**.
3. Click **Start training** for guided practice, or click **Take exam** if the training has exam steps.
4. Click **Next** on say steps, click an answer on question steps, or move to points on visit steps.
5. Operate target controls on device steps; cockpit trainings mark the next control with an amber ring.
6. Click **Leave training** or **Leave exam** to stop early.

Training mode shows `<n>/<total>`, a checklist, hints, `Mistakes: <n>`, and feedback messages. Piko speaks each training step in English; in Turkish, only the card shows the text.

Exam mode hides hints, point dots, and the mistake counter, and keeps Piko silent. At the end, Dryrun shows `Training complete`, `Exam · Passed`, or `Exam · Not passed` with **Again** and **Finish**.

### Make a scene from a photo

![Create a scene window](assets/dryrun-create-light.png)

Creating a scene requires the scene engine; if missing, Create shows `The scene engine was not found.` A scene is built from one photo.

1. Click **Create** in the top bar, click **Create scene** on the home screen, or press `Ctrl+N`.
2. Drop a JPG or PNG photo onto the window, or click **Choose photo…**.
3. Optional: type learning goals in **What should the scene teach?**.
4. Under `Mode`, choose **Detailed · about 15 min** (uses Claude) or **Quick · about 1 min** (local only).
5. Click **Create scene** or press `Enter`.
6. Wait while the scene builds; click **Hide** to continue in the background or **Stop building** to cancel.
7. When `Scene ready: <Title>` appears, click **Open and watch it build** (or **Open the scene**).

Detailed mode builds seven layers: `Form`, `Colour`, `Material`, `Light`, `Detail`, `Atmosphere`, and `Camera`. On failure, `The scene could not be made` appears with the last log lines and **Try again**.

Dryrun saves each built scene in `<Projects folder>\<scene id>\` with `project.json`, `assets\<sha256>.glb`, and `source\`.

### Make a room from a phone video

A captured room looks like the real room, because it is built from the frames of the video and not modelled. Everything runs on this computer: Claude is not used and the video is not sent anywhere.

1. Film one room with a phone: 30 to 120 seconds, one slow walk around the room, lights on. Hold the phone steady at chest height, keep the floor in view, and do not turn on the spot. Go slowly past plain walls, doors, and curtains: the camera path is lost most easily there.
2. Open **Create** and choose **Video** at the top, or drop an MP4 or MOV file onto the window.
3. Optional: type a **Name**. Without one, the room is called `Captured room`.
4. Click **Create scene**. The build takes about 25 minutes and keeps the graphics card busy.
5. When `Scene ready: <Title>` appears, click **Open the scene**.

The build has five steps: `Choosing frames`, `Finding the camera path`, `Building the room`, `Cleaning up`, and `Making the scene`. If the camera path cannot be found, film again more slowly and keep the walls and furniture in view.

You can walk in a captured room, add points and trainings to it, rename it, and delete it. **Revise**, **Rebuild**, and **Watch build** are not offered, because they work from a photo. The room keeps its real size only approximately: Dryrun assumes that you held the phone 1.5 m above the floor. Mirrors and large windows can look wrong.

If Create says `The video tools were not found.`, run `desktop-tools\Get-VideoTools.ps1` once ([The scene engine](#the-scene-engine)).

### Revise a scene

Revise works on Detailed and Quick scenes with a source photo, using your Claude subscription.

1. Click **Revise** on a scene card or in its **⋯** menu.
2. Describe the requested changes in **What should change?**.
3. Optional: click **+ Add photo** under `Add photos` to attach up to 3 extra photos.
4. Click **Start** to build a new version (`· v2`) while keeping the current version.

### Edit points

1. Click **Editor** in the scene bottom bar, or click **⋯** > **Edit points** in the library.
2. Click **Add information point**, then left-click a model surface in the 3D view.
3. Fill **Information point title**, **Training information**, **Move to area**, and **Video source**, then click **Save information point**.
4. To edit a point, click its numbered pin in the 3D view or `• <title>` in Scene Explorer.
5. To delete a point, click **Delete information point** and confirm **Continue**; Dryrun also removes linked training steps.
6. Click **Save** on the editor toolbar to write the project to disk (`Saved: <folder>`).

Saving a point form alone does not write the project to disk; unsaved changes show `•` beside the title.

The item picker adds devices, models, steps, and trainings to a scene. For devices, see [Device library and Add to scene](NURSING_ROOM.md#device-library-and-add-to-scene-instructors).

![Item picker with the device list](assets/dryrun-item-picker-light.png)

To draft training steps with Piko:

![Training editor and Piko request box](assets/dryrun-training-editor-light.png)

1. Click **Training** on the editor toolbar.
2. Describe the goal in **Describe the training you want**.
3. Click **Draft steps** (requires a Gemini API key in Settings) to compare `Now` and `Draft`.
4. Click **Discard**, **Add to the end**, or **Replace steps**.
5. Click **Save** on the main editor toolbar to write the updated training.

### Ask Piko

1. Click **Ask Piko** at the bottom right of the home screen or any scene.
2. Type a question or `quiz me`, then click **Send** or press `Enter`.
3. Click **Stop** to cancel a reply, **Clear** to reset the chat, or **×** to close.

Without a Gemini key, local navigation and quiz commands still work. Other questions return `Piko AI has no API key. Add a Gemini key in Settings, or set GEMINI_API_KEY.`

With a key, Piko sends the chat plus current point titles and descriptions to Google. Dryrun uses `gemini-3.5-flash` by default and falls back to `gemini-3.5-flash-lite`.

## Settings and keys

### Settings

![Dryrun Settings window](assets/dryrun-settings-light.png)

Click the gear icon in the top bar to open **Settings**. Click the theme icon in the header to switch between light and dark themes. By default, Dryrun follows the Windows app theme unless `--theme` overrides it.

- **Piko and training language**: **English** (default) or **Türkçe**.
- **Default mode for new scenes**: **Detailed · about 15 min** (default) or **Quick · about 1 min**. Click **Change…** next to `Engine folder` to pick `web\engine.py`.
- **Piko**: paste a Gemini key and click **Save key**, or click **Remove key**. **Remove key** also deletes `piko-ai.json.bak` and any plain `apiKey` left in `piko-ai.json`.
- **Motion**: toggle **Play the build when a new scene opens** (on), **Tour the points on the home screen** (on), and **Reduce motion** (off).
- **About**: shows a scale notice, `Version`, `Engine`, `AI director`, **Open data folder**, and **Keyboard**.

### The Gemini key

When you click **Save key**, Settings first tries the new key at Google. A refused key is not saved. When Google cannot be reached, Dryrun saves the key and tells you that it could not be checked.

Dryrun and the scene engine share the same Gemini key. Windows DPAPI encrypts Gemini and Claude keys in `%LOCALAPPDATA%\Cengaverler\Secrets\<provider>.key` (`gemini.key` and `claude.key`).

The key store never moves into a workspace; `WORKPLACE_SECRETS_DIR` overrides it for tests. Piko checks the key store first, then `GEMINI_API_KEY`, and then `PIKO_API_KEY`. Keys from environment variables stay in memory only.

`piko-ai.json` stores only the model name. A key saved by a build older than the secret store (in `SahneAtolyesi` or in `piko-ai.json`) is no longer read; enter it again in Settings.

Another Windows user account or PC cannot decrypt saved keys; enter and save the key again.

### Keyboard

| Key | Action |
| --- | --- |
| `Ctrl+N` | Create a scene |
| `Esc` | Close a window or release the mouse |
| `F11` | Toggle full screen |
| `H` | Show or hide points in a scene |
| `Right-click` | Capture the mouse |
| `WASD` | Walk (or fly in Spectator mode) |
| `Shift` | Walk faster (or fly up in Spectator mode) |
| `Ctrl` | Fly down in Spectator mode |
| `E` | Inspect equipment |
| `Ctrl+F` or `/` | Focus the search field in the library |
| `Enter` | Open a focused scene card (or submit in Create and Ask Piko) |

## Where files are stored

By default, `<data>` is `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` and `<Projects>` is `<data>\Projects`.

| What | Where |
| --- | --- |
| Settings | `<data>\studio-settings.json` |
| Recent scenes | `<data>\recent.json` |
| Card pictures | `<data>\Thumbnails\` |
| Device library | `<data>\Library\` (GLB, preview PNG, and `library.json`) |
| Scenes (Projects folder) | `<Projects>\<scene id>\` (`project.json`, `project.previous.json`, `assets\<sha256>.glb`, `source\`) |
| Deleted scenes | `<Projects>\.trash\<name>@<UTC time>` (Dryrun keeps trash for 30 days) |
| Engine folder choice | `<data>\scene-engine.json` (`{"root": "<folder>"}`) |
| Piko model name | `<data>\piko-ai.json` |
| Scene engine settings | `<data>\scene-engine-settings.json` |
| Piko voice cache | `<data>\PikoVoice\` |
| YouTube player data | `<data>\YouTube\` |
| Keys (key store) | `%LOCALAPPDATA%\Cengaverler\Secrets\<provider>.key` |
| Player log | `%USERPROFILE%\AppData\LocalLow\Cengaverler\Dryrun\Player.log` |
| Build output | `Builds\WorkplaceStudio-Windows\` (workspace: `<ws>\builds\...`) |
| Build and test logs | `Logs\desktop-build.log`, `Logs\desktop-tests.log` |
| Unity test results | `Builds\DesktopTests\editmode-results.xml` (workspace: `<ws>\test-results\unity\`) |
| Core test temp | `Builds\DesktopCoreTests\` (workspace: `<ws>\test-results\desktop-core\`) |
| Screen tour | `Builds\HudTour\<name>\`, data `Builds\HudTourData\` (workspace: `<ws>\test-results\hud-tour\`, `hud-tour-data\`) |
| Voice download | `<repo parent>\.tools\sherpa-onnx` (workspace: `<ws>\tools\sherpa-onnx`) |
| Scene engine output | `ai-scene-generator\output\`, `ai-scene-generator\models\`, `ai-scene-generator\blender\out\` (workspace: `<ws>\engine\...`, `<ws>\models\`) |

You can group files in an optional workspace folder (`<ws>`). Set `BITIRME_WORKSPACE` to that folder, or create an empty file named `.bitirme-workspace` in it. Dryrun searches upwards from the app folder (the scripts, from the repository root) and checks each folder and its `workspace` subfolder for that file. With a workspace, data goes to `<ws>\studio`, builds to `<ws>\builds`, test results to `<ws>\test-results`, downloaded tools to `<ws>\tools`, and scene engine files to `<ws>\engine` and `<ws>\models`. No workspace exists by default. Dryrun passes `BITIRME_WORKSPACE` (when set), `WORKPLACE_STUDIO_DATA`, and `WORKPLACE_STUDIO_PROJECTS` to the scene engine it starts. The variables are listed [below](#command-line-flags-and-environment-variables). Read the folder-layout rules in [designs/2026-12-18-workspace-layout.md](designs/2026-12-18-workspace-layout.md).

To move a scene to another PC:

1. Copy the entire scene folder (`<Projects>\<scene id>\`) to the other PC.
2. Open **Scenes** on the other PC and click **Open a project folder**.
3. Select `project.json` inside the copied folder.

## The scene engine

Install the scene engine once inside `ai-scene-generator`:

1. Open a terminal in `ai-scene-generator` and run `py -3.12 -m venv .venv`.
2. Install PyTorch with `.venv\Scripts\pip install torch torchvision --index-url https://download.pytorch.org/whl/cu124`.
3. Install dependencies with `.venv\Scripts\pip install -r requirements.txt`.
4. For Quick mode, unpack Ollama for Windows into `ai-scene-generator\ollama`. In `cmd`, run `set OLLAMA_MODELS=%CD%\models\ollama`, then `ollama\ollama.exe pull qwen2.5vl:3b`.
5. For Detailed mode, install Blender 5.2 and sign in to Claude Code (`claude`, then `/login`).
6. For rooms from a video, run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Get-VideoTools.ps1` from the repository root. It downloads COLMAP 4.2.1 and Brush 0.3.0 and checks both archives against a fixed SHA-256.
7. In Dryrun **Settings** > **Default mode for new scenes**, click **Change…** next to `Engine folder` and select `web\engine.py`.

The first Quick scene downloads the depth model Depth Anything V2 (about 370 MB), once. SDXL-Turbo (about 6.5 GB) downloads only when the web page makes a picture from text. See `ai-scene-generator/README_TR.md` for Turkish Quick-mode notes.

How Dryrun finds the scene engine:

1. It checks the `WORKPLACE_SCENE_ENGINE` environment variable.
2. Next, it reads `scene-engine.json` next to the Projects folder.
3. Otherwise, it searches upwards from the app folder for `ai-scene-generator` containing `web\engine.py` and `.venv\Scripts\python.exe`. A build in `workspace\builds` is outside the repository, so it relies on step 2.

Check the scene engine from a terminal without changing files:

1. Run `.venv\Scripts\python.exe -m web.engine status` inside `ai-scene-generator`.
2. Confirm it prints one JSON line on standard output with keys `type`, `atelier`, `ai`, `provider`, `model`, `localVision`, and `videoTools`.

Read more engine details in [ai-scene-generator/README.md](../ai-scene-generator/README.md).

## Build from source

Prerequisites:

- Git (you do not need Git LFS; scene models and Piko are normal Git files).
- Unity Hub and Unity `6000.6.7f1` (revision `b22767f04f04`) with **Windows Build Support (Mono)** (`ProjectSettings\ProjectVersion.txt` pins this version).
- PowerShell and the .NET 10 SDK (for Core tests).
- Optional: Node.js for `desktop-tools\verify-desktop.mjs`.
- `Packages\manifest.json` pins `glTFast` `6.19.0` and `Newtonsoft JSON` `3.2.2`.
- Whether the first build needs internet for NuGet to restore `HotspotVideoHost`'s WebView2 package is not verified.

Steps to build and run from source (close Unity before running `Build-Windows.ps1`; script error messages are in Turkish):

1. Run `git clone https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation.git`, then check out the branch you work on.
   You should see the repository root with the folders `Assets`, `desktop-tools`, and `docs`. Do not open `web-editor` as a Unity project.
2. Optional: run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Get-PikoVoice.ps1` from the repository root.
   You should see `Piko's voice is ready in <folder>. Build the Windows application to include it.` The folder is `..\.tools\sherpa-onnx` (next to the repository folder) or `<workspace>\tools\sherpa-onnx`.
3. In Unity Hub, add the repository root from disk and open it with Unity `6000.6.7f1`.
   Wait while Unity resolves packages and compiles the project.
4. In Unity, click **Dryrun** > **Open Desktop Application Scene**, then press **Play**.
   You should see `WorkplaceDesktop.unity` open and Dryrun start in the Game view.
5. Close the Unity Editor. Unity cannot open a project that another Editor has open.
6. Run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1` from the repository root (or click **Dryrun** > **Build Windows Application** in Unity).
   You should see `Uygulama: <path>\Dryrun.exe`, the build in `Builds\WorkplaceStudio-Windows\`, and `Logs\desktop-build.log`. Pass `-UnityEditor <path>` for a custom `Unity.exe` or `-OutputFolder <name>` (letters, digits, `-`, `_`) to change the output folder.
7. Start `Builds\WorkplaceStudio-Windows\Dryrun.exe`.
   You should see the Dryrun home screen open in a 1440 x 900 window.

Unity may rewrite `ProjectSettings\*` and some asset files on open; check `git status` before committing.

## Run the tests

Close Unity before running `Test-Unity.ps1`. PowerShell test scripts print their error messages in Turkish. Run only one Unity or GPU job at a time.

1. Run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Test-Core.ps1` from the repository root (requires the .NET 10 SDK).
   You should see `Desktop core: <n> passed, 0 failed. Unity runtime is tested separately.` on the last line. This fails if a C# source file contains an absolute path or invalid C# 9 syntax.
2. Run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Test-WorkspaceLookup.ps1` from the repository root.
   You should see one `PASS` line per case and no `FAIL` line.
3. Optional, needs Node.js: run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Prepare-DesktopContent.ps1`, then `node desktop-tools/verify-desktop.mjs`, from the repository root. (The script copies the scene models into `Assets\StreamingAssets\WorkplaceStudio`; the check fails until that folder exists.)
   You should see `PASS desktop assets:` followed by a note to run `Test-Unity.ps1` and `Build-Windows.ps1`.
4. Close Unity, then run `powershell -NoProfile -ExecutionPolicy Bypass -File desktop-tools/Test-Unity.ps1` from the repository root.
   You should see one line per test, `Builds\DesktopTests\editmode-results.xml`, and `Logs\desktop-tests.log`. A full run takes about 17 minutes; pass `-Filter "<test name>"` or `-UnityEditor <path>` if needed. `Test-Unity.ps1` skips live Gemini tests unless `PIKO_TEST_LIVE_CHAT=1`.
5. Run `.venv\Scripts\python.exe -m unittest discover -s tests -t .` inside `ai-scene-generator`.
   You should see `OK` and the number of tests that ran.

## Command-line flags and environment variables

### Command-line flags

| Flag | Effect |
| --- | --- |
| `--fps-log` | Writes average and worst frame times to `Player.log` every 5 seconds. |
| `--theme <light\|dark>` | Forces light or dark theme on startup. |
| `--home-line <0..5>` | Locks the home screen slogan line to index `0`–`5`. |
| `--hud-tour <folder>` | Runs the automated UI screenshot tour into `<folder>`. |
| `--hud-tour-only <part>` | Limits `--hud-tour` to `studio`, `thumbnails`, `scene`, `cockpit`, `library`, or `device-thumbnails` (scripts also accept `panels`). |

### Environment variables

| Variable | Effect |
| --- | --- |
| `BITIRME_WORKSPACE` | Sets the workspace root folder. |
| `WORKPLACE_STUDIO_DATA` | Overrides the data folder. |
| `WORKPLACE_STUDIO_PROJECTS` | Overrides the Projects folder. |
| `WORKPLACE_SCENE_ENGINE` | Overrides the scene engine folder. |
| `WORKPLACE_SECRETS_DIR` | Overrides the key store folder (tests only). |
| `GEMINI_API_KEY` | Gemini API key used when none is in the key store. |
| `PIKO_API_KEY` | Fallback Gemini API key when `GEMINI_API_KEY` is blank. |
| `WORKPLACE_TEST_ENGINE` | Set to `ready` to treat the scene engine as ready without starting it (tests only). |
| `WORKPLACE_PIKO_VOICE_SOURCE` | Overrides the source folder of Piko voice files during a build. |
| `WORKPLACE_TEST_PIKO_VOICE` | Set to `1` to build `PikoVoiceHost` during `Test-Unity.ps1` (tests only). |
| `PIKO_TEST_LIVE_CHAT` | Set to `1` to include live Gemini tests in `Test-Unity.ps1`. |

## Troubleshooting

| Text you see | Cause | What to do |
| --- | --- | --- |
| `The scene engine was not found.` | No folder contains both `web\engine.py` and `.venv\Scripts\python.exe`. | Install the scene engine, then select `web\engine.py` under **Settings** > **Change…**. |
| `Not a scene engine` | The selected folder lacks `web/engine.py` or `.venv\Scripts\python.exe`. | Pick `web\engine.py` inside a configured `ai-scene-generator` folder. |
| `Engine found · Atelier off: run claude, then /login` | Claude Code is not signed in, which Detailed mode needs. | Run `claude` then `/login` in a terminal, or use Quick mode. |
| `Could not start the scene engine` / `The scene engine stopped.` | The scene engine process failed or exited unexpectedly. | Read the last log lines on the `The scene could not be made` screen. |
| `Piko AI has no API key. Add a Gemini key in Settings, or set GEMINI_API_KEY.` | No Gemini key is in the key store or environment. | Save a Gemini key in **Settings** > **Piko**, or set `GEMINI_API_KEY`. |
| `Needs repair` | `project.json` is unreadable, oversized, or invalid, or a model file is missing. | Click the card to view the cause, then restore files or delete the scene. |
| `The model file does not match its integrity hash.` | A GLB model file changed after saving. | Restore the original GLB file or rebuild the scene. |
| `Could not start the application: Desktop content catalogue was not found.` | The Windows build is missing `DesktopCatalogue` content. | Rebuild the Windows app with `Build-Windows.ps1`. |
| `The YouTube player is missing. Open the complete Windows build folder.` | `HotspotVideoHost` is missing next to `Dryrun.exe`. | Keep `HotspotVideoHost` next to `Dryrun.exe` in the build folder. |
| Piko speaks with the Windows voice | The build folder has no `PikoVoice` folder. | Run `desktop-tools\Get-PikoVoice.ps1`, then rebuild the app. |
| Saved Gemini or Claude key fails on another user or PC | DPAPI encrypts keys only for the Windows user and PC that saved them. | Open **Settings** > **Piko** and save the key again. |

## Related documents

- [Workspace folder layout rules](designs/2026-12-18-workspace-layout.md) — lookup rules and layout design for optional workspaces.
- [Desktop architecture](DESKTOP_ARCHITECTURE.md) — code layers, coordinate transforms, and data formats.
- [Nursing Skills Room](NURSING_ROOM.md) — details for the built-in Nursing Skills Room scene.
- [Scene engine documentation](../ai-scene-generator/README.md) — entry points, pipelines, and outputs of `ai-scene-generator`.
- [Desktop scripts](../desktop-tools/README.md) — build, content preparation, launcher, and test scripts.
