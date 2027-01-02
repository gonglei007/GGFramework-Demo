"""Verify reproducible preview archives and the isolated matrix's Git dependencies."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


class PreviewArchiveTests(unittest.TestCase):
    def test_matrix_mounts_hybrid_from_same_commit_or_matching_tag(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            script = root / "tools/runtime-matrix/setup.py"
            script.parent.mkdir(parents=True)
            shutil.copyfile(Path(__file__).resolve().parents[1] / "runtime-matrix/setup.py", script)
            (script.parent / "Rules").mkdir()
            demo = root / "unity_project"
            (demo / "ProjectSettings").mkdir(parents=True)
            (demo / "ProjectSettings/ProjectVersion.txt").touch()
            (demo / "Packages").mkdir()
            packages = {}
            for name in ("ggnetwork.transport", "ggresource.versioning", "newtonsoft-json", "mono-cecil"):
                key = "com.example." + name
                cached = demo / "Library/PackageCache" / (key + "@fixture")
                cached.mkdir(parents=True)
                (cached / "package.json").write_text(json.dumps({"name": key}))
                packages[key] = {}
            hybrid = root / "hybrid"
            hybrid.mkdir()
            (hybrid / "package.json").write_text('{"name":"com.code-philosophy.hybridclr"}')
            sha = "a" * 40
            base = "https://example.org/resource.git?path=/HotUpdate"
            hot = "com.gonglei.ggframework.gghotupdate"
            for rev, expected in ((sha, sha), ("hotupdate-v0.1.0-preview.16", "hotupdate-hybridclr-v0.1.0-preview.16"),
                                  ("hotupdate-v0.1.0-preview.17", "hotupdate-hybridclr-v0.1.0-preview.17")):
                with self.subTest(revision=rev):
                    project = root / rev
                    packages[hot] = dict(source="git", version=base + "#" + rev, hash=sha)
                    packages[hot + ".editor"] = dict(source="git", version=base + ".Editor#" + sha, hash=sha)
                    (demo / "Packages/packages-lock.json").write_text(json.dumps({"dependencies": packages}))
                    subprocess.run([sys.executable, "-B", str(script), str(project), "--hybrid", str(hybrid)],
                                   check=True)
                    deps = json.loads((project / "Packages/manifest.json").read_bytes())["dependencies"]
                    self.assertEqual(base + ".HybridCLR#" + expected, deps[hot + ".hybridclr"])
                    self.assertEqual(sha, (project / "expected-commit.txt").read_text())

    def test_lf_and_crlf_produce_identical_dependencies(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            demo = root / "GGFramework-Demo"
            packages = demo / "unity_project" / "Packages"
            packages.mkdir(parents=True)
            script = demo / "tools" / "pack-hot-update.py"
            script.parent.mkdir()
            shutil.copyfile(Path(__file__).resolve().parents[1] / script.name, script)

            def build(eol):
                for folder in ("HotUpdate", "HotUpdate.Editor", "HotUpdate.ToLua"):
                    source = root / "GGFramework-GGResource" / folder
                    source.mkdir(parents=True, exist_ok=True)
                    info = dict(name="com.example." + folder.lower(), version="0.1.0-preview.17",
                                dependencies={"com.unity.nuget.mono-cecil": "1.11.6"})
                    (source / "package.json").write_bytes(json.dumps(info).encode() + eol)
                    (source / "Source.cs").write_bytes(b"class Fixture {}" + eol)
                    (source / "Source.cs.meta").write_bytes(b"fileFormatVersion: 2" + eol)
                manifest = packages / "manifest.json"
                lock = packages / "packages-lock.json"
                manifest.write_text('{"dependencies":{}}', encoding="utf-8")
                lock.write_text('{"dependencies":{"com.unity.nuget.mono-cecil":{"depth":2}}}', encoding="utf-8")
                subprocess.run([sys.executable, "-B", str(script), "--use-local-hot-update"],
                               check=True, stdout=subprocess.PIPE)
                deps = json.loads(manifest.read_bytes())["dependencies"]
                locked = json.loads(lock.read_bytes())["dependencies"]
                self.assertEqual(3, len(deps))
                self.assertEqual(1, locked["com.unity.nuget.mono-cecil"]["depth"])
                for name, url in deps.items():
                    self.assertEqual(url, locked[name]["version"])
                    archive = packages / url.removeprefix("file:")
                    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
                    self.assertTrue(archive.name.endswith("-" + digest[:10] + ".tgz"))
                return manifest.read_bytes(), lock.read_bytes()

            self.assertEqual(build(b"\n"), build(b"\r\n"))
