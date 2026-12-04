#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Keeps the Build Settings Scene List clean by removing the deleted 3rdPerson+Fly demo scene
/// (and any other missing scene entries) and ensuring Assets/just.unity is enabled as the build scene.
/// </summary>
[InitializeOnLoad]
public static class BuildSceneCleaner
{
    private const string MainScenePath = "Assets/just.unity";
    private const string RemovedDemoScenePath = "Assets/3rdPerson+Fly/Scenes/3rdPerson+Fly.unity";

    static BuildSceneCleaner()
    {
        EditorApplication.delayCall += CleanSceneList;
    }

    [MenuItem("Tools/Deadweight/10. Clean Build Scene List")]
    public static void CleanSceneList()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        var current = EditorBuildSettings.scenes;
        var filtered = new List<EditorBuildSettingsScene>();
        bool changed = false;
        bool hasMainScene = false;

        foreach (var scene in current)
        {
            if (scene == null || string.IsNullOrEmpty(scene.path))
            {
                changed = true;
                continue;
            }

            if (string.Equals(scene.path, RemovedDemoScenePath, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(scene.path))
            {
                changed = true;
                continue;
            }

            if (string.Equals(scene.path, MainScenePath, StringComparison.OrdinalIgnoreCase))
            {
                hasMainScene = true;
                if (!scene.enabled)
                {
                    scene.enabled = true;
                    changed = true;
                }
            }

            filtered.Add(scene);
        }

        if (!hasMainScene && File.Exists(MainScenePath))
        {
            filtered.Insert(0, new EditorBuildSettingsScene(MainScenePath, true));
            changed = true;
        }

        if (changed)
        {
            EditorBuildSettings.scenes = filtered.ToArray();
            Debug.Log("[BuildSceneCleaner] Updated Build Settings Scene List: removed 3rdPerson+Fly demo scene and ensured Assets/just.unity is enabled.");
        }
    }
}
#endif
