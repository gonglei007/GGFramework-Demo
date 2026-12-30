"""Verify the actual StartupFlow observations made by the D3D11 Player."""
import re

from win_probe import main


def checkpoints():
    first = "config"
    waiting = "config,session"
    all_stages = "config,session,lobby"
    # Point, state, stage, completed, error, calls, releases since previous ping,
    # living objects, current responses, destroyed hosts, handoffs, rejected stale results.
    live = "4.session,4.lobby"
    for row in [
        ("invalid", "Failed", "config", 0, "InvalidDataException", first, "", 0, "", 0, 0, 0),
        ("rollback", "Failed", "lobby", 2, "InvalidOperationException", all_stages,
         "2.lobby,2.session,2.config", 0, "", 0, 0, 0),
        ("waiting", "Running", "session", 1, "", waiting, "", 1, "", 0, 0, 0),
        ("cancel", "Cancelled", "session", 1, "", waiting, "3.config", 0, "", 0, 0, 0),
        ("ready", "Succeeded", "", 3, "", all_stages, "4.config", 2, live, 0, 1, 0),
        ("late", "Cancelled", "session", 1, "", waiting, "3.session", 2, live, 0, 1, 1),
        ("exit", "Succeeded", "", 3, "", all_stages, "4.lobby,4.session", 0, "", 1, 1, 1),
        ("closing", "Running", "session", 1, "", waiting, "", 1, "", 1, 1, 1),
        ("closed", "Cancelled", "session", 1, "", waiting, "5.config,5.session", 0, "", 2, 1, 2),
    ]:
        point, state, stage, completed, error, calls, freed, count, responses, hosts, transfers, stale = row
        yield dict(point=point, state=state, stage=stage, completed=completed, error=error, entered=calls,
                   released=freed, objects=count, responses=responses, listeners=2 if responses else 0,
                   ownersDestroyed=hosts, transfers=transfers, staleRejected=stale, cancellations=stale)


def validate(data, run):
    if not re.fullmatch("[0-9a-f]{32}", run) or set(data) != {"unity", "run", "graphics", "samples"}:
        raise ValueError("boot trace shape")
    if data["run"] != run or data["unity"] != "6000.7.0f1" or data["graphics"] != "Direct3D11":
        raise ValueError("boot identity")
    expected = list(checkpoints())
    if len(data["samples"]) != len(expected):
        raise ValueError("missing checkpoint")
    for actual, wanted in zip(data["samples"], expected):
        if actual != wanted or any(type(actual[k]) is not type(v) for k, v in wanted.items()):
            raise ValueError(f"boot checkpoint {wanted['point']}: {actual!r}")


if __name__ == "__main__":
    main("boot", validate, "StartupFlow passed: dependencies, rollback, retry, late results and both exits")
