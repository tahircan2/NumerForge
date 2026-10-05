using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// Pooled one-shot VFX from <c>Resources/VFX/PF_VFX_&lt;name&gt;</c> (asset plan §20: no Instantiate/Destroy per hit).
/// An instance goes back to its pool once none of its particles is alive. Effects are visual only and, unless asked
/// otherwise, play only where the local player has vision so they never reveal fogged activity.
/// </summary>
public class VfxPool : MonoBehaviour
{
    private static VfxPool instance;
    private readonly Dictionary<string, ObjectPool<ParticleSystem>> pools = new Dictionary<string, ObjectPool<ParticleSystem>>();
    private readonly List<(ParticleSystem ps, ObjectPool<ParticleSystem> pool)> active = new List<(ParticleSystem, ObjectPool<ParticleSystem>)>();

    private static VfxPool Instance => instance != null ? instance : instance = new GameObject("VfxPool").AddComponent<VfxPool>();

    public static bool Visible(Vector3 pos)
    {
        var fog = FogOfWarManager.Instance;
        return fog == null || fog.revealAllMap || fog.IsTileVisible(fog.localPlayerTeam, pos);
    }

    public static ParticleSystem Play(string name, Vector3 pos, float scale = 1f, bool ignoreFog = false) =>
        Play(name, pos, Quaternion.identity, scale, ignoreFog);

    public static ParticleSystem Play(string name, Vector3 pos, Quaternion rot, float scale = 1f, bool ignoreFog = false)
    {
        if (!Application.isPlaying || (!ignoreFog && !Visible(pos))) return null;
        AudioService.OnVfx(name, pos);
        if (GameSettings.ReducedFlashes && (name == "Lightning" || name == "Hit_Flash" || name == "Block_Spark")) return null;
        var pool = Instance.PoolFor(name);
        if (pool == null) return null;
        var ps = pool.Get();
        ps.transform.SetPositionAndRotation(pos, rot);
        ps.transform.localScale = Vector3.one * scale;
        ps.Play(true);
        instance.active.Add((ps, pool));
        return ps;
    }

    /// <summary>Projectile: flies <paramref name="name"/> on a parabola, then plays <paramref name="impact"/>.</summary>
    public static void Fly(string name, Vector3 from, Vector3 to, float speed, float arc, string impact)
    {
        if (!Application.isPlaying || !(Visible(from) || Visible(to))) return;
        var ps = Play(name, from, 1f, true);
        if (ps != null) instance.StartCoroutine(instance.Flight(ps, from, to, speed, arc, impact));
    }

    private IEnumerator Flight(ParticleSystem ps, Vector3 from, Vector3 to, float speed, float arc, string impact)
    {
        float duration = Mathf.Max(0.05f, Vector3.Distance(from, to) / speed);
        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            ps.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * (arc * 4f * t * (1f - t));
            yield return null;
        }
        // The head is cleared now; the world-space trail fades out before the instance is released.
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        ps.Clear(false);
        Play(impact, to);
        if (impact == "Siege_Impact" && RTSCameraController.Instance != null && Visible(to)) RTSCameraController.Instance.Shake(to, 0.35f);
    }

    private ObjectPool<ParticleSystem> PoolFor(string name)
    {
        if (pools.TryGetValue(name, out var pool)) return pool;
        var prefab = Resources.Load<GameObject>("VFX/PF_VFX_" + name);
        if (prefab == null) Debug.LogWarning($"[VfxPool] Missing Resources/VFX/PF_VFX_{name}");
        else
            pool = new ObjectPool<ParticleSystem>(
                () => Instantiate(prefab, transform).GetComponent<ParticleSystem>(),
                ps => ps.gameObject.SetActive(true),
                ps => { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ps.gameObject.SetActive(false); },
                ps => { if (ps != null) Destroy(ps.gameObject); },
                false, 8, 64);
        pools[name] = pool; // a missing prefab is cached as null so it warns once
        return pool;
    }

    private void Update()
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var (ps, pool) = active[i];
            if (ps != null && ps.IsAlive(true)) continue;
            active[i] = active[active.Count - 1];
            active.RemoveAt(active.Count - 1);
            if (ps != null) pool.Release(ps);
        }
    }
}
