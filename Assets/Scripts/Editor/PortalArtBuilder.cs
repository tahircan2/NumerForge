using UnityEditor;
using UnityEngine;

/// <summary>
/// Contested-centre portal from the PolyArt Ancient Village MagicBall texture (its shader-graph material is URP/HDRP
/// only, so the glow is rebuilt on Built-in additive particle shaders), ringed by Polytope menhirs. Visual only.
/// </summary>
public static class PortalArtBuilder
{
    private const string Ball = "Assets/Art/Source/PolyArt/MagicBall.png";
    private const string Rocks = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs/Rocks/";

    [MenuItem("Tools/CSE377/Art/Build Portal")]
    public static void Build()
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Ball);
        var glowTex = Generate("T_Portal_Glow", false);
        var swirlTex = Generate("T_Portal_Swirl", true);
        var root = new GameObject("PF_MAP_Portal");

        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f;
            Piece(root.transform, i % 2 == 0 ? "PT_Menhir_Rock_02" : "PT_Generic_Rock_01", i % 2 == 0 ? 3.4f : 1.3f,
                Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 3.6f), a + 90f);
        }

        var runes = Quad(root.transform, "RuneCircle", Mat("M_Portal_Runes", AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Resources/VFX/M_R9_SelectCircle.mat").mainTexture, new Color(0.5f, 0.8f, 1f) * 2.5f), 7.2f);
        runes.localPosition = new Vector3(0f, 0.08f, 0f);
        runes.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var hub = new GameObject("Hub").transform;
        hub.SetParent(root.transform, false);
        hub.localPosition = new Vector3(0f, 2.1f, 0f);

        var coreMat = Mat("M_Portal_Core", glowTex, new Color(0.45f, 0.65f, 1f) * 1.6f);
        var core = Quad(hub, "Core", coreMat, 1f);
        var swirlMat = Mat("M_Portal_Swirl", swirlTex, new Color(0.8f, 0.5f, 1f) * 1.2f);
        var a2 = Quad(hub, "SwirlA", swirlMat, 4.2f);
        var b2 = Quad(hub, "SwirlB", swirlMat, 3.4f);
        foreach (var q in new[] { core, a2, b2 }) q.gameObject.AddComponent<Billboard>();

        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(hub, false);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point; light.color = new Color(0.55f, 0.6f, 1f); light.range = 14f; light.intensity = 2.4f;
        light.shadows = LightShadows.None;

        var ps = new GameObject("Motes").AddComponent<ParticleSystem>();
        ps.transform.SetParent(root.transform, false);
        ps.transform.localPosition = new Vector3(0f, 0.2f, 0f);
        var main = ps.main;
        main.startLifetime = 3.5f; main.startSpeed = 0.5f; main.startSize = 0.18f; main.maxParticles = 120;
        main.startColor = new Color(0.7f, 0.8f, 1f, 0.9f); main.gravityModifier = -0.05f;
        var em = ps.emission; em.rateOverTime = 30f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 3.2f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mat("M_Portal_Mote", tex, Color.white);

        var fx = root.AddComponent<PortalFx>();
        fx.core = core; fx.swirlA = a2; fx.swirlB = b2; fx.runes = runes; fx.glow = light;

        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Art/Resources/Map/PF_MAP_Portal.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("[PortalArtBuilder] PF_MAP_Portal built.");
    }

    // Soft radial glow, or the same glow carved into spiral arms; additive, so black is transparent.
    private static Texture2D Generate(string name, bool arms)
    {
        const int n = 256;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                float v = Mathf.Pow(Mathf.Clamp01(1f - r), arms ? 1.2f : 2.2f) * (1f - Mathf.Clamp01(r - 0.9f) * 10f);
                if (arms) v *= Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Mathf.Atan2(dy, dx) * 3f + r * 9f), 2f) * 1.6f;
                px[y * n + x] = new Color(v, v, v, v);
            }
        t.SetPixels(px);
        t.Apply();
        string path = "Assets/Art/Textures/" + name + ".png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.alphaIsTransparency = false; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Transform Quad(Transform parent, string name, Material mat, float size)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        q.transform.SetParent(parent, false);
        q.transform.localScale = Vector3.one * size;
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return q.transform;
    }

    private static Material Mat(string name, Texture tex, Color tint)
    {
        string path = "Assets/Art/Resources/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Legacy Shaders/Particles/Additive")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Legacy Shaders/Particles/Additive");
        m.mainTexture = tex;
        m.SetColor("_TintColor", tint * 0.5f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void Piece(Transform parent, string file, float height, Vector3 pos, float yaw)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Rocks + file + ".prefab"), parent);
        var b = new Bounds(); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("LOD1") || r.name.EndsWith("LOD2")) continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        go.transform.localScale = Vector3.one * (height / Mathf.Max(b.size.y, 0.001f));
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }
}
