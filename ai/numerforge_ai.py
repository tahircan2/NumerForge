"""
NumerForge AI service entry point (A5-02): one executable for the packaged build.

    numerforge-ai          agent gateway on 127.0.0.1:8766 (what AiServiceHost starts)
    numerforge-ai mcp      MCP stdio server (the gateway starts this itself)

From source: `python ai/numerforge_ai.py [mcp]`. Release: `ai/build_package.py` → `ai/dist/AiService/`.
"""

import argparse
import sys
from pathlib import Path

if not getattr(sys, "frozen", False):
    _AI = Path(__file__).resolve().parent
    sys.path[:0] = [str(_AI / "agent"), str(_AI / "mcp-server"), str(_AI / "rag")]


def main():
    parser = argparse.ArgumentParser(prog="numerforge-ai", description="NumerForge AI service (gateway + MCP server).")
    parser.add_argument("command", nargs="?", choices=["gateway", "mcp"], default="gateway",
                        help="gateway (default): HTTP gateway on AGENT_SERVER_PORT (8766); mcp: MCP stdio server")
    if parser.parse_args().command == "mcp":
        import server
        server.main()
    else:
        import agent_server
        agent_server.run_server()


if __name__ == "__main__":
    main()
