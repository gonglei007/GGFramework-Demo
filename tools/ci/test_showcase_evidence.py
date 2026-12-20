"""Do not count the lifecycle summary as another editor play session."""
import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ShowcaseEvidenceTests(unittest.TestCase):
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
