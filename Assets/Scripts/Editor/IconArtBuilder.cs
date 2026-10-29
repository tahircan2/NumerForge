using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V11 icons (asset plan v3.0 §14) into Resources/UI/Icons, loaded by <see cref="UiTheme.Icon"/>: Unit_/Bld_ portraits
/// rendered from the real prefabs (idle pose, orthographic camera, transparent), and drawn flat glyphs for the 7
/// operations (Op_, white so the UI tints them), 3 age badges (Age_) and 4 weather icons (Weather_).
/// </summary>
public static class IconArtBuilder
{
    private const string Out = "Assets/Art/Resources/UI/Icons/";
    private const int Size = 128;
    private const int SS = 4; // glyph supersampling

    [MenuItem("Tools/CSE377/Art/Build V11 Icons")]
    public static void Build()
    {
        Directory.CreateDirectory(Out);
        foreach (var t in System.Enum.GetNames(typeof(UnitType))) BuildUnitIcon(t);
        foreach (var t in System.Enum.GetNames(typeof(BuildingType)))
            Save("Bld_" + t, Render($"Assets/Art/Resources/Buildings/PF_BLD_{t}_Blue.prefab", bust: false, pitch: 28f, yaw: 150f));
        BuildGlyphs();
        AssetDatabase.Refresh();
        Debug.Log("[IconArtBuilder] V11 icons built");
    }

    public static void BuildUnitIcon(string t)
    {
        Save("Unit_" + t, Render($"Assets/Art/Resources/Units/PF_UNIT_{t}.prefab", bust: t != "Cavalry" && t != "Siege", pitch: 8f,
            yaw: t is "Cavalry" or "Siege" ? 135f : 165f));
        AssetDatabase.Refresh();
    }

    public static void BuildBuildingIcon(string type)
    {
        Save("Bld_" + type, Render($"Assets/Art/Resources/Buildings/PF_BLD_{type}_Blue.prefab", bust: false, pitch: 28f, yaw: 150f));
        AssetDatabase.Refresh();
    }

    private static Texture2D Render(string prefab, bool bust, float pitch, float yaw)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab));
        go.transform.position = new Vector3(0f, -1000f, 0f);
        // Humanoid clips only pose through a running Animator (SampleAnimation leaves a T-pose): settle the real idle state.
        foreach (var a in go.GetComponentsInChildren<Animator>())
        {
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            a.applyRootMotion = false;
            a.Rebind();
            for (int i = 0; i < 6; i++) a.Update(0.25f);
        }
        foreach (var m in go.GetComponentsInChildren<MonoBehaviour>()) m.enabled = false;

        var rs = go.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer or SkinnedMeshRenderer && r.enabled).ToArray();
        // A skinned renderer's stored bounds are the rig's rest extents (arms out); the posed mesh is what must fit the frame.
        Bounds PosedBounds(Renderer r)
        {
            if (r is not SkinnedMeshRenderer sk) return r.bounds;
            var baked = new Mesh();
            sk.BakeMesh(baked, true);
            var m = sk.transform.localToWorldMatrix;
            var pb = new Bounds(m.MultiplyPoint3x4(baked.vertices[0]), Vector3.zero);
            foreach (var v in baked.vertices) pb.Encapsulate(m.MultiplyPoint3x4(v));
            Object.DestroyImmediate(baked);
            return pb;
        }
        // Framing follows the bodies; a pike or staff towering over the head must not shrink the portrait.
        var framing = rs.Where(r => r is SkinnedMeshRenderer).ToArray();
        if (framing.Length == 0) framing = rs;
        var b = PosedBounds(framing[0]);
        foreach (var r in framing) b.Encapsulate(PosedBounds(r));
        if (bust) // head and shoulders: the top 45 % of a standing figure
        {
            float top = b.max.y, h = b.size.y * 0.45f;
            b = new Bounds(new Vector3(b.center.x, top - h * 0.5f, b.center.z), new Vector3(b.size.x, h, b.size.z));
        }

        var camGo = new GameObject("IconCam");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 200f;
        var rot = Quaternion.Euler(pitch, yaw, 0f);
        camGo.transform.rotation = rot;
        // Fit the projected box, not its longest axis, so a side-on siege engine still fills the frame.
        Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
            var q = new Vector2(Vector3.Dot(corner - b.center, rot * Vector3.right), Vector3.Dot(corner - b.center, rot * Vector3.up));
            lo = Vector2.Min(lo, q);
            hi = Vector2.Max(hi, q);
        }
        cam.orthographicSize = Mathf.Max(hi.x - lo.x, hi.y - lo.y) * 0.5f * 1.08f;
        var mid = (lo + hi) * 0.5f;
        camGo.transform.position = b.center + rot * (Vector3)mid - camGo.transform.forward * 60f;

        var lightGo = new GameObject("IconLight");
        lightGo.AddComponent<Light>().type = LightType.Directional;
        lightGo.transform.rotation = Quaternion.Euler(45f, yaw + 150f, 0f);

        var ambient = (RenderSettings.ambientMode, RenderSettings.ambientLight);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.62f, 0.60f, 0.58f);

        var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 4;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        RenderTexture.ReleaseTemporary(rt);

        (RenderSettings.ambientMode, RenderSettings.ambientLight) = ambient;
        Object.DestroyImmediate(lightGo);
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(go);
        return tex;
    }

    internal static void Save(string name, Texture2D tex)
    {
        File.WriteAllBytes(Out + name + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // ---- drawn glyphs (unit square, y up) -------------------------------------------------------------------------

    internal sealed class Canvas
    {
        private readonly int n;
        private readonly Color[] px;

        public Canvas(int size = Size) { n = size; px = new Color[size * size]; }

        public void Paint(System.Func<Vector2, float> dist, Color c)
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float a = 0f;
                    for (int sy = 0; sy < SS; sy++)
                        for (int sx = 0; sx < SS; sx++)
                        {
                            var p = new Vector2((x + (sx + 0.5f) / SS) / n, (y + (sy + 0.5f) / SS) / n);
                            if (dist(p) <= 0f) a += 1f;
                        }
                    a /= SS * SS;
                    if (a <= 0f) continue;
                    var d = px[y * n + x];
                    float oa = a + d.a * (1f - a);
                    px[y * n + x] = new Color((c.r * a + d.r * d.a * (1f - a)) / oa, (c.g * a + d.g * d.a * (1f - a)) / oa,
                        (c.b * a + d.b * d.a * (1f - a)) / oa, oa);
                }
        }

        public void Line(Vector2 a, Vector2 b, float w, Color c) => Paint(p => Seg(p, a, b) - w * 0.5f, c);
        public void Poly(float w, Color c, params Vector2[] pts) { for (int i = 0; i + 1 < pts.Length; i++) Line(pts[i], pts[i + 1], w, c); }
        public void Disc(Vector2 o, float r, Color c) => Paint(p => (p - o).magnitude - r, c);
        public void Ring(Vector2 o, float r, float w, Color c) => Paint(p => Mathf.Abs((p - o).magnitude - r) - w * 0.5f, c);
        public void Box(Vector2 min, Vector2 max, Color c) =>
            Paint(p => Mathf.Max(min.x - p.x, p.x - max.x, min.y - p.y, p.y - max.y), c);

        public Texture2D ToTexture()
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        private static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }
    }

    internal static Vector2 V(float x, float y) => new Vector2(x, y);

    private static void BuildGlyphs()
    {
        var w = Color.white;
        const float k = 0.11f;
        Glyph("Op_ADD", c => { c.Line(V(.2f, .5f), V(.8f, .5f), k, w); c.Line(V(.5f, .2f), V(.5f, .8f), k, w); });
        Glyph("Op_SUBTRACT", c => c.Line(V(.2f, .5f), V(.8f, .5f), k, w));
        Glyph("Op_MULTIPLY", c => { c.Line(V(.25f, .25f), V(.75f, .75f), k, w); c.Line(V(.25f, .75f), V(.75f, .25f), k, w); });
        Glyph("Op_DIVIDE", c =>
        {
            c.Line(V(.2f, .5f), V(.8f, .5f), k, w);
            c.Disc(V(.5f, .75f), .075f, w);
            c.Disc(V(.5f, .25f), .075f, w);
        });
        Glyph("Op_POWER", c =>
        {
            c.Line(V(.15f, .15f), V(.5f, .6f), k, w); c.Line(V(.15f, .6f), V(.5f, .15f), k, w); // x
            c.Poly(.08f, w, V(.62f, .5f), V(.62f, .82f), V(.72f, .86f), V(.82f, .82f), V(.82f, .5f)); // ⁿ
        });
        Glyph("Op_DERIVATIVE", c =>
        {
            var pts = Enumerable.Range(0, 21).Select(i => { float x = .1f + i * .04f; return V(x, .2f + .6f * x * x); }).ToArray();
            c.Poly(.08f, w, pts);
            c.Line(V(.3f, .2f), V(.9f, .632f), .07f, w); // tangent at x = .6
            c.Disc(V(.6f, .416f), .07f, w);
        });
        Glyph("Op_MEASURE", c =>
        {
            c.Line(V(.15f, .5f), V(.85f, .5f), .07f, w);
            c.Line(V(.15f, .3f), V(.15f, .7f), .07f, w);
            c.Line(V(.85f, .3f), V(.85f, .7f), .07f, w);
            c.Poly(.07f, w, V(.3f, .62f), V(.15f, .5f), V(.3f, .38f));
            c.Poly(.07f, w, V(.7f, .62f), V(.85f, .5f), V(.7f, .38f));
        });

        var gold = UiTheme.Gold;
        var ink = new Color(0.14f, 0.09f, 0.05f);
        for (int age = 1; age <= 3; age++)
        {
            int n = age;
            Glyph("Age_" + n, c =>
            {
                c.Disc(V(.5f, .5f), .46f, ink);
                c.Disc(V(.5f, .5f), .42f, gold);
                c.Ring(V(.5f, .5f), .33f, .03f, ink);
                for (int i = 0; i < n; i++)
                {
                    float x = .5f + (i - (n - 1) * .5f) * .17f;
                    c.Box(V(x - .04f, .3f), V(x + .04f, .7f), ink);
                }
            });
        }

        var sun = new Color(1f, 0.82f, 0.25f);
        var cloud = new Color(0.78f, 0.82f, 0.88f);
        var dark = new Color(0.36f, 0.40f, 0.48f);
        var rain = new Color(0.35f, 0.62f, 0.95f);
        Glyph("Weather_Clear", c => Sun(c, V(.5f, .5f), .2f, sun));
        Glyph("Weather_Rain", c =>
        {
            Cloud(c, V(.5f, .62f), cloud);
            for (int i = 0; i < 3; i++) c.Line(V(.32f + i * .18f, .36f), V(.26f + i * .18f, .14f), .06f, rain);
        });
        Glyph("Weather_Storm", c =>
        {
            Cloud(c, V(.5f, .64f), dark);
            c.Poly(.07f, sun, V(.56f, .44f), V(.42f, .26f), V(.54f, .26f), V(.44f, .08f));
        });
        Glyph("Weather_Heatwave", c =>
        {
            Sun(c, V(.5f, .62f), .17f, new Color(1f, 0.55f, 0.15f));
            var heat = new Color(1f, 0.35f, 0.15f);
            for (int i = 0; i < 2; i++)
            {
                float y = .26f - i * .14f;
                c.Poly(.05f, heat, Enumerable.Range(0, 9).Select(j => V(.15f + j * .1f, y + (j % 2 == 0 ? .04f : -.04f))).ToArray());
            }
        });
    }

    private static void Sun(Canvas c, Vector2 o, float r, Color col)
    {
        c.Disc(o, r, col);
        for (int i = 0; i < 8; i++)
        {
            var d = new Vector2(Mathf.Cos(i * Mathf.PI / 4f), Mathf.Sin(i * Mathf.PI / 4f));
            c.Line(o + d * (r + .06f), o + d * (r + .17f), .06f, col);
        }
    }

    private static void Cloud(Canvas c, Vector2 o, Color col)
    {
        c.Disc(o + V(-.17f, -.03f), .15f, col);
        c.Disc(o + V(.02f, .06f), .2f, col);
        c.Disc(o + V(.2f, -.03f), .14f, col);
        c.Box(o + V(-.17f, -.18f), o + V(.2f, -.03f), col);
    }

    private static void Glyph(string name, System.Action<Canvas> draw)
    {
        var c = new Canvas();
        draw(c);
        Save(name, c.ToTexture());
    }
}
