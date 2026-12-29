"""Fail-closed validation of freshly produced Unity regression evidence (stdlib only)."""
from __future__ import annotations
import argparse
import datetime as dt
import hashlib
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


def validate_contract(contract: dict) -> None:
    if contract.get('schemaVersion') != 1 or contract.get('unityVersion') != '6000.7.0f1':
        raise ValueError('Unsupported contract or Unity version')
    stages = contract.get('stages', [])
    names = [s['name'] for s in stages]
    if not names or len(set(names)) != len(names) or any(not re.fullmatch(r'[a-z0-9-]+', n) for n in names):
        raise ValueError('Stages must have unique safe names')
    for stage in stages:
        if stage['kind'] not in ('nunit', 'method', 'player'):
            raise ValueError('Unknown stage kind')
        if stage['kind'] == 'nunit' and (stage['platform'] not in ('EditMode', 'PlayMode') or stage['minimum'] < 1):
            raise ValueError('NUnit must execute at least one test')
        for report in stage.get('reports', []):
            if report['minimum'] < 1 or Path(report['source']).is_absolute() or '..' in Path(report['source']).parts:
                raise ValueError('Invalid text report contract')
        for output in stage.get('producedFiles', []):
            if Path(output).is_absolute() or '..' in Path(output).parts or '\\' in output:
                raise ValueError('Invalid produced file path')
    if contract.get('packageMode') and contract.get('projectPath'):
        raise ValueError('Package hosts are generated outside the package')


def nunit_result(path: Path, minimum: int) -> dict:
    root = ET.parse(path).getroot()
    cases = list(root.iter('test-case'))
    counts = {key: int(root.get(key, '-1')) for key in ('total', 'passed', 'failed', 'skipped', 'inconclusive')}
    if root.tag != 'test-run' or root.get('result') != 'Passed':
        raise ValueError('NUnit run did not pass')
    if counts['passed'] < minimum or counts['passed'] != counts['total'] or counts['total'] != len(cases):
        raise ValueError('Missing/zero tests or inconsistent NUnit counts')
    if any(counts[k] != 0 for k in ('failed', 'skipped', 'inconclusive')) or any(c.get('result') != 'Passed' for c in cases):
        raise ValueError('Failed, skipped or inconclusive NUnit case')
    return {'kind': 'nunit', **counts, 'cases': [{'name': c.get('fullname'), 'result': c.get('result')} for c in cases]}


def check_journey(assertions, required):
    ordered = ['PASS: ' + name for name in required if name.startswith('Journey ')]
    if [row for row in assertions if row.startswith('PASS: Journey ')] != ordered:
        raise ValueError('Incomplete or reordered business journey')


def check_startup(assertions, required):
    check_journey(assertions, required)
    # Other stages can specify a sample of witnesses. Startup lists every assertion.
    expected = {'PASS: ' + name for name in required}
    if len(expected) != len(required) or len(assertions) != len(expected) or set(assertions) != expected:
        raise ValueError('Expected every startup assertion exactly once')


SMOKE_PHASES = (
    "play-mode core optional-core shop effects resources bundles groups files dns legacy-http "
    "legacy-download legacy-package hot-update budget navigation channel auth ownership websocket "
    "http lua complete success"
).split()


def smoke_timing(lines, passed):
    if len(lines) != len(SMOKE_PHASES) - 1:
        raise ValueError("Missing or duplicate Editor smoke timing")
    rows = []
    total = checks = hot = 0
    for phase, next_phase, line in zip(SMOKE_PHASES, SMOKE_PHASES[1:], lines):
        prefix = f"[SmokeTiming] phase={phase} next={next_phase} "
        fields = ("totalMs", "phaseMs", "gapMs", "checks", "delta", "leftMs", "hotMs")
        values = re.fullmatch(re.escape(prefix) + " ".join(k + "=([0-9]+)" for k in fields), line)
        if not values:
            raise ValueError(f"Invalid Editor smoke timing at {phase}")
        row = dict(zip(fields, map(int, values.groups())))
        if (abs(row["totalMs"] - total - row["phaseMs"]) > 1
                or row["gapMs"] > row["phaseMs"] + 1
                or row["checks"] != checks + row["delta"]
                or not hot <= row["hotMs"] <= 600000):
            raise ValueError(f"Inconsistent Editor smoke timing at {phase}")
        total, checks, hot = row["totalMs"], row["checks"], row["hotMs"]
        rows.append(dict(phase=phase, **row))
    if checks != passed:
        raise ValueError("Editor smoke timing does not match report")
    return rows


def check_shop(assertions, required):
    for name in required:
        if name.startswith("Shop batch ") and assertions.count("PASS: " + name) != 1:
            raise ValueError("Expected one exact shop batch assertion: " + name)


def text_result(path: Path, minimum: int, required: list[str], success_header: bool = True) -> dict:
    content = path.read_text(encoding='utf-8-sig')
    lines = content.splitlines()
    assertions = [line for line in lines if line.startswith('PASS: ')]
    if success_header and (not lines or lines[0] != 'SUCCESS'):
        raise ValueError('Missing SUCCESS header')
    if len(assertions) < minimum or any(line.startswith(('FAIL:', 'FAILURE')) for line in lines):
        raise ValueError('Missing assertions or failed text report')
    if any(needle not in content for needle in required):
        raise ValueError('Required lifecycle/cleanup evidence missing')
    return {'kind': 'text', 'passedAssertions': len(assertions), 'assertions': assertions, 'requiredEvidence': required}


CONTROL_NAMES = ('EventAfterExit', 'PoolReuse', 'ClosedPage', 'MixedRelease', 'UiBatch')


def check_controls(entry, private):
    nunit, *pairs = entry['reports']
    if len(pairs) != len(CONTROL_NAMES):
        raise ValueError('Missing paired controls')
    names = [c['name'] for c in nunit['cases']]
    for name, report in zip(CONTROL_NAMES, pairs):
        full = 'GGFramework.Demo.Tests.FailureControlTests.' + name
        rows = report['requiredEvidence']
        if (names.count(full) != 1 or len(rows) != 2 or
                not rows[0].startswith(name + ' rejected ') or
                not rows[1].startswith(name + ' accepted ') or
                rows[0].split(' ', 2)[2] == rows[1].split(' ', 2)[2] or
                report['assertions'] != ['PASS: ' + v for v in rows]):
            raise ValueError('Missing or incorrect failure control: ' + name)
    source = private / 'core-editmode-4.txt'
    extra = source.read_text(encoding='utf-8-sig').splitlines()[3:]
    if len(extra) != 3:
        raise ValueError('Missing UI timing')
    timing = {}
    for line, label, count in zip(extra, ('Hz', 'before', 'after'), (1, 8, 8)):
        key, _, raw = line.partition(' ')
        values = [int(tick) for tick in raw.split(',')]
        if key != label or len(values) != count or min(values) <= 0:
            raise ValueError('Invalid UI timing')
        timing[key] = values[0] if count == 1 else values
    pairs[-1]['timing'] = timing


def verify(contract: dict, record: dict, private: Path) -> dict:
    validate_contract(contract)
    expected = contract['stages']
    actual = record.get('stages', [])
    if [s['name'] for s in actual] != [s['name'] for s in expected]:
        raise ValueError('Stages missing, duplicated or out of order')
    summary = {'schemaVersion': 1, 'repository': record['repository'], 'commit': record['commit'],
               'unityVersion': contract['unityVersion'], 'result': 'Passed', 'stages': []}
    summary['environment'] = record.get('environment', {})
    for spec, stage in zip(expected, actual):
        if stage.get('exitCode') != 0 or stage.get('timedOut'):
            raise ValueError(f"{spec['name']}: process failed or timed out")
        entry = {k: stage[k] for k in ('name', 'startedUtc', 'finishedUtc', 'exitCode')}
        entry['mode'] = spec['kind']
        entry['graphicsEnabled'] = bool(spec.get('graphics', False))
        if spec['kind'] == 'nunit':
            entry['testPlatform'] = spec['platform']
        entry['reports'] = []
        produced = stage.get('producedFiles', [])
        if [v['file'] for v in produced] != spec.get('producedFiles', []):
            raise ValueError('Missing build outputs')
        entry['producedFiles'] = produced
        started = dt.datetime.fromisoformat(stage['startedUtc'].replace('Z', '+00:00')).timestamp()
        reports = ([{'file': spec['name'] + '.xml', 'kind': 'nunit', 'minimum': spec['minimum']}]
                   if spec['kind'] == 'nunit' else [])
        reports += [{**s, 'file': spec['name'] + '-' + str(i) + '.txt', 'kind': 'text'} for i, s in enumerate(spec.get('reports', []))]
        for report in reports:
            path = private / report['file']
            if not path.is_file() or path.stat().st_mtime < started - 2:
                raise ValueError(f"{spec['name']}: missing or stale report")
            result = (nunit_result(path, report['minimum']) if report['kind'] == 'nunit' else
                      text_result(path, report['minimum'], report.get('required', []), report.get('successHeader', True)))
            if spec['name'] in ('editor-smoke', 'player-smoke'):
                check_shop(result['assertions'], report['required'])
                for witness in report['required']:
                    if witness.startswith('Release ') and result['assertions'].count('PASS: ' + witness) != 1:
                        raise ValueError('Expected one exact hot release assertion: ' + witness)
            if spec['name'] in ('editor-startup', 'player-startup'):
                check_startup(result['assertions'], report['required'])
            result['rawReportSha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
            entry['reports'].append(result)
        if spec['name'] == 'core-editmode':
            check_controls(entry, private)
        if spec["name"] == "editor-smoke" and contract["repository"] == "gonglei007/GGFramework-Demo":
            entry["smokeTiming"] = smoke_timing(stage.get("smokeTiming", []), entry["reports"][0]["passedAssertions"])
        summary['stages'].append(entry)
    return summary


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument('--contract', type=Path, required=True)
    parser.add_argument('--record', type=Path)
    parser.add_argument('--output', type=Path)
    args = parser.parse_args()
    try:
        contract = json.loads(args.contract.read_text(encoding='utf-8-sig'))
        validate_contract(contract)
        if args.record:
            record = json.loads(args.record.read_text(encoding='utf-8-sig'))
            result = verify(contract, record, args.record.parent)
            if args.output:
                args.output.parent.mkdir(parents=True, exist_ok=True)
                args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
            print(f"Unity regression passed: {len(result['stages'])} stages; {result['commit']}")
        else:
            print(f"Contract valid: {len(contract['stages'])} stages")
        return 0
    except (KeyError, ValueError, OSError, ET.ParseError) as error:
        print(f'Unity regression FAILED: {error}', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
