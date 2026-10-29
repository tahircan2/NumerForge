using UnityEngine;

/// <summary>Kicks up a small dust puff every few metres a heavy mover (cavalry, siege) travels, only where the camera can see it.</summary>
public sealed class FootDust : MonoBehaviour
{
    private Vector3 last;
    private float travelled;
    private float stride = 2.3f;
    private Unit unit;
    private Renderer probe;
    private ParticleSystem puffs;

    private void Start()
    {
        unit = GetComponent<Unit>();
        if (unit != null && unit.unitType == UnitType.Siege) stride = 3.2f;
        probe = GetComponentInChildren<Renderer>();
        last = transform.position;
        var prefab = Resources.Load<GameObject>("VFX/PF_VFX_Dust_Step");
        if (prefab == null) { enabled = false; return; }
        // One emitter per mover: puffs are Emit()ted at the feet, so there is no pool lifetime to race.
        var go = Instantiate(prefab, transform);
        go.name = "FootDustPuffs";
        puffs = go.GetComponent<ParticleSystem>();
        var main = puffs.main; main.loop = true; main.duration = 5f; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = puffs.emission; em.SetBursts(new ParticleSystem.Burst[0]); em.rateOverTime = 0f;
        puffs.Play();
    }

    private void LateUpdate()
    {
        Vector3 p = transform.position;
        float d = new Vector2(p.x - last.x, p.z - last.z).magnitude;
        last = p;
        if (d > 3f || unit == null || unit.IsDead) { travelled = 0f; return; } // teleports (spawn, snap) never count as a run
        travelled += d;
        if (travelled < stride) return;
        travelled = 0f;
        if (probe == null || !probe.isVisible) return;
        var cam = Camera.main;
        if (cam == null || (cam.transform.position - p).sqrMagnitude > 45f * 45f) return;
        Vector3 at = p - transform.forward * 0.5f;
        at.y = MapVisualBuilder.GetTerrainHeightAtWorld(at) + 0.05f;
        var emit = new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true };
        puffs.Emit(emit, unit.unitType == UnitType.Siege ? 6 : 5);
    }
}
