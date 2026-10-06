#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

public static class GrassPreparationChecks
{
    [StructLayout(LayoutKind.Sequential)] private struct Blade { public Vector3 pos; public float yaw, scale; public Vector3 color; }
    [StructLayout(LayoutKind.Sequential)] private struct Prepared { public Vector4 posScale, rotationBend, tint; }

    public static void Run()
    {
        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Scripts/Editor/GrassReference.compute");
        if (shader == null) throw new Exception("Grass compute shader missing.");
        var savedRandom = UnityEngine.Random.state;
        var fixture = new GameObject("GrassCacheCheck").AddComponent<GrassRenderer>();
        var cached = new Dictionary<Vector3, object>();
        var blades = new Blade[67];
        try
        {
            UnityEngine.Random.InitState(17);
            for (int i = 0; i < blades.Length; i++)
            {
                var state = UnityEngine.Random.state;
                blades[i] = new Blade { pos = new Vector3(i * .125f, i % 3 * 18f, -i * .25f),
                    yaw = UnityEngine.Random.value * Mathf.PI * 2, scale = UnityEngine.Random.Range(.75f, 1.5f), color = new Vector3(.2f, .7f, .1f) };
                var after = UnityEngine.Random.state;
                UnityEngine.Random.state = state;
                fixture.Add(blades[i].pos, new Color(.2f, .7f, .1f));
                if (!UnityEngine.Random.state.Equals(after)) throw new Exception("Grass caching changed cosmetic RNG consumption.");
            }
            var building = (IDictionary)typeof(GrassRenderer).GetField("building", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture);
            foreach (IList list in building.Values)
                foreach (var blade in list) cached.Add((Vector3)blade.GetType().GetField("pos").GetValue(blade), blade);
            var meshes = (Mesh[])typeof(GrassRenderer).GetField("meshes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture);
            var counts = (int[])typeof(GrassRenderer).GetField("LodBlades", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            for (int i = 0; i < meshes.Length; i++) meshes[i] = (Mesh)typeof(GrassRenderer).GetMethod("MakeTuftMesh", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { counts[i], i > 0 });
            fixture.Finish();
            foreach (var chunk in (IList)typeof(GrassRenderer).GetField("chunks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture))
            {
                Bounds bounds = (Bounds)chunk.GetType().GetField("bounds").GetValue(chunk);
                foreach (var blade in (Array)chunk.GetType().GetField("blades").GetValue(chunk))
                {
                    Vector3 pos = (Vector3)blade.GetType().GetField("pos").GetValue(blade);
                    if (!bounds.Contains(pos + Vector3.one * .7f) || !bounds.Contains(pos - Vector3.one * .7f))
                        throw new Exception("Grass chunk clips its terrain height or maximum tuft/wind extent.");
                }
            }
        }
        finally
        {
            UnityEngine.Random.state = savedRandom;
            var meshes = (Mesh[])typeof(GrassRenderer).GetField("meshes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fixture);
            for (int i = 0; i < meshes.Length; i++) { if (meshes[i] != null) UnityEngine.Object.DestroyImmediate(meshes[i]); meshes[i] = null; }
            UnityEngine.Object.DestroyImmediate(fixture.gameObject);
        }
        if (Marshal.SizeOf(typeof(GrassRenderer).GetNestedType("Blade", BindingFlags.NonPublic)) != 40)
            throw new Exception("Grass C#/shader buffer strides diverged.");
        using (var input = new ComputeBuffer(blades.Length, 32))
        using (var output = new ComputeBuffer(blades.Length, 48))
        {
            input.SetData(blades);
            shader.SetBuffer(0, "_Blades", input); shader.SetBuffer(0, "_Prepared", output);
            shader.SetInt("_Count", 65);
            shader.SetFloat("_Sway", .26f); shader.SetFloat("_FadeEnd", 75); shader.SetFloat("_FadeLen", 45);
            Vector4 wind = new Vector4(.6f, .8f, 0, 0);
            shader.SetVector("_WindDir", wind);
            foreach (float strength in new[] { 0f, .35f, 1f })
                foreach (float phase in new[] { 0f, 2.5f, 40f })
                    foreach (float distance in new[] { 0f, 45f, 90f })
                    {
                        var values = new Prepared[67]; output.SetData(values);
                        Vector3 camera = new Vector3(0, 20, -distance);
                        shader.SetVector("_CameraPosition", camera);
                        shader.SetFloat("_WindStrength", strength); shader.SetFloat("_NfWindPhase", phase);
                        shader.Dispatch(0, 2, 1, 1); output.GetData(values);
                        for (int i = 0; i < 65; i++)
                        {
                            var b = blades[i]; float t = phase * 2.4f;
                            var data = cached[b.pos]; var type = data.GetType();
                            var rotation = (Vector2)type.GetField("rotation").GetValue(data);
                            var tint = (Vector3)type.GetField("color").GetValue(data);
                            float cachedHash = (float)type.GetField("hash").GetValue(data);
                            if (Mathf.Abs(rotation.x - values[i].rotationBend.x) > .001f || Mathf.Abs(rotation.y - values[i].rotationBend.y) > .001f ||
                                (tint - new Vector3(values[i].tint.x, values[i].tint.y, values[i].tint.z)).sqrMagnitude > .00001f ||
                                (float)type.GetField("scale").GetValue(data) != b.scale)
                                throw new Exception("Cached grass differs from original GPU yaw/tint/scale.");
                            float hash = Mathf.Repeat(b.yaw * 12.9898f + b.pos.x * 78.233f + b.pos.z * 37.719f, 1);
                            float vis = Mathf.Clamp01((75 - Vector3.Distance(camera, b.pos)) / 45 * 2 - hash);
                            if (Mathf.Abs(Mathf.Clamp01(vis * 4) - Mathf.Clamp01(Mathf.Clamp01((75 - Vector3.Distance(camera, b.pos)) / 45 * 2 - cachedHash) * 4)) > .001f)
                                throw new Exception("Cached grass changes the distance fade.");
                            float along = b.pos.x * wind.x + b.pos.z * wind.y;
                            float roll = Mathf.Sin(along * .28f - t * .55f) * .5f + .5f;
                            float flutter = Mathf.Sin(t * 1.3f + b.pos.x * .9f + b.pos.z * .7f) * .5f + .5f;
                            var expected = new Prepared {
                                posScale = new Vector4(b.pos.x, b.pos.y, b.pos.z, b.scale * Mathf.Clamp01(vis * 4)),
                                rotationBend = new Vector4(Mathf.Sin(b.yaw), Mathf.Cos(b.yaw), .26f * b.scale * strength / (1 + strength) * 1.6f * (.3f + .7f * roll) * (.8f + .2f * flutter), Mathf.Sin(t * .9f + along * .5f) * .25f),
                                tint = new Vector4(b.color.x, b.color.y, b.color.z, 0) * (.8f + .4f * hash) };
                            if ((expected.posScale - values[i].posScale).sqrMagnitude > .00001f ||
                                (expected.rotationBend - values[i].rotationBend).sqrMagnitude > .00001f ||
                                (expected.tint - values[i].tint).sqrMagnitude > .00001f)
                                throw new Exception("Grass GPU preparation diverged from original wind/fade at instance " + i);
                        }
                        if (values[65].posScale != Vector4.zero || values[66].rotationBend != Vector4.zero)
                            throw new Exception("Grass preparation exceeded the drawn prefix.");
                    }
        }

        Debug.Log("[GrassPreparationChecks] PASS cached fields vs original GPU / RNG / stride / terrain bounds");
    }

}
#endif
