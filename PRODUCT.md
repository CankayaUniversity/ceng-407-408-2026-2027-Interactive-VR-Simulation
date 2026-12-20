# Product

<!-- impeccable:product-schema 1 -->

Written 2026-12-19 in `studio-ui-review` (the design review folder, outside git); this copy at the repo root is the one the code follows.

## Platform

web

(Impeccable's schema has no desktop value. The real platform is a Windows desktop app built with Unity 6 and UI Toolkit (USS); the closest Impeccable rules are the web ones. `impeccable detect` does not read Unity UI: design checks run on HTML mock-ups and HudTour screenshots.)

## Users

- Everyone who opens the app sees the same screens and can use everything: no instructor/learner split in the UI (owner, 2026-12-19).
- Typical people: an instructor who builds a training room and its trainings and exams; a learner (nursing student, trainee pilot) who practises and then takes the exam.
- Near-term audience: the course teacher and jury at the graduation-project presentation (Çankaya University CENG 407/408, 2026–2027, team Cengaverler).

## Product Purpose

Dryrun is an interactive VR simulation for workplace training. A skill is first taught as a guided exercise inside a walkable 3D room, then assessed in an exam the learner completes alone. Success: a trainee can rehearse a real procedure (for example raising a bed backrest to 30°, or a Boeing 737-800 takeoff checklist) in a room that looks like their own workplace, before doing it for real.

## Positioning

Both, together (owner, 2026-12-19):
- **Your own room, from photos.** Instead of a fixed module library, the trainer builds a walkable scene from photos (later video) of the real workplace, or imports a GLB.
- **Training, exam and Piko in the same room.** The same skill runs as guided practice, then as an independent exam, with Piko answering questions inside the scene.

## Operating Context

- Windows desktop, mouse and keyboard; VR headset support is on the roadmap, not shipped.
- Scenes: Nursing Skills Room (adjustable bed, monitor, infusion pump, nurse call), Charité Hospital operating room (ten hotspots), Boeing 737-800 cockpit (takeoff training and exam).
- Scene building runs on the user's computer: "Detailed" mode (Claude Code and Blender build the room layer by layer, about 15 minutes, uses the user's Claude subscription) and "Quick" mode (about 1 minute).
- Piko needs the user's Gemini API key, stored on this computer.
- Presentations happen on a projector or a shared screen.

## Capabilities and Constraints

- The scene engine accepts one JPG/PNG photo today. Several photos and MP4 video need engine work first (Brush / Gaussian Splatting video-scene design, 2026-12-18).
- Projects are JSON on the same computer; data lives in `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` (folder name kept after the rename).
- UI text is English. The team works in Turkish.
- Terms: scene, training, exam, point (a hotspot in a scene), area, Piko.
- Undecided: whether Create picks the build mode by itself from the source.

## Brand Commitments

- Name: **Dryrun** ("dry run" = a practice run; Turkish "kuru prova"). Renamed from Workplace Studio on 2026-12-19; code namespaces and the data folder keep the old name.
- Mascot and assistant: **Piko**.
- Voice: short, plain, honest about time and cost ("about 15 min", "Video scenes take longer"). No hype, no exclamation marks.
- Logo: a teal D that is the body of a headset, with a room inside and the face cushion behind, approved 2026-12-20. At 16 px the cushion is left out.

## Evidence on Hand

- Real scenes and screenshots: `Builds/HudTour/release-studio-1920/*.png`, `studio-ui-review/assets/`.
- Verification history in the README (28 desktop core checks and 18 Unity tests for the 24 November 2026 release; current test counts in the repo).
- No user studies, testimonials or usage numbers exist: do not invent any.

## Product Principles

1. Rehearsal before reality: every screen serves practising a real procedure.
2. The room is the hero: the user's own scene carries the colour and attention; the interface stays quiet.
3. Honest about time and cost: say how long a build takes and what it uses before it starts.
4. One app for everyone: no hidden modes or roles; the presenter can show any part at any time.

## Accessibility & Inclusion

- Reduce motion must keep working (every transition has a still path).
- Text at least 13 px at 1920×1080, visible keyboard focus, contrast at least 4.5:1 in both light and dark themes.
