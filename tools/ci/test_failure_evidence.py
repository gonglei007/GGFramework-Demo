import hashlib
import json
import subprocess
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

import failure_evidence as evidence


class FailureEvidenceTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.store = self.root / 'archives'
        self.store.mkdir()
        self.logs = self.root / 'coroutine-52-2/import'
        self.logs.mkdir(parents=True)
        self.log = self.logs / 'import-Win64-1.log'
        self.log.write_text('private-path\nPayload idle timeout\n', encoding='utf8')
        self.dest = self.root / 'ggframework-52/public/failure-context.json'

    def collect(self):
        evidence.collect(self.root, self.store, '52', '2', 'a' * 40)
        return json.loads(self.dest.read_text())

    def test_locked_editor_read_does_not_mask_exit_or_disable_watchdog(self):
        script = Path(__file__).with_name('RegressionProcess.ps1').resolve()
        command = r"""
        $ErrorActionPreference='Stop'
        . $env:PROCESS_HELPER
        $log='unity.log'
        $start=[datetime]::UtcNow.AddSeconds(-5)
        Set-Content $log 'Crash!!!'
        $lock=[IO.File]::Open($log,'Open','ReadWrite','None')
        try {
            if (Test-ImportShutdown $log $start) {throw 'false shutdown'}
            if ((Get-ImportFailurePhase $log $start) -ne 'unknown') {throw 'locked'}
            if ((Get-UnityExitState $log) -ne 'pending') {throw 'unsafe release'}
        } finally {$lock.Dispose()}
        $writer=[IO.File]::Open($log,'Open','ReadWrite','ReadWrite')
        try {
            if ((Get-ImportFailurePhase $log $start) -ne 'native-crash') {throw 'shared read'}
        } finally {$writer.Dispose()}
        Add-Type -TypeDefinition 'public static class Unlock { public static async System.Threading.Tasks.Task Soon(System.IDisposable f) {await System.Threading.Tasks.Task.Delay(350); f.Dispose();} }'
        $lock=[IO.File]::Open($log,'Open','ReadWrite','None')
        $task=[Unlock]::Soon($lock)
        if ((Get-ImportFailurePhase $log $start) -ne 'native-crash') {throw 'transient lock lost crash marker'}
        """
        import os
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-Command', command],
                       cwd=self.root, env={**os.environ, 'PROCESS_HELPER': str(script)}, check=True, timeout=35)

    def test_private_bundle_and_sanitized_import_failure(self):
        self.log.with_suffix('.log.json').write_text(json.dumps(dict(
            phase='packages', exitCode=1, timeout=False, path='private-path')))
        (self.logs / 'other.log').write_text('private-path')
        report = self.collect()
        archive = self.store / '52-2-failure.zip'
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        self.assertEqual(digest, report['privateArchiveSha256'])
        self.assertEqual(digest, archive.with_suffix('.zip.sha256').read_text())
        with zipfile.ZipFile(archive) as z:
            self.assertIsNone(z.testzip())
            self.assertEqual(z.read('coroutine-import/' + self.log.name), self.log.read_bytes())
            self.assertEqual(len(z.namelist()), 3)
        self.assertNotIn('private-path', self.dest.read_text())
        self.assertEqual(['Payload idle timeout'], report['logs'][0]['markers'])
        self.assertEqual('packages', report['logs'][1]['phase'])
        self.assertEqual(1, report['logs'][1]['exitCode'])

    def test_compiler_memory_failure_keeps_only_known_markers(self):
        log = self.root / 'ggframework-52/private/sample-bundles.log'
        log.parent.mkdir(parents=True)
        log.write_text('Failed to create CoreCLR, HRESULT: 0x800705AF private-path')
        report = self.collect()
        entry = next(item for item in report['logs'] if item['name'] == 'desktop/sample-bundles.log')
        self.assertEqual(entry['markers'], ['Failed to create CoreCLR', '0x800705AF'])
        self.assertNotIn('private-path', self.dest.read_text())

    def test_failed_player_keeps_private_result_in_both_profiles(self):
        for base in ('ggframework-52', 'coroutine-52-2/regression'):
            folder = self.root / base / 'private/player-smoke-player'
            folder.mkdir(parents=True)
            (folder / 'player-smoke-results.txt').write_bytes(b'FAILURE\nHot update stalled private-path')
            (folder / 'other.log').write_bytes(b'ignored')
        report = self.collect()
        entries = [item for item in report['logs'] if item['name'].endswith('.txt')]
        self.assertEqual(len(entries), 2)
        self.assertNotIn('private-path', self.dest.read_text())
        with zipfile.ZipFile(self.store / '52-2-failure.zip') as archive:
            for item in entries:
                self.assertEqual(item['markers'], ['Hot update stalled'])
                self.assertEqual(hashlib.sha256(archive.read(item['name'])).hexdigest(), item['sha256'])
            self.assertFalse(any(name.endswith('other.log') for name in archive.namelist()))

    def test_locked_file_still_leaves_evidence(self):
        with patch.object(evidence, 'snapshot', return_value=None):
            report = self.collect()
        self.assertFalse(report['logs'][0]['readable'])
        self.assertIn('privateArchiveSha256', report)

    def test_hash_mismatch_never_publishes_verified_digest(self):
        with patch.object(evidence, 'digest', side_effect=['a', 'b']):
            with self.assertRaisesRegex(ValueError, 'digest mismatch'):
                self.collect()
        self.assertNotIn('privateArchiveSha256', self.dest.read_text())
        self.assertFalse((self.store / '52-2-failure.zip.sha256').exists())
