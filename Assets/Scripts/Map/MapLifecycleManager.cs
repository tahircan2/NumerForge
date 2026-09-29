using System;
using System.Collections.Generic;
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

        TransitionTo(MapLifecycleState.HostReady);
        ApplyMap(genResult.context);
        return true;
    }

    // A context generated elsewhere (the client's regeneration from the host config) goes live here too.
    public void ApplyMap(MapRuntimeContext context)
    {
        ActiveContext = context;

        // Subsystem Initialization (Section 106)
        InitializeSubsystems(ActiveContext);

        TransitionTo(MapLifecycleState.AllPlayersReady);
        TransitionTo(MapLifecycleState.Running);

        OnMapReady?.Invoke(ActiveContext);
    }

    private void InitializeSubsystems(MapRuntimeContext context)
    {
        // ── CORRECT ORDER (Section 2.2.A fix): Visuals & entities FIRST, grid LAST ─────
        // Step 1: Camera bounds (no grid dependency)
        var rtsCam = FindAnyObjectByType<RTSCameraController>();
        if (rtsCam != null)
        {
            rtsCam.UpdateBoundsFromContext(context);
        }

        // Step 2: MiniMap world size (no grid dependency)
        var mmCtrl = FindAnyObjectByType<MiniMapController>();
        if (mmCtrl != null)
        {
            mmCtrl.worldSize = context.Width * context.CellSize;
        }

        // Step 3: Build map visuals (River mesh, bridges, ResourceNodes, Obelisk) — sets world-space positions
        if (MapVisualBuilder.Instance != null)
        {
            MapVisualBuilder.Instance.BuildVisuals(context);
        }

        // Step 3.5: Spawn each player's starting Town Center/Worker/Barracks directly at the
        // map's real dynamically-generated spawn point. Must run once per match, after visuals
        // exist (so terrain height is sampleable) and before GridManager bakes obstacles. Only
        // spawns if this is the first time (no TownCenter yet) — safe to call on every
        // InitializeMap without duplicating entities.
        if (context.Topology?.spawns != null && context.Topology.spawns.Count >= 2
            && FindAnyObjectByType<TownCenter>() == null)
        {
            var demoSetup = FindAnyObjectByType<Phase2DemoSceneSetup>();
            if (demoSetup != null)
            {
                demoSetup.SpawnStartingPlayerEntities(context.Topology.spawns[0].worldPosition, context.Topology.spawns[1].worldPosition);
            }
        }

        // Step 4: Reposition Town Centers, Barracks and starting units to final spawn coords
        // Must happen BEFORE GridManager so grid bakes the correct obstacle positions
        RepositionStartingEntities(context);

        // Step 5: NOW initialize GridManager — every building and entity is at its final position
        // RefreshGrid() is called internally by InitializeWithMapContext → CreateGrid()
        if (GridManager.Instance != null)
        {
            GridManager.Instance.InitializeWithMapContext(context);
        }

        // Step 6: FogOfWar resize & reset (needs grid size from context)
        if (FogOfWarManager.Instance != null)
        {
            FogOfWarManager.Instance.InitializeForDynamicMap(context.Width, context.Height, context.CellSize);
        }

        // Step 7: 3D Nature & Entity Decoration (Scatter grass, flora, roadside details on new map)
        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateGround();
            WorldDecorator.Instance.DecorateAllEntities();
        }

        Debug.Log($"<color=#00FF00>[MapLifecycleManager]</color> Subsystems initialized for {context.Width}x{context.Height} map. Grid baked AFTER entity repositioning.");
    }

    private void RepositionStartingEntities(MapRuntimeContext context)
    {
        if (context == null || context.Topology == null || context.Topology.spawns == null || context.Topology.spawns.Count < 2) return;

        var p1Spawn = context.Topology.spawns[0];
        var p2Spawn = context.Topology.spawns[1];

        // NOTE: entities are snapped EXACTLY to gy (no vertical offset) here, matching
        // WorldDecorator.SpawnVisual's own contract ("Align flush at parent position — parent is
        // already snapped to 3D terrain height"): the real FBX prefab that gets attached as a
        // child a moment later (DecorateAllEntities, step 7) is authored feet-at-origin, so the
        // root must sit AT ground level, not above it. Any transient CreatePrimitive placeholder
        // offset from SpawnStartingPlayerEntities is intentionally overwritten here — it is never
        // actually seen, since the whole spawn sequence runs synchronously before the first frame
        // renders.
        var tcs = FindObjectsByType<TownCenter>();
        foreach (var tc in tcs)
        {
            Vector3 spawnPos = (tc.teamId == "Player1") ? p1Spawn.worldPosition : p2Spawn.worldPosition;
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(spawnPos);
            tc.transform.position = new Vector3(spawnPos.x, gy, spawnPos.z);
        }

        // Beside the TC with a one-tile gap (footprints from buildings.json; the grid isn't baked yet, so no
        // placement search). Sum and difference of the footprints share parity, so the Barracks lands on its
        // own tile alignment. The old fixed (-4, 3) offset overlapped the 5-tile TC.
        int tcFoot = GameData.GetBuilding(BuildingType.TownCenter).footprintTiles;
        int bkFoot = GameData.GetBuilding(BuildingType.Barracks).footprintTiles;
        Vector3 bkOffset = new Vector3((tcFoot + bkFoot) * 0.5f + 1f, 0f, (tcFoot - bkFoot) * 0.5f) * context.CellSize;
        var barracks = FindObjectsByType<Barracks>();
        foreach (var b in barracks)
        {
            Vector3 spawnPos = (b.teamId == "Player1") ? p1Spawn.worldPosition - bkOffset : p2Spawn.worldPosition + bkOffset;
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(spawnPos);
            b.transform.position = new Vector3(spawnPos.x, gy, spawnPos.z);
        }

        // M10: spread each team's starting units in a ring around their spawn point instead of
        // collapsing every one of them onto the exact same offset (they used to be stacked, then
        // shoved apart by collision avoidance the instant the match started).
        var units = FindObjectsByType<Unit>();
        var unitIndexByTeam = new Dictionary<string, int>();
        foreach (var u in units)
        {
            Vector3 basePos = (u.teamId == "Player1") ? p1Spawn.worldPosition : p2Spawn.worldPosition;
            int index = unitIndexByTeam.TryGetValue(u.teamId, out int c) ? c : 0;
            unitIndexByTeam[u.teamId] = index + 1;

            float angle = index * 137.5f * Mathf.Deg2Rad; // golden-angle spread avoids ring banding
            float radius = 2.2f + 0.5f * (index / 8);
            Vector3 ringOffset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            Vector3 spawnPos = basePos + ringOffset;
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(spawnPos);
            u.transform.position = new Vector3(spawnPos.x, gy, spawnPos.z);
        }

        var resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(r.transform.position);
            r.transform.position = new Vector3(r.transform.position.x, gy, r.transform.position.z);
        }

        // M10: the Obelisk is NOT repositioned here anymore — it was being overwritten to a hardcoded
        // (38, -38) map-corner offset that only happened to be right for the 112x112 Small preset,
        // stomping the real position MapVisualBuilder.BuildEconomyEntities already placed it at from
        // the map generator's own context.Economy.obelisk.tile (correct on every preset size).

        // Reposition camera to local player's home base (aiming camera directly at TownCenter)
        var rtsCam = FindAnyObjectByType<RTSCameraController>();
        string localTeam = (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam)) 
            ? SelectionManager.Instance.playerTeam : "Player1";

        TownCenter localTc = null;
        var allTcs = FindObjectsByType<TownCenter>();
        foreach (var tc in allTcs)
        {
            if (tc.teamId == localTeam) { localTc = tc; break; }
        }

        Vector3 targetCenter = (localTc != null) ? localTc.transform.position : p1Spawn.worldPosition;
        if (rtsCam != null)
        {
            rtsCam.FocusOnPosition(targetCenter);
        }
        else if (Camera.main != null)
        {
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(targetCenter);
            Camera.main.transform.position = new Vector3(targetCenter.x, gy + 20f, targetCenter.z - 17f);
            Camera.main.transform.rotation = Quaternion.Euler(50f, 0f, 0f);
        }
    }
}
