using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// V3 unit animation (docs/assets/ART_PIPELINE.md §6): one template controller from KayKit Character Animations
/// (Rig_Medium, Generic) and one override controller per humanoid unit, assigned on each PF_UNIT_ Model Animator.
/// Strike clips get an "Impact" marker at peak hand speed; Unit reads it to time host damage (events never fire).
/// V4: Cavalry = AC_UNIT_Rider (seated Knight) on AC_UNIT_Horse ("Mount"); Siege = AC_UNIT_Siege with built clips.
/// </summary>
public static class UnitAnimatorBuilder
{
    private const string AnimSrc = "Assets/Art/Source/KayKit_CharacterAnimations/Animations/Rig_Medium_";
    private const string SampleRig = "Assets/Art/Source/KayKit_Adventurers/Characters/Rogue.fbx";
    private const string OutDir = "Assets/Art/Animation/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    private const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx";
    public const string ImpactEvent = "Impact";
    private const string RiderStrike = "Melee_1H_Attack_Slice_Diagonal";

    // Template slot → Worker clip; the template plays these, overrides swap them per unit.
    private static readonly (string slot, string clip)[] Template =
    {
        ("Idle", "Idle_A"), ("Walk", "Walking_A"), ("Run", "Running_A"), ("Carry", "Walking_C"),
        ("Chop", "Chopping"), ("Mine", "Pickaxing"), ("Gather", "Interact"), ("Build", "Hammering"),
        ("AttackIdle", "Melee_Unarmed_Idle"), ("Strike", "Melee_1H_Attack_Chop"),
        ("Hit", "Hit_A"), ("Die", "Death_A"), ("Channel", "Ranged_Magic_Spellcasting_Long"),
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Overrides = new()
    {
        ["Worker"] = new(),
        ["Spearman"] = new() { ["AttackIdle"] = "Melee_Blocking", ["Strike"] = "Melee_1H_Attack_Stab", ["Hit"] = "Melee_Block_Hit" },
        ["Archer"] = new() { ["Idle"] = "Ranged_Bow_Idle", ["AttackIdle"] = "Ranged_Bow_Aiming_Idle", ["Strike"] = "Ranged_Bow_Release" },
        ["NumericAdept"] = new() { ["AttackIdle"] = "Idle_B", ["Strike"] = "Ranged_Magic_Shoot" },
    };

    private static readonly string[] Files = { "General", "MovementBasic", "CombatMelee", "CombatRanged", "Tools", "Simulation" };
    private static readonly HashSet<string> OneShot = new() { "Hit_A", "Death_A", "Melee_Block_Hit", "Ranged_Magic_Spellcasting_Long" };

    [MenuItem("Tools/CSE377/Art/Build V3 Animators")]
    public static void Build()
    {
        Directory.CreateDirectory(OutDir);
        var strikes = new HashSet<string>(Overrides.Values.Select(o => o.TryGetValue("Strike", out var s) ? s : "Melee_1H_Attack_Chop")) { RiderStrike };
        ConfigureImports(strikes);

        var clips = LoadClips();
        var controller = BuildTemplate(clips);
        foreach (var unit in Overrides)
        {
            var aoc = new AnimatorOverrideController(controller) { name = "AOC_UNIT_" + unit.Key };
            foreach (var (slot, clip) in Template)
                if (unit.Value.TryGetValue(slot, out var swap)) aoc[clips[clip]] = clips[swap];
            string path = OutDir + aoc.name + ".overrideController";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(aoc, path);
        }
        BuildRider(clips);
        BuildHorse();
        BuildSiege();
        AssetDatabase.SaveAssets();
        AssignToPrefabs();
        Debug.Log("[UnitAnimatorBuilder] V3/V4 animators built.");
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
        foreach (var file in Files)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(AnimSrc + file + ".fbx");
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = !OneShot.Contains(c.name) && !strikes.Contains(c.name) && !c.name.StartsWith("Death");
                c.events = impact.TryGetValue(c.name, out float t)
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
        Transform hand = rig.GetComponentsInChildren<Transform>().First(t => t.name == "handslot.r");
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

    private static Dictionary<string, AnimationClip> LoadClips()
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var file in Files)
            foreach (var c in AssetDatabase.LoadAllAssetsAtPath(AnimSrc + file + ".fbx").OfType<AnimationClip>())
                if (!c.name.StartsWith("__")) clips[c.name] = c;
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
        Link(attackIdle, strike, false, ("Strike", null));
        Link(strike, attackIdle, true);

        var die = sm.AddState("Die"); die.motion = C("Die"); // Unit.Die plays it by name

        // Upper body over whatever the legs do: Hit (Spearman: Block) and the Adept operation Channel.
        var upper = UpperLayer(ac, BuildUpperMask(), ("Hit", C("Hit"), "Hit"), ("Channel", C("Channel"), "Cast"));
        // Shield wall: the shield stays raised while IsBracing (only Spearman sets it); a hit still plays the block.
        var empty = ac.layers[1].stateMachine.defaultState;
        var brace = ac.layers[1].stateMachine.AddState("Brace"); brace.motion = clips["Melee_Blocking"];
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

    // KayKit has no riding clip: the seat is Sit_Chair_Idle with the thighs spread over the horse. Sword strike and
    // hit play on the upper body; Death on the base layer.
    private static void BuildRider(Dictionary<string, AnimationClip> clips)
    {
        var ac = NewUnitController("AC_UNIT_Rider");
        var sm = ac.layers[0].stateMachine;
        var ride = sm.AddState("Ride"); ride.motion = BuildRideClip(clips["Sit_Chair_Idle"]);
        sm.defaultState = ride;
        sm.AddState("Die").motion = clips["Death_A"];
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(OutDir + "AM_UNIT_UpperBody.mask");
        var strike = UpperLayer(ac, mask, ("Strike", clips[RiderStrike], "Strike"), ("Hit", clips["Hit_A"], "Hit"))[0];
        strike.speedParameter = "StrikeSpeed"; strike.speedParameterActive = true;
        EditorUtility.SetDirty(ac);
    }

    private const float ThighSpread = 28f, ThighDrop = 30f;

    private static AnimationClip BuildRideClip(AnimationClip sit)
    {
        var rig = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SampleRig));
        sit.SampleAnimation(rig, 0f);
        foreach (var leg in rig.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("upperleg.")))
        {
            leg.RotateAround(leg.position, Vector3.up, Mathf.Sign(leg.position.x) * ThighSpread);
            leg.RotateAround(leg.position, Vector3.right, ThighDrop);
        }
        var clip = new AnimationClip { name = "Ride" };
        foreach (var t in rig.transform.Find("Rig_Medium").GetComponentsInChildren<Transform>())
        {
            string path = AnimationUtility.CalculateTransformPath(t, rig.transform);
            Vector3 p = t.localPosition; Quaternion q = t.localRotation;
            float[] v = { p.x, p.y, p.z, q.x, q.y, q.z, q.w };
            string[] props = { "localPosition.x", "localPosition.y", "localPosition.z", "localRotation.x", "localRotation.y", "localRotation.z", "localRotation.w" };
            for (int i = 0; i < v.Length; i++) clip.SetCurve(path, typeof(Transform), props[i], AnimationCurve.Constant(0f, 1f, v[i]));
        }
        Object.DestroyImmediate(rig);
        return SaveClip(clip, true);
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

    // Catapult clips on the prefab's own parts (Model → Body → ArmPivot); times in seconds, offsets in metres.
    private static void BuildSiege()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(UnitDir + "PF_UNIT_Siege.prefab");
        if (prefab == null) return;
        float m = 1f / prefab.transform.Find("Model").localScale.x; // metres → Model-local units

        var idle = SaveClip(Clip("Siege_Idle", ("Body/ArmPivot", "x", new[] { 0f, 0f, 1f, 0f })), true);
        var move = SaveClip(Clip("Siege_Move",
            ("Body", "z", new[] { 0f, 0f, 0.3f, 1.5f, 0.6f, 0f, 0.9f, -1.5f, 1.2f, 0f }),
            ("Body", "localPosition.y", new[] { 0f, 0f, 0.3f, 0.03f * m, 0.6f, 0f, 0.9f, 0.03f * m, 1.2f, 0f })), true);
        // Throw: the cocked arm swings up past vertical; the stone leaves (Impact) near the top of the swing.
        var fire = Clip("Siege_Fire",
            ("Body/ArmPivot", "x", new[] { 0f, 0f, 0.25f, 105f, 0.7f, 105f, 1.8f, 0f, 2f, 0f }),
            ("Body", "x", new[] { 0f, 0f, 0.25f, -4f, 0.5f, 0f }));
        AnimationUtility.SetAnimationEvents(fire, new[] { new AnimationEvent { functionName = ImpactEvent, time = 0.2f } });
        SaveClip(fire, false);
        var destroyed = SaveClip(Clip("Siege_Destroyed",
            ("Body", "z", new[] { 0f, 0f, 1f, 30f }),
            ("Body", "localPosition.y", new[] { 0f, 0f, 1f, -0.35f * m }),
            ("Body/ArmPivot", "x", new[] { 0f, 0f, 0.6f, 60f })), false);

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

    // Generic mask: spine and everything under it; legs and hips stay on the base layer.
    private static AvatarMask BuildUpperMask()
    {
        string path = OutDir + "AM_UNIT_UpperBody.mask";
        AssetDatabase.DeleteAsset(path);
        var rig = AssetDatabase.LoadAssetAtPath<GameObject>(SampleRig);
        var mask = new AvatarMask();
        mask.AddTransformPath(rig.transform, true);
        for (int i = 0; i < mask.transformCount; i++) mask.SetTransformActive(i, mask.GetTransformPath(i).Contains("/spine"));
        AssetDatabase.CreateAsset(mask, path);
        return mask;
    }
}
