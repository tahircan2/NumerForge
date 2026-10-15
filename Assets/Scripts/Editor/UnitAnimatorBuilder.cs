using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Unit animation (docs/assets/ART_PIPELINE.md §6; OV-02): one Humanoid template controller from Mixamo clips and one
/// override controller per foot unit, assigned on each PF_UNIT_ Model Animator (Polytope avatar).
/// Strike clips get an "Impact" marker at peak hand speed; Unit reads it to time host damage (events never fire).
/// V4: Cavalry = AC_UNIT_Rider (seated pose) on AC_UNIT_Horse ("Mount"); Siege = AC_UNIT_Siege with built clips.
/// </summary>
public static class UnitAnimatorBuilder
{
    private const string Mx = "Assets/Art/Source/Mixamo/";
    private const string SampleRig = "Assets/Polytope Studio/Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab";
    private const string OutDir = "Assets/Art/Animation/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx";
    public const string ImpactEvent = "Impact";
    private const string RiderStrike = "MX_Shield_Attack1";

    // Template slot → Worker clip; the template plays these, overrides swap them per unit.
    private static readonly (string slot, string clip)[] Template =
    {
        ("Idle", "MX_Common_Idle"), ("Walk", "MX_Common_Walk"), ("Run", "MX_Common_Run"), ("Carry", "MX_Worker_WalkTool"),
        ("Chop", "MX_Worker_StrikeSide"), ("Mine", "MX_Worker_StrikeDown"), ("Gather", "MX_Worker_Gather"), ("Build", "MX_Worker_StrikeDown"),
        ("AttackIdle", "MX_Shield_Idle"), ("Strike", "MX_Worker_StrikeDown"), // distinct from Idle: overrides are keyed by clip
        ("Hit", "MX_Common_Hit"), ("Die", "MX_Common_Death1"), ("Channel", "MX_Adept_Cast2"), ("Brace", "MX_Shield_Block"),
        ("Reload", "MX_Bow_Draw"), // after each strike; units without a reload override play their AttackIdle here
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Overrides = new()
    {
        // The empty-handed Mixamo walk leaves the axe arm raised and the other arm stiff on this rig; the tool walk reads correctly.
        ["Worker"] = new() { ["AttackIdle"] = "MX_Common_Idle", ["Walk"] = "MX_Worker_WalkTool", ["Run"] = "MX_Worker_WalkTool" },
        ["Spearman"] = new()
        {
            ["Idle"] = "ST_Spearman_Idle", ["Walk"] = "ST_Spearman_Walk", ["Run"] = "ST_Spearman_Run", ["AttackIdle"] = "ST_Spearman_AttackIdle",
            ["Strike"] = "ST_Spearman_Strike", ["Hit"] = "ST_Spearman_Hit", ["Die"] = "ST_Spearman_Die", ["Brace"] = "ST_Spearman_Brace",
        },
        ["Archer"] = new()
        {
            ["Idle"] = "MX_Bow_Idle", ["Walk"] = "MX_Bow_Walk", ["Run"] = "MX_Bow_Run", ["AttackIdle"] = "MX_Bow_Aim",
            ["Strike"] = "MX_Bow_Fire", ["Reload"] = "MX_Bow_Draw", ["Die"] = "MX_Bow_Death",
        },
                ["NumericAdept"] = new()
        {
            ["Idle"] = "ST_NumericAdept_Idle", ["Walk"] = "ST_NumericAdept_Walk", ["Run"] = "ST_NumericAdept_Run", ["AttackIdle"] = "ST_NumericAdept_AttackIdle",
            ["Strike"] = "ST_NumericAdept_Strike", ["Hit"] = "ST_NumericAdept_Hit", ["Die"] = "ST_NumericAdept_Die", ["Channel"] = "ST_NumericAdept_Channel",
        },
    };

    // Loops: everything that holds a state (locomotion, idles, work); strikes loop too so a work state can reuse them.
    internal static bool LoopsClip(string clip) => Loops(clip);

    private static bool Loops(string clip) =>
        !(clip.Contains("Death") || clip.EndsWith("Hit") || clip.Contains("Cast") || clip.Contains("Cheer") || clip.Contains("PickUp")
          || clip.EndsWith("Fire") || clip.EndsWith("Draw") || clip.Contains("Thrust") || clip.Contains("Attack"));

    [MenuItem("Tools/CSE377/Art/Build V3 Animators")]
    public static void Build()
    {
        Directory.CreateDirectory(OutDir);
        var strikes = new HashSet<string>(Overrides.Values.Select(o => o.TryGetValue("Strike", out var s) ? s : Template.First(x => x.slot == "Strike").clip)) { RiderStrike };
        ConfigureImports(strikes);

        var clips = LoadClips();
        var controller = BuildTemplate(clips);
        foreach (var unit in Overrides)
        {
            var aoc = new AnimatorOverrideController(controller) { name = "AOC_UNIT_" + unit.Key };
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            aoc.GetOverrides(overrides);
            // Two slots may share a template clip (Mine/Build/Strike); override by clip, so the unit's choice wins.
            var swap = new Dictionary<string, AnimationClip>();
            foreach (var (slot, clip) in Template)
            {
                string mine = unit.Value.TryGetValue(slot, out var o) ? o
                    : slot == "Reload" ? (unit.Value.TryGetValue("AttackIdle", out var ai) ? ai : Template.First(x => x.slot == "AttackIdle").clip)
                    : clip;
                // weapon-aware baked clip (UnitMotion) when one exists for this unit, else the Mixamo clip
                if (clips.TryGetValue("ST_" + unit.Key + "_" + mine, out var baked)) swap[clip] = baked;
                else if (clips.TryGetValue(mine, out var plain) && mine != clip) swap[clip] = plain;
            }
            for (int i = 0; i < overrides.Count; i++)
                if (swap.TryGetValue(overrides[i].Key.name, out var c)) overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(overrides[i].Key, c);
            aoc.ApplyOverrides(overrides);
            string path = OutDir + aoc.name + ".overrideController";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(aoc, path);
        }
        BuildRider(clips);
        BuildHorse();
        BuildSiege();
        AssetDatabase.SaveAssets();
        AssignToPrefabs();
        Debug.Log("[UnitAnimatorBuilder] Mixamo animators built.");
    }

    /// <summary>Puts each unit's controller on its prefab's Model (parent of the rig) and Mount; root motion off.</summary>
    public static void AssignToPrefabs()
    {
        var map = Overrides.Keys.Select(u => (u, "Model", "AOC_UNIT_" + u + ".overrideController")).Concat(new[]
        {
            ("Cavalry", "Model", "AC_UNIT_Rider.controller"), ("Cavalry", "Mount", "AC_UNIT_Horse.controller"),
            ("Siege", "Model", "AC_UNIT_Siege.controller"),
        });
        foreach (var (unit, holder, file) in map)
        {
            var rac = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(OutDir + file);
            string path = UnitDir + "PF_UNIT_" + unit + ".prefab";
            if (rac == null || !File.Exists(path)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var go = root.GetComponentsInChildren<Transform>(true).First(t => t.name == holder).gameObject;
            if (!go.TryGetComponent(out Animator animator)) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = rac;
            animator.applyRootMotion = false;
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            // A controller rebuilt at the same path keeps its GUID, so the file is unchanged but the loaded prefab
            // still points at the deleted object until reimported.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }

    // Loop flags and Impact markers live on the importer so a reimport keeps them.
    private static void ConfigureImports(HashSet<string> strikes)
    {
        var impact = SampleImpacts(strikes);
        foreach (var file in Directory.GetFiles(Mx, "MX_*.fbx"))
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
            string name = Path.GetFileNameWithoutExtension(file);
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = name;
                c.loopTime = Loops(name);
                c.events = impact.TryGetValue(name, out float t)
                    ? new[] { new AnimationEvent { functionName = ImpactEvent, time = t } }
                    : new AnimationEvent[0];
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
    }

    // Impact = the frame where the weapon hand moves fastest (ignoring the first/last 10% of the clip).
    private static Dictionary<string, float> SampleImpacts(HashSet<string> strikes)
    {
        var result = new Dictionary<string, float>();
        var rig = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SampleRig));
        var animator = rig.GetComponent<Animator>();
        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        foreach (var clip in LoadClips().Values.Where(c => strikes.Contains(c.name)))
        {
            float best = 0f, bestT = clip.length * 0.5f, dt = 1f / 60f;
            clip.SampleAnimation(rig, 0f);
            Vector3 prev = hand.position;
            for (float t = dt; t <= clip.length; t += dt)
            {
                clip.SampleAnimation(rig, t);
                float v = (hand.position - prev).sqrMagnitude;
                prev = hand.position;
                if (t > clip.length * 0.1f && t < clip.length * 0.9f && v > best) { best = v; bestT = t; }
            }
            result[clip.name] = bestT / clip.length; // importer events take normalized time
        }
        Object.DestroyImmediate(rig);
        return result;
    }

    internal static Dictionary<string, AnimationClip> LoadClips()
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var file in Directory.GetFiles(Mx, "MX_*.fbx"))
            foreach (var c in AssetDatabase.LoadAllAssetsAtPath(file.Replace('\\', '/')).OfType<AnimationClip>())
                if (!c.name.StartsWith("__")) clips[c.name] = c;
        if (Directory.Exists(UnitStance.OutDir))   // baked weapon-aware clips (UnitMotion)
            foreach (var file in Directory.GetFiles(UnitStance.OutDir, "ST_*.anim"))
            {
                var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(file.Replace('\\', '/'));
                if (c != null) clips[c.name] = c;
            }
        return clips;
    }

    private static AnimatorController BuildTemplate(Dictionary<string, AnimationClip> clips)
    {
        var ac = NewUnitController("AC_UNIT_Humanoid");
        AnimationClip C(string slot) => clips[Template.First(x => x.slot == slot).clip];

        var sm = ac.layers[0].stateMachine;
        var loco = Locomotion(ac, (C("Idle"), 0f), (C("Walk"), 3f), (C("Run"), 5.5f)); // units.json: foot 3 m/s, cavalry 5.5

        var carry = sm.AddState("Carry"); carry.motion = C("Carry");
        Link(loco, carry, false, ("IsCarrying", true), ("Speed>", 0.1f));
        Link(carry, loco, false, ("IsCarrying", false));
        Link(carry, loco, false, ("Speed<", 0.1f));

        string[] work = { "Chop", "Mine", "Gather", "Build" }; // WorkerUnit WorkKind order
        for (int i = 0; i < work.Length; i++)
        {
            var s = sm.AddState(work[i]); s.motion = C(work[i]);
            Link(loco, s, false, ("IsGathering", true), ("WorkKind=", i));
            Link(s, loco, false, ("IsGathering", false));
        }

        var attackIdle = sm.AddState("AttackIdle"); attackIdle.motion = C("AttackIdle");
        var strike = sm.AddState("Strike"); strike.motion = C("Strike");
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        Link(loco, attackIdle, false, ("IsAttacking", true));
        Link(attackIdle, loco, false, ("IsAttacking", false));
        // Fire is only the release: the bow is drawn again (Reload) before the held aim, never snapped back to full draw.
        var reload = sm.AddState("Reload"); reload.motion = C("Reload");
        reload.speed = 1.3f; // Fire 0.7 s + Draw 1.03 s/1.3 fits the Archer's 1.5 s cooldown (units.json), so no draw is cut short
        reload.speedParameter = "StrikeSpeed"; reload.speedParameterActive = true;
        Link(attackIdle, strike, false, ("Strike", null));
        Link(strike, reload, true);
        Link(reload, attackIdle, true);
        Link(reload, strike, false, ("Strike", null));
        Link(reload, loco, false, ("IsAttacking", false));

        var die = sm.AddState("Die"); die.motion = C("Die"); // Unit.Die plays it by name

        // Upper body over whatever the legs do: Hit and the Adept operation Channel.
        var upper = UpperLayer(ac, BuildUpperMask(), ("Hit", C("Hit"), "Hit"), ("Channel", C("Channel"), "Cast"));
        // Shield wall: the shield stays raised while IsBracing (only Spearman sets it); a hit still plays.
        var empty = ac.layers[1].stateMachine.defaultState;
        var brace = ac.layers[1].stateMachine.AddState("Brace"); brace.motion = C("Brace");
        Link(empty, brace, false, ("IsBracing", true));
        Link(brace, empty, false, ("IsBracing", false));
        Link(brace, upper[0], false, ("Hit", null));
        EditorUtility.SetDirty(ac);
        return ac;
    }
    // Same parameter set on every unit controller, so Unit/WorkerUnit never set a missing parameter.
    private static AnimatorController NewUnitController(string name)
    {
        string path = OutDir + name + ".controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("StrikeSpeed", AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p => { if (p.name == "StrikeSpeed") p.defaultFloat = 1f; return p; }).ToArray();
        foreach (var b in new[] { "IsAttacking", "IsGathering", "IsCarrying", "IsBracing" }) ac.AddParameter(b, AnimatorControllerParameterType.Bool);
        ac.AddParameter("WorkKind", AnimatorControllerParameterType.Int);
        foreach (var t in new[] { "Strike", "Hit", "Cast" }) ac.AddParameter(t, AnimatorControllerParameterType.Trigger);
        return ac;
    }

    private static AnimatorState Locomotion(AnimatorController ac, params (Motion clip, float speed)[] children)
    {
        var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        foreach (var (clip, speed) in children) tree.AddChild(clip, speed);
        ac.layers[0].stateMachine.defaultState = loco;
        return loco;
    }

    // Masked layer: Empty by default; each trigger plays its state once and returns.
    private static AnimatorState[] UpperLayer(AnimatorController ac, AvatarMask mask, params (string name, Motion clip, string trigger)[] states)
    {
        ac.AddLayer("Upper");
        var layers = ac.layers;
        layers[1].defaultWeight = 1f;
        layers[1].avatarMask = mask;
        ac.layers = layers;
        var upper = layers[1].stateMachine;
        var empty = upper.AddState("Empty");
        upper.defaultState = empty;
        return states.Select(x =>
        {
            var s = upper.AddState(x.name); s.motion = x.clip;
            Link(empty, s, false, (x.trigger, null));
            Link(s, empty, true);
            return s;
        }).ToArray();
    }

    // Mixamo has no riding clip: the seat is the Idle pose with hips flexed, thighs spread and knees bent (Humanoid
    // muscles). Sword strike and hit play on the upper body; Death on the base layer.
    private static void BuildRider(Dictionary<string, AnimationClip> clips)
    {
        var ac = NewUnitController("AC_UNIT_Rider");
        var sm = ac.layers[0].stateMachine;
        AnimationClip Baked(string st, string mx) => clips.TryGetValue(st, out var c) ? c : clips[mx];
        var ride = sm.AddState("Ride"); ride.motion = clips.TryGetValue("ST_Cavalry_Ride", out var rc) ? rc : BuildRideClip(clips["MX_Common_Idle"]);
        sm.defaultState = ride;
        sm.AddState("Die").motion = Baked("ST_Cavalry_Die", "MX_Common_Death2");
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(OutDir + "AM_UNIT_UpperBody.mask");
        var strike = UpperLayer(ac, mask, ("Strike", Baked("ST_Cavalry_Strike", RiderStrike), "Strike"), ("Hit", Baked("ST_Cavalry_Hit", "MX_Shield_Hit"), "Hit"))[0];
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        EditorUtility.SetDirty(ac);
    }

    // Mixamo clips animate open hands; every unit holds something, so a fingers-only layer closes both fists.
    public static float FistCurl = -0.8f;

    private static void HandsLayer(AnimatorController ac)
    {
        string maskPath = OutDir + "AM_UNIT_Fingers.mask";
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
        if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, maskPath); }
        for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
            mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers);
        EditorUtility.SetDirty(mask);

        // Updated in place: both the template and the rider controller reference this one asset.
        string clipPath = OutDir + "AN_UNIT_Fist.anim";
        var fist = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (fist == null) { fist = new AnimationClip { name = "Fist" }; AssetDatabase.CreateAsset(fist, clipPath); }
        foreach (string n in HumanTrait.MuscleName)
            if (n.Contains("Stretched")) fist.SetCurve("", typeof(Animator), n, AnimationCurve.Constant(0f, 1f, FistCurl));
        var settings = AnimationUtility.GetAnimationClipSettings(fist);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(fist, settings);
        EditorUtility.SetDirty(fist);

        ac.AddLayer("Hands");
        var layers = ac.layers;
        var hands = layers[layers.Length - 1];
        hands.defaultWeight = 1f;
        hands.avatarMask = mask;
        ac.layers = layers;
        hands.stateMachine.AddState("Fist").motion = fist;
    }

    // Muscle targets (-1..1) for a seated rider; tuned on preview renders.
    public static float HipFlex = 0.5f, ThighSpread = 1f, KneeBend = -0.5f;

    private static AnimationClip BuildRideClip(AnimationClip idle) => SaveClip(RideClip(idle, HipFlex, ThighSpread, KneeBend), true);

    public static AnimationClip RideClip(AnimationClip idle, float hipFlex, float thighSpread, float kneeBend)
    {
        var rig = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SampleRig));
        var animator = rig.GetComponent<Animator>();
        idle.SampleAnimation(rig, 0f);
        var handler = new HumanPoseHandler(animator.avatar, rig.transform);
        var pose = new HumanPose();
        handler.GetHumanPose(ref pose);
        string[] names = HumanTrait.MuscleName;
        for (int i = 0; i < names.Length; i++)
        {
            string n = names[i];
            if (n.EndsWith("Upper Leg Front-Back")) pose.muscles[i] = hipFlex;
            else if (n.EndsWith("Upper Leg In-Out")) pose.muscles[i] = thighSpread;
            else if (n.EndsWith("Lower Leg Stretch")) pose.muscles[i] = kneeBend;
        }
        var clip = new AnimationClip { name = "Ride" };
        for (int i = 0; i < names.Length; i++)
            clip.SetCurve("", typeof(Animator), names[i], AnimationCurve.Constant(0f, 1f, pose.muscles[i]));
        // Body stays where the idle pose keeps it; the seat offset (UnitArtBuilder) lowers the rider onto the saddle.
        Vector3 t = pose.bodyPosition; Quaternion q = pose.bodyRotation;
        float[] v = { t.x, t.y, t.z, q.x, q.y, q.z, q.w };
        string[] root = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
        for (int i = 0; i < v.Length; i++) clip.SetCurve("", typeof(Animator), root[i], AnimationCurve.Constant(0f, 1f, v[i]));
        handler.Dispose();
        Object.DestroyImmediate(rig);
        return clip;
    }

    private static AnimationClip SaveClip(AnimationClip clip, bool loop)
    {
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        string path = OutDir + "AN_UNIT_" + clip.name + ".anim";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    // Quaternius horse (Generic): Idle/Walk/Run by the unit's Speed, Death. Unit drives it via the "Mount" Animator.
    private static void BuildHorse()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(HorseFile);
        var defs = importer.defaultClipAnimations;
        foreach (var c in defs) c.loopTime = !c.name.EndsWith("Death") && !c.name.EndsWith("Jump");
        importer.clipAnimations = defs;
        importer.SaveAndReimport();
        var clips = AssetDatabase.LoadAllAssetsAtPath(HorseFile).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name.Substring(c.name.IndexOf('|') + 1));

        string path = OutDir + "AC_UNIT_Horse.controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        Locomotion(ac, (clips["Idle"], 0f), (clips["Walk"], 2.5f), (clips["Run"], 5.5f));
        ac.layers[0].stateMachine.AddState("Die").motion = clips["Death"];
        EditorUtility.SetDirty(ac);
    }

    // Catapult clips on the prefab's own parts (Model → Body → ArmPivot, wheels); times in seconds, offsets in metres.
    // The arm rests tilted down to the rear; a positive X turn lifts it over the top and it stops near vertical.
    private static readonly string[] Wheels = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
    public static float ThrowAngle = 114f;

    private static void BuildSiege()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(UnitDir + "PF_UNIT_Siege.prefab");
        if (prefab == null) return;
        float m = 1f / prefab.transform.Find("Model").localScale.x; // metres → Model-local units

        var idle = SaveClip(Clip("Siege_Idle", ("Body/ArmPivot", "x", new[] { 0f, 0f, 1f, 0f })), true);
        // One wheel turn per period; at the wheel radius and unit speed (units.json Siege 2) that is rolling without slip.
        var spin = Wheels.Select(w => ("Body/" + w, "x", new[] { 0f, 0f, 0.6f, 180f, 1.2f, 360f })).ToList();
        spin.Add(("Body", "z", new[] { 0f, 0f, 0.3f, 1.2f, 0.6f, 0f, 0.9f, -1.2f, 1.2f, 0f }));
        spin.Add(("Body", "localPosition.y", new[] { 0f, 0f, 0.3f, 0.025f * m, 0.6f, 0f, 0.9f, 0.025f * m, 1.2f, 0f }));
        var move = SaveClip(Clip("Siege_Move", spin.ToArray()), true);
        // Throw: the cocked arm swings up to the stop bar; the stone leaves (Impact) at the start of the swing.
        var fire = Clip("Siege_Fire",
            ("Body/ArmPivot", "x", new[] { 0f, 0f, 0.25f, ThrowAngle, 0.32f, ThrowAngle - 5f, 0.7f, ThrowAngle, 1.8f, 0f, 2f, 0f }),
            ("Body", "x", new[] { 0f, 0f, 0.25f, -3f, 0.5f, 0f }));
        AnimationUtility.SetAnimationEvents(fire, new[] { new AnimationEvent { functionName = ImpactEvent, time = 0.2f } });
        SaveClip(fire, false);
        var destroyed = SaveClip(Clip("Siege_Destroyed",
            ("Body", "z", new[] { 0f, 0f, 1f, 14f }),
            ("Body", "localPosition.y", new[] { 0f, 0f, 1f, -0.12f * m }),
            ("Body/ArmPivot", "x", new[] { 0f, 0f, 0.6f, 40f }),
            ("Body/Wheel_FL", "z", new[] { 0f, 0f, 1f, -22f })), false);

        var ac = NewUnitController("AC_UNIT_Siege");
        var loco = Locomotion(ac, (idle, 0f), (move, 2f)); // units.json Siege speed 2
        var sm = ac.layers[0].stateMachine;
        var strike = sm.AddState("Strike"); strike.motion = fire;
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        Link(loco, strike, false, ("Strike", null));
        Link(strike, loco, true);
        sm.AddState("Die").motion = destroyed;
        EditorUtility.SetDirty(ac);
    }

    // keys = time/value pairs. A one-letter prop is a local Euler axis; the other two axes are pinned at the rest 0.
    private static AnimationClip Clip(string name, params (string path, string prop, float[] keys)[] curves)
    {
        var clip = new AnimationClip { name = name };
        foreach (var (path, prop, keys) in curves)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i < keys.Length; i += 2) curve.AddKey(keys[i], keys[i + 1]);
            string binding = prop.Length == 1 ? "localEulerAnglesRaw." + prop : prop;
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), binding), curve);
        }
        foreach (var (path, prop, _) in curves)
            foreach (var axis in prop.Length == 1 ? new[] { "x", "y", "z" } : new string[0])
            {
                var b = EditorCurveBinding.FloatCurve(path, typeof(Transform), "localEulerAnglesRaw." + axis);
                if (AnimationUtility.GetEditorCurve(clip, b) == null)
                    AnimationUtility.SetEditorCurve(clip, b, AnimationCurve.Constant(0f, clip.length, 0f));
            }
        return clip;
    }

    private static void Link(AnimatorState from, AnimatorState to, bool exitTime, params (string p, object v)[] conds)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = exitTime;
        t.exitTime = 0.9f;
        t.duration = 0.1f;
        foreach (var (p, v) in conds)
        {
            if (p.EndsWith(">")) t.AddCondition(AnimatorConditionMode.Greater, (float)v, p.TrimEnd('>'));
            else if (p.EndsWith("<")) t.AddCondition(AnimatorConditionMode.Less, (float)v, p.TrimEnd('<'));
            else if (p.EndsWith("=")) t.AddCondition(AnimatorConditionMode.Equals, (int)v, p.TrimEnd('='));
            else if (v == null) t.AddCondition(AnimatorConditionMode.If, 0f, p);
            else t.AddCondition((bool)v ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, p);
        }
    }

    // Humanoid mask: spine, head and arms; root, legs and foot IK stay on the base layer.
    private static AvatarMask BuildUpperMask()
    {
        string path = OutDir + "AM_UNIT_UpperBody.mask";
        AssetDatabase.DeleteAsset(path);
        var mask = new AvatarMask();
        for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
            mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK);
        AssetDatabase.CreateAsset(mask, path);
        return mask;
    }
}
