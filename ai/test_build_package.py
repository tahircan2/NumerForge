"""Small stdlib regression for the release manifest; no packaging tool or key required."""
import hashlib
import json
import tempfile
from pathlib import Path

from build_package import write_manifest


def test_manifest():
    with tempfile.TemporaryDirectory() as directory:
        folder = Path(directory)
        payload = b"test package executable"
        (folder / "numerforge-ai.exe").write_bytes(payload)
        write_manifest(folder)
        manifest = json.loads((folder / "package-manifest.json").read_text(encoding="utf-8"))
        assert manifest["version"] == 1
        assert manifest["files"] == [{"path": "numerforge-ai.exe", "size": len(payload),
                                     "sha256": hashlib.sha256(payload).hexdigest()}]
        write_manifest(folder)
        assert json.loads((folder / "package-manifest.json").read_text(encoding="utf-8")) == manifest


if __name__ == "__main__":
    test_manifest()
    print("Package manifest check passed")
