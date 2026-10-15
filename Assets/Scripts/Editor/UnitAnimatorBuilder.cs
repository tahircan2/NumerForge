using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Unit animation (docs/assets/ART_PIPELINE.md §6; OV-02, OV-19): one Humanoid template controller and one override
/// controller per foot unit, all slots filled with the baked ST_&lt;Unit&gt;_&lt;Slot&gt; clips (UnitMotion).
/// Locomotion blends Idle → March → Run by "Speed" in rig metres/s; thresholds are the clips' no-slide speeds, which every
/// controller also carries as the WalkNatural/RunNatural parameter defaults for the runtime rate (Unit.UpdateAnimationState).
/// Strike clips carry an "Impact" marker; Unit reads it to time host damage (events never fire).
/// Cavalry = AC_UNIT_Rider on AC_UNIT_Horse ("Mount"); Siege = AC_UNIT_Siege with built clips.
/// </summary>
public static class UnitAnimatorBuilder
{
    private const string Mx = "Assets/Art/Source/Mixamo/";
    private const string SampleRig = "Assets/Polytope Studio/Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab";
    private const string OutDir = "Assets/Art/Animation/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx";
    public const string ImpactEvent = "Impact";
    public const string ContactEvent = "Contact";
    private const float RunNatural = 3.77f;   // UnitMotion bakes the Run clips to this no-slide speed

    // Template slot → placeholder clip. Each slot has its own clip: an override controller swaps clips, not states.
    private static readonly (string slot, string clip)[] Template =
    {
        ("Idle", "MX_Common_Idle"), ("Walk", "MX_Common_Walk"), ("Run", "MX_Common_Run"), ("Carry", "MX_Worker_WalkTool"),
        ("Chop", "MX_Worker_StrikeSide"), ("Mine", "MX_Worker_StrikeDown"), ("Gather", "MX_Worker_Gather"), ("Build", "MX_Worker_PickUp"),
        ("AttackIdle", "MX_Shield_Idle"), ("Strike", "MX_Shield_Attack1"), ("Reload", "MX_Bow_Draw"),
        ("Hit", "MX_Common_Hit"), ("Die", "MX_Common_Death1"), ("Channel", "MX_Adept_Cast2"), ("Brace", "MX_Shield_Block"),
    };
    private static readonly string[] Units = { "Worker", "Spearman", "Archer", "NumericAdept" };

    // A slot a unit does not bake falls back along this chain (a Spearman never chops; Reload is the held aim for melee).
    private static readonly Dictionary<string, string[]> Fallback = new()
    {
        ["Walk"] = new[] { "March" }, ["Carry"] = new[] { "March" }, ["Reload"] = new[] { "AttackIdle" }, ["Brace"] = new[] { "AttackIdle" },
        ["Channel"] = new[] { "AttackIdle" }, ["Chop"] = new[] { "AttackIdle" }, ["Mine"] = new[] { "AttackIdle" },
        ["Gather"] = new[] { "AttackIdle" }, ["Build"] = new[] { "AttackIdle" }, ["Hit"] = new[] { "Idle" }, ["Run"] = new[] { "March" },
    };

    internal static bool LoopsClip(string clip) => Loops(clip);

    private static bool Loops(string clip) =>
        !(clip.Contains("Death") || clip.EndsWith("Hit") || clip.Contains("Cast") || clip.Contains("Cheer") || clip.Contains("PickUp")
          || clip.EndsWith("Fire") || clip.EndsWith("Draw") || clip.Contains("Thrust") || clip.Contains("Attack"));

    [MenuItem("Tools/CSE377/Art/Build V3 Animators")]
    public static void Build()
    {
        Directory.CreateDirectory(OutDir);
        ConfigureImports();
        UnitMotion.BakeAll();
        var clips = LoadClips();
        var controller = BuildTemplate(clips);
        foreach (string unit in Units)
        {
            var aoc = new AnimatorOverrideController(controller) { name = "AOC_UNIT_" + unit };
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            aoc.GetOverrides(overrides);
            var swap = new Dictionary<string, AnimationClip>();
            foreach (var (slot, clip) in Template)
            {
                var mine = Baked(clips, unit, slot) ?? throw new FileNotFoundException($"ST_{unit}_{slot}");
                swap[clip] = mine;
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
        Debug.Log("[UnitAnimatorBuilder] Unit animators built.");
    }

    private static AnimationClip Baked(Dictionary<string, AnimationClip> clips, string unit, string slot)
    {
        string s = slot == "Walk" ? "March" : slot;
        if (clips.TryGetValue($"ST_{unit}_{s}", out var c)) return c;
        if (Fallback.TryGetValue(slot, out var chain))
            foreach (var f in chain) if (clips.TryGetValue($"ST_{unit}_{f}", out c)) return c;
        return null;
    }

    /// <summary>Puts each unit's controller on its prefab's Model (parent of the rig) and Mount; root motion off.</summary>
    public static void AssignToPrefabs()
    {
        var map = Units.Select(u => (u, "Model", "AOC_UNIT_" + u + ".overrideController")).Concat(new[]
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

    // Mixamo placeholders only need a name and loop flag now; the shipped clips are baked.
    private static void ConfigureImports()
    {
        foreach (var file in Directory.GetFiles(Mx, "MX_*.fbx"))
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
            string name = Path.GetFileNameWithoutExtension(file);
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            bool dirty = false;
            foreach (var c in clips)
            {
                dirty |= c.name != name || c.loopTime != Loops(name);
                c.name = name;
                c.loopTime = Loops(name);
            }
            if (!dirty) continue;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
    }

    public static Dictionary<string, AnimationClip> LoadClips()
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
        var ac = NewUnitController("AC_UNIT_Humanoid", UnitMotion.MarchSpeed, RunNatural);
        AnimationClip C(string slot) => clips[Template.First(x => x.slot == slot).clip];

        var sm = ac.layers[0].stateMachine;
        var loco = Locomotion(ac, (C("Idle"), 0f), (C("Walk"), UnitMotion.MarchSpeed), (C("Run"), RunNatural));

        var carry = sm.AddState("Carry"); carry.motion = C("Carry");
        carry.speedParameter = "CarryRate"; carry.speedParameterActive = true;
        Link(loco, carry, 0.15f, ("IsCarrying", true), ("Speed>", 0.3f));
        Link(carry, loco, 0.15f, ("IsCarrying", false));
        Link(carry, loco, 0.2f, ("Speed<", 0.3f));

        string[] work = { "Chop", "Mine", "Gather", "Build" }; // WorkerUnit WorkKind order
        for (int i = 0; i < work.Length; i++)
        {
            var s = sm.AddState(work[i]); s.motion = C(work[i]);
            Link(loco, s, 0.25f, ("IsGathering", true), ("WorkKind=", i));
            Link(s, loco, 0.25f, ("IsGathering", false));
        }

        var attackIdle = sm.AddState("AttackIdle"); attackIdle.motion = C("AttackIdle");
        var strike = sm.AddState("Strike"); strike.motion = C("Strike");
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        Link(loco, attackIdle, 0.25f, ("IsAttacking", true));
        Link(attackIdle, loco, 0.25f, ("IsAttacking", false));
        // After each strike the unit recovers (Reload: the bow is drawn again, melee returns to guard), never snaps back.
        var reload = sm.AddState("Reload"); reload.motion = C("Reload");
        reload.speedParameter = "StrikeSpeed"; reload.speedParameterActive = true;
        Link(attackIdle, strike, 0.08f, ("Strike", null));
        Exit(strike, reload, 0.15f);
        Exit(reload, attackIdle, 0.2f);
        Link(reload, strike, 0.1f, ("Strike", null));
        Link(reload, loco, 0.25f, ("IsAttacking", false));
        Link(strike, loco, 0.3f, ("Speed>", 0.6f)); // pushed or ordered away mid-swing: walk, don't finish the swing in place

        var die = sm.AddState("Die"); die.motion = C("Die"); // Unit.Die cross-fades to it by name

        // Upper body over whatever the legs do: Hit and the Adept operation Channel.
        var upper = UpperLayer(ac, BuildUpperMask(), ("Hit", C("Hit"), "Hit"), ("Channel", C("Channel"), "Cast"));
        // Shield wall: the shield stays raised while IsBracing (only Spearman sets it); a hit still plays.
        var empty = ac.layers[1].stateMachine.defaultState;
        var brace = ac.layers[1].stateMachine.AddState("Brace"); brace.motion = C("Brace");
        Link(empty, brace, 0.25f, ("IsBracing", true));
        Link(brace, empty, 0.25f, ("IsBracing", false));
        Link(brace, upper[0], 0.1f, ("Hit", null));
        EditorUtility.SetDirty(ac);
        return ac;
    }

    // Same parameter set on every unit controller, so Unit/WorkerUnit never set a missing parameter.
    private static AnimatorController NewUnitController(string name, float walkNatural, float runNatural)
    {
        string path = OutDir + name + ".controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        foreach (var f in new[] { "Speed", "StrikeSpeed", "LocoRate", "CarryRate", "WalkNatural", "RunNatural" }) ac.AddParameter(f, AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p =>
        {
            if (p.name is "StrikeSpeed" or "LocoRate" or "CarryRate") p.defaultFloat = 1f;
            if (p.name == "WalkNatural") p.defaultFloat = walkNatural;
            if (p.name == "RunNatural") p.defaultFloat = runNatural;
            return p;
        }).ToArray();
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
        loco.speedParameter = "LocoRate"; loco.speedParameterActive = true;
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
            Link(empty, s, 0.08f, (x.trigger, null));
            Exit(s, empty, 0.2f);
            return s;
        }).ToArray();
    }

    // Seated rider: the baked ST_Cavalry_Ride (legs in the stirrups); strike and hit on the upper body, Death on the base layer.
    private static void BuildRider(Dictionary<string, AnimationClip> clips)
    {
        var ac = NewUnitController("AC_UNIT_Rider", 1f, 1f);
        var sm = ac.layers[0].stateMachine;
        var ride = sm.AddState("Ride"); ride.motion = clips["ST_Cavalry_Ride"];
        sm.defaultState = ride;
        sm.AddState("Die").motion = clips["ST_Cavalry_Die"];
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(OutDir + "AM_UNIT_UpperBody.mask");
        var strike = UpperLayer(ac, mask, ("Strike", clips["ST_Cavalry_Strike"], "Strike"), ("Hit", clips["ST_Cavalry_Hit"], "Hit"))[0];
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        EditorUtility.SetDirty(ac);
    }

    // Muscle targets (-1..1) for a seated rider; tuned on preview renders.
    public static float HipFlex = 0.5f, ThighSpread = 1f, KneeBend = -0.5f;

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

    // Quaternius horse (Generic): Idle/Walk/Run by Speed (horse-local metres/s at their no-slide speeds), Death.
    private static void BuildHorse()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(HorseFile);
        var defs = importer.defaultClipAnimations;
        foreach (var c in defs) c.loopTime = !c.name.EndsWith("Death") && !c.name.EndsWith("Jump");
        importer.clipAnimations = defs;
        importer.SaveAndReimport();
        var clips = AssetDatabase.LoadAllAssetsAtPath(HorseFile).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name.Substring(c.name.IndexOf('|') + 1));
        clips["Walk"] = SaveClip(LockHooves(clips["Walk"], "Horse_Walk", out float walk), true);
        clips["Run"] = SaveClip(LockHooves(clips["Run"], "Horse_Run", out float run), true);
        Debug.Log($"[UnitAnimatorBuilder] horse no-slide speeds (horse-local): walk {walk:F2}, run {run:F2}");

        string path = OutDir + "AC_UNIT_Horse.controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        foreach (var f in new[] { "Speed", "LocoRate", "CarryRate", "WalkNatural", "RunNatural" }) ac.AddParameter(f, AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p =>
        {
            if (p.name is "LocoRate" or "CarryRate") p.defaultFloat = 1f;
            if (p.name == "WalkNatural") p.defaultFloat = walk;
            if (p.name == "RunNatural") p.defaultFloat = run;
            return p;
        }).ToArray();
        Locomotion(ac, (clips["Idle"], 0f), (clips["Walk"], walk), (clips["Run"], run));
        ac.layers[0].stateMachine.AddState("Die").motion = clips["Death"];
        EditorUtility.SetDirty(ac);
    }

    /// <summary>
    /// The pack's planted hooves slide back in bursts and rest in between, each at its own pace, so at any playback rate
    /// some hoof skates. Rebakes the loop with every planted hoof moving straight back at one steady speed (the hooves'
    /// mean planted speed, horse-local, returned) and its leg re-solved onto it. Hooves are root-level bones; each leg is a
    /// two-bone chain (UpLeg → LowLeg) whose end sits on its hoof.
    /// </summary>
    private static AnimationClip LockHooves(AnimationClip src, string name, out float speed)
    {
        var horse = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HorseFile));
        var bones = horse.GetComponentsInChildren<Transform>().ToDictionary(t => t.name);
        string[] hooves = { "BackFoot.L", "BackFoot.R", "FrontFoot.L", "FrontFoot.R" };
        int m = Mathf.RoundToInt(src.length * 60f), n = m + 1;   // leg and hoof curves interpolate apart between keys: key densely
        float dt = src.length / m;
        var hoof = hooves.Select(_ => new Vector3[m]).ToArray();
        for (int f = 0; f < m; f++)
        {
            src.SampleAnimation(horse, f * dt);
            for (int h = 0; h < 4; h++) hoof[h][f] = bones[hooves[h]].position;
        }
        var tol = new float[4];
        float back = 0f; int planted = 0;
        for (int h = 0; h < 4; h++)
        {
            float min = hoof[h].Min(p => p.y), max = hoof[h].Max(p => p.y);
            tol[h] = 0.12f * (max - min);   // planted while within the lowest eighth of its lift
            for (int f = 0; f < m; f++)
            {
                Vector3 a = hoof[h][(f + m - 1) % m], b = hoof[h][f];
                if (a.y < min + tol[h] && b.y < min + tol[h]) { back += a.z - b.z; planted++; }
            }
        }
        float v = speed = back / (planted * dt);
        var plan = Enumerable.Range(0, 4).Select(h => UnitStance.Plant(hoof[h], m, dt, v, tol[h])).ToArray();

        var pos = new Vector3[4][]; var up = new Quaternion[4][]; var low = new Quaternion[4][];
        for (int h = 0; h < 4; h++) { pos[h] = new Vector3[n]; up[h] = new Quaternion[n]; low[h] = new Quaternion[n]; }
        for (int f = 0; f < n; f++)
        {
            src.SampleAnimation(horse, (f % m) * dt);
            for (int h = 0; h < 4; h++)
            {
                Transform foot = bones[hooves[h]], upper = bones[hooves[h].Replace("Foot", "UpLeg")], lower = bones[hooves[h].Replace("Foot", "LowLeg")];
                // The leg ends on its hoof (as at rest; the pack's own legs fall up to a hoof's length short in the run).
                // Out of the leg's reach the hoof stays on the leg and slides a little.
                Transform end = bones[lower.name + "_end"];
                UnitStance.TwoBone(upper, lower, end, plan[h][f % m], 1f, horse.transform.forward);
                foot.position = end.position;
                pos[h][f] = foot.localPosition;
                up[h][f] = f > 0 && Quaternion.Dot(upper.localRotation, up[h][f - 1]) < 0f ? Negate(upper.localRotation) : upper.localRotation;
                low[h][f] = f > 0 && Quaternion.Dot(lower.localRotation, low[h][f - 1]) < 0f ? Negate(lower.localRotation) : lower.localRotation;
            }
        }

        var clip = Object.Instantiate(src);
        clip.name = name;
        void Set(string bone, string prop, System.Func<int, float> v) => AnimationUtility.SetEditorCurve(clip,
            EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(bones[bone], horse.transform), typeof(Transform), prop),
            UnitStance.Sampled(src.length, n, v, true));
        for (int h = 0; h < 4; h++)
        {
            int k = h;
            for (int c = 0; c < 3; c++) { int i = c; Set(hooves[k], "m_LocalPosition." + "xyz"[i], f => pos[k][f][i]); }
            for (int c = 0; c < 4; c++)
            {
                int i = c;
                Set(hooves[k].Replace("Foot", "UpLeg"), "m_LocalRotation." + "xyzw"[i], f => up[k][f][i]);
                Set(hooves[k].Replace("Foot", "LowLeg"), "m_LocalRotation." + "xyzw"[i], f => low[k][f][i]);
            }
        }
        Object.DestroyImmediate(horse);
        return clip;
    }

    private static Quaternion Negate(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, -q.w);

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

        // Speed is in Model-local units: the move clip rolls without slip at 2 m/s of the unit, i.e. 2·m Model units.
        var ac = NewUnitController("AC_UNIT_Siege", 2f * m, 2f * m);
        var loco = Locomotion(ac, (idle, 0f), (move, 2f * m));
        var sm = ac.layers[0].stateMachine;
        var strike = sm.AddState("Strike"); strike.motion = fire;
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        Link(loco, strike, 0.1f, ("Strike", null));
        Exit(strike, loco, 0.2f);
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

    /// <summary>Conditional transition, cross-faded over <paramref name="seconds"/>.</summary>
    private static void Link(AnimatorState from, AnimatorState to, float seconds, params (string p, object v)[] conds)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.hasFixedDuration = true;
        t.duration = seconds;
        t.interruptionSource = TransitionInterruptionSource.Destination;
        foreach (var (p, v) in conds)
        {
            if (p.EndsWith(">")) t.AddCondition(AnimatorConditionMode.Greater, (float)v, p.TrimEnd('>'));
            else if (p.EndsWith("<")) t.AddCondition(AnimatorConditionMode.Less, (float)v, p.TrimEnd('<'));
            else if (p.EndsWith("=")) t.AddCondition(AnimatorConditionMode.Equals, (int)v, p.TrimEnd('='));
            else if (v == null) t.AddCondition(AnimatorConditionMode.If, 0f, p);
            else t.AddCondition((bool)v ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, p);
        }
    }

    /// <summary>When the clip ends, cross-fade out so the blend finishes exactly at its last frame.</summary>
    private static void Exit(AnimatorState from, AnimatorState to, float seconds)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true;
        t.hasFixedDuration = true;
        t.duration = seconds;
        float len = from.motion is AnimationClip c && c.length > 0f ? c.length : 1f;
        t.exitTime = Mathf.Clamp01(1f - seconds / len);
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
