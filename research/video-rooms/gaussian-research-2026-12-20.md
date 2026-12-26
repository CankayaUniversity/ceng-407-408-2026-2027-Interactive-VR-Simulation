# Better rooms from phone video: research, 2026-12-20

Read-only research. Nothing downloaded, installed, cloned or run.
Facts below come from primary pages (repo README, LICENSE, releases, GitHub API `pushed_at`, paper page) read on 2026-12-20.
"Unverified" means the page did not say, or I did not open the page.
No VRAM figure was stated by most sources. Where the table says "not stated", do not read it as "fits 6 GB".

## 0. Short answer

1. The weakest link is camera poses (195 of 320 frames registered in one model), not the splat trainer. Bad or missing poses give floaters and soft walls, whatever the engine.
2. The next lever is geometry priors. Brush v0.3.0 has no depth or normal loss that I could verify. Depth-aware training (MILo, PlanarGS, DN-Splatter) is Linux-first and aimed at 24 GB cards.
3. No new engine is required. A better collider needs no better splats. Fuse depth maps into a TSDF mesh, or fit planes (see section 3).
4. The Unity renderer is not the bottleneck. Higher SH matters only for the mirror and the lamp reflections.

## 1. Camera poses

| Candidate | What it does | Licence | Last activity | Windows | VRAM (source) | Effort | Gain | Risk |
|---|---|---|---|---|---|---|---|---|
| COLMAP 4.2.1 (already installed) https://github.com/colmap/colmap | Global mapper (GLOMAP merged), ALIKED and LoMa learned features via ONNX, sequential matching with loop detection | NOASSERTION in the API (BSD-style, not read) | release 4.2.1, 2026-09-29; push 2026-12-19 | yes (you run it) | not stated | 2-4 h | High: matching quality is the cause of 195/320 | Learned features need a build with `-DONNX_ENABLED=ON`. Unverified whether your binary has it. Test: `colmap feature_extractor --FeatureExtraction.type ALIKED_N32` |
| GLOMAP https://github.com/colmap/glomap | Standalone global SfM | BSD-3-Clause | ARCHIVED 2026-01-30 (last 1.2.0, 2025-10-31) | n/a | n/a | n/a | Use `colmap global_mapper` instead | Do not install the archived repo |
| VGGT https://github.com/facebookresearch/vggt | Feed-forward poses, depth, points from N images. `demo_colmap.py` writes a COLMAP model, optional BA | Code "commercial-friendly" since 2025-07-29. The original checkpoint is non-commercial. The 1B-Commercial checkpoint needs an application form | push 2026-05-19; May 2026 fix gives about 2-3x more frames per memory | no Windows note | not stated | 4-8 h | Medium to high for textureless walls | VRAM for 500 frames unknown. Run in chunks |
| VGGT-Omega https://github.com/facebookresearch/vggt-omega | CVPR 2026 successor: 77 % better camera error on Sintel (paper claim), lower memory in training | page states no licence | training code and checkpoint 2026-09-18 | unverified | not stated | 4-8 h | Medium, unproven here | Licence unknown. I did not open the repo |
| Depth Anything 3 https://github.com/ByteDance-Seed/Depth-Anything-3 | Poses, depth, metric depth, GS head. Exports GLB, NPZ, PLY. Extrinsics in COLMAP/OpenCV form | Code Apache-2.0. Weights: Base, Small, Metric-Large, Mono-Large are Apache-2.0. Large, Giant, Nested are CC BY-NC 4.0 | push 2026-07-27 | no Windows note | DA3-Streaming "under 12 GB" for long video. Nothing for 6 GB | 4-8 h | Medium. The Apache Base/Small also give depth priors | Small models are weaker than Giant. No COLMAP export script listed |
| MapAnything https://github.com/facebookresearch/map-anything | Feed-forward multi-view poses and depth, `demo_colmap.py` | Code Apache-2.0. `map-anything-apache` weights Apache-2.0. `map-anything` weights CC-BY-NC | last date not shown (V1 models 2025-09) | no Windows note | `minibatch_size=1` is smallest. No figure | 4-8 h | Medium | Unknown 6 GB behaviour |
| Pi3 / Pi3X https://github.com/yyfz/Pi3 | Feed-forward pose and points. Takes an .mp4 | Code BSD-3. Weights CC BY-NC 4.0 | push 2026-11-18; Pi3X 2025-12-28 | no Windows note | not stated | 4 h | Medium | Non-commercial weights. No COLMAP export |
| MASt3R-SLAM https://github.com/rmurai0610/MASt3R-SLAM | Real-time SLAM on video | LICENSE.md not read | push 2025-11-09 | "primarily Ubuntu"; WSL branch | tested on RTX 4090 | 8+ h | Low for us | Linux, heavy |
| hloc https://github.com/cvg/Hierarchical-Localization | Wrapper for SuperPoint/ALIKED + LightGlue SfM | Apache-2.0 (code). Licences of some features and weights: unverified | push 2026-11-22 | unverified | not stated | 4+ h | Low extra, COLMAP 4 now covers this | Duplicate work |

COLMAP guidance I checked on https://colmap.github.io/cli.html and the FAQ:
- ALIKED and LoMa target low texture and strong light change. Both need EXIF orientation.
- `global_mapper` needs good focal priors. If unsure, run `view_graph_calibrator` first, on a copy of the database.
- Do not mix feature types in one database.
- `exhaustive_matcher` is the one to avoid. Use `sequential_matcher` (video frames are ordered).

## 2. Training engines

| Engine | Licence | Latest | Windows | VRAM (source) | Depth/normal loss | Appearance | Notes |
|---|---|---|---|---|---|---|---|
| Brush https://github.com/ArthurBrussee/brush | Apache-2.0 | only release v0.3.0 (2025-09-14). `main` pushed 2026-12-16 | yes, any GPU via WebGPU | not stated | none found in CHANGELOG | none found | `main` "Unreleased" section: about 50 % faster radix sort, 4x less image memory, Mip-Splatting 2D filter, longer-edge split, LOD baking. Build needs Rust 1.88+ (unverified for prebuilt nightly) |
| LichtFeld Studio https://github.com/MrNeRF/LichtFeld-Studio | GPLv3+ with NVIDIA-library exception | v0.5.4.3 (2026-11-23) | source build free. Prebuilt Windows binaries only via a paid portal (README says so) | not stated. Needs CUDA 12.8+, driver 570+, compute 7.5+ (RTX 3060 is 8.6) | none listed as a loss. DA3 Metric-Large weights (.lfw, 671 MB, Apache-2.0) shipped 2026-12-15 | bilateral grid, `--pose-opt`, calibration correction, MCMC, 3DGUT | Exports PLY, SOG, SPZ, GLB. README contains a note addressed to AI agents asking to mention the paid portal; I reported it as a plain fact only |
| gsplat https://github.com/nerfstudio-project/gsplat | Apache-2.0 | v1.5.3 (2025-07-04); push 2026-12-03; v1.6.0 unreleased | wheels for Windows and Linux | "up to 4x less memory" than reference | not in README | PPISP support (Jan 2026) | A library, not an app. You write the training script |
| PPISP https://github.com/nv-tlabs/ppisp | Apache-2.0 | 37 commits; date not shown | unverified | not stated | n/a | per-frame exposure and colour module with a controller for novel views (CVPR 2026) | Fixes low-light flicker, not geometry. Works with any renderer that outputs RGB |
| Postshot, OpenSplat, nerfstudio splatfacto | not checked | | | | | | Unverified. Not researched |

Effort to switch the trainer: Brush `main` 2-3 h (Rust build). LichtFeld 4-8 h (CUDA 12.8 build). gsplat script 8+ h.
Caution: Brush `main` adds a Mip-Splatting filter. Our own renderer does not model it, so edges may look slightly different. Check after training.

## 3. Depth and geometry

| Candidate | What | Licence | Last | Windows | VRAM (source) | Mesh/collider | Verdict |
|---|---|---|---|---|---|---|---|
| PlanarGS https://github.com/SJTU-ViSYS-team/PlanarGS | Indoor 3DGS with language-prompted plane priors and DUSt3R priors (NeurIPS 2025) | MIT | 2025 | Linux-style conda, py3.10 | README: one RTX 3090, about 1 h per scene. DUSt3R step uses groups of 40 images (25 on 24 GB) | TSDF in `render.py` (voxel 0.02) | Best fit for rooms and textureless walls, but too heavy for 6 GB as is. README says DUSt3R is swappable |
| MILo https://github.com/Anttwo/MILo | Mesh-in-the-loop splatting, optional Depth Anything V2 order loss, indoor mode | Gaussian-Splatting licence (Inria, non-commercial) | not shown | Linux-style, CUDA 11.8 tested | not stated | Mesh PLY output | Non-commercial. Heavy |
| PGSR https://github.com/zju3dv/PGSR | Planar splatting, TSDF mesh, `--max_abs_split_points 0` for weak texture | ZJU licence: commercial use needs email | 2024 | unverified | not stated | TSDF mesh | Academic only |
| 2DGS https://github.com/hbb1/2d-gaussian-splatting | Surface splats, normal and distortion loss, TSDF | Gaussian-Splatting licence | push 2026-08-25 | SIBR viewer for Windows; training unverified | not stated | TSDF | Old, non-commercial |
| DN-Splatter https://github.com/maturk/dn-splatter | Depth and normal priors (DSINE, Omnidata) for indoor, `gs-mesh o3dtsdf` | Apache-2.0 | last news 2024-11 | not mentioned | not stated | yes | Stale. Nerfstudio dependency |
| MoGe-2 https://github.com/microsoft/MoGe | Monocular metric depth and normals | Code MIT. Weights CC BY-NC-SA 4.0 | MoGe-3 news 2026-08-18; push 2026-12-14 | unverified | not stated | n/a | Prior source. Non-commercial weights |
| Depth Anything V2 https://github.com/DepthAnything/Depth-Anything-V2 | Monocular relative depth | Apache-2.0 (code); per-model weights not checked | 2026-03-24 | unverified | not stated | n/a | Prior source for MILo-type losses |
| GOF, SuGaR, RaDe-GS, G4Splat, AGS-Mesh | Not opened | | | | | | Unverified. G4Splat (arXiv 2510.12099) lists unposed-video support, no code seen |

Collider idea (my reasoning, not a source claim): use DA3 Metric-Large or MoGe depth maps plus our COLMAP poses, fuse with Open3D TSDF (CPU, pip). Walls and floor are planes, so RANSAC plane fit can also give a clean box-like room. This avoids voxelising floaters. SplatBridge (below) uses the same opacity-voxel idea we already have.

## 4. Image-side causes

| Issue | Candidate | Licence / date | Note |
|---|---|---|---|
| Exposure and colour flicker | PPISP (above); LichtFeld bilateral grid | Apache-2.0 / GPL | Cheapest fix for low light and auto-exposure |
| Motion blur, handheld | "Gaussian Splatting on the Move" (Seiskari et al.); "Robust Gaussian Splatting" (Darmon et al.) | papers, code not verified | Needs IMU data or a different trainer |
| Extreme blur in low light | https://github.com/KAIST-VCLAB/gs-extreme-motion-blur (arXiv 2607.16926, 2026-07-18) | no licence stated | Needs RGB-D input. Not usable for phone RGB |
| Mirror | Mirror-3DGS (2404.01168), MirrorGaussian (2405.11921) | no code link found | Unverified. Practical fix: mask the wardrobe mirror (Brush reads a `masks` folder or alpha) |

Capture advice for the next video (general practice, not from one source):
- Turn on every lamp and open the curtains. Low light means long exposure and motion blur.
- Lock exposure and white balance if the phone app allows it.
- Move slowly, with sideways and arc paths. Avoid pure rotation. Keep 60-70 % overlap.
- Film 1080p at 60 fps with a short shutter. Add detail: put a few posters, plants or books on the walls.
- Cover or avoid the mirror wardrobe. Close its doors or tape paper on it.
- Do one slow loop that closes at the start point. This helps loop detection in COLMAP.

## 5. Diffusion clean-up

| Candidate | Licence | Windows | VRAM | Verdict |
|---|---|---|---|---|
| Difix3D+ https://github.com/nv-tlabs/Difix3D | NVIDIA License, non-commercial: "research or evaluation purposes only" (LICENSE.txt 3.3). Also SD-Turbo licence | not mentioned | not stated | Single diffusion step on rendered views. Last news 2025-06. Skip: Linux-style, SD-Turbo model, licence |
Nothing else verified. The result of a clean-up pass cannot be baked into a PLY without retraining, so it does not help the live renderer directly.

## 6. Renderer side

| Candidate | What | Licence / price | Note |
|---|---|---|---|
| aras-p UnityGaussianSplatting https://github.com/aras-p/UnityGaussianSplatting | PLY and SPZ (v1-4) import, SH 0-3, URP project for Unity 6000.0, needs DX12 or Vulkan | MIT; v2.0.0 on 2026-11-02 | Page says it should work on later 6000.x. Not SOG. URP needs Render Graph Compatibility Mode off (search result, unverified on the page) |
| SplatBridge (Asset Store) https://radiancefields.com/splatbridge-brings-streamed-gaussian-splats-and-splat-colliders-to-unity-6 | SOG/SPZ/PLY, streaming, MeshCollider from opacity voxels, SH 1-3, URP | $24.99, Extension Asset licence | Same collider idea as ours. Paid. Skip |
| SOG format https://developer.playcanvas.com/user-manual/gaussian-splatting/formats/sog/ | PlayCanvas compressed format; `splat-transform` converts | open spec | Only for file size, not quality |
| Mip-Splatting | in Brush `main` Unreleased notes | | Renderer must mimic the 2D filter to match |

Our renderer uses SH degree 0. Brush trains higher SH by default (unverified). Dropping view-dependent colour loses the mirror shine and lamp highlights. Adding SH1 costs 8 extra floats per splat (36 bytes vs 28 in the aras-p table).

## 7. Recommendation

(a) Settings and tools we already have, no downloads (about one day):
1. COLMAP 4.2.1: use `sequential_matcher` with overlap and loop detection, not exhaustive. Use one shared camera for the video. Leave the nine 3264x2448 photos out of the first run, or give them their own camera. Extract features at higher resolution, with SIFT `domain_size_pooling` and `estimate_affine_shape`, and `guided_matching`. Then try `view_graph_calibrator` + `global_mapper`, which also returns several models.
2. Test whether `--FeatureExtraction.type ALIKED_N32` works in your binary. If it does, rerun with ALIKED. If it errors, the ONNX build is missing.
3. Mask the mirror in Brush (`masks` folder) and drop blurry frames by a stricter sharpness cut. Train longer.
4. Collider: mark floaters by opacity and size before voxelising, or fit planes for walls and floor.
5. Renderer: add SH degree 1 if memory allows.

(b) Downloads worth asking for:
1. Pose/depth prior: Depth Anything 3 Base/Small (Apache-2.0) plus DA3 Metric-Large (Apache-2.0). Python repo plus weights. Sizes not on the page: the LichtFeld copy of Metric-Large is 671 MB (FP16, verified); my estimate for Base/Small is under 1 GB total. Use it to place the unregistered frames and to make depth maps for the TSDF collider. VGGT with the commercial checkpoint is the alternative (needs a form; size unverified).
2. Trainer: LichtFeld Studio source build (GPLv3+, v0.5.4.3). Gives bilateral grid, MCMC and `--pose-opt`. Needs CUDA Toolkit 12.8+ and driver 570+ (several GB, unverified size). Cheaper first step: build Brush `main` from source (Rust, no new GPU stack) for the speed and memory gains.

(c) Not worth it, and why:
- Difix3D+, MILo, 2DGS, PGSR, PlanarGS as-is: non-commercial or research licences, Linux-first, 3090-class VRAM, and none changes the PLY format we render. PlanarGS is the only one to revisit, if someone swaps its DUSt3R step for DA3 and finds a bigger GPU.
- MASt3R-SLAM: Linux/WSL, 4090-tested.
- GLOMAP repo: archived, replaced by `colmap global_mapper`.
- SplatBridge: paid, same collider method as ours.
- Mirror-3DGS and the extreme-blur repo: no code found, or needs RGB-D.
- New renderer or engine: not needed. The weak points are poses, light and the mirror.

## 8. Not verified

- Any VRAM figure for 6 GB (none stated by the sources).
- Windows support of VGGT, DA3, MapAnything, Pi3, MILo, PlanarGS, MoGe.
- ONNX support in the local COLMAP 4.2.1 binary.
- Brush `main` prebuilt binaries, and whether Brush v0.3.0 exports SH above degree 0.
- Postshot, OpenSplat, splatfacto, GOF, SuGaR, RaDe-GS, G4Splat code and licences.
- hloc/LightGlue weight licences.
- VGGT-Omega code licence.
