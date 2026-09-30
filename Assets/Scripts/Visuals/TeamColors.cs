using UnityEngine;

/// <summary>
/// The one source of team colours for world visuals. Renderers opt in by name (see docs/assets/ART_PIPELINE.md §5);
/// the tint goes through one shared property block so materials stay shared and batchable.
/// </summary>
public static class TeamColors
{
    public static readonly Color Player1 = new Color(0.25f, 0.45f, 0.95f);
    public static readonly Color Player2 = new Color(0.90f, 0.25f, 0.20f);

    private const float TintStrength = 0.65f;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static MaterialPropertyBlock block;

    public static Color Of(string teamId) => teamId == "Player2" ? Player2 : Player1;

    /// <summary>Suffix of a model whose team colour is baked into the pack (KayKit blue/red variants).</summary>
    public static string Variant(string teamId) => teamId == "Player2" ? "Red" : "Blue";

    public static void Apply(GameObject visual, string teamId)
    {
        block ??= new MaterialPropertyBlock();
        block.SetColor(ColorId, Color.Lerp(Color.white, Of(teamId), TintStrength));
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
            if (IsTeamRenderer(r.name)) r.SetPropertyBlock(block);
    }

    // ponytail: _Cape/_Body/_Roof are the legacy KayKit names; drop them when V2 deletes the legacy characters.
    private static bool IsTeamRenderer(string n) =>
        n.EndsWith("_Team") || n.EndsWith("_Cape") || n.EndsWith("_Body") || n.EndsWith("_Roof");
}
