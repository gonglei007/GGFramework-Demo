"""Private, append-only capture for the fallback Player. Only the manifest goes to Actions."""
import hashlib
import json
import os
from pathlib import Path
import re
import sys
import uuid
import zipfile

FILES = ("player-smoke.log", "player-smoke-0.txt", "player-smoke-player/player-smoke-results.txt",
         "editor-smoke.log", "editor-smoke-0.txt", "run.json")
PHASES = set("core optional-core shop effects resources bundles groups files dns legacy-http legacy-download "
             "legacy-package hot-update budget navigation channel auth ownership websocket http lua complete".split())


def digest(data):
    return hashlib.sha256(data).hexdigest()


def timeline(log):
    rows = []
    for line in log.decode("utf-8-sig", errors="replace").splitlines():
        match = re.fullmatch(r"\[PlayerSmoke\] phase=([a-z-]+) checks=(\d{1,6}) elapsedMs=(\d{1,10})", line)
        if match and match[1] in PHASES:
            rows.append(dict(phase=match[1], checks=int(match[2]), elapsedMs=int(match[3])))
    return rows[-32:]


def verify(path, checksum):
    if digest(path.read_bytes()) != checksum:
        raise ValueError("Failure ZIP SHA-256 mismatch")
    with zipfile.ZipFile(path) as package:
        manifest = json.loads(package.read("coroutine-failure.json"))
        files = manifest["files"]
        if (not set(files).issubset(FILES)
                or sorted(package.namelist()) != sorted([*files, "coroutine-failure.json"])):
            raise ValueError("Unexpected or duplicate diagnostic member")
        for name, expected in files.items():
            if digest(package.read(name)) != expected:
                raise ValueError("Diagnostic SHA-256 mismatch: " + name)
        return manifest


def capture(root, dest, revision, store, summary):
    if not re.fullmatch("[a-f0-9]{40}", revision):
        raise ValueError("Invalid commit")
    run = os.getenv("GITHUB_RUN_ID", "0")
    attempt = os.getenv("GITHUB_RUN_ATTEMPT", "1")
    if not re.fullmatch(r"[0-9]+-[0-9]+", run + "-" + attempt):
        raise ValueError("Invalid run identity")
    private = root / "private"
    files = {}
    for name in FILES:
        path = private / name
        if path.is_file() and path.resolve() == private.resolve() / name and not path.is_symlink():
            files[name] = path.read_bytes()
    report = files.get("player-smoke-0.txt") or files.get(FILES[2], b"")
    lines = report.decode("utf-8-sig", errors="replace").splitlines()
    passed = [line for line in lines if line.startswith("PASS:")]
    failure = next((line for line in lines if "FAIL:" in line or "Exception:" in line), "")
    summary.update(commit=revision, run=int(run), attempt=int(attempt),
                   timeline=timeline(files.get("player-smoke.log", b"")),
                   passed=len(passed), lastPassSha256=digest(passed[-1].encode()) if passed else None,
                   failureSha256=digest(failure.encode()) if failure else None,
                   files={name: digest(data) for name, data in files.items()})
    payload = (json.dumps(summary, indent=2, sort_keys=True) + "\n").encode()
    dest.parent.mkdir(parents=True, exist_ok=True)
    dest.write_bytes(payload)
    dest.with_suffix(".json.sha256").write_text(digest(payload) + "\n", encoding="ascii")
    if store.resolve().is_relative_to(dest.parent.resolve()):
        raise ValueError("Private logs must stay out of the public artifact")
    folder = store / f"{run}-{attempt}-{revision}" / uuid.uuid4().hex
    folder.mkdir(parents=True, mode=0o700)
    path = folder / "failure.zip"
    with zipfile.ZipFile(path, "x", zipfile.ZIP_DEFLATED) as package:
        for name, data in files.items():
            package.writestr(name, data)
        package.writestr(dest.name, payload)
    checksum = digest(path.read_bytes())
    verify(path, checksum)
    path.with_suffix(".zip.sha256").write_text(checksum + "\n", encoding="ascii")
    dest.with_suffix(".zip.sha256").write_text(checksum + "\n", encoding="ascii")
    print("Verified private failure archive", folder.parent.name, folder.name, checksum)


if __name__ == "__main__":
    path = Path(sys.argv[1])
    checksum = Path(sys.argv[2]) if len(sys.argv) > 2 else path.with_suffix(".zip.sha256")
    print(json.dumps(verify(path, checksum.read_text(encoding="ascii").strip()), indent=2))
