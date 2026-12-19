# Dryrun Redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan phase by phase. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship the owner-approved Dryrun redesign of the Unity desktop app: new name, light and dark themes with one teal accent, one button system, a split window for Create and Settings, the Create and Settings rebuilds, and the glass-pill navigation. The design is decided; this plan only says how to build it.

**Architecture:** All colour comes from one set of USS variables on `#studio` (`--deepest --page --card --raised --hairline --dashed --text --text-2 --text-3 --accent --on-accent --positive --negative --glass`). The class `theme-light` or `theme-dark` on `#studio`, set by `StudioTheme`, swaps the set. C# that draws colour reads the same values from `StudioTheme`. The theme choice lives in `studio-settings.json` (`StudioSettings.theme`, engine-free, tested in `desktop-tests`). Icons and the Threshold mark are drawn in C# with `Painter2D` (`StudioIcons.cs`), like `PinLogo`.

**Tech Stack:** Unity 6 (UI Toolkit, USS), C# 9, Inter (SIL OFL), .NET console test runner (`desktop-tests`), Unity EditMode tests.

**Sources (outside git, `E:/Ders/Bitirme/studio-ui-review/`):** `plan.md` (decisions, rename scope), `tokens.md`, `PRODUCT.md` (copied to the repo root), `critique-2026-12-18.md` (F1-F16 and N1-N10), `mockups/14-final.html`, `mockups/15-states.html`, `options/14-final-*.png`, `options/15-*.png`.

## Global Constraints

- Work on the release branch. Nothing is committed or pushed without the owner's yes. Commits carry no Claude co-author line.
- No raw colour (`#hex`, `rgb()`, `rgba()`) and no amber variable stays in `Studio.uss` or `DesktopControls.uss`, except the two token blocks and documented scrims over photos or the 3D scene (`/* scrim */`). The accent is used only on the primary action, the on-state of a toggle and the 6 px iris dot of the current selection.
- USS has no blur, box-shadow, gap or outline: the glass pill is a plain translucent fill, the light-theme window shadow is dropped, focus is a border colour. Borders are always 1 px (transparent when unused) so hover and focus never shift the layout.
- Every transition keeps its reduce-motion path (`#studio.reduce-motion` or the existing `--still` classes).
- UI text is English, short and plain: "Create scene", "Open scene", "Rehearse the shift before the shift". No exclamation marks.
- Rename scope: visible brand, window title, `Dryrun.exe`, Unity `productName`. Unchanged: `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`, `WORKPLACE_STUDIO_DATA` / `_PROJECTS`, `WorkplaceStudio.*` namespaces and assemblies, test class names, the build output folder `Builds\WorkplaceStudio-Windows`.
- Do not restructure `Runtime/Components/*`, `DesktopDeviceLibrary.cs`, `DesktopTrainingUI.cs`, `DesktopEquipmentUI.cs`, `LibraryDevices.cs`, `LocalSceneLoader.cs`, `Cockpit*.cs`, `PikoPortrait.cs`: only colours, strings and class names. The `.library-*` USS rules are recoloured, not redesigned.
- Every folder with changed code keeps its `README.md` current in the same change.
- Bulk code and USS are written by Gemini through `agy-delegate`; the session reviews every diff line by line and runs the gates itself.
- Gates: `powershell -File desktop-tools/Test-Core.ps1` (172 after Phase 0) and `desktop-tools/Test-Unity.ps1 [-Filter '<regex>']`. Unity runs one at a time on this PC; use the lock script, and do not edit `Assets/` while Unity runs.
- Screenshots: `Build-Windows.ps1`, then `Run-HudTour.ps1 -Name <name> -Only studio -Width 1920 -Height 1080 [-Theme light|dark]`. Compare with `options/14-final-*.png` and `options/15-*.png` and fix what differs.

## Phase 0: Rebrand and theme tokens

**Covers:** N1 (one sun/moon button, tooltip on hover only); F16 (no glow, no side-tab, no eyebrows); F10 (accent has few jobs); F11 (contrast measured in both themes); the rename and palette rows of `plan.md`.

**Files:**
- Create: `PRODUCT.md` (repo root), `Runtime/Studio/StudioIcons.cs` (`StudioIcon`, `ThresholdMark`), `Tests/Editor/StudioThemeTests.cs`, `Resources/Fonts/Inter.ttf`, `Editor/Icons/dryrun-{16,24,32,48,256}.png`
- Modify: `Core/StudioSettings.cs` (`theme`, `IsDark`), `Resources/Studio.uss`, `Resources/DesktopControls.uss`, `Runtime/Studio/StudioTheme.cs`, `Runtime/Studio/StudioShell.cs`, `Runtime/Studio/PinLogo.cs`, `Runtime/Studio/Curtain.cs`, `Runtime/Studio/FogLayer.cs`, `Runtime/DesktopBootstrap.cs`, `Editor/DesktopBuild.cs`, `desktop-tools/*.ps1`, `Unity_Uygulama_Baslat.cmd`, READMEs
- Delete: `Resources/Fonts/BarlowSemiCondensed-Bold.ttf`
- Test: `desktop-tests/StudioCoreTests.cs`

- [ ] **Step 1: Core.** `StudioSettings.theme` is `""` (never chosen), `"light"` or `"dark"`; any other value falls back to `""`. `IsDark(windowsUsesLightTheme)` returns the saved choice, else the opposite of Windows. Tests: default, round trip, unknown value, wrong type, `IsDark` truth table.
- [ ] **Step 2: Tokens.** Replace the `#studio` variables with `#studio, #studio.theme-dark` and `#studio.theme-light` from `tokens.md`. Recolour both USS files by role (surfaces, hairlines, text steps, accent, status, scrims). Old names `--ground --line --ink --headline --muted --dim --amber --on-amber` are gone.
- [ ] **Step 3: Theme in code.** `StudioTheme` gets `Dark`, `Changed`, `Apply(root, dark)`, `Toggle()`, `WindowsUsesLightTheme()` (registry `AppsUseLightTheme`, read only, via `RegGetValueW`; dark on any failure) and `StartupDark(settings)` (a `--theme light|dark` argument wins, used by the HUD tour). The old constants become `Page Deepest Card Raised Text Text2 Text3 Accent OnAccent`; `OnScene` stays as the scrim text. `Curtain` and `FogLayer` build their textures from the theme and rebuild on `Changed`. `DesktopBootstrap` applies the theme once the settings are read.
- [ ] **Step 4: Font.** Inter replaces Barlow and Segoe UI as body and display face; Segoe UI Symbol and Segoe UI stay as fallbacks; Consolas stays for `ApplyMono`. `OFL.txt` carries the Inter licence. Unity cannot select a named instance of a variable font, so only the default weight (400) is available: check weight 500 and 600 on screen and report the gap.
- [ ] **Step 5: Mark and icons.** `StudioIcon` draws the Threshold set from the SVG paths of `mockups/14-final.html` (24 grid, stroke 1.75, one filled dot each, colour from the resolved text colour). `ThresholdMark` draws the mark. The top-bar brand becomes mark + "Dryrun"; the gear becomes the Settings icon. `PinLogo` stays: it marks a training point.
- [ ] **Step 6: Rename.** UI strings, window title, `Dryrun.exe` in `DesktopBuild.cs`, `Build-Windows.ps1`, `Run-HudTour.ps1`, `Unity_Uygulama_Baslat.cmd`, the launcher, `productName`, menu paths, READMEs. `DesktopBuild` sets the app icon from `Editor/Icons` with `PlayerSettings.SetIcons` and restores the old one afterwards. `ProjectSettings.asset` may change `productName` only. Nothing in the app reads `Application.persistentDataPath` or `PlayerPrefs`, so the rename moves no user data; only Unity's own `Player.log` folder follows the product name.
- [ ] **Step 7: Theme button.** One `btn--icon` in the Settings title row shows the icon of the theme you switch to (moon in light, sun in dark), tooltip only on hover. A click calls `StudioTheme.Toggle()` and saves `settings.theme`. The mock-up's "Dark state" inset box is not built.
- [ ] **Step 8: HUD tour.** `Run-HudTour.ps1 -Theme light|dark` passes `--theme`.
- [ ] **Step 9: Verify.** Core gate (172 pass). `StudioThemeTests` (class switch, contrast of every text step on page and of on-accent on accent in both themes, every icon draws). `Test-Unity.ps1 -Filter StudioShellTests`. HudTour of home, Create and Settings in both themes into `Builds/HudTour/<name>/`. Search both USS files for raw colours and old variables: none. Check the 16 px icon next to the 32 px one (it must not read as a phone).

**Checks:** Core 172 pass; `StudioThemeTests` pass; `StudioShellTests` pass; six HudTour pictures (home, Create, Settings in both themes) match the mock-ups except the items under Open Decisions; no raw colour left.

## Phase 1: Button system

**Covers:** F3 (button hierarchy), F9 / critique F8 (Save key), critique F4 and N2 (one verb per action), F10 (accent only on the primary action).

**Files:**
- Modify: `Resources/Studio.uss`, `Runtime/Studio/HomeScreen.cs`, `Runtime/Studio/CreateWindow.cs`, `Runtime/Studio/SettingsWindow.cs`, `Runtime/Studio/IrisWindow.cs`, `Runtime/Studio/StudioShell.cs` (toast action), `Tests/Editor/StudioShellTests.cs`, `Runtime/Studio/README.md`

- [ ] **Step 1: Classes.** `.btn` (36 px, 8 px radius, 1 px border always present), `.btn--primary` (accent fill; disabled = raised fill, dim text, no brown), `.btn--secondary` (raised fill, hairline border), `.btn--tertiary` (text only, raised on hover), `.btn--danger` (negative text; real destructive confirms only), `.btn--icon` (36 px square), `.btn--home` (44 px), `.btn__icon` (18 px leading slot). States: hover, `:focus` (border colour, never the accent), active, disabled. A `#studio.reduce-motion` rule turns the transitions off.
- [ ] **Step 2: Move the controls.** `.home-new`, `.create-start`, `.create-choose`, `.settings-button`, `.iris-link`, `.iris-segment`, `.iris-close` get `btn` classes in C#. Old class names stay as aliases only where a test queries them by name; otherwise their rules are deleted. Leading icons: Create (primary), Open, Lock (disabled primary), Trash on "Remove key".
- [ ] **Step 3: Copy (N2).** Home primary "Create scene" (the mock-up still says "Create a scene"; the critique decided one verb), secondary "Open scene". The window title stays "Create a scene". Nav items stay "Create" and "Scenes".
- [ ] **Step 4: Rules.** "Remove" actions are secondary/tertiary with ink text, never red. Removing the key shows a toast with Undo. `SettingsWindow` disables "Save key" while the field is empty. The toast action is ink, not accent.
- [ ] **Step 5: Verify.** Unity filter `StudioShellTests` plus any test touched. HudTour of home, Create and Settings: no layout shift on home when hovering the primary; disabled Save key is raised, not brown.

**Checks:** `StudioShellTests` pass; HudTour of home, Create and Settings: no layout shift on home, disabled primary is raised and not brown, Remove is ink.

## Phase 2: Window background (split window)

**Covers:** critique F2 (flat window), F8 / F7 (close button far from the title), F6 (picture gets a job: current scene name, "Current scene", engine status dot).

**Files:**
- Modify: `Runtime/Studio/IrisWindow.cs`, `Runtime/Studio/CreateWindow.cs`, `Runtime/Studio/SettingsWindow.cs`, `Resources/Studio.uss`, `Tests/Editor/StudioShellTests.cs`, `Runtime/Studio/README.md`

- [ ] **Step 1:** `IrisWindow` gets a left `.iris-picture` panel (deepest backing, the photo, a plain `--scrim` at the bottom, caption text in `--scrim-text`). Create shows the chosen photo, else the current scene's still. Settings shows the current scene's still at 30 % width with scene name, "Current scene" and the engine status dot.
- [ ] **Step 2:** Title row: title left, "Esc" keycap and a close icon button right, next to the title.
- [ ] **Step 3: Verify.** Contrast of the caption on the brightest scene (Charité operating room) and the darkest (Boeing cockpit); reduce-motion open and close; Esc order of open windows still works.

**Checks:** Create and Settings show the picture on the left and Esc plus close in the title row; contrast measured on two scenes.

## Phase 3: Create layout

**Covers:** critique F3, F4, F5, F13, F14, F15; N4, N5, N6, N8, N10; plan rows "Create source cards", "Create layout".

**Files:**
- Modify: `Runtime/Studio/CreateWindow.cs`, `Runtime/Studio/ScenesLibrary.cs` (Open a project folder), `Resources/Studio.uss`, `Runtime/Studio/README.md`
- Create: `Runtime/Studio/MediaTray.cs`, `Tests/Editor/CreateWindowTests.cs`

- [ ] **Step 1:** Rebuild `CreateWindow.Build()` per `mockups/14-final.html` and `15-states.html`: title "Create a scene"; photo/video form open at once; media tray (thumbnails, ✕ each, "Add more" tile, count "4 of 20", one scrolling row at every width: N10); teach field boxed with a dim placeholder; modes "Detailed · about 15 min" and "Quick · about 1 min"; button "Create scene"; under it "Other sources" with "Import a GLB model". "Open a project folder" moves to the Scenes screen.
- [ ] **Step 2: States.** Empty, file error on the bad thumbnail, video locks the mode row with the reason said once (N8), building (seven layers; the left panel shows the latest layer render: N4), Stop asks "Stop and lose this build?" and Esc hides while it keeps building (N5), engine missing shows an inline banner with "How to install" (N6). Enter hint on every state.
- [ ] **Step 3: Engine limit (open).** The engine takes one JPG/PNG today. The tray ships; Start explains what the engine can use, or the tray is limited to one photo, until the video-scene work lands. The owner decides when. Keep: `.jpg/.jpeg/.png` only (plus `.mp4` later), 2000-character request limit, engine polling only while open, preview texture disposed.
- [ ] **Step 4: Verify.** Drop a photo, choose a photo, Quick mode on a test photo, import a GLB, open a project folder from Scenes. "Create scene" stays visible at 1366x768.

**Checks:** the five Create actions still work; the seven-layer building state and the file error state match `15-*.png`; 1366x768 keeps the button visible.

## Phase 4: Settings layout

**Covers:** critique F5, F6, F7, F10, F11 (first review), F6 / F8 (second review), N6; H7 (shortcut list).

**Files:**
- Modify: `Runtime/Studio/SettingsWindow.cs`, `Resources/Studio.uss`, `Runtime/Studio/README.md`
- Test: `Tests/Editor/SettingsWindowTests.cs`

- [ ] **Step 1:** Side navigation: title row, a 220 px menu (Language, Default mode for new scenes, Piko, Motion, About; Threshold icons; selected row = raised surface + 6 px iris dot), the section on the right. Menu label equals the section heading.
- [ ] **Step 2: Keys.** Keep the key rules: masked field, cleared on open, close and save, never shown or logged. Save disabled until typed; Remove ink; toast Undo.
- [ ] **Step 3:** Engine line with a status dot (teal working, positive ready, muted missing) and the N6 banner when missing. "About": version, "Open data folder" (`StudioPaths.DataRoot`), the shortcut list, engine and model names (moved out of Create).
- [ ] **Step 4: Verify.** Change language, mode, save and remove a test key, toggle every switch and the theme button, restart, confirm persistence in `studio-settings.json`.

**Checks:** settings persist after a restart; the theme button survives a restart; the key never appears in logs.

## Phase 5: Navigation from home

**Covers:** critique F1, F9 (second review), N3, N9; H7 (Ctrl+N, keyboard reach to sort and search).

**Files:**
- Modify: `Runtime/Studio/StudioShell.cs`, `Runtime/Studio/HomeScreen.cs`, `Runtime/Studio/ScenesLibrary.cs`, `Resources/Studio.uss`, `Runtime/Studio/README.md`

- [ ] **Step 1:** One glass pill (`--glass` fill, hairline border) with Scenes and Create as icon buttons; the gear becomes a glass circle. Hover raised; active page has the 6 px iris dot; Home has no active item (N3); a visible focus ring.
- [ ] **Step 2:** The strip runs full width and ends with an "All scenes" tile (N9). Home headline "Rehearse the shift before the shift", subline "Build a walkable training room from photos of the real one".
- [ ] **Step 3: Verify.** The iris still grows from the clicked control; focus order brand, nav, gear; the point tour pauses while a window opens; Ctrl+N opens Create.

**Checks:** iris origin, focus order and point-tour pause in both themes.

## Phase 6: Final pass

- [ ] **Step 1:** Run `/impeccable critique` on home, Create and Settings and compare with 29/40.
- [ ] **Step 2:** Fresh HudTour pictures of both themes into `docs/assets/`; README note; full Unity gate and Core gate.
- [ ] **Step 3:** Ask the owner before any commit; list the `ProjectSettings.asset` lines changed.

## Review Focus

1. **Light theme on the live scene.** The home curtain, fog and top bar must turn light without washing out the scene. Check the first frame, the point tour and a window opening, in both themes.
2. **Contrast.** Muted text on raised surfaces (4.57:1 light), teal as text, and `--scrim-text` over the brightest scene. Re-measure after every colour change; `StudioThemeTests` holds the numbers for the tokens.
3. **Theme state.** First launch follows Windows and writes nothing; the first click on the theme button writes `theme`. A broken or unknown value must fall back to following Windows. Test: `studio settings keep the theme only when it is light or dark`.
4. **Rename leaks.** A search for "Workplace Studio" and `WorkplaceStudio.exe` finds only history paragraphs, identifiers, the data folder and the output folder. A moved data folder would hide every user's scenes.
5. **Old class names.** Tests and C# query `home-new`, `create-start`, `topbar-settings`, `iris-close` by name. Remove a USS rule only after a search for the name returns no C# or test use.

## Finding Map

| Finding | Phase | Note |
|---|---|---|
| N1 sun/moon button | 0 | one icon button in the Settings title row, tooltip on hover |
| N2 one verb per action | 1 | buttons "Create scene", "Open scene" |
| N3 no active item on Home | 5 | pill |
| N4 latest layer in the left panel | 3 | building state |
| N5 confirm Stop, Esc hides | 3 | building state |
| N6 engine missing has an action | 3, 4 | banner with "How to install" |
| N7 Settings picture | none | kept by the owner |
| N8 say "Video scenes take longer" once, Enter hint everywhere | 3 | |
| N9 strip full width, "All scenes" tile | 5 | |
| N10 same order at every size | 3 | one scrolling thumbnail row |
| F1 navigation | 5 | glass pill |
| F2, F8 split window, close next to title | 2 | |
| F3, F9 buttons, Save key | 1 | |
| F4, F6 Create layout, boxed teach field | 3 | |
| F5, F7, F10, F11 Settings | 4 | |
| H7 shortcuts | 4, 5 | list in About, Ctrl+N, keyboard reach to sort and search |

## Open Decisions (for the owner; the executor must not choose silently)

1. **Home verb.** The mock-up says "Create a scene" / "Open a scene"; critique N2 says "Create scene" / "Open scene". This plan follows N2.
2. **Weights 500 and 600.** Unity draws only the default instance of a variable font. Options: ship static Inter Medium and SemiBold files (OFL allows it), or keep 400 everywhere.
3. **Over-scene panels.** Point cards, tour captions and the scene HUD stay dark glass with light text in both themes (documented scrims). The mock-ups do not draw them in the light theme.
4. **Home headline and layout.** The approved headline (56 px, two lines) replaces the current 7.4 %-of-width headline in Phase 5; until then Phase 0 keeps the old text with the new font.
5. **App icon tile.** Dark ink tile (#0b0d14), off-white door, teal dot. Not drawn in the mock-ups.
6. **Window shadow and blur.** USS has neither; the light window has a hairline only and the glass pill has no blur.
7. **Create engine limit.** One photo today; see Phase 3 step 3.

## Owner answers (2026-12-19)
2: static Inter Medium + SemiBold. 3: dark glass in both themes. 5: dark ink tile. 7: tray limited to one photo for now.
