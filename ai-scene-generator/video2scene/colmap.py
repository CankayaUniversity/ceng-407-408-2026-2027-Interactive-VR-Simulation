"""COLMAP sparse reconstruction pipeline for sequential walk-through frames.

Builds sequential + keyframe match pairs and runs feature extraction (with retry on crash), pair matching, focal length
calibration, global SfM mapping, placement verification, and image undistortion.
"""
from __future__ import annotations

import re
import time
from pathlib import Path

import numpy as np

from . import colmapio, tools as tool_runner
from .tools import Tools, VideoError, PathError

_OFFSETS = (1, 2, 3, 4, 5, 6, 7, 8, 12, 16, 24, 32, 48, 64)
_MANY = 600  # frames; above this fewer pairs per frame and fewer tracks, or the camera search needs too much memory
_TRAIN = 400  # frames the room is built from; the rest only helped to find the path
_IMAGE_EXTS = {".jpg", ".jpeg", ".png"}
_PART = 150  # placed frames that are enough for a room of the part of the walk they show
_LOW_PLACED = "Film again: slower, brighter, every wall from two places."


def pairs(names: list[str], key_every: int | None = None) -> list[tuple[str, str]]:
    """Return sorted unique image pairs combining local temporal offsets and all keyframe pairs."""
    n = len(names)
    key_every = key_every or (20 if n > _MANY else 7)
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


def steady(images: dict[int, dict]) -> list[str]:
    """Names of the frames that lie on one unbroken walk, from the longest stretch without a jump outwards.

    A fast turn or a second place that looks the same can throw a part of the walk to a wrong spot. The room would be built
    twice, bent, so frames a person cannot have reached in that time are left out."""
    names, at = colmapio.centres(images)
    number = [int(re.sub(r"\D", "", Path(name).stem) or k) for k, name in enumerate(names)]
    size = np.quantile(np.linalg.norm(at - np.median(at, axis=0), axis=1), 0.75)
    steps = np.linalg.norm(np.diff(at, axis=0), axis=1)
    jump = max(0.15 * size, 8 * float(np.median(steps))) if len(steps) else 0.0
    pace = max(0.01, 3 * float(np.median(steps)) / size) if len(steps) else 0.0  # sizes a person moves per frame, at most
    cuts = np.flatnonzero(steps > jump) + 1
    walk = max(np.split(np.arange(len(at)), cuts), key=len)
    keep = set(walk.tolist())
    for way, last in ((1, walk[-1]), (-1, walk[0])):
        k = last + way
        while 0 <= k < len(at):
            if np.linalg.norm(at[k] - at[last]) <= max(jump, size * min(0.15 + pace * abs(number[k] - number[last]), 0.5)):
                keep.add(int(k))
                last = k
            k += way
    return [names[k] for k in sorted(keep)]


def run(tools: Tools, frames_dir: Path, work: Path, on_progress, log, part: bool = False) -> dict:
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
    if total > _MANY:
        map_cmd += ["--GlobalMapper.track_required_tracks_per_view", "300", "--GlobalMapper.min_num_matches", "30"]
    if tool_runner.run(map_cmd, map_log, env=env, tick=map_tick, every=5.0) != 0:
        raise _step_error("global_mapper", map_log)
    on_progress(0.96)

    models = [
        (colmapio.count_images(d / "images.bin"), d)
        for d in sorted(sparse.iterdir())
        if d.is_dir() and (d / "images.bin").is_file()
    ]
    if not models:
        raise PathError(f"The camera path could not be found. {_LOW_PLACED}")
    placed, best = max(models, key=lambda item: item[0])

    # 5. Leave out the parts of the walk that jumped to a wrong spot, then check how much is left.
    images = colmapio.read_images(best / "images.bin")
    inside = steady(images)
    if len(inside) < placed:
        log(f"{placed - len(inside)} of {placed} placed frames jump away from the walk and are left out.")
    placed = len(inside)
    if (total == 0 or placed / total < 0.70) and not (part and placed >= _PART):
        pct = round(100 * placed / total) if total else 0
        raise PathError(f"Only {pct} % of the video could be placed. {_LOW_PLACED}")
    log(f"COLMAP placed {placed}/{total} frames in {best.name}.")

    # 6. Image undistortion, of an even part of the frames when there are many: the room does not get better from more.
    on_progress(0.96)
    source = best
    step = -(-placed // _TRAIN) if placed > _MANY else 1
    used = set(inside[::step])
    drop_names = sorted(im["name"] for im in images.values() if im["name"] not in used)
    if drop_names:
        drop = work / "not_for_training.txt"
        drop.write_text("".join(f"{name}\n" for name in drop_names), encoding="utf-8")
        source = work / "training"
        source.mkdir(exist_ok=True)
        thin_log = work / "image_deleter.log"
        if tool_runner.run(tools.colmap + ["image_deleter", "--input_path", str(best), "--output_path", str(source),
                                           "--image_names_path", str(drop)], thin_log, env=env) != 0:
            raise _step_error("image_deleter", thin_log)
        log(f"The room is built from {len(used)} of the {placed} placed frames.")
    dataset = work / "dataset"
    undist_log = work / "image_undistorter.log"
    undist_cmd = tools.colmap + [
        "image_undistorter",
        "--image_path", str(frames_dir),
        "--input_path", str(source),
        "--output_path", str(dataset),
        "--output_type", "COLMAP",
        "--max_image_size", "1440",
    ]
    if tool_runner.run(undist_cmd, undist_log, env=env) != 0:
        raise _step_error("image_undistorter", undist_log)
    on_progress(1.0)

    return {"model": best, "dataset": dataset, "placed": placed, "total": total}
