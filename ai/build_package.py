"""
Builds the release AI service (A5-02): `uv run --project ai --group package python ai/build_package.py` → ai/dist/AiService/.
BuildScript copies that folder next to the player build. Fails if a key or .env ended up in the package.
"""

import re
import hashlib
import json
import subprocess
import sys
from pathlib import Path

AI = Path(__file__).resolve().parent
OUT = AI / "dist" / "AiService"
SECRET = re.compile(rb"sk-[A-Za-z0-9_-]{20,}")


def write_manifest(folder=OUT):
    """Integrity/completeness metadata consumed by Unity's release build hook."""
    entries = []
    for p in sorted(folder.rglob("*")):
        if p.is_file() and p.name != "package-manifest.json":
            entries.append({"path": p.relative_to(folder).as_posix(), "size": p.stat().st_size,
                            "sha256": hashlib.sha256(p.read_bytes()).hexdigest()})
    (folder / "package-manifest.json").write_text(
        json.dumps({"version": 1, "files": entries}, indent=2), encoding="utf-8")


def main():
    subprocess.run([sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "numerforge-ai.spec"],
                   cwd=AI, check=True)
    leaks = [p for p in OUT.rglob("*") if p.is_file() and (p.name.startswith(".env") or
             (p.suffix in {".json", ".md", ".txt", ".cfg", ".ini"} and SECRET.search(p.read_bytes())))]
    if leaks:
        sys.exit("Package contains secrets/.env: " + ", ".join(str(p.relative_to(OUT)) for p in leaks))
    write_manifest()
    print(f"AI service package: {OUT}")


if __name__ == "__main__":
    main()
