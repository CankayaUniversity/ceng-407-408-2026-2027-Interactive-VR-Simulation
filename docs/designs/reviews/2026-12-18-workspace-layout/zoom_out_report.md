# Stage 5: Initial Zoom Out Review

Target: `docs/designs/2026-12-18-workspace-layout.md` (full file)
GoldfishContext: READMEs of `Desktop/Core`, `Desktop/Runtime`, `ai-scene-generator/photo2scene`, `ai-scene-generator/web`, `desktop-tools`
Split: FeatureRange 1..72, DetailedRange 73..119
Reviewers: egm-zoom-out (zoom-out-standard), egm-inventive-catalyst (Mode: REVIEW)

## Part A: Zoom Out (egm-zoom-out)

Verdict: needs revision. 1 Blocker, 5 Major, 3 Nit. The goal is clear and aimed at the real cause (scattered, hard-coded write locations). It passes the context and root-problem checks. The failures are in the details: one rule brings back the bug the design is meant to fix, and several path readers are missing from the change lists.

### Z1 (Blocker): the Python Studio fallback does not match Studio
Scope: 4.1 (Python bullet), 3 "Shipped Studio", 5 steps 1 and 3, Q3.
- The doc says `studio_projects()` checks `WORKPLACE_STUDIO_PROJECTS`, then `WORKPLACE_STUDIO_DATA`, then the workspace, "matching `StudioPaths.cs`". That claim is false: `StudioPaths` falls back to `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`.
- Whenever the env var is not set (before migration step 3, Q3 answered "shortcut only", or tools Claude runs), the engine writes to `workspace\studio\Projects` while Studio reads `%LOCALAPPDATA%`. That is the "Studio cannot see it" bug from section 1.
- Step 1 switches writers before step 3 sets `setx`, so this happens during the migration itself.

Fix:
- Python's last fallback must be the same `%LOCALAPPDATA%` default Studio uses.
- Better: Studio passes its resolved Projects folder to the engine it launches, through the arguments (`SceneEngine.Arguments`) or the child process env.

### Z2 (Major): moving `Builds\` and `.tools\` breaks readers that are not listed
Scope: 3 `builds\`, `tools\`, `test-results\`; 4.1 caller lists; Q1.

Readers the doc misses:
- `desktop-tools/Launcher/Program.cs:38`, `:92`, `:194` find builds through `Builds/` and use it to recognise the repo root.
- `Runtime/PikoPracticeVoice.cs:154` loads `Builds/PikoVoiceHost/PikoVoiceHost.exe`.
- `desktop-tests/Program.cs:44` writes `Builds/DesktopCoreTests`.
- `DesktopBuild.cs:215` and `Test-Unity.ps1:11` use `Builds/`.
- `DesktopBuild.cs:175` reads `../.tools/sherpa-onnx`. After the move, builds would quietly ship without Piko's voice.
- `Build-Launcher.ps1:6` reads `../.tools/dotnet`.
- `Run-HudTour.ps1` defaults `-SceneEngine E:\Ders\Bitirme\ai3d` and copies from `%LOCALAPPDATA%\...\Projects`.

Fix: keep `Builds\` (gitignored) and `..\.tools` as stated exceptions. They are not the scattered-output problem. If they do move, list every reader above in 4.1.

### Z3 (Major): pruning uploads loses source photos
Scope: 4.4.
- `SourceLocator.cs:78` reads `output\_uploads\<photo>` to rebuild older scenes' sources. Pruning to "last 50 files or 7 days" loses them permanently.
- Pruning is a new feature, not a layout change.

Fix: drop 4.4 for now. If it is ever needed, first copy each upload into its project's `source\`.

### Z4 (Major): C# copies the engine layout, and a third path builder is missed
Scope: 4.1 C# Core bullet.
- `SceneEngine.Workspace/EngineOutput` duplicates the engine's folder rules in a second language.
- `Runtime/DesktopPhotoScene.cs:429` builds `sceneJobRoot\output\_atelier\<jobId>` itself. That breaks the doc's own rule that no other file builds these paths.

Fix: the engine already reports `studio_dir`; have it also report the absolute job folder. Only the legacy `SourceLocator.Backfill` read path needs a location, and it can take that from the engine too.

### Z5 (Major): renaming the secrets folder is unrelated and loses keys
Scope: 3 "Secrets", 5 step 3.
- `SahneAtolyesi` to `Cengaverler\SceneEngine` is cosmetic.
- Migration does not copy key files, so keys silently disappear.

Fix: drop the rename. Otherwise copy the keys and keep a read fallback.

### Z6 (Major): the grep test will fail on legitimate code
Scope: 4.5.
- Grepping for `%LOCALAPPDATA%` hits `web/keystore.py` (secrets deliberately stay there), the Python Studio fallback, and `Run-HudTour.ps1`. It would need an allow-list.

Fix: limit the test to `E:\\` and `C:\\Users`.

### Z7 (Nit): too many helpers listed
4.1 lists nine Python functions and five PowerShell variables. One `workspace()` root plus the section 3 tree is enough.

### Z8 (Nit): speculative folders
`logs\engine\` has no current writer (jobs keep `events.jsonl`). `archive\` is a convention for people, not something code writes. Drop `logs\engine\` unless a writer exists.

### Z9 (Nit): line numbers go stale
Point to the READMEs' `## Side Effects` sections instead of copying file:line into the design.

Not checked by the reviewer: `web/jobs.py:189-190`, `blender/to_studio.py`, and `app.py` beyond grep hits; whether `.gitignore` covers `Builds\`.

## Part B: Inventive Catalyst (egm-inventive-catalyst, Mode: REVIEW)

Four false compromises: 3 Major, 1 Nit.

### C1 (Major): four runtimes each guess Studio's folder (same root as Z1)
Scope: 4.1 Python `studio_projects()`, Q3.
- False compromise: Q3 offers two partial fixes (`setx` vs shortcut). Four runtimes copy one lookup order and must stay in step.
- Resolution (Inversion): Studio is the engine's parent process (`DesktopPhotoScene.cs:284`), so it passes its resolved `StudioPaths.Projects` as `WORKPLACE_STUDIO_PROJECTS`. Q3 then matters only for engine runs Studio did not start (web server, `app.py`).
- Optional (Self-Service): Studio finds the workspace by walking up parent folders for a marker, as `SceneEngine.Locate` already does for the engine. The dev layout then needs no env var.
- Liabilities: runs outside Studio may still differ from Studio. Marker discovery needs a test and a log line.

### C2 (Major): `piko-ai.json` mixes a secret with a setting
Scope: 3 "Secrets", Q2.
- False compromise: the doc keeps keys out of the workspace, yet moves `piko-ai.json` (plain-text Gemini key, `TrainingData.cs:176`) into `studio\`.
- Resolution (Extraction): store the key DPAPI-encrypted in one `Cengaverler` secret folder shared by both runtimes. `piko-ai.json` keeps only `model` and moves with `studio\`. This also removes today's plain-text key.
- Liabilities: Core needs `ProtectedData` (affects `noEngineReferences` and the .NET test project). A migration step must move the existing key. The key becomes tied to one machine and one account.

### C3 (Major): keeping jobs forever vs pruning uploads
Scope: 4.4, 4.3.
- False compromise: uploads are pruned although `Backfill` still needs them; jobs are kept forever because they back sources, so `engine\jobs\` grows without limit.
- Resolution (Preliminary Action): in migration step 3, run Backfill once for every project and check that each has `source\`. New scenes already get `source\` at job end (`DesktopPhotoScene.cs:430`). After that, prune both uploads and jobs, and remove the engine-output read path from `SourceLocator`.
- Liabilities: a one-time migration pass. After pruning, `scene.blend`, `scene_baked.blend` and `out\textures\` cannot be recovered.

### C4 (Nit): Q1 is framed as habit, but the limit is hard-coded readers
- The Launcher, `PikoPracticeVoice.cs:188` and `Test-Unity.ps1:11` hard-code `Builds\`.
- Resolution (Intermediary): add them to the resolver callers, with a one-release fallback to the old location.
- Liabilities: the Launcher (.NET 4.8) needs a fifth copy of the lookup order.

The reviewer did not check line numbers in source; Launcher and `PikoPracticeVoice` details come from README text.

## Consolidated view (main context)

| Topic | Raised by | Severity |
|---|---|---|
| Studio/engine Projects mismatch: pass the folder from Studio to the engine | Z1, C1 | Blocker |
| Builds/.tools readers missing: keep them as exceptions, or list all readers | Z2, C4 | Major |
| Uploads pruning loses sources: drop 4.4, or backfill first | Z3, C3 | Major |
| C# duplicates the engine layout; `DesktopPhotoScene.cs:429` missed: engine reports the job folder | Z4 | Major |
| Secrets: drop the rename (Z5), or one DPAPI store including Piko's key (C2) | Z5, C2 | Major |
| Grep test scope | Z6 | Major |
| Helper list, `logs\engine\`, stale line numbers | Z7, Z8, Z9 | Nit |

Z5 and C2 pull in opposite directions: Z5 says leave secrets alone (YAGNI), C2 says unify them and encrypt Piko's key. The user decides.

User decisions after Part A/B: one encrypted secret store (C2 over Z5); move `Builds\` and `.tools\` into the workspace (over Z2's "keep them").

# Re-audit (1 of 1) after the revision

Split after revision: FeatureRange 1..70, DetailedRange 71..137.

## Zoom Out re-audit

| Previous | Status |
|---|---|
| Z1 | Resolved (new risk N1) |
| Z2 | Partly (N6, N8) |
| Z3, Z5, Z6, Z7, Z8, Z9 | Resolved (Z5 by owner decision; N5 gap) |
| Z4 | Partly (N4) |
| C1, C2, C3, C4 | Resolved |

New findings:
- **N1 (Blocker):** in the Unity Editor, the process folder is the Unity install, so the marker walk never reaches the workspace. The Editor then uses `%LOCALAPPDATA%`, and after step 3 its library is empty. Fix: `StudioPaths` takes the start folder from the caller (Runtime passes `Directory.GetParent(Application.dataPath)`, as `DesktopPhotoScene.cs:62` already does); add an Editor test case.
- **N2 (Major):** migration step 2 (engine merge) before step 3 (data move) splits output: new runs go to the git copy's ignored `output\`, which step 3 does not copy. Fix: swap steps 2 and 3, or copy that folder too.
- **N3 (Major):** `models\` readers are missing: `web/engine.py:34`, `:37` (`HF_HOME`, `OLLAMA_MODELS`), `photo2scene/__init__.py:7`, `Baslat_*.cmd:11`. About 18 GB. `<engine>\ollama\ollama.exe` (`web/engine.py:82`) has no plan and step 5 could delete it. Fix: list the readers; keep `ollama\` next to `.venv\`.
- **N4 (Major):** Backfill parameters bring the engine layout back into C#. Fix: run Backfill (step 4) before the data move, reading `ai3d\output` as today; then remove the engine-output read path in step 5.
- **N5 (Nit):** `web/keystore.py:19` `settings.json` (provider, model) is not covered; put it in `studio\` with a read-old-once step.
- **N6 (Nit):** `Run-HudTour.ps1:27` copies samples from `%LOCALAPPDATA%`; `Workspace.ps1` must expose the Studio Projects folder.
- **N7 (Nit):** `desktop-tests/Program.cs:919-924` fakes an engine named `ai3d`; update with step 2.
- **N8 (Nit):** say that `Build-Launcher.ps1` stops copying the exe to the repo root, and where the launcher exe lives.
- **N9 (Nit):** the engine already emits `job_dir` (`web/atelier.py:151`, `web/revise.py:149`, read at `SceneEngine.cs:138`); only delete the fallback at `DesktopPhotoScene.cs:428-429`.

## Inventive Catalyst re-audit

C1 to C4 resolved. Remaining:
- **F1 (Major), same root as N4:** make Backfill a one-time migration pass; step 5 removes the startup call at `DesktopStudioHost.cs:117` and the engine-output read path. Liability: a project copied in later needs a manual re-run.
- **F2 (Nit):** the secret store under `%LOCALAPPDATA%` can be split by the MSIX redirect. Fix: log the resolved folder, have Studio pass it to children, and state that saving keys from Claude-run tools is unsupported.
- **F3 (Nit):** four copies of the lookup; PowerShell has no test. Fix: one shared fixture (env + tree in, root + rule out) that every copy runs.

Stage 5 re-audit cap reached. Remaining findings are carried into the document revision before Stage 6, or recorded as accepted trade-offs.
