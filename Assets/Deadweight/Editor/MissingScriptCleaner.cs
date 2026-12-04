#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Removes "Missing (Mono Script)" components from every GameObject in the open scenes
/// (fixes "Script attached to 'X' in scene '...' is missing or no valid script is attached").
/// Run via Tools/Deadweight/11. Remove Missing Scripts in Open Scenes.
/// </summary>
public static class MissingScriptCleaner
{
    [MenuItem("Tools/Deadweight/11. Remove Missing Scripts in Open Scenes")]
    public static void RemoveMissingScriptsInOpenScenes()
    {
        Selection.objects = new Object[0]; // avoid stale Inspector targets
        int totalRemoved = 0;

        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;

            int sceneRemoved = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    GameObject go = t.gameObject;
                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                    if (missing <= 0) continue;

                    Undo.RegisterCompleteObjectUndo(go, "Remove Missing Scripts");
                    int removed = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                    sceneRemoved += removed;
                    Debug.Log($"[MissingScriptCleaner] Removed {removed} missing script(s) from '{GetPath(t)}' in '{scene.path}'.", go);
                }
            }

            if (sceneRemoved > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                totalRemoved += sceneRemoved;
            }
        }

        Debug.Log($"[MissingScriptCleaner] Done. Removed {totalRemoved} missing script component(s).");
    }

    /// <summary>
    /// Replaces glyphs that LiberationSans SDF doesn't contain (e.g. the \u2198 arrow on the signposts)
    /// in every TMP text already baked into the open scenes.
    /// </summary>
    [MenuItem("Tools/Deadweight/12. Fix Unsupported Sign Glyphs in Open Scenes")]
    public static void FixUnsupportedGlyphs()
    {
        int fixedCount = 0;
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;

            bool sceneChanged = false;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (TMPro.TMP_Text tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    string txt = tmp.text;
                    if (string.IsNullOrEmpty(txt)) continue;
                    string replaced = txt
                        .Replace("\u2198", "\u2192")  // ↘ -> →
                        .Replace("\u2197", "\u2192")  // ↗ -> →
                        .Replace("\u2199", "\u2190")  // ↙ -> ←
                        .Replace("\u2196", "\u2190"); // ↖ -> ←
                    if (replaced == txt) continue;

                    Undo.RecordObject(tmp, "Fix Sign Glyphs");
                    tmp.text = replaced;
                    EditorUtility.SetDirty(tmp);
                    sceneChanged = true;
                    fixedCount++;
                    Debug.Log($"[MissingScriptCleaner] Fixed glyphs on '{GetPath(tmp.transform)}'.", tmp);
                }
            }

            if (sceneChanged)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }
        Debug.Log($"[MissingScriptCleaner] Done. Fixed {fixedCount} text object(s).");
    }

    /// <summary>
    /// Lists components in the open scenes whose script class will NOT exist in a player build
    /// (editor-only assemblies), which show up as "Script attached to 'X' is missing" during builds.
    /// </summary>
    [MenuItem("Tools/Deadweight/13. Report Components Missing From Player Builds")]
    public static void ReportEditorOnlyComponents()
    {
        var playerAssemblies = new System.Collections.Generic.HashSet<string>();
        foreach (var asm in UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.PlayerWithoutTestAssemblies))
            playerAssemblies.Add(asm.name);

        int issues = 0;
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    System.Type type = mb.GetType();
                    string asmName = type.Assembly.GetName().Name;
                    if (asmName.StartsWith("UnityEngine") || asmName.StartsWith("Unity.") && !asmName.Contains("Editor")) continue;
                    if (playerAssemblies.Contains(asmName)) continue;

                    issues++;
                    Debug.LogWarning($"[MissingScriptCleaner] '{GetPath(mb.transform)}' has '{type.FullName}' from editor-only assembly '{asmName}' - it will be missing in builds.", mb);
                }
            }
        }
        Debug.Log($"[MissingScriptCleaner] Done. Found {issues} component(s) that won't exist in player builds.");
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
