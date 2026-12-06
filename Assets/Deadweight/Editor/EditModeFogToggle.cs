#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Hides fog in the Scene view (and disables RenderSettings.fog in Edit Mode) so you can inspect
/// and edit the environment clearly. Play Mode fog is unaffected (InsanityManager enables it on Start).
/// Toggle anytime via Tools/Deadweight/Hide Fog in Edit Mode.
/// </summary>
[InitializeOnLoad]
public static class EditModeFogToggle
{
    private const string MenuPath = "Tools/Deadweight/Hide Fog in Edit Mode";
    private const string PrefKey = "Deadweight_HideFogInEditMode";

    private static bool HideFogEnabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static EditModeFogToggle()
    {
        EditorApplication.delayCall += ApplyEditModeFogState;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    [MenuItem(MenuPath)]
    public static void ToggleHideFog()
    {
        HideFogEnabled = !HideFogEnabled;
        ApplyEditModeFogState();
        Debug.Log($"[Deadweight] Edit Mode fog is now {(HideFogEnabled ? "HIDDEN" : "VISIBLE")}.");
    }

    [MenuItem(MenuPath, true)]
    private static bool ToggleHideFogValidate()
    {
        Menu.SetChecked(MenuPath, HideFogEnabled);
        return true;
    }

    [MenuItem("Tools/Deadweight/Set Bright Daylight in Edit Mode")]
    public static void ApplyBrightDaylightInEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Deadweight] Stop Play Mode before changing Edit Mode daylight.");
            return;
        }

        // Disable fog in Edit Mode
        HideFogEnabled = true;
        ApplyEditModeFogState();

        // Brighten the scene's Directional Light to crisp daytime
        Light sun = RenderSettings.sun;
        if (sun == null || sun.type != LightType.Directional)
        {
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.type == LightType.Directional)
                {
                    sun = l;
                    break;
                }
            }
        }

        if (sun != null)
        {
            Undo.RecordObject(sun.transform, "Set Daylight Sun Rotation");
            Undo.RecordObject(sun, "Set Daylight Sun Settings");
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.intensity = 1.25f;
            sun.color = new Color(1.0f, 0.96f, 0.86f);
            EditorUtility.SetDirty(sun);
        }

        // Brighten ambient lighting for clear visibility (InsanityManager overrides on Play)
        RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);
        RenderSettings.ambientIntensity = 1.0f;

        if (RenderSettings.skybox != null)
        {
            if (RenderSettings.skybox.HasProperty("_Exposure"))
                RenderSettings.skybox.SetFloat("_Exposure", 1.15f);
            if (RenderSettings.skybox.HasProperty("_AtmosphereThickness"))
                RenderSettings.skybox.SetFloat("_AtmosphereThickness", 0.85f);
        }

        foreach (SceneView sv in SceneView.sceneViews)
        {
            if (sv != null) sv.Repaint();
        }

        Debug.Log("[Deadweight] Applied Bright Daylight in Edit Mode (Play Mode atmosphere is unaffected).");
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += ApplyEditModeFogState;
        }
    }

    private static void ApplyEditModeFogState()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        bool showFog = !HideFogEnabled;

        RenderSettings.fog = showFog;

        foreach (SceneView sv in SceneView.sceneViews)
        {
            if (sv == null) continue;
            sv.sceneViewState.showFog = showFog;
            sv.Repaint();
        }
    }
}
#endif
