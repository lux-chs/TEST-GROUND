using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Syncs the open gameplay scene in Edit Mode with scattered NPCs (including Foreman Vance),
/// coastal & graveyard pathways, the Port Fish Box, persistent horror environment materials,
/// and the updated HUD/Lobby UI so Edit Mode matches Play Mode 1:1.
/// </summary>
[InitializeOnLoad]
public static class DeadweightSceneSyncTool
{
    private const string SessionKey = "Deadweight_EditModeSync_V11_OrigCharReplacement";

    static DeadweightSceneSyncTool()
    {
        EditorApplication.delayCall += AutoSyncOnceInEditMode;
    }

    private static void AutoSyncOnceInEditMode()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool(SessionKey, false)) return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (Object.FindAnyObjectByType<BasicBehaviour>() == null) return;

        SessionState.SetBool(SessionKey, true);
        SyncOpenSceneInEditMode(saveImmediately: false);
    }

    [MenuItem("Tools/Deadweight/Sync Scene in Edit Mode (NPCs, Pathways, Fish Box & Horror Look)")]
    public static void SyncSceneMenu()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Deadweight] Exit Play Mode before syncing the scene in Edit Mode.");
            return;
        }

        SyncOpenSceneInEditMode(saveImmediately: true);
    }

    public static void SyncOpenSceneInEditMode(bool saveImmediately)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;

        // Clear Inspector selection before rebuilding canvases/props so GameObjectInspector stays clean
        Selection.objects = System.Array.Empty<Object>();
        Selection.activeObject = null;
        ActiveEditorTracker.sharedTracker.ForceRebuild();

        // Ensure Basement3D, Blackwater Town & Character assets are up to date before syncing the scene
        Basement3DAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        LowPolyEnvironmentAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        BlackwaterTownAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        DeadweightCharacterAssetImporter.EnsureCharacterAssetsPrepared(forceReimport: false);

        // Update NPC & Wife Boss prefabs using ORIG CHAR character models
        DeadweightPlaceholderPrefabs.CreateDistinctNpcPrefabs();
        DeadweightPlaceholderPrefabs.CreateWifeBossPrefab();

        // Rebuild/update world props, scattered NPCs, Port Fish Box, pathways, horror materials, and UI
        DeadweightUIBuilder.EnsureEventSystemReady();
        DeadweightUIBuilder.EnsureGameplaySystemsAndUI();
        // Force-refresh pathways & scattered trees to match any manual user building adjustments in the scene
        BlackwaterTownBuilder.RepairExistingTownInPlace(refreshScatteredTrees: true);
        HarborPathwayBuilder.BuildOrRefreshPathways(forceRebuild: true);

        // Ensure directional sun light, sunset skybox, ocean shader & camera FX are synced for Edit Mode
        BlackwaterLightingSetupTool.EnsureLightingResourceMaterials();
        BlackwaterLightingSetupTool.ApplyPresetToOpenScene(
            BlackwaterAtmospherePresets.CreateHeroSunset(),
            "Golden Sunset (Hero Look)",
            enableFogInEditMode: true,
            markSceneDirty: false);

        InsanityManager mgr = Object.FindAnyObjectByType<InsanityManager>();
        if (mgr != null && mgr.sunOrMoonLight != null)
        {
            RenderSettings.sun = mgr.sunOrMoonLight;
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (saveImmediately)
        {
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Deadweight] Synced & saved Edit Mode scene '{scene.name}' (scattered NPCs, pathways, Graveyard path, Fish Box, horror materials & UI).");
        }
        else
        {
            Debug.Log($"[Deadweight] Synced Edit Mode scene '{scene.name}' with scattered NPCs, pathways, Fish Box, horror materials & UI. Press Ctrl+S to save!");
        }
    }
}
