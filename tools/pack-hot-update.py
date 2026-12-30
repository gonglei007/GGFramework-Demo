"""Rebuild the Demo's offline UPM previews from sibling GGResource and GGNetwork checkouts."""
import argparse
import hashlib
import gzip
import io
import json
import tarfile
import subprocess
import tempfile
from pathlib import Path

demo = Path(__file__).resolve().parents[1]
resource = demo.parent / "GGFramework-GGResource"
output = demo / "unity_project" / "Packages" / "Previews"
output.mkdir(exist_ok=True)

def pack(root, local=False):
    metadata = json.loads((root / "package.json").read_text(encoding="utf-8"))
    buffer = io.BytesIO()
    with tarfile.open(fileobj=buffer, mode="w", format=tarfile.GNU_FORMAT if local else tarfile.DEFAULT_FORMAT) as archive:
        for path in sorted(root.rglob("*")):
            if not path.is_file() or path.suffix not in (".cs", ".asmdef", ".json", ".md", ".meta"):
                continue
            # Every allowed file is text. Local archive names include a content
            # hash, so a Windows checkout must yield the same bytes as an LF one.
            data = path.read_bytes().replace(b"\r\n", b"\n")
            info = tarfile.TarInfo("package/" + path.relative_to(root).as_posix())
            info.size = len(data)
            archive.addfile(info, io.BytesIO(data))
    if local:
        data = gzip.compress(buffer.getvalue(), mtime=0)
        digest = hashlib.sha256(data).hexdigest()[:10]
        filename = f"{metadata['name']}-{metadata['version']}-{digest}.tgz"
        (output / filename).write_bytes(data)
        return metadata, "file:Previews/" + filename
    archive_path = output / (metadata["name"] + ".tgz")
    with archive_path.open("wb") as target, gzip.GzipFile(filename="", fileobj=target, mode="wb", mtime=0) as gz:
        gz.write(buffer.getvalue())
    print(archive_path.name)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--use-local-hot-update", action="store_true",
                    help="Pack the hot update runtime, editor and ToLua adapter and switch the Demo to local UPM archives.")
if parser.parse_args().use_local_hot_update:
    manifest_file = output.parent / "manifest.json"
    lock_file = output.parent / "packages-lock.json"
    manifest = json.loads(manifest_file.read_text(encoding="utf-8"))
    lock = json.loads(lock_file.read_text(encoding="utf-8"))
    for directory in ("HotUpdate", "HotUpdate.Editor", "HotUpdate.ToLua"):
        package, url = pack(resource / directory, local=True)
        name = package["name"]
        manifest["dependencies"][name] = url
        lock["dependencies"][name] = dict(version=url, depth=0, source="local-tarball",
                                          dependencies=package["dependencies"])
        # A new direct dependency of a preview package can shorten an existing
        # transitive path (e.g. Mono.Cecil via Collections was at depth 2).
        for dependency in package["dependencies"]:
            resolved = lock["dependencies"].get(dependency)
            if resolved is not None:
                resolved["depth"] = min(resolved["depth"], 1)
        print(name, url)
    for path, obj in [(manifest_file, manifest), (lock_file, lock)]:
        path.write_text(json.dumps(obj, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
else:
    for directory in ("HotUpdate", "HotUpdate.Editor"):
        pack(resource / directory)
    with tempfile.TemporaryDirectory() as temp:
        dest = Path(temp) / "transport"
        exporter = demo.parent / "GGFramework-GGNetwork" / "Packaging" / "export-transport.mjs"
        subprocess.run(["node", str(exporter), str(dest)], check=True)
        pack(dest / "package")
