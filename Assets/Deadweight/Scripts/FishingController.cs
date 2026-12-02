using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 3D third-person dock fishing state machine inspired by SGV Game's fishing mechanics:
/// Idle -> Charging/Casting -> Waiting/Bobbing -> Hooked/Reeling (with line tension) -> Catch.
/// Integrates with HotbarManager, AimBehaviourBasic, FishingZone, and InsanityManager.
/// </summary>
public class FishingController : MonoBehaviour
{
    private const string FishingAnimatorLayerName = "UpperBody";

    public enum FishingState
    {
        Idle,
        Charging,
        Casting,
        Waiting,
        Hooked,
        Reeling
    }

    [Header("Core References")]
    [SerializeField] private HotbarManager hotbarManager;
    [SerializeField] private InsanityManager insanityManager;
    [SerializeField] private Transform rodTip;
    [SerializeField] private BobberController bobberPrefab;
    [SerializeField] private LineRenderer fishingLine;
    [SerializeField] private Material lineMaterial;
    [SerializeField] private Transform catchHoldPoint;
    [SerializeField] private LayerMask waterLayer;

    [Header("Landing Preview")]
    [SerializeField] private float landingPreviewRadius = 0.38f;
    [SerializeField] private float landingPreviewLift = 0.035f;
    [SerializeField] private float landingPreviewRefreshInterval = 0.08f;
    [SerializeField] private float landingPreviewStep = 0.05f;
    [SerializeField] private float landingPreviewMaxTime = 8f;
    [SerializeField] private float bobberCollisionRadius = 0.07f;

    [Header("Casting")]
    [SerializeField] private float minCastForce = 2.2f;
    [SerializeField] private float maxCastForce = 5.5f;
    [SerializeField] private float chargeRate = 1.2f;
    [SerializeField] private float castUpwardArc = 0.25f;
    [SerializeField] private float castReleaseDelay = 0.45f;
    [SerializeField] private float postCastCooldown = 0.8f;

    [Header("Bite Detection")]
    [SerializeField] private float minBiteTime = 2f;
    [SerializeField] private float maxBiteTime = 6f;
    [SerializeField] private float biteWindowDuration = 3f;

    [Header("Reeling & Line Tension")]
    [SerializeField] private float reelSpeed = 6.5f;
    [SerializeField] private float catchDistance = 0.65f;
    [SerializeField] private float tensionIncreaseRate = 42f;
    [SerializeField] private float tensionDecayRate = 30f;
    [SerializeField] private float maxTension = 100f;
    [SerializeField] private float fishResistanceStrength = 1.8f;
    [SerializeField] private float catchPullUpDelay = 0.4f;
    [SerializeField] private float caughtFishDisplayDuration = 1.5f;
    [SerializeField] private float caughtFishDisplayScale = 0.2f;
    [SerializeField] private float bobberScaleMultiplier = 0.15f;

    [Header("Dynamic Fishing Line")]
    [SerializeField] private int lineSegmentCount = 16;
    [SerializeField] private float waterSlackSag = 0.45f;

    [Header("Insanity Catch Loot Tables")]
    [SerializeField] private float mediumHighInsanityThreshold = 40f;
    [SerializeField] private float lowInsanityStabilizeAmount = -3f;
    [SerializeField] private float highInsanitySpikeAmount = 12f;
    [SerializeField] private List<InsanityManager.CatchEntry> normalFishTable = new List<InsanityManager.CatchEntry>();
    [SerializeField] private List<InsanityManager.CatchEntry> hallucinationCatchTable = new List<InsanityManager.CatchEntry>();

    private FishingState currentState = FishingState.Idle;
    private FishingZone activeZone;
    private BobberController activeBobber;
    private GameObject activeCatchPreview;
    private float chargeProgress;
    private float biteTimer;
    private float biteWindowTimer;
    private float currentTension;
    private float reelInputBlockedUntil;
    private bool showingFishingPrompt;
    private bool catchInProgress;
    private Animator animator;
    private Coroutine castCoroutine;
    private Coroutine catchCoroutine;
    private int fishingAnimatorLayerIndex = -1;
    private bool warnedMissingFishingLayer;
    private bool warnedMissingCastTrigger;
    private LineRenderer landingPreviewLine;
    private Material landingPreviewMaterial;
    private Material runtimeFishingLineMaterial;
    private readonly RaycastHit[] landingPreviewHits = new RaycastHit[16];
    private float nextLandingPreviewTime;

    public FishingState CurrentState => currentState;
    public float ChargeProgress => chargeProgress;
    public float NormalizedTension => maxTension > 0f ? Mathf.Clamp01(currentTension / maxTension) : 0f;

    private void Awake()
    {
        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        if (insanityManager == null) insanityManager = InsanityManager.Instance != null ? InsanityManager.Instance : FindAnyObjectByType<InsanityManager>();
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            fishingAnimatorLayerIndex = animator.GetLayerIndex(FishingAnimatorLayerName);
            if (fishingAnimatorLayerIndex < 0 && animator.GetComponent<FishingArmIK>() == null)
            {
                animator.gameObject.AddComponent<FishingArmIK>();
            }
        }
        EnsureCatchHoldPoint();

        if (fishingLine == null)
        {
            fishingLine = GetComponent<LineRenderer>();
            if (fishingLine == null)
            {
                fishingLine = gameObject.AddComponent<LineRenderer>();
                fishingLine.startWidth = 0.015f;
                fishingLine.endWidth = 0.015f;
            }
        }

        fishingLine.positionCount = 0;
        fishingLine.enabled = false;
        EnsureFishingLineMaterial();
        CreateLandingPreview();

        if (waterLayer.value == 0)
        {
            int waterLayerIndex = LayerMask.NameToLayer("Water");
            waterLayer = waterLayerIndex >= 0 ? (1 << waterLayerIndex) : ~0;
        }
    }

    public void SetActiveZone(FishingZone zone)
    {
        activeZone = zone;
        if (activeZone == null && currentState != FishingState.Idle)
        {
            ResetFishing();
        }
    }

    private void Update()
    {
        UpdateFishingAnimationLayer();

        if (!CanFish())
        {
            HideLandingPreview();
            HideFishingLine();
            if (currentState != FishingState.Idle)
            {
                ResetFishing();
            }
            else if (showingFishingPrompt)
            {
                DeadweightHUD.Instance?.HidePrompt();
                DeadweightHUD.Instance?.HideFishingProgress();
                showingFishingPrompt = false;
            }
            return;
        }

        UpdateLandingPreview();
        if (currentState == FishingState.Idle || currentState == FishingState.Charging)
        {
            HideFishingLine();
        }

        switch (currentState)
        {
            case FishingState.Idle:
                HandleIdleState();
                break;
            case FishingState.Charging:
                HandleChargingState();
                break;
            case FishingState.Waiting:
                HandleWaitingState();
                break;
            case FishingState.Hooked:
            case FishingState.Reeling:
                HandleReelingState();
                break;
        }

        UpdateFishingLine();
    }

    private bool CanFish()
    {
        bool hasZone = activeZone != null && activeZone.IsPlayerInZone;
        bool hasRod = hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.FishingRod);
        return hasZone && hasRod && !hotbarManager.IsPlayerSprinting;
    }

    private void HandleIdleState()
    {
        if (!showingFishingPrompt)
        {
            DeadweightHUD.Instance?.ShowPrompt("Aim [RMB]; hold [LMB] to cast");
            DeadweightHUD.Instance?.HideFishingProgress();
            showingFishingPrompt = true;
        }

        if (Input.GetMouseButtonDown(0))
        {
            chargeProgress = 0f;
            currentState = FishingState.Charging;
        }
    }

    private void HandleChargingState()
    {
        if (Input.GetMouseButton(0))
        {
            chargeProgress = Mathf.Clamp01(chargeProgress + chargeRate * Time.deltaTime);
            DeadweightHUD.Instance?.SetFishingProgress(chargeProgress);
            DeadweightHUD.Instance?.ShowPrompt("Charging Cast... Release [LMB]");
            showingFishingPrompt = true;
        }

        if (Input.GetMouseButtonUp(0))
        {
            BeginCast();
        }
    }

    private Transform GetRodTipTransform()
    {
        if (rodTip != null) return rodTip;
        if (hotbarManager != null && hotbarManager.CurrentEquippedInstance != null)
        {
            Transform equippedRodTip = hotbarManager.CurrentEquippedInstance.transform.Find("RodTip");
            if (equippedRodTip != null) return equippedRodTip;
        }
        if (hotbarManager != null && hotbarManager.handTransform != null) return hotbarManager.handTransform;
        return transform;
    }

    private void CreateLandingPreview()
    {
        Shader markerShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (markerShader == null)
        {
            Debug.LogWarning("[FishingController] No supported shader was found for the landing preview.");
            return;
        }

        GameObject markerObject = new GameObject("FishingLandingPreview");
        landingPreviewLine = markerObject.AddComponent<LineRenderer>();
        landingPreviewLine.useWorldSpace = true;
        landingPreviewLine.loop = true;
        landingPreviewLine.positionCount = 32;
        landingPreviewLine.startWidth = 0.045f;
        landingPreviewLine.endWidth = 0.045f;
        landingPreviewLine.shadowCastingMode = ShadowCastingMode.Off;
        landingPreviewLine.receiveShadows = false;
        landingPreviewLine.enabled = false;

        landingPreviewMaterial = new Material(markerShader);
        landingPreviewMaterial.color = new Color(1f, 0.62f, 0.08f, 1f);
        landingPreviewLine.sharedMaterial = landingPreviewMaterial;
        landingPreviewLine.startColor = landingPreviewMaterial.color;
        landingPreviewLine.endColor = landingPreviewMaterial.color;
    }

    private void EnsureCatchHoldPoint()
    {
        if (catchHoldPoint != null) return;

        Transform hand = animator != null && animator.isHuman
            ? animator.GetBoneTransform(HumanBodyBones.RightHand)
            : null;
        if (hand == null && hotbarManager != null)
        {
            hand = hotbarManager.RodGripSocket;
        }
        if (hand == null) return;

        catchHoldPoint = hand.Find("CatchHoldPoint");
        if (catchHoldPoint == null)
        {
            catchHoldPoint = new GameObject("CatchHoldPoint").transform;
            catchHoldPoint.SetParent(hand, false);
            catchHoldPoint.localPosition = new Vector3(0f, 0.08f, 0.12f);
        }
    }

    private void EnsureFishingLineMaterial()
    {
        if (fishingLine == null) return;

        if (lineMaterial != null)
        {
            fishingLine.sharedMaterial = lineMaterial;
            return;
        }

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("[FishingController] Could not find Sprites/Default for the fishing line.", this);
            return;
        }

        if (runtimeFishingLineMaterial == null || runtimeFishingLineMaterial.shader != shader)
        {
            if (runtimeFishingLineMaterial != null) Destroy(runtimeFishingLineMaterial);
            runtimeFishingLineMaterial = new Material(shader)
            {
                name = "Fishing Line Runtime"
            };
        }

        fishingLine.sharedMaterial = runtimeFishingLineMaterial;
    }

    private void UpdateLandingPreview()
    {
        if (landingPreviewLine == null) return;
        if (currentState != FishingState.Idle && currentState != FishingState.Charging)
        {
            HideLandingPreview();
            return;
        }

        if (Time.time < nextLandingPreviewTime) return;
        nextLandingPreviewTime = Time.time + landingPreviewRefreshInterval;

        Transform tip = GetRodTipTransform();
        float force = Mathf.Lerp(minCastForce, maxCastForce, chargeProgress);
        if (tip == null || !TryFindLanding(tip.position, GetCastDirection() * force, out RaycastHit landing))
        {
            HideLandingPreview();
            return;
        }

        Vector3 normal = landing.normal.sqrMagnitude > 0.001f ? landing.normal.normalized : Vector3.up;
        Vector3 reference = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) < 0.95f ? Vector3.up : Vector3.forward;
        Vector3 tangent = Vector3.Cross(reference, normal).normalized;
        Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
        Vector3 center = landing.point + normal * landingPreviewLift;

        for (int i = 0; i < landingPreviewLine.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / landingPreviewLine.positionCount;
            Vector3 offset = (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * landingPreviewRadius;
            landingPreviewLine.SetPosition(i, center + offset);
        }

        landingPreviewLine.enabled = true;
    }

    private bool TryFindLanding(Vector3 origin, Vector3 velocity, out RaycastHit landing)
    {
        Vector3 previousPoint = origin;
        float stepSize = Mathf.Max(0.01f, landingPreviewStep);
        int stepCount = Mathf.CeilToInt(Mathf.Max(stepSize, landingPreviewMaxTime) / stepSize);
        float castRadius = Mathf.Max(0f, bobberCollisionRadius);

        for (int i = 1; i <= stepCount; i++)
        {
            float time = i * stepSize;
            Vector3 point = origin + velocity * time + 0.5f * Physics.gravity * time * time;
            Vector3 segment = point - previousPoint;
            float segmentLength = segment.magnitude;
            if (segmentLength > 0.0001f)
            {
                Vector3 direction = segment / segmentLength;
                int hitCount = Physics.SphereCastNonAlloc(
                    previousPoint,
                    castRadius,
                    direction,
                    landingPreviewHits,
                    segmentLength,
                    ~0,
                    QueryTriggerInteraction.Collide);

                float nearestDistance = float.MaxValue;
                int nearestIndex = -1;
                for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
                {
                    RaycastHit candidate = landingPreviewHits[hitIndex];
                    if (!IsLandingSurface(candidate.collider) || candidate.distance >= nearestDistance) continue;

                    nearestDistance = candidate.distance;
                    nearestIndex = hitIndex;
                }

                if (nearestIndex >= 0)
                {
                    landing = landingPreviewHits[nearestIndex];
                    return true;
                }
            }

            previousPoint = point;
            if (point.y < origin.y - 20f) break;
        }

        landing = default;
        return false;
    }

    private bool IsLandingSurface(Collider candidate)
    {
        if (candidate == null || candidate.CompareTag("Player") ||
            candidate.transform.IsChildOf(transform) ||
            candidate.GetComponentInParent<FishingZone>() != null)
        {
            return false;
        }

        if (!candidate.isTrigger) return true;

        int waterLayerIndex = LayerMask.NameToLayer("Water");
        bool isWaterLayer = waterLayer.value == ~0
            ? waterLayerIndex >= 0 && candidate.gameObject.layer == waterLayerIndex
            : (waterLayer.value & (1 << candidate.gameObject.layer)) != 0;
        return isWaterLayer;
    }

    private Vector3 GetCastDirection()
    {
        Vector3 characterForward = transform.forward;
        characterForward.y = 0f;
        if (characterForward.sqrMagnitude < 0.0001f)
        {
            characterForward = transform.root.forward;
            characterForward.y = 0f;
        }

        if (characterForward.sqrMagnitude < 0.0001f) characterForward = Vector3.forward;
        return (characterForward.normalized + Vector3.up * castUpwardArc).normalized;
    }

    private void HideLandingPreview()
    {
        if (landingPreviewLine != null) landingPreviewLine.enabled = false;
    }

    private void HideFishingLine()
    {
        if (fishingLine != null) fishingLine.enabled = false;
    }

    private void UpdateFishingAnimationLayer()
    {
        if (animator == null || animator.runtimeAnimatorController == null || !animator.isInitialized) return;

        bool hasRod = hotbarManager != null &&
            hotbarManager.HasItemTypeEquipped(ItemType.FishingRod) &&
            !hotbarManager.IsPlayerSprinting;
        if (HasAnimatorParameter("IsFishing", AnimatorControllerParameterType.Bool))
        {
            animator.SetBool("IsFishing", hasRod);
        }

        if (fishingAnimatorLayerIndex < 0)
        {
            fishingAnimatorLayerIndex = animator.GetLayerIndex(FishingAnimatorLayerName);
        }

        if (fishingAnimatorLayerIndex < 0)
        {
            if (!warnedMissingFishingLayer)
            {
                Debug.LogWarning(
                    "[FishingController] UpperBody animation layer is missing. Run Tools > Deadweight > 2. Setup Milestone Systems in Current Scene.",
                    this);
                warnedMissingFishingLayer = true;
            }
            return;
        }

        float targetLayerWeight = hasRod ? 1f : 0f;
        float currentLayerWeight = animator.GetLayerWeight(fishingAnimatorLayerIndex);
        float nextLayerWeight = Mathf.MoveTowards(currentLayerWeight, targetLayerWeight, 8f * Time.deltaTime);
        animator.SetLayerWeight(fishingAnimatorLayerIndex, nextLayerWeight);

        if (!hasRod && HasAnimatorParameter("CastTrigger", AnimatorControllerParameterType.Trigger))
        {
            animator.ResetTrigger("CastTrigger");
        }
    }

    private bool HasAnimatorParameter(string parameterName, AnimatorControllerParameterType parameterType)
    {
        if (animator == null) return false;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == parameterName && parameter.type == parameterType) return true;
        }

        return false;
    }

    private BobberController CreateRuntimeBobber(Vector3 position)
    {
        GameObject bobberObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bobberObj.name = "RuntimeBobber";
        bobberObj.transform.position = position;
        bobberObj.transform.localScale = Vector3.one * bobberScaleMultiplier;

        Renderer rend = bobberObj.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.material.color = new Color(0.95f, 0.25f, 0.2f, 1f);
        }

        Rigidbody rb = bobberObj.GetComponent<Rigidbody>();
        if (rb == null) rb = bobberObj.AddComponent<Rigidbody>();
        rb.mass = 0.2f;

        return bobberObj.AddComponent<BobberController>();
    }

    private void BeginCast()
    {
        HideLandingPreview();
        HideFishingLine();
        currentState = FishingState.Casting;
        catchInProgress = false;
        if (HasAnimatorParameter("CastTrigger", AnimatorControllerParameterType.Trigger))
        {
            animator.SetTrigger("CastTrigger");
        }
        else if (!warnedMissingCastTrigger)
        {
            Debug.LogWarning("[FishingController] Animator is missing the CastTrigger parameter.", this);
            warnedMissingCastTrigger = true;
        }

        castCoroutine = StartCoroutine(CastSequence());
    }

    private IEnumerator CastSequence()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, castReleaseDelay));

        float force = Mathf.Lerp(minCastForce, maxCastForce, chargeProgress);
        LaunchBobber(force);
        castCoroutine = null;
    }

    private void LaunchBobber(float force)
    {
        Transform spawnTip = GetRodTipTransform();
        Vector3 spawnPosition = spawnTip != null ? spawnTip.position : transform.position;
        activeBobber = bobberPrefab != null
            ? Instantiate(bobberPrefab, spawnPosition, Quaternion.identity)
            : CreateRuntimeBobber(spawnPosition);

        if (bobberPrefab != null && activeBobber.transform.localScale == Vector3.one)
        {
            activeBobber.transform.localScale = Vector3.one * bobberScaleMultiplier;
        }

        activeBobber.OnHitWater += HandleBobberHitWater;

        Collider[] bobberColliders = activeBobber.GetComponentsInChildren<Collider>();
        Collider[] playerColliders = GetComponentsInChildren<Collider>();
        foreach (Collider bobberCollider in bobberColliders)
        {
            if (bobberCollider == null) continue;
            foreach (Collider playerCollider in playerColliders)
            {
                if (playerCollider != null && playerCollider != bobberCollider)
                {
                    Physics.IgnoreCollision(bobberCollider, playerCollider, true);
                }
            }
        }

        activeBobber.Launch(GetCastDirection() * force, waterLayer);
        reelInputBlockedUntil = Time.time + Mathf.Max(0f, postCastCooldown);

        DeadweightHUD.Instance?.HideFishingProgress();
        DeadweightHUD.Instance?.ShowPrompt("Casting...");
        showingFishingPrompt = true;

        if (fishingLine != null)
        {
            fishingLine.positionCount = lineSegmentCount;
            fishingLine.enabled = true;
            UpdateFishingLine();
        }
    }


    private void HandleBobberHitWater(Vector3 hitPosition)
    {
        if (currentState != FishingState.Casting) return;

        currentState = FishingState.Waiting;
        biteTimer = Random.Range(minBiteTime, maxBiteTime);
        biteWindowTimer = biteWindowDuration;
        DeadweightHUD.Instance?.ShowPrompt("Waiting for a bite...");
        showingFishingPrompt = true;
    }

    private void HandleWaitingState()
    {
        if (activeBobber == null)
        {
            ResetFishing();
            return;
        }

        if (biteTimer > 0f)
        {
            biteTimer -= Time.deltaTime;
            if (biteTimer <= 0f)
            {
                activeBobber.SetBiting(true);
                currentState = FishingState.Hooked;
                DeadweightHUD.Instance?.ShowPrompt("BITE! HOLD [LMB] now to reel (3-second bite window).");
                showingFishingPrompt = true;
            }
        }
    }

    private void HandleReelingState()
    {
        if (Time.time < reelInputBlockedUntil || catchInProgress) return;

        Transform tip = GetRodTipTransform();
        if (activeBobber == null || tip == null)
        {
            ResetFishing();
            return;
        }

        if (currentState == FishingState.Hooked)
        {
            biteWindowTimer -= Time.deltaTime;
            if (Input.GetMouseButton(0))
            {
                currentState = FishingState.Reeling;
                DeadweightHUD.Instance?.ShowPrompt("HOLD [LMB] to reel | RELEASE to ease tension | Catch is automatic at the rod tip");
                showingFishingPrompt = true;
            }
            else if (biteWindowTimer <= 0f)
            {
                // Missed the bite window
                DeadweightHUD.Instance?.ShowNotification("The fish got away...", 2f);
                ResetFishing();
                return;
            }
        }

        if (currentState == FishingState.Reeling)
        {
            bool highTension = NormalizedTension >= 0.7f;
            DeadweightHUD.Instance?.ShowPrompt(highTension
                ? "HIGH TENSION! Release [LMB] to ease it. Catch is automatic at the rod tip."
                : "HOLD [LMB] to reel | RELEASE to ease tension | Catch is automatic at the rod tip");

            if (Input.GetMouseButton(0))
            {
                currentTension += tensionIncreaseRate * Time.deltaTime;
                if (currentTension >= maxTension)
                {
                    // Line snapped
                    DeadweightHUD.Instance?.ShowNotification("The line snapped!", 2.5f);
                    ResetFishing();
                    return;
                }

                Vector3 lateralPull = transform.right * (Mathf.Sin(Time.time * 5f) * fishResistanceStrength);
                bool reachedTip = activeBobber.ReelToward(tip.position, reelSpeed, catchDistance, lateralPull);
                if (reachedTip)
                {
                    BeginCatch();
                    return;
                }
            }
            else
            {
                currentTension = Mathf.Max(0f, currentTension - tensionDecayRate * Time.deltaTime);
            }

            DeadweightHUD.Instance?.SetFishingProgress(NormalizedTension);
        }
    }

    private void BeginCatch()
    {
        if (catchInProgress) return;
        EnsureCatchHoldPoint();
        HideFishingLine();
        catchInProgress = true;
        catchCoroutine = StartCoroutine(CompleteCatchAfterPullUp());
    }

    private IEnumerator CompleteCatchAfterPullUp()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, catchPullUpDelay));

        Vector3 catchPosition = activeBobber != null ? activeBobber.Position : transform.position;
        float currentInsanity = insanityManager != null ? insanityManager.insanity : 0f;
        bool isHighInsanity = currentInsanity >= mediumHighInsanityThreshold;
        InsanityManager.CatchEntry entry = PickCatchEntry(isHighInsanity);
        if (entry == null)
        {
            entry = new InsanityManager.CatchEntry
            {
                displayName = "Blackwater Cod",
                minWeightKg = 1.2f,
                maxWeightKg = 3.5f
            };
        }

        float weight = Random.Range(entry.minWeightKg, entry.maxWeightKg);
        activeCatchPreview = insanityManager != null
            ? insanityManager.CreateCatchPreview(
                entry,
                catchPosition,
                isHighInsanity,
                weight,
                transform,
                catchHoldPoint,
                caughtFishDisplayScale)
            : CreateFallbackCatchPreview(entry, caughtFishDisplayScale);

        if (activeCatchPreview != null)
        {
            yield return new WaitForSeconds(Mathf.Max(0f, caughtFishDisplayDuration));
            Destroy(activeCatchPreview);
            activeCatchPreview = null;
        }

        catchCoroutine = null;
        RegisterCatch(catchPosition, entry, weight, isHighInsanity);
    }

    private GameObject CreateFallbackCatchPreview(
        InsanityManager.CatchEntry entry,
        float displayScale)
    {
        Transform parent = catchHoldPoint != null ? catchHoldPoint : transform;
        GameObject preview = entry.previewPrefab != null
            ? Instantiate(entry.previewPrefab, parent, false)
            : new GameObject($"CatchPreview_{entry.displayName}");

        if (catchHoldPoint != null)
        {
            preview.transform.localPosition = Vector3.zero;
            preview.transform.localRotation = Quaternion.identity;
        }
        else
        {
            preview.transform.SetPositionAndRotation(
                transform.TransformPoint(new Vector3(0f, 1.05f, 0.35f)),
                transform.rotation);
            if (preview.transform.parent != parent) preview.transform.SetParent(parent, true);
        }

        Vector3 originalScale = entry.previewPrefab != null
            ? entry.previewPrefab.transform.localScale
            : Vector3.one;
        preview.transform.localScale = originalScale * displayScale;
        if (entry.previewPrefab == null)
        {
            GameObject shape = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            shape.transform.SetParent(preview.transform, false);
            shape.transform.localScale = new Vector3(0.22f, 0.42f, 0.16f);
            Collider shapeCollider = shape.GetComponent<Collider>();
            if (shapeCollider != null) Destroy(shapeCollider);
        }

        return preview;
    }

    private void RegisterCatch(
        Vector3 catchPosition,
        InsanityManager.CatchEntry entry,
        float weight,
        bool isHighInsanity)
    {
        if (insanityManager != null)
        {
            insanityManager.RegisterCatch(catchPosition, entry, weight, transform, false);
            insanityManager.AddInsanity(isHighInsanity ? highInsanitySpikeAmount : lowInsanityStabilizeAmount);
        }
        else
        {
            FishItemData fishData = ScriptableObject.CreateInstance<FishItemData>();
            fishData.itemName = entry.displayName;
            fishData.itemType = ItemType.Fish;
            fishData.fishName = entry.displayName;
            fishData.flavorText = entry.flavorText;
            fishData.weightKg = weight;
            fishData.isHallucination = isHighInsanity;
            fishData.sellValue = Mathf.Max(5, Mathf.RoundToInt(weight * (isHighInsanity ? 18f : 12f)));
            fishData.caughtOnDay = 1;

            DeadweightInventory.Instance?.AddCatch(
                entry.displayName, entry.flavorText, weight, isHighInsanity, fishData.caughtOnDay, fishData);
            hotbarManager?.AddItem(fishData);
        }
        DeadweightHUD.Instance?.ShowNotification($"Caught: {entry.displayName} ({weight:F1} kg)", 2.5f);

        ResetFishing();
    }

    private InsanityManager.CatchEntry PickCatchEntry(bool isHighInsanity)
    {
        List<InsanityManager.CatchEntry> pool = isHighInsanity ? hallucinationCatchTable : normalFishTable;

        if ((pool == null || pool.Count == 0) && insanityManager != null)
        {
            pool = isHighInsanity ? insanityManager.hallucinationCatches : insanityManager.normalCatches;
        }

        if (pool == null || pool.Count == 0) return null;
        return pool[Random.Range(0, pool.Count)];
    }

    private void UpdateFishingLine()
    {
        Transform tip = GetRodTipTransform();
        if (fishingLine == null || !fishingLine.enabled || tip == null || activeBobber == null) return;

        Vector3 start = tip.position;
        Vector3 end = activeBobber.Position;
        float sag = activeBobber.IsInWater && currentState != FishingState.Reeling ? waterSlackSag : 0.05f;

        for (int i = 0; i < lineSegmentCount; i++)
        {
            float t = i / (float)(lineSegmentCount - 1);
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y -= Mathf.Sin(t * Mathf.PI) * sag;
            fishingLine.SetPosition(i, point);
        }
    }

    private void ResetFishing()
    {
        if (castCoroutine != null)
        {
            StopCoroutine(castCoroutine);
            castCoroutine = null;
        }
        if (catchCoroutine != null)
        {
            StopCoroutine(catchCoroutine);
            catchCoroutine = null;
        }

        catchInProgress = false;
        if (activeCatchPreview != null)
        {
            Destroy(activeCatchPreview);
            activeCatchPreview = null;
        }
        if (activeBobber != null)
        {
            activeBobber.OnHitWater -= HandleBobberHitWater;
            Destroy(activeBobber.gameObject);
            activeBobber = null;
        }

        if (fishingLine == null)
        {
            fishingLine = GetComponent<LineRenderer>();
            if (fishingLine == null)
            {
                fishingLine = gameObject.AddComponent<LineRenderer>();
                fishingLine.startWidth = 0.015f;
                fishingLine.endWidth = 0.015f;
            }
        }

        EnsureFishingLineMaterial();
        fishingLine.positionCount = 0;
        HideFishingLine();

        if (waterLayer.value == 0)
        {
            int waterLayerIndex = LayerMask.NameToLayer("Water");
            waterLayer = waterLayerIndex >= 0 ? (1 << waterLayerIndex) : ~0;
        }

        chargeProgress = 0f;
        currentTension = 0f;
        currentState = FishingState.Idle;
        if (HasAnimatorParameter("CastTrigger", AnimatorControllerParameterType.Trigger))
        {
            animator.ResetTrigger("CastTrigger");
        }
        DeadweightHUD.Instance?.HideFishingProgress();
        if (showingFishingPrompt)
        {
            DeadweightHUD.Instance?.HidePrompt();
            showingFishingPrompt = false;
        }
    }

    private void OnDisable()
    {
        if (castCoroutine != null)
        {
            StopCoroutine(castCoroutine);
            castCoroutine = null;
        }
        if (catchCoroutine != null)
        {
            StopCoroutine(catchCoroutine);
            catchCoroutine = null;
        }
        catchInProgress = false;
        if (activeCatchPreview != null)
        {
            Destroy(activeCatchPreview);
            activeCatchPreview = null;
        }

        HideLandingPreview();
        HideFishingLine();
        if (HasAnimatorParameter("IsFishing", AnimatorControllerParameterType.Bool))
        {
            animator.SetBool("IsFishing", false);
        }
        if (HasAnimatorParameter("CastTrigger", AnimatorControllerParameterType.Trigger))
        {
            animator.ResetTrigger("CastTrigger");
        }
        if (animator != null && fishingAnimatorLayerIndex >= 0 && animator.isInitialized)
        {
            animator.SetLayerWeight(fishingAnimatorLayerIndex, 0f);
        }
    }

    private void OnDestroy()
    {
        if (landingPreviewLine != null) Destroy(landingPreviewLine.gameObject);
        if (landingPreviewMaterial != null) Destroy(landingPreviewMaterial);
        if (runtimeFishingLineMaterial != null) Destroy(runtimeFishingLineMaterial);
    }
}
