"""Keep the runner alive until the full hot update matrix can finish."""
import re
import unittest
from pathlib import Path


class HotUpdateBudgets(unittest.TestCase):
    def test_cold_import_and_runner_have_headroom(self):
        root = Path(__file__).resolve().parents[2]
        workflow = (root / ".github/workflows/unity-regression.yml").read_text(encoding="utf-8")
        launcher = (root / "tools/ci/Start-OneShotRunner.ps1").read_text(encoding="utf-8")
        importer = (root / "tools/ci/Initialize-DemoPackages.ps1").read_text(encoding="utf-8")
        job = int(re.search(r"timeout-minutes: (\d+)", workflow.split("  unity:", 1)[1])[1])
        runner = int(re.search(r"(?m)^    \$JobTimeoutMinutes=(\d+)", launcher)[1])
        cold = int(re.search(r"FromMinutes\((\d+)\)", importer)[1])
        self.assertGreaterEqual(cold, 30)  # 1783 s observed in the preview.13 release run
        self.assertGreaterEqual(job, 2 * cold + 90)
        self.assertGreaterEqual(runner, job + 5)
        self.assertIn("Invoke-Matrix.ps1", workflow)
