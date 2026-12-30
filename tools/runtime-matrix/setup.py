"""Prepare a clean, isolated Unity player without the legacy Demo's native plugins."""
from pathlib import Path
import argparse, shutil, json, os
p = argparse.ArgumentParser()
p.add_argument('project', type=Path)
p.add_argument('--hybrid', type=Path, help='Local hybridclr_unity 10.0.0 checkout')
args = p.parse_args()
here = Path(__file__).resolve().parent
demo = here.parents[1] / 'unity_project'
repo = Path(os.environ.get('GG_RESOURCE_SOURCE', demo.parents[1] / 'GGFramework-GGResource'))
project = args.project.resolve()
project.mkdir(parents=True, exist_ok=False)
for sub in ['Assets/Editor','Packages','ProjectSettings']:
    (project/sub).mkdir(parents=True)
shutil.copy(demo/'ProjectSettings/ProjectVersion.txt',project/'ProjectSettings')
deps = {'com.unity.modules.assetbundle':'1.0.0'}
def local(folder):
    name = json.loads((folder/'package.json').read_text(encoding='utf-8'))['name']
    deps[name] = 'file:' + folder.resolve().as_posix()
version = json.loads((demo/'Packages/packages-lock.json').read_text(encoding='utf-8'))['dependencies']
core = version['com.gonglei.ggframework.gghotupdate']
def mount(folder):
    if core['source'] != 'git':
        local(repo/folder)
        return
    name = 'com.gonglei.ggframework.gg' + folder.lower()
    if folder == 'HotUpdate.HybridCLR':
        base, separator, revision = core['version'].partition('?path=/HotUpdate#')
        if not separator or not revision:
            raise ValueError('Expected a pinned HotUpdate Git URL')
        if revision.startswith('hotupdate-v'):
            revision = revision.replace('hotupdate-v', 'hotupdate-hybridclr-v', 1)
        elif revision != core['hash']:
            raise ValueError('Expected a hotupdate-v tag or the locked commit')
        deps[name] = f'{base}?path=/HotUpdate.HybridCLR#{revision}'
    else:
        if version[name].get('hash') != core['hash']:
            raise ValueError(f'UPM revision mismatch: {name}')
        deps[name] = version[name]['version']
    (project/'expected-commit.txt').write_text(core['hash'], encoding='ascii')
for name in ['HotUpdate','HotUpdate.Editor']:
    mount(name)
for name in ['ggnetwork.transport','ggresource.versioning','newtonsoft-json','mono-cecil']:
    candidates = [f for f in (demo/'Library/PackageCache').glob('*.'+name+'@*')
                  if json.loads((f/'package.json').read_text(encoding='utf-8'))['name'] in version]
    folder, = candidates
    local(folder)
if args.hybrid:
    local(args.hybrid)
    mount('HotUpdate.HybridCLR')
    shutil.copytree(here/'Rules',project/'Assets/Rules')
    (project/'Assets/csc.rsp').write_text('-define:GG_HYBRID\n')
for sub in ['Editor','Runtime']:
    if (here/sub).exists():
        shutil.copytree(here/sub,project/'Assets'/sub,dirs_exist_ok=True)
(project/'Packages/manifest.json').write_text(json.dumps(dict(dependencies=deps),indent=2)+'\n')
