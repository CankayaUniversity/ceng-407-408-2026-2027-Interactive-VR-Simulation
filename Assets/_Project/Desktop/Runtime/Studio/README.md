# WorkplaceStudio.Desktop (Runtime/Studio)

## Overview
UI Toolkit studio shell and presentation components inside `WorkplaceStudio.Desktop` (`../WorkplaceStudio.Desktop.asmdef`), under namespace `WorkplaceStudio.Desktop.Studio`. It implements the home screen and idle point tour, the expandable scenes filmstrip/library sheet (with rename, trash/undo, and 7-layer hover playback), the circular-iris `Create`, `Revise`, and `Settings` modal windows, the scene-screen HUD (bottom control hap, list drawer, clustered point dots, floating/docked point cards, fading labels), the smoked-glass blur snapshot helper, offscreen JPEG thumbnail capture, typography/theme tokens, and Windows standalone file drag-and-drop.
All studio components talk to the Unity host (`../DesktopStudioHost.cs`) through `IStudioHost` (`IStudioHost.cs:16`) and reuse pure layout/library/trash/camera rules from `../../Core`.

## Interface
Shell, host contract, and theme
- `IStudioHost` and `EnterMode` (`Open`, `WatchBuild`, `EditPoints`) (`IStudioHost.cs:12,16`): boundary between Studio UI screens and `DesktopBootstrap`.
- `StudioShell` (`StudioShell.cs:9`): layered root (`Home`, `TopBar`, `Windows`, `Overlay`), `WindowOpen`, `WindowToggled`, `SetLinks`, `PushEscape`, `PopEscape`, `SetWindowOpen`, `HandleEscape`, `ShowToast`.
- `StudioTheme` (`StudioTheme.cs:13`): palette colors, animation durations (`CameraSeconds`, `IrisSeconds`, `PinSeconds`, `LibrarySeconds`, `FogDelaySeconds`, `FogSeconds`, `LayerStepSeconds`, `UndoSeconds`), `HeadlineSize`, `LoadFonts`, `FontReport`, `ApplyDisplay`, `ApplyBody`, `ApplyMono`.
- `ShortcutGuard.Allows(focused)` (`ShortcutGuard.cs:7-9`); `FullScreenToggle.IsFullScreen / Next` (`FullScreenToggle.cs:7-14`).
- `PinLogo` (`PinLogo.cs:7`) and `GearIcon` (`PinLogo.cs:39`): procedural `painter2D` icons.
- `WindowsFileDrop` (`WindowsFileDrop.cs:13`): `Dropped`, `Enabled`, `Poll`, `Enable`, `Disable`.

Home screen, scenes library, and transitions
- `HomeScreen` (`HomeScreen.cs:17`): `Visible`, `FogGone`, `FogParting`, `Tour`, `Library`, `Show`, `ApplyMotion`, `Hide`, `Refresh`, `ShowFog`, `ShowStill`, `Picture`, `ClearFog`, `StopTour`, `RemoveFog`, `Dispose`, `NewSceneText`.
- `HomeTour` (`HomeTour.cs:17`): `MaxPoints = 6`, `PointX = 0.58f`, `PointY = 0.46f`, `Running`, `Paused`, `CardShown`, `Start`, `Stop`, `Pause`.
- `ScenesLibrary` (`ScenesLibrary.cs:18`): `StripLength = 8`, `Sheet`, `Strip`, `Shade`, `IsOpen`, `Items`, `Busy`, events `Toggled`/`Deleted`/`BusyEnded`/`Resized`, `Refresh`, `UpdateActions`, `Toggle`, `Open`, `Close`, `Leave`, `Place`.
- `FilmstripItem : VisualElement` (`FilmstripItem.cs:15`): `Entry`, `Frame`, `HasLayers`, `StripHeight`, `SetActions`, `EditTitle`, `EndEditTitle`, `PlayLayers`, `ResetLayers`, `StageText`, `Meta`.
- `Curtain : Image` (`Curtain.cs:10`, `Release` `:24`); `FogLayer : VisualElement` (`FogLayer.cs:10`, `Gone`, `Parting`, `Age`, `Part`, `Release` `:88`); `PinTransition` (`PinTransition.cs:13`, `Play` `:34`, `Stop` `:64`).

Iris modal windows
- `IrisWindow : VisualElement` (`IrisWindow.cs:13`): `OpenClass = "iris--open"`, `IsOpen`, `Moving`, `Open(origin)`, `Close(immediately)`.
- `CreateWindow : IrisWindow` (`CreateWindow.cs:15`): `NoEngine`, `NoPhoto`, `AtelierNotReady`, `Photo`, `UsePhoto`, `ClearPhoto`, `Dispose`.
- `ReviseWindow : IrisWindow` (`ReviseWindow.cs:15`): `Placeholder`, `NeedsSomething`, `Scene`, `NextTitle`, `AddPhoto`, `Dispose`.
- `SettingsWindow : IrisWindow` (`SettingsWindow.cs:11`): `About`, `KeySaved`, `KeyFromEnvironment`, `NoKey`.

Scene-screen HUD and imaging
- `SceneHap` (`SceneHap.cs:11`): `Bounds`, `AddButton`, `SetOn`, `SetShown`, `Update`.
- `SceneDrawer` (`SceneDrawer.cs:8`): `Element`, `Content`, `IsOpen`, `Bounds`, `Open`, `Close`.
- `SceneDots` (`SceneDots.cs:13`): `PointClicked`, `ClusterClicked`, `ListOpen`, `ListBounds`, `Render`, `Clear`, `ShowList`, `HideList`.
- `PointCardFrame` (`PointCardFrame.cs:16`): shared anchored/docked card placement and leader-line base (`Shown`, `Hovered`, `AsLabel`, `Area`, `Track`, `Hide`).
- `PointCard : PointCardFrame` (`PointCard.cs:14`): home-tour smoked-glass card (`Width = 340`, `TextLength = 180`, `AskPiko`, `Show`, `Excerpt`).
- `ScenePointCard : PointCardFrame` (`ScenePointCard.cs:13`): scene-screen card (`Previous`, `Next`, `Closed`, `Details`, `BodyViewport`, `Show`, `Follow`, `SetMaxHeight`).
- `FadingLabel` (`FadingLabel.cs:7`): `Element`, `Shown`, `Show`, `SetText`, `Hide`.
- `SceneImages` (`SceneImages.cs:15`): mark-and-sweep texture cache (`Begin`, `End`, `Thumbnail`, `Photo`, `Layer`, `Picture`, `Dispose`).
- `SceneSnapshot` (`SceneSnapshot.cs:13`): `Off`, `CaptureBlurred`, `Release`.
- `ThumbnailCapture` (`ThumbnailCapture.cs:13`): `Width = 640`, `Height = 400`, `Capture`, `Still`, `Load`.

## Invariants
- `StudioShell` enforces fixed layer stacking `Home` → `TopBar` → `Windows` → `Overlay`, blocks top-bar links while `WindowOpen`, deduplicates LIFO Escape handlers, and displays at most one toast at a time (`StudioShell.cs:28-44,55-59,71-83`).
- `IrisWindow` builds content lazily once on first open, coordinates `SetWindowOpen` and `PushEscape`/`PopEscape`, restores focus on close, and falls back to a 0.3 s opacity fade when `reduceMotion` is enabled (`IrisWindow.cs:56-97,112-150`).
- `CreateWindow` and `ReviseWindow` accept only `.jpg`/`.jpeg`/`.png`, cap request text at 2000 chars, poll engine readiness every 500 ms only while open, and destroy owned preview `Texture2D`s in `Dispose` (`CreateWindow.cs:21-22,40-41,92,118-121`; `ReviseWindow.cs:20,37-38,47-50,57-63,68,92-95`).
- `SettingsWindow` masks the Gemini API key (`isPasswordField = true`, `maxLength = 200`), clears the field on open, close, and save, and never displays or logs the stored key (`SettingsWindow.cs:10,53,78,88,111`).
- `ScenesLibrary` allows deletion only for user scenes (`ScenesLibrary.cs:427`), translates `Strip` off-screen rather than resizing `Sheet` when closed (`:13-15,242-250`), and defers `HomeScreen.Refresh` while `Busy` (`HomeScreen.cs:83,172-173`).
- `HomeTour` caps touring to `MaxPoints = 6`, invalidates stale glides/snapshots with a monotonic `token`, idles at `overview` when `!tourHome || reduceMotion`, and orbits ±8° over 40 s on scenes with no points (`HomeTour.cs:19-21,36,56,94-95,123-140`).
- `SceneDots` pools dot and cluster `Button`s by ID so per-frame `Render` allocates no UI elements and preserves hover (`SceneDots.cs:18-20,118-147`).
- `PointCardFrame` uses a monotonic `showing` counter so pending reveal/hide callbacks cannot affect a newer card (`PointCardFrame.cs:19,81,131-155`).
- `SceneSnapshot` short-circuits in batch mode and permanently sets `Off = true` if a capture+blur pass exceeds 1 ms (`SceneSnapshot.cs:15-20,63-67`).
- `ThumbnailCapture.Capture` and `Still` render with a temporary `HideAndDontSave` camera so the live camera is never mutated (`ThumbnailCapture.cs:20,26-27,66,72-73`); `Capture` writes via temp file + `Replace`/`Move` (`:156-169`).
- `Curtain` and `FogLayer` allocate shared `HideAndDontSave` textures that the host must release on shutdown via `Curtain.Release()` and `FogLayer.Release()` (`Curtain.cs:12-13,24-28`; `FogLayer.cs:12-14,88-93`).
- `StudioTheme.LoadFonts` verifies glyphs via `TryAddCharacters`, checks `Font.GetOSInstalledFontNames()` before creating OS dynamic fonts, and avoids circular bold fallback (`StudioTheme.cs:63,66-73,79-83,142-158`).
- `WindowsFileDrop` hooks `WndProc` only under `UNITY_STANDALONE_WIN && !UNITY_EDITOR`, queues dropped paths on `ConcurrentQueue<string[]>` for main-thread delivery in `Poll()`, calls `DragFinish` in `finally`, and restores `GWLP_WNDPROC` in `Disable()` (`WindowsFileDrop.cs:15,20-25,56-68,117-121`).

## Side Effects
Concrete roots: `DataRoot` = `StudioPaths.DataRoot` (`%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` or `WORKPLACE_STUDIO_DATA`), `Projects` = `StudioPaths.Projects` (`<DataRoot>\Projects` or `WORKPLACE_STUDIO_PROJECTS`).

File-system writes:
- WRITE: `ScenesLibrary.cs:402` | `ProjectStore.Rename` rewrites scene title into manifest (+ `project.previous.json` backup) via Core | `<Projects>\<id>\project.json`
- WRITE: `ScenesLibrary.cs:431` | `SceneTrash.Move` moves deleted user scene folder into trash via Core | `<Projects>\.trash\<name>@<yyyyMMddTHHmmssZ>[-n]`
- WRITE: `ScenesLibrary.cs:448` | `SceneTrash.Restore` moves trashed scene folder back on Undo via Core | `<Projects>\<name>` (or `<name>-restored[-n]`)
- WRITE: `ScenesLibrary.cs:461` | `host.Recent.Save` writes updated recent list after delete/restore via Core | `<DataRoot>\recent.json`
- WRITE: `SettingsWindow.cs:109` | `PikoAiConfig.StoreKey` writes or clears plaintext Gemini API key via Core | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json`
- WRITE: `ThumbnailCapture.cs:41` | `pixels.EncodeToJPG(85)` encodes 640×400 capture and passes bytes to `WriteBytes` | `<project>\thumbnail.jpg` or `<DataRoot>\Thumbnails\<environmentId>.jpg` (path supplied by caller, e.g. `../DesktopStudioHost.cs:431`)
- WRITE: `ThumbnailCapture.cs:160` | `Directory.CreateDirectory` creates parent directory of `jpgPath` | parent folder of `jpgPath`
- WRITE: `ThumbnailCapture.cs:164` | `File.WriteAllBytes` writes temporary JPEG bytes | `<folder>\.<name>.<guid>.tmp`
- WRITE: `ThumbnailCapture.cs:165-166` | `File.Replace` (no backup) or `File.Move` atomically publishes JPEG onto target | `jpgPath`
- WRITE: `ThumbnailCapture.cs:168` | `File.Delete` removes leftover temporary JPEG file in `finally` | `<folder>\.<name>.<guid>.tmp`

Other side effects:
- Delegated host writes: `SettingsWindow.cs:37,49,112,127` call `host.SaveSettings()` (`../DesktopStudioHost.cs:69`); `CreateWindow.cs:164`, `ReviseWindow.cs:158`, `ScenesLibrary.cs:305`, and `SettingsWindow.cs:42` delegate engine/photo jobs and engine path persistence through `IStudioHost` (documented in `../README.md`).
- VRAM-only screen capture (no disk write): `SceneSnapshot.cs:41` calls `ScreenCapture.CaptureScreenshotIntoRenderTexture(screen)`.
- File/font reads: `StudioTheme.cs:63-69,116,127-130,145` reads `Environment.SpecialFolder.Fonts`, `<Fonts>\segoeuib.ttf`, installed OS fonts, and `Resources/Fonts/BarlowSemiCondensed-Bold`; `SceneImages.cs:61,69,77` and `ThumbnailCapture.cs:109,114` read image files and `Resources/StudioThumbnails/<environmentId>`; `CreateWindow.cs:51` and `ReviseWindow.cs:50,84-85` load preview/source photos.
- Process launches: none directly in `Studio/` (delegated via `IStudioHost`).
- Network calls: none in `Studio/`.
- Win32 P/Invoke (`UNITY_STANDALONE_WIN && !UNITY_EDITOR`): `WindowsFileDrop.cs:108-116` (`user32.dll` `SetWindowLongPtrW`, `CallWindowProcW`, `EnumWindows`, `GetWindowThreadProcessId`, `IsWindowVisible`, `GetClassNameW`; `shell32.dll` `DragAcceptFiles`, `DragQueryFileW`, `DragFinish`).
- No `PlayerPrefs` or Windows Registry access.

## Verification
- Syntax check (C# 9): `powershell -File desktop-tools/Test-Core.ps1`
- Unity shell and scene-screen tests: `powershell -File desktop-tools/Test-Unity.ps1 -Filter WorkplaceStudio.Tests.StudioShellTests`
