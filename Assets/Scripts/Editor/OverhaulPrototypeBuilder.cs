using System.Collections.Generic;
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

    private static AnimationClip Clip(string file) =>
        AssetDatabase.LoadAssetAtPath<AnimationClip>(Mx + file + ".fbx") ?? throw new FileNotFoundException(Mx + file + ".fbx");

    private static AnimationClip FindClip(GameObject go, string name)
    {
        var a = go.GetComponentInChildren<Animator>();
        if (a == null || a.runtimeAnimatorController == null) return null;
        foreach (var c in a.runtimeAnimatorController.animationClips) if (c.name == name) return c;
        return null;
    }

    private static void Sample(GameObject go, AnimationClip clip, float t)
    {
        var a = go.GetComponentInChildren<Animator>();
        if (clip != null && a != null) AnimationMode.SampleAnimationClip(a.gameObject, clip, t * clip.length);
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
