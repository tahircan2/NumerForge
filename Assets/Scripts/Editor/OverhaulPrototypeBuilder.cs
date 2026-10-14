using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// OV-01 art direction A prototype (tasks/active/OV-01-art-prototype.md): Polytope Spearman on Mixamo clips and a
/// Blender-modified KayKit house, next to today's PF_UNIT_Spearman / PF_BLD_House, in one scene, with screenshots.
/// Not used by the game; nothing here touches Resources/ or GameData.
/// </summary>
public static class OverhaulPrototypeBuilder
{
    private const string Dir = "Assets/Art/Prototypes/OV01/";
    private const string ScenePath = "Assets/Scenes/Prototypes/OV01_ArtPrototype.unity";
    private const string ShotDir = "evaluation/overhaul/OV-01/";
    private const string Mx = "Assets/Art/Source/Mixamo/";
    private const string Pt = "Assets/Polytope Studio/";
    private const float HouseFootprint = 2f; // Building.FootprintBounds(House)

    public static string Build(string armor = "05_C", float unitHeight = 0.5f)
    {
        Directory.CreateDirectory(Dir);
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        Directory.CreateDirectory(ShotDir);

        var houseBlue = SaveHouse("Blue");
        SaveHouse("Red");
        var aoc = SaveOverrideController();
        var spearBlue = SaveSpearman(armor, "Blue", new Color(0.12f, 0.25f, 0.55f), aoc);
        SaveSpearman(armor, "Red", new Color(0.55f, 0.1f, 0.08f), aoc);

        if (EditorSceneManager.GetActiveScene().isDirty) return "active scene has unsaved changes; not replacing it";
        string previous = EditorSceneManager.GetActiveScene().path;
        // Same light as the game: MainScene's skybox ambient and sun (WorldLighting's high-sun colour and boost).
        var skybox = RenderSettings.skybox;
        var ambientMode = RenderSettings.ambientMode;
        var mainSun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<Light>();
        Quaternion sunRot = mainSun != null ? mainSun.transform.rotation : Quaternion.Euler(50f, 330f, 0f);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = skybox;
        RenderSettings.ambientMode = ambientMode;
        RenderSettings.ambientIntensity = WorldLighting.AmbientBoost;
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1f; sun.color = new Color(1f, 0.95f, 0.84f);
        sun.shadows = LightShadows.Soft; sun.transform.rotation = sunRot;
        RenderSettings.sun = sun;
        DynamicGI.UpdateEnvironment();
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = Vector3.one * 4f;
        var gm = new Material(Shader.Find("Standard")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Source/AmbientCG/Grass001_Color.jpg") };
        gm.mainTextureScale = Vector2.one * 10f; gm.SetFloat("_Glossiness", 0f);
        AssetDatabase.CreateAsset(gm, Dir + "M_OV_Ground.mat");
        ground.GetComponent<Renderer>().sharedMaterial = gm;

        // Left: today's art (unitScale 1, house fitted to its footprint). Right: OV-01.
        var oldHouse = Place(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Resources/Buildings/PF_BLD_House_Blue.prefab"), new Vector3(-3.5f, 0f, 1.5f), 200f);
        Fit(oldHouse, HouseFootprint);
        var newHouse = Place(houseBlue, new Vector3(3.5f, 0f, 1.5f), 200f);
        Fit(newHouse, HouseFootprint);
        var oldUnit = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Resources/Units/PF_UNIT_Spearman.prefab");
        var oldUnits = new List<GameObject>();
        var newUnits = new List<GameObject>();
        for (int i = 0; i < 3; i++)
        {
            oldUnits.Add(Place(oldUnit, new Vector3(-4.6f + i * 1.1f, 0f, -0.6f), 160f));
            var u = Place(spearBlue, new Vector3(2.6f + i * 0.75f, 0f, -0.4f), 160f);
            FitHeight(u, unitHeight);
            newUnits.Add(u);
        }
        // Same Polytope unit at today's unit height, for readability from the game camera.
        var tall = Place(spearBlue, new Vector3(6.2f, 0f, -0.6f), 160f);
        FitHeight(tall, Height(oldUnits[0]));
        var mid = Place(spearBlue, new Vector3(4.9f, 0f, -0.5f), 160f);
        FitHeight(mid, 0.85f);

        EditorSceneManager.SaveScene(scene, ScenePath);

        string[] oldClips = { "Idle_A", "Melee_1H_Attack_Stab", "Walking_A" };
        string[] newClips = { "MX_Shield_Idle", "MX_Spear_Thrust1", "MX_Shield_Walk" };
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            for (int i = 0; i < 3; i++)
            {
                Sample(oldUnits[i], FindClip(oldUnits[i], oldClips[i]), 0.35f);
                Sample(newUnits[i], Clip(newClips[i]), 0.35f);
            }
            Sample(tall, Clip("MX_Shield_Idle"), 0.2f);
            Sample(mid, Clip("MX_Shield_Idle"), 0.2f);
            AnimationMode.EndSampling();
            Shot("game_camera", new Vector3(0f, 9f, -8.5f), new Vector3(0f, 0.3f, 0.5f), 40f);
            Shot("close_old", new Vector3(-3.6f, 2.6f, -5.6f), new Vector3(-3.6f, 0.9f, 0.4f), 40f);
            Shot("close_new", new Vector3(3.6f, 2.6f, -5.6f), new Vector3(3.6f, 0.9f, 0.4f), 40f);
        }
        finally { AnimationMode.StopAnimationMode(); }

        string ratio = $"old house/unit {Height(oldHouse) / Height(oldUnits[0]):F1}, new {Height(newHouse) / unitHeight:F1} " +
                       $"(house {Height(oldHouse):F2}->{Height(newHouse):F2} m, unit {Height(oldUnits[0]):F2}->{unitHeight:F2} m)";
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        AssetDatabase.SaveAssets();
        Debug.Log("[OverhaulPrototypeBuilder] " + ratio);
        return ratio;
    }

    // KayKit hexagon atlas material (StylizedBuilding detail shader, same region mask) with the earthy atlas.
    private static GameObject SaveHouse(string team)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "M_OV_Building.mat");
        if (mat == null)
        {
            mat = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_KayKit_Hexagon_Atlas.mat"));
            AssetDatabase.CreateAsset(mat, Dir + "M_OV_Building.mat");
        }
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Source/Overhaul/hexagons_medieval_realistic.png");
        EditorUtility.SetDirty(mat);

        var root = new GameObject("PF_OV_BLD_House_" + team);
        Child(root, "Assets/Art/Source/Overhaul/Buildings/OV_home_B.fbx", Vector3.zero, 0f, 1f);
        Child(root, "Assets/Art/Source/KayKit_MedievalHexagon/Props/sack.fbx", new Vector3(0.62f, 0f, -0.5f), 30f, 1.4f);
        Child(root, "Assets/Art/Source/KayKit_MedievalHexagon/Props/bucket_water.fbx", new Vector3(-0.62f, 0f, -0.5f), 0f, 1.4f);
        foreach (var r in root.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        // Team colour moves from the roof to a banner (AoE style).
        var flag = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Resources/Props/PF_PROP_Flag_{team}.prefab"), root.transform);
        flag.transform.localPosition = new Vector3(0.5f, 0f, 0.55f);
        flag.transform.localScale = Vector3.one * 0.45f;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Dir + root.name + ".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static AnimatorOverrideController SaveOverrideController()
    {
        string path = Dir + "AOC_OV_Spearman.overrideController";
        var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
        if (aoc == null)
        {
            aoc = new AnimatorOverrideController(AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Art/Animation/AC_UNIT_Humanoid.controller"));
            AssetDatabase.CreateAsset(aoc, path);
        }
        var map = new Dictionary<string, string>
        {
            { "Idle_A", "MX_Shield_Idle" }, { "Walking_A", "MX_Shield_Walk" }, { "Running_A", "MX_Shield_Run" },
            { "Melee_Unarmed_Idle", "MX_Shield_Block" }, { "Melee_Blocking", "MX_Shield_Block" },
            { "Melee_1H_Attack_Chop", "MX_Spear_Thrust1" }, { "Hit_A", "MX_Shield_Hit" }, { "Death_A", "MX_Shield_Death1" },
        };
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        aoc.GetOverrides(overrides);
        for (int i = 0; i < overrides.Count; i++)
            if (map.TryGetValue(overrides[i].Key.name, out string mx))
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(overrides[i].Key, Clip(mx));
        aoc.ApplyOverrides(overrides);
        EditorUtility.SetDirty(aoc);
        return aoc;
    }

    private static GameObject SaveSpearman(string armor, string team, Color teamColor, AnimatorOverrideController aoc)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(Pt + "Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab");
        var root = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        root.name = "PF_OV_UNIT_Spearman_" + team;
        var keep = new HashSet<string> { "PT_Hips", "PT_Male_Armor_head_01" };
        foreach (string part in new[] { "body", "boots", "gauntlets", "helmet", "legs" }) keep.Add($"PT_Male_Armor_{armor}_{part}");
        var extra = new List<GameObject>();
        foreach (Transform t in root.transform) if (!keep.Contains(t.name)) extra.Add(t.gameObject);
        foreach (var g in extra) Object.DestroyImmediate(g);

        var animator = root.GetComponent<Animator>() ?? root.AddComponent<Animator>();
        if (animator.avatar == null)
            animator.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(Pt + "Lowpoly_Characters/Sources/Modular_Armors/Meshes/PT_Lowpoly_Armors_Male_Moduar_Free.fbx");
        animator.runtimeAnimatorController = aoc;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        Hold(root, animator.GetBoneTransform(HumanBodyBones.RightHand), Pt + "Lowpoly_Weapons/Prefabs/PT_Pike_01_a.prefab", PikeOffset);
        Hold(root, animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), Pt + "Lowpoly_Weapons/Prefabs/PT_Shield_01_a.prefab", ShieldOffset);

        // Polytope's mask shader: worn steel instead of the demo gold, plain leather and linen, team colour on cloth.
        string matPath = Dir + $"M_OV_Armor_{team}.mat";
        var armorMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (armorMat == null)
        {
            armorMat = new Material(AssetDatabase.LoadAssetAtPath<Material>(Pt + "Lowpoly_Characters/Sources/Modular_Armors/Materials/PT_Armors_Material.mat"));
            AssetDatabase.CreateAsset(armorMat, matPath);
        }
        armorMat.SetColor("_METAL1COLOR", new Color(0.52f, 0.53f, 0.56f));
        armorMat.SetColor("_METAL2COLOR", new Color(0.38f, 0.39f, 0.42f));
        armorMat.SetColor("_METAL3COLOR", new Color(0.30f, 0.30f, 0.32f));
        armorMat.SetFloat("_METAL1SMOOTHNESS", 0.55f);
        armorMat.SetColor("_LEATHER1COLOR", new Color(0.33f, 0.21f, 0.13f));
        armorMat.SetColor("_LEATHER2COLOR", new Color(0.27f, 0.17f, 0.11f));
        armorMat.SetColor("_CLOTH1COLOR", teamColor);
        armorMat.SetColor("_CLOTH2COLOR", teamColor * 0.75f);
        armorMat.SetColor("_CLOTH3COLOR", new Color(0.62f, 0.56f, 0.45f));
        armorMat.SetColor("_COATOFARMSCOLOR", teamColor);
        armorMat.enableInstancing = true;
        EditorUtility.SetDirty(armorMat);
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            if (r.sharedMaterial != null && r.sharedMaterial.shader == armorMat.shader) r.sharedMaterial = armorMat;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Dir + root.name + ".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // Grip offsets in the bone's local space, tuned by eye on the screenshots.
    public static Pose PikeOffset = new Pose(new Vector3(0f, 0.08f, 0.02f), Quaternion.Euler(90f, 0f, 0f));
    public static Pose ShieldOffset = new Pose(new Vector3(0f, 0.15f, -0.06f), Quaternion.Euler(0f, 90f, 0f));

    private static void Hold(GameObject root, Transform bone, string prefabPath, Pose offset)
    {
        var item = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
        PrefabUtility.UnpackPrefabInstance(item, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        item.transform.SetParent(bone, false);
        item.transform.localPosition = offset.position;
        item.transform.localRotation = offset.rotation;
        // The bone carries the rig's import scale; keep the weapon at its authored world size.
        item.transform.localScale = Vector3.one / Mathf.Max(0.0001f, bone.lossyScale.x / root.transform.lossyScale.x);
    }

    private static void Child(GameObject root, string fbx, Vector3 pos, float yaw, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new FileNotFoundException(fbx), root.transform);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
    }

    private static GameObject Place(GameObject prefab, Vector3 pos, float yaw)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        return go;
    }

    private static bool Bounds(GameObject go, out Bounds b)
    {
        b = default; bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }

    private static float Height(GameObject go) => Bounds(go, out var b) ? b.size.y : 0f;

    // Same rule as WorldDecorator.FitToFootprint.
    private static void Fit(GameObject go, float footprint)
    {
        if (!Bounds(go, out var b)) return;
        go.transform.localScale *= footprint / Mathf.Max(b.size.x, b.size.z);
        if (Bounds(go, out b)) go.transform.position += Vector3.up * -b.min.y;
    }

    // Body height without the held weapons (a raised pike would count otherwise).
    private static void FitHeight(GameObject go, float height)
    {
        float body = 0f;
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) body = Mathf.Max(body, r.bounds.max.y - go.transform.position.y);
        if (body > 0.01f) go.transform.localScale *= height / body;
    }

    private static AnimationClip Clip(string file) => file.StartsWith("ST_")
        ? AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/Baked/" + file + ".anim") ?? throw new FileNotFoundException(file)
        : AssetDatabase.LoadAssetAtPath<AnimationClip>(Mx + file + ".fbx") ?? throw new FileNotFoundException(Mx + file + ".fbx");

    private static AnimationClip FindClip(GameObject go, string name)
    {
        var a = go.GetComponentInChildren<Animator>();
        if (a == null || a.runtimeAnimatorController == null) return null;
        foreach (var c in a.runtimeAnimatorController.animationClips) if (c.name == name) return c;
        return null;
    }

    // The horse plays Idle in the game; previews must pose it the same way or seat/tack calibration looks wrong.
    private static void PoseMount(GameObject unit)
    {
        var mount = unit.transform.Find("Mount");
        if (mount == null) return;
        var idle = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx").OfType<AnimationClip>().First(c => c.name.EndsWith("|Idle"));
        AnimationMode.SampleAnimationClip(mount.gameObject, idle, 0f);
    }

    private static void Sample(GameObject go, AnimationClip clip, float t)
    {
        var a = go.GetComponentInChildren<Animator>();
        if (clip != null && a != null) AnimationMode.SampleAnimationClip(a.gameObject, clip, t * clip.length);
    }

    // Empty preview scene with the game's sky, sun and ground; returns the scene to reopen afterwards (null = refused).
    private static string BeginPreview()
    {
        if (EditorSceneManager.GetActiveScene().isDirty) return null;
        string previous = EditorSceneManager.GetActiveScene().path;
        var skybox = RenderSettings.skybox;
        var mainSun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<Light>();
        Quaternion sunRot = mainSun != null ? mainSun.transform.rotation : Quaternion.Euler(50f, 330f, 0f);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = skybox;
        RenderSettings.ambientIntensity = WorldLighting.AmbientBoost;
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.color = new Color(1f, 0.95f, 0.84f); sun.shadows = LightShadows.Soft;
        sun.transform.rotation = sunRot; RenderSettings.sun = sun;
        DynamicGI.UpdateEnvironment();
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = Vector3.one * 4f;
        ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Dir + "M_OV_Ground.mat");
        return previous ?? "";
    }

    /// <summary>OV-02 check: every PF_UNIT_ in a rest pose (Player1, back row) and its strike (Player2, front row).</summary>
    public static string PreviewUnits()
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        var poses = new (string unit, string rest, string strike)[]
        {
            ("Worker", "ST_Worker_MX_Common_Idle", "ST_Worker_MX_Worker_StrikeDown"), ("Spearman", "ST_Spearman_Idle", "ST_Spearman_Strike"),
            ("Archer", "ST_Archer_MX_Bow_Idle", "ST_Archer_MX_Bow_Aim"), ("NumericAdept", "ST_NumericAdept_Idle", "ST_NumericAdept_Strike"),
            ("Cavalry", "ST_Cavalry_Ride", "ST_Cavalry_Ride"), ("Siege", "Siege_Move", "Siege_Fire"),
        };
        var placed = new List<(GameObject go, AnimationClip clip, float t)>();
        for (int i = 0; i < poses.Length; i++)
            for (int row = 0; row < 2; row++)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_" + poses[i].unit));
                go.transform.SetPositionAndRotation(new Vector3(-9f + i * 3.6f, 0f, row == 0 ? 2.5f : -1.5f), Quaternion.Euler(0f, 160f, 0f));
                TeamColors.Apply(go, row == 0 ? "Player1" : "Player2");
                string name = row == 0 ? poses[i].rest : poses[i].strike;
                var clip = name == null ? null : name.StartsWith("Siege_") ? AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/AN_UNIT_" + name + ".anim") : Clip(name);
                placed.Add((go, clip, row == 0 ? 0.2f : 0.45f));
            }
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            foreach (var (go, clip, t) in placed)
            {
                if (clip == null) continue;
                foreach (var a in go.GetComponentsInChildren<Animator>())
                    if (a.name == "Model") AnimationMode.SampleAnimationClip(a.gameObject, clip, t * clip.length);
            }
            foreach (var (go, _, _) in placed) PoseMount(go);
            AnimationMode.EndSampling();
            Shot("../OV-02/lineup", new Vector3(0f, 6f, -14f), new Vector3(0f, 1.2f, 0.5f), 45f);
            Shot("../OV-02/close_spear_archer", new Vector3(-3.6f, 3f, -6.5f), new Vector3(-3.6f, 1.3f, 0.5f), 40f);
            Shot("../OV-02/close_cavalry", new Vector3(5.4f, 3f, -6.5f), new Vector3(5.4f, 1.4f, 0.5f), 40f);
            Shot("../OV-02/close_siege", new Vector3(15.5f, 3.2f, 0.5f), new Vector3(9f, 1.2f, 0.5f), 40f);
            Shot("../OV-02/close_worker_back", new Vector3(-9f, 2.6f, 7f), new Vector3(-9f, 1.3f, 1f), 40f);
            Shot("../OV-02/close_adept", new Vector3(1.8f, 2.4f, -5.5f), new Vector3(1.8f, 1.3f, 0.5f), 40f);
            Shot("../OV-02/game_camera", new Vector3(0f, 20f, -17f), new Vector3(0f, 0f, 0.5f), 40f);
        }
        finally { AnimationMode.StopAnimationMode(); }
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    /// <summary>OV-02 check: one unit over time in a clip (controller clip name or Mixamo MX_ name), side-by-side frames.</summary>
    public static string PreviewStrip(string unit, string clipName, string outName, int frames = 6, float yaw = 150f)
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        float gap = unit == "Cavalry" || unit == "Siege" ? 4.2f : 2.3f;
        var placed = new List<GameObject>();
        AnimationClip clip = null;
        for (int i = 0; i < frames; i++)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_" + unit));
            go.transform.SetPositionAndRotation(new Vector3((i - (frames - 1) / 2f) * gap, 0f, 0f), Quaternion.Euler(0f, yaw, 0f));
            TeamColors.Apply(go, "Player1");
            placed.Add(go);
        }
        for (float h = 0f; h <= 3f; h += 0.5f)   // height ruler beside the first unit: a cube every 0.5 m
        {
            var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mark.transform.SetPositionAndRotation(new Vector3(-gap * 0.5f + (frames - 1) * -gap / 2f, h, -1.5f), Quaternion.identity);
            mark.transform.localScale = Vector3.one * (Mathf.Approximately(h % 1f, 0f) ? 0.14f : 0.08f);
        }
        clip = clipName.StartsWith("MX_") ? Clip(clipName) : AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/Baked/" + clipName + ".anim") ?? FindClip(placed[0], clipName)
            ?? AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/AN_UNIT_" + clipName + ".anim");
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            for (int i = 0; i < frames; i++)
                foreach (var a in placed[i].GetComponentsInChildren<Animator>())
                    if (a.name == "Model") AnimationMode.SampleAnimationClip(a.gameObject, clip, clip.length * i / frames);
            foreach (var go in placed) PoseMount(go);
            AnimationMode.EndSampling();
            float span = (frames - 1) * gap;
            Shot("../OV-02/" + outName, new Vector3(0f, 2.6f, -(span * 0.62f + 4f)), new Vector3(0f, 1.2f, 0f), 40f);
        }
        finally { AnimationMode.StopAnimationMode(); }
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    /// <summary>OV-02 tuning: cavalry seat variants (spread, hip flex, knee bend, hip height, seat z, horse scale) side by side.</summary>
    public static string PreviewSeats(float[][] variants, string outName, float yaw = 90f)
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        var idle = Clip("MX_Common_Idle");
        var placed = new List<GameObject>();
        for (int i = 0; i < variants.Length; i++)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_Cavalry"));
            go.transform.SetPositionAndRotation(new Vector3((i - (variants.Length - 1) / 2f) * 4.6f, 0f, 0f), Quaternion.Euler(0f, yaw, 0f));
            TeamColors.Apply(go, "Player1");
            placed.Add(go);
        }
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            for (int i = 0; i < variants.Length; i++)
            {
                var v = variants[i];
                var model = placed[i].GetComponentsInChildren<Animator>().First(a => a.name == "Model");
                AnimationMode.SampleAnimationClip(model.gameObject, UnitAnimatorBuilder.RideClip(idle, v[1], v[0], v[2]), 0f);
                float riderScale = model.transform.lossyScale.x;   // the rider hangs off a horse bone: keep its world size when the horse scale changes
                placed[i].transform.Find("Mount").localScale = Vector3.one * v[5];
                model.transform.localScale *= riderScale / model.transform.lossyScale.x;
                model.transform.position = placed[i].transform.TransformPoint(new Vector3(0f, v[3] - 1.26f, v[4])); // v[3] = hip height, v[4] = seat z (unit root metres)
            }
            AnimationMode.EndSampling();
            Shot("../OV-02/" + outName, new Vector3(0f, 2.6f, -(variants.Length * 2.4f + 4f)), new Vector3(0f, 1.5f, 0f), 40f);
        }
        finally { AnimationMode.StopAnimationMode(); }
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    /// <summary>OV-02 check: close-up of one bone (a hand) of a unit in a clip, from the front and from the side.</summary>
    public static string PreviewBone(string unit, string clipName, float t01, string outName, HumanBodyBones bone, float dist = 0.9f)
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        var go = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_" + unit));
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 160f, 0f));
        TeamColors.Apply(go, "Player1");
        var clip = clipName.StartsWith("MX_") ? Clip(clipName) : AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/Baked/" + clipName + ".anim") ?? FindClip(go, clipName);
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(go.GetComponentsInChildren<Animator>().First(a => a.name == "Model").gameObject, clip, t01 * clip.length);
            PoseMount(go);
            AnimationMode.EndSampling();
            Vector3 p = go.GetComponentsInChildren<Animator>().First(a => a.name == "Model").GetBoneTransform(bone).position;
            Shot("../OV-02/" + outName + "_a", p + new Vector3(0.3f, 0.35f, -1f).normalized * dist, p, 30f);
            Shot("../OV-02/" + outName + "_b", p + new Vector3(-1f, 0.2f, 0.3f).normalized * dist, p, 30f);
        }
        finally { AnimationMode.StopAnimationMode(); }
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    /// <summary>OV-04 check: both team farms with a worker, game camera and close views.</summary>
    public static string PreviewFarm()
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        for (int i = 0; i < 2; i++)
        {
            var farm = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Buildings/PF_BLD_Farm_" + (i == 0 ? "Blue" : "Red")));
            farm.transform.position = new Vector3(i * 4.2f - 2.1f, 0f, 0f);
            var w = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_Worker"));
            w.transform.SetPositionAndRotation(new Vector3(i * 4.2f - 2.1f, 0f, -2.2f), Quaternion.Euler(0f, 0f, 0f));
            TeamColors.Apply(w, i == 0 ? "Player1" : "Player2");
        }
        Shot("../OV-04/farm_close", new Vector3(0f, 4.5f, -7.5f), new Vector3(0f, 0.4f, 0f), 45f);
        Shot("../OV-04/farm_game_camera", new Vector3(0f, 20f, -17f), new Vector3(0f, 0f, 0f), 40f);
        Shot("../OV-04/farm_side", new Vector3(-7f, 2.2f, 2f), new Vector3(-2.1f, 0.5f, 0f), 40f);
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    /// <summary>OV-05 check: a palisade run with a tower at each end and a worker for scale, game camera and close views.</summary>
    public static string PreviewDefenses()
    {
        string previous = BeginPreview();
        if (previous == null) return "active scene has unsaved changes; not replacing it";
        GameObject Place(string name, Vector3 pos, float footprint)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Buildings/" + name));
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            go.transform.localScale *= footprint / Mathf.Max(b.size.x, b.size.z);   // WorldDecorator.FitToFootprint
            go.transform.position = pos;
            return go;
        }
        for (int i = 0; i < 7; i++) Place("PF_BLD_Wall_Blue", new Vector3(-3f + i, 0f, 0.5f), 1f);
        for (int i = 1; i < 4; i++) Place("PF_BLD_Wall_Blue", new Vector3(-3f, 0f, 0.5f - i), 1f);
        Place("PF_BLD_Tower_Blue", new Vector3(-5.5f, 0f, 0.5f), 2f);
        Place("PF_BLD_Tower_Red", new Vector3(5.5f, 0f, 0.5f), 2f);
        var w = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_Worker"));
        w.transform.position = new Vector3(0f, 0f, -1.4f);
        TeamColors.Apply(w, "Player1");
        Shot("../OV-05/defenses_game_camera", new Vector3(0f, 18f, -15f), new Vector3(0f, 0f, 0f), 40f);
        Shot("../OV-05/wall_close", new Vector3(-1f, 2.2f, -4.5f), new Vector3(-1f, 0.9f, 0.5f), 40f);
        Shot("../OV-05/tower_close", new Vector3(-8.5f, 3.5f, -6.5f), new Vector3(-5.5f, 2.6f, 0.5f), 45f);
        Shot("../OV-05/tower_red", new Vector3(8.5f, 3.5f, -6.5f), new Vector3(5.5f, 2.6f, 0.5f), 45f);
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous);
        return "ok";
    }

    private static void Shot(string name, Vector3 from, Vector3 at, float fov)
    {
        var cam = new GameObject("ShotCam").AddComponent<Camera>();
        cam.transform.position = from;
        cam.transform.LookAt(at);
        cam.fieldOfView = fov;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(0.62f, 0.7f, 0.8f);
        var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        RenderTexture.active = prev;
        File.WriteAllBytes(ShotDir + name + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(cam.gameObject);
    }
}
