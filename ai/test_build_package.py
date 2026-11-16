"""Small stdlib regression for the release manifest; no packaging tool or key required."""
import hashlib
import json
import tempfile
from pathlib import Path

from build_package import AI, source_files, write_manifest


def test_manifest():
    with tempfile.TemporaryDirectory() as directory:
        folder = Path(directory)
        payload = b"test package executable"
        (folder / "numerforge-ai.exe").write_bytes(payload)
        write_manifest(folder)
        manifest = json.loads((folder / "package-manifest.json").read_text(encoding="utf-8"))
        assert manifest["version"] == 2
        assert manifest["files"] == [{"path": "numerforge-ai.exe", "size": len(payload),
                                     "sha256": hashlib.sha256(payload).hexdigest()}]
        sources = {entry["path"]: entry for entry in manifest["sources"]}
        assert "agent/agent_runner.py" in sources and "mcp-server/tools/live_state_tools.py" in sources
        assert not any("tests" in Path(name).parts or Path(name).name.startswith("test_") or Path(name).name.startswith(".env") for name in sources)
        for path in source_files():
            assert sources[path.relative_to(AI).as_posix()]["sha256"] == hashlib.sha256(path.read_bytes()).hexdigest()
        write_manifest(folder)
        assert json.loads((folder / "package-manifest.json").read_text(encoding="utf-8")) == manifest


def test_manifest_tracks_runtime_source_changes(monkeypatch, tmp_path):
    import build_package
    source = tmp_path / "agent" / "agent_runner.py"
    source.parent.mkdir()
    source.write_text("value = 1\n", encoding="utf-8")
    monkeypatch.setattr(build_package, "AI", tmp_path)
    monkeypatch.setattr(build_package, "source_files", lambda: [source])
    folder = tmp_path / "package"
    folder.mkdir()
    (folder / "numerforge-ai.exe").write_bytes(b"fixture")
    write_manifest(folder)
    before = json.loads((folder / "package-manifest.json").read_text())
    source.write_text("value = 2\n", encoding="utf-8")
    write_manifest(folder)
    after = json.loads((folder / "package-manifest.json").read_text())
    assert before["files"] == after["files"]
    assert before["sources"][0]["path"] == after["sources"][0]["path"] == "agent/agent_runner.py"
    assert before["sources"][0]["sha256"] != after["sources"][0]["sha256"]
    assert after["sources"][0]["sha256"] == hashlib.sha256(source.read_bytes()).hexdigest()


def test_notices_cover_bundled_libraries(tmp_path):
    from build_package import SECRET, write_notices
    write_notices(tmp_path)
    text = (tmp_path / "THIRD_PARTY_NOTICES.txt").read_text(encoding="utf-8")
    assert "Python Software Foundation" in text and "\npydantic " in text and "Permission is hereby granted" in text
    assert not SECRET.search(text.encode())


if __name__ == "__main__":
    test_manifest()
    print("Package manifest check passed")
