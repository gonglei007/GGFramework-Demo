"""Block reuse of a Windows Unity project until its worker and data store have exited."""
import os
from pathlib import Path
import subprocess


def wait_for_release(project, log):
    if os.name != "nt":
        return
    # Environment values are data, even for paths containing shell metacharacters.
    env = dict(os.environ, GG_RELEASE_SCRIPT=str(Path(__file__).with_name("RegressionProcess.ps1")),
               GG_RELEASE_PROJECT=str(Path(project).resolve()), GG_RELEASE_LOG=str(Path(log).resolve()))
    subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command",
                    "$ErrorActionPreference='Stop'; . $env:GG_RELEASE_SCRIPT; "
                    "Wait-UnityProjectRelease $env:GG_RELEASE_PROJECT $env:GG_RELEASE_LOG"],
                   env=env, check=True, timeout=300)
