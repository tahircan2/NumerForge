using UnityEngine;

/// <summary>
/// WorldClickFeedback: Provides instantaneous visual and tactile feedback for player commands and interactions.
/// - Right-click Move / Attack / Gather / Obelisk: pooled ground ring VFX (PF_VFX_Ping_*), shown even under fog.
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
        if (audioSource == null) SetupAudioSynthesizer();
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

    private void Ping(string fx, Vector3 worldPos, float pitch, float volume, AudioClip clip)
    {
        EnsureInitialized();
        if (audioSource != null && clip != null)
        {
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(clip, volume);
        }
        VfxPool.Play(fx, OnGround(worldPos, 0.1f), 1f, true);
    }

    public void PlayMovePing(Vector3 worldPos) => Ping("Ping_Move", worldPos, 1f, 0.5f, moveClickClip);
    public void PlayAttackPing(Vector3 worldPos) => Ping("Ping_Attack", worldPos, 0.95f, 0.6f, attackClickClip);
    public void PlayGatherPing(Vector3 worldPos) => Ping("Ping_Gather", worldPos, 1.25f, 0.45f, moveClickClip);
    public void PlayObeliskPing(Vector3 worldPos) => Ping("Ping_Obelisk", worldPos, 1.4f, 0.5f, moveClickClip);
}
