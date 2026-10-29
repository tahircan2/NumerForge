using UnityEngine;

/// <summary>
/// A little life in the air around wherever the camera looks: drifting pollen in daylight, fireflies while the sun is low.
/// Two particle systems that follow the view centre (a box a few metres thick), so the cost does not grow with the map.
/// </summary>
public sealed class AmbientLife : MonoBehaviour
{
    private ParticleSystem motes, fireflies;
    private Light sun;
    private float nextSun;
    private bool firefliesOn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Application.isBatchMode) return;
        new GameObject("AmbientLife").AddComponent<AmbientLife>();
    }

    private void Start()
    {
        var glow = Resources.Load<Material>("VFX/M_Ambient_Glow");
        if (glow == null) { enabled = false; return; }
        motes = Make("Motes", glow, 70, new Color(1f, 0.95f, 0.8f, 0.8f), 0.12f, 0.22f, 5f, 0.35f);
        fireflies = Make("Fireflies", glow, 30, new Color(0.8f, 1f, 0.35f, 1f), 0.3f, 0.5f, 4f, 0.5f);
        var col = fireflies.colorOverLifetime; col.enabled = true;
        var g = new Gradient(); // fade in, blink once mid-life, fade out
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.25f, 0.5f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    private ParticleSystem Make(string name, Material mat, int count, Color color, float minSize, float maxSize, float life, float speed)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life * 1.3f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startColor = color;
        main.maxParticles = count;
        var em = ps.emission; em.rateOverTime = count / life;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(34f, 3.2f, 26f); shape.position = new Vector3(0f, 1.8f, 0f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-speed, speed); vel.y = new ParticleSystem.MinMaxCurve(-speed * 0.3f, speed * 0.6f); vel.z = new ParticleSystem.MinMaxCurve(-speed, speed);
        var noise = ps.noise; noise.enabled = true; noise.strength = speed * 1.2f; noise.frequency = 0.3f; noise.scrollSpeed = 0.2f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    private void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || motes == null) return;
        bool off = GameSettings.ReducedAtmosphere || RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame;
        if (off != !motes.isPlaying) { if (off) { motes.Stop(true, ParticleSystemStopBehavior.StopEmitting); fireflies.Stop(true, ParticleSystemStopBehavior.StopEmitting); } else { motes.Play(); } }
        if (off) return;

        // ground point under the view centre
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 at = ray.direction.y < -0.05f ? ray.origin + ray.direction * (ray.origin.y / -ray.direction.y) : cam.transform.position + cam.transform.forward * 20f;
        transform.position = new Vector3(at.x, 0f, at.z);

        if (Time.unscaledTime >= nextSun)
        {
            nextSun = Time.unscaledTime + 2f;
            if (sun == null) sun = RenderSettings.sun;
            bool low = sun != null && sun.transform.eulerAngles.x < 48f; // the match opens in low light; noon is ~60°
            if (low != firefliesOn)
            {
                firefliesOn = low;
                if (low) fireflies.Play(); else fireflies.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
