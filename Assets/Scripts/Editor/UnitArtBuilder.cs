using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V2 unit art (docs/assets/ART_PIPELINE.md §6): visual-only prefabs from KayKit Adventurers 2.0 (Rig_Medium, so the
/// KayKit clips play without retarget). Weapons sit on the rig's handslot bones; team colour parts end in "_Team".
/// V4: Cavalry rides a Quaternius Farm Animals horse ("Mount"); Siege is the De Alpe catapult with its arm on a pivot.
/// </summary>
public static class UnitArtBuilder
{
    private const string Src = "Assets/Art/Source/KayKit_Adventurers/";
    private const string SpearFile = "Assets/Art/Source/Quaternius_MedievalWeapons/Spear.fbx";
    private const string MatDir = "Assets/Art/Materials/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const float ModelScale = 0.7f;
    private const float SpearLength = 2.2f;
    private const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx";
    private const string SiegeSrc = "Assets/Art/Source/DeAlpe_SiegePack/";
    private const string FlagFile = "Assets/Art/Source/KayKit_MedievalHexagon/Props/flag_blue.fbx";
    private const float HorseScale = 0.28f;   // 10.2-unit horse → ~2.9 m long, back ~1.1 m (chibi rider)
    private const float SiegeLength = 2.8f;

    [MenuItem("Tools/CSE377/Art/Build V2 Units")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(UnitDir);

        Save(BuildUnit("Worker", "Rogue", Weapon("axe_1handed", "r", turn: Quaternion.Euler(0f, 180f, 0f))));
        Save(BuildUnit("Spearman", "Barbarian", Weapon("shield_round", "l", team: true), Spear()));
        Save(BuildUnit("Archer", "Ranger", Weapon("bow_withString", "l", turn: Quaternion.Euler(0f, 0f, 180f))));
        Save(Mount(BuildUnit("Cavalry", "Knight", Weapon("sword_1handed", "r"), Weapon("shield_badge", "l", team: true))));
        Save(BuildUnit("NumericAdept", "Mage", Weapon("staff", "r")));
        Save(BuildSiege());

        AssetDatabase.SaveAssets();
        UnitAnimatorBuilder.AssignToPrefabs();
        UnitMeshBatching.VerifyPrefabs();
        Debug.Log("[UnitArtBuilder] V2 unit prefabs built.");
    }

    private readonly struct Held
    {
        public readonly GameObject Model; public readonly string Hand; public readonly bool Team; public readonly Quaternion Turn;
        public Held(GameObject model, string hand, bool team, Quaternion turn) { Model = model; Hand = hand; Team = team; Turn = turn; }
    }

    // turn: extra local rotation in the hand slot (axe blade down, bow belly toward the archer).
    private static Held Weapon(string file, string hand, bool team = false, Quaternion? turn = null) =>
        new Held(Load(Src + "Weapons/" + file + ".fbx"), hand, team, turn ?? Quaternion.identity);

    private static Held Spear() => new Held(Load(SpearFile), "r", false, Quaternion.identity);

    private static GameObject Load(string path) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new FileNotFoundException(path);

    private static GameObject BuildUnit(string unitType, string character, params Held[] held)
    {
        Material mat = SaveMaterial("M_KayKit_Adventurers_" + character, AssetDatabase.LoadAssetAtPath<Texture2D>(
            Src + character.ToLowerInvariant() + "_texture.png"));

        var root = new GameObject("PF_UNIT_" + unitType);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(Load(Src + "Characters/" + character + ".fbx"), root.transform);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.localScale = Vector3.one * ModelScale;
        if (model.TryGetComponent(out Animator animator)) animator.applyRootMotion = false;

        foreach (var h in held)
        {
            Transform slot = FindDeep(model.transform, "handslot." + h.Hand) ?? throw new MissingReferenceException("handslot." + h.Hand);
            var w = (GameObject)PrefabUtility.InstantiatePrefab(h.Model, slot);
            PrefabUtility.UnpackPrefabInstance(w, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            if (h.Model.name == "Spear") FitSpear(w);
            w.transform.localRotation = h.Turn * w.transform.localRotation;
            if (h.Team) w.name += "_Team";
        }

        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("_Cape")) r.name += "_Team";
            if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("M_Weapon_")) continue;
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
        return root;
    }

    private static void Save(GameObject root)
    {
        UnitMeshBatching.Combine(root);
        foreach (var col in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        PrefabUtility.SaveAsPrefabAsset(root, UnitDir + root.name + ".prefab");
        Object.DestroyImmediate(root);
    }

    private static GameObject Instance(string path, Transform parent)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(Load(path), parent);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        return go;
    }

    // The rider's Model moves onto the horse's Torso bone so it follows the gallop; Unit finds the horse Animator by
    // the "Mount" name. Seat height/offset are in horse-root metres, tuned by preview render.
    private static GameObject Mount(GameObject root)
    {
        var horse = Instance(HorseFile, root.transform);
        horse.name = "Mount";
        horse.transform.localScale = Vector3.one * HorseScale;
        if (!horse.TryGetComponent(out Animator animator)) animator = horse.AddComponent<Animator>();
        animator.applyRootMotion = false;

        var smr = horse.GetComponentInChildren<SkinnedMeshRenderer>();
        Mesh mesh = smr.sharedMesh;
        int body = mesh.GetIndexCount(0) >= mesh.GetIndexCount(1) ? 0 : 1; // coat has more triangles than mane/hooves
        var mats = new Material[2];
        mats[body] = SaveMaterial("M_Quaternius_Horse_Coat", null, new Color(0.36f, 0.22f, 0.13f));
        mats[1 - body] = SaveMaterial("M_Quaternius_Horse_Mane", null, new Color(0.15f, 0.15f, 0.15f));
        smr.sharedMaterials = mats;

        Transform rider = root.transform.Find("Model");
        rider.SetParent(FindDeep(horse.transform, "Torso"), true);
        rider.position = root.transform.TransformPoint(SeatOffset);
        rider.rotation = root.transform.rotation;
        return root;
    }

    private static readonly Vector3 SeatOffset = new Vector3(0f, 0.8f, -0.15f);

    // Catapult faces +Z (the cocked arm's cup points back, -Z). Model → Body (rock/sink) → ArmPivot (throw) at the axle.
    private static GameObject BuildSiege()
    {
        string texPath = SiegeSrc + "LowPolySiegeEngine_Texture.png";
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        if (ti.npotScale != TextureImporterNPOTScale.None) // pack ReadMe: 1x5 palette texture, no filtering or rescale
        {
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }
        Material mat = SaveMaterial("M_DeAlpe_Siege", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        var root = new GameObject("PF_UNIT_Siege");
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        var bodyT = new GameObject("Body").transform;
        bodyT.SetParent(model.transform, false);

        var pack = Instance(SiegeSrc + "LowPolySiegePack.fbx", null);
        Transform cat = pack.transform.Find("Catapult");
        cat.SetParent(bodyT, false);
        Object.DestroyImmediate(pack);
        cat.localPosition = Vector3.zero;
        foreach (var r in cat.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;

        Bounds all = cat.GetComponent<Renderer>().bounds;
        model.transform.localScale = Vector3.one * (SiegeLength / all.size.z);
        all = cat.GetComponent<Renderer>().bounds;
        cat.position -= new Vector3(all.center.x, all.min.y, all.center.z);

        Transform arm = cat.Find("CatapultArm");
        Bounds ab = arm.GetComponent<Renderer>().bounds;
        var pivot = new GameObject("ArmPivot").transform;
        pivot.SetParent(bodyT, false);
        pivot.position = new Vector3(ab.center.x, ab.center.y, ab.max.z - ab.size.z * 0.08f);
        arm.SetParent(pivot, true);

        all = cat.GetComponent<Renderer>().bounds;
        var flag = Instance(FlagFile, bodyT);
        flag.name = "Flag_Team";
        flag.transform.position = new Vector3(all.max.x * 0.8f, all.min.y, all.min.z * 0.85f);
        flag.transform.localScale = Vector3.one * (0.6f / 0.28f / model.transform.localScale.x); // 0.28 m prop → 0.6 m
        flag.GetComponentInChildren<Renderer>().sharedMaterial = mat;
        return root;
    }

    // Quaternius spear: centimetre FBX with 4 colour submeshes; fit to KayKit weapon size, grip 40% up the shaft.
    private static void FitSpear(GameObject spear)
    {
        var mf = spear.GetComponentInChildren<MeshFilter>();
        Bounds b = mf.sharedMesh.bounds;
        float s = SpearLength / b.size.z;
        spear.transform.localScale = Vector3.one * s;
        spear.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        spear.transform.localPosition = Vector3.down * ((b.min.z + b.size.z * 0.4f) * s);
        var mats = new Material[mf.sharedMesh.subMeshCount];
        Material wood = SaveMaterial("M_Weapon_Wood", null, new Color(0.45f, 0.3f, 0.18f));
        Material metal = SaveMaterial("M_Weapon_Metal", null, new Color(0.62f, 0.64f, 0.68f));
        for (int i = 0; i < mats.Length; i++) mats[i] = i < 2 ? wood : metal;
        mf.GetComponent<Renderer>().sharedMaterials = mats;
    }

    private static Transform FindDeep(Transform t, string name)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
        return null;
    }

    private static Material SaveMaterial(string name, Texture2D tex, Color? color = null)
    {
        string path = MatDir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
        mat.mainTexture = tex;
        mat.color = color ?? Color.white;
        mat.SetFloat("_Glossiness", 0.1f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
