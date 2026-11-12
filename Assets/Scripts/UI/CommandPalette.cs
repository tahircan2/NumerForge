using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// E4: Enter opens a one-line palette. "3 miz" trains 3 Spearmen, "kis" builds a Barracks, "odun" sends idle workers to wood.
/// Local and instant, no model call; text it cannot place goes to the AI Commander like a typed question.
/// </summary>
public class CommandPalette : MonoBehaviour
{
    public enum Kind { None, Train, Build, Gather, Research }
    public struct Intent { public Kind kind; public UnitType unit; public BuildingType building; public ResourceType resource; public string tech; public int count; }

    static readonly (string word, ResourceType type)[] ResourceWords =
    {
        ("odun", ResourceType.Wood), ("wood", ResourceType.Wood),
        ("yemek", ResourceType.Food), ("yiyecek", ResourceType.Food), ("food", ResourceType.Food),
        ("altin", ResourceType.Gold), ("gold", ResourceType.Gold),
    };

    public static string Norm(string s)
    {
        var d = (s ?? "").ToLowerInvariant().Replace('ı', 'i').Normalize(NormalizationForm.FormD);
        var b = new StringBuilder();
        foreach (char c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString().Trim();
    }

    static bool Matches(string query, string name)
    {
        string n = Norm(name);
        if (n.StartsWith(query)) return true;
        foreach (var w in n.Split(' ')) if (w.Length > 0 && w.StartsWith(query)) return true;
        return false;
    }

    /// <summary>Names are the on-screen title and the English enum name; the first prefix match wins (units, buildings, resources).</summary>
    public static Intent Parse(string text, IEnumerable<(UnitType type, string[] names)> units, IEnumerable<(BuildingType type, string[] names)> buildings, IEnumerable<(string key, string[] names)> techs = null)
    {
        var intent = new Intent { count = 1 };
        var parts = Norm(text).Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        int first = 0;
        if (parts.Length > 0 && int.TryParse(parts[0], out int n) && n > 0) { intent.count = Mathf.Min(n, 20); first = 1; }
        string q = string.Join(" ", parts, first, parts.Length - first);
        if (q.Length < 2) return intent;
        foreach (var (type, names) in units)
            foreach (var name in names) if (Matches(q, name)) { intent.kind = Kind.Train; intent.unit = type; return intent; }
        foreach (var (type, names) in buildings)
            foreach (var name in names) if (Matches(q, name)) { intent.kind = Kind.Build; intent.building = type; return intent; }
        if (techs != null)
            foreach (var (key, names) in techs)
                foreach (var name in names) if (Matches(q, name)) { intent.kind = Kind.Research; intent.tech = key; return intent; }
        foreach (var (word, type) in ResourceWords)
            if (word.StartsWith(q)) { intent.kind = Kind.Gather; intent.resource = type; return intent; }
        return intent;
    }

    TMP_InputField field;

    public void Build(GameObject canvas)
    {
        field = UiTheme.Input(canvas, "CommandPalette", new Vector2(0.34f, 0.80f), new Vector2(0.66f, 0.85f), UiText.Format("palette.hint"), UiTheme.SizeBody);
        field.gameObject.SetActive(false);
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || field == null) return;
        if (!field.gameObject.activeSelf)
        {
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && !SelectionManager.IsTypingInField && !EscMenuUI.IsOpen && EscMenuUI.ClosedFrame != Time.frameCount)
            {
                field.text = "";
                field.gameObject.SetActive(true);
                field.ActivateInputField();
            }
            return;
        }
        if (kb.escapeKey.wasPressedThisFrame) Close();
        else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { string t = field.text; Close(); Run(t); }
    }

    void Close()
    {
        field.DeactivateInputField();
        field.gameObject.SetActive(false);
    }

    static void Run(string text)
    {
        var hud = AoEHUDManager.Instance;
        if (hud == null || string.IsNullOrWhiteSpace(text)) return;
        string team = hud.LocalTeam;
        var units = new List<(UnitType, string[])>();
        foreach (var t in AoEHUDManager.ProducibleTypes(team)) units.Add((t, new[] { hud.GetUnitTitle(t), t.ToString() }));
        var buildings = new List<(BuildingType, string[])>();
        foreach (BuildingType bt in System.Enum.GetValues(typeof(BuildingType)))
            if (!GameData.GetBuilding(bt).isStartingBuilding) buildings.Add((bt, new[] { UiText.Translate(bt.ToString()), bt.ToString() }));
        var techs = new List<(string, string[])>();
        foreach (bool researchable in new[] { true, false })
            foreach (var t in GameData.Technologies)
                if (PlayerEconomy.Instance.CanResearch(t.key, team, out _) == researchable) techs.Add((t.key, new[] { UiText.Translate(t.name), t.name }));
        var intent = Parse(text, units, buildings, techs);
        switch (intent.kind)
        {
            case Kind.Train: hud.QuickTrain(intent.unit, intent.count); break;
            case Kind.Build: hud.PaletteBuild(intent.building); break;
            case Kind.Research: hud.ResearchByKey(intent.tech); break;
            case Kind.Gather: hud.SendIdleWorkersTo(intent.resource); break;
            default:
                if (AiCommanderPanel.Instance != null)
                {
                    if (!AiCommanderPanel.Instance.IsOpen) AiCommanderPanel.Instance.TogglePanel();
                    AiCommanderPanel.Instance.AskCommander(text);
                }
                break;
        }
    }
}
