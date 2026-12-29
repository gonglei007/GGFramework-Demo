from copy import deepcopy
import unittest

from rename_probe import validate


class RenameTest(unittest.TestCase):
    def setUp(self):
        self.data = dict(unity="6000.7.0f1", run="1"*32, folderGuid="2"*32, prefabGuid="3"*32,
                         left="4"*32, right="5"*32, reserved="6"*32, cleaned=True,
                         steps="A>T0 B>T1 T0>B B>T0 T1>B T0>A A>T0 B>T1 T0>B T1>A".split(), samples=[])
        for stage, first, second, moves in [
                ("initial", "A", "B", 0), ("duplicate", "A", "B", 0), ("occupied", "A", "B", 0),
                ("partial", "B", "T1", 3), ("restored", "A", "B", 6), ("recovered", "A", "B", 6),
                ("swapped", "B", "A", 10), ("reopened", "B", "A", 10)]:
            self.data["samples"].append(dict(stage=stage, first=first+".mat", second=second+".mat", moves=moves,
                                             slot0="4"*32, slot1="5"*32, occupied="6"*32))

    def test_fresh_processes(self):
        data = self.data
        first = dict(data, samples=data["samples"][:5], steps=data["steps"][:6], cleaned=False)
        second = dict(data, samples=data["samples"][:7], cleaned=False)
        validate(first, data["run"], "fault")
        validate(second, data["run"], "retry", first)
        validate(data, data["run"], "verify", second)
        with self.assertRaises(ValueError):
            validate(data, data["run"], "verify", dict(second, prefabGuid="9"*32))

    def test_invalid_trace(self):
        data = self.data
        for key, value in dict(steps=data["steps"][1:], cleaned=1, left=data["right"], unity="other",
                               samples=data["samples"][:-1], run="0"*32).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(dict(data, **{key: value}), data["run"], "verify")

    def test_observation(self):
        for i, key, value in [(1, "moves", False), (2, "moves", 1), (2, "occupied", "9"*32),
                              (3, "second", "B.mat"), (4, "first", "T0.mat"), (5, "stage", "initial"),
                              (6, "first", "A.mat"), (7, "slot0", "5"*32), (7, "slot1", "")]:
            bad = deepcopy(self.data)
            bad["samples"][i][key] = value
            with self.subTest(i=i, key=key), self.assertRaises(ValueError):
                validate(bad, bad["run"], "verify")
