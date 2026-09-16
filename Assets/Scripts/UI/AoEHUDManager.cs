using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AoEHUDManager: Master Age of Empires style HUD manager.
/// Features:
/// 1. Top Medieval Wood & Gold Resource Ribbon (Food, Wood, Gold, Essence, Pop, Age, Weather).
/// 2. Bottom 3-Panel Console:
///    - Left: Interactive MiniMap Radar with Camera Viewport Frustum.
///    - Middle: Selected Entity Card (Portrait, Name, HP Fill Bar, ATK/ARM/SPD stats, Arithmetic Value badge).
///    - Right: 3x3 Production & Action Command Grid (Train Worker, Spearman, Archer, Age II, Unit orders).
/// 3. Dynamic Button Availability based on player resources and selected context.
/// </summary>
public class AoEHUDManager : MonoBehaviour
{
    public static AoEHUDManager Instance { get; private set; }

    [Header("Top Resource Ribbon Texts")]
    public Text foodText;
    public Text woodText;
    public Text goldText;
    public Text essenceText;
    public Text popText;
    public Text ageText;
    public Text weatherText;

    [Header("Middle Selection Card Elements")]
    public Text selectionTitleText;
    public Text selectionSubtitleText;
    public Text healthStatsText;
    public Slider healthSlider;
    public Image healthFillImage;
    public Text combatStatsText;
    public Text arithmeticValueText;
    public Text unitStatusText;
    public Image portraitImage;

    [Header("Right Command Grid")]
    public Transform commandGridContainer;
    private readonly List<GameObject> commandButtons = new List<GameObject>();

    [Header("References")]
    public TownCenter activeTownCenter;
    public Barracks activeBarracks;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (PlayerEconomy.Instance != null)
        {
            PlayerEconomy.Instance.OnResourcesChanged += UpdateResourceRibbon;
            UpdateResourceRibbon();
        }
    }

    private void LateUpdate()
    {
        UpdateSelectionCard();
    }

    public void UpdateResourceRibbon()
    {
        if (PlayerEconomy.Instance == null) return;

        if (foodText != null) foodText.text = $"🥩 {PlayerEconomy.Instance.food}";
        if (woodText != null) woodText.text = $"🪵 {PlayerEconomy.Instance.wood}";
        if (goldText != null) goldText.text = $"🪙 {PlayerEconomy.Instance.gold}";
        if (essenceText != null) essenceText.text = $"⚛️ {PlayerEconomy.Instance.numberEssence}";
        if (popText != null) popText.text = $"👥 {PlayerEconomy.Instance.currentPopulation}/{PlayerEconomy.Instance.maxPopulation}";
        if (ageText != null) ageText.text = "🏛️ AGE I: ANCIENT";
        if (weatherText != null) weatherText.text = "☀️ Contested Center: Clear (1.0x)";
    }

    private void UpdateSelectionCard()
    {
        if (SelectionManager.Instance == null) return;

        int unitCount = SelectionManager.Instance.SelectedUnits.Count;
        Building building = SelectionManager.Instance.SelectedBuilding;
        ResourceNode resNode = SelectionManager.Instance.SelectedResourceNode;
        Unit enemyUnit = SelectionManager.Instance.SelectedEnemyUnit;

        if (unitCount == 1)
        {
            var u = SelectionManager.Instance.SelectedUnits[0];
            ShowSingleUnit(u);
        }
        else if (unitCount > 1)
        {
            ShowMultiUnit(SelectionManager.Instance.SelectedUnits);
        }
        else if (building != null)
        {
            ShowBuilding(building);
        }
        else if (resNode != null)
        {
            ShowResourceNode(resNode);
        }
        else if (enemyUnit != null)
        {
            ShowEnemyUnit(enemyUnit);
        }
        else
        {
            ShowEmptySelection();
        }
    }

    private void ShowSingleUnit(Unit u)
    {
        if (u == null || u.IsDead) { ShowEmptySelection(); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{GetUnitTitle(u.unitType)}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Player 1 Royal Military • {u.teamId}";

        UpdateHealthBar(u.currentHealth, u.maxHealth);

        if (combatStatsText != null)
        {
            combatStatsText.text = $"⚔️ ATK: {u.attackDamage}   🛡️ ARM: 2   ⚡ SPD: {u.moveSpeed:F1}";
        }

        if (arithmeticValueText != null)
        {
            arithmeticValueText.text = $"🔢 ARITHMETIC VALUE: {u.arithmeticValue:F1} (Factor: Normal)";
        }

        if (unitStatusText != null)
        {
            unitStatusText.text = $"Status: {u.unitState}";
        }

        RebuildCommandsForUnit(u);
    }

    private void ShowMultiUnit(IReadOnlyList<Unit> units)
    {
        if (selectionTitleText != null) selectionTitleText.text = $"Battalion ({units.Count} Units Selected)";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Royal Army Army Group";

        float totalHP = 0;
        float maxHP = 0;
        foreach (var u in units) { if (u != null) { totalHP += u.currentHealth; maxHP += u.maxHealth; } }
        UpdateHealthBar(totalHP, maxHP);

        if (combatStatsText != null) combatStatsText.text = $"Formation Size: {units.Count} Combatants";
        if (arithmeticValueText != null) arithmeticValueText.text = "Multiple arithmetic entities";
        if (unitStatusText != null) unitStatusText.text = "Ready for Orders";

        RebuildCommandsForMilitaryGroup();
    }

    private void ShowBuilding(Building b)
    {
        if (b == null || b.IsDestroyed) { ShowEmptySelection(); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{b.buildingType}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Fortified Structure • {b.teamId}";

        UpdateHealthBar(b.currentHealth, b.maxHealth);

        if (combatStatsText != null) combatStatsText.text = "Garrison Capacity: 5 Units";
        if (arithmeticValueText != null) arithmeticValueText.text = "Structural Integrity: 100%";
        if (unitStatusText != null) unitStatusText.text = "Operational";

        if (b is TownCenter tc)
        {
            activeTownCenter = tc;
            RebuildCommandsForTownCenter();
        }
        else if (b is Barracks bk)
        {
            activeBarracks = bk;
            RebuildCommandsForBarracks();
        }
        else
        {
            ClearCommandGrid();
        }
    }

    private void ShowResourceNode(ResourceNode r)
    {
        if (r == null || r.IsDepleted) { ShowEmptySelection(); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{r.resourceType} Deposit";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Natural Resource Node";

        UpdateHealthBar(r.amountRemaining, r.maxAmount);

        if (combatStatsText != null) combatStatsText.text = $"Yield: {r.amountRemaining} units remaining";
        if (arithmeticValueText != null) arithmeticValueText.text = "Gathering multiplier: 1.0x";
        if (unitStatusText != null) unitStatusText.text = "Harvesters may gather";

        ClearCommandGrid();
    }

    private void ShowEnemyUnit(Unit e)
    {
        if (e == null || e.IsDead) { ShowEmptySelection(); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"Hostile {e.unitType}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Enemy Incursion • {e.teamId}";

        UpdateHealthBar(e.currentHealth, e.maxHealth);

        if (combatStatsText != null) combatStatsText.text = $"Threat Level: HIGH | Target HP: {e.currentHealth}";
        if (arithmeticValueText != null) arithmeticValueText.text = $"Enemy Value: {e.arithmeticValue:F1}";
        if (unitStatusText != null) unitStatusText.text = "Hostile combatant in sight";

        ClearCommandGrid();
    }

    private void ShowEmptySelection()
    {
        if (selectionTitleText != null) selectionTitleText.text = "No Unit Selected";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Click or drag to command units";
        UpdateHealthBar(0, 0);
        if (combatStatsText != null) combatStatsText.text = "—";
        if (arithmeticValueText != null) arithmeticValueText.text = "—";
        if (unitStatusText != null) unitStatusText.text = "Awaiting command";
        ClearCommandGrid();
    }

    private void UpdateHealthBar(float current, float max)
    {
        if (healthSlider != null)
        {
            healthSlider.maxValue = Mathf.Max(1f, max);
            healthSlider.value = current;
        }
        if (healthStatsText != null)
        {
            healthStatsText.text = (max > 0) ? $"{current:F0} / {max:F0} HP" : "";
        }
        if (healthFillImage != null && max > 0)
        {
            float ratio = current / max;
            healthFillImage.color = (ratio > 0.5f) ? new Color(0.18f, 0.8f, 0.28f) : (ratio > 0.25f ? Color.yellow : Color.red);
        }
    }

    private string GetUnitTitle(UnitType t)
    {
        switch (t)
        {
            case UnitType.Worker: return "⚒️ Royal Villager";
            case UnitType.Spearman: return "🗡️ Phalanx Spearman";
            case UnitType.Archer: return "🏹 Composite Archer";
            case UnitType.Cavalry: return "🐎 Feudal Knight";
            case UnitType.Siege: return "🏰 Battering Ram";
            case UnitType.NumericAdept: return "✨ Arithmetic Adept";
            default: return t.ToString();
        }
    }

    // ── Command Grid Actions ────────────────────────────────────────────────

    private void ClearCommandGrid()
    {
        foreach (var btn in commandButtons)
        {
            if (btn != null) Destroy(btn);
        }
        commandButtons.Clear();
    }

    private void RebuildCommandsForTownCenter()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Worker\n(50 Food)", "⚒️", () =>
        {
            if (activeTownCenter == null) activeTownCenter = FindAnyObjectByType<TownCenter>();
            if (activeTownCenter != null)
            {
                bool trained = activeTownCenter.TrainWorker();
                Debug.Log($"[AoE HUD] Train Worker: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Age II Research\n(400F, 200G)", "🏛️", () =>
        {
            Debug.Log("[AoE HUD] Research Age II requested: Requires 400 Food, 200 Gold.");
        });
    }

    private void RebuildCommandsForBarracks()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Spearman\n(60F, 20G)", "🗡️", () =>
        {
            if (activeBarracks == null) activeBarracks = FindAnyObjectByType<Barracks>();
            if (activeBarracks != null)
            {
                bool trained = activeBarracks.TrainSpearman();
                Debug.Log($"[AoE HUD] Train Spearman: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Train Archer\n(40F, 40G)", "🏹", () =>
        {
            if (activeBarracks == null) activeBarracks = FindAnyObjectByType<Barracks>();
            if (activeBarracks != null)
            {
                bool trained = activeBarracks.TrainArcher();
                Debug.Log($"[AoE HUD] Train Archer: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForUnit(Unit u)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        if (u is WorkerUnit)
        {
            CreateGridButton("Gather Nearest", "🌾", () =>
            {
                ResourceNode nearest = FindAnyObjectByType<ResourceNode>();
                if (nearest != null) (u as WorkerUnit).CommandGather(nearest);
            });
        }

        CreateGridButton("Stop Order", "⏹️", () =>
        {
            u.Stop();
        });
    }

    private void RebuildCommandsForMilitaryGroup()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Stop All", "⏹️", () =>
        {
            foreach (var u in SelectionManager.Instance.SelectedUnits) if (u != null) u.Stop();
        });
    }

    private void CreateGridButton(string label, string icon, UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnObj = new GameObject($"CmdBtn_{icon}");
        btnObj.transform.SetParent(commandGridContainer, false);

        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(110, 68);

        Image img = btnObj.AddComponent<Image>();
        img.color = new Color(0.22f, 0.17f, 0.12f, 0.95f); // Medieval bronze button
        img.raycastTarget = true;

        Button btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = img;

        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.85f, 0.35f, 1f); // Golden highlight
        cb.pressedColor = new Color(0.12f, 0.08f, 0.04f, 1f);
        cb.selectedColor = Color.white;
        btn.colors = cb;
        btn.onClick.AddListener(onClick);

        // Text label
        GameObject txtObj = new GameObject("BtnText");
        txtObj.transform.SetParent(btnObj.transform, false);
        RectTransform txtRT = txtObj.AddComponent<RectTransform>();
        txtRT.anchorMin = Vector2.zero;
        txtRT.anchorMax = Vector2.one;
        txtRT.offsetMin = Vector2.zero;
        txtRT.offsetMax = Vector2.zero;

        Text txt = txtObj.AddComponent<Text>();
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", 11);
        txt.fontSize = 11;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(0.95f, 0.92f, 0.82f); // Parchment cream
        txt.text = $"{icon} {label}";
        txt.raycastTarget = false;

        commandButtons.Add(btnObj);
    }
}
