import os
from pathlib import Path
import subprocess
import unittest
from unittest.mock import patch

from project_release import wait_for_release


@unittest.skipUnless(os.name == "nt", "Windows project ownership")
class ProjectReleaseTests(unittest.TestCase):
    @patch("project_release.subprocess.run")
    def test_literal_paths_and_failure_propagation(self, run):
        project = Path("甲 $host; project")
        log = project / "worker's.log"
        run.side_effect = subprocess.CalledProcessError(1, "pwsh")
        with self.assertRaises(subprocess.CalledProcessError):
            wait_for_release(project, log)
        run.assert_called_once()
        args, kwargs = run.call_args
        self.assertNotIn(str(project), args[0][-1])
        self.assertTrue(kwargs["check"])
        self.assertEqual(kwargs["env"]["GG_RELEASE_PROJECT"], str(project.resolve()))
        self.assertEqual(kwargs["env"]["GG_RELEASE_LOG"], str(log.resolve()))
