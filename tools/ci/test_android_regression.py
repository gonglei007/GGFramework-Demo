"""Offline negative controls. These fixtures never constitute physical device evidence."""
import hashlib
import io
import json
from pathlib import Path
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import android_regression as android


def startup(nonce, pid="101"):
    rows = ["PASS: " + item for item in android.STARTUP["required"] + android.HOT_UPDATE]
    return "\n".join([nonce, pid, android.CONTRACT["unityVersion"], "SUCCESS", *rows])


class AndroidTests(unittest.TestCase):
    def test_business_guide_matches_contract(self):
        root = android.ROOT / "documents"
        guide = (root / "android-regression.md").read_text(encoding="utf-8")
        self.assertIn(f"{len(android.STARTUP['required'])} 条启动断言和 {len(android.HOT_UPDATE)} 条热更", guide)
        flow = (root / "cross-module-regression.md").read_text(encoding="utf-8")
        for stage in android.CONTRACT["stages"]:
            if stage["name"] in ("player-smoke", "editor-smoke"):
                count = sum(s.startswith("Release ") for s in stage["reports"][0]["required"])
                self.assertIn(f"各包含 {count} 条以 `Release ` 开头", flow)

    def test_missing_native_lua_binding(self):
        stream = io.BytesIO()
        with ZipFile(stream, "w") as z:
            z.writestr("lib/arm64-v8a/libtolua.so", b"fixture")
        symbols = "\n".join("0000 T " + name for name in android.LUA_EXPORTS - {"tolua_loadbuffer"})
        with patch.object(android, "execute", return_value=symbols):
            with self.assertRaisesRegex(ValueError, "Missing Lua exports: tolua_loadbuffer"):
                android.check_lua_exports(stream, Path("AndroidPlayer"))

    def test_tolua_delivery(self):
        assets = android.ROOT / "unity_project/Assets"
        digest = android.sha256(assets / "Plugins/Android/arm64-v8a/libtolua.so")
        text = (assets / "StreamingAssets/libtolua.NOTICE.txt").read_bytes()

        def check(notice, binary=digest):
            stream = io.BytesIO()
            with ZipFile(stream, "w") as z:
                if notice is not None:
                    z.writestr(android.TOLUA_NOTICE, notice)
            return android.check_tolua_delivery(stream, binary)

        self.assertEqual(check(text)["toluaNoticeSha256"], hashlib.sha256(text).hexdigest())
        with self.assertRaisesRegex(ValueError, "Missing ToLua notices"):
            check(None)
        with self.assertRaisesRegex(ValueError, "Unexpected ToLua notices"):
            check(text[:-1])
        with self.assertRaisesRegex(ValueError, "Unexpected ToLua binary"):
            check(text, "0" * 64)

    def test_unresolved_reward_budget_binding(self):
        stream = io.BytesIO()
        with ZipFile(stream, "w") as z:
            for lib in ("libtolua.so", "libggreward.so"):
                z.writestr("lib/arm64-v8a/" + lib, b"fixture")
        exports = "T gg_reward_open\nT gg_reward_close\nT gg_reward_run"
        imports = "U lua_setallocf\nU lua_sethook\nU lua_cpcall\nU luaJIT_setmode"
        with patch.object(android, "execute", side_effect=[exports, imports, "T lua_sethook"]):
            with self.assertRaisesRegex(ValueError, "Incompatible ToLua"):
                android.check_reward_guard(stream, Path("AndroidPlayer"))

    def test_payload(self):
        files = ["manifest.json", "ShowcaseBundles", "showcaseconfig", "groups-manifest.json",
                 "showcasegroups-dependency", "showcasegroups", "showcasehotfix-v1", "showcasehotfix-v2"]
        files += [f"HotUpdate/v{i}/{name}" for i in (1, 2, 3) for name in ("checksums.json", "manifest.dat")]
        files.extend(f"Releases/table/v{i}/shop.json" for i in (1, 2))
        files += ["Releases/legacy.json", "Releases/legacy/tables.txt", "Releases/legacy/items.csv",
                  "Releases/asset/v1/obsolete.txt"]
        for group, names in (("asset", ["Hotfix/Reward_HF.lua"]), ("table", ["achieve.zip", "items.csv"])):
            for i in range(1, 5):
                files.append(f"Releases/{group}/v{i}.json")
                files.extend(f"Releases/{group}/v{i}/{name}" for name in ["shared.txt", "files.txt"] + names)
        files.extend(f"Releases/release-sets/{name}.json" for name in
                     ("baseline", "v1", "v2", "bad-table", "bad-bundle", "bad-digest", "bad-lua"))
        for i in (1, 2, 3):
            files.extend(f"Releases/bundle/v{i}/{name}" for name in
                         ("files.txt", "manifest.dat", f"showcasehotfix-v{min(i, 2)}"))
        files.extend(f"Releases/{g}/v2/delta.zip" for g in ("table", "bundle", "asset"))
        elf = b"\x7fELF\x02\x01" + bytes(12) + b"\xb7\x00"
        libs = "lib/arm64-v8a/"
        entries = {android.BUNDLE + name: b"x" for name in files}
        for name in ("baseline", "v1", "v2"):
            clients = ["1.2.*", "1.3.*"] if name == "v2" else ["1.2.*"]
            groups = [{"group": g, "enableClientVersions": clients} for g in ("asset", "bundle", "table")]
            if name == "v2":
                for g in groups:
                    g.update(deltaFrom="v1", deltaBytes=1, deltaSha256=hashlib.sha256(b"x").hexdigest())
            entries[android.BUNDLE + f"Releases/release-sets/{name}.json"] = json.dumps(
                {"version": name, "groups": groups}).encode()
        entries[android.BUNDLE + "android-index.txt"] = "\n".join(files).encode()
        entries[libs + "libil2cpp.so"] = entries[libs + "libunity.so"] = elf
        entries["assets/Metadata/global-metadata.dat"] = b"\xaf\x1b\xb1\xfa"

        def check(extra):
            stream = io.BytesIO()
            with ZipFile(stream, "w") as z:
                for path, data in (entries | extra).items():
                    z.writestr(path, data)
            return android.check_payload(stream)

        with self.assertRaisesRegex(ValueError, "Missing ARM64 library: libtolua"):
            check({})
        entries[libs + "libtolua.so"] = elf
        with self.assertRaisesRegex(ValueError, "Missing ARM64 library: libggreward"):
            check({})
        entries[libs + "libggreward.so"] = elf
        self.assertEqual(check({})["fixtureCount"], len(files))
        upgrade = android.BUNDLE + "Releases/release-sets/v2.json"
        with self.assertRaisesRegex(ValueError, "Invalid client upgrade fixture"):
            check({upgrade: entries[upgrade].replace(b"1.3.*", b"1.2.*")})
        with self.assertRaisesRegex(ValueError, "Invalid delta fixture"):
            check({android.BUNDLE + "Releases/table/v2/delta.zip": b"y"})
        without_set = [name for name in files if name != "Releases/release-sets/v2.json"]
        with self.assertRaisesRegex(ValueError, "Incomplete fixture index"):
            check({android.BUNDLE + "android-index.txt": "\n".join(without_set).encode()})
        without_shop = [name for name in files if name != "Releases/table/v2/shop.json"]
        with self.assertRaisesRegex(ValueError, "Incomplete fixture index"):
            check({android.BUNDLE + "android-index.txt": "\n".join(without_shop).encode()})
        without_lua = [name for name in files if name != "Releases/asset/v2/Hotfix/Reward_HF.lua"]
        with self.assertRaisesRegex(ValueError, "Incomplete fixture index"):
            check({android.BUNDLE + "android-index.txt": "\n".join(without_lua).encode()})
        for item in ({"lib/x86/libunity.so": elf}, {libs + "libil2cpp.so": elf[:18]},
                     {libs + "libtolua.so": elf[:18] + b"\x3e\x00"},
                     {android.BUNDLE + files[-1]: b""}, {"assets/Metadata/global-metadata.dat": b""},
                     {android.BUNDLE + "android-index.txt": b"manifest.json\n"}):
            with self.subTest(path=list(item)), self.assertRaises(ValueError):
                check(item)

    def test_stale_failed_truncated_duplicate_or_substituted(self):
        fresh = startup("current")
        rows = android.verify_round(fresh, "current", "101")["assertions"]
        with self.assertRaises(ValueError):
            android.verify_round(fresh, "current", "102")
        self.assertGreaterEqual(len(rows), android.STARTUP["minimum"])
        self.assertEqual(rows, ["PASS: " + item for item in android.STARTUP["required"] + android.HOT_UPDATE])
        for witness in ("Release set rolls back table Bundle and Lua together offline",
                        "Release set recovers all v1 groups after same-size v2 corruption",
                        "Release download resumes a partial file across owners with exact byte progress",
                        "Release download restarts safely when the origin ignores Range",
                        "Release download discards a mismatched Content-Range before a fresh request",
                        "Release download asks once for the full set and never activates a failed group",
                        "Release download reuses verified objects after another group fails",
                        "Release download checks disk space before requesting payloads",
                        "Release download bounds concurrent transfers and deduplicates identical digests",
                        "Release download trims its cache without removing live content",
                        "Release download shares the retry budget between status and digest errors",
                        "Release download stops on authorization failure without trying another mirror",
                        "Release download rejects an oversized response and uses a healthy mirror",
                        "Release download changes mirrors immediately on 404",
                        "Release download selects a smaller delta only for the matching base",
                        "Release download fetches a small changed file instead of the full archive",
                        "Release download prunes old installations and retains a working rollback",
                        "Release set upgrades the client with two incompatible cached sets",
                        "Release set serves a verified offline fallback when selector repair cannot be written",
                        "Release set applies update authorization before any cached or remote factory",
                        "Release download cancels concurrent payloads and stops dispatch on 403",
                        "Release download falls back to another group for the same digest",
                        "Release download keeps a slow stream alive while it makes progress",
                        "Release download enforces a shared session deadline",
                        "Release download aborts a stalled response on inactivity",
                        "Release download keeps a resumable prefix larger than the blob budget",
                        "Release set never acknowledges a server rollback when persistence is blocked",
                        "Release set commits an online match for a memory only fallback without replacing the VM",
                        "Release set keeps the server rollback across two offline restarts",
                        "Release set cleans interrupted candidates before download and protects both pointers",
                        "Release download reserves only the remaining prefix growth and installation copy",
                        "Release download stops dispatch when all sources of a required file fail",
                        "Release protection rejects invalid signature expiry channel and platform before activation",
                        "Release protection installs an authenticated table Bundle and Lua set",
                        "Release protection holds out of cohort and rejects conflicting or replayed grants",
                        "Release protection keeps the sequence floor across offline restarts",
                        "Release protection withdraws the bad runtime and blocks manual rollback",
                        "Release protection never restores a withdrawn set when the safe copy is corrupt",
                        "Release protection permits one unconfirmed startup retry",
                        "Release protection quarantines repeated startup failures and recovers the healthy runtime",
                        "Release protection reports health rollout and recovery events",
                        "Release preserves healthy v1 after withdrawing v2 and quarantining v3",
                        "Release fences withdrawn content across failed journal writes",
                        "Release replays withdrawal intent before offline restart",
                        "Release renews identical signed content without staging or replacing the runtime",
                        "Release rejects stale edges while restoring authenticated local content",
                        "Release transport deadline leaves local recovery usable",
                        "Release protected login 4 OnlineHeld reached the server exactly once",
                        "Release protected login 5 OnlineHeld reached the server exactly once",
                        "Release protected login survives repeated authentication rejection and cancellation",
                        "Release protected startup retains real content under a persistent root",
                        "Release set prunes retired installations after healing a stale mirror",
                        "Release executes the first Lua patch in ToLua",
                        "Release updates Lua from 7 to 14 and removes obsolete content",
                        "Release rejects bad Lua digest and keeps active VM",
                        "Release rejects Lua syntax errors without replacing the live VM",
                        "Release reloads installed Lua v2 in a fresh VM"):
            self.assertIn(witness, android.HOT_UPDATE)
            with self.assertRaisesRegex(ValueError, "hot update assertions"):
                android.verify_round(fresh.replace("PASS: " + witness, "PASS: placeholder"), "current", "101")
        for invalid in (startup("previous"), fresh.replace("SUCCESS", "FAILURE"),
                        fresh.rsplit("\n", 1)[0], fresh + "\n" + fresh.splitlines()[3],
                        fresh.rsplit("\n", 1)[0] + "\nPASS: placeholder"):
            with self.assertRaises(ValueError):
                android.verify_round(invalid, "current", "101")

    def setUp(self):
        self.commands = []
        self.pids = iter(["101", "102"])
        self.stopped = "code:1"
        self.target = {"ro.product.cpu.abilist": android.ABI, "ro.product.model": "phone",
                       "ro.hardware": "arm", "ro.build.version.sdk": "35"}
        self.packages = "package:android"
        self.digest = "expected"
        self.info = {"launcher": "test.activity", "apkSha256": "expected"}

    def adb(self, command, **kwargs):
        cmd = " ".join(command)
        self.commands.append(cmd)
        if cmd == "adb -d get-serialno":
            return "test"
        self.assertTrue(cmd.startswith("adb -s test "))
        if "getprop" in cmd:
            return self.target.get(command[-1], "")
        if "pidof" in cmd:
            if "echo code:" in cmd:
                return self.stopped
            self.report_pid = next(self.pids)
            return self.report_pid
        if "am start" in cmd:
            self.nonce = command[-1]
            return "Status: ok"
        if "run-as" in cmd:
            self.assertEqual(command[-1], f"files/{self.nonce}.txt")
            return startup(self.nonce, self.report_pid)
        for key, value in (("get-state", "device"), ("pm list packages", self.packages),
                           ("pm list users", "UserInfo{0:Owner:13}"), ("get-current-user", "0"),
                           ("install", "Success"), ("pm path", "package:/data/app/test/base.apk"),
                           ("sha256sum", self.digest), ("force-stop", ""), ("pidof", "")):
            if key in cmd:
                return value
        self.fail("Unexpected command")

    def usb(self):
        with patch.object(android, "execute", self.adb):
            return android.usb_test("adb", "demo.apk", self.info, 2)

    def test_existing_package_and_emulator_rejected_before_install(self):
        self.packages += "\npackage:" + android.PACKAGE
        with self.assertRaisesRegex(ValueError, "already present"):
            self.usb()
        self.target["ro.boot.qemu"] = "1"
        with self.assertRaisesRegex(ValueError, "Emulated"):
            self.usb()
        self.assertFalse(any("install" in cmd for cmd in self.commands))

    def test_installed_hash_mismatch_still_uninstalls(self):
        self.digest = "wrong"
        with self.assertRaisesRegex(ValueError, "differs"):
            self.usb()
        self.assertIn("uninstall", self.commands[-1])

    def test_two_independent_launches_and_cleanup(self):
        first, second = self.usb()["rounds"]
        self.assertNotEqual(first["nonce"], second["nonce"])
        self.assertEqual(sum("force-stop" in cmd for cmd in self.commands), 2)
        self.assertIn("uninstall", self.commands[-1])

    def test_process_reuse_restart_and_unconfirmed_stop_are_rejected(self):
        for pids, stop in [(["3", "3"], "code:1"),
                           (["3", "3"], ""), (["3", "3"], "code:127")]:
            self.pids, self.stopped = iter(pids), stop
            with self.assertRaises(ValueError):
                self.usb()
            self.assertIn("uninstall", self.commands[-1])

    def test_ci_only_collects_build_report(self):
        workflow = (android.ROOT / ".github/workflows/unity-regression.yml").read_text(encoding="utf-8")
        self.assertIn("Invoke-AndroidRegression.ps1", workflow)
        self.assertIn("$reportRoot/public/android.json", workflow)
        self.assertNotIn("--physical-usb", workflow)
