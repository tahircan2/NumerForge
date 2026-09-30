#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class EnvironmentPrefabBuilder
{
    [MenuItem("Tools/Build Rich Environment Prefabs")]
    public static void BuildAllPrefabs()
    {
        string resDir = "Assets/Art/_Legacy/Resources/Art/Environment";
        if (!System.IO.Directory.Exists(resDir)) System.IO.Directory.CreateDirectory(resDir);

        // Sources
        var pfTreeGreen = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Tree_Green.prefab");
        var pfTree01 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Tree_01.prefab");
        var pfFir = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/Fir.prefab");
        var pfStump = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Stump_01.prefab");
        var pfFallen = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_FallenTree.prefab");
        var pfMushroom = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Mushroom_01.prefab");

        var pfCrop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Props/SM_CropField.fbx");
        var pfFence = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Props/SM_WoodFence.fbx");
        var pfCrate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Props/SM_WoodCrate.fbx");
        var pfBarrel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Props/SM_Barrel.fbx");

        var pfRock02 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Rock_02.prefab");
        var pfRock04 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Rock_04.prefab");
        var pfRock05 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Rock_05.prefab");
        var pfPebble = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Pebble_01.prefab");

        var pfRune02 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_RuneStone_02.prefab");
        var pfRune03 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_RuneStone_03.prefab");
        var pfRune01 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Rune_01.prefab");
        var pfPlatform = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Platform_02.prefab");

        var propsMat = Resources.Load<Material>("Art/Materials/M_Highlands_Props");
        var goldMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/_Legacy/Materials/M_GoldOre_PBR.mat");
        if (goldMat == null)
        {
            goldMat = new Material(Shader.Find("Standard"));
            goldMat.color = new Color(0.95f, 0.78f, 0.15f);
            goldMat.SetFloat("_Metallic", 0.75f);
            goldMat.SetFloat("_Glossiness", 0.65f);
            AssetDatabase.CreateAsset(goldMat, "Assets/Art/_Legacy/Materials/M_GoldOre_PBR.mat");
        }

        // 1. WOOD CLUSTER (Dense Forest Grove)
        var pfTree02 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Tree_02.prefab");
        GameObject woodRoot = new GameObject("PF_Resource_Wood");
        SpawnChild(pfTree01, woodRoot.transform, Vector3.zero, Quaternion.identity, Vector3.one * 1.25f, null);
        SpawnChild(pfTree02, woodRoot.transform, new Vector3(-1.1f, 0, 0.8f), Quaternion.Euler(0, 42f, 0), Vector3.one * 1.05f, null);
        SpawnChild(pfFir, woodRoot.transform, new Vector3(1.1f, 0, -0.7f), Quaternion.Euler(0, 115f, 0), Vector3.one * 1.15f, null);
        SpawnChild(pfStump, woodRoot.transform, new Vector3(0.9f, 0, 0.9f), Quaternion.Euler(0, 70f, 0), Vector3.one * 0.85f, null);
        SpawnChild(pfFallen, woodRoot.transform, new Vector3(-0.8f, 0, -1.0f), Quaternion.Euler(0, 35f, 0), Vector3.one * 0.75f, null);
        SpawnChild(pfMushroom, woodRoot.transform, new Vector3(0.5f, 0, 1.3f), Quaternion.identity, Vector3.one * 0.8f, null);
        PrefabUtility.SaveAsPrefabAsset(woodRoot, $"{resDir}/PF_Resource_Wood.prefab");
        Object.DestroyImmediate(woodRoot);

        // 2. FOOD CLUSTER (Authentic Medieval Farmland - Perfectly Horizontal Plots)
        GameObject foodRoot = new GameObject("PF_Resource_Food");
        // SM_CropField rotated 90 on X so it lies flat on the ground with stalks growing up (3 plots packed with no gaps)
        SpawnChild(pfCrop, foodRoot.transform, new Vector3(-1.4f, 0.25f, 0), Quaternion.Euler(90f, 0f, 0f), Vector3.one, propsMat);
        SpawnChild(pfCrop, foodRoot.transform, new Vector3(0.0f, 0.25f, 0), Quaternion.Euler(90f, 0f, 0f), Vector3.one, propsMat);
        SpawnChild(pfCrop, foodRoot.transform, new Vector3(1.4f, 0.25f, 0), Quaternion.Euler(90f, 0f, 0f), Vector3.one, propsMat);
        // SM_WoodFence rotated 90 on X so fence posts stand upright
        SpawnChild(pfFence, foodRoot.transform, new Vector3(0, 0, 2.3f), Quaternion.Euler(90f, 0f, 0f), new Vector3(1.3f, 1f, 1f), propsMat);
        SpawnChild(pfFence, foodRoot.transform, new Vector3(0, 0, -2.3f), Quaternion.Euler(90f, 0f, 0f), new Vector3(1.3f, 1f, 1f), propsMat);
        SpawnChild(pfFence, foodRoot.transform, new Vector3(-3.0f, 0, 0), Quaternion.Euler(90f, 90f, 0f), Vector3.one, propsMat);
        SpawnChild(pfCrate, foodRoot.transform, new Vector3(2.6f, 0, -1.6f), Quaternion.Euler(90f, 25f, 0f), Vector3.one * 0.9f, propsMat);
        SpawnChild(pfBarrel, foodRoot.transform, new Vector3(2.3f, 0, -2.1f), Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.9f, propsMat);
        PrefabUtility.SaveAsPrefabAsset(foodRoot, $"{resDir}/PF_Resource_Food.prefab");
        Object.DestroyImmediate(foodRoot);

        // 3. GOLD CLUSTER (Rich Mineral Quarry)
        GameObject goldRoot = new GameObject("PF_Resource_Gold");
        SpawnChild(pfRock02, goldRoot.transform, Vector3.zero, Quaternion.identity, Vector3.one * 1.35f, goldMat);
        SpawnChild(pfRock04, goldRoot.transform, new Vector3(1.2f, 0, 0.6f), Quaternion.Euler(0, 65f, 0), Vector3.one * 0.95f, goldMat);
        SpawnChild(pfRock05, goldRoot.transform, new Vector3(-1.0f, 0, -0.7f), Quaternion.Euler(0, 140f, 0), Vector3.one * 1.05f, goldMat);
        SpawnChild(pfPebble, goldRoot.transform, new Vector3(0.5f, 0, -1.3f), Quaternion.identity, Vector3.one * 0.7f, goldMat);
        SpawnChild(pfPebble, goldRoot.transform, new Vector3(-1.3f, 0, 0.8f), Quaternion.Euler(0, 85f, 0), Vector3.one * 0.6f, goldMat);
        PrefabUtility.SaveAsPrefabAsset(goldRoot, $"{resDir}/PF_Resource_Gold.prefab");
        Object.DestroyImmediate(goldRoot);

        // 4. OBELISK SANCTUARY
        GameObject obeliskRoot = new GameObject("PF_Obelisk");
        SpawnChild(pfPlatform, obeliskRoot.transform, new Vector3(0, -0.05f, 0), Quaternion.identity, new Vector3(1.4f, 0.4f, 1.4f), null);
        SpawnChild(pfRune02, obeliskRoot.transform, Vector3.zero, Quaternion.identity, Vector3.one * 1.6f, null);
        SpawnChild(pfRune03, obeliskRoot.transform, new Vector3(1.8f, 0, 0.7f), Quaternion.Euler(0, 45f, 0), Vector3.one * 1.1f, null);
        SpawnChild(pfRune01, obeliskRoot.transform, new Vector3(-1.8f, 0, -0.7f), Quaternion.Euler(0, 225f, 0), Vector3.one * 1.1f, null);
        PrefabUtility.SaveAsPrefabAsset(obeliskRoot, $"{resDir}/PF_Obelisk.prefab");
        Object.DestroyImmediate(obeliskRoot);

        // 5. DETAIL PREFABS (Flowers, Bushes, Pebbles, 3D Grass, Encampment Props)
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Flower_01.prefab"), $"{resDir}/PF_Detail_Flower_01.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Flower_02.prefab"), $"{resDir}/PF_Detail_Flower_02.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Bush.prefab"), $"{resDir}/PF_Detail_Bush.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Bush_01.prefab"), $"{resDir}/PF_Detail_Bush_01.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Pebble_01.prefab"), $"{resDir}/PF_Detail_Pebble.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Rock_01.prefab"), $"{resDir}/PF_Detail_RockSmall.prefab", null, Quaternion.identity);
        
        // 3D Lush Multi-blade Grass Prefabs (LowPolyForest)
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Grass_01.prefab"), $"{resDir}/PF_Detail_Grass_01.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Grass_02.prefab"), $"{resDir}/PF_Detail_Grass_02.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Grass_03.prefab"), $"{resDir}/PF_Detail_Grass_03.prefab", null, Quaternion.identity);
        BuildSingleDetail(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/LowPolyForest/Prefabs/SM_Grass_04.prefab"), $"{resDir}/PF_Detail_Grass_04.prefab", null, Quaternion.identity);

        // Highlands Props with upright rotation
        BuildSingleDetail(pfBarrel, $"{resDir}/PF_Detail_Barrel.prefab", propsMat, Quaternion.Euler(90f, 0f, 0f));
        BuildSingleDetail(pfCrate, $"{resDir}/PF_Detail_Crate.prefab", propsMat, Quaternion.Euler(90f, 0f, 0f));
        BuildSingleDetail(pfFence, $"{resDir}/PF_Detail_Fence.prefab", propsMat, Quaternion.Euler(90f, 0f, 0f));

        AssetDatabase.SaveAssets();
        Debug.Log("<color=#00FFAA>[EnvironmentPrefabBuilder]</color> Successfully built Wood, Food, Gold, Obelisk, and Detail prefabs!");
    }

    private static void BuildSingleDetail(GameObject source, string targetPath, Material matOverride, Quaternion defaultRot)
    {
        if (source == null) return;
        GameObject instance = Object.Instantiate(source);
        instance.name = System.IO.Path.GetFileNameWithoutExtension(targetPath);

        // Remove any UCX or Collision child hulls
        for (int i = instance.transform.childCount - 1; i >= 0; i--)
        {
            var ch = instance.transform.GetChild(i);
            if (ch.name.Contains("UCX") || ch.name.Contains("Collision"))
            {
                Object.DestroyImmediate(ch.gameObject);
            }
        }

        foreach (var c in instance.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

        if (defaultRot != Quaternion.identity)
        {
            // If the FBX needs upright rotation, rotate child meshes
            for (int i = 0; i < instance.transform.childCount; i++)
            {
                var ch = instance.transform.GetChild(i);
                ch.localRotation = defaultRot * ch.localRotation;
            }
            // If root has renderer directly
            if (instance.GetComponent<Renderer>() != null)
            {
                var wrapper = new GameObject(instance.name);
                instance.transform.SetParent(wrapper.transform, false);
                instance.transform.localRotation = defaultRot;
                instance = wrapper;
            }
        }

        // If building PF_Detail_Fence, add the right-hand post leg so both ends have ground-touching posts!
        if (targetPath.Contains("PF_Detail_Fence"))
        {
            GameObject rightPost = Object.Instantiate(source, instance.transform);
            rightPost.name = "RightPostLeg";
            rightPost.transform.localPosition = new Vector3(2.13f, 0f, 0f);
            rightPost.transform.localRotation = defaultRot * Quaternion.Euler(0f, 180f, 0f);
            foreach (var c in rightPost.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            for (int i = rightPost.transform.childCount - 1; i >= 0; i--)
            {
                var ch = rightPost.transform.GetChild(i);
                if (ch.name.Contains("UCX") || ch.name.Contains("Collision")) Object.DestroyImmediate(ch.gameObject);
            }
        }

        // Scale Highlands FBX child meshes down by 0.01f to convert raw cm units to 1:1 meters
        if (instance.transform.localScale.x > 10f)
        {
            instance.transform.localScale = instance.transform.localScale * 0.01f;
        }
        foreach (Transform ch in instance.transform)
        {
            if (ch.localScale.x > 10f)
            {
                ch.localScale = ch.localScale * 0.01f;
            }
        }

        if (matOverride != null)
        {
            foreach (var r in instance.GetComponentsInChildren<Renderer>()) r.sharedMaterial = matOverride;
        }
        PrefabUtility.SaveAsPrefabAsset(instance, targetPath);
        Object.DestroyImmediate(instance);
    }

    private static void SpawnChild(GameObject sourcePrefab, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material matOverride)
    {
        if (sourcePrefab == null) return;
        GameObject child = Object.Instantiate(sourcePrefab, parent);
        child.transform.localPosition = localPos;
        child.transform.localRotation = localRot;

        Vector3 baseScale = sourcePrefab.transform.localScale;
        if (baseScale.x > 10f)
        {
            baseScale *= 0.01f;
        }
        child.transform.localScale = Vector3.Scale(baseScale, localScale);

        // Strip child colliders and UCX hulls so authoritative A* grid is completely clean
        foreach (var c in child.GetComponentsInChildren<Collider>())
        {
            Object.DestroyImmediate(c);
        }
        for (int i = child.transform.childCount - 1; i >= 0; i--)
        {
            var ch = child.transform.GetChild(i);
            if (ch.name.Contains("UCX") || ch.name.Contains("Collision"))
            {
                Object.DestroyImmediate(ch.gameObject);
            }
        }

        if (matOverride != null)
        {
            foreach (var r in child.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = matOverride;
            }
        }
    }
}
#endif
