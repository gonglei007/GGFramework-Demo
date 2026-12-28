"""Validate both loader orders and a failing shutdown in the actual Win64 Player."""
import re

from win_probe import main


def expect(row, **values):
    for key, value in values.items():
        if type(row.get(key)) is not type(value) or row[key] != value:
            raise ValueError(f"{key}: expected {value!r}, got {row.get(key)!r}")


def validate(data, run):
    if not re.fullmatch("[0-9a-f]{32}", run):
        raise ValueError("invalid run")
    expect(data, run=run, graphics="Direct3D11", unity="6000.7.0f1")
    if len(data["trials"]) != 2:
        raise ValueError("both loader orders required")
    for errors, (first, second) in enumerate([("memory", "file"), ("file", "memory")]):
        trial = data["trials"][errors]
        expect(trial, first=first, second=second, firstResult="fire/flame", secondResult="fire/flame",
               memoryReads=2, fileReads=2, rejected=2, ignored=3, errors=errors, releases=3,
               isolated=True, replaced=True, invalidated=True, stopped=True, order="left,right,guard,left,module")
        rows = trial["samples"]
        if len(rows) != 4:
            raise ValueError("missing lifetime checkpoints")
        expect(rows[0], stage="open", listeners=2, objects=2, left=1, right=1, next=0, displayed="fire/flame")
        expect(rows[1], stage="close", listeners=1, objects=1, left=1, right=2, next=0, displayed="")
        expect(rows[2], stage="replace", listeners=1, objects=1, left=1, right=2, next=1, displayed="fire/flame")
        expect(rows[3], stage="stop", listeners=0, objects=0, left=1, right=2, next=1, displayed="")


if __name__ == "__main__":
    main("scopes", validate, "Scopes passed: interchangeable readers, isolated pages and complete teardown")
