"""Derive the no-CsAsync test profile in a disposable clone only."""
import argparse
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PACKAGE = "com.gonglei.csasync"
STAGES = ("sample-bundles", "editor-smoke", "editor-startup", "windows-player-build",
          "player-smoke", "player-startup")
ASSEMBLIES = ("CsAsync.dll", "CsAsync.Unity.dll", "GGFramework.Demo.Orchestration.CsAsync.dll")


def coroutine_profile(contract):
    by_name = {s["name"]: s for s in contract["stages"]}
    contract["stages"] = [by_name[name] for name in STAGES]
    for host in ("editor", "player"):
        startup = by_name[host + "-startup"]["reports"][0]
        required = startup["required"]
        # Only the optional serial button and dedicated page disappear.
        optional = [r for r in required if r.startswith("CsAsync ")]
        if len(optional) != 6 or startup["minimum"] != len(required):
            raise ValueError("Review the optional startup checks")
        required[:] = [r for r in required if r not in optional]
        startup["minimum"] = len(required)
        required[required.index("Preload CsAsync delivers all five lobby resources")] = (
            "Preload Coroutine delivers all five lobby resources")
        required[required.index("Update CsAsync runs restore upgrade and read in order")] = (
            "Update Coroutine runs restore upgrade and read in order")
        required[required.index("Room CsAsync loads all five assets in serial mode")] = (
            "Room Coroutine loads all five assets in serial mode")
        shop = by_name[host + "-smoke"]["reports"][0]["required"]
        shop[shop.index("Shop batch uses CsAsync for limited icon dispatch")] = (
            "Shop batch uses coroutine fallback for limited icon dispatch")
    return contract


def prepare(clone):
    if clone.resolve() == ROOT or not (clone / ".git").is_dir():
        raise ValueError("Provide a separate disposable Demo clone")
    project = clone / "unity_project"
    if (project / "Library").exists():
        raise ValueError("Fallback must start without an imported Library")
    files = [project / "Packages" / name for name in ("manifest.json", "packages-lock.json")]
    config = clone / "ci/unity-regression.json"
    profile = coroutine_profile(json.loads(config.read_text(encoding="utf-8")))
    documents = [json.loads(path.read_text(encoding="utf-8")) for path in files]
    for doc in documents:
        del doc["dependencies"][PACKAGE]
    for path, doc in zip(files + [config], documents + [profile]):
        path.write_bytes((json.dumps(doc, ensure_ascii=False, indent=2) + "\n").encode())


def verify(project, installed):
    for name in ("manifest.json", "packages-lock.json"):
        package_file = project / "Packages" / name
        deps = json.loads(package_file.read_text(encoding="utf-8"))["dependencies"]
        if (PACKAGE in deps) != installed:
            raise ValueError(f"Unexpected package state in {package_file}")
    for directory in ("Library/ScriptAssemblies", "output/showcase/GGFrameworkDemo_Data/Managed"):
        folder = project / directory
        if not (folder / "GGFramework.Demo.Orchestration.dll").is_file():
            raise ValueError(f"Missing host assembly in {folder}")
        for assembly in ASSEMBLIES:
            if (folder / assembly).is_file() != installed:
                raise ValueError(f"Wrong CsAsync variant: {folder / assembly}")
    print(f"Verified Editor and Windows Player assemblies: CsAsync installed={installed}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["prepare", "installed", "fallback"])
    parser.add_argument("checkout", type=Path)
    args = parser.parse_args()
    if args.mode == "prepare":
        prepare(args.checkout)
    else:
        verify(args.checkout / "unity_project", args.mode == "installed")
