"""Run only the isolated, silent development acceptance Player against a local fake gateway."""
import http.server
import json
import os
from pathlib import Path
import subprocess
import threading
import time

ROOT = Path(__file__).resolve().parents[4]
OUT = Path(__file__).resolve().parent
mode = "ok"
requests = []


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        global mode
        requests.append(self.path)
        if self.path.startswith("/mode/"):
            mode = self.path.split("/")[-1]
            reply = {"ok": True}
        else:
            reply = {"status": "ok", "ready": mode != "no_api_key", "reason": "no_api_key" if mode == "no_api_key" else None,
                     "model": "gpt-6-luna"}
        self.respond(reply)

    def do_POST(self):
        requests.append(self.path)
        assert self.path == "/selftest", "Unexpected gameplay/model entry"
        self.rfile.read(int(self.headers.get("Content-Length", 0)))
        self.respond({"ok": mode == "ok", "model": "gpt-6-luna", "latency_ms": 1,
                      "error_code": None if mode == "ok" else mode})

    def respond(self, payload):
        body = json.dumps(payload).encode()
        self.send_response(200)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    build = json.loads((OUT / "build.json").read_text())
    assert build["result"] == "Succeeded" and "CP15" in build["product"]
    metadata = ROOT / "scratch/cp15-03/acceptance/player/NumerForge_Data/globalgamemanagers"
    assert build["product"].encode() in metadata.read_bytes(), "Cached product metadata; rebuild clean before launch"
    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    result = OUT / "player-result.json"
    assert not result.exists(), "Preserve previous evidence; use a new result path"
    env = dict(os.environ, OPENAI_API_KEY="fixture-not-a-key", AI_BUDGET_USD="0",
               AI_BUDGET_LEDGER=str(ROOT / "scratch/cp15-03/acceptance/budget.sqlite3"))
    command = [str(ROOT / "scratch/cp15-03/acceptance/player/NumerForge.exe"), "-batchmode", "-nographics", "-noaudio",
               "-cp15service", "-cp15mockport", str(server.server_port), "-cp15result", str(result),
               "-logFile", str(OUT / "player-log.txt")]
    started = time.monotonic()
    game = subprocess.Popen(command, env=env, creationflags=subprocess.CREATE_NO_WINDOW)
    try:
        code = game.wait(timeout=130)
        report = json.loads(result.read_text())
        assert code == 0 and report["passed"], report
        log = (OUT / "player-log.txt").read_text(encoding="utf-8", errors="replace")
        assert "cp15-test-key-never-real-1234" not in log, "Fake secret leaked into Player log"
        assert "Started AI service pid" not in log, "Unexpected real gateway launch"
        (OUT / "summary.json").write_text(json.dumps({"exitCode": code, "elapsedSeconds": time.monotonic() - started,
            "mockRequests": requests, "realProviderCalls": 0, "realSpendUSD": 0, "silent": True,
            "profile": build["product"], "fakeKeyAbsentFromLog": True}, indent=2), encoding="utf-8")
        print(json.dumps(report, ensure_ascii=False))
    finally:
        if game.poll() is None:
            subprocess.run(["taskkill", "/T", "/F", "/PID", str(game.pid)], check=True, capture_output=True,
                           creationflags=subprocess.CREATE_NO_WINDOW)
        server.shutdown()
