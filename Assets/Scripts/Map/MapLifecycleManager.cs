using System;
using UnityEngine;

public enum MapLifecycleState
{
    Lobby,
    ConfigLocked,
    Generating,
    Validating,
    HostReady,
    ClientVerifying,
    AllPlayersReady,
    Running,
    Ended
}

/// <summary>
/// Section 106: Authoritative Map Lifecycle State Machine.
/// Ensures map generation, validation, and engine subsystem initialization (Grid, Fog, Camera, Minimap)
/// are completed before any units or gameplay entities enter RUNNING state.
/// </summary>
public class MapLifecycleManager : MonoBehaviour
{
    private static MapLifecycleManager instance;
    public static MapLifecycleManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<MapLifecycleManager>();
            }
            return instance;
        }
        private set => instance = value;
    }

    public MapLifecycleState CurrentState { get; private set; } = MapLifecycleState.Lobby;
    public MapRuntimeContext ActiveContext { get; private set; }

    public event Action<MapLifecycleState> OnStateChanged;
    public event Action<MapRuntimeContext> OnMapReady;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    public void TransitionTo(MapLifecycleState newState)
    {
        CurrentState = newState;
        Debug.Log($"<color=#2EA3FF>[MapLifecycleManager]</color> State transitioned to: <b>{newState}</b>");
        OnStateChanged?.Invoke(newState);
    }

    /// <summary>
    /// Executes the complete deterministic lifecycle sequence.
    /// </summary>
    public bool InitializeMap(MatchMapConfig config)
    {
        TransitionTo(MapLifecycleState.ConfigLocked);

        TransitionTo(MapLifecycleState.Generating);
        var genResult = MapGenerator.GenerateMap(config);

        TransitionTo(MapLifecycleState.Validating);
        if (!genResult.success || genResult.context == null)
        {
            Debug.LogError($"<color=#FF0000>[MapLifecycleManager]</color> Map generation/validation failed: {genResult.failureReason}");
            TransitionTo(MapLifecycleState.Lobby);
            return false;
        }

        ActiveContext = genResult.context;
        TransitionTo(MapLifecycleState.HostReady);

        // Subsystem Initialization (Section 106)
        InitializeSubsystems(ActiveContext);

        TransitionTo(MapLifecycleState.AllPlayersReady);
        TransitionTo(MapLifecycleState.Running);

        OnMapReady?.Invoke(ActiveContext);
        return true;
    }

    private void InitializeSubsystems(MapRuntimeContext context)
    {
        // 1. GridManager initialization
        if (GridManager.Instance != null)
        {
            GridManager.Instance.InitializeWithMapContext(context);
        }

        // 2. Camera bounds update
        var rtsCam = FindAnyObjectByType<RTSCameraController>();
        if (rtsCam != null)
        {
            rtsCam.UpdateBoundsFromContext(context);
        }

        // 3. MiniMap world size update
        var mmCtrl = FindAnyObjectByType<MiniMapController>();
        if (mmCtrl != null)
        {
            mmCtrl.worldSize = context.Width * context.CellSize;
        }

        // 4. FogOfWarManager resize & reset
        if (FogOfWarManager.Instance != null)
        {
            FogOfWarManager.Instance.InitializeForDynamicMap(context.Width, context.Height, context.CellSize);
        }

        // 5. Visual generation (Section 52, 79, 141)
        if (MapVisualBuilder.Instance != null)
        {
            MapVisualBuilder.Instance.BuildVisuals(context);
        }

        // 6. Reposition Town Centers and Starting Units to Spawn Points
        RepositionStartingEntities(context);

        Debug.Log($"<color=#00FF00>[MapLifecycleManager]</color> Subsystems initialized for {context.Width}x{context.Height} map.");
    }

    private void RepositionStartingEntities(MapRuntimeContext context)
    {
        if (context == null || context.Topology == null || context.Topology.spawns == null || context.Topology.spawns.Count < 2) return;

        var p1Spawn = context.Topology.spawns[0];
        var p2Spawn = context.Topology.spawns[1];

        var tcs = FindObjectsByType<TownCenter>();
        foreach (var tc in tcs)
        {
            if (tc.teamId == "Player1")
            {
                tc.transform.position = p1Spawn.worldPosition + Vector3.up * 1f;
            }
            else if (tc.teamId == "Player2")
            {
                tc.transform.position = p2Spawn.worldPosition + Vector3.up * 1f;
            }
        }

        var units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u.teamId == "Player1")
            {
                u.transform.position = p1Spawn.worldPosition + new Vector3(2f, 1f, 2f);
            }
            else if (u.teamId == "Player2")
            {
                u.transform.position = p2Spawn.worldPosition + new Vector3(-2f, 1f, -2f);
            }
        }

        // Reposition camera to local player's home base
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            bool isHost = RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.IsHostAuthority;
            Vector3 homeBasePos = isHost ? p1Spawn.worldPosition : p2Spawn.worldPosition;
            mainCam.transform.position = homeBasePos + new Vector3(0f, 22f, -10f);
        }
    }
}
