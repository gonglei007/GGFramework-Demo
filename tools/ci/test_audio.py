"""Synthetic observations test the gate, never the Player."""
import unittest

from audio import validate


def observations():
    return dict(run="a"*32, unity="6000.7.0f1", graphics="Direct3D11", frequency=24000,
                outputRate=48000, scenesBefore=1, scenesAfter=1, trials=[
                    dict(round=idx, firstGate=gate, capacity=2, active=2, pair="AB", replaced="CB",
                         aStart=8300, bStart=8300, cAfter=6000, bAfter=14300, before=14300,
                         paused=14300, held=14300, partial=14300, unpaused=14300, resumed=20100, holdSeconds=.51,
                         pausedPlaying=False, heldPlaying=False, partialPlaying=False, resumedPlaying=True,
                         pausedEffects=0, resumedEffects=0, blockedBoth=True, blockedPartial=True,
                         oldLoaded=True, newLoaded=True, duringSwitch=2, temporaryBefore=True, sharedBefore=4,
                         oldDisposed=True, staleRejected=True, oldUnloaded=True, oldSources=0, temporaryAfter=False,
                         newPlaying=True, sharedAfter=4, beforeUnload=4800, afterUnload=9600,
                         nextUnloaded=True, newSources=0, remaining=0)
                    for idx, gate in enumerate(("pause", "focus"), 1)])


class Audio(unittest.TestCase):
    def test_control(self):
        validate(observations(), "a"*32)

    def test_identity_and_scene_balance(self):
        for field, value in [("run", "b"*32), ("frequency", 8000), ("outputRate", 0),
                             ("scenesAfter", 2), ("trials", observations()["trials"][:1])]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                validate(dict(observations(), **{field: value}), "a"*32)

    def reject(self, changes):
        for field, value in changes.items():
            with self.subTest(field=field), self.assertRaises(ValueError):
                data = observations()
                data["trials"][1][field] = value
                validate(data, "a"*32)

    def test_replacement(self):
        self.reject(dict(active=3, replaced="AC", bAfter=8300, cAfter=0, aStart=True))

    def test_dual_gate(self):
        self.reject(dict(firstGate="pause", holdSeconds=.02, pausedEffects=1, resumedEffects=1,
                         held=14400, partial=0, partialPlaying=True, unpaused=0, resumed=6000,
                         resumedPlaying=False, blockedPartial=False, blockedBoth=False))

    def test_unload_and_ownership(self):
        self.reject(dict(temporaryBefore=False, temporaryAfter=True, sharedAfter=3, newPlaying=False,
                         oldSources=1, oldLoaded=False, oldUnloaded=False, staleRejected=False,
                         newSources=1, remaining=1, nextUnloaded=False, afterUnload=4800))
