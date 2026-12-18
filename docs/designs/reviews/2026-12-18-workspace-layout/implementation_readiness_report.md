# Stage 9: Implementation Readiness Test (single pass)

Target: DetailedRange 73..143. Reviewers: egm-implementation-readiness, egm-codebase-details (both implementation-readiness-standard), egm-style.
Verdict of both technical reviewers: not ready. No Blockers; 20 Major, 23 Nit in total.

## Implementation readiness (IR)

- **IR1 Major, step 3 order:** old data is deleted before the marker makes the new location live, and "verify" is undefined. Fix: copy, verify (count + size or hash per tree), create the marker, smoke-test from Studio, delete old copies only in step 5. Close Studio, the web server and `ollama serve` first.
- **IR2 Major, no rollback:** step 1 already rewrites `piko-ai.json` and the keystore, so "old data is untouched" is false. Fix: give each step its undo; step 5 has none and keeps its explicit confirmation.
- **IR3 Major, DPAPI format:** state the entropy and payload encodings (UTF-8, no newline), the flag `CRYPTPROTECT_UI_FORBIDDEN`, no description, and an atomic write.
- **IR4 Major, migrations:**
  - A deleted key comes back because the old file is migrated again. Fix: migrate only when the new file is missing and no `.migrated` sibling exists, then write that sibling.
  - The conflict rule is missing (the store already holds a different key).
- **IR5 Major, env var precedence:** does `BITIRME_WORKSPACE` alone imply `<ws>\studio`? The settings file needs the Studio data root; pass `WORKPLACE_STUDIO_DATA`. Fix: one precedence table.
- **IR6 Major, `paths.py` API:** functions and the return value with no workspace are not defined. Blender scripts run in Blender's Python; `.cmd` files cannot import it.
- **IR7 Major, C# API:** members are not named. Behaviour when the start folder is unset is not stated (`DesktopBootstrap.cs:47` reads `StudioPaths` in `Awake`; the tests never set it). Editor tools need the workspace root, not the Studio root.
- **IR8 Major, step 4/5:**
  - `scene-engine.json` stores an absolute `ai3d` root (`DesktopPhotoScene.cs:69`).
  - There is no source diff of ai3d against the git copy.
  - Git-ignored `web/.env.local` must be carried over.
- **IR9 Major, step 2:** the method of running Backfill and the pass rule are missing. The simplest method: open Studio once, then list projects without `source\build.json`.
- **IR10 Major, tests:**
  - Missing: cross-runtime key interop, keystore migration including delete, Studio env hand-off, the `server.py` fallback.
  - Unclear: the PowerShell runner and the fixture schema.
  - "A pipeline run" is not runnable (it needs GPU and models).
- **IR11 Major, grep test:** roots, extensions, regex and exclusions are not given.
- **IR12-IR15 Nit:**
  - Give one file list.
  - Split step 1 into 1a (lookup and writers) and 1b (secrets).
  - `blender/out` has no move and `.local/` has no destination.
  - Decide Q1 now.

## Codebase details (CD)

Verified correct: `SceneEngine.Locate` walks up; `FolderNames` contains "ai3d"; `DesktopPhotoScene.cs:62`; `job_dir`/`JobFolder`; the `_atelier` fallback `:428-429`; `StudioPaths.cs:15-17`; `TrainingData.cs:136-138`; `noEngineReferences`; `desktop-tests/Program.cs:919`; `Run-HudTour.ps1:15,27`.

- **CD1 Major:** `web/engine.py:31,51-69` (`with_paths`) builds `*_path` from `ROOT/"output"`, and stage images are stored as `SceneStage.ImagePath`. After the move, `SaveFromJob` silently loses stage images. `web/engine.py` must use `paths.py` for output too.
- **CD2 Major:** the Launcher `Build()` writes and checks `root\Builds\WorkplaceStudio-Windows-Latest` (`Program.cs:18,194,210`) and points to `root\Logs\desktop-build.log` (`:212`). It would report a failure after a successful build.
- **CD3 Major:** `DesktopBuild.BuildWindows` runs in `-batchmode` with no Runtime startup. Fix: `Build-Windows.ps1` passes absolute builds and tools folders as arguments or env, like `-workplaceOutputFolder` and `WORKPLACE_PIKO_VOICE_SOURCE`. Then the Editor needs no lookup.
- **CD4 Major:** Python cannot find `studio\scene-engine-settings.json`. Add `studio_data()`, pass `WORKPLACE_STUDIO_DATA`, and name the fallback.
- **CD5 Major:**
  - A test with only `BITIRME_WORKSPACE` writes into the real `studio\Projects`.
  - No pipeline test exists (only `tests/test_revise.py`).
  - Module-level constants (`pipeline.OUTPUT`, `atelier.JOBS`, `keystore.DIR`, the default `revise.prepare(jobs_root=atelier.JOBS)`) are bound at import time.
- **CD6 Major:** `desktop-tests/StudioCoreTests.cs:507-518` assert a plain-text key, and `SettingsWindow.cs:109,118` use `StoreKey(file, key)` / `HasStoredKey(file)`. New signatures are needed, plus a way to inject the store into the static `PikoAiConfig`.
- **CD7 Major:** DPAPI interop (same as IR3). `keystore.save` stores plain text on non-Windows (`:57-59`).
- **CD8 Major:** `generate_cockpit.py:8` `TEXTURES_DIR` is also a dead absolute input path.
- **CD9 Major:** `Baslat_Sahne_Atolyesi.cmd:8,11,17` sets `HF_HOME`/`OLLAMA_MODELS` and starts `ollama serve` before Python runs.
- **CD10-CD14 Nit:**
  - Backfill runs from `FindOlderSources()` on every `RefreshScenes()` (`DesktopStudioHost.cs:90,96-128`), so opening Studio once already performs step 2.
  - The `Run-HudTour.ps1:33-34` comment depends on Backfill.
  - The `job_dir` event is emitted at `web/jobs.py:136`; fast jobs emit none.
  - The env hand-off happens at both `DesktopPhotoScene.cs:115-119` and `:269-276`.
  - `web/static/js/app.js:595,599` and `web/server.py:277` contain the old names.

## Style (S9)

- **M1:** "step 2" means both a lookup rule and a migration step. Use "rule 1-3" for the lookup.
- **M2:** the pruning step number is wrong.
- **M3:** "C# keeps no copy" is true only after step 5.
- **M4:** Backfill is described three ways.
- **M5:** "release" is undefined.
- **M6:**
  - The delete gate "nothing is missing" cannot be measured.
  - "cannot drift" overclaims.
  - "stray" is undefined.
- **Nits:**
  - Split the 110-word rule 2.
  - Cite evidence for "already" claims.
  - Remove "today's".
  - Complete the hand-off variable list.
  - "guesses" should read "hard-codes".
  - "launchers" should read "scripts".
  - Give the vague bullets verbs.
  - Do not call the secret store a reader.
  - Replace "once" and "read-old-once".
  - Give the secret folder its own lookup.
  - Remove "Claude"/"the user" from the design text and say whether the rule is enforced.
  - Replace "then".
  - Define the grep test scope.
  - Make step 3 a table.
  - Name the folder that "there" refers to.
