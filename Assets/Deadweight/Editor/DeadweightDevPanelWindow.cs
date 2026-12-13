using UnityEditor;
using UnityEngine;

/// <summary>
/// Dockable Unity Editor Window (Deadweight -> Developer Animation & Scene Preview)
/// giving the developer 1-click access to all live Play Mode scenarios, animation playback speed,
/// and the 360° Free Cam without cluttering release builds.
/// </summary>
public class DeadweightDevPanelWindow : EditorWindow
{
    private Vector2 scrollPos;

    [MenuItem("Deadweight/Developer Animation & Scene Preview")]
    public static void ShowWindow()
    {
        DeadweightDevPanelWindow win = GetWindow<DeadweightDevPanelWindow>("Dev Scene Preview");
        win.minSize = new Vector2(300f, 440f);
        win.Show();
    }

    private void OnInspectorUpdate()
    {
        if (Application.isPlaying)
        {
            Repaint();
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("DEADWEIGHT — DEVELOPER PREVIEW", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Developer-only tool (stripped from Release builds).\n" +
            "In-Game Hotkeys: [F9] Toggle Overlay  |  [F10] Free Cam  |  [F11] Park Cam / Control Player",
            MessageType.Info);

        if (!Application.isPlaying)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Edit Mode Fish & Body Parts Animation Preview", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Preview all 30 animated fish (wiggle + Leviathan swim/jaws) and all 4 animated grotesque body parts directly in Scene View without entering Play Mode.",
                MessageType.None);

            if (GUILayout.Button("Preview All 30 Fish + 4 Body Parts (Edit Mode)", GUILayout.Height(30)))
            {
                DeepLureFishAssetImporter.SpawnAllFishShowcaseInEditMode();
            }
            if (GUILayout.Button("Preview 4 Body Parts Close-Up (Edit Mode)", GUILayout.Height(28)))
            {
                DeepLureFishAssetImporter.SpawnBodyPartsShowcaseInEditMode();
            }

            if (DeepLureFishAssetImporter.HasActiveEditModeShowcase)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.BeginHorizontal();
                string playLabel = DeepLureFishAssetImporter.IsEditModeAnimationPlaying ? "Pause Preview" : "Resume Preview";
                if (GUILayout.Button(playLabel, GUILayout.Height(24)))
                {
                    DeepLureFishAssetImporter.ToggleEditModePreviewAnimation();
                }
                if (GUILayout.Button("Clear Preview", GUILayout.Height(24)))
                {
                    DeepLureFishAssetImporter.ClearFishShowcaseInEditMode();
                }
                EditorGUILayout.EndHorizontal();

                DeepLureFishAssetImporter.EditModeAnimationSpeed = EditorGUILayout.Slider(
                    "Preview Speed",
                    DeepLureFishAssetImporter.EditModeAnimationSpeed,
                    0f,
                    2f);
            }

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Play Mode Cutscenes & Free Cam", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Enter Play Mode to jump between cutscenes, preview character animations, and fly the Free Cam.", MessageType.Warning);
            if (GUILayout.Button("Enter Play Mode", GUILayout.Height(34)))
            {
                EditorApplication.isPlaying = true;
            }
            return;
        }

        DeadweightDevPreviewPanel dev = DeadweightDevPreviewPanel.Instance ?? Object.FindAnyObjectByType<DeadweightDevPreviewPanel>();
        if (dev == null)
        {
            EditorGUILayout.HelpBox("DeadweightDevPreviewPanel not found in active scene.", MessageType.Warning);
            if (GUILayout.Button("Create Dev Preview Panel Now", GUILayout.Height(30)))
            {
                GameObject host = GameObject.Find("Deadweight_Managers") ?? new GameObject("Deadweight_Managers");
                host.AddComponent<DeadweightDevPreviewPanel>();
            }
            return;
        }

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

        // In-Game Overlay Toggle
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Overlay & Free Camera", EditorStyles.boldLabel);
        if (GUILayout.Button(dev.IsPanelOpen ? "Hide In-Game Overlay [F9]" : "Show In-Game Overlay [F9]", GUILayout.Height(26)))
        {
            dev.SetPanelOpen(!dev.IsPanelOpen);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button(dev.IsFreeCamActive ? "Exit Free Cam [F10]" : "Enable Free Cam [F10]", GUILayout.Height(30)))
        {
            dev.ToggleFreeCam();
        }
        if (GUILayout.Button(dev.IsFreeCamParked ? "Fly Cam [F11]" : "Park Cam [F11]", GUILayout.Height(30)))
        {
            dev.ToggleParkFreeCam();
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Focus Free Cam on Player (3/4 Angle)", GUILayout.Height(26)))
        {
            dev.FocusFreeCamOnPlayer();
        }

        // Playback Speed
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Animation Speed (Free Cam stays smooth at 0x!)", EditorStyles.boldLabel);
        float newScale = EditorGUILayout.Slider("Time Scale", dev.DevTimeScale, 0f, 1.5f);
        if (!Mathf.Approximately(newScale, dev.DevTimeScale))
        {
            dev.SetDevTimeScale(newScale);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Pause (0x)")) dev.SetDevTimeScale(0f);
        if (GUILayout.Button("0.25x")) dev.SetDevTimeScale(0.25f);
        if (GUILayout.Button("0.5x")) dev.SetDevTimeScale(0.5f);
        if (GUILayout.Button("1.0x")) dev.SetDevTimeScale(1f);
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Replay Last Scenario", GUILayout.Height(26)))
        {
            dev.ReplayLastScenario();
        }

        // Cutscenes Section
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Cutscenes", EditorStyles.boldLabel);

        DrawScenarioButton(dev, "Cutscene: Day 3 Rifle Unlock (Rusty Pete)", DeadweightDevPreviewPanel.PreviewScenario.CutsceneUnlockRifle);
        DrawScenarioButton(dev, "Cutscene: Day 3 Sanity Pills (Barnaby)", DeadweightDevPreviewPanel.PreviewScenario.CutsceneUnlockSanityPills);
        DrawScenarioButton(dev, "Cutscene: Day 3 Boat Spotlight (Mara)", DeadweightDevPreviewPanel.PreviewScenario.CutsceneUnlockBoatSpotlight);
        DrawScenarioButton(dev, "Cutscene: Gear Upgrade Showcase", DeadweightDevPreviewPanel.PreviewScenario.CutsceneUnlockGearUpgrade);
        DrawScenarioButton(dev, "Cutscene: Basement Descent & Keepsakes", DeadweightDevPreviewPanel.PreviewScenario.CutsceneBasementDescent);
        DrawScenarioButton(dev, "Cutscene: Shed Door Unlocked (Walk Up + [E])", DeadweightDevPreviewPanel.PreviewScenario.CutsceneBasementDoorUnlocked);
        DrawScenarioButton(dev, "Cutscene: Boss Truth Revelation Dialogue", DeadweightDevPreviewPanel.PreviewScenario.CutsceneBossTruth);
        DrawScenarioButton(dev, "Cutscene: Opening Story Intro", DeadweightDevPreviewPanel.PreviewScenario.CutsceneOpeningIntro);
        DrawScenarioButton(dev, "Cutscene: Ending 1 — Clear Waters (Grave)", DeadweightDevPreviewPanel.PreviewScenario.CutsceneGraveEpilogue);
        DrawScenarioButton(dev, "Cutscene: Ending 2 — The Pill's Lie", DeadweightDevPreviewPanel.PreviewScenario.CutsceneEnding2PillsLie);
        DrawScenarioButton(dev, "Cutscene: Ending 3 — Consumed by the Deep", DeadweightDevPreviewPanel.PreviewScenario.CutsceneEnding3ConsumedByDeep);

        // Scenario Buttons
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Jump to Animation / Scene", EditorStyles.boldLabel);

        DrawScenarioButton(dev, "Wake Up in Bed  (LayDown -> StandUp)", DeadweightDevPreviewPanel.PreviewScenario.WakeUpInBed);
        DrawScenarioButton(dev, "Sleep -> Wake Up  (Lying_Down + Stand_Up)", DeadweightDevPreviewPanel.PreviewScenario.SleepThenWakeUp);
        DrawScenarioButton(dev, "Pier Fishing  (Rod Grip / Cast / Reel)", DeadweightDevPreviewPanel.PreviewScenario.PierFishing);
        DrawScenarioButton(dev, "Swimming Near Pier  (Treading / Swimming)", DeadweightDevPreviewPanel.PreviewScenario.SwimmingNearPier);
        DrawScenarioButton(dev, "Drowning Past Red Buoy  (Undertow)", DeadweightDevPreviewPanel.PreviewScenario.DrowningPastBuoy);
        DrawScenarioButton(dev, "Boat Sailing & Dock Collisions", DeadweightDevPreviewPanel.PreviewScenario.BoatSailingAndDock);
        DrawScenarioButton(dev, "Deep Water Boat Fishing (Red Buoy)", DeadweightDevPreviewPanel.PreviewScenario.DeepWaterBoatFishing);
        DrawScenarioButton(dev, "Rifle Aim + Spawn Test Shadow Enemy", DeadweightDevPreviewPanel.PreviewScenario.RifleAndTestEnemy);
        DrawScenarioButton(dev, "Harbor NPCs  (Barnaby / Pete / Mara)", DeadweightDevPreviewPanel.PreviewScenario.HarborNpcs);
        DrawScenarioButton(dev, "Cabin Basement  (3D Underground)", DeadweightDevPreviewPanel.PreviewScenario.CabinBasement);
        DrawScenarioButton(dev, "Reset & Heal Player on Pier", DeadweightDevPreviewPanel.PreviewScenario.ResetToPierHealthy);

        EditorGUILayout.EndScrollView();
    }

    private static void DrawScenarioButton(DeadweightDevPreviewPanel dev, string label, DeadweightDevPreviewPanel.PreviewScenario scenario)
    {
        if (GUILayout.Button(label, GUILayout.Height(28)))
        {
            dev.JumpToScenario(scenario);
        }
    }
}
