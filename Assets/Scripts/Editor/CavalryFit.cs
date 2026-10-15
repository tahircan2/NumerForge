using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// OV-19 rider/horse fit for the Quaternius horse. The horse's skin in its Idle pose is measured in unit-root metres:
/// the back's topline, barrel sections by rays from the barrel axis, side profiles. From it come the saddle point, the
/// rider's seat (pelvis resting on the saddle), a muscle-space leg solve that lays thighs and shins along the barrel with
/// the feet in stirrups, and the tack itself (saddle, flaps, team cloth, pad, girth, stirrups) skinned to the horse's own
/// bones with the weights of the nearest horse vertex, so it moves with the gallop instead of floating over it.
/// </summary>
public static class CavalryFit
{
    public const string HorseFile = "Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx";

    // Rider (rig metres): capsule radii of the armoured thigh/shin/boot, pelvis depth below the hip joint on a saddle.
    const float ThighR = 0.085f, ShinR = 0.06f, FootR = 0.05f;
    // Horse (unit metres): saddle seat above the back, clearance kept between a leg and the horse/flaps.
    public const float SeatLift = 0.04f, Clear = 0.03f;

    public sealed class Horse
    {
        public Vector3[] tri;                                 // unit-root metres, Idle pose, 3 per triangle
        public Vector3[] verts; public BoneWeight[] weights;  // idle-pose skin vertices (unit metres) and their weights
        public SkinnedMeshRenderer smr; public Transform unit;
        public float saddleZ;
        float[,] side; float z0, y0; const float Step = 0.025f; int nz, ny;

        /// <summary>Measures a horse instance already posed (Idle) under <paramref name="unitRoot"/>.</summary>
        public Horse(SkinnedMeshRenderer horseSkin, Transform unitRoot)
        {
            smr = horseSkin; unit = unitRoot;
            var baked = new Mesh();
            smr.BakeMesh(baked);
            Matrix4x4 m = unit.worldToLocalMatrix * Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            verts = baked.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            weights = smr.sharedMesh.boneWeights;
            var idx = baked.triangles;
            tri = idx.Select(i => verts[i]).ToArray();
            UnityEngine.Object.DestroyImmediate(baked);

            // Saddle: the low point of the topline between withers and croup, nudged a hand forward toward the withers.
            float best = float.MaxValue;
            for (float z = -0.35f; z <= 0.35f; z += 0.02f) { float t = Top(0f, z); if (t > 0f && t < best) { best = t; saddleZ = z; } }
            saddleZ += 0.04f;

            z0 = -1.2f; y0 = 0.4f; nz = Mathf.CeilToInt(2.6f / Step); ny = Mathf.CeilToInt(1.8f / Step);
            side = new float[nz, ny];
            for (int i = 0; i < nz; i++)
                for (int j = 0; j < ny; j++)
                {
                    float z = z0 + i * Step, y = y0 + j * Step;
                    var h = Ray(new Vector3(3f, y, z), Vector3.left);
                    side[i, j] = h.HasValue ? h.Value.x : 0f;   // the horse is left/right symmetric
                }
        }

        public Vector3? Ray(Vector3 o, Vector3 d)
        {
            float best = float.MaxValue;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = tri[i], e1 = tri[i + 1] - a, e2 = tri[i + 2] - a, p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det; Vector3 s = o - a;
                float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(d, q) * inv; if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t > 1e-4f && t < best) best = t;
            }
            return best < float.MaxValue ? o + d * best : (Vector3?)null;
        }

        public float Top(float x, float z) { var h = Ray(new Vector3(x, 5f, z), Vector3.down); return h.HasValue ? h.Value.y : 0f; }
        public float Belly(float z) { var h = Ray(new Vector3(0f, -1f, z), Vector3.up); return h.HasValue ? h.Value.y : 0f; }

        /// <summary>Half width of the horse at (z, y); 0 where nothing of the horse is at that height.</summary>
        public float Side(float z, float y)
        {
            float fi = (z - z0) / Step, fj = (y - y0) / Step;
            int i = Mathf.Clamp(Mathf.FloorToInt(fi), 0, nz - 2), j = Mathf.Clamp(Mathf.FloorToInt(fj), 0, ny - 2);
            if (fi < 0f || fj < 0f || fi > nz - 1 || fj > ny - 1) return 0f;
            float a = fi - i, b = fj - j;
            // a missing sample (beyond the body) must not average a corner away: use the widest neighbour there
            float s00 = side[i, j], s10 = side[i + 1, j], s01 = side[i, j + 1], s11 = side[i + 1, j + 1];
            if (s00 * s10 * s01 * s11 == 0f) return Mathf.Max(Mathf.Max(s00, s10), Mathf.Max(s01, s11));
            return Mathf.Lerp(Mathf.Lerp(s00, s10, a), Mathf.Lerp(s01, s11, a), b);
        }

        /// <summary>Barrel section point at angle θ (0 = top, +90 = the horse's left side) around the barrel axis at z.</summary>
        public Vector3 Section(float z, float thetaDeg, float offset)
        {
            float top = Top(0f, z), belly = Belly(z);
            var c = new Vector3(0f, belly > 0f ? (top + belly) * 0.5f : top - 0.35f, z);
            float r = thetaDeg * Mathf.Deg2Rad;
            var d = new Vector3(-Mathf.Sin(r), Mathf.Cos(r), 0f);
            var h = Ray(c, d) ?? c + d * 0.3f;
            return h + d * offset;
        }

        /// <summary>Skin weights of the horse vertex nearest to a unit-space point.</summary>
        public BoneWeight Nearest(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < verts.Length; i++) { float d = (verts[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return weights[best];
        }
    }

    /// <summary>A temporary horse like the one Mount builds (same scale, Idle pose), measured, then destroyed.</summary>
    public static Horse MeasureTemp(float horseScale)
    {
        var root = new GameObject("FitRoot") { hideFlags = HideFlags.HideAndDontSave };
        var horse = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HorseFile), root.transform);
        horse.transform.localScale = Vector3.one * horseScale;
        Idle().SampleAnimation(horse, 0f);
        var h = new Horse(horse.GetComponentInChildren<SkinnedMeshRenderer>(), root.transform);
        UnityEngine.Object.DestroyImmediate(root);
        return h;
    }

    public static AnimationClip Idle() => AssetDatabase.LoadAllAssetsAtPath(HorseFile).OfType<AnimationClip>().First(c => c.name.EndsWith("|Idle"));

    // ---- rider ---------------------------------------------------------------------------------------------------------------
    static readonly string[] LegMuscles = { "Upper Leg Front-Back", "Upper Leg In-Out", "Upper Leg Twist In-Out", "Lower Leg Stretch", "Lower Leg Twist In-Out", "Foot Up-Down", "Foot Twist In-Out" };

    /// <summary>Unit-space point the rider's hip joint (Hips bone) rests at: pelvis on the saddle seat.</summary>
    public static Vector3 HipsAt(Horse h, float riderScale, float pelvisDrop) =>
        new Vector3(0f, h.Top(0f, h.saddleZ) + SeatLift + pelvisDrop * riderScale, h.saddleZ);

    /// <summary>
    /// Leg muscles that wrap the rider's legs around the barrel, solved in muscle space (so every answer respects the
    /// avatar's joint limits) by coordinate descent: thigh, shin and boot capsules clear the horse and the saddle flaps,
    /// the ankle hangs at the bottom of the barrel just ahead of the hip, toes forward and a little out.
    /// Writes the solution into <paramref name="pose"/> and returns the worst remaining penetration (unit metres).
    /// </summary>
    public static float SolveLegs(UnitStance.Rig rig, ref HumanPose solved, Horse h, float s, float pelvisDrop)
    {
        var pose = solved;   // HumanPose holds its muscles by reference: edits below land in the caller's pose
        string[] names = HumanTrait.MuscleName;
        Vector3 hipsAt = HipsAt(h, s, pelvisDrop);
        float worst = 0f;
        foreach (bool left in new[] { true, false })
        {
            string side = left ? "Left " : "Right ";
            int[] m = LegMuscles.Select(n => Array.IndexOf(names, side + n)).ToArray();
            float[] start = m.Select(i => pose.muscles[i]).ToArray();
            Transform up = rig.Bone(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            Transform knee = rig.Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Transform ankle = rig.Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Transform toes = rig.Bone(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            Transform hips = rig.Bone(HumanBodyBones.Hips);
            float sign = left ? 1f : -1f;   // horse's left is +X in the section angle; the rig's left is -X
            Vector3 U(Vector3 p) => hipsAt + (p - hips.position) * s;
            float Pen(Vector3 a, Vector3 b, float r)
            {
                float sum = 0f, w = 0f;
                for (int k = 1; k <= 5; k++)
                {
                    Vector3 p = U(Vector3.Lerp(a, b, k / 5f));
                    float surf = h.Side(p.z, p.y);
                    if (surf <= 0f) continue;
                    float c = Mathf.Abs(p.x) - surf - r * s - Clear;
                    if (c < 0f) { sum += c * c; w = Mathf.Max(w, -c); }
                }
                worst = Mathf.Max(worst, w);
                return sum;
            }
            float Cost()
            {
                rig.handler.SetHumanPose(ref pose);
                worst = 0f;
                float pen = Pen(up.position, knee.position, ThighR) + Pen(knee.position, ankle.position, ShinR) + Pen(ankle.position, toes.position, FootR);
                Vector3 a = U(ankle.position);
                float belly = h.Belly(hipsAt.z);
                float y = belly + 0.06f, x = h.Side(hipsAt.z + 0.06f, y) + ShinR * s + Clear;
                var target = new Vector3(-sign * x, y, hipsAt.z + 0.06f);
                Vector3 toe = (U(toes.position) - a).normalized, want = new Vector3(-sign * 0.25f, -0.15f, 1f).normalized;
                float reg = 0f;
                for (int i = 0; i < m.Length; i++) reg += (pose.muscles[m[i]] - start[i]) * (pose.muscles[m[i]] - start[i]);
                return 400f * pen + 8f * (a - target).sqrMagnitude + 0.6f * (1f - Vector3.Dot(toe, want)) + 0.02f * reg;
            }
            float best = Cost();
            foreach (float step in new[] { 0.3f, 0.15f, 0.08f, 0.04f, 0.02f, 0.01f })
                for (int pass = 0; pass < 25; pass++)
                {
                    bool improved = false;
                    for (int i = 0; i < m.Length; i++)
                        foreach (float dir in new[] { 1f, -1f })
                        {
                            float old = pose.muscles[m[i]];
                            pose.muscles[m[i]] = Mathf.Clamp(old + dir * step, -1f, 1f);
                            float c = Cost();
                            if (c < best - 1e-6f) { best = c; improved = true; }
                            else pose.muscles[m[i]] = old;
                        }
                    if (!improved) break;
                }
            Cost();
        }
        rig.handler.SetHumanPose(ref pose);
        solved = pose;
        return worst;
    }

    /// <summary>Depth of the seat contact below the hip joint (rig metres) in the current pose: lowest pelvis/thigh-root vertex.</summary>
    public static float PelvisDrop(UnitStance.Rig rig, string legsPart)
    {
        var smr = rig.go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == legsPart);
        var baked = new Mesh();
        smr.BakeMesh(baked);
        Transform hips = rig.Bone(HumanBodyBones.Hips);
        float lowest = 0f;
        foreach (var v in baked.vertices)
        {
            Vector3 p = smr.transform.position + smr.transform.rotation * v;
            Vector3 d = p - hips.position;
            if (Mathf.Abs(d.x) < 0.1f && Mathf.Abs(d.z) < 0.1f) lowest = Mathf.Min(lowest, d.y);
        }
        UnityEngine.Object.DestroyImmediate(baked);
        return -lowest;
    }

    // ---- tack ----------------------------------------------------------------------------------------------------------------
    public sealed class Part { public string name; public string material; public Mesh mesh; }

    /// <summary>
    /// Saddle, flaps, team cloth, felt pad, girth (sections of the barrel) and stirrups under the given feet (unit metres),
    /// as meshes in the horse skin's bind space, weighted like the nearest horse vertex.
    /// </summary>
    public static List<Part> Tack(Horse h, float riderScale, Vector3 footL, Vector3 footR)
    {
        float z = h.saddleZ, k = riderScale / 1.22f;   // tack sized to the rider it carries
        var parts = new List<Part>();
        // team cloth: from in front of the saddle to well behind it, down the ribs; bottom corners rounded
        parts.Add(Skin(h, "Blanket_Team", "white", Cloth(h, z - 0.05f * k, 0.78f * k, 104f, 0.022f, 0.035f)));
        parts.Add(Skin(h, "Pad", "leather_dark", Cloth(h, z - 0.05f * k, 0.86f * k, 110f, 0.014f, 0.03f)));
        parts.Add(Skin(h, "Saddle", "leather", Saddle(h, z, k)));
        parts.Add(Skin(h, "Flaps", "leather", Flaps(h, z, k)));
        parts.Add(Skin(h, "Girth", "leather_dark", Band(h, z + 0.16f * k, 0.065f * k, 60f, 300f, 0.03f)));
        parts.Add(Skin(h, "Stirrups", "iron", Stirrups(h, z, k, footL, footR, out var straps)));
        parts.Add(Skin(h, "Leathers", "leather_dark", straps));
        return parts;
    }

    // Surface sheet over (z, θ) with its normal side out; both faces drawn (a cloth is seen from below at the hem).
    sealed class Sheet { public List<Vector3> v = new List<Vector3>(); public List<int> t = new List<int>(); }

    static Sheet Grid(int nu, int nv, Func<int, int, Vector3> at, bool twoSided)
    {
        var s = new Sheet();
        for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++) s.v.Add(at(i, j));
        for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = j * (nu + 1) + i, b = a + 1, c = a + nu + 1, d = c + 1;
                s.t.AddRange(new[] { a, c, b, b, c, d });
            }
        if (twoSided)
        {
            int n = s.v.Count, m = s.t.Count;
            s.v.AddRange(s.v.ToArray());
            for (int i = 0; i < m; i += 3) s.t.AddRange(new[] { s.t[i] + n, s.t[i + 2] + n, s.t[i + 1] + n });
        }
        return s;
    }

    static Sheet Join(params Sheet[] all)
    {
        var s = new Sheet();
        foreach (var x in all) { int o = s.v.Count; s.v.AddRange(x.v); s.t.AddRange(x.t.Select(i => i + o)); }
        return s;
    }

    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

    // Cloth draped over the back: θ sweeps the barrel side to side, offset grows toward the hem as cloth falls away.
    static Sheet Cloth(Horse h, float zc, float length, float thetaMax, float offset, float hemFall)
    {
        const int nu = 20, nv = 26;
        return Grid(nu, nv, (i, j) =>
        {
            float th = Mathf.Lerp(-thetaMax, thetaMax, i / (float)nu);
            float edge = Smooth(0.7f, 1f, Mathf.Abs(th) / thetaMax);
            float half = length * 0.5f * (1f - 0.22f * edge);
            float zz = Mathf.Lerp(zc - half, zc + half, j / (float)nv);
            return h.Section(zz, th, offset + hemFall * edge);
        }, true);
    }

    // Seat: low in the middle, pommel and cantle rising at the ends and narrowing; side walls close it onto the cloth.
    static Sheet Saddle(Horse h, float zc, float k)
    {
        const int nu = 14, nv = 16;
        float th = 52f, half = 0.24f * k;
        Vector3 At(int i, int j, bool top)
        {
            float a = Mathf.Lerp(-th, th, i / (float)nu), w = Mathf.Lerp(-1f, 1f, j / (float)nv);
            float narrow = 1f - Smooth(0.25f, 1f, Mathf.Abs(a) / th);
            float lift = 0.035f + (0.11f * Smooth(0.5f, 1f, w) + 0.085f * Smooth(0.5f, 1f, -w)) * narrow - 0.012f * (1f - w * w);
            return h.Section(zc + w * half, a, top ? 0.03f + lift * k : 0.03f);
        }
        var topS = Grid(nu, nv, (i, j) => At(i, j, true), false);
        var walls = new List<Sheet>();
        // four rims from the seat down to the cloth
        walls.Add(Grid(nu, 1, (i, j) => At(i, 0, j == 1), true));
        walls.Add(Grid(nu, 1, (i, j) => At(i, nv, j == 1), true));
        walls.Add(Grid(nv, 1, (i, j) => At(0, i, j == 1), true));
        walls.Add(Grid(nv, 1, (i, j) => At(nu, i, j == 1), true));
        return Join(new[] { topS }.Concat(walls).ToArray());
    }

    // Leather flaps under the rider's thighs, either side of the seat.
    static Sheet Flaps(Horse h, float zc, float k)
    {
        Sheet Flap(float sgn) => Grid(6, 8, (i, j) =>
        {
            float a = sgn * Mathf.Lerp(42f, 86f, i / 6f), w = j / 8f;
            float round = Smooth(0.6f, 1f, i / 6f);
            float zz = Mathf.Lerp(zc - 0.13f * k * (1f - 0.3f * round), zc + 0.17f * k * (1f - 0.3f * round), w);
            return h.Section(zz, a, 0.034f + 0.01f * i / 6f);
        }, true);
        return Join(Flap(1f), Flap(-1f));
    }

    // Strap around the barrel at z between two section angles (degrees, 0 = top, through the belly at 180).
    static Sheet Band(Horse h, float zc, float width, float from, float to, float offset) =>
        Grid(24, 1, (i, j) => h.Section(zc + (j - 0.5f) * width, Mathf.Lerp(from, to, i / 24f), offset), true);

    static Sheet Stirrups(Horse h, float zc, float k, Vector3 footL, Vector3 footR, out Sheet straps)
    {
        var irons = new List<Sheet>(); var leathers = new List<Sheet>();
        foreach (var (foot, sgn) in new[] { (footL, 1f), (footR, -1f) })
        {
            // tread under the ball of the foot, two bars up to the eye the leather hangs from
            Vector3 tread = foot + new Vector3(0f, -0.045f * k, 0f), eye = tread + new Vector3(0f, 0.16f * k, 0f);
            float w = 0.075f * k;
            irons.Add(Box(tread, new Vector3(w * 2f, 0.012f * k, 0.07f * k)));
            irons.Add(Bar(tread + new Vector3(w, 0f, 0f), eye + new Vector3(0.012f * k, 0f, 0f), 0.012f * k));
            irons.Add(Bar(tread - new Vector3(w, 0f, 0f), eye - new Vector3(0.012f * k, 0f, 0f), 0.012f * k));
            Vector3 hang = h.Section(zc + 0.02f * k, sgn * 48f, 0.045f);
            leathers.Add(Bar(hang, eye, 0.018f * k, 0.006f));
        }
        straps = Join(leathers.ToArray());
        return Join(irons.ToArray());
    }

    static Sheet Box(Vector3 c, Vector3 size)
    {
        var s = new Sheet();
        Vector3 e = size * 0.5f;
        foreach (var (n, u, v) in new[] { (Vector3.right, Vector3.up, Vector3.forward), (Vector3.left, Vector3.forward, Vector3.up), (Vector3.up, Vector3.forward, Vector3.right),
            (Vector3.down, Vector3.right, Vector3.forward), (Vector3.forward, Vector3.right, Vector3.up), (Vector3.back, Vector3.up, Vector3.right) })
        {
            int o = s.v.Count;
            Vector3 f = c + Vector3.Scale(n, e), du = Vector3.Scale(u, e), dv = Vector3.Scale(v, e);
            s.v.AddRange(new[] { f - du - dv, f + du - dv, f - du + dv, f + du + dv });
            s.t.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 });
        }
        return s;
    }

    // Square-section bar from a to b; thickness < 0 = width, a flat strap when depth is given.
    static Sheet Bar(Vector3 a, Vector3 b, float width, float depth = -1f)
    {
        if (depth < 0f) depth = width;
        Vector3 d = b - a, side = Vector3.Cross(d, Vector3.forward).normalized;
        if (side.sqrMagnitude < 0.5f) side = Vector3.right;
        Vector3 fwd = Vector3.Cross(side, d).normalized;
        var s = new Sheet();
        Vector3[] ring = { side * width * 0.5f + fwd * depth * 0.5f, -side * width * 0.5f + fwd * depth * 0.5f, -side * width * 0.5f - fwd * depth * 0.5f, side * width * 0.5f - fwd * depth * 0.5f };
        for (int i = 0; i < 4; i++)
        {
            int o = s.v.Count;
            Vector3 p = ring[i], q = ring[(i + 1) % 4];
            s.v.AddRange(new[] { a + p, a + q, b + p, b + q });
            s.t.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 });
        }
        return s;
    }

    /// <summary>Turns unit-space geometry into a mesh in the horse skin's bind space, skinned like the nearest horse vertex.</summary>
    static Part Skin(Horse h, string name, string material, Sheet s)
    {
        var bones = h.smr.bones; var bind = h.smr.sharedMesh.bindposes;
        var verts = new Vector3[s.v.Count]; var bw = new BoneWeight[s.v.Count];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 world = h.unit.TransformPoint(s.v[i]);
            var w = h.Nearest(s.v[i]);
            bw[i] = w;
            // linear blend skinning is linear in the vertex: invert the blended matrix of the idle pose
            Matrix4x4 m = Add(Add(Scale(bones[w.boneIndex0].localToWorldMatrix * bind[w.boneIndex0], w.weight0), Scale(bones[w.boneIndex1].localToWorldMatrix * bind[w.boneIndex1], w.weight1)),
                Add(Scale(bones[w.boneIndex2].localToWorldMatrix * bind[w.boneIndex2], w.weight2), Scale(bones[w.boneIndex3].localToWorldMatrix * bind[w.boneIndex3], w.weight3)));
            verts[i] = m.inverse.MultiplyPoint3x4(world);
        }
        var mesh = new Mesh { name = "PF_UNIT_Cavalry_" + name };
        mesh.vertices = verts;
        mesh.triangles = s.t.ToArray();
        mesh.boneWeights = bw;
        mesh.bindposes = bind;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return new Part { name = name, material = material, mesh = mesh };
    }

    /// <summary>One skinned mesh, one submesh per group (same bind poses: all tack is weighted to the horse skeleton).</summary>
    public static Mesh Merge(string name, Mesh[][] groups)
    {
        var verts = new List<Vector3>(); var weights = new List<BoneWeight>(); var subs = new List<int[]>();
        foreach (var group in groups)
        {
            var tris = new List<int>();
            foreach (var m in group)
            {
                int o = verts.Count;
                verts.AddRange(m.vertices); weights.AddRange(m.boneWeights);
                tris.AddRange(m.triangles.Select(i => i + o));
            }
            subs.Add(tris.ToArray());
        }
        var mesh = new Mesh { name = "PF_UNIT_Cavalry_" + name };
        mesh.SetVertices(verts);
        mesh.subMeshCount = subs.Count;
        for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
        mesh.boneWeights = weights.ToArray();
        mesh.bindposes = groups[0][0].bindposes;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        foreach (var m in groups.SelectMany(g => g)) UnityEngine.Object.DestroyImmediate(m);
        return mesh;
    }

    static Matrix4x4 Scale(Matrix4x4 m, float w) { for (int i = 0; i < 16; i++) m[i] *= w; return m; }
    static Matrix4x4 Add(Matrix4x4 a, Matrix4x4 b) { for (int i = 0; i < 16; i++) a[i] += b[i]; return a; }
}
