# Development history

Dryrun (earlier called Workplace Studio) is a Unity 6 desktop application for walking through a real workplace and training there. This history covers branch `release/workplace-studio-2026-12-14` from `2026-10-17` to `2026-12-21`, comprising 198 commits from 7 contributors (16 commits in October, 19 in November, and 163 in December).

## Who did what

| Contributor | Commits | Active dates | Main work |
| --- | ---: | --- | --- |
| inciyigitmehmet | 169 | 2026-10-17 .. 2026-12-21 | Core Unity desktop architecture, cockpit takeoff, and unified trainings (`4dc4672`, `d692650`, `e7a13e9`); AI scene generation and video-to-splat rooms (`4a6d686`, `4e360c3`, `7b26c41`); Studio redesign and Dryrun rebrand (`b93c1a5`, `5b9ab2b`) |
| Yusuf Çağlayan | 13 | 2026-10-18 .. 2026-11-29 | Workplace Studio web editor and UI integration (`5165112`, `7c3bdb2`, `8f1c2d6`); monocular 3D reconstruction research (`a2041eb`); team, prototype, and product documentation (`de74902`, `5748d4a`) |
| Hasan Durmuşoğlu | 9 | 2026-10-18 .. 2026-11-24 | Animated WISP/Piko mascot assets and hospital hotspots (`e8489a5`, `478ca99`); Unity desktop app, walkthrough fixes, and nursing training room (`881284e`, `476c8e0`, `a70d72a`); CENG 407 literature review (`0864171`, `11603be`) |
| AlperenKah14 | 3 | 2026-11-23 .. 2026-11-24 | Nursing room bed handset and editable training and exam scenarios (`3c10ecd`); English nursing workflow documentation and README (`87b4d3b`, `1b6cde3`) |
| BartuGoker | 2 | 2026-12-07 .. 2026-12-09 | Equipment training and video playback (`592c1a3`); expanded nursing training and Piko voice guidance (`9948e27`) |
| Serdar Tasel | 1 | 2026-10-19 | Initial commit for the university repository (`16a42c6`) |
| Arif Yilmaz | 1 | 2026-11-23 | Piko AI Gemini LLM Q&A, 5-hotspot conversational quiz, and camera navigation (`f3ae573`) |

Commit counts measure commits, not effort or quality; some work also lives on other branches (see Branches).

## Timeline

### October 2026

- Set up the core Unity architecture, WebGL bridge, `02_TrainingLab` test scene, and WebGL build automation (`4dc4672`, `eb32f9b`).
- Integrated the Airbus H145 cockpit with 22 interactive zoom-in hotspots, UI inspection overlay, and mesh-bounds camera orbit and dolly zoom (`d54ba16`, `bb63414`, `0951010`).
- Integrated the Charité operating room model with URP materials and a two-stage medical device inspection system (`3cb5b55`).
- Added animated WISP and Piko mascot assets alongside hospital source hotspots (`e8489a5`, `478ca99`).
- Built the Workplace Studio web editor, recorded team documentation, and shared cockpit and hospital models via Git LFS (`5165112`, `7c3bdb2`, `5a4ad42`).
- Created the initial university repository commit (`16a42c6`) and combined the Studio UI and training hierarchy with the hospital simulation (`8f1c2d6`).

### November 2026

- Added the Unity desktop application with hospital walkthrough fixes, merged the WISP and university histories, and stored environment models as regular Git assets (`881284e`, `67b2c2f`, `4d9e6ea`, `50a5a2f`).
- Added the nursing training room and published the CENG 407 literature and technology review PDF (`476c8e0`, `cbd4e52`, `0864171`, `11603be`).
- Implemented Piko AI with Gemini LLM Q&A, a 5-hotspot conversational quiz, and camera navigation (`f3ae573`).
- Added the nursing room bed handset, editable training and exam scenarios, and English workflow documentation (`3c10ecd`, `87b4d3b`, `1b6cde3`).
- Merged Piko AI with nursing training and exams into a Workplace Studio release (`76ac109`, `a70d72a`).
- Presented monocular 3D reconstruction research (`a2041eb`), normalized project references, documented the early prototype, and merged approved product documentation (`de74902`, `2727f3b`, `5748d4a`).

### December 1-14

- Expanded equipment training, video playback, nursing training, and Piko guidance (`592c1a3`, `9948e27`, `075a0de`).
- Added local AI scene generation from photos or text, a medium-poly Blender pipeline, and in-app photo-to-scene with a seven-layer reveal (`4a6d686`, `3e6f5e9`, `4e360c3`).
- Built the Sahne Atolyesi web studio with Claude and Gemini directors (defaulting to Gemini 3.8 Flash) and an Atelier mode pairing Claude Code with Blender (`1b733bc`, `a51be15`, `8cbee4a`, `4b40f8b`).
- Redesigned Studio home, top bar, Create and Settings windows, unified scene library with recoverable delete, and in-app scene revision (`b93c1a5`, `0d63ebc`, `26424db`, `a9f16d0`, `1e27944`).
- Added bilingual English and Turkish Piko texts, Settings language selection for Gemini, and safe API key storage (`c83484f`).
- Delivered the full-window scene screen with clustered point markers, docked point cards, and ordered tour navigation (`a82acd8`, `cf72386`, `7026a2d`, `5527043`).
- Implemented cockpit takeoff training and exam mode with seated camera, checklist, flight along the takeoff route, engine audio, spinning propeller, and Studio-drawn dial faces (`d692650`, `a025713`, `185bc8a`, `36d37f4`, `04328a7`, `fc59c50`).

### December 15-21

- Added Studio and cockpit takeoff screenshots, per-folder code documentation, a unified workspace design, and an illustrated README project report (`1ebe157`, `fc61198`, `595c575`).
- Unified all scenes under one component-based training model, `TrainingRun` rules, content packs, and `TrainingRunner`, migrating legacy bed lessons and retiring older separate flows (`ca36213`, `c118613`, `e7a9df5`, `e7a13e9`).
- Added Piko voice narration across all scene trainings, default trainings per scene, a GLB device library for placing cut-out devices or cockpits, and side-panel training editors with Piko drafts (`1df1d56`, `d567ee3`, `c05c05d`).
- Renamed the product to Dryrun with light and dark themes, the Inter font, split Create and Settings windows, and the new app icon (`5b9ab2b`, `2bc6fa0`, `0240a2c`, `1e12d24`).
- Unified workspace folder discovery (`ed127a9`) and moved API keys into one encrypted store shared by the app and scene engine with Google key verification (`faf51f6`, `6fcb42a`).
- Added Gaussian splat room rendering and local phone-video-to-splat reconstruction with movement-based frame selection, camera path estimation, Brush training capped at 1.2 million splats, axis alignment, and a Claude finishing pass (`ecae4ec`, `7b26c41`, `133171f`, `3ae81fa`, `6c2bc30`).
- Rewrote the English application guide and architecture documentation with updated visuals and scene-engine folder conventions (`6f84b15`, `638f558`, `bbbb16f`).

## Branches

### Release branches

- `release/workplace-studio-2026-12-14` (`origin/release/workplace-studio-2026-12-14`, 2026-12-21): active release branch holding the full history through the Dryrun rebrand, video-to-splat rooms, and updated docs.
- `origin/release/workplace-studio-2026-12-07` (2026-12-09): December snapshot with expanded nursing training, equipment video playback, and Piko guidance.
- `origin/release/workplace-studio-2026-11-24` (2026-11-24): November release combining nursing exams and Piko AI.
- `origin/main` (2026-11-29) and `cengaverler/main` / `origin/migration/source-main-2026-11-14` (2026-10-18): university `main` branch (approved product documentation) and early source-repository operating-room inspection baseline.

### Feature branches

- `feature/scene-screen` (2026-12-18): scene-screen fixes, per-folder documentation, and unified generated-file workspace design.
- `feature/cockpit-takeoff` (2026-12-15): cockpit takeoff training and illustrated screenshot report.
- `feature/studio-home` (2026-12-13): Studio home, scene library, and Watch build marker fixes.
- `feature/ai-scene-generation` (`origin/feature/ai-scene-generation`, 2026-12-07) and `feature/ai-scene-generation-report` (`origin/feature/ai-scene-generation-report`, 2026-12-08 .. 2026-12-09): local AI scene generator, Blender pipeline, and in-Studio seven-layer photo-to-scene.
- `origin/nursing-room-training-exam-2026-11-23` (2026-11-23) and `origin/piko-ai` (2026-11-23): nursing room training/exams and Gemini-powered Piko AI Q&A and quiz.
- `unity-desktop-2026-11-14` (`origin/unity-desktop-2026-11-14`, `cengaverler/codex/unity-desktop-2026-11-14`, 2026-11-14): Unity desktop application and hospital walkthrough fixes.
- `origin/combined-final` (`cengaverler/codex/combined-final`, 2026-10-27), `origin/hospital-source-hotspots` (`cengaverler/codex/hospital-source-hotspots`, 2026-10-22), `origin/feature/web-editor-integration` (`cengaverler/feature/web-editor-integration`, 2026-10-21), and `origin/feat/wisp-mascot-assets` (`cengaverler/feat/wisp-mascot-assets`, 2026-10-18): October integration branches for WISP assets, Git LFS model sharing, hospital hotspots, and Studio UI.

### Research and documentation branches

- `origin/research/brush-v2-v3-model-demo` (2026-12-17): Brush demo download guide (unmerged branch outside the `2026-12-14` release log).
- `origin/docs/product-documentation` (2026-11-29) and `origin/archive/documentation-drafts` (2026-11-29): approved product documentation and archived product vision drafts.
- `origin/research/monocular-3d-reconstruction` and `cengaverler/research/monocular-3d-reconstruction` (2026-11-26): monocular 3D reconstruction experiments and viewer screenshots with thumbnail redaction.
- `nursing-room-literature-2026-11-15` (2026-11-15) and `origin/nursing-room-literature-2026-11-15` (2026-11-23): CENG 407 literature review PDF and English project overview README.

## How this was made

The page was written from three exports of the repository, made on `release/workplace-studio-2026-12-14`:

```bash
git log --reverse --date=short --format="%ad|%h|%an|%s" HEAD        # every commit, oldest first
git log --reverse --date=short --format="@%an|%ad" --numstat HEAD    # changed lines per author and folder
git for-each-ref --sort=-committerdate --format="%(committerdate:short) %(refname:short) %(subject)" refs/heads refs/remotes
```

The changed-line totals leave out third-party and generated files: TextMesh Pro, packages, project settings, `.meta` files, images, models and Unity assets. `git shortlog -sn HEAD` gives the commit counts in the table.
