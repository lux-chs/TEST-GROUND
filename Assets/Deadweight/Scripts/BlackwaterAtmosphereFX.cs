using UnityEngine;

/// <summary>
/// Built-in Render Pipeline cinematic atmosphere, directional sun-inscattering haze,
/// warm sunset bloom, and ACES filmic tone mapping attached to the Main Camera.
/// Zero external package dependencies; runs smoothly on Windows and WebGL 2.0.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public class BlackwaterAtmosphereFX : MonoBehaviour
{
    public const string PostFxMaterialResourcePath = "Deadweight/Lighting/BlackwaterAtmospherePostFX_Mat";
    public const string PostFxShaderName = "Deadweight/BlackwaterAtmospherePostFX";

    public static BlackwaterAtmosphereFX ActiveInstance { get; private set; }

    [Header("Master Toggles")]
    public bool enableAtmosphereHaze = true;
    public bool enableSunsetBloom = true;
    public bool enableFilmicGrading = true;

    [Header("Directional Sunset Haze (Driven Live by InsanityManager)")]
    public Color fogAwayColor = new Color(0.50f, 0.25f, 0.22f, 1f);
    public Color fogSunColor = new Color(1.0f, 0.72f, 0.40f, 1f);
    [Range(0f, 1.2f)] public float hazeStrength = 0.78f;
    [Range(0f, 2f)] public float sunScatterIntensity = 1.05f;
    [Range(1.5f, 12f)] public float sunScatterPower = 3.2f;
    public float hazeStartDistance = 18f;
    public float hazeEndDistance = 215f;
    public float seaLevelY = -0.15f;
    [Range(0.01f, 0.35f)] public float heightMistFalloff = 0.055f;

    [Header("Warm Sunset Bloom")]
    [Range(0.3f, 2.2f)] public float bloomThreshold = 0.88f;
    [Range(0.1f, 1.0f)] public float bloomSoftKnee = 0.55f;
    [Range(0f, 1.6f)] public float bloomIntensity = 0.48f;
    [Range(0.8f, 3.0f)] public float bloomSpread = 1.75f;
    public Color bloomTint = new Color(1.0f, 0.84f, 0.62f, 1f);

    [Header("Filmic ACES Grading")]
    [Range(0.5f, 2.0f)] public float postExposure = 1.08f;
    [Range(0.8f, 1.35f)] public float contrast = 1.06f;
    [Range(0.6f, 1.4f)] public float saturation = 1.08f;
    [Range(0f, 1.2f)] public float vignetteStrength = 0.32f;
    [Range(0f, 0.35f)] public float filmGrainStrength = 0f;
    [Range(0f, 1.2f)] public float horrorVignettePulse = 0f;
    [Range(0f, 0.04f)] public float chromaticAberrationStrength = 0f;
    [Range(0f, 1.0f)] public float pillReliefWarmBloom = 0f;
    [Range(0f, 1.0f)] public float glitchSnapStrength = 0f;
    public Color shadowTint = new Color(0.95f, 0.88f, 0.94f, 1f);
    public Color highlightTint = new Color(1.06f, 0.98f, 0.88f, 1f);

    private Camera targetCam;
    private Material postFxMaterial;
    private readonly Vector3[] frustumCorners = new Vector3[4];

    private static readonly int PropCornerTL = Shader.PropertyToID("_FrustumCornerTL");
    private static readonly int PropCornerTR = Shader.PropertyToID("_FrustumCornerTR");
    private static readonly int PropCornerBR = Shader.PropertyToID("_FrustumCornerBR");
    private static readonly int PropCornerBL = Shader.PropertyToID("_FrustumCornerBL");
    private static readonly int PropAtmoFogColor = Shader.PropertyToID("_AtmoFogColor");
    private static readonly int PropAtmoSunFogColor = Shader.PropertyToID("_AtmoSunFogColor");
    private static readonly int PropAtmoSunDir = Shader.PropertyToID("_AtmoSunDir");
    private static readonly int PropAtmoHeightParams = Shader.PropertyToID("_AtmoHeightParams");
    private static readonly int PropBloomParams = Shader.PropertyToID("_BloomParams");
    private static readonly int PropBloomTint = Shader.PropertyToID("_BloomTint");
    private static readonly int PropBloomTex = Shader.PropertyToID("_BloomTex");
    private static readonly int PropGradeParams = Shader.PropertyToID("_GradeParams");
    private static readonly int PropShadowTint = Shader.PropertyToID("_ShadowTint");
    private static readonly int PropHighlightTint = Shader.PropertyToID("_HighlightTint");
    private static readonly int PropMemoryFxParams = Shader.PropertyToID("_MemoryFxParams");
    private static readonly int PropHorrorFxParams = Shader.PropertyToID("_HorrorFxParams");

    public static BlackwaterAtmosphereFX EnsureOnMainCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            cam = FindAnyObjectByType<Camera>();
        }
        if (cam == null) return null;

        BlackwaterAtmosphereFX fx = cam.GetComponent<BlackwaterAtmosphereFX>();
        if (fx == null)
        {
            fx = cam.gameObject.AddComponent<BlackwaterAtmosphereFX>();
        }
        return fx;
    }

    private void OnEnable()
    {
        targetCam = GetComponent<Camera>();
        if (targetCam != null)
        {
            targetCam.allowHDR = true;
            targetCam.depthTextureMode |= DepthTextureMode.Depth;
            if (targetCam.CompareTag("MainCamera") || ActiveInstance == null)
            {
                ActiveInstance = this;
            }
        }
        EnsureMaterial();
    }

    private void OnDisable()
    {
        if (ActiveInstance == this)
        {
            ActiveInstance = null;
        }
        if (postFxMaterial != null)
        {
            if (Application.isPlaying) Destroy(postFxMaterial);
            else DestroyImmediate(postFxMaterial);
            postFxMaterial = null;
        }
    }

    private bool EnsureMaterial()
    {
        if (postFxMaterial != null && postFxMaterial.shader != null && postFxMaterial.shader.isSupported)
        {
            return true;
        }

        Material resourceMat = Resources.Load<Material>(PostFxMaterialResourcePath);
        if (resourceMat != null && resourceMat.shader != null && resourceMat.shader.isSupported)
        {
            postFxMaterial = new Material(resourceMat)
            {
                name = "BlackwaterAtmospherePostFX_Runtime",
                hideFlags = HideFlags.DontSave
            };
            return true;
        }

        Shader shader = Shader.Find(PostFxShaderName);
        if (shader != null && shader.isSupported)
        {
            postFxMaterial = new Material(shader)
            {
                name = "BlackwaterAtmospherePostFX_Runtime",
                hideFlags = HideFlags.DontSave
            };
            return true;
        }

        return false;
    }

    private Vector3 ResolveSunDirection()
    {
        Vector4 globalSun = Shader.GetGlobalVector("_BlackwaterSunDir");
        if (globalSun.w > 0.5f && (globalSun.x * globalSun.x + globalSun.y * globalSun.y + globalSun.z * globalSun.z) > 0.01f)
        {
            return new Vector3(globalSun.x, globalSun.y, globalSun.z).normalized;
        }

        Light sun = RenderSettings.sun;
        if (sun != null)
        {
            return (-sun.transform.forward).normalized;
        }

        if (InsanityManager.Instance != null && InsanityManager.Instance.sunOrMoonLight != null)
        {
            return (-InsanityManager.Instance.sunOrMoonLight.transform.forward).normalized;
        }

        return new Vector3(0f, 0.08f, 1f).normalized;
    }

    private void UpdateFrustumRays()
    {
        if (targetCam == null) return;

        // CalculateFrustumCorners returns BL (0), TL (1), TR (2), BR (3) in camera local space at farClipPlane
        targetCam.CalculateFrustumCorners(
            new Rect(0f, 0f, 1f, 1f),
            targetCam.farClipPlane,
            targetCam.stereoActiveEye,
            frustumCorners);

        Transform camTf = targetCam.transform;
        Vector3 bl = camTf.TransformVector(frustumCorners[0]);
        Vector3 tl = camTf.TransformVector(frustumCorners[1]);
        Vector3 tr = camTf.TransformVector(frustumCorners[2]);
        Vector3 br = camTf.TransformVector(frustumCorners[3]);

        postFxMaterial.SetVector(PropCornerBL, new Vector4(bl.x, bl.y, bl.z, 0f));
        postFxMaterial.SetVector(PropCornerTL, new Vector4(tl.x, tl.y, tl.z, 0f));
        postFxMaterial.SetVector(PropCornerTR, new Vector4(tr.x, tr.y, tr.z, 0f));
        postFxMaterial.SetVector(PropCornerBR, new Vector4(br.x, br.y, br.z, 0f));
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        if (source == null)
        {
            Graphics.Blit(source, destination);
            return;
        }

        if (targetCam == null) targetCam = GetComponent<Camera>();
        if (targetCam == null || !EnsureMaterial())
        {
            Graphics.Blit(source, destination);
            return;
        }

        // Soften outdoor sunset mist smoothly when the camera descends into the underground Cabin Basement
        float indoorDamp = targetCam.transform.position.y < -0.8f
            ? Mathf.InverseLerp(-2.6f, -0.8f, targetCam.transform.position.y)
            : 1f;

        // Also respect RenderSettings.fog when disabled in Edit Mode
        bool hazeActive = enableAtmosphereHaze && (Application.isPlaying || RenderSettings.fog) && hazeStrength * indoorDamp > 0.002f;

        RenderTextureFormat rtFormat = targetCam.allowHDR && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
            ? RenderTextureFormat.DefaultHDR
            : source.format;

        RenderTexture working = source;
        RenderTexture atmoRt = null;

        if (hazeActive)
        {
            UpdateFrustumRays();
            Vector3 sunDir = ResolveSunDirection();

            Color awayCol = ToActiveRenderColor(fogAwayColor);
            Color sunFogCol = ToActiveRenderColor(fogSunColor);

            postFxMaterial.SetVector(PropAtmoFogColor, new Vector4(awayCol.r, awayCol.g, awayCol.b, hazeStrength * indoorDamp));
            postFxMaterial.SetVector(PropAtmoSunFogColor, new Vector4(sunFogCol.r, sunFogCol.g, sunFogCol.b, sunScatterPower));
            postFxMaterial.SetVector(PropAtmoSunDir, new Vector4(sunDir.x, sunDir.y, sunDir.z, sunScatterIntensity * indoorDamp));
            postFxMaterial.SetVector(PropAtmoHeightParams, new Vector4(hazeStartDistance, hazeEndDistance, seaLevelY, heightMistFalloff));

            atmoRt = RenderTexture.GetTemporary(source.width, source.height, 0, rtFormat);
            Graphics.Blit(working, atmoRt, postFxMaterial, 0);
            working = atmoRt;
        }

        if (!enableSunsetBloom && !enableFilmicGrading)
        {
            Graphics.Blit(working, destination);
            if (atmoRt != null) RenderTexture.ReleaseTemporary(atmoRt);
            return;
        }

        RenderTexture bloomRt = null;
        if (enableSunsetBloom && bloomIntensity > 0.002f)
        {
            int bw = Mathf.Max(64, source.width / 4);
            int bh = Mathf.Max(64, source.height / 4);
            RenderTexture blurA = RenderTexture.GetTemporary(bw, bh, 0, rtFormat);
            RenderTexture blurB = RenderTexture.GetTemporary(bw, bh, 0, rtFormat);
            blurA.filterMode = FilterMode.Bilinear;
            blurB.filterMode = FilterMode.Bilinear;

            postFxMaterial.SetVector(PropBloomParams, new Vector4(bloomThreshold, bloomSoftKnee, bloomIntensity, bloomSpread));
            postFxMaterial.SetColor(PropBloomTint, ToActiveRenderColor(bloomTint));

            // Extract HDR bright highlights -> 2 iterations of wide silky sunset Gaussian blur
            Graphics.Blit(working, blurA, postFxMaterial, 1);
            Graphics.Blit(blurA, blurB, postFxMaterial, 2);
            Graphics.Blit(blurB, blurA, postFxMaterial, 3);

            // Second wider halo pass for dreamy sunset atmosphere around the horizon sun
            postFxMaterial.SetVector(PropBloomParams, new Vector4(bloomThreshold, bloomSoftKnee, bloomIntensity, bloomSpread * 1.65f));
            Graphics.Blit(blurA, blurB, postFxMaterial, 2);
            Graphics.Blit(blurB, blurA, postFxMaterial, 3);

            RenderTexture.ReleaseTemporary(blurB);
            bloomRt = blurA;
            postFxMaterial.SetTexture(PropBloomTex, bloomRt);
        }
        else
        {
            postFxMaterial.SetVector(PropBloomParams, new Vector4(bloomThreshold, bloomSoftKnee, 0f, bloomSpread));
            postFxMaterial.SetTexture(PropBloomTex, Texture2D.blackTexture);
        }

        if (enableFilmicGrading)
        {
            postFxMaterial.SetVector(PropGradeParams, new Vector4(postExposure, contrast, saturation, vignetteStrength));
            postFxMaterial.SetColor(PropShadowTint, shadowTint);
            postFxMaterial.SetColor(PropHighlightTint, highlightTint);
            postFxMaterial.SetVector(PropMemoryFxParams, new Vector4(filmGrainStrength, Time.unscaledTime, 0f, 0f));
            postFxMaterial.SetVector(PropHorrorFxParams, new Vector4(horrorVignettePulse, chromaticAberrationStrength, pillReliefWarmBloom, glitchSnapStrength));
            Graphics.Blit(working, destination, postFxMaterial, 4);
        }
        else
        {
            postFxMaterial.SetVector(PropGradeParams, new Vector4(1f, 1f, 1f, 0f));
            postFxMaterial.SetColor(PropShadowTint, Color.white);
            postFxMaterial.SetColor(PropHighlightTint, Color.white);
            postFxMaterial.SetVector(PropMemoryFxParams, new Vector4(filmGrainStrength, Time.unscaledTime, 0f, 0f));
            postFxMaterial.SetVector(PropHorrorFxParams, new Vector4(horrorVignettePulse, chromaticAberrationStrength, pillReliefWarmBloom, glitchSnapStrength));
            Graphics.Blit(working, destination, postFxMaterial, 4);
        }

        if (bloomRt != null) RenderTexture.ReleaseTemporary(bloomRt);
        if (atmoRt != null) RenderTexture.ReleaseTemporary(atmoRt);
    }

    private static Color ToActiveRenderColor(Color c)
    {
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
    }
}
