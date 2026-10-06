using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.Pool;

// Presentation only: pooled world-space number that rises, fades and returns to the pool. Callers decide visibility (fog).
public static class FloatingText
{
    const int MaxActive = 24;
    const float Rise = 1.4f;

    static ObjectPool<TextMeshPro> pool;
    static int active;
    static UnityEngine.SceneManagement.Scene scene;

    static void EnsureScenePool()
    {
        var current = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene == current) return;
        pool?.Clear(); pool = null; active = 0; scene = current;
    }

    public static void Show(Vector3 pos, string text, Color color, float size = 3.2f)
    {
        if (!Application.isPlaying) return;
        EnsureScenePool(); // Pooled texts belong to the gameplay scene and are destroyed on a lobby/lesson reload.
        if (active >= MaxActive) return;
        pool ??= new ObjectPool<TextMeshPro>(Create, t => t.gameObject.SetActive(true), t => t.gameObject.SetActive(false),
            t => { if (t != null) Object.Destroy(t.gameObject); });
        var tmp = pool.Get();
        var owner = pool;
        active++;
        tmp.text = text;
        tmp.fontSize = size;
        var t0 = tmp.transform;
        t0.position = pos + Random.insideUnitSphere * 0.25f;
        var cam = Camera.main;
        t0.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 start = t0.position;
        Tween.Custom(tmp, new TweenSettings<float>(0f, 1f, PrimeTweenDefaults.World(0.9f, Ease.OutQuad)), (t, k) =>
        {
            t.transform.position = start + Vector3.up * (Rise * k);
            float pop = k < 0.2f ? Mathf.Lerp(0.6f, 1.15f, k / 0.2f) : Mathf.Lerp(1.15f, 1f, (k - 0.2f) / 0.8f);
            t.transform.localScale = Vector3.one * pop;
            t.color = new Color(color.r, color.g, color.b, k < 0.6f ? color.a : color.a * (1f - (k - 0.6f) / 0.4f));
        // Scene unload legitimately cancels this cosmetic callback; EnsureScenePool resets its count on the next scene.
        }).OnComplete(tmp, t => { if (owner == pool) { active--; owner.Release(t); } else if (t != null) Object.Destroy(t.gameObject); }, warnIfTargetDestroyed: false);
    }

    static TextMeshPro Create()
    {
        var go = new GameObject("FloatingText");
        var t = go.AddComponent<TextMeshPro>();
        t.font = UiTheme.Body;
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }
}
