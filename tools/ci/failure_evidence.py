"""Collect failure evidence before Actions removes RUNNER_TEMP. Public data is allowlisted."""
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import time
import zipfile


TIMING = re.compile(r'\[TransferTiming\] mode=slow elapsedMs=\d+ sent=\d+ received=\d+ maxGapMs=\d+ bodies=\d+ idleSeconds=\d+ sessionSeconds=\d+')
MARKERS = ('Payload idle timeout', 'Session timeout', 'Connection was reset', 'Crash!!!',
           'Unity Data Store service shutdown timeout', 'TimeoutException', 'Smoke watchdog timeout',
           'Hot update stalled', 'Hot update budget exhausted',
           'Failed to create CoreCLR', 'Out Of Memory', '0x800705AF', '0x8007000E')
LOG = re.compile(r'(?:import-(?:Android|Win64)-[1-3]\.log(?:\.json)?|upm-(?:Android|Win64)-[1-3]\.log|(?:sample-bundles|core-editmode|editor-startup|player-startup|editor-smoke|player-smoke|android)\.log)')


def digest(path):
    with path.open('rb') as f:
        h = hashlib.sha256()
        for block in iter(lambda: f.read(1024 * 1024), b''):
            h.update(block)
        return h.hexdigest()


def snapshot(path):
    for attempt in range(5):
        try:
            return path.read_bytes()
        except OSError:
            if attempt < 4:
                time.sleep(.25)
    return None


def collect(temp, archive, run, attempt, commit):
    if not (re.fullmatch('[0-9]+', run) and re.fullmatch('[0-9]+', attempt)
            and re.fullmatch('[a-f0-9]{40}', commit)):
        raise ValueError('Invalid run identity')
    desktop = temp / ('ggframework-' + run)
    coroutine = temp / f'coroutine-{run}-{attempt}'
    roots = {'desktop-import': temp / ('import-' + run), 'desktop': desktop / 'private',
             'coroutine-import': coroutine / 'import', 'coroutine': coroutine / 'regression/private',
             'android': temp / ('android-' + run) / 'private'}
    for profile in ('desktop', 'coroutine'):
        roots[profile + '-player'] = roots[profile] / 'player-smoke-player'
    public = desktop / 'public'
    public.mkdir(exist_ok=True, parents=True)
    report = dict(commit=commit, run=run, attempt=attempt, logs=[])
    dest = public / 'failure-context.json'
    def save():
        dest.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    save()
    private = archive / f'{run}-{attempt}-failure.zip' if archive else None
    pending = private.with_suffix('.zip.partial') if private else None
    bundle = zipfile.ZipFile(pending, 'x', zipfile.ZIP_DEFLATED) if private else None
    try:
        for stage, root in roots.items():
            for file in sorted(root.glob('*')):
                allowed = (file.name == 'player-smoke-results.txt' if stage.endswith('-player')
                           else LOG.fullmatch(file.name))
                if not allowed or not file.is_file():
                    continue
                if not file.resolve().is_relative_to(temp.resolve()) or any(
                        p.is_symlink() or
                        getattr(p.lstat(), 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
                        for p in (file, root)):
                    continue
                name = stage + '/' + file.name
                data = snapshot(file)
                entry = dict(name=name, readable=data is not None)
                report['logs'].append(entry)
                if data is None:
                    continue
                text = data.decode('utf-8-sig', errors='replace')
                entry.update(sha256=hashlib.sha256(data).hexdigest(), size=len(data),
                             markers=[m for m in MARKERS if m in text], timing=TIMING.findall(text)[-4:])
                if file.name.endswith('.json'):
                    try:
                        state = json.loads(text)
                        if isinstance(state, dict) and state.get('phase') in (
                                'completed', 'unknown', 'packages', 'assets', 'bee', 'bee-exited', 'shutdown', 'native-crash'):
                            entry['phase'] = state['phase']
                            for key in ('attempt', 'elapsedSeconds', 'exitCode', 'timeout'):
                                if type(state.get(key)) in (int, bool):
                                    entry[key] = state[key]
                    except ValueError:
                        entry['invalid'] = True
                if bundle:
                    bundle.writestr(name, data)
        save()
        if bundle:
            bundle.write(dest, dest.name)
    finally:
        if bundle:
            bundle.close()
    if private:
        with zipfile.ZipFile(pending) as z:
            if z.testzip() or z.read(dest.name) != dest.read_bytes():
                raise ValueError('Invalid failure archive')
            for item in report['logs']:
                if item['readable'] and hashlib.sha256(z.read(item['name'])).hexdigest() != item['sha256']:
                    raise ValueError('Log digest mismatch')
        expected = digest(pending)
        if private.exists():
            raise FileExistsError(private)
        pending.rename(private)
        if digest(private) != expected:
            raise ValueError('Archive digest mismatch')
        with private.with_suffix('.zip.sha256').open('x', encoding='ascii') as out:
            out.write(expected)
        if private.with_suffix('.zip.sha256').read_text(encoding='ascii') != expected:
            raise ValueError('Archive sidecar mismatch')
        report['privateArchiveSha256'] = expected
        save()


if __name__ == '__main__':
    env = os.environ
    root = env.get('GGFRAMEWORK_ARCHIVE_ROOT')
    collect(Path(env['RUNNER_TEMP']), Path(root) if root else None, env['GITHUB_RUN_ID'],
            env['GITHUB_RUN_ATTEMPT'], env['GITHUB_SHA'])
