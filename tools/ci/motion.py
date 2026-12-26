"""Run the graphical Win64 Player and check every motion probe observation."""
import argparse
from datetime import datetime, timezone
import json
import math
import os
from pathlib import Path
import re
import subprocess
import uuid


def check(condition, label):
    if not condition:
        raise ValueError(label)


def validate(data, run):
    check(data["run"] == run and re.fullmatch("[0-9a-f]{32}", run)
          and data["unity"] == "6000.7.0f1" and data["graphics"] == "Direct3D11", "Player identity")
    rows = data["samples"]
    check(len(rows) == 120 and data["cleanups"] == 2, "two complete rounds and cleanups")
    for index, row in enumerate(rows):
        cycle, tick = index // 60 + 1, index % 60 + 1
        at = f"round {cycle}, tick {tick}: "
        check((row["round"], row["tick"]) == (cycle, tick), at + "order")
        if tick == 1:
            distance = 4
        # Controller skin can allow a small overlap. Require continuous progress and a stable stop.
        x = row["x"]
        expected = min(tick, 20) / 10 - min(8, max(0, tick - 30)) / 10
        check(abs(x - expected) <= .04 and abs(x - row["cameraX"]) < .001, at + "follow")
        check(type(row["side"]) is bool and (tick == 20 or row["side"] == (21 <= tick <= 30)), at + "contact")
        if tick > 1:
            dx = .1 if tick <= 20 else -.1 if 31 <= tick <= 38 else 0
            check(abs(x - rows[index-1]["x"] - dx) <= (.04 if tick in (20, 21) else .002), at + "step")

        full, edge = 13 <= tick <= 23, 27 <= tick <= 31
        check(row["ray"] is full, at + "central ray")
        if full or edge:
            # Face at 2.1, lateral offset 0 or .15. Solve sphere vs nearest edge analytically.
            expected_hit = 2.1 - math.sqrt(.25**2 - (.15 if edge else 0)**2)
            check(abs(row["hit"] - expected_hit) < .025, at + "sweep")
            distance = row["hit"] - .1
        else:
            check(row["hit"] == -1, at + "clear")
            distance = min(4, distance + .2)
        check(abs(row["arm"] - distance) < .001, at + "arm")
        for field in ("rawBlue", "rawRed", "blue", "red"):
            check(type(row[field]) is int and 0 <= row[field] <= 96**2, at + field)
        check(row["blue"] > 300 and row["red"] == 0, at + "corrected mask")
        if full:
            check(row["rawBlue"] == 0 and row["rawRed"] > 8500, at + "occluded control")
        elif edge:
            check(0 < row["rawBlue"] < 450 and row["rawRed"] > 3000, at + "edge control")
        else:
            check(300 < row["rawBlue"] < 500 and row["rawRed"] == 0, at + "clear control")
        check(abs(row["blue"] - .96 * (48 / math.tan(math.pi / 6) / distance)**2) < 180,
              at + "projected area")
        if cycle == 2:
            first = rows[index-60]
            check(abs(first["x"] - x) < .002 and abs(first["arm"] - row["arm"]) < .002,
                  at + "repeat")


def exercise(output):
    repo = Path(__file__).resolve().parents[2]
    player = repo / "unity_project/output/showcase/GGFrameworkDemo.exe"
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / "motion-private"
    folder.mkdir(parents=True)
    raw = folder / "motion.json"
    start = datetime.now(timezone.utc)
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    subprocess.run([str(player), "-force-d3d11", "-screen-fullscreen", "0", "-screen-width", "640",
                    "-screen-height", "360", "--motion-regression", "-logFile", str(folder / "player.log")],
                   env=dict(os.environ, GG_MOTION_PATH=str(raw), GG_MOTION_RUN=run),
                   cwd=player.parent, startupinfo=startup, timeout=150, check=True)
    data = json.loads(raw.read_text(encoding="utf-8-sig"))
    validate(data, run)
    data.update(revision=revision, startedUtc=start.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / "motion.json").write_bytes((json.dumps(data, allow_nan=False, indent=2) + "\n").encode())
    print("Motion passed: 2 rounds, 120 moves, 240 D3D11 readbacks, 2 cleanups")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    exercise(parser.parse_args().output.resolve())
