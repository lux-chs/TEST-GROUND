using UnityEngine;

/// <summary>
/// Runtime performance optimizer for Blackwater:
/// - Limits Forward-renderer pixel lights & shadow distance to match Blackwater's fog range
/// - Disables expensive realtime shadow maps on Point/Spot lights (Directional light keeps shadows)
/// - Runs StaticBatchingUtility.Combine on static town, pathway, and terrain roots to slash draw calls
/// </summary>
public static class BlackwaterPerformanceOptimizer
{
    private static bool appliedThisPlaySession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        appliedThisPlaySession = false;
    }

    public static void ApplyRuntimeOptimizations()
    {
        if (!Application.isPlaying || appliedThisPlaySession) return;
        appliedThisPlaySession = true;

        // 1. Built-in Forward Renderer light & shadow budget tuned to Blackwater's coastal sunset & lanterns
        QualitySettings.pixelLightCount = Mathf.Clamp(QualitySettings.pixelLightCount, 6, 8);
        QualitySettings.shadowDistance = Mathf.Clamp(QualitySettings.shadowDistance, 85f, 105f);
        QualitySettings.shadowCascades = Mathf.Max(QualitySettings.shadowCascades, 2);

        // 2. Keep camera far clip wide enough to see the lighthouse & distant sea stacks from far out at sea
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            if (mainCam.farClipPlane > 380f || mainCam.farClipPlane < 340f)
            {
                mainCam.farClipPlane = 360f;
            }
            mainCam.allowHDR = true;
            mainCam.depthTextureMode |= DepthTextureMode.Depth;
        }

        // 3. Ensure only the main Directional light casts realtime shadows (Point/Spot lights cost 6x shadow passes!)
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (light == null) continue;
            if (light.type != LightType.Directional && light.shadows != LightShadows.None)
            {
                light.shadows = LightShadows.None;
            }
        }

        // 4. Static-batch static environment, pathway, and town hierarchies at runtime
        CombineStaticRoot(HarborPathwayBuilder.PathwaysRootName);
        CombineStaticRoot(LowPolyEnvironmentBuilder.TerrainRootName);
        CombineTownWithoutSpinners();
    }

    private static void CombineStaticRoot(string rootName)
    {
        GameObject root = GameObject.Find(rootName);
        if (root != null)
        {
            StaticBatchingUtility.Combine(root);
        }
    }

    private static void CombineTownWithoutSpinners()
    {
        GameObject town = GameObject.Find(BlackwaterTownBuilder.TownRootName);
        if (town == null) return;

        // Combine each static child group individually so the rotating lighthouse beacon stays free to spin
        for (int i = 0; i < town.transform.childCount; i++)
        {
            Transform child = town.transform.GetChild(i);
            if (child == null) continue;
            if (child.GetComponentInChildren<LighthouseBeaconSpinner>(true) != null) continue;
            StaticBatchingUtility.Combine(child.gameObject);
        }
    }
}
