from copy import deepcopy
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from candidate_probe import NOTE, REVIEWER, SOURCES, STEPS, digest, pixels, png, prepare, validate


class CandidateEvidence(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        prepare(self.root)
        self.run = "a" * 32
        self.report = dict(run=self.run, folderGuid="b" * 32, unity="6000.7.0f1", cleaned=True, samples=[])
        prefix = f"assets/candidateprobe_{self.run}/"
        imported = live = ""
        # Minimal byte fixtures exercise the offline validator. Only Unity builds real bundles.
        for i, (stage, key, source, version, state, signed, leak, result) in enumerate(STEPS):
            names, pixel_hash = [], ""
            if i in (1, 7, 8, 9):
                names = [prefix + "skill.png"]
                if i == 7:
                    names.insert(0, prefix + "review.txt")
                pixel_hash = digest(pixels(key))
                imported = digest(png(key))
                if i < 9:
                    raw = b"UnityFS" + stage.encode() + (NOTE if i == 7 else b"")
                    (self.root / stage).mkdir()
                    (self.root / stage / "skill.bundle").write_bytes(raw)
                    if i != 7:
                        (self.root / "skill.bundle").write_bytes(raw)
                        live = digest(raw)
            self.report["samples"].append(dict(
                stage=stage, content=digest(png(key)), origin=digest(SOURCES[source].encode()),
                reviewContent=digest(png(version)), reviewOrigin=digest(SOURCES[version].encode()),
                reviewer=signed, state=state, guid="c"*32 if i else "", imported=imported,
                result=result, entries=names, live=live, pixels=pixel_hash))
        self.previous = deepcopy(dict(self.report, cleaned=False, samples=self.report["samples"][:-1]))

    def verify(self, report):
        validate(report, self.root, self.run, self.previous)

    def test_independent_inputs_and_clean_reopen(self):
        requests = [json.loads(line) for line in (self.root / "produce.jsonl").read_text().splitlines()]
        self.assertEqual(requests[2]["approvedImage"], digest(png("a")))
        self.assertNotEqual(requests[2]["approvedImage"], digest(png("b")))
        self.assertNotEqual(requests[3]["source"], requests[3]["approvedSource"])
        validate(self.previous, self.root, self.run)
        self.verify(self.report)

    def test_counts_do_not_prove_approval_or_isolation(self):
        for index, change in ((0, dict(imported=digest(png("a")))), (2, dict(result="published")),
                              (3, dict(origin=digest(SOURCES["a"].encode()))), (4, dict(result="approved")),
                              (5, dict(reviewer=True)), (6, dict(state="approved")), (7, dict(entries=[])),
                              (7, dict(live="d"*64)), (8, dict(pixels=digest(pixels("a")))),
                              (9, dict(guid="f"*32)), (9, dict(reviewerName=REVIEWER))):
            bad = deepcopy(self.report)
            bad["samples"][index].update(change)
            with self.subTest(index=index), self.assertRaises(ValueError):
                validate(dict(bad, cleaned=False, samples=bad["samples"][:-1]), self.root, self.run)
                self.verify(bad)

    def test_disk_checks_do_not_trust_trace(self):
        target = self.root / "skill.bundle"
        original = target.read_bytes()
        target.write_bytes(original + NOTE)
        with self.assertRaises(ValueError):
            self.verify(self.report)
        target.write_bytes(original)
        (self.root / "leak/skill.bundle").write_bytes(original)
        with self.assertRaises(ValueError):
            self.verify(self.report)

    def test_restart_cannot_replace_history(self):
        self.previous["samples"][1]["live"] = "0"*64
        with self.assertRaises(ValueError):
            self.verify(self.report)
