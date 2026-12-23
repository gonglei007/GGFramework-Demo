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


def validate(data, revision):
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
    print(data["unity"], data["cpu"], data["gpu"], data["driver"])
    for key, group in groups.items():
        cpu = series(group, "cpuMs")
        print(*key, "CPU P50/P95 ms", round(median(cpu), 4), round(p95(cpu), 4),
              "interval P95 ms", round(p95(series(group, "intervalMs")), 4),
              "frame GC B", median(series(group, "frameGc")), "draws", median(series(group, "draws")))


if __name__ == "__main__":
    main()
