from copy import deepcopy
import unittest

from scopes import validate


class ScopeTest(unittest.TestCase):
    def setUp(self):
        self.run_id = "e"*32
        rows = [dict(stage=stage, listeners=alive, objects=alive, left=1, right=right, next=new, displayed=label)
                for stage, alive, right, new, label in [
                    ("open", 2, 1, 0, "fire/flame"), ("close", 1, 2, 0, ""),
                    ("replace", 1, 2, 1, "fire/flame"), ("stop", 0, 2, 1, "")]]
        trial = dict(first="memory", second="file", firstResult="fire/flame", secondResult="fire/flame",
                     memoryReads=2, fileReads=2, rejected=2, ignored=3, errors=0, releases=3, samples=rows,
                     isolated=True, replaced=True, invalidated=True, stopped=True, order="left,right,guard,left,module")
        other = dict(deepcopy(trial), first="file", second="memory", errors=1)
        self.trace = dict(run=self.run_id, unity="6000.7.0f1", graphics="Direct3D11", trials=[trial, other])

    def test_complete_pair(self):
        validate(self.trace, self.run_id)
        with self.assertRaises(ValueError):
            validate({**self.trace, "trials": self.trace["trials"][:1]}, self.run_id)

    def test_isolation_and_cleanup(self):
        for key, value in dict(first="memory", second="file", secondResult="other", memoryReads=0, fileReads=1,
                               rejected=1, ignored=0, errors=False, releases=4, isolated=1, replaced=False,
                               invalidated=False, stopped=False, order="module").items():
            trace = deepcopy(self.trace)
            trace["trials"][1][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(trace, self.run_id)

    def test_checkpoint(self):
        for i in range(4):
            for key in ("stage", "listeners", "objects", "left", "right", "next", "displayed"):
                trace = deepcopy(self.trace)
                trace["trials"][0]["samples"][i][key] = None
                with self.subTest(stage=i, key=key), self.assertRaises(ValueError):
                    validate(trace, self.run_id)
