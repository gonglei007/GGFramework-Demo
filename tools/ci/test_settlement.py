"""Exercise real process deaths on hosted runners, and reject tampered evidence."""
from concurrent.futures import ThreadPoolExecutor
from copy import deepcopy
import json
from pathlib import Path
import socket
import tempfile
import time
import unittest

from settlement import run_servers, validate


def run_client(folder):
    events = []
    version = balance = 0
    for epoch, requests in enumerate((
        ("snapshot", "award m1 red"),
        ("snapshot", "award m1 red", "award m2 blue"),
        ("snapshot", "award m2 blue", "award m1 red", "award m2 red", "award m3 gold", "snapshot"),
    ), 1):
        path = folder / f"ready-{epoch}"
        deadline = time.monotonic() + 30
        while not path.exists():
            if time.monotonic() >= deadline:
                raise TimeoutError("server not listening")
            time.sleep(.02)
        with socket.create_connection(("127.0.0.1", int(path.read_text())), timeout=15) as client:
            with client.makefile("rb") as stream:
                for request in requests:
                    client.sendall(request.encode() + b"\n")
                    try:
                        raw = stream.readline()
                    except ConnectionResetError:
                        raw = None
                    data = json.loads(raw) if raw else dict(kind="unknown", version=-1, balance=-1)
                    if data["version"] > version:
                        version, balance = data["version"], data["balance"]
                    events.append(dict(generation=epoch, request=request, outcome=data["kind"],
                                       receivedVersion=data["version"], receivedBalance=data["balance"],
                                       shownVersion=version, label=str(balance)))
    return events


class SettlementTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with tempfile.TemporaryDirectory() as tmp, ThreadPoolExecutor(1) as pool:
            server = pool.submit(run_servers, Path(tmp))
            events = run_client(Path(tmp))
            cls.sample = dict(events=events, checkpoints=server.result(), revision="b" * 40,
                              run="c" * 32, unity="6000.7.0f1")

    def test_restart_and_replay(self):
        validate(self.sample, "b" * 40)
        self.assertEqual(self.sample["events"][7]["label"], "17")

    def test_reject_missing_or_changed_trace(self):
        for where, index, key, value in [
                ("checkpoints", 0, "exit", 0), ("checkpoints", 1, "ledger", []),
                ("checkpoints", 2, "ledger", self.sample["checkpoints"][2]["ledger"] * 2),
                ("events", 4, "outcome", "applied"), ("events", 6, "label", "24"),
                ("events", 7, "shownVersion", 1), ("events", 8, "outcome", "replay"),
                ("events", 10, "receivedBalance", 22)]:
            changed = deepcopy(self.sample)
            changed[where][index][key] = value
            with self.subTest(where=where, index=index), self.assertRaises(ValueError):
                validate(changed, "b" * 40)
        with self.assertRaises(ValueError):
            validate(dict(self.sample, events=self.sample["events"][:-1]), "b" * 40)
        with self.assertRaises(ValueError):
            validate(self.sample, "a" * 40)
