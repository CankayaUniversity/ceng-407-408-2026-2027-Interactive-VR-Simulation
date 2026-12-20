"""Finish with Claude (video2scene/finish.py) with a fake Claude. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_finish"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from tests.fake_claude import FakeClaude, busiest  # noqa: E402
from tests.test_video_frames import _make_video  # noqa: E402
from tests.test_video_pipeline import FAKE_TOOLS  # noqa: E402
from tools import check_project  # noqa: E402
from video2scene import finish, pipeline, shots, splat2project as s2p  # noqa: E402
from web import engine  # noqa: E402


class FinishTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory(prefix="vid-fin-")
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        self.video = self.root / "walk.avi"
        _make_video(self.video, 60)
        env = mock.patch.dict(os.environ, {"FAKE_STATE": str(self.root / "state")})
        env.start()
        self.addCleanup(env.stop)
        self.runs = 0

    def go(self, finish_=False, ask=None):
        """One build; returns (exit code, events, project folder)."""
        self.runs += 1
        events: list[dict] = []
        code = pipeline.run(self.video, "My room", events.append, tools=FAKE_TOOLS, jobs_dir=self.root / f"jobs{self.runs}",
                            projects_dir=self.root / f"projects{self.runs}", steps=5000, finish=finish_, ask=ask)
        return code, events, Path(events[-1]["studio_dir"]) if events[-1]["type"] == "result" else None

    @staticmethod
    def project(folder: Path) -> dict:
        return json.loads((folder / "project.json").read_text(encoding="utf-8"))

    @staticmethod
    def brightness(folder: Path) -> float:
        room = s2p.read_ply(folder / FinishTests.project(folder)["splatFile"])
        return float(finish.colours(room).mean())

    def setUpBase(self):
        _, _, self.base = self.go()
        self.base_json = self.project(self.base)

    def test_every_stage_is_applied(self):
        self.setUpBase()
        claude = FakeClaude()
        code, events, room = self.go(True, claude)
        self.assertEqual(code, 0)
        self.assertEqual(claude.stages, ["colour", "light", "detail", "camera"])
        self.assertTrue(all(all(size > 0 for size in c["sizes"]) for c in claude.calls))
        self.assertEqual(claude.calls[3]["pictures"], ["camera-sheet.jpg"])
        self.assertTrue(events[0]["finish"])
        shots_ = [e for e in events if e["type"] == "stage_shot"]
        self.assertEqual([e["stage"] for e in shots_], list(range(1, 10)))
        self.assertEqual([e["name"] for e in shots_][5:], ["Colour", "Light", "Detail", "Camera"])
        self.assertEqual(shots_[5]["voice"], "Warming the walls a little and opening the exposure.")
        self.assertEqual(shots_[4]["voice"], "")
        for e in shots_:
            self.assertTrue(Path(e["path"]).is_file(), e["path"])
        self.assertIn("exposure +0.5", shots_[5]["caption"])
        self.assertIn("warmer", shots_[5]["caption"])
        self.assertEqual(shots_[7]["caption"], "2 training points placed")
        self.assertEqual(shots_[8]["caption"], "Start view and a tour of 3 places")
        values = [e["value"] for e in events if e["type"] == "progress"]
        self.assertEqual(values, sorted(values))
        self.assertEqual(events[-1]["type"], "result")
        order = [(e["type"], e.get("stage")) for e in events if e["type"] in ("voice", "stage_shot")]
        self.assertEqual(order, [x for n in range(1, 10) for x in (("voice", None), ("stage_shot", n))])
        # colour and light changed the room file: new name, same checks as every room
        meta = self.project(room)
        self.assertNotEqual(meta["splatSha256"], self.base_json["splatSha256"])
        self.assertEqual(list((room / "assets").glob("*.ply")), [room / meta["splatFile"]])
        check_project.check(room)
        self.assertGreater(self.brightness(room), self.brightness(self.base))
        # points, tour and start view, in the form the app reads
        editor = meta["editor"]
        self.assertEqual([h["title"] for h in editor["hotspots"]], ["Back wall", "Side wall"])
        self.assertEqual([z["id"] for z in editor["zones"]], ["overview", "area-1", "area-2", "area-3"])
        self.assertEqual([z["title"] for z in editor["zones"]][1:], ["Door", "Middle", "Far end"])
        self.assertTrue(all(h["zoneId"] in {z["id"] for z in editor["zones"][1:]} for h in editor["hotspots"]))
        self.assertEqual(meta["overview"], editor["zones"][0]["camera"])
        self.assertNotEqual(meta["overview"], self.base_json["overview"])
        self.assertEqual(self.base_json["editor"]["hotspots"], [])

    def test_a_bad_answer_skips_only_its_stage(self):
        self.setUpBase()
        bad = {"gain_r": 3, "gain_b": 1, "exposure": 0, "saturation": 1}  # outside 0.8 to 1.25
        claude = FakeClaude(colour=bad, light="I could not decide.", detail={"points": []})
        code, events, room = self.go(True, claude)
        self.assertEqual(code, 0)
        self.assertEqual(claude.stages, ["colour", "light", "detail", "camera"])
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_shot"], [1, 2, 3, 4, 5, 9])
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_skip"], [6, 7, 8])
        texts = [e["text"] for e in events if e["type"] == "log" and e["tag"] == "CLAUDE"]
        self.assertEqual(len(texts), 3)
        self.assertTrue(texts[0].startswith("Colour skipped: gain_r must be a number from 0.8 to 1.25"), texts[0])
        self.assertTrue(texts[1].startswith("Light skipped"), texts[1])
        self.assertTrue(texts[2].startswith("Detail skipped: points must be a list of 1 to 8"), texts[2])
        meta = self.project(room)
        self.assertEqual(meta["splatSha256"], self.base_json["splatSha256"])
        self.assertEqual(meta["editor"]["hotspots"], [])
        self.assertEqual(len(meta["editor"]["zones"]), 4)
        check_project.check(room)

    def test_a_failed_call_leaves_the_room_as_built(self):
        self.setUpBase()
        claude = FakeClaude(colour=finish.ClaudeError("Claude could not be reached (ConnectionError)."))
        code, events, room = self.go(True, claude)
        self.assertEqual(code, 0)
        self.assertEqual(claude.stages, ["colour"])  # the rest is not tried
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_shot"], [1, 2, 3, 4, 5])
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_skip"], [6, 7, 8, 9])
        self.assertTrue(any("skipped, and so is the rest" in e.get("text", "") for e in events if e["type"] == "log"))
        self.assertEqual(self.project(room), self.base_json | {"id": self.project(room)["id"], "environmentId": self.project(room)["environmentId"],
                                                               "editor": self.project(room)["editor"]})
        self.assertEqual(self.project(room)["splatSha256"], self.base_json["splatSha256"])
        self.assertEqual(self.project(room)["editor"]["zones"], [])
        self.assertEqual(events[-1]["type"], "result")

    def test_not_ticked_asks_nothing(self):
        claude = FakeClaude()
        code, events, room = self.go(False, claude)
        self.assertEqual((code, claude.calls), (0, []))
        self.assertFalse(events[0]["finish"])
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_shot"], [1, 2, 3, 4, 5])
        self.assertEqual(self.project(room)["editor"]["zones"], [])

    def test_answers_that_change_nothing_save_nothing(self):
        self.setUpBase()
        same = FakeClaude(colour={"gain_r": 1, "gain_b": 1, "exposure": 0, "saturation": 1},
                          light={"shadow_lift": 0, "contrast": 1, "brightness": 0})
        _, events, room = self.go(True, same)
        self.assertEqual(self.project(room)["splatSha256"], self.base_json["splatSha256"])
        self.assertEqual([e["stage"] for e in events if e["type"] == "stage_shot"][5:7], [6, 7])

    def test_points_that_cannot_be_placed_or_crowd_each_other_are_dropped(self):
        def points(prompt, pictures):
            x, y = busiest(pictures[0])
            return {"points": [{"view": 1, "x": x, "y": y, "title": "A", "text": "a"}, {"view": 1, "x": x, "y": y, "title": "Same place", "text": "b"},
                               {"view": 2, "x": 0.0, "y": 0.0, "title": "Corner", "text": "c"}]}
        _, events, room = self.go(True, FakeClaude(detail=points))
        self.assertEqual([h["title"] for h in self.project(room)["editor"]["hotspots"]], ["A"])
        dropped = [e["text"] for e in events if e["type"] == "log" and "dropped" in e.get("text", "")]
        self.assertEqual(len(dropped), 2)
        self.assertEqual([e["caption"] for e in events if e.get("stage") == 8], ["1 training point placed"])

    def test_every_range_is_checked(self):
        point = {"view": 1, "x": 0.5, "y": 0.5, "title": "T", "text": "t"}
        for stage, answer in (("colour", {"gain_r": 1, "gain_b": 1, "exposure": "1", "saturation": 1}),
                              ("light", {"shadow_lift": 0, "contrast": 1, "brightness": 0.5}),
                              ("detail", {"points": [dict(point, view=9)]}), ("detail", {"points": [dict(point, x=1.5)]}),
                              ("detail", {"points": [dict(point, title="x" * 61)]}), ("detail", {"points": ["a"]}),
                              ("camera", {"start": 1, "tour": [1], "titles": ["a"]}), ("camera", {"start": 1, "tour": [1, 1], "titles": ["a", "b"]}),
                              ("camera", {"start": 1, "tour": [1, 2], "titles": ["a"]}), ("camera", {"start": 0, "tour": [1, 2], "titles": ["a", "b"]})):
            with self.subTest(stage=stage, answer=answer):
                _, events, room = self.go(True, FakeClaude(**{stage: answer}))
                self.assertEqual(sum(1 for e in events if e["type"] == "log" and e.get("text", "").lower().startswith(stage + " skipped")), 1)
                self.assertEqual(len([e for e in events if e["type"] == "stage_shot"]), 8)

    def test_the_service_lets_the_user_off_when_not_signed_in(self):
        sent: list[dict] = []
        args = mock.Mock(mode="video", video=str(self.video), title="x", finish=True)
        with mock.patch.object(engine, "send", sent.append), mock.patch("video2scene.pipeline.run", return_value=0) as run:
            with mock.patch("web.atelier.signed_in", return_value=(False, "not-logged-in")):
                engine.run(args)
            self.assertFalse(run.call_args.kwargs["finish"])
            self.assertIn("not signed in", sent[0]["text"])
            with mock.patch("web.atelier.signed_in", return_value=(True, "claude.ai")):
                engine.run(args)
            self.assertTrue(run.call_args.kwargs["finish"])
            args.finish = False
            with mock.patch("web.atelier.signed_in") as asked:
                engine.run(args)
            asked.assert_not_called()
            self.assertFalse(run.call_args.kwargs["finish"])


class HelperTests(unittest.TestCase):
    def test_parse_reads_json_in_a_fence_and_refuses_the_rest(self):
        self.assertEqual(finish.parse('Sure:\n```json\n{"a": 1}\n```'), {"a": 1})
        for bad in ("", "no json here", "[1, 2]", "{broken"):
            with self.assertRaises(ValueError):
                finish.parse(bad)

    def test_numbers_are_checked(self):
        self.assertEqual(finish.number({"v": 1}, "v", 0, 2), 1.0)
        for value in (3, -1, "1", None, True, float("nan")):
            with self.assertRaises(ValueError):
                finish.number({"v": value}, "v", 0, 2)
        with self.assertRaises(ValueError):
            finish.number({}, "v", 0, 2)

    def test_grade_and_relight(self):
        import numpy as np
        grey = np.full((3, 3), 0.5)
        self.assertTrue(np.allclose(finish.grade(grey, 1, 1, 0, 1), grey))
        self.assertGreater(finish.grade(grey, 1, 1, 1, 1).mean(), 0.5)
        warm = finish.grade(grey, 1.2, 0.8, 0, 1)[0]
        self.assertTrue(warm[0] > warm[1] > warm[2])
        self.assertTrue(np.allclose(finish.grade(grey, 1, 1, 0, 0.6), grey))  # grey has no colour to lose
        dark = np.full((1, 3), 0.1)
        self.assertGreater(finish.relight(dark, 0.3, 1, 0)[0, 0], 0.3)
        self.assertTrue(np.allclose(finish.relight(grey, 0, 1, 0), grey))

    def test_a_camera_sees_what_is_in_front_of_it(self):
        import numpy as np
        cam = finish.render_cam(finish.pose([0, 1.6, 0], [0, 0, 1]))
        ahead, behind = np.array([0, 1.35, 3.0]), np.array([0, 1.35, -3.0])
        self.assertGreater((cam["R"] @ ahead + cam["t"])[2], 0)
        self.assertLess((cam["R"] @ behind + cam["t"])[2], 0)
        right = cam["R"] @ np.array([1.0, 1.35, 3.0]) + cam["t"]  # +x is on the camera's left when it looks along +z
        self.assertLess(right[0], 0)

    def test_the_real_ask_runs_claude_code_with_pictures_and_maps_failures(self):
        work = Path(tempfile.mkdtemp(prefix="vid-ask-"))
        self.addCleanup(lambda: __import__("shutil").rmtree(work, ignore_errors=True))
        done = subprocess.CompletedProcess([], 0, stdout=json.dumps({"is_error": False, "result": '{"a": 1}'}), stderr="")
        with mock.patch("web.atelier.claude_exe", return_value="claude"), mock.patch("subprocess.run", return_value=done) as run:
            self.assertEqual(finish.claude_ask(work)("STAGE: colour\nhi", [work / "colour-1.jpg"]), '{"a": 1}')
        args = run.call_args.args[0]
        self.assertEqual(args[:2], ["claude", "-p"])
        self.assertIn("colour-1.jpg", args[2])
        self.assertEqual(args[args.index("--allowedTools") + 1], "Read")  # reading pictures is all it may do
        self.assertEqual(run.call_args.kwargs["cwd"], work)
        for broken in (subprocess.CompletedProcess([], 1, stdout='{"is_error": true, "result": "Not logged in"}', stderr=""),
                       subprocess.CompletedProcess([], 0, stdout="not json", stderr="")):
            with mock.patch("web.atelier.claude_exe", return_value="claude"), mock.patch("subprocess.run", return_value=broken):
                with self.assertRaises(finish.ClaudeError):
                    finish.claude_ask(work)("STAGE: colour", [])
        with mock.patch("web.atelier.claude_exe", return_value=None):
            with self.assertRaises(finish.ClaudeError):
                finish.claude_ask(work)("STAGE: colour", [])


if __name__ == "__main__":
    unittest.main()
