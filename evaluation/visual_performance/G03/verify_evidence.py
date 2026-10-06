"""Run with Python 3; validate retained captures, not whole-game release readiness."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent


def read(name, units, seconds):
    report = json.loads((ROOT / (name + ".json")).read_text(encoding="utf-8"))
    assert report["screenshotCaptured"] and (ROOT / (name + ".png")).is_file(), name
    assert report["focused"] and report["unfocusedSamples"] == 0, name
    assert not report["isEditor"] and report["seconds"] >= seconds, name
    assert report["startUnits"] == report["endUnits"] == units, name
    assert (report["width"], report["height"], report["quality"], report["msaa"]) == (1920, 1080, "High", 4), name
    assert report["metrics"][3]["samples"] > 0, name
    return report


for units in (42, 200):
    before = read("controlled-before-" + str(units), units, 20)
    after = read("final-" + str(units), units, 60)
    for key in ("ssot", "seed", "api", "cpu", "gpu", "cameraPosition", "cameraRotation", "frameCap", "vsync"):
        assert before[key] == after[key], key
    assert after["metrics"][0]["p95"] < before["metrics"][0]["p95"]
    assert after["metrics"][3]["p50"] < before["metrics"][3]["p50"]
    print(f'{units}: final frame P50/P95/P99 = ' + "/".join(f'{after["metrics"][0][key]:.3f}' for key in ("p50", "p95", "p99")) + " ms")

for path in ROOT.glob("final-42_*_*.json"):
    shot = json.loads(path.read_text(encoding="utf-8"))
    assert shot["captured"] and not shot["transitioning"], path.name
    if shot["focus"] == "weather-zone":
        assert shot["insideWeatherZone"], path.name
assert len(list(ROOT.glob("final-42_*_*.json"))) == 15
assert (ROOT / "final-gallery.jpg").is_file()
print("PASS equal settings/scatter/camera, final 60s captures and 15 rendered gallery cases. Baseline windows are 20s; this is not combat/60-FPS acceptance.")
