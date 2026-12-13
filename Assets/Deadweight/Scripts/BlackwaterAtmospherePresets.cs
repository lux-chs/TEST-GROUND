using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Art-directed lighting, 3-tone Trilight ambient, procedural sunset skybox,
/// ocean reflection uniforms, and filmic post-FX presets for Deadweight / Blackwater Harbor.
/// </summary>
public static class BlackwaterAtmospherePresets
{
    public const string SkyboxMaterialResourcePath = "Deadweight/Lighting/BlackwaterSunsetSkybox_Mat";
    public const string SkyboxShaderName = "Deadweight/BlackwaterSunsetSkybox";
    public const string OceanMaterialResourcePath = "Deadweight/Lighting/BlackwaterSunsetOcean_Mat";
    public const string OceanShaderName = "Deadweight/BlackwaterSunsetOcean";

    private static readonly int PropGlobalSkyZenith = Shader.PropertyToID("_BlackwaterSkyZenith");
    private static readonly int PropGlobalSkyMid = Shader.PropertyToID("_BlackwaterSkyMid");
    private static readonly int PropGlobalSkyHorizon = Shader.PropertyToID("_BlackwaterSkyHorizon");
    private static readonly int PropGlobalSunColor = Shader.PropertyToID("_BlackwaterSunColor");
    private static readonly int PropGlobalSunDir = Shader.PropertyToID("_BlackwaterSunDir");
    private static readonly int PropGlobalWaterDeep = Shader.PropertyToID("_BlackwaterWaterDeep");
    private static readonly int PropGlobalWaterShallow = Shader.PropertyToID("_BlackwaterWaterShallow");
    private static readonly int PropGlobalFogColor = Shader.PropertyToID("_BlackwaterFogColor");
    private static readonly int PropGlobalFogSunColor = Shader.PropertyToID("_BlackwaterFogSunColor");
    private static readonly int PropGlobalAtmoParams = Shader.PropertyToID("_BlackwaterAtmosphereParams");

    private static readonly int PropZenithColor = Shader.PropertyToID("_ZenithColor");
    private static readonly int PropMidSkyColor = Shader.PropertyToID("_MidSkyColor");
    private static readonly int PropHorizonColor = Shader.PropertyToID("_HorizonColor");
    private static readonly int PropHorizonGlowColor = Shader.PropertyToID("_HorizonGlowColor");
    private static readonly int PropGroundColor = Shader.PropertyToID("_GroundColor");
    private static readonly int PropSkyTint = Shader.PropertyToID("_SkyTint");
    private static readonly int PropSunColor = Shader.PropertyToID("_SunColor");
    private static readonly int PropSunHaloColor = Shader.PropertyToID("_SunHaloColor");
    private static readonly int PropSunSize = Shader.PropertyToID("_SunSize");
    private static readonly int PropSunSizeConvergence = Shader.PropertyToID("_SunSizeConvergence");
    private static readonly int PropSunIntensity = Shader.PropertyToID("_SunIntensity");
    private static readonly int PropSunDirOverride = Shader.PropertyToID("_SunDirOverride");
    private static readonly int PropCloudColorLit = Shader.PropertyToID("_CloudColorLit");
    private static readonly int PropCloudColorRim = Shader.PropertyToID("_CloudColorRim");
    private static readonly int PropCloudColorDark = Shader.PropertyToID("_CloudColorDark");
    private static readonly int PropCloudCoverage = Shader.PropertyToID("_CloudCoverage");
    private static readonly int PropCloudDensity = Shader.PropertyToID("_CloudDensity");
    private static readonly int PropCloudSpeed = Shader.PropertyToID("_CloudSpeed");
    private static readonly int PropAtmosphereThickness = Shader.PropertyToID("_AtmosphereThickness");
    private static readonly int PropHorizonHazePower = Shader.PropertyToID("_HorizonHazePower");
    private static readonly int PropHorizonHazeIntensity = Shader.PropertyToID("_HorizonHazeIntensity");
    private static readonly int PropStarIntensity = Shader.PropertyToID("_StarIntensity");
    private static readonly int PropExposure = Shader.PropertyToID("_Exposure");

    public struct AtmosphereState
    {
        // Directional Sun Light (illumination angle) & Visible Skybox Sun angle
        public Quaternion sunRotation;
        public Quaternion skyboxSunRotation;
        public Color sunLightColor;
        public float sunLightIntensity;
        public float shadowStrength;

        // 3-Tone Trilight Ambient & Skybox Reflections
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        public float reflectionIntensity;

        // Built-in Fog + Directional Sun-Inscattering Haze
        public float fogDensity;
        public Color fogColor;
        public Color fogSunColor;
        public float hazeStrength;
        public float sunScatterIntensity;
        public float sunScatterPower;
        public float hazeStartDistance;
        public float hazeEndDistance;

        // Procedural Sunset Skybox
        public Color skyZenith;
        public Color skyMid;
        public Color skyHorizon;
        public Color skyHorizonGlow;
        public Color skyGround;
        public Color sunDiscColor;
        public Color sunHaloColor;
        public float sunSize;
        public float sunSoftness;
        public float skySunIntensity;
        public Color cloudLit;
        public Color cloudRim;
        public Color cloudDark;
        public float cloudCoverage;
        public float cloudDensity;
        public float cloudSpeed;
        public float atmosphereThickness;
        public float horizonHazePower;
        public float horizonHazeIntensity;
        public float starIntensity;
        public float skyExposure;

        // Ocean Water Palette
        public Color waterDeep;
        public Color waterShallow;
        public float waterSpecularMult;

        // Filmic Post-FX (Bloom + ACES Grading)
        public float bloomThreshold;
        public float bloomIntensity;
        public Color bloomTint;
        public float postExposure;
        public float contrast;
        public float saturation;
        public float vignetteStrength;
        public Color shadowTint;
        public Color highlightTint;
    }

    /// <summary>
    /// Hero Golden-Crimson Oceanic Sunset matching the reference atmosphere:
    /// deep plum-burgundy zenith, warm coral-peach clouds, radiant golden-champagne horizon mist,
    /// low glowing sun on the sea horizon (+Z), rich Trilight ambient, and dark bronze-plum ocean with golden sun path.
    /// </summary>
    public static AtmosphereState CreateHeroSunset()
    {
        return new AtmosphereState
        {
            // Scene directional light at 14° elevation keeps pier, ground & characters warmly illuminated
            // while the visible skybox sun sits right on the ocean horizon (+Z, 4.2° elevation)!
            sunRotation = Quaternion.Euler(14.0f, 180f, 0f),
            skyboxSunRotation = Quaternion.Euler(4.2f, 180f, 0f),
            sunLightColor = new Color(1.00f, 0.68f, 0.40f, 1f),
            sunLightIntensity = 1.55f,
            shadowStrength = 0.64f,

            // Warm, lifted 3-tone Trilight Ambient so pier planks, rocks & characters never crush to black
            ambientSky = new Color(0.66f, 0.41f, 0.39f, 1f),
            ambientEquator = new Color(0.95f, 0.63f, 0.42f, 1f),
            ambientGround = new Color(0.36f, 0.22f, 0.20f, 1f),
            reflectionIntensity = 1.0f,

            // Thick atmospheric sunset mist so sea stacks, buoys & distant silhouettes loom in the fog
            fogDensity = 0.0165f,
            fogColor = new Color(0.56f, 0.31f, 0.24f, 1f),
            fogSunColor = new Color(0.98f, 0.72f, 0.42f, 1f),
            hazeStrength = 0.92f,
            sunScatterIntensity = 1.08f,
            sunScatterPower = 3.0f,
            hazeStartDistance = 12f,
            hazeEndDistance = 125f,

            // Balanced Sunset Skybox (rich rose-amber clouds & soft glowing sun without blinding whiteout)
            skyZenith = new Color(0.28f, 0.13f, 0.16f, 1f),
            skyMid = new Color(0.68f, 0.30f, 0.22f, 1f),
            skyHorizon = new Color(0.92f, 0.56f, 0.30f, 1f),
            skyHorizonGlow = new Color(0.98f, 0.77f, 0.48f, 1f),
            skyGround = new Color(0.22f, 0.12f, 0.12f, 1f),
            sunDiscColor = new Color(1.00f, 0.93f, 0.76f, 1f),
            sunHaloColor = new Color(0.96f, 0.56f, 0.26f, 1f),
            sunSize = 0.068f,
            sunSoftness = 4.4f,
            skySunIntensity = 1.38f,
            cloudLit = new Color(0.95f, 0.56f, 0.35f, 1f),
            cloudRim = new Color(1.00f, 0.80f, 0.50f, 1f),
            cloudDark = new Color(0.38f, 0.16f, 0.20f, 1f),
            cloudCoverage = 0.58f,
            cloudDensity = 0.88f,
            cloudSpeed = 0.0085f,
            atmosphereThickness = 1.35f,
            horizonHazePower = 8.8f,
            horizonHazeIntensity = 0.82f,
            starIntensity = 0.0f,
            skyExposure = 0.90f,

            // Readable dark rosy-bronze waves (never pitch black!) with shimmering golden sun ribbon
            waterDeep = new Color(0.21f, 0.115f, 0.125f, 1f),
            waterShallow = new Color(0.32f, 0.185f, 0.165f, 1f),
            waterSpecularMult = 0.92f,

            // Gentle warm sunset bloom + balanced filmic grading (preserves shadow visibility!)
            bloomThreshold = 1.05f,
            bloomIntensity = 0.28f,
            bloomTint = new Color(1.00f, 0.80f, 0.54f, 1f),
            postExposure = 1.12f,
            contrast = 1.01f,
            saturation = 1.06f,
            vignetteStrength = 0.18f,
            shadowTint = new Color(1.02f, 0.95f, 0.96f, 1f),
            highlightTint = new Color(1.04f, 0.96f, 0.88f, 1f)
        };
    }

    /// <summary>
    /// Crisp Coastal Morning (Morning Free Roam):
    /// Sun rises high in the EAST (Yaw 295°, Elevation 46° — completely opposite side of the sky from Sunset!),
    /// casting clear morning daylight across the harbor before Foreman Vance's shift sweeps it across to the sea horizon.
    /// </summary>
    public static AtmosphereState CreateCoastalGoldenDawn()
    {
        Quaternion morningSun = Quaternion.Euler(46.0f, 295f, 0f);
        return new AtmosphereState
        {
            sunRotation = morningSun,
            skyboxSunRotation = morningSun,
            sunLightColor = new Color(1.00f, 0.92f, 0.78f, 1f),
            sunLightIntensity = 1.48f,
            shadowStrength = 0.62f,

            ambientSky = new Color(0.56f, 0.64f, 0.76f, 1f),
            ambientEquator = new Color(0.84f, 0.76f, 0.66f, 1f),
            ambientGround = new Color(0.32f, 0.29f, 0.26f, 1f),
            reflectionIntensity = 0.95f,

            fogDensity = 0.0135f,
            fogColor = new Color(0.64f, 0.65f, 0.68f, 1f),
            fogSunColor = new Color(0.98f, 0.88f, 0.72f, 1f),
            hazeStrength = 0.78f,
            sunScatterIntensity = 0.78f,
            sunScatterPower = 3.5f,
            hazeStartDistance = 14f,
            hazeEndDistance = 140f,

            skyZenith = new Color(0.24f, 0.39f, 0.60f, 1f),
            skyMid = new Color(0.54f, 0.62f, 0.72f, 1f),
            skyHorizon = new Color(0.88f, 0.80f, 0.68f, 1f),
            skyHorizonGlow = new Color(0.98f, 0.90f, 0.76f, 1f),
            skyGround = new Color(0.22f, 0.22f, 0.23f, 1f),
            sunDiscColor = new Color(1.00f, 0.97f, 0.88f, 1f),
            sunHaloColor = new Color(1.00f, 0.86f, 0.62f, 1f),
            sunSize = 0.052f,
            sunSoftness = 5.8f,
            skySunIntensity = 1.55f,
            cloudLit = new Color(0.98f, 0.93f, 0.86f, 1f),
            cloudRim = new Color(1.00f, 0.97f, 0.88f, 1f),
            cloudDark = new Color(0.50f, 0.54f, 0.62f, 1f),
            cloudCoverage = 0.44f,
            cloudDensity = 0.72f,
            cloudSpeed = 0.007f,
            atmosphereThickness = 0.96f,
            horizonHazePower = 10.0f,
            horizonHazeIntensity = 0.68f,
            starIntensity = 0.0f,
            skyExposure = 0.96f,

            waterDeep = new Color(0.14f, 0.22f, 0.28f, 1f),
            waterShallow = new Color(0.24f, 0.34f, 0.36f, 1f),
            waterSpecularMult = 0.95f,

            bloomThreshold = 1.08f,
            bloomIntensity = 0.22f,
            bloomTint = new Color(1.00f, 0.94f, 0.82f, 1f),
            postExposure = 1.08f,
            contrast = 1.01f,
            saturation = 1.03f,
            vignetteStrength = 0.14f,
            shadowTint = new Color(0.96f, 0.98f, 1.02f, 1f),
            highlightTint = new Color(1.02f, 1.00f, 0.96f, 1f)
        };
    }

    /// <summary>
    /// Day 5 Blood Sunset: deeper molten scarlet-crimson sky & glowing ember-gold horizon.
    /// </summary>
    public static AtmosphereState CreateBloodSunset()
    {
        AtmosphereState s = CreateHeroSunset();
        s.sunRotation = Quaternion.Euler(13.0f, 180f, 0f);
        s.skyboxSunRotation = Quaternion.Euler(3.8f, 180f, 0f);
        s.sunLightColor = new Color(1.00f, 0.44f, 0.26f, 1f);
        s.sunLightIntensity = 1.32f;
        s.shadowStrength = 0.72f;

        s.ambientSky = new Color(0.52f, 0.22f, 0.24f, 1f);
        s.ambientEquator = new Color(0.82f, 0.36f, 0.26f, 1f);
        s.ambientGround = new Color(0.24f, 0.11f, 0.12f, 1f);

        s.fogDensity = 0.0215f;
        s.fogColor = new Color(0.40f, 0.14f, 0.14f, 1f);
        s.fogSunColor = new Color(0.95f, 0.46f, 0.24f, 1f);
        s.hazeStrength = 1.02f;
        s.sunScatterIntensity = 1.16f;
        s.hazeStartDistance = 10f;
        s.hazeEndDistance = 105f;

        s.skyZenith = new Color(0.19f, 0.06f, 0.08f, 1f);
        s.skyMid = new Color(0.58f, 0.16f, 0.14f, 1f);
        s.skyHorizon = new Color(0.92f, 0.40f, 0.20f, 1f);
        s.skyHorizonGlow = new Color(0.98f, 0.64f, 0.34f, 1f);
        s.skyGround = new Color(0.16f, 0.06f, 0.07f, 1f);
        s.sunDiscColor = new Color(1.00f, 0.84f, 0.62f, 1f);
        s.sunHaloColor = new Color(0.96f, 0.34f, 0.16f, 1f);
        s.cloudLit = new Color(0.92f, 0.36f, 0.22f, 1f);
        s.cloudRim = new Color(1.00f, 0.62f, 0.34f, 1f);
        s.cloudDark = new Color(0.26f, 0.08f, 0.10f, 1f);
        s.cloudCoverage = 0.64f;
        s.skyExposure = 0.88f;

        s.waterDeep = new Color(0.15f, 0.06f, 0.07f, 1f);
        s.waterShallow = new Color(0.24f, 0.10f, 0.10f, 1f);
        s.waterSpecularMult = 0.98f;

        s.bloomIntensity = 0.34f;
        s.bloomTint = new Color(1.00f, 0.56f, 0.36f, 1f);
        s.vignetteStrength = 0.30f;
        return s;
    }

    /// <summary>
    /// Day 5 Blood Dawn: unsettling bruised-crimson eastern morning before the final shift.
    /// </summary>
    public static AtmosphereState CreateBloodDawn()
    {
        AtmosphereState s = CreateCoastalGoldenDawn();
        s.sunLightColor = new Color(0.98f, 0.58f, 0.42f, 1f);
        s.sunLightIntensity = 1.24f;
        s.ambientSky = new Color(0.48f, 0.26f, 0.27f, 1f);
        s.ambientEquator = new Color(0.74f, 0.40f, 0.32f, 1f);
        s.ambientGround = new Color(0.22f, 0.13f, 0.13f, 1f);
        s.fogDensity = 0.0185f;
        s.fogColor = new Color(0.44f, 0.22f, 0.20f, 1f);
        s.fogSunColor = new Color(0.92f, 0.52f, 0.36f, 1f);
        s.hazeStrength = 0.90f;
        s.hazeStartDistance = 12f;
        s.hazeEndDistance = 120f;
        s.skyZenith = new Color(0.24f, 0.11f, 0.13f, 1f);
        s.skyMid = new Color(0.54f, 0.22f, 0.19f, 1f);
        s.skyHorizon = new Color(0.86f, 0.48f, 0.32f, 1f);
        s.skyHorizonGlow = new Color(0.96f, 0.68f, 0.46f, 1f);
        s.cloudLit = new Color(0.88f, 0.44f, 0.32f, 1f);
        s.cloudDark = new Color(0.30f, 0.13f, 0.15f, 1f);
        s.waterDeep = new Color(0.14f, 0.08f, 0.09f, 1f);
        s.waterShallow = new Color(0.24f, 0.14f, 0.13f, 1f);
        return s;
    }

    /// <summary>
    /// Atmospheric Moonlit Harbor Night (Night_TurnInRequired & Night_ReadyToSleep):
    /// readable deep indigo twilight with twinkling stars, silver moonlight shimmer on the sea,
    /// and crisp dark ambience so warm harbor lanterns pop with bloom.
    /// </summary>
    public static AtmosphereState CreateMoonlitNight()
    {
        Quaternion moonRot = Quaternion.Euler(32f, 128f, 0f);
        return new AtmosphereState
        {
            sunRotation = moonRot,
            skyboxSunRotation = moonRot,
            sunLightColor = new Color(0.62f, 0.76f, 1.00f, 1f),
            sunLightIntensity = 0.62f,
            shadowStrength = 0.52f,

            ambientSky = new Color(0.22f, 0.28f, 0.42f, 1f),
            ambientEquator = new Color(0.26f, 0.31f, 0.43f, 1f),
            ambientGround = new Color(0.12f, 0.14f, 0.19f, 1f),
            reflectionIntensity = 0.72f,

            fogDensity = 0.0240f,
            fogColor = new Color(0.09f, 0.12f, 0.18f, 1f),
            fogSunColor = new Color(0.24f, 0.33f, 0.50f, 1f),
            hazeStrength = 0.96f,
            sunScatterIntensity = 0.56f,
            sunScatterPower = 4.2f,
            hazeStartDistance = 9f,
            hazeEndDistance = 95f,

            skyZenith = new Color(0.05f, 0.07f, 0.14f, 1f),
            skyMid = new Color(0.10f, 0.14f, 0.24f, 1f),
            skyHorizon = new Color(0.18f, 0.24f, 0.36f, 1f),
            skyHorizonGlow = new Color(0.32f, 0.42f, 0.60f, 1f),
            skyGround = new Color(0.05f, 0.065f, 0.10f, 1f),
            sunDiscColor = new Color(0.86f, 0.92f, 1.00f, 1f),
            sunHaloColor = new Color(0.36f, 0.48f, 0.76f, 1f),
            sunSize = 0.042f,
            sunSoftness = 6.5f,
            skySunIntensity = 1.35f,
            cloudLit = new Color(0.24f, 0.30f, 0.44f, 1f),
            cloudRim = new Color(0.58f, 0.70f, 0.92f, 1f),
            cloudDark = new Color(0.075f, 0.095f, 0.16f, 1f),
            cloudCoverage = 0.42f,
            cloudDensity = 0.62f,
            cloudSpeed = 0.006f,
            atmosphereThickness = 0.65f,
            horizonHazePower = 7.5f,
            horizonHazeIntensity = 0.62f,
            starIntensity = 0.95f,
            skyExposure = 0.88f,

            waterDeep = new Color(0.065f, 0.095f, 0.155f, 1f),
            waterShallow = new Color(0.115f, 0.155f, 0.220f, 1f),
            waterSpecularMult = 0.78f,

            bloomThreshold = 0.95f,
            bloomIntensity = 0.32f,
            bloomTint = new Color(0.84f, 0.90f, 1.00f, 1f),
            postExposure = 1.06f,
            contrast = 1.02f,
            saturation = 1.00f,
            vignetteStrength = 0.32f,
            shadowTint = new Color(0.92f, 0.95f, 1.04f, 1f),
            highlightTint = new Color(0.98f, 0.98f, 1.02f, 1f)
        };
    }

    /// <summary>
    /// Clear, healing sunrise over calm waters when peaceRestored is true (Ending 1).
    /// </summary>
    public static AtmosphereState CreatePeacefulDawn()
    {
        AtmosphereState s = CreateCoastalGoldenDawn();
        Quaternion peacefulRot = Quaternion.Euler(26f, 225f, 0f);
        s.sunRotation = peacefulRot;
        s.skyboxSunRotation = peacefulRot;
        s.sunLightColor = new Color(1.00f, 0.92f, 0.78f, 1f);
        s.sunLightIntensity = 1.48f;
        s.ambientSky = new Color(0.56f, 0.66f, 0.80f, 1f);
        s.ambientEquator = new Color(0.90f, 0.80f, 0.68f, 1f);
        s.ambientGround = new Color(0.32f, 0.30f, 0.28f, 1f);
        s.fogDensity = 0.0075f;
        s.fogColor = new Color(0.72f, 0.70f, 0.68f, 1f);
        s.fogSunColor = new Color(1.00f, 0.90f, 0.74f, 1f);
        s.hazeStrength = 0.58f;
        s.skyZenith = new Color(0.28f, 0.46f, 0.70f, 1f);
        s.skyMid = new Color(0.62f, 0.66f, 0.76f, 1f);
        s.skyHorizon = new Color(0.96f, 0.84f, 0.66f, 1f);
        s.skyHorizonGlow = new Color(1.00f, 0.94f, 0.82f, 1f);
        s.cloudLit = new Color(1.00f, 0.94f, 0.86f, 1f);
        s.cloudDark = new Color(0.56f, 0.60f, 0.68f, 1f);
        s.waterDeep = new Color(0.14f, 0.26f, 0.36f, 1f);
        s.waterShallow = new Color(0.24f, 0.38f, 0.44f, 1f);
        s.vignetteStrength = 0.12f;
        return s;
    }

    public static AtmosphereState ApplySanityLossOverlay(AtmosphereState s, float effectiveSanityLoss, float peakFogDensity, Color peakFogColor, Color peakAmbientColor, float peakLightIntensity)
    {
        float k = Mathf.Clamp01(effectiveSanityLoss);
        if (k <= 0.001f) return s;

        s.fogDensity = Mathf.Lerp(s.fogDensity, Mathf.Max(s.fogDensity, peakFogDensity * 0.80f), k);
        s.fogColor = Color.Lerp(s.fogColor, peakFogColor, k * 0.82f);
        s.fogSunColor = Color.Lerp(s.fogSunColor, new Color(0.45f, 0.10f, 0.10f, 1f), k * 0.75f);
        s.hazeStrength = Mathf.Lerp(s.hazeStrength, 1.15f, k);
        s.hazeEndDistance = Mathf.Lerp(s.hazeEndDistance, 52f, k * 0.85f);

        s.ambientSky = Color.Lerp(s.ambientSky, peakAmbientColor, k * 0.82f);
        s.ambientEquator = Color.Lerp(s.ambientEquator, peakAmbientColor * 1.35f, k * 0.82f);
        s.ambientGround = Color.Lerp(s.ambientGround, peakAmbientColor * 0.55f, k * 0.82f);

        s.sunLightIntensity = Mathf.Lerp(s.sunLightIntensity, Mathf.Max(0.18f, peakLightIntensity), k * 0.80f);
        s.skyZenith = Color.Lerp(s.skyZenith, new Color(0.05f, 0.015f, 0.025f, 1f), k * 0.82f);
        s.skyMid = Color.Lerp(s.skyMid, new Color(0.14f, 0.03f, 0.04f, 1f), k * 0.82f);
        s.skyHorizon = Color.Lerp(s.skyHorizon, new Color(0.28f, 0.06f, 0.06f, 1f), k * 0.75f);
        s.skyExposure = Mathf.Lerp(s.skyExposure, 0.42f, k * 0.70f);
        s.waterSpecularMult = Mathf.Lerp(s.waterSpecularMult, 0.35f, k * 0.75f);
        s.vignetteStrength = Mathf.Lerp(s.vignetteStrength, 0.72f, k);
        return s;
    }

    public static AtmosphereState Lerp(AtmosphereState a, AtmosphereState b, float t)
    {
        t = Mathf.Clamp01(t);
        return new AtmosphereState
        {
            sunRotation = Quaternion.Slerp(a.sunRotation, b.sunRotation, t),
            skyboxSunRotation = Quaternion.Slerp(a.skyboxSunRotation, b.skyboxSunRotation, t),
            sunLightColor = Color.Lerp(a.sunLightColor, b.sunLightColor, t),
            sunLightIntensity = Mathf.Lerp(a.sunLightIntensity, b.sunLightIntensity, t),
            shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),

            ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
            ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
            ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
            reflectionIntensity = Mathf.Lerp(a.reflectionIntensity, b.reflectionIntensity, t),

            fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
            fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
            fogSunColor = Color.Lerp(a.fogSunColor, b.fogSunColor, t),
            hazeStrength = Mathf.Lerp(a.hazeStrength, b.hazeStrength, t),
            sunScatterIntensity = Mathf.Lerp(a.sunScatterIntensity, b.sunScatterIntensity, t),
            sunScatterPower = Mathf.Lerp(a.sunScatterPower, b.sunScatterPower, t),
            hazeStartDistance = Mathf.Lerp(a.hazeStartDistance, b.hazeStartDistance, t),
            hazeEndDistance = Mathf.Lerp(a.hazeEndDistance, b.hazeEndDistance, t),

            skyZenith = Color.Lerp(a.skyZenith, b.skyZenith, t),
            skyMid = Color.Lerp(a.skyMid, b.skyMid, t),
            skyHorizon = Color.Lerp(a.skyHorizon, b.skyHorizon, t),
            skyHorizonGlow = Color.Lerp(a.skyHorizonGlow, b.skyHorizonGlow, t),
            skyGround = Color.Lerp(a.skyGround, b.skyGround, t),
            sunDiscColor = Color.Lerp(a.sunDiscColor, b.sunDiscColor, t),
            sunHaloColor = Color.Lerp(a.sunHaloColor, b.sunHaloColor, t),
            sunSize = Mathf.Lerp(a.sunSize, b.sunSize, t),
            sunSoftness = Mathf.Lerp(a.sunSoftness, b.sunSoftness, t),
            skySunIntensity = Mathf.Lerp(a.skySunIntensity, b.skySunIntensity, t),
            cloudLit = Color.Lerp(a.cloudLit, b.cloudLit, t),
            cloudRim = Color.Lerp(a.cloudRim, b.cloudRim, t),
            cloudDark = Color.Lerp(a.cloudDark, b.cloudDark, t),
            cloudCoverage = Mathf.Lerp(a.cloudCoverage, b.cloudCoverage, t),
            cloudDensity = Mathf.Lerp(a.cloudDensity, b.cloudDensity, t),
            cloudSpeed = Mathf.Lerp(a.cloudSpeed, b.cloudSpeed, t),
            atmosphereThickness = Mathf.Lerp(a.atmosphereThickness, b.atmosphereThickness, t),
            horizonHazePower = Mathf.Lerp(a.horizonHazePower, b.horizonHazePower, t),
            horizonHazeIntensity = Mathf.Lerp(a.horizonHazeIntensity, b.horizonHazeIntensity, t),
            starIntensity = Mathf.Lerp(a.starIntensity, b.starIntensity, t),
            skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t),

            waterDeep = Color.Lerp(a.waterDeep, b.waterDeep, t),
            waterShallow = Color.Lerp(a.waterShallow, b.waterShallow, t),
            waterSpecularMult = Mathf.Lerp(a.waterSpecularMult, b.waterSpecularMult, t),

            bloomThreshold = Mathf.Lerp(a.bloomThreshold, b.bloomThreshold, t),
            bloomIntensity = Mathf.Lerp(a.bloomIntensity, b.bloomIntensity, t),
            bloomTint = Color.Lerp(a.bloomTint, b.bloomTint, t),
            postExposure = Mathf.Lerp(a.postExposure, b.postExposure, t),
            contrast = Mathf.Lerp(a.contrast, b.contrast, t),
            saturation = Mathf.Lerp(a.saturation, b.saturation, t),
            vignetteStrength = Mathf.Lerp(a.vignetteStrength, b.vignetteStrength, t),
            shadowTint = Color.Lerp(a.shadowTint, b.shadowTint, t),
            highlightTint = Color.Lerp(a.highlightTint, b.highlightTint, t)
        };
    }

    public static Material CreateOrLoadRuntimeSkyboxMaterial()
    {
        Material resMat = Resources.Load<Material>(SkyboxMaterialResourcePath);
        if (resMat != null && resMat.shader != null && resMat.shader.isSupported)
        {
            return new Material(resMat) { name = "Blackwater_SunsetSky_Runtime" };
        }

        Shader sunsetShader = Shader.Find(SkyboxShaderName);
        if (sunsetShader != null && sunsetShader.isSupported)
        {
            return new Material(sunsetShader) { name = "Blackwater_SunsetSky_Runtime" };
        }

        Shader fallback = Shader.Find("Skybox/Procedural");
        return fallback != null ? new Material(fallback) { name = "Blackwater_ProceduralSky_Fallback" } : null;
    }

    public static void ApplyToScene(
        AtmosphereState s,
        Light sunLight,
        Material skyboxMat,
        BlackwaterAtmosphereFX fx,
        bool enableFog = true,
        bool updateEnvironmentGI = false)
    {
        // 1. Proper 3-Tone Trilight Ambient Lighting & Skybox Reflections
        // (Note: do NOT assign RenderSettings.ambientLight after this, as it aliases ambientSkyColor in Unity!)
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = s.ambientSky;
        RenderSettings.ambientEquatorColor = s.ambientEquator;
        RenderSettings.ambientGroundColor = s.ambientGround;
        RenderSettings.ambientIntensity = 1.0f;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = s.reflectionIntensity;

        // 2. Built-in Fog (softened slightly so directional post-FX haze handles sunlit horizon scatter cleanly)
        if (enableFog)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
        }
        RenderSettings.fogDensity = s.fogDensity;
        RenderSettings.fogColor = s.fogColor;

        // 3. Calibrated Directional Sun Light & Soft Shadows
        Quaternion skyRot = s.skyboxSunRotation.w == 0f && s.skyboxSunRotation.x == 0f && s.skyboxSunRotation.y == 0f && s.skyboxSunRotation.z == 0f
            ? s.sunRotation
            : s.skyboxSunRotation;
        Vector3 sunDir = (-(skyRot * Vector3.forward)).normalized;
        if (sunLight != null)
        {
            sunLight.transform.rotation = s.sunRotation;
            sunLight.color = s.sunLightColor;
            sunLight.intensity = s.sunLightIntensity;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = s.shadowStrength;
            sunLight.shadowBias = 0.035f;
            sunLight.shadowNormalBias = 0.35f;
            sunLight.shadowNearPlane = 0.2f;
            RenderSettings.sun = sunLight;
        }

        // 4. Custom Sunset Skybox Material Properties
        if (skyboxMat != null)
        {
            if (skyboxMat.HasProperty(PropZenithColor)) skyboxMat.SetColor(PropZenithColor, s.skyZenith);
            if (skyboxMat.HasProperty(PropMidSkyColor)) skyboxMat.SetColor(PropMidSkyColor, s.skyMid);
            if (skyboxMat.HasProperty(PropHorizonColor)) skyboxMat.SetColor(PropHorizonColor, s.skyHorizon);
            if (skyboxMat.HasProperty(PropHorizonGlowColor)) skyboxMat.SetColor(PropHorizonGlowColor, s.skyHorizonGlow);
            if (skyboxMat.HasProperty(PropGroundColor)) skyboxMat.SetColor(PropGroundColor, s.skyGround);
            if (skyboxMat.HasProperty(PropSkyTint))
            {
                // On our custom shader _SkyTint is a neutral multiplier (white); on Unity Procedural it's the sky tint color
                bool isCustomSunset = skyboxMat.HasProperty(PropZenithColor);
                skyboxMat.SetColor(PropSkyTint, isCustomSunset ? Color.white : s.skyMid);
            }
            if (skyboxMat.HasProperty(PropSunColor)) skyboxMat.SetColor(PropSunColor, s.sunDiscColor);
            if (skyboxMat.HasProperty(PropSunHaloColor)) skyboxMat.SetColor(PropSunHaloColor, s.sunHaloColor);
            if (skyboxMat.HasProperty(PropSunSize)) skyboxMat.SetFloat(PropSunSize, s.sunSize);
            if (skyboxMat.HasProperty(PropSunSizeConvergence)) skyboxMat.SetFloat(PropSunSizeConvergence, s.sunSoftness);
            if (skyboxMat.HasProperty(PropSunIntensity)) skyboxMat.SetFloat(PropSunIntensity, s.skySunIntensity);
            if (skyboxMat.HasProperty(PropSunDirOverride)) skyboxMat.SetVector(PropSunDirOverride, new Vector4(sunDir.x, sunDir.y, sunDir.z, 1f));
            if (skyboxMat.HasProperty(PropCloudColorLit)) skyboxMat.SetColor(PropCloudColorLit, s.cloudLit);
            if (skyboxMat.HasProperty(PropCloudColorRim)) skyboxMat.SetColor(PropCloudColorRim, s.cloudRim);
            if (skyboxMat.HasProperty(PropCloudColorDark)) skyboxMat.SetColor(PropCloudColorDark, s.cloudDark);
            if (skyboxMat.HasProperty(PropCloudCoverage)) skyboxMat.SetFloat(PropCloudCoverage, s.cloudCoverage);
            if (skyboxMat.HasProperty(PropCloudDensity)) skyboxMat.SetFloat(PropCloudDensity, s.cloudDensity);
            if (skyboxMat.HasProperty(PropCloudSpeed)) skyboxMat.SetFloat(PropCloudSpeed, s.cloudSpeed);
            if (skyboxMat.HasProperty(PropAtmosphereThickness)) skyboxMat.SetFloat(PropAtmosphereThickness, s.atmosphereThickness);
            if (skyboxMat.HasProperty(PropHorizonHazePower)) skyboxMat.SetFloat(PropHorizonHazePower, s.horizonHazePower);
            if (skyboxMat.HasProperty(PropHorizonHazeIntensity)) skyboxMat.SetFloat(PropHorizonHazeIntensity, s.horizonHazeIntensity);
            if (skyboxMat.HasProperty(PropStarIntensity)) skyboxMat.SetFloat(PropStarIntensity, s.starIntensity);
            if (skyboxMat.HasProperty(PropExposure)) skyboxMat.SetFloat(PropExposure, s.skyExposure);
        }

        // 5. Global Shader Uniforms for Live Sunset Ocean Reflections & Sun Glitter Path
        Shader.SetGlobalColor(PropGlobalSkyZenith, s.skyZenith * s.skyExposure);
        Shader.SetGlobalColor(PropGlobalSkyMid, s.skyMid * s.skyExposure);
        Shader.SetGlobalColor(PropGlobalSkyHorizon, s.skyHorizonGlow * s.skyExposure);
        Shader.SetGlobalColor(PropGlobalSunColor, s.sunDiscColor);
        Shader.SetGlobalVector(PropGlobalSunDir, new Vector4(sunDir.x, sunDir.y, sunDir.z, 1f));
        Shader.SetGlobalColor(PropGlobalWaterDeep, s.waterDeep);
        Shader.SetGlobalColor(PropGlobalWaterShallow, s.waterShallow);
        Shader.SetGlobalColor(PropGlobalFogColor, s.fogColor);
        Shader.SetGlobalColor(PropGlobalFogSunColor, s.fogSunColor);
        Shader.SetGlobalVector(PropGlobalAtmoParams, new Vector4(s.fogDensity, s.sunScatterIntensity, 1f, s.waterSpecularMult));

        // 6. Camera Post-FX (Directional Atmospheric Haze, Warm Sunset Bloom & ACES Filmic Grading)
        if (fx != null)
        {
            fx.fogAwayColor = s.fogColor;
            fx.fogSunColor = s.fogSunColor;
            fx.hazeStrength = s.hazeStrength;
            fx.sunScatterIntensity = s.sunScatterIntensity;
            fx.sunScatterPower = s.sunScatterPower;
            fx.hazeStartDistance = s.hazeStartDistance;
            fx.hazeEndDistance = s.hazeEndDistance;

            fx.bloomThreshold = s.bloomThreshold;
            fx.bloomIntensity = s.bloomIntensity;
            fx.bloomTint = s.bloomTint;
            fx.postExposure = s.postExposure;
            fx.contrast = s.contrast;
            fx.saturation = s.saturation;
            fx.vignetteStrength = s.vignetteStrength;
            fx.shadowTint = s.shadowTint;
            fx.highlightTint = s.highlightTint;
        }

        if (updateEnvironmentGI)
        {
            DynamicGI.UpdateEnvironment();
        }
    }
}
