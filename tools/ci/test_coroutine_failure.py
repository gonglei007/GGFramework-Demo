import json
from pathlib import Path
import tempfile
import unittest

from coroutine_failure import summarize


class CoroutineDiagnostics(unittest.TestCase):
    def test_only_status_numbers_hashes_and_known_markers(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "public").mkdir()
            (root / "private").mkdir()
            stage = dict(name="player-smoke", exitCode=1, timedOut=False)
            (root / "public/failure.json").write_text(json.dumps(dict(error="sensitive", stages=[stage])))
            (root / "private/player-smoke-0.txt").write_text(
                "PASS: DownloadSystem\nFAIL: Release protected login 3 sensitive")
            summary = summarize(root)
            self.assertNotIn("sensitive", json.dumps(summary))
            self.assertEqual(1, summary["stages"][0]["exitCode"])
            self.assertEqual(1, summary["player-smoke"]["passed"])
            self.assertEqual(["Release protected login"], summary["player-smoke"]["markers"])

    def test_failure_before_report(self):
        with tempfile.TemporaryDirectory() as tmp:
            self.assertEqual([], summarize(tmp)["stages"])
