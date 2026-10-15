using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnitStance;

/// <summary>
/// OV-02 weapon grips and stances (see UnitStance). Positions are metres in the chest frame of the 1.8 m Polytope rig:
/// x right, y up the spine, z forward, origin between the shoulders; an arm reaches about 0.58 m. Weapon orientation is
/// "tip" (the business end, weapon -Y) and "face" (weapon +Z, canonical).
/// </summary>
public static class UnitMotion
{
    // ---- grips (weapon-local hold point, rotation in the hand, finger curl) -------------------------------------------------
    public static readonly Grip Pike = new Grip { scale = 0.8f, hold = new Vector3(0f, 0.33f, 0f) };
    // Shield handle is vertical (weapon Y) behind the face (z -0.064..0.039); the face looks away from the palm.
    public static readonly Grip Shield = new Grip { rot = Quaternion.Euler(-90f, 0f, 0f), hold = new Vector3(0.004f, 0f, -0.012f), curl = new[] { -0.9f, -0.9f, -0.9f, -0.9f, -0.5f } };

    // Polytope axe head hangs at -Y with its edge on +X; the edge turns away from the knuckles (fingers run -X in the hand).
    public static readonly Grip Axe = new Grip { rot = Quaternion.Euler(0f, 0f, 180f) * Quaternion.Euler(90f, 0f, 0f), hold = new Vector3(0f, 0.02f, 0f) };
    public static readonly Grip Sword = new Grip { hold = new Vector3(0f, 0.08f, 0f) };
    public static readonly Grip Shield06 = new Grip { rot = Quaternion.Euler(-90f, 0f, 0f), hold = new Vector3(0.003f, 0f, 0f), curl = Shield.curl };
    // Crystal end is weapon +Y: canonical tip (-Y) is the crystal; the fist closes a third of the way up from the foot.
    public static readonly Grip Staff = new Grip { scale = 0.85f, rot = Quaternion.Euler(-90f, 0f, 0f), canon = Quaternion.Euler(180f, 0f, 0f), hold = new Vector3(0f, -0.2f, 0f) };
    // Bow limbs run along Y and bulge toward the archer (-X): the riser's back (+X) faces the target, away from the palm.
    public static readonly Grip Bow = new Grip { rot = Quaternion.AngleAxis(120f, new Vector3(1f, 1f, 1f)), canon = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(180f, 0f, 0f), hold = Vector3.zero };
    public static readonly float[] Open = { -0.12f, -0.15f, -0.18f, -0.2f, 0f };

    static Hand Fists(Grip g, Func<float, Spec> s = null, float[] curl = null, Func<Rig, float, Spec> live = null) => new Hand { grip = g, stance = s, curl = curl, live = live };

    // The bow points along the line from the drawing hand to the bow hand (that is where the arrow flies), limbs upright.
    static readonly Func<Rig, float, Spec> AimAlongHands = (rig, u) =>
    {
        var (o, fq) = Frame(rig);
        Vector3 line = rig.Bone(HumanBodyBones.LeftHand).position - rig.Bone(HumanBodyBones.RightHand).position;
        Vector3 face = Quaternion.Inverse(fq) * line;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f || face.magnitude > 1.5f) face = Vector3.forward;
        return new Spec(Vector3.zero, Vector3.up, face.normalized, 1f, true);
    };
    static Hand Free(float[] curl = null) => new Hand { curl = curl ?? Relaxed };

    static Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    static AnimationClip Src(string name) => clips[name];

    // Finger-only bake: the Mixamo arm motion stays, the hands close (weapon hand) or relax (free hand).
    // The source's Impact marker is kept: Unit times host damage from it (a strike without one lands on frame 0).
    static void Fingers(string unit, string mx, Hand r, Hand l, bool? loop = null)
    {
        var impact = ImpactOf(mx);
        Bake($"ST_{unit}_{mx}", Src(mx), r, l, loop ?? UnitAnimatorBuilder.LoopsClip(mx), impact.Length > 0 ? impact : null);
    }

    public static string BakeAll()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        BakeSpearman();
        BakeWorker(); BakeArcher(); BakeAdept(); BakeCavalry();
        AssetDatabase.SaveAssets();
        return "all baked";
    }

    public static string BakeWorker()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        foreach (string mx in new[] { "MX_Common_Idle", "MX_Common_Walk", "MX_Common_Run", "MX_Worker_WalkTool", "MX_Worker_StrikeSide", "MX_Worker_StrikeDown", "MX_Worker_Gather",
            "MX_Shield_Idle", "MX_Common_Hit", "MX_Common_Death1", "MX_Adept_Cast2", "MX_Shield_Block" })
            Fingers("Worker", mx, Fists(Axe), Free());
        return "worker baked";
    }

    public static string BakeArcher()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        // The Mixamo bow clips place both hands; the left hand is only turned so the bow stands upright in the fist
        // (limbs vertical, belly toward the archer), the string hand closes into a hook.
        var upright = Track((0f, new Spec(Vector3.zero, Vector3.up, Vector3.forward, 1f, true)), (1f, new Spec(Vector3.zero, Vector3.up, Vector3.forward, 1f, true)));
        var hook = new[] { -0.55f, -0.6f, -0.7f, -0.75f, -0.35f };
        float release = ImpactOf("MX_Bow_Fire").FirstOrDefault();
        var phase = new Dictionary<string, Func<float, float>>
        {
            ["MX_Bow_Idle"] = u => 0f, ["MX_Bow_Walk"] = u => 0f, ["MX_Bow_Run"] = u => 0f,
            ["MX_Bow_Aim"] = u => 1f,
            ["MX_Bow_Draw"] = u => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.6f, u)),
            ["MX_Bow_Fire"] = u => u < release ? 1f : 1f - Mathf.InverseLerp(release, release + 0.04f, u),   // string snaps home on release
        };
        foreach (var kv in phase)
            Bake($"ST_Archer_{kv.Key}", Src(kv.Key), Free(hook), Fists(Bow, null, null, AimAlongHands), UnitAnimatorBuilder.LoopsClip(kv.Key), kv.Key == "MX_Bow_Fire" ? ImpactOf(kv.Key) : null, null,
                new BowString { prefab = "Assets/Polytope Studio/Lowpoly_Weapons/Prefabs/PT_Bow_01_a.prefab", grip = Bow, pull = kv.Value });
        foreach (string mx in new[] { "MX_Bow_Death", "MX_Common_Hit", "MX_Adept_Cast2", "MX_Shield_Block", "MX_Worker_WalkTool", "MX_Worker_StrikeSide", "MX_Worker_StrikeDown", "MX_Worker_Gather" })
            Fingers("Archer", mx, Free(hook), Fists(Bow));
        return "archer baked";
    }

    // Normalised Impact time already stored on the Mixamo clip by UnitAnimatorBuilder (importer events).
    static float[] ImpactOf(string mx)
    {
        var ev = AnimationUtility.GetAnimationEvents(Src(mx));
        return ev.Where(e => e.functionName == UnitAnimatorBuilder.ImpactEvent).Select(e => e.time / Src(mx).length).ToArray();
    }

    public static string BakeAdept()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R(Func<float, Spec> s) => Fists(Staff, s);
        Hand L() => Free(Open);
        var plant = Track((0f, K(0.27f, -0.40f, 0.20f, 0.04f, 1f, 0.12f)), (1f, K(0.27f, -0.40f, 0.20f, 0.04f, 1f, 0.12f)));
        Bake("ST_NumericAdept_Idle", Src("MX_Common_Idle"), R(Sway(plant, 1, new Vector3(0f, 0.008f, 0f))), L(), true);
        // The empty-handed Mixamo walk swings the free forearm up to the chest on this rig; the tool walk swings it low.
        Bake("ST_NumericAdept_Walk", Src("MX_Worker_WalkTool"), R(Sway(plant, 1, new Vector3(0f, 0.015f, 0.07f), 0.18f)), L(), true);
        var run = Track((0f, K(0.26f, -0.34f, 0.22f, 0.2f, 0.9f, 0.55f)), (1f, K(0.26f, -0.34f, 0.22f, 0.2f, 0.9f, 0.55f)));
        Bake("ST_NumericAdept_Run", Src("MX_Common_Run"), R(Sway(run, 1, new Vector3(0f, 0.025f, 0.05f), 0.15f)), L(), true);
        Bake("ST_NumericAdept_AttackIdle", Src("MX_Common_Idle"), R(Sway(plant, 1, new Vector3(0f, 0.008f, 0f))), L(), true);
        // Cast: crystal lifted overhead, then driven forward at the target; the free hand keeps the clip's casting gesture.
        var cast = Track((0f, K(0.27f, -0.40f, 0.20f, 0.04f, 1f, 0.12f)), (0.3f, K(0.22f, 0.12f, 0.30f, 0.02f, 1f, 0.35f)),
            (0.5f, K(0.22f, -0.08f, 0.46f, 0.02f, 0.45f, 1f)), (0.75f, K(0.22f, -0.08f, 0.46f, 0.02f, 0.45f, 1f)), (1f, K(0.27f, -0.40f, 0.20f, 0.04f, 1f, 0.12f)));
        Bake("ST_NumericAdept_Strike", Src("MX_Adept_Cast1"), R(cast), L(), false, new[] { 0.5f });
        Bake("ST_NumericAdept_Channel", Src("MX_Adept_Cast2"), R(Track((0f, K(0.27f, -0.40f, 0.20f, 0.04f, 1f, 0.12f)), (0.35f, K(0.20f, 0.18f, 0.28f, 0.02f, 1f, 0.2f)), (1f, K(0.20f, 0.18f, 0.28f, 0.02f, 1f, 0.2f)))), L(), false);
        Bake("ST_NumericAdept_Hit", Src("MX_Common_Hit"), R(null), L(), false);
        Bake("ST_NumericAdept_Die", Src("MX_Common_Death2"), R(null), L(), false);
        return "adept baked";
    }

    public static readonly Legs Stirrups = new Legs();

    public static string BakeCavalry()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R(Func<float, Spec> s) => Fists(Sword, s);
        Hand L(Func<float, Spec> s) => Fists(Shield06, s);
        var ride = UnitAnimatorBuilder.RideClip(Src("MX_Common_Idle"), UnitAnimatorBuilder.HipFlex, UnitAnimatorBuilder.ThighSpread, UnitAnimatorBuilder.KneeBend);
        ride.name = "Ride";
        // Blade slanted forward, not upright: a vertical sword towers over the helmet and crosses the next rider's.
        var sword = K(0.27f, -0.28f, 0.28f, 0.2f, 0.8f, 0.6f, 1f, 0f, 0f);
        var guard = K(-0.25f, -0.24f, 0.30f, 0f, -1f, 0f, -0.35f, 0.05f, 0.94f);
        var rideSword = Track((0f, sword), (1f, sword));
        var rideGuard = Track((0f, guard), (1f, guard));
        Bake("ST_Cavalry_Ride", ride, R(Sway(rideSword, 1, new Vector3(0f, 0.01f, 0f))), L(Sway(rideGuard, 1, new Vector3(0f, 0.008f, 0f))), true, null, Stirrups);
        // Slash: raise the blade back over the shoulder, cut across the body to the left front, recover.
        var slash = Track((0f, sword), (0.3f, K(0.34f, 0.05f, 0.05f, 0.5f, 0.9f, -0.35f)), (0.5f, K(0.06f, -0.22f, 0.42f, -0.55f, 0.25f, 0.8f)),
            (0.66f, K(0.06f, -0.22f, 0.42f, -0.55f, 0.25f, 0.8f)), (1f, sword));
        Bake("ST_Cavalry_Strike", Src("MX_Shield_Attack1"), R(slash), L(rideGuard), false, new[] { 0.5f });
        Bake("ST_Cavalry_Hit", Src("MX_Shield_Hit"), R(null), L(null), false);
        Bake("ST_Cavalry_Die", Src("MX_Common_Death2"), R(null), L(null), false);
        return "cavalry baked";
    }

    static readonly Vector3 V = Vector3.up;

    static Vector3 N(float x, float y, float z) => new Vector3(x, y, z).normalized;

    static Spec K(float x, float y, float z, float tx, float ty, float tz, float fx = 1f, float fy = 0f, float fz = 0f, float w = 1f) =>
        new Spec(new Vector3(x, y, z), N(tx, ty, tz), N(fx, fy, fz), w);

    /// <summary>Eased key-frame track over normalized time; a looping track wraps its last key to its first.</summary>
    public static Func<float, Spec> Track(params (float u, Spec s)[] keys) => u =>
    {
        u = Mathf.Clamp01(u);
        int i = 0;
        while (i < keys.Length - 2 && u > keys[i + 1].u) i++;
        float t = Mathf.InverseLerp(keys[i].u, keys[i + 1].u, u);
        return Spec.Lerp(keys[i].s, keys[i + 1].s, t * t * (3f - 2f * t));
    };

    /// <summary>Periodic sway added to a stance: the carried weapon rides the body's step, not a fixed mount.</summary>
    public static Func<float, Spec> Sway(Func<float, Spec> baseTrack, float cycles, Vector3 amplitude, float tipTilt = 0f)
    {
        return u =>
        {
            Spec s = baseTrack(u);
            float a = Mathf.Sin(u * cycles * Mathf.PI * 2f);
            Vector3 tip = (s.tip + new Vector3(0f, 0f, a * tipTilt)).normalized;
            return new Spec(s.pos + amplitude * a, tip, s.face, s.w);
        };
    }

    // ---- Spearman ------------------------------------------------------------------------------------------------------------
    static readonly Spec PikeCarry = K(0.27f, -0.38f, 0.28f, 0.12f, 0.93f, 0.35f);
    static readonly Spec PikeReady = K(0.24f, -0.40f, 0.26f, 0.05f, 0.30f, 0.95f);
    static readonly Spec ShieldGuard = K(-0.25f, -0.26f, 0.30f, 0f, -1f, 0f, -0.35f, 0.05f, 0.94f);

    public static string BakeSpearman()
    {
        var clips = UnitAnimatorBuilder.LoadClips();
        Hand R(Func<float, Spec> s) => new Hand { grip = Pike, stance = s };
        Hand L(Func<float, Spec> s) => new Hand { grip = Shield, stance = s };
        var guard = Track((0f, ShieldGuard), (1f, ShieldGuard));
        var carry = Track((0f, PikeCarry), (1f, PikeCarry));
        var ready = Track((0f, PikeReady), (1f, PikeReady));

        Bake("ST_Spearman_Idle", clips["MX_Shield_Idle"], R(Sway(carry, 1, new Vector3(0f, 0.012f, 0f))), L(Sway(guard, 1, new Vector3(0f, 0.01f, 0f))), true);
        Bake("ST_Spearman_Walk", clips["MX_Shield_Walk"], R(Sway(carry, 1, new Vector3(0f, 0.02f, 0.03f), 0.08f)), L(Sway(guard, 2, new Vector3(0f, 0.015f, 0f))), true);
        Bake("ST_Spearman_Run", clips["MX_Shield_Run"], R(Sway(Track((0f, K(0.26f, -0.38f, 0.24f, 0.12f, 0.70f, 0.70f)), (1f, K(0.26f, -0.38f, 0.24f, 0.12f, 0.70f, 0.70f))), 1, new Vector3(0f, 0.03f, 0.04f), 0.1f)),
            L(Sway(guard, 2, new Vector3(0f, 0.02f, 0f))), true);
        Bake("ST_Spearman_AttackIdle", clips["MX_Shield_Idle"], R(Sway(ready, 1, new Vector3(0f, 0.01f, 0f))), L(Sway(guard, 1, new Vector3(0f, 0.01f, 0f))), true);
        var thrust = Track(
            (0f, PikeReady), (0.28f, K(0.22f, -0.42f, 0.06f, 0.03f, 0.28f, 0.96f)), (0.46f, K(0.21f, -0.30f, 0.38f, 0.02f, 0.14f, 0.99f)),
            (0.62f, K(0.21f, -0.30f, 0.38f, 0.02f, 0.14f, 0.99f)), (1f, PikeReady));
        Bake("ST_Spearman_Strike", clips["MX_Spear_Thrust1"], R(thrust), L(guard), false, new[] { 0.46f });
        Bake("ST_Spearman_Hit", clips["MX_Shield_Hit"], R(null), L(null), false);
        Bake("ST_Spearman_Die", clips["MX_Shield_Death1"], R(null), L(null), false);
        Bake("ST_Spearman_Brace", clips["MX_Shield_Block"], R(Sway(ready, 1, new Vector3(0f, 0.008f, 0f))),
            L(Track((0f, ShieldGuard), (0.2f, K(-0.14f, 0.02f, 0.40f, 0f, -1f, 0.1f, -0.05f, 0.05f, 1f)), (1f, K(-0.14f, 0.02f, 0.40f, 0f, -1f, 0.1f, -0.05f, 0.05f, 1f)))), true);
        AssetDatabase.SaveAssets();
        return "spearman baked";
    }
}
