"""Launch an isolated Win64 probe and publish its validated trace."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import subprocess
import uuid


def exercise(name, validate, message, output):
    repo = Path(__file__).resolve().parents[2]
    player = repo / "unity_project/output/showcase/GGFrameworkDemo.exe"
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / (name + "-private")
    folder.mkdir(parents=True)
    raw = folder / (name + ".json")
    start = datetime.now(timezone.utc)
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    env = os.environ.copy()
    env[f"GG_{name.upper()}_PATH"] = str(raw)
    env[f"GG_{name.upper()}_RUN"] = run
    subprocess.run([str(player), "-force-d3d11", "-screen-fullscreen", "0", "-screen-width", "640",
                    "-screen-height", "360", f"--{name}-regression", "-logFile", str(folder / "player.log")],
                   env=env,
                   cwd=player.parent, startupinfo=startup, timeout=150, check=True)
    data = json.loads(raw.read_text(encoding="utf-8-sig"))
    validate(data, run)
    data.update(revision=revision, startedUtc=start.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / raw.name).write_bytes((json.dumps(data, allow_nan=False, indent=2) + "\n").encode())
    print(message)


def main(name, validate, message):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    exercise(name, validate, message, parser.parse_args().output.resolve())
