# Stage 7: Critic Review (single pass; the owner asked to run Stages 7-9 without stopping and fix everything at the end)

Target: FeatureRange 1..72 of `docs/designs/2026-12-18-workspace-layout.md`
Reviewers: egm-design (feature-spec-standard), egm-structural (feature-spec-standard), egm-style

## Design critic (egm-design): 6 Major, 4 Nit

- **D1 Major, sections 1-3:** no Goals/Non-goals, Alternatives or Risks. The layout choices that carry out the decisions have no rejected alternatives: a workspace as a sibling vs inside the repo; `models\` moving vs staying beside `.venv`; Studio data moving; secrets under `%LOCALAPPDATA%`. Testable goal: "no program writes outside `workspace\`, the secret folder, or the stay-put list".
- **D2 Major, `logs\unity\`:** the Unity Editor always writes its own `<project>\Logs\` (import worker, shader compiler). Only the `-logFile` targets can move. Fix: add `<repo>\Logs\` to the stay-put list.
- **D3 Major, secrets under `%LOCALAPPDATA%`:** this is exactly the MSIX-redirected location that section 1 blames. An engine not started by Studio will not get `CENGAVERLER_SECRETS`. Fix: justify the location or pick another one, and state packaged vs unpackaged behaviour.
- **D4 Major, `studio\`:**
  - A Studio that exists but cannot find the marker (MSIX install, player copied elsewhere) silently uses `%LOCALAPPDATA%`, so one machine has two libraries.
  - User-authored projects then sit next to disposable caches, which is a deletion risk.
  - Fix: state the split-root case and how the user notices it (the startup log). Mark which folders are authored and which are disposable. Tie the `studio\` move to a decision.
- **D5 Major (unverified), launcher in `builds\`:** the Launcher offers a rebuild when sources are newer and finds `Builds/` relative to itself. From `workspace\builds\`, walking up reaches `E:\Ders\Bitirme`, not the repo. Fix: say how it finds the repo, or keep the exe in the repo.
- **D6 Major, problem table vs tree:** these have no destination: `.local/`, `WorkplaceStudio-Windows-Latest\` (the folder the Launcher opens), `builds\<OutputFolder>\`. `models` and its writer (`HF_HOME` in `photo2scene/__init__.py`) are missing from section 1.
- **D7 Nit:** the Launcher appears twice; it is not said where `bin\`/`obj\` go; the player keeps its own `HotspotVideoHost\` copy.
- **D8 Nit:** `.venv` cannot be copied (absolute paths); it is recreated, and only `ollama\` is copied.
- **D9 Nit:** no reader is named for `inputs\photos\`; existing `uretilen_*.jpg` files in `samples\` need a destination.
- **D10 Nit:** the table pipe bug (see S1).

## Structural (egm-structural): 1 Blocker, 4 Major, 5 Nit

- **S1 Blocker:** fails the Alternatives Rule. No rejected options are shown, and "made by the user" is given as the only rationale, with no link.
- **S2 Major:** no Risks & Mitigations section. The MSIX redirect, the 18 GB model move and the plain-text key are scattered through the text; copy-verify-delete mitigates a risk that is never stated.
- **S3 Major:** no Goals & Non-Goals section. Non-goals are split between "Stays where it is" and 4.4.
- **S4 Major:** in the row `` `E:\Ders\Bitirme\*.jpg|png|jpeg` ``, the unescaped `|` splits the table cell even inside a code span. Fix: `*.jpg, *.png, *.jpeg`.
- **S5 Major:** `.local/` and "one-off renders" have no destination.
- **S6-S10 Nit:**
  - The fix for the cockpit dead path is only in 4.6.
  - `models` has no problem row.
  - Path separators and "was" prefixes are inconsistent.
  - Some file names are not folder-qualified (`app.py`).
  - The tree fence has no `text` tag; comments are misaligned; the `studio\` entry wraps.

## Style (egm-style): 3 Major, 10 Nit

- **Y1 Major:** the table pipe bug (same as S4).
- **Y2 Major:** naming. "Unity Studio/Studio/WorkplaceStudio", "engine/scene engine/ai-scene-generator/photo2scene", "same product". "Engine" collides with Unity. Fix: define the terms once in the Scope line.
- **Y3 Major:** "Claude-run tools ... shadow copy" needs an explanation of the mechanism and the evidence behind it; "guesses" should read "hard-codes".
- **Y4-Y13 Nit:**
  - "nobody can say" is unverifiable.
  - "revised after EGM Stage 5" is process jargon.
  - "Ad-hoc output folder" names no problem.
  - "earlier sessions" does not say whose.
  - "Same source in two places" is not shown.
  - "the user" should read "project owner".
  - Decision 4 repeats Decision 1, and Decision 1 does not list `models`/Studio data.
  - The tree's "was" notes are inconsistent.
  - The "Stays where it is" paragraph is an 80-word sentence; it should be a list.
  - "hand-made" should read "manual".

## Consolidated for the final fix pass

| Item | From |
|---|---|
| Add Goals/Non-goals, Alternatives (with reasons), Risks & Mitigations | S1, S2, S3, D1 |
| Fix the table pipe | S4, Y1, D10 |
| Glossary and one term per thing (Studio, engine, Piko, Atelier, HUD tour, Launcher, hosts, MSIX) | Y2, Y3, Stage 6 #5-6 |
| Unity-owned `<repo>\Logs\` stays | D2 |
| Secrets location under MSIX | D3, Stage 5 F2 |
| Split Studio root when the marker is not found; authored vs disposable folders | D4 |
| How the Launcher finds the repo | D5 |
| Destinations for `.local/`, `-Latest`, `<OutputFolder>`, one-off renders; models row | D6, S5, S7 |
| `.venv` recreated, not copied | D8 |
| `inputs\photos\` reader; existing `uretilen_*` files | D9 |
| Wording nits | Y4-Y13, S8-S10 |
