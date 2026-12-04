#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Exports runtime-loadable prefabs from Assets/Low Poly Environment Starter Kit/Prefabs/Standard/
/// into Assets/Resources/Deadweight/Environment/ so LowPolyEnvironmentBuilder can instantiate them
/// reliably in both Play Mode and standalone builds (not just the Unity Editor).
/// </summary>
[InitializeOnLoad]
public static class LowPolyEnvironmentAssetImporter
{
    public const string StarterKitStandardRoot = "Assets/Low Poly Environment Starter Kit/Prefabs/Standard";
    public const string ResourcesRoot = "Assets/Resources/Deadweight/Environment";

    public static readonly (string resourceName, string sourceRelativePath)[] PrefabManifest =
    {
        // Water
        ("Water", "Other/Water.prefab"),

        // Terrains
        ("Field", "Terrains/Field.prefab"),
        ("Forest", "Terrains/Forest.prefab"),
        ("Mountain_1", "Terrains/Mountain 1.prefab"),
        ("Mountain_2", "Terrains/Mountain 2.prefab"),
        ("Mountain_3", "Terrains/Mountain 3.prefab"),

        // Trees & Pines
        ("Pine_1", "Trees/Pine 1.prefab"),
        ("Pine_2", "Trees/Pine 2.prefab"),
        ("Pine_3", "Trees/Pine 3.prefab"),
        ("Pine_4", "Trees/Pine 4.prefab"),
        ("Tree_1", "Trees/Tree 1.prefab"),
        ("Tree_2", "Trees/Tree 2.prefab"),
        ("Tree_3", "Trees/Tree 3.prefab"),

        // Rocks
        ("Rock_1", "Rocks/Rock 1.prefab"),
        ("Rock_2", "Rocks/Rock 2.prefab"),
        ("Rock_4", "Rocks/Rock 4.prefab"),
        ("Rock_6", "Rocks/Rock 6.prefab"),
        ("Rock_8", "Rocks/Rock 8.prefab"),
        ("Rock_Arc", "Rocks/Rock Arc.prefab"),
        ("Rock_Pile_1", "Rocks/Rock Pile 1.prefab"),
        ("Rock_Pile_2", "Rocks/Rock Pile 2.prefab"),
        ("Rock_Pile_3", "Rocks/Rock Pile 3.prefab"),

        // Foliage
        ("Bush_1", "Other/Bush 1.prefab"),
        ("Bush_2", "Other/Bush 2.prefab"),
        ("Bush_3", "Other/Bush 3.prefab"),
        ("Grass_1", "Other/Grass 1.prefab"),
        ("Grass_2", "Other/Grass 2.prefab"),
        ("Grass_3", "Other/Grass 3.prefab"),
    };

    static LowPolyEnvironmentAssetImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!AssetDatabase.IsValidFolder(StarterKitStandardRoot)) return;

            if (!File.Exists($"{ResourcesRoot}/Water.prefab") ||
                !File.Exists($"{ResourcesRoot}/Field.prefab") ||
                !File.Exists($"{ResourcesRoot}/Mountain_1.prefab"))
            {
                EnsureAssetsPrepared(forceRebuild: false);
            }
        };
    }

    [MenuItem("Tools/Deadweight/11. Prepare Low Poly Environment Assets")]
    public static void PrepareAssetsMenu()
    {
        EnsureAssetsPrepared(forceRebuild: true);
    }

    public static void EnsureAssetsPrepared(bool forceRebuild = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!AssetDatabase.IsValidFolder(StarterKitStandardRoot))
        {
            Debug.LogWarning($"[LowPolyEnvironmentAssetImporter] Starter kit folder not found at '{StarterKitStandardRoot}'.");
            return;
        }

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Environment");

        int exportedCount = 0;
        foreach (var entry in PrefabManifest)
        {
            string sourcePath = $"{StarterKitStandardRoot}/{entry.sourceRelativePath}";
            string targetPath = $"{ResourcesRoot}/{entry.resourceName}.prefab";

            if (!forceRebuild && File.Exists(targetPath))
            {
                continue;
            }

            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (sourcePrefab == null)
            {
                Debug.LogWarning($"[LowPolyEnvironmentAssetImporter] Missing source prefab: {sourcePath}");
                continue;
            }

            GameObject tempInstance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            if (tempInstance == null) continue;

            try
            {
                // Strip empty MeshColliders (m_Mesh == null) that the starter kit prefabs ship with on their roots
                foreach (MeshCollider mc in tempInstance.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mc != null && mc.sharedMesh == null)
                    {
                        Object.DestroyImmediate(mc);
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(tempInstance, targetPath);
                exportedCount++;
            }
            finally
            {
                Object.DestroyImmediate(tempInstance);
            }
        }

        if (exportedCount > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[LowPolyEnvironmentAssetImporter] Exported {exportedCount} Low Poly Environment prefab(s) to {ResourcesRoot}.");
        }
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = $"{parent}/{folderName}";
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
#endif
