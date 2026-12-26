"""Synthetic traces for the gate only. No Player evidence is generated here."""
import math
import unittest

from pursuit import validate


def sample():
    rows = []
    for cycle, sign in enumerate((1, -1), 1):
        start = len(rows)

        def point(phase, x, z=0):
            target = 0 if phase in ("lost", "idle") else 2 if phase in ("reacquired", "return", "arrived") else 1
            moving = phase not in ("lost", "idle", "carve", "arrived")
            goal = 6 if target == 1 else -6
            rows.append(dict(round=cycle, tick=len(rows)-start+1, phase=phase, target=target,
                             active=moving, stopped=not moving, bound=True, x=x*sign, z=z,
                             blocked=phase in ("carve", "detour", "around", "lost"),
                             corners=4 if phase == "detour" else 2 if moving else 0,
                             length=12 if phase == "detour" else math.hypot(x-goal, z) if moving else 0,
                             goalX=goal*sign if moving else 0))

        def walk(phase, a, b):
            n = math.ceil(math.dist(a, b)/.2)
            for i in range(1, n+1):
                point(phase, *(u+(v-u)*i/n for u, v in zip(a, b)))

        point("direct", -6)
        walk("approach", (-6, 0), (-4, 0))
        point("carve", -4)
        point("detour", -4)
        walk("around", (-4, 0), (-2, 3))
        walk("around", (-2, 3), (2, 3))
        walk("around", (2, 3), (4.5, 1))
        point("lost", 4.5, 1)
        for _ in range(12):
            point("idle", 4.5, 1)
        point("reacquired", 4.5, 1)
        walk("return", (4.5, 1), (-5.85, 0))
        point("arrived", -5.85)
    return dict(run="a"*32, unity="6000.7.0f1", graphics="Direct3D11", cleanups=2, samples=rows)


class Pursuit(unittest.TestCase):
    def test_mirrored(self):
        validate(sample(), "a"*32)

    def test_broken_transitions(self):
        for phase, field, bad in [
                ("approach", "x", 0), ("carve", "blocked", False), ("detour", "corners", 2),
                ("around", "bound", False), ("lost", "active", True), ("idle", "x", -4.4),
                ("idle", "target", 1), ("reacquired", "goalX", -6), ("return", "length", float("nan")),
                ("arrived", "stopped", False)]:
            with self.subTest(phase=phase, field=field), self.assertRaises(ValueError):
                data = sample()
                next(r for r in data["samples"] if r["round"] == 2 and r["phase"] == phase)[field] = bad
                validate(data, "a"*32)

    def test_slow_drift_within_single_step_tolerance(self):
        data = sample()
        idle = [r for r in data["samples"] if r["round"] == 1 and r["phase"] == "idle"]
        for i, row in enumerate(idle):
            row["x"] += min(i, len(idle)-1-i)*.001
        with self.assertRaisesRegex(ValueError, "idle drift"):
            validate(data, "a"*32)

    def test_incomplete(self):
        for key, value in [("run", "b"*32), ("cleanups", 1), ("samples", sample()["samples"][:-1])]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(dict(sample(), **{key: value}), "a"*32)
