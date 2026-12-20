"""COLMAP sparse reconstruction pipeline for sequential walk-through frames.

Builds sequential + keyframe match pairs and runs feature extraction (with retry on crash), pair matching, focal length
calibration, global SfM mapping, placement verification, and image undistortion.
"""
from __future__ import annotations

import time
from pathlib import Path

from . import colmapio, tools as tool_runner
from .tools import Tools, VideoError

_OFFSETS = (1, 2, 3, 4, 5, 6, 7, 8, 12, 16, 24, 32, 48, 64)
_IMAGE_EXTS = {".jpg", ".jpeg", ".png"}
_LOW_PLACED = "Film again: slower, brighter, every wall from two places."


def pairs(names: list[str], key_every: int = 7) -> list[tuple[str, str]]:
    """Return sorted unique image pairs combining local temporal offsets and all keyframe pairs."""
    n = len(names)
    idx_pairs: set[tuple[int, int]] = set()
    for i in range(n):
        for d in _OFFSETS:
            if i + d < n:
                idx_pairs.add((i, i + d))
    keys = range(0, n, key_every)
    for idx_a, a in enumerate(keys):
        for b in keys[idx_a + 1:]:
            idx_pairs.add((a, b))
    return sorted((names[a], names[b]) for a, b in idx_pairs)


def _step_error(step: str, log_path: Path) -> VideoError:
    tail = tool_runner.last_line(log_path)
    msg = f"COLMAP stopped in the step '{step}'. Details: {log_path}"
    return VideoError(f"{msg}\n{tail}" if tail else msg)


def run(tools: Tools, frames_dir: Path, work: Path, on_progress, log) -> dict:
    """Run COLMAP feature extraction, matching, global mapping, and undistortion."""
    work.mkdir(parents=True, exist_ok=True)
    env = {"QT_PLUGIN_PATH": tools.colmap_plugins} if tools.colmap_plugins else None
    names = sorted(p.name for p in frames_dir.iterdir() if p.is_file() and p.suffix.lower() in _IMAGE_EXTS)
    total = len(names)
    db = work / "db.db"

    # 1. Feature extraction (retry up to 3 attempts total if COLMAP crashes mid-run).
    on_progress(0.0)
    log(f"COLMAP feature_extractor on {total} frames.")
    feat_log = work / "feature_extractor.log"
    feat_cmd = tools.colmap + [
        "feature_extractor",
        "--database_path", str(db),
        "--image_path", str(frames_dir),
        "--ImageReader.single_camera", "1",
        "--ImageReader.camera_model", "OPENCV",
        "--FeatureExtraction.max_image_size", "1440",
        "--SiftExtraction.max_num_features", "6000",
    ]
    rc = 1
    for attempt in range(3):
        rc = tool_runner.run(feat_cmd, feat_log, env=env)
        if rc == 0:
            break
        log(f"COLMAP feature_extractor exited with {rc} (attempt {attempt + 1}/3).")
    if rc != 0:
        raise _step_error("feature_extractor", feat_log)
    on_progress(0.08)

    # 2. Pair matching.
    on_progress(0.08)
    pair_list = pairs(names)
    pairs_path = work / "pairs.txt"
    pairs_path.write_text("".join(f"{a} {b}\n" for a, b in pair_list), encoding="utf-8")
    log(f"COLMAP matches_importer ({len(pair_list)} pairs).")
    match_log = work / "matches_importer.log"
    match_cmd = tools.colmap + [
        "matches_importer",
        "--database_path", str(db),
        "--match_list_path", str(pairs_path),
        "--match_type", "pairs",
        "--FeatureMatching.guided_matching", "1",
    ]
    if tool_runner.run(match_cmd, match_log, env=env) != 0:
        raise _step_error("matches_importer", match_log)
    on_progress(0.18)

    # 3. Focal length. The phone video has no EXIF, so the database holds a guessed focal length (1.2 x width) that is
    # far too long; the global mapper starts from it. Estimate the focal length from the matches first. A failure
    # here only leaves the guess in place.
    calib_log = work / "view_graph_calibrator.log"
    if tool_runner.run(tools.colmap + ["view_graph_calibrator", "--database_path", str(db)], calib_log, env=env) != 0:
        log("COLMAP view_graph_calibrator failed; the guessed focal length stays.")

    # 4. Global mapper.
    on_progress(0.18)
    sparse = work / "sparse"
    sparse.mkdir(parents=True, exist_ok=True)
    log("COLMAP global_mapper started.")
    map_log = work / "global_mapper.log"
    t0 = time.monotonic()

    def map_tick() -> None:
        on_progress(0.18 + 0.78 * min(1.0, (time.monotonic() - t0) / 380.0))

    map_cmd = tools.colmap + [
        "global_mapper",
        "--database_path", str(db),
        "--image_path", str(frames_dir),
        "--output_path", str(sparse),
    ]
    if tool_runner.run(map_cmd, map_log, env=env, tick=map_tick, every=5.0) != 0:
        raise _step_error("global_mapper", map_log)
    on_progress(0.96)

    models = [
        (colmapio.count_images(d / "images.bin"), d)
        for d in sorted(sparse.iterdir())
        if d.is_dir() and (d / "images.bin").is_file()
    ]
    if not models:
        raise VideoError(f"The camera path could not be found. {_LOW_PLACED}")
    placed, best = max(models, key=lambda item: item[0])

    # 5. Placement ratio check.
    if total == 0 or placed / total < 0.70:
        pct = round(100 * placed / total) if total else 0
        raise VideoError(f"Only {pct} % of the video could be placed. {_LOW_PLACED}")
    log(f"COLMAP placed {placed}/{total} frames in {best.name}.")

    # 6. Image undistortion.
    on_progress(0.96)
    dataset = work / "dataset"
    undist_log = work / "image_undistorter.log"
    undist_cmd = tools.colmap + [
        "image_undistorter",
        "--image_path", str(frames_dir),
        "--input_path", str(best),
        "--output_path", str(dataset),
        "--output_type", "COLMAP",
        "--max_image_size", "1440",
    ]
    if tool_runner.run(undist_cmd, undist_log, env=env) != 0:
        raise _step_error("image_undistorter", undist_log)
    on_progress(1.0)

    return {"model": best, "dataset": dataset, "placed": placed, "total": total}
