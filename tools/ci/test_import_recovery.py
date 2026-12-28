from copy import deepcopy
import unittest

from import_recovery import validate


class ImportTest(unittest.TestCase):
    def setUp(self):
        self.run_id = "a"*32
        self.trace = dict(run=self.run_id, unity="6000.7.0f1", folderGuid="f"*32,
                          writes=2, restores=1, rejectedWidth=8, rejectedHeight=4, cleaned=True, samples=[])
        for i, name in enumerate(("original", "rejected", "replaced", "restored", "reopened", "published")):
            green = i in (2, 5)
            self.trace["samples"].append(dict(stage=name, guid="b"*32, sha256=("1" if green else "0")*64,
                                              pixel="00FF00FF" if green else "FF0000FF", linked=True, width=4, height=4))

    def test_both_sessions(self):
        validate(self.trace, self.run_id, True)
        first = dict(self.trace, writes=1, cleaned=False, samples=self.trace["samples"][:4])
        validate(first, self.run_id, False)
        with self.assertRaises(ValueError):
            validate(first, self.run_id, True)

    def test_faults(self):
        for field, value in dict(writes=1, restores=True, rejectedWidth=4, rejectedHeight=8, cleaned=False,
                                 run="c"*32, unity="other", folderGuid="b"*32).items():
            with self.subTest(field=field), self.assertRaises(ValueError):
                validate(dict(self.trace, **{field: value}), self.run_id, True)

    def test_inconsistent_observation(self):
        for i in range(6):
            for field, value in dict(stage="wrong", linked=1, width=8, pixel="wrong", guid="c"*32, sha256="d"*64).items():
                data = deepcopy(self.trace)
                data["samples"][i][field] = value
                with self.subTest(i=i, field=field), self.assertRaises(ValueError):
                    validate(data, self.run_id, True)
