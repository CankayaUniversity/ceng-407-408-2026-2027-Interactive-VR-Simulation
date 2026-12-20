# WorkplaceStudio.Desktop (Runtime/Studio)

## Overview
UI Toolkit studio shell and presentation components inside `WorkplaceStudio.Desktop` (`../WorkplaceStudio.Desktop.asmdef`), under namespace `WorkplaceStudio.Desktop`. It implements the home screen and idle point tour, the expandable scenes filmstrip/library sheet (with rename, trash/undo, and 7-layer hover playback), the circular-iris `Create`, `Revise`, and `Settings` modal windows, the scene-screen HUD (bottom control hap, list drawer, clustered point dots, floating/docked point cards, fading labels), the smoked-glass blur snapshot helper, offscreen JPEG thumbnail capture, typography/theme tokens, and Windows standalone file drag-and-drop.
All studio components talk to the Unity host (`../DesktopStudioHost.cs`) through `IStudioHost` (`IStudioHost.cs`) and reuse pure layout/library/trash/camera rules from `../../Core`.

## Interface
Shell, host contract, and theme
- `IStudioHost` and `EnterMode` (`Open`, `WatchBuild`, `EditPoints`) (`IStudioHost.cs`): boundary between Studio UI screens and `DesktopBootstrap` (also `JobPhoto`, `JobHeading`, `StopPhotoJob`, `Confirm`).
- `StudioShell` (`StudioShell.cs`): layered root (`Home`, `TopBar` with capsule `.nav-pill` holding `topbar-scenes` and `topbar-create` `btn--nav` buttons plus the `.topbar-settings` glass circle, `Windows`, `Overlay`), `WindowOpen`, `WindowToggled`, `SetLinks`, `SetCurrent` (`is-current` accent dot on `"topbar-scenes"` / `"topbar-create"`, or `null` for none), `PushEscape`, `PopEscape`, `SetWindowOpen`, `HandleEscape`, `ShowToast`.
- `StudioTheme` (`StudioTheme.cs`): light and dark theme palette (`Deepest`, `Page`, `Card`, `Raised`, `Text`, `Text2`, `Text3`, `Accent`, `OnAccent`, `OnScene`, `OnScene2`), `Dark`, `Changed` event, `Apply`, `Toggle`, `ApplyWordmark`, `StartupDark`, `WindowsUsesLightTheme`, animation durations (`CameraSeconds`, `IrisSeconds`, `PinSeconds`, `LibrarySeconds`, `FogDelaySeconds`, `FogSeconds`, `LayerStepSeconds`, `UndoSeconds`), fixed 56 px `HeadlineSize`, `LoadFonts` (Inter body/display with Segoe UI and Segoe UI Symbol fallbacks, Consolas mono), `FontReport`, `ApplyDisplay` (preserves USS bold on Inter so display titles draw Medium), `ApplyBody`, `ApplyMono`.
- `ShortcutGuard.Allows(focused)` (`ShortcutGuard.cs`); `FullScreenToggle.IsFullScreen / Next` (`FullScreenToggle.cs`).
- `PinLogo` (`PinLogo.cs`): training point marker drawn with `painter2D` in `StudioTheme.Accent`.
- `StudioIconKind`, `StudioIcon` and `ThresholdMark` (`StudioIcons.cs`): 21 vector icons (including `Photos` and `Alert`) on a 24×24 grid and the 48×48 brand mark, drawn with `painter2D` in `resolvedStyle.color`.
- `StudioButtons` (`StudioButtons.cs`): shared button factory: `Make` (`primary`, `secondary`, `tertiary`, `danger`, with an optional `StudioIconKind` painted via `generateVisualContent` with no child elements so text measurement works, supporting `btn--home` and `btn--nav` / `is-current` icon offsets), `Icon` (icon-only `btn--icon` button keeping a `StudioIcon` child), `Lock` (disables a button and swaps a painted primary icon to `StudioIconKind.Lock`), and internal `CurrentIcon`.
- `WindowsFileDrop` (`WindowsFileDrop.cs`): `Dropped`, `Enabled`, `Poll`, `Enable`, `Disable`.

Home screen, scenes library, and transitions
- `HomeScreen` (`HomeScreen.cs`): `Visible`, `FogGone`, `FogParting`, `Tour`, `Library`, `Show`, `ApplyMotion`, `Hide`, `Refresh`, `ShowFog`, `ShowStill`, `Picture`, `ClearFog`, `StopTour`, `RemoveFog`, `Dispose`, `NewSceneText` (56 px `"Rehearse the shift"` / `"before the shift"` headline at `left: 64px`, motto `"Build a walkable training room from photos of the real one"`, primary `btn--home` `"Create scene"` `home-new`, tertiary `btn--home` `"Open scene"` `home-open`, and restoring `topbar-scenes` active state when an iris window closes over the open library).
- `HomeTour` (`HomeTour.cs`): `MaxPoints = 6`, `PointX = 0.58f`, `PointY = 0.46f`, `Running`, `Paused`, `CardShown`, `Start`, `Stop`, `Pause`.
- `ScenesLibrary` (`ScenesLibrary.cs`): `StripLength = 8`, `Sheet`, `Strip`, `Shade`, `IsOpen`, `Items`, `Busy`, events `Toggled`/`Deleted`/`BusyEnded`/`Resized`, `Refresh`, `UpdateActions`, `Toggle`, `Open`, `Close`, `Leave`, `Place`, `"Recent scenes"` strip (full width `left: 64px` to `right: 24px`, reserving 156 px right margin on the closed row while Piko is visible) ending with focusable `scenes-all-tile` (`"All scenes"` + scene count), `/` and `Ctrl+F` search-focus shortcut while open, `SetCurrent("topbar-scenes")` / `SetCurrent(null)` sync, and `library-open-folder` (`"Open a project folder"`, calling `host.OpenProjectFolder()`) in the open library header.
- `FilmstripItem : VisualElement` (`FilmstripItem.cs`): `Entry`, `Frame`, `HasLayers`, `StripHeight`, `SetActions`, `EditTitle`, `EndEditTitle`, `PlayLayers`, `ResetLayers`, `StageText`, `Meta`.
- `Curtain : Image` (`Curtain.cs`, `Release` `:24`); `FogLayer : VisualElement` (`FogLayer.cs`, `Gone`, `Parting`, `Age`, `Part`, `Release` `:88`); `PinTransition` (`PinTransition.cs`, `Play` `:34`, `Stop` `:64`).

Iris modal windows
- `IrisWindow : VisualElement` (`IrisWindow.cs`): `OpenClass = "iris--open"`, `IsOpen`, `Moving`, `Open(origin)`, `Close(immediately)`, `PictureShare`, `PictureExtra`, `Footer`, `Scroll`, `SetTitle`, `ShowPicture` (with optional centred `ThresholdMark` empty-panel placeholder), `AddHeaderButton` (inserts into `.iris-title-actions` before the `Esc` `.iris-keycap` and `iris-close` `StudioButtons.Icon` button), `Kicker` (heading label `iris-kicker`, no uppercase/mono), and optional left `.iris-picture` split panel when `PictureShare > 0`; `Segments` styles `iris-segments` / `iris-segment` as a raised selection with a 6 px `--accent` `Dot.png` indicator.
- `EngineBanner` (`EngineBanner.cs`): shared inline engine-missing banner with `Build(host, openSettings = null)` (alert icon, `"The scene engine was not found."`, `"How to install"` notice, optional `"Open Settings"`) and `Show(banner, state)`.
- `CreateWindow : IrisWindow` (`CreateWindow.cs`): title `"Create a scene"`, `PictureShare = 0.42`, `960x600` preview, empty left-panel placeholder (`"Your room will appear here"`), inline engine-missing banner (`EngineBanner.Build` / `EngineBanner.Show`, `"How to install"` notice + `"Open Settings"`), single-photo media tray (drop area, 120×80 thumbnail with always-visible `.thumb-remove`, inline error row + invalid tile on unsupported/unreadable files), boxed teach field, `"Detailed · about 15 min"` / `"Quick · about 1 min"` segments, `Enter` / `Ctrl+Enter` submit shortcut, footer pinned into `IrisWindow.Footer` when panel height < 800, `"Other sources"` GLB import, `SetCurrent("topbar-create")` / `SetCurrent(null)` sync in `OnOpened` / `OnClosed`, and the live building view (`ShowingBuilding`, `RefreshJob`, 7 layer rows / Quick row, latest layer render on left, `"Hide"` and confirmed `"Stop building"` via `host.StopPhotoJob()`); `NoEngine`, `NoPhoto`, `AtelierNotReady`, `Photo`, `UsePhoto`, `ClearPhoto`, `Dispose`.
- `ReviseWindow : IrisWindow` (`ReviseWindow.cs`): `Placeholder`, `NeedsSomething`, `Scene`, `NextTitle`, `AddPhoto`, `Dispose` (primary `"Start"`, locked until the request is complete).
- `SettingsWindow : IrisWindow` (`SettingsWindow.cs`): `PictureShare = 0.30`, `SceneImages` showing `host.Backdrop` still with engine status dot/label in `PictureExtra` (disposed on close and in `Dispose`), `About`, `KeySaved`, `KeyFromEnvironment`, `NoKey`; header `settings-theme` button toggling `StudioTheme` and saving `Settings.theme`; split 220 px `.settings-menu` (icon + label `.settings-menu-item` buttons with `.is-selected` dot and Up/Down arrow navigation) and `.settings-pane` under a hairline rule showing one section at a time (`Piko and training language`, `Default mode for new scenes` with `"Detailed · about 15 min"` / `"Quick · about 1 min"`, `"Engine folder"` + `"Change…"`, status dot + `EngineBanner`, `Piko` with boxed masked key field + inline status + locked `"Save key"` / `"Remove key"` with `Undo` toast, `Motion` toggles, and `About` with version/engine/AI director rows, `"Open data folder"` button, and `"Keyboard"` shortcut list including `"Ctrl+N"`).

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
- `ThumbnailCapture` (`ThumbnailCapture.cs`): `Width = 1600`, `Height = 1000`, `Capture`, `Still`, `Load`.

## Invariants
- `StudioShell` enforces fixed layer stacking `Home` → `TopBar` → `Windows` → `Overlay`, blocks top-bar links while `WindowOpen`, keeps Home with no active nav item (`SetCurrent(null)` while neither library nor `CreateWindow` is open), deduplicates LIFO Escape handlers, and displays at most one toast at a time (`StudioShell.cs`).
- `IrisWindow` builds content lazily once on first open, coordinates `SetWindowOpen` and `PushEscape`/`PopEscape`, restores focus on close, and falls back to a 0.3 s opacity fade when `reduceMotion` is enabled (`IrisWindow.cs`).
- `CreateWindow` and `ReviseWindow` accept only `.jpg`/`.jpeg`/`.png`, cap request text at 2000 chars, poll engine readiness (and in `CreateWindow`, running job progress) every 500 ms only while open, and destroy owned preview/building `Texture2D`s in `Dispose` (`CreateWindow.cs`; `ReviseWindow.cs`); `SettingsWindow` clears its picture and disposes its `SceneImages` in `OnClosed()` and `Dispose()` (`SettingsWindow.cs`).
- Toolbar and UI selections use a raised surface (`--raised`) with a `--hairline` border (transparent on `.btn--nav.is-current`) and a 6 px accent dot (`.selectable.selected` with tinted `Dot.png` in `DesktopControls.uss`; `.btn--nav.is-current`, `.iris-segment--on`, and `.settings-menu-item.is-selected` in `Studio.uss`); solid `--accent` is reserved for primary actions.
- `SettingsWindow` masks the Gemini API key (`isPasswordField = true`, `maxLength = 200`), keeps `Save key` locked while the field is empty, clears the field on open, close, and save, keeps any `Remove key` `Undo` value only inside its closure, and never displays or logs the stored key (`SettingsWindow.cs`).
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
- WRITE: `ThumbnailCapture.cs` | `pixels.EncodeToJPG(85)` encodes 1600×1000 capture and passes bytes to `WriteBytes` | `<project>\thumbnail.jpg` or `<DataRoot>\Thumbnails\<environmentId>.jpg` (path supplied by caller, e.g. `../DesktopStudioHost.cs`)
- WRITE: `ThumbnailCapture.cs` | `Directory.CreateDirectory` creates parent directory of `jpgPath` | parent folder of `jpgPath`
- WRITE: `ThumbnailCapture.cs` | `File.WriteAllBytes` writes temporary JPEG bytes | `<folder>\.<name>.<guid>.tmp`
- WRITE: `ThumbnailCapture.cs` | `File.Replace` (no backup) or `File.Move` atomically publishes JPEG onto target | `jpgPath`
- WRITE: `ThumbnailCapture.cs` | `File.Delete` removes leftover temporary JPEG file in `finally` | `<folder>\.<name>.<guid>.tmp`

Other side effects:
- Delegated host writes: `SettingsWindow.cs` call `host.SaveSettings()` (`../DesktopStudioHost.cs`); `CreateWindow.cs`, `ReviseWindow.cs`, `ScenesLibrary.cs`, and `SettingsWindow.cs` delegate engine/photo jobs and engine path persistence through `IStudioHost` (documented in `../README.md`).
- VRAM-only screen capture (no disk write): `SceneSnapshot.cs` calls `ScreenCapture.CaptureScreenshotIntoRenderTexture(screen)`.
- File/font reads: `StudioTheme.cs` reads `Resources/Fonts/Inter`, `Inter-Medium` and `Inter-SemiBold`, installed OS fonts (`Segoe UI`, `Segoe UI Symbol`, `Consolas`), and `Environment.SpecialFolder.Fonts` (`segoeuib.ttf` fallback); `SceneImages.cs` and `ThumbnailCapture.cs` read image files and `Resources/StudioThumbnails/<environmentId>`; `CreateWindow.cs` and `ReviseWindow.cs` load preview/source photos.
- Process launches: `SettingsWindow.cs` launches `explorer.exe` on `StudioPaths.DataRoot` when `"Open data folder"` is clicked (with `host.Notice` on failure); other launches are delegated via `IStudioHost`.
- Network calls: none in `Studio/`.
- Win32 P/Invoke (`UNITY_STANDALONE_WIN && !UNITY_EDITOR`): `WindowsFileDrop.cs` (`user32.dll` `SetWindowLongPtrW`, `CallWindowProcW`, `EnumWindows`, `GetWindowThreadProcessId`, `IsWindowVisible`, `GetClassNameW`; `shell32.dll` `DragAcceptFiles`, `DragQueryFileW`, `DragFinish`).
- Windows Registry (read-only, `UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN`): `StudioTheme.WindowsUsesLightTheme` reads `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` via `advapi32.dll` `RegGetValueW`; `StartupDark` also reads the `--theme light|dark` flag. No `PlayerPrefs` access.

## Verification
- Syntax check (C# 9): `powershell -File desktop-tools/Test-Core.ps1`
- Unity shell and scene-screen tests: `powershell -File desktop-tools/Test-Unity.ps1 -Filter WorkplaceStudio.Tests.StudioShellTests`
