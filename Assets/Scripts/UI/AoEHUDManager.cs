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
    private ArcheryRange activeArcheryRange;
    private Stable activeStable;
    private SiegeWorkshop activeSiegeWorkshop;
    private Observatory activeObservatory;
    private Academy activeAcademy;

    private void RebuildCommandsForAcademy()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Forging (+2 ATK)\n(100F, 50G)", "⚔️", () =>
        {
            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
                if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.hasForging)
                {
                    if (unitStatusText != null) unitStatusText.text = "ℹ️ Forging is already researched!";
                    return;
                }
                bool ok = activeAcademy.ResearchForging();
                if (unitStatusText != null)
                {
                    unitStatusText.text = ok ? "⚔️ Researched Forging! All military units +2 ATK!" : "❌ Cannot afford Forging (100F, 50G)!";
                }
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Scale Armor (+2 Arm)\n(100F, 75G)", "🛡️", () =>
        {
            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
                if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.hasScaleArmor)
                {
                    if (unitStatusText != null) unitStatusText.text = "ℹ️ Scale Armor is already researched!";
                    return;
                }
                bool ok = activeAcademy.ResearchScaleArmor();
                if (unitStatusText != null)
                {
                    unitStatusText.text = ok ? "🛡️ Researched Scale Armor! All military units +2 Armor!" : "❌ Cannot afford Scale Armor (100F, 75G)!";
                }
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Ballistics (+1.5m Rng)\n(150W, 100G)", "🎯", () =>
        {
            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
                if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.hasBallistics)
                {
                    if (unitStatusText != null) unitStatusText.text = "ℹ️ Ballistics is already researched!";
                    return;
                }
                bool ok = activeAcademy.ResearchBallistics();
                if (unitStatusText != null)
                {
                    unitStatusText.text = ok ? "🎯 Researched Ballistics! Ranged units +1.5m Range!" : "❌ Cannot afford Ballistics (150W, 100G)!";
                }
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Wheelbarrow (+20% Spd)\n(75F, 50W)", "🛒", () =>
        {
            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
                if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.hasWheelbarrow)
                {
                    if (unitStatusText != null) unitStatusText.text = "ℹ️ Wheelbarrow is already researched!";
                    return;
                }
                bool ok = activeAcademy.ResearchWheelbarrow();
                if (unitStatusText != null)
                {
                    unitStatusText.text = ok ? "🛒 Researched Wheelbarrow! Workers +20% Speed & 15 Capacity!" : "❌ Cannot afford Wheelbarrow (75F, 50W)!";
                }
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForStable()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Cavalry\n(70F, 50G, 2P)", "🐎", () =>
        {
            if (activeStable == null) activeStable = FindAnyObjectByType<Stable>();
            if (activeStable != null)
            {
                bool trained = activeStable.TrainCavalry();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "🐎 Training Feudal Knight Cavalry (2 Pop)..." : "❌ Cannot train Cavalry (Needs 70F, 50G & 2 Pop)!";
                }
                Debug.Log($"[AoE HUD] Train Cavalry: {(trained ? "Success" : "Failed")}");
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForSiegeWorkshop()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Siege Ram\n(60F, 100W, 80G, 3P)", "🏰", () =>
        {
            if (activeSiegeWorkshop == null) activeSiegeWorkshop = FindAnyObjectByType<SiegeWorkshop>();
            if (activeSiegeWorkshop != null)
            {
                bool trained = activeSiegeWorkshop.TrainSiegeEngine();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "🏰 Training Battering Ram (3 Pop, 3x vs Buildings)..." : "❌ Cannot train Siege Engine (Needs 60F, 100W, 80G & 3 Pop)!";
                }
                Debug.Log($"[AoE HUD] Train Siege Engine: {(trained ? "Success" : "Failed")}");
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForObservatory()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Adept\n(50F, 60G, 2P)", "✨", () =>
        {
            if (activeObservatory == null) activeObservatory = FindAnyObjectByType<Observatory>();
            if (activeObservatory != null)
            {
                bool trained = activeObservatory.TrainNumericAdept();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "✨ Training Numeric Adept (2 Pop, Arithmetic caster)..." : "❌ Cannot train Numeric Adept (Needs 50F, 60G & 2 Pop)!";
                }
                Debug.Log($"[AoE HUD] Train Numeric Adept: {(trained ? "Success" : "Failed")}");
                UpdateResourceRibbon();
            }
        });

        CreateGridButton("Forecast\nTelemetry", "🔭", () =>
        {
            if (activeObservatory == null) activeObservatory = FindAnyObjectByType<Observatory>();
            if (activeObservatory != null && unitStatusText != null)
            {
                unitStatusText.text = $"🔭 {activeObservatory.GetWeatherForecastText()}";
            }
        });
    }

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
        UpdateResourceRibbon();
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
        if (ageText != null)
        {
            ageText.text = PlayerEconomy.Instance.currentAge switch
            {
                1 => "🏛️ AGE I: ANCIENT",
                2 => "🏛️ AGE II: FEUDAL",
                3 => "🏛️ AGE III: IMPERIAL",
                _ => $"🏛️ AGE {PlayerEconomy.Instance.currentAge}"
            };
        }
        if (weatherText != null)
        {
            weatherText.text = (WeatherManager.Instance != null)
                ? WeatherManager.Instance.GetWeatherDisplayBadge()
                : "☀️ Contested Center: Clear (1.0x)";
        }
    }

    private object lastSelectedTarget = null;

    private void UpdateSelectionCard()
    {
        if (SelectionManager.Instance == null) return;

        int unitCount = SelectionManager.Instance.SelectedUnits.Count;
        Building building = SelectionManager.Instance.SelectedBuilding;
        ResourceNode resNode = SelectionManager.Instance.SelectedResourceNode;
        Unit enemyUnit = SelectionManager.Instance.SelectedEnemyUnit;
        ArithmeticObelisk obelisk = SelectionManager.Instance.SelectedObelisk;

        object currentTarget = null;
        if (unitCount == 1) currentTarget = SelectionManager.Instance.SelectedUnits[0];
        else if (unitCount > 1) currentTarget = SelectionManager.Instance.SelectedUnits;
        else if (building != null) currentTarget = building;
        else if (resNode != null) currentTarget = resNode;
        else if (enemyUnit != null) currentTarget = enemyUnit;
        else if (obelisk != null) currentTarget = obelisk;

        bool selectionChanged = (currentTarget != lastSelectedTarget);
        lastSelectedTarget = currentTarget;

        if (unitCount == 1)
        {
            var u = SelectionManager.Instance.SelectedUnits[0];
            ShowSingleUnit(u, selectionChanged);
        }
        else if (unitCount > 1)
        {
            ShowMultiUnit(SelectionManager.Instance.SelectedUnits, selectionChanged);
        }
        else if (building != null)
        {
            ShowBuilding(building, selectionChanged);
        }
        else if (resNode != null)
        {
            ShowResourceNode(resNode, selectionChanged);
        }
        else if (enemyUnit != null)
        {
            ShowEnemyUnit(enemyUnit, selectionChanged);
        }
        else if (obelisk != null)
        {
            ShowObelisk(obelisk, selectionChanged);
        }
        else
        {
            ShowEmptySelection(selectionChanged);
        }
    }

    private void ShowObelisk(ArithmeticObelisk o, bool selectionChanged)
    {
        if (o == null) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = "🏛️ Number Obelisk";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Ancient Mathematical Relic";
        UpdateHealthBar(1000, 1000);

        if (combatStatsText != null) combatStatsText.text = "Contested Center Structure";
        if (arithmeticValueText != null) arithmeticValueText.text = "Essence Rate: +10 / Harvest";
        if (unitStatusText != null) unitStatusText.text = "Active";

        if (selectionChanged)
        {
            ClearCommandGrid();
            CreateGridButton("Harvest Essence\n(+10 Essence)", "⚛️", () =>
            {
                WorkerUnit workerToUse = null;
                if (SelectionManager.Instance != null && SelectionManager.Instance.SelectedUnits.Count > 0)
                {
                    workerToUse = SelectionManager.Instance.SelectedUnits[0] as WorkerUnit;
                }
                if (workerToUse == null)
                {
                    workerToUse = FindAnyObjectByType<WorkerUnit>();
                }

                if (workerToUse != null)
                {
                    workerToUse.CommandHarvestObelisk(o);
                    if (unitStatusText != null) unitStatusText.text = "🏛️ Worker dispatched to harvest Obelisk!";
                }
                else
                {
                    if (PlayerEconomy.Instance != null)
                    {
                        PlayerEconomy.Instance.numberEssence += 10;
                        if (unitStatusText != null) unitStatusText.text = "⚛️ Harvested 10 Number Essence directly!";
                        UpdateResourceRibbon();
                    }
                }
            });

            CreateGridButton("Channel Math\n(Buff Army)", "🔮", () =>
            {
                if (unitStatusText != null) unitStatusText.text = "🔮 Channeled mathematical pulse! All units +1.0 Value!";
            });
        }
    }

    private void ShowSingleUnit(Unit u, bool selectionChanged)
    {
        if (u == null || u.IsDead) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{GetUnitTitle(u.unitType)}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Player 1 Royal Military • {u.teamId}";

        UpdateHealthBar(u.currentHealth, u.maxHealth);

        if (combatStatsText != null)
        {
            combatStatsText.text = $"⚔️ ATK: {u.attackDamage}   🛡️ ARM: 2   ⚡ SPD: {u.moveSpeed:F1}";
        }

        if (arithmeticValueText != null)
        {
            if (u is WorkerUnit worker)
            {
                arithmeticValueText.text = (worker.carriedAmount > 0) 
                    ? $"🎒 BACKPACK: {worker.carriedAmount}/{worker.carryCapacity} {worker.carriedResourceType}" 
                    : "🎒 BACKPACK: Empty (0/10)";
            }
            else
            {
                float valMult = CombatSystem.GetValueMultiplier(u.unitValue);
                arithmeticValueText.text = $"🔢 ARITHMETIC VALUE: {u.unitValue} ({valMult:F2}x Dmg)";
            }
        }

        if (unitStatusText != null)
        {
            unitStatusText.text = $"Status: {u.unitState}";
        }

        if (selectionChanged)
        {
            RebuildCommandsForUnit(u);
        }
    }

    private void ShowMultiUnit(IReadOnlyList<Unit> units, bool selectionChanged)
    {
        int workerCount = 0;
        int spearmanCount = 0;
        int archerCount = 0;
        int cavalryCount = 0;
        float totalHP = 0;
        float maxHP = 0;

        foreach (var u in units)
        {
            if (u != null)
            {
                totalHP += u.currentHealth;
                maxHP += u.maxHealth;
                if (u is WorkerUnit) workerCount++;
                else if (u.unitType == UnitType.Spearman) spearmanCount++;
                else if (u.unitType == UnitType.Archer) archerCount++;
                else if (u.unitType == UnitType.Cavalry) cavalryCount++;
            }
        }

        if (selectionTitleText != null) selectionTitleText.text = $"Group Selection ({units.Count} Units)";

        List<string> parts = new List<string>();
        if (workerCount > 0) parts.Add($"{workerCount} Villagers");
        if (spearmanCount > 0) parts.Add($"{spearmanCount} Spearmen");
        if (archerCount > 0) parts.Add($"{archerCount} Archers");
        if (cavalryCount > 0) parts.Add($"{cavalryCount} Knights");
        if (parts.Count == 0) parts.Add($"{units.Count} Units");

        if (selectionSubtitleText != null) selectionSubtitleText.text = string.Join(" • ", parts);

        UpdateHealthBar(totalHP, maxHP);

        if (combatStatsText != null) combatStatsText.text = $"Battalion Size: {units.Count} Active Units";
        if (arithmeticValueText != null) arithmeticValueText.text = "Multiple arithmetic entities";
        if (unitStatusText != null) unitStatusText.text = "Ready for Orders";

        if (selectionChanged)
        {
            RebuildCommandsForGroup(units, workerCount, units.Count - workerCount);
        }
    }

    private void ShowBuilding(Building b, bool selectionChanged)
    {
        if (b == null || b.IsDestroyed) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{b.buildingType}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Fortified Structure • {b.teamId}";

        UpdateHealthBar(b.currentHealth, b.maxHealth);

        if (combatStatsText != null) combatStatsText.text = "Garrison Capacity: 5 Units";
        if (arithmeticValueText != null) arithmeticValueText.text = "Structural Integrity: 100%";
        if (unitStatusText != null)
        {
            if (b.IsTraining)
            {
                unitStatusText.text = $"⚒️ Training Unit ({b.QueueCount} in queue)...";
            }
            else
            {
                unitStatusText.text = "Operational";
            }
        }

        if (selectionChanged)
        {
            string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
            if (b.teamId == localTeam)
            {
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
                else if (b is ArcheryRange ar)
                {
                    activeArcheryRange = ar;
                    RebuildCommandsForArcheryRange();
                }
                else if (b is Stable st)
                {
                    activeStable = st;
                    RebuildCommandsForStable();
                }
                else if (b is SiegeWorkshop sw)
                {
                    activeSiegeWorkshop = sw;
                    RebuildCommandsForSiegeWorkshop();
                }
                else if (b is Observatory obs)
                {
                    activeObservatory = obs;
                    RebuildCommandsForObservatory();
                }
                else if (b is Academy ac)
                {
                    activeAcademy = ac;
                    RebuildCommandsForAcademy();
                }
                else
                {
                    ClearCommandGrid();
                }
            }
            else
            {
                if (selectionSubtitleText != null) selectionSubtitleText.text = $"Hostile Structure • {b.teamId}";
                if (unitStatusText != null) unitStatusText.text = "Hostile stronghold (View Only)";
                ClearCommandGrid();
            }
        }
    }

    private void ShowResourceNode(ResourceNode r, bool selectionChanged)
    {
        if (r == null || r.IsDepleted) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{r.resourceType} Deposit";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Natural Resource Node";

        UpdateHealthBar(r.amountRemaining, r.maxAmount);

        if (combatStatsText != null) combatStatsText.text = $"Yield: {r.amountRemaining} units remaining";
        if (arithmeticValueText != null) arithmeticValueText.text = "Gathering multiplier: 1.0x";
        if (unitStatusText != null) unitStatusText.text = "Harvesters may gather";

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
    }

    private void ShowEnemyUnit(Unit e, bool selectionChanged)
    {
        if (e == null || e.IsDead) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"Hostile {e.unitType}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Enemy Incursion • {e.teamId}";

        UpdateHealthBar(e.currentHealth, e.maxHealth);

        if (combatStatsText != null) combatStatsText.text = $"Threat Level: HIGH | Target HP: {e.currentHealth}";
        float eValMult = CombatSystem.GetValueMultiplier(e.unitValue);
        if (arithmeticValueText != null) arithmeticValueText.text = $"Enemy Value: {e.unitValue} ({eValMult:F2}x Dmg)";
        if (unitStatusText != null) unitStatusText.text = "Hostile combatant in sight";

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
    }

    private void ShowEmptySelection(bool selectionChanged = false)
    {
        if (selectionTitleText != null) selectionTitleText.text = "No Unit Selected";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Click or drag to command units";
        UpdateHealthBar(0, 0);
        if (combatStatsText != null) combatStatsText.text = "—";
        if (arithmeticValueText != null) arithmeticValueText.text = "—";
        if (unitStatusText != null) unitStatusText.text = "Awaiting command";

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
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
            string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
            TownCenter tcToUse = activeTownCenter;
            if (tcToUse == null || tcToUse.teamId != localTeam)
            {
                TownCenter[] tcs = FindObjectsByType<TownCenter>();
                foreach (var t in tcs)
                {
                    if (t != null && t.teamId == localTeam)
                    {
                        tcToUse = t;
                        break;
                    }
                }
            }

            if (tcToUse != null)
            {
                bool trained = tcToUse.TrainWorker();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "⚒️ Training Worker in Town Center..." : "❌ Insufficient Food (Needs 50 Food)";
                }
                Debug.Log($"[AoE HUD] Train Worker on {tcToUse.teamId} TC: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });

        if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.currentAge < 2)
        {
            CreateGridButton("Age II Feudal\n(200F, 100G)", "🏛️", () =>
            {
                if (PlayerEconomy.Instance != null)
                {
                    if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(200, 0, 100)))
                    {
                        if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources for Age II (Needs 200 Food, 100 Gold! Have: {PlayerEconomy.Instance.food}F, {PlayerEconomy.Instance.gold}G)";
                        Debug.LogWarning($"[PlayerEconomy] Cannot afford Age II! Food: {PlayerEconomy.Instance.food}/200, Gold: {PlayerEconomy.Instance.gold}/100");
                        return;
                    }

                    bool upgraded = PlayerEconomy.Instance.UpgradeToAge2();
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = upgraded ? "🏛️ Advanced to AGE II: FEUDAL! Pop Cap: 30, New tech unlocked!" : "❌ Insufficient Resources for Age II (200 Food, 100 Gold)";
                    }
                    UpdateResourceRibbon();
                    RebuildCommandsForTownCenter();
                }
            });
        }
        else
        {
            if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.currentAge == 2)
            {
                CreateGridButton("Age III Imperial\n(500F, 300G)", "👑", () =>
                {
                    if (PlayerEconomy.Instance != null)
                    {
                        if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(500, 0, 300)))
                        {
                            if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources for Age III (Needs 500 Food, 300 Gold! Have: {PlayerEconomy.Instance.food}F, {PlayerEconomy.Instance.gold}G)";
                            Debug.LogWarning($"[PlayerEconomy] Cannot afford Age III! Food: {PlayerEconomy.Instance.food}/500, Gold: {PlayerEconomy.Instance.gold}/300");
                            return;
                        }

                        bool upgraded = PlayerEconomy.Instance.UpgradeToAge3();
                        if (unitStatusText != null)
                        {
                            unitStatusText.text = upgraded ? "👑 Advanced to AGE III: IMPERIAL! Pop Cap: 40, Imperial mastery unlocked!" : "❌ Insufficient Resources for Age III (500 Food, 300 Gold)";
                        }
                        UpdateResourceRibbon();
                        RebuildCommandsForTownCenter();
                    }
                });
            }

            // Technologies available at Town Center
            CreateGridButton("Wheelbarrow\n(75F, 50W)", "🛒", () =>
            {
                if (PlayerEconomy.Instance != null)
                {
                    if (PlayerEconomy.Instance.hasWheelbarrow)
                    {
                        if (unitStatusText != null) unitStatusText.text = "ℹ️ Wheelbarrow is already researched!";
                        return;
                    }
                    if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(75, 50, 0)))
                    {
                        if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources (Needs 75 Food, 50 Wood! Have: {PlayerEconomy.Instance.food}F, {PlayerEconomy.Instance.wood}W)";
                        Debug.LogWarning($"[PlayerEconomy] Cannot afford Wheelbarrow! Food: {PlayerEconomy.Instance.food}/75, Wood: {PlayerEconomy.Instance.wood}/50");
                        return;
                    }

                    bool researched = PlayerEconomy.Instance.ResearchWheelbarrow();
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = researched ? "🛒 Researched Wheelbarrow! Workers +20% Speed & 15 Capacity!" : "❌ Insufficient Resources (75F, 50W)";
                    }
                    UpdateResourceRibbon();
                }
            });

            CreateGridButton("Forging (+2 ATK)\n(100F, 50G)", "⚔️", () =>
            {
                if (PlayerEconomy.Instance != null)
                {
                    if (PlayerEconomy.Instance.hasForging)
                    {
                        if (unitStatusText != null) unitStatusText.text = "ℹ️ Forging is already researched!";
                        return;
                    }
                    if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(100, 0, 50)))
                    {
                        if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources (Needs 100 Food, 50 Gold! Have: {PlayerEconomy.Instance.food}F, {PlayerEconomy.Instance.gold}G)";
                        Debug.LogWarning($"[PlayerEconomy] Cannot afford Forging! Food: {PlayerEconomy.Instance.food}/100, Gold: {PlayerEconomy.Instance.gold}/50");
                        return;
                    }

                    bool researched = PlayerEconomy.Instance.ResearchForging();
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = researched ? "⚔️ Researched Forging! All military units +2 ATK!" : "❌ Insufficient Resources (100F, 50G)";
                    }
                    UpdateResourceRibbon();
                }
            });
        }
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
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "🗡️ Training Phalanx Spearman..." : "❌ Insufficient Resources (60F, 20G)";
                }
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
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "🏹 Training Composite Archer..." : "❌ Insufficient Resources (40F, 40G)";
                }
                Debug.Log($"[AoE HUD] Train Archer: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });

        if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.currentAge >= 2)
        {
            CreateGridButton("Train Cavalry\n(70F, 50G)", "🐎", () =>
            {
                if (activeBarracks == null) activeBarracks = FindAnyObjectByType<Barracks>();
                if (activeBarracks != null)
                {
                    bool trained = activeBarracks.TrainCavalry();
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = trained ? "🐎 Training Feudal Knight Cavalry..." : "❌ Insufficient Resources (70F, 50G)";
                    }
                    Debug.Log($"[AoE HUD] Train Cavalry: {(trained ? "Success" : "Insufficient Resources")}");
                    UpdateResourceRibbon();
                }
            });
        }
    }

    private void RebuildCommandsForArcheryRange()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        CreateGridButton("Train Archer\n(40F, 40G)", "🏹", () =>
        {
            if (activeArcheryRange == null) activeArcheryRange = FindAnyObjectByType<ArcheryRange>();
            if (activeArcheryRange != null)
            {
                bool trained = activeArcheryRange.TrainArcher();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "🏹 Training Composite Archer..." : "❌ Insufficient Resources (40F, 40G)";
                }
                Debug.Log($"[AoE HUD] Train Archer: {(trained ? "Success" : "Insufficient Resources")}");
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForUnit(Unit u)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        if (u is WorkerUnit worker)
        {
            CreateGridButton("Gather Nearest", "🌾", () =>
            {
                string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                ResourceNode[] nodes = FindObjectsByType<ResourceNode>();
                ResourceNode nearest = null;
                float minDist = float.MaxValue;
                foreach (var node in nodes)
                {
                    if (node == null || node.IsDepleted) continue;

                    // Skip unexplored nodes hidden in black fog
                    if (FogOfWarManager.Instance != null)
                    {
                        FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, node.transform.position);
                        if (fs == FogState.Unexplored) continue;
                    }

                    float dist = Vector3.Distance(worker.transform.position, node.transform.position);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        nearest = node;
                    }
                }

                if (nearest != null)
                {
                    worker.CommandGather(nearest);
                    if (unitStatusText != null) unitStatusText.text = $"🌾 Gathering from {nearest.resourceType}...";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "❌ No discovered resource nodes nearby. Scout the fog first!";
                }
            });

            CreateGridButton("Harvest Obelisk", "🏛️", () =>
            {
                ArithmeticObelisk obelisk = FindAnyObjectByType<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    worker.CommandHarvestObelisk(obelisk);
                    if (unitStatusText != null) unitStatusText.text = "🏛️ Moving to harvest Number Obelisk...";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "❌ No Number Obelisk found in area!";
                }
            });

            CreateGridButton("Drop Load\n(Boşalt)", "📦", () =>
            {
                if (worker.carriedAmount > 0)
                {
                    worker.CommandDropOff();
                    if (unitStatusText != null) unitStatusText.text = $"📦 Returning to Town Center to drop off {worker.carriedAmount} {worker.carriedResourceType}...";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "ℹ️ Backpack is empty (0/10).";
                }
            });

            CreateGridButton("Build Barracks\n(150 Wood)", "🏗️", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.Barracks, worker);
                }
            });

            CreateGridButton("Build Archery\n(150 Wood)", "🏹", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.ArcheryRange, worker);
                }
            });

            int curAge = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy(worker.teamId).currentAge : 1;

            string stableLabel = (curAge >= 2) ? "Build Stable\n(180W, 60G)" : "Stable [🔒Age II]\n(180W, 60G)";
            CreateGridButton(stableLabel, "🐎", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.Stable, worker);
                }
            });

            string siegeLabel = (curAge >= 2) ? "Build Siege\n(220W, 100G)" : "Siege [🔒Age II]\n(220W, 100G)";
            CreateGridButton(siegeLabel, "⚙️", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.SiegeWorkshop, worker);
                }
            });

            string obsLabel = (curAge >= 2) ? "Build Obs\n(120W, 60G)" : "Obs [🔒Age II]\n(120W, 60G)";
            CreateGridButton(obsLabel, "🔭", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.Observatory, worker);
                }
            });

            string acadLabel = (curAge >= 2) ? "Build Academy\n(150W, 50G)" : "Academy [🔒Age II]\n(150W, 50G)";
            CreateGridButton(acadLabel, "🎓", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.Academy, worker);
                }
            });
        }
        else
        {
            CreateGridButton("Attack Hostile", "⚔️", () =>
            {
                Unit[] allUnits = FindObjectsByType<Unit>();
                Unit nearestEnemy = null;
                float minEnemyDist = float.MaxValue;
                foreach (var candidate in allUnits)
                {
                    if (candidate != null && candidate.teamId != u.teamId && !candidate.IsDead)
                    {
                        float d = Vector3.Distance(u.transform.position, candidate.transform.position);
                        if (d < minEnemyDist)
                        {
                            minEnemyDist = d;
                            nearestEnemy = candidate;
                        }
                    }
                }

                if (nearestEnemy != null)
                {
                    u.Attack(nearestEnemy);
                    if (unitStatusText != null) unitStatusText.text = $"⚔️ Engaging hostile {nearestEnemy.unitType}!";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "🛡️ No hostiles found in the area.";
                }
            });

            CreateGridButton("Hold Ground", "🛡️", () =>
            {
                u.Stop();
                if (unitStatusText != null) unitStatusText.text = "🛡️ Unit holding defensive ground.";
            });
        }

        CreateGridButton("Stop Order", "⏹️", () =>
        {
            u.Stop();
            if (unitStatusText != null) unitStatusText.text = "⏹️ Unit halted. Awaiting orders.";
        });
    }

    private void RebuildCommandsForGroup(IReadOnlyList<Unit> units, int workerCount, int militaryCount)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        // If workers are present in group
        if (workerCount > 0)
        {
            CreateGridButton("Gather Nearest\n(Workers)", "🌾", () =>
            {
                string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                ResourceNode[] nodes = FindObjectsByType<ResourceNode>();
                int assigned = 0;
                foreach (var u in units)
                {
                    if (u is WorkerUnit worker && !worker.IsDead)
                    {
                        ResourceNode nearest = null;
                        float minDist = float.MaxValue;
                        foreach (var node in nodes)
                        {
                            if (node == null || node.IsDepleted) continue;
                            if (FogOfWarManager.Instance != null)
                            {
                                FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, node.transform.position);
                                if (fs == FogState.Unexplored) continue;
                            }
                            float dist = Vector3.Distance(worker.transform.position, node.transform.position);
                            if (dist < minDist) { minDist = dist; nearest = node; }
                        }
                        if (nearest != null)
                        {
                            worker.CommandGather(nearest);
                            assigned++;
                        }
                    }
                }
                if (unitStatusText != null) unitStatusText.text = $"🌾 Dispatched {assigned} workers to gather resources!";
            });

            CreateGridButton("Harvest Obelisk\n(Workers)", "🏛️", () =>
            {
                ArithmeticObelisk obelisk = FindAnyObjectByType<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    int count = 0;
                    foreach (var u in units)
                    {
                        if (u is WorkerUnit worker && !worker.IsDead)
                        {
                            worker.CommandHarvestObelisk(obelisk);
                            count++;
                        }
                    }
                    if (unitStatusText != null) unitStatusText.text = $"🏛️ Dispatched {count} workers to harvest Number Obelisk!";
                }
            });

            CreateGridButton("Drop Off\n(Boşalt)", "📦", () =>
            {
                int count = 0;
                foreach (var u in units)
                {
                    if (u is WorkerUnit worker && !worker.IsDead && worker.carriedAmount > 0)
                    {
                        worker.CommandDropOff();
                        count++;
                    }
                }
                if (unitStatusText != null) unitStatusText.text = $"📦 Returning {count} workers with load to Town Center!";
            });
        }

        // If military units are present in group
        if (militaryCount > 0)
        {
            CreateGridButton("Charge Hostiles\n(Military)", "⚔️", () =>
            {
                string myTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                Unit[] allUnits = FindObjectsByType<Unit>();
                Unit nearestEnemy = null;
                float minEnemyDist = float.MaxValue;
                Vector3 myAvgPos = Vector3.zero;
                int count = 0;
                foreach (var u in units)
                {
                    if (u != null && !(u is WorkerUnit)) { myAvgPos += u.transform.position; count++; }
                }
                if (count > 0) myAvgPos /= count;
                else myAvgPos = units[0].transform.position;

                foreach (var candidate in allUnits)
                {
                    if (candidate != null && candidate.teamId != myTeam && !candidate.IsDead)
                    {
                        float d = Vector3.Distance(myAvgPos, candidate.transform.position);
                        if (d < minEnemyDist)
                        {
                            minEnemyDist = d;
                            nearestEnemy = candidate;
                        }
                    }
                }

                if (nearestEnemy != null)
                {
                    int ordered = 0;
                    foreach (var u in units)
                    {
                        if (u != null && !u.IsDead && !(u is WorkerUnit))
                        {
                            u.Attack(nearestEnemy);
                            ordered++;
                        }
                    }
                    if (unitStatusText != null) unitStatusText.text = $"⚔️ {ordered} military units charging hostile {nearestEnemy.unitType}!";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "🛡️ No hostiles found in area.";
                }
            });

            CreateGridButton("Hold Ground\n(Military)", "🛡️", () =>
            {
                foreach (var u in units) if (u != null && !(u is WorkerUnit)) u.Stop();
                if (unitStatusText != null) unitStatusText.text = "🛡️ Military formation holding defensive ground.";
            });
        }

        CreateGridButton("Stop All\n(Dur)", "⏹️", () =>
        {
            foreach (var u in units) if (u != null) u.Stop();
            if (unitStatusText != null) unitStatusText.text = "⏹️ Entire selected group halted.";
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

    public void ShowStatusMessage(string msg)
    {
        if (unitStatusText != null) unitStatusText.text = msg;
    }
}
