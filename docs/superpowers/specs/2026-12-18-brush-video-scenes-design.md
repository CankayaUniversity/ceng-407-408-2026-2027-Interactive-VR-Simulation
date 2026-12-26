# Video scenes with Gaussian Splatting (Brush) — design

Date: 2026-12-18. Status: first design. The feature has since been built and differs in places (for example, Create now takes a video).

## 1. Intent

The team photographs and films rooms to make training scenes. Today a photo becomes a 2.5D depth mesh (the back of
every object is missing, scale ±20 %), or Blender builds a medium-poly room in Atelier mode. Yusuf's research branch
(`research/brush-v2-v3-model-demo`) trained a 3D Gaussian Splatting scene from phone video with Brush, and it looks
close to a photograph. The user wants that realism in Workplace Studio as an **extra** way to make a scene, next to the
Blender Atelier mode, not instead of it.

Success, for the presentation in two weeks (around 2027-01-01):

- Friends send videos of their own rooms on Saturday 2026-12-20.
- Each video becomes a Studio project that shows up in the library like any other project.
- The user opens it in the installed app (no Unity editor, no rebuild), walks around in it, and adds hotspots with the
  existing editor.

## 2. Goals, non-goals, anti-goals

Goals
1. A local pipeline: video → camera poses → Brush training → splat file + invisible walk/collision model + `project.json`.
2. Studio opens a project that has a splat: the splat is what you see, the GLB is what you walk on and collide with.
3. Hotspots, practice, saving, versions, thumbnails keep working because the GLB still carries the project.
4. The Blender Atelier and fast photo modes keep working unchanged, including after the switch to DX12.

Non-goals (this round)
- An in-app "upload a video" button. We run the pipeline from the command line; Studio only opens the result.
  (Stretch goal if time is left: a `video` mode in `SceneEngine` next to `atelier`/`fast`.)
- AI-suggested hotspots for video scenes (hotspots are placed by hand).
- VR headset support, 90 Hz stereo.
- Editing or cleaning the splat inside Studio.
- Mesh extraction from splats (SuGaR, 2DGS, GOF, MILo): they need 10–24 GB VRAM.

Anti-goals
- Anything that breaks existing scenes (hospital, cockpit, photo scenes, Atelier scenes).
- Sending videos or frames anywhere: they are people's private rooms. Everything runs on this computer, and videos,
  frames and splats are never committed.
- Exceeding the 6 GB VRAM of the RTX 3060 Laptop during training or rendering.

## 3. Constraints and facts (verified 2026-12-18)

| Fact | Source |
|---|---|
| `aras-p/UnityGaussianSplatting` 2.0.0 (2026-11-02) loads `.ply`/`.spz` directly; the `GaussianSplatRenderer` path may be relative to StreamingAssets, relative or **absolute filesystem path**, or a URL. No pre-import step. | release v2.0.0, README |
| Only StreamingAssets is stated to be included in player builds; an absolute path *in a built player* is not explicitly confirmed. | README |
| Windows needs **D3D12 or Vulkan**; "DX11 will not work". Our project uses the default (DX11). | README |
| URP: Unity 6+, `GaussianSplatURPFeature` on the renderer, Render Graph Compatibility Mode off, no MSAA. | docs/render-pipeline-integration.md |
| Memory: 28–60 B/splat data (SH 0–3) + 44 B/splat sorted mode (28 B stochastic). 1 M splats at SH3 ≈ 104 MB. | README |
| Author: "not planning any significant further development" (Nov 2026). MIT license. | README |
| No colliders or physics in the package. | README (absence), confirmed by research |
| Brush v0.3.0 (latest), Apache-2.0, reads COLMAP or Nerfstudio datasets, has a max-splat limit (MCMC), CLI works without viewer (`--with-viewer` is opt-in). Exact flag names to be read from `--help`. | brush README, release notes |
| COLMAP 4.x has the GLOMAP global mapper (`global_mapper`, `automatic_reconstructor --mapper GLOBAL`), much faster than incremental. Latest 4.2.1. Windows CUDA binary not confirmed. | COLMAP releases |
| Yusuf's run: 339 cameras, 12 000 steps, 768 px, 1.2 M splats, 165 s training, ~4.3 GB total GPU (16 GB card). COLMAP registration was the weak step (235/364 frames). The branch has no training code. | branch `MODEL_DEMO_TR.md`, `EXPERIMENTS.md` |
| Learned pose methods (VGGT, MASt3R-SfM, InstantSplat) need 12–40 GB VRAM for video-length inputs. | papers via research |
| Hardware: RTX 3060 Laptop, 6144 MiB. Unity 6000.6.7f1, URP 17.6.0. | `nvidia-smi`, `ProjectVersion.txt`, `manifest.json` |

Studio today (`LocalSceneLoader.Load`, `DesktopBootstrap.LoadEnvironment`): `TrainingValidation.Project` requires
`modelFile` + a 64-hex `modelSha256`; glTFast loads the GLB; every `MeshFilter` gets a `MeshCollider`; bounds come from
the renderers; `navigationMode` `walking` turns on walking.

## 4. Approaches considered

| | Approach | Trade-off | Verdict |
|---|---|---|---|
| A | Splat loaded at runtime from the project folder + invisible collider GLB, in Studio | Walkable, interactive, no editor step; needs DX12 and a new optional field | **Chosen** |
| B | Separate viewer (Brush/web) next to Studio | 2–3 days, safe; fly-only, no hotspots, not part of the product | Fallback if the spike fails |
| C | Convert video to a mesh GLB (dense MVS or splat→mesh) | Fits Studio as is; realism lost, heavy VRAM | Rejected |
| A′ | Splat baked into the build in the Unity editor | Was the plan before 2.0.0's runtime loading was found | Superseded by A |

## 5. Design

### 5.1 Spike first (day 1–2, go/no-go)

On a new branch, before any pipeline work:
1. Switch the Windows player and editor to D3D12 (Vulkan as second choice).
2. Install `UnityGaussianSplatting` 2.0.0 as a package; add `GaussianSplatURPFeature` to `DesktopRenderer.asset`;
   check MSAA and Render Graph settings in `DesktopPipeline.asset`.
3. Download Yusuf's `splat_12000.ply` (283 MB, release `brush-v2-v3-339-demo` of our university repo, SHA-256 in
   `MODEL_DEMO_TR.md`) to a folder outside the repo.
4. In a **built player**, load it from an absolute path next to a test GLB (to measure how the two frames line up),
   walk on a temporary floor plane, measure FPS at 1080p.
5. Open the existing scenes (hospital, cockpit, one photo scene, one Atelier scene) on D3D12 and compare with DX11.
   Also check Piko (chat and voice host), the UI, thumbnail capture and the HUD tour. *(Builder-check answer; my call.)*

Go if: the absolute path loads in the player; ≥ 30 FPS at 1080p with ≤ 1.2 M splats (or with stochastic mode);
existing scenes look and work the same. If the absolute path fails in the player, first try copying the splat into the
player's `StreamingAssets` folder (`<App>_Data/StreamingAssets`, writable in a desktop build) and loading it from
there; if that also fails, the fallback is a small loader of our own (read PLY → fill the package's data), reported to
the user before it is written. If FPS fails, retry with fewer splats
(500 k). If D3D12 breaks existing scenes in a way that cannot be fixed in a day, stop and go to approach B.

### 5.2 Pipeline: `ai-scene-generator/video2splat/` (Python)

Command: `python -m video2splat <video> --title "<title>" [--max-splats 500000] [--eye-height 1.5]`

1. **Frames:** ffmpeg (or PyAV/OpenCV if ffmpeg is absent) at ~3 fps; in each slot keep the sharpest frame by
   Laplacian variance; resize so the long side is ≤ 1600 px.
2. **Poses:** COLMAP 4.x — feature extraction (shared PINHOLE/OPENCV camera), sequential matching, `global_mapper`;
   keep the largest connected model; log how many frames registered. Fail with a clear message when fewer than ~40 %
   register (advice: film again, slower, more light).
3. **Training:** Brush v0.3.0 CLI on the COLMAP folder, headless, max splats ≈ 500 k, max resolution ≈ 1080, about
   10–15 k steps. Output `.ply`.
4. **Floor and scale:** RANSAC plane on the COLMAP sparse points (reuse the levelling idea in `photo2scene/mesh.py`);
   rotate so the floor is y = 0, Y up; scale so the median camera height above the floor = `--eye-height` (1.5 m, the
   same assumption as the 360° path). Apply the same transform to the splat (written into the output PLY, so Studio
   needs no extra transform). Convention: the pipeline writes the splat in the **same glTF frame as the collider GLB**
   (right-handed, Y up, metres, camera −Z), rotating positions, rotations and SH coefficients. COLMAP's frame is
   right-handed Y-down, so this is a fixed rotation plus the floor/scale transform. How the package maps a PLY into
   Unity space is measured in the spike (5.1 step 4 loads a test GLB next to the splat), and the loader applies the one
   fixed correction that makes them line up. *(My call.)*
5. **Collider GLB (occupancy grid):** hotspots are placed by `Physics.Raycast` against colliders
   (`DesktopBootstrap.cs:560`), and walking is blocked by the same colliders (`DesktopNavigation.cs:97`), so the
   collider must follow the furniture, not just the room box. Take the trained splat centres with opacity ≥ 0.5
   (denser than COLMAP's sparse points), voxelise them at about 10 cm, drop voxels with too few splats (floaters),
   merge neighbouring voxels into boxes, and add a floor slab under the occupied footprint. This also handles
   L-shaped rooms and doorways. Written with the existing GLB writer (`lowpoly.write_glb`) so it passes
   `GlbFiles`/`check_project.py`. *(Builder-check answer; my call.)*
6. **Project:** `project.json` (formatVersion 1, `navigationMode: "walking"`, overview pose from the first registered
   camera), `assets/<sha256>.glb`, `assets/<sha256>.ply`, `source/build.json` with `mode: "video"`. Then
   `tools/check_project.py` and copy to the Studio projects folder, exactly as `pipeline._check_and_export` does.
   Output folders follow the current `ai-scene-generator/output` convention; they move with the workspace-layout
   migration (`docs/designs/2026-12-18-workspace-layout.md`).

Tools (downloaded once, not committed): COLMAP Windows build, Brush v0.3.0 Windows binary, ffmpeg if missing, into
`E:\Ders\Bitirme\.tools\` (current tools location; moves with the workspace layout). Paths passed by config/arguments,
never hard-coded (the layout doc's no-absolute-paths test).

### 5.3 Studio changes (C#)

- `TrainingProject`: two optional fields `splatFile`, `splatSha256`. Old projects have neither and behave as today.
- `TrainingValidation.Project` (+ its Python copy `check_project.py`): when `splatFile` is set, it must be a safe
  relative path (`LocalPaths.ValidateRelative`), `splatSha256` must be 64 hex, extension `.ply` or `.spz`.
- `LocalSceneLoader.Load`: unchanged for GLB and colliders. When the project has a splat: verify its hash, turn off the
  GLB's `MeshRenderer`s (colliders stay), add a child with `GaussianSplatRenderer` pointing at the absolute splat path,
  and take bounds from the GLB (renderers are still there, just disabled — read bounds before disabling). The splat
  object is a child of the environment root, so the editor's `modelTransform` (move/rotate/scale, saved in
  `project.json`) moves splat, colliders and hotspots together. *(My call.)*
- Copy, version, trash and export code that copies `assets/` must carry the splat file too (to be checked in the plan:
  `ProjectStore`, `SceneVersions`, `SceneTrash`).
- Thumbnail capture must show the splat (the URP feature draws into the camera, so this should work; verify).
- Graphics API switch to D3D12 lives in `ProjectSettings` and in `DesktopBuild.cs` if it sets APIs.

### 5.4 Blender Atelier next to it

Atelier (`web/atelier.py`, `blender/`) and fast photo mode stay as they are. The only shared risk is the D3D12 switch,
covered by the spike's regression check. Studio's library shows video scenes like any other project; a small
"Video" badge from `source/build.json` `mode` is optional polish.

## 6. Schedule (two weeks)

| Days | Work |
|---|---|
| 1–2 | Spike (5.1), go/no-go to the user |
| 2–4 | Pipeline steps 1–3 on Yusuf-style test video; tools installed |
| 4–5 | Floor, scale, collider GLB, project writer |
| 5–7 | Studio fields, loader, validation, copy paths; tests |
| Sat 12-20 | Friends' videos arrive → run pipeline, fix what breaks |
| 8–10 | Hotspots on the new scenes, polish, regression on old scenes |
| 11–14 | Buffer, presentation build, stretch (in-app video mode) |

## 7. Risks

- Absolute-path loading in a player unconfirmed → spike step 4.
- D3D12 regressions in existing scenes or UI → spike step 5.
- Package is no longer developed → it is MIT and small; we pin 2.0.0 and own any fix.
- COLMAP may register too few frames from casual phone video → capture guide for friends (slow walk, overlap, light,
  no stabilisation); failure message in the pipeline.
- 6 GB VRAM in training → cap splats and resolution; Brush showed ~4.3 GB total GPU at 1.2 M splats.
- Scale wrong if the camera was not held at eye height → `--eye-height` argument and the existing model transform in
  the editor.
- Floaters/blur in poorly seen areas → accepted for this round; collider walls stop the player walking into them.

## 8. Left to the builder

Exact Brush and COLMAP flags (read `--help`), branch base, package install method (git URL with `?path=package` vs
local copy under `Packages/`), test layout for the Python pipeline, which existing tests cover project copying.

## 9. Capture guide for friends (send before Saturday)

Walk slowly through the room, camera at eye height, in one or two loops; also some shots higher and lower. Every part
of the room should be seen from several places. Bright, even light. Turn off video stabilisation, HDR video and
cinematic mode. 1–2 minutes of 1080p or 4K video is enough. No people in the frame.
