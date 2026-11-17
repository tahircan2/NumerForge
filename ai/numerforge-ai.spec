# PyInstaller one-folder spec (A5-02, D-AI-5). Build with `python ai/build_package.py` → ai/dist/AiService/.
# Data: knowledge, ActionPlan schema and the game's UI strings (Turkish names) only. Never add mcp-server/.env or any key here.
from PyInstaller.utils.hooks import collect_data_files, collect_submodules, copy_metadata

a = Analysis(
    ["numerforge_ai.py"],
    pathex=["agent", "mcp-server", "rag"],
    # Packages that read their own version via importlib.metadata at import time need their dist-info.
    datas=[("rag/knowledge", "knowledge"), ("agent/schemas", "schemas"), ("../Assets/Art/Resources/UI/Strings.json", ".")]
          + [m for d in ("genai_prices", "pydantic_ai_slim", "mcp", "fastmcp-slim", "anyio") for m in copy_metadata(d)]
          + collect_data_files("genai_prices"),
    hiddenimports=["agent_server", "server"] + collect_submodules("pydantic_ai.models")
                  + collect_submodules("pydantic_ai.providers"),
    # zoneinfo's hook asks for tzdata on Windows; nothing here resolves IANA zone names, so it stays out.
    excludes=["pytest", "tkinter", "tzdata"],
)
pyz = PYZ(a.pure)
exe = EXE(pyz, a.scripts, [], exclude_binaries=True, name="numerforge-ai", console=True)
coll = COLLECT(exe, a.binaries, a.datas, name="AiService")
