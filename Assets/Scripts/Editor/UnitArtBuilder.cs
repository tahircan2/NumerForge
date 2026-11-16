using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// OV-02 unit art (art direction A, docs/archive/tasks/OV-02-unit-art.md): Polytope Modular Armors on a Humanoid avatar,
/// animated by Mixamo clips (UnitAnimatorBuilder). Each unit keeps its pre-overhaul body height (owner, 2026-10-14).
/// Weapons sit on Humanoid bones; team colour is the Polytope cloth/coat-of-arms mask, set by TeamColors.Apply.
/// V4: Cavalry rides a Quaternius Farm Animals horse ("Mount"). Siege and the Adept staff are own Blender work
/// (tools/blender/ov02_siege_staff.py): catapult Model → Body → {frame, wheels, Panels_Team, ArmPivot → Arm}; no flags.
/// </summary>
public static class UnitArtBuilder
{
    private const string Pt = "Assets/Polytope Studio/";
    private const string PtMale = Pt + "Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab";
    private const string PtAvatar = Pt + "Lowpoly_Characters/Sources/Modular_Armors/Meshes/PT_Lowpoly_Armors_Male_Moduar_Free.fbx";
    private const string PtWeapons = Pt + "Lowpoly_Weapons/Prefabs/";
    private const string StaffFbx = "Assets/Art/Source/OV02/OV_staff.fbx";
    private const string PackFbx = "Assets/Art/Source/OV02/OV_pack.fbx";
    private const string SiegeFbx = "Assets/Art/Source/OV02/OV_siege.fbx";
    private const string MatDir = "Assets/Art/Materials/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const float BodyHeight = 2.45f;   // head top of the pre-overhaul KayKit units at unitScale 1
    private const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse_Polished.fbx";
    public static float HorseScale = 0.32f;   // sized against the 2.45 m rider: rider head clear above the horse's, legs along the flank
    private const float SiegeLength = 3.0f;

    public static float PikeSlide = 0.33f;   // hand a third of the way up from the butt (butt at +1.32, tip at -1.51 in pike units)

    [MenuItem("Tools/CSE377/Art/Build V2 Units")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(UnitDir);

        Save(BuildUnit("Worker", Look("cloth_00", "head_01", "hair_01", "beard_01"),
            new Held(Load(PtWeapons + "PT_ShortWaraxe_01_a.prefab"), UnitMotion.Axe, false),
            new Held(Load(PackFbx), HumanBodyBones.UpperChest, Grip.Pack, 0.85f)));
        Save(BuildUnit("Spearman", Look("01_A", "head_01"),
            new Held(Load(PtWeapons + "PT_Pike_01_a.prefab"), UnitMotion.Pike, false),
            new Held(Load(PtWeapons + "PT_Shield_01_a.prefab"), UnitMotion.Shield, true)));
        Save(BuildUnit("Archer", Look("05_C", "head_10"),
            new Held(Load(PtWeapons + "PT_Bow_01_a.prefab"), UnitMotion.Bow, true),
            Weapon("PT_Quiver_01_a", HumanBodyBones.UpperChest, Grip.Quiver)));
        Save(Mount(BuildUnit("Cavalry", Look("01_A", "head_01"),
            new Held(Load(PtWeapons + "PT_Longsword_01_a.prefab"), UnitMotion.Sword, false),
            new Held(Load(PtWeapons + "PT_Shield_06_a.prefab"), UnitMotion.Shield06, true))));
        Save(BuildUnit("NumericAdept", Look("cloth_00", "head_10", "hair_20", "beard_20", "05_C_cape"),
            new Held(Load(StaffFbx), UnitMotion.Staff, false)));
        Save(BuildSiege());

        UnitMeshBatching.BuildSilhouetteMasks();
        AssetDatabase.SaveAssets();
        UnitAnimatorBuilder.AssignToPrefabs();
        UnitSurfaceArtBuilder.Build();
        UnitMeshBatching.VerifyPrefabs();
        Debug.Log("[UnitArtBuilder] OV-02 unit prefabs built.");
    }

    // Polytope part names: PT_Male_Armor_<set>_<slot> for a full armor set, PT_Male_Armor_<part> for single parts.
    private static string[] Look(string set, params string[] parts)
    {
        var keep = new List<string>();
        foreach (string slot in new[] { "body", "boots", "gauntlets", "legs" }) keep.Add($"PT_Male_Armor_{set}_{slot}");
        if (set != "cloth_00") keep.Add($"PT_Male_Armor_{set}_helmet");
        foreach (string p in parts) keep.Add("PT_Male_Armor_" + p);
        return keep.ToArray();
    }

    /// <summary>Weapon grips in the bone's local space (Polytope skeleton), tuned on preview renders.</summary>
    public static class Grip
    {
        // Polytope weapons keep their business end at -Y. Pike tip along the hand's -Z: measured in rig space, the Mixamo spear
        // thrust drives the hand 1 m forward with that axis pointing forward, and the idle/walk stances carry it up and forward.
        public static Pose Pike = new Pose(new Vector3(0f, 0.08f, 0.02f), Quaternion.Euler(90f, 0f, 0f));
        public static Pose Sword = new Pose(new Vector3(0f, 0.08f, 0.02f), Quaternion.Euler(0f, 0f, 90f));
        public static Pose Axe = new Pose(new Vector3(0f, 0.08f, 0.02f), Quaternion.Euler(0f, 0f, 90f));
        // Right hand: measured on the Mixamo clips (sampled hand axis vs world up) the bow stance clips keep this tilt near vertical
        // (idle/walk/run 0.8-0.99) and Cast1 keeps it above horizontal on average; the free left hand does the casting.
        public static Pose Staff = new Pose(new Vector3(0f, 0.06f, 0.02f), Quaternion.Euler(0f, 0f, -20f));
        public static Pose Shield = new Pose(new Vector3(0f, 0.15f, -0.06f), Quaternion.Euler(0f, 90f, 0f));
        public static Pose Bow = new Pose(new Vector3(0f, 0.06f, 0.02f), Quaternion.Euler(0f, 90f, 0f));
        public static Pose Pack = new Pose(new Vector3(0f, 0.02f, -0.17f), Quaternion.identity);
        public static Pose Quiver = new Pose(new Vector3(0.1f, 0.05f, -0.18f), Quaternion.Euler(0f, 0f, 20f));
    }

    private readonly struct Held
    {
        public readonly GameObject Model; public readonly HumanBodyBones Bone; public readonly Pose Grip; public readonly float Scale, Slide;
        public readonly UnitStance.Grip Fist; public readonly bool Left;   // set: the weapon is gripped by this hand (UnitStance), Grip/Slide unused
        // Slide: where the hand holds the weapon, in its own metres along its long axis (weapon origin = 0).
        public Held(GameObject model, HumanBodyBones bone, Pose grip, float scale = 1f, float slide = 0f) { Model = model; Bone = bone; Grip = grip; Scale = scale; Slide = slide; Fist = null; Left = false; }
        public Held(GameObject model, UnitStance.Grip fist, bool left) { Model = model; Bone = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand; Grip = default; Scale = fist.scale; Slide = 0f; Fist = fist; Left = left; }
    }

    private static Held Weapon(string prefab, HumanBodyBones bone, Pose grip, float scale = 1f, float slide = 0f) =>
        new Held(Load(PtWeapons + prefab + ".prefab"), bone, grip, scale, slide);

    private static GameObject Load(string path) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new FileNotFoundException(path);

    private static GameObject BuildUnit(string unitType, string[] look, params Held[] held)
    {
        Material armor = ArmorMaterial();
        var root = new GameObject("PF_UNIT_" + unitType);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(Load(PtMale), root.transform);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        var keep = new HashSet<string>(look) { "PT_Hips" };
        var drop = new List<GameObject>();
        foreach (Transform t in model.transform) if (!keep.Contains(t.name)) drop.Add(t.gameObject);
        foreach (var g in drop) Object.DestroyImmediate(g);
        if (model.transform.childCount != keep.Count) throw new MissingReferenceException($"{unitType}: a Polytope part is missing ({string.Join(", ", look)})");

        if (!model.TryGetComponent(out Animator animator)) animator = model.AddComponent<Animator>();
        animator.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(PtAvatar);
        animator.applyRootMotion = false;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) r.sharedMaterial = armor;

        float top = 0f;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) top = Mathf.Max(top, r.bounds.max.y);
        model.transform.localScale *= BodyHeight / top;

        foreach (var h in held)
        {
            Transform bone = animator.GetBoneTransform(h.Bone) ?? throw new MissingReferenceException(h.Bone.ToString());
            var w = (GameObject)PrefabUtility.InstantiatePrefab(h.Model);
            PrefabUtility.UnpackPrefabInstance(w, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            w.transform.SetParent(bone, false);
            w.transform.localRotation = h.Fist != null ? UnitStance.Place(h.Fist, h.Left).rot : h.Grip.rotation;
            // Bones carry the rig's import scale; the weapon keeps its authored size relative to the body.
            w.transform.localScale = Vector3.one * (h.Scale * model.transform.lossyScale.x / bone.lossyScale.x);
            w.transform.localPosition = h.Fist != null ? UnitStance.Place(h.Fist, h.Left).pos * (model.transform.lossyScale.x / bone.lossyScale.x)
                : h.Grip.position - h.Grip.rotation * new Vector3(0f, h.Slide * w.transform.localScale.x, 0f);
            if (h.Model.name == "OV_staff") PaintBlenderParts(w, StaffSlots);
            else if (h.Model.name == "OV_pack")
            {
                PaintBlenderParts(w, PackSlots);
                w.transform.rotation = root.transform.rotation;   // square on the back: the chest bone's own axes are rolled and turned
            }
        }
        return root;
    }

    // Polytope mask shader: worn steel instead of the demo gold, plain leather and linen. Cloth and coat of arms are
    // the team mask (TeamColors.Apply writes them per renderer), so one shared material serves both teams.
    private static Material ArmorMaterial()
    {
        string path = MatDir + "M_PT_Armors.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(AssetDatabase.LoadAssetAtPath<Material>(Pt + "Lowpoly_Characters/Sources/Modular_Armors/Materials/PT_Armors_Material.mat"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_METAL1COLOR", new Color(0.52f, 0.53f, 0.56f));
        mat.SetColor("_METAL2COLOR", new Color(0.38f, 0.39f, 0.42f));
        mat.SetColor("_METAL3COLOR", new Color(0.30f, 0.30f, 0.32f));
        mat.SetFloat("_METAL1SMOOTHNESS", 0.55f);
        mat.SetColor("_LEATHER1COLOR", new Color(0.33f, 0.21f, 0.13f));
        mat.SetColor("_LEATHER2COLOR", new Color(0.27f, 0.17f, 0.11f));
        // The pack default is a saturated red-brown on straps, belts and the archer's coat: a blue unit read red (OV-17 #1).
        mat.SetColor("_LEATHER3COLOR", new Color(0.2f, 0.15f, 0.11f));
        mat.SetColor("_CLOTH3COLOR", new Color(0.62f, 0.56f, 0.45f));
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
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

    // Bay horse with black points: the coat submesh is split by the bone that dominates each triangle (lower legs, muzzle)
    // and by facing (belly), so the flat palette mesh reads as one animal instead of a brown block. Mane/tail/hooves keep
    // their own submesh.
    private static readonly (string name, Color color)[] HorseCoat =
    {
        ("M_Quaternius_Horse_Coat", new Color(0.36f, 0.22f, 0.13f)), ("M_Quaternius_Horse_Mane", new Color(0.13f, 0.12f, 0.12f)),
        ("M_Quaternius_Horse_Socks", new Color(0.15f, 0.11f, 0.09f)), ("M_Quaternius_Horse_Muzzle", new Color(0.24f, 0.18f, 0.15f)),
        ("M_Quaternius_Horse_Belly", new Color(0.5f, 0.37f, 0.26f)),
    };

    private static void PaintHorse(SkinnedMeshRenderer smr, Transform horse)
    {
        Mesh src = smr.sharedMesh;
        int body = src.GetIndexCount(0) >= src.GetIndexCount(1) ? 0 : 1; // coat has more triangles than mane/hooves
        var mesh = Object.Instantiate(src);
        mesh.name = "PF_UNIT_Cavalry_Horse";
        var verts = src.vertices;
        var weights = src.boneWeights;
        string[] bones = smr.bones.Select(b => b.name).ToArray();
        Vector3 head = smr.transform.InverseTransformPoint(FindDeep(horse, "Head").position);
        Vector3 snout = smr.transform.InverseTransformPoint(FindDeep(horse, "Head_end").position);
        Vector3 up = smr.transform.InverseTransformDirection(Vector3.up).normalized;

        var tris = src.GetTriangles(body);
        var split = new List<int>[5];
        for (int i = 0; i < split.Length; i++) split[i] = new List<int>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
            var weight = new Dictionary<string, float>();
            foreach (int v in new[] { a, b, c })
                foreach (var (idx, w) in new[] { (weights[v].boneIndex0, weights[v].weight0), (weights[v].boneIndex1, weights[v].weight1) })
                    weight[bones[idx]] = weight.GetValueOrDefault(bones[idx]) + w;
            string dom = weight.OrderByDescending(x => x.Value).First().Key;
            Vector3 centre = (verts[a] + verts[b] + verts[c]) / 3f;
            Vector3 normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]).normalized;
            int slot = body == 0 ? 0 : 1;
            if (dom.Contains("LowLeg") || dom.Contains("Foot")) slot = 2;
            else if (dom == "Head" && (centre - snout).magnitude < 0.45f * (snout - head).magnitude) slot = 3;
            else if ((dom == "Body" || dom == "Torso" || dom == "Hips") && Vector3.Dot(normal, up) < -0.5f) slot = 4;
            split[slot].AddRange(new[] { a, b, c });
        }
        // Submesh order = material order: 0 coat, 1 mane/hooves (untouched), 2 socks, 3 muzzle, 4 belly.
        mesh.subMeshCount = 5;
        mesh.SetTriangles(split[0], 0);
        mesh.SetTriangles(src.GetTriangles(1 - body), 1);
        for (int i = 2; i < 5; i++) mesh.SetTriangles(split[i], i);
        if (body == 1) throw new System.InvalidOperationException("Horse submesh order changed: coat is expected at index 0.");
        mesh.normals = SmoothNormals(mesh, 180f);
        mesh.RecalculateBounds();

        // Recreated, not overwritten: a skinned mesh changed in place keeps the editor's old skinning buffers (stale normals,
        // "vertex stride" errors). Only this prefab, rebuilt in the same pass, references it.
        string path = UnitDir + "PF_UNIT_Cavalry_Horse.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        smr.sharedMesh = mesh;
        smr.sharedMaterials = HorseCoat.Select(h => SaveMaterial(h.name, null, h.color)).ToArray();
    }

    // The pack's faces are split per triangle (flat facets); next to the smooth-shaded Polytope rider that reads as a
    // paper model. Normals of coincident vertices are averaged across faces that meet at less than the crease angle
    // (180 = one normal per point: per-corner creases disagree between neighbouring corners and leave facets).
    internal static Vector3[] SmoothNormals(Mesh mesh, float creaseDeg)
    {
        var v = mesh.vertices; var t = mesh.triangles;
        var faceN = new Vector3[t.Length / 3];
        for (int f = 0; f < faceN.Length; f++)
            faceN[f] = Vector3.Cross(v[t[f * 3 + 1]] - v[t[f * 3]], v[t[f * 3 + 2]] - v[t[f * 3]]);   // area-weighted
        var faces = new Dictionary<Vector3Int, List<int>>();
        Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 10000f);
        for (int i = 0; i < t.Length; i++)
        {
            var key = Key(v[t[i]]);
            if (!faces.TryGetValue(key, out var list)) faces[key] = list = new List<int>();
            list.Add(i / 3);
        }
        var normals = new Vector3[v.Length];
        float cos = Mathf.Cos(creaseDeg * Mathf.Deg2Rad);
        for (int i = 0; i < t.Length; i++)
        {
            Vector3 own = faceN[i / 3].normalized, sum = Vector3.zero;
            foreach (int f in faces[Key(v[t[i]])]) if (Vector3.Dot(faceN[f].normalized, own) >= cos) sum += faceN[f];
            normals[t[i]] += sum.normalized;   // a vertex shared by several triangles of one face group adds the same direction
        }
        for (int i = 0; i < normals.Length; i++) normals[i] = normals[i].sqrMagnitude > 0f ? normals[i].normalized : Vector3.up;
        return normals;
    }

    // The rider's Model moves onto the horse's Torso bone so it follows the gallop; Unit finds the horse Animator by the
    // "Mount" name. CavalryFit measures the horse: the rider's hip joint goes where the pelvis rests on the saddle (in the
    // baked seated pose, whose legs were solved around this same barrel), and the tack is generated on the horse's skin.
    private static GameObject Mount(GameObject root)
    {
        var horse = Instance(HorseFile, root.transform);
        horse.name = "Mount";
        horse.transform.localScale = Vector3.one * HorseScale;
        if (!horse.TryGetComponent(out Animator animator)) animator = horse.AddComponent<Animator>();
        animator.applyRootMotion = false;

        var smr = horse.GetComponentInChildren<SkinnedMeshRenderer>();
        PaintHorse(smr, horse.transform);
        // The horse spends its life in Idle/Walk/Run, not the bind pose: seat and tack are fitted to the Idle pose.
        CavalryFit.Idle().SampleAnimation(horse, 0f);
        var fit = new CavalryFit.Horse(smr, root.transform);

        Transform torso = FindDeep(horse.transform, "Torso");
        Transform rider = root.transform.Find("Model");
        rider.SetParent(torso, true);
        rider.rotation = root.transform.rotation;
        var ride = AssetDatabase.LoadAssetAtPath<AnimationClip>(UnitStance.OutDir + "ST_Cavalry_Ride.anim");
        var riderAnimator = rider.GetComponent<Animator>();
        ride.SampleAnimation(rider.gameObject, 0f);
        Transform hips = riderAnimator.GetBoneTransform(HumanBodyBones.Hips);
        float s = rider.lossyScale.x;
        float drop = SeatDepth(rider, hips) / s;
        rider.position += root.transform.TransformPoint(CavalryFit.HipsAt(fit, s, drop)) - hips.position;

        Vector3 Foot(HumanBodyBones b) => root.transform.InverseTransformPoint(riderAnimator.GetBoneTransform(b).position);
        var parts = CavalryFit.Tack(fit, s, Foot(HumanBodyBones.LeftToes), Foot(HumanBodyBones.RightToes));
        // Two skinned draws per horse instead of seven: the team cloth (TeamColors paints it whole) and everything else,
        // one submesh per material.
        var cloth = parts.Where(p => p.name.EndsWith("_Team")).ToList();
        var gear = parts.Except(cloth).GroupBy(p => p.material).ToList();
        var mats = gear.Select(g => g.Key).ToArray();
        var tack = CavalryFit.Merge("Tack", gear.Select(g => g.Select(p => p.mesh).ToArray()).ToArray());
        string path = UnitDir + "PF_UNIT_Cavalry_Tack.asset";   // recreated for the same reason as the horse mesh
        AssetDatabase.DeleteAsset(path);
        // The tack mesh is the file's main object (its name matches the file), the cloth a sub-asset.
        foreach (var (name, mesh, materials) in new[] { ("Tack", tack, mats), (cloth[0].name, cloth[0].mesh, new[] { cloth[0].material }) })
        {
            if (!System.IO.File.Exists(path)) AssetDatabase.CreateAsset(mesh, path);
            else AssetDatabase.AddObjectToAsset(mesh, path);
            var go = new GameObject(name);
            go.transform.SetParent(smr.transform.parent, false);
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = mesh; r.bones = smr.bones; r.rootBone = smr.rootBone;
            r.sharedMaterials = materials.Select(PartMaterial).ToArray();
        }
        AssetDatabase.SaveAssets();
        return root;
    }

    // Seat contact below the hip joint (world metres): the lowest vertex of the legs/pelvis part under the hips.
    private static float SeatDepth(Transform rider, Transform hips)
    {
        var legs = rider.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name.EndsWith("_legs"));
        var baked = new Mesh();
        legs.BakeMesh(baked);
        float lowest = 0f;
        foreach (var v in baked.vertices)
        {
            Vector3 d = legs.transform.position + legs.transform.rotation * Vector3.Scale(v, legs.transform.lossyScale) - hips.position;
            if (Mathf.Abs(d.x) < 0.1f * rider.lossyScale.x && Mathf.Abs(d.z) < 0.1f * rider.lossyScale.x) lowest = Mathf.Min(lowest, d.y);
        }
        Object.DestroyImmediate(baked);
        return -lowest;
    }

    // Catapult faces +Z; its throwing arm rests tilted down to the rear. Model → Body (rock/sink) → ArmPivot (throw).
    private static GameObject BuildSiege()
    {
        var root = new GameObject("PF_UNIT_Siege");
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        var bodyT = new GameObject("Body").transform;
        bodyT.SetParent(model.transform, false);

        var pack = Instance(SiegeFbx, null);
        Transform arm = pack.transform.Find("Arm");
        var pivot = new GameObject("ArmPivot").transform;
        pivot.SetParent(bodyT, false);
        pivot.localPosition = arm.localPosition;
        arm.SetParent(pivot, false);
        arm.localPosition = Vector3.zero;
        AddCup(pivot);
        foreach (Transform part in pack.transform.Cast<Transform>().ToList()) part.SetParent(bodyT, false);
        Object.DestroyImmediate(pack);
        PaintBlenderParts(model, SiegeSlots);

        Bounds all = default; bool first = true;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) { if (first) all = r.bounds; else all.Encapsulate(r.bounds); first = false; }
        model.transform.localScale = Vector3.one * (SiegeLength / all.size.z);
        return root;
    }

    /// <summary>"Cup" = the arm vertex farthest from the pivot (the bucket); Unit launches the stone from it.</summary>
    public static void AddCup(Transform pivot)
    {
        var arm = pivot.Find("Arm");
        Vector3 far = Vector3.zero;
        foreach (var v in arm.GetComponent<MeshFilter>().sharedMesh.vertices)
        {
            Vector3 p = pivot.InverseTransformPoint(arm.TransformPoint(v));
            if (p.sqrMagnitude > far.sqrMagnitude) far = p;
        }
        var cup = pivot.Find("Cup") ?? new GameObject("Cup").transform;
        cup.SetParent(pivot, false);
        cup.localPosition = new Vector3(0f, far.y, far.z);
    }

    // The FBX keeps Blender's material slots but not their names, so slot order is the contract (see the .py header).
    private static readonly string[] SiegeSlots = { "wood", "wood_dark", "iron", "rope" };
    private static readonly string[] PackSlots = { "leather", "rope", "wood_dark", "iron" };
    private static readonly string[] StaffSlots = { "wood_dark", "leather", "iron", "crystal" };
    private static readonly Dictionary<string, Color> PartColors = new()
    {
        ["wood"] = new Color(0.55f, 0.38f, 0.21f), ["wood_dark"] = new Color(0.34f, 0.22f, 0.13f), ["iron"] = new Color(0.28f, 0.29f, 0.32f),
        ["rope"] = new Color(0.64f, 0.54f, 0.36f), ["leather"] = new Color(0.30f, 0.19f, 0.11f), ["crystal"] = new Color(0.25f, 0.9f, 0.95f),
        ["leather_dark"] = new Color(0.17f, 0.11f, 0.07f),
        ["white"] = Color.white,
    };

    private static Material PartMaterial(string key) => SaveMaterial("M_OV_" + key, null, PartColors[key]);

    // Flat-colour Standard materials shared by siege and staff; "_Team" parts stay plain white for TeamColors.Apply.
    private static void PaintBlenderParts(GameObject root, string[] slots)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                string key = r.name.EndsWith("_Team") ? "white" : slots[i];
                Color c = PartColors[key];
                var m = SaveMaterial("M_OV_" + key, null, c);
                if (key == "crystal") { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 2.2f); m.SetFloat("_Glossiness", 0.7f); }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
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
