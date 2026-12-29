"""Summarize native compiler concurrency before discarding the isolated Android build."""
import argparse
import hashlib
import json
from pathlib import Path


def profile(files, limit):
    if limit < 1:
        raise ValueError("Expected a positive Bee thread limit")
    edges = []
    digests = []
    for file in files:
        data = file.read_bytes()
        before = len(edges)
        # Unity writes comma-prefixed trace rows with a trailing comma, not a JSON array.
        for line in data.decode("utf-8-sig").splitlines():
            if '"C_Android_arm64"' not in line:
                continue
            event = json.loads(line.strip().strip(","))
            if event.get("name") != "C_Android_arm64" or event.get("ph") != "X":
                continue
            start, duration = event["ts"], event["dur"]
            if not (isinstance(start, int) and start > 0 and isinstance(duration, int) and duration > 0):
                raise ValueError("Invalid ARM64 compiler timing")
            edges.extend(((start, 1), (start + duration, -1)))
        if len(edges) > before:
            digests.append(hashlib.sha256(data).hexdigest())

    active = peak = 0
    for _, delta in sorted(edges):  # End before start for touching half-open intervals.
        active += delta
        peak = max(active, peak)
    return dict(limit=limit, jobs=len(edges) // 2, peak=peak, traces=digests,
                observed=bool(peak), withinLimit=bool(peak) and peak <= limit)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bee", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("limit", type=int)
    args = parser.parse_args()
    stats = profile(sorted(args.bee.glob("backend*.traceevents")), args.limit)
    args.output.write_text(json.dumps(stats, indent=2) + "\n", encoding="utf-8")
    print("Bee ARM64 compiler:", stats["jobs"], "events, peak", stats["peak"], "limit", args.limit)
    # A clean checkout may still hit a shared cache. Don't count this as evidence of load.
    if stats["observed"] and not stats["withinLimit"]:
        raise ValueError("Native compiler exceeded its configured limit")


if __name__ == "__main__":
    main()
