using System;
using System.Collections;
using System.Linq;
using UnityEngine;

// Standalone opt-in: -host/-client -autoready -room UNIQUE -netparity -fps N [-netleave client].
// The second match ends by the -netleave peer (default host) quitting; the other peer must win by opponent-left.
// Only the host creates test fixtures. Every tested client action uses the ordinary command path.
public class NetworkCommandChecks : MonoBehaviour
{
    internal static readonly bool GatewayOutageCheck = Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-aigatewayoutage") >= 0;
    internal static readonly bool PanelFollowupCheck = Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-aipanelfollowup") >= 0;
    private const string OutcomePlan = "07b00000000000000000000000000001";
    private static bool OutcomeCheck => Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), "-netaioutcome") >= 0;
    internal const string DisconnectPlan = "07a00000000000000000000000000002";
    internal const string LateApprovalPlan = "07a00000000000000000000000000003";
    internal static readonly bool MissingApprovalCheck = Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-netaimissingapproval") >= 0;
    internal static readonly bool LateApprovalCheck = MissingApprovalCheck || (Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-netailateapproval") >= 0);
    internal static readonly bool ApprovalDisconnectCheck = Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-netaiapprovaldisconnect") >= 0;
    private static bool started;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!Debug.isDebugBuild || started || (!GatewayOutageCheck && !PanelFollowupCheck && !LateApprovalCheck && !ApprovalDisconnectCheck && !OutcomeCheck &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-netparity") < 0)) return;
        started = true;
        var go = new GameObject("NetworkCommandChecks");
        DontDestroyOnLoad(go);
        go.AddComponent<NetworkCommandChecks>();
    }

    private static Unit UnitById(string id) => FogOfWarManager.RegisteredUnits.FirstOrDefault(u => u != null && u.unitId == id);
    private static Building BuildingById(string id) => FogOfWarManager.RegisteredBuildings.FirstOrDefault(b => b != null && b.buildingId == id);
    private static readonly string Team = "Player2";
    private static readonly bool ClientLeaves = Environment.GetCommandLineArgs().SkipWhile(a => a != "-netleave").Skip(1).FirstOrDefault() == "client";
    private static bool WonByOpponentLeft(string winner) => GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded
        && GameVictoryManager.Instance.EndedByOpponentLeft && GameVictoryManager.Instance.Winner == winner;

    private IEnumerator Check(string name, Action command, Func<bool> result, float timeout = 30f, bool allowEndedMatch = false)
    {
        command?.Invoke();
        float end = Time.realtimeSinceStartup + timeout;
        while (!result() && Time.realtimeSinceStartup < end)
        {
            if (!allowEndedMatch && RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority
                && GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) break;
            yield return null;
        }
        if (!result())
        {
            Debug.LogError("[NetParity] FAIL " + name);
            if (OutcomeCheck) LogOutcomeStates("failed snapshot");
            var helper = UnitById("ParityHelper");
            if (helper != null) Debug.LogError($"[NetParity] helper state={helper.state} hp={helper.currentHealth} hold={helper.holdGround} pos={helper.transform.position} garrison={helper.garrisonedIn}");
            Application.Quit(1);
            throw new InvalidOperationException("Network parity failed: " + name);
        }
        Debug.Log("[NetParity] PASS " + name);
    }

    private static Vector3 BuildSpot(BuildingType type, Vector3 origin)
    {
        var gm = GridManager.Instance;
        var node = gm.NodeFromWorldPoint(origin);
        var tile = BuildingPlacementManager.ValidTilesAround(type, Team, new Vector2Int(node.gridX, node.gridY), 30).First();
        var ctx = gm.Context;
        return BuildingPlacementManager.SnapToFootprint(type, CoordinateUtility.GridToWorld(tile, ctx.Width, ctx.Height, ctx.CellSize));
    }

    private static void FixtureBuilding(BuildingType type, Vector3 origin, string id)
    {
        var b = Building.Create(type, Team, BuildSpot(type, origin), id);
        GridManager.Instance.StampBuildingObstacle(b);
    }

    private static Unit FixtureUnit(UnitType type, string team, Vector3 pos, string id, bool passive = false)
    {
        var unit = Unit.Create(type, team, pos);
        unit.unitId = id;
        unit.holdGround = true;
        FogOfWarManager.RegisterUnit(unit);
        if (passive)
        {
            unit.maxHealth *= 100; // Keep the combat target alive until later operation checks.
            unit.currentHealth = unit.maxHealth;
            unit.enabled = false;
        }
        return unit;
    }

    private IEnumerator WeatherTransition()
    {
        while (PlayerEconomy.Instance.GetEconomy(Team).currentAge < 2) yield return null;
        WeatherManager.Instance.SetWeather(WeatherType.Storm);
        Debug.Log("[NetParity] host weather transition Storm");
    }


    private static void LogOutcomeStates(string label)
    {
        var rows = CombatSystem.IsAuthority ? VisibilityService.FilterActionOutcomes(Team) : ClientNetworkSync.Instance?.ActionOutcomes;
        Debug.Log("[NetAiOutcome] " + label + " " + (rows == null ? "missing" :
            string.Join(", ", rows.Select(row => row.actionIndex + ":" + row.state))));
    }

    private static ActionPlanData OutcomePlanFor(Vector3 origin)
    {
        var position = BuildSpot(BuildingType.House, origin);
        var tile = GridManager.Instance.NodeFromWorldPoint(position);
        return new ActionPlanData
        {
            plan_id = OutcomePlan,
            actions = new System.Collections.Generic.List<ActionData>
            {
                new() { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1, reason = "Network check" },
                new() { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1, reason = "Network check" },
                new() { actionType = "BUILD", buildingType = "House", targetTile = new Vector2Int(tile.gridX, tile.gridY), reason = "Network check" },
                new() { actionType = "TRAIN_UNIT", unitType = "Spearman", count = 2, reason = "Network loss check" }
            }
        };
    }

    private IEnumerator CheckAiOutcomes()
    {
        bool host = RTSNetworkManager.Instance.IsHostAuthority;
        AiCommanderPanel panel = !host && !Application.isBatchMode ? AiCommanderPanel.Instance : null;
        const string lossProducer = "Player2_Barracks_0";
        if (host)
        {
            var producer = BuildingById("Player2_TownCenter_0");
            var economy = PlayerEconomy.Instance.GetEconomy(Team);
            economy.food = economy.wood = economy.gold = 10000;
            economy.maxPopulation = 60;
            if (producer == null || !producer.TrainUnit(UnitType.Worker))
            {
                Debug.LogError("[NetParity] FAIL manual training fixture");
                Application.Quit(1);
                yield break;
            }
            var plan = OutcomePlanFor(producer.transform.position);
            bool cheats = DebugCheatManager.CheatsAvailable;
            try
            {
                DebugCheatManager.CheatsAvailable = true;
                AiRequestRouter.RememberDebugPlan(Team, plan);
            }
            finally { DebugCheatManager.CheatsAvailable = cheats; }
        }
        else
        {
            yield return new WaitForSecondsRealtime(2f);
            if (panel != null)
            {
                panel.ShowPlan(OutcomePlanFor(BuildingById("Player2_TownCenter_0").transform.position), Team);
                panel.OnApproveClicked();
                panel.HidePanel();
            }
            else if (Application.isBatchMode)
            {
                bool sent = false;
                yield return Check("remote plan decision sent", () => sent = FusionSession.Instance.SendPlanDecision(OutcomePlan, true), () => sent, 1f);
            }
            else yield return Check("graphical client has AI panel", null, () => panel != null, 1f);
        }

        if (!host)
        {
            var commands = NetworkedActionRequest.Instance;
            int CountLossState(string state) => ClientNetworkSync.Instance.ActionOutcomes.Count(
                row => row.planId == OutcomePlan && row.actionIndex == 3 && row.state == state);
            yield return Check("loss fixture queued", null, () => CountLossState("Queued") == 2, 12f);
            if (panel != null)
            {
                yield return Check("host approval arrived before conversation reset", null, () => panel.HasUnread, 4f);
                panel.TogglePanel();
                panel.HidePanel();
                // Simulate the gateway reset without contacting a model provider.
                typeof(AiCommanderPanel).GetField("_conversationId", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(panel, Guid.NewGuid().ToString("N"));
            }
            yield return Check("training cancellation replicated", () => commands.RequestCancelTrainAuthoritative(Team, lossProducer),
                () => CountLossState("Cancelled") == 1 && CountLossState("Queued") == 1, 8f);
            yield return Check("producer loss replicated", () => commands.RequestDemolishAuthoritative(Team, lossProducer),
                () => CountLossState("ProducerLost") == 1 && CountLossState("Cancelled") == 1, 8f);
        }

        bool Completed()
        {
            var rows = host ? VisibilityService.FilterActionOutcomes(Team) : ClientNetworkSync.Instance?.ActionOutcomes;
            if (rows == null || rows.Count != 5 || rows.Any(row => row.planId != OutcomePlan)
                || rows.Select(row => row.id).Distinct().Count() != 5) return false;
            if (!rows.Where(row => row.actionType == "TRAIN_UNIT" && row.state == "Completed")
                    .Select(row => row.actionIndex).OrderBy(index => index).SequenceEqual(new[] { 0, 1 }) ||
                !rows.Any(row => row.actionType == "BUILD" && row.actionIndex == 2 && row.state == "Completed")) return false;
            var losses = rows.Where(row => row.actionType == "TRAIN_UNIT" && row.actionIndex == 3);
            if (!losses.Select(row => row.state).OrderBy(state => state)
                    .SequenceEqual(new[] { "Cancelled", "ProducerLost" })) return false;
            if (!host) return true;
            var receipt = AiRequestRouter.HostConstructionReceipts(Team).Single();
            var building = BuildingById(receipt.BuildingId);
            return receipt.siteId != receipt.BuildingId && building != null && !building.IsUnderConstruction
                && building.buildingType == BuildingType.House && building.teamId == Team
                && VisibilityService.FilterActionOutcomes("Player1").Count == 0;
        }

        yield return Check("distinct completion, cancellation and producer loss outcomes", null, Completed, 120f);
        if (panel != null) yield return CheckOutcomePanel(panel);
        if (!host)
        {
            bool sent = false;
            yield return Check("duplicate decision sent", () => sent = FusionSession.Instance.SendPlanDecision(OutcomePlan, true), () => sent, 1f);
        }
        yield return new WaitForSecondsRealtime(host ? 6f : 2f);
        yield return Check("replayed approval leaves outcome count unchanged", null, Completed, 1f, allowEndedMatch: true);
        yield return CheckSiteLoss(host);
        Debug.Log("[NetAiOutcome] COMPLETE " + (host ? "host" : "client"));
        if (!host) yield return new WaitForSecondsRealtime(8f);
        Application.Quit(0);
    }

    private IEnumerator CheckOutcomePanel(AiCommanderPanel panel)
    {
        string shotDirectory = Environment.GetCommandLineArgs().SkipWhile(a => a != "-netshots").Skip(1).FirstOrDefault();
        string expected = GameSettings.Language == 0 ? "inşaatı tamamlandı." : "construction completed.";
        bool HasLine(bool visible) => Resources.FindObjectsOfTypeAll<TMPro.TMP_Text>().Any(line =>
            line.name == "ChatLine" && line.gameObject.scene == panel.gameObject.scene &&
            (!visible || line.gameObject.activeInHierarchy) && line.text.Contains(expected));
        yield return Check("hidden panel receives completion without opening", null,
            () => !panel.IsOpen && panel.HasUnread, 4f);
        yield return Check("hidden panel contains completion text", null, () => HasLine(false), 4f);
        if (!string.IsNullOrEmpty(shotDirectory))
        {
            System.IO.Directory.CreateDirectory(shotDirectory);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDirectory, "outcome-hidden.png"));
        }
        panel.TogglePanel();
        yield return Check("opened panel shows completion and clears unread", null,
            () => panel.IsOpen && !panel.HasUnread && HasLine(true), 2f);
        var chatScroll = panel.GetComponentsInChildren<UnityEngine.UI.ScrollRect>()
            .FirstOrDefault(scroll => scroll.content != null && scroll.content.Find("ChatLine") != null);
        yield return Check("opened panel follows newest result", null,
            () => chatScroll != null && chatScroll.verticalNormalizedPosition <= 0.02f, 2f);
        if (!string.IsNullOrEmpty(shotDirectory))
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDirectory, "outcome-open.png"));
        }
    }

    private IEnumerator CheckSiteLoss(bool host)
    {
        const string planId = "07e00000000000000000000000000001";
        if (host)
        {
            var worker = (WorkerUnit)UnitById("Player2_Worker");
            var commands = NetworkedActionRequest.Instance;
            bool started = false;
            yield return Check("cancellation site starts", () =>
            {
                started = commands.ExecuteHostBuildValidation(Team, worker.unitId, BuildingType.House,
                    BuildSpot(BuildingType.House, worker.transform.position), planId, 0);
            }, () => started, 1f);
            yield return new WaitForSecondsRealtime(1f);
            worker.Stop();
            yield return null;
            started = false;
            yield return Check("destruction site starts", () =>
            {
                started = commands.ExecuteHostBuildValidation(Team, worker.unitId, BuildingType.House,
                    BuildSpot(BuildingType.House, worker.transform.position), planId, 1);
            }, () => started, 1f);
            var receipt = AiRequestRouter.HostConstructionReceipts(Team)
                .Single(row => row.planId == planId && row.actionIndex == 1);
            yield return Check("destruction site registered", null, () => BuildingById(receipt.siteId) != null, 4f);
            yield return new WaitForSecondsRealtime(1f);
            var site = BuildingById(receipt.siteId);
            site.TakeDamage(site.currentHealth);
        }

        bool SawTerminalStates()
        {
            var rows = host ? VisibilityService.FilterActionOutcomes(Team) : ClientNetworkSync.Instance?.ActionOutcomes;
            var sites = rows?.Where(row => row.planId == planId && row.actionType == "BUILD")
                .OrderBy(row => row.actionIndex).ToArray();
            return sites?.Length == 2 && sites[0].id != sites[1].id &&
                sites[0].actionIndex == 0 && sites[0].state == "Cancelled" &&
                sites[1].actionIndex == 1 && sites[1].state == "Destroyed";
        }

        yield return Check("separate site cancellation and destruction", null, SawTerminalStates, 20f);
        if (host) yield return new WaitForSecondsRealtime(3f);
    }

    private IEnumerator CheckApprovalDisconnect()
    {
        if (RTSNetworkManager.Instance.IsHostAuthority)
        {
            yield return new WaitForSecondsRealtime(30f);
            Debug.LogError("[NetParity] FAIL host did not receive approval");
            Application.Quit(1);
            yield break;
        }
        var panel = AiCommanderPanel.Instance;
        yield return Check("disconnect test has AI panel", null, () => panel != null);
        var plan = OutcomePlanFor(BuildingById("Player2_TownCenter_0").transform.position);
        plan.plan_id = DisconnectPlan;
        panel.ShowPlan(plan, Team);
        panel.OnApproveClicked();
        panel.HidePanel();
        yield return Check("host disconnect ended the match", null, () => WonByOpponentLeft(Team), 90f);
        string expected = GameSettings.Language == 0 ? "Plan sonucu doğrulanamadı." : "Plan result could not be confirmed.";
        int Notices() => panel.GetComponentsInChildren<TMPro.TMP_Text>(true)
            .Count(line => line.name == "ChatLine" && line.text.Contains(expected));
        yield return Check("disconnect shows one unconfirmed approval", null,
            () => !panel.IsOpen && panel.HasUnread && Notices() == 1, 3f);
        yield return new WaitForSecondsRealtime(16f);
        yield return Check("approval timeout does not duplicate the notice", null, () => Notices() == 1, 0f);
        Application.Quit(0);
    }

    private IEnumerator CheckLateApproval()
    {
        var plan = new ActionPlanData
        {
            plan_id = LateApprovalPlan,
            actions = new System.Collections.Generic.List<ActionData>
            {
                new() { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1, reason = "Network check" }
            }
        };
        if (MissingApprovalCheck)
        {
            var origin = BuildingById("Player2_TownCenter_0").transform.position;
            plan.actions.Add(OutcomePlanFor(origin).actions.Single(action => action.actionType == "BUILD"));
        }
        if (RTSNetworkManager.Instance.IsHostAuthority)
        {
            var economy = PlayerEconomy.Instance.GetEconomy(Team);
            economy.food = economy.wood = 1000;
            economy.maxPopulation = 60;
            bool cheats = DebugCheatManager.CheatsAvailable;
            try
            {
                DebugCheatManager.CheatsAvailable = true;
                AiRequestRouter.RememberDebugPlan(Team, plan);
            }
            finally { DebugCheatManager.CheatsAvailable = cheats; }
            yield return Check("each approval action completed once", null, () =>
            {
                var rows = VisibilityService.FilterActionOutcomes(Team).Where(row => row.planId == LateApprovalPlan).ToArray();
                return rows.Length == plan.actions.Count && plan.actions.Select((action, index) =>
                    rows.Count(row => row.actionIndex == index && row.actionType == action.actionType && row.state == "Completed"))
                    .All(count => count == 1);
            }, 90f);
            if (MissingApprovalCheck)
            {
                string firstMatch = AiRequestRouter.HostOutcomeMatchId;
                yield return Check("first match ended", null, () => GameVictoryManager.Instance != null &&
                    GameVictoryManager.Instance.EndedBySurrender, 30f, true);
                yield return CheckFinalStats();
                yield return Check("host entered second lobby", null, InFreshLobby, 30f, true);
                yield return Check("second host match has no old outcomes", null, () =>
                    RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame &&
                    AiRequestRouter.HostOutcomeMatchId != firstMatch &&
                    VisibilityService.FilterActionOutcomes(Team).Count == 0, 120f, true);
            }
            yield return Check("client finished approval check", null, () => WonByOpponentLeft("Player1"), 90f, true);
        }
        else
        {
            yield return new WaitForSecondsRealtime(2f);
            var panel = AiCommanderPanel.Instance;
            yield return Check("late approval test has AI panel", null, () => panel != null);
            panel.ShowPlan(plan, Team);
            panel.OnApproveClicked();
            panel.HidePanel();
            int Lines(string text) => panel.GetComponentsInChildren<TMPro.TMP_Text>(true)
                .Count(line => line.name == "ChatLine" && line.text.Contains(text));
            string unknown = GameSettings.Language == 0 ? "Plan sonucu doğrulanamadı." : "Plan result could not be confirmed.";
            yield return Check("real timeout before reply", null,
                () => !panel.IsOpen && panel.HasUnread && Lines(unknown) == 1 && Lines("[OK]") == 0, 19f);
            if (!MissingApprovalCheck)
                yield return Check("late host reply accepted once", null, () => Lines("[OK]") == 1 && Lines(unknown) == 1, 12f);
            yield return Check("panel reports worker completion", null,
                () => Lines(UiText.Format("ai.outcome.train", 1, UiText.Translate("Worker"))) == 1, 45f);
            if (MissingApprovalCheck)
            {
                string house = GameSettings.Language == 0 ? "inşaatı tamamlandı." : "construction completed.";
                yield return Check("missing reply still reports house completion", null, () => Lines(house) == 1, 65f);
                yield return Check("missing reply leaves plan unconfirmed", null, () => Lines("[OK]") == 0 && Lines(unknown) == 1, 0f);
                string firstMatch = ClientNetworkSync.Instance.OutcomeMatchId;
                yield return Check("client surrendered after approval check",
                    () => NetworkedActionRequest.Instance.RequestSurrender(Team),
                    () => GameVictoryManager.Instance != null && GameVictoryManager.Instance.EndedBySurrender, 30f, true);
                yield return CheckFinalStats();
                yield return Check("client entered second lobby", () => RTSNetworkManager.Instance.ReturnToLobby(), InFreshLobby, 30f, true);
                yield return Check("second client match has fresh panel and no old outcomes", null, () =>
                {
                    var sync = ClientNetworkSync.Instance;
                    var freshPanel = AiCommanderPanel.Instance;
                    return RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame &&
                        sync != null && sync.isConnectedToHost && !string.IsNullOrEmpty(firstMatch) &&
                        sync.OutcomeMatchId != firstMatch && sync.ActionOutcomes.Count == 0 &&
                        freshPanel != null && freshPanel != panel && !freshPanel.HasUnread &&
                        !freshPanel.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(line => line.name == "ChatLine");
                }, 120f, true);
            }
        }
        Application.Quit(0);
    }

    private IEnumerator CheckFinalStats()
    {
        string finalStats = MatchStats.ToJson();
        if (RTSNetworkManager.Instance.IsHostAuthority)
        {
            var producer = FogOfWarManager.RegisteredBuildings.FirstOrDefault(b => b is TownCenter && b.teamId == Team && !b.IsDestroyed);
            yield return Check("post-match host has producer", null, () => producer != null, 0f, true);
            var commands = NetworkedActionRequest.Instance;
            int queued = producer.QueueCount, health = producer.currentHealth;
            Vector3 rally = producer.RallyPoint;
            bool hadRally = producer.HasRallyPoint;
            yield return Check("post-match local host commands rejected", null, () =>
                !commands.RequestCancelTrainAuthoritative(Team, producer.buildingId)
                && !commands.RequestTrainUnitAuthoritative(Team, producer.buildingType, producer.buildingId, UnitType.Worker)
                && !commands.RequestSetRallyAuthoritative(Team, producer.buildingId, rally + Vector3.right)
                && !commands.RequestDemolishAuthoritative(Team, producer.buildingId)
                && NetworkedActionRequest.HostRejectReason == "match ended", 0f, true);
            yield return Check("post-match rejected commands kept producer intact", null, () =>
                producer.QueueCount == queued && producer.currentHealth == health && !producer.IsDestroyed
                && producer.RallyPoint == rally && producer.HasRallyPoint == hadRally, 0f, true);
        }
        yield return new WaitForSecondsRealtime(10f);
        yield return Check("final match statistics remained stable", null, () => MatchStats.ToJson() == finalStats, 0f, true);
        using var sha = System.Security.Cryptography.SHA256.Create();
        Debug.Log("[NetParity] Final stats SHA-256 " + BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(finalStats))));
    }

    private static bool InFreshLobby() => RTSNetworkManager.Instance != null &&
        RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame &&
        GameVictoryManager.Instance != null && !GameVictoryManager.Instance.IsGameEnded;

    private IEnumerator Start()
    {
        if (GatewayOutageCheck || PanelFollowupCheck)
        {
            yield return Check("gateway test initialized", null, () => RTSNetworkManager.Instance != null);
            if (RTSNetworkManager.Instance.offline) RTSNetworkManager.Instance.StartSoloMatch();
            yield return Check("gateway test match started", null, () => RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame, 120f);
            if (!RTSNetworkManager.Instance.offline && RTSNetworkManager.Instance.IsHostAuthority)
            {
                yield return Check("remote panel check finished", null, () => WonByOpponentLeft("Player1"), 100f, true);
                Application.Quit(0);
                yield break;
            }
            yield return Check("gateway test has AI panel", null, () => AiCommanderPanel.Instance != null);
            var panel = AiCommanderPanel.Instance;
            bool HasLine(string text) => panel.GetComponentsInChildren<TMPro.TMP_Text>(true)
                .Any(line => line.name == "ChatLine" && line.text.Contains(text));
            if (PanelFollowupCheck)
            {
                yield return Check("first proposal appears", () => panel.AskCommander("Plan one Worker"),
                    () => panel.PendingPlan?.actions?.Count == 1 && panel.PendingPlan.actions[0].count == 1);
                var first = panel.PendingPlan;
                yield return Check("why button preserves the proposal", panel.OnAskWhyClicked,
                    () => panel.PendingPlan == first && HasLine("Fixture reason"), 2f);
                yield return new WaitForSecondsRealtime(2.1f);
                yield return Check("follow-up answer preserves the proposal", () => panel.AskCommander("Why this plan?"),
                    () => panel.PendingPlan == first && HasLine("Fixture explanation"));
                yield return new WaitForSecondsRealtime(2.1f);
                yield return Check("explicit edit replaces the proposal", () => panel.AskCommander("Change to two Workers"),
                    () => panel.PendingPlan != null && panel.PendingPlan.plan_id != first.plan_id &&
                        panel.PendingPlan.actions?.Count == 1 && panel.PendingPlan.actions[0].count == 2);
                var revised = panel.PendingPlan;
                var input = panel.GetComponentInChildren<TMPro.TMP_InputField>(true);
                yield return Check("panel has draft input", null, () => input != null, 0f);
                yield return new WaitForSecondsRealtime(2.1f);
                const string questionDraft = "Hold question", secondDraft = "Second draft";
                input.text = questionDraft;
                panel.OnAskClicked();
                yield return Check("accepted question clears its input", null, () => input.text.Length == 0, 2f);
                yield return new WaitForSecondsRealtime(0.5f);
                input.text = secondDraft;
                panel.OnAskClicked();
                panel.HidePanel();
                panel.CancelQuery();
                string cancelled = GameSettings.Language == 0 ? "AI isteği iptal edildi." : "AI request cancelled.";
                yield return Check("hidden cancellation preserves plan and draft", null, () =>
                    !panel.IsOpen && panel.HasUnread && HasLine(cancelled) && input.text == secondDraft &&
                    panel.PendingPlan == revised, 8f);
                yield return new WaitForSecondsRealtime(4f);
                yield return Check("cancelled response and draft did not arrive", null,
                    () => !HasLine("Cancelled fixture reply") && !HasLine("Draft fixture reply"), 0f);
                panel.TogglePanel();
                yield return Check("draft sends only on explicit submit", panel.OnAskClicked,
                    () => HasLine("Draft fixture reply") && input.text.Length == 0 && panel.PendingPlan == revised);
                Application.Quit(0);
                yield break;
            }
            string reset = GameSettings.Language == 0 ? "AI bağlantısı kesildi" : "AI connection was interrupted";
            yield return Check("gateway outage resets the conversation",
                () => panel.AskCommander("Gateway outage check"), () => HasLine(reset), 75f);
            yield return Check("retry after gateway restart", panel.OnRetryClicked, () => HasLine("Gateway recovered"), 20f);
            Application.Quit(0);
            yield break;
        }
        yield return Check("match start", null, () => RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame, 120f);
        yield return new WaitForSecondsRealtime(3f);
        if (LateApprovalCheck)
        {
            yield return CheckLateApproval();
            yield break;
        }
        if (ApprovalDisconnectCheck)
        {
            yield return CheckApprovalDisconnect();
            yield break;
        }
        if (OutcomeCheck)
        {
            yield return CheckAiOutcomes();
            yield break;
        }
        var commands = NetworkedActionRequest.Instance;
        var tc = BuildingById("Player2_TownCenter_0");
        var worker = (WorkerUnit)UnitById("Player2_Worker");
        if (RTSNetworkManager.Instance.IsHostAuthority)
        {
            GameData.DevProductionSpeed = 10f; // Existing development acceleration, confined to this opt-in test process.
            var eco = PlayerEconomy.Instance.GetEconomy(Team);
            eco.food = eco.wood = eco.gold = 10000; // Fixture funds, never written to game data or saved settings.
            eco.numberEssence = 1000;
            FixtureBuilding(BuildingType.TownCenter, tc.transform.position, "ParityTC");
            FixtureBuilding(BuildingType.Academy, tc.transform.position, "ParityAcademy");
            FixtureBuilding(BuildingType.Observatory, tc.transform.position, "ParityObservatory");
            WeatherManager.Instance.SetWeather(WeatherType.Clear);
            StartCoroutine(WeatherTransition());
            var hostile = Building.Create(BuildingType.House, "Player1", BuildSpot(BuildingType.House, worker.transform.position), "ParityEnemyHouse");
            GridManager.Instance.StampBuildingObstacle(hostile);
            FixtureUnit(UnitType.Worker, Team, worker.transform.position + Vector3.forward * 2, "ParityHelper");
            FixtureUnit(UnitType.Spearman, Team, worker.transform.position + Vector3.right * 2, "ParitySoldier");
            FixtureUnit(UnitType.NumericAdept, Team, worker.transform.position - Vector3.right * 2, "ParityAdept");
            FixtureUnit(UnitType.Archer, Team, worker.transform.position - Vector3.forward * 2, "ParityArcher");   // client arrow release
            FixtureUnit(UnitType.Spearman, "Player1", worker.transform.position + Vector3.forward * 5, "ParityEnemy", true);
            yield return Check("client surrender on host", null, () => GameVictoryManager.Instance.IsGameEnded && GameVictoryManager.Instance.EndedBySurrender && GameVictoryManager.Instance.Winner == "Player1", 300f);
            yield return Check("host lobby return", null, () => RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame && GameVictoryManager.Instance != null && !GameVictoryManager.Instance.IsGameEnded, allowEndedMatch: true);
            yield return Check("host second match", null, () => RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame && UnitById("Player2_Worker") != null, 120f, allowEndedMatch: true);
            if (ClientLeaves) yield return Check("client disconnect -> host wins", null, () => WonByOpponentLeft("Player1"), 90f, allowEndedMatch: true);
            else yield return new WaitForSecondsRealtime(5f); // Keep authority alive until the client receives the new match's first state.
            Debug.Log("[NetParity] COMPLETE host");
            Application.Quit();
            yield break;
        }

        yield return Check("fixture replication", null, () => BuildingById("ParityTC") != null && UnitById("ParityAdept") != null && UnitById("ParityEnemy") != null && BuildingById("ParityEnemyHouse") != null);
        var selected = BuildingById("ParityTC");
        var helper = (WorkerUnit)UnitById("ParityHelper");
        var soldier = UnitById("ParitySoldier");
        var adept = UnitById("ParityAdept");
        var enemy = UnitById("ParityEnemy");
        var ecoClient = PlayerEconomy.Instance.GetEconomy(Team);

        Vector3 rally = worker.transform.position + Vector3.right * 3;
        yield return Check("rally", () => commands.RequestSetRallyAuthoritative(Team, selected.buildingId, rally), () => selected.HasRallyPoint && (selected.RallyPoint - rally).sqrMagnitude < 0.01f);
        int initialFood = ecoClient.food;
        yield return Check("selected training", () => commands.RequestTrainUnitAuthoritative(Team, BuildingType.TownCenter, selected.buildingId), () => selected.QueueCount == 1 && tc.QueueCount == 0);
        yield return Check("cancel/refund", () => commands.RequestCancelTrainAuthoritative(Team, selected.buildingId), () => selected.QueueCount == 0 && ecoClient.food == initialFood);
        int workers = FogOfWarManager.RegisteredUnits.Count(u => u != null && u.teamId == Team && u.unitType == UnitType.Worker);
        yield return Check("training completion/spawn", () => commands.RequestTrainUnitAuthoritative(Team, BuildingType.TownCenter, selected.buildingId),
            () => selected.QueueCount == 0 && FogOfWarManager.RegisteredUnits.Count(u => u != null && u.teamId == Team && u.unitType == UnitType.Worker) > workers);
        yield return Check("garrison", () => commands.RequestGarrisonAuthoritative(Team, worker.unitId, tc.buildingId), () => worker.IsGarrisoned);
        yield return Check("unload", () => commands.RequestUnloadAuthoritative(Team, tc.buildingId), () => !worker.IsGarrisoned);

        Vector3 before = helper.transform.position;
        float formationSpeed = helper.moveSpeed * 0.5f;
        yield return Check("formation move", () => commands.RequestMoveAuthoritative(Team, helper.unitId, before + Vector3.right * 4, formationSpeed: formationSpeed),
            () => helper.formationMoveSpeed == formationSpeed && Vector3.Distance(before, helper.transform.position) > 1f);
        yield return Check("stop", () => commands.RequestStopAuthoritative(Team, helper.unitId), () => helper.formationMoveSpeed == null && helper.state != UnitState.Moving);
        yield return Check("hold", () => commands.RequestStopAuthoritative(Team, soldier.unitId, true), () => soldier.holdGround && soldier.state != UnitState.Moving);
        yield return Check("release", () => commands.RequestStopAuthoritative(Team, soldier.unitId, false), () => !soldier.holdGround);
        yield return Check("attack-move", () => commands.RequestMoveAuthoritative(Team, soldier.unitId, enemy.transform.position, true), () => soldier.state == UnitState.Moving || soldier.state == UnitState.Attacking);
        yield return Check("attack", () => commands.RequestAttackUnitAuthoritative(Team, soldier.unitId, enemy.unitId), () => soldier.state == UnitState.Attacking);
        yield return Check("stop attack", () => commands.RequestStopAuthoritative(Team, soldier.unitId, true), () => soldier.holdGround && soldier.state != UnitState.Moving);
        var enemyHouse = BuildingById("ParityEnemyHouse");
        int houseHp = enemyHouse.currentHealth;
        yield return Check("attack building/damage", () => commands.RequestAttackBuildingAuthoritative(Team, soldier.unitId, enemyHouse.buildingId), () => enemyHouse.currentHealth < houseHp);
        yield return Check("stop building attack", () => commands.RequestStopAuthoritative(Team, soldier.unitId, true), () => soldier.holdGround && soldier.state != UnitState.Moving);

        var resource = FogOfWarManager.RegisteredResources.Where(n => n != null && !n.IsDepleted && n.resourceType == ResourceType.Food)
            .OrderBy(n => (n.transform.position - worker.transform.position).sqrMagnitude).First();
        yield return Check("gather/cargo", () => commands.RequestGatherAuthoritative(Team, worker.unitId, resource.name), () => worker.carriedAmount > 0, 60f);
        int food = ecoClient.food;
        yield return Check("dropoff/resources", () => commands.RequestDropOffAuthoritative(Team, worker.unitId), () => worker.carriedAmount == 0 && ecoClient.food > food, 60f);
        yield return Check("stop gathering", () => commands.RequestStopAuthoritative(Team, worker.unitId), () => worker.state != UnitState.Gathering && worker.state != UnitState.Carrying);

        Vector3 sitePos = BuildSpot(BuildingType.House, tc.transform.position);
        Building site = null;
        yield return Check("construction start", () => commands.RequestBuildAuthoritative(Team, worker.unitId, BuildingType.House, sitePos), () =>
        {
            site = FogOfWarManager.RegisteredBuildings.FirstOrDefault(b => b != null && b.teamId == Team && b.IsUnderConstruction && b.buildingType == BuildingType.House);
            return site != null;
        });
        yield return Check("help build", () => commands.RequestHelpBuildAuthoritative(Team, helper.unitId, site.buildingId), () => helper.state == UnitState.Moving || helper.state == UnitState.Constructing);
        yield return Check("construction completion/type", null, () => FogOfWarManager.RegisteredBuildings.Any(b => b is House && b.teamId == Team && !b.IsUnderConstruction && (b.transform.position - sitePos).sqrMagnitude < 0.1f), 60f);

        yield return Check("research/worker upgrades", () => commands.RequestResearchAuthoritative(Team, "Wheelbarrow"), () => ecoClient.HasResearched("Wheelbarrow") && worker.carryBonus > 0);
        yield return Check("Age II", () => commands.RequestResearchAuthoritative(Team, "AgeII"), () => ecoClient.currentAge == 2 && ecoClient.maxPopulation >= GameData.FindTechnology("AgeII").populationCap);
        yield return Check("weather transition", null, () => WeatherManager.Instance.currentWeather == WeatherType.Storm && WeatherManager.Instance.NextWeatherKnown);
        yield return Check("Age III", () => commands.RequestResearchAuthoritative(Team, "AgeIII"), () => ecoClient.currentAge == 3);

        int value = soldier.unitValue, essence = ecoClient.numberEssence;
        yield return Check("ADD/value/essence/cooldown", () => commands.RequestOperationAuthoritative(Team, "ADD", soldier.unitId, 1, adept.unitId),
            () => soldier.unitValue > value && ecoClient.numberEssence < essence && OperationService.CooldownRemaining(adept, "ADD") > 0);
        yield return Check("MEASURE/reveal", () => commands.RequestOperationAuthoritative(Team, "MEASURE", enemy.unitId, 0, adept.unitId),
            () => enemy.isValueRevealed && OperationService.CooldownRemaining(adept, "MEASURE") > 0);
        value = enemy.unitValue;
        yield return Check("SUBTRACT/value", () => commands.RequestOperationAuthoritative(Team, "SUBTRACT", enemy.unitId, 1, adept.unitId),
            () => enemy.unitValue < value && OperationService.CooldownRemaining(adept, "SUBTRACT") > 0);
        value = soldier.unitValue;
        yield return Check("MULTIPLY/value", () => commands.RequestOperationAuthoritative(Team, "MULTIPLY", soldier.unitId, 2, adept.unitId),
            () => soldier.unitValue > value && OperationService.CooldownRemaining(adept, "MULTIPLY") > 0);
        value = enemy.unitValue;
        yield return Check("DIVIDE/value", () => commands.RequestOperationAuthoritative(Team, "DIVIDE", enemy.unitId, 2, adept.unitId),
            () => enemy.unitValue < value && OperationService.CooldownRemaining(adept, "DIVIDE") > 0);
        value = soldier.unitValue;
        yield return Check("POWER/value", () => commands.RequestOperationAuthoritative(Team, "POWER", soldier.unitId, 2, adept.unitId),
            () => soldier.unitValue > value && OperationService.CooldownRemaining(adept, "POWER") > 0);
        yield return Check("DERIVATIVE/value", () => commands.RequestOperationAuthoritative(Team, "DERIVATIVE", enemy.unitId, 0, adept.unitId),
            () => enemy.unitValue == 0 && OperationService.CooldownRemaining(adept, "DERIVATIVE") > 0);
        yield return Check("weather forecast", null, () => WeatherManager.Instance.NextWeatherKnown && WeatherManager.Instance.timerRemaining > 0f);
        var obelisk = FindObjectsByType<ArithmeticObelisk>().OrderBy(o => (o.transform.position - worker.transform.position).sqrMagnitude).First();
        essence = ecoClient.numberEssence;
        yield return Check("obelisk harvest/essence", () => commands.RequestHarvestObeliskAuthoritative(Team, worker.unitId, obelisk.name),
            () => worker.state == UnitState.Gathering && ecoClient.numberEssence > essence, 90f);
        yield return Check("stop obelisk harvest", () => commands.RequestStopAuthoritative(Team, worker.unitId), () => worker.state != UnitState.Gathering);
        yield return Check("surrender/victory", () => commands.RequestSurrender(Team), () => GameVictoryManager.Instance.IsGameEnded && GameVictoryManager.Instance.Winner == "Player1");
        yield return Check("client lobby return", () => RTSNetworkManager.Instance.ReturnToLobby(),
            () => RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame && GameVictoryManager.Instance != null && !GameVictoryManager.Instance.IsGameEnded);
        yield return Check("second match/reset", null, () => RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame
            && ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost
            && UnitById("Player2_Worker") != null && UnitById("ParityAdept") == null
            && PlayerEconomy.Instance.GetEconomy(Team).currentAge == 1 && !PlayerEconomy.Instance.GetEconomy(Team).HasResearched("Wheelbarrow"), 120f);
        if (!ClientLeaves) yield return Check("host disconnect -> client wins", null, () => WonByOpponentLeft("Player2"), 90f);
        Debug.Log("[NetParity] COMPLETE client");
        Application.Quit();
    }
}
