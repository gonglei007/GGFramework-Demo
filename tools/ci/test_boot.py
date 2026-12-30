import unittest

from boot import checkpoints, validate


class BootChecks(unittest.TestCase):
    def setUp(self):
        self.run = "a" * 32
        self.data = dict(run=self.run, unity="6000.7.0f1", graphics="Direct3D11", samples=list(checkpoints()))

    def test_complete_and_bound_to_launch(self):
        validate(self.data, self.run)
        with self.assertRaises(ValueError):
            validate(self.data, "b" * 32)
        self.data["samples"].pop()
        with self.assertRaises(ValueError):
            validate(self.data, self.run)

    def test_faults_and_ownership(self):
        for index, changes in [(0, dict(entered="config,session")), (1, dict(released="2.config,2.session")),
                               (2, dict(objects=True)), (3, dict(state="Running")), (4, dict(transfers=2)),
                               (5, dict(responses="3.session,4.lobby")), (6, dict(listeners=1)),
                               (7, dict(ownersDestroyed=0)), (8, dict(cancellations=1)),
                               (8, dict(staleRejected=1)), (8, dict(objects=1))]:
            with self.subTest(index=index, changes=changes), self.assertRaises(ValueError):
                rows = list(checkpoints())
                rows[index].update(changes)
                validate(dict(self.data, samples=rows), self.run)
