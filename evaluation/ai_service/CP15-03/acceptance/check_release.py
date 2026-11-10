"""Current release Player, real owned packaged service, zero budget and normal window close."""
import json
import ctypes
from ctypes import wintypes
import os
from pathlib import Path
import re
import socket
import subprocess
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[4]
OUT = Path(__file__).resolve().parent
if __name__ == "__main__":
    build = json.loads((OUT / "release-build.json").read_text())
    metadata = ROOT / "scratch/cp15-03/acceptance/release/NumerForge_Data/globalgamemanagers"
    assert "CP15" in build["product"] and build["product"].encode() in metadata.read_bytes(), "Clean isolated build required"
    with socket.socket() as sock:
        assert sock.connect_ex(("127.0.0.1", 8766)) != 0, "Existing listener; leave it alone"
    log = OUT / "release-log.txt"
    marker = ROOT / "scratch/cp15-03/acceptance/release-must-not-run.json"
    assert not marker.exists()
    env = dict(os.environ, OPENAI_API_KEY="fixture-not-a-key", AI_BUDGET_USD="0",
               AI_BUDGET_LEDGER=str(ROOT / "scratch/cp15-03/acceptance/release-budget.sqlite3"))
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = subprocess.SW_HIDE
    game = subprocess.Popen([str(ROOT / "scratch/cp15-03/acceptance/release/NumerForge.exe"), "-noaudio",
        "-screen-fullscreen", "0", "-screen-width", "640", "-screen-height", "360", "-cp15service",
        "-cp15result", str(marker), "-logFile", str(log)], env=env, startupinfo=startup,
        creationflags=subprocess.CREATE_NO_WINDOW)
    rows = []
    try:
        start = time.monotonic()
        ready_since = None
        while True:
            assert game.poll() is None, "Player exited early"
            try:
                with urllib.request.urlopen("http://127.0.0.1:8766/health", timeout=2) as reply:
                    health = json.load(reply)
                assert health["spend"]["budget_usd"] == 0 and health["spend"]["usd"] == 0
                assert health["spend"]["calls"] == 0 and health["reason"] == "budget_exhausted"
                ready_since = ready_since or time.monotonic()
                rows.append({"seconds": time.monotonic() - ready_since, "health": health})
                if time.monotonic() - ready_since >= 64:
                    break
            except OSError:
                assert time.monotonic() - start < 30, "Service never became healthy"
            time.sleep(2)
        text = log.read_text(encoding="utf-8", errors="replace")
        pids = re.findall(r"Started AI service pid (\d+) on port 8766", text)
        assert len(pids) == 1 and "[CP15]" not in text and not marker.exists()
        handles = []
        callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
        ctypes.windll.user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
        ctypes.windll.user32.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
        ctypes.windll.user32.EnumWindows.argtypes = [callback, wintypes.LPARAM]
        ctypes.windll.user32.PostMessageW.argtypes = [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]
        @callback
        def collect(hwnd, _):
            pid = ctypes.c_ulong()
            ctypes.windll.user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
            name = ctypes.create_unicode_buffer(128)
            ctypes.windll.user32.GetClassNameW(hwnd, name, 128)
            if pid.value == game.pid and name.value == "UnityWndClass":
                handles.append(hwnd)
            return True
        ctypes.windll.user32.EnumWindows(collect, 0)
        assert handles, "Owned Unity window was not found"
        assert ctypes.windll.user32.PostMessageW(ctypes.c_void_p(handles[0]), 0x0010, 0, 0), "WM_CLOSE failed"
        assert game.wait(timeout=15) == 0
        time.sleep(3)
        with socket.socket() as sock:
            assert sock.connect_ex(("127.0.0.1", 8766)) != 0, "Owned service left port open"
        (OUT / "release-result.json").write_text(json.dumps({"passed": True, "gamePid": game.pid,
            "ownedGatewayPid": int(pids[0]), "healthSamples": rows, "normalCloseExit": 0,
            "portClosed": True, "normalCloseMethod": "WM_CLOSE to owned UnityWndClass window",
            "developmentFlagIgnored": True, "realProviderCalls": 0, "realSpendUSD": 0},
            indent=2), encoding="utf-8")
        print("Release: 64 seconds healthy, zero model calls, test flag ignored, normal exit 0 and port closed.")
    finally:
        if game.poll() is None:
            subprocess.run(["taskkill", "/T", "/F", "/PID", str(game.pid)], capture_output=True,
                           creationflags=subprocess.CREATE_NO_WINDOW)
