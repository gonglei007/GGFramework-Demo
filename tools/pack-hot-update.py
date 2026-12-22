"""Rebuild the Demo's offline UPM previews from a sibling GGResource checkout."""
import gzip
import io
import json
import tarfile
from pathlib import Path

demo = Path(__file__).resolve().parents[1]
resource = demo.parent / "GGFramework-GGResource"
output = demo / "unity_project" / "Packages" / "Previews"
output.mkdir(exist_ok=True)

for directory in ("HotUpdate", "HotUpdate.Editor", "Lua"):
    root = resource / directory
    metadata = json.loads((root / "package.json").read_text(encoding="utf-8"))
    buffer = io.BytesIO()
    with tarfile.open(fileobj=buffer, mode="w") as archive:
        for path in sorted(root.rglob("*")):
            if not path.is_file() or path.suffix not in (".cs", ".asmdef", ".json", ".md", ".meta"):
                continue
            data = path.read_bytes().replace(b"\r\n", b"\n")
            info = tarfile.TarInfo("package/" + path.relative_to(root).as_posix())
            info.size = len(data)
            archive.addfile(info, io.BytesIO(data))
    archive_path = output / (metadata["name"] + ".tgz")
    with archive_path.open("wb") as target, gzip.GzipFile(filename="", fileobj=target, mode="wb", mtime=0) as gz:
        gz.write(buffer.getvalue())
    print(archive_path.name)
