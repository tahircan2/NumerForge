#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Offline batching of the KayKit body's identical material/rig; team cape and equipment stay separate.</summary>
public static class UnitMeshBatching
{
    [MenuItem("Tools/CSE377/Art/Verify Batched Unit Poses")]
    public static void VerifyPrefabs()
    {
        foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Art/Resources/Units" }))
        {
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GUIDToAssetPath(id));
            try
            {
                var merged = root.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(x => x.name == "CombinedBody");
                if (merged == null) continue;
                string character = merged.sharedMaterial.name.Split('_').Last();
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Source/KayKit_Adventurers/Characters/" + character + ".fbx");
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
        var spear = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Resources/Units/PF_UNIT_Spearman.prefab")
            .GetComponentsInChildren<MeshFilter>().Single(x => x.name == "Spear");
        var sourceSpear = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Source/Quaternius_MedievalWeapons/Spear.fbx")
            .GetComponentInChildren<MeshFilter>().sharedMesh;
        var mesh = spear.sharedMesh;
        if (mesh.subMeshCount != 2 || spear.GetComponent<MeshRenderer>().sharedMaterials.Select(x => x.name).Distinct().Count() != 2 ||
            !mesh.vertices.SequenceEqual(sourceSpear.vertices) || !mesh.normals.SequenceEqual(sourceSpear.normals) || !mesh.uv.SequenceEqual(sourceSpear.uv) ||
            !mesh.GetIndices(0).SequenceEqual(sourceSpear.GetIndices(0).Concat(sourceSpear.GetIndices(1))) ||
            !mesh.GetIndices(1).SequenceEqual(sourceSpear.GetIndices(2).Concat(sourceSpear.GetIndices(3))))
            throw new Exception("Spear material merge changed geometry/UVs or retained duplicate material draws.");
        Debug.Log("[UnitMeshBatching] PASS all batched prefab vertices across every clip / three phases");
    }

    public static void Combine(GameObject root)
    {
        MergeRepeatedMaterials(root);
        var model = root.GetComponentsInChildren<Animator>().FirstOrDefault(x => x.name == "Model");
        if (model == null) return; // Siege has no skinned body.
        var parts = model.GetComponentsInChildren<SkinnedMeshRenderer>().Where(x => !x.name.EndsWith("_Team")).ToArray();
        if (parts.Length < 2) return;
        var first = parts[0];
        var bones = first.bones;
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
