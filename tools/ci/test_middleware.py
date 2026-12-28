"""Reject plausible end states that hide callback and shutdown faults."""
import unittest

from middleware import validate


def sample():
    row = dict(exitAt="Initializing", previousEvents="", previousStarts=1, previousLogins=0,
               busyRejected=True, failedCleanly=True, retryIsolated=True, lateIsolated=True,
               duplicateIsolated=True, starts=2, logins=1, events="InitializationFailed,Initialized,LoginSucceeded",
               identity="current", posted=4, pumped=4, workers=True, ownerOnly=True, disposed=2,
               destroyed=2, queued=0, closed=True, detached=True)
    return dict(run="e"*32, unity="6000.7.0f1", graphics="Direct3D11", trials=[
        row, dict(row, exitAt="LoggingIn", previousEvents="Initialized", previousLogins=1, posted=5, pumped=5)])


class MiddlewareGate(unittest.TestCase):
    def test_valid(self):
        validate(sample(), "e"*32)

    def test_execution(self):
        for key, value in dict(run="a"*32, unity="old", graphics="Null", trials=[]).items():
            with self.subTest(field=key), self.assertRaises(ValueError):
                validate({**sample(), key: value}, "e"*32)

    def reject(self, **changes):
        for key, value in changes.items():
            with self.subTest(field=key), self.assertRaisesRegex(ValueError, key):
                data = sample()
                data["trials"][1][key] = value
                validate(data, data["run"])

    def test_wrong_session_or_reentry(self):
        self.reject(exitAt="Initializing", previousEvents="", previousStarts=0, previousLogins=0,
                    busyRejected=False, failedCleanly=False, retryIsolated=False, lateIsolated=False,
                    duplicateIsolated=False, starts=3, logins=True, events="Initialized,LoginSucceeded",
                    identity="retired")

    def test_incomplete_delivery_or_teardown(self):
        self.reject(posted=4, pumped=4, workers=False, ownerOnly=False, disposed=3, destroyed=1,
                    queued=1, closed=False, detached=False)
