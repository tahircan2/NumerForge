using UnityEngine;
using static UnitStance;

/// <summary>
/// Procedural locomotion (OV-31): the legs, pelvis, spine and free arms of a walk or run cycle are built from gait
/// parameters instead of retargeted mocap. Every cycle has the same phase (left heel strikes at u = 0), so March and Run
/// blend in muscle space without the legs crossing. Feet are planted on their own track (no cross-over), knees bend in
/// the walking plane toward the toes, arms hang close to the body and swing fore and aft against the legs.
/// Distances are rig metres (1.8 m Polytope rig, +Z forward), angles degrees.
/// </summary>
public sealed class Gait
{
    public enum Arm { Swing, Carry, Keep }

    public float speed = UnitMotion.MarchSpeed;   // ground speed the feet are locked to (rig m/s)
    public float cycle = 0.68f;      // seconds per stride (two steps)
    public float duty = 0.55f;       // share of the cycle a foot is on the ground (< 0.5 = flight: a run)
    public float drop = 0.035f;      // pelvis below the straight-legged stand: stance knees stay soft
    public float bob = 0.02f;        // pelvis rise and fall per step (walk: up at mid-stance; run: down)
    public float sway = 0.02f;       // pelvis over the stance foot
    public float yaw = 6f;           // pelvis turn with the stepping leg; the chest turns back
    public float lean = 4f;          // trunk forward
    public float track = 0.095f;     // half the distance between the foot lines
    public float clearance = 0.13f;  // swing foot lift at its highest
    public float heelRise = 0.05f;   // ankle lift as the heel peels off before toe-off
    public float reach = 0.06f;      // stance band shifted back: the trailing leg pushes off behind the hips
    public float armSwing = 18f;     // upper arm fore and aft
    public float armOut = 9f;        // upper arm away from the body (clears belt and hips)
    public float elbow = 22f;        // elbow bend at the back of the swing; more as the arm comes forward
    public float elbowFwd = 18f;
    public float wristDown = 0f;     // right hand tips its tool's business end this far toward the ground (a carried axe)
    public Arm left = Arm.Swing, right = Arm.Swing;

    public static Gait Walk => new Gait();
    public static Gait Run => new Gait
    {
        speed = 3.77f, cycle = 0.62f, duty = 0.36f, drop = 0.07f, bob = -0.03f, sway = 0.012f, yaw = 8f, lean = 9f,
        track = 0.08f, clearance = 0.24f, heelRise = 0.07f, reach = 0.08f, armSwing = 32f, armOut = 11f, elbow = 70f, elbowFwd = 25f,
    };

    float legLen, ankle0, hip0, ballLen, footElev;
    bool ready;

    void Measure(Rig r)
    {
        Transform ul = r.Bone(HumanBodyBones.LeftUpperLeg), ll = r.Bone(HumanBodyBones.LeftLowerLeg), f = r.Bone(HumanBodyBones.LeftFoot);
        Transform toes = r.Bone(HumanBodyBones.LeftToes);
        legLen = (ll.position - ul.position).magnitude + (f.position - ll.position).magnitude;
        // standing: ankle height over the sole, the hip joint a straight leg above it
        Vector3 toe = toes != null ? toes.position : f.position + r.go.transform.forward * 0.12f;
        ankle0 = Mathf.Max(0.06f, f.position.y - Mathf.Min(toe.y, f.position.y) + 0.03f);
        hip0 = ankle0 + legLen * 0.995f;
        Vector3 ft = toe - f.position;
        ballLen = new Vector2(ft.x, ft.z).magnitude;
        footElev = Mathf.Atan2(-ft.y, ballLen) * Mathf.Rad2Deg;   // ankle→ball below horizontal in the bind pose
        ready = true;
    }

    static float MinJerk(float s) => s * s * s * (10f - 15f * s + 6f * s * s);

    /// <summary>Foot of one leg at its own phase p (0 = heel strike): ankle position (rig space) and sole pitch (toes up +).</summary>
    (Vector3 pos, float pitch, float toe) Foot(float p, float side)
    {
        float travel = speed * cycle * duty, front = travel * 0.5f - reach, back = -travel * 0.5f - reach;
        float x = side * track;
        if (p < duty)
        {
            float s = p / duty;
            float z = Mathf.Lerp(front, back, s);
            // heel strike rolls flat by 15% of stance; the heel peels off over the last 35%
            float pitch = s < 0.15f ? Mathf.Lerp(12f, 0f, MinJerk(s / 0.15f)) : s > 0.65f ? -Mathf.Lerp(0f, 28f, MinJerk((s - 0.65f) / 0.35f)) : 0f;
            float lift = pitch < 0f ? ballLen * Mathf.Sin(-pitch * Mathf.Deg2Rad) : 0f;
            return (new Vector3(x, ankle0 + lift, z), pitch, pitch < 0f ? -pitch : 0f);
        }
        float w = (p - duty) / (1f - duty);
        float zs = Mathf.Lerp(back, front, MinJerk(w));
        float pw = w < 0.35f ? Mathf.Lerp(-28f, -6f, w / 0.35f) : Mathf.Lerp(-6f, 12f, MinJerk((w - 0.35f) / 0.65f));
        float startLift = ballLen * Mathf.Sin(28f * Mathf.Deg2Rad);
        float y = ankle0 + Mathf.Lerp(startLift, 0f, MinJerk(w)) + clearance * Mathf.Sin(Mathf.PI * Mathf.Pow(w, 0.8f));
        return (new Vector3(x, y, zs), pw, Mathf.Lerp(28f, 0f, Mathf.Clamp01(w * 3f)));
    }

    /// <summary>Overwrites pelvis, spine, legs and free arms of the rig's current pose with the cycle at normalized time u.</summary>
    public void Apply(Rig r, float u)
    {
        if (!ready) Measure(r);
        Transform root = r.go.transform;
        float c = Mathf.Cos(2f * Mathf.PI * u);
        float mid = duty * 0.5f;   // left mid-stance

        // pelvis: height, step bob, sway toward the stance foot, turn with the stepping leg, trunk lean
        Transform hips = r.Bone(HumanBodyBones.Hips);
        Transform ulL = r.Bone(HumanBodyBones.LeftUpperLeg), ulR = r.Bone(HumanBodyBones.RightUpperLeg);
        float hipJoint = (ulL.position.y + ulR.position.y) * 0.5f;
        float y = hip0 - drop + bob * Mathf.Cos(4f * Mathf.PI * (u - mid));
        Vector3 hipsMid = (ulL.position + ulR.position) * 0.5f;
        Vector3 target = new Vector3(-sway * Mathf.Cos(2f * Mathf.PI * (u - mid)), y, 0f);
        hips.position += target - new Vector3(hipsMid.x, hipJoint, hipsMid.z);
        float yawNow = yaw * c;
        Quaternion want = Quaternion.AngleAxis(yawNow, Vector3.up) * Quaternion.AngleAxis(lean * 0.4f, Vector3.right);
        // the source pose's hips may be turned or tilted: level them onto the walking line first
        Vector3 hf = Vector3.ProjectOnPlane(hips.rotation * HipsForward(r), Vector3.up).normalized;
        hips.rotation = want * Quaternion.FromToRotation(hips.rotation * HipsUp(r), Vector3.up) * Quaternion.FromToRotation(hf, Vector3.forward) * hips.rotation;
        // chest leans on and turns back against the pelvis; the head looks along the path
        Transform spine = r.Bone(HumanBodyBones.Spine), chest = r.Bone(HumanBodyBones.Chest);
        TurnTo(spine, Quaternion.AngleAxis(-yawNow * 0.5f, Vector3.up) * Quaternion.AngleAxis(lean * 0.4f, Vector3.right));
        if (chest != null) TurnTo(chest, Quaternion.AngleAxis(-yawNow * 0.5f, Vector3.up) * Quaternion.AngleAxis(lean * 0.2f, Vector3.right));
        Transform head = r.Bone(HumanBodyBones.Head);
        if (head != null)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(head.rotation * HeadForward(r), Vector3.up).normalized;
            head.rotation = Quaternion.FromToRotation(fwd, Vector3.forward) * head.rotation;
        }

        // legs: ankle targets on the foot lines, knees bend toward the toes
        for (int side = 0; side < 2; side++)
        {
            bool isLeft = side == 0;
            float p = Mathf.Repeat(u + (isLeft ? 0f : 0.5f), 1f);
            var (pos, pitch, toe) = Foot(p, isLeft ? -1f : 1f);
            Transform ul = isLeft ? ulL : ulR, ll = r.Bone(isLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Transform ft = r.Bone(isLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Transform tb = r.Bone(isLeft ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            Vector3 pole = (Vector3.forward + (isLeft ? -0.08f : 0.08f) * Vector3.right).normalized;
            Leg(ul, ll, ft, root.TransformPoint(pos), root.TransformDirection(pole));
            // sole: ankle→ball points along the path, pitched, at the bind-pose elevation
            Vector3 dir = Quaternion.AngleAxis(-(pitch) + footElev, Vector3.right) * Vector3.forward;
            Vector3 cur = (tb != null ? tb.position : ft.position + ft.rotation * Vector3.forward) - ft.position;
            ft.rotation = Quaternion.FromToRotation(cur, root.TransformDirection(dir)) * ft.rotation;
            if (tb != null && toe > 0f) tb.rotation = Quaternion.AngleAxis(-toe, root.TransformDirection(Vector3.right)) * tb.rotation;
        }

        // free arms: hang close to the body, swing against the legs (left arm forward as the right foot leads)
        if (left != Arm.Keep) ArmPose(r, true, left == Arm.Carry ? 0.25f : -c);
        if (right != Arm.Keep) ArmPose(r, false, right == Arm.Carry ? 0.25f : c);
        if (wristDown > 0f)
        {
            Transform hd = r.Bone(HumanBodyBones.RightHand);
            Vector3 tip = hd.rotation * Slot(false) * Vector3.up;
            Vector3 axis = Vector3.Cross(tip, Vector3.down);
            if (axis.sqrMagnitude > 1e-6f) hd.rotation = Quaternion.AngleAxis(Mathf.Min(wristDown, Vector3.Angle(tip, Vector3.down)), axis.normalized) * hd.rotation;
        }
    }

    void ArmPose(Rig r, bool isLeft, float phase)
    {
        Transform up = r.Bone(isLeft ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        Transform lo = r.Bone(isLeft ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        Transform hd = r.Bone(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        var (_, fq) = Frame(r);
        Vector3 side = fq * (isLeft ? Vector3.left : Vector3.right), fwd = fq * Vector3.forward, down = -(fq * Vector3.up);
        bool carry = (isLeft ? left : right) == Arm.Carry;
        Vector3 d1 = Rot(down, side, fwd, carry ? 12f + 4f * phase : armSwing * phase, armOut);
        // the forearm tips forward from the upper arm in the arm's swing plane
        float bend = (carry ? 80f : elbow + elbowFwd * Mathf.Max(0f, phase)) * Mathf.Deg2Rad;
        Vector3 ahead = Vector3.ProjectOnPlane(fwd, d1).normalized;
        Vector3 d2 = d1 * Mathf.Cos(bend) + ahead * Mathf.Sin(bend);
        up.rotation = Quaternion.FromToRotation(lo.position - up.position, d1) * up.rotation;
        lo.rotation = Quaternion.FromToRotation(hd.position - lo.position, d2) * lo.rotation;
    }

    // upper arm: down, swung forward by swing° and out from the body by out°
    static Vector3 Rot(Vector3 down, Vector3 side, Vector3 fwd, float swing, float out_)
    {
        float s = swing * Mathf.Deg2Rad, o = out_ * Mathf.Deg2Rad;
        return (down * Mathf.Cos(s) * Mathf.Cos(o) + fwd * Mathf.Sin(s) + side * Mathf.Sin(o) * Mathf.Cos(s)).normalized;
    }

    /// <summary>Two-bone leg IK onto the ankle target, knee toward the pole.</summary>
    static void Leg(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 poleDir)
    {
        Vector3 H = upper.position;
        float l1 = (lower.position - H).magnitude, l2 = (end.position - lower.position).magnitude;
        Vector3 toT = target - H;
        float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.9995f);
        Vector3 dir = toT.normalized;
        Vector3 pole = (poleDir - Vector3.Dot(poleDir, dir) * dir).normalized;
        float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 K = H + dir * a + pole * h;
        Quaternion endRot = end.rotation;
        upper.rotation = Quaternion.FromToRotation(lower.position - H, K - H) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, H + dir * d - lower.position) * lower.rotation;
        end.rotation = endRot;
    }

    // world-space turn of a spine bone on top of the pose it carries
    static void TurnTo(Transform b, Quaternion q) => b.rotation = q * b.rotation;

    // bind-pose axes of the rig's hips/head in their local frames (rig root at identity)
    static Vector3? hipsF, hipsU, headF;
    static Vector3 HipsForward(Rig r) { Bind(r); return hipsF.Value; }
    static Vector3 HipsUp(Rig r) { Bind(r); return hipsU.Value; }
    static Vector3 HeadForward(Rig r) { Bind(r); return headF.Value; }

    static void Bind(Rig r)
    {
        if (hipsF != null) return;
        using var rest = new Rig();
        var pose = new HumanPose();
        rest.handler.GetHumanPose(ref pose);
        for (int i = 0; i < pose.muscles.Length; i++) pose.muscles[i] = 0f;
        pose.bodyRotation = Quaternion.identity;
        rest.handler.SetHumanPose(ref pose);
        Transform h = rest.Bone(HumanBodyBones.Hips), hd = rest.Bone(HumanBodyBones.Head);
        hipsF = Quaternion.Inverse(h.rotation) * Vector3.forward;
        hipsU = Quaternion.Inverse(h.rotation) * Vector3.up;
        headF = Quaternion.Inverse(hd.rotation) * Vector3.forward;
    }
}
