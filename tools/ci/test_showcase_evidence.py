"""Do not count the lifecycle summary as another editor play session."""
import json
from pathlib import Path
import re
import unittest
from tempfile import TemporaryDirectory

from csasync_profile import ASSEMBLIES, PACKAGE, STAGES, coroutine_profile, prepare, verify
from verify_results import check_shop, check_startup

ROOT = Path(__file__).resolve().parents[2]


class ShowcaseEvidenceTests(unittest.TestCase):
    def test_recovery_boundaries_are_exact_and_shared(self):
        stages = json.loads((ROOT / 'ci/unity-regression.json').read_text(encoding='utf-8'))['stages']
        editor, player = [s['reports'][0] for s in stages if s['name'] in ('editor-startup', 'player-startup')]
        required = editor['required']
        self.assertEqual(required, player['required'])
        for report in (editor, player):
            self.assertEqual(report['minimum'], len(required))
        rows = ['PASS: ' + name for name in required]
        check_startup(rows, required)
        for scenario in ('Logout', 'Account switch', 'Shutdown'):
            row = f'PASS: Recovery boundary {scenario} cancels the waiter and discards the held catch-up'
            self.assertIn(row, rows)
            for replacement in ([], [rows[0]], [row + ' (skipped)'], [row, row]):
                with self.assertRaises(ValueError):
                    check_startup([r for r in rows if r != row] + replacement, required)

    def test_fallback_removes_only_csasync_and_rejects_stale_assemblies(self):
        with TemporaryDirectory() as temp:
            clone = Path(temp)
            (clone / ".git").mkdir()
            manifests = ("unity_project/Packages/manifest.json", "unity_project/Packages/packages-lock.json")
            for name in (*manifests, "ci/unity-regression.json"):
                path = clone / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes((ROOT / name).read_bytes())
            prepare(clone)
            for name in manifests:
                expected = json.loads((ROOT / name).read_bytes())
                del expected["dependencies"][PACKAGE]
                self.assertEqual(json.loads((clone / name).read_bytes()), expected)
            project = clone / "unity_project"
            for subdir in ("Library/ScriptAssemblies", "output/showcase/GGFrameworkDemo_Data/Managed"):
                folder = project / subdir
                folder.mkdir(parents=True)
                (folder / "GGFramework.Demo.Orchestration.dll").touch()
            verify(project, False)
            with self.assertRaises(ValueError):
                prepare(clone)
            for dll in ASSEMBLIES:
                stale = folder / dll
                stale.touch()
                with self.assertRaises(ValueError):
                    verify(project, False)
                stale.unlink()

    def test_optional_startup_and_shop_profiles(self):
        path = ROOT / "ci/unity-regression.json"
        installed = json.loads(path.read_text(encoding="utf-8"))
        fallback = coroutine_profile(json.loads(path.read_text(encoding="utf-8")))
        self.assertEqual(tuple(s["name"] for s in fallback["stages"]), STAGES)
        for contract, backend, total in ((installed, "CsAsync", 196), (fallback, "Coroutine", 190)):
            stages = {s["name"]: s for s in contract["stages"]}
            for host in ("editor", "player"):
                report = stages[host + "-startup"]["reports"][0]
                required = report["required"]
                self.assertEqual(total, report["minimum"])
                self.assertEqual(total, len(required))
                self.assertIn(f"Update {backend} runs restore upgrade and read in order", required)
                self.assertEqual(13, len([r for r in required if r.startswith("Update ")]))
                self.assertIn(f"Room {backend} loads all five assets in serial mode", required)
                self.assertEqual(12, len([r for r in required if r.startswith("Room ")]))
                self.assertEqual(15, len([r for r in required if r.startswith("Tasks ")]))
                self.assertIn(f"Preload {backend} delivers all five lobby resources", required)
                self.assertEqual(12, len([r for r in required if r.startswith("Preload ")]))
                self.assertEqual(12, len([r for r in required if r.startswith("Fault panel ")]))
                self.assertEqual(16, len([r for r in required if r.startswith("Star flight ")]))
                self.assertEqual(13, len([r for r in required if r.startswith("Star continuity ")]))
                self.assertEqual(6, len([r for r in required if r.startswith("Diagnostics ")]))
                rows = ["PASS: " + name for name in required]
                check_startup(rows, required)
                for row in rows:
                    if row.startswith(("PASS: Preload ", "PASS: Room ", "PASS: Tasks ", "PASS: Update ", "PASS: Diagnostics ", "PASS: Fault panel ", "PASS: Star flight ", "PASS: Star continuity ")):
                        with self.assertRaises(ValueError):
                            check_startup([x for x in rows if x != row], required)
                shop = stages[host + "-smoke"]["reports"][0]["required"]
                self.assertEqual(8, len([r for r in shop if r.startswith("Diagnostics ")]))
                name = "CsAsync" if backend == "CsAsync" else "coroutine fallback"
                self.assertIn(f"Shop batch uses {name} for limited icon dispatch", shop)

    def test_csasync_tag_and_evidence_are_pinned(self):
        packages = ROOT / "unity_project/Packages"
        package = "com.gonglei.csasync"
        url = "https://github.com/gonglei007/CsAsync.git?path=/Packages/com.gonglei.csasync#unity-v0.1.0-preview.1"
        manifest = json.loads((packages / "manifest.json").read_text(encoding="utf-8"))
        lock = json.loads((packages / "packages-lock.json").read_text(encoding="utf-8"))
        self.assertEqual(manifest["dependencies"][package], url)
        self.assertEqual(lock["dependencies"][package], dict(
            version=url, source="git", depth=0, dependencies={},
            hash="ea1a65365a822fab68c40e3d864da93a4cb1dd8a"))
        stages = json.loads((ROOT / "ci/unity-regression.json").read_text(encoding="utf-8"))["stages"]
        for stage in ("editor-startup", "player-startup"):
            required = next(s for s in stages if s["name"] == stage)["reports"][0]["required"]
            witnesses = [name for name in required if name.startswith("CsAsync ")]
            self.assertEqual(len(witnesses), 6)
            for omitted in witnesses:
                with self.assertRaises(ValueError):
                    check_startup(["PASS: " + name for name in required if name != omitted], required)

    def test_shop_limits_cancellation_and_fallback_evidence(self):
        stages = json.loads((ROOT / 'ci/unity-regression.json').read_text(encoding='utf-8'))['stages']
        editor, player = [[name for name in s['reports'][0]['required'] if name.startswith('Shop batch ')]
                          for s in stages if s['name'] in ('editor-smoke', 'player-smoke')]
        self.assertEqual(editor, player)
        self.assertEqual(len(set(editor)), 8)
        rows = ['PASS: ' + name for name in editor]
        check_shop(rows, editor)
        for row in rows:
            with self.assertRaises(ValueError):
                check_shop([r for r in rows if r != row], editor)
            with self.assertRaises(ValueError):
                check_shop(rows + [row], editor)
        # A missing optional assembly must not silently pass the installed-package job.
        with self.assertRaises(ValueError):
            check_shop([row.replace('CsAsync', 'coroutine fallback') for row in rows], editor)

    def test_both_clients_require_three_ordered_rounds(self):
        stages = json.loads((ROOT / 'ci/unity-regression.json').read_text(encoding='utf-8'))['stages']
        for stage in ('editor-startup', 'player-startup'):
            required = next(s for s in stages if s['name'] == stage)['reports'][0]['required']
            rounds = [f'Journey Battle {i} ends once and returns all round resources' for i in range(1, 4)]
            self.assertEqual([r for r in required if r.startswith('Journey Battle')], rounds)
            rows = ['PASS: ' + r for r in required]
            i, j = (required.index(r) for r in rounds[:2])
            rows[i], rows[j] = rows[j], rows[i]
            with self.assertRaises(ValueError):
                check_startup(rows, required)

    def test_editor_play_count(self):
        contract = json.loads((ROOT / 'ci/unity-regression.json').read_text(encoding='utf-8'))
        stage = next(s for s in contract['stages'] if s['name'] == 'editor-lifecycle')
        source = ROOT / 'unity_project/Assets/FrameworkShowcase/Editor/ShowcaseLifecycleTools.cs'
        cycles = [r['source'] for r in stage['reports'] if 'lifecycle-cycle-' in r['source']]
        self.assertEqual(cycles, [f'Logs/showcase-lifecycle-cycle-{i}.txt' for i in (1, 2)])
        self.assertIn('Begin(2, true)', source.read_text(encoding='utf-8'))
        self.assertIn('Logs/showcase-lifecycle-results.txt', [r['source'] for r in stage['reports']])
        history = (ROOT / 'documents/showcase-verification.md').read_text(encoding='utf-8')
        self.assertNotIn('关闭 Domain Reload 连跑三轮', history)
        self.assertNotRegex(history, re.compile(r'^\|[^|]+\|[^|]*三轮(?:各|均)', re.M))
