# Asset Licenses

### NumerForge portrait environment illustrations (VIS-TACTICAL-ART,2026-11-12)

```text
Asset: T_Portrait_worker.png, T_Portrait_adept.png, T_Portrait_military.png
Source URL: https://openai.com/policies/terms-of-use/ (Content / Ownership of content; effective2026-01-01, checked2026-11-12)
Creator: generated for this project with the host-native OpenAI image_gen tool; not human-painted artwork
License: provider Output terms; no CC0 or exclusive-copyright claim. The terms assign OpenAI's Output interests to the user to the extent permitted by law; third-party rights and applicable law still apply.
Acquisition:3 host-tool generations; no project API key/external paid-provider credits used. The tool did not return USD usage.
Where used: retired/unreferenced historical sources under Assets/Art/Textures/Portraits. Current portraits use native code-drawn backdrops and retain the model-pack restrictions.
Prompts and provenance: evaluation/art_polish/VIS-TACTICAL-ART/portrait-art-provenance.json; exact file hashes in source-receipt.json
Owner clarification2026-11-12: the PR515 illustrated restoration was a mistaken interpretation. Restore the simple dark backdrop with restrained native rune/magic details; none of these illustrations are used by IconArtBuilder.
```

One entry per pack copied into `Assets/Art/Source/` (asset plan v3.0 §1, §29). An asset without an entry here must
not ship. Pre-v3.0 files under `Assets/Art/_Legacy/` keep their old record in
`docs/archive/assets-v2/LICENSES.md` until V13 deletes them.

Entry template:

```text
Asset:
Source URL:
Download date:
Creator:
License:
Free tier used?:
Commercial use allowed?:
Attribution required?:
Used files:
Excluded paid files:
Where used in project:
Notes:
```

## Packs

### KayKit — Medieval Hexagon Pack 1.0 (FREE)

```text
Asset: KayKit Medieval Hexagon Pack 1.0 (free tier)
Source URL: https://kaylousberg.itch.io/kaykit-medieval-hexagon
Download date: 2026-09-30
Creator: Kay Lousberg (www.kaylousberg.com)
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/KayKit_MedievalHexagon/License.txt)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit appreciated; add to V12 credits)
Used files: fbx(unity) castle, barracks, archeryrange, tower_A, tower_B, church, lumbermill, home_B (blue + red);
  building_stage_A/B/C, building_destroyed, fence_wood_straight(+_gate); props flag_blue/red, resource_stone,
  resource_lumber, crate_open, crate_A_big, sack, bucket_water, wheelbarrow; hexagons_medieval.png atlas
Excluded paid files: none (EXTRA/SOURCE tiers not downloaded)
Where used in project: all building visuals and stages (Assets/Art/Resources/Buildings, Props flags)
Notes: V1
```

### KayKit — Adventurers Character Pack 2.0 (FREE)

```text
Asset: KayKit Adventurers Character Pack 2.0 (free tier)
Source URL: https://kaylousberg.itch.io/kaykit-adventurers
Download date: 2026-09-30
Creator: Kay Lousberg (www.kaylousberg.com)
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/KayKit_Adventurers/License.txt)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit appreciated; add to V12 credits)
Used files: Characters/fbx Barbarian, Knight, Mage, Ranger, Rogue; fbx(unity) axe_1handed, bow_withString, sword_1handed,
  shield_badge, shield_round, staff; Textures barbarian/knight/mage/ranger/rogue_texture.png
Excluded paid files: none (EXTRA/SOURCE tiers not downloaded)
Where used in project: unit models + held weapons (Assets/Art/Resources/Units)
Notes: V2
```

### Quaternius — Medieval Weapons Pack

```text
Asset: Medieval Weapons Pack by @Quaternius
Source URL: https://quaternius.com/packs/medievalweapons.html
Download date: 2026-09-30
Creator: Quaternius (https://www.patreon.com/quaternius)
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/Quaternius_MedievalWeapons/License.txt)
Free tier used?: yes (pack is free)
Commercial use allowed?: yes
Attribution required?: no (credit "Medieval Weapons by @Quaternius" appreciated; add to V12 credits)
Used files: FBX/Spear.fbx
Excluded paid files: none
Where used in project: Spearman spear (PF_UNIT_Spearman)
Notes: V2; KayKit Adventurers has no spear
```

### KayKit — Character Animations 1.1

```text
Asset: KayKit Character Animations 1.1
Source URL: https://kaylousberg.itch.io/kaykit-character-animations
Download date: 2026-09-30
Creator: Kay Lousberg (www.kaylousberg.com)
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/KayKit_CharacterAnimations/License.txt)
Free tier used?: yes (pack is free)
Commercial use allowed?: yes
Attribution required?: no (credit "KayKit by Kay Lousberg" appreciated; add to V12 credits)
Used files: Animations/fbx/Rig_Medium/Rig_Medium_{General,MovementBasic,CombatMelee,CombatRanged,Tools,Simulation}.fbx
Excluded paid files: none
Where used in project: AC_UNIT_Humanoid + AOC_UNIT_* (all humanoid units), AC_UNIT_Rider (Sit_Chair_Idle, V4)
Notes: V3; Rig_Large, gltf, Mannequin and unused Rig_Medium files not copied
```

```text
Asset: Quaternius Farm Animals Pack
Source URL: https://quaternius.com/packs/farmanimal.html
Download date: 2026-09-30
Creator: Quaternius
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/Quaternius_FarmAnimals/License.txt)
Free tier used?: yes (pack is free)
Commercial use allowed?: yes
Attribution required?: no (credit "Quaternius" appreciated; add to V12 credits)
Used files: Characters/Horse.fbx (animation source); Characters/Horse_Polished.fbx (OV-21 derived mesh with smoothed silhouette, eyes, nostrils and mouth)
Excluded paid files: none
Where used in project: PF_UNIT_Cavalry mount + AC_UNIT_Horse
Notes: V4; other animals, Blends and OBJ not copied
```

```text
Asset: Low Poly Siege Pack
Source URL: https://de-alpe-game-art.itch.io/low-poly-siege-engine-pack
Download date: 2026-09-30
Creator: De Alpe Game Art
License: free for personal and commercial use per the itch.io page (asset plan v3.0 §4.5); the download has no
  license file, only ReadMe.txt (copied)
Free tier used?: yes (pack is free)
Commercial use allowed?: yes (per the itch.io page)
Attribution required?: not stated; credit "De Alpe Game Art" in V12 credits
Used files: Models/LowPolySiegePack.fbx (Catapult + CatapultArm only), LowPolySiegeEngine_Texture.png, ReadMe.txt
Excluded paid files: none
Where used in project: not used since OV-02 (2026-10-14): PF_UNIT_Siege is now an original Blender model (tools/blender/ov02_siege_staff.py). Pack files stay unused in Assets/Art/Source/DeAlpe_SiegePack.
Notes: V4; siege tower, rams, ladders, stones and the .glb are not used
```

### KayKit — Forest Nature Pack 1.0 (FREE)

```text
Asset: KayKit Forest Nature Pack 1.0 (free tier)
Source URL: https://kaylousberg.itch.io/kaykit-forest
Download date: 2026-09-30
Creator: Kay Lousberg
License: CC0 1.0 (License.txt in the pack, copied to Assets/Art/Source/KayKit_Forest/License.txt)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit "Kay Lousberg" in V12 credits)
Used files: fbx(unity)/ Tree_1..4_A, Rock_1_A/1_E/2_A/3_A, Bush_1_A/2_A/4_A, Grass_1_A/2_A (Color1), forest_texture.png
Excluded paid files: none
Where used in project: PF_NODE_Wood/Gold_*, PF_NAT_* (Resources/Nodes, Resources/Nature)
Notes: V5
```

### KayKit — Resource Bits 1.0 (FREE)

```text
Asset: KayKit Resource Bits 1.0 (free tier)
Source URL: https://kaylousberg.itch.io/resource-bits
Download date: 2026-09-30
Creator: Kay Lousberg
License: CC0 1.0 (License.txt copied to Assets/Art/Source/KayKit_ResourceBits/License.txt)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit "Kay Lousberg" in V12 credits)
Used files: fbx(unity)/ 11 gold/wood/stone FBX, resource_bits_texture.png
Excluded paid files: none
Where used in project: PF_NODE_Gold/Wood_*, PF_PROP_Carry_Wood/Gold
Notes: V5
```

### Quaternius — Stylized Nature MegaKit (Standard)

```text
Asset: Stylized Nature MegaKit [Standard]
Source URL: https://quaternius.com/packs/stylizednaturemegakit.html
Download date: 2026-09-30
Creator: Quaternius
License: CC0 1.0 (License_Standard.txt copied to Assets/Art/Source/Quaternius_NatureMegaKit/)
Free tier used?: yes (Standard)
Commercial use allowed?: yes
Attribution required?: no (credit "Quaternius" in V12 credits)
Used files: FBX (Unity)/ 20 FBX, 9 diffuse textures (no normal maps)
Excluded paid files: none
Where used in project: PF_NAT_* (trees, rocks, bushes, flowers, grass, pebbles)
Notes: V5; Blends, OBJ, glTF, other models not copied
```

### Quaternius — Nature Crops Pack (Jan 2020)

```text
Asset: Nature Crops Pack - Jan 2020
Source URL: https://quaternius.com (Ultimate Crops)
Download date: 2026-09-30
Creator: Quaternius
License: CC0 1.0 (License.txt copied to Assets/Art/Source/Quaternius_Crops/)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit "Quaternius" in V12 credits)
Used files: FBX/ Corn_1, Corn_2, Corn_4, Corn_Crop, Pumpkin_Crop
Excluded paid files: none
Where used in project: PF_NODE_Food_*, PF_PROP_Carry_Food
Notes: V5; flat FBX colours kept (no texture)
```

### AmbientCG — Grass001, Ground037, Ground054, Rock030 (1K Color)

```text
Asset: Grass001, Ground037, Ground054, Rock030 (1K-JPG, Color map only)
Source URL: https://ambientcg.com
Download date: 2026-09-30
Creator: ambientCG
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credit "ambientCG" in V12 credits)
Used files: AmbientCG/*_Color.jpg
Where used in project: M_Terrain_Layers (grass, dirt path, sand, steep rock), M_Terrain_Cliff
Notes: V6
```

### AmbientCG — Ground094C, Ground108, Bricks076C, PaintedPlaster010, RoofingTiles012C, WoodSiding012 (1K Color + NormalGL)

```text
Asset: Ground094C, Ground108, Bricks076C, PaintedPlaster010, RoofingTiles012C, WoodSiding012 (1K-JPG)
Source URL: https://ambientcg.com
Creator: ambientCG
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credited in Credits.txt)
Used files: Assets/Art/Source/AmbientCG/*_Color.jpg, *_NormalGL.jpg; owner archive _downloads/<name>_1K-JPG/
Where used in project: TerrainArtBuilder (terrain layers), BuildingArtBuilder (OV41 farm/tower/wall/banner materials)
Notes: record added 2026-11-16 (files were in the repo without an entry)
```

### Render Island — PolyArt Ancient Village Pack (MagicBall texture, O-02)

```text
Asset: PolyArt - Ancient Village Pack (only MagicBall.png copied to Assets/Art/Source/PolyArt/)
Source: Unity Asset Store; owner cache %APPDATA%/Unity/Asset Store-5.x/Render Island/3D ModelsEnvironmentsFantasy/PolyArt - Ancient Village Pack.unitypackage
Creator: Render Island
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1)
Commercial use allowed?: yes, incorporated into a licensed game under the EULA
Attribution required?: no; publisher credited in Credits.txt
Where used in project: M_Portal_Mote.mat → Resources/Map/PF_MAP_Portal (contested-centre portal, PortalArtBuilder)
Notes: record added 2026-11-16; the pack's shader-graph portal is not used
```

### BOXOPHOBIC — FREE Skybox Extended Shader

```text
Asset: FREE Skybox Extended Shader (Assets/BOXOPHOBIC/Skybox Cubemap Extended, Assets/BOXOPHOBIC/Utils)
Source: Unity Asset Store; owner cache %APPDATA%/Unity/Asset Store-5.x/BOXOPHOBIC/Shaders/FREE Skybox Extended Shader.unitypackage
Creator: BOXOPHOBIC
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1)
Attribution required?: no; publisher credited in Credits.txt
Where used in project: skybox shader for Sky_Day (OV-15 keeps the package)
Notes: record added 2026-11-16
```

### Polytope Studio — Low Poly Environment / Village (free) (E1-01/E1-02)

```text
Asset: Polytope Studio Nature Free + Village modular pieces (Assets/Polytope Studio)
Source URL: https://assetstore.unity.com/packages/3d/environments/low-poly-environment-nature-free-lowpoly-medieval-fantasy-series-187052
Download date: 2026-10-01
Creator: Polytope Studio
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1)
Free tier used?: yes; cached Nature Free package includes the Village bridge
Commercial use allowed?: yes, incorporated into a licensed game under the EULA
Attribution required?: no additional attribution term identified; publisher credit retained
Used files: Prefabs/Trees, Shrubs, Plants, Flowers, Rocks; Village/Modular/Bridge/PT_Wooden_Bridge_02; Water palette
Where used in project: PF_NAT_*, PF_NODE_Wood_*, PF_NODE_Gold_* (gold-tinted), PF_MAP_Obelisk, PF_MAP_Bridge, river water colours
Notes: E1; Q04 source/package evidence verified 2026-10-05; see evidence section below
```

### Polytope Studio — Low Poly Modular Armors – Free (OV-01)

```text
Asset: Low Poly Modular Armors – Free, LOWPOLY MEDIEVAL FANTASY SERIES (Assets/Polytope Studio/Lowpoly_Characters, Lowpoly_Weapons)
Source URL: https://assetstore.unity.com/packages/3d/characters/low-poly-modular-armors-free-lowpoly-medieval-fantasy-series-199890
Download date: 2026-10-14 (owner's Asset Store account, "My Assets")
Creator: Polytope Studio
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1); modification allowed
Commercial use allowed?: yes, incorporated into a licensed game under the EULA
Attribution required?: no; publisher credit retained
Used files: PT_Lowpoly_Armors_Male_Moduar_Free (cloth_00,01_A,05_C,heads01/10,hair/beard01/20,cape05_C), current unit equipment and existing armor/weapon mask materials; project recoloured/extended copies and rendered portraits
Where used in project: current PF_UNIT_Worker/Spearman/Archer/Cavalry/NumericAdept, with Scout reusing Cavalry; corresponding rendered UI portraits. URP sub-packages, demo scene and chest prop not imported.
Notes: Humanoid rig, Mixamo-compatible. VIS-TACTICAL-ART (2026-11-12) adds a project-local derivative of the existing PBR armor shader (Assets/Art/Shaders/UnitFabric.shader), shared fabric materials and rest-coordinate UV3 data. Vendor source remains unchanged. Existing pack/EULA restrictions continue to apply to the derivative shader and rendered model imagery; this is not a newly licensed or standalone redistributable asset pack. No new package acquired or provider used.
```

### Adobe Mixamo — animations (OV-01)

```text
Asset: 32 animation clips + X Bot T-pose (Assets/Art/Source/Mixamo/MX_*.fbx), FBX for Unity, 30 fps, in place, without skin
Source URL: https://www.mixamo.com
Download date: 2026-10-14 (owner's Adobe account)
Creator: Adobe
License: Adobe General Terms / Mixamo FAQ: royalty-free use in personal, commercial and non-profit projects; raw files may not be redistributed on their own
Commercial use allowed?: yes, inside the game
Attribution required?: no
Used files: MX_Common_*, MX_Worker_*, MX_Shield_*, MX_Spear_*, MX_Bow_*, MX_Adept_*
Where used in project: AOC_OV_Spearman (OV-01 prototype)
Notes: Humanoid import rule in ArtImportRules; do not ship the FBX files outside the build
```

### Adobe Mixamo — worker Pull Plant (CP15-13)

- Owner download snapshot: 2026-11-11; no upstream package version supplied.
- Source: https://www.mixamo.com; license checked at https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html (2026-11-11).
- Royalty-free game use; keep source FBX inside the private project, distribute as game content under the existing Mixamo policy above.
- Imported: `Assets/Art/Source/Mixamo/MX_Worker_PullPlant.fbx` (60 fps, Humanoid); derivative: `ST_Worker_Gather.anim`.
- Exact bytes, SHA-256 and four-file candidate roster: `evaluation/animation/CP15-13-worker/source-receipt.json`.
- Canonical owner archive: `C:/Users/user/Documents/game/_downloads/Mixamo_Worker_2026-11-11/`; Downloads originals unchanged. Only Pull Plant is admitted; Digging, Pick Fruit and Plant A Plant remain outside Assets.
- No purchase, subscription, provider generation or new runtime service.

### KayKit Medieval Hexagon — modified house (OV-01)

```text
Asset: OV_home_B.fbx and hexagons_medieval_realistic.png (Assets/Art/Source/Overhaul), derived from building_home_B_blue.fbx and hexagons_medieval.png
License: CC0 1.0 (source License.txt in Assets/Art/Source/KayKit_MedievalHexagon/); modification allowed
Changes: lower plinth, 1.25x width, 1.1x depth (Blender 5.2, headless); earthy atlas palette, team colour moved from the roof to a banner
Where used in project: PF_OV_BLD_House_* (OV-01 prototype)
```

### Kenney — Castle Kit 2.0

```text
Asset: Castle Kit (2.0)
Source URL: https://kenney.nl
Download date: 2026-09-30
Creator: Kenney
License: CC0 1.0 (License.txt copied to Assets/Art/Source/Kenney_CastleKit/)
Commercial use allowed?: yes
Attribution required?: no (credit "Kenney" in V12 credits)
Used files: bridge-straight, wall-pillar, wall-half (FBX), Textures/variation-a.png
Where used in project: none since E1-01/E1-02 (bridge and obelisk moved to Polytope); unreferenced, does not ship
Notes: V6
```

### Kenney — Board Game Icons (R2-04)

```text
Asset: Board Game Icons
Source URL: https://kenney.nl
Download date: 2026-10-01
Creator: Kenney
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credit "Kenney" in credits)
Used files: PNG/Double (128px)/resource_wheat, resource_wood, dollar, d8, pawns
Where used in project: Assets/Art/Resources/UI/Icons/Res_Food, Res_Wood, Res_Gold, Res_Essence, Res_Pop (HUD ribbon)
Notes: R2-04
```

### Sonniss GDC 2026 Game Audio Bundle (parts 1–5)

```text
Asset: Sonniss.com GDC 2026 Game Audio Bundle
Source URL: https://gdc.sonniss.com/ (license: https://sonniss.com/gdc-bundle-license/)
Download date: 2026-09-30
Creator: various sound designers (344 Audio, David Dumais, Epic Stock Media, Cinematic Sound Design, CB Sounddesign, Just Sound Effects, The Noisery, Jake Fielding, …)
License: Sonniss GDC bundle license — royalty-free, commercial use allowed
Free tier used?: yes (free bundle)
Commercial use allowed?: yes
Attribution required?: no
Used files: 33 samples trimmed/downmixed by docs/assets/build_v9_audio.py into Assets/Art/Resources/Audio/{SFX,Ambience}
  (patterns listed in the script)
Excluded paid files: none
Where used in project: AudioService (combat, building, economy, operation, weather SFX and ambience beds)
Notes: the raw bundle stays in _downloads/ (license forbids redistributing the raw library); the repo holds only
  short 16-bit mono excerpts.
OV-30 (`build_v9_audio.py ov30`): sword_cut1-3 / wood_hit1-3 (more takes of the sword and spear samples),
  boom_heavy and collapse (EffectiveTrailer_Booms_Vol2 075/214 under boom.wav; collapse adds the Board Reset wood
  pieces resampled lower), mus_battle_start (Jake Fielding Cinematic Horn Braam -67, 7 s).
```

### Music (self-composed)

```text
Asset: mus_victory, mus_defeat, mus_ageup
Source: synthesised by docs/assets/build_v9_audio.py (numpy, seeded); no third-party material
License: project-owned
Where used in project: AudioService stingers
```

### Footstep (Snow and Grass)

```text
Asset: Footstep(Snow and Grass) — 6 single grass steps used as step_grass1-6
Source URL: https://assetstore.unity.com/packages/audio/sound-fx/footstep-snow-and-grass-90678
Creator: MGWSoundDesign
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1)
Free tier used?: yes
Commercial use allowed?: yes, incorporated into a licensed game under the EULA
Attribution required?: no additional attribution term identified; publisher credit retained
Where used in project: AudioService unit footsteps on grass (runtime copies in Assets/Art/Resources/Audio/SFX; source pack removed in OPT-04)
```

### Menu and in-game music (OpenGameArt, CC-BY 3.0)

```text
Asset: "Arabesque" (mus_menu.mp3)
Creator: brainiac256
Source: https://opengameart.org/content/arabesque
License: CC-BY 3.0 (offered with GPL 3.0; used under CC-BY 3.0, https://creativecommons.org/licenses/by/3.0/)
Where used in project: AudioService menu music; credit required (Credits.txt)
```

```text
Asset: "Path Walk" (mus_game.mp3)
Creator: HorrorPen
Source: https://opengameart.org/content/path-walk
License: CC-BY 3.0 (https://creativecommons.org/licenses/by/3.0/)
Where used in project: AudioService in-match music; credit required (Credits.txt)
```

### NumerForge UI art (NF_*, UI overhaul)

```text
Asset: NumerForge UI art (NF_* sprites and UiOrnament shader)
Creator: NumerForge team
Files: NF_Panel, NF_Frame, NF_Card, NF_CardFrame, NF_Button, NF_ButtonFrame, NF_Input, NF_Bar, NF_BarFill, NF_MenuItem, NF_Pill,
       NF_Divider, NF_TitlePlate, NF_Glow, NF_Vignette, NF_GradH, NF_GradV, NF_Ray, NF_Tile_Rune, NF_Tile_Lattice, NF_RuneRing
Source: original, generated procedurally by docs/assets/build_ui_art.py (no third-party art); UiOrnament shader is original
License: project-owned
Where used in project: UiTheme (panels, frames, buttons, bars, menu, HUD, modals)
Replaces: the V10 Kenney UI Pack / Fantasy UI Borders sprites (deleted)
```

### NumerForge flame sheet (T_W1_FlameSheet)

```text
Asset: T_W1_FlameSheet.png (8x8 flame flipbook) and the W-01 torch / blaze particle prefabs built from it
Source: original, generated procedurally by docs/assets/build_fire_art.py (no third-party art)
License: project-owned
Where used in project: torch fires (PF_PROP_Torch in PF_DECOR_*)
```

### Menu backdrop render (NF_BgMenu)

```text
Asset: Menu backdrop (NF_BgMenu.jpg), a 4K render of the game's own map from the game camera
License: derived from the project's licensed packs listed in this file (KayKit, Quaternius, Polytope Studio, AmbientCG)
Where used in project: main menu, create/join, lobby backdrop
```

### Cinzel, Noto Sans (V10)

```text
Asset: Cinzel-Bold.ttf (UI_Font_Heading), NotoSans-SemiBold.ttf (UI_Font_Body)
Source: https://fonts.google.com/specimen/Cinzel, https://fonts.google.com/specimen/Noto+Sans
License: SIL Open Font License 1.1 (OFL_Cinzel.txt, OFL_NotoSans.txt next to the fonts)
Where used in project: all UiTheme text (TMP static atlases, Turkish glyphs included)
```

### Quaternius — RPG Asset Pack (May 2017) and Farm Buildings (Sept 2018) (R7-03)

```text
Asset: RPG Asset Pack - May 2017; Farm Buildings - Sept 2018
Source URL: https://quaternius.com
Download date: 2026-09-30
Creator: Quaternius
License: CC0 1.0 (Farm Buildings License.txt copied to Assets/Art/Source/Quaternius_FarmBuildings/; the RPG pack ships none, Quaternius packs are CC0)
Free tier used?: yes
Commercial use allowed?: yes
Attribution required?: no (credit "Quaternius" in V12 credits)
Used files: RPG FBX/ Barrel, AnimatedChest, Book, Scroll, Gems, Shield, Sword, Staff; Farm FBX/ Well, Fence
Excluded paid files: none
Where used in project: PF_DECOR_* building prop clusters
Notes: R7-03; RPG pack licence is from the author's site, owner to confirm before release
```

### Vefects — Free Fire VFX (Built-in) (R9-01)

```text
Asset: Free Fire VFX (Built-in RP version)
Source URL: Unity Asset Store (owner download 2026-10-01)
Creator: Vefects
License: Unity Asset Store EULA (free asset)
Commercial use allowed?: yes
Attribution required?: no
Used files: Art/Source/Vefects_FreeFire/ (Medium_Smoke fire prefab materials, erosion + heat haze shaders, 24 dependency files)
Excluded paid files: none; rest of the pack deleted
Where used in project: PF_VFX_Building_Fire, PF_VFX_Building_Smoke
Notes: R9-01; shaders are CG and compile on Built-in
```

### Unity Technologies — Particle Pack (R7-04, R9-01)

```text
Asset: Unity Particle Pack (textures only; URP materials replaced by Legacy particle materials)
Source URL: Unity Asset Store (owner download 2026-10-01)
Creator: Unity Technologies
License: Unity Asset Store EULA (free asset)
Commercial use allowed?: yes
Attribution required?: no
Used files: Art/Source/UnityParticlePack/ Explosion, SmokePuff, SmokePuff01, SmokePuff02, TinyFlame, TinyStones
Where used in project: PF_VFX_Siege_Impact, Building_Collapse, Death_Dust (prefab structure), M_R7_Smoke
Notes: rest of the pack deleted
```

### Hovl Studio — Magic Effects FREE (R9-02)

```text
Asset: Magic Effects FREE (Built-in "Particles/Standard Unlit" version)
Source URL: Unity Asset Store (owner download 2026-10-01)
Creator: Hovl Studio
License: Unity Asset Store EULA (free asset)
Commercial use allowed?: yes
Attribution required?: no
Used files: Art/Source/Hovl_MagicEffects/ (Healing, Debuff, Buff, Lightning aura, Star aura, AoE slash blue, Magic circle 2, Teleport, Holy hit, Star hit + their textures/materials/meshes; MagicCircle2.png for selection circles)
Excluded paid files: none; rest of the pack and its demo scene deleted
Where used in project: PF_VFX_Op_*, Unit_Spawn, Age_Up, Tech_Done; M_R9_SelectCircle (unit/building/resource selection circles)
Notes: R9-02; start colours re-hued per operation by HovlVfxBuilder
```


### 8K Skybox Pack Free — sky-7 cubemap (R11-02c)

```text
Asset: 8K Skybox Pack Free (Assets/8K Skybox Pack Free; only Skyboxes/Texture/sky-7.png kept, other 11 skies + example scenes deleted)
Source URL: https://assetstore.unity.com/packages/2d/textures-materials/sky/8k-skybox-pack-free-150926
Creator: BG Studio
License: Standard Unity Asset Store EULA (https://unity.com/legal/as-terms, Appendix 1)
Free tier used?: yes
Commercial use allowed?: yes, incorporated into a licensed game under the EULA
Attribution required?: no additional attribution term identified; publisher credit retained
Used files: Skyboxes/Texture/sky-7.png
Where used in project: Resources/Materials/Sky_Day.mat (RenderSettings.skybox)
Notes: R11-02c
```

## Q04 provenance evidence (2026-10-05)

The three official product pages above list these publishers, free products and the Standard Unity Asset Store EULA.
Appendix 1 section 2.2.1 permits incorporation and distribution within a licensed product, including commercial games;
section 2.2.1.1 restricts standalone asset redistribution. These assets are not CC0: do not distribute their raw packages.

`Q04_PACKAGE_EVIDENCE_2026-10-05.json` records SHA-256 evidence from the owner's existing Unity Asset Store cache.
The Nature Free archive itself contains `PT_Wooden_Bridge_02`; its Village folder does not imply a separate paid pack.
The six renamed runtime grass footsteps match payload hashes in the MGWSoundDesign archive; sky-7 matches BG Studio's archive.
`Q04_RUNTIME_DEPENDENCIES_2026-10-05.txt` records the 75 original-pack dependencies of MainScene and all project Resources assets.
Modified materials/prefabs retain their source record; a modified payload is not incorrectly marked as byte-identical.
This establishes package/source provenance, not an account purchase-receipt export.

### Own work — catapult, Numeric Adept staff, worker backpack, horse tack (OV-02)
Source: tools/blender/ov02_siege_staff.py (original geometry, no third-party asset); outputs Assets/Art/Source/OV02/OV_{siege,staff,pack,tack}.fbx
License: project-owned
Where used in project: PF_UNIT_Siege, PF_UNIT_NumericAdept (staff), PF_UNIT_Worker (backpack), PF_UNIT_Cavalry (saddle, stirrups, team blanket)

### OpenGameArt voice packs (OV-14, unit voices, deaths, alerts)

```text
Asset: Voice Clip Pack - Male Adventurer RPG
Source URL: https://opengameart.org/content/voice-clip-pack-male-adventurer-rpg
Download date: 2026-10-14
Creator: wolfwoot (credit "Brandon Song")
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credited in credits)
Used files: greet0, yes0, yes1, attack1/3/5/6/7, attackbig0/1/3, death0, death1
Where used in project: Assets/Art/Resources/Audio/Voice/{Any,Siege}
Notes: OV-14

Asset: Steampunk Fantasy Voices (Meatshield set)
Source URL: https://opengameart.org/content/steampunk-fantasy-voices
Download date: 2026-10-14
Creator: xathien
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credited in credits)
Used files: Pikeman/Archer/Crossbowman/Knight/Paladin/Guard/Hero Attack, Taunt, Die, See, Overwhelmed, Bomb clips
Where used in project: Assets/Art/Resources/Audio/Voice/{Spearman,Archer,Cavalry,Siege,NumericAdept,Alert}
Notes: OV-14. Cheesy caricature voices. OV-30: lines picked by transcript (gpt-4o-mini-transcribe): under-attack =
  "Taking fire! Need assistance!" / "No! Get back!" / "Watch out!"; attack adds "Enemy in my sights.", "Shields up!",
  "Bring it on.", "Come forth!"; dropped "It's my lucky day!", "You are nothing.", "You don't stand a chance!" (alert),
  "Taste my blade!" (staff mage), "Got anything else?", "Not enough RPM.".

Asset: Death Sounds (exewinDeathSoundsPack)
Source URL: https://opengameart.org/content/death-sounds-0
Download date: 2026-10-14
Creator: Exewin
License: CC0 1.0
Commercial use allowed?: yes
Attribution required?: no (credited in credits)
Used files: 1, 2, 3
Where used in project: Assets/Art/Resources/Audio/Voice/Any (Death_exewin1-3)
Notes: OV-14
```

## Software and distribution notices (2026-11-16)

| Component | Holder | License | Notice shipped |
|---|---|---|---|
| Unity 6, TextMesh Pro, Post Processing v2, Input System | Unity Technologies | Unity terms / Unity Companion License | Credits.txt |
| EmojiOne sample sprites (TMP default sprite asset in Resources, ships) | EmojiOne | EmojiOne terms; attribution file `Assets/TextMesh Pro/Sprites/EmojiOne Attribution.txt` | Credits.txt + root notices |
| Photon Fusion 2, Photon Realtime | Exit Games | Photon SDK license | Credits.txt |
| NanoSockets (Fusion native) | Stanislav Denisov | MIT | full text in `THIRD_PARTY_NOTICES.txt` |
| websocket-sharp (Photon fork) | sta | MIT | `THIRD_PARTY_NOTICES.txt` |
| PrimeTween 1.4.11 | Kyrylo Kuzyk | Unity Asset Store EULA (package `license.md`; owner to confirm text) | Credits.txt |
| Cinzel, Noto Sans | Cinzel / Noto Project Authors | OFL 1.1 | full text in `THIRD_PARTY_NOTICES.txt` |
| "Arabesque", "Path Walk" | brainiac256, HorrorPen | CC BY 3.0 | title/author/source/license link in Credits.txt and root notices |
| AI service Python runtime and ~80 libraries | PSF and package authors | PSF, MIT, BSD, Apache-2.0 and others | `AiService/THIRD_PARTY_NOTICES.txt`, generated by `ai/build_package.py` from installed metadata and license files |

`THIRD_PARTY_NOTICES.txt` (repo root) is copied next to `NumerForge.exe` by `AiPackageBuildStep` on every release build.
Unused vendor files (De Alpe siege pack, Kenney Castle Kit, AI portrait illustrations) stay unreferenced and do not ship.
