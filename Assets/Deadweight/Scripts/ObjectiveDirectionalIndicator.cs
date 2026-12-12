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
    private const int TrailSampleCount = 28;
    private const int MoteCount = 14;
    private const float MaxTrailLength = 19f;
    private const float TrailStartAhead = 1.65f;

    [Header("Trail Settings")]
    public float minShowDistance = 4.2f;
    public float trailHeightOffset = 0.88f;

    private struct ObjectiveTarget
    {
        public Vector3 worldPos;
        public string label;
        public Color color;
    }

    private readonly List<ObjectiveTarget> activeTargets = new List<ObjectiveTarget>(MaxTargets);
    private readonly Vector3[] trailPoints = new Vector3[TrailSampleCount];

    // 3D World Trail Visuals
    private GameObject trailRoot;
    private LineRenderer primaryRibbon;
    private LineRenderer innerCoreRibbon;
    private Material ribbonMaterial;
    private Material coreMaterial;
    private Material moteMaterial;
    private Material beaconMaterial;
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

    void OnDestroy()
    {
        if (trailRoot != null) Destroy(trailRoot);
        if (ribbonMaterial != null) Destroy(ribbonMaterial);
        if (coreMaterial != null) Destroy(coreMaterial);
        if (moteMaterial != null) Destroy(moteMaterial);
        if (beaconMaterial != null) Destroy(beaconMaterial);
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

        ribbonMaterial = new Material(trailShader) { name = "ObjectiveMistRibbon_Mat" };
        ribbonMaterial.color = Color.white;
        coreMaterial = new Material(trailShader) { name = "ObjectiveMistCore_Mat" };
        coreMaterial.color = Color.white;

        Shader unlitObjShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitObjShader == null) unlitObjShader = Shader.Find("Sprites/Default");
        moteMaterial = new Material(unlitObjShader) { name = "ObjectiveMistMote_Mat" };
        ConfigureTransparentMaterial(moteMaterial, new Color(0.85f, 0.96f, 0.92f, 0.88f));
        beaconMaterial = new Material(unlitObjShader) { name = "ObjectiveBeacon_Mat" };
        ConfigureTransparentMaterial(beaconMaterial, new Color(0.95f, 0.85f, 0.55f, 0.72f));

        // 1. Outer spectral mist ribbon
        GameObject ribbonObj = new GameObject("OuterMistRibbon");
        ribbonObj.transform.SetParent(trailRoot.transform, false);
        primaryRibbon = ribbonObj.AddComponent<LineRenderer>();
        ConfigureRibbonRenderer(primaryRibbon, ribbonMaterial, 0.24f, 0.04f);

        // 2. Crisp inner lantern-thread filament
        GameObject coreObj = new GameObject("InnerLanternFilament");
        coreObj.transform.SetParent(trailRoot.transform, false);
        innerCoreRibbon = coreObj.AddComponent<LineRenderer>();
        ConfigureRibbonRenderer(innerCoreRibbon, coreMaterial, 0.055f, 0.015f);

        // 3. Flowing directional lantern motes (drifting gems traveling forward along the curve)
        for (int i = 0; i < MoteCount; i++)
        {
            GameObject moteObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            moteObj.name = $"GuideMote_{i}";
            Collider c = moteObj.GetComponent<Collider>();
            if (c != null) Destroy(c);
            moteObj.transform.SetParent(trailRoot.transform, false);
            moteObj.transform.localScale = Vector3.one * 0.08f;

            Renderer r = moteObj.GetComponent<Renderer>();
            r.sharedMaterial = new Material(moteMaterial);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            moteObj.SetActive(false);

            motes[i] = moteObj.transform;
            moteRenderers[i] = r;
        }

        // 4. Destination nautical beacons (subtle rotating octahedron-like diamonds + mist beam at targets)
        for (int i = 0; i < MaxTargets; i++)
        {
            GameObject bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bObj.name = $"DestinationBeacon_{i}";
            Collider bc = bObj.GetComponent<Collider>();
            if (bc != null) Destroy(bc);
            bObj.transform.SetParent(trailRoot.transform, false);
            bObj.transform.localScale = new Vector3(0.24f, 0.42f, 0.24f);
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
            pObj.transform.localScale = new Vector3(0.11f, 2.1f, 0.11f);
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

    private static void ConfigureRibbonRenderer(LineRenderer lr, Material mat, float midWidth, float tipWidth)
    {
        lr.useWorldSpace = true;
        lr.positionCount = TrailSampleCount;
        lr.sharedMaterial = mat;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 4;
        lr.alignment = LineAlignment.View;

        AnimationCurve widthCurve = new AnimationCurve(
            new Keyframe(0f, tipWidth),
            new Keyframe(0.18f, midWidth),
            new Keyframe(0.75f, midWidth * 0.72f),
            new Keyframe(1f, 0.008f));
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

        Vector3 toTargetFlat = target.worldPos - playerPos;
        toTargetFlat.y = 0f;
        Vector3 dirToTarget = toTargetFlat.sqrMagnitude > 0.001f ? toTargetFlat.normalized : playerFwd;
        Vector3 sideAxis = Vector3.Cross(Vector3.up, dirToTarget).normalized;

        // Start smoothly in front of the player (blended slightly toward their facing direction)
        Vector3 startDir = Vector3.Slerp(dirToTarget, playerFwd, 0.25f).normalized;
        Vector3 startPos = playerPos + startDir * TrailStartAhead + Vector3.up * trailHeightOffset;

        float trailSpan = Mathf.Min(Mathf.Max(2.2f, flatDist - 1.5f), MaxTrailLength);
        Vector3 endFlatPos = playerPos + dirToTarget * (TrailStartAhead + trailSpan);
        float endGroundY = SampleGroundOrWaterHeight(endFlatPos, target.worldPos.y);
        Vector3 endPos = new Vector3(endFlatPos.x, endGroundY + trailHeightOffset + 0.35f, endFlatPos.z);

        // Build a graceful curved mist-trail path (S-curve sway like harbor wind / lantern smoke)
        Vector3 p0 = startPos;
        Vector3 p3 = endPos;
        Vector3 tangentStart = Vector3.Slerp(playerFwd, dirToTarget, 0.55f).normalized;
        Vector3 p1 = p0 + tangentStart * (trailSpan * 0.34f) + sideAxis * (Mathf.Sin(time * 1.15f) * 0.42f);
        Vector3 p2 = p3 - dirToTarget * (trailSpan * 0.30f) - sideAxis * (Mathf.Cos(time * 0.95f) * 0.38f);

        for (int i = 0; i < TrailSampleCount; i++)
        {
            float u = i / (float)(TrailSampleCount - 1);
            Vector3 pt = EvaluateCubicBezier(p0, p1, p2, p3, u);

            // Keep ribbon hugging terrain/dock/water surface with a haunting vertical wave
            float groundY = SampleGroundOrWaterHeight(pt, Mathf.Lerp(playerPos.y, target.worldPos.y, u));
            float waveY = Mathf.Sin(u * 8.5f - time * 3.4f) * 0.14f * Mathf.Sin(u * Mathf.PI);
            float swayX = Mathf.Cos(u * 6.5f - time * 2.6f) * 0.16f * Mathf.Sin(u * Mathf.PI);
            pt += sideAxis * swayX;
            pt.y = Mathf.Lerp(pt.y, groundY + trailHeightOffset, 0.65f) + waveY;

            trailPoints[i] = pt;
        }

        primaryRibbon.SetPositions(trailPoints);
        innerCoreRibbon.SetPositions(trailPoints);

        // Animate a travelling pulse wave down the ribbon's color gradient (distinct spectral lantern-mist look)
        float pulsePos = Mathf.Repeat(time * 0.58f, 1.0f);
        Color baseCol = Color.Lerp(target.color, new Color(0.76f, 0.94f, 0.90f, 1f), 0.32f);
        Color brightCore = Color.Lerp(target.color, Color.white, 0.72f);

        float alphaScale = trailFadeAlpha * (0.82f + 0.18f * Mathf.Sin(time * 2.1f));
        primaryRibbon.colorGradient = BuildTravelingMistGradient(baseCol, pulsePos, 0.34f * alphaScale, 0.68f * alphaScale);
        innerCoreRibbon.colorGradient = BuildTravelingMistGradient(brightCore, pulsePos, 0.52f * alphaScale, 0.96f * alphaScale);

        // Flow glowing diamond motes forward along the path from player -> objective
        for (int i = 0; i < MoteCount; i++)
        {
            Transform m = motes[i];
            Renderer r = moteRenderers[i];
            if (m == null || r == null) continue;

            if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);

            float phase = Mathf.Repeat((i / (float)MoteCount) + time * 0.36f, 1f);
            Vector3 samplePos = SamplePolyline(trailPoints, phase);
            float orbitAngle = time * 3.2f + i * 1.37f;
            float orbitRad = 0.12f * Mathf.Sin(phase * Mathf.PI);
            Vector3 offset = sideAxis * (Mathf.Cos(orbitAngle) * orbitRad) + Vector3.up * (Mathf.Sin(orbitAngle) * orbitRad * 0.7f);

            m.position = samplePos + offset;
            m.rotation = Quaternion.Euler(time * 75f + i * 24f, time * 110f + i * 31f, 45f);

            float env = Mathf.Sin(phase * Mathf.PI);
            float sz = (0.045f + 0.055f * env) * (0.85f + 0.2f * Mathf.Sin(time * 5f + i));
            m.localScale = new Vector3(sz * 0.8f, sz * 1.45f, sz * 0.8f);

            Color mc = Color.Lerp(target.color, Color.white, 0.45f + 0.35f * env);
            mc.a = env * 0.92f * trailFadeAlpha;
            SetMaterialColor(r.sharedMaterial, mc);
        }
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
                Color bc = Color.Lerp(target.color, Color.white, 0.35f);
                bc.a = 0.82f * fadeByDist;
                SetMaterialColor(br.sharedMaterial, bc);
            }

            if (pillar != null)
            {
                if (!pillar.gameObject.activeSelf) pillar.gameObject.SetActive(true);
                pillar.position = target.worldPos + Vector3.up * 2.0f;
                float pulseW = 0.08f + 0.03f * Mathf.Sin(time * 3.0f + used);
                pillar.localScale = new Vector3(pulseW, 2.2f, pulseW);
                Color pc = target.color;
                pc.a = 0.18f * fadeByDist;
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

        if (distancePillGroup != null) distancePillGroup.alpha = trailFadeAlpha * 0.94f;
        if (distanceDotImg != null) distanceDotImg.color = primary.color;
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
        if (distancePillRoot != null && distancePillRoot.activeSelf != active)
        {
            distancePillRoot.SetActive(active);
        }
    }

    private static Gradient BuildTravelingMistGradient(Color col, float pulsePos, float baseAlpha, float peakAlpha)
    {
        Gradient g = new Gradient();
        float p0 = Mathf.Clamp(pulsePos - 0.16f, 0.06f, 0.86f);
        float p1 = Mathf.Clamp(pulsePos, 0.10f, 0.90f);
        float p2 = Mathf.Clamp(pulsePos + 0.16f, 0.14f, 0.94f);

        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(col, 0f),
                new GradientColorKey(Color.Lerp(col, Color.white, 0.55f), p1),
                new GradientColorKey(col, 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(baseAlpha, 0.10f),
                new GradientAlphaKey(baseAlpha, p0),
                new GradientAlphaKey(peakAlpha, p1),
                new GradientAlphaKey(baseAlpha * 0.85f, p2),
                new GradientAlphaKey(0f, 1f)
            });
        return g;
    }

    private static Vector3 EvaluateCubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float inv = 1f - t;
        return (inv * inv * inv) * p0
             + (3f * inv * inv * t) * p1
             + (3f * inv * t * t) * p2
             + (t * t * t) * p3;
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
        Vector3 origin = new Vector3(samplePos.x, Mathf.Max(samplePos.y, fallbackY) + 4.0f, samplePos.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (cachedPlayer != null && col.transform.IsChildOf(cachedPlayer.transform)) continue;
            if (hits[i].normal.y < 0.45f) continue;

            if (hits[i].point.y > bestY && hits[i].point.y <= origin.y - 0.3f)
            {
                bestY = hits[i].point.y;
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
        int day = mgr != null ? mgr.currentDay : (loop != null ? loop.currentDay : 1);

        // 1. After Boss defeat & truth reveal -> guide straight to Basement Door
        if (mgr != null && (mgr.IsPeaceRestored || mgr.IsBossDefeated))
        {
            if (cachedBasementDoor != null)
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = cachedBasementDoor.transform.position + Vector3.up * 1.4f,
                    label = "BASEMENT DOOR",
                    color = new Color(0.95f, 0.84f, 0.48f, 1f)
                });
            }
            return;
        }

        // 2. Active phase story objective first (primary path trail)
        if (mgr != null)
        {
            switch (mgr.CurrentPhase)
            {
                case InsanityManager.DailyPhase.Morning_FreeRoam:
                    if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceStartPos))
                    {
                        activeTargets.Add(new ObjectiveTarget
                        {
                            worldPos = vanceStartPos,
                            label = "FOREMAN VANCE",
                            color = new Color(0.98f, 0.80f, 0.42f, 1f)
                        });
                    }
                    break;

                case InsanityManager.DailyPhase.Sunset_QuestActive:
                    FishBoxChest cooler = FishBoxChest.Instance;
                    if (cooler == null) cooler = FindAnyObjectByType<FishBoxChest>();
                    if (cooler != null && !cooler.IsCarriedByPlayer && !cooler.IsOnBoat)
                    {
                        activeTargets.Add(new ObjectiveTarget
                        {
                            worldPos = cooler.transform.position + Vector3.up * 0.6f,
                            label = "FISH COOLER",
                            color = new Color(0.42f, 0.86f, 0.98f, 1f)
                        });
                    }
                    break;

                case InsanityManager.DailyPhase.Night_TurnInRequired:
                    if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceTurnInPos))
                    {
                        activeTargets.Add(new ObjectiveTarget
                        {
                            worldPos = vanceTurnInPos,
                            label = "FOREMAN VANCE (TURN IN)",
                            color = new Color(0.98f, 0.80f, 0.42f, 1f)
                        });
                    }
                    break;

                case InsanityManager.DailyPhase.Night_ReadyToSleep:
                    if (cachedBedZone != null)
                    {
                        activeTargets.Add(new ObjectiveTarget
                        {
                            worldPos = cachedBedZone.transform.position + Vector3.up * 1.0f,
                            label = "CABIN BED",
                            color = new Color(0.70f, 0.88f, 1.0f, 1f)
                        });
                    }
                    break;
            }
        }

        // 3. Day 3+ newly unlocked NPCs (secondary beacons / trail when unclaimed)
        if (day >= 3 && loop != null)
        {
            if (!loop.gunUnlocked && TryFindNpcPos(HarborNPC.NPCRole.RustyPete_Gunsmith, out Vector3 petePos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = petePos,
                    label = "RUSTY PETE (RIFLE)",
                    color = new Color(0.42f, 0.86f, 1.0f, 1f)
                });
            }
            if (!loop.pillsUnlocked && TryFindNpcPos(HarborNPC.NPCRole.Barnaby_Shopkeeper, out Vector3 barnabyPos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = barnabyPos,
                    label = "BARNABY (PILLS)",
                    color = new Color(0.45f, 0.96f, 0.68f, 1f)
                });
            }
            if (!loop.spotlightUnlocked && TryFindNpcPos(HarborNPC.NPCRole.SisterMara_Lighthouse, out Vector3 maraPos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = maraPos,
                    label = "SISTER MARA (SPOTLIGHT)",
                    color = new Color(1.0f, 0.82f, 0.36f, 1f)
                });
            }
        }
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
