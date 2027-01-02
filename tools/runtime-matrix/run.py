"""Sign fixture releases with an ephemeral key and assert isolated Player starts."""
import argparse
import os
import base64
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from threading import Thread
import time
import zipfile

parser = argparse.ArgumentParser()
parser.add_argument("project", type=Path)
parser.add_argument("--android", action="store_true")
parser.add_argument("--unity", default=os.environ.get("GGFRAMEWORK_UNITY_EDITOR"))
parser.add_argument("--openssl", default=shutil.which("openssl"))
args = parser.parse_args()
repo = Path(os.environ.get('GG_RESOURCE_SOURCE', Path(__file__).resolve().parents[3] / 'GGFramework-GGResource'))
sys.path.insert(0, str(repo / 'Tools/HotUpdate'))
from publish import sign_set, plan

pin = args.project / 'expected-commit.txt'
if pin.exists():
    lock = json.loads((args.project / 'Packages/packages-lock.json').read_text(encoding='utf-8'))['dependencies']
    manifest = json.loads((args.project / 'Packages/manifest.json').read_text(encoding='utf-8'))['dependencies']
    for name, url in manifest.items():
        if name.startswith('com.gonglei.ggframework.gghotupdate'):
            if lock[name]['version'] != url or lock[name].get('hash') != pin.read_text().strip():
                raise ValueError(f'UPM tag or revision mismatch: {name}')
    print('Verified UPM hot update revision', pin.read_text().strip())

target = "Android" if args.android else "StandaloneWindows64"
output = args.project.resolve() / "Output" / target
pointer = output / "origin-path.txt"
origin = output / (pointer.read_text().strip() if pointer.exists() else "Origin")
sets = origin / "release-sets"
releases = [json.loads((sets / f"v{i}.json").read_text(encoding="utf-8")) for i in [1, 2]]
runtime = releases[0]["runtime"]
expected = "HybridCLR" if (args.project / "Assets/Rules/MatrixRules.asmdef").is_file() else "None"
if runtime != expected:
    raise ValueError(f"Expected {expected}, got {runtime}")
for i, s in enumerate(releases, 1):
    plan(origin, "release-sets", f"v{i}")
    host = (output / "host.txt").read_text().strip() if runtime == "HybridCLR" else "matrix-" + target
    if runtime == "HybridCLR" and (not host.startswith("hybrid-") or len(host) != 71):
        raise ValueError("Missing Player fingerprint")
    if s["host"] != host or s["runtime"] != runtime:
        raise ValueError("Unexpected host or runtime")
    if s["activation"] != ("NextLaunch" if runtime == "HybridCLR" else "Immediate"):
        raise ValueError("Unexpected activation")
if runtime == "HybridCLR":
    if (origin/"code/v1/MatrixRules.dll.bytes").read_bytes() == (origin/"code/v2/MatrixRules.dll.bytes").read_bytes():
        raise ValueError("Duplicate compiled rules")
if args.android:
    if not args.unity:
        raise SystemExit("Pass --unity for Android signature verification")
    sdk = Path(args.unity).parent / "Data/PlaybackEngines/AndroidPlayer"
    apk_path = output / "Matrix.apk"
    subprocess.run([sdk / "OpenJDK/bin/java.exe", "-jar", sdk / "SDK/build-tools/36.0.0/lib/apksigner.jar",
                    "verify", apk_path], check=True, timeout=120)
    with zipfile.ZipFile(apk_path) as apk:
        entries = set(apk.namelist())
        abis = {p.split("/")[1] for p in entries if p.startswith("lib/") and p.endswith(".so")}
        if len(entries) != len(apk.infolist()) or apk.testzip() or abis != {"arm64-v8a"} or any(
                name.endswith(("/libtolua.so", "/libggreward.so")) for name in entries):
            raise ValueError("Unexpected APK or native plugins")
        for library in ("libunity.so", "libil2cpp.so"):
            data = apk.read("lib/arm64-v8a/" + library)
            if data[:6] != b"\x7fELF\x02\x01" or data[18:20] != b"\xb7\x00":
                raise ValueError("Expected AArch64 ELF " + library)
            if library == "libil2cpp.so" and (b"HybridCLR" in data) != (runtime == "HybridCLR"):
                raise ValueError("Incorrect HybridCLR native integration")
    print("MATRIX APK STATIC PASS", runtime)
    sys.exit()

if not args.openssl:
    raise SystemExit("Pass --openssl or add OpenSSL to PATH")
with tempfile.TemporaryDirectory(dir=output) as temp:
    root = Path(temp)
    key = root / "test.pem"
    subprocess.run([args.openssl, "genrsa", "-out", str(key), "2048"], check=True, capture_output=True)
    modulus = subprocess.check_output([args.openssl, "rsa", "-in", str(key), "-noout", "-modulus"],
                                      text=True).strip().split("=")[1]
    policy = dict(channel="qa", platform="Windows", bucket=1, failureLimit=2, requireRollback=True, minimumRollbackSeconds=60,
                  keys=[dict(id="test", exponent="AQAB", modulus=base64.b64encode(bytes.fromhex(modulus)).decode())])
    (root / "keys.json").write_text(json.dumps(policy))
    for i, s in enumerate(releases, 1):
        proof = sign_set(s, key=key, key_id="test", openssl=args.openssl, channel="qa", platform="Windows",
                         sequence=i, expires=int(time.time()) + 3600, revoked=[], rollout=100,
                         stable=releases[0] if i == 2 else None)
        (sets / f"v{i}.grant").write_bytes(proof)
    server = ThreadingHTTPServer(("127.0.0.1", 0), partial(SimpleHTTPRequestHandler, directory=str(origin)))
    Thread(target=server.serve_forever, daemon=True).start()
    phases = ["install", "rollback", "reopen"]
    if runtime == "HybridCLR":
        business = root / "business-case"
        business.mkdir()
        (business / "keys.json").write_text(json.dumps(policy))
        paused = root / "pause-case"
        paused.mkdir()
        (paused / "keys.json").write_text(json.dumps(policy))
        (sets / "pause.grant").write_bytes(sign_set(releases[1], key=key, key_id="test", openssl=args.openssl,
            channel="qa", platform="Windows", sequence=3, expires=int(time.time()) + 3600,
            revoked=[], rollout=0, stable=releases[0]))
        separate = root / "fault-case"
        separate.mkdir()
        (separate / "keys.json").write_text(json.dumps(policy))
        loader = root / "load-case"
        loader.mkdir()
        (loader / "keys.json").write_text(json.dumps(policy))
        phases = ["install", "arm", "load-arm", "load-first", "load-retry", "pause-arm", "pause-interrupt",
                  "business-arm", "rollback", "pause-offline", "reopen", "business-fail", "business-recover",
                  "fault", "recover", "load-second", "load-recover"]
    for phase in phases:
        state = (business if phase.startswith("business-") else paused if phase.startswith("pause-")
                 else loader if phase.startswith("load-") else separate if phase in ("arm", "fault", "recover") else root)
        if phase not in ("install", "arm", "load-arm", "pause-arm", "business-arm"):
            # v1 can now only be restored with the newer grant, not its original proof.
            (state / "keys.json").write_text(json.dumps(dict(policy, minimumSequence=2)))
        log = output / (phase + ".log")
        if phase == "rollback":
            server.shutdown()
            server.server_close()
        result = subprocess.run([str(output / "Player/Matrix.exe"), "-batchmode", "-nographics",
                                 "-logFile", str(log), "--matrix", str(state),
                                 f"http://127.0.0.1:{server.server_port}/release-sets/", phase],
                                timeout=300, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        marker = f"MATRIX PASS {runtime} {phase}"
        if result.returncode or marker not in log.read_text(encoding="utf-8", errors="replace"):
            raise SystemExit(f"{phase} failed, see {log}")
        if phase == "business-fail":
            journal = json.loads((state / "release-safety.json").read_bytes())
            if "v2" not in journal["denied"] or journal["healthy"] != "v1" or journal["pending"]:
                raise AssertionError("Business failure did not preserve v1")
        if phase in ("load-first", "load-second"):
            journal = json.loads((state / "release-safety.json").read_bytes())
            if phase == "load-first" and {"version": "v2", "count": 1} not in journal["failures"]:
                raise AssertionError("Missing load failure charge")
            if phase == "load-second" and "v2" not in journal["denied"]:
                raise AssertionError("Repeated DLL error did not quarantine v2")
        print(marker)
