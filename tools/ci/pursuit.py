"""Replay NavMesh observations from the Windows development Player."""
from itertools import groupby
import math
import re

from win_probe import main

PHASES = ("direct", "approach", "carve", "detour", "around", "lost", "idle",
          "reacquired", "return", "arrived")


def check(ok, label):
    if not ok:
        raise ValueError(label)


def validate(data, run):
    check(data["run"] == run and re.fullmatch("[0-9a-f]{32}", run)
          and data["unity"] == "6000.7.0f1" and data["graphics"] == "Direct3D11", "Player identity")
    rounds = [(k, list(g)) for k, g in groupby(data["samples"], lambda r: r["round"])]
    check([k for k, _ in rounds] == [1, 2] and data["cleanups"] == 2, "two rounds and cleanups")
    for cycle, rows in rounds:
        sign = 1 if cycle == 1 else -1
        groups = [(k, list(g)) for k, g in groupby(rows, lambda r: r["phase"])]
        check(tuple(k for k, _ in groups) == PHASES, "phase order")
        phases = dict(groups)
        check(len(rows) <= 320 and len(phases["idle"]) >= 12 and
              all(len(phases[p]) == 1 for p in ("direct", "detour", "lost", "reacquired", "arrived")),
              "phase count")
        prev = (-6, 0)
        for tick, row in enumerate(rows, 1):
            p = row["phase"]
            at = f"round {cycle}, tick {tick} ({p}): "
            check(all(type(row[k]) is int for k in ("tick", "round", "target", "corners"))
                  and all(type(row[k]) in (int, float) and math.isfinite(row[k])
                          for k in ("x", "z", "length", "goalX"))
                  and all(type(row[k]) is bool for k in ("active", "stopped", "bound", "blocked")),
                  at + "schema")
            x, z = sign * row["x"], row["z"]
            check(row["tick"] == tick and row["bound"] and abs(x) <= 7 and abs(z) <= 6, at + "binding")
            dx = math.dist((x, z), prev)
            check(dx <= .22, at + "teleport")
            if p in ("direct", "detour", "carve", "lost", "idle", "reacquired", "arrived"):
                check(dx <= .002, at + "drift")
            prev = x, z
            expected = 0 if p in ("lost", "idle") else 2 if p in ("reacquired", "return", "arrived") else 1
            check(row["target"] == expected, at + "target")
            stopped = p in ("carve", "lost", "idle", "arrived")
            check(row["stopped"] is stopped and row["active"] is not stopped, at + "stale path")
            if stopped:
                check(row["corners"] in (0, 1) and row["goalX"] == row["length"] == 0, at + "path reset")
            else:
                goal = 6 if expected == 1 else -6
                check(abs(sign * row["goalX"] - goal) < .01 and row["corners"] >= 2
                      and math.hypot(goal - x, z) - .05 <= row["length"] < 20, at + "path endpoint")
            if p in ("direct", "approach", "reacquired", "return", "arrived"):
                check(not row["blocked"], at + "open corridor")
            if p in ("detour", "around", "lost"):
                check(row["blocked"] and math.hypot(max(abs(x)-1, 0), max(abs(z)-2, 0)) >= .40,
                      at + "gate clearance")
            if p in ("direct", "approach"):
                check(abs(z) < .02, at + "direct movement")
        resting = phases["lost"] + phases["idle"] + phases["reacquired"]
        check(all(math.hypot(r["x"]-resting[0]["x"], r["z"]-resting[0]["z"]) <= .002
                  for r in resting), "idle drift")
        check(phases["carve"][-1]["blocked"] and not phases["idle"][-1]["blocked"], "carving transitions")
        direct, detour, back = (phases[p][0] for p in ("direct", "detour", "reacquired"))
        check(direct["corners"] == 2 and abs(direct["length"] - 12) < .02, "initial route")
        check(-4.03 <= sign * detour["x"] <= -3.75 and detour["corners"] >= 4
              and detour["length"] > 6 - sign * detour["x"] + 1, "replanned route")
        check(4 <= sign * back["x"] < 5.5 and back["corners"] == 2
              and abs(back["length"] - math.hypot(sign * back["x"] + 6, back["z"])) < .03, "new route")
        check(any(abs(r["x"]) < .2 and abs(r["z"]) < 1.8 for r in phases["return"]), "gate reused")
        check(math.hypot(sign * rows[-1]["x"] + 6, rows[-1]["z"]) <= .25, "arrival")


if __name__ == "__main__":
    main("pursuit", validate, "Pursuit passed: mirrored chases, carving, loss, recovery and cleanup")
