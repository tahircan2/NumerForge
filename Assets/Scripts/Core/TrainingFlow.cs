using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Three local practice objectives; observes normal host commands, never issues them for the player.</summary>
public class TrainingFlow : MonoBehaviour
{
    public enum Lesson { None, Economy, Operations, Proof }
    public static TrainingFlow Instance { get; private set; }
    public static Lesson Selected { get; private set; }
    private static bool resumeAfterReload;
    public int Step { get; private set; }
    public bool Completed { get; private set; }
    private bool initialized;
    private int workersAtStart, proofsAtStart;
    private Unit adept, target;
    private readonly List<Unit> practiceArmy = new List<Unit>();
    private TMP_Text heading, instructions;
    private Button next, focusAdept;
    private GameObject panel;
    private float nextRefresh;
    private bool IsPractice => Selected != Lesson.None && RTSNetworkManager.Instance != null
        && RTSNetworkManager.Instance.offline && RTSNetworkManager.Instance.isHost
        && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame;

    private void Awake()
    {
        Instance = this;
        if (RTSNetworkManager.Instance != null) RTSNetworkManager.Instance.OnMatchStarted += OnMatchStarted;
    }
    private IEnumerator Start()
    {
        yield return null; // Lobby and HUD subscribe before a resumed practice starts.
        // Only a lesson that asked for the reload resumes; any other way back to the lobby (Esc menu, result screen) ends practice.
        if (resumeAfterReload && Selected != Lesson.None) { resumeAfterReload = false; Launch(Selected); }
        else { resumeAfterReload = false; Selected = Lesson.None; }
    }
    private void OnDestroy()
    {
        if (RTSNetworkManager.Instance != null) RTSNetworkManager.Instance.OnMatchStarted -= OnMatchStarted;
        if (Instance == this) Instance = null;
    }
    public static void Launch(Lesson lesson)
    {
        if (lesson == Lesson.None || !Enum.IsDefined(typeof(Lesson), lesson)) return;
        var net = RTSNetworkManager.Instance;
        if (net == null || Instance == null) return;
        Selected = lesson;
        if (net.lobbyState == NetworkLobbyState.InGame) { resumeAfterReload = true; net.ReturnToLobby(); return; }
        LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1;
        net.ConfigureSolo();
        net.StartSoloMatch(withBot: false);
    }
    private void OnMatchStarted()
    {
        if (IsPractice) StartCoroutine(Prepare());
    }
    private IEnumerator Prepare()
    {
        yield return null; // Starting units register in their Start.
        if (!IsPractice) yield break;
        Step = 0; Completed = false; practiceArmy.Clear();
        workersAtStart = OwnWorkers();
        if (Selected == Lesson.Economy)
        {
            var worker = FogOfWarManager.RegisteredUnits.OfType<WorkerUnit>().First(x => x.teamId == "Player1");
            var resource = FindObjectsByType<ResourceNode>().Where(x => !x.IsDepleted)
                .OrderBy(x => (x.transform.position-worker.transform.position).sqrMagnitude).First();
            worker.transform.position = PracticePosition(resource.transform.position + Vector3.forward * 2f);
        }
        if (Selected != Lesson.Economy)
        {
            var home = FindObjectsByType<TownCenter>().First(x => x.teamId == "Player1");
            Vector3 center = home.transform.position + Vector3.back * 8f; // Practice targets face the camera, clear of the Town Center silhouette.
            if (Selected == Lesson.Proof)
            {
                var proof = ObeliskProofManager.Instance;
                if (proof == null || !proof.BeginPracticeEvent()) throw new InvalidOperationException("Practice Proof event unavailable.");
                proofsAtStart = proof.ProofsP1;
                var obelisk = FogOfWarManager.RegisteredObelisks.First(x => x != null);
                var direction = home.transform.position - obelisk.transform.position; direction.y = 0;
                center = obelisk.transform.position + direction.normalized * (GameData.Constants.obeliskProof.zoneRadius + 4f);
            }
            adept = Spawn(UnitType.NumericAdept, center);
            var add = GameData.GetOperation("ADD");
            if (Selected == Lesson.Operations) target = Spawn(UnitType.Spearman, adept.transform.position + Vector3.right);
            else
            {
                // Scenario initial Values leave precisely one legal ADD parameter below the real random target.
                int remaining = ObeliskProofManager.Instance.Target - add.paramMin - adept.unitValue;
                int baseValue = GameData.GetUnit(UnitType.Spearman).baseValue;
                if (baseValue <= 0 || remaining <= 0) throw new InvalidOperationException("Practice data cannot form a Proof exercise.");
                while (remaining > 0)
                {
                    var unit = Spawn(UnitType.Spearman, center + Vector3.right * practiceArmy.Count);
                    int value = Math.Min(baseValue, remaining); unit.SetValue(value); remaining -= value;
                    if (target == null) target = unit;
                }
            }
            var eco = PlayerEconomy.Instance.GetEconomy("Player1");
            eco.currentAge = Math.Max(eco.currentAge, add.age);
            eco.numberEssence = Math.Max(eco.numberEssence, OperationService.EffectiveCost(adept, add) * 3);
            PlayerEconomy.Instance.NotifyResourcesChanged();
        }
        initialized = true;
        BuildUI();
        yield return null; // Practice troops register before selection.
        FocusGoal(); Refresh();
    }
    private Unit Spawn(UnitType type, Vector3 desired)
    {
        Vector3 position = PracticePosition(desired);
        var eco = PlayerEconomy.Instance.GetEconomy("Player1");
        int population = GameData.GetUnit(type).populationCost;
        if (eco.currentPopulation + population > eco.maxPopulation) throw new InvalidOperationException("Practice troops exceed current population cap.");
        var unit = Unit.Create(type, "Player1", position);
        eco.currentPopulation += population;
        practiceArmy.Add(unit);
        return unit;
    }
    private Vector3 PracticePosition(Vector3 desired)
    {
        var grid = GridManager.Instance;
        Node best = null; float distance = float.MaxValue;
        foreach (var node in grid.Grid)
        {
            if (!node.isWalkable || practiceArmy.Any(u => new Vector2(u.transform.position.x-node.worldPosition.x,u.transform.position.z-node.worldPosition.z).sqrMagnitude < 1f)) continue;
            if (Selected == Lesson.Proof)
            {
                var o = FogOfWarManager.RegisteredObelisks.First(x => x != null);
                var d = node.worldPosition - o.transform.position; d.y = 0;
                if (d.magnitude <= GameData.Constants.obeliskProof.zoneRadius) continue;
            }
            float candidate = (node.worldPosition - desired).sqrMagnitude;
            if (candidate < distance) { distance = candidate; best = node; }
        }
        if (best == null) throw new InvalidOperationException("No walkable practice spawn.");
        var position = best.worldPosition;
        position.y = MapVisualBuilder.GetTerrainHeightAtWorld(position);
        return position;
    }
    private static int OwnWorkers() => FogOfWarManager.RegisteredUnits.Count(u => u != null && !u.IsDead && u.teamId == "Player1" && u.unitType == UnitType.Worker);
    public void RecordDeposit(string team)
    {
        if (initialized && IsPractice && Selected == Lesson.Economy && team == "Player1" && Step == 0) Step = 1;
    }
    public void RecordCast(Unit caster, string operation, Unit recipient)
    {
        if (initialized && IsPractice && Selected == Lesson.Operations && caster != null && recipient != null
            && caster.teamId == "Player1" && caster == adept && recipient == target && operation == "ADD") Completed = true;
    }
    private void Update()
    {
        if (!initialized || !IsPractice) return;
        if (Selected == Lesson.Economy && Step == 1 && OwnWorkers() > workersAtStart) Completed = true;
        if (Selected == Lesson.Proof && ObeliskProofManager.Instance != null && ObeliskProofManager.Instance.ProofsP1 > proofsAtStart) Completed = true;
        if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.2f; Refresh(); }
    }
    private void BuildUI()
    {
        var root = new GameObject("TrainingCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        root.GetComponent<Canvas>().sortingOrder = 100;
        UiTheme.ConfigureScaler(root.GetComponent<CanvasScaler>());
        panel = UiTheme.Panel(root, "Practice", Vector2.up, Vector2.up).gameObject;
        UiTheme.At((RectTransform)panel.transform, Vector2.up, Vector2.up, new Vector2(20, -170), new Vector2(470, 360));
        heading = UiTheme.Text(panel, "Heading", Vector2.up, Vector2.up, Vector2.zero, Vector2.zero, 20, UiTheme.GoldText, "", TextAlignmentOptions.TopLeft, true);
        UiTheme.At(heading.rectTransform, Vector2.up, Vector2.up, new Vector2(18, -16), new Vector2(434, 38));
        instructions = UiTheme.Text(panel, "Steps", Vector2.up, Vector2.up, Vector2.zero, Vector2.zero, 17, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        UiTheme.At(instructions.rectTransform, Vector2.up, Vector2.up, new Vector2(18, -60), new Vector2(434, 166));
        instructions.textWrappingMode = TextWrappingModes.Normal;
        MakeButton("Focus", "Focus goal", -145, 86, FocusGoal);
        focusAdept = MakeButton("Adept", "Select Adept", 0, 86, () => Focus(new[] { adept }));
        MakeButton("Retry", "Retry", 145, 86, () => Launch(Selected));
        MakeButton("Menu", "Main menu", -112, 28, Exit);
        next = MakeButton("Next", "Continue", 112, 28, () => { if (!Completed) return; if (Selected == Lesson.Proof) Exit(); else Launch(Selected + 1); });
    }
    private Button MakeButton(string name, string label, float x, float y, UnityEngine.Events.UnityAction action)
    {
        var button = UiTheme.Button(panel, name, new Vector2(0.5f, 0), new Vector2(0.5f, 0), label, UiTheme.ButtonWood, action, 14);
        UiTheme.At((RectTransform)button.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(x, y), new Vector2(name == "Menu" || name == "Next" ? 204 : 132, 42));
        return button;
    }
    private void Refresh()
    {
        heading.text = UiText.Format("training.heading", (int)Selected, UiText.Format("training.name."+Selected));
        string key = Completed ? "training.complete" : Selected == Lesson.Economy ? Step == 0 ? "training.gather" : "training.train"
            : Selected == Lesson.Operations ? "training.cast" : ObeliskProofManager.Instance.Active ? "training.proof" : "training.proof.timeout";
        var add = GameData.GetOperation("ADD");
        instructions.text = Selected == Lesson.Proof && !Completed
            ? UiText.Format(key, ObeliskProofManager.Instance.Target, ObeliskProofManager.ValueSum("Player1"), GameData.Constants.obeliskProof.holdSeconds, add.paramMin)
            : UiText.Format(key, GameSettings.CommandKeyLabel(GameSettings.CommandKey(Key.R)), add.paramMin);
        next.interactable = Completed;
        next.GetComponentInChildren<TMP_Text>().text = Selected == Lesson.Proof ? "Finish training" : "Continue";
        focusAdept.gameObject.SetActive(Selected != Lesson.Economy);
    }
    private void FocusGoal()
    {
        if (Selected == Lesson.Operations) { Focus(new[] { adept }); return; }
        if (Selected != Lesson.Economy) { Focus(practiceArmy); return; }
        if (Step == 0) Focus(FogOfWarManager.RegisteredUnits.Where(u => u != null && u.teamId == "Player1" && u.unitType == UnitType.Worker).Take(1));
        else
        {
            var tc = FindObjectsByType<TownCenter>().FirstOrDefault(x => x.teamId == "Player1");
            if (tc != null) { SelectionManager.Instance.SelectEntity(tc.gameObject); FindAnyObjectByType<RTSCameraController>()?.FocusOnPosition(tc.transform.position); }
        }
    }
    private static void Focus(IEnumerable<Unit> units)
    {
        var available = units.Where(u => u != null && !u.IsDead).ToArray();
        SelectionManager.Instance?.SelectUnits(available);
        if (available.Length > 0) FindAnyObjectByType<RTSCameraController>()?.FocusOnPosition(available[0].transform.position);
    }
    public static void Exit()
    {
        Selected = Lesson.None;
        resumeAfterReload = false;
        LobbyNetworkUI.OpenMenuOnReload();
        var net = RTSNetworkManager.Instance;
        if (net != null) { net.LeaveSession(); net.ReturnToLobby(); }
    }
}
