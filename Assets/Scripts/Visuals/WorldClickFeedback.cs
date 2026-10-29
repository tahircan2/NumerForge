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

    // Owner decision 2026-10-29: clicking units or buildings never speaks; only alerts and death cries use voice.
    public void PlaySelectVoice() { }
    public void PlayBuildingSelect(Building b) { }
    private static void UnitVoice(string kind) { }

    public void PlayMovePing(Vector3 worldPos, bool voice = true) { Ping("Ping_Move", worldPos); if (voice) UnitVoice("Move"); }
    public void PlayAttackPing(Vector3 worldPos) { Ping("Ping_Attack", worldPos); UnitVoice("Attack"); }
    public void PlayGatherPing(Vector3 worldPos) { Ping("Ping_Gather", worldPos); UnitVoice("Gather"); }
    public void PlayObeliskPing(Vector3 worldPos) => Ping("Ping_Obelisk", worldPos);
}
