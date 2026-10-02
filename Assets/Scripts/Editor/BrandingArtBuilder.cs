using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// V12 branding (asset plan v3.0 §18): the NumerForge logo (docs/assets/numerforge_logo.png) written to Resources/UI/Icons/Logo.png (lobby and loading
/// screen), the same emblem as the 256 px Windows application icon, and Resources/UI/Credits.txt from docs/assets/LICENSES.md.
/// </summary>
public static class BrandingArtBuilder
{
    private const string AppIconPath = "Assets/Art/AppIcon.png";
    private const string CreditsPath = "Assets/Art/Resources/UI/Credits.txt";

    private const string LogoSource = "docs/assets/numerforge_logo.png";

    [MenuItem("Tools/CSE377/Art/Build V12 Branding")]
    public static void Build()
    {
        File.WriteAllBytes("Assets/Art/Resources/UI/Icons/Logo.png", Resize(1024).EncodeToPNG());
        File.WriteAllBytes(AppIconPath, Resize(256).EncodeToPNG());
        File.WriteAllText(CreditsPath, Credits());
        AssetDatabase.Refresh();
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Standalone, Enumerable.Repeat(icon, PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application).Length).ToArray(), IconKind.Application);
        Debug.Log("[BrandingArtBuilder] NumerForge logo, app icon, credits built");
    }

    private static Texture2D Resize(int size)
    {
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        src.LoadImage(File.ReadAllBytes(LogoSource));
        var rt = RenderTexture.GetTemporary(size, size, 0);
        Graphics.Blit(src, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(src);
        return tex;
    }

    // One line per pack: "Asset — Creator (License)".
    private static string Credits()
    {
        string Field(string entry, string key) =>
            entry.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key + ":"))?.Substring(key.Length + 1).Trim() ?? "";
        var lines = File.ReadAllText("docs/assets/LICENSES.md").Split("```text")
            .Select(e => e.Split("```")[0])
            .Where(e => Field(e, "Asset") != "") // the blank template and the preamble have no asset
            .Select(e => string.Join(" — ", new[] { Field(e, "Asset"), Field(e, "Creator") }.Where(f => f != "")) + $" ({Field(e, "License").Split('(')[0].Trim()})");
        return "NumerForge — CSE-377\n\n" + string.Join("\n", lines) + "\n";
    }
}
