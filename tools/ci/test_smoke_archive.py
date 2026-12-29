import hashlib
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from smoke_archive import capture, verify


class SmokeArchiveTests(unittest.TestCase):
    def test_interrupted_player_and_tampering(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            logs = root / "private"
            logs.mkdir()
            dest = root / "public/coroutine-failure.json"
            store = root / "keep"
            (logs / "player-smoke.log").write_bytes(
                b"[PlayerSmoke] phase=auth checks=135 elapsedMs=55000\nsecret\n"
                b"[PlayerSmoke] phase=secret checks=5 elapsedMs=45\n")
            for i in range(2):
                capture(root, dest, "a"*40, store, {})
                manifest = json.loads(dest.read_bytes())
                self.assertEqual(i, manifest["passed"])
                self.assertEqual([dict(phase="auth", checks=135, elapsedMs=55000)], manifest["timeline"])
                self.assertNotIn("secret", dest.read_text())
                self.assertEqual(hashlib.sha256(dest.read_bytes()).hexdigest(),
                                 dest.with_suffix(".json.sha256").read_text().strip())
                (logs / "player-smoke-0.txt").write_bytes(b"FAILURE\nPASS: one\nFAIL: secret")
            archives = list(store.rglob("failure.zip"))
            self.assertEqual(2, len(archives))
            for path in archives:
                checksum = path.with_suffix(".zip.sha256").read_text().strip()
                verify(path, checksum)
                with zipfile.ZipFile(path, "a") as z:
                    z.writestr("unexpected", b"secret")
                with self.assertRaisesRegex(ValueError, "SHA-256"):
                    verify(path, checksum)
                with self.assertRaisesRegex(ValueError, "Unexpected"):
                    verify(path, hashlib.sha256(path.read_bytes()).hexdigest())

    def test_refuse_public_log_store(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaisesRegex(ValueError, "Private"):
                capture(root, root/"public/coroutine-failure.json", "b"*40, root/"public/logs", {})
