"""Exercise real AssetDatabase moves across three fresh Editor sessions."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
from project_release import wait_for_release
import uuid

PHASES = {"fault": 5, "retry": 7, "verify": 8}
STAGES = (
    ("initial", "A", "B", 0), ("duplicate", "A", "B", 0), ("occupied", "A", "B", 0),
    ("partial", "B", "T1", 3), ("restored", "A", "B", 6), ("recovered", "A", "B", 6),
    ("swapped", "B", "A", 10), ("reopened", "B", "A", 10),
)
MOVES = ["A>T0", "B>T1", "T0>B", "B>T0", "T1>B", "T0>A", "A>T0", "B>T1", "T0>B", "T1>A"]
IDS = ("run", "folderGuid", "prefabGuid", "left", "right", "reserved")


def validate(data, run, phase, previous=None):
    def check(ok, reason):
        if not ok:
            raise ValueError(reason)

    ids = [data[k] for k in IDS]
    check(data["run"] == run and data["unity"] == "6000.7.0f1", "wrong session")
    check(len(set(ids)) == len(ids) and all(re.fullmatch("[a-f0-9]{32}", s) and int(s, 16) for s in ids), "identity")
    stages = STAGES[:PHASES[phase]]
    check(data["cleaned"] is (phase == "verify"), "cleanup")
    check(data["steps"] == MOVES[:stages[-1][-1]], "move sequence")
    check(len(data["samples"]) == len(stages), "stage count")
    for row, (stage, left, right, moves) in zip(data["samples"], stages):
        check(type(row["moves"]) is int and row["moves"] == moves, "write count")
        check((row["stage"], row["first"], row["second"]) == (stage, left + ".mat", right + ".mat"), "paths")
        check([row[k] for k in ("slot0", "slot1", "occupied")] == ids[3:], "binding")
    if previous is not None:
        check(all(previous[k] == data[k] for k in IDS), "different fixture")
        for key in ("samples", "steps"):
            check(data[key][:len(previous[key])] == previous[key], "earlier trace changed")


def run_editor(output):
    repo = Path(__file__).resolve().parents[2]
    project = repo / "unity_project"
    editor = os.environ["GGFRAMEWORK_UNITY_EDITOR"]
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / "rename-private"
    folder.mkdir(parents=True)
    trace = folder / "rename.json"
    started = datetime.now(timezone.utc)
    previous = None
    for phase in PHASES:
        subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-buildTarget", "Win64",
                        "-projectPath", str(project), "-executeMethod", "GGFramework.Demo.Editor.RenameProbe.Run",
                        "-logFile", str(folder / (phase + ".log"))], cwd=project, check=True, timeout=600,
                       env=dict(os.environ, GG_RENAME_RUN=run, GG_RENAME_PATH=str(trace),
                                GG_RENAME_PHASE=phase, UNITY_THISISABUILDMACHINE="1"))
        wait_for_release(project, folder / (phase + ".log"))
        data = json.loads(trace.read_text(encoding="utf-8-sig"))
        validate(data, run, phase, previous)
        previous = data
        print("Rename phase passed:", phase, flush=True)
    root = project / "Assets" / ("RenameProbe_" + run)
    if root.exists() or root.with_suffix(".meta").exists():
        raise ValueError("temporary assets remain")
    data.update(revision=revision, startedUtc=started.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / "rename.json").write_bytes((json.dumps(data, indent=2) + "\n").encode())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    run_editor(parser.parse_args().output.resolve())
