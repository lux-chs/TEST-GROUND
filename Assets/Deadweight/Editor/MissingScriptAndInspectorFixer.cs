using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Prevents Unity 6 GameObjectInspector m_Targets / SerializedObjectNotCreatableException errors
/// across Play Mode transitions and automatically removes Missing Script behaviours from the open scene.
/// </summary>
[InitializeOnLoad]
public static class MissingScriptAndInspectorFixer
{
    static MissingScriptAndInspectorFixer()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.delayCall += CleanMissingScriptsOnOpenSceneIfEditMode;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        SanitizeSelectionAndRebuildInspector();

        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += () =>
            {
                SanitizeSelectionAndRebuildInspector();
                CleanMissingScriptsOnOpenSceneIfEditMode();
            };
        }
    }

    private static void SanitizeSelectionAndRebuildInspector()
    {
        Object[] current = Selection.objects;
        if (current != null && current.Length > 0)
        {
            var valid = new List<Object>(current.Length);
            bool changed = false;
            foreach (Object obj in current)
            {
                if (obj == null)
                {
                    changed = true;
                    continue;
                }
                GameObject go = obj as GameObject ?? (obj as Component)?.gameObject;
                if (go != null && go.name.EndsWith("_PendingDestroy"))
                {
                    changed = true;
                    continue;
                }
                valid.Add(obj);
            }

            if (changed)
            {
                Selection.objects = valid.ToArray();
                if (valid.Count == 0) Selection.activeObject = null;
            }
        }

        ActiveEditorTracker.sharedTracker.ForceRebuild();
    }

    private static void CleanMissingScriptsOnOpenSceneIfEditMode()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        RemoveMissingScriptsInActiveScene(logIfZero: false);
    }

    [MenuItem("Tools/Deadweight/Fix Missing Scripts in Open Scene")]
    public static void RemoveMissingScriptsMenu()
    {
        RemoveMissingScriptsInActiveScene(logIfZero: true);
    }

    private static void RemoveMissingScriptsInActiveScene(bool logIfZero)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;

        int removedTotal = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            removedTotal += RemoveMissingRecursive(root);
        }

        if (removedTotal > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            ActiveEditorTracker.sharedTracker.ForceRebuild();
            Debug.Log($"[Deadweight] Removed {removedTotal} missing script component(s) from scene '{scene.name}'. Press Ctrl+S to save.");
        }
        else if (logIfZero)
        {
            Debug.Log($"[Deadweight] No missing scripts found in scene '{scene.name}'.");
        }
    }

    private static int RemoveMissingRecursive(GameObject go)
    {
        int removed = 0;
        if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) > 0)
        {
            removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
        }

        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            removed += RemoveMissingRecursive(t.GetChild(i).gameObject);
        }
        return removed;
    }
}
