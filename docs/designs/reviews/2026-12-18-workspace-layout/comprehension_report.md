# Stage 6: Comprehension Test

Target: `docs/designs/2026-12-18-workspace-layout.md` (read alone, no other files)
FeatureRange 1..72, DetailedRange 73..143
Reviewer: egm-comprehension (no document standard)

## FeatureRange paraphrase (lines 1-72)

**What this proposes**

All generated and downloaded material moves under one new folder, `E:\Ders\Bitirme\workspace\`. That covers scene engine output, input photos, model files, Studio's data, builds, test results, logs and downloaded tools. The git copy `interactive-vr-simulation/ai-scene-generator` becomes the only engine source, and the non-git `ai3d` copy stops holding code. Every API key moves into one DPAPI-encrypted folder, `%LOCALAPPDATA%\Cengaverler\Secrets\`, outside the workspace, with one file per provider (gemini or claude). An empty marker file, `.bitirme-workspace`, identifies the workspace. A machine without a workspace keeps today's Studio default.

**How the existing system works, per this document**

Today, the Python scene engine in `ai3d` writes scenes, jobs and uploads into its own `output\` folder. It also writes generated photos into `samples\` and Blender output into `blender\out\`. The engine guesses Studio's data folder under `%LOCALAPPDATA%` and ignores `WORKPLACE_STUDIO_DATA`, which Studio honours. When the engine is run by a Claude tool, MSIX sends those writes to a shadow copy that Studio cannot see. Keys are stored in two vendor folders, and the Piko key sits in plain text in `piko-ai.json`. Builds, test output and logs share `<repo>\Builds` and `<repo>\Logs`. Downloaded tools sit in `E:\Ders\Bitirme\.tools`. Unity accepts either engine copy.

## DetailedRange paraphrase (lines 73-143)

**What this proposes**

Every program (Python, C# Core, PowerShell and the .NET 4.8 Launcher) finds the workspace in the same order. First it checks an environment variable. Next it walks up from a start folder the caller supplies until it finds the marker. If neither exists, it uses today's default location. It logs which rule chose the root. When Studio launches the engine, it passes its resolved paths to the engine through environment variables. The engine already reports its job folder, so C# drops its own copy of the engine's folder layout. Writers create their own folders and write only to the new locations. For one release, readers also check the old locations. Nothing is pruned. Both runtimes share one key format (DPAPI CurrentUser, fixed entropy), and old keys are migrated on first read. A grep test bans absolute paths in source code. Migration has six steps: add code, backfill, move the data (copy, verify, then delete) and create the marker, merge the engine, remove the fallbacks and `ai3d`, then update the graphify index. A shared JSON fixture tests the four copies of the lookup.

**How the existing system works, per this document**

`SceneEngine.Locate` already walks up the folder tree to find the engine. `DesktopPhotoScene.cs` already starts that walk from `Application.dataPath`. The engine already reports `job_dir`, and `SceneEngine` reads it into `JobFolder`. `DesktopPhotoScene.cs` falls back to building `output\_atelier\<job>` when `JobFolder` is empty. At Studio startup, `SourceLocator.Backfill` reads engine output to rebuild an older scene's `source\` folder from the uploads. New scenes already get a `source\` folder when their job ends. `StudioPaths` already honours the env vars and has a default data root.

## Findings

1. **Major, 4.4 vs section 5 steps 2 and 4.** 4.4 says pruning is possible "only after migration step 4 confirms every project has its `source\` folder". Step 4 is now the engine merge; step 2 is the `source\` check.
2. **Major, `source\` and Backfill (4.1, 4.3, 4.4, step 2).**
   - The document never says what `source\` holds or why it matters.
   - "A manual re-run of the step 2 script" names a script that is not defined, and step 2 does not say how Backfill runs on demand.
   - 4.3 lists Backfill as a fallback reader; 4.1 says it reads only `<engine>\output`.
   - After step 5 deletes Backfill and `ai3d`, a later re-run is impossible, and the document does not say so.
3. **Major, env var contract (4.1, 4.5).**
   - The difference between `WORKPLACE_STUDIO_PROJECTS` and `WORKPLACE_STUDIO_DATA` is not stated, and neither is which wins.
   - The hand-off passes only `WORKPLACE_STUDIO_PROJECTS` and `BITIRME_WORKSPACE`, while 4.5 adds `CENGAVERLER_SECRETS`.
   - It is not said whether `BITIRME_WORKSPACE` names the `workspace` folder or its parent.
4. **Major, no-workspace fallbacks (4.1 rule 3, Q1).**
   - There is no stated fallback for builds, test results, logs or tools.
   - The Launcher line "recognising the repo root without `Builds\`" is ambiguous.
5. **Major, MSIX / Claude-run tools.** The document assumes the reader knows that an AI assistant runs tools here as an MSIX-packaged app, so Windows redirects its `%LOCALAPPDATA%` writes. One explaining sentence is needed.
6. **Major, undefined components.** Studio, the engine, Piko, Atelier, HUD tour, Launcher and the hosts are never defined. The manual test "one Atelier run" cannot be done without knowing what Atelier is. A short glossary would close this.
7. **Nit, marker walk.** Which folder becomes the root in each case: `<found>\workspace`, or the marked folder itself?
8. **Nit, "for one release".** There is no release cycle; say "until step 5".
9. **Nit, env keys.** Do `GEMINI_API_KEY` and `PIKO_API_KEY` override the stored key? When exactly does the "read old once" step run?
10. **Nit, graphify.** The tool is not defined.
11. **Nit, step 1.** A git-copy run before step 4 falls back to `ai-scene-generator\output`, a new location.

**Verdict:** understandable at the decision and layout level. The detailed rules have four gaps a reader cannot close: the pruning step number, `source\` and Backfill, the env var contract, and the no-workspace fallbacks.
