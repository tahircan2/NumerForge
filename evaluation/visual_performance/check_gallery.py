"""Validate native three-zoom art captures; image readability still needs visual inspection."""
import json
from pathlib import Path, PureWindowsPath
import struct
import sys


def check(stem):
    stem = Path(stem)
    base = json.loads(stem.with_suffix('.json').read_text(encoding='utf-8-sig'))
    assert base['screenshotCaptured'] and not base['isEditor']
    assert base['seconds'] >= 60 and (base['width'], base['height']) == (1920, 1080)
    expected = {(focus, weather, zoom)
                for focus in ('home', 'obelisk', 'weather-zone')
                for weather in (('Clear', 'Storm', 'Heatwave') if focus == 'weather-zone' else ('Clear',))
                for zoom in range(3)}
    seen, heights = set(), {}
    for file in stem.parent.glob(stem.name + '_*.json'):
        row = json.loads(file.read_text(encoding='utf-8-sig'))
        key = (row['focus'], row['weather'], row['zoom'])
        assert key in expected and key not in seen, (file, key)
        seen.add(key)
        assert row['captured'] and not row['transitioning'], file
        if row['focus'] == 'weather-zone':
            assert row['insideWeatherZone'], file
        png = file.with_suffix('.png').read_bytes()
        assert png[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', png[16:24]) == (1920, 1080), file
        assert (row['width'], row['height']) == (1920, 1080)
        assert PureWindowsPath(row['screenshot']).name == file.with_suffix('.png').name
        heights.setdefault((row['focus'], row['weather']), {})[row['zoom']] = row['cameraPosition']['y']
    assert seen == expected, expected - seen
    assert all(group[0] < group[1] < group[2] for group in heights.values()), heights
    print('PASS: 15 native 1080p captures, three ordered zooms, actual steady weather zone states')


if __name__ == '__main__':
    check(sys.argv[1])
