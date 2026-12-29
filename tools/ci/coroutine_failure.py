"""Retain numeric, allow-listed evidence for the optional coroutine profile."""
import hashlib
import json
from pathlib import Path
import re
import sys
import os
from smoke_archive import capture


def summarize(root):
    root = Path(root)
    failure = root / "public/failure.json"
    result = {"profile": "coroutine", "result": "failed", "stages": []}
    if failure.exists():
        data = json.loads(failure.read_text(encoding="utf-8-sig"))
        for stage in data["stages"]:
            name = stage["name"]
            if not re.fullmatch(r"[a-z-]{1,40}", name):
                raise ValueError("Unexpected stage")
            result["stages"].append(dict(name=name, exitCode=int(stage["exitCode"]),
                                         timeout=bool(stage["timedOut"])))
    for stage in ("editor-smoke", "player-smoke"):
        report = root / "private" / (stage + "-0.txt")
        if not report.exists():
            continue
        data = report.read_bytes()
        text = data.decode("utf-8-sig", errors="replace")
        markers = ("Release protected login", "Async completion elapsed=", "PackageSystem",
                   "DownloadSystem", "timed out", "TimeoutException", "IOException")
        errors = [line for line in text.splitlines() if not line.startswith("PASS:")]
        result[stage] = dict(passed=text.count("PASS:"), sha256=hashlib.sha256(data).hexdigest(),
                             markers=[tag for tag in markers if any(tag in line for line in errors)])
    return result


if __name__ == "__main__":
    dest = Path(sys.argv[2])
    try:
        summary = summarize(sys.argv[1])
    except (OSError, ValueError, TypeError, KeyError):
        summary = dict(profile="coroutine", result="failed", stages=[], incomplete=True)
    store = Path(os.environ.get("GGFRAMEWORK_FAILURE_ARCHIVE") or Path.home() / ".ggframework" / "smoke-failures")
    capture(Path(sys.argv[1]), dest, sys.argv[3], store, summary)
    print(json.dumps(summary))
