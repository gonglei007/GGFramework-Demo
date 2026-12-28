"""Fixed reference sequence and broken lifecycle observations, without launching Unity."""
import unittest

from lifecycle import validate


def sample():
    states = [(0, 100, 1, 95), (0, 100, 2, 90), (1, 95, 4, 80),
              (0, 100, 4, 80), (0, 100, 5, 75), (4, 80, 10, 50)]
    return dict(run="a"*32, unity="6000.7.0f1", graphics="Direct3D11", before=1, after=1,
                hostActive=True, created=1, pooled=0, listeners=0, destroyed=True,
                actorEvents="AESDEDEDEDEDEDX", visits=[
                    dict(round=i//3+1, key="AB"[i%2], ticket=i+1, events="LRHU", roots=1,
                         loaded=2, after=1, rootGone=True, sameInstance=True, parked=True,
                         hits=1, idleHits=0, idle=1, idleBlocked=True, staleBlocked=i!=0,
                         idleX=0, idleHp=0, restored=i in (2,5), x=x, hp=hp, dx=i+1, savedX=nx, savedHp=nh)
                    for i,(x,hp,nx,nh) in enumerate(states)])


class Lifecycle(unittest.TestCase):
    def test_valid(self):
        validate(sample(), "a"*32)

    def test_identity_and_shutdown(self):
        for key, value in dict(run="b"*32, actorEvents="AESD"*6+"X", created=2, pooled=1,
                               listeners=1, hostActive=False, after=2, destroyed=False, visits=[]).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate({**sample(), key:value}, "a"*32)

    def test_bad_transition_even_if_final_scene_count_matches(self):
        for key, value in dict(round=1, ticket=3, key="A", events="LRUH", loaded=1, after=2,
                               parked=False, sameInstance=False, rootGone=False, hits=2, idleHits=1,
                               idleX=4, idleHp=80, idleBlocked=False, staleBlocked=False, restored=False,
                               x=5, hp=75, dx=True, savedX=11, savedHp=49).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                data = sample()
                data["visits"][5][key] = value
                validate(data, data["run"])

    def test_no_cross_round_restore(self):
        data = sample()
        data["visits"][3].update(restored=True, x=2, hp=90)
        with self.assertRaises(ValueError):
            validate(data, data["run"])
