using UnityEngine;

/// <summary>
/// The Obelisk's "Proof" event and alternative victory (game_constants.json obeliskProof). Every few minutes the Obelisk
/// announces a target number; a team whose non-worker units standing within zoneRadius of it have a total Value exactly equal
/// to the target for holdSeconds scores one Proof (if both teams match at once, neither does). First to proofsToWin wins.
/// Host/offline simulates; a client mirrors the state from the host snapshot.
/// </summary>
public class ObeliskProofManager : MonoBehaviour
{
    public static ObeliskProofManager Instance { get; private set; }

    public bool Active { get; private set; }
    public int Target { get; private set; }
    public float Remaining { get; private set; }
    public int ProofsP1 { get; private set; }
    public int ProofsP2 { get; private set; }

    private float countdown;
    private int eventIndex;
    private float hold1, hold2;
    private bool started;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private static GameData.ObeliskProofConstants C => GameData.Constants.obeliskProof;

    private static ArithmeticObelisk FindObelisk()
    {
        foreach (var o in FogOfWarManager.RegisteredObelisks) if (o != null) return o;
        return null;
    }

    /// <summary>Total Value of the team's non-worker units inside the Obelisk zone (any peer: Values of own units are replicated).</summary>
    public static int ValueSum(string team)
    {
        var obelisk = FindObelisk();
        if (obelisk == null) return 0;
        int sum = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (!CountsForProof(u, team)) continue;
            Vector3 d = u.transform.position - obelisk.transform.position;
            d.y = 0f;
            if (d.magnitude <= C.zoneRadius) sum += u.unitValue;
        }
        return sum;
    }

    public static bool CountsForProof(Unit unit, string team) => unit != null && !unit.IsDead && !unit.IsGarrisoned
        && unit.teamId == team && unit.unitType != UnitType.Worker;

    public static int SelectedValueSum(System.Collections.Generic.IEnumerable<Unit> units, string team)
    {
        int sum = 0;
        if (units != null) foreach (var unit in units) if (CountsForProof(unit, team)) sum += unit.unitValue;
        return sum;
    }

    private void Update()
    {
        if (!CombatSystem.IsAuthority) return;
        var victory = GameVictoryManager.Instance;
        var net = RTSNetworkManager.Instance;
        if ((victory != null && victory.IsGameEnded) || (net != null && net.lobbyState != NetworkLobbyState.InGame) || FindObelisk() == null) return;

        if (!started) { started = true; countdown = C.firstEventDelaySeconds; }

        if (!Active)
        {
            countdown -= Time.deltaTime;
            if (countdown <= 0f) StartEvent();
            return;
        }

        Remaining -= Time.deltaTime;
        bool m1 = ValueSum("Player1") == Target, m2 = ValueSum("Player2") == Target;
        hold1 = m1 && !m2 ? hold1 + Time.deltaTime : 0f;
        hold2 = m2 && !m1 ? hold2 + Time.deltaTime : 0f;

        if (hold1 >= C.holdSeconds) Score("Player1");
        else if (hold2 >= C.holdSeconds) Score("Player2");
        else if (Remaining <= 0f) EndEvent(UiText.Translate("No proof this time."));
    }

    private void StartEvent()
    {
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        uint seed = context != null ? context.WeatherSeed : 1u;
        var rng = new System.Random(unchecked((int)(seed * 2654435761u) + ++eventIndex * 7919));
        Target = rng.Next(C.targetMin, C.targetMax + 1);
        Remaining = C.eventDurationSeconds;
        hold1 = hold2 = 0f;
        Active = true;
        Announce(UiText.Format("proof.start",Target,C.holdSeconds), NotificationGroup.Task);
    }

    /// <summary>Skip only the opening wait in the explicit local Proof lesson; scoring and target generation stay canonical.</summary>
    public bool BeginPracticeEvent()
    {
        var net = RTSNetworkManager.Instance;
        if (TrainingFlow.Instance == null || TrainingFlow.Selected != TrainingFlow.Lesson.Proof || net == null
            || !net.offline || !net.isHost || net.lobbyState != NetworkLobbyState.InGame || FindObelisk() == null) return false;
        started = true;
        StartEvent();
        return true;
    }

    /// <summary>Host cheat: open a proof event now (normal target/scoring rules).</summary>
    public bool CheatStartEvent()
    {
        if (!CombatSystem.IsAuthority || Active || FindObelisk() == null) return false;
        started = true;
        StartEvent();
        return true;
    }

    /// <summary>Host cheat: award one proof; reaching proofsToWin ends the match as usual.</summary>
    public bool CheatScore(string team)
    {
        if (!CombatSystem.IsAuthority || FindObelisk() == null) return false;
        started = true;
        if (!Active) StartEvent();
        Score(team);
        return true;
    }

    private void Score(string team)
    {
        if (team == "Player1") ProofsP1++; else ProofsP2++;
        EndEvent(UiText.Format("proof.won",TeamColors.PlayerLabel(team),Target,ProofsP1,ProofsP2));
        if ((team == "Player1" ? ProofsP1 : ProofsP2) >= C.proofsToWin) GameVictoryManager.Instance?.ProofVictory(team);
    }

    private void EndEvent(string message)
    {
        Active = false;
        countdown = C.eventIntervalSeconds;
        Announce(message);
    }

    private static void Announce(string message, NotificationGroup group = NotificationGroup.Result)
    {
        Debug.Log($"[ObeliskProof] {message}");
        AoEHUDManager.Instance?.ShowStatusMessage(message);
        HudOverlay.Toast(message, group, FindObelisk()?.transform.position);
    }

    /// <summary>Client: mirror the host's event state; announce changes.</summary>
    public void ApplyHost(bool active, int target, float remaining, int p1, int p2)
    {
        if (active && (!Active || target != Target)) Announce(UiText.Format("proof.client.start",target), NotificationGroup.Task);
        else if (!active && Active) Announce(UiText.Format("proof.client.end",p1,p2));
        Active = active; Target = target; Remaining = remaining; ProofsP1 = p1; ProofsP2 = p2;
    }

    /// <summary>One HUD line for the weather badge area; empty before the Obelisk matters.</summary>
    public string HudLine(string localTeam)
    {
        if (!Active) return UiText.Format("proof.chip",ProofsP1,ProofsP2); // short: the badge is narrow and scrolls long text
        string proofs = UiText.Format("proof.scores",ProofsP1,ProofsP2,C.proofsToWin);
        return UiText.Format("proof.active",Target,ValueSum(localTeam),Mathf.CeilToInt(Remaining),proofs);
    }
}
