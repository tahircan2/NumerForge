using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UnitStance;

/// <summary>
/// Per-unit clip recipes (OV-19). Actions come from KayKit Character Animations (authored for props in the hand slot),
/// legs from the Mixamo shield walk/run mocap blended into one "March" at the game's marching speed. IK only where a clip cannot
/// know the prop: long weapons carried upright, the off hand on a two-handed tool, the bow string, the rider's legs.
/// Stance positions are metres in the chest frame of the 1.8 m Polytope rig (x right, y up the spine, z forward, origin
/// between the shoulders); tip = slot +Y (the business end), face = slot +Z (the back of the hand).
/// </summary>
public static class UnitMotion
{
    // ---- grips: weapon-local business end turned onto the slot's +Y, the point the fist closes on -------------------------
    static readonly Quaternion DownToUp = Quaternion.Euler(180f, 0f, 0f);   // Polytope weapons point their business end at -Y
    // The edge faces the back of the hand (slot +Z), as a hammer's face does: it leads every chop and hangs down when carried.
    public static readonly Grip Axe = new Grip { weapon = DownToUp * Quaternion.Euler(0f, 180f, 0f), hold = new Vector3(0f, 0.035f, 0f), scale = 1.35f };
    public static readonly Grip Pike = new Grip { weapon = DownToUp, hold = new Vector3(0f, 0.36f, 0f), scale = 0.8f, curl = new[] { -0.78f, -0.8f, -0.82f, -0.84f, -0.5f } };
    public static readonly Grip Sword = new Grip { weapon = DownToUp, hold = new Vector3(0f, 0.1f, 0f) };
    // Shield handle runs along Y behind the board; the board faces the back of the hand.
    public static readonly Grip Shield = new Grip { hold = new Vector3(0.004f, 0f, -0.012f), curl = new[] { -0.9f, -0.9f, -0.9f, -0.9f, -0.5f } };
    public static readonly Grip Shield06 = new Grip { hold = new Vector3(0.003f, 0f, 0f), curl = Shield.curl };
    // KayKit bows lie in the slot with the limbs along Z; the Polytope bow has its limbs along Y and its string on -X, which
    // must face the archer: a quarter turn about X (Y → Z) puts it there in every KayKit bow pose.
    public static readonly Grip Bow = new Grip { weapon = Quaternion.Euler(90f, 0f, 0f), hold = Vector3.zero, curl = new[] { -0.8f, -0.82f, -0.85f, -0.88f, -0.45f } };
    // Crystal end is weapon +Y; the fist closes a third of the way up from the foot.
    public static readonly Grip Staff = new Grip { scale = 0.85f, hold = new Vector3(0f, -0.2f, 0f) };

    /// <summary>Rig speed of the March clips (m/s at the 1.8 m rig). Units march at 3 m/s; their models are 1.22–1.32× the rig,
    /// so 2.35 lands every unit within ±5% and the runtime rate covers the rest.</summary>
    public const float MarchSpeed = 2.35f;

    static Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    static AnimationClip Mx(string name) => clips[name];
    static AnimationClip KK(string name) => KayKit.Clip(name);

    static Hand Held(Grip g, Func<float, Spec> stance = null) => new Hand { grip = g, stance = stance };
    static Spec K(float x, float y, float z, float tx, float ty, float tz, float fx, float fy, float fz, float w = 1f) =>
        new Spec(new Vector3(x, y, z), new Vector3(tx, ty, tz).normalized, new Vector3(fx, fy, fz).normalized, w);

    /// <summary>Eased key-frame track over normalized time.</summary>
    public static Func<float, Spec> Track(params (float u, Spec s)[] keys) => u =>
    {
        u = Mathf.Clamp01(u);
        int i = 0;
        while (i < keys.Length - 2 && u > keys[i + 1].u) i++;
        float t = Mathf.InverseLerp(keys[i].u, keys[i + 1].u, u);
        return Spec.Lerp(keys[i].s, keys[i + 1].s, t * t * (3f - 2f * t));
    };

    static Func<float, Spec> Hold(Spec s) => u => s;

    /// <summary>A carried weapon rides the body's step: bob twice per stride cycle, tip swaying fore and aft once.</summary>
    static Func<float, Spec> Step(Spec s, float bob, float swing) => u =>
    {
        float a = Mathf.Sin(u * Mathf.PI * 4f), b = Mathf.Sin(u * Mathf.PI * 2f);
        return new Spec(s.pos + new Vector3(0f, bob * a, swing * b * 0.5f), (s.tip + new Vector3(0f, 0f, swing * b)).normalized, s.face, s.w);
    };

    /// <summary>A carried weapon swings with the gait's arm (cos phase: the left arm is back as the left heel strikes).</summary>
    public static Func<float, Spec> Swing(Spec s, float reach, bool left) => u =>
    {
        float c = Mathf.Cos(2f * Mathf.PI * u) * (left ? -1f : 1f);
        return new Spec(s.pos + new Vector3(0f, 0.008f * Mathf.Cos(4f * Mathf.PI * u), reach * c), s.tip, s.face, s.w);
    };

    // Locomotion is procedural (UnitGait): legs, pelvis, spine and free arms; held weapons ride on top through their stances.
    static Take March(string unit, Hand right, Hand left, AnimationClip idle, Gait g) =>
        new Take { name = $"ST_{unit}_March", source = idle, gait = g, loop = true, right = right, left = left };

    static Take Run_(string unit, Hand right, Hand left, AnimationClip idle, Gait g) =>
        new Take { name = $"ST_{unit}_Run", source = idle, gait = g, loop = true, right = right, left = left };

    static Gait With(Gait g, Gait.Arm l, Gait.Arm r, float armSwing = -1f, float wristDown = 0f)
    {
        g.left = l; g.right = r; g.wristDown = wristDown;
        if (armSwing >= 0f) g.armSwing = armSwing;
        return g;
    }

    static Take One(string name, AnimationClip src, bool loop, Hand right, Hand left, float[] impacts = null, float timeScale = 1f) =>
        new Take { name = name, source = src, loop = loop, right = right, left = left, impacts = impacts, timeScale = timeScale };

    static void BakeAll(IEnumerable<Take> takes) { foreach (var t in takes) Bake(t); }

    public static string BakeAll()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        BakeWorker(); BakeSpearman(); BakeArcher(); BakeAdept(); BakeCavalry();
        AssetDatabase.SaveAssets();
        return "all baked";
    }

    // ---- Worker work swings: both hands on the tool, elbows wide, the edge leading the swing ---------------------------------
    // A key is the palm point, the shaft direction (tip) and the swing plane: the edge (face) points along the head's travel,
    // cross(plane normal, tip), so the blade or pick tip always bites forward. Roll tilts the whole plane about the facing
    // direction (a woodcutter's diagonal chop); the sagittal plane is an overhead mining swing.
    static Spec Sw(Vector3 pos, Vector3 tip, float rollDeg = 0f)
    {
        Quaternion q = Quaternion.AngleAxis(-rollDeg, Vector3.forward);
        Vector3 t = (q * tip).normalized;
        Vector3 travel = Vector3.Cross(q * Vector3.right, t).normalized;
        return new Spec(q * pos, t, travel, 1f);
    }

    /// <summary>Repeats a one-swing track <paramref name="swings"/> times per clip.</summary>
    static Func<float, Spec> Repeat(Func<float, Spec> one, int swings) => u => one(Mathf.Repeat(u * swings, 1f));

    // Building: one hand drives the mallet, the other steadies the board.
    static Func<float, Spec> HammerSwing = Track(
        (0.00f, Sw(new Vector3(0.16f, 0.04f, 0.30f), new Vector3(0f, 0.62f, 0.78f))),
        (0.18f, Sw(new Vector3(0.12f, -0.20f, 0.42f), new Vector3(0f, -0.88f, 0.47f))),
        (0.34f, Sw(new Vector3(0.12f, -0.18f, 0.42f), new Vector3(0f, -0.80f, 0.60f))),
        (0.64f, Sw(new Vector3(0.18f, 0.30f, 0.10f), new Vector3(0f, 0.92f, -0.38f))),
        (1.00f, Sw(new Vector3(0.16f, 0.04f, 0.30f), new Vector3(0f, 0.62f, 0.78f))));
    static readonly Spec BoardHand = K(-0.12f, -0.24f, 0.46f, 0.9f, 0f, 0.3f, 0f, 1f, 0f);

    // ---- Worker: axe in the right hand, pack on the back --------------------------------------------------------------------
    public static string BakeWorker()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R() => Held(Axe);
        string u = "Worker";
        BakeAll(new[]
        {
            One("ST_Worker_Idle", KK("Idle_A"), true, R(), null),
            March(u, R(), null, KK("Idle_A"), With(Gait.Walk, Gait.Arm.Swing, Gait.Arm.Swing, 16f, 40f)),
            Run_(u, R(), null, KK("Idle_A"), With(Gait.Run, Gait.Arm.Swing, Gait.Arm.Swing, -1f, 30f)),

            new Take { name = "ST_Worker_Build", source = KK("Hammering"), loop = true, right = Held(Axe, Repeat(HammerSwing, 2)), left = new Hand { grip = new Grip(), stance = Hold(BoardHand), curl = Relaxed }, elbowOut = 0.6f, contacts = Contacts("Hammering"), timeScale = 0.68f, plantSway = 0.02f },
            One("ST_Worker_AttackIdle", KK("Melee_Unarmed_Idle"), true, R(), null),
            One("ST_Worker_Strike", KK("Melee_1H_Attack_Chop"), false, R(), null, StrikeImpact("Melee_1H_Attack_Chop")),
            One("ST_Worker_Hit", KK("Hit_A"), false, R(), null),
            One("ST_Worker_Die", KK("Death_A"), false, R(), null),
        });
        BakeWorkerTools();
        BakeWorkerGather();
        return "worker baked";
    }

    // Keep the source swing synchronized with the spine, knees and weight shift; fit only the off-hand grip.
    public static string BakeWorkerTools()
    {
        foreach(var pair in new[]{("Chop","Chopping"),("Mine","Pickaxing")})
        {
            using var kay=new KayKit();var source=KK(pair.Item2);
            Spec GripPose(Rig rig,float u)
            {
                var pose=new HumanPose();kay.Pose(source,u*source.length,ref pose);
                var slot=kay.Slot(false);var (origin,frame)=Frame(rig);
                var handRotation=slot.rotation*Quaternion.Inverse(Slot(false));
                var palm=rig.Bone(HumanBodyBones.RightHand).position+handRotation*Axe.palm;
                var inverse=Quaternion.Inverse(frame);
                return new Spec(inverse*(palm-origin),inverse*slot.up,inverse*slot.forward);
            }
            void Offhand(Rig rig,float u)
            {
                var main=rig.Bone(HumanBodyBones.RightHand);var other=rig.Bone(HumanBodyBones.LeftHand);
                var (position,rotation)=Place(Axe,false);
                var target=main.TransformPoint(position)+main.rotation*rotation*(new Vector3(0,-.04f,0)*Axe.scale);
                var palm=new Vector3(Axe.palm.x,Axe.palm.y,-Axe.palm.z);
                // Respect the avatar's wrist limits while closing the support hand on the shaft.
                for(int i=0;i<8;i++)
                {
                    var pose=new HumanPose();rig.handler.GetHumanPose(ref pose);rig.handler.SetHumanPose(ref pose);
                    SolveArm(rig,true,target-other.rotation*palm,other.rotation,1);
                }
            }
            bool mine=pair.Item1=="Mine";
            Bake(new Take{name="ST_Worker_"+pair.Item1,source=source,loop=true,
                right=new Hand{grip=Axe,live=GripPose},left=mine?Held(Axe):null,
                post=mine?Offhand:null,tuck=0,contacts=Contacts(pair.Item2),plantSway=0.02f});
        }
        return "worker chop/mine full-body baked";
    }

    // Keep the downloaded full-body harvest, including hips and knees; no tool-hand IK over the bare-handed motion.
    public static AnimationClip BakeWorkerGather()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        var source = Mx("MX_Worker_PullPlant");
        float contact = 0f, lowest = float.MaxValue;
        using (var rig = new Rig())
            for (int i = 0; i < 120; i++)
            {
                source.SampleAnimation(rig.go, source.length * i / 120f);
                float height = (rig.Bone(HumanBodyBones.LeftHand).position.y + rig.Bone(HumanBodyBones.RightHand).position.y) * .5f;
                if (height < lowest) { lowest = height; contact = i / 120f; }
            }
        // A second Get/SetHumanPose bake clamps the mocap's kneeling ankles; copy its Humanoid curves intact.
        var clip = UnityEngine.Object.Instantiate(source);
        clip.name = "ST_Worker_Gather";
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AnimationUtility.SetAnimationEvents(clip, new[] { new AnimationEvent { functionName = UnitAnimatorBuilder.ContactEvent, time = contact * clip.length } });
        string path = UnitStance.OutDir + clip.name + ".anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing == null) { AssetDatabase.CreateAsset(clip, path); return clip; }
        EditorUtility.CopySerialized(clip, existing);
        UnityEngine.Object.DestroyImmediate(clip);
        EditorUtility.SetDirty(existing);
        return existing;
    }

    // ---- Spearman: pike in the right hand, shield on the left ----------------------------------------------------------------
    // Carried upright, butt near the ground beside the right foot, a little forward of the body.
    static readonly Spec PikeUp = K(0.27f, -0.36f, 0.24f, 0.08f, 1f, 0.22f, 1f, 0f, 0.1f);

    public static string BakeSpearman()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R(Func<float, Spec> s = null) => Held(Pike, s);
        Hand L() => Held(Shield);
        string u = "Spearman";
        BakeAll(new[]
        {
            One("ST_Spearman_Idle", KK("Idle_A"), true, R(Hold(PikeUp)), L()),
            March(u, R(Step(PikeUp, 0.012f, 0.06f)), L(), KK("Idle_A"), With(Gait.Walk, Gait.Arm.Carry, Gait.Arm.Keep)),
            Run_(u, R(Step(K(0.26f, -0.34f, 0.24f, 0.1f, 0.8f, 0.6f, 1f, 0f, 0.1f), 0.02f, 0.06f)), L(), KK("Idle_A"), With(Gait.Run, Gait.Arm.Carry, Gait.Arm.Keep)),
            One("ST_Spearman_AttackIdle", KK("Melee_Blocking"), true, R(), L()),
            // the spear lands at full reach, where the thrust stops
            One("ST_Spearman_Strike", KK("Melee_1H_Attack_Stab"), false, R(), L(), Contacts("Melee_1H_Attack_Stab").Take(1).ToArray()),
            One("ST_Spearman_Brace", KK("Melee_Blocking"), true, R(), L()),
            One("ST_Spearman_Hit", KK("Melee_Block_Hit"), false, R(), L()),
            One("ST_Spearman_Die", KK("Death_A"), false, R(), L()),
        });
        return "spearman baked";
    }

    // ---- Archer: bow in the left hand, quiver on the back ---------------------------------------------------------------------
    static readonly Spec BowDown = K(-0.24f, -0.55f, 0.1f, 0.3f, 0f, 1f, 0f, 1f, 0f);
    const string BowPrefab = "Assets/Polytope Studio/Lowpoly_Weapons/Prefabs/PT_Bow_01_a.prefab";

    public static string BakeArcher()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand L() => Held(Bow);
        Hand R() => new Hand { curl = new[] { -0.5f, -0.55f, -0.62f, -0.7f, -0.3f } };   // string hand: hooked fingers
        BowString S(Func<float, float> pull) => new BowString { prefab = BowPrefab, grip = Bow, pull = pull };
        float release = StrikeImpact("Ranged_Bow_Release")[0];
        string u = "Archer";
        BakeAll(new[]
        {
            // at rest the bow hangs at the hip like on the march; the string is only touched while shooting
            One("ST_Archer_Idle", KK("Idle_A"), true, R(), Held(Bow, Hold(BowDown))),
            // walking, the bow hangs upright at the left hip, limbs vertical (KayKit limbs run along the back of the hand)
            March(u, R(), Held(Bow, Swing(BowDown, 0.05f, true)), KK("Idle_A"), With(Gait.Walk, Gait.Arm.Keep, Gait.Arm.Swing, 14f)),
            Run_(u, R(), Held(Bow, Swing(BowDown, 0.09f, true)), KK("Idle_A"), With(Gait.Run, Gait.Arm.Keep, Gait.Arm.Swing, 24f)),
            new Take { name = "ST_Archer_AttackIdle", source = KK("Ranged_Bow_Aiming_Idle"), loop = true, right = R(), left = L(), bow = S(x => 1f) },
            new Take { name = "ST_Archer_Strike", source = KK("Ranged_Bow_Release"), right = R(), left = L(), impacts = new[] { release },
                bow = S(x => x < release ? 1f : 1f - Mathf.InverseLerp(release, release + 0.04f, x)) },
            new Take { name = "ST_Archer_Reload", source = KK("Ranged_Bow_Draw"), right = R(), left = L(), bow = S(x => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.8f, x))) },
            One("ST_Archer_Hit", KK("Hit_A"), false, R(), L()),
            One("ST_Archer_Die", KK("Death_B"), false, R(), L()),
        });
        return "archer baked";
    }

    // ---- Numeric Adept: staff in the right hand ---------------------------------------------------------------------------------
    // Planted like a walking stick beside the right foot, crystal up.
    static readonly Spec StaffUp = K(0.28f, -0.34f, 0.2f, 0.04f, 1f, 0.12f, 1f, 0f, 0.15f);

    public static string BakeAdept()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R(Func<float, Spec> s = null) => Held(Staff, s);
        string u = "NumericAdept";
        BakeAll(new[]
        {
            One("ST_NumericAdept_Idle", KK("Idle_A"), true, R(Hold(StaffUp)), null),
            March(u, R(Step(StaffUp, 0.015f, 0.12f)), null, KK("Idle_A"), With(Gait.Walk, Gait.Arm.Swing, Gait.Arm.Keep)),
            Run_(u, R(Step(K(0.27f, -0.3f, 0.22f, 0.1f, 0.9f, 0.45f, 1f, 0f, 0.15f), 0.02f, 0.1f)), null, KK("Idle_A"), With(Gait.Run, Gait.Arm.Swing, Gait.Arm.Keep)),
            One("ST_NumericAdept_AttackIdle", KK("Idle_B"), true, R(Hold(StaffUp)), null),
            // the bolt leaves as the thrust ends, the arm out (its fastest frame is mid-push)
            One("ST_NumericAdept_Strike", KK("Ranged_Magic_Shoot"), false, R(), null, Contacts("Ranged_Magic_Shoot").Take(1).ToArray()),
            One("ST_NumericAdept_Channel", KK("Ranged_Magic_Raise"), false, R(), null),
            One("ST_NumericAdept_Hit", KK("Hit_A"), false, R(), null),
            One("ST_NumericAdept_Die", KK("Death_A"), false, R(), null),
        });
        return "adept baked";
    }

    // ---- Cavalry rider: sword right, shield left, legs around the horse (CavalryFit) ---------------------------------------------
    public static string BakeCavalry()
    {
        clips = UnitAnimatorBuilder.LoadClips();
        Hand R() => Held(Sword);
        Hand L() => Held(Shield06);
        var prefab = Resources.Load<GameObject>("Units/PF_UNIT_Cavalry");
        float s = prefab.GetComponentsInChildren<Animator>(true).First(a => a.name == "Model").transform.lossyScale.x;
        var horse = CavalryFit.MeasureTemp(UnitArtBuilder.HorseScale);
        var seated = UnitAnimatorBuilder.RideClip(Mx("MX_Common_Idle"), UnitAnimatorBuilder.HipFlex, UnitAnimatorBuilder.ThighSpread, UnitAnimatorBuilder.KneeBend);
        seated.name = "Ride";
        // Legs are solved once on the seated pose; every rider clip keeps them, so the seat never shifts under a swing.
        string[] names = HumanTrait.MuscleName;
        int[] legIdx = Enumerable.Range(0, names.Length).Where(i => names[i].Contains(" Leg ") || names[i].Contains(" Foot ") || names[i].Contains(" Toes ")).ToArray();
        float[] legVal; float worst;
        using (var rig = new Rig())
        {
            seated.SampleAnimation(rig.go, 0f);
            var pose = new HumanPose();
            rig.handler.GetHumanPose(ref pose);
            float drop = CavalryFit.PelvisDrop(rig, "PT_Male_Armor_01_A_legs");
            worst = CavalryFit.SolveLegs(rig, ref pose, horse, s, drop);
            drop = CavalryFit.PelvisDrop(rig, "PT_Male_Armor_01_A_legs");
            worst = CavalryFit.SolveLegs(rig, ref pose, horse, s, drop);
            legVal = legIdx.Select(i => pose.muscles[i]).ToArray();
        }
        Debug.Log($"[UnitMotion] rider legs solved, worst penetration {worst * 100f:F1} cm");
        void Seat(float[] m) { for (int i = 0; i < legIdx.Length; i++) m[legIdx[i]] = legVal[i]; }
        Take Seated(string name, AnimationClip upper, bool loop, float[] impacts = null) => new Take
        {
            name = name, source = seated, arms = upper, spine = true, loop = loop, length = upper.length, muscles = Seat,
            right = R(), left = L(), impacts = impacts,
        };
        // At rest the blade lies back against the right shoulder: compact, readable, never across a neighbour's.
        var shoulder = K(0.2f, -0.24f, 0.22f, 0.12f, 0.8f, -0.58f, 0.85f, 0.25f, 0.45f);
        var ride = Seated("ST_Cavalry_Ride", KK("Idle_B"), true);
        ride.right = Held(Sword, Step(shoulder, 0.008f, 0f));
        BakeAll(new[]
        {
            ride,
            Seated("ST_Cavalry_Strike", KK("Melee_1H_Attack_Slice_Diagonal"), false, StrikeImpact("Melee_1H_Attack_Slice_Diagonal")),
            Seated("ST_Cavalry_Hit", KK("Hit_A"), false),
            Seated("ST_Cavalry_Die", KK("Hit_B"), false),
        });
        return "cavalry baked";
    }

    /// <summary>Tool contacts of a work loop: where the right hand stops after a fast swing down or out (the tool meets the
    /// tree, rock or wall; the hand reaches the bush), at least 0.3 s apart. Backswings, up or back toward the body, and the
    /// swing's fastest frame (still in the air) make no contact.</summary>
    public static float[] Contacts(string kayKitClip)
    {
        var clip = KK(kayKitClip);
        KayKit kay = null;
        using var rig = new Rig();
        const int n = 120;
        var p = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            SamplePose(rig, clip, clip.length * i / n, ref kay);
            p[i] = rig.go.transform.InverseTransformPoint(rig.Bone(HumanBodyBones.RightHand).position);
        }
        kay?.Dispose();
        int W(int i) => ((i % n) + n) % n;   // the loop wraps
        var v = new float[n];                // hand travel into frame i
        for (int i = 0; i < n; i++) v[i] = (p[i] - p[W(i - 1)]).magnitude;
        float max = v.Max(), gap = 0.3f / clip.length;
        var res = new List<float>();
        for (int i = 0; i < n; i++)
        {
            if (v[i] < max * 0.5f || v[i] < v[W(i - 1)] || v[i] < v[W(i + 1)]) continue;
            int a = i, b = i;
            while (v[W(a - 1)] > v[i] * 0.25f && i - a < n / 2) a--;
            while (v[W(b + 1)] > v[i] * 0.25f && b - i < n / 2) b++;
            Vector3 d = p[W(b)] - p[W(a - 1)];
            if (d.z - d.y <= 0f) continue;
            float u = W(b) / (float)n;
            if (!res.Any(x => Mathf.Abs(Mathf.Repeat(x - u + 0.5f, 1f) - 0.5f) < gap)) res.Add(u);
        }
        res.Sort();
        return res.ToArray();
    }

    /// <summary>Impact = the frame the faster hand moves fastest (10–90% of the clip): the blow lands, the string is loosed.</summary>
    public static float[] StrikeImpact(string kayKitClip)
    {
        var clip = KK(kayKitClip);
        KayKit kay = null;
        using var rig = new Rig();
        float best = 0f, bestU = 0.5f;
        Vector3 pr = default, pl = default;
        const int n = 90;
        for (int i = 0; i <= n; i++)
        {
            float u = i / (float)n;
            SamplePose(rig, clip, u * clip.length, ref kay);
            Vector3 r = rig.Bone(HumanBodyBones.RightHand).position, l = rig.Bone(HumanBodyBones.LeftHand).position;
            if (i > 0 && u > 0.1f && u < 0.9f)
            {
                float v = Mathf.Max((r - pr).sqrMagnitude, (l - pl).sqrMagnitude);
                if (v > best) { best = v; bestU = u; }
            }
            pr = r; pl = l;
        }
        kay?.Dispose();
        return new[] { bestU };
    }
}
