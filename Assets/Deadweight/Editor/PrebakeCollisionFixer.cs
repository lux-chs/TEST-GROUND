#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Enables pre-baked collision data on all Mesh assets and ModelImporters referenced by
/// MeshCollider components in prefabs and build scenes, resolving the Unity 6 build warning:
/// "Pre-baked collision is disabled on N mesh(es) referenced by Mesh Collider components".
/// </summary>
public static class PrebakeCollisionFixer
{
    private struct CollisionNeeds
    {
        public bool NeedsTriangle;
        public bool NeedsConvex;
    }

    [MenuItem("Tools/Deadweight/9. Enable Pre-baked Collision on Used Meshes")]
    public static void EnablePrebakedCollisionOnUsedMeshes()
    {
        var meshNeeds = new Dictionary<Mesh, CollisionNeeds>();
        var modelPathsNeedingTriangle = new HashSet<string>();

        // 1. Scan all prefabs in Assets/
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        for (int i = 0; i < prefabGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            CollectFromGameObject(prefab, meshNeeds);
        }

        // 2. Scan currently open scenes
        var alreadyOpenPaths = new HashSet<string>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            alreadyOpenPaths.Add(scene.path);
            CollectFromScene(scene, meshNeeds);
        }

        // 3. Scan enabled build scenes not currently open
        foreach (var buildScene in EditorBuildSettings.scenes)
        {
            if (!buildScene.enabled || string.IsNullOrEmpty(buildScene.path)) continue;
            if (alreadyOpenPaths.Contains(buildScene.path)) continue;
            if (!System.IO.File.Exists(buildScene.path)) continue;

            Scene opened = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Additive);
            CollectFromScene(opened, meshNeeds);
            EditorSceneManager.CloseScene(opened, true);
        }

        // 4. Also catch any ModelImporter with Generate Colliders (addColliders) enabled
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets" });
        for (int i = 0; i < modelGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
            if (AssetImporter.GetAtPath(path) is ModelImporter mi && mi.addCollider)
            {
                modelPathsNeedingTriangle.Add(path);
            }
        }

        // Aggregate per-ModelImporter requirements
        var importerNeeds = new Dictionary<string, CollisionNeeds>();
        var standaloneMeshesToSave = new List<Mesh>();

        foreach (string path in modelPathsNeedingTriangle)
        {
            importerNeeds[path] = new CollisionNeeds { NeedsTriangle = true };
        }

        foreach (var kvp in meshNeeds)
        {
            Mesh mesh = kvp.Key;
            CollisionNeeds needs = kvp.Value;
            if (mesh == null) continue;

            string assetPath = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/")) continue;

            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            if (importer is ModelImporter)
            {
                importerNeeds.TryGetValue(assetPath, out CollisionNeeds existing);
                existing.NeedsTriangle |= needs.NeedsTriangle;
                existing.NeedsConvex |= needs.NeedsConvex;
                importerNeeds[assetPath] = existing;
            }
            else
            {
                bool changed = false;
                if (needs.NeedsTriangle && !mesh.HasPreBakeCollisionMesh(false))
                {
                    mesh.SetPreBakeCollisionMesh(false, true);
                    changed = true;
                }
                if (needs.NeedsConvex && !mesh.HasPreBakeCollisionMesh(true))
                {
                    mesh.SetPreBakeCollisionMesh(true, true);
                    changed = true;
                }
                if (changed)
                {
                    EditorUtility.SetDirty(mesh);
                    standaloneMeshesToSave.Add(mesh);
                }
            }
        }

        // Apply to ModelImporters
        var importersToReimport = new List<ModelImporter>();
        foreach (var kvp in importerNeeds)
        {
            if (AssetImporter.GetAtPath(kvp.Key) is not ModelImporter mi) continue;

            CollisionNeeds needs = kvp.Value;
            bool changed = false;

            if (needs.NeedsTriangle && !mi.HasPreBakeCollisionMesh(false))
            {
                mi.SetPreBakeCollisionMesh(false, true);
                changed = true;
            }
            if (needs.NeedsConvex && !mi.HasPreBakeCollisionMesh(true))
            {
                mi.SetPreBakeCollisionMesh(true, true);
                changed = true;
            }

            if (changed)
            {
                importersToReimport.Add(mi);
            }
        }

        if (importersToReimport.Count > 0)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < importersToReimport.Count; i++)
                {
                    importersToReimport[i].SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        if (standaloneMeshesToSave.Count > 0 || importersToReimport.Count > 0)
        {
            AssetDatabase.SaveAssets();
        }

        Debug.Log($"[PrebakeCollisionFixer] Done. Updated {importersToReimport.Count} ModelImporter(s) and {standaloneMeshesToSave.Count} standalone Mesh asset(s).");
    }

    private static void CollectFromScene(Scene scene, Dictionary<Mesh, CollisionNeeds> meshNeeds)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            CollectFromGameObject(root, meshNeeds);
        }
    }

    private static void CollectFromGameObject(GameObject root, Dictionary<Mesh, CollisionNeeds> meshNeeds)
    {
        MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            MeshCollider col = colliders[i];
            if (col == null || col.sharedMesh == null) continue;

            meshNeeds.TryGetValue(col.sharedMesh, out CollisionNeeds needs);
            if (col.convex)
                needs.NeedsConvex = true;
            else
                needs.NeedsTriangle = true;

            meshNeeds[col.sharedMesh] = needs;
        }
    }
}
#endif
