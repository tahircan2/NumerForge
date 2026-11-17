using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Weapon-aware animation baking for the Polytope units (OV-02, OV-19). A source clip (Mixamo Humanoid, or KayKit Generic
/// retargeted through muscle space) is sampled onto the Polytope rig; optional extras are layered on top: a second leg
/// clip blended in phase (walk + run = march), arms taken from another clip, IK weapon stances, a second hand closing on
/// the main weapon, rider legs, the bow string. The result is written as a Humanoid muscle clip with fingers closed
/// around the shaft. Weapons sit in the KayKit "hand slot" frame, so KayKit clips swing them the way they were authored.
/// </summary>
public static class UnitStance
{
    public const string RigPath = "Assets/Polytope Studio/Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab";
    public const string OutDir = "Assets/Art/Animation/Baked/";
    public const float Fps = 30f;

    // Hand bone local axes (measured): fingers run along -X, the palm faces -Y, Z crosses the palm from the thumb side
    // (right hand -Z) to the little finger. Palm = centre of the hollow a curled fist leaves between the palm and the
    // middle phalanges (knuckles at x -0.10, curled joints at y -0.045): a shaft through it touches skin, not fingers.
    public static Vector3 Palm = new Vector3(-0.072f, -0.024f, 0.03f);   // right hand; the left hand mirrors Z

    /// <summary>
    /// A held object: its rotation into the hand slot, the weapon-local point the fist closes on, scale and finger curl.
    /// Slot frame (KayKit handslot, mapped onto this rig): +Y runs through the fist out of the thumb side (where a blade
    /// points), +Z is the back of the hand.
    /// </summary>
    public sealed class Grip
    {
        public Quaternion weapon = Quaternion.identity;
        public Vector3 palm = Palm;
        public Vector3 hold;
        public float scale = 1f;
        public float[] curl = Fist;
    }

    public static readonly float[] Fist = { -0.86f, -0.88f, -0.9f, -0.92f, -0.55f };   // index, middle, ring, little, thumb (Stretched)
    public static readonly float[] Relaxed = { -0.35f, -0.42f, -0.5f, -0.58f, -0.15f };

    public readonly struct Spec
    {
        public readonly Vector3 pos, tip, face;   // chest frame: palm point, slot +Y (business end), slot +Z (back of the hand)
        public readonly float w;                  // 0 = leave the clip's own arm, 1 = this pose
        public Spec(Vector3 pos, Vector3 tip, Vector3 face, float w = 1f) { this.pos = pos; this.tip = tip; this.face = face; this.w = w; }
        public static Spec Lerp(Spec a, Spec b, float t) => new Spec(Vector3.Lerp(a.pos, b.pos, t),
            Vector3.Slerp(a.tip, b.tip, t), Vector3.Slerp(a.face, b.face, t), Mathf.Lerp(a.w, b.w, t));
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

    // ---- hand slot ---------------------------------------------------------------------------------------------------------
    static Quaternion? slotR, slotL;

    /// <summary>The KayKit handslot as a rotation in this rig's hand bone: both rigs take the same human pose and the slot's
    /// world rotation is read in the Polytope hand's frame. Muscle space is anatomical, so the mapping holds for any pose.</summary>
    public static Quaternion Slot(bool left)
    {
        if (slotR == null)
        {
            using var kay = new KayKit();
            using var rig = new Rig();
            var pose = new HumanPose();
            rig.handler.GetHumanPose(ref pose);
            for (int i = 0; i < pose.muscles.Length; i++) pose.muscles[i] = 0f;
            pose.bodyRotation = Quaternion.identity;
            rig.handler.SetHumanPose(ref pose);
            kay.SetPose(ref pose);
            slotR = Quaternion.Inverse(rig.Bone(HumanBodyBones.RightHand).rotation) * kay.Slot(false).rotation;
            slotL = Quaternion.Inverse(rig.Bone(HumanBodyBones.LeftHand).rotation) * kay.Slot(true).rotation;
        }
        return left ? slotL.Value : slotR.Value;
    }

    static Vector3 PalmOf(Grip g, bool left) => left ? new Vector3(g.palm.x, g.palm.y, -g.palm.z) : g.palm;

    /// <summary>Weapon pose in the hand bone's local space (position, rotation); unit scale is the weapon's own scale.</summary>
    public static (Vector3 pos, Quaternion rot) Place(Grip g, bool left)
    {
        Quaternion rot = Slot(left) * g.weapon;
        return (PalmOf(g, left) - rot * (g.hold * g.scale), rot);
    }

    // ---- arm solve -----------------------------------------------------------------------------------------------------------
    /// <summary>Palm point and hand rotation that realise the spec on the current pose.</summary>
    public static (Vector3 grip, Quaternion hand) Target(Rig r, bool left, Spec s)
    {
        var (o, fq) = Frame(r);
        Vector3 tip = (fq * s.tip).normalized, face = fq * s.face;
        face = (face - Vector3.Dot(face, tip) * tip).normalized;
        return (o + fq * s.pos, Quaternion.LookRotation(face, tip) * Quaternion.Inverse(Slot(left)));
    }

    internal static float ElbowOut;   // set per take while it bakes
    static readonly Vector3 PoleR = new Vector3(0.55f, -0.8f, -0.3f), PoleL = new Vector3(-0.55f, -0.8f, -0.3f);

    public static void Solve(Rig r, Grip g, bool left, Spec s)
    {
        if (s.w <= 0.0001f) return;
        var (gripWorld, handRot) = Target(r, left, s);
        SolveArm(r, left, gripWorld - handRot * PalmOf(g, left), handRot, s.w);
    }

    /// <summary>Two-bone IK: shoulder → elbow → wrist onto <paramref name="handPos"/>, elbow toward the chest-frame pole.</summary>
    public static void SolveArm(Rig r, bool left, Vector3 handPos, Quaternion handRot, float w)
    {
        var (_, fq) = Frame(r);
        Transform upper = r.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform lower = r.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform hand = r.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Vector3 S = upper.position, E = lower.position, W = hand.position;
        float l1 = (E - S).magnitude, l2 = (W - E).magnitude;
        Vector3 toT = handPos - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, (l1 + l2) * 0.999f);
        Vector3 dir = toT.normalized;
        // the elbow stays on the side it already bends to; the pole only decides when the arm is nearly straight.
        // elbowOut > 0 (work takes) swings the pole outward so both elbows stand clear of the ribs, as a real swing does.
        Vector3 chestPole = fq * (left ? PoleL : PoleR) + fq * Vector3.right * ((left ? -1f : 1f) * ElbowOut);
        Vector3 pole = Vector3.Lerp(chestPole.normalized, (E - (S + Vector3.Dot(E - S, dir) * dir)).normalized, 0.5f * (1f - Mathf.Clamp01(ElbowOut)));
        pole = (pole - Vector3.Dot(pole, dir) * dir).normalized;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 E2 = S + dir * a + pole * h;
        Quaternion ru = upper.rotation, rl = lower.rotation;
        upper.rotation = Quaternion.Slerp(ru, Quaternion.FromToRotation(E - S, E2 - S) * ru, w);
        Vector3 Eb = lower.position, Wb = hand.position;
        lower.rotation = Quaternion.Slerp(rl, Quaternion.FromToRotation(Wb - Eb, handPos - Eb) * lower.rotation, w);
        hand.rotation = Quaternion.Slerp(hand.rotation, handRot, w);
    }

    /// <summary>The off hand closes on the main hand's weapon at weapon-local Y = <paramref name="shaftY"/>, thumb toward the
    /// business end like the main hand, its wrist roll kept as close to the clip's as the shaft allows.</summary>
    static void SecondHand(Rig r, Grip main, bool mainLeft, float shaftY, float w)
    {
        if (w <= 0.0001f) return;
        Transform mh = r.Bone(mainLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        Transform oh = r.Bone(mainLeft ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
        var (wp, wr) = Place(main, mainLeft);
        Quaternion weaponRot = mh.rotation * wr;
        Vector3 hold = mh.TransformPoint(wp) + weaponRot * (new Vector3(0f, shaftY, 0f) * main.scale);
        Vector3 shaft = mh.rotation * Slot(mainLeft) * Vector3.up;
        Vector3 back = oh.rotation * Slot(!mainLeft) * Vector3.forward;
        back = back - Vector3.Dot(back, shaft) * shaft;
        if (back.sqrMagnitude < 1e-4f) back = Vector3.Cross(shaft, Vector3.right);
        Quaternion handRot = Quaternion.LookRotation(back.normalized, shaft) * Quaternion.Inverse(Slot(!mainLeft));
        SolveArm(r, !mainLeft, hold - handRot * PalmOf(main, !mainLeft), handRot, w);
    }

    /// <summary>A bow whose rigged string is pulled to the drawing hand: the string bone follows the hand once it is behind the nock.</summary>
    public sealed class BowString
    {
        public string prefab; public Grip grip; public Vector3 pinch = new Vector3(-0.10f, -0.03f, 0.02f);   // right-hand-local point the string rests on
        public Func<float, float> pull = u => 1f;   // 0 = string at rest, 1 = on the hand (per clip phase)
        internal Transform bone, parent, bow; internal Vector3 restLocal; internal string path; internal float maxW;
        internal AnimationCurve[] curves = { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };

        internal void Attach(Rig r)
        {
            var go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), r.Bone(HumanBodyBones.LeftHand), false);
            go.name = Path.GetFileNameWithoutExtension(prefab);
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
            // the string can only be pulled toward the archer (the bow belly side) and only so far off its plane
            Vector3 toward = -bow.right, d = target - rest;
            float behind = Vector3.Dot(d, toward), lateral = (d - toward * behind).magnitude;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.14f, behind)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.55f, lateral))) * pull(u);
            Vector3 local = parent.InverseTransformPoint(Vector3.Lerp(rest, target, w));
            maxW = Mathf.Max(maxW, w);
            for (int i = 0; i < 3; i++) curves[i].AddKey(new Keyframe(t, local[i]));
        }
    }

    // ---- gait ----------------------------------------------------------------------------------------------------------------
    /// <summary>
    /// Ground speed (rig metres/s) at which the clip's feet do not slide, and the normalized time the left foot lands.
    /// A planted foot moves backwards relative to the hips at exactly the ground speed, in place or with root motion.
    /// </summary>
    public static (float speed, float leftDown) Gait(AnimationClip clip)
    {
        KayKit kay = null;
        using var rig = new Rig();
        const int n = 120;
        var l = new Vector3[n + 1]; var r = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            SamplePose(rig, clip, clip.length * i / n, ref kay);
            Feet(rig, out l[i], out r[i]);
        }
        kay?.Dispose();
        return GaitOf(l, r, clip.length);
    }

    static void Feet(Rig rig, out Vector3 l, out Vector3 r)
    {
        Vector3 h = rig.Bone(HumanBodyBones.Hips).position;
        h.y = 0f;
        l = rig.Bone(HumanBodyBones.LeftFoot).position - h;
        r = rig.Bone(HumanBodyBones.RightFoot).position - h;
    }

    // Samples cover one cycle evenly (first = last for a loop).
    static (float speed, float leftDown) GaitOf(Vector3[] l, Vector3[] r, float length)
    {
        int n = l.Length - 1;
        float minL = l.Min(p => p.y), minR = r.Min(p => p.y), tol = 0.04f, step = length / n;
        var speeds = new List<float>();
        float leftDown = 0f; bool found = false;
        for (int i = 1; i <= n; i++)
        {
            if (l[i].y < minL + tol && l[i - 1].y < minL + tol) speeds.Add(Flat(l[i] - l[i - 1]).magnitude / step);
            if (r[i].y < minR + tol && r[i - 1].y < minR + tol) speeds.Add(Flat(r[i] - r[i - 1]).magnitude / step);
            if (!found && l[i].y < minL + tol && l[i - 1].y >= minL + tol) { leftDown = i / (float)n; found = true; }
        }
        speeds.Sort();
        return (speeds.Count > 0 ? speeds[speeds.Count / 2] : 0f, leftDown % 1f);
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>
    /// Foot locking for a locomotion loop retimed to <paramref name="speed"/>: while a foot is down it slides straight back
    /// at exactly that speed on its own line, so it stays put on the ground as the unit moves. Blends of walk and run (or a
    /// mocap's own drift) otherwise let a planted foot wander sideways. Legs are re-solved, the rest of the pose is kept.
    /// </summary>
    static void LockFeet(float speed, float length, float[][] frames, (Vector3 p, Quaternion q)[] bodies, Vector3[] footL, Vector3[] footR)
    {
        int n = frames.Length, m = n - 1;   // frame n-1 repeats frame 0
        float dt = length / m;
        var targets = new[] { Plant(footL, m, dt, speed, 0.04f), Plant(footR, m, dt, speed, 0.04f) };
        using var rig = new Rig();
        var pose = new HumanPose();
        for (int f = 0; f < m; f++)
        {
            pose.muscles = frames[f]; pose.bodyPosition = bodies[f].p; pose.bodyRotation = bodies[f].q;
            rig.handler.SetHumanPose(ref pose);
            for (int side = 0; side < 2; side++)
                SolveLeg(rig, side == 0, rig.go.transform.TransformPoint(targets[side][f]), 1f);
            rig.handler.GetHumanPose(ref pose);
            frames[f] = (float[])pose.muscles.Clone();
            Quaternion q = pose.bodyRotation;
            if (Quaternion.Dot(q, bodies[f].q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            bodies[f] = (pose.bodyPosition, q);
        }
        frames[m] = (float[])frames[0].Clone();
        bodies[m] = bodies[0];
    }

    /// <summary>Per frame of one foot of a loop: where it should be (rig space). A stance is a run of frames within
    /// <paramref name="tol"/> of the foot's lowest point; over it the foot moves straight back along -Z at the ground speed
    /// on the line that best fits the source stance. Each swing carries the foot from one stance's offset to the next one's,
    /// eased over the whole swing, so the foot never snaps when a source's stride differs from the locked one.</summary>
    internal static Vector3[] Plant(Vector3[] foot, int m, float dt, float speed, float tol)
    {
        var res = (Vector3[])foot.Clone();
        float min = float.MaxValue;
        for (int f = 0; f < m; f++) min = Mathf.Min(min, foot[f].y);
        int W(int f) => ((f % m) + m) % m;
        bool Down(int f) => foot[W(f)].y < min + tol;
        int start = 0;
        while (start < m && Down(start)) start++;   // begin the scan on a lifted frame so a stance is never split by the wrap
        if (start == m) return res;
        var stances = new List<(int a, int b)>();
        for (int i = 1; i <= m; i++)
        {
            int a = start + i;
            if (!Down(a) || Down(a - 1)) continue;
            int b = a;
            while (Down(b + 1) && b - a < m) b++;
            float mid = (a + b) * 0.5f;
            Vector3 c = Vector3.zero;
            for (int g = a; g <= b; g++) c += foot[W(g)] + Vector3.forward * (speed * (g - mid) * dt);
            c /= b - a + 1;
            for (int g = a; g <= b; g++) res[W(g)] = new Vector3(c.x, foot[W(g)].y, c.z - speed * (g - mid) * dt);
            stances.Add((a, b));
        }
        for (int s = 0; s < stances.Count; s++)
        {
            int b0 = stances[s].b, a1 = stances[(s + 1) % stances.Count].a + (s + 1 == stances.Count ? m : 0);
            Vector3 d0 = res[W(b0)] - foot[W(b0)], d1 = res[W(a1)] - foot[W(a1)];
            for (int g = b0 + 1; g < a1; g++)
            {
                float u = (g - b0) / (float)(a1 - b0);
                res[W(g)] = foot[W(g)] + Vector3.Lerp(d0, d1, u * u * (3f - 2f * u));
            }
        }
        return res;
    }

    /// <summary>Ankle-to-toe vertical drop of a foot lying flat: the pitch a planted sole keeps.</summary>
    static float SoleDrop(Rig r, bool left)
    {
        var toes = r.Bone(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
        return toes == null ? 0f : toes.position.y - r.Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).position.y;
    }

    /// <summary>Soft foot plant for work takes: sway around the loop-average spot is squeezed (tanh) to <paramref name="sway"/> metres,
    /// the ankle never sinks below the clip's own ground and may only lift a little, and the sole is eased toward flat. Keeping a
    /// small natural shift (rather than a hard pin) stops the legs reading as frozen; the world position stays with the host.</summary>
    static void SoftPlant(Rig r, Vector3 anchorL, Vector3 anchorR, float groundL, float groundR, float soleL, float soleR, float sway)
    {
        var tr = r.go.transform; float lift = sway * 1.25f;
        foreach (bool left in new[] { true, false })
        {
            var foot = r.Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var p = tr.InverseTransformPoint(foot.position); var a = left ? anchorL : anchorR; float g = left ? groundL : groundR;
            var d = new Vector2(p.x - a.x, p.z - a.z); float m = d.magnitude;
            if (m > 1e-5f) d = d / m * sway * (float)System.Math.Tanh(m / sway);
            float h = p.y - g; h = h <= 0f ? 0f : lift * (float)System.Math.Tanh(h / lift);
            SolveLeg(r, left, tr.TransformPoint(new Vector3(a.x + d.x, g + h, a.z + d.y)), 1f);
            var toes = r.Bone(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            if (toes == null) continue;
            Vector3 v = toes.position - foot.position, flat = new Vector3(v.x, 0f, v.z);
            if (flat.sqrMagnitude < 1e-6f) continue;
            flat = flat.normalized * flat.magnitude + Vector3.up * (left ? soleL : soleR);
            foot.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(v, flat), 0.6f) * foot.rotation;
        }
    }

    /// <summary>Two-bone leg IK: hip → knee → ankle onto <paramref name="anklePos"/>, the knee kept in the plane it bends in,
    /// the foot's orientation kept.</summary>
    static void SolveLeg(Rig r, bool left, Vector3 anklePos, float w)
    {
        Transform foot = r.Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        Quaternion footRot = foot.rotation;
        TwoBone(r.Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
            r.Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg), foot, anklePos, w, r.go.transform.forward);
        foot.rotation = footRot;
    }

    /// <summary>Two-bone IK: <paramref name="upper"/> → <paramref name="lower"/> → <paramref name="end"/> onto the target
    /// (blended by <paramref name="w"/>), the middle joint kept in the plane it bends in.</summary>
    internal static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, float w, Vector3 fwd)
    {
        Vector3 H = upper.position, K = lower.position, A = end.position;
        float l1 = (K - H).magnitude, l2 = (A - K).magnitude;
        Vector3 toT = Vector3.Lerp(A, target, w) - H;
        float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.999f);
        Vector3 dir = toT.normalized;
        Vector3 bend = K - (H + Vector3.Dot(K - H, dir) * dir);
        Vector3 pole = bend.sqrMagnitude > 1e-6f ? bend.normalized : (fwd - Vector3.Dot(fwd, dir) * dir).normalized;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 K2 = H + dir * a + pole * h;
        upper.rotation = Quaternion.FromToRotation(K - H, K2 - H) * upper.rotation;
        Vector3 Kb = lower.position, Ab = end.position;
        lower.rotation = Quaternion.FromToRotation(Ab - Kb, H + dir * d - Kb) * lower.rotation;
    }

    /// <summary>A curve through evenly spaced samples with monotone cubic tangents, wrapping on a loop. Keys made with
    /// <c>new Keyframe(t, v)</c> have flat tangents, which stop the motion at every key: a stutter at the bake rate.</summary>
    internal static AnimationCurve Sampled(float length, int n, Func<int, float> v, bool loop)
    {
        float dt = length / (n - 1);
        var keys = new Keyframe[n];
        for (int f = 0; f < n; f++)
        {
            bool hasL = f > 0 || loop, hasR = f < n - 1 || loop;
            float l = hasL ? (v(f) - v(f > 0 ? f - 1 : n - 2)) / dt : 0f;   // on a loop sample n-1 repeats sample 0
            float r = hasR ? (v(f < n - 1 ? f + 1 : 1) - v(f)) / dt : 0f;
            float s = !hasL ? r : !hasR ? l
                : l * r <= 0f ? 0f : Mathf.Sign(l) * Mathf.Min(Mathf.Abs(l + r) * 0.5f, 3f * Mathf.Min(Mathf.Abs(l), Mathf.Abs(r)));
            keys[f] = new Keyframe(f * dt, v(f), s, s);
        }
        return new AnimationCurve(keys);
    }

    // ---- KayKit source -------------------------------------------------------------------------------------------------------
    /// <summary>
    /// KayKit Character Animations (CC0) ship as Generic clips on "Rig_Medium". A Humanoid avatar is built for that rig in
    /// memory from its T-Pose, so a KayKit clip reaches the Polytope rig as a human muscle pose, as the Mixamo clips do
    /// through their importers. Rig_Medium has no neck, shoulders or fingers: those stay at rest (fingers are set by the bake).
    /// </summary>
    public sealed class KayKit : IDisposable
    {
        const string Dir = "Assets/Art/Source/KayKit_CharacterAnimations/Animations/";
        static readonly string[] Files = { "General", "MovementBasic", "CombatMelee", "CombatRanged", "Tools", "Simulation" };
        static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            ["hips"] = "Hips", ["spine"] = "Spine", ["chest"] = "Chest", ["head"] = "Head",
            ["upperarm.l"] = "LeftUpperArm", ["lowerarm.l"] = "LeftLowerArm", ["wrist.l"] = "LeftHand",
            ["upperarm.r"] = "RightUpperArm", ["lowerarm.r"] = "RightLowerArm", ["wrist.r"] = "RightHand",
            ["upperleg.l"] = "LeftUpperLeg", ["lowerleg.l"] = "LeftLowerLeg", ["foot.l"] = "LeftFoot", ["toes.l"] = "LeftToes",
            ["upperleg.r"] = "RightUpperLeg", ["lowerleg.r"] = "RightLowerLeg", ["foot.r"] = "RightFoot", ["toes.r"] = "RightToes",
        };
        readonly GameObject go; readonly Avatar avatar; readonly HumanPoseHandler handler;

        public KayKit()
        {
            go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "Rig_Medium_General.fbx"));
            go.hideFlags = HideFlags.HideAndDontSave;
            Clip("T-Pose").SampleAnimation(go, 0f);
            var human = Map.Select(kv => new HumanBone { boneName = kv.Key, humanName = kv.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            var skeleton = go.GetComponentsInChildren<Transform>(true)
                .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
            avatar = AvatarBuilder.BuildHumanAvatar(go, new HumanDescription
            {
                human = human, skeleton = skeleton, upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            });
            if (!avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("KayKit avatar invalid");
            handler = new HumanPoseHandler(avatar, go.transform);
        }

        public static bool Owns(AnimationClip c) => !c.humanMotion && AssetDatabase.GetAssetPath(c).StartsWith(Dir);

        public static AnimationClip Clip(string name) => Files
            .SelectMany(f => AssetDatabase.LoadAllAssetsAtPath(Dir + "Rig_Medium_" + f + ".fbx").OfType<AnimationClip>())
            .FirstOrDefault(c => c.name == name) ?? throw new ArgumentException("KayKit clip " + name);

        public void Pose(AnimationClip clip, float t, ref HumanPose pose) { clip.SampleAnimation(go, t); handler.GetHumanPose(ref pose); }
        public void SetPose(ref HumanPose pose) => handler.SetHumanPose(ref pose);
        public Transform Slot(bool left) => go.GetComponentsInChildren<Transform>(true).First(t => t.name == (left ? "handslot.l" : "handslot.r"));

        public void Dispose() { handler.Dispose(); UnityEngine.Object.DestroyImmediate(avatar); UnityEngine.Object.DestroyImmediate(go); }
    }

    /// <summary>Puts the rig in the source clip's pose at time t: Humanoid clips sample directly, KayKit clips go through muscle space.</summary>
    public static void SamplePose(Rig rig, AnimationClip clip, float t, ref KayKit kay)
    {
        if (!KayKit.Owns(clip)) { clip.SampleAnimation(rig.go, t); return; }
        kay ??= new KayKit();
        var pose = new HumanPose();
        kay.Pose(clip, t, ref pose);
        rig.handler.SetHumanPose(ref pose);
    }

    // ---- bake ----------------------------------------------------------------------------------------------------------------
    public sealed class Hand
    {
        public Grip grip;
        public Func<float, Spec> stance;          // IK weapon pose over normalized time (null = the clip's own arm)
        public Func<Rig, float, Spec> live;       // spec from the current pose (e.g. aim the bow along the hands)
        public float[] curl;                      // finger curl override (null = the grip's)
        public Func<float, float> grab;           // 0..1 how closed the fingers are (null = 1)
    }

    /// <summary>One baked clip: source plus the layers applied on top of it.</summary>
    public sealed class Take
    {
        public string name; public AnimationClip source; public bool loop;
        public Hand right, left;
        public float[] impacts;                   // normalized Impact markers
        public float[] contacts;                  // normalized "Contact" markers: a work tool meets the tree/rock/wall
        public BowString bow;
        public AnimationClip blend; public float blendWeight;   // second leg clip mixed in phase (walk + run = march)
        public AnimationClip arms;                // arms (shoulders to wrists) from this clip, phase-matched to the steps
        public bool spine;                        // with arms: the spine, neck and head come from that clip too
        public Action<float[]> muscles;           // fixed muscle values written over the composed pose (the rider's seat)
        public float length;                      // > 0: output duration before retiming (a static source paced by its arms clip)
        public float speed;                       // > 0: a loop retimed so its feet do not slide at this rig speed
        public float timeScale = 1f;              // duration multiplier (non-loop pacing)
        public float twoHandY = float.NaN;        // off hand closes on the main weapon at this weapon-local Y
        public Func<float, float> twoHandW;       // its weight over normalized time (null = 1)
        public bool mainLeft;                     // the two-handed weapon is in the left hand
        public float elbowOut;                    // > 0: IK elbows flare outward by this much (0 = the clip's own bend)
        public float tuck = KayKitTuck;           // KayKit arms only: how far a low arm is drawn in to the body
        public Action<Rig, float> post;           // last touch on the pose before fingers (normalized time)
        public Gait gait;                         // procedural legs, pelvis, spine and free arms (UnitGait); length = its cycle
        public float plantSway;                   // > 0: feet stay near their loop-average spot; this much (m) of natural weight shift is kept
    }

    static readonly string[] ArmMuscles = { "Shoulder", "Arm ", "Forearm", "Hand Down-Up", "Hand In-Out" };
    static readonly string[] SpineMuscles = { "Spine ", "Chest ", "UpperChest ", "Neck ", "Head " };

    /// <summary>
    /// KayKit arms are authored around a wide chibi torso: retargeted, a hanging arm stands ~0.45 "Arm Down-Up" further
    /// out than the Mixamo mocap on this rig (idle −0.25 vs −0.72). A low arm is drawn in by that much; the correction
    /// fades out as the arm rises, so overhead swings keep their reach.
    /// </summary>
    public const float KayKitTuck = 0.45f;

    static void Tuck(float[] muscles, int[] downUp, float tuck)
    {
        foreach (int i in downUp)
        {
            float m = muscles[i], t = Mathf.Clamp01((m - 0.1f) / 0.7f);
            muscles[i] = m - tuck * (1f - t * t * (3f - 2f * t));
        }
    }

    /// <summary>Samples the take over one cycle at 30 fps and writes the muscle clip to <see cref="OutDir"/>.</summary>
    public static AnimationClip Bake(Take k)
    {
        Directory.CreateDirectory(OutDir);
        var muscleNames = HumanTrait.MuscleName;
        var fingerIdx = FingerMuscles(muscleNames);
        var armIdx = Enumerable.Range(0, muscleNames.Length).Where(i => ArmMuscles.Any(m => muscleNames[i].Contains(m)) && (muscleNames[i].StartsWith("Left") || muscleNames[i].StartsWith("Right"))).ToArray();
        var spineIdx = Enumerable.Range(0, muscleNames.Length).Where(i => SpineMuscles.Any(m => muscleNames[i].StartsWith(m))).ToArray();
        var downUp = new[] { Array.IndexOf(muscleNames, "Left Arm Down-Up"), Array.IndexOf(muscleNames, "Right Arm Down-Up") };
        bool kayArms = k.arms != null ? KayKit.Owns(k.arms) : KayKit.Owns(k.source);
        bool cyclic = k.loop && (k.blend != null || k.arms != null || k.speed > 0f);
        float dA = 0f, dB = 0f, dC = 0f;
        if (cyclic)
        {
            dA = Gait(k.source).leftDown;
            if (k.blend != null) dB = Gait(k.blend).leftDown;
            if (k.arms != null) dC = Gait(k.arms).leftDown;
        }
        if (k.gait != null) k.length = k.gait.cycle;
        float T = (k.length > 0f ? k.length : k.blend != null ? Mathf.Lerp(k.source.length, k.blend.length, k.blendWeight) : k.source.length) * k.timeScale;
        int n = Mathf.Max(2, Mathf.RoundToInt(T * Fps) + 1);
        var frames = new float[n][]; var bodies = new (Vector3 p, Quaternion q)[n];
        var feetL = new Vector3[n]; var feetR = new Vector3[n];
        var footL = new Vector3[n]; var footR = new Vector3[n];   // rig space: the ground the clip plays on
        var bowKeys = new List<(float u, Vector3 local)>();
        float maxErr = 0f; string worst = "-";
        Quaternion prevQ = Quaternion.identity;
        KayKit kay = null;
        ElbowOut = k.elbowOut;
        using (var rig = new Rig())
        {
            k.bow?.Attach(rig);
            Vector3 anchorL = default, anchorR = default; float groundL = float.MaxValue, groundR = float.MaxValue, soleL = 0f, soleR = 0f;
            if (k.plantSway > 0f)
            {
                int counted = 0;
                for (int f = 0; f < n - 1; f++)
                {
                    float uu = f / (float)(n - 1);
                    SamplePose(rig, k.source, cyclic ? ((uu + dA) % 1f) * k.source.length : Mathf.Min(uu * T / k.timeScale, k.source.length), ref kay);
                    var tr = rig.go.transform;
                    var lf = tr.InverseTransformPoint(rig.Bone(HumanBodyBones.LeftFoot).position); var rf = tr.InverseTransformPoint(rig.Bone(HumanBodyBones.RightFoot).position);
                    anchorL += lf; anchorR += rf; counted++;
                    if (lf.y < groundL) { groundL = lf.y; soleL = SoleDrop(rig, true); }
                    if (rf.y < groundR) { groundR = rf.y; soleR = SoleDrop(rig, false); }
                }
                anchorL /= counted; anchorR /= counted;
            }
            for (int f = 0; f < n; f++)
            {
                float u = f / (float)(n - 1);
                float Phase(float d, float len) => cyclic ? ((u + d) % 1f) * len : Mathf.Min(u * T / k.timeScale, len);
                var pose = new HumanPose();
                SamplePose(rig, k.source, Phase(dA, k.source.length), ref kay);
                rig.handler.GetHumanPose(ref pose);
                if (k.blend != null)
                {
                    var pb = new HumanPose();
                    SamplePose(rig, k.blend, Phase(dB, k.blend.length), ref kay);
                    rig.handler.GetHumanPose(ref pb);
                    for (int i = 0; i < pose.muscles.Length; i++) pose.muscles[i] = Mathf.Lerp(pose.muscles[i], pb.muscles[i], k.blendWeight);
                    pose.bodyPosition = Vector3.Lerp(pose.bodyPosition, pb.bodyPosition, k.blendWeight);
                    pose.bodyRotation = Quaternion.Slerp(pose.bodyRotation, pb.bodyRotation, k.blendWeight);
                }
                if (k.arms != null)
                {
                    var pc = new HumanPose();
                    SamplePose(rig, k.arms, Phase(dC, k.arms.length), ref kay);
                    rig.handler.GetHumanPose(ref pc);
                    foreach (int i in armIdx) pose.muscles[i] = pc.muscles[i];
                    if (k.spine) foreach (int i in spineIdx) pose.muscles[i] = pc.muscles[i];
                }
                if (kayArms) Tuck(pose.muscles, downUp, k.tuck);
                k.muscles?.Invoke(pose.muscles);
                rig.handler.SetHumanPose(ref pose);
                k.gait?.Apply(rig, u);

                foreach (var (hd, left) in new[] { (k.right, false), (k.left, true) })
                {
                    if (hd == null) continue;
                    if (hd.live != null) Solve(rig, hd.grip, left, hd.live(rig, u));
                    else if (hd.stance != null) Solve(rig, hd.grip, left, hd.stance(u));
                }
                if (!float.IsNaN(k.twoHandY))
                    SecondHand(rig, (k.mainLeft ? k.left : k.right).grip, k.mainLeft, k.twoHandY, k.twoHandW?.Invoke(u) ?? 1f);
                if (k.plantSway > 0f) SoftPlant(rig, anchorL, anchorR, groundL, groundR, soleL, soleR, k.plantSway);
                k.post?.Invoke(rig, u);

                rig.handler.GetHumanPose(ref pose);
                ApplyFingers(pose.muscles, fingerIdx, k.right, false, u);
                ApplyFingers(pose.muscles, fingerIdx, k.left, true, u);
                if (!float.IsNaN(k.twoHandY)) ApplyFingers(pose.muscles, fingerIdx, new Hand { grip = (k.mainLeft ? k.left : k.right).grip, grab = k.twoHandW }, !k.mainLeft, u);
                // read back through the avatar's muscle limits: how far did each weapon end up from its palm?
                rig.handler.SetHumanPose(ref pose);
                foreach (var (hd, left) in new[] { (k.right, false), (k.left, true) })
                {
                    if (hd?.stance == null || hd.live != null) continue;
                    Spec sp = hd.stance(u);
                    if (sp.w < 0.99f) continue;
                    var (gw, _) = Target(rig, left, sp);
                    Transform hb = rig.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    float e = (hb.TransformPoint(PalmOf(hd.grip, left)) - gw).magnitude;
                    if (e > maxErr) { maxErr = e; worst = $"{(left ? "L" : "R")} u={u:F2}"; }
                }
                if (k.bow != null) { k.bow.Key(rig, u, u); }
                Feet(rig, out feetL[f], out feetR[f]);
                footL[f] = rig.go.transform.InverseTransformPoint(rig.Bone(HumanBodyBones.LeftFoot).position);
                footR[f] = rig.go.transform.InverseTransformPoint(rig.Bone(HumanBodyBones.RightFoot).position);
                frames[f] = (float[])pose.muscles.Clone();
                Quaternion q = pose.bodyRotation;
                if (f > 0 && Quaternion.Dot(q, prevQ) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                prevQ = q;
                bodies[f] = (pose.bodyPosition, q);
            }
        }
        kay?.Dispose();
        ElbowOut = 0f;

        float length = T;
        if (k.speed > 0f && k.loop)
        {
            float v = GaitOf(feetL, feetR, T).speed;
            if (v > 0.01f) length = T * v / k.speed;
            Debug.Log($"[UnitStance] {k.name}: natural {v:F2} m/s over {T:F2} s → {length:F2} s for {k.speed:F2} m/s");
            LockFeet(k.speed, length, frames, bodies, footL, footR);
        }
        if (maxErr > 0.03f) Debug.LogWarning($"[UnitStance] {k.name}: weapon leaves the palm by {maxErr * 100f:F1} cm at {worst}");

        var clip = new AnimationClip { name = k.name, frameRate = Fps };
        for (int i = 0; i < muscleNames.Length; i++)
            clip.SetCurve("", typeof(Animator), muscleNames[i], Sampled(length, n, f => frames[f][i], k.loop));
        string[] rn = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
        for (int j = 0; j < 7; j++)
            clip.SetCurve("", typeof(Animator), rn[j], Sampled(length, n, f => j < 3 ? bodies[f].p[j] : bodies[f].q[j - 3], k.loop));
        if (k.bow != null)
            for (int i = 0; i < 3; i++)
            {
                var keys = k.bow.curves[i].keys;
                clip.SetCurve(k.bow.path, typeof(Transform), "localPosition." + "xyz"[i], Sampled(length, keys.Length, f => keys[f].value, k.loop));
            }
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = k.loop;
        if (k.loop && (k.speed > 0f || k.gait != null))
        {
            // Locomotion plays exactly as baked against a fixed root: hip sway and turn stay in the pose, and the feet, locked
            // in rig space, then stay put on the ground while the unit moves at the clip's speed.
            settings.keepOriginalOrientation = settings.keepOriginalPositionXZ = settings.keepOriginalPositionY = true;
            settings.loopBlendOrientation = settings.loopBlendPositionXZ = settings.loopBlendPositionY = true;
        }
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        var events = (k.impacts ?? new float[0]).Select(x => new AnimationEvent { functionName = UnitAnimatorBuilder.ImpactEvent, time = x * length })
            .Concat((k.contacts ?? new float[0]).Select(x => new AnimationEvent { functionName = UnitAnimatorBuilder.ContactEvent, time = x * length })).ToArray();
        AnimationUtility.SetAnimationEvents(clip, events);
        string path = OutDir + k.name + ".anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing == null) { AssetDatabase.CreateAsset(clip, path); return clip; }
        EditorUtility.CopySerialized(clip, existing);   // same asset, same GUID: controllers keep their references
        UnityEngine.Object.DestroyImmediate(clip);
        EditorUtility.SetDirty(existing);
        return existing;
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

    // Proximal bends most, the tip joints follow; the thumb closes over the fingers. A hand without a grip relaxes.
    static void ApplyFingers(float[] muscles, Dictionary<string, int[]> idx, Hand hand, bool left, float u)
    {
        float grab = hand?.grab != null ? hand.grab(u) : 1f;
        var ix = idx[left ? "Left" : "Right"];
        float[] c = hand?.curl ?? hand?.grip?.curl ?? Relaxed;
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
