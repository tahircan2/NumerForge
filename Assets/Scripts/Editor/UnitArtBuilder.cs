using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V2 unit art (docs/assets/ART_PIPELINE.md §6): visual-only prefabs from KayKit Adventurers 2.0 (Rig_Medium, so the
/// KayKit clips play without retarget). Weapons sit on the rig's handslot bones; team colour parts end in "_Team".
/// </summary>
public static class UnitArtBuilder
{
    private const string Src = "Assets/Art/Source/KayKit_Adventurers/";
    private const string SpearFile = "Assets/Art/Source/Quaternius_MedievalWeapons/Spear.fbx";
    private const string MatDir = "Assets/Art/Materials/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const float ModelScale = 0.7f;
    private const float SpearLength = 2.2f;

    [MenuItem("Tools/CSE377/Art/Build V2 Units")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(UnitDir);

        SaveUnit("Worker", "Rogue", Weapon("axe_1handed", "r"));
        SaveUnit("Spearman", "Barbarian", Weapon("shield_round", "l", team: true), Spear());
        SaveUnit("Archer", "Ranger", Weapon("bow_withString", "l"));
        SaveUnit("Cavalry", "Knight", Weapon("sword_1handed", "r"), Weapon("shield_badge", "l", team: true));
        SaveUnit("NumericAdept", "Mage", Weapon("staff", "r"));

        AssetDatabase.SaveAssets();
        UnitAnimatorBuilder.AssignToPrefabs();
        Debug.Log("[UnitArtBuilder] V2 unit prefabs built.");
    }

    private readonly struct Held
    {
        public readonly GameObject Model; public readonly string Hand; public readonly bool Team;
        public Held(GameObject model, string hand, bool team) { Model = model; Hand = hand; Team = team; }
    }

    private static Held Weapon(string file, string hand, bool team = false) =>
        new Held(Load(Src + "Weapons/" + file + ".fbx"), hand, team);

    private static Held Spear() => new Held(Load(SpearFile), "r", false);

    private static GameObject Load(string path) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new FileNotFoundException(path);

    private static void SaveUnit(string unitType, string character, params Held[] held)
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
        foreach (var col in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);

        PrefabUtility.SaveAsPrefabAsset(root, UnitDir + root.name + ".prefab");
        Object.DestroyImmediate(root);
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
