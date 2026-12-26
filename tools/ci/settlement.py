"""Exercise one Windows Player across two lost receipts. Loopback only."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import socket
import sqlite3
import subprocess
import sys
import tempfile
import uuid


POINTS = {"red": 10, "blue": 7, "gold": 4}
EXITS = (41, 42, 0)


def open_ledger(folder):
    db = sqlite3.connect(folder / "ledger.db")
    db.execute("PRAGMA synchronous=FULL")
    db.execute("CREATE TABLE IF NOT EXISTS receipts (version INTEGER PRIMARY KEY, "
               "claim TEXT UNIQUE NOT NULL, match TEXT NOT NULL, balance INTEGER NOT NULL)")
    return db


def latest(db):
    return db.execute("SELECT version, balance FROM receipts ORDER BY version DESC LIMIT 1").fetchone() or (0, 0)


def settle(db, request, epoch):
    with db:
        if request == "snapshot":
            return "snapshot", *latest(db)
        command, claim, match = request.split()
        if command != "award" or match not in POINTS or claim not in ("m1", "m2", "m3"):
            raise ValueError("unknown fixture")
        db.execute("BEGIN IMMEDIATE")
        prior = db.execute("SELECT match,version,balance FROM receipts WHERE claim=?", (claim,)).fetchone()
        if prior:
            if prior[0] != match:
                return "conflict", -1, -1
            return "replay", prior[1], prior[2]
        version, balance = latest(db)
        version += 1
        balance += POINTS[match]
        db.execute("INSERT INTO receipts VALUES(?,?,?,?)", (version, claim, match, balance))
        if epoch == 1 and claim == "m1":
            os._exit(41)  # Real process death inside the transaction.
    if epoch == 2 and claim == "m2":
        os._exit(42)  # Committed but nothing sent.
    return "applied", version, balance


def serve(folder, epoch):
    db = open_ledger(folder)
    try:
        with socket.socket() as server:
            server.bind(("127.0.0.1", 0))
            server.listen(1)
            server.settimeout(150)
            ready = folder / f"ready-{epoch}"
            pending = ready.with_suffix(".tmp")
            pending.write_text(str(server.getsockname()[1]), encoding="ascii")
            pending.replace(ready)
            client, _ = server.accept()
            with client:
                client.settimeout(45)
                with client.makefile("rb") as stream:
                    while line := stream.readline(128):
                        if not line.endswith(b"\n"):
                            raise ValueError("incomplete request")
                        kind, version, balance = settle(db, line.decode("ascii").strip(), epoch)
                        payload = dict(kind=kind, version=version, balance=balance)
                        client.sendall(json.dumps(payload).encode("ascii") + b"\n")
    finally:
        db.close()


def run_servers(folder):
    checkpoints = []
    for epoch, expected in enumerate(EXITS, 1):
        proc = subprocess.run([sys.executable, __file__, "--serve", str(folder), str(epoch)], timeout=180)
        if proc.returncode != expected:
            raise RuntimeError(f"server {epoch} returned {proc.returncode}, expected {expected}")
        db = open_ledger(folder)
        try:
            rows = [list(row) for row in db.execute("SELECT * FROM receipts ORDER BY version")]
            checkpoints.append(dict(generation=epoch, exit=proc.returncode, ledger=rows))
        finally:
            db.close()
    return checkpoints


def validate(report, revision):
    if report["revision"] != revision or not re.fullmatch("[0-9a-f]{40}", revision):
        raise ValueError("wrong revision")
    if report["unity"] != "6000.7.0f1" or not re.fullmatch("[0-9a-f]{32}", report["run"]):
        raise ValueError("wrong Player")
    ledger = [[1, "m1", "red", 10], [2, "m2", "blue", 17], [3, "m3", "gold", 21]]
    checkpoints = [dict(generation=n, exit=code, ledger=ledger[:count])
                   for n, (code, count) in enumerate(zip(EXITS, (0, 2, 3)), 1)]
    events = [
        (1, "snapshot", "snapshot", 0, 0, 0, "0"),
        (1, "award m1 red", "unknown", -1, -1, 0, "0"),
        (2, "snapshot", "snapshot", 0, 0, 0, "0"),
        (2, "award m1 red", "applied", 1, 10, 1, "10"),
        (2, "award m2 blue", "unknown", -1, -1, 1, "10"),
        (3, "snapshot", "snapshot", 2, 17, 2, "17"),
        (3, "award m2 blue", "replay", 2, 17, 2, "17"),
        (3, "award m1 red", "replay", 1, 10, 2, "17"),
        (3, "award m2 red", "conflict", -1, -1, 2, "17"),
        (3, "award m3 gold", "applied", 3, 21, 3, "21"),
        (3, "snapshot", "snapshot", 3, 21, 3, "21"),
    ]
    fields = ("generation", "request", "outcome", "receivedVersion", "receivedBalance", "shownVersion", "label")
    expected = [dict(zip(fields, row)) for row in events]
    for key, value in (("checkpoints", checkpoints), ("events", expected)):
        if json.dumps(report[key], sort_keys=True) != json.dumps(value, sort_keys=True):
            raise ValueError(f"unexpected {key}")


def exercise(player, output, revision):
    start = datetime.now(timezone.utc)
    run = uuid.uuid4().hex
    private = output / "settlement-private"
    private.mkdir(parents=True)
    with tempfile.TemporaryDirectory(dir=private) as tmp:
        folder = Path(tmp)
        env = dict(os.environ, GG_SETTLEMENT_RUN=run, GG_SETTLEMENT_DIR=str(folder))
        command = [str(player), "-batchmode", "-nographics", "--settlement-regression",
                   "-logFile", str(private / "player.log")]
        with subprocess.Popen(command, cwd=player.parent, env=env) as proc:
            try:
                checkpoints = run_servers(folder)
                if proc.wait(timeout=60):
                    raise RuntimeError("Player failed")
            finally:
                if proc.poll() is None:
                    proc.kill()
                    proc.wait()
        data = json.loads((folder / "client.json").read_text(encoding="utf-8-sig"))
        if data["run"] != run:
            raise ValueError("stale client report")
        report = dict(run=run, unity=data["unity"], revision=revision, sqlite=sqlite3.sqlite_version,
                      python=sys.version.split()[0], startedUtc=start.isoformat(),
                      finishedUtc=datetime.now(timezone.utc).isoformat(),
                      checkpoints=checkpoints, events=data["events"])
        validate(report, revision)
        public = output / "public"
        public.mkdir(exist_ok=True)
        (public / "settlement.json").write_bytes((json.dumps(report, indent=2) + "\n").encode())
        print("Settlement passed: 1 Player, 3 server processes, 11 observations, 3 receipts, balance 21")


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--serve":
        serve(Path(sys.argv[2]), int(sys.argv[3]))
    else:
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument("--output", required=True, type=Path)
        args = parser.parse_args()
        repo = Path(__file__).resolve().parents[2]
        rev = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip()
        exercise(repo / "unity_project/output/showcase/GGFrameworkDemo.exe", args.output.resolve(), rev)
