"""Check real GGAudio playback, pause gates and scene ownership on the D3D11 Player."""
import math
import re

from win_probe import main


def check(condition, label):
    if not condition:
        raise ValueError(label)


def validate(data, run):
    check(data["run"] == run and re.fullmatch("[a-f0-9]{32}", run)
          and data["unity"] == "6000.7.0f1" and data["graphics"] == "Direct3D11", "Player identity")
    check(data["frequency"] == 24000 and type(data["outputRate"]) is int and data["outputRate"] > 0,
          "sample rates")
    check(type(data["scenesBefore"]) is int and type(data["scenesAfter"]) is int
          and data["scenesBefore"] == data["scenesAfter"] > 0 and len(data["trials"]) == 2, "scene baseline")
    for i, t in enumerate(data["trials"], 1):
        at = f"round {i}: "
        for key in ("round", "capacity", "active", "pausedEffects", "resumedEffects", "duringSwitch",
                    "oldSources", "newSources", "sharedBefore", "sharedAfter", "remaining"):
            check(type(t[key]) is int, at + key)
        check(t["round"] == i and t["firstGate"] == ("pause" if i == 1 else "focus"), at + "order")
        for key in ("aStart", "bStart", "cAfter", "bAfter", "before", "paused", "held", "partial",
                    "unpaused", "resumed", "beforeUnload", "afterUnload"):
            check(type(t[key]) is int and 0 < t[key] < 20 * data["frequency"], at + key)
        check(t["capacity"] == t["active"] == 2 and (t["pair"], t["replaced"]) == ("AB", "CB")
              and t["bAfter"] > t["bStart"] and t["bAfter"] > t["cAfter"], at + "voice stealing")
        check(type(t["holdSeconds"]) in (int, float) and math.isfinite(t["holdSeconds"])
              and t["holdSeconds"] >= .48, at + "hold window")
        check(t["before"] <= t["paused"] == t["held"] == t["partial"] <= t["unpaused"] < t["resumed"]
              and t["pausedPlaying"] is t["heldPlaying"] is t["partialPlaying"] is False
              and t["resumedPlaying"] is True, at + "loop cursor")
        check(t["pausedEffects"] == t["resumedEffects"] == 0
              and t["blockedBoth"] is t["blockedPartial"] is True, at + "effect gating")
        check(t["oldLoaded"] is t["newLoaded"] is True and t["duringSwitch"] == 2
              and t["temporaryBefore"] is True and t["sharedBefore"] == 4, at + "scene overlap")
        check(t["oldDisposed"] is t["staleRejected"] is t["oldUnloaded"] is True
              and t["oldSources"] == 0 and t["temporaryAfter"] is False, at + "old owner")
        check(t["newPlaying"] is True and t["sharedAfter"] == 4
              and t["afterUnload"] > t["beforeUnload"], at + "shared clip")
        check(t["nextUnloaded"] is True and t["newSources"] == t["remaining"] == 0, at + "cleanup")


if __name__ == "__main__":
    main("audio", validate, "Audio passed: 2 voice steals, both gate orders, 4 scene unloads and no owned objects left")
