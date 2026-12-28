"""Faults a final empty cache would miss."""
import unittest

from leases import validate


def sample():
    return dict(run="c"*32, unity="6000.7.0f1", graphics="Direct3D11", trials=[
        dict(first=first, order="RCXNL", reads=2, pending=True, cancelled=0,
             obsolete=0, oldDone=0, done=1, map=1, quest=1, shared=True, holds=2,
             oldGone=True, current=True, remaining=1, survivor=True, finalHolds=0,
             entries=0, copyGone=True, originalAlive=True, unloaded=True)
        for first in ("map", "quest")])


class LeaseGate(unittest.TestCase):
    def test_valid(self):
        validate(sample(), "c"*32)

    def test_wrong_execution_or_missing_trial(self):
        for key, value in dict(run="d"*32, graphics="Null", unity="unknown", trials=[]).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate({**sample(), key: value}, "c"*32)

    def test_wrong_order_duplicate_read_or_stale_delivery(self):
        self.reject(first="map", order="RCXLN", reads=3, pending=False, cancelled=1,
                    obsolete=1, oldDone=1, done=2, map=True, quest=0, current=False, oldGone=False)

    def test_lifetime_errors(self):
        self.reject(shared=False, holds=3, remaining=0, survivor=False, finalHolds=1, entries=1,
                    copyGone=False, originalAlive=False, unloaded=False)

    def reject(self, **fields):
        for key, value in fields.items():
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, key):
                data = sample()
                data["trials"][1][key] = value
                validate(data, data["run"])
