using UnityEngine;

/// <summary>
/// The one source of team colours for world visuals. Renderers opt in by name (see docs/assets/ART_PIPELINE.md §5);
/// the tint goes through one shared property block so materials stay shared and batchable.
/// </summary>
public static class TeamColors
{
    public static readonly Color Player1 = new Color(0.25f, 0.45f, 0.95f);
    public static readonly Color Player2 = new Color(0.90f, 0.25f, 0.20f);

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    // OV-02: Polytope armor shader paints cloth and coat of arms from a mask; those two colours are the team colour.
    private static readonly int Cloth1Id = Shader.PropertyToID("_CLOTH1COLOR");
    private static readonly int Cloth2Id = Shader.PropertyToID("_CLOTH2COLOR");
    private static readonly int ArmsId = Shader.PropertyToID("_COATOFARMSCOLOR");
    private static MaterialPropertyBlock block, maskBlock;

    public static Color Of(string teamId) => teamId == "Player2" ? Player2 : Player1;
    public static string PlayerLabel(string teamId) => teamId == "Player1" ? "P1" : teamId == "Player2" ? "P2" : "-";

    /// <summary>Suffix of a model whose team colour is baked into the pack (KayKit blue/red variants).</summary>
    public static string Variant(string teamId) => teamId == "Player2" ? "Red" : "Blue";

    /// <summary>Team parts are painted flat team colour: an atlas colour times a tint turns muddy (red cape × blue).</summary>
    public static void Apply(GameObject visual, string teamId)
    {
        block ??= new MaterialPropertyBlock();
        block.SetColor(ColorId, Of(teamId));
        block.SetTexture(MainTexId, Texture2D.whiteTexture);
        maskBlock ??= new MaterialPropertyBlock();
        Color team = Of(teamId);
        maskBlock.SetColor(Cloth1Id, team);
        maskBlock.SetColor(Cloth2Id, team * 0.7f);
        maskBlock.SetColor(ArmsId, team);
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
            if (r.name.EndsWith("_Team")) r.SetPropertyBlock(block);
            else if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(Cloth1Id)) r.SetPropertyBlock(maskBlock);
    }

    /// <summary>Multiplies the colour of the non-team parts, e.g. to tell a reused model apart.</summary>
    public static void Tint(GameObject visual, Color tint)
    {
        var tintBlock = new MaterialPropertyBlock();
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("_Team")) continue;
            r.GetPropertyBlock(tintBlock); // keep a team mask colour already on this renderer
            tintBlock.SetColor(ColorId, tint);
            r.SetPropertyBlock(tintBlock);
        }
    }
}
