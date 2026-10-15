using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Animation review sheets: unit prefabs sampled at evenly spaced times of a clip, side by side, rendered in a clean
/// scene (ground, sun, sky). Used to judge poses, grips and the rider's seat frame by frame without Play Mode.
/// </summary>
public static class UnitPreview
{
    public const string Dir = "evaluation/overhaul/AN/";
    public static bool Shadows = true;
    public static System.Action<GameObject> Tweak;   // experiments: runs on each posed unit before the render

    /// <summary>
    /// <paramref name="clip"/> on the rig ("Model"), <paramref name="horse"/> (Quaternius clip name, e.g. "Run", or a clip
    /// asset path) on the Mount.
    /// yaw: unit facing (90 = to the right of the camera). focus: a bone name to frame a close-up instead of the row.
    /// </summary>
    public static string Sheet(string unit, string clip, int n, string file, float yaw = 90f, string horse = null,
        string focus = null, float zoom = 1f, float pitch = 8f, float start = 0f, float end = 1f)
    {
        var all = UnitAnimatorBuilder.LoadClips();
        var horseClips = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Source/Quaternius_FarmAnimals/Characters/Horse.fbx")
            .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name.Substring(c.name.IndexOf('|') + 1));
        AnimationClip c1 = clip == null ? null : all.TryGetValue(clip, out var a) ? a : AssetDatabase.LoadAssetAtPath<AnimationClip>(clip);
        if (clip != null && c1 == null) return "no clip " + clip;
        AnimationClip h1 = horse == null ? null : horseClips.TryGetValue(horse, out var h) ? h : AssetDatabase.LoadAssetAtPath<AnimationClip>(horse);

        var scene = EditorSceneManager.NewPreviewScene();
        var made = new List<GameObject>();
        try
        {
            GameObject Add(GameObject g) { SceneManager_Move(g, scene); made.Add(g); return g; }
            var ground = Add(GameObject.CreatePrimitive(PrimitiveType.Plane));
            ground.transform.localScale = Vector3.one * 20f;
            ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = new Color(0.36f, 0.5f, 0.27f) };
            var sun = Add(new GameObject("Sun")).AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.shadows = Shadows ? LightShadows.Soft : LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var prefab = Resources.Load<GameObject>("Units/PF_UNIT_" + unit);
            float gap = unit == "Cavalry" ? 4.2f : unit == "Siege" ? 4.5f : 2.2f;
            var units = new List<GameObject>();
            for (int i = 0; i < n; i++)
            {
                var g = Add((GameObject)Object.Instantiate(prefab));
                g.transform.SetPositionAndRotation(new Vector3((i - (n - 1) * 0.5f) * gap, 0f, 0f), Quaternion.Euler(0f, yaw, 0f));
                TeamColors.Apply(g, "Player1");
                float u = n == 1 ? start : Mathf.Lerp(start, end, i / (float)(n - 1));
                var rig = g.GetComponentsInChildren<Animator>(true).First(x => x.name == "Model").gameObject;
                var mount = g.GetComponentsInChildren<Animator>(true).FirstOrDefault(x => x.name == "Mount");
                if (h1 != null && mount != null) h1.SampleAnimation(mount.gameObject, u * h1.length);
                if (c1 != null) c1.SampleAnimation(rig, u * c1.length);
                Tweak?.Invoke(g);
                units.Add(g);
            }

            var cam = Add(new GameObject("Cam")).AddComponent<Camera>();
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.84f);
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
            Bounds b = default; bool first = true;
            foreach (var r in units.SelectMany(g => g.GetComponentsInChildren<Renderer>()))
            {
                if (first) b = r.bounds; else b.Encapsulate(r.bounds);
                first = false;
            }
            Vector3 at = b.center, dir = Quaternion.Euler(pitch, 0f, 0f) * Vector3.back;
            float size = Mathf.Max(b.size.x * 0.5f / 1.6f, b.size.y * 0.5f);
            if (focus != null)
            {
                var bone = units[0].GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == focus);
                if (bone != null) at = bone.position;
                size = 0.6f;
            }
            float dist = size / Mathf.Tan(15f * Mathf.Deg2Rad) * 1.08f / zoom;
            cam.transform.position = at - (Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward) * dist;
            cam.transform.LookAt(at);

            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = prev;
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Dir + file + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            return Path.GetFullPath(Dir + file + ".png");
        }
        finally
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// <summary>Play Mode: the game camera's frame (world, fog, post) without the HUD, saved under <see cref="Dir"/>.</summary>
    public static string Capture(string file, int w = 1600, int h = 900)
    {
        var cam = Camera.main;
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
        var prevTarget = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = prevTarget;
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        RenderTexture.active = prev;
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(Dir + file + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        return Path.GetFullPath(Dir + file + ".png");
    }

    static void SceneManager_Move(GameObject g, UnityEngine.SceneManagement.Scene s) => UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, s);
}
