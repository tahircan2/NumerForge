using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Curve = UnityEngine.ParticleSystem.MinMaxCurve;

/// <summary>
/// V7 VFX (docs/assets/ART_PIPELINE.md §11): custom ParticleSystem prefabs in Resources/VFX, played through
/// <see cref="VfxPool"/> (one-shots) or attached to a building stage (smoke/fire loops). Building-sized effects are
/// authored for a 3 m footprint and scaled by the caller. Edit an effect here and rebuild.
/// </summary>
public static class VfxArtBuilder
{
    private const string Out = "Assets/Art/Resources/VFX/";
    private const float WeatherFallHeight = 12f;
    private static Material add, alpha, solid, ring;

    private static void Init()
    {
        Directory.CreateDirectory(Out);
        var soft = Tex("T_VFX_Soft", r => Mathf.Pow(1f - r, 1.5f));
        var ringTex = Tex("T_VFX_Ring", r => Mathf.Exp(-Mathf.Pow((r - 0.8f) / 0.09f, 2f)));
        // Soft particles fade within 1/_InvFade m of the depth buffer; ground dust and rings sit closer than 1 m.
        add = Mat("M_VFX_Additive", "Legacy Shaders/Particles/Additive", soft, 3f);
        alpha = Mat("M_VFX_AlphaBlend", "Legacy Shaders/Particles/Alpha Blended", soft, 3f);
        solid = Mat("M_VFX_Solid", "Legacy Shaders/Particles/Alpha Blended", null, 3f);
        ring = Mat("M_VFX_Ring", "Legacy Shaders/Particles/Additive", ringTex, 30f);
    }

    // V8: one effect per mathematical operation (played on the target, colour/motion tells them apart), weather loops
    // for the contested zone, lightning. Weather loops are authored per 10×10 m of zone; WeatherVfx scales them.
    [MenuItem("Tools/CSE377/Art/Build V8 VFX")]
    public static void BuildV8()
    {
        Init();
        Color green = new Color(0.4f, 1f, 0.5f), red = new Color(1f, 0.3f, 0.3f), gold = new Color(1f, 0.85f, 0.3f),
            blue = new Color(0.4f, 0.65f, 1f), purple = new Color(0.75f, 0.4f, 1f), cyan = new Color(0.4f, 0.95f, 1f);

        Save("Op_Add", Ring(null, 2.5f, 0.2f, 1f, 0.6f, green), p => Sparkles(p, 20, 1f, 2.5f, green));
        Save("Op_Subtract", Ring(null, 2.5f, 1f, 0.2f, 0.6f, red), p => Bits(p, add, 16, 1.5f, 3f, red, 1.2f));
        Save("Op_Multiply", Ring(null, 3.5f, 0.2f, 1f, 0.6f, gold), p => Ring(p, 2.2f, 0.2f, 1f, 0.45f, gold),
            p => Sparkles(p, 36, 2f, 4f, gold));
        Save("Op_Divide", Ring(null, 3f, 1f, 0.2f, 0.6f, blue), p => Sparks(p, 24, 3f, 6f, blue));
        Save("Op_Power", Ring(null, 5f, 0.1f, 1f, 0.8f, purple), p => Beam(p, purple), p => Flash(p, 2.5f, purple));
        Save("Op_Derivative", Ring(null, 3f, 1f, 0f, 0.7f, new Color(0.5f, 0.5f, 0.6f)),
            p => Bits(p, alpha, 18, 0.5f, 1.5f, new Color(0.35f, 0.35f, 0.4f, 0.9f), 1.5f));
        Save("Op_Measure", Ring(null, 7f, 0.1f, 1f, 0.9f, cyan), p => Ring(p, 4f, 0.1f, 1f, 0.6f, cyan),
            p => Sparkles(p, 14, 0.5f, 1.5f, cyan));

        // Weather: loops over the whole zone (authored for 10×10 m, box scaled by WeatherVfx); fall from ~12 m.
        Save("Weather_Rain", Rain(300f, 14f, 0.45f, new Color(0.7f, 0.8f, 1f, 0.55f)));
        Save("Weather_Storm", Rain(650f, 20f, 0.6f, new Color(0.6f, 0.68f, 0.9f, 0.7f)));
        Save("Weather_Heat", Haze());
        Save("Lightning", LightningBolt(), p => Flash(p, 14f, new Color(0.85f, 0.9f, 1f)), p => Dust(p, 10, 0.3f, new Color(0.6f, 0.65f, 0.75f, 0.7f), 0.5f, 1f, 1f));

        AssetDatabase.SaveAssets();
        Debug.Log("[VfxArtBuilder] V8 VFX prefabs built in " + Out);
    }

    [MenuItem("Tools/CSE377/Art/Build V7 VFX")]
    public static void Build()
    {
        Init();

        Color white = Color.white, spark = new Color(1f, 0.85f, 0.45f), dust = new Color(0.5f, 0.45f, 0.38f, 0.9f);

        // Combat
        Save("Hit_Flash", Flash(null, 0.9f, new Color(1f, 0.95f, 0.8f)), p => Sparks(p, 10, 3f, 6f, spark));
        Save("Block_Spark", Flash(null, 0.6f, new Color(0.85f, 0.95f, 1f)), p => Sparks(p, 16, 4f, 8f, new Color(1f, 0.95f, 0.7f)));
        Save("Death_Dust", Dust(null, 14, 0.4f, dust, 0.5f, 1f, 1.3f));
        Save("Arrow", Head(0.12f, new Color(1f, 0.9f, 0.7f), add), p => Trail(p, add, 40f, 0.2f, 0.08f, new Color(0.9f, 0.85f, 0.7f, 0.6f)));
        Save("Arrow_Impact", Flash(null, 0.4f, spark), p => Sparks(p, 6, 2f, 4f, spark), p => Dust(p, 3, 0.1f, dust, 0.2f, 0.4f, 0.6f));
        Save("Siege", Head(0.45f, new Color(0.45f, 0.4f, 0.35f), solid), p => Trail(p, alpha, 15f, 0.5f, 0.3f, new Color(0.6f, 0.58f, 0.55f, 0.5f)));
        Save("Siege_Impact", Flash(null, 2f, new Color(1f, 0.6f, 0.2f)), p => Dust(p, 20, 0.6f, dust, 0.8f, 1.5f, 1.6f),
            p => Debris(p, 10, new Color(0.45f, 0.4f, 0.35f)));
        Save("Bolt", Head(0.3f, new Color(0.7f, 0.5f, 1f), add), p => Trail(p, add, 40f, 0.3f, 0.18f, new Color(0.4f, 0.8f, 1f, 0.8f)));
        Save("Bolt_Impact", Flash(null, 1f, new Color(0.75f, 0.45f, 1f)), p => Sparks(p, 12, 2f, 5f, new Color(0.5f, 0.85f, 1f)));

        // Buildings
        Save("Construction_Dust", Dust(null, 18, 1.3f, new Color(0.55f, 0.48f, 0.38f, 0.85f), 0.6f, 1.2f, 1.6f));
        Save("Hammer_Spark", Sparks(null, 8, 2f, 4f, new Color(1f, 0.75f, 0.3f)));
        Save("Building_Smoke", Smoke(null, 6f, new Color(0.35f, 0.35f, 0.35f, 0.55f)));
        Save("Building_Fire", Fire(), p => Smoke(p, 5f, new Color(0.15f, 0.14f, 0.13f, 0.6f)));
        Save("Building_Collapse", Dust(null, 30, 1.5f, dust, 1f, 2f, 2.5f), p => Debris(p, 16, new Color(0.5f, 0.44f, 0.36f)));
        Save("Building_Complete", Ring(null, 4f, 0.12f, 1f, 0.6f, new Color(1f, 0.85f, 0.35f)),
            p => Sparkles(p, 24, 1f, 3f, new Color(1f, 0.9f, 0.5f)));

        // Economy
        Save("Gather_Wood", Debris(null, 6, new Color(0.55f, 0.38f, 0.2f), 0.06f, 0.12f, 3f));
        Save("Gather_Gold", Sparks(null, 8, 2f, 4f, new Color(1f, 0.82f, 0.25f)));
        Save("Gather_Food", Bits(null, alpha, 6, 1f, 2f, new Color(0.5f, 0.8f, 0.3f), 1f));
        Save("Deposit_Food", Bits(null, add, 12, 1.5f, 2.5f, new Color(0.55f, 0.9f, 0.35f), -0.2f));
        Save("Deposit_Wood", Bits(null, add, 12, 1.5f, 2.5f, new Color(0.9f, 0.6f, 0.3f), -0.2f));
        Save("Deposit_Gold", Bits(null, add, 12, 1.5f, 2.5f, new Color(1f, 0.85f, 0.3f), -0.2f));
        Save("Unit_Spawn", Ring(null, 2f, 0.15f, 1f, 0.5f, new Color(0.6f, 0.9f, 1f)), p => Sparkles(p, 16, 1f, 2.5f, new Color(0.7f, 0.9f, 1f)));
        Save("Age_Up", Beam(), p => Ring(p, 6f, 0f, 1f, 1f, new Color(1f, 0.85f, 0.4f)), p => Flash(p, 3f, white));
        Save("Tech_Done", Sparkles(null, 30, 2f, 4f, new Color(0.7f, 0.55f, 1f)), p => Ring(p, 3f, 0.15f, 1f, 0.7f, new Color(0.5f, 0.9f, 1f)));

        // Command pings (ignore fog; replace WorldClickFeedback's LineRenderer rings)
        Save("Ping_Move", Ring(null, 1.7f, 0.18f, 1f, 0.38f, new Color(0.15f, 0.95f, 0.55f)));
        Save("Ping_Attack", Ring(null, 2.4f, 1f, 0.5f, 0.45f, new Color(1f, 0.15f, 0.15f)));
        Save("Ping_Gather", Ring(null, 2.2f, 0.18f, 1f, 0.4f, new Color(1f, 0.85f, 0.2f)));
        Save("Ping_Obelisk", Ring(null, 2.8f, 0.2f, 1f, 0.45f, new Color(0.85f, 0.35f, 1f)));

        AssetDatabase.SaveAssets();
        Debug.Log("[VfxArtBuilder] V7 VFX prefabs built in " + Out);
    }

    // ── Effects ────────────────────────────────────────────────────────────

    private static ParticleSystem Flash(Transform parent, float size, Color c)
    {
        var ps = New(parent, "Flash", add);
        Burst(ps, 1); Life(ps, 0.12f, 0.12f); Speed(ps, 0f, 0f); Size(ps, size, size);
        Fade(ps, c, c); Grow(ps, 0.5f, 1f);
        return ps;
    }

    private static ParticleSystem Sparks(Transform parent, int n, float min, float max, Color c)
    {
        var ps = New(parent, "Sparks", add);
        Burst(ps, n); Life(ps, 0.2f, 0.4f); Speed(ps, min, max); Size(ps, 0.05f, 0.1f);
        Fade(ps, c, c * 0.8f); Gravity(ps, 1.5f); Shape(ps, ParticleSystemShapeType.Hemisphere, 0.1f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1f;
        return ps;
    }

    private static ParticleSystem Sparkles(Transform parent, int n, float min, float max, Color c)
    {
        var ps = New(parent, "Sparkles", add);
        Burst(ps, n); Life(ps, 0.8f, 1.2f); Speed(ps, min, max); Size(ps, 0.08f, 0.16f);
        Fade(ps, c, c); Gravity(ps, -0.1f); Shape(ps, ParticleSystemShapeType.Cone, 0.5f, 35f);
        return ps;
    }

    private static ParticleSystem Bits(Transform parent, Material m, int n, float min, float max, Color c, float gravity)
    {
        var ps = New(parent, "Bits", m);
        Burst(ps, n); Life(ps, 0.5f, 0.9f); Speed(ps, min, max); Size(ps, 0.1f, 0.18f);
        Fade(ps, c, c); Gravity(ps, gravity); Shape(ps, ParticleSystemShapeType.Cone, 0.2f, 25f);
        return ps;
    }

    // Ground puff: a wide upward cone spreads it outward and lifts it clear of uneven terrain.
    private static ParticleSystem Dust(Transform parent, int n, float radius, Color c, float minSize, float maxSize, float life)
    {
        var ps = New(parent, "Dust", alpha);
        Burst(ps, n); Life(ps, life * 0.65f, life); Speed(ps, 0.3f, 1.2f); Size(ps, minSize, maxSize);
        Fade(ps, c, c * 0.9f); Grow(ps, 0.6f, 1.4f); Gravity(ps, -0.05f); Shape(ps, ParticleSystemShapeType.Cone, radius, 60f);
        Spin(ps);
        return ps;
    }

    private static ParticleSystem Debris(Transform parent, int n, Color c, float min = 0.15f, float max = 0.35f, float speed = 5f)
    {
        var ps = New(parent, "Debris", solid);
        Burst(ps, n); Life(ps, 0.8f, 1.6f); Speed(ps, speed * 0.4f, speed); Size(ps, min, max);
        var main = ps.main; main.startColor = c; main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new Curve(0f, Mathf.PI * 2f);
        Gravity(ps, 2f); Shape(ps, ParticleSystemShapeType.Cone, 0.3f, 45f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        return ps;
    }

    private static ParticleSystem Smoke(Transform parent, float rate, Color c)
    {
        var ps = New(parent, "Smoke", alpha, true);
        Rate(ps, rate); Life(ps, 2.5f, 3.5f); Speed(ps, 0.6f, 1f); Size(ps, 0.8f, 1.6f);
        Fade(ps, c, c * 0.7f); Grow(ps, 0.5f, 1.8f); Shape(ps, ParticleSystemShapeType.Cone, 0.4f, 10f); Spin(ps);
        return ps;
    }

    private static ParticleSystem Fire()
    {
        var ps = New(null, "Fire", add, true);
        Rate(ps, 14f); Life(ps, 0.6f, 1f); Speed(ps, 1f, 1.8f); Size(ps, 0.5f, 0.9f);
        Fade(ps, new Color(1f, 0.85f, 0.3f), new Color(0.9f, 0.2f, 0.05f)); Grow(ps, 1f, 0.3f);
        Shape(ps, ParticleSystemShapeType.Cone, 0.6f, 8f);
        return ps;
    }

    // Flat ground ring: one horizontal billboard scaled from `from` to `to` of `size`.
    private static ParticleSystem Ring(Transform parent, float size, float from, float to, float life, Color c)
    {
        var ps = New(parent, "Ring", ring);
        Burst(ps, 1); Life(ps, life, life); Speed(ps, 0f, 0f); Size(ps, size, size);
        Fade(ps, c, c); Grow(ps, from, to);
        ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        return ps;
    }

    private static ParticleSystem Beam(Transform parent = null, Color? tint = null)
    {
        var ps = New(parent, "Beam", add);
        var main = ps.main; main.duration = 1f;
        Rate(ps, 60f); Life(ps, 0.8f, 0.8f); Speed(ps, 8f, 12f); Size(ps, 0.3f, 0.5f);
        Color c = tint ?? new Color(1f, 0.95f, 0.7f);
        Fade(ps, c, tint ?? new Color(1f, 0.75f, 0.3f)); Shape(ps, ParticleSystemShapeType.Cone, 0.6f, 2f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.1f; r.lengthScale = 3f;
        return ps;
    }

    // Looping weather box, authored for 10×10 m and `height` m up; WeatherVfx sets the real shape scale and rate.
    private static ParticleSystem Fall(string name, Material m, float rate, float life, float size, Color c, float yVelocity)
    {
        var ps = New(null, name, m, true);
        var main = ps.main; main.maxParticles = 4000; main.duration = 5f;
        Rate(ps, rate); Life(ps, life, life); Speed(ps, 0f, 0f); Size(ps, size, size);
        Fade(ps, c, c);
        var s = ps.shape;
        s.enabled = true; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(10f, 0.1f, 10f);
        var v = ps.velocityOverLifetime;
        v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new Curve(0f); v.y = new Curve(yVelocity); v.z = new Curve(0f);
        return ps;
    }

    private static ParticleSystem Rain(float rate, float speed, float size, Color c)
    {
        var ps = Fall("Rain", add, rate, WeatherFallHeight / speed, 0.04f, c, -speed);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.01f; r.lengthScale = size * 12f;

        // Drops die on a ground plane (WeatherVfx moves it to the zone's terrain height) and a quarter spawn a splash.
        var plane = new GameObject("GroundPlane").transform;
        plane.SetParent(ps.transform, false);
        plane.localPosition = new Vector3(0f, -WeatherFallHeight, 0f);
        var col = ps.collision;
        col.enabled = true; col.type = ParticleSystemCollisionType.Planes; col.mode = ParticleSystemCollisionMode.Collision3D;
        col.SetPlane(0, plane); col.lifetimeLoss = 1f; col.dampen = 1f; col.sendCollisionMessages = false;

        var splash = New(ps.transform, "Splash", alpha);
        Burst(splash, 2); Life(splash, 0.15f, 0.3f); Speed(splash, 0.6f, 1.4f); Size(splash, 0.05f, 0.1f);
        Fade(splash, new Color(0.8f, 0.88f, 1f, 0.6f), new Color(0.8f, 0.88f, 1f, 0f)); Gravity(splash, 1.5f);
        Shape(splash, ParticleSystemShapeType.Cone, 0.02f, 40f);
        var sub = ps.subEmitters;
        sub.enabled = true;
        sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.25f);
        return ps;
    }

    private static ParticleSystem Haze()
    {
        var ps = Fall("Haze", add, 10f, 3.5f, 4f, new Color(1f, 0.85f, 0.5f, 0.07f), 0.5f);
        var s = ps.shape; s.scale = new Vector3(10f, 2f, 10f);
        Grow(ps, 0.6f, 1.3f);

        var dust = New(ps.transform, "Dust", alpha, true);
        Rate(dust, 6f); Life(dust, 5f, 7f); Speed(dust, 0f, 0f); Size(dust, 0.06f, 0.14f);
        Fade(dust, new Color(0.85f, 0.72f, 0.5f, 0.5f), new Color(0.85f, 0.72f, 0.5f, 0f));
        var ds = dust.shape; ds.enabled = true; ds.shapeType = ParticleSystemShapeType.Box; ds.scale = new Vector3(10f, 1.5f, 10f);
        var dv = dust.velocityOverLifetime; dv.enabled = true; dv.space = ParticleSystemSimulationSpace.World;
        dv.x = new Curve(0.8f); dv.y = new Curve(0.15f); dv.z = new Curve(0.3f);
        return ps;
    }

    // Streaks dropping from the sky in 0.1 s; the root sits on the strike point.
    private static ParticleSystem LightningBolt()
    {
        var ps = New(null, "Bolt", add);
        Burst(ps, 3); Life(ps, 0.1f, 0.1f); Speed(ps, 0f, 0f); Size(ps, 0.3f, 0.5f);
        Fade(ps, new Color(0.9f, 0.95f, 1f), new Color(0.6f, 0.75f, 1f));
        var s = ps.shape;
        s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle; s.radius = 0.6f; s.position = new Vector3(0f, WeatherFallHeight, 0f);
        s.rotation = new Vector3(90f, 0f, 0f);
        var v = ps.velocityOverLifetime;
        v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
        v.x = new Curve(0f); v.y = new Curve(-WeatherFallHeight / 0.1f); v.z = new Curve(0f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.05f; r.lengthScale = 6f;
        return ps;
    }

    // Projectile head: one particle carried in local space for the whole flight (VfxPool.Fly moves the root).
    private static ParticleSystem Head(float size, Color c, Material m)
    {
        var ps = New(null, "Head", m);
        var main = ps.main; main.duration = 10f; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startColor = c;
        Burst(ps, 1); Life(ps, 10f, 10f); Speed(ps, 0f, 0f); Size(ps, size, size);
        return ps;
    }

    private static ParticleSystem Trail(Transform parent, Material m, float perMetre, float life, float size, Color c)
    {
        var ps = New(parent, "Trail", m);
        var main = ps.main; main.duration = 10f;
        var em = ps.emission; em.rateOverDistance = perMetre;
        Life(ps, life, life); Speed(ps, 0f, 0f); Size(ps, size, size); Fade(ps, c, c); Grow(ps, 1f, 0.2f);
        return ps;
    }

    // ── Particle system helpers ───────────────────────────────────────────

    private static ParticleSystem New(Transform parent, string name, Material m, bool loop = false)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = loop; main.playOnAwake = loop; main.duration = 1f; main.maxParticles = 200;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 0f;
        var shape = ps.shape; shape.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    private static void Burst(ParticleSystem ps, int n) => ps.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)n) });
    private static void Rate(ParticleSystem ps, float perSecond) { var em = ps.emission; em.rateOverTime = perSecond; }
    private static void Life(ParticleSystem ps, float min, float max) { var m = ps.main; m.startLifetime = new Curve(min, max); }
    private static void Speed(ParticleSystem ps, float min, float max) { var m = ps.main; m.startSpeed = new Curve(min, max); }
    private static void Size(ParticleSystem ps, float min, float max) { var m = ps.main; m.startSize = new Curve(min, max); }
    private static void Gravity(ParticleSystem ps, float g) { var m = ps.main; m.gravityModifier = g; }
    private static void Spin(ParticleSystem ps) { var m = ps.main; m.startRotation = new Curve(0f, Mathf.PI * 2f); }

    private static void Fade(ParticleSystem ps, Color from, Color to)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
            new[] { new GradientAlphaKey(from.a, 0f), new GradientAlphaKey(from.a, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    private static void Grow(ParticleSystem ps, float from, float to)
    {
        var s = ps.sizeOverLifetime;
        s.enabled = true;
        s.size = new Curve(1f, AnimationCurve.Linear(0f, from, 1f, to));
    }

    // Cone/hemisphere shapes emit along local +Z; -90° on X points them up.
    private static void Shape(ParticleSystem ps, ParticleSystemShapeType type, float radius, float angle = 25f)
    {
        var s = ps.shape;
        s.enabled = true; s.shapeType = type; s.radius = radius; s.angle = angle;
        s.rotation = new Vector3(-90f, 0f, 0f);
    }

    // ── Assets ─────────────────────────────────────────────────────────────

    private static void Save(string name, ParticleSystem root, params System.Action<Transform>[] children)
    {
        root.gameObject.name = "PF_VFX_" + name;
        foreach (var child in children) child(root.transform);
        PrefabUtility.SaveAsPrefabAsset(root.gameObject, Out + root.gameObject.name + ".prefab");
        Object.DestroyImmediate(root.gameObject);
    }

    private static Material Mat(string name, string shader, Texture2D tex, float invFade)
    {
        string path = "Assets/Art/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), path);
        m.shader = Shader.Find(shader);
        m.mainTexture = tex;
        m.SetFloat("_InvFade", invFade);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // White radial texture whose alpha is f(normalised radius); generated so no pack texture is needed.
    private static Texture2D Tex(string name, System.Func<float, float> alphaAt)
    {
        string path = "Assets/Art/Textures/" + name + ".png";
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude / (n / 2f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, r >= 1f ? 0f : Mathf.Clamp01(alphaAt(r))));
            }
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
