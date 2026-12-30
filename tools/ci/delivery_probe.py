"""Validate asset dependencies and accepted manifests across two Unity Editor processes."""
import argparse
from datetime import datetime, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import subprocess
from project_release import wait_for_release
import uuid

PHASES = ("produce", "verify")
FILES = ("A.prefab", "B.prefab", "C.prefab", "A.mat", "B.mat", "C.mat", "Shared.png", "Solo.png", "Draft.png")
# Stage, changed entries, decision, asset and field that changed since the preceding observation.
EXPECTED = (
    ("baseline", "ABC", "accepted", None, None),
    ("outside", "", "review", "Draft.png", "source"),
    ("private", "A", "review", "A.mat", "source"),
    ("shared", "AB", "review", "Shared.png", "source"),
    ("settings", "AB", "review", "Shared.png", "meta"),
    ("omitted", "", "missing", None, None),
    ("misbound", "B", "binding", "B.mat", "source"),
    ("fixed", "B", "accepted", "B.mat", "source"),
    ("reopened", "", "review", None, None),
)


def digest(lines):
    return sha256("\n".join(lines).encode()).hexdigest()


def validate(data, run, phase, previous=None):
    def check(ok, reason):
        if not ok:
            raise ValueError(reason)

    check(phase in PHASES and data["run"] == run and data["unity"] == "6000.7.0f1", "source")
    check(data["cleaned"] is (phase == "verify"), "cleanup")
    rows, stamps = data["samples"], data["stamps"]
    check(len(rows) == (8 if phase == "produce" else 9), "observation count")
    if previous is not None:
        for key in ("folderGuid", "stamps"):
            check(previous[key] == data[key], "different project")
        check(rows[:8] == previous["samples"], "earlier trace changed")
    used = set()
    last, live = {}, None
    for i, (row, (stage, affected, verdict, asset, field)) in enumerate(zip(rows, EXPECTED)):
        check(row["stage"] == stage and row["verdict"] == verdict, "decision")
        indices = row["versions"]
        check(len(indices) == len(FILES) and all(type(n) is int and 0 <= n < len(stamps) for n in indices), "versions")
        used.update(indices)
        files = {name: stamps[n] for name, n in zip(FILES, indices)}
        ids = [run, data["folderGuid"]] + [x["guid"] for x in files.values()]
        check(len(set(ids)) == len(ids) and all(re.fullmatch("[a-f0-9]{32}", x) and int(x, 16) for x in ids), "GUID")
        for name, item in files.items():
            check(name == item["name"], "asset name")
            if last:
                check(last[name]["guid"] == item["guid"], "identity changed")
            for part in ("source", "meta"):
                check(re.fullmatch("[0-9a-f]{64}", item[part]), "invalid stamp")
                if last:
                    check((last[name][part] != item[part]) == ((name, part) == (asset, field)), "wrong edit")
        last = files
        check(row["missing"] == ("Shared.png" if stage == "omitted" else ""), "missing dependency")
        check(row["pixel"] == ("FF0000FF" if i < 3 else "00FF00FF"), "imported color")
        check(all(len(row[key]) == 3 for key in ("paths", "slots", "fingerprints")), "entry count")
        for j, name in enumerate("ABC"):
            texture = "Solo.png" if name == "C" or (name == "B" and stage == "misbound") else "Shared.png"
            deps = [name+".mat", name+".prefab", texture]
            check(row["paths"][j] == ",".join(deps) and row["slots"][j] == files[texture]["guid"], "dependency or binding")
            lines = ["|".join(files[d][key] for key in ("name", "guid", "source", "meta")) for d in deps]
            check(row["fingerprints"][j] == digest(lines), "entry fingerprint")
        changed = "".join(name for j, name in enumerate("ABC") if not i or
                          rows[i-1]["fingerprints"][j] != row["fingerprints"][j])
        check(row["changed"] == changed == affected, "impact")
        if verdict == "accepted":
            live = digest(row["fingerprints"])
        check(row["live"] == live, "published manifest")
    check(used == set(range(len(stamps))), "unreferenced stamp")
    check(rows[0]["live"] != live and rows[4]["fingerprints"] == rows[7]["fingerprints"], "repair")


def run_editor(output):
    repo = Path(__file__).resolve().parents[2]
    project = repo / "unity_project"
    editor = os.environ["GGFRAMEWORK_UNITY_EDITOR"]
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / "delivery-private"
    folder.mkdir(parents=True)
    trace = folder / "delivery.json"
    started = datetime.now(timezone.utc)
    previous = None
    for phase in PHASES:
        subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-buildTarget", "Win64",
                        "-projectPath", str(project), "-executeMethod", "GGFramework.Demo.Editor.DeliveryProbe.Run",
                        "-logFile", str(folder / (phase + ".log"))], cwd=project, check=True, timeout=600,
                       env=dict(os.environ, GG_DELIVERY_RUN=run, GG_DELIVERY_PATH=str(trace),
                                GG_DELIVERY_PHASE=phase, UNITY_THISISABUILDMACHINE="1"))
        wait_for_release(project, folder / (phase + ".log"))
        data = json.loads(trace.read_text(encoding="utf-8-sig"))
        validate(data, run, phase, previous)
        live = Path(str(trace) + ".accepted")
        if sha256(live.read_bytes()).hexdigest() != data["samples"][-1]["live"]:
            raise ValueError("manifest not persisted")
        previous = data
        print("Delivery phase passed:", phase, flush=True)
    root = project / "Assets" / ("DeliveryProbe_" + run)
    if root.exists() or root.with_suffix(".meta").exists():
        raise ValueError("temporary assets remain")
    data.update(revision=revision, startedUtc=started.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / "delivery.json").write_bytes((json.dumps(data, indent=2) + "\n").encode())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    run_editor(parser.parse_args().output.resolve())
