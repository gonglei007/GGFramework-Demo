import copy
import datetime as dt
import json
import os
from pathlib import Path
import tempfile
import unittest
from verify_results import nunit_result, text_result, validate_contract, verify


class SmokeTimingTests(unittest.TestCase):
    def test_order_counts_intervals_and_untrusted_log_suffix(self):
        from verify_results import SMOKE_PHASES, smoke_timing
        lines = [f"[SmokeTiming] phase={name} next={after} totalMs={i} phaseMs=1 gapMs=1 "
                 f"checks={i} delta=1 leftMs=99999 hotMs=0"
                 for i, (name, after) in enumerate(zip(SMOKE_PHASES, SMOKE_PHASES[1:]), 1)]
        self.assertEqual(smoke_timing(lines, len(lines))[-1]["phase"], "complete")
        for bad in (lines[:-1], lines + lines[:1], lines[::-1],
                    [lines[0] + " extra"] + lines[1:],
                    [lines[0].replace("gapMs=1", "gapMs=8")] + lines[1:],
                    [lines[0].replace("delta=1", "delta=3")] + lines[1:]):
            with self.assertRaises(ValueError):
                smoke_timing(bad, len(lines))
        with self.assertRaises(ValueError):
            smoke_timing(lines, len(lines) + 1)


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def xml(self, **changes):
        attrs = dict(result='Passed', total='1', passed='1', failed='0', skipped='0', inconclusive='0')
        attrs.update(changes)
        p = self.root / 'test.xml'
        p.write_text('<test-run ' + ' '.join(f'{k}="{v}"' for k, v in attrs.items()) + '><test-case fullname="Release" result="Passed"/></test-run>', encoding='utf-8')
        return p

    def test_paired_evidence_requires_both_sides_and_named_cases(self):
        from verify_results import check_controls, CONTROL_NAMES
        contract = json.loads((Path(__file__).resolve().parents[2] / 'ci/unity-regression.json').read_text())
        stage, = [s for s in contract['stages'] if s['name'] == 'core-editmode']
        tests = [{'name': 'GGFramework.Demo.Tests.FailureControlTests.' + name} for name in CONTROL_NAMES]
        reports = [{'cases': tests}]
        for spec in stage['reports']:
            reports.append(dict(requiredEvidence=spec['required'],
                                assertions=['PASS: ' + s for s in spec['required']]))
        timing = self.root / 'core-editmode-4.txt'
        timing.write_text('SUCCESS\nx\ny\nHz 1000\nbefore 8,8,8,8,8,8,8,8\nafter 1,1,1,1,1,1,1,1\n')
        check_controls(dict(reports=reports), self.root)
        for index in range(len(reports)):
            bad = copy.deepcopy(reports)
            bad[index]['assertions' if index else 'cases'].pop()
            with self.assertRaises(ValueError):
                check_controls(dict(reports=bad), self.root)
        timing.write_text('SUCCESS\nx\ny\nHz 1000\nbefore 8\nafter 1\n')
        with self.assertRaises(ValueError):
            check_controls(dict(reports=reports), self.root)

    def test_real_case_required(self):
        self.assertEqual(nunit_result(self.xml(), 1)['passed'], 1)
        with self.assertRaises(ValueError):
            nunit_result(self.xml(total='0', passed='0'), 1)

    def test_skip_is_failure_even_if_root_says_passed(self):
        with self.assertRaises(ValueError):
            nunit_result(self.xml(skipped='1'), 1)

    def test_count_mismatch_and_failed_case_rejected(self):
        with self.assertRaises(ValueError):
            nunit_result(self.xml(total='2', passed='2'), 1)
        p = self.xml()
        p.write_text(p.read_text().replace('fullname="Release" result="Passed"', 'fullname="Release" result="Failed"'))
        with self.assertRaises(ValueError):
            nunit_result(p, 1)

    def test_cleanup_evidence_mandatory(self):
        p = self.root / 'life.txt'
        p.write_text('SUCCESS\nPASS: Release\n')
        with self.assertRaises(ValueError):
            text_result(p, 1, ['completed Play Mode exits=2'])
        p.write_text('FAILURE\nPASS: Release\ncompleted Play Mode exits=2\n')
        with self.assertRaises(ValueError):
            text_result(p, 1, ['completed Play Mode exits=2'])

    def test_stale_or_failed_process_cannot_reuse_success(self):
        contract = {'schemaVersion': 1, 'unityVersion': '6000.7.0f1', 'stages': [dict(name='test', kind='nunit', minimum=1, platform='EditMode')]}
        now = dt.datetime.now(dt.timezone.utc).isoformat()
        record = {'repository': 'example', 'commit': 'a' * 40, 'stages': [dict(name='test', startedUtc=now, finishedUtc=now, exitCode=0)]}
        self.xml()
        self.assertEqual(verify(contract, record, self.root)['result'], 'Passed')
        record['stages'][0]['exitCode'] = 1
        with self.assertRaises(ValueError):
            verify(contract, record, self.root)
        record['stages'][0]['exitCode'] = 0
        os.utime(self.root / 'test.xml', (0, 0))
        with self.assertRaises(ValueError):
            verify(contract, record, self.root)

    def test_missing_or_duplicate_stages_rejected(self):
        contract = {'schemaVersion': 1, 'unityVersion': '6000.7.0f1', 'stages': [dict(name='test', kind='nunit', minimum=1, platform='EditMode')]}
        with self.assertRaises(ValueError):
            verify(contract, {'stages': []}, self.root)
        bad = copy.deepcopy(contract)
        bad['stages'] *= 2
        with self.assertRaises(ValueError):
            validate_contract(bad)

    def test_successful_build_requires_produced_file_receipt(self):
        contract = {'schemaVersion': 1, 'unityVersion': '6000.7.0f1', 'stages': [dict(name='build', kind='method', producedFiles=['output/Player.exe'])]}
        now = dt.datetime.now(dt.timezone.utc).isoformat()
        record = {'repository': 'example', 'commit': 'a' * 40, 'stages': [dict(name='build', startedUtc=now, finishedUtc=now, exitCode=0)]}
        with self.assertRaises(ValueError):
            verify(contract, record, self.root)


if __name__ == '__main__':
    unittest.main()
