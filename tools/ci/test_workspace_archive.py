import hashlib
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path


class WorkspaceArchive(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()
        self.instance = self.base / '123-1-abc123abc123'
        self.instance.mkdir()
        (self.instance / 'run.cmd').touch()
        (self.instance / 'runner.log').write_text('Job completed with result: Succeeded\nExiting runner...\n')
        self.output = self.instance / 'work/项目/unity_project/output/showcase/GGFrameworkDemo.exe'
        self.output.parent.mkdir(parents=True)
        self.output.write_bytes(bytes(range(256)))
        self.store = self.base / 'archives'

    def invoke(self, *opts):
        script = Path(__file__).with_name('Save-RunnerWorkspace.ps1').resolve()
        return subprocess.run(['pwsh', '-NoProfile', '-File', str(script), '-RunnerRoot', str(self.base),
                               '-InstanceName', self.instance.name, '-ArchiveRoot', str(self.store), *opts],
                              capture_output=True, timeout=90)

    def test_preserves_build_and_checks_digest_before_cleanup(self):
        result = self.invoke('-Cleanup')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertFalse(self.instance.exists())
        archive, = self.store.glob('*.zip')
        self.assertEqual(hashlib.sha256(archive.read_bytes()).hexdigest(),
                         archive.with_suffix('.zip.sha256').read_text().strip().lower())
        with zipfile.ZipFile(archive) as package:
            self.assertEqual(package.read(self.output.relative_to(self.instance).as_posix()), bytes(range(256)))

    def test_registered_or_incomplete_runner_and_duplicate_retained(self):
        flag = self.instance / '.runner'
        flag.touch()
        self.assertNotEqual(0, self.invoke('-Full', '-Cleanup').returncode)
        flag.unlink()
        (self.instance / 'runner.log').write_text('Exiting runner...\n')
        self.assertNotEqual(0, self.invoke('-Cleanup').returncode)
        self.assertEqual(0, self.invoke('-Full').returncode)
        self.assertNotEqual(0, self.invoke('-Full', '-Cleanup').returncode)
        self.assertTrue(self.output.exists())
