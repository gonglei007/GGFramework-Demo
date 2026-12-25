from copy import deepcopy
import unittest

from verify_performance import p95, validate


def rooms():
    return [dict(round=r, variant=v, objects=512, quads=512 if v == "A" else 128,
                 sliceMs=[1] * (1 if v == "A" else 8), loadMs=3, readyMs=15, unloadMs=2,
                 uploadBytes=8389400, textureBytes=4194992, retainedBytes=4194992 if v == "A" else 0,
                 textureAfterExit=int(v == "A"), liveAfterCleanup=0, litPixels=131072,
                 pixels="c" * 32, renderMs=[.12] * 100, draws=[512 if v == "A" else 128] * 100)
            for r in range(4) for v in ("AB" if r % 2 == 0 else "BA")]


def sample():
    blocks = []
    for scene in ("pool", "ui", "effects", "grid"):
        for round_id in range(4):
            for variant in ("AB" if round_id % 2 == 0 else "BA"):
                base = variant == "A"
                blocks.append(dict(
                    scenario=scene, round=round_id, variant=variant, liveAfterUnload=0,
                    work=38400 if scene == "grid" else 12800,
                    dirty=(12800 if base else 1600) if scene == "ui" else 0,
                    created=12800 if base and scene == "pool" else 0,
                    loads=12800 if base and scene == "effects" else 0,
                    prepareMs=3, cpuMs=[1.0] * 100, intervalMs=[2.5] * 100, allocated=[0] * 100, frameGc=[128] * 100,
                    draws=[384 if base else 1] * 100, pixels="b" * 32, litPixels=98304,
                    loadCallMs=.1, loadReadyMs=.2))
    return dict(revision="a" * 40, unity="6000.7.0f1", backend="Windows x64 Mono Development",
                os="Microsoft Windows", cpu="CPU", gpu="GPU", driver="Direct3D 11",
                width=1280, height=720, threadProbe=0, frameProbe=65536, warmup=16, frames=100, vSync=0, targetFps=-1,
                startedUtc="2026-12-23T00:00:00Z", finishedUtc="2026-12-23T00:01:00Z", blocks=blocks, transitions=rooms())


class PlayerPerformanceTests(unittest.TestCase):
    def test_full_pairs(self):
        data = sample()
        self.assertEqual(len(validate(data, data["revision"])), 8)
        self.assertEqual(p95(range(1, 101)), 95)
        with self.assertRaises(ValueError):
            validate(data, "f" * 40)

    def test_transition_regressions(self):
        for i, key, value in ((0, "round", 3), (1, "variant", "A"), (2, "objects", 64),
                              (1, "sliceMs", [1]), (0, "readyMs", 3), (0, "loadMs", float("nan")),
                              (0, "unloadMs", 0), (0, "renderMs", [1]), (1, "quads", 512),
                              (1, "draws", [512] * 100), (2, "pixels", "e" * 32), (4, "litPixels", 0),
                              (2, "uploadBytes", 0), (0, "retainedBytes", 1), (0, "textureBytes", 0), (1, "retainedBytes", 4096),
                              (3, "textureAfterExit", False), (7, "liveAfterCleanup", 1)):
            data = sample()
            data["transitions"][i][key] = value
            with self.subTest(i=i, key=key), self.assertRaises(ValueError):
                validate(data, data["revision"])

    def test_invalid_block(self):
        for i, key, value in ((0, "round", 99), (1, "created", 12800), (8, "dirty", 0),
                              (16, "loadReadyMs", .01), (17, "loads", 1), (2, "work", 0),
                              (2, "liveAfterUnload", 1), (5, "intervalMs", [0] * 100),
                              (1, "cpuMs", [float("nan")] * 100), (2, "allocated", [-1] * 100),
                              (26, "draws", [0] * 100), (25, "draws", [384] * 100),
                              (25, "pixels", "c" * 32), (24, "litPixels", 0)):
            data = sample()
            data["blocks"][i][key] = value
            with self.subTest(i=i, key=key), self.assertRaises(ValueError):
                validate(data, data["revision"])

    def test_wrong_environment_or_truncation(self):
        original = sample()
        for key, value in (("transitions", rooms()[:-1]), ("driver", "Null"), ("width", 800), ("vSync", 1),
                           ("blocks", original["blocks"][:-1]), ("warmup", 0), ("frameProbe", 0)):
            data = deepcopy(original)
            data[key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(data, data["revision"])
