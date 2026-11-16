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


def source_files():
    paths = [AI / name for name in ("numerforge_ai.py", "numerforge-ai.spec", "build_package.py", "pyproject.toml", "uv.lock")]
    for folder in ("agent", "mcp-server", "rag"):
        paths.extend(p for p in (AI / folder).rglob("*.py") if not p.name.startswith("test_")
                     and not {"tests", "__pycache__"}.intersection(p.relative_to(AI).parts))
    return sorted(paths)


def _file_entry(path, root):
    return {"path": path.relative_to(root).as_posix(), "size": path.stat().st_size,
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


def write_manifest(folder=OUT):
    """Integrity/completeness metadata consumed by Unity's release build hook."""
    entries = []
    for p in sorted(folder.rglob("*")):
        if p.is_file() and p.name != "package-manifest.json":
            entries.append(_file_entry(p, folder))
    (folder / "package-manifest.json").write_text(
        json.dumps({"version": 2, "files": entries, "sources": [_file_entry(p, AI) for p in source_files()]}, indent=2), encoding="utf-8")


LICENSE_FILE = re.compile(r"(LICEN[CS]E|COPYING|NOTICE|AUTHORS)", re.I)


def write_notices(folder=OUT):
    """MIT/BSD/Apache libraries bundled by PyInstaller require their notices in the distribution."""
    from importlib.metadata import distributions
    parts = ["NumerForge AI service — third-party notices\n\nPython runtime — Python Software Foundation License, "
             "https://docs.python.org/3/license.html\n"]
    for dist in sorted(distributions(), key=lambda d: d.metadata["Name"].lower()):
        meta = dist.metadata
        license_name = meta.get("License-Expression") or (meta.get("License") or "").split("\n")[0] or ", ".join(
            c.split(" :: ")[-1] for c in meta.get_all("Classifier") or [] if c.startswith("License ::")) or "see project"
        parts.append(f"\n{'=' * 78}\n{meta['Name']} {dist.version} — {license_name}\n{meta.get('Home-page') or ''}\n")
        for file in dist.files or []:
            if LICENSE_FILE.search(file.name) and file.suffix.lower() in {"", ".txt", ".md", ".rst"}:
                path = file.locate()
                text = path.read_text(encoding="utf-8", errors="replace") if path.is_file() else None
                if text:
                    parts.append(f"\n--- {file.name} ---\n{text.strip()}\n")
    (folder / "THIRD_PARTY_NOTICES.txt").write_text("".join(parts), encoding="utf-8")


def main():
    subprocess.run([sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "numerforge-ai.spec"],
                   cwd=AI, check=True)
    write_notices()
    leaks = [p for p in OUT.rglob("*") if p.is_file() and (p.name.startswith(".env") or
             (p.suffix in {".json", ".md", ".txt", ".cfg", ".ini"} and SECRET.search(p.read_bytes())))]
    if leaks:
        sys.exit("Package contains secrets/.env: " + ", ".join(str(p.relative_to(OUT)) for p in leaks))
    write_manifest()
    print(f"AI service package: {OUT}")


if __name__ == "__main__":
    main()
