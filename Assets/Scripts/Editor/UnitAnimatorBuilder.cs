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
/// </summary>
public static class UnitAnimatorBuilder
{
    private const string AnimSrc = "Assets/Art/Source/KayKit_CharacterAnimations/Animations/Rig_Medium_";
    private const string SampleRig = "Assets/Art/Source/KayKit_Adventurers/Characters/Rogue.fbx";
    private const string OutDir = "Assets/Art/Animation/";
    private const string UnitDir = "Assets/Art/Resources/Units/";
    public const string ImpactEvent = "Impact";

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
        ["Cavalry"] = new() { ["Walk"] = "Running_A", ["Strike"] = "Melee_1H_Attack_Slice_Diagonal" },
        ["NumericAdept"] = new() { ["AttackIdle"] = "Idle_B", ["Strike"] = "Ranged_Magic_Shoot" },
    };

    private static readonly string[] Files = { "General", "MovementBasic", "CombatMelee", "CombatRanged", "Tools" };
    private static readonly HashSet<string> OneShot = new() { "Hit_A", "Death_A", "Melee_Block_Hit", "Ranged_Magic_Spellcasting_Long" };

    [MenuItem("Tools/CSE377/Art/Build V3 Animators")]
    public static void Build()
    {
        Directory.CreateDirectory(OutDir);
        var strikes = new HashSet<string>(Overrides.Values.Select(o => o.TryGetValue("Strike", out var s) ? s : "Melee_1H_Attack_Chop"));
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
        AssetDatabase.SaveAssets();
        AssignToPrefabs();
        Debug.Log("[UnitAnimatorBuilder] V3 animators built.");
    }

    /// <summary>Puts each unit's override controller on its prefab's Model (parent of Rig_Medium); root motion off.</summary>
    public static void AssignToPrefabs()
    {
        foreach (var unit in Overrides.Keys)
        {
            var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(OutDir + "AOC_UNIT_" + unit + ".overrideController");
            string path = UnitDir + "PF_UNIT_" + unit + ".prefab";
            if (aoc == null || !File.Exists(path)) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            var model = root.transform.Find("Model").gameObject;
            if (!model.TryGetComponent(out Animator animator)) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = aoc;
            animator.applyRootMotion = false;
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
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
        string path = OutDir + "AC_UNIT_Humanoid.controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("StrikeSpeed", AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p => { if (p.name == "StrikeSpeed") p.defaultFloat = 1f; return p; }).ToArray();
        foreach (var b in new[] { "IsAttacking", "IsGathering", "IsCarrying" }) ac.AddParameter(b, AnimatorControllerParameterType.Bool);
        ac.AddParameter("WorkKind", AnimatorControllerParameterType.Int);
        foreach (var t in new[] { "Strike", "Hit", "Cast" }) ac.AddParameter(t, AnimatorControllerParameterType.Trigger);
        AnimationClip C(string slot) => clips[Template.First(x => x.slot == slot).clip];

        var sm = ac.layers[0].stateMachine;
        var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(C("Idle"), 0f);
        tree.AddChild(C("Walk"), 3f);    // units.json speeds: 3 m/s foot units walk,
        tree.AddChild(C("Run"), 5.5f);   // 5.5 m/s cavalry runs
        sm.defaultState = loco;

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
        ac.AddLayer("Upper");
        var layers = ac.layers;
        layers[1].defaultWeight = 1f;
        layers[1].avatarMask = BuildUpperMask();
        ac.layers = layers;
        var upper = layers[1].stateMachine;
        var empty = upper.AddState("Empty");
        upper.defaultState = empty;
        foreach (var (slot, trigger) in new[] { ("Hit", "Hit"), ("Channel", "Cast") })
        {
            var s = upper.AddState(slot); s.motion = C(slot);
            Link(empty, s, false, (trigger, null));
            Link(s, empty, true);
        }
        EditorUtility.SetDirty(ac);
        return ac;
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
