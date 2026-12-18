# Stage 8: Intermediate Zoom Out

Target: full file. Context: the five READMEs and the Stage 5-7 reports. The Stage 6/7 fixes are not applied yet (the owner applies everything at the end).

**Verdict:** pass with revisions. No Blockers, 3 Major, 6 Nit. The design still serves section 1 and has not grown beyond it. The main risk now is the fix pass itself: full template sections would add length without changing behaviour.

## Findings on the design

- **Z10 (Major):** section 1 asks "can it be deleted?", and the design never answers. Mark each tree line "keep" or "disposable".
  - Keep: `studio\Projects`, `inputs\photos`, `archive`.
  - Disposable: `engine\jobs`, `uploads`, `builds`, `test-results`, `logs`, `tools`, `models` (the last two can be downloaded again).
- **Z11 (Major):** the Launcher should not get its own lookup.
  - Checked in code: `Launcher/Program.cs:92` walks up for `Assets\_Project` or `Builds`. From `workspace\builds\` it stops at `workspace\` (folder names ignore case), and the "sources newer, rebuild?" offer silently stops.
  - Fix: the Launcher finds builds in its own folder. `Build-Launcher.ps1` writes `$repoRoot` into a one-line file next to the exe for the rebuild offer. This removes one lookup copy and one fixture runner, and fixes D5.
- **Z12 (Nit):** `CENGAVERLER_SECRETS` may be unnecessary. Child processes see the same `%LOCALAPPDATA%` and no test overrides it. Drop it, or add it to the hand-off list. MSIX behaviour of child processes is not checked.
- **Z13 (Nit):** move `workspace-lookup-cases.json` next to the tests, not into `docs/designs/`.

## Verdicts on the Stage 6 fixes

| # | Call |
|---|---|
| 1 pruning step number | Needed (step 2) |
| 2 `source\`/Backfill | Needed, by deleting text: define `source\` in one clause; drop Backfill from 4.3; drop "manual re-run"; state the late-project loss as accepted. No re-run script. |
| 3 env var contract | 2-3 sentences: `BITIRME_WORKSPACE` = the `workspace` folder itself; `WORKPLACE_STUDIO_PROJECTS` overrides `<DATA>\Projects` (as `StudioPaths.cs` does today) |
| 4 no-workspace fallbacks | One sentence: "with no workspace, every program uses today's location" |
| 5 MSIX sentence | One sentence (also Y3) |
| 6 glossary | Short; merge with Y2 |
| 7 which folder is the root | Half a sentence |
| 8 "for one release" | Change to "until step 5" |
| 9 env key precedence | "Unchanged in each runtime"; no new rule |
| 10 graphify | A parenthetical |
| 11 git-copy output | In step 3, also copy `ai-scene-generator\output\` if present |

## Verdicts on the Stage 7 fixes

| Item | Call |
|---|---|
| Goals/Non-goals/Alternatives/Risks | Partly. Goal: one testable line. Non-goals: gather the scattered ones. Alternatives: only for open layout choices (workspace beside vs inside the repo; whether `models\` moves), one line each, never re-arguing section 2. Risks: a short table of existing risks pointing at existing safeguards. Add no length overall. |
| Table pipe | Needed |
| Unity-owned `<repo>\Logs\` | Needed. **Owner's call:** move the two `-logFile` outputs (`Build-Windows.ps1:13`, `Test-Unity.ps1:15`), which splits logs over two places, or keep all logs in `<repo>\Logs\`. |
| Secrets under MSIX | One sentence on why this location; no matrix |
| Split Studio root / keep vs disposable | Keep/disposable (Z10); the split root is covered by the startup log line. Owner confirms that Studio data is in Decision 1. |
| Launcher finds the repo | Use Z11 |
| Missing destinations | About 3 lines; `-Latest` and `<OutputFolder>` become `builds\<OutputFolder>\` |
| `.venv` | Recreated, not copied |
| `inputs\photos\`, `uretilen_*` | "No code reads it"; move the existing `uretilen_*` files in step 3. No picker defaults. |
| `bin\`/`obj\` | Stay-put list |
| Wording nits | Only Y9 and S9 |

**Advised against:** a Backfill re-run script, file-picker defaults, a packaged-vs-unpackaged matrix, and alternatives that re-argue section 2.
