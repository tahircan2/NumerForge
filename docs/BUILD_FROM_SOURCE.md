# Building NumerForge from source

**Just want to play?** Download the Windows build from [Releases](https://github.com/tahircan2/NumerForge/releases). It already contains every asset. You need nothing from this page.

This page is for people who want to open the project in Unity. Some content was removed from the public repository because its license does not allow redistribution. The steps below explain what is missing, why, and how to add it back yourself.

## 1. What this repository contains

| Included | Path |
|---|---|
| Game code (C#) | `Assets/Scripts/` |
| Scenes | `Assets/Scenes/` |
| UI text (TR/EN) | `Assets/Art/Resources/UI/Strings.json` |
| Unity project settings and package list | `ProjectSettings/`, `Packages/` |
| AI gateway, MCP server, game knowledge (RAG) | `ai/` |
| Evaluation suite and results | `evaluation/` |
| Build and asset tools | `tools/` |

## 2. What was removed and why

| Removed | Original path | Why |
|---|---|---|
| Photon Fusion 2 SDK (networking) | `Assets/Photon/` | Photon SDK license: no redistribution |
| Unity Asset Store packs (models, shaders, skybox, VFX, sounds) | `Assets/Polytope Studio/`, `Assets/BOXOPHOBIC/`, `Assets/8K Skybox Pack Free/`, files inside `Assets/Art/` | Asset Store EULA: no redistribution in source form |
| Mixamo animations | `Assets/Art/Source/Mixamo/` | Adobe terms: raw files may not be shared on their own |
| Sonniss GDC sound library extracts | `Assets/Art/Audio/` | Sonniss license: no redistribution of the library |
| TextMesh Pro essentials | `Assets/TextMesh Pro/` | Unity regenerates this folder itself |
| Art folder (prefabs, materials, textures, UI art, audio, fonts) | `Assets/Art/` | Mixes the restricted files above with free ones, so it was left out as a whole |

Full credits and licenses for every asset: [`THIRD_PARTY_NOTICES.txt`](../THIRD_PARTY_NOTICES.txt), [`docs/assets/LICENSES.md`](assets/LICENSES.md).

> **Honest limit:** because `Assets/Art/` (including the project's own prefabs and materials) is not in this repository, the scenes open with missing models, materials and sounds even after you install the packs below. The code, the AI system and the tests work on their own. Playing the full game needs the release build.

## 3. Getting the third-party content yourself

All of these are free. Import each pack with its default folder; the project expects the original folder names.

### Networking (required to run)

| Pack | Version | Where to get it | Target folder |
|---|---|---|---|
| Photon Fusion 2 | 2.1.3 Stable (build 2390) | [Photon Fusion SDK download](https://doc.photonengine.com/fusion/current/getting-started/sdk-download) | `Assets/Photon/` |

After importing, create a free Photon account, make a **Fusion** app in the [Photon dashboard](https://dashboard.photonengine.com/) and paste its App ID into `Assets/Photon/Fusion/Resources/PhotonAppSettings.asset` (Fusion Hub → Setup).

### Unity Asset Store (free packs, sign in with your Unity account)

| Pack | Used for | Target folder |
|---|---|---|
| [Polytope Studio – Low Poly Environment (Nature Free)](https://assetstore.unity.com/packages/3d/environments/low-poly-environment-nature-free-lowpoly-medieval-fantasy-series-187052) | Village and nature pieces | `Assets/Polytope Studio/` |
| [Polytope Studio – Low Poly Modular Armors – Free](https://assetstore.unity.com/packages/3d/characters/low-poly-modular-armors-free-lowpoly-medieval-fantasy-series-199890) | Unit armor and weapons | `Assets/Polytope Studio/` |
| BOXOPHOBIC – FREE Skybox Extended Shader | Sky shader | `Assets/BOXOPHOBIC/` |
| [8K Skybox Pack Free](https://assetstore.unity.com/packages/2d/textures-materials/sky/8k-skybox-pack-free-150926) | Sky texture (`sky-7`) | `Assets/8K Skybox Pack Free/` |
| Vefects – Free Fire VFX (Built-in) | Fire effects | `Assets/Art/` (see LICENSES.md) |
| Unity Technologies – Particle Pack | Particle textures | `Assets/Art/` (see LICENSES.md) |
| Hovl Studio – Magic Effects FREE | Magic effects | `Assets/Art/` (see LICENSES.md) |
| [Footstep (Snow and Grass)](https://assetstore.unity.com/packages/audio/sound-fx/footstep-snow-and-grass-90678) | Grass footsteps | `Assets/Art/Audio/` |
| Render Island – PolyArt Ancient Village Pack | One texture (`MagicBall.png`) | `Assets/Art/Source/PolyArt/` |

Search the pack name on the [Asset Store](https://assetstore.unity.com/) for the ones without a link.

### Other sources

| Content | Where to get it | Target folder |
|---|---|---|
| Mixamo animations (X Bot rig, 32 clips + worker "Pull Plant") | [mixamo.com](https://www.mixamo.com) (free Adobe account), FBX for Unity, 30 fps, in place, without skin | `Assets/Art/Source/Mixamo/` (names `MX_*.fbx`) |
| Sonniss GDC 2026 Game Audio Bundle | [gdc.sonniss.com](https://gdc.sonniss.com/) | Clips listed in LICENSES.md, into `Assets/Art/Audio/` |
| KayKit, Quaternius, Kenney, AmbientCG models and textures (CC0) | Links in [LICENSES.md](assets/LICENSES.md) | `Assets/Art/Source/<PackName>/` |
| Cinzel and Noto Sans fonts (OFL) | Google Fonts | `Assets/Art/UI/Fonts/` |
| Menu music (CC-BY 3.0) | OpenGameArt links in LICENSES.md | `Assets/Art/Audio/` |

## 4. Open and run

1. Install **Unity 6000.6.0f1** (exact versions: [`VERSION_PINS.md`](../VERSION_PINS.md)).
2. Add the content from section 3, then open the project folder in Unity Hub.
3. When Unity asks, choose **Import TMP Essentials** (or Window → TextMeshPro → Import TMP Essential Resources).
4. Set up the AI side (Python + your own OpenAI API key): [`docs/setup.md`](setup.md).
5. Open `Assets/Scenes/` and press Play on the host, or build and start two copies with `-host` / `-client`.

## 5. Running only the AI code and tests

No Unity or assets needed:

```powershell
uv sync --project ai
uv run --project ai python -m pytest ai/agent ai/mcp-server -q
```
