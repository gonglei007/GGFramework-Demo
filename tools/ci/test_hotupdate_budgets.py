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

    def test_upm_fetch_retry_is_limited_to_missing_dependencies(self):
        importer = Path(__file__).with_name("Initialize-DemoPackages.ps1").read_text(encoding="utf-8")
        pattern = re.search(r"'(stderr: [^']+)'", importer)[1]
        for line in ("fatal: Could not read from remote repository.",
                     "warning: failed to restrict file handles (1455)",
                     "fatal: unable to access repository: Connection was reset"):
            self.assertRegex("  - stderr: " + line, pattern)
        for line in ("fatal: Authentication failed", "fatal: repository not found", "compiler error"):
            self.assertNotRegex("  - stderr: " + line, pattern)
        self.assertIn("!$missing.Count -or $attempt -ge 3", importer)
        self.assertIn("Package lock changed on import", importer)

    def test_protection_progress_does_not_extend_total_or_revive_expired_smoke(self):
        root = Path(__file__).resolve().parents[2] / "unity_project/Assets/FrameworkShowcase"
        smoke = (root / "ShowcaseSmoke.cs").read_text(encoding="utf-8")
        wait = smoke.split("IEnumerator WaitForHotUpdate(", 1)[1].split("yield return null;", 1)[0]
        self.assertLess(wait.index("now > deadline || now > stalled"), wait.index("nextSteps > steps"))
        self.assertIn("stalled = now + 40;", wait)
        self.assertIn("Math.Min(HotLimitSeconds, 100 + completed * 5)", wait)
        self.assertIn("const int HotLimitSeconds = 600;", smoke)
        fixture = (root / "HotUpdate/ReleaseExercise.Protection.cs").read_text(encoding="utf-8")
        self.assertEqual(fixture.count("protectionStep();"), 2)
        self.assertLess(fixture.index("rsa.SignData("), fixture.index("protectionStep();"))
        self.assertIn("result == UpdateStatus.Installed || result == UpdateStatus.Current", fixture)
