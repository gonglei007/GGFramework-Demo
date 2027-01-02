"""Rebuild Android arm64-v8a ToLua from the pinned source tree. Windows x64."""
import argparse
import concurrent.futures
import hashlib
import io
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

LOCK = json.loads(Path(__file__).with_name("lock.json").read_text(encoding="utf-8"))
REV = LOCK["revision"]
NDK = LOCK["ndk"]


def host_compiler():
    vc = Path(os.environ["ProgramFiles"]) / "Microsoft Visual Studio"
    tools = sorted(vc.glob("*/*/VC/Tools/MSVC/*/bin/Hostx64/x64/cl.exe"))[-1].parent
    sdk = Path(os.environ["ProgramFiles(x86)"]) / "Windows Kits/10"
    version = sorted((sdk / "Lib").glob("10.*"))[-1].name
    env = dict(os.environ)
    env["PATH"] = str(tools) + os.pathsep + env["PATH"]
    env["INCLUDE"] = os.pathsep.join(map(str, [tools.parents[2] / "include",
        *(sdk / "Include" / version / x for x in ("ucrt", "shared", "um"))]))
    env["LIB"] = os.pathsep.join(map(str, [tools.parents[2] / "lib/x64",
        *(sdk / "Lib" / version / x / "x64" for x in ("ucrt", "um"))]))
    return tools / "cl.exe", env


def build(tree, ndk, repo, output):
    if not re.search(r"(?m)^Pkg.Revision\s*=\s*" + re.escape(NDK) + r"$",
                     (ndk / "source.properties").read_text()):
        raise RuntimeError("Expected Android NDK " + NDK)
    archive = subprocess.check_output(["git", "-C", repo, "-c", "core.autocrlf=false",
                                       "archive", "--format=zip", REV])
    with zipfile.ZipFile(io.BytesIO(archive)) as z:
        for f in z.namelist():
            if Path(f).suffix in (".c", ".h", ".lua", ".dasc", ".mk") or Path(f).name == "Makefile":
                z.extract(f, tree)
    src = tree / "luajit-2.1/src"
    cl, env = host_compiler()

    def run(*args, cwd=src):
        subprocess.run(args, cwd=cwd, env=env, check=True, timeout=180)

    run(cl, "/nologo", "/O2", "/MT", "host/minilua.c", "/Feminilua.exe")
    defs = "ENDIAN_LE P64 JIT FFI DUALNUM FPU HFABI VER=80".split()
    run(src / "minilua.exe", "../dynasm/dynasm.lua", "-LN",
        *(item for d in defs for item in ["-D", d]), "-o", "host/buildvm_arch.h", "vm_arm64.dasc")
    # MSVC rejects GNU zero-length arrays. Both enum counts are zero on ARM64.
    # Only omit the zero-byte fields for the host generator. Restore before clang.
    header = src / "lj_jit.h"
    original = header.read_bytes()
    adjusted, count = re.subn(rb"(?m)^  (TValue k64\[LJ_K64__MAX\]|uint32_t k32\[LJ_K32__MAX\]);.*$", b"", original)
    if count != 2:
        raise RuntimeError("Unexpected buildvm layout")
    header.write_bytes(adjusted)
    run(cl, "/nologo", "/O2", "/MT", "/I.", "/I../dynasm", "/DLUAJIT_TARGET=LUAJIT_ARCH_arm64",
        "/DLUAJIT_OS=LUAJIT_OS_LINUX", "/DLJ_ARCH_HASFPU=1", "/DLJ_ABI_SOFTFP=0",
        *(str(p.relative_to(src)) for p in sorted((src / "host").glob("buildvm*.c"))), "/Febuildvm.exe")
    header.write_bytes(original)
    make = (src / "Makefile").read_text().replace("\\\n", " ")
    libs = re.search(r"(?m)^LJLIB_O=\s*(.*)$", make)[1]
    core = re.search(r"(?m)^LJCORE_O=\s*(.*)$", make)[1].replace("$(LJLIB_O)", libs)
    vm = src / "buildvm.exe"
    run(vm, "-m", "elfasm", "-o", "lj_vm.S")
    for mode in ("bcdef", "ffdef", "libdef", "recdef"):
        run(vm, "-m", mode, "-o", "lj_" + mode + ".h", *libs.replace(".o", ".c").split())
    run(vm, "-m", "folddef", "-o", "lj_folddef.h", "lj_opt_fold.c")
    units = ["luajit-2.1/src/" + c for c in ["lj_vm.S", *core.replace(".o", ".c").split()]]
    units += re.findall(r"\.\./\.\./([\w./-]+\.c)\b", (tree / "android/jni/Android.mk").read_text())
    llvm = ndk / "toolchains/llvm/prebuilt/windows-x86_64/bin"
    clang = llvm / "clang.exe"
    target = "--target=" + LOCK["target"]

    def compile_unit(name):
        obj = name.replace("/", "_") + ".o"
        run(clang, target, "-fPIC", "-O2", "-std=gnu99", "-fno-strict-aliasing",
            "-Iluajit-2.1/src", "-Ipbc", "-Icjson", "-I.", "-c", name, "-o", obj, cwd=tree)
        return obj

    with concurrent.futures.ThreadPoolExecutor(3) as pool:
        objects = list(pool.map(compile_unit, units))
    run(clang, target, "-shared", "-Wl,-soname,libtolua.so,--no-undefined,--build-id=sha1",
        "-Wl,-z,max-page-size=16384,-z,relro,-z,now,-z,noexecstack", *objects,
        "-lm", "-ldl", "-llog", "-o", "libtolua.so", cwd=tree)
    run(llvm / "llvm-strip.exe", "--strip-unneeded", "libtolua.so", cwd=tree)
    data = (tree / "libtolua.so").read_bytes()
    print(len(units), "source units,", len(data), "bytes, SHA256", hashlib.sha256(data).hexdigest())
    if hashlib.sha256(data).hexdigest() != LOCK["librarySha256"]:
        raise RuntimeError("Rebuild differs from lock.json")
    with output.open("xb") as f:
        f.write(data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ndk", type=Path, required=True)
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as folder:
        build(Path(folder), args.ndk.resolve(), args.repo.resolve(), args.output.resolve())
