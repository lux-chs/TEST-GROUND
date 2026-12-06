using UnityEngine;

/// <summary>
/// Drives the Lighthouse Island beacon:
/// - Smoothly rotates the Fresnel lantern & dual opposing sweeping beams across Blackwater Bay.
/// - Automatically powers up at Sunset and reaches full dramatic brightness at Night (off/standby in Morning).
/// - Modulates volumetric beam cones, sweeping Spot lights, omni lantern glow, and HDR lantern glass flare
///   (including a realistic Fresnel flash when the sweeping beam crosses the player's camera!).
/// </summary>
[ExecuteAlways]
public class LighthouseBeaconSpinner : MonoBehaviour
{
    public const string BeamMaterialResourcePath = "Deadweight/Lighting/BlackwaterLighthouseBeam_Mat";
    public const string BeamShaderName = "Deadweight/BlackwaterLighthouseBeam";
    public const string HaloMaterialResourcePath = "Deadweight/Lighting/BlackwaterBeaconHalo_Mat";
    public const string HaloShaderName = "Deadweight/BlackwaterBeaconHalo";

    [Header("Rotation")]
    public float degreesPerSecond = 20f;

    [Header("Night / Sunset Power")]
    public float nightSpotIntensity = 10.5f;
    public float sunsetSpotIntensity = 4.5f;
    public float nightOmniIntensity = 6.2f;
    public float sunsetOmniIntensity = 3.0f;
    public float nightBeamIntensity = 1.25f;
    public float sunsetBeamIntensity = 0.50f;

    [Header("Auto-Wired References")]
    public Renderer[] beamRenderers;
    public Light[] sweepingSpotLights;
    public Light omniBeaconLight;
    public Renderer lanternGlassRenderer;
    public Renderer farHaloRenderer;

    private MaterialPropertyBlock beamMpb;
    private MaterialPropertyBlock glassMpb;
    private MaterialPropertyBlock haloMpb;
    private float currentPower01 = 1f;

    private static readonly int PropIntensity = Shader.PropertyToID("_Intensity");
    private static readonly int PropColor = Shader.PropertyToID("_Color");
    private static readonly int PropEmissionColor = Shader.PropertyToID("_EmissionColor");

    private void OnEnable()
    {
        EnsureReferences();
        EnsureFarSeaBeaconHalo();
        beamMpb = new MaterialPropertyBlock();
        glassMpb = new MaterialPropertyBlock();
        haloMpb = new MaterialPropertyBlock();
        currentPower01 = ComputeTargetBeaconPower();
        ApplyBeaconVisuals(currentPower01);
    }

    private void EnsureReferences()
    {
        if (beamRenderers == null || beamRenderers.Length == 0)
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.gameObject.name.Contains("Beam")) list.Add(r);
            }
            beamRenderers = list.ToArray();
        }

        if (sweepingSpotLights == null || sweepingSpotLights.Length == 0)
        {
            sweepingSpotLights = GetComponentsInChildren<Light>(true);
        }

        Transform towerRoot = transform.parent;
        if (towerRoot != null)
        {
            if (omniBeaconLight == null)
            {
                Transform omniTf = towerRoot.Find("Lighthouse_BeaconOmni");
                if (omniTf != null) omniBeaconLight = omniTf.GetComponent<Light>();
            }
            if (lanternGlassRenderer == null)
            {
                Transform glassTf = towerRoot.Find("Lighthouse_LanternGlass");
                if (glassTf != null) lanternGlassRenderer = glassTf.GetComponent<Renderer>();
            }
        }

        if (farHaloRenderer == null)
        {
            Transform existingHalo = transform.Find("Lighthouse_FarBeaconHalo");
            if (existingHalo != null) farHaloRenderer = existingHalo.GetComponent<Renderer>();
        }
    }

    private void EnsureFarSeaBeaconHalo()
    {
        if (farHaloRenderer != null) return;

        Transform existing = transform.Find("Lighthouse_FarBeaconHalo");
        GameObject haloObj;
        if (existing != null)
        {
            haloObj = existing.gameObject;
        }
        else
        {
            haloObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            haloObj.name = "Lighthouse_FarBeaconHalo";
            haloObj.transform.SetParent(transform, false);
            haloObj.transform.localPosition = Vector3.zero;
            Collider col = haloObj.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
        }

        Renderer r = haloObj.GetComponent<Renderer>();
        if (r != null)
        {
            Material mat = Resources.Load<Material>(HaloMaterialResourcePath);
            if (mat == null)
            {
                Shader s = Shader.Find(HaloShaderName);
                if (s != null && s.isSupported)
                {
                    mat = new Material(s) { name = "BlackwaterBeaconHalo_Runtime", hideFlags = HideFlags.DontSave };
                }
            }
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            farHaloRenderer = r;
        }
    }

    private void Update()
    {
        float dt = Application.isPlaying ? Time.deltaTime : 0f;
        float targetPower = ComputeTargetBeaconPower();

        if (Application.isPlaying)
        {
            currentPower01 = Mathf.MoveTowards(currentPower01, targetPower, dt * 0.9f);
            if (currentPower01 > 0.02f)
            {
                transform.Rotate(0f, degreesPerSecond * dt, 0f, Space.Self);
            }
        }
        else
        {
            currentPower01 = targetPower;
        }

        ApplyBeaconVisuals(currentPower01);
    }

    /// <summary>
    /// Automatically turns the lighthouse beacon ON strictly at Night (1.0) and OFF during Morning & Sunset (0.0).
    /// </summary>
    private float ComputeTargetBeaconPower()
    {
        if (Application.isPlaying && InsanityManager.Instance != null)
        {
            InsanityManager mgr = InsanityManager.Instance;
            if (mgr.IsPeaceRestored || mgr.alwaysUseHeroSunset) return 0f;

            if (mgr.showcaseSunsetInMenu && DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen)
            {
                return 0f;
            }

            return mgr.CurrentPhase == InsanityManager.DailyPhase.Night_TurnInRequired
                || mgr.CurrentPhase == InsanityManager.DailyPhase.Night_ReadyToSleep
                ? 1.0f
                : 0.0f;
        }

        // Edit Mode fallback: ON strictly when previewing Moonlit Night (low directional light intensity)
        Light sun = RenderSettings.sun;
        if (sun != null && sun.intensity < 0.85f)
        {
            return 1.0f;
        }
        return 0.0f;
    }

    private void ApplyBeaconVisuals(float power01)
    {
        bool active = power01 > 0.02f;

        // Calculate realistic Fresnel flash boost when either opposing beam points toward the camera!
        float cameraFlash = 0f;
        Camera cam = Camera.main;
        if (active && cam != null)
        {
            Vector3 toCam = cam.transform.position - transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 1f)
            {
                toCam.Normalize();
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    fwd.Normalize();
                    // Dual opposing beams (+forward and -forward)
                    float align = Mathf.Abs(Vector3.Dot(fwd, toCam));
                    cameraFlash = Mathf.Pow(align, 14f) * power01;
                }
            }
        }

        float spotInt = Mathf.Lerp(0f, nightSpotIntensity, power01);
        float beamInt = Mathf.Lerp(0f, nightBeamIntensity, power01);
        float omniInt = Mathf.Lerp(0f, nightOmniIntensity, power01);
        Color warmBeamCol = new Color(1.00f, 0.92f, 0.68f, 1f);

        if (sweepingSpotLights != null)
        {
            foreach (Light l in sweepingSpotLights)
            {
                if (l == null) continue;
                l.enabled = active;
                l.intensity = spotInt;
                l.color = warmBeamCol;
            }
        }

        if (omniBeaconLight != null)
        {
            omniBeaconLight.enabled = active;
            omniBeaconLight.intensity = omniInt + cameraFlash * 2.2f;
            omniBeaconLight.color = warmBeamCol;
        }

        if (beamRenderers != null)
        {
            if (beamMpb == null) beamMpb = new MaterialPropertyBlock();
            foreach (Renderer r in beamRenderers)
            {
                if (r == null) continue;
                r.enabled = active;
                if (!active) continue;
                r.GetPropertyBlock(beamMpb);
                beamMpb.SetFloat(PropIntensity, beamInt * (1f + cameraFlash * 0.45f));
                beamMpb.SetColor(PropColor, warmBeamCol);
                r.SetPropertyBlock(beamMpb);
            }
        }

        if (lanternGlassRenderer != null)
        {
            if (glassMpb == null) glassMpb = new MaterialPropertyBlock();
            lanternGlassRenderer.GetPropertyBlock(glassMpb);
            float emitMult = active ? Mathf.Lerp(0.6f, 3.0f, power01) + cameraFlash * 2.8f : 0.12f;
            Color glassBase = active ? new Color(1.0f, 0.93f, 0.72f, 1f) : new Color(0.55f, 0.58f, 0.60f, 1f);
            glassMpb.SetColor(PropColor, glassBase);
            glassMpb.SetColor(PropEmissionColor, warmBeamCol * emitMult);
            lanternGlassRenderer.SetPropertyBlock(glassMpb);
        }

        // Fog-piercing far-sea beacon halo billboard: scales up smoothly with distance so the lighthouse
        // remains an unmistakable guiding landmark even when the player sails 250m+ out into deep sea!
        if (farHaloRenderer != null)
        {
            farHaloRenderer.enabled = active;
            if (active)
            {
                Transform haloTf = farHaloRenderer.transform;
                float camDist = 45f;
                if (cam != null)
                {
                    Vector3 toCam = cam.transform.position - haloTf.position;
                    camDist = toCam.magnitude;
                    if (camDist > 0.5f)
                    {
                        haloTf.rotation = Quaternion.LookRotation(-toCam / camDist, Vector3.up);
                    }
                }

                // Compact glowing halo up close (~6m), expanding smoothly to ~28m atmospheric flare far out at sea
                float farFactor = Mathf.Clamp01((camDist - 35f) / 210f);
                float haloScale = Mathf.Lerp(6.2f, 28.0f, farFactor) * (1f + cameraFlash * 0.55f);
                haloTf.localScale = Vector3.one * haloScale;

                if (haloMpb == null) haloMpb = new MaterialPropertyBlock();
                farHaloRenderer.GetPropertyBlock(haloMpb);
                float haloInt = power01 * Mathf.Lerp(1.15f, 2.85f, farFactor) * (1f + cameraFlash * 1.15f);
                haloMpb.SetFloat(PropIntensity, haloInt);
                haloMpb.SetColor(PropColor, warmBeamCol);
                farHaloRenderer.SetPropertyBlock(haloMpb);
            }
        }
    }
}
