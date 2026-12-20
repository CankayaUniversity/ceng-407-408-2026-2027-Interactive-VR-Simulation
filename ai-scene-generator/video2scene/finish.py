"""Finishes a captured room with Claude: colour, light, training points, a start view and a short camera tour.

Claude sees only pictures of the finished room (shots.cloud, rendered from places on the walk), never the video. It
answers each stage with one JSON object; every number is range-checked. A bad answer skips that stage (a log line),
a failed call (offline, not signed in, limit reached) skips the rest, and the room stays as it was built.
Colour and Light change the splats' own colours (f_dc, SH degree 0), so the room file gets a new sha256 name.
`ask(prompt, pictures) -> str` is the one place that talks to Claude; tests pass a fake.
"""
from __future__ import annotations

import json
import subprocess
from pathlib import Path

import cv2
import numpy as np

from . import shots, splat2project as s2p

LANGUAGE = "Turkish"  # training points and tour stops are content for the trainees, like the photo scenes' texts
NAMES = ("Colour", "Light", "Detail", "Camera")
VOICES = ("Looking at the room to judge its colours.", "Checking where the room is too dark.",
          "Looking for things worth a training point.", "Choosing where the trainee starts and where the tour goes.")
FOV, EYE_LOW, EYE_HIGH, TILT = 68, 1.2, 1.8, 0.12
MAX_POINTS, MAX_STOPS, MIN_APART = 8, 6, 0.35  # training points, tour stops, metres between two points
TIMEOUT = 600
SEES = -1.0  # opacity logit: a splat that counts as a surface for placing a point (alpha 0.27 and up)
ASK = ("You are finishing a room that was captured with a phone video and rebuilt from it. You get pictures of the "
       "room, rendered from places on the walk. They look rough (dots, no sharp edges): judge colour, light and what "
       "is in the room, not sharpness. Read every picture file first. Answer with ONE JSON object and nothing else. "
       f"Write titles and texts in natural, correct {LANGUAGE}. `voice` is one plain English sentence in the present tense, at most 120 characters, that says what "
       "you do to THIS room (name concrete things); never mention AI, code or pictures.\n")


class ClaudeError(Exception):
    """The call to Claude failed (not signed in, offline, limit reached, timeout); the answer is not the problem."""


def claude_ask(work: Path):
    """The real `ask`: Claude Code, headless, with the subscription login. It reads the pictures in `work` itself."""
    def ask(prompt: str, pictures: list[Path]) -> str:
        from web import atelier  # the engine's Claude Code helpers; imported late because video2scene runs without web in tests
        exe = atelier.claude_exe()
        if not exe:
            raise ClaudeError("Claude Code was not found.")
        text = prompt + "\nPicture files (use the Read tool): " + ", ".join(p.name for p in pictures)
        args = [exe, "-p", text, "--output-format", "json", "--setting-sources", "project", "--strict-mcp-config",
                "--permission-mode", "dontAsk", "--allowedTools", "Read", "--max-turns", "8"]
        try:
            run = subprocess.run(args, cwd=work, env=atelier._clean_env(), stdin=subprocess.DEVNULL, capture_output=True,
                                 text=True, encoding="utf-8", errors="replace", timeout=TIMEOUT,
                                 creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            data = json.loads(run.stdout)
        except (OSError, subprocess.TimeoutExpired, ValueError) as exc:
            raise ClaudeError(f"Claude could not be reached ({type(exc).__name__}).") from exc
        if run.returncode or data.get("is_error"):
            raise ClaudeError(str(data.get("result") or "Claude stopped")[:200])
        return str(data.get("result", ""))
    return ask


# ------------------------------------------------------------------ answers
def parse(text: str) -> dict:
    """The JSON object in Claude's reply (it may wrap it in a code fence). ValueError when there is none."""
    start, end = text.find("{"), text.rfind("}")
    data = json.loads(text[start:end + 1]) if 0 <= start < end else None
    if not isinstance(data, dict):
        raise ValueError("no JSON object in the answer")
    return data


def number(data: dict, key: str, low: float, high: float) -> float:
    value = data.get(key)
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not low <= value <= high:
        raise ValueError(f"{key} must be a number from {low} to {high}")
    return float(value)


def text(value, longest: int) -> str:
    if not isinstance(value, str) or not value.strip() or len(value.strip()) > longest:
        raise ValueError(f"a text of 1 to {longest} characters is needed")
    return value.strip()


def voice(data: dict, fallback: str) -> str:
    value = data.get("voice")
    return value.strip()[:160] if isinstance(value, str) and value.strip() else fallback


def index(value, count: int) -> int:
    if isinstance(value, bool) or not isinstance(value, int) or not 1 <= value <= count:
        raise ValueError(f"a picture number from 1 to {count} is needed")
    return value


# ------------------------------------------------------------------ colours
def colours(splats: dict) -> np.ndarray:
    return np.clip(0.5 + shots.SH0 * np.stack([splats[f"f_dc_{i}"] for i in range(3)], 1), 0, 1)


def put_colours(splats: dict, rgb: np.ndarray) -> None:
    for i in range(3):
        splats[f"f_dc_{i}"] = ((np.clip(rgb[:, i], 0, 1) - 0.5) / shots.SH0).astype(splats[f"f_dc_{i}"].dtype)


def grade(rgb: np.ndarray, gain_r: float, gain_b: float, stops: float, saturation: float) -> np.ndarray:
    """White balance (gains on red and blue), exposure in stops and colour strength, in linear light."""
    lin = rgb ** 2.2 * np.array([gain_r, 1.0, gain_b]) * 2.0 ** stops
    grey = (lin @ np.array([0.2126, 0.7152, 0.0722]))[:, None]
    return np.clip(grey + (lin - grey) * saturation, 0, 1) ** (1 / 2.2)


def relight(rgb: np.ndarray, lift: float, contrast: float, brightness: float) -> np.ndarray:
    """Lifts the darks most (`lift`), then contrast around mid grey, then brightness."""
    return np.clip(((rgb + lift * (1 - rgb) ** 2) - 0.5) * contrast + 0.5 + brightness, 0, 1)


# ------------------------------------------------------------------ views
def pose(pos, look) -> dict:
    """The app's camera pose (start view, tour stop): standing height, looking along the walk and a little down."""
    y = float(np.clip(pos[1], EYE_LOW, EYE_HIGH))
    return {"position": [round(float(pos[0]), 3), y, round(float(pos[2]), 3)],
            "target": [round(float(pos[0] + 2 * look[0]), 3), round(y - 0.25, 3), round(float(pos[2] + 2 * look[2]), 3)],
            "fovDegrees": FOV}


def render_cam(at: dict) -> dict:
    """The renderer's camera (shots.cloud) for a pose."""
    eye, target = np.array(at["position"]), np.array(at["target"])
    fwd = (target - eye) / np.linalg.norm(target - eye)
    right = np.cross([0, -1, 0], fwd)
    right /= np.linalg.norm(right)
    rot = np.stack([right, np.cross(fwd, right), fwd])
    return {"R": rot, "t": -rot @ eye, "f": (shots.W / 2) / np.tan(np.radians(FOV / 2)), "w": shots.W, "h": shots.H}


def places(info: dict, tidy: dict, count: int) -> list[dict]:
    """Up to `count` poses spread over the walk, only where a person can stand (inside the tidy part of the room)."""
    walk = info["walk"]
    lo, hi = np.quantile(np.stack([tidy["x"], tidy["z"]], 1), [0.02, 0.98], axis=0)
    found = []
    for k in sorted(set(np.linspace(0, len(walk) - 1, count).round().astype(int))):
        pos, look = walk[k]
        flat = np.array([look[0], 0, look[2]])
        if np.linalg.norm(flat) < 0.3 or not (lo[0] < pos[0] < hi[0] and lo[1] < pos[2] < hi[1]):
            continue
        found.append(pose(pos, flat / np.linalg.norm(flat)))
    return found


def contact(pictures: list[Path], path: Path, cols: int = 4) -> Path:
    """All pictures in one numbered sheet (a cheaper look for Claude when it only has to pick places)."""
    tiles = []
    for n, file in enumerate(pictures, 1):
        tile = cv2.resize(cv2.imread(str(file)), (480, 300), interpolation=cv2.INTER_AREA)
        cv2.putText(tile, str(n), (14, 48), cv2.FONT_HERSHEY_SIMPLEX, 1.6, (0, 0, 0), 6, cv2.LINE_AA)
        cv2.putText(tile, str(n), (14, 48), cv2.FONT_HERSHEY_SIMPLEX, 1.6, (255, 255, 255), 2, cv2.LINE_AA)
        tiles.append(tile)
    tiles += [np.zeros_like(tiles[0])] * (-len(tiles) % cols)
    return shots._save(np.vstack([np.hstack(tiles[r:r + cols]) for r in range(0, len(tiles), cols)]), path)


# ------------------------------------------------------------------ the pass
class Finish:
    def __init__(self, splats: dict, info: dict, room: Path, work: Path, ask, begin, done, log, skip=None):
        self.splats, self.info, self.room, self.work = splats, info, Path(room), Path(work)
        self.ask, self.begin, self.done, self.log = ask, begin, done, log
        self.skip = skip or (lambda n: None)
        self.tidy = {k: v[info["tidy_mask"]] for k, v in splats.items()}
        self.points: list[dict] = []
        self.work.mkdir(parents=True, exist_ok=True)

    def run(self) -> None:
        """Four stages (numbers 6 to 9 for the app). A stage that cannot be done is skipped, never raised."""
        for n, (name, step) in enumerate(zip(NAMES, (self.colour, self.light, self.detail, self.camera)), 6):
            self.begin(n)
            try:
                step(n)
            except ClaudeError as exc:
                self.log(f"{name} skipped, and so is the rest: {exc}", "CLAUDE")
                for m in range(n, 6 + len(NAMES)):
                    self.skip(m)
                return
            except Exception as exc:  # noqa: BLE001  (a bad answer or a failed write: the room stays as it is)
                self.log(f"{name} skipped: {str(exc) or type(exc).__name__}", "CLAUDE")
                self.skip(n)

    def render(self, name: str, places_: list[dict]) -> tuple[list[Path], list[dict]]:
        cams = [render_cam(p) for p in places_]
        return [shots.cloud(self.splats, self.work / f"{name}-{i}.jpg", cam) for i, cam in enumerate(cams, 1)], cams

    def views(self, count: int) -> list[dict]:
        found = places(self.info, self.tidy, count)
        if not found:
            raise ValueError("the walk has no place to look from")
        return found

    def answer(self, name: str, ask: str, pictures: list[Path]) -> dict:
        return parse(self.ask(f"STAGE: {name.lower()}\n{ASK}{ask}", pictures))

    def regrade(self, n: int, name: str, ask: str, apply) -> None:
        """Renders four views and asks. `apply(data)` checks the numbers and returns (new colours or None, caption).
        The colours go into the splats and the saved room; the stage shows the first view again with them."""
        pictures, cams = self.render(name.lower(), self.views(4))
        data = self.answer(name, ask, pictures)
        said = voice(data, VOICES[n - 6])
        change, caption = apply(data)
        old = {k: self.splats[k].copy() for k in ("f_dc_0", "f_dc_1", "f_dc_2")}
        try:
            if change is not None:
                put_colours(self.splats, change)
                self.save_room()
        except Exception:
            self.splats.update(old)
            raise
        self.done(n, shots.cloud(self.splats, self.work / f"{name.lower()}-after.jpg", cams[0]), caption, said)

    def colour(self, n: int) -> None:
        def apply(data):
            r, b, ev, sat = (number(data, "gain_r", .8, 1.25), number(data, "gain_b", .8, 1.25),
                             number(data, "exposure", -1.5, 1.5), number(data, "saturation", .6, 1.5))
            tone = "warmer" if r / b > 1.03 else "cooler" if r / b < .97 else "neutral"
            return (None if (r, b, ev, sat) == (1, 1, 0, 1) else grade(colours(self.splats), r, b, ev, sat),
                    f"Colour: {tone}, exposure {ev:+.1f}, colour strength {sat:.2f}")
        self.regrade(n, "Colour", "Judge the colour of the room. Fields: voice; gain_r and gain_b (0.8 to 1.25; above 1 adds red "
                     "or blue, 1 leaves it; walls that should be white must look white); exposure (-1.5 to 1.5 stops, 0 leaves "
                     "it); saturation (0.6 to 1.5, 1 leaves it).", apply)

    def light(self, n: int) -> None:
        def apply(data):
            lift, contrast, bright = (number(data, "shadow_lift", 0, .35), number(data, "contrast", .8, 1.3),
                                      number(data, "brightness", -.15, .15))
            return (None if (lift, contrast, bright) == (0, 1, 0) else relight(colours(self.splats), lift, contrast, bright),
                    f"Light: darks lifted {lift:.2f}, contrast {contrast:.2f}, brightness {bright:+.2f}")
        self.regrade(n, "Light", "Judge the light. Dark corners and the ceiling must read, bright spots must not burn out. "
                     "Fields: voice; shadow_lift (0 to 0.35, brightens the darks most); contrast (0.8 to 1.3, 1 leaves it); "
                     "brightness (-0.15 to 0.15, 0 leaves it).", apply)

    # -------------------------------------------------------------- points and camera
    def project(self, cam: dict):
        """(pixel x, pixel y, depth) of every splat that counts as a surface and is in front of `cam`."""
        keep = np.flatnonzero(self.splats["opacity"] > SEES)
        xyz = np.stack([self.splats[k][keep] for k in "xyz"], 1).astype(np.float64) @ cam["R"].T + cam["t"]
        ahead = xyz[:, 2] > 0.05
        xyz = xyz[ahead]
        return xyz[:, 0] / xyz[:, 2] * cam["f"] + cam["w"] / 2, xyz[:, 1] / xyz[:, 2] * cam["f"] + cam["h"] / 2, xyz[:, 2]

    def place(self, cam: dict, x: float, y: float) -> list[float] | None:
        """The room point that a picture position shows: the near surface of the splats around that spot."""
        px, py, depth = self.project(cam)
        u, v = x * cam["w"], y * cam["h"]
        for radius in (6, 12, 24):  # a sparse spot needs a wider look
            near = depth[(abs(px - u) < radius) & (abs(py - v) < radius)]
            if len(near) >= 5:
                break
        else:
            return None
        z = float(np.percentile(near, 20))
        eye = np.array([(u - cam["w"] / 2) / cam["f"] * z, (v - cam["h"] / 2) / cam["f"] * z, z])
        return [round(float(c), 3) for c in cam["R"].T @ (eye - cam["t"])]

    def detail(self, n: int) -> None:
        views = self.views(6)
        pictures, cams = self.render("detail", views)
        data = self.answer("Detail", f"Find up to {MAX_POINTS} things in the room that are worth a training point (equipment, "
                           "exits, hazards, places where people work or wait). Fields: voice; points, a list of objects with "
                           f"view (picture number 1 to {len(pictures)}), x and y (0 to 1, where the thing is in that picture; "
                           "0,0 is the top left), title (at most 60 characters) and text (1 or 2 sentences, at most 300 "
                           "characters: what it is and one practical safety or usage point).", pictures)
        said = voice(data, VOICES[2])
        asked = data.get("points")
        if not isinstance(asked, list) or not 1 <= len(asked) <= MAX_POINTS or not all(isinstance(p, dict) for p in asked):
            raise ValueError(f"points must be a list of 1 to {MAX_POINTS} objects")
        checked = [(index(p.get("view"), len(pictures)), number(p, "x", 0, 1),
                    number(p, "y", 0, 1), text(p.get("title"), 60), text(p.get("text"), 300)) for p in asked]
        placed, shown = [], {}
        for view, x, y, title, body in checked:
            where = self.place(cams[view - 1], x, y)
            if where is None or any(np.linalg.norm(np.array(where) - np.array(p["position"])) < MIN_APART for p in placed):
                self.log(f"Training point '{title}' dropped: nothing to place it on, or too close to another.", "CLAUDE")
                continue
            placed.append({"id": f"hotspot-{len(placed) + 1}", "title": title, "description": body, "position": where})
            shown.setdefault(view, []).append((x, y, len(placed)))
        if not placed:
            raise ValueError("no training point could be placed")
        self.edit(lambda project: project["editor"].update(hotspots=placed))
        self.points = placed
        best = max(shown, key=lambda k: len(shown[k]))
        image = cv2.imread(str(pictures[best - 1]))
        for x, y, k in shown[best]:
            centre = (round(x * image.shape[1]), round(y * image.shape[0]))
            cv2.circle(image, centre, 13, shots.GROUND, -1, cv2.LINE_AA)
            cv2.circle(image, centre, 13, shots.ACCENT, 3, cv2.LINE_AA)
            cv2.putText(image, str(k), (centre[0] - 6, centre[1] + 6), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1, cv2.LINE_AA)
        self.done(n, shots._save(image, self.work / "detail-points.jpg"), f"{len(placed)} training point{'s' * (len(placed) != 1)} placed", said)

    def camera(self, n: int) -> None:
        views = self.views(8)
        if len(views) < 2:
            raise ValueError("the walk has too few places for a tour")
        pictures, _ = self.render("camera", views)
        sheet = contact(pictures, self.work / "camera-sheet.jpg")
        named = "; ".join(p["title"] for p in self.points) or "none yet"
        data = self.answer("Camera", f"The picture is a sheet of {len(views)} numbered views from places on the walk. Choose where "
                           f"a trainee starts and a short tour. Training points already in the room: {named}. Fields: voice; "
                           f"start (view number 1 to {len(views)}: the view that shows the room best); tour (a list of 2 to "
                           f"{min(MAX_STOPS, len(views))} different view numbers, in the order of the tour, covering the room) and "
                           "titles (a list of the same length: a short name for each stop, at most 60 characters).", [sheet])
        said = voice(data, VOICES[3])
        start = index(data.get("start"), len(views))
        tour, names = data.get("tour"), data.get("titles")
        if not isinstance(tour, list) or not 2 <= len(tour) <= min(MAX_STOPS, len(views)) or not isinstance(names, list) or len(names) != len(tour):
            raise ValueError("tour and titles must be lists of the same length, 2 or more")
        tour = [index(k, len(views)) for k in tour]
        if len(set(tour)) != len(tour):
            raise ValueError("the tour visits a view twice")
        names = [text(t, 60) for t in names]
        env = json.loads((self.room / "project.json").read_text(encoding="utf-8"))["environmentId"]
        zones = [{"id": "overview", "title": "Overview", "environmentId": env, "order": 0, "calibration": "reviewed", "camera": views[start - 1]}]
        zones += [{"id": f"area-{i}", "title": title, "environmentId": env, "parentZoneId": "overview", "order": i, "calibration": "reviewed",
                   "camera": views[k - 1]} for i, (k, title) in enumerate(zip(tour, names), 1)]
        hotspots = [dict(p, zoneId=min(zones[1:], key=lambda z: np.hypot(z["camera"]["position"][0] - p["position"][0],
                                                                         z["camera"]["position"][2] - p["position"][2]))["id"])
                    for p in self.points]

        def apply(project):
            project["overview"] = views[start - 1]
            project["editor"].update(zones=zones, hotspots=hotspots or project["editor"]["hotspots"])
        self.edit(apply)
        self.done(n, pictures[start - 1], f"Start view and a tour of {len(tour)} places", said)

    # -------------------------------------------------------------- files
    def edit(self, change) -> None:
        """Changes project.json in one step (the old file stays whole until the new one is complete)."""
        path = self.room / "project.json"
        project = json.loads(path.read_text(encoding="utf-8"))
        change(project)
        tmp = path.with_suffix(".tmp")
        tmp.write_text(json.dumps(project, ensure_ascii=False, indent=2), encoding="utf-8")
        tmp.replace(path)

    def save_room(self) -> None:
        """Writes the room file under its new sha256 name, points project.json at it, then removes the old one."""
        assets, old = self.room / "assets", []
        tmp = assets / "_tmp.ply"
        s2p.write_ply(tmp, self.splats)
        sha = s2p.sha256(tmp)
        tmp.replace(assets / f"{sha}.ply")

        def change(project):
            old.append(project["splatFile"])
            project.update(splatFile=f"assets/{sha}.ply", splatSha256=sha)
        self.edit(change)
        if old[0] != f"assets/{sha}.ply":
            (self.room / old[0]).unlink(missing_ok=True)


def run(splats: dict, info: dict, room: Path, work: Path, ask, begin, done, log, skip=None) -> None:
    """`begin(n)` and `done(n, picture, caption, voice)` report stages 6 to 9, `skip(n)` a stage that was not done;
    `log(text, tag)` the rest."""
    Finish(splats, info, room, work, ask, begin, done, log, skip).run()
