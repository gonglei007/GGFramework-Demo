"""Check an Android development APK. USB access requires a separate, explicit command."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time
import uuid
import zipfile

from verify_results import check_journey

ROOT = Path(__file__).resolve().parents[2]
PACKAGE = "com.gonglei.ggframework.demo.regression"
ABI = "arm64-v8a"
BUNDLE = "assets/ShowcaseBundles/"
CONTRACT = json.loads((ROOT / "ci/unity-regression.json").read_text(encoding="utf-8-sig"))
STARTUP = next(s for s in CONTRACT["stages"] if s["name"] == "player-startup")["reports"][0]
SMOKE = next(s for s in CONTRACT["stages"] if s["name"] == "player-smoke")["reports"][0]
HOT_UPDATE = [s for s in SMOKE["required"] if s.startswith(("Native HTTP loader ", "Hot update ", "Release "))]
# Keep the legacy ToLua surface and the Demo's native budget adapter compatible.
LUA_EXPORTS = {"luaL_newstate", "tolua_loadbuffer", "lua_pcall", "tolua_tolstring", "tolua_getfield",
               "lua_type", "lua_settop", "lua_pushnumber", "lua_isnumber", "lua_tonumber", "lua_close",
               "luaopen_pb", "luaopen_protobuf_c", "luaopen_sproto_core", "luaopen_lpeg",
               "luaopen_struct", "luaopen_socket_core", "luaopen_mime_core", "luaopen_ffi",
               "luaopen_cjson", "luaopen_cjson_safe", "luaopen_bit"}
TOLUA_NOTICE = "assets/libtolua.NOTICE.txt"


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def sha256(path):
    with path.open("rb") as f:
        h = hashlib.sha256()
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
        return h.hexdigest()


def check_payload(apk):
    with zipfile.ZipFile(apk) as z:
        names = set(z.namelist())
        require(len(names) == len(z.infolist()) and z.testzip() is None, "Corrupt or duplicate APK entries")
        libraries = {p.split("/")[1] for p in names if p.startswith("lib/") and p.endswith(".so")}
        require(libraries == {ABI}, "ARM64-only APK required")
        for lib in ("libil2cpp.so", "libunity.so", "libtolua.so", "libggreward.so"):
            require(f"lib/{ABI}/{lib}" in names, "Missing ARM64 library: " + lib)
            with z.open(f"lib/{ABI}/{lib}") as f:
                header = f.read(20)
                require(header[:6] == b"\x7fELF\x02\x01" and header[18:20] == b"\xb7\x00",
                        "Expected 64-bit little-endian AArch64 ELF: " + lib)
        meta, = [p for p in names if p.endswith("/Metadata/global-metadata.dat")]
        with z.open(meta) as f:
            require(f.read(4) == b"\xaf\x1b\xb1\xfa", "Bad IL2CPP metadata")
        entries = z.read(BUNDLE + "android-index.txt").decode("utf-8-sig").splitlines()
        require(len(entries) == len(set(entries)) and all(
            e and ".." not in e and not e.startswith("/") and "\\" not in e and ":" not in e
            and z.getinfo(BUNDLE + e).file_size > 0 for e in entries), "Missing or unsafe fixture")
        required = {"ShowcaseBundles", "manifest.json", "showcaseconfig", "showcasegroups-dependency", "groups-manifest.json"}
        required.update(f"HotUpdate/v{i}/{file}" for i in (1, 2, 3) for file in ("checksums.json", "manifest.dat"))
        required.update(("showcasegroups", "showcasehotfix-v1", "showcasehotfix-v2"))
        required.update(("Releases/legacy.json", "Releases/legacy/tables.txt", "Releases/legacy/items.csv"))
        required.update(f"Releases/table/v{i}/shop.json" for i in (1, 2))
        for i in (1, 2, 3):
            for group in ("asset", "table"):
                required.add(f"Releases/{group}/v{i}.json")
                required.update(f"Releases/{group}/v{i}/{name}" for name in ("files.txt", "shared.txt"))
            required.update(f"Releases/table/v{i}/{name}" for name in ("items.csv", "achieve.zip"))
            required.add(f"Releases/asset/v{i}/Hotfix/Reward_HF.lua")
        required.add("Releases/asset/v1/obsolete.txt")
        required.update(f"Releases/release-sets/{name}.json" for name in
                        ("baseline", "v1", "v2", "bad-table", "bad-bundle", "bad-digest", "bad-lua"))
        for i in (1, 2, 3):
            required.update(f"Releases/bundle/v{i}/{name}" for name in
                            ("files.txt", "manifest.dat", f"showcasehotfix-v{min(i, 2)}"))
        required.update(f"Releases/{group}/v4/{name}" for group, items in (
            ("table", ("items.csv", "achieve.zip")), ("asset", ("Hotfix/Reward_HF.lua",)))
                        for name in ("files.txt", "shared.txt", *items))
        required.update(f"Releases/{g}/v2/delta.zip" for g in ("table", "bundle", "asset"))
        require(required.issubset(entries), "Incomplete fixture index")
        for name in ("baseline", "v1", "v2"):
            release = json.loads(z.read(BUNDLE + f"Releases/release-sets/{name}.json").decode("utf-8-sig"))
            groups = release["groups"]
            clients = ["1.2.*", "1.3.*"] if name == "v2" else ["1.2.*"]
            require(release["version"] == name and len(groups) == 3 and
                    {g["group"] for g in groups} == {"asset", "bundle", "table"} and
                    all(g["enableClientVersions"] == clients for g in groups), "Invalid client upgrade fixture")
            if name == "v2":
                for g in groups:
                    delta = z.read(BUNDLE + f"Releases/{g['group']}/v2/delta.zip")
                    require(g.get("deltaFrom") == "v1" and g.get("deltaBytes") == len(delta) and
                            g.get("deltaSha256") == hashlib.sha256(delta).hexdigest(), "Invalid delta fixture")
        return {"abi": ABI, "backend": "IL2CPP", "metadata": meta, "fixtureCount": len(entries)}


def execute(cmd, timeout=60, check=True, env=None):
    try:
        p = subprocess.run([str(v) for v in cmd], stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                           timeout=timeout, env=env)
    except subprocess.TimeoutExpired:
        raise TimeoutError(f"{Path(cmd[0]).name} timed out") from None
    if check and p.returncode:
        raise RuntimeError(f"{Path(cmd[0]).name} failed ({p.returncode}). Inspect the local tool output.")
    return p.stdout.decode("utf-8", "replace").strip()


def check_lua_exports(apk, android):
    nm = android / "NDK/toolchains/llvm/prebuilt/windows-x86_64/bin/llvm-nm.exe"
    with tempfile.TemporaryDirectory() as tmp, zipfile.ZipFile(apk) as z:
        library = Path(tmp) / "libtolua.so"
        library.write_bytes(z.read(f"lib/{ABI}/libtolua.so"))
        symbols = execute([nm, "-D", "--defined-only", library])
        missing = LUA_EXPORTS - {line.split()[-1] for line in symbols.splitlines() if line.strip()}
        require(not missing, "Missing Lua exports: " + ", ".join(sorted(missing)))
        return sha256(library)


def check_reward_guard(apk, android):
    nm = android / "NDK/toolchains/llvm/prebuilt/windows-x86_64/bin/llvm-nm.exe"
    with tempfile.TemporaryDirectory() as tmp, zipfile.ZipFile(apk) as z:
        def symbols(lib, flag):
            path = Path(tmp) / lib
            path.write_bytes(z.read(f"lib/{ABI}/{lib}"))
            rows = execute([nm, "-D", flag, path])
            return {row.split()[-1] for row in rows.splitlines() if row.strip()}

        exports = symbols("libggreward.so", "--defined-only")
        require({"gg_reward_open", "gg_reward_run", "gg_reward_close"} <= exports,
                "Missing budget adapter exports")
        imports = {s for s in symbols("libggreward.so", "--undefined-only") if s.startswith("lua")}
        require({"lua_setallocf", "lua_sethook", "lua_cpcall", "luaJIT_setmode"} <= imports and
                imports <= symbols("libtolua.so", "--defined-only"), "Incompatible ToLua budget bindings")
        return sha256(Path(tmp) / "libggreward.so")


def check_tolua_delivery(apk, library_hash):
    lock = json.loads((ROOT / "tools/tolua/lock.json").read_text(encoding="utf-8"))
    assets = ROOT / "unity_project/Assets"
    library = assets / "Plugins/Android" / ABI / "libtolua.so"
    notice = assets / "StreamingAssets" / Path(TOLUA_NOTICE).name
    require(library_hash == lock["librarySha256"] == sha256(library), "Unexpected ToLua binary")
    with zipfile.ZipFile(apk) as z:
        require(TOLUA_NOTICE in z.namelist(), "Missing ToLua notices")
        digest = hashlib.sha256(z.read(TOLUA_NOTICE)).hexdigest()
    require(digest == lock["noticeSha256"] == sha256(notice), "Unexpected ToLua notices")
    return {"toluaSha256": library_hash, "toluaNoticeSha256": digest, "toluaSource": lock["revision"]}


def inspect_apk(apk, android):
    tools = android / "SDK/build-tools/36.0.0"
    badging = execute([tools / "aapt.exe", "dump", "badging", apk])
    require(f"package: name='{PACKAGE}'" in badging and "application-debuggable" in badging,
            "Wrong package or non-debuggable APK")
    launcher = re.search(r"launchable-activity: name='([a-zA-Z0-9_.$]+)'", badging)
    require(launcher, "Missing launcher activity")
    java = android / "OpenJDK/bin/java.exe"
    execute([java, "-jar", tools / "lib/apksigner.jar", "verify", apk])
    return {**check_payload(apk), "package": PACKAGE, "launcher": launcher[1],
            **check_tolua_delivery(apk, check_lua_exports(apk, android)),
            "rewardGuardSha256": check_reward_guard(apk, android),
            "apkSha256": sha256(apk), "bytes": apk.stat().st_size, "signatureVerified": True}


def verify_round(content, nonce, pid):
    lines = content.splitlines()
    require(lines[:4] == [nonce, pid, CONTRACT["unityVersion"], "SUCCESS"], "Stale or failed device report")
    rows = lines[4:]
    expected = STARTUP["required"] + HOT_UPDATE
    require(len(STARTUP["required"]) >= STARTUP["minimum"] and len(HOT_UPDATE) >= 19,
            "Incomplete startup or hot update contract")
    require(len(set(rows)) == len(rows) == len(expected) and set(rows) == {"PASS: " + item for item in expected},
            "Incomplete startup or hot update assertions")
    check_journey(rows, STARTUP["required"])
    return {"nonce": nonce, "assertions": rows}


def physical_device(prop):
    abis = prop("ro.product.cpu.abilist").split(",")
    model = prop("ro.product.model")
    hardware = prop("ro.hardware")
    require(model and hardware and ABI in abis, "ARM64 Android hardware required")
    require("1" not in {prop("ro.kernel.qemu"), prop("ro.boot.qemu")}
            and not re.search("generic|goldfish|ranchu|emulator|sdk_gphone|vbox|cuttlefish",
                              f"{model} {hardware} {prop('ro.product.device')}", re.I),
            "Emulated device cannot be counted as a phone")
    return {"model": model, "sdk": int(prop("ro.build.version.sdk")), "abi": ABI}


def usb_test(adb, apk, info, timeout):
    # -d selects exactly one USB device or fails. Never log serial numbers.
    # Pin the same ADB transport throughout, including cleanup after a disconnect.
    transport = execute([adb, "-d", "get-serialno"])
    require(transport and transport != "unknown", "Connect one authorized USB phone")
    device = [adb, "-s", transport]

    def shell(*args, check=True):
        return execute([*device, "shell", *args], check=check)

    require(execute([*device, "get-state"]) == "device", "Authorize the USB phone")
    target = physical_device(lambda key: shell("getprop", key))
    users = re.findall(r"UserInfo\{(\d+):", shell("pm", "list", "users"))
    require(users == ["0"] and shell("am", "get-current-user") == "0", "Use a single-user test phone")
    packages = shell("pm", "list", "packages", "-u").splitlines()
    require(any(p.startswith("package:") for p in packages) and "package:" + PACKAGE not in packages, "Test package already present or unknown")
    install = execute([*device, "install", "-t", apk], timeout=180)
    require("Success" in install, "APK install failed")
    rounds = []
    try:
        path = shell("pm", "path", PACKAGE).removeprefix("package:")
        require(re.fullmatch(r"/data/app/[\w./=+~-]+/base\.apk", path), "Unexpected install path")
        require(shell("sha256sum", path).split()[0] == info["apkSha256"], "Installed APK differs")
        for _ in range(2):
            nonce = uuid.uuid4().hex
            output = shell("am", "start", "-W", "-n", PACKAGE + "/" + info["launcher"],
                           "--es", "ggf_run", nonce)
            require("Status: ok" in output, "Launch did not complete")
            pid = shell("pidof", PACKAGE)
            require(re.fullmatch(r"[1-9][0-9]*", pid) and
                    all(r["pid"] != int(pid) for r in rounds), "Independent process required")
            require(all(r["nonce"] != nonce for r in rounds), "Reused launch nonce")
            end = time.monotonic() + timeout
            while time.monotonic() < end:
                result = shell("run-as", PACKAGE, "cat", f"files/{nonce}.txt", check=False)
                if result:
                    # Unity exits after publishing the file. Match the PID written by the producer.
                    rounds.append(dict(verify_round(result, nonce, pid), pid=int(pid)))
                    break
                time.sleep(1)
            else:
                raise TimeoutError("No fresh device report")
            # Android can retain the Activity process. Force a cold process for the next launch.
            shell("am", "force-stop", PACKAGE)
            # An empty stdout from a lost transport is not proof of a cold stop.
            require(shell(f"pidof {PACKAGE}; echo code:$?") == "code:1", "Cold stop not confirmed")
            rounds[-1]["stopped"] = True
    finally:
        require("Success" in execute([*device, "uninstall", PACKAGE]), "Remove test package manually")
    return {"device": target, "rounds": rounds, "result": "Passed",
            "installedSha256": info["apkSha256"], "uninstalled": True}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--apk", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--physical-usb", action="store_true",
                        help="Operator confirms one physical USB phone. Install, launch twice, uninstall.")
    args = parser.parse_args()
    require(not args.report.exists(), "Choose a new report path")
    android = args.unity.parent / "Data/PlaybackEngines/AndroidPlayer"
    commit = execute(["git", "-C", ROOT, "rev-parse", "HEAD"])
    require(commit == os.environ.get("GITHUB_SHA", commit), "Unexpected checkout")
    payload = inspect_apk(args.apk, android)
    with zipfile.ZipFile(args.apk) as z:
        require(z.read("assets/ggf-revision.txt").decode("ascii").strip() == commit, "Wrong APK revision")
    result = {"schemaVersion": 1, "repository": CONTRACT["repository"], "commit": commit,
              "unityVersion": CONTRACT["unityVersion"], "build": payload, "deviceRun": {"result": "NotRun"}}
    if args.physical_usb:
        require(not os.environ.get("GITHUB_ACTIONS"), "USB testing is local only")
        result["deviceRun"] = usb_test(android / "SDK/platform-tools/adb.exe", args.apk, payload, 180)
    result["finishedUtc"] = datetime.now(timezone.utc).isoformat()
    args.report.parent.mkdir(parents=True, exist_ok=True)
    with args.report.open("x", encoding="utf-8", newline="\n") as out:
        json.dump(result, out, indent=2, ensure_ascii=False)
        out.write("\n")
    print(f"Verified {ABI} IL2CPP APK. Device: {result['deviceRun']['result']}")


if __name__ == "__main__":
    main()
