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
    private static AoEHUDManager instance;
    public static AoEHUDManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<AoEHUDManager>();
            return instance;
        }
        private set => instance = value;
    }

    [Header("Top Resource Ribbon Texts")]
    public Text foodText;
    public Text woodText;
    public Text goldText;
    public Text essenceText;
    public Text popText;
    public Text ageText;
    public Text weatherText;
    public Text networkStatusText;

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
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Forging (+2 ATK)\n(100F, 50G)", "⚔️", () =>
        {
            if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(localTeam).hasForging)
            {
                if (unitStatusText != null) unitStatusText.text = "ℹ️ Forging is already researched!";
                return;
            }

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "Forging");
                if (unitStatusText != null) unitStatusText.text = "⚔️ Requested Forging research (Host validating)...";
                return;
            }

            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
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
            if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(localTeam).hasScaleArmor)
            {
                if (unitStatusText != null) unitStatusText.text = "ℹ️ Scale Armor is already researched!";
                return;
            }

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "ScaleArmor");
                if (unitStatusText != null) unitStatusText.text = "🛡️ Requested Scale Armor research (Host validating)...";
                return;
            }

            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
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
            if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(localTeam).hasBallistics)
            {
                if (unitStatusText != null) unitStatusText.text = "ℹ️ Ballistics is already researched!";
                return;
            }

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "Ballistics");
                if (unitStatusText != null) unitStatusText.text = "🎯 Requested Ballistics research (Host validating)...";
                return;
            }

            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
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
            if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(localTeam).hasWheelbarrow)
            {
                if (unitStatusText != null) unitStatusText.text = "ℹ️ Wheelbarrow is already researched!";
                return;
            }

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "Wheelbarrow");
                if (unitStatusText != null) unitStatusText.text = "🛒 Requested Wheelbarrow research (Host validating)...";
                return;
            }

            if (activeAcademy == null) activeAcademy = FindAnyObjectByType<Academy>();
            if (activeAcademy != null)
            {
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
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Cavalry\n(70F, 50G, 2P)", "🐎", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.Stable);
                if (unitStatusText != null) unitStatusText.text = "🐎 Training Cavalry (Authoritative request sent)...";
                return;
            }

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
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Siege Ram\n(60F, 100W, 80G, 3P)", "🏰", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.SiegeWorkshop);
                if (unitStatusText != null) unitStatusText.text = "🏰 Training Siege Ram (Authoritative request sent)...";
                return;
            }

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
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Adept\n(50F, 60G, 2P)", "✨", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.Observatory);
                if (unitStatusText != null) unitStatusText.text = "✨ Training Numeric Adept (Authoritative request sent)...";
                return;
            }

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
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private int lastMilitaryBuildingIndex = -1;
    private int lastIdleWorkerIndex = -1;

    private void Update()
    {
        HandleKeyboardShortcuts();
    }

    private void HandleKeyboardShortcuts()
    {
        string localTeam = (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            ? SelectionManager.Instance.playerTeam
            : "Player1";

        // F1: Select and Focus Town Center
        if (Input.GetKeyDown(KeyCode.F1))
        {
            TownCenter[] tcs = FindObjectsByType<TownCenter>(FindObjectsInactive.Exclude);
            TownCenter myTC = null;
            foreach (var tc in tcs)
            {
                if (tc != null && string.Equals(tc.teamId, localTeam, System.StringComparison.OrdinalIgnoreCase))
                {
                    myTC = tc;
                    break;
                }
            }
            if (myTC == null && tcs.Length > 0) myTC = tcs[0];

            if (myTC != null)
            {
                if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(myTC.gameObject);
                if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(myTC.transform.position);
                if (unitStatusText != null) unitStatusText.text = "🏛️ Focused Town Center (F1)";
            }
            else
            {
                if (unitStatusText != null) unitStatusText.text = "❌ No Town Center found!";
            }
        }
        // F2: Cycle Military Buildings
        else if (Input.GetKeyDown(KeyCode.F2))
        {
            Building[] allBuildings = FindObjectsByType<Building>(FindObjectsInactive.Exclude);
            List<Building> militaryList = new List<Building>();
            foreach (var b in allBuildings)
            {
                if (b == null || b.IsDestroyed) continue;
                if (!string.IsNullOrEmpty(b.teamId) && !string.Equals(b.teamId, localTeam, System.StringComparison.OrdinalIgnoreCase)) continue;

                if (b is Barracks || b is ArcheryRange || b is Stable || b is SiegeWorkshop || b is Observatory || b is Academy)
                {
                    militaryList.Add(b);
                }
            }

            if (militaryList.Count == 0)
            {
                if (unitStatusText != null) unitStatusText.text = "⚠️ No military buildings constructed!";
            }
            else
            {
                lastMilitaryBuildingIndex = (lastMilitaryBuildingIndex + 1) % militaryList.Count;
                Building targetBuilding = militaryList[lastMilitaryBuildingIndex];

                if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(targetBuilding.gameObject);
                if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(targetBuilding.transform.position);

                string bName = targetBuilding.GetType().Name;
                if (unitStatusText != null) unitStatusText.text = $"⚔️ Focused {bName} ({lastMilitaryBuildingIndex + 1}/{militaryList.Count}) (F2)";
            }
        }
        // F3: Cycle Idle Workers
        else if (Input.GetKeyDown(KeyCode.F3))
        {
            Unit[] allUnits = FindObjectsByType<Unit>(FindObjectsInactive.Exclude);
            List<Unit> idleWorkers = new List<Unit>();
            foreach (var u in allUnits)
            {
                if (u == null || u.IsDead) continue;
                if (!string.IsNullOrEmpty(u.teamId) && !string.Equals(u.teamId, localTeam, System.StringComparison.OrdinalIgnoreCase)) continue;

                if (u.unitType == UnitType.Worker || u.GetComponent<WorkerUnit>() != null)
                {
                    if (u.state == UnitState.Idle)
                    {
                        idleWorkers.Add(u);
                    }
                }
            }

            if (idleWorkers.Count == 0)
            {
                if (unitStatusText != null) unitStatusText.text = "✅ No idle workers!";
            }
            else
            {
                lastIdleWorkerIndex = (lastIdleWorkerIndex + 1) % idleWorkers.Count;
                Unit targetWorker = idleWorkers[lastIdleWorkerIndex];

                if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(targetWorker.gameObject);
                if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(targetWorker.transform.position);

                if (unitStatusText != null) unitStatusText.text = $"👷 Focused Idle Worker ({lastIdleWorkerIndex + 1}/{idleWorkers.Count}) (F3)";
            }
        }
        // F4: Cycle Camera Overview / Map Center
        else if (Input.GetKeyDown(KeyCode.F4))
        {
            if (RTSCameraController.Instance != null)
            {
                RTSCameraController.Instance.FocusOnPosition(Vector3.zero);
                if (unitStatusText != null) unitStatusText.text = "🗺️ Reset Camera to Map Center (F4)";
            }
        }
        // F5: Toggle AI Commander Panel
        else if (Input.GetKeyDown(KeyCode.F5))
        {
            if (AiCommanderPanel.Instance != null)
            {
                AiCommanderPanel.Instance.TogglePanel();
                if (unitStatusText != null) unitStatusText.text = "🤖 Toggled AI Commander Panel (F5)";
            }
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

        if (foodText != null) foodText.text = $"Food: {PlayerEconomy.Instance.food}";
        if (woodText != null) woodText.text = $"Wood: {PlayerEconomy.Instance.wood}";
        if (goldText != null) goldText.text = $"Gold: {PlayerEconomy.Instance.gold}";
        if (essenceText != null) essenceText.text = $"Essence: {PlayerEconomy.Instance.numberEssence}";
        if (popText != null) popText.text = $"Pop: {PlayerEconomy.Instance.currentPopulation}/{PlayerEconomy.Instance.maxPopulation}";
        if (ageText != null)
        {
            ageText.text = PlayerEconomy.Instance.currentAge switch
            {
                1 => "Age I (Ancient)",
                2 => "Age II (Feudal)",
                3 => "Age III (Imperial)",
                _ => $"Age {PlayerEconomy.Instance.currentAge}"
            };
        }
        if (weatherText != null)
        {
            weatherText.text = (WeatherManager.Instance != null)
                ? WeatherManager.Instance.GetWeatherDisplayBadge()
                : "Weather: Clear (1.0x)";
        }
        if (networkStatusText != null && RTSNetworkManager.Instance != null)
        {
            if (RTSNetworkManager.Instance.IsHostAuthority)
            {
                string clientState = RTSNetworkManager.Instance.isClientConnected ? "🟢 P2 Bağlı" : "⏳ P2 Bekleniyor";
                networkStatusText.text = $"👑 HOST :{RTSNetworkManager.Instance.networkPort} | {clientState}";
                networkStatusText.color = RTSNetworkManager.Instance.isClientConnected ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.85f, 0.3f);
            }
            else
            {
                if (ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost)
                {
                    networkStatusText.text = $"🟢 {RTSNetworkManager.Instance.remoteHostIp} ({ClientNetworkSync.Instance.currentPingMs:F0}ms)";
                    networkStatusText.color = new Color(0.4f, 1f, 0.5f);
                }
                else
                {
                    networkStatusText.text = "🔴 Bağlantı Yok";
                    networkStatusText.color = new Color(1f, 0.35f, 0.35f);
                }
            }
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

        if (selectionTitleText != null) selectionTitleText.text = "Number Obelisk";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Ancient Mathematical Relic (Center Zone)";
        UpdateHealthBar(1000, 1000);

        if (combatStatsText != null) combatStatsText.text = "Contested Relic Structure";
        if (arithmeticValueText != null) arithmeticValueText.text = "Essence Rate: +10 / Harvest";
        if (unitStatusText != null) unitStatusText.text = "Harvesters may gather Number Essence";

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
                    if (unitStatusText != null) unitStatusText.text = "Worker dispatched to harvest Obelisk!";
                }
                else
                {
                    if (PlayerEconomy.Instance != null)
                    {
                        PlayerEconomy.Instance.numberEssence += 10;
                        if (unitStatusText != null) unitStatusText.text = "Harvested 10 Number Essence directly!";
                        UpdateResourceRibbon();
                    }
                }
            });

            CreateGridButton("Channel Math\n(Buff Army)", "🔮", () =>
            {
                if (unitStatusText != null) unitStatusText.text = "Channeled mathematical pulse! All units +1.0 Value!";
            });
        }
    }

    private void ShowSingleUnit(Unit u, bool selectionChanged)
    {
        if (u == null || u.IsDead) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{GetUnitTitle(u.unitType)} [{u.teamId}]";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"{u.unitType} Archetype • Speed: {u.moveSpeed:F1} m/s";

        UpdateHealthBar(u.currentHealth, u.maxHealth);

        if (combatStatsText != null)
        {
            combatStatsText.text = $"⚔️ ATK: {u.attackDamage}   🛡️ ARM: {u.armor}   🏃 SPD: {u.moveSpeed:F1}   🎯 RNG: {u.attackRange:F1}m";
        }

        if (arithmeticValueText != null)
        {
            if (u is WorkerUnit worker)
            {
                arithmeticValueText.text = (worker.carriedAmount > 0) 
                    ? $"🎒 Backpack: {worker.carriedAmount}/{worker.carryCapacity} {worker.carriedResourceType} (Harvester)" 
                    : $"🎒 Backpack: Empty (0/{worker.carryCapacity})";
            }
            else
            {
                float valMult = CombatSystem.GetValueMultiplier(u.unitValue);
                arithmeticValueText.text = $"📐 VALUE: [V: {u.unitValue}]   |   Multiplier: {valMult:F2}x Combat Power";
            }
        }

        if (unitStatusText != null)
        {
            unitStatusText.text = $"🟢 Order: {u.unitState}";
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
        int siegeCount = 0;
        int adeptCount = 0;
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
                else if (u.unitType == UnitType.Siege) siegeCount++;
                else if (u.unitType == UnitType.NumericAdept) adeptCount++;
            }
        }

        if (selectionTitleText != null) selectionTitleText.text = $"Group Selection ({units.Count} Units)";

        List<string> parts = new List<string>();
        if (workerCount > 0) parts.Add($"{workerCount} Villagers");
        if (spearmanCount > 0) parts.Add($"{spearmanCount} Spearmen");
        if (archerCount > 0) parts.Add($"{archerCount} Archers");
        if (cavalryCount > 0) parts.Add($"{cavalryCount} Knights");
        if (siegeCount > 0) parts.Add($"{siegeCount} Siege");
        if (adeptCount > 0) parts.Add($"{adeptCount} Adepts");
        if (parts.Count == 0) parts.Add($"{units.Count} Units");

        if (selectionSubtitleText != null) selectionSubtitleText.text = string.Join(" • ", parts);

        UpdateHealthBar(totalHP, maxHP);

        string formStr = (SelectionManager.Instance != null) ? SelectionManager.Instance.currentFormation.ToString() : "Line";
        if (combatStatsText != null) combatStatsText.text = $"Battalion Size: {units.Count} Units | Formation: {formStr}";
        if (arithmeticValueText != null) arithmeticValueText.text = "Multiple arithmetic entities";
        if (unitStatusText != null) unitStatusText.text = $"Ready for Orders ({formStr} Formation)";

        if (selectionChanged)
        {
            RebuildCommandsForGroup(units, workerCount, units.Count - workerCount);
        }
    }

    private void ShowBuilding(Building b, bool selectionChanged)
    {
        if (b == null || b.IsDestroyed) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{b.buildingType} [{b.teamId}]";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Fortified Structure • Armor: {b.armor}";

        UpdateHealthBar(b.currentHealth, b.maxHealth);

        if (combatStatsText != null) combatStatsText.text = $"Cost: {b.cost.wood} Wood, {b.cost.gold} Gold";
        if (arithmeticValueText != null) arithmeticValueText.text = $"Integrity: {(b.currentHealth * 100f / Mathf.Max(1, b.maxHealth)):F0}%   |   Queue: {b.QueueCount} in production";
        if (unitStatusText != null)
        {
            if (b.IsTraining)
            {
                unitStatusText.text = $"⚙️ Training Unit ({b.QueueCount} in queue)...";
            }
            else
            {
                unitStatusText.text = "🟢 Operational • Awaiting Orders";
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

        if (selectionTitleText != null) selectionTitleText.text = $"HOSTILE {e.unitType} [{e.teamId}]";
        if (selectionSubtitleText != null) selectionSubtitleText.text = $"Enemy Incursion • {e.unitType} Class";

        UpdateHealthBar(e.currentHealth, e.maxHealth);

        if (combatStatsText != null) combatStatsText.text = $"⚔️ ATK: {e.attackDamage}   🛡️ ARM: {e.armor}   🏃 SPD: {e.moveSpeed:F1}   🎯 RNG: {e.attackRange:F1}m";

        bool isRevealed = e.isValueRevealed;
        if (isRevealed)
        {
            float eValMult = CombatSystem.GetValueMultiplier(e.unitValue);
            if (arithmeticValueText != null) arithmeticValueText.text = $"📐 ENEMY VALUE: [V: {e.unitValue}]   |   Multiplier: {eValMult:F2}x";
        }
        else
        {
            if (arithmeticValueText != null) arithmeticValueText.text = "📐 ENEMY VALUE: [V: ?]   (Fog Masked / Unmeasured)";
        }

        if (unitStatusText != null) unitStatusText.text = "🔴 Threat: Hostile combatant sighted";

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
            float pct = (max > 0) ? (current * 100f / max) : 0;
            healthStatsText.text = (max > 0) ? $"{current:F0} / {max:F0} HP ({pct:F0}%)" : "";
        }
        if (healthFillImage != null && max > 0)
        {
            float ratio = current / max;
            healthFillImage.color = (ratio > 0.5f) ? new Color(0.18f, 0.85f, 0.28f) : (ratio > 0.25f ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.25f, 0.25f));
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
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Worker\n(50 Food)", "⚒️", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.TownCenter);
                if (unitStatusText != null) unitStatusText.text = "⚒️ Training Worker (Authoritative request sent)...";
                return;
            }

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

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.TownCenter);
                if (unitStatusText != null) unitStatusText.text = "⚒️ Training Worker (Authoritative request sent)...";
                return;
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

        int curAge = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy(localTeam).currentAge : 1;

        if (curAge < 2)
        {
            CreateGridButton("Age II Feudal\n(200F, 100G)", "🏛️", () =>
            {
                if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                {
                    NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "Age_II");
                    if (unitStatusText != null) unitStatusText.text = "🏛️ Advancing to Age II (Host validating)...";
                    return;
                }

                if (PlayerEconomy.Instance != null)
                {
                    if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(200, 0, 100), 0, localTeam))
                    {
                        if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources for Age II (Needs 200 Food, 100 Gold!)";
                        return;
                    }

                    bool upgraded = PlayerEconomy.Instance.UpgradeToAge2(localTeam);
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = upgraded ? "🏛️ Advanced to AGE II: FEUDAL! Pop Cap: 30, New tech unlocked!" : "❌ Insufficient Resources for Age II";
                    }
                    UpdateResourceRibbon();
                    RebuildCommandsForTownCenter();
                }
            });
        }
        else if (curAge == 2)
        {
            CreateGridButton("Age III Imperial\n(500F, 300G)", "👑", () =>
            {
                if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                {
                    NetworkedActionRequest.Instance?.RequestResearchAuthoritative(localTeam, "Age_III");
                    if (unitStatusText != null) unitStatusText.text = "👑 Advancing to Age III (Host validating)...";
                    return;
                }

                if (PlayerEconomy.Instance != null)
                {
                    if (!PlayerEconomy.Instance.CanAfford(new ResourceCost(500, 0, 300), 0, localTeam))
                    {
                        if (unitStatusText != null) unitStatusText.text = $"❌ Insufficient Resources for Age III (Needs 500 Food, 300 Gold!)";
                        return;
                    }

                    bool upgraded = PlayerEconomy.Instance.UpgradeToAge3(localTeam);
                    if (unitStatusText != null)
                    {
                        unitStatusText.text = upgraded ? "👑 Advanced to AGE III: IMPERIAL! Pop Cap: 40, Imperial mastery unlocked!" : "❌ Insufficient Resources for Age III";
                    }
                    UpdateResourceRibbon();
                    RebuildCommandsForTownCenter();
                }
            });
        }
    }

    private void RebuildCommandsForBarracks()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Spearman\n(60F, 20G, 1P)", "🗡️", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.Barracks);
                if (unitStatusText != null) unitStatusText.text = "🗡️ Training Spearman (Authoritative request sent)...";
                return;
            }

            if (activeBarracks == null) activeBarracks = FindAnyObjectByType<Barracks>();
            if (activeBarracks != null)
            {
                bool trained = activeBarracks.TrainSpearman();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "Training Phalanx Spearman (1 Pop)..." : "Cannot train Spearman (Needs 60F, 20G & 1 Pop)!";
                }
                Debug.Log($"[AoE HUD] Train Spearman: {(trained ? "Success" : "Failed")}");
                UpdateResourceRibbon();
            }
        });
    }

    private void RebuildCommandsForArcheryRange()
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";

        CreateGridButton("Train Archer\n(40F, 40G, 1P)", "🏹", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(localTeam, BuildingType.ArcheryRange);
                if (unitStatusText != null) unitStatusText.text = "🏹 Training Archer (Authoritative request sent)...";
                return;
            }

            if (activeArcheryRange == null) activeArcheryRange = FindAnyObjectByType<ArcheryRange>();
            if (activeArcheryRange != null)
            {
                bool trained = activeArcheryRange.TrainArcher();
                if (unitStatusText != null)
                {
                    unitStatusText.text = trained ? "Training Composite Archer (1 Pop)..." : "Cannot train Archer (Needs 40F, 40G & 1 Pop)!";
                }
                Debug.Log($"[AoE HUD] Train Archer: {(trained ? "Success" : "Failed")}");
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
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestGatherAuthoritative(localTeam, worker.unitId, nearest.name);
                    }
                    else
                    {
                        worker.CommandGather(nearest);
                    }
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
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestHarvestObeliskAuthoritative(worker.teamId, worker.unitId, obelisk.name);
                    }
                    else
                    {
                        worker.CommandHarvestObelisk(obelisk);
                    }
                    if (unitStatusText != null) unitStatusText.text = "🏛️ Moving to harvest Number Obelisk...";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "❌ No Number Obelisk found in area!";
                }
            });

            CreateGridButton("Drop Load\n(Return)", "📦", () =>
            {
                if (worker.carriedAmount > 0)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestDropOffAuthoritative(worker.teamId, worker.unitId);
                    }
                    else
                    {
                        worker.CommandDropOff();
                    }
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

            CreateGridButton("Build Obs\n(120W, 60G)", "🔭", () =>
            {
                if (BuildingPlacementManager.Instance != null)
                {
                    BuildingPlacementManager.Instance.StartPlacement(BuildingType.Observatory, worker);
                }
            });

            CreateGridButton("Build Academy\n(150W, 50G)", "🎓", () =>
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
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestAttackUnitAuthoritative(u.teamId, u.unitId, nearestEnemy.unitId);
                    }
                    else
                    {
                        u.Attack(nearestEnemy);
                    }
                    if (unitStatusText != null) unitStatusText.text = $"⚔️ Engaging hostile {nearestEnemy.unitType}!";
                }
                else
                {
                    if (unitStatusText != null) unitStatusText.text = "🛡️ No hostiles found in the area.";
                }
            });

            CreateGridButton("Hold Ground", "🛡️", () =>
            {
                if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                {
                    NetworkedActionRequest.Instance?.RequestMoveAuthoritative(u.teamId, u.unitId, u.transform.position);
                }
                else
                {
                    u.Stop();
                }
                if (unitStatusText != null) unitStatusText.text = "🛡️ Unit holding defensive ground.";
            });
        }

        CreateGridButton("Stop Order", "⏹️", () =>
        {
            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance?.RequestMoveAuthoritative(u.teamId, u.unitId, u.transform.position);
            }
            else
            {
                u.Stop();
            }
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
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestGatherAuthoritative(worker.teamId, worker.unitId, nearest.name);
                            }
                            else
                            {
                                worker.CommandGather(nearest);
                            }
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
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestHarvestObeliskAuthoritative(worker.teamId, worker.unitId, obelisk.name);
                            }
                            else
                            {
                                worker.CommandHarvestObelisk(obelisk);
                            }
                            count++;
                        }
                    }
                    if (unitStatusText != null) unitStatusText.text = $"🏛️ Dispatched {count} workers to harvest Number Obelisk!";
                }
            });

            CreateGridButton("Drop Off\n(Return)", "📦", () =>
            {
                int count = 0;
                foreach (var u in units)
                {
                    if (u is WorkerUnit worker && !worker.IsDead && worker.carriedAmount > 0)
                    {
                        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                        {
                            NetworkedActionRequest.Instance?.RequestDropOffAuthoritative(worker.teamId, worker.unitId);
                        }
                        else
                        {
                            worker.CommandDropOff();
                        }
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
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestAttackUnitAuthoritative(u.teamId, u.unitId, nearestEnemy.unitId);
                            }
                            else
                            {
                                u.Attack(nearestEnemy);
                            }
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
                foreach (var u in units)
                {
                    if (u != null && !(u is WorkerUnit))
                    {
                        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                        {
                            NetworkedActionRequest.Instance?.RequestMoveAuthoritative(u.teamId, u.unitId, u.transform.position);
                        }
                        else
                        {
                            u.Stop();
                        }
                    }
                }
                if (unitStatusText != null) unitStatusText.text = "🛡️ Military formation holding defensive ground.";
            });
        }

        // Master Spec Section 22: Formation Commands
        CreateGridButton("Line Formation\n(1.6m Line)", "➖", () =>
        {
            if (SelectionManager.Instance != null)
            {
                SelectionManager.Instance.currentFormation = FormationType.Line;
                ShowStatusMessage("🎖️ Formation: Line (1.6m Spacing)");
                if (combatStatsText != null) combatStatsText.text = $"Battalion Size: {units.Count} Units | Formation: Line";
                if (unitStatusText != null) unitStatusText.text = "🎖️ Formation: Line (1.6m Spacing)";
                SelectionManager.Instance.RealignSelectedUnitsInFormation();
            }
        });

        CreateGridButton("Box Formation\n(Square Grid)", "🔲", () =>
        {
            if (SelectionManager.Instance != null)
            {
                SelectionManager.Instance.currentFormation = FormationType.Box;
                ShowStatusMessage("🎖️ Formation: Box (Square Grid)");
                if (combatStatsText != null) combatStatsText.text = $"Battalion Size: {units.Count} Units | Formation: Box";
                if (unitStatusText != null) unitStatusText.text = "🎖️ Formation: Box (Square Grid)";
                SelectionManager.Instance.RealignSelectedUnitsInFormation();
            }
        });

        CreateGridButton("Stop All\n(Halt)", "⏹️", () =>
        {
            foreach (var u in units)
            {
                if (u != null)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestMoveAuthoritative(u.teamId, u.unitId, u.transform.position);
                    }
                    else
                    {
                        u.Stop();
                    }
                }
            }
            if (unitStatusText != null) unitStatusText.text = "⏹️ Entire selected group halted.";
        });
    }

    private void CreateGridButton(string label, string icon, UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnObj = new GameObject($"CmdBtn_{icon}");
        btnObj.transform.SetParent(commandGridContainer, false);

        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(106, 60);

        Image img = btnObj.AddComponent<Image>();
        img.color = new Color(0.16f, 0.13f, 0.10f, 0.98f); // Medieval dark oak slate
        img.raycastTarget = true;

        Outline outl = btnObj.AddComponent<Outline>();
        outl.effectColor = new Color(0.78f, 0.65f, 0.35f, 0.95f); // Gold/Bronze trim
        outl.effectDistance = new Vector2(1.2f, -1.2f);

        Button btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = img;

        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.3f, 1.15f, 0.7f, 1f); // Golden glow highlight
        cb.pressedColor = new Color(0.5f, 0.4f, 0.25f, 1f);
        cb.selectedColor = Color.white;
        btn.colors = cb;

        btn.onClick.AddListener(() =>
        {
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
        });
        btn.onClick.AddListener(onClick);

        // Text label
        GameObject txtObj = new GameObject("BtnText");
        txtObj.transform.SetParent(btnObj.transform, false);
        RectTransform txtRT = txtObj.AddComponent<RectTransform>();
        txtRT.anchorMin = Vector2.zero;
        txtRT.anchorMax = Vector2.one;
        txtRT.offsetMin = new Vector2(2, 2);
        txtRT.offsetMax = new Vector2(-2, -2);

        Text txt = txtObj.AddComponent<Text>();
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", 12);
        txt.fontSize = 12;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(1f, 0.95f, 0.85f); // Rich warm ivory
        txt.text = label;
        txt.raycastTarget = false;

        Outline txtOut = txtObj.AddComponent<Outline>();
        txtOut.effectColor = new Color(0f, 0f, 0f, 0.9f);
        txtOut.effectDistance = new Vector2(1f, -1f);

        commandButtons.Add(btnObj);
    }

    public void ShowStatusMessage(string msg)
    {
        if (unitStatusText != null) unitStatusText.text = msg;
    }
}
