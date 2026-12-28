"""Do not count the lifecycle summary as another editor play session."""
import json
from pathlib import Path
import re
import unittest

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
