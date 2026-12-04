#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Repairs missing scripts and scene-embedded runtime MonoScript references (such as
/// UISliderDirectControl, BasementStairwellCutoutData, and LowPolyWaterBob before they were
/// moved into matching .cs files) which otherwise corrupt level0 in Unity 6 player builds
/// ("The file '.../level0' is corrupted! [Position out of bounds!]").
///
/// Runs automatically:
/// - Once on Editor load / script recompile (cleaning and saving the open scene)
/// - Automatically during every Player Build via IProcessSceneWithReport
/// - Manually via Tools/Deadweight/14. Repair Broken Scene & Prefab Scripts (Fix Build Crash)
/// </summary>
[InitializeOnLoad]
public class BuildSceneScriptRepair : IProcessSceneWithReport
{
    public int callbackOrder => -100;

    static BuildSceneScriptRepair()
    {
        EditorApplication.delayCall += AutoRepairOpenSceneOnce;
    }

    private static void AutoRepairOpenSceneOnce()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
            return;

        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || !active.isLoaded) return;

        int fixedCount = RepairScene(active, isDuringBuild: false);
        if (fixedCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(active);
            if (!string.IsNullOrEmpty(active.path))
            {
                EditorSceneManager.SaveScene(active);
                Debug.Log($"[BuildSceneScriptRepair] Auto-repaired {fixedCount} broken script reference(s) and saved '{active.path}'.");
            }
        }
    }

    [MenuItem("Tools/Deadweight/14. Repair Broken Scene & Prefab Scripts (Fix Build Crash)")]
    public static void RepairAllMenu()
    {
        Selection.objects = Array.Empty<UnityEngine.Object>();
        int sceneFixes = 0;

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (!s.IsValid() || !s.isLoaded) continue;
            int count = RepairScene(s, isDuringBuild: false);
            if (count > 0)
            {
                EditorSceneManager.MarkSceneDirty(s);
                if (!string.IsNullOrEmpty(s.path)) EditorSceneManager.SaveScene(s);
                sceneFixes += count;
            }
        }

        int prefabFixes = RepairPrefabsInFolder("Assets/Deadweight");
        if (prefabFixes > 0) AssetDatabase.SaveAssets();

        Debug.Log($"[BuildSceneScriptRepair] Done. Repaired {sceneFixes} scene component(s) and {prefabFixes} prefab component(s).");
    }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null) return; // Only run during actual player builds, not Play Mode enter
        int fixedCount = RepairScene(scene, isDuringBuild: true);
        if (fixedCount > 0)
        {
            Debug.Log($"[BuildSceneScriptRepair] Build safeguard repaired {fixedCount} broken/missing script component(s) in '{scene.name}' before writing level data.");
        }
    }

    private static int RepairScene(Scene scene, bool isDuringBuild)
    {
        int totalFixes = 0;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int r = 0; r < roots.Length; r++)
        {
            if (roots[r] == null) continue;
            totalFixes += RepairHierarchy(roots[r], scene.name, isDuringBuild);
        }
        return totalFixes;
    }

    private static int RepairPrefabsInFolder(string folder)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return 0;

        int totalFixes = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(path);
            if (prefabRoot == null) continue;
            try
            {
                int count = RepairHierarchy(prefabRoot, path, isDuringBuild: false);
                if (count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, path);
                    totalFixes += count;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }
        return totalFixes;
    }

    private static int RepairHierarchy(GameObject root, string contextName, bool isDuringBuild)
    {
        int fixes = 0;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            GameObject go = t.gameObject;

            // 1. Remove any null / Missing (Mono Script) components
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (missing > 0)
            {
                int removed = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                fixes += removed;
                Debug.Log($"[BuildSceneScriptRepair] Removed {removed} missing script(s) on '{GetPath(t)}' in '{contextName}'.");
            }

            // 2. Detect scene-embedded runtime-only MonoScripts in Assembly-CSharp (no valid .cs asset path)
            //    and replace them with clean components bound to their real matching .cs MonoScript asset.
            MonoBehaviour[] behaviours = go.GetComponents<MonoBehaviour>();
            var brokenList = new List<MonoBehaviour>();
            for (int b = 0; b < behaviours.Length; b++)
            {
                MonoBehaviour mb = behaviours[b];
                if (mb == null) continue;

                Type type = mb.GetType();
                string asmName = type.Assembly.GetName().Name;
                if (asmName != "Assembly-CSharp" && asmName != "Assembly-CSharp-firstpass") continue;

                MonoScript ms = MonoScript.FromMonoBehaviour(mb);
                string scriptPath = ms != null ? AssetDatabase.GetAssetPath(ms) : string.Empty;
                if (string.IsNullOrEmpty(scriptPath))
                {
                    brokenList.Add(mb);
                }
            }

            for (int b = 0; b < brokenList.Count; b++)
            {
                MonoBehaviour broken = brokenList[b];
                if (broken == null) continue;

                Type type = broken.GetType();
                string json = string.Empty;
                try { json = EditorJsonUtility.ToJson(broken); } catch { /* ignore */ }

                UnityEngine.Object.DestroyImmediate(broken);
                fixes++;

                Component fresh = go.AddComponent(type);
                MonoBehaviour freshMb = fresh as MonoBehaviour;
                MonoScript freshMs = freshMb != null ? MonoScript.FromMonoBehaviour(freshMb) : null;
                string freshPath = freshMs != null ? AssetDatabase.GetAssetPath(freshMs) : string.Empty;

                if (freshMb != null && !string.IsNullOrEmpty(freshPath))
                {
                    if (!string.IsNullOrEmpty(json))
                    {
                        try { EditorJsonUtility.FromJsonOverwrite(json, freshMb); } catch { /* ignore */ }
                    }
                    Debug.Log($"[BuildSceneScriptRepair] Re-bound '{type.Name}' on '{GetPath(t)}' to valid script asset '{freshPath}'.");
                }
                else
                {
                    // Still has no valid .cs file matching its class name -> strip during build so level0 never corrupts
                    if (fresh != null) UnityEngine.Object.DestroyImmediate(fresh);
                    Debug.LogWarning($"[BuildSceneScriptRepair] Removed '{type.Name}' from '{GetPath(t)}' because it has no matching .cs MonoScript asset (isDuringBuild={isDuringBuild}).");
                }
            }
        }

        return fixes;
    }

    private static string GetPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}
#endif
