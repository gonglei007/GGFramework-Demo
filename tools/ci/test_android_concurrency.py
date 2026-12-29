import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from android_concurrency import profile


class ConcurrencyTests(unittest.TestCase):
    def observe(self, intervals):
        with TemporaryDirectory() as root:
            file = Path(root) / "backend.traceevents"
            events = [dict(name="C_Android_arm64", ph="X", ts=start, dur=duration)
                      for start, duration in intervals]
            file.write_text(",\n".join(map(json.dumps, events)) + "\n,", encoding="utf-8")
            return profile([file], 2)

    def test_touching_intervals_are_not_concurrent(self):
        stats = self.observe([(25, 2), (10, 15), (10, 17)])
        self.assertEqual((3, 2, True), (stats["jobs"], stats["peak"], stats["withinLimit"]))

    def test_overload(self):
        self.assertFalse(self.observe([(10, 20), (10, 2), (11, 3)])["withinLimit"])

    def test_missing_compilation_is_not_load(self):
        self.assertFalse(self.observe([])["withinLimit"])

    def test_malformed_duration(self):
        with self.assertRaises(ValueError):
            self.observe([(10, -1)])
