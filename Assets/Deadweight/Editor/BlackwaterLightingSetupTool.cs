#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Automatically creates persistent Resources/Deadweight/Lighting materials (guaranteeing all custom
/// sunset shaders are included in standalone & WebGL builds) and provides 1-click Edit Mode & Play Mode
/// lighting presets under Tools/Deadweight/Lighting/.
/// </summary>
[InitializeOnLoad]
public static class BlackwaterLightingSetupTool
{
    private const string ResourcesLightingFolder = "Assets/Resources/Deadweight/Lighting";
    private const string SessionApplyKey = "Deadweight_SunsetLightingAutoApplied_V6";

    static BlackwaterLightingSetupTool()
    {
        EditorApplication.delayCall += AutoInitializeOnceInEditMode;
    }

    private static void AutoInitializeOnceInEditMode()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;

        EnsureLightingResourceMaterials();

        if (SessionState.GetBool(SessionApplyKey, false)) return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (Object.FindAnyObjectByType<BasicBehaviour>() == null && Object.FindAnyObjectByType<InsanityManager>() == null) return;

        SessionState.SetBool(SessionApplyKey, true);
        bool showFogInEdit = !EditorPrefs.GetBool("Deadweight_HideFogInEditMode", true);
        ApplyPresetToOpenScene(BlackwaterAtmospherePresets.CreateHeroSunset(), "Golden Sunset (Hero)", enableFogInEditMode: showFogInEdit, markSceneDirty: false);
    }

    [MenuItem("Tools/Deadweight/Lighting/1. Apply Golden Sunset (Hero Look)")]
    public static void MenuApplyHeroSunset()
    {
        ApplyMenuPreset(BlackwaterAtmospherePresets.CreateHeroSunset(), "Golden Sunset (Hero Look)", previewTod: 1f);
    }

    [MenuItem("Tools/Deadweight/Lighting/2. Apply Coastal Golden Dawn (Morning)")]
    public static void MenuApplyGoldenDawn()
    {
        ApplyMenuPreset(BlackwaterAtmospherePresets.CreateCoastalGoldenDawn(), "Coastal Golden Dawn", previewTod: 0f);
    }

    [MenuItem("Tools/Deadweight/Lighting/3. Apply Day 5 Blood Sunset")]
    public static void MenuApplyBloodSunset()
    {
        ApplyMenuPreset(BlackwaterAtmospherePresets.CreateBloodSunset(), "Day 5 Blood Sunset", previewTod: 1f);
    }

    [MenuItem("Tools/Deadweight/Lighting/4. Apply Moonlit Harbor Night")]
    public static void MenuApplyMoonlitNight()
    {
        ApplyMenuPreset(BlackwaterAtmospherePresets.CreateMoonlitNight(), "Moonlit Harbor Night", previewTod: 2f);
    }

    [MenuItem("Tools/Deadweight/Lighting/Rebuild Lighting Materials & Refresh Ocean")]
    public static void MenuRebuildLightingMaterials()
    {
        EnsureLightingResourceMaterials();
        HorrorEnvironmentStyler.ApplyHorrorStylingToWorld();
        ApplyPresetToOpenScene(BlackwaterAtmospherePresets.CreateHeroSunset(), "Golden Sunset (Hero Look)", enableFogInEditMode: true, markSceneDirty: true);
        AssetDatabase.SaveAssets();
        Debug.Log("[Deadweight] Rebuilt sunset skybox, ocean, and post-FX materials in Assets/Resources/Deadweight/Lighting.");
    }

    private static void ApplyMenuPreset(BlackwaterAtmospherePresets.AtmosphereState state, string label, float previewTod)
    {
        if (Application.isPlaying)
        {
            InsanityManager mgr = Object.FindAnyObjectByType<InsanityManager>();
            if (mgr != null)
            {
                mgr.ForcePreviewTimeOfDay(previewTod);
            }
            Light sun = FindMainDirectionalLight();
            BlackwaterAtmosphereFX fx = BlackwaterAtmosphereFX.EnsureOnMainCamera();
            BlackwaterAtmospherePresets.ApplyToScene(state, sun, RenderSettings.skybox, fx, enableFog: true, updateEnvironmentGI: true);
            Debug.Log($"[Deadweight] Applied Play Mode lighting preview: {label}");
            return;
        }

        EnsureLightingResourceMaterials();
        EditorPrefs.SetBool("Deadweight_HideFogInEditMode", false);
        ApplyPresetToOpenScene(state, label, enableFogInEditMode: true, markSceneDirty: true);
    }

    /// <summary>
    /// Ensures Assets/Resources/Deadweight/Lighting contains valid Material assets referencing our
    /// 3 custom shaders so Unity ALWAYS packages them into Windows and WebGL builds.
    /// </summary>
    public static void EnsureLightingResourceMaterials()
    {
        EnsureFolderRecursive(ResourcesLightingFolder);

        bool createdOrUpdated = false;
        createdOrUpdated |= EnsureResourceMaterial(
            $"{ResourcesLightingFolder}/BlackwaterSunsetSkybox_Mat.mat",
            BlackwaterAtmospherePresets.SkyboxShaderName,
            mat =>
            {
                BlackwaterAtmospherePresets.AtmosphereState hero = BlackwaterAtmospherePresets.CreateHeroSunset();
                BlackwaterAtmospherePresets.ApplyToScene(hero, null, mat, null, enableFog: false, updateEnvironmentGI: false);
            });

        createdOrUpdated |= EnsureResourceMaterial(
            $"{ResourcesLightingFolder}/BlackwaterSunsetOcean_Mat.mat",
            BlackwaterAtmospherePresets.OceanShaderName,
            mat =>
            {
                HorrorEnvironmentStyler.ApplyCalibratedOceanProperties(mat);
            },
            alwaysApplyInit: true);

        createdOrUpdated |= EnsureResourceMaterial(
            $"{ResourcesLightingFolder}/BlackwaterAtmospherePostFX_Mat.mat",
            BlackwaterAtmosphereFX.PostFxShaderName,
            null);

        createdOrUpdated |= EnsureResourceMaterial(
            $"{ResourcesLightingFolder}/BlackwaterLighthouseBeam_Mat.mat",
            LighthouseBeaconSpinner.BeamShaderName,
            null);

        createdOrUpdated |= EnsureResourceMaterial(
            $"{ResourcesLightingFolder}/BlackwaterBeaconHalo_Mat.mat",
            LighthouseBeaconSpinner.HaloShaderName,
            null);

        if (createdOrUpdated)
        {
            AssetDatabase.SaveAssets();
        }
    }

    public static void ApplyPresetToOpenScene(
        BlackwaterAtmospherePresets.AtmosphereState state,
        string label,
        bool enableFogInEditMode,
        bool markSceneDirty)
    {
        EnsureLightingResourceMaterials();

        Material skyMat = AssetDatabase.LoadAssetAtPath<Material>($"{ResourcesLightingFolder}/BlackwaterSunsetSkybox_Mat.mat");
        if (skyMat != null)
        {
            RenderSettings.skybox = skyMat;
        }

        Light sun = FindMainDirectionalLight();
        if (sun != null)
        {
            Undo.RecordObject(sun.transform, $"Apply {label} Sun Rotation");
            Undo.RecordObject(sun, $"Apply {label} Sun Settings");
        }

        BlackwaterAtmosphereFX fx = BlackwaterAtmosphereFX.EnsureOnMainCamera();
        BlackwaterAtmospherePresets.ApplyToScene(
            state,
            sun,
            RenderSettings.skybox,
            fx,
            enableFog: enableFogInEditMode,
            updateEnvironmentGI: true);

        // Upgrade lighthouse tower to tall V3 beacon & refresh sunset ocean material in Edit Mode
        BlackwaterTownBuilder.RepairExistingTownInPlace(refreshScatteredTrees: false);
        GameObject envRoot = GameObject.Find(LowPolyEnvironmentBuilder.EnvironmentRootName);
        if (envRoot != null && envRoot.transform.Find(LowPolyEnvironmentBuilder.WaterRootName) != null)
        {
            HorrorEnvironmentStyler.ApplyHorrorStylingToWorld();
        }

        if (skyMat != null) EditorUtility.SetDirty(skyMat);
        if (sun != null) EditorUtility.SetDirty(sun);
        if (fx != null) EditorUtility.SetDirty(fx);

        foreach (SceneView sv in SceneView.sceneViews)
        {
            if (sv == null) continue;
            sv.sceneViewState.showFog = enableFogInEditMode;
            sv.Repaint();
        }

        if (markSceneDirty)
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid()) EditorSceneManager.MarkSceneDirty(active);
            Debug.Log($"[Deadweight] Applied Edit Mode atmosphere preset: {label}. Press Ctrl+S to save scene.");
        }
    }

    private static Light FindMainDirectionalLight()
    {
        if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
        {
            return RenderSettings.sun;
        }

        InsanityManager mgr = Object.FindAnyObjectByType<InsanityManager>();
        if (mgr != null && mgr.sunOrMoonLight != null && mgr.sunOrMoonLight.type == LightType.Directional)
        {
            return mgr.sunOrMoonLight;
        }

        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (l != null && l.type == LightType.Directional) return l;
        }
        return null;
    }

    private static bool EnsureResourceMaterial(string assetPath, string shaderName, System.Action<Material> initialize, bool alwaysApplyInit = false)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) return false;

        Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (existing == null)
        {
            Material created = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(assetPath) };
            initialize?.Invoke(created);
            AssetDatabase.CreateAsset(created, assetPath);
            EditorUtility.SetDirty(created);
            return true;
        }

        if (existing.shader != shader || alwaysApplyInit)
        {
            if (existing.shader != shader) existing.shader = shader;
            initialize?.Invoke(existing);
            EditorUtility.SetDirty(existing);
            return true;
        }

        return false;
    }

    private static void EnsureFolderRecursive(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
#endif
