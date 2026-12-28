"""Check the lifecycle of one pooled traveller in six independently loaded rooms."""
import re

from win_probe import main


def match(row, label, **expected):
    for key, value in expected.items():
        observed = row.get(key)
        if type(observed) is not type(value) or observed != value:
            raise ValueError(f"{label} {key}: expected {value!r}, saw {observed!r}")


def validate(data, run):
    if not re.fullmatch("[a-f0-9]{32}", run) or type(data["before"]) is not int or data["before"] < 1:
        raise ValueError("run ID or baseline")
    match(data, "host", run=run, unity="6000.7.0f1", graphics="Direct3D11",
          after=data["before"], hostActive=True, created=1, pooled=0, listeners=0, destroyed=True,
          actorEvents="AESD" + "ED" * 5 + "X")
    if len(data["visits"]) != 6:
        raise ValueError("missing or duplicate visits")
    checkpoints = {}
    for n, key in enumerate("ABABAB", 1):
        if n == 4:
            checkpoints.clear()
        x, hp = checkpoints.get(key, (0, 100))
        match(data["visits"][n-1], f"visit {n}", round=1 if n <= 3 else 2, key=key, ticket=n,
              events="LRHU", roots=1, loaded=data["before"]+1, after=data["before"], rootGone=True,
              sameInstance=True, hits=1, idleHits=0, idleBlocked=True, staleBlocked=n > 1,
              parked=True, idle=1, idleX=0, idleHp=0, restored=key in checkpoints,
              x=x, hp=hp, dx=n, savedX=x+n, savedHp=hp-5*n)
        checkpoints[key] = x+n, hp-5*n


if __name__ == "__main__":
    main("lifecycle", validate, "Scene lifecycle passed: six unloads, one pooled actor, two checkpoint returns")
