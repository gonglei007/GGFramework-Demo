"""Validate raw Windows development Player samples. No cross-machine FPS threshold."""
import argparse
from collections import defaultdict
from datetime import datetime
import json
import math
from pathlib import Path
import re
from statistics import median


def require(test, message):
    if not test:
        raise ValueError(message)


def p95(values):
    return sorted(values)[math.ceil(.95 * len(values)) - 1]


def validate_transitions(rows):
    order = [(r, v) for r in range(4) for v in ("AB" if r % 2 == 0 else "BA")]
    if not isinstance(rows, list) or len(rows) != len(order):
        raise ValueError("missing additive loads")
    hashes = set()
    for row, (rnd, side) in zip(rows, order):
        base = side == "A"
        expected = dict(round=rnd, objects=512, quads=512 if base else 128,
                        litPixels=131072, textureAfterExit=int(base), liveAfterCleanup=0)
        if row["variant"] != side or any(type(row[k]) is not int or row[k] != v for k, v in expected.items()):
            raise ValueError("room order, workload or lifetime")
        for k in ("uploadBytes", "textureBytes", "retainedBytes"):
            if type(row[k]) is not int or row[k] < 0:
                raise ValueError("invalid texture size")
        # Object size can change after upload. Check payload and ownership, not allocator overhead.
        payload = 1024 * 1024 * 4
        if (min(row["uploadBytes"], row["textureBytes"]) < payload
                or (row["retainedBytes"] < payload if base else row["retainedBytes"] != 0)):
            raise ValueError("texture ownership")
        if not re.fullmatch("[0-9a-f]{32}", row["pixels"]):
            raise ValueError("room readback")
        hashes.add(row["pixels"])
        for k, count in (("sliceMs", 1 if base else 8), ("renderMs", 100), ("draws", 100)):
            if not isinstance(row[k], list) or len(row[k]) != count:
                raise ValueError("incomplete " + k)
        times = [row[k] for k in ("loadMs", "readyMs", "unloadMs")] + row["sliceMs"] + row["renderMs"]
        if not all(type(x) in (float, int) and math.isfinite(x) and x > 0 for x in times):
            raise ValueError("room clock")
        if row["readyMs"] < row["loadMs"] + sum(row["sliceMs"]):
            raise ValueError("ready before spawn")
        if not all(type(x) is int and x >= 0 for x in row["draws"]) or median(row["draws"]) < row["quads"]:
            raise ValueError("layer draws")
    draws = {v: [median(row["draws"]) for row in rows if row["variant"] == v] for v in "AB"}
    if len(hashes) != 1 or not all(a > b for a, b in zip(draws["A"], draws["B"])):
        raise ValueError("layer equivalence or draw reduction")


def validate(data, revision):
    validate_transitions(data.get("transitions"))
    require(data["revision"] == revision and re.fullmatch("[0-9a-f]{40}", revision), "wrong commit")
    require(data["unity"] == "6000.7.0f1" and data["backend"] == "Windows x64 Mono Development"
            and "Windows" in data["os"] and "Direct3D 11" in data["driver"] and data["gpu"].strip()
            and data["cpu"].strip(), "wrong Player environment")
    require((data["width"], data["height"], data["warmup"], data["frames"], data["vSync"],
             data["targetFps"]) == (1280, 720, 16, 100, 0, -1), "wrong sample settings")
    start, end = (datetime.fromisoformat(data[k].replace("Z", "+00:00")) for k in ("startedUtc", "finishedUtc"))
    require(start.tzinfo and end.tzinfo and end > start, "invalid clock")
    require(data["frameProbe"] >= 65536 and data["threadProbe"] >= 0, "allocation counter calibration")
    groups = defaultdict(list)
    order = [(case, r, v) for case in ("pool", "ui", "effects", "grid")
             for r in range(4) for v in ("AB" if r % 2 == 0 else "BA")]
    require(len(data["blocks"]) == len(order), "incomplete rounds")
    for block, key in zip(data["blocks"], order):
        case, rnd, side = key
        require((block["scenario"], block["round"], block["variant"]) == key, "wrong order")
        require(block["liveAfterUnload"] == 0, "resource lifetime")
        require(block["work"] == (38400 if case == "grid" else 12800), "workload")
        require(block["created"] == (12800 if case == "pool" and side == "A" else 0), "pool")
        require(block["dirty"] == ({"A": 12800, "B": 1600}[side] if case == "ui" else 0), "UI")
        require(block["loads"] == (12800 if case == "effects" and side == "A" else 0), "resource")
        for field in ("cpuMs", "intervalMs", "allocated", "draws", "frameGc"):
            seq = block[field]
            require(len(seq) == 100 and all(type(x) in (int, float) and math.isfinite(x) and x >= 0
                    for x in seq), field)
            if field in ("allocated", "draws", "frameGc"):
                require(all(type(x) is int for x in seq), field)
        require(all(i >= c > 0 for i, c in zip(block["intervalMs"], block["cpuMs"])), "frame clock")
        require(math.isfinite(block["prepareMs"]) and block["prepareMs"] >= 0, "setup time")
        if case == "effects":
            require(math.isfinite(block["loadReadyMs"]) and
                    block["loadReadyMs"] >= block["loadCallMs"] > 0, "load timing")
        if case == "grid":
            require(block["litPixels"] == 98304 and re.fullmatch("[a-f0-9]{32}", block["pixels"]),
                    "blank or incomplete grid")
        groups[case, side].append(block)
    a, b = groups["grid", "A"], groups["grid", "B"]
    require(len({block["pixels"] for block in a + b}) == 1, "render changed")
    require(all(median(x["draws"]) >= 384 and 0 < median(y["draws"]) < median(x["draws"])
                for x, y in zip(a, b)), "draw submission")
    return groups


def series(group, field):
    return [value for block in group for value in block[field]]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", type=Path)
    parser.add_argument("--revision", required=True)
    args = parser.parse_args()
    data = json.loads(args.path.read_text(encoding="utf-8-sig"))
    groups = validate(data, args.revision)
    for row in data["transitions"]:
        print("room", row["round"], row["variant"], "ready/max spawn slice ms", row["readyMs"],
              max(row["sliceMs"]), "draws", median(row["draws"]), "retained B", row["retainedBytes"])
    print(data["unity"], data["cpu"], data["gpu"], data["driver"])
    for key, group in groups.items():
        cpu = series(group, "cpuMs")
        print(*key, "CPU P50/P95 ms", round(median(cpu), 4), round(p95(cpu), 4),
              "interval P95 ms", round(p95(series(group, "intervalMs")), 4),
              "frame GC B", median(series(group, "frameGc")), "draws", median(series(group, "draws")))


if __name__ == "__main__":
    main()
