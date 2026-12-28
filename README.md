# Interactive VR Simulation — Dryrun

**Dryrun** is a Çankaya University CENG 407/408 graduation project for 2026–2027. In the Windows desktop prototype, an instructor can teach a nursing task as a guided exercise, then assess the same skill in an exam that the learner completes independently.

## Look

The interface follows the redesign in `docs/superpowers/plans/2026-12-19-dryrun-redesign.md`: light and dark themes (the theme button is in Settings; the first launch follows Windows), one teal accent, Inter type. Screenshots from `desktop-tools/Run-HudTour.ps1 -Theme light|dark` are in `docs/assets/dryrun-*-light.png` and `dryrun-*-dark.png` (home, Create, Settings, scene, item picker, training editor).

This release combines the nursing training and exam work with **Piko AI**. It includes a working bed handset and the first scenario, **Adjust the bed backrest**. A patient asks to sit up a little. The learner uses the handset at the foot of the bed to raise the backrest to **30°**.

| Environment | What you can do |
| --- | --- |
| **Nursing Skills Room** | Practise with the adjustable bed, patient monitor, infusion pump, and nurse-call button. Author, run, and grade bed-backrest scenarios. |
| **Charité Hospital · Operating Room** | Walk through the operating room and explore ten equipment and room hotspots. |
| **Boeing 737-800 Cockpit** | Explore the cockpit in spectator mode and use the editor to create your own views and hotspots. |

## Project report

This report traces the branch history from the first commit on 2026-10-17 to 2026-12-18 (132 commits), summarizing each milestone, the contributors' areas of work, and the tools used along the way.

- [1. First Unity prototype and operating room](#1-first-unity-prototype-and-operating-room) (2026-10-17 – 2026-10-18)
- [2. Workplace Studio web editor and shared models](#2-workplace-studio-web-editor-and-shared-models) (2026-10-18 – 2026-10-21)
- [3. Hospital source hotspots and the Piko mascot](#3-hospital-source-hotspots-and-the-piko-mascot) (2026-10-18 – 2026-10-27)
- [4. Migration to the Unity desktop application](#4-migration-to-the-unity-desktop-application) (2026-11-14)
- [5. Nursing Skills Room, training, exams and literature review](#5-nursing-skills-room-training-exams-and-literature-review) (2026-11-15 – 2026-12-09)
- [6. Piko AI chat and monocular reconstruction research](#6-piko-ai-chat-and-monocular-reconstruction-research) (2026-11-23 – 2026-11-29)
- [7. Photo-to-3D scene engine and medium-poly Blender pipeline](#7-photo-to-3d-scene-engine-and-medium-poly-blender-pipeline) (2026-12-07 – 2026-12-08)
- [8. Web scene studio, Atelier mode and the seven-stage reveal](#8-web-scene-studio-atelier-mode-and-the-seven-stage-reveal) (2026-12-08 – 2026-12-09)
- [9. Studio home, scene library and scene screen redesign](#9-studio-home-scene-library-and-scene-screen-redesign) (2026-12-11 – 2026-12-13)
- [10. Cockpit takeoff training and exam](#10-cockpit-takeoff-training-and-exam) (2026-12-14)
- [11. Procedural cockpit dials and release verification](#11-procedural-cockpit-dials-and-release-verification) (2026-12-14 – 2026-12-15)
- [12. Folder documentation and workspace layout design](#12-folder-documentation-and-workspace-layout-design) (2026-12-18)
- [13. A model library for every scene](#13-a-model-library-for-every-scene) (2026-12-28)
- [Who did what](#who-did-what)
- [Tools and AI assistance](#tools-and-ai-assistance)

### 1. First Unity prototype and operating room

*2026-10-17 to 2026-10-18 · commits `4dc4672`..`3cb5b55`*

Work started on 2026-10-17 with a WebGL-first Unity 6 prototype (`4dc4672`..`0951010`) using URP, the new Input System, a `WebBridge` layer for browser hosting, and the `02_TrainingLab` test scene. The interaction layer (`Simulation.Interaction`) was separated from input devices so desktop controls could be built first and VR controllers added later. On the same day, Yiğit integrated an Airbus H145 cockpit model with 22 zoom-in hotspots, an inspection overlay, WebGL build automation, and dynamic mesh-bounds orbit and dolly-zoom camera controls. On 2026-10-18 (`3cb5b55`), he added the Charité University Hospital operating room model with URP materials and a two-stage medical device inspection system. These early Unity scenes and the WebGL bridge remain in the repository as historical reference alongside the later desktop application.

### 2. Workplace Studio web editor and shared models

*2026-10-18 to 2026-10-21 · commits `5165112`, `16a42c6`, `7c3bdb2`..`5a4ad42`*

On 2026-10-18 (`5165112`), Yusuf Çağlayan added the `web-editor` browser prototype built with React, TypeScript, Vite, and Babylon.js, introducing the Workplace Studio dashboard, Editor and Preview modes, and camera inspection zones. On 2026-10-19 (`16a42c6`), Serdar Tasel created the initial commit on the university repository. On 2026-10-21 (`7c3bdb2`..`5a4ad42`), Yusuf updated the web editor interface, documented team and AI handoff rules, recorded sync results and asset blockers, and shared the Boeing 737-800 cockpit (86 MB) and Charité operating room (46.5 MB) GLB models through Git LFS. Browser edits were stored locally in `localStorage` and checked by 27 Node unit tests without requiring external services.

### 3. Hospital source hotspots and the Piko mascot

*2026-10-18 to 2026-10-27 · commits `e8489a5`, `478ca99`, `8f1c2d6`*

On 2026-10-18 (`e8489a5`), Hasan Durmuşoğlu contributed animated mascot assets for Unity under the original working name WISP, including Blender source files and five animations. On 2026-10-22 (`478ca99`), he added the mascot to the web editor as Piko—with an idle loop and a wave animation on click—alongside ten English equipment hotspots and camera views extracted from the source Charité hospital model while retaining its CC-BY-NC-4.0 attribution. On 2026-10-27 (`8f1c2d6`), Yusuf combined the Studio UI and hierarchical training areas with Hasan's Piko mascot and hospital source hotspots into a single web baseline. That combined dataset later supplied the initial hospital and cockpit catalogue exported to the native Windows application.

### 4. Migration to the Unity desktop application

*2026-11-14 · commits `881284e`..`50a5a2f`*

On 2026-11-14 (`881284e`), Hasan moved Workplace Studio from the browser into a native Windows Unity 6000.6.7f1 application under `Assets/_Project/Desktop` so end users would not need Node.js or a local web server. The desktop codebase separates engine-free C# domain rules (`Core`) from Unity UI Toolkit, glTFast local GLB loading, and navigation adapters (`Runtime`), saving portable project folders with SHA-256 content-addressed models and atomic JSON writes. Hasan also fixed walking floor detection in the Charité hospital model so saved camera viewpoints would not place the walker under the floor, and verified the release with 20 core checks and 16 Unity tests. The same day (`67b2c2f`..`50a5a2f`), Yusuf merged the original WISP asset history and university repository history into the release and stored the hospital and cockpit GLB files as regular Git blobs so clones no longer depended on Git LFS.

### 5. Nursing Skills Room, training, exams and literature review

*2026-11-15 to 2026-12-09 · commits `476c8e0`..`11603be`, `3c10ecd`, `87b4d3b`, `1b6cde3`, `76ac109`, `a70d72a`, `592c1a3`, `9948e27`, `075a0de`*

On 2026-11-15 (`476c8e0`..`11603be`), Hasan added the Nursing Skills Room—a Blender-authored patient room with an interactive bed, monitor, infusion pump, and nurse-call unit backed by `EquipmentSession` in `Core`—together with the 19-page CENG 407 Literature and Technology Review (31 references) and its Python PDF builder. On 2026-11-23 (`3c10ecd`, `87b4d3b`), AlperenKah14 added the wired bed handset and editable guided training and graded exam scenarios for **Adjust the bed backrest**, separating training and exam copies and documenting both workflows in English. Hasan merged Alperen's nursing scenarios with Piko AI on 2026-11-24 (`76ac109`, `a70d72a`), checked by 28 desktop core checks and 18 Unity tests. Between 2026-12-07 and 2026-12-09 (`592c1a3`, `9948e27`, merged into the Studio branch in `075a0de`), BartuGoker expanded nursing practice into dedicated per-device training rooms with local and YouTube hotspot video playback, synthesized equipment audio, an instructor task editor, and a placeable device library. His update also added four procedural devices—an oxygen flowmeter, a hand-rub dispenser, WHO-based waste sorting containers, and a blood pressure unit—along with spoken offline Kokoro hints from Piko through `PikoVoiceHost` after repeated mistakes or wrong waste bins.

![Nursing Skills Room in Workplace Studio with adjustable bed, monitor, infusion pump and Piko](docs/ai-scene-generation/img/h3_target_look_nursing_room.jpg)

### 6. Piko AI chat and monocular reconstruction research

*2026-11-23 to 2026-11-29 · commits `f3ae573`, `a2041eb`..`5748d4a`*

On 2026-11-23 (`f3ae573`), Arif Yilmaz implemented Piko AI in Workplace Studio, connecting Piko's chat panel to the Google Gemini API for environment-aware Q&A while keeping local camera navigation and a five-hotspot conversational quiz working offline. The integration was released alongside the nursing exams on 2026-11-24 (`76ac109`, `a70d72a`), reading user keys from `GEMINI_API_KEY` or local configuration and sending only the chat history and current room hotspot texts when online answers are requested. On 2026-11-26 (`a2041eb`), Yusuf published a monocular 3D reconstruction research archive under `research/monocular-3d-reconstruction/` comparing LingBot-Map, COLMAP, and 3D Gaussian Splatting on phone videos. His experiments showed that denser frame sampling increased connected COLMAP camera registration from 38 of 128 views to 235 of 364 views, while confirming that raw point clouds and Gaussian splats still do not yield editable, collision-ready meshes for Unity. On 2026-11-29 (`de74902`..`5748d4a`), Yusuf normalized project references, documented the early prototype, and merged the approved product documentation (`#3`).

### 7. Photo-to-3D scene engine and medium-poly Blender pipeline

*2026-12-07 to 2026-12-08 · commits `4a6d686`..`f2d7740`*

On 2026-12-07 (`4a6d686`), Yiğit added `ai-scene-generator`, a local Python pipeline that turns a photograph or text prompt into a validated Workplace Studio project (`project.json` plus content-addressed GLB), and fixed an empty Saved projects listing (`6cae812`). As recorded in `docs/ai-scene-generation/REPORT.md` (`3e6f5e9`), the pipeline evolved across three generations: v1 projected Depth Anything V2 depth maps with Qwen2.5-VL hotspots into 2.5D meshes that distorted during walking, and v2 rebuilt scenes in 14–77 seconds from about 35 parametric NumPy object types (such as a 28-hotspot low-poly cockpit) that looked too simple for training. Generation v3 switched to Claude writing seven-layer Blender 5.2 Python scripts—model, colour, materials, light, detail, environment, and camera—baked in Cycles with diffuse, 0.45 m ambient occlusion, and tangent-space normal maps into validated GLB files. A living room photo produced a 9.3 MB GLB with 12 zones and 15 hotspots, and a phone photo of a bedroom and study produced 361 objects, 63,848 triangles, 11 zones, and 13 hotspots in a 7.2 MB GLB with zero glTF-Validator errors. The team selected v3 as the target visual approach while retaining v2 as an offline quick-draft mode, and on 2026-12-08 merged the main documentation and monocular reconstruction research (`aff1d8e`, `f2d7740`).

![Living room: input photo compared with v3 medium-poly Blender output and 15 hotspots](docs/ai-scene-generation/img/08_living_medium.jpg)

![Bedroom and study: phone photo compared with v3 medium-poly output and 13 hotspots](docs/ai-scene-generation/img/09_bedroom.jpg)

### 8. Web scene studio, Atelier mode and the seven-stage reveal

*2026-12-08 to 2026-12-09 · commits `1b733bc`..`4b40f8b`, `4e360c3`*

On 2026-12-08 (`1b733bc`..`a51be15`), Yiğit replaced the Gradio prototype with **Sahne Atölyesi** (`ai-scene-generator/web`), a FastAPI and Three.js web studio locked to the local machine that streams job progress over Server-Sent Events and replays finished scenes across seven shader layers (form, colour, material, light, detail, atmosphere, and camera). A Settings panel stores personal API keys with Windows DPAPI encryption outside the repository, using Google Gemini (`gemini-3.8-flash` by default, `4b40f8b`) as the primary server-side director while keeping Claude as an option and falling back to local narration when no key is set. On 2026-12-09 (`8cbee4a`..`0cd47a0`), he added **Atelier mode**, where headless Claude Code drives Blender using a personal subscription (no API key), renders each of the seven layers live, and bakes textures within a scene-wide texel budget while skipping volume-only objects. Its first full test converted an arena photograph into a 10.4 MB validated GLB with 12 hotspots and 18 sub-points after the bake budget reduced baking time to 99 seconds. Later on 2026-12-09 (`4e360c3`), he integrated photo-to-scene directly inside Workplace Studio (`Core/SceneEngine.cs` and `DesktopPhotoScene.cs`), launching `ai-scene-generator` as a child process and playing the seven-layer reveal inside the desktop app.

![Sahne Atolyesi web studio playing Stage I (form) of the seven-stage reveal](docs/ai-scene-generation/img/14_web_stage_form.jpg)

![Sahne Atolyesi completed photo-to-scene job with hotspots, depth preview and object boxes](docs/ai-scene-generation/img/17_web_done_photo_job.jpg)

### 9. Studio home, scene library and scene screen redesign

*2026-12-11 to 2026-12-13 · commits `b93c1a5`..`88cf588`*

On 2026-12-11 and 2026-12-12 (`b93c1a5`..`becaca9`), Yiğit redesigned Workplace Studio with a new home screen, a unified Scenes library for team and generated scenes, a Create window, and a Settings window. The home screen runs a live 3D scene behind the headline with a gliding point tour, frosted point cards, and a bottom scene strip that shows each generated scene's source photo on hover. In `Core`, he added atomic settings and recent-scene storage, recoverable scene trash, atomic rename, source-photo lookup for older projects, English and Turkish Piko texts, and in-app **Revise** and **Rebuild** workflows verified end to end against a stand-in engine. On 2026-12-13 (`d523938`..`88cf588`), he redesigned the scene screen so Preview fills the entire window with a compact bottom control bar (`Points`, `List`, `Overview`, `Training`, `Editor`, and `Home`), clustered point dots, a point card docked next to the active marker, and an overlay scene list while keeping full side panels in Editor mode. Subsequent fixes tightened `Esc` layering, `F11` full-screen toggling from maximized windows, HUD tour timing, and hiding markers during Watch build and exams.

![Redesigned Workplace Studio home screen with live 3D background, bottom scene strip and Piko](docs/assets/release-2026-12-14/01-studio-home.jpg)

![Full-window scene screen showing clustered point markers, bottom control bar and takeoff start card](docs/assets/release-2026-12-14/02-cockpit-start.jpg)

### 10. Cockpit takeoff training and exam

*2026-12-14 · commits `d692650`..`7452116`*

On 2026-12-14 (`d692650`, `b7425a2`), Yiğit approved the specification and plan for a bilingual (English and Turkish) cockpit takeoff lesson that runs on recognized cockpits such as Pist 27 · v2, moving the language selector to its own Language section at the top of Settings (`d6d6aef`, `7788672`). To keep controls and instruments movable, he updated Blender part baking (`bake_parts.py`) so moving controls, fixed plates, and gauge needles remain separate, and added `rebake_atelier.py` to produce new scene versions without re-running Claude (`fca38a8`..`0e2d9e3`). Across `Core` and `Runtime` (`9c9df66`..`04328a7`), he built node-name cockpit recognition, a 12-step pre-takeoff checklist with order checking, a seated pilot camera, animated controls and panel lights, a deterministic takeoff route (5.5 kt/s roll, yoke pull at 55 knots, 700 fpm climb, and 60-second flight), synthesized engine audio, and a spinning propeller disc. Training mode displays the checklist, Piko's short hint line, and a ring on the next control, while Exam mode runs the same 12 steps without hints or Piko and counts mistakes for the result card (`36d37f4`, `17b6294`). Automated verification through `Run-HudTour.ps1` uncovered and resolved real-model issues including clicking through the yoke, sky-to-fog colour matching, grip-ring placement, and engine-loop playback (`8b4fb31`..`7452116`).

![Cockpit takeoff training showing the 12-step checklist, Piko hint and next-control ring](docs/assets/release-2026-12-14/03-cockpit-training.jpg)

![Cockpit takeoff exam running the same 12 steps without hints or Piko](docs/assets/release-2026-12-14/05-cockpit-exam.jpg)

### 11. Procedural cockpit dials and release verification

*2026-12-14 to 2026-12-15 · commits `be3b1a7`..`1ebe157`*

Because baked cockpit gauges shared a single texture atlas and were hard to read close up, Yiğit designed and implemented `CockpitDialPainter` (`be3b1a7`..`fc59c50`) so Studio paints 1024×1024 numbered dial faces on the fly using the same angle formulas as `CockpitDials`. For baked models without separate gauge-face meshes, Studio places each painted face on a disc 0.6 mm in front of the roundest pilot-facing flat surface island and rotates the heading and attitude discs with their cards (`3047a55`, `3a611b6`). Follow-up commits added paint logging, error fallback, numeral spacing checks, material-slot guards, and camera locks during lessons (`08e9818`..`c4a75ca`). On 2026-12-15 (`1ebe157`), the release report (`docs/CHANGES_COCKPIT_TAKEOFF_2026_12_14.md`) documented 137 passing core tests, 97 passing Unity tests, all 15 cockpit dials painted in 249 ms, and an average frame time near 7 ms across the automated cockpit tour, which captures both the dial close-ups and the final exam result card.

![Sharp numbered dial faces painted by Studio with airspeed needle at 55 knots](docs/assets/release-2026-12-14/04-cockpit-dials.jpg)

![Cockpit takeoff exam result card showing elapsed time, mistake count and failed steps](docs/assets/release-2026-12-14/06-cockpit-exam-result.jpg)

### 12. Folder documentation and workspace layout design

*2026-12-18 · commits `fc61198`, `99fa794`*

On 2026-12-18 (`fc61198`), Yiğit added a `README.md` to every code folder in the repository describing its interface, invariants, side effects, and verification commands. The same commit added the EGM-reviewed design document `docs/designs/2026-12-18-workspace-layout.md`, which defines a single external `workspace/` root for generated scenes, downloaded models, builds, test results, and tools so programs stop scattering outputs across repository and vendor folders. The design also retires the duplicate `ai3d` folder outside Git in favour of `ai-scene-generator` and consolidates Gemini and Claude API keys into one Windows DPAPI-encrypted secret store shared by Studio and the scene engine. Commit `99fa794` brought the 2026-12-13 scene-screen fixes, per-folder READMEs, and workspace layout design onto this release branch, ready for the workspace migration to be implemented next.

### 13. A model library for every scene

*2026-12-28*

The editor of every scene has a **Library** button. Its panel has four tabs: *In this scene* lists the models of the open scene with a picture and an "Add to library" button, *My library* puts a kept model into the open scene, *Devices* holds the training devices, and *Create* asks Claude for a new model from a sentence or pictures (up to four). Claude works in the background; the finished model goes into the library and into the scene it was asked for.

`scenes/training-room` is a bright empty classroom to fill from the library. In the captured bedroom (`scenes/hasan-room-4`) nine things light up under the cursor, open an explanation when clicked, and can be kept as clean models.

### Who did what

Listed alphabetically. Commit counts reflect the 132 commits in this branch's history from 2026-10-17 to 2026-12-18; several team milestones were integrated as single commits.

| Person | Commits | Role and main areas |
| --- | ---: | --- |
| AlperenKah14 | 3 | Nursing room bed handset, editable bed training and exam scenarios, English nursing workflow documentation, and README updates. |
| Arif Yilmaz | 1 | Piko AI chat integration with Google Gemini Q&A, five-hotspot conversational quiz, and local camera navigation. |
| BartuGoker | 2 | Expanded Workplace Studio equipment training rooms, hotspot video playback, nursing practice tasks, and Piko guidance. |
| Hasan Durmuşoğlu | 9 | Animated WISP/Piko mascot assets, hospital source hotspots, Unity desktop application migration and hospital walking fixes, Nursing Skills Room, CENG 407 literature review PDF and checks, and merging/releasing Piko AI with nursing exams. |
| inciyigitmehmet (Yiğit Mehmet İnci, author of this README update) | 103 | Initial Unity WebGL/H145 cockpit/Charité operating-room prototype, local AI scene generator, medium-poly Blender pipeline, Sahne Atölyesi web studio, Atelier mode and in-Studio seven-stage reveal, Studio home/library/scene-screen redesign, cockpit takeoff training/exam and procedural dials, per-folder READMEs, and workspace-layout design. |
| Serdar Tasel | 1 | Initial commit on the university repository (`16a42c6`). |
| Yusuf Çağlayan | 13 | Workplace Studio web editor and UI, team/AI handoff and product documentation, Git LFS and regular-Git distribution of environment models, combining Studio UI and hierarchy with hospital source hotspots, joining repository histories, and monocular 3D reconstruction research documentation. |

### Tools and AI assistance

- Most of Yiğit's code, documentation, and reviews in this repository were written with AI coding assistants under his direction: **Claude Code** (Anthropic) served as the main assistant, and **Gemini** through the **Antigravity CLI** was used for code and document generation that Claude Code then reviewed. Design documents were reviewed with the EGM reviewer agents.
- Some team branches were prepared with **OpenAI Codex** (branches named `codex/...`).
- Piko's in-app chat uses the **Google Gemini API** as a product feature rather than as development assistance.
- Every AI-produced change was reviewed and committed by a team member.

## Quick start on Windows

Install **Unity 6000.6.7f1** through Unity Hub and add Windows Build Support if you need the standalone application. Clone the project with Git. The three environment models and Piko are included in this branch, so Git LFS is unnecessary.

```powershell
git clone --single-branch --branch release/workplace-studio-2026-12-14 https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation.git
cd ceng-407-408-2026-2027-Interactive-VR-Simulation
```

Open the repository root in Unity Hub. In Unity, choose **Dryrun → Open Desktop Application Scene**, then press **Play**. For a standalone Windows application, choose **Dryrun → Build Windows Application** or run `.\desktop-tools\Build-Windows.ps1` from the repository root. After the build, run `Unity_Uygulama_Baslat.cmd` from that same folder. The generated Windows application lives under `Builds/WorkplaceStudio-Windows/` on your computer. [Desktop setup and build guide](docs/DESKTOP_APP.md)

## Try the nursing room

1. Open **Nursing Skills Room** from the **Scenes** list.
2. In **Preview**, select **Training ▾ → Adjust the bed backrest**. Piko helps you locate the handset and use its arrow buttons.
3. Right-click to enter walking mode and use **WASD** to approach the foot of the bed. Aim the centre dot at **▲** and left-click twice to move from 0° to 30°. Each press changes the angle by 15°. You can also press **Esc** and click the buttons with the free cursor. The hotspot and handset label leave the arrows visible.
4. Select **Finish training**, then **Exam ▾ → Adjust the bed backrest** to try the same task independently.

| | Training | Exam |
| --- | --- | --- |
| What the learner sees | The patient request, target and current angle, Piko’s instructions, and a handset marker. | The patient request and target angle. The guidance and location markers are hidden. |
| How the attempt ends | Reaching the target completes the exercise. | Press **Esc** to release the cursor and select **Finish exam**. The result shows the target, submitted angle, and pass or fail. |

Each attempt starts at 0°. In the exam you can correct the angle before submitting. For a 30° target, going up to 45° and back down to 30° earns a pass. Submitting at 45° earns a fail. The result is shown for that attempt.

## Create, edit, or delete a scenario

1. In the nursing room, select **Editor**. Open **Training ▾** and hover over **Add default training**, or open **Exam ▾** and hover over **Add default exam**.
2. Select **Adjust the bed backrest** from the side menu. This creates a copy in the selected list and opens its settings.
3. Edit the name, patient request, bed, and target angle (15°, 30°, 45°, or 60°). Select **Apply training** or **Apply exam**, then **Save** to keep the project on this computer.
4. To remove a scenario, select it in its editor menu, choose **Delete training…** or **Delete exam…**, confirm, and **Save**.

Training and exam copies can have different targets. For example, keep a 30° guided exercise and set the exam to 45°. To revisit your edits, open the project under **Saved projects** in the **Scenes** list. Older projects that shared one list get an independent exam copy for each existing training.

## Piko chat and Gemini setup

Select **Chat** beside Piko. The message field shows a blinking caret while it has focus. Try `Take me to the infusion pump` in the nursing room to navigate to that hotspot locally. Piko unlocks its conversational quiz when you visit five hotspots or all available hotspots in smaller rooms. The nursing room has four. The chat quiz is separate from the graded bed exam.

1. Create or copy your own Gemini API key. [Google AI Studio API keys](https://aistudio.google.com/apikey)
2. Open **Edit environment variables for your account** in Windows. Under **User variables**, create `GEMINI_API_KEY` and paste the key as its value. Keep the key on your computer.
3. Restart Dryrun. If you run the scene in Unity, restart the Unity Editor as well so the app inherits the new variable.
4. In the nursing room, open **Chat** and ask `How do the patient monitor and infusion pump differ?` to test an online reply.

The app also reads `%LOCALAPPDATA%\Cengaverler\Secrets\gemini.key` (DPAPI-encrypted, saved from Settings); a stored key takes priority over the environment variable. The default model is `gemini-3.5-flash`, with `gemini-3.5-flash-lite` as a fallback for eligible server errors. When Piko uses Gemini, it sends the conversation and the current environment's hotspot titles and descriptions to Google. Local navigation commands, device practice, training, and the bed exam work without a Gemini key.

## Project scope and verification

The desktop app uses Unity, C#, glTFast, and JSON project files. You can import a local GLB, prepare areas and hotspots, and save training projects on the same computer. The earlier browser prototype uses React, TypeScript, Vite, and Babylon.js. The project roadmap includes AI-assisted 3D reconstruction from photographs and video, local or online reconstruction processing, and VR headset support. [Nursing room and equipment guide](docs/NURSING_ROOM.md) · [Room models and sources](desktop-content/nursing-room/SOURCES.md) · [Web editor](web-editor/README.md)

The December 2026 release was checked with **222 desktop core checks and about 180 Unity tests**. They cover handset interaction, scenario authoring, saving and reopening projects, and exam scoring. A separate live Gemini test confirmed that an online answer appeared in Piko's chat panel. The Windows build was also checked for caret visibility and movement while editing text. [Core checks](desktop-tests/Program.cs) · [Desktop test commands](desktop-tools/) · [Unity tests](Assets/_Project/Desktop/Tests/Editor/NursingRoomTests.cs)

## Project resources

- CENG 407 Literature and Technology Review, 15 November 2026. [PDF](docs/LITERATURE_AND_TECHNOLOGY_REVIEW.pdf) · [Markdown](docs/LITERATURE_AND_TECHNOLOGY_REVIEW.md)
- Unity desktop implementation and earlier web editor. [Desktop source](Assets/_Project/Desktop) · [Architecture](docs/DESKTOP_ARCHITECTURE.md) · [Web editor](web-editor)
- Saved scenes, with the rooms captured from video, and how to open them. [Scenes](scenes/README.md)
- Sample model attributions and licences. [Nursing room sources](desktop-content/nursing-room/SOURCES.md) · [Charité asset notes](web-editor/public/environments/HOSPITAL_ASSET_NOTES.md) · [Cockpit asset notes](web-editor/public/environments/cockpit/ASSET_NOTES.md)
- Earlier desktop milestones. [Desktop migration](docs/CHANGES_UNITY_DESKTOP.md) · [Initial Windows checks](docs/DESKTOP_VALIDATION_2026_11_02.md) · [Hospital floor checks](docs/DESKTOP_VALIDATION_2026_11_14.md) · [Nursing room checks](docs/NURSING_ROOM_VALIDATION_2026_11_14.md)
- WISP mascot models, five animations, and Blender sources. [Preview and usage guide](Assets/_Project/Art/Models/Wisp/README.md)
- Product vision and scope. [Wiki page](docs/wiki/Product-Vision-and-Scope.md)
- AI scene generation: photo or text to a hotspot-annotated Studio project, from 2.5D depth to medium-poly Blender scenes. [Report](docs/ai-scene-generation/REPORT.md) · [Source](ai-scene-generator)
- Monocular 3D reconstruction research (LingBot, COLMAP, Gaussian splatting). [Research notes](research/monocular-3d-reconstruction/README.md)
- [Full documentation index](docs/README.md)

**Project team** · Hasan Durmuşoğlu, Alperen Kahveci, Erdinç Bartu Göker, Arif Kaan Yılmaz, Yusuf Çağlayan, and Mehmet Yiğit İnci. **Supervisor** · Gül Tokdemir.
