"""Validate two release orders for shared resources in the actual Windows Player."""
import re

from win_probe import main


def expect(row, label, **fields):
    for key, value in fields.items():
        actual = row.get(key)
        if type(actual) is not type(value) or actual != value:
            raise ValueError(f"{label} {key}: wanted {value!r}, got {actual!r}")


def validate(data, run):
    if not re.fullmatch("[a-f0-9]{32}", run):
        raise ValueError("invalid run")
    expect(data, "player", run=run, unity="6000.7.0f1", graphics="Direct3D11")
    if not isinstance(data["trials"], list) or len(data["trials"]) != 2:
        raise ValueError("expected two release orders")
    for first, row in zip(("map", "quest"), data["trials"]):
        expect(row, first, first=first, order="RCXNL", reads=2, pending=True, cancelled=0,
               obsolete=0, oldDone=0, done=1, map=1, quest=1, shared=True, holds=2,
               oldGone=True, current=True, remaining=1, survivor=True, finalHolds=0,
               entries=0, copyGone=True, originalAlive=True, unloaded=True)


if __name__ == "__main__":
    main("leases", validate, "Shared leases passed: two cancellations, two late deliveries, both release orders")
