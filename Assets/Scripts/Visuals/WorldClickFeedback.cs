using UnityEngine;

/// <summary>
/// WorldClickFeedback: Provides instantaneous visual and tactile feedback for player commands and interactions.
/// - Right-click Move / Attack / Gather / Obelisk: pooled ground ring VFX (PF_VFX_Ping_*), shown even under fog.
/// - Ping and select sounds come from <see cref="AudioService"/>.
/// </summary>
public class WorldClickFeedback : MonoBehaviour
{
    private static WorldClickFeedback instance;
    public static WorldClickFeedback Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<WorldClickFeedback>();
            return instance;
        }
        private set => instance = value;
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

    private static Vector3 OnGround(Vector3 p, float lift)
    {
        return new Vector3(p.x, MapVisualBuilder.GetTerrainHeightAtWorld(p) + lift, p.z);
    }

    public void PlaySelectSound() => AudioService.PlayUi("click", 0.4f, 1.15f);

    private static void Ping(string fx, Vector3 worldPos) => VfxPool.Play(fx, OnGround(worldPos, 0.1f), 1f, true);

    // Acknowledgement lines follow the player's own selection; AI and debug orders pass voice:false so units stay silent for them.
    public void PlaySelectVoice() => UnitVoice("Select");

    public void PlayBuildingSelect(Building b)
    {
        var sel = SelectionManager.Instance;
        if (b != null && sel != null && b.teamId == sel.playerTeam) AudioService.PlayVoice(b.buildingType.ToString(), "Select", anyFallback: false);
    }

    private static void UnitVoice(string kind)
    {
        var sel = SelectionManager.Instance;
        if (sel == null) return;
        var units = sel.SelectedUnits;
        for (int tries = 0; tries < 3 && units.Count > 0; tries++)
        {
            var u = units[Random.Range(0, units.Count)];
            if (u != null && !u.IsDead) { AudioService.PlayVoice(u.unitType.ToString(), kind); return; }
        }
    }

    public void PlayMovePing(Vector3 worldPos, bool voice = true) { Ping("Ping_Move", worldPos); if (voice) UnitVoice("Move"); }
    public void PlayAttackPing(Vector3 worldPos) { Ping("Ping_Attack", worldPos); UnitVoice("Attack"); }
    public void PlayGatherPing(Vector3 worldPos) { Ping("Ping_Gather", worldPos); UnitVoice("Gather"); }
    public void PlayObeliskPing(Vector3 worldPos) => Ping("Ping_Obelisk", worldPos);
}
