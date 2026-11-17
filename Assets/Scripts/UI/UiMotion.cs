using PrimeTween;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Presentation-only motion for the NumerForge UI: drives the shader clock (UiOrnament), and small components for ambient
/// effects. Everything uses unscaled time so the solo ESC pause (timeScale 0) keeps the UI alive.
/// </summary>
public class UiMotion : MonoBehaviour
{
    private static readonly int TimeId = Shader.PropertyToID("_NfUiTime");
    private static UiMotion instance;

    public static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("UiMotion");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<UiMotion>();
    }

    private void Update() => Shader.SetGlobalFloat(TimeId, GameSettings.ReducedMotion ? 0f : Time.unscaledTime);
}

/// <summary>Soft additive motes drifting upward (menu ambience). Spawns its own Images, sized to this RectTransform.</summary>
public class UiEmbers : MonoBehaviour
{
    public int count = 48;
    public Color warm = new Color(1f, 0.72f, 0.30f, 1f), cool = new Color(0.45f, 0.72f, 1f, 1f);
    public float coolShare = 0.35f, minSpeed = 18f, maxSpeed = 55f, minSize = 5f, maxSize = 20f;

    private struct Mote { public RectTransform rt; public Image img; public float x, y, speed, sway, phase, size, life, age; public Color c; }
    private Mote[] motes;
    private RectTransform self;

    private void Start()
    {
        self = (RectTransform)transform;
        var glow = Resources.Load<Sprite>("UI/NF_Glow");
        var mat = Resources.Load<Material>("UI/M_NF_Glow");
        motes = new Mote[count];
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Mote", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.sprite = glow;
            img.material = mat;
            img.raycastTarget = false;
            motes[i] = new Mote { rt = rt, img = img };
            Respawn(ref motes[i], true);
        }
    }

    private void Respawn(ref Mote m, bool scatter)
    {
        var r = self.rect;
        m.x = Random.value * r.width;
        m.y = scatter ? Random.value * r.height : -20f;
        m.speed = Random.Range(minSpeed, maxSpeed);
        m.sway = Random.Range(8f, 34f);
        m.phase = Random.value * 6.28f;
        m.size = Random.Range(minSize, maxSize);
        m.life = Random.Range(7f, 14f);
        m.age = scatter ? Random.value * m.life : 0f;
        m.c = Random.value < coolShare ? cool : warm;
        m.rt.sizeDelta = Vector2.one * m.size;
    }

    private void Update()
    {
        if (motes == null) return;
        float dt = Time.unscaledDeltaTime, t = Time.unscaledTime;
        float h = self.rect.height;
        for (int i = 0; i < motes.Length; i++)
        {
            ref var m = ref motes[i];
            m.img.enabled = !GameSettings.ReducedMotion;
            if (GameSettings.ReducedMotion) continue;
            m.age += dt;
            m.y += m.speed * dt;
            if (m.age > m.life || m.y > h + 20f) { Respawn(ref m, false); }
            float k = m.age / m.life;
            float fade = Mathf.Clamp01(Mathf.Min(k * 5f, (1f - k) * 3f));
            float flicker = 0.65f + 0.35f * Mathf.Sin(t * 3.1f + m.phase * 2f);
            var c = m.c; c.a = fade * flicker * 0.55f;
            m.img.color = c;
            m.rt.anchoredPosition = new Vector2(m.x + Mathf.Sin(t * 0.6f + m.phase) * m.sway, m.y);
        }
    }
}

/// <summary>Slow spin (rune rings).</summary>
public class UiSpin : MonoBehaviour
{
    public float degreesPerSecond = 3f;
    private void Update() { if (!GameSettings.ReducedMotion) transform.Rotate(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime); }
}

/// <summary>Sine breathing of a Graphic's alpha and (optionally) scale.</summary>
public class UiBreath : MonoBehaviour
{
    public float alphaMin = 0.5f, alphaMax = 1f, period = 5f, phase, scaleAmount;
    private Graphic g;
    private Color baseColor;
    private void Awake() { g = GetComponent<Graphic>(); if (g != null) baseColor = g.color; }
    private void Update()
    {
        if (g == null) return;
        if (GameSettings.ReducedMotion) { g.color = baseColor; transform.localScale = Vector3.one; return; }
        float s = 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime / period + phase) * 6.2832f);
        var c = baseColor; c.a = baseColor.a * Mathf.Lerp(alphaMin, alphaMax, s);
        g.color = c;
        if (scaleAmount > 0f) transform.localScale = Vector3.one * (1f + scaleAmount * s);
    }
}

/// <summary>Ken Burns zoom plus mouse parallax for a full-screen backdrop (the Image must be larger than its canvas area).</summary>
public class UiDrift : MonoBehaviour
{
    public float zoomFrom = 1.04f, zoomTo = 1.12f, period = 60f, parallaxPixels = 22f;
    public bool bottomPinned; // pivot on the bottom edge: never lift it, or the backdrop shows under the image
    private RectTransform rt;
    private Vector2 offset;

    private void Awake() => rt = (RectTransform)transform;

    private void Update()
    {
        if (GameSettings.ReducedMotion) { rt.localScale = Vector3.one * zoomFrom; rt.anchoredPosition = Vector2.zero; return; }
        float s = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime / period * 6.2832f);
        rt.localScale = Vector3.one * Mathf.Lerp(zoomFrom, zoomTo, s);
        var mouse = Mouse.current;
        Vector2 n = mouse != null ? mouse.position.ReadValue() / new Vector2(Screen.width, Screen.height) - Vector2.one * 0.5f : Vector2.zero;
        n = Vector2.ClampMagnitude(n * 2f, 1.2f);
        offset = Vector2.Lerp(offset, -n * parallaxPixels, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
        rt.anchoredPosition = bottomPinned ? new Vector2(offset.x, Mathf.Min(0f, offset.y)) : offset;
    }
}

/// <summary>Plays a fade + slide-in whenever the object is enabled; delay staggers lists.</summary>
public class UiEntrance : MonoBehaviour
{
    public float delay;
    public Vector2 from = new Vector2(-40f, 0f);
    public float duration = 0.4f;

    private CanvasGroup group;
    private RectTransform rt;
    private Vector2 rest;
    private bool animating;

    private void OnEnable()
    {
        if (group == null) { group = GetComponent<CanvasGroup>(); if (group == null) group = gameObject.AddComponent<CanvasGroup>(); }
        rt = (RectTransform)transform;
        // Read on every enable: a rest cached at creation snapped re-laid-out menu items back onto one spot.
        rest = rt.anchoredPosition;
        Tween.StopAll(onTarget: this);
        if (GameSettings.ReducedMotion) { group.alpha = 1f; rt.anchoredPosition = rest; return; }
        group.alpha = 0f;
        rt.anchoredPosition = rest + from;
        var settings = PrimeTweenDefaults.Ui(duration, Ease.OutCubic);
        settings.startDelay = delay;
        animating = true;
        Tween.Custom(this, new TweenSettings<float>(0f, 1f, settings), (e, k) =>
        {
            e.group.alpha = k;
            e.rt.anchoredPosition = e.rest + e.from * (1f - k);
        }).OnComplete(this, e => e.animating = false);
    }

    private void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        if (group != null) group.alpha = 1f;
        if (rt != null && animating) rt.anchoredPosition = rest;
        animating = false;
    }
}
