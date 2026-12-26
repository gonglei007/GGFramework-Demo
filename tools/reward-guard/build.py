"""Rebuild the two Demo-only budget adapters using MSVC x64 and Unity's Android NDK."""
import argparse
from pathlib import Path
import os
import re
import subprocess
import tempfile

root = Path(__file__).resolve().parents[2]
plugins = root / "unity_project/Assets/Plugins"
source = Path(__file__).with_name("reward_guard.c")


def build(ndk):
    vc = Path(os.environ["ProgramFiles"]) / "Microsoft Visual Studio"
    tools = sorted(vc.glob("*/*/VC/Tools/MSVC/*/bin/Hostx64/x64/cl.exe"))[-1].parent
    sdk = Path(os.environ["ProgramFiles(x86)"]) / "Windows Kits/10"
    version = sorted((sdk / "Lib").glob("10.*"))[-1].name
    env = dict(os.environ)
    env["INCLUDE"] = os.pathsep.join(map(str, [tools.parents[2] / "include",
        *(sdk / "Include" / version / x for x in ("ucrt", "shared", "um"))]))
    env["LIB"] = os.pathsep.join(map(str, [tools.parents[2] / "lib/x64",
        *(sdk / "Lib" / version / x / "x64" for x in ("ucrt", "um"))]))
    android = plugins / "Android/arm64-v8a"
    with tempfile.TemporaryDirectory() as tmp:
        def run(*args):
            subprocess.run(args, check=True, cwd=tmp, env=env, timeout=90)
        names = re.findall(r"^extern .*?\b(lua\w+)\(", source.read_text(), re.M)
        (Path(tmp) / "tolua.def").write_text("LIBRARY tolua.dll\nEXPORTS\n" + "\n".join(names) + "\n")
        run(tools / "lib.exe", "/nologo", "/machine:x64", "/def:tolua.def", "/out:tolua.lib")
        run(tools / "cl.exe", "/nologo", "/LD", "/MT", "/W4", "/WX", "/O2", source,
            "tolua.lib", "/link", "/Brepro", "/out:" + str(plugins / "x86_64/ggreward.dll"))
        clang = ndk / "toolchains/llvm/prebuilt/windows-x86_64/bin/clang.exe"
        run(clang, "--target=aarch64-linux-android24", "-std=gnu11", "-O2", "-Wall", "-Werror",
            "-fPIC", "-shared", "-fvisibility=hidden", "-Wl,-soname,libggreward.so,-z,max-page-size=16384,--no-undefined",
            source, android / "libtolua.so", "-o", android / "libggreward.so")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ndk", type=Path)
    build(parser.parse_args().ndk.resolve())
