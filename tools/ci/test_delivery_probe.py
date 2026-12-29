from copy import deepcopy
from hashlib import sha256
import unittest

from delivery_probe import validate


def hash_text(text):
    return sha256(text.encode()).hexdigest()


def example():
    data = dict(run="a"*32, folderGuid="b"*32, unity="6000.7.0f1", cleaned=True, stamps=[], samples=[])
    names = "A.prefab B.prefab C.prefab A.mat B.mat C.mat Shared.png Solo.png Draft.png".split()
    for i, name in enumerate(names, 1):
        data["stamps"].append(dict(name=name, guid=str(i)*32, source=hash_text(name), meta=hash_text(name+".meta")))
    versions = list(range(9))
    for stage, index, changes, decision in [
            ("baseline", None, "ABC", "accepted"), ("outside", 8, "", "review"),
            ("private", 3, "A", "review"), ("shared", 6, "AB", "review"),
            ("settings", 6, "AB", "review"), ("omitted", None, "", "missing"),
            ("misbound", 4, "B", "binding"), ("fixed", None, "B", "accepted"),
            ("reopened", None, "", "review")]:
        if index is not None:
            stamp = data["stamps"][versions[index]].copy()
            stamp["meta" if stage == "settings" else "source"] = hash_text(stage)
            versions[index] = len(data["stamps"])
            data["stamps"].append(stamp)
        if stage == "fixed":
            versions[4] = 4
        row = dict(stage=stage, changed=changes, verdict=decision, versions=versions.copy(),
                   missing="Shared.png" if stage == "omitted" else "", paths=[], slots=[], fingerprints=[],
                   pixel="FF0000FF" if versions[6] == 6 else "00FF00FF")
        for i in range(3):
            tex = 7 if i == 2 or (i == 1 and stage == "misbound") else 6
            deps = [data["stamps"][versions[j]] for j in (i+3, i, tex)]
            row["paths"].append(",".join(x["name"] for x in deps))
            row["slots"].append(deps[-1]["guid"])
            row["fingerprints"].append(hash_text("\n".join("|".join(x.values()) for x in deps)))
        if decision == "accepted":
            live = hash_text("\n".join(row["fingerprints"]))
        row["live"] = live
        data["samples"].append(row)
    return data


class DeliveryTests(unittest.TestCase):
    def setUp(self):
        self.data = example()

    def test_two_processes(self):
        data = self.data
        first = dict(data, samples=data["samples"][:-1], cleaned=False)
        validate(first, data["run"], "produce")
        validate(data, data["run"], "verify", first)
        with self.assertRaises(ValueError):
            validate(data, data["run"], "verify", dict(first, folderGuid="c"*32))

    def test_reject_false_delivery(self):
        for i, key, value in [(1, "changed", "C"), (2, "changed", "AB"), (3, "changed", "A"),
                              (4, "pixel", "FF0000FF"), (5, "missing", ""), (5, "live", "bad"),
                              (6, "verdict", "accepted"), (6, "slots", [""]*3),
                              (7, "paths", ["A.prefab"]*3), (8, "fingerprints", [""]*3)]:
            data = deepcopy(self.data)
            data["samples"][i][key] = value
            with self.subTest(i=i, key=key), self.assertRaises(ValueError):
                validate(data, data["run"], "verify")

    def test_reject_bad_stamp_or_index(self):
        for key, value in [("guid", "b"*32), ("source", "none"), ("meta", "bad"), ("name", "missing")]:
            data = deepcopy(self.data)
            data["stamps"][0][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate(data, data["run"], "verify")
        for value in (-1, False, 1000):
            self.data["samples"][2]["versions"][0] = value
            with self.subTest(value=value), self.assertRaises(ValueError):
                validate(self.data, self.data["run"], "verify")
