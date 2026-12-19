# WorkplaceStudio.Desktop (Runtime/Studio)

## Overview
UI Toolkit studio shell and presentation components inside `WorkplaceStudio.Desktop` (`../WorkplaceStudio.Desktop.asmdef`), under namespace `WorkplaceStudio.Desktop`. It implements the home screen and idle point tour, the expandable scenes filmstrip/library sheet (with rename, trash/undo, and 7-layer hover playback), the circular-iris `Create`, `Revise`, and `Settings` modal windows, the scene-screen HUD (bottom control hap, list drawer, clustered point dots, floating/docked point cards, fading labels), the smoked-glass blur snapshot helper, offscreen JPEG thumbnail capture, typography/theme tokens, and Windows standalone file drag-and-drop.
All studio components talk to the Unity host (`../DesktopStudioHost.cs`) through `IStudioHost` (`IStudioHost.cs`) and reuse pure layout/library/trash/camera rules from `../../Core`.

## Interface
Shell, host contract, and theme
- `IStudioHost` and `EnterMode` (`Open`, `WatchBuild`, `EditPoints`) (`IStudioHost.cs`): boundary between Studio UI screens and `DesktopBootstrap`.
- `StudioShell` (`StudioShell.cs`): layered root (`Home`, `TopBar`, `Windows`, `Overlay`), `WindowOpen`, `WindowToggled`, `SetLinks`, `PushEscape`, `PopEscape`, `SetWindowOpen`, `HandleEscape`, `ShowToast`.
- `StudioTheme` (`StudioTheme.cs`): light and dark theme palette (`Deepest`, `Page`, `Card`, `Raised`, `Text`, `Text2`, `Text3`, `Accent`, `OnAccent`, `OnScene`, `OnScene2`), `Dark`, `Changed` event, `Apply`, `Toggle`, `ApplyWordmark`, `StartupDark`, `WindowsUsesLightTheme`, animation durations (`CameraSeconds`, `IrisSeconds`, `PinSeconds`, `LibrarySeconds`, `FogDelaySeconds`, `FogSeconds`, `LayerStepSeconds`, `UndoSeconds`), `HeadlineSize`, `LoadFonts` (Inter body/display with Segoe UI and Segoe UI Symbol fallbacks, Consolas mono), `FontReport`, `ApplyDisplay`, `ApplyBody`, `ApplyMono`.
- `ShortcutGuard.Allows(focused)` (`ShortcutGuard.cs`); `FullScreenToggle.IsFullScreen / Next` (`FullScreenToggle.cs`).
- `PinLogo` (`PinLogo.cs`): training point marker drawn with `painter2D` in `StudioTheme.Accent`.
- `StudioIconKind`, `StudioIcon` and `ThresholdMark` (`StudioIcons.cs`): 19 vector icons on a 24×24 grid and the 48×48 brand mark, drawn with `painter2D` in `resolvedStyle.color`.
- `StudioButtons` (`StudioButtons.cs`): shared button factory: `Make` (`primary`, `secondary`, `tertiary`, `danger`, with an optional `StudioIconKind`), `Icon` (icon-only `btn--icon` button) and `Lock` (disables a button and swaps a painted primary icon to `StudioIconKind.Lock`).
- `WindowsFileDrop` (`WindowsFileDrop.cs`): `Dropped`, `Enabled`, `Poll`, `Enable`, `Disable`.

Home screen, scenes library, and transitions
- `HomeScreen` (`HomeScreen.cs`): `Visible`, `FogGone`, `FogParting`, `Tour`, `Library`, `Show`, `ApplyMotion`, `Hide`, `Refresh`, `ShowFog`, `ShowStill`, `Picture`, `ClearFog`, `StopTour`, `RemoveFog`, `Dispose`, `NewSceneText` (the idle primary `btn--home` button `"Create scene"`).
- `HomeTour` (`HomeTour.cs`): `MaxPoints = 6`, `PointX = 0.58f`, `PointY = 0.46f`, `Running`, `Paused`, `CardShown`, `Start`, `Stop`, `Pause`.
- `ScenesLibrary` (`ScenesLibrary.cs`): `StripLength = 8`, `Sheet`, `Strip`, `Shade`, `IsOpen`, `Items`, `Busy`, events `Toggled`/`Deleted`/`BusyEnded`/`Resized`, `Refresh`, `UpdateActions`, `Toggle`, `Open`, `Close`, `Leave`, `Place`.
- `FilmstripItem : VisualElement` (`FilmstripItem.cs`): `Entry`, `Frame`, `HasLayers`, `StripHeight`, `SetActions`, `EditTitle`, `EndEditTitle`, `PlayLayers`, `ResetLayers`, `StageText`, `Meta`.
- `Curtain : Image` (`Curtain.cs`, `Release` `:24`); `FogLayer : VisualElement` (`FogLayer.cs`, `Gone`, `Parting`, `Age`, `Part`, `Release` `:88`); `PinTransition` (`PinTransition.cs`, `Play` `:34`, `Stop` `:64`).

Iris modal windows
- `IrisWindow : VisualElement` (`IrisWindow.cs`): `OpenClass = "iris--open"`, `IsOpen`, `Moving`, `Open(origin)`, `Close(immediately)`, `AddHeaderButton` (the close button is a `StudioButtons.Icon`; `Segments` builds a segmented control).
- `CreateWindow : IrisWindow` (`CreateWindow.cs`): `NoEngine`, `NoPhoto`, `AtelierNotReady`, `Photo`, `UsePhoto`, `ClearPhoto`, `Dispose` (`"Choose photo…"` secondary, `"Open Settings"` tertiary, `"Create scene"` primary and locked until the request is complete).
- `ReviseWindow : IrisWindow` (`ReviseWindow.cs`): `Placeholder`, `NeedsSomething`, `Scene`, `NextTitle`, `AddPhoto`, `Dispose` (primary `"Start"`, locked until the request is complete).
- `SettingsWindow : IrisWindow` (`SettingsWindow.cs`): `About`, `KeySaved`, `KeyFromEnvironment`, `NoKey`; a header theme button toggles `StudioTheme` and saves `theme`; `"Save key"` is locked while the field is empty; `"Remove key"` shows an `Undo` toast.

Scene-screen HUD and imaging
- `SceneHap` (`SceneHap.cs`): `Bounds`, `AddButton`, `SetOn`, `SetShown`, `Update`.
- `SceneDrawer` (`SceneDrawer.cs`): `Element`, `Content`, `IsOpen`, `Bounds`, `Open`, `Close`.
- `SceneDots` (`SceneDots.cs`): `PointClicked`, `ClusterClicked`, `ListOpen`, `ListBounds`, `Render`, `Clear`, `ShowList`, `HideList`.
- `PointCardFrame` (`PointCardFrame.cs`): shared anchored/docked card placement and leader-line base (`Shown`, `Hovered`, `AsLabel`, `Area`, `Track`, `Hide`).
- `PointCard : PointCardFrame` (`PointCard.cs`): home-tour smoked-glass card (`Width = 340`, `TextLength = 180`, `AskPiko`, `Show`, `Excerpt`).
- `ScenePointCard : PointCardFrame` (`ScenePointCard.cs`): scene-screen card (`Previous`, `Next`, `Closed`, `Details`, `BodyViewport`, `Show`, `Follow`, `SetMaxHeight`).
- `FadingLabel` (`FadingLabel.cs`): `Element`, `Shown`, `Show`, `SetText`, `Hide`.
- `SceneImages` (`SceneImages.cs`): mark-and-sweep texture cache (`Begin`, `End`, `Thumbnail`, `Photo`, `Layer`, `Picture`, `Dispose`).
- `SceneSnapshot` (`SceneSnapshot.cs`): `Off`, `CaptureBlurred`, `Release`.
- `ThumbnailCapture` (`ThumbnailCapture.cs`): `Width = 640`, `Height = 400`, `Capture`, `Still`, `Load`.

## Invariants
- `StudioShell` enforces fixed layer stacking `Home` → `TopBar` → `Windows` → `Overlay`, blocks top-bar links while `WindowOpen`, deduplicates LIFO Escape handlers, and displays at most one toast at a time (`StudioShell.cs`).
- `IrisWindow` builds content lazily once on first open, coordinates `SetWindowOpen` and `PushEscape`/`PopEscape`, restores focus on close, and falls back to a 0.3 s opacity fade when `reduceMotion` is enabled (`IrisWindow.cs`).
- `CreateWindow` and `ReviseWindow` accept only `.jpg`/`.jpeg`/`.png`, cap request text at 2000 chars, poll engine readiness every 500 ms only while open, and destroy owned preview `Texture2D`s in `Dispose` (`CreateWindow.cs`; `ReviseWindow.cs`).
- `SettingsWindow` masks the Gemini API key (`isPasswordField = true`, `maxLength = 200`), clears the field on open, close, and save, and never displays or logs the stored key (`SettingsWindow.cs`).
- `ScenesLibrary` allows deletion only for user scenes (`ScenesLibrary.cs`), translates `Strip` off-screen rather than resizing `Sheet` when closed, and defers `HomeScreen.Refresh` while `Busy` (`HomeScreen.cs`).
- `HomeTour` caps touring to `MaxPoints = 6`, invalidates stale glides/snapshots with a monotonic `token`, idles at `overview` when `!tourHome || reduceMotion`, and orbits ±8° over 40 s on scenes with no points (`HomeTour.cs`).
- `SceneDots` pools dot and cluster `Button`s by ID so per-frame `Render` allocates no UI elements and preserves hover (`SceneDots.cs`).
- `PointCardFrame` uses a monotonic `showing` counter so pending reveal/hide callbacks cannot affect a newer card (`PointCardFrame.cs`).
- `SceneSnapshot` short-circuits in batch mode and permanently sets `Off = true` if a capture+blur pass exceeds 1 ms (`SceneSnapshot.cs`).
- `ThumbnailCapture.Capture` and `Still` render with a temporary `HideAndDontSave` camera so the live camera is never mutated (`ThumbnailCapture.cs`); `Capture` writes via temp file + `Replace`/`Move`.
- `Curtain` and `FogLayer` allocate shared `HideAndDontSave` textures from the theme colours (`Page` for the curtain; `Page` and `Text3` for the fog), rebuild them when `StudioTheme.Changed` fires while attached, and the host must release them on shutdown via `Curtain.Release()` and `FogLayer.Release()` (`Curtain.cs`; `FogLayer.cs`).
- Panels over the 3D scene (`.scene-drawer`, `.scene-hap`, point cards, `.training-card`, `.cockpit-card` and the like) stay dark glass in both themes: `Studio.uss` redeclares the dark token values on them. A new over-scene panel must be added to that selector list.
- `StudioTheme.LoadFonts` verifies glyphs via `TryAddCharacters`, loads the bundled static `Inter` (Regular), `Inter-Medium` (drawn wherever USS says bold) and `Inter-SemiBold` (the "Dryrun" wordmark only) with `Segoe UI` / `Segoe UI Symbol` fallbacks, checks `Font.GetOSInstalledFontNames()` before creating OS dynamic fonts, and avoids circular bold fallback (`StudioTheme.cs`).
- `WindowsFileDrop` hooks `WndProc` only under `UNITY_STANDALONE_WIN && !UNITY_EDITOR`, queues dropped paths on `ConcurrentQueue<string[]>` for main-thread delivery in `Poll()`, calls `DragFinish` in `finally`, and restores `GWLP_WNDPROC` in `Disable()` (`WindowsFileDrop.cs`).

## Side Effects
Concrete roots: `DataRoot` = `StudioPaths.DataRoot` (`%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` or `WORKPLACE_STUDIO_DATA`), `Projects` = `StudioPaths.Projects` (`<DataRoot>\Projects` or `WORKPLACE_STUDIO_PROJECTS`).

File-system writes:
- WRITE: `ScenesLibrary.cs` | `ProjectStore.Rename` rewrites scene title into manifest (+ `project.previous.json` backup) via Core | `<Projects>\<id>\project.json`
- WRITE: `ScenesLibrary.cs` | `SceneTrash.Move` moves deleted user scene folder into trash via Core | `<Projects>\.trash\<name>@<yyyyMMddTHHmmssZ>[-n]`
- WRITE: `ScenesLibrary.cs` | `SceneTrash.Restore` moves trashed scene folder back on Undo via Core | `<Projects>\<name>` (or `<name>-restored[-n]`)
- WRITE: `ScenesLibrary.cs` | `host.Recent.Save` writes updated recent list after delete/restore via Core | `<DataRoot>\recent.json`
- WRITE: `SettingsWindow.cs` | `PikoAiConfig.StoreKey` writes or clears plaintext Gemini API key via Core | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json`
- WRITE: `ThumbnailCapture.cs` | `pixels.EncodeToJPG(85)` encodes 640×400 capture and passes bytes to `WriteBytes` | `<project>\thumbnail.jpg` or `<DataRoot>\Thumbnails\<environmentId>.jpg` (path supplied by caller, e.g. `../DesktopStudioHost.cs`)
- WRITE: `ThumbnailCapture.cs` | `Directory.CreateDirectory` creates parent directory of `jpgPath` | parent folder of `jpgPath`
- WRITE: `ThumbnailCapture.cs` | `File.WriteAllBytes` writes temporary JPEG bytes | `<folder>\.<name>.<guid>.tmp`
- WRITE: `ThumbnailCapture.cs` | `File.Replace` (no backup) or `File.Move` atomically publishes JPEG onto target | `jpgPath`
- WRITE: `ThumbnailCapture.cs` | `File.Delete` removes leftover temporary JPEG file in `finally` | `<folder>\.<name>.<guid>.tmp`

Other side effects:
- Delegated host writes: `SettingsWindow.cs` call `host.SaveSettings()` (`../DesktopStudioHost.cs`); `CreateWindow.cs`, `ReviseWindow.cs`, `ScenesLibrary.cs`, and `SettingsWindow.cs` delegate engine/photo jobs and engine path persistence through `IStudioHost` (documented in `../README.md`).
- VRAM-only screen capture (no disk write): `SceneSnapshot.cs` calls `ScreenCapture.CaptureScreenshotIntoRenderTexture(screen)`.
- File/font reads: `StudioTheme.cs` reads `Resources/Fonts/Inter`, `Inter-Medium` and `Inter-SemiBold`, installed OS fonts (`Segoe UI`, `Segoe UI Symbol`, `Consolas`), and `Environment.SpecialFolder.Fonts` (`segoeuib.ttf` fallback); `SceneImages.cs` and `ThumbnailCapture.cs` read image files and `Resources/StudioThumbnails/<environmentId>`; `CreateWindow.cs` and `ReviseWindow.cs` load preview/source photos.
- Process launches: none directly in `Studio/` (delegated via `IStudioHost`).
- Network calls: none in `Studio/`.
- Win32 P/Invoke (`UNITY_STANDALONE_WIN && !UNITY_EDITOR`): `WindowsFileDrop.cs` (`user32.dll` `SetWindowLongPtrW`, `CallWindowProcW`, `EnumWindows`, `GetWindowThreadProcessId`, `IsWindowVisible`, `GetClassNameW`; `shell32.dll` `DragAcceptFiles`, `DragQueryFileW`, `DragFinish`).
- Windows Registry (read-only, `UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN`): `StudioTheme.WindowsUsesLightTheme` reads `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` via `advapi32.dll` `RegGetValueW`; `StartupDark` also reads the `--theme light|dark` flag. No `PlayerPrefs` access.

## Verification
- Syntax check (C# 9): `powershell -File desktop-tools/Test-Core.ps1`
- Unity shell and scene-screen tests: `powershell -File desktop-tools/Test-Unity.ps1 -Filter WorkplaceStudio.Tests.StudioShellTests`
