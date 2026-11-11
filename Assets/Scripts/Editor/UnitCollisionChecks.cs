using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class UnitCollisionChecks
{
    [MenuItem("NumerForge/Checks/Planar resource avoidance")]
    public static string Run()
    {
        if (EditorApplication.isPlaying || GridManager.Instance != null)
            throw new InvalidOperationException("Run in an empty Edit Mode scene.");
        var push = typeof(Unit).GetMethod("ApplyCollisionAvoidance", BindingFlags.Instance | BindingFlags.NonPublic);
        var worker = new GameObject("PlanarWorkerCheck").AddComponent<WorkerUnit>();
        var node = new GameObject("PlanarResourceCheck").AddComponent<ResourceNode>();
        var box = node.gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(2.2f, 1.8f, 2.2f); box.center = Vector3.up * .9f;
        try
        {
            foreach (var type in new[] { ResourceType.Food, ResourceType.Wood })
                foreach (float height in new[] { -.25f, 0f, .25f })
                    foreach (float offset in new[] { 0f, .3f })
                    {
                        node.resourceType = type;
                        node.transform.position = new Vector3(offset, height, 0);
                        worker.transform.position = Vector3.zero;
                        for (int i = 0; i < 6; i++)
                        {
                            Physics.SyncTransforms();
                            push.Invoke(worker, null);
                            if (Mathf.Abs(worker.transform.position.y) > .00001f)
                                throw new InvalidOperationException($"{type} overlap changed ground height at {height}, {offset}.");
                        }
                        Physics.SyncTransforms();
                        Vector3 gap = worker.transform.position - box.ClosestPoint(worker.transform.position); gap.y = 0f;
                        if (gap.magnitude < GridManager.ObstacleClearance - .001f)
                            throw new InvalidOperationException("The overlap must still clear the obstacle horizontally.");
                    }
        }
        finally { UnityEngine.Object.DestroyImmediate(worker.gameObject); UnityEngine.Object.DestroyImmediate(node.gameObject); }
        return "Food/Wood overlap stays planar across 12 height/offset cases";
    }
}
