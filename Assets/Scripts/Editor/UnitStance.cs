using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// OV-02 weapon-aware animation baking. A Mixamo clip animates a hand that holds a different prop (sword, two-hand spear),
/// so on a Polytope unit the weapon drifts or floats. Here the weapon, not the hand, is the thing that is animated:
/// a stance gives the weapon's pose in a chest-relative frame (grip point + orientation, key-framed), the hand pose follows
/// from the weapon's measured grip (hand-local palm point + rotation), two-bone IK moves the arm there, and the result is
/// written back as a Humanoid muscle clip with fingers closed around the shaft. Legs, spine and head stay exactly as in the
/// Mixamo clip. Every baked frame is read back through the avatar's muscle limits and the weapon-to-palm error is reported.
/// </summary>
public static class UnitStance
{
    public const string RigPath = "Assets/Polytope Studio/Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab";
    public const string OutDir = "Assets/Art/Animation/Baked/";
    public const float Fps = 30f;

    // Hand bone local axes (measured, UnitPoseProbe): fingers run along -X, the palm faces -Y, Z crosses the palm from thumb
    // side (right hand -Z) to little-finger side. A closed fist around a shaft therefore holds it along Z, under the knuckles.
    public static Vector3 Palm = new Vector3(-0.06f, -0.045f, 0.02f);   // right hand; the left hand mirrors Z

    /// <summary>Where a weapon sits in the hand: rotation of the weapon in the hand, the shaft point (weapon-local Y) held, finger curls.</summary>
    public sealed class Grip
    {
        public Quaternion rot = Quaternion.Euler(90f, 0f, 0f);   // weapon -Y (business end) → hand -Z
        public Quaternion canon = Quaternion.identity;           // weapon local → canonical (-Y = business end, +Z = face)
        public Vector3 palm = Palm;
        public Vector3 hold;                                     // weapon-local point the fist closes on (shaft centre)
        public float scale = 1f;
        public float[] curl = Fist;                              // index, middle, ring, little, thumb (Stretched muscle, -1 = curled)
    }

    public static readonly float[] Fist = { -0.95f, -0.95f, -0.95f, -0.95f, -0.6f };
    public static readonly float[] Relaxed = { -0.45f, -0.5f, -0.55f, -0.6f, -0.2f };

    public readonly struct Spec
    {
        public readonly Vector3 pos, tip, face;
        public readonly float w;   // 0 = leave the clip's own arm, 1 = weapon pose
        public readonly bool rotOnly;   // keep the clip's hand position, only turn the hand so the weapon points as specified
        public Spec(Vector3 pos, Vector3 tip, Vector3 face, float w = 1f, bool rotOnly = false) { this.pos = pos; this.tip = tip; this.face = face; this.w = w; this.rotOnly = rotOnly; }
        public static Spec Lerp(Spec a, Spec b, float t) => new Spec(Vector3.Lerp(a.pos, b.pos, t),
            Vector3.Slerp(a.tip, b.tip, t), Vector3.Slerp(a.face, b.face, t), Mathf.Lerp(a.w, b.w, t), a.rotOnly);
    }

    public sealed class Rig : IDisposable
    {
        public readonly GameObject go; public readonly Animator animator; public readonly HumanPoseHandler handler;
        public Rig()
        {
            go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RigPath));
            go.hideFlags = HideFlags.HideAndDontSave;
            animator = go.GetComponent<Animator>();
            handler = new HumanPoseHandler(animator.avatar, go.transform);
        }
        public Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);
        public void Dispose() { handler.Dispose(); UnityEngine.Object.DestroyImmediate(go); }
    }

    /// <summary>Chest frame: origin between the shoulders, x to the character's right, y along the spine, z forward.</summary>
    public static (Vector3 o, Quaternion q) Frame(Rig r)
    {
        Vector3 rs = r.Bone(HumanBodyBones.RightUpperArm).position, ls = r.Bone(HumanBodyBones.LeftUpperArm).position;
        Vector3 right = (rs - ls).normalized;
        Vector3 up = r.Bone(HumanBodyBones.Head).position - r.Bone(HumanBodyBones.Hips).position;
        up = (up - Vector3.Dot(up, right) * right).normalized;
        return ((rs + ls) * 0.5f, Quaternion.LookRotation(Vector3.Cross(right, up), up));
    }

    static Quaternion Mirror(Quaternion q) => new Quaternion(-q.x, -q.y, q.z, q.w);   // reflection across the XY plane

    public static Vector3 MirrorX(Vector3 v) => new Vector3(-v.x, v.y, v.z);

    /// <summary>Weapon pose in the hand bone's local space (position, rotation); unit scale is the weapon's own scale.</summary>
    public static (Vector3 pos, Quaternion rot) Place(Grip g, bool left)
    {
        var (palm, rot) = Side(g, left);
        return (palm - rot * (g.hold * g.scale), rot);
    }

    /// <summary>Hand-local palm point and weapon rotation for the given side.</summary>
    static (Vector3 palm, Quaternion rot) Side(Grip g, bool left) =>
        left ? (new Vector3(g.palm.x, g.palm.y, -g.palm.z), Mirror(g.rot)) : (g.palm, g.rot);

    // ---- arm solve -------------------------------------------------------------------------------------------------------
    /// <summary>Weapon-grip point and hand rotation that realise the spec on the current pose.</summary>
    public static (Vector3 grip, Quaternion hand) Target(Rig r, Grip g, bool left, Spec s)
    {
        var (o, fq) = Frame(r);
        var (palm, gripRot) = Side(g, left);
        Vector3 tip = fq * s.tip, face = fq * s.face;
        face = (face - Vector3.Dot(face, tip) * tip).normalized;
        // Canonical axes: -Y = business end, +Z = face.
        Quaternion weaponWorld = Quaternion.LookRotation(face, -tip) * g.canon;
        return (o + fq * s.pos, weaponWorld * Quaternion.Inverse(gripRot));
    }

    public static void Solve(Rig r, Grip g, bool left, Spec s, Vector3 elbowPole)
    {
        if (s.w <= 0.0001f) return;
        var (_, fq) = Frame(r);
        Transform upper = r.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform lower = r.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform hand = r.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        var (gripWorld, handRot) = Target(r, g, left, s);
        if (s.rotOnly) { hand.rotation = Quaternion.Slerp(hand.rotation, handRot, s.w); return; }
        Vector3 handPos = gripWorld - handRot * Side(g, left).palm;

        Vector3 S = upper.position, E = lower.position, W = hand.position;
        float l1 = (E - S).magnitude, l2 = (W - E).magnitude;
        Vector3 toT = handPos - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, (l1 + l2) * 0.999f);
        Vector3 dir = toT.normalized;
        Vector3 pole = fq * elbowPole;
        pole = (pole - Vector3.Dot(pole, dir) * dir).normalized;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 E2 = S + dir * a + pole * h;

        Quaternion ru = upper.rotation, rl = lower.rotation;
        upper.rotation = Quaternion.Slerp(ru, Quaternion.FromToRotation(E - S, E2 - S) * ru, s.w);
        // the lower arm hangs off the moved upper arm: measure it again after the upper arm turned
        Vector3 Eb = lower.position, Wb = hand.position;
        lower.rotation = Quaternion.Slerp(rl, Quaternion.FromToRotation(Wb - Eb, handPos - Eb) * lower.rotation, s.w);
        hand.rotation = Quaternion.Slerp(hand.rotation, handRot, s.w);
    }

    /// <summary>Feet placed relative to the hips (rig axes: x right, y up, z forward): a rider's feet in the stirrups.</summary>
    public sealed class Legs { public Vector3 foot = new Vector3(0.30f, -0.80f, 0.06f); public Vector3 kneePole = new Vector3(0.35f, 0.1f, 1f); }

    public static void SolveLegs(Rig r, Legs l)
    {
        Vector3 hips = r.Bone(HumanBodyBones.Hips).position;
        foreach (bool left in new[] { false, true })
        {
            Transform up = r.Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg), lo = r.Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg), ft = r.Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Vector3 off = left ? new Vector3(-l.foot.x, l.foot.y, l.foot.z) : l.foot;
            Vector3 pole = left ? new Vector3(-l.kneePole.x, l.kneePole.y, l.kneePole.z) : l.kneePole;
            Quaternion footRot = ft.rotation;
            Vector3 S = up.position, K = lo.position, A = ft.position;
            Vector3 target = hips + off;
            float l1 = (K - S).magnitude, l2 = (A - K).magnitude, d = Mathf.Clamp((target - S).magnitude, 0.05f, (l1 + l2) * 0.999f);
            Vector3 dir = (target - S).normalized; pole = (pole - Vector3.Dot(pole, dir) * dir).normalized;
            float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d), h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
            Vector3 K2 = S + dir * a + pole * h;
            up.rotation = Quaternion.FromToRotation(K - S, K2 - S) * up.rotation;
            lo.rotation = Quaternion.FromToRotation(ft.position - lo.position, target - lo.position) * lo.rotation;
            ft.rotation = footRot;
        }
    }

    /// <summary>A bow whose rigged string is pulled to the drawing hand: the string bone follows the hand once it is behind the nock.</summary>
    public sealed class BowString
    {
        public string prefab; public Grip grip; public Vector3 pinch = new Vector3(-0.10f, -0.03f, 0f);   // right-hand-local point the string rests on
        public Func<float, float> pull = u => 1f;   // 0 = string at rest, 1 = on the hand (per clip phase)
        internal Transform bone, parent, bow; internal Vector3 restLocal; internal string path; internal float maxW, maxBehind, lat;
        internal AnimationCurve[] curves = { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };

        internal void Attach(Rig r)
        {
            var go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), r.Bone(HumanBodyBones.LeftHand), false);
            go.name = System.IO.Path.GetFileNameWithoutExtension(prefab);
            var (pos, rot) = Place(grip, true);
            go.transform.localRotation = rot; go.transform.localScale = Vector3.one * grip.scale; go.transform.localPosition = pos;
            bow = go.transform;
            bone = go.GetComponentsInChildren<Transform>().First(t => t.name.EndsWith("_string") && t.childCount == 0 && t.name.Contains("bow_01"));
            parent = bone.parent; restLocal = bone.localPosition;
            path = AnimationUtility.CalculateTransformPath(bone, r.go.transform);
        }

        internal void Key(Rig r, float t, float u)
        {
            Transform hand = r.Bone(HumanBodyBones.RightHand);
            Vector3 rest = parent.TransformPoint(restLocal), target = hand.TransformPoint(pinch);
            Vector3 toward = -bow.right, d = target - rest;
            float behind = Vector3.Dot(d, toward), lateral = (d - toward * behind).magnitude;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.18f, behind)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.7f, lateral))) * pull(u);
            Vector3 local = parent.InverseTransformPoint(Vector3.Lerp(rest, target, w));
            if (w > maxW) maxW = w; if (Mathf.Abs(behind) > Mathf.Abs(maxBehind)) { maxBehind = behind; lat = lateral; }
            for (int i = 0; i < 3; i++) curves[i].AddKey(new Keyframe(t, local[i]));
        }
    }

    // ---- bake ------------------------------------------------------------------------------------------------------------
    public sealed class Hand { public Grip grip; public Func<float, Spec> stance; public Func<Rig, float, Spec> live;   // live: spec from the current pose (e.g. aim along the hands)
         public float[] curl; public Func<float, float> grab; }

    /// <summary>Samples <paramref name="source"/> at 30 fps, replaces the arms by the weapon stances, closes the fingers and writes the muscle clip.</summary>
    public static AnimationClip Bake(string name, AnimationClip source, Hand right, Hand left, bool loop, float[] impactTimes = null, Legs legs = null, BowString bowString = null)
    {
        Directory.CreateDirectory(OutDir);
        var muscleNames = HumanTrait.MuscleName;
        int n = Mathf.Max(2, Mathf.RoundToInt(source.length * Fps) + 1);
        var curves = new AnimationCurve[muscleNames.Length];
        for (int i = 0; i < curves.Length; i++) curves[i] = new AnimationCurve();
        var root = new AnimationCurve[7];
        for (int i = 0; i < 7; i++) root[i] = new AnimationCurve();
        var poleR = new Vector3(0.55f, -0.8f, -0.3f); var poleL = new Vector3(-0.55f, -0.8f, -0.3f);
        var fingerIdx = FingerMuscles(muscleNames);
        float maxErr = 0f; string worst = "-";
        Quaternion prevQ = Quaternion.identity;

        using (var rig = new Rig())
        {
            bowString?.Attach(rig);
            for (int f = 0; f < n; f++)
            {
                float t = Mathf.Min(f / Fps, source.length), u = t / Mathf.Max(0.0001f, source.length);
                source.SampleAnimation(rig.go, t);
                if (legs != null) SolveLegs(rig, legs);
                if (right?.live != null) Solve(rig, right.grip, false, right.live(rig, u), poleR); else if (right?.stance != null) Solve(rig, right.grip, false, right.stance(u), poleR);
                if (left?.live != null) Solve(rig, left.grip, true, left.live(rig, u), poleL); else if (left?.stance != null) Solve(rig, left.grip, true, left.stance(u), poleL);
                var pose = new HumanPose();
                rig.handler.GetHumanPose(ref pose);
                ApplyFingers(pose.muscles, fingerIdx, right, false, u);
                ApplyFingers(pose.muscles, fingerIdx, left, true, u);
                // read the pose back through the avatar's muscle limits: how far did the weapon end up from the palm?
                rig.handler.SetHumanPose(ref pose);
                foreach (var (hd, isLeft) in new[] { (right, false), (left, true) })
                {
                    if (hd?.stance == null) continue;
                    Spec sp = hd.stance(u);
                    if (sp.w < 0.99f || sp.rotOnly) continue;
                    var (gw, hr) = Target(rig, hd.grip, isLeft, sp);
                    Transform hb = rig.Bone(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    float e = (hb.position + hb.rotation * Side(hd.grip, isLeft).palm - gw).magnitude;
                    if (e > maxErr) { maxErr = e; worst = $"{(isLeft ? "L" : "R")} t={t:F2}"; }
                }
                bowString?.Key(rig, t, u);
                for (int i = 0; i < muscleNames.Length; i++) curves[i].AddKey(new Keyframe(t, pose.muscles[i]));
                Vector3 p = pose.bodyPosition; Quaternion q = pose.bodyRotation;
                if (f > 0 && Quaternion.Dot(q, prevQ) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                prevQ = q;
                float[] v = { p.x, p.y, p.z, q.x, q.y, q.z, q.w };
                for (int i = 0; i < 7; i++) root[i].AddKey(new Keyframe(t, v[i]));
            }
        }
        if (bowString != null) Debug.Log($"[UnitStance] {name}: string pull max {bowString.maxW:F2} (behind {bowString.maxBehind:F2} m, lateral {bowString.lat:F2} m)");
        if (maxErr > 0.03f) Debug.LogWarning($"[UnitStance] {name}: weapon leaves the palm by {maxErr * 100f:F1} cm at {worst} (arm too short or beyond muscle limits)");
        else Debug.Log($"[UnitStance] {name}: max grip error {maxErr * 100f:F1} cm");
        var clip = new AnimationClip { name = name, frameRate = Fps };
        for (int i = 0; i < muscleNames.Length; i++) clip.SetCurve("", typeof(Animator), muscleNames[i], curves[i]);
        string[] rn = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
        for (int i = 0; i < 7; i++) clip.SetCurve("", typeof(Animator), rn[i], root[i]);
        if (bowString != null)
            for (int i = 0; i < 3; i++) clip.SetCurve(bowString.path, typeof(Transform), "localPosition." + "xyz"[i], bowString.curves[i]);
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        if (impactTimes != null)
            AnimationUtility.SetAnimationEvents(clip, impactTimes.Select(x => new AnimationEvent { functionName = UnitAnimatorBuilder.ImpactEvent, time = x * source.length }).ToArray());
        string path = OutDir + name + ".anim";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    static Dictionary<string, int[]> FingerMuscles(string[] names)
    {
        var map = new Dictionary<string, int[]>();
        foreach (string side in new[] { "Left", "Right" })
        {
            int Find(string key) => Array.IndexOf(names, key);
            map[side] = new[]
            {
                Find($"{side} Index 1 Stretched"), Find($"{side} Index 2 Stretched"), Find($"{side} Index 3 Stretched"),
                Find($"{side} Middle 1 Stretched"), Find($"{side} Middle 2 Stretched"), Find($"{side} Middle 3 Stretched"),
                Find($"{side} Ring 1 Stretched"), Find($"{side} Ring 2 Stretched"), Find($"{side} Ring 3 Stretched"),
                Find($"{side} Little 1 Stretched"), Find($"{side} Little 2 Stretched"), Find($"{side} Little 3 Stretched"),
                Find($"{side} Thumb 1 Stretched"), Find($"{side} Thumb 2 Stretched"), Find($"{side} Thumb 3 Stretched"),
            };
        }
        return map;
    }

    // Proximal bends most, the tip joints follow; the thumb closes over the fingers.
    static void ApplyFingers(float[] muscles, Dictionary<string, int[]> idx, Hand hand, bool left, float u)
    {
        if (hand == null) return;
        float grab = hand.grab != null ? hand.grab(u) : 1f;
        var ix = idx[left ? "Left" : "Right"];
        float[] c = hand.curl ?? hand.grip?.curl ?? Fist;
        for (int f = 0; f < 5; f++)
            for (int j = 0; j < 3; j++)
            {
                int m = ix[f * 3 + j];
                if (m < 0) continue;
                float k = f < 4 ? (j == 0 ? 1f : j == 1 ? 1f : 0.85f) : (j == 0 ? 0.85f : 1f);
                muscles[m] = Mathf.Lerp(muscles[m], Mathf.Clamp(c[f] * k, -1f, 1f), grab);
            }
    }
}
