using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// 3D Guiding Path & Mist-Wisp Trail indicator for Blackwater Harbor objectives:
/// Replaces flat screen-space arrows with a flowing spectral lantern-mist ribbon,
/// drifting directional guide motes traveling along the path toward the active objective,
/// subtle 3D rotating beacon diamonds at destination landmarks, and a clean minimal distance pill.
/// </summary>
public class ObjectiveDirectionalIndicator : MonoBehaviour
{
    private const int MaxTargets = 6;
    private const int TrailSampleCount = 44;
    private const int MoteCount = 16;
    private const float MaxTrailLength = 17.5f;
    private const float TrailStartAhead = 1.35f;

    // High-visibility psychological horror palette (obsidian-blood aura + vivid crimson-scarlet mist + pale bone-ember core)
    private static readonly Color HorrorAuraColor = new Color(0.08f, 0.01f, 0.02f, 1f);
    private static readonly Color HorrorCrimsonPrimary = new Color(0.95f, 0.11f, 0.18f, 1f);
    private static readonly Color HorrorEmberCore = new Color(1.0f, 0.76f, 0.70f, 1f);

    [Header("Trail Settings")]
    public float minShowDistance = 3.8f;
    public float trailHeightOffset = 0.96f;

    private struct ObjectiveTarget
    {
        public Vector3 worldPos;
        public string label;
        public Color color;
    }

    private readonly List<ObjectiveTarget> activeTargets = new List<ObjectiveTarget>(MaxTargets);
    private readonly List<Vector3> rawPathWaypoints = new List<Vector3>(32);
    private readonly List<Vector3> smoothedWaypoints = new List<Vector3>(64);
    private readonly List<Vector3> cachedCabinWaypoints = new List<Vector3>(32);
    private readonly List<Vector3> tempOutdoorRoute = new List<Vector3>(24);
    private readonly Vector3[] trailPoints = new Vector3[TrailSampleCount];
    private readonly float[] smoothedHeights = new float[TrailSampleCount];
    private Vector3 lastPathQueryPlayerPos = new Vector3(9999f, 0f, 9999f);
    private Vector3 lastPathQueryTargetPos = new Vector3(9999f, 0f, 9999f);
    private int lastPathQueryMode = -1;
    private bool lastPathRoutedToMainDoorOut;
    private float nextPathQueryTime;

    // 3D World Trail Visuals
    private GameObject trailRoot;
    private LineRenderer shadowAuraRibbon;
    private LineRenderer primaryRibbon;
    private LineRenderer innerCoreRibbon;
    private Material shadowAuraMaterial;
    private Material ribbonMaterial;
    private Material coreMaterial;
    private Material moteMaterial;
    private Material beaconMaterial;
    private Texture2D proceduralStreakTex;
    private readonly Transform[] motes = new Transform[MoteCount];
    private readonly Renderer[] moteRenderers = new Renderer[MoteCount];
    private readonly Transform[] destinationBeacons = new Transform[MaxTargets];
    private readonly Renderer[] beaconRenderers = new Renderer[MaxTargets];
    private readonly Transform[] beaconPillars = new Transform[MaxTargets];
    private readonly Renderer[] pillarRenderers = new Renderer[MaxTargets];

    // Compact minimal HUD distance tag (centered right below the top Objective bar — no screen arrows)
    private GameObject distancePillRoot;
    private CanvasGroup distancePillGroup;
    private Image distanceDotImg;
    private TextMeshProUGUI distanceLabel;

    // Scene reference cache
    private HarborNPC[] cachedNpcs;
    private float nextNpcCacheTime;
    private SleepBedZone cachedBedZone;
    private RectTransform distancePillRect;
    private RectTransform cachedObjectivePanelRect;
    private BasementDoor cachedBasementDoor;
    private BasicBehaviour cachedPlayer;
    private bool trailVisible;
    private float trailFadeAlpha;

    void Awake()
    {
        BuildDistancePillUI();
        Build3DGuidingTrail();
    }

    void OnDisable()
    {
        // Critical: trailRoot lives at scene root (not under DeadweightHUD), so hiding the HUD during a cutscene
        // must immediately deactivate all floating red diamond markers, vertical beams, and mist ribbons!
        SetAllTrailVisualsActive(false);
    }

    public static void HideAllImmediate()
    {
        ObjectiveDirectionalIndicator[] all = FindObjectsByType<ObjectiveDirectionalIndicator>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null)
            {
                all[i].SetAllTrailVisualsActive(false);
            }
        }
        GameObject trailObj = GameObject.Find("Blackwater_ObjectiveMistTrail");
        if (trailObj != null && trailObj.activeSelf)
        {
            trailObj.SetActive(false);
        }
    }

    void OnDestroy()
    {
        if (trailRoot != null) Destroy(trailRoot);
        if (shadowAuraMaterial != null) Destroy(shadowAuraMaterial);
        if (ribbonMaterial != null) Destroy(ribbonMaterial);
        if (coreMaterial != null) Destroy(coreMaterial);
        if (moteMaterial != null) Destroy(moteMaterial);
        if (beaconMaterial != null) Destroy(beaconMaterial);
        if (proceduralStreakTex != null) Destroy(proceduralStreakTex);
    }

    private void BuildDistancePillUI()
    {
        distancePillRoot = new GameObject("ObjectiveTrailDistancePill", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        distancePillRoot.transform.SetParent(transform, false);
        RectTransform rt = distancePillRoot.GetComponent<RectTransform>();
        distancePillRect = rt;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -72f);
        rt.sizeDelta = new Vector2(310f, 26f);

        Image bg = distancePillRoot.GetComponent<Image>();
        bg.color = new Color(0.04f, 0.06f, 0.09f, 0.72f);
        bg.raycastTarget = false;

        distancePillGroup = distancePillRoot.GetComponent<CanvasGroup>();
        distancePillGroup.interactable = false;
        distancePillGroup.blocksRaycasts = false;
        distancePillGroup.alpha = 0f;

        GameObject dotObj = new GameObject("AccentDiamond", typeof(RectTransform), typeof(Image));
        dotObj.transform.SetParent(distancePillRoot.transform, false);
        RectTransform dotRt = dotObj.GetComponent<RectTransform>();
        dotRt.anchorMin = new Vector2(0f, 0.5f);
        dotRt.anchorMax = new Vector2(0f, 0.5f);
        dotRt.pivot = new Vector2(0.5f, 0.5f);
        dotRt.anchoredPosition = new Vector2(18f, 0f);
        dotRt.sizeDelta = new Vector2(9f, 9f);
        dotRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
        distanceDotImg = dotObj.GetComponent<Image>();
        distanceDotImg.color = new Color(0.75f, 0.92f, 0.88f, 0.95f);
        distanceDotImg.raycastTarget = false;

        GameObject lblObj = new GameObject("DistanceText", typeof(RectTransform), typeof(TextMeshProUGUI));
        lblObj.transform.SetParent(distancePillRoot.transform, false);
        RectTransform lblRt = lblObj.GetComponent<RectTransform>();
        lblRt.anchorMin = Vector2.zero;
        lblRt.anchorMax = Vector2.one;
        lblRt.offsetMin = new Vector2(32f, 0f);
        lblRt.offsetMax = new Vector2(-12f, 0f);
        distanceLabel = lblObj.GetComponent<TextMeshProUGUI>();
        distanceLabel.fontSize = 13f;
        distanceLabel.fontStyle = FontStyles.Bold;
        distanceLabel.characterSpacing = 1.6f;
        distanceLabel.alignment = TextAlignmentOptions.MidlineLeft;
        distanceLabel.textWrappingMode = TextWrappingModes.NoWrap;
        distanceLabel.color = new Color(0.90f, 0.94f, 0.95f, 0.95f);
        distanceLabel.raycastTarget = false;

        distancePillRoot.SetActive(false);
    }

    private void Build3DGuidingTrail()
    {
        trailRoot = new GameObject("Blackwater_ObjectiveMistTrail");

        Shader trailShader = Shader.Find("Sprites/Default");
        if (trailShader == null) trailShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (trailShader == null) trailShader = Shader.Find("Unlit/Color");

        proceduralStreakTex = GenerateHorrorTrailTexture();

        shadowAuraMaterial = new Material(trailShader) { name = "ObjectiveHorrorAura_Mat" };
        shadowAuraMaterial.color = Color.white;
        shadowAuraMaterial.mainTexture = proceduralStreakTex;

        ribbonMaterial = new Material(trailShader) { name = "ObjectiveHorrorRibbon_Mat" };
        ribbonMaterial.color = Color.white;
        ribbonMaterial.mainTexture = proceduralStreakTex;

        coreMaterial = new Material(trailShader) { name = "ObjectiveHorrorCore_Mat" };
        coreMaterial.color = Color.white;
        coreMaterial.mainTexture = proceduralStreakTex;

        Shader unlitObjShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitObjShader == null) unlitObjShader = Shader.Find("Sprites/Default");
        moteMaterial = new Material(unlitObjShader) { name = "ObjectiveHorrorWisp_Mat" };
        ConfigureTransparentMaterial(moteMaterial, new Color(1.0f, 0.24f, 0.28f, 0.94f));
        beaconMaterial = new Material(unlitObjShader) { name = "ObjectiveBeacon_Mat" };
        ConfigureTransparentMaterial(beaconMaterial, new Color(0.95f, 0.14f, 0.20f, 0.80f));

        // 0. Dark obsidian-crimson backing aura so the horror ribbon pops sharply against bright wood & sunset water
        GameObject auraObj = new GameObject("DarkShadowAuraRibbon");
        auraObj.transform.SetParent(trailRoot.transform, false);
        shadowAuraRibbon = auraObj.AddComponent<LineRenderer>();
        ConfigureRibbonRenderer(shadowAuraRibbon, shadowAuraMaterial, 0.34f, 0.08f, tileTexture: true);
        shadowAuraRibbon.sortingOrder = 1;

        // 1. Primary vivid blood-crimson Genshin-style flowing ribbon
        GameObject ribbonObj = new GameObject("OuterMistRibbon");
        ribbonObj.transform.SetParent(trailRoot.transform, false);
        primaryRibbon = ribbonObj.AddComponent<LineRenderer>();
        ConfigureRibbonRenderer(primaryRibbon, ribbonMaterial, 0.19f, 0.045f, tileTexture: true);
        primaryRibbon.sortingOrder = 2;

        // 2. Crisp glowing inner ember-vein filament
        GameObject coreObj = new GameObject("InnerLanternFilament");
        coreObj.transform.SetParent(trailRoot.transform, false);
        innerCoreRibbon = coreObj.AddComponent<LineRenderer>();
        ConfigureRibbonRenderer(innerCoreRibbon, coreMaterial, 0.055f, 0.014f, tileTexture: true);
        innerCoreRibbon.sortingOrder = 3;

        // 3. Sleek directional Genshin-style flowing spectral wisps aligned tangent to the curve
        for (int i = 0; i < MoteCount; i++)
        {
            GameObject moteObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moteObj.name = $"GuideWisp_{i}";
            Collider c = moteObj.GetComponent<Collider>();
            if (c != null) Destroy(c);
            moteObj.transform.SetParent(trailRoot.transform, false);
            moteObj.transform.localScale = new Vector3(0.05f, 0.05f, 0.28f);

            Renderer r = moteObj.GetComponent<Renderer>();
            r.sharedMaterial = new Material(moteMaterial);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            moteObj.SetActive(false);

            motes[i] = moteObj.transform;
            moteRenderers[i] = r;
        }

        // 4. Destination horror beacons (pulsing crimson diamond + spectral pillar at targets)
        for (int i = 0; i < MaxTargets; i++)
        {
            GameObject bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bObj.name = $"DestinationBeacon_{i}";
            Collider bc = bObj.GetComponent<Collider>();
            if (bc != null) Destroy(bc);
            bObj.transform.SetParent(trailRoot.transform, false);
            bObj.transform.localScale = new Vector3(0.24f, 0.44f, 0.24f);
            Renderer br = bObj.GetComponent<Renderer>();
            br.sharedMaterial = new Material(beaconMaterial);
            br.shadowCastingMode = ShadowCastingMode.Off;
            br.receiveShadows = false;
            bObj.SetActive(false);
            destinationBeacons[i] = bObj.transform;
            beaconRenderers[i] = br;

            GameObject pObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pObj.name = $"DestinationMistPillar_{i}";
            Collider pc = pObj.GetComponent<Collider>();
            if (pc != null) Destroy(pc);
            pObj.transform.SetParent(trailRoot.transform, false);
            pObj.transform.localScale = new Vector3(0.11f, 2.2f, 0.11f);
            Renderer pr = pObj.GetComponent<Renderer>();
            pr.sharedMaterial = new Material(beaconMaterial);
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pObj.SetActive(false);
            beaconPillars[i] = pObj.transform;
            pillarRenderers[i] = pr;
        }

        trailRoot.SetActive(false);
    }

    private static Texture2D GenerateHorrorTrailTexture()
    {
        const int w = 128;
        const int h = 64;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "Deadweight_HorrorTrailStreak",
            wrapModeU = TextureWrapMode.Repeat,
            wrapModeV = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = (y + 0.5f) / h;
            float distFromCenter = Mathf.Abs(v - 0.5f) * 2f; // 0 at center, 1 at edge
            float softEdge = Mathf.Pow(Mathf.Clamp01(1f - distFromCenter), 1.75f);
            float coreBeam = Mathf.Exp(-distFromCenter * distFromCenter * 8.5f);

            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                // Seamless horizontal wispy flow streaks (tileable period 2*PI)
                float a = u * Mathf.PI * 2f;
                float streak1 = 0.65f + 0.35f * Mathf.Sin(a * 2f + Mathf.Sin(a) * 1.4f + (v - 0.5f) * 4.5f);
                float streak2 = 0.72f + 0.28f * Mathf.Cos(a * 3f - (v - 0.5f) * 6.0f);
                float alpha = Mathf.Clamp01((softEdge * streak1 * streak2) * 0.85f + coreBeam * 0.55f);
                pixels[y * w + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private static void ConfigureRibbonRenderer(LineRenderer lr, Material mat, float midWidth, float tipWidth, bool tileTexture = false)
    {
        lr.useWorldSpace = true;
        lr.positionCount = TrailSampleCount;
        lr.sharedMaterial = mat;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.numCapVertices = 5;
        lr.numCornerVertices = 5;
        lr.alignment = LineAlignment.View;
        lr.textureMode = tileTexture ? LineTextureMode.Tile : LineTextureMode.Stretch;

        AnimationCurve widthCurve = new AnimationCurve(
            new Keyframe(0f, tipWidth),
            new Keyframe(0.14f, midWidth),
            new Keyframe(0.72f, midWidth * 0.78f),
            new Keyframe(1f, 0.01f));
        lr.widthCurve = widthCurve;
        lr.widthMultiplier = 1f;
    }

    private static void ConfigureTransparentMaterial(Material mat, Color col)
    {
        if (mat == null) return;
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 3000;
    }

    void LateUpdate()
    {
        bool hideAll = BlackwaterInputGuard.IsUiBlockingGameplay
            || BlackwaterInputGuard.IsCutsceneActive
            || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
            || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive);

        Camera cam = Camera.main;
        if (hideAll || cam == null)
        {
            SetAllTrailVisualsActive(false);
            return;
        }

        if (Time.unscaledTime >= nextNpcCacheTime || cachedNpcs == null)
        {
            cachedNpcs = FindObjectsByType<HarborNPC>();
            cachedBedZone = FindAnyObjectByType<SleepBedZone>();
            cachedBasementDoor = FindAnyObjectByType<BasementDoor>();
            cachedPlayer = FindAnyObjectByType<BasicBehaviour>();
            nextNpcCacheTime = Time.unscaledTime + 2.0f;
        }

        GatherActiveObjectiveTargets();

        Vector3 refPos = cachedPlayer != null ? cachedPlayer.transform.position : cam.transform.position;
        Vector3 playerFwd = cachedPlayer != null ? cachedPlayer.transform.forward : cam.transform.forward;
        playerFwd.y = 0f;
        if (playerFwd.sqrMagnitude < 0.001f) playerFwd = Vector3.forward;
        playerFwd.Normalize();

        // Pick primary active target (first valid target further than minShowDistance)
        int primaryIndex = -1;
        float primaryDist = 0f;
        for (int i = 0; i < activeTargets.Count; i++)
        {
            Vector3 delta = activeTargets[i].worldPos - refPos;
            float d = new Vector2(delta.x, delta.z).magnitude;
            if (d >= minShowDistance)
            {
                primaryIndex = i;
                primaryDist = d;
                break;
            }
        }

        if (primaryIndex < 0)
        {
            trailFadeAlpha = Mathf.MoveTowards(trailFadeAlpha, 0f, Time.unscaledDeltaTime * 3.5f);
            if (trailFadeAlpha <= 0.01f)
            {
                SetAllTrailVisualsActive(false);
                return;
            }
        }
        else
        {
            trailFadeAlpha = Mathf.MoveTowards(trailFadeAlpha, 1f, Time.unscaledDeltaTime * 3.0f);
        }

        if (primaryIndex >= 0)
        {
            if (trailRoot != null && !trailRoot.activeSelf) trailRoot.SetActive(true);
            trailVisible = true;

            ObjectiveTarget primary = activeTargets[primaryIndex];
            UpdateSpectralRibbonAndMotes(refPos, playerFwd, primary, primaryDist);
            UpdateDestinationBeacons(refPos);
            UpdateDistancePill(primary, primaryDist);
        }
        else
        {
            SetAllTrailVisualsActive(false);
        }
    }

    private void UpdateSpectralRibbonAndMotes(Vector3 playerPos, Vector3 playerFwd, ObjectiveTarget target, float flatDist)
    {
        float time = Time.time;

        // 1. Build obstacle-aware & doorway-aware coarse waypoints (never cuts through cabin walls or spikes into ceilings!)
        BuildGuidingWaypoints(playerPos, playerFwd, target.worldPos, rawPathWaypoints);
        if (rawPathWaypoints.Count < 2) return;

        // 2. Round corners with convex-hull-safe filleting (zero Catmull-Rom overshoot into walls/fridge/doors!)
        BuildCornerRoundedPolyline(rawPathWaypoints, smoothedWaypoints);
        if (smoothedWaypoints.Count < 2) return;

        // 3. Slice polyline cleanly from TrailStartAhead along the wall-safe curve up to MaxTrailLength ahead
        float totalLen = ComputePolylineLength(smoothedWaypoints);
        if (totalLen < 0.8f) return;

        float startOffset = Mathf.Min(TrailStartAhead, totalLen * 0.25f);
        float endDist = Mathf.Min(totalLen, startOffset + MaxTrailLength);
        float activeSpan = endDist - startOffset;
        if (activeSpan < 0.55f) return;

        // First pass: evaluate XZ positions and ceiling-safe floor heights
        for (int i = 0; i < TrailSampleCount; i++)
        {
            float u = i / (float)(TrailSampleCount - 1);
            float distAlong = startOffset + u * activeSpan;
            Vector3 splinePt = EvaluatePolylineAtDistance(smoothedWaypoints, distAlong);
            float approxFloorY = Mathf.Lerp(playerPos.y, target.worldPos.y, Mathf.Clamp01(distAlong / Mathf.Max(1f, totalLen)));
            smoothedHeights[i] = SampleGroundOrWaterHeight(splinePt, approxFloorY);
            trailPoints[i] = splinePt;
        }

        // Second pass: 2-iteration height smoothing so transitions over thresholds/steps are liquid smooth
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 1; i < TrailSampleCount - 1; i++)
            {
                smoothedHeights[i] = smoothedHeights[i - 1] * 0.25f + smoothedHeights[i] * 0.50f + smoothedHeights[i + 1] * 0.25f;
            }
        }

        // Third pass: subtle Genshin-style vertical/lateral breath (kept tight indoors so it never brushes walls/furniture)
        bool indoors = CabinNavigationGrid.HasValidGrid
            && CabinNavigationGrid.IsPositionInsideCabinFootprint(playerPos, extraPadding: 0.15f);
        float swayAmp = indoors ? 0.03f : 0.08f;
        float liftAmp = indoors ? 0.05f : 0.08f;

        for (int i = 0; i < TrailSampleCount; i++)
        {
            float u = i / (float)(TrailSampleCount - 1);
            float env = Mathf.Sin(u * Mathf.PI);

            Vector3 prev = trailPoints[Mathf.Max(0, i - 1)];
            Vector3 next = trailPoints[Mathf.Min(TrailSampleCount - 1, i + 1)];
            Vector3 tangent = next - prev;
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 0.0001f) tangent = playerFwd;
            tangent.Normalize();
            Vector3 localSide = Vector3.Cross(Vector3.up, tangent).normalized;

            float sway = Mathf.Sin(u * 4.5f - time * 2.8f) * swayAmp * env;
            float lift = Mathf.Cos(u * 5.0f - time * 3.2f) * liftAmp * env;

            Vector3 p = trailPoints[i] + localSide * sway;
            p.y = smoothedHeights[i] + trailHeightOffset + lift;
            trailPoints[i] = p;
        }

        // Scroll wispy ribbon texture continuously forward along the path (Genshin wind-stream effect)
        if (shadowAuraMaterial != null) shadowAuraMaterial.mainTextureOffset = new Vector2(-time * 0.72f, 0f);
        if (ribbonMaterial != null) ribbonMaterial.mainTextureOffset = new Vector2(-time * 1.35f, 0f);
        if (coreMaterial != null) coreMaterial.mainTextureOffset = new Vector2(-time * 2.05f, 0f);

        shadowAuraRibbon.SetPositions(trailPoints);
        primaryRibbon.SetPositions(trailPoints);
        innerCoreRibbon.SetPositions(trailPoints);

        // Traveling horror blood-crimson surge racing forward toward the objective
        float pulsePos = Mathf.Repeat(time * 0.62f, 1.0f);
        float alphaScale = trailFadeAlpha * (0.88f + 0.12f * Mathf.Sin(time * 2.6f));

        Color horrorCrimson = Color.Lerp(HorrorCrimsonPrimary, target.color, 0.18f);
        shadowAuraRibbon.colorGradient = BuildTravelingMistGradient(HorrorAuraColor, pulsePos, 0.62f * alphaScale, 0.86f * alphaScale, whitenPeak: false);
        primaryRibbon.colorGradient = BuildTravelingMistGradient(horrorCrimson, pulsePos, 0.64f * alphaScale, 0.98f * alphaScale, whitenPeak: true);
        innerCoreRibbon.colorGradient = BuildTravelingMistGradient(HorrorEmberCore, pulsePos, 0.56f * alphaScale, 1.0f * alphaScale, whitenPeak: true);

        // Flow sleek directional crimson-ember streaks forward along the spline (Genshin wind motes, horror-tinted)
        for (int i = 0; i < MoteCount; i++)
        {
            Transform m = motes[i];
            Renderer r = moteRenderers[i];
            if (m == null || r == null) continue;

            if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);

            float phase = Mathf.Repeat((i / (float)MoteCount) + time * 0.42f, 1f);
            Vector3 samplePos = SamplePolyline(trailPoints, phase);
            Vector3 aheadPos = SamplePolyline(trailPoints, Mathf.Min(1f, phase + 0.03f));
            Vector3 segDir = aheadPos - samplePos;
            if (segDir.sqrMagnitude < 0.0001f) segDir = playerFwd;
            segDir.Normalize();
            Vector3 segSide = Vector3.Cross(Vector3.up, segDir).normalized;
            if (segSide.sqrMagnitude < 0.001f) segSide = Vector3.right;

            float env = Mathf.Sin(phase * Mathf.PI);
            float orbitAngle = time * 4.2f + i * 1.45f;
            float orbitRad = 0.10f * env;
            Vector3 offset = segSide * (Mathf.Cos(orbitAngle) * orbitRad) + Vector3.up * (Mathf.Sin(orbitAngle) * orbitRad * 0.65f);

            m.position = samplePos + offset;
            m.rotation = Quaternion.LookRotation(segDir, Vector3.up);

            float thickness = (0.032f + 0.028f * env) * (0.88f + 0.18f * Mathf.Sin(time * 6.5f + i));
            float streakLen = 0.22f + 0.26f * env;
            m.localScale = new Vector3(thickness, thickness, streakLen);

            Color mc = Color.Lerp(horrorCrimson, HorrorEmberCore, 0.35f + 0.50f * env);
            mc.a = env * 0.96f * trailFadeAlpha;
            SetMaterialColor(r.sharedMaterial, mc);
        }
    }

    private void BuildGuidingWaypoints(Vector3 playerPos, Vector3 playerFwd, Vector3 targetWorldPos, List<Vector3> outPts)
    {
        outPts.Clear();

        bool hasCabinGrid = CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.HasMainDoor;
        bool playerOutsideMainDoor = hasCabinGrid && CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(playerPos, 0.45f);
        bool playerInCabin = hasCabinGrid
                             && !playerOutsideMainDoor
                             && CabinNavigationGrid.IsPositionInsideCabinFootprint(playerPos, extraPadding: 0.05f);
        bool targetInCabin = hasCabinGrid
                             && !CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(targetWorldPos, 0.45f)
                             && CabinNavigationGrid.IsPositionInsideCabinFootprint(targetWorldPos, extraPadding: 0.05f);
        bool outsideNeedsCabinDetour = hasCabinGrid
                                       && !playerInCabin
                                       && !targetInCabin
                                       && CabinNavigationGrid.IsPositionInGridBounds(playerPos)
                                       && CabinNavigationGrid.DoesSegmentIntersectCabinInterior(playerPos, targetWorldPos, 0.35f);

        int pathMode = playerInCabin ? (targetInCabin ? 1 : 2)
                     : (targetInCabin ? 3 : (outsideNeedsCabinDetour ? 4 : 0));

        if (pathMode != 0)
        {
            bool needRefresh = Time.unscaledTime >= nextPathQueryTime
                               || pathMode != lastPathQueryMode
                               || (playerPos - lastPathQueryPlayerPos).sqrMagnitude > 0.09f
                               || (targetWorldPos - lastPathQueryTargetPos).sqrMagnitude > 0.36f
                               || cachedCabinWaypoints.Count == 0;
            if (needRefresh)
            {
                nextPathQueryTime = Time.unscaledTime + 0.14f;
                lastPathQueryPlayerPos = playerPos;
                lastPathQueryTargetPos = targetWorldPos;
                lastPathQueryMode = pathMode;
                lastPathRoutedToMainDoorOut = false;
                cachedCabinWaypoints.Clear();

                Vector3 navStart;
                Vector3 navGoal;
                if (pathMode == 4)
                {
                    // Outdoors right beside the cabin with the cabin blocking direct line-of-sight -> route around exterior walls
                    navStart = playerPos;
                    navGoal = targetWorldPos; // WorldToGridClamped projects distant targets onto the exterior grid edge
                }
                else
                {
                    navStart = playerInCabin || CabinNavigationGrid.IsPositionInGridBounds(playerPos)
                        ? playerPos
                        : CabinNavigationGrid.MainDoorOutsideApproachWorld;

                    if (targetInCabin || CabinNavigationGrid.IsPositionInGridBounds(targetWorldPos))
                    {
                        navGoal = targetWorldPos;
                    }
                    else
                    {
                        navGoal = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                        lastPathRoutedToMainDoorOut = true;
                    }
                }

                CabinNavigationGrid.TryFindPath(navStart, navGoal, cachedCabinWaypoints);
            }

            if (cachedCabinWaypoints.Count > 0)
            {
                // Always start the raw polyline at playerPos (the arc-length slicer advances cleanly by TrailStartAhead)
                outPts.Add(playerPos);

                // If player is outside the cabin grid heading inside, connect player -> exterior door approach -> interior path
                if (pathMode == 3 && !CabinNavigationGrid.IsPositionInGridBounds(playerPos))
                {
                    Vector3 doorOut = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                    if (Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(doorOut.x, doorOut.z)) > 0.6f)
                    {
                        outPts.Add(doorOut);
                    }
                }

                // Skip any stale leading waypoint that the moving player has already reached or passed
                int firstWpIdx = 0;
                while (firstWpIdx < cachedCabinWaypoints.Count)
                {
                    Vector3 wp = cachedCabinWaypoints[firstWpIdx];
                    float wpDist = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(wp.x, wp.z));
                    if (wpDist < 0.45f)
                    {
                        firstWpIdx++;
                        continue;
                    }
                    if (firstWpIdx + 1 < cachedCabinWaypoints.Count)
                    {
                        Vector3 nextWp = cachedCabinWaypoints[firstWpIdx + 1];
                        Vector2 seg = new Vector2(nextWp.x - wp.x, nextWp.z - wp.z);
                        Vector2 toPlayer = new Vector2(playerPos.x - wp.x, playerPos.z - wp.z);
                        if (seg.sqrMagnitude > 0.01f && Vector2.Dot(toPlayer, seg) > 0f && wpDist < 1.15f)
                        {
                            firstWpIdx++;
                            continue;
                        }
                    }
                    break;
                }

                for (int i = firstWpIdx; i < cachedCabinWaypoints.Count; i++)
                {
                    Vector3 wp = cachedCabinWaypoints[i];
                    if (Vector2.Distance(new Vector2(outPts[outPts.Count - 1].x, outPts[outPts.Count - 1].z), new Vector2(wp.x, wp.z)) > 0.35f)
                    {
                        outPts.Add(wp);
                    }
                }

                // If we routed out through the Main Door toward a distant outdoor objective, follow the town road & store doors cleanly!
                if (lastPathRoutedToMainDoorOut)
                {
                    Vector3 doorOut = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                    if (Vector2.Distance(new Vector2(outPts[outPts.Count - 1].x, outPts[outPts.Count - 1].z), new Vector2(doorOut.x, doorOut.z)) > 0.6f)
                    {
                        outPts.Add(doorOut);
                    }
                    if (!targetInCabin && HarborPathwayBuilder.TryBuildOutdoorTownRoute(doorOut, targetWorldPos, tempOutdoorRoute))
                    {
                        for (int i = 0; i < tempOutdoorRoute.Count; i++)
                        {
                            Vector3 owp = tempOutdoorRoute[i];
                            if (Vector2.Distance(new Vector2(outPts[outPts.Count - 1].x, outPts[outPts.Count - 1].z), new Vector2(owp.x, owp.z)) > 0.55f)
                            {
                                outPts.Add(owp);
                            }
                        }
                    }
                }
                else if (!targetInCabin)
                {
                    if (Vector2.Distance(new Vector2(outPts[outPts.Count - 1].x, outPts[outPts.Count - 1].z), new Vector2(targetWorldPos.x, targetWorldPos.z)) > 0.6f)
                    {
                        outPts.Add(targetWorldPos);
                    }
                }

                if (outPts.Count >= 2) return;
                outPts.Clear();
            }
        }
        else
        {
            lastPathQueryMode = 0;
        }

        // Outdoors path: use the live town road & store-doorway router so the ribbon NEVER cuts through Cabin_House or store walls!
        outPts.Add(playerPos);

        bool onBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool inOpenSea = onBoat || playerPos.z > BlackwaterWaterPhysics.ShorelineZ + 2.5f;
        if (!inOpenSea && HarborPathwayBuilder.TryBuildOutdoorTownRoute(playerPos, targetWorldPos, tempOutdoorRoute))
        {
            for (int i = 0; i < tempOutdoorRoute.Count; i++)
            {
                Vector3 wp = tempOutdoorRoute[i];
                if (Vector2.Distance(new Vector2(outPts[outPts.Count - 1].x, outPts[outPts.Count - 1].z), new Vector2(wp.x, wp.z)) > 0.55f)
                {
                    outPts.Add(wp);
                }
            }
            if (outPts.Count >= 2) return;
        }

        bool playerOnPier = playerPos.z > 7.4f && Mathf.Abs(playerPos.x) < 2.6f;
        bool targetOnPier = targetWorldPos.z > 7.4f && Mathf.Abs(targetWorldPos.x) < 2.6f;
        if (!inOpenSea && playerOnPier != targetOnPier)
        {
            Vector3 pierGate = new Vector3(0f, 0.48f, 6.2f);
            if (Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(pierGate.x, pierGate.z)) > 1.2f)
            {
                outPts.Add(pierGate);
            }
        }

        outPts.Add(targetWorldPos);
    }

    /// <summary>
    /// Rounds polyline corners with a small bounded quadratic fillet (convex-hull safe: NEVER overshoots
    /// into walls, doorways, or furniture even when A* waypoint segments have uneven lengths).
    /// </summary>
    private static void BuildCornerRoundedPolyline(List<Vector3> raw, List<Vector3> output)
    {
        output.Clear();
        if (raw.Count == 0) return;
        if (raw.Count <= 2)
        {
            for (int i = 0; i < raw.Count; i++) output.Add(raw[i]);
            return;
        }

        output.Add(raw[0]);
        const float maxFilletDist = 0.42f;
        const int arcSteps = 4;

        for (int i = 1; i < raw.Count - 1; i++)
        {
            Vector3 prev = raw[i - 1];
            Vector3 corner = raw[i];
            Vector3 next = raw[i + 1];

            Vector3 inVec = corner - prev;
            Vector3 outVec = next - corner;
            float inLen = new Vector2(inVec.x, inVec.z).magnitude;
            float outLen = new Vector2(outVec.x, outVec.z).magnitude;
            if (inLen < 0.05f || outLen < 0.05f)
            {
                output.Add(corner);
                continue;
            }

            float fillet = Mathf.Min(maxFilletDist, Mathf.Min(inLen, outLen) * 0.35f);
            Vector3 entryPt = corner - inVec * (fillet / inLen);
            Vector3 exitPt = corner + outVec * (fillet / outLen);

            for (int s = 0; s <= arcSteps; s++)
            {
                float t = s / (float)arcSteps;
                float inv = 1f - t;
                // Quadratic Bezier strictly inside the triangle (entryPt, corner, exitPt)
                Vector3 q = (inv * inv) * entryPt + (2f * inv * t) * corner + (t * t) * exitPt;
                output.Add(q);
            }
        }

        output.Add(raw[raw.Count - 1]);
    }

    private static float ComputePolylineLength(List<Vector3> pts)
    {
        float len = 0f;
        for (int i = 1; i < pts.Count; i++)
        {
            len += Vector2.Distance(new Vector2(pts[i - 1].x, pts[i - 1].z), new Vector2(pts[i].x, pts[i].z));
        }
        return len;
    }

    private static Vector3 EvaluatePolylineAtDistance(List<Vector3> pts, float targetDist)
    {
        if (pts.Count == 0) return Vector3.zero;
        if (pts.Count == 1) return pts[0];

        float accum = 0f;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            float segLen = Vector2.Distance(new Vector2(pts[i].x, pts[i].z), new Vector2(pts[i + 1].x, pts[i + 1].z));
            if (segLen < 0.0001f) continue;

            if (accum + segLen >= targetDist || i == pts.Count - 2)
            {
                float t = Mathf.Clamp01((targetDist - accum) / segLen);
                return Vector3.Lerp(pts[i], pts[i + 1], t);
            }
            accum += segLen;
        }

        return pts[pts.Count - 1];
    }

    private void UpdateDestinationBeacons(Vector3 playerPos)
    {
        float time = Time.time;
        int used = 0;

        for (int i = 0; i < activeTargets.Count && used < MaxTargets; i++)
        {
            ObjectiveTarget target = activeTargets[i];
            Vector3 delta = target.worldPos - playerPos;
            float dist = new Vector2(delta.x, delta.z).magnitude;
            if (dist < minShowDistance) continue;

            Transform beacon = destinationBeacons[used];
            Renderer br = beaconRenderers[used];
            Transform pillar = beaconPillars[used];
            Renderer pr = pillarRenderers[used];
            used++;

            float fadeByDist = Mathf.Clamp01((dist - minShowDistance) / 4.5f) * trailFadeAlpha;
            float bob = Mathf.Sin(time * 2.6f + used) * 0.16f;
            Vector3 beaconPos = target.worldPos + Vector3.up * (1.55f + bob);

            if (beacon != null)
            {
                if (!beacon.gameObject.activeSelf) beacon.gameObject.SetActive(true);
                beacon.position = beaconPos;
                beacon.rotation = Quaternion.Euler(0f, time * 68f + used * 45f, 45f);
                float s = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(dist / 65f));
                beacon.localScale = new Vector3(0.24f * s, 0.40f * s, 0.24f * s);
                Color bc = Color.Lerp(HorrorCrimsonPrimary, HorrorEmberCore, 0.28f);
                bc.a = 0.90f * fadeByDist;
                SetMaterialColor(br.sharedMaterial, bc);
            }

            if (pillar != null)
            {
                if (!pillar.gameObject.activeSelf) pillar.gameObject.SetActive(true);
                pillar.position = target.worldPos + Vector3.up * 2.0f;
                float pulseW = 0.08f + 0.03f * Mathf.Sin(time * 3.0f + used);
                pillar.localScale = new Vector3(pulseW, 2.2f, pulseW);
                Color pc = HorrorCrimsonPrimary;
                pc.a = 0.26f * fadeByDist;
                SetMaterialColor(pr.sharedMaterial, pc);
            }
        }

        for (int i = used; i < MaxTargets; i++)
        {
            if (destinationBeacons[i] != null && destinationBeacons[i].gameObject.activeSelf)
                destinationBeacons[i].gameObject.SetActive(false);
            if (beaconPillars[i] != null && beaconPillars[i].gameObject.activeSelf)
                beaconPillars[i].gameObject.SetActive(false);
        }
    }

    private void UpdateDistancePill(ObjectiveTarget primary, float flatDist)
    {
        if (distancePillRoot == null) return;
        if (!distancePillRoot.activeSelf) distancePillRoot.SetActive(true);

        if (distancePillGroup != null) distancePillGroup.alpha = trailFadeAlpha * 0.96f;
        if (distanceDotImg != null) distanceDotImg.color = HorrorCrimsonPrimary;
        if (distanceLabel != null)
        {
            distanceLabel.text = $"{primary.label}  <color=#8EA8B8>•</color>  {Mathf.RoundToInt(flatDist)}m";
            if (distancePillRect != null)
            {
                float prefW = distanceLabel.GetPreferredValues(distanceLabel.text).x;
                float targetW = Mathf.Clamp(prefW + 56f, 230f, 440f);
                if (Mathf.Abs(distancePillRect.sizeDelta.x - targetW) > 1f)
                {
                    distancePillRect.sizeDelta = new Vector2(targetW, distancePillRect.sizeDelta.y);
                }
            }
        }

        SyncDistancePillBelowObjectivePanel();
    }

    public void SyncDistancePillBelowObjectivePanel()
    {
        if (distancePillRect == null) return;

        if (cachedObjectivePanelRect == null)
        {
            if (DeadweightHUD.Instance != null && DeadweightHUD.Instance.objectiveText != null)
            {
                RectTransform parentRt = DeadweightHUD.Instance.objectiveText.transform.parent as RectTransform;
                if (parentRt != null && parentRt.name == "ObjectivePanel")
                {
                    cachedObjectivePanelRect = parentRt;
                }
            }
            if (cachedObjectivePanelRect == null)
            {
                Transform sibling = transform.Find("ObjectivePanel");
                if (sibling != null) cachedObjectivePanelRect = sibling as RectTransform;
            }
        }

        float targetY = -72f;
        if (cachedObjectivePanelRect != null && cachedObjectivePanelRect.gameObject.activeInHierarchy)
        {
            float objHeight = Mathf.Max(cachedObjectivePanelRect.sizeDelta.y, cachedObjectivePanelRect.rect.height);
            targetY = cachedObjectivePanelRect.anchoredPosition.y - objHeight - 8f;
        }

        if (Mathf.Abs(distancePillRect.anchoredPosition.y - targetY) > 0.5f)
        {
            distancePillRect.anchoredPosition = new Vector2(0f, targetY);
        }
    }

    private void SetAllTrailVisualsActive(bool active)
    {
        if (trailVisible != active || (trailRoot != null && trailRoot.activeSelf != active))
        {
            trailVisible = active;
            if (trailRoot != null) trailRoot.SetActive(active);
        }
        if (!active)
        {
            for (int i = 0; i < destinationBeacons.Length; i++)
            {
                if (destinationBeacons[i] != null && destinationBeacons[i].gameObject.activeSelf)
                    destinationBeacons[i].gameObject.SetActive(false);
                if (beaconPillars[i] != null && beaconPillars[i].gameObject.activeSelf)
                    beaconPillars[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < motes.Length; i++)
            {
                if (motes[i] != null && motes[i].gameObject.activeSelf)
                    motes[i].gameObject.SetActive(false);
            }
        }
        if (distancePillRoot != null && distancePillRoot.activeSelf != active)
        {
            distancePillRoot.SetActive(active);
        }
    }

    private static Gradient BuildTravelingMistGradient(Color col, float pulsePos, float baseAlpha, float peakAlpha, bool whitenPeak = true)
    {
        Gradient g = new Gradient();
        float p0 = Mathf.Clamp(pulsePos - 0.16f, 0.06f, 0.86f);
        float p1 = Mathf.Clamp(pulsePos, 0.10f, 0.90f);
        float p2 = Mathf.Clamp(pulsePos + 0.16f, 0.14f, 0.94f);
        Color peakCol = whitenPeak ? Color.Lerp(col, HorrorEmberCore, 0.55f) : col;

        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(col, 0f),
                new GradientColorKey(peakCol, p1),
                new GradientColorKey(col, 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(baseAlpha, 0.08f),
                new GradientAlphaKey(baseAlpha, p0),
                new GradientAlphaKey(peakAlpha, p1),
                new GradientAlphaKey(baseAlpha * 0.88f, p2),
                new GradientAlphaKey(0f, 1f)
            });
        return g;
    }

    private static Vector3 SamplePolyline(Vector3[] pts, float t)
    {
        float f = Mathf.Clamp01(t) * (pts.Length - 1);
        int idx = Mathf.Min(pts.Length - 2, Mathf.FloorToInt(f));
        float frac = f - idx;
        return Vector3.Lerp(pts[idx], pts[idx + 1], frac);
    }

    private float SampleGroundOrWaterHeight(Vector3 samplePos, float fallbackY)
    {
        // Inside the cabin, lock smoothly to the cabin floor height so ceiling beams, roof rafters,
        // sofas, and tables NEVER pull the guiding trail into the ceiling!
        if (CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.IsPositionInsideCabinFootprint(samplePos, extraPadding: 0.35f))
        {
            return CabinNavigationGrid.CabinFloorY;
        }

        // Outdoors: probe downward from chest height (NEVER from above roofs/trees) and pick the floor closest to fallbackY
        float probeStartY = fallbackY + 1.35f;
        Vector3 origin = new Vector3(samplePos.x, probeStartY, samplePos.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 3.6f, ~0, QueryTriggerInteraction.Ignore);
        float bestY = fallbackY;
        float bestDelta = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (cachedPlayer != null && col.transform.IsChildOf(cachedPlayer.transform)) continue;
            if (hits[i].normal.y < 0.55f) continue;
            if (CabinNavigationGrid.IsFurnitureCollider(col) || CabinNavigationGrid.IsDoorLeafCollider(col)) continue;

            float y = hits[i].point.y;
            if (y > fallbackY + 0.75f || y < fallbackY - 1.6f) continue;

            float delta = Mathf.Abs(y - fallbackY);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                bestY = y;
                found = true;
            }
        }

        return found ? Mathf.Max(bestY, 0.05f) : Mathf.Max(fallbackY, 0.05f);
    }

    private static void SetMaterialColor(Material mat, Color col)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
    }

    private void GatherActiveObjectiveTargets()
    {
        activeTargets.Clear();

        InsanityManager mgr = InsanityManager.Instance;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        DeadweightInventory inv = DeadweightInventory.Instance;
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        FishBoxChest cooler = FishBoxChest.Instance != null ? FishBoxChest.Instance : FindAnyObjectByType<FishBoxChest>();
        int day = mgr != null ? mgr.currentDay : (loop != null ? loop.currentDay : 1);
        bool onBoat = boat != null && boat.IsPlayerAboard;

        // 1. After Boss defeat & truth reveal -> guide straight to Basement Door
        if (mgr != null && (mgr.IsPeaceRestored || mgr.IsBossDefeated))
        {
            if (onBoat && !boat.IsNearPier)
            {
                AddTarget(new Vector3(0f, 0.6f, 12.5f), "HARBOR PIER (DOCK BOAT)", new Color(0.95f, 0.84f, 0.48f, 1f));
            }
            else if (cachedBasementDoor != null)
            {
                AddTarget(cachedBasementDoor.transform.position + Vector3.up * 1.4f, "BASEMENT DOOR", new Color(0.95f, 0.84f, 0.48f, 1f));
            }
            return;
        }

        // 2. Active Boss fight -> keep screen clear so directional enemy arrows track the Boss
        if (mgr != null && mgr.IsBossActive)
        {
            return;
        }

        // 3. DAY 3+ ESSENTIAL SURVIVAL GEAR PRIORITY (ALWAYS before Foreman Vance so new players NEVER enter night without a gun or pills!)
        if (day >= 3 && loop != null)
        {
            bool needsGun = !loop.gunUnlocked;
            bool needsPills = !loop.pillsUnlocked;
            bool needsSpotlight = !loop.spotlightUnlocked
                && (mgr == null || mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam);

            if (needsGun)
            {
                if (onBoat && !boat.IsNearPier)
                {
                    AddTarget(new Vector3(0f, 0.6f, 12.5f), "HARBOR PIER (GET RIFLE FIRST)", new Color(0.42f, 0.86f, 1.0f, 1f));
                }
                else if (TryFindNpcPos(HarborNPC.NPCRole.RustyPete_Gunsmith, out Vector3 petePos))
                {
                    AddTarget(petePos, "PRIORITY: RUSTY PETE (GET RIFLE)", new Color(0.42f, 0.86f, 1.0f, 1f));
                }
            }

            if (needsPills)
            {
                if (TryFindNpcPos(HarborNPC.NPCRole.Barnaby_Shopkeeper, out Vector3 barnabyPos))
                {
                    AddTarget(barnabyPos, needsGun ? "NEXT: BARNABY (SANITY PILLS)" : "PRIORITY: BARNABY (GET PILLS)", new Color(0.45f, 0.96f, 0.68f, 1f));
                }
            }

            if (needsSpotlight && TryFindNpcPos(HarborNPC.NPCRole.SisterMara_Lighthouse, out Vector3 maraPos))
            {
                Vector3 playerPos = cachedPlayer != null ? cachedPlayer.transform.position : Vector3.zero;
                bool onLighthouseIsland = Vector2.Distance(
                    new Vector2(playerPos.x, playerPos.z),
                    new Vector2(BlackwaterTownBuilder.LighthouseIslandCenter.x, BlackwaterTownBuilder.LighthouseIslandCenter.z)) <= 22f;

                if (!needsGun && !needsPills && !onBoat && !onLighthouseIsland && boat != null)
                {
                    // Guide the player to the Boat first so they know to sail across to Sister Mara's Lighthouse Island!
                    AddTarget(boat.transform.position + Vector3.up * 1.1f, "BOARD BOAT (SAIL TO SISTER MARA)", new Color(1.0f, 0.82f, 0.36f, 1f));
                }
                AddTarget(maraPos, "SISTER MARA (BOAT SPOTLIGHT)", new Color(1.0f, 0.82f, 0.36f, 1f));
            }
        }

        // 4. Phase-specific prioritized objectives
        if (mgr == null) return;

        switch (mgr.CurrentPhase)
        {
            case InsanityManager.DailyPhase.Morning_FreeRoam:
                // Grab Fish Cooler first if still sitting on the cabin table (only when no higher Day 3 survival priority)
                if (cooler != null && cooler.CurrentState == FishBoxChest.BoxState.PlacedOnGround && activeTargets.Count == 0)
                {
                    AddTarget(cooler.transform.position + Vector3.up * 0.6f, "FISH COOLER (PICK UP)", new Color(0.42f, 0.86f, 0.98f, 1f));
                }

                // If player woke up with unsold fish in cooler, guide to Barnaby first to sell & afford upgrades
                if (inv != null && inv.CaughtItems.Count > 0 && TryFindNpcPos(HarborNPC.NPCRole.Barnaby_Shopkeeper, out Vector3 sellPos))
                {
                    AddTarget(sellPos, "BARNABY (SELL FISH & UPGRADES)", new Color(0.45f, 0.96f, 0.68f, 1f));
                }

                if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceStartPos))
                {
                    AddTarget(vanceStartPos, "FOREMAN VANCE (START SHIFT)", new Color(0.98f, 0.80f, 0.42f, 1f));
                }
                break;

            case InsanityManager.DailyPhase.Sunset_QuestActive:
                // Low sanity warning on Day 3+ with 0 pills when still on land
                if (day >= 3 && loop != null && loop.pillsUnlocked && loop.sanityPills <= 0 && mgr.SanityPercent <= 35f && !onBoat)
                {
                    if (TryFindNpcPos(HarborNPC.NPCRole.Barnaby_Shopkeeper, out Vector3 pillPos))
                    {
                        AddTarget(pillPos, "LOW SANITY: BARNABY (BUY PILLS)", new Color(0.45f, 0.96f, 0.68f, 1f));
                    }
                }

                if (cooler != null && !cooler.IsCarriedByPlayer && !cooler.IsOnBoat)
                {
                    AddTarget(cooler.transform.position + Vector3.up * 0.6f, "FISH COOLER (PICK UP)", new Color(0.42f, 0.86f, 0.98f, 1f));
                }
                else if (boat != null && !onBoat)
                {
                    AddTarget(boat.transform.position + Vector3.up * 1.1f, "FISHING BOAT (BOARD)", new Color(0.52f, 0.88f, 1.0f, 1f));
                }
                else if (onBoat && !boat.IsInDeepWater && !mgr.IsBossCatchReady)
                {
                    AddTarget(new Vector3(4.5f, 0.6f, 38.0f), "DEEP WATER FISHING GROUNDS", new Color(0.42f, 0.86f, 0.98f, 1f));
                }
                break;

            case InsanityManager.DailyPhase.Night_TurnInRequired:
                if (onBoat && !boat.IsNearPier)
                {
                    AddTarget(new Vector3(0f, 0.6f, 12.5f), "HARBOR PIER (DOCK BOAT)", new Color(0.98f, 0.80f, 0.42f, 1f));
                }
                if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceTurnInPos))
                {
                    AddTarget(vanceTurnInPos, "FOREMAN VANCE (TURN IN SHIFT)", new Color(0.98f, 0.80f, 0.42f, 1f));
                }
                break;

            case InsanityManager.DailyPhase.Night_ReadyToSleep:
                if (onBoat && !boat.IsNearPier)
                {
                    AddTarget(new Vector3(0f, 0.6f, 12.5f), "HARBOR PIER (DOCK BOAT)", new Color(0.70f, 0.88f, 1.0f, 1f));
                }
                if (cachedBedZone != null)
                {
                    AddTarget(cachedBedZone.transform.position + Vector3.up * 1.0f, "CABIN BED (SLEEP)", new Color(0.70f, 0.88f, 1.0f, 1f));
                }
                break;
        }
    }

    private void AddTarget(Vector3 pos, string label, Color color)
    {
        if (activeTargets.Count >= MaxTargets) return;
        activeTargets.Add(new ObjectiveTarget { worldPos = pos, label = label, color = color });
    }

    private bool TryFindNpcPos(HarborNPC.NPCRole role, out Vector3 pos)
    {
        pos = Vector3.zero;
        if (cachedNpcs == null) return false;
        for (int i = 0; i < cachedNpcs.Length; i++)
        {
            HarborNPC npc = cachedNpcs[i];
            if (npc != null && npc.gameObject.activeInHierarchy && npc.role == role)
            {
                pos = npc.transform.position + Vector3.up * 1.6f;
                return true;
            }
        }
        return false;
    }
}
