using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using static IconArtBuilder;

/// <summary>
/// V12 branding (asset plan v3.0 §18): the İki Masa emblem drawn flat into Resources/UI/Icons/Logo.png (lobby and loading
/// screen), the same emblem as the 256 px Windows application icon, and Resources/UI/Credits.txt from docs/assets/LICENSES.md.
/// </summary>
public static class BrandingArtBuilder
{
    private const string AppIconPath = "Assets/Art/AppIcon.png";
    private const string CreditsPath = "Assets/Art/Resources/UI/Credits.txt";

    [MenuItem("Tools/CSE377/Art/Build V12 Branding")]
    public static void Build()
    {
        var emblem = Emblem(512);
        Save("Logo", emblem);
        File.WriteAllBytes(AppIconPath, Emblem(256).EncodeToPNG());
        File.WriteAllText(CreditsPath, Credits());
        AssetDatabase.Refresh();
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Standalone, Enumerable.Repeat(icon, PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Application).Length).ToArray(), IconKind.Application);
        Debug.Log("[BrandingArtBuilder] V12 logo, app icon, credits built");
    }

    // Two tables facing across a centre line, inside a gold ring: the game's "two desks" and a rune-circle cue.
    private static Texture2D Emblem(int size)
    {
        var c = new IconArtBuilder.Canvas(size);
        var gold = UiTheme.Gold;
        var wood = new Color(0.11f, 0.085f, 0.06f);
        var blue = new Color(0.27f, 0.47f, 0.85f);
        var red = new Color(0.78f, 0.25f, 0.22f);
        c.Disc(V(.5f, .5f), .48f, gold);
        c.Disc(V(.5f, .5f), .44f, wood);
        c.Ring(V(.5f, .5f), .38f, .02f, gold);
        c.Box(V(.22f, .2f), V(.78f, .27f), blue);   // near table
        c.Box(V(.22f, .73f), V(.78f, .8f), red);    // far table
        c.Box(V(.44f, .27f), V(.48f, .45f), blue);  // near legs and rune bar
        c.Box(V(.52f, .27f), V(.56f, .45f), blue);
        c.Box(V(.44f, .55f), V(.48f, .73f), red);
        c.Box(V(.52f, .55f), V(.56f, .73f), red);
        c.Line(V(.28f, .5f), V(.72f, .5f), .03f, gold);
        c.Poly(.03f, gold, V(.5f, .43f), V(.43f, .5f), V(.5f, .57f), V(.57f, .5f), V(.5f, .43f));
        return c.ToTexture();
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
        return "İki Masa — CSE-377\n\n" + string.Join("\n", lines) + "\n";
    }
}
