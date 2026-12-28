"""Verify two actual channel sessions interrupted at different stages."""
import re

from win_probe import main


def expect(row, label, **fields):
    for key, expected in fields.items():
        value = row.get(key)
        if type(value) is not type(expected) or value != expected:
            raise ValueError(f"{label} {key}: wanted {expected!r}, got {value!r}")


def validate(data, run):
    if not re.fullmatch("[a-f0-9]{32}", run):
        raise ValueError("run ID")
    expect(data, "player", run=run, unity="6000.7.0f1", graphics="Direct3D11")
    if not isinstance(data["trials"], list) or len(data["trials"]) != 2:
        raise ValueError("expected both shutdown stages")
    for i, stage in enumerate(("Initializing", "LoggingIn")):
        expect(data["trials"][i], stage, exitAt=stage, previousEvents="Initialized" if i else "",
               previousStarts=1, previousLogins=i, busyRejected=True, failedCleanly=True,
               retryIsolated=True, lateIsolated=True, duplicateIsolated=True,
               starts=2, logins=1, events="InitializationFailed,Initialized,LoginSucceeded",
               identity="current", posted=4+i, pumped=4+i, workers=True, ownerOnly=True,
               disposed=2, destroyed=2, queued=0, closed=True, detached=True)


if __name__ == "__main__":
    main("middleware", validate, "Middleware passed: interrupted initialization and login, four hosts released")
