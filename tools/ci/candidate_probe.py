"""Exercise independent approval, Unity admission and Win64 AssetBundle isolation."""
import argparse
from datetime import datetime, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import struct
import subprocess
from project_release import wait_for_release
import uuid
import zlib

# stage, candidate, current source, review version, decision, reviewer, leak control, outcome
STEPS = (
    ("draft", "a", "a", "a", "pending", True, False, "pending"),
    ("first", "a", "a", "a", "approved", True, False, "published"),
    ("edited", "b", "a", "a", "approved", True, False, "content-changed"),
    ("reused", "a", "b", "a", "approved", True, False, "source-changed"),
    ("unknown", "a", "", "a", "approved", True, False, "no-source"),
    ("unsigned", "b", "b", "b", "approved", False, False, "no-reviewer"),
    ("waiting", "b", "b", "b", "pending", True, False, "pending"),
    ("leak", "b", "b", "b", "approved", True, True, "blocked"),
    ("fixed", "b", "b", "b", "approved", True, False, "published"),
    ("reopen", "b", "b", "b", "approved", True, False, "reopened"),
)
SOURCES = {"a": "fixture-origin-a", "b": "fixture-origin-b", "": ""}
REVIEWER = "fixture-reviewer"
NOTE = b"fixture-private-note"


def pixels(key):
    bright = b"\xff\xff\xff\xff"
    base = b"\x00\xff\xff\xff" if key == "a" else b"\xff\x00\xff\xff"
    return b"".join(bright if x in (3, 4) or y in (3, 4) else base
                    for y in range(8) for x in range(8))


def png(key):
    def chunk(name, content):
        return (struct.pack(">I", len(content)) + name + content
                + struct.pack(">I", zlib.crc32(name + content)))
    rgba = pixels(key)
    scanlines = b"".join(b"\0" + rgba[i:i + 32] for i in range(0, len(rgba), 32))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">2I5B", 8, 8, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(scanlines, 0)) + chunk(b"IEND", b""))


def digest(data):
    return sha256(data).hexdigest() if data else ""


def prepare(folder):
    for key in ("a", "b"):
        (folder / (key + ".png")).write_bytes(png(key))
    requests = [dict(stage=stage, image=key + ".png", source=SOURCES[source],
                     approvedImage=digest(png(review)), approvedSource=SOURCES[review],
                     approvedPixels=digest(pixels(review)), state=state,
                     reviewer=REVIEWER if signed else " ", includeNote=leak)
                for stage, key, source, review, state, signed, leak, _ in STEPS]
    for phase, rows in (("produce", requests[:-1]), ("verify", requests[-1:])):
        (folder / (phase + ".jsonl")).write_text(
            "".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def validate(data, folder, run, previous=None):
    final = previous is not None
    rows = data["samples"]
    check(set(data) == {"run", "unity", "folderGuid", "cleaned", "samples"}
          and data["run"] == run and data["cleaned"] is final, "identity or cleanup")
    check(len(rows) == len(STEPS) - (not final), "stage count")
    if final:
        check(previous == dict(data, samples=rows[:-1], cleaned=False), "restart history")
    guid = rows[1]["guid"]
    ids = {run, data["folderGuid"], guid}
    check(len(ids) == 3 and all(re.fullmatch("[a-f0-9]{32}", s) and int(s, 16) for s in ids), "GUID")
    prefix = f"assets/candidateprobe_{run}/"
    imported = live = ""
    for row, (stage, key, source, review, state, signed, leak, result) in zip(rows, STEPS):
        built = result in ("published", "blocked", "reopened")
        names = sorted(([prefix + "skill.png"] if built else []) + ([prefix + "review.txt"] if leak else []))
        if result in ("published", "blocked"):
            imported = digest(png(key))
            raw = (folder / stage / "skill.bundle").read_bytes()
            check((NOTE in raw) == leak and raw.startswith(b"UnityFS"), "bundle canary")
            if result == "published":
                check(live != digest(raw), "stale package")
                live = digest(raw)
        expected = dict(stage=stage, content=digest(png(key)), origin=digest(SOURCES[source].encode()),
                        reviewContent=digest(png(review)), reviewOrigin=digest(SOURCES[review].encode()),
                        state=state, reviewer=signed, result=result, guid=guid if imported else "",
                        imported=imported, live=live, pixels=digest(pixels(key)) if built else "", entries=names)
        check(row == expected and row["reviewer"] is signed, stage)
    published = (folder / "skill.bundle").read_bytes()
    check(digest(published) == live and not any(x in published for x in
          (NOTE, REVIEWER.encode(), SOURCES["a"].encode(), SOURCES["b"].encode())), "private metadata")


def run_editor(output):
    repo = Path(__file__).resolve().parents[2]
    project = repo / "unity_project"
    editor = os.environ["GGFRAMEWORK_UNITY_EDITOR"]
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
    run = uuid.uuid4().hex
    folder = output / "candidate-private"
    check(not folder.is_relative_to(project), "keep candidates outside the Unity project")
    folder.mkdir(parents=True)
    started = datetime.now(timezone.utc)
    prepare(folder)
    previous = None
    for phase in ("produce", "verify"):
        subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-buildTarget", "Win64",
                        "-projectPath", str(project), "-executeMethod", "GGFramework.Demo.Editor.CandidateArtReviewProbe.Run",
                        "-logFile", str(folder / (phase + ".log"))], cwd=project, check=True, timeout=600,
                       env=dict(os.environ, GG_CANDIDATE_RUN=run, GG_CANDIDATE_WORK=str(folder),
                                GG_CANDIDATE_PHASE=phase, UNITY_THISISABUILDMACHINE="1"))
        wait_for_release(project, folder / (phase + ".log"))
        data = json.loads((folder / "trace.json").read_text(encoding="utf-8-sig"))
        validate(data, folder, run, previous)
        previous = data
        print("Candidate phase passed:", phase, flush=True)
    root = project / "Assets" / ("CandidateProbe_" + run)
    check(not root.exists() and not root.with_suffix(".meta").exists(), "temporary assets remain")
    data.update(revision=revision, startedUtc=started.isoformat(), finishedUtc=datetime.now(timezone.utc).isoformat())
    public = output / "public"
    public.mkdir(exist_ok=True)
    (public / "candidate.json").write_bytes((json.dumps(data, indent=2) + "\n").encode())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    run_editor(parser.parse_args().output.resolve())
