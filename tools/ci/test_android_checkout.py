"""Exercise checkout cleanup after Android artifact verification."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


class AndroidCleanup(unittest.TestCase):
    def exercise(self, body):
        with tempfile.TemporaryDirectory() as folder:
            helper = Path(__file__).with_name("AndroidCheckout.ps1").resolve()
            command = r"""
            $ErrorActionPreference = 'Stop'
            . $env:HELPER
            $root = $env:STAGING_TEST
            $stage = Join-Path $root 'gg-a-1234567890'
            $project = [IO.Directory]::CreateDirectory((Join-Path $stage 'unity_project'))
            $script:waits = 0
            function Start-Sleep([int]$Seconds) {
                if ($Seconds -ne 3) { throw 'Unexpected interval' }
                $script:waits++
                if ($script:lock) { $script:lock.Dispose() }
            }
            """ + body
            subprocess.run(["pwsh", "-NonInteractive", "-NoProfile", "-Command", command],
                           env={**os.environ, "STAGING_TEST": folder, "HELPER": str(helper)}, check=True)

    def test_retry_after_partial_cleanup(self):
        self.exercise(r"""
            function Remove-Item {
                if (!$script:waits) {
                    Microsoft.PowerShell.Management\Remove-Item -LiteralPath $project.FullName
                    throw [IO.IOException]::new('busy')
                }
                Microsoft.PowerShell.Management\Remove-Item -LiteralPath $stage
            }
            Remove-AndroidRegressionCheckout $stage $root
            if ($script:waits -ne 1 -or (Test-Path $stage)) { throw 'Retry failed' }
        """)

    def test_block_permanent_lock_and_reject_unexpected_paths(self):
        self.exercise(r"""
            function Remove-Item { throw [IO.IOException]::new('busy') }
            foreach ($pair in @(@($project.FullName, $stage), @($stage, $project.FullName))) {
                try { Remove-AndroidRegressionCheckout $pair[0] $pair[1]; throw 'unsafe path accepted' }
                catch { if ($_.Exception.Message -ne 'Unexpected staging location') { throw } }
            }
            if ($script:waits) { throw 'Path error retried' }
            try { Remove-AndroidRegressionCheckout $stage $root; throw 'Lock ignored' }
            catch [IO.IOException] { Write-Output "Permanent lock failed after $script:waits retries" }
            if ($script:waits -ne 30 -or !(Test-Path $stage)) { throw 'Unexpected retry count or missing checkout' }
        """)

    @unittest.skipUnless(os.name == "nt", "Windows file sharing semantics")
    def test_windows_exclusive_file(self):
        self.exercise(r"""
            $script:lock = [IO.File]::Open((Join-Path $project.FullName 'locked'), 'Create', 'Write', 'None')
            try { Remove-AndroidRegressionCheckout $stage $root }
            finally { $script:lock.Dispose() }
            if ($script:waits -ne 1 -or (Test-Path $stage)) { throw 'Lock not observed or not removed' }
        """)
