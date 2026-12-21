"""A fake Claude for the finishing pass (video2scene/finish.py): answers from a script, never calls anything.

`FakeClaude(colour=..., light=..., detail=..., camera=...)`: each value is a dict (sent as JSON), a string (sent as
is), a function (prompt, pictures) -> one of those, or an Exception (raised, like a failed call). It is the `ask` of finish.run and keeps every call it got.
"""
from __future__ import annotations

import json
import re
from pathlib import Path

import cv2
import numpy as np

from video2scene import shots  # the tests put the engine folder on sys.path first

def busiest(picture: Path) -> tuple[float, float]:
    """(x, y) of the densest spot of splats in a picture, as Claude would point at something; of equally dense spots, the
    one nearest the middle (blended dots cover whole walls, and the first full spot is the same corner in every view)."""
    image = cv2.imread(str(picture))
    mask = (np.abs(image.astype(int) - shots.GROUND).sum(2) > 30).astype(np.float32)  # not the empty ground
    density = cv2.boxFilter(mask, -1, (31, 31))
    h, w = density.shape
    yy, xx = np.mgrid[:h, :w]
    density -= 1e-4 * np.hypot(xx / w - .5, yy / h - .5)  # smaller than one pixel of the 31 x 31 box: breaks ties only
    density[:int(h * .1)], density[int(h * .9):], density[:, :int(w * .1)], density[:, int(w * .9):] = 0, 0, 0, 0  # not at the edge
    y, x = np.unravel_index(density.argmax(), density.shape)
    return round(x / image.shape[1], 3), round(y / image.shape[0], 3)


def two_points(prompt: str, pictures: list[Path]) -> dict:
    """Detail: one point on the busiest spot of the first and of the fourth picture."""
    return {"voice": "Marking what a trainee should look at.", "points": [
        dict(zip(("x", "y"), busiest(pictures[view - 1])), view=view, title=title, text=text)
        for view, title, text in ((1, "Back wall", "The wall at the end of the room. Keep it clear."),
                                  (4, "Side wall", "The wall on the side. Look for loose cables."))]}


GOOD = {
    "colour": {"voice": "Warming the walls a little and opening the exposure.", "gain_r": 1.1, "gain_b": 0.9, "exposure": 0.5, "saturation": 1.2},
    "light": {"voice": "Lifting the dark corners and the ceiling.", "shadow_lift": 0.2, "contrast": 1.1, "brightness": 0.05},
    "detail": two_points,
    "camera": {"voice": "Starting at the door and walking round.", "start": 1, "tour": [1, 3, 5], "titles": ["Door", "Middle", "Far end"]},
}


class FakeClaude:
    def __init__(self, **answers):
        self.answers = {**GOOD, **answers}
        self.calls: list[dict] = []

    def __call__(self, prompt: str, pictures: list[Path]) -> str:
        stage = re.match(r"STAGE: (\w+)", prompt).group(1)
        self.calls.append({"stage": stage, "prompt": prompt, "pictures": [p.name for p in pictures],
                           "sizes": [p.stat().st_size for p in pictures]})  # the files exist while Claude looks
        answer = self.answers[stage]
        if callable(answer):
            answer = answer(prompt, pictures)
        if isinstance(answer, Exception):
            raise answer
        return answer if isinstance(answer, str) else "Here is my answer:\n```json\n" + json.dumps(answer) + "\n```"

    @property
    def stages(self) -> list[str]:
        return [c["stage"] for c in self.calls]
