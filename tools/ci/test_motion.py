"""Analytic fixtures for the gate. Only the separate Player job records actual samples."""
import unittest
from motion import validate


def fixture():
    rows = []
    for cycle in (1, 2):
        arm = 4
        for t in range(1, 61):
            hit = 1.85 if 13 <= t <= 23 else 1.9 if 27 <= t <= 31 else -1
            arm = hit - .1 if hit > 0 else min(4, arm + .2)
            x = min(2, t * .1) - min(.8, max(0, t - 30) * .1)
            rows.append(dict(round=cycle, tick=t, x=x, cameraX=x, side=21 <= t <= 30,
                             ray=hit == 1.85, hit=hit, arm=arm, red=0, blue=round(6635 / arm**2),
                             rawBlue=0 if hit == 1.85 else 260 if hit == 1.9 else 396,
                             rawRed=9216 if hit == 1.85 else 3900 if hit == 1.9 else 0))
    return dict(unity="6000.7.0f1", run="a" * 32, graphics="Direct3D11", cleanups=2, samples=rows)


class ProbeTests(unittest.TestCase):
    def test_script(self):
        validate(fixture(), "a" * 32)

    def test_spawn_overlap_even_if_camera_follows_and_final_pose_recovers(self):
        # First observations from both rounds of failed Unity job 160452017523.
        for index, x in ((0, 0.0), (60, 0.62)):
            with self.subTest(index=index), self.assertRaises(ValueError):
                sample = fixture()
                sample["samples"][index].update(x=x, cameraX=x, side=True)
                validate(sample, "a" * 32)

    def test_corrupt_frame(self):
        for tick, key, bad in [(1, "x", 0), (8, "cameraX", .7), (22, "side", False), (22, "x", 2.3),
                               (13, "rawBlue", 99), (14, "red", 5), (17, "blue", 0), (25, "arm", 4),
                               (27, "ray", True), (28, "hit", -1), (30, "rawRed", 0), (31, "side", True),
                               (33, "arm", 1.8), (100, "cameraX", 2), (120, "arm", 3.9)]:
            with self.subTest(tick=tick, key=key), self.assertRaises(ValueError):
                sample = fixture()
                sample["samples"][tick - 1][key] = bad
                validate(sample, "a" * 32)

    def test_missing_round_or_cleanup(self):
        for key, bad in (("cleanups", 1), ("samples", fixture()["samples"][:60]),
                         ("graphics", "Null"), ("run", "0" * 32)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(dict(fixture(), **{key: bad}), "a" * 32)
