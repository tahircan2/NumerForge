using System.Collections;
using UnityEngine;

/// <summary>
/// WorldClickFeedback: Provides instantaneous visual and tactile feedback for player commands and interactions.
/// - Right-click Move: Expanding emerald/cyan ground ripple with inward converging waypoint ticks.
/// - Right-click Attack: Pulsing crimson targeting reticle over hostile units/buildings.
/// - Right-click Gather: Golden amber harvest ping over resource nodes.
/// - Right-click Obelisk: Arcane violet mystical glyph.
/// - Audio Feedback: Lightweight procedural tactile click/chime synthesizer via native AudioClip.Create.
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

    private Material unlitMaterial;
    private AudioSource audioSource;
    private AudioClip moveClickClip;
    private AudioClip attackClickClip;
    private AudioClip selectClickClip;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        EnsureInitialized();
    }

    public void EnsureInitialized()
    {
        if (unlitMaterial == null) CreateMaterials();
        if (audioSource == null) SetupAudioSynthesizer();
    }

    private void CreateMaterials()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");

        unlitMaterial = new Material(shader)
        {
            color = Color.white
        };
    }

    private void SetupAudioSynthesizer()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f; // 2D crisp UI audio
        audioSource.volume = 0.45f;

        // Synthesize lightweight procedural sound bites (0.04s subtle audio blips)
        moveClickClip = SynthesizeTone(880f, 0.035f, 0.35f);
        attackClickClip = SynthesizeTone(520f, 0.05f, 0.45f);
        selectClickClip = SynthesizeTone(1150f, 0.025f, 0.25f);
    }

    private AudioClip SynthesizeTone(float frequency, float duration, float volume)
    {
        int sampleRate = 44100;
        int sampleCount = Mathf.CeilToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float decay = Mathf.Exp(-t * (1.5f / duration)); // Exponential natural decay
            samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * t) * decay * volume;
        }

        AudioClip clip = AudioClip.Create("ProceduralTone", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static Vector3 OnGround(Vector3 p, float lift)
    {
        return new Vector3(p.x, MapVisualBuilder.GetTerrainHeightAtWorld(p) + lift, p.z);
    }

    public void PlaySelectSound()
    {
        EnsureInitialized();
        if (audioSource != null && selectClickClip != null)
        {
            audioSource.pitch = Random.Range(0.98f, 1.05f);
            audioSource.PlayOneShot(selectClickClip, 0.4f);
        }
    }

    // ── 1. Ground Move Ping (Emerald Green / Cyan) ──────────────────
    public void PlayMovePing(Vector3 worldPos)
    {
        EnsureInitialized();
        if (audioSource != null && moveClickClip != null)
        {
            audioSource.pitch = 1.0f;
            audioSource.PlayOneShot(moveClickClip, 0.5f);
        }

        StartCoroutine(AnimateMovePing(worldPos));
    }

    private IEnumerator AnimateMovePing(Vector3 worldPos)
    {
        GameObject pingObj = new GameObject("MovePing_FX");
        pingObj.transform.position = OnGround(worldPos, 0.08f);

        // Outer expanding ring
        LineRenderer ring = pingObj.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.startWidth = 0.09f;
        ring.endWidth = 0.09f;
        ring.material = unlitMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        int segments = 28;
        ring.positionCount = segments;
        Vector3[] circlePoints = new Vector3[segments];
        float step = 360f / segments;

        Color startColor = new Color(0.15f, 0.95f, 0.55f, 0.95f); // Vibrant Emerald Green
        Color endColor = new Color(0.1f, 0.7f, 1f, 0f); // Fades into Cyan transparent

        float duration = 0.38f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            float currentRadius = Mathf.Lerp(0.15f, 0.85f, Mathf.Sqrt(t));
            Color curColor = Color.Lerp(startColor, endColor, t);

            ring.startColor = curColor;
            ring.endColor = curColor;

            for (int i = 0; i < segments; i++)
            {
                float rad = Mathf.Deg2Rad * (i * step);
                circlePoints[i] = new Vector3(Mathf.Cos(rad) * currentRadius, 0f, Mathf.Sin(rad) * currentRadius);
            }
            ring.SetPositions(circlePoints);

            yield return null;
        }

        Destroy(pingObj);
    }

    public void PlayProjectileTracer(Vector3 from, Vector3 to)
    {
        EnsureInitialized();
        StartCoroutine(AnimateProjectileTracer(from + Vector3.up * 1.2f, to + Vector3.up * 1f));
    }

    private IEnumerator AnimateProjectileTracer(Vector3 from, Vector3 to)
    {
        GameObject tracerObj = new GameObject("ProjectileTracer_FX");
        LineRenderer line = tracerObj.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.06f;
        line.endWidth = 0.03f;
        line.material = unlitMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startColor = new Color(1f, 0.9f, 0.6f, 0.9f);
        line.endColor = new Color(1f, 0.75f, 0.3f, 0.9f);

        const float duration = 0.18f;
        const float tail = 0.35f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = elapsed / duration;
            line.SetPosition(0, Vector3.Lerp(from, to, Mathf.Max(0f, t - tail)));
            line.SetPosition(1, Vector3.Lerp(from, to, t));
            yield return null;
        }

        Destroy(tracerObj);
    }

    // ── 2. Attack Target Reticle (Crimson Red) ───────────────────────
    public void PlayAttackPing(Vector3 worldPos, Transform target = null)
    {
        EnsureInitialized();
        if (audioSource != null && attackClickClip != null)
        {
            audioSource.pitch = 0.95f;
            audioSource.PlayOneShot(attackClickClip, 0.6f);
        }

        StartCoroutine(AnimateAttackPing(worldPos, target));
    }

    private IEnumerator AnimateAttackPing(Vector3 worldPos, Transform target)
    {
        GameObject reticleObj = new GameObject("AttackReticle_FX");
        Vector3 basePos = target != null ? target.position : worldPos;
        reticleObj.transform.position = OnGround(basePos, 0.12f);

        LineRenderer ring = reticleObj.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.startWidth = 0.12f;
        ring.endWidth = 0.12f;
        ring.material = unlitMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        int segments = 24;
        ring.positionCount = segments;
        Vector3[] points = new Vector3[segments];
        float step = 360f / segments;

        Color crimson = new Color(1f, 0.15f, 0.15f, 1f);
        Color fadeCrimson = new Color(1f, 0.05f, 0.05f, 0f);

        float duration = 0.45f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;

            if (target != null)
            {
                reticleObj.transform.position = OnGround(target.position, 0.12f);
            }

            // Quick dual pulse radius: 1.1 -> 0.75 -> 0.9 -> 0.6
            float radius = Mathf.Lerp(1.2f, 0.65f, Mathf.Sin(t * Mathf.PI));
            Color curCol = Color.Lerp(crimson, fadeCrimson, t);

            ring.startColor = curCol;
            ring.endColor = curCol;

            for (int i = 0; i < segments; i++)
            {
                float rad = Mathf.Deg2Rad * (i * step);
                points[i] = new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            }
            ring.SetPositions(points);

            yield return null;
        }

        Destroy(reticleObj);
    }

    // ── 3. Gather Resource Ping (Golden Amber) ──────────────────────
    public void PlayGatherPing(Vector3 worldPos)
    {
        EnsureInitialized();
        if (audioSource != null && moveClickClip != null)
        {
            audioSource.pitch = 1.25f;
            audioSource.PlayOneShot(moveClickClip, 0.45f);
        }

        StartCoroutine(AnimateGatherPing(worldPos));
    }

    private IEnumerator AnimateGatherPing(Vector3 worldPos)
    {
        GameObject gatherObj = new GameObject("GatherPing_FX");
        gatherObj.transform.position = OnGround(worldPos, 0.09f);

        LineRenderer ring = gatherObj.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.startWidth = 0.10f;
        ring.endWidth = 0.10f;
        ring.material = unlitMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        int segments = 24;
        ring.positionCount = segments;
        Vector3[] points = new Vector3[segments];
        float step = 360f / segments;

        Color gold = new Color(1f, 0.85f, 0.2f, 1f);
        Color fadeGold = new Color(1f, 0.7f, 0f, 0f);

        float duration = 0.40f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            float radius = Mathf.Lerp(0.2f, 1.1f, Mathf.SmoothStep(0f, 1f, t));
            Color c = Color.Lerp(gold, fadeGold, t);

            ring.startColor = c;
            ring.endColor = c;

            for (int i = 0; i < segments; i++)
            {
                float rad = Mathf.Deg2Rad * (i * step);
                points[i] = new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            }
            ring.SetPositions(points);

            yield return null;
        }

        Destroy(gatherObj);
    }

    // ── 4. Obelisk / Relic Ping (Arcane Violet) ─────────────────────
    public void PlayObeliskPing(Vector3 worldPos)
    {
        EnsureInitialized();
        if (audioSource != null && moveClickClip != null)
        {
            audioSource.pitch = 1.4f;
            audioSource.PlayOneShot(moveClickClip, 0.5f);
        }

        StartCoroutine(AnimateObeliskPing(worldPos));
    }

    private IEnumerator AnimateObeliskPing(Vector3 worldPos)
    {
        GameObject obeliskObj = new GameObject("ObeliskPing_FX");
        obeliskObj.transform.position = OnGround(worldPos, 0.10f);

        LineRenderer ring = obeliskObj.AddComponent<LineRenderer>();
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.startWidth = 0.12f;
        ring.endWidth = 0.12f;
        ring.material = unlitMaterial;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;

        int segments = 32;
        ring.positionCount = segments;
        Vector3[] points = new Vector3[segments];
        float step = 360f / segments;

        Color violet = new Color(0.85f, 0.35f, 1f, 1f);
        Color fadeViolet = new Color(0.45f, 0.1f, 0.8f, 0f);

        float duration = 0.45f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;
            float radius = Mathf.Lerp(0.3f, 1.4f, Mathf.SmoothStep(0f, 1f, t));
            Color c = Color.Lerp(violet, fadeViolet, t);

            ring.startColor = c;
            ring.endColor = c;

            for (int i = 0; i < segments; i++)
            {
                float rad = Mathf.Deg2Rad * (i * step);
                points[i] = new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            }
            ring.SetPositions(points);

            yield return null;
        }

        Destroy(obeliskObj);
    }
}
