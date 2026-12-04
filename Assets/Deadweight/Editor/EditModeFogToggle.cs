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
