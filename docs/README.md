# Documentation index

Dryrun (formerly Workplace Studio) is a Unity 6 desktop app for workplace training, with a Python scene engine beside it. Every document is listed once. Documents marked **History** record how the project changed. They are not kept up to date.

Official repository: [CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation).

## Start here

| Document | What it is for |
|---|---|
| [DESKTOP_APP.md](DESKTOP_APP.md) | Install, start, use, build and test the app. Where every file is stored. Troubleshooting. |
| [../README.md](../README.md) | Project overview, team and a report of the work so far. |
| [../PRODUCT.md](../PRODUCT.md) | Product purpose, users, constraints and principles. |

## How the app is built

| Document | What it is for |
|---|---|
| [DESKTOP_ARCHITECTURE.md](DESKTOP_ARCHITECTURE.md) | Layers, data, folders, key store, helper programs, scene screen, cockpit training. |
| [designs/2026-12-18-component-architecture.md](designs/2026-12-18-component-architecture.md) | Design of the scene session, components, content packs and the shared device library. |
| [designs/2026-12-18-workspace-layout.md](designs/2026-12-18-workspace-layout.md) | Where generated files, data, builds, tests and keys go; lookup rules; migration steps. |
| [../desktop-tools/README.md](../desktop-tools/README.md) | Build, test and content scripts; the three helper programs. |
| [../desktop-tests/README.md](../desktop-tests/README.md) | The Core test program. |
| [../ai-scene-generator/README.md](../ai-scene-generator/README.md) | The scene engine: entry points, folders, tests. Its sub-folders have their own README files. |
| [../ai-scene-generator/README_TR.md](../ai-scene-generator/README_TR.md) | Scene engine install and use, in Turkish. |
| [NURSING_ROOM.md](NURSING_ROOM.md) | The Nursing Skills Room, its equipment, training editor and device library. |
| [../desktop-content/nursing-room/SOURCES.md](../desktop-content/nursing-room/SOURCES.md) | Sources and licences of the nursing room models. |
| [../scenes/README.md](../scenes/README.md) | All saved scenes, with the rooms captured from video, and how to open them. |
| [ai-scene-generation/REPORT.md](ai-scene-generation/REPORT.md) | Report on the photo-to-scene work package. |
| [../research/monocular-3d-reconstruction/README.md](../research/monocular-3d-reconstruction/README.md) | Research notes on 3D reconstruction from photos. |
| [../research/video-rooms/](../research/video-rooms/) | Research notes on turning a phone video into a walkable room: [first study](../research/video-rooms/gaussian-research-2026-12-20.md), [new tools, in Turkish](../research/video-rooms/github-arastirma-2026-12-25.md). |
| [../web-editor/README.md](../web-editor/README.md) | The earlier browser prototype. |

## Academic deliverables (CENG 407)

| Document | What it is for |
|---|---|
| [LITERATURE_AND_TECHNOLOGY_REVIEW.pdf](LITERATURE_AND_TECHNOLOGY_REVIEW.pdf) | The submitted report (15 November 2026). |
| [LITERATURE_AND_TECHNOLOGY_REVIEW.md](LITERATURE_AND_TECHNOLOGY_REVIEW.md) | The same report as editable Markdown. |
| [report-metadata.json](report-metadata.json) | Cover data of the report: university, department, team, supervisor. |
| [tools/README.md](tools/README.md) | How `tools/build_literature_review.py` builds the PDF. It needs Python 3, ReportLab and the Windows Times New Roman and Calibri fonts. Run `python docs/tools/build_literature_review.py` from the repository root. |
| [assets/SOURCES.md](assets/SOURCES.md) | Source note for the university mark on the report cover. |
| [wiki/README.md](wiki/README.md) | About the product documentation published in the project wiki. |
| [wiki/Product-Vision-and-Scope.md](wiki/Product-Vision-and-Scope.md) | Product vision and scope. |

The report describes the intended graduation-project scope. The application documents describe the implemented prototype.

## History

| Document | What it is for |
|---|---|
| [DEVELOPMENT_HISTORY.md](DEVELOPMENT_HISTORY.md) | Who did what and when on the release branch: contributors, a timeline by month and the branches, drawn from git (21 December 2026). |
| [CHANGES_UNITY_DESKTOP.md](CHANGES_UNITY_DESKTOP.md) | Change note: move to the Unity desktop app (14 November 2026). In Turkish. |
| [CHANGES_UNIVERSITY_NURSING_2026_11_15.md](CHANGES_UNIVERSITY_NURSING_2026_11_15.md) | Change note: nursing room and literature report for the university repository (15 November 2026). In Turkish. |
| [CHANGES_COCKPIT_TAKEOFF_2026_12_14.md](CHANGES_COCKPIT_TAKEOFF_2026_12_14.md) | Change note: new interface and Pist 27 takeoff training (14 December 2026). In Turkish. |
| [DESKTOP_VALIDATION_2026_11_02.md](DESKTOP_VALIDATION_2026_11_02.md) | Validation report: first Windows build (2 November 2026). In Turkish. |
| [DESKTOP_VALIDATION_2026_11_14.md](DESKTOP_VALIDATION_2026_11_14.md) | Validation report: walking on the hospital floor (14 November 2026). In Turkish. |
| [NURSING_ROOM_VALIDATION_2026_11_14.md](NURSING_ROOM_VALIDATION_2026_11_14.md) | Validation report: Nursing Skills Room (14 November 2026). |
| [../PROJECT_ARCHITECTURE.md](../PROJECT_ARCHITECTURE.md) | The first architecture rules (WebGL first). In Turkish. [DESKTOP_ARCHITECTURE.md](DESKTOP_ARCHITECTURE.md) replaces it for the desktop app. |
| [designs/reviews/2026-12-18-workspace-layout/](designs/reviews/2026-12-18-workspace-layout/) | Five review reports on the workspace layout design. |
| [superpowers/specs/](superpowers/specs/) | Design specs written before each feature: [home and library](superpowers/specs/2026-12-11-studio-look-home-library-design.md), [scene screen](superpowers/specs/2026-12-13-scene-screen-design.md), [cockpit takeoff](superpowers/specs/2026-12-13-cockpit-takeoff-training-design.md), [cockpit dials](superpowers/specs/2026-12-14-cockpit-dials-design.md), [rooms from video](superpowers/specs/2026-12-18-brush-video-scenes-design.md). |
| [superpowers/plans/](superpowers/plans/) | Implementation plans: [home and library](superpowers/plans/2026-12-11-studio-look-home-library.md), [scene screen](superpowers/plans/2026-12-13-scene-screen.md), [cockpit takeoff](superpowers/plans/2026-12-14-cockpit-takeoff.md), [component architecture](superpowers/plans/2026-12-18-component-architecture.md), [Dryrun redesign](superpowers/plans/2026-12-19-dryrun-redesign.md). |
