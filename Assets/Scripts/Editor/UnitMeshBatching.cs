#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Offline batching of the Polytope body parts (one material, one rig); "_Team" parts and equipment stay separate.</summary>
public static class UnitMeshBatching
{
    private const string MaskShaderPath = "Assets/Art/Resources/Shaders/UnitSilhouetteInert.shader";
    private const string MaskMaterialPath = "Assets/Art/Resources/Units/M_UnitSilhouetteInert.mat";

    [MenuItem("Tools/CSE377/Art/Build Silhouette Masks")]
    public static void BuildSilhouetteMasks()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(MaskShaderPath);
        if (shader == null || !shader.isSupported) throw new InvalidOperationException("Silhouette mask shader is unavailable.");
        var maskMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaskMaterialPath);
        if (maskMaterial == null)
        {
            maskMaterial = new Material(shader);
            AssetDatabase.CreateAsset(maskMaterial, MaskMaterialPath);
        }
        else if (maskMaterial.shader != shader) { maskMaterial.shader = shader; EditorUtility.SetDirty(maskMaterial); }

        foreach (string type in new[] { "Cavalry", "Siege" })
        {
            string prefabPath = "Assets/Art/Resources/Units/PF_UNIT_" + type + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                {
                    var skin = renderer as SkinnedMeshRenderer;
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (skin == null && filter == null) continue;
                    var materials = renderer.sharedMaterials;
                    if (materials.Length < 2 || materials[materials.Length - 1] == maskMaterial) continue;
                    var original = skin != null ? skin.sharedMesh : filter.sharedMesh;
                    if (original == null || original.subMeshCount != materials.Length)
                        throw new InvalidOperationException(type + "/" + renderer.name + " mesh/material slots differ.");
                    var indices = new List<int>();
                    for (int s = 0; s < original.subMeshCount; s++)
                    {
                        if (original.GetTopology(s) != MeshTopology.Triangles)
                            throw new InvalidOperationException(type + "/" + renderer.name + " has a non-triangle submesh.");
                        indices.AddRange(original.GetIndices(s));
                    }
                    var mesh = UnityEngine.Object.Instantiate(original);
                    mesh.name = "PF_UNIT_" + type + "_" + renderer.name + "_Mask";
                    mesh.subMeshCount = original.subMeshCount + 1;
                    mesh.SetIndices(indices, MeshTopology.Triangles, original.subMeshCount);
                    mesh.bounds = original.bounds;
                    string meshPath = "Assets/Art/Resources/Units/" + mesh.name + ".asset";
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                    if (existing == null) AssetDatabase.CreateAsset(mesh, meshPath);
                    else { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
                    if (skin != null) skin.sharedMesh = mesh; else filter.sharedMesh = mesh;
                    renderer.sharedMaterials = materials.Concat(new[] { maskMaterial }).ToArray();
                }
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        VerifySilhouetteMasks();
    }

    [MenuItem("Tools/CSE377/Art/Verify Silhouette Masks")]
    public static void VerifySilhouetteMasks()
    {
        var maskMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaskMaterialPath);
        if (maskMaterial == null) throw new InvalidOperationException("Silhouette mask material is missing.");
        foreach (string type in new[] { "Cavalry", "Siege" })
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Resources/Units/PF_UNIT_" + type + ".prefab");
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                var skin = renderer as SkinnedMeshRenderer;
                var filter = renderer.GetComponent<MeshFilter>();
                if (skin == null && filter == null) continue;
                var materials = renderer.sharedMaterials;
                if (materials.Length < 2) continue;
                if (materials[materials.Length - 1] != maskMaterial)
                    throw new InvalidOperationException(type + "/" + renderer.name + " has no mask material.");
                var mesh = skin != null ? skin.sharedMesh : filter.sharedMesh;
                if (mesh.subMeshCount != materials.Length || mesh.vertexCount == 0)
                    throw new InvalidOperationException(type + "/" + renderer.name + " mask layout differs.");
                var expected = new List<int>();
                for (int s = 0; s < mesh.subMeshCount - 1; s++) expected.AddRange(mesh.GetIndices(s));
                if (!expected.SequenceEqual(mesh.GetIndices(mesh.subMeshCount - 1)))
                    throw new InvalidOperationException(type + "/" + renderer.name + " mask triangles differ.");
            }
        }
        Debug.Log("[UnitMeshBatching] PASS Cavalry/Siege silhouette mask geometry.");
    }

    [MenuItem("Tools/CSE377/Art/Verify Batched Unit Poses")]
    public static void VerifyPrefabs()
    {
        foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Art/Resources/Units" }))
        {
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GUIDToAssetPath(id));
            try
            {
                var merged = root.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(x => x.name == "CombinedBody");
                if (merged == null && root.name == "PF_UNIT_Siege") continue;
                if (merged == null) throw new InvalidOperationException("Missing batched body: " + root.name);
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Polytope Studio/Lowpoly_Characters/Prefabs/Modular_Armors/PT_Lowpoly_Armors_Male_Moduar_Free.prefab");
                var parts = new List<SkinnedMeshRenderer>();
                foreach (var original in source.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var transform = root.GetComponentsInChildren<Transform>().SingleOrDefault(x => x.name == original.name);
                    if (transform == null || transform.GetComponent<SkinnedMeshRenderer>() != null) continue;
                    var restored = transform.gameObject.AddComponent<SkinnedMeshRenderer>();
                    EditorUtility.CopySerialized(original, restored);
                    restored.bones = merged.bones; restored.rootBone = merged.rootBone;
                    parts.Add(restored);
                }
                VerifyPoses(root, root.GetComponentsInChildren<Animator>().Single(x => x.name == "Model"), parts.ToArray(), merged);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Debug.Log("[UnitMeshBatching] PASS all batched prefab vertices across every clip / three phases");
    }

    public static void Combine(GameObject root)
    {
        MergeRepeatedMaterials(root);
        var model = root.GetComponentsInChildren<Animator>().FirstOrDefault(x => x.name == "Model");
        if (model == null) return; // Siege has no skinned body.
        var parts = model.GetComponentsInChildren<SkinnedMeshRenderer>().Where(x => x.transform.parent == model.transform && !x.name.EndsWith("_Team")).ToArray();
        if (parts.Length < 2) return;
        var first = parts[0];
        var bones = first.bones;
        // ponytail: Polytope parts with a different bone list stay separate draws; remap bone weights to merge them.
        if (parts.Any(x => !x.bones.SequenceEqual(bones) || x.sharedMesh.subMeshCount != 1 || x.sharedMaterial != first.sharedMaterial))
        {
            Debug.Log("[UnitMeshBatching] " + root.name + ": parts do not share one rig/material; not merged.");
            return;
        }
        var bindposes = first.sharedMesh.bindposes;
        var combine = new CombineInstance[parts.Length];
        var bounds = new Bounds();
        bool hasBounds = false;
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var mesh = part.sharedMesh;
            var transform = first.worldToLocalMatrix * part.localToWorldMatrix;
            if (mesh.subMeshCount != 1 || part.sharedMaterials.Length != 1 ||
                part.sharedMaterial != first.sharedMaterial || !part.bones.SequenceEqual(bones) || mesh.blendShapeCount != 0)
                throw new InvalidOperationException("Body rig/material is not batch-compatible: " + part.name);
            var poses = mesh.bindposes;
            if (poses.Length != bindposes.Length) throw new InvalidOperationException("Body bindpose count differs.");
            for (int b = 0; b < poses.Length; b++)
            {
                var adjusted = poses[b] * transform.inverse;
                for (int n = 0; n < 16; n++)
                    if (Mathf.Abs(adjusted[n] - bindposes[b][n]) > .0001f)
                        throw new InvalidOperationException("Body bindpose differs: " + part.name);
            }
            combine[i] = new CombineInstance { mesh = mesh, transform = transform };
            for (int corner = 0; corner < 8; corner++)
            {
                var point = transform.MultiplyPoint3x4(part.localBounds.center + Vector3.Scale(part.localBounds.extents,
                    new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                if (!hasBounds) { bounds = new Bounds(point, Vector3.zero); hasBounds = true; }
                else bounds.Encapsulate(point);
            }
        }
        var combinedMesh = new Mesh { name = root.name + "_Body" };
        combinedMesh.CombineMeshes(combine, true, true);
        combinedMesh.bindposes = bindposes;
        combinedMesh.boneWeights = parts.SelectMany(x => x.sharedMesh.boneWeights).ToArray();
        combinedMesh.normals = UnitArtBuilder.SmoothNormals(combinedMesh, 60f);
        var go = new GameObject("CombinedBody");
        go.transform.SetParent(first.transform.parent, false);
        go.transform.localPosition = first.transform.localPosition;
        go.transform.localRotation = first.transform.localRotation;
        go.transform.localScale = first.transform.localScale;
        var merged = go.AddComponent<SkinnedMeshRenderer>();
        EditorUtility.CopySerialized(first, merged);
        merged.sharedMesh = combinedMesh;
        merged.localBounds = bounds;
        try
        {
            VerifyPoses(root, model, parts, merged);
            string path = "Assets/Art/Resources/Units/" + root.name + "_Body.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) AssetDatabase.CreateAsset(combinedMesh, path);
            else { EditorUtility.CopySerialized(combinedMesh, existing); UnityEngine.Object.DestroyImmediate(combinedMesh); merged.sharedMesh = existing; }
            foreach (var part in parts) UnityEngine.Object.DestroyImmediate(part);
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(go);
            if (!AssetDatabase.Contains(combinedMesh)) UnityEngine.Object.DestroyImmediate(combinedMesh);
            throw;
        }
    }

    private static void MergeRepeatedMaterials(GameObject root)
    {
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) continue;
            var materials = renderer.sharedMaterials;
            var unique = materials.Distinct().ToArray();
            if (unique.Length == materials.Length) continue;
            var original = filter.sharedMesh;
            if (original.subMeshCount != materials.Length) throw new InvalidOperationException("Mesh/material slots differ.");
            var mesh = UnityEngine.Object.Instantiate(original);
            mesh.name = root.name + "_" + filter.name + "_Batched";
            mesh.subMeshCount = unique.Length;
            for (int i = 0; i < unique.Length; i++)
            {
                var indices = new List<int>();
                for (int s = 0; s < materials.Length; s++)
                    if (materials[s] == unique[i])
                    {
                        if (original.GetTopology(s) != MeshTopology.Triangles) throw new InvalidOperationException("Only triangle submeshes can merge.");
                        indices.AddRange(original.GetIndices(s));
                    }
                mesh.SetIndices(indices, MeshTopology.Triangles, i);
            }
            mesh.bounds = original.bounds;
            string path = "Assets/Art/Resources/Units/" + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) AssetDatabase.CreateAsset(mesh, path);
            else { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            filter.sharedMesh = mesh; renderer.sharedMaterials = unique;
        }
    }

    // A cloned rig proves the complete skinned vertex result without writing sampled poses into the prefab.
    private static void VerifyPoses(GameObject root, Animator model, SkinnedMeshRenderer[] parts, SkinnedMeshRenderer merged)
    {
        var clone = UnityEngine.Object.Instantiate(root);
        var before = new Mesh(); var after = new Mesh();
        try
        {
            var all = clone.GetComponentsInChildren<SkinnedMeshRenderer>();
            var target = all.Single(x => x.name == merged.name);
            var sources = parts.Select(x => all.Single(y => y.name == x.name)).ToArray();
            var animator = clone.GetComponentsInChildren<Animator>().Single(x => x.name == model.name);
            var clips = model.runtimeAnimatorController != null ? model.runtimeAnimatorController.animationClips.Distinct().ToArray() : new AnimationClip[0];
            foreach (var clip in new AnimationClip[] { null }.Concat(clips))
                foreach (float phase in new[] { 0f, .37f, .83f })
                {
                    if (clip != null) clip.SampleAnimation(animator.gameObject, clip.length * phase);
                    target.BakeMesh(after, true);
                    var actual = after.vertices; int offset = 0;
                    foreach (var source in sources)
                    {
                        source.BakeMesh(before, true);
                        var expected = before.vertices;
                        foreach (var point in expected)
                            if ((source.transform.TransformPoint(point) - target.transform.TransformPoint(actual[offset++])).sqrMagnitude > .000001f)
                                throw new InvalidOperationException("Batched body changes animated vertices: " + root.name + "/" + (clip != null ? clip.name : "bind") + "/" + source.name + " vertex " + (offset - 1) + " expected " + source.transform.TransformPoint(point) + " actual " + target.transform.TransformPoint(actual[offset - 1]));
                    }
                    if (offset != actual.Length) throw new InvalidOperationException("Batched vertex count differs.");
                }
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); UnityEngine.Object.DestroyImmediate(before); UnityEngine.Object.DestroyImmediate(after); }
    }
}
#endif
