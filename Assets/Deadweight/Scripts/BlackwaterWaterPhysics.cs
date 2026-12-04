using UnityEngine;

/// <summary>
/// Shared water physics & wave surface helper for Blackwater:
/// - Multi-swell ocean wave height and surface normal (calm near harbor, heavier past the deep-water buoy)
/// - Buoy boundary query so swimming/drowning matches the exact visible DeepWater_FishingBuoy
/// - Utility to keep water colliders trigger-only (never walkable solid floors!)
/// </summary>
public static class BlackwaterWaterPhysics
{
    public const float BaseWaterY = -0.15f;
    public const float ShorelineZ = 7.5f;
    public const float DefaultBuoyZ = 48.0f;

    /// <summary>
    /// Evaluates the live buoyant wave surface height at any world XZ position.
    /// Calm near the harbor pier, growing rougher out toward and past the deep-water buoy.
    /// </summary>
    public static float SampleWaveHeight(Vector3 worldPos, float time)
    {
        float deepFactor = Mathf.Clamp01((worldPos.z - 12f) / 36f);
        float swellAmp = Mathf.Lerp(0.045f, 0.145f, deepFactor);
        float chopAmp = Mathf.Lerp(0.022f, 0.068f, deepFactor);

        float primary = Mathf.Sin(worldPos.z * 0.24f - time * 1.65f + worldPos.x * 0.09f) * swellAmp;
        float secondary = Mathf.Cos(worldPos.x * 0.31f + time * 1.25f - worldPos.z * 0.14f) * chopAmp;
        float ripple = Mathf.Sin((worldPos.x + worldPos.z) * 0.52f + time * 2.4f) * (chopAmp * 0.45f);

        return BaseWaterY + primary + secondary + ripple;
    }

    public static float SampleWaveHeight(Vector3 worldPos)
    {
        return SampleWaveHeight(worldPos, Time.time);
    }

    /// <summary>
    /// Returns the approximate Z boundary of the Deep Water Buoy.
    /// Swimming past this line enters the deadly deep-water undertow.
    /// </summary>
    public static float GetDeepWaterBuoyZ()
    {
        GameObject buoy = GameObject.Find("DeepWater_FishingBuoy");
        if (buoy != null)
        {
            return buoy.transform.position.z;
        }
        if (BoatController.ActiveBoat != null)
        {
            return BoatController.ActiveBoat.deepWaterBuoyPosition.z;
        }
        return DefaultBuoyZ;
    }

    /// <summary>
    /// Ensures LowPoly_WaterRoot and any water-named colliders are triggers (never solid walkable surfaces),
    /// so FishingController & BobberController still detect water via triggers while the player sinks in and swims.
    /// </summary>
    public static void EnforceNonWalkableWaterColliders()
    {
        int waterLayer = LayerMask.NameToLayer("Water");
        GameObject waterRoot = GameObject.Find(LowPolyEnvironmentBuilder.WaterRootName);
        if (waterRoot != null)
        {
            foreach (Collider c in waterRoot.GetComponentsInChildren<Collider>(true))
            {
                if (c == null) continue;
                if (c is MeshCollider mc && !mc.convex)
                {
                    // Non-convex MeshColliders cannot be triggers; disable so BoxCollider trigger handles water
                    c.enabled = false;
                }
                else
                {
                    c.isTrigger = true;
                }
            }
        }

        if (waterLayer >= 0)
        {
            foreach (Collider c in Object.FindObjectsByType<Collider>())
            {
                if (c == null || c.gameObject.layer != waterLayer) continue;
                if (c is MeshCollider mc && !mc.convex)
                {
                    c.enabled = false;
                }
                else
                {
                    c.isTrigger = true;
                }
            }
        }
    }
}
