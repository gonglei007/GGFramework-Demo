"""Run the Unity asset import fixture in two successive Editor processes."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
from project_release import wait_for_release
import uuid


def validate(data, run, reopened):
    def check(condition, label):
        if not condition:
            raise ValueError(label)

    check(re.fullmatch("[a-f0-9]{32}", run) and data["run"] == run and data["unity"] == "6000.7.0f1", "source")
    check(re.fullmatch("[a-f0-9]{32}", data["folderGuid"]), "folder")
    for key, value in dict(rejectedWidth=8, rejectedHeight=4, writes=2 if reopened else 1, restores=1).items():
        check(type(data[key]) is int and data[key] == value, key)
    check(data["cleaned"] is reopened, "cleanup")
    rows = data["samples"]
    stages = ["original", "rejected", "replaced", "restored"]
    if reopened:
        stages.extend(["reopened", "published"])
    check([r["stage"] for r in rows] == stages, "sequence")
    before, after = rows[0]["sha256"], rows[2]["sha256"]
    check(before != after and all(re.fullmatch("[a-f0-9]{64}", s) for s in [before, after]), "PNG digest")
    guid = rows[0]["guid"]
    check(re.fullmatch("[a-f0-9]{32}", guid) and guid != data["folderGuid"], "texture GUID")
    for i, row in enumerate(rows):
        green = i in (2, 5)
        check(row["sha256"] == (after if green else before), "bytes")
        check(row["pixel"] == ("00FF00FF" if green else "FF0000FF"), "imported pixel")
        check(row["guid"] == guid and row["linked"] is True, "prefab binding")
        check(all(type(row[k]) is int and row[k] == 4 for k in ("width", "height")), "size")


def run_editor(output):
    repo = Path(__file__).resolve().parents[2]
    project = repo / "unity_project"
    editor = os.environ["GGFRAMEWORK_UNITY_EDITOR"]
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / "import-private"
    folder.mkdir(parents=True)
    raw = folder / "import.json"
    started = datetime.now(timezone.utc)
    for phase in ("recover", "reopen"):
        subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-buildTarget", "Win64",
                        "-projectPath", str(project), "-executeMethod", "GGFramework.Demo.Editor.ImportRecovery.Run",
                        "-logFile", str(folder / (phase + ".log"))], cwd=project,
                       env=dict(os.environ, GG_IMPORT_RUN=run, GG_IMPORT_PATH=str(raw)),
                       timeout=600, check=True)
        wait_for_release(project, folder / (phase + ".log"))
        data = json.loads(raw.read_text(encoding="utf-8-sig"))
        validate(data, run, phase == "reopen")
        if phase == "recover":
            first = data
        elif data["samples"][:4] != first["samples"] or data["folderGuid"] != first["folderGuid"]:
            raise ValueError("first Editor observations changed")
    fixture = project / "Assets" / ("ImportProbe_" + run)
    if fixture.exists() or fixture.with_suffix(".meta").exists():
        raise ValueError("temporary assets remain")
    data.update(revision=revision, startedUtc=started.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / "import.json").write_bytes((json.dumps(data, indent=2) + "\n").encode())
    print("Import recovery passed: size rejected, write restored, reference reopened, retry committed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    run_editor(parser.parse_args().output.resolve())
