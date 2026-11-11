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
    // Team accents leave most linen and leather natural; the archer's coat (only that set uses LEATHER2), a dye
    // on the dark leather (the archer's shoulders seen from the camera; boots and straps elsewhere) and the helmet plume
    // carry the team too. On the weapons shader only a shield's wood face does (the pike shaft, bow and axe handle share
    // that wood region but are other renderers).
    private static readonly int Cloth3Id = Shader.PropertyToID("_CLOTH3COLOR");
    private static readonly int Leather2Id = Shader.PropertyToID("_LEATHER2COLOR");
    private static readonly int Leather3Id = Shader.PropertyToID("_LEATHER3COLOR");
    private static readonly int PlumeId = Shader.PropertyToID("_FEATHERS1COLOR");
    private static readonly int WoodId = Shader.PropertyToID("_WOOD1COLOR");
    private static MaterialPropertyBlock block, maskBlock, shieldBlock;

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
        maskBlock.SetColor(Cloth1Id, team * 0.85f);
        maskBlock.SetColor(Cloth2Id, Color.Lerp(team,new Color(.8f,.72f,.55f),.18f));
        maskBlock.SetColor(ArmsId, team);
        maskBlock.SetColor(PlumeId, team);
        shieldBlock ??= new MaterialPropertyBlock();
        shieldBlock.SetColor(WoodId, team * 0.8f);
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
        {
            var mat = r.sharedMaterial;
            if (r.name.EndsWith("_Team")) r.SetPropertyBlock(block);
            else if (mat == null) continue;
            else if (mat.HasProperty(Cloth1Id))
            {
                maskBlock.SetColor(Cloth3Id, Color.Lerp(mat.GetColor(Cloth3Id), team, 0.20f));
                maskBlock.SetColor(Leather2Id, Color.Lerp(mat.GetColor(Leather2Id), team, 0.16f));
                maskBlock.SetColor(Leather3Id, Color.Lerp(mat.GetColor(Leather3Id), team, 0.08f));
                r.SetPropertyBlock(maskBlock);
            }
            else if (r.name.Contains("Shield") && mat.HasProperty(WoodId)) r.SetPropertyBlock(shieldBlock);
        }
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
