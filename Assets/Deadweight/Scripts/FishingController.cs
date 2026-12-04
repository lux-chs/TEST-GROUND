using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Reworked 3D third-person fishing controller (dock & boat):
/// Idle -> Charging (camera-aimed ballistic arc + water validation) -> Casting (synchronized with FishingArmIK whip)
/// -> Waiting (ambient ripples + 1-2 teaser nibbles) -> Hooked (world 3D "!" + HUD strike window)
/// -> Reeling (calm vs thrashing fish fight along the water surface with dual progress/tension gauges) -> Catch.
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

    [Header("Aiming & Trajectory Preview")]
    [SerializeField] private float landingPreviewRadius = 0.48f;
    [SerializeField] private float landingPreviewLift = 0.04f;
    [SerializeField] private float landingPreviewStep = 0.06f;
    [SerializeField] private float landingPreviewMaxTime = 4.5f;
    [SerializeField] private float bobberCollisionRadius = 0.08f;
    [SerializeField] private float turnTowardAimSpeed = 10f;

    [Header("Casting")]
    [SerializeField] private float minCastForce = 5.5f;
    [SerializeField] private float maxCastForce = 14.0f;
    [SerializeField] private float chargeRate = 0.95f;
    [SerializeField] private float castUpwardArc = 0.48f;
    [SerializeField] private float castReleaseDelay = 0.14f;
    [SerializeField] private float maxCastFlightTime = 4.5f;

    [Header("Bite & Nibble Timing")]
    [SerializeField] private float minBiteTime = 1.4f;
    [SerializeField] private float maxBiteTime = 3.4f;
    [SerializeField] private float biteWindowDuration = 3.2f;

    [Header("Reeling & Fish Fight")]
    [SerializeField] private float calmReelSpeed = 5.6f;
    [SerializeField] private float thrashReelSpeed = 1.6f;
    [SerializeField] private float thrashDriftBackSpeed = 0.9f;
    [SerializeField] private float catchDistance = 1.65f;
    [SerializeField] private float calmTensionRate = 11f;
    [SerializeField] private float thrashTensionRate = 44f;
    [SerializeField] private float tensionDecayRate = 48f;
    [SerializeField] private float maxTension = 100f;
    [SerializeField] private float fishResistanceStrength = 2.0f;
    [SerializeField] private float catchPullUpDelay = 0.25f;
    [SerializeField] private float caughtFishDisplayDuration = 1.15f;
    [SerializeField] private float caughtFishDisplayScale = 0.24f;

    [Header("Dynamic Fishing Line")]
    [SerializeField] private int lineSegmentCount = 20;
    [SerializeField] private float waterSlackSag = 0.42f;

    [Header("Sanity Catch Loot Tables")]
    [SerializeField] private float mediumHighInsanityThreshold = 40f;
    [SerializeField] private List<InsanityManager.CatchEntry> normalFishTable = new List<InsanityManager.CatchEntry>();
    [SerializeField] private List<InsanityManager.CatchEntry> hallucinationCatchTable = new List<InsanityManager.CatchEntry>();

    private FishingState currentState = FishingState.Idle;
    private FishingZone activeZone;
    private BobberController activeBobber;
    private GameObject activeCatchPreview;
    private FishingIndicatorUI indicatorUI;
    private FishingArmIK armIK;
    private BasicBehaviour basicBehaviour;
    private Animator animator;
    private int fishingAnimatorLayerIndex = -1;

    private float chargeProgress;
    private float biteTimer;
    private float biteWindowTimer;
    private float nextNibbleAtRemaining;
    private int nibblesRemaining;
    private float nibbleVisualTimer;
    private float castFlightTimer;

    private float currentTension;
    private float initialHookDistance = 6f;
    private float catchProgress01;
    private bool isFishThrashing;
    private float fishPhaseTimer;
    private float fishDartSeed;

    private bool showingIdlePrompt;
    private bool catchInProgress;
    private bool lastPreviewHitWater;
    private float lastPreviewDistance;
    private Vector3 lockedCastHorizontalDir = Vector3.forward;

    private Coroutine castCoroutine;
    private Coroutine catchCoroutine;

    private LineRenderer landingPreviewLine;
    private Material landingPreviewMaterial;
    private LineRenderer trajectoryArcLine;
    private Material trajectoryArcMaterial;
    private Material runtimeFishingLineMaterial;
    private readonly RaycastHit[] landingPreviewHits = new RaycastHit[16];
    private readonly List<Vector3> arcPoints = new List<Vector3>(48);

    public FishingState CurrentState => currentState;
    public float ChargeProgress => chargeProgress;
    public float NormalizedTension => maxTension > 0f ? Mathf.Clamp01(currentTension / maxTension) : 0f;
    public bool HasActiveBobber => activeBobber != null;
    public Vector3 ActiveBobberPosition => activeBobber != null ? activeBobber.Position : transform.position + transform.forward * 4f;
    public bool IsActivelyReeling => currentState == FishingState.Reeling && Input.GetMouseButton(0) && !catchInProgress;
    public bool IsFishThrashing => currentState == FishingState.Reeling && isFishThrashing;
    public bool IsNibbling => currentState == FishingState.Waiting && nibbleVisualTimer > 0f;
    public bool IsCatchPullUp => catchInProgress;

    private void Awake()
    {
        UpgradeLegacySerializedDefaults();

        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        if (insanityManager == null) insanityManager = InsanityManager.Instance != null ? InsanityManager.Instance : FindAnyObjectByType<InsanityManager>();
        basicBehaviour = GetComponent<BasicBehaviour>();

        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            fishingAnimatorLayerIndex = animator.GetLayerIndex(FishingAnimatorLayerName);
            armIK = animator.GetComponent<FishingArmIK>();
            if (armIK == null)
            {
                armIK = animator.gameObject.AddComponent<FishingArmIK>();
            }
        }

        EnsureCatchHoldPoint();
        EnsureFishingLineComponent();
        CreatePreviewRenderers();
        EnsureWaterLayerMask();
    }

    private void UpgradeLegacySerializedDefaults()
    {
        // Upgrade old scene-serialized values (e.g. minCastForce=2.2, maxCastForce=5.5, catchDistance=0.65)
        // so the reworked cast arc, boat clearance, and water-surface reel tuning work immediately on Play.
        if (maxCastForce < 9.0f)
        {
            minCastForce = 5.5f;
            maxCastForce = 14.0f;
            chargeRate = 0.95f;
            castUpwardArc = 0.48f;
            castReleaseDelay = 0.14f;
            catchDistance = 1.65f;
            landingPreviewRadius = 0.48f;
            landingPreviewStep = 0.06f;
            landingPreviewMaxTime = 4.5f;
            bobberCollisionRadius = 0.08f;
            lineSegmentCount = 20;
        }
    }

    private void EnsureFishingLineComponent()
    {
        if (fishingLine == null)
        {
            fishingLine = GetComponent<LineRenderer>();
            if (fishingLine == null)
            {
                fishingLine = gameObject.AddComponent<LineRenderer>();
            }
        }

        fishingLine.startWidth = 0.014f;
        fishingLine.endWidth = 0.012f;
        fishingLine.shadowCastingMode = ShadowCastingMode.Off;
        fishingLine.receiveShadows = false;
        fishingLine.positionCount = 0;
        fishingLine.enabled = false;
        EnsureFishingLineMaterial();
    }

    private void EnsureWaterLayerMask()
    {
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
            HidePreviews();
            HideFishingLine();
            indicatorUI?.Hide();
            if (currentState != FishingState.Idle)
            {
                ResetFishing();
            }
            else if (showingIdlePrompt)
            {
                DeadweightHUD.Instance?.HidePrompt();
                DeadweightHUD.Instance?.HideFishingProgress();
                showingIdlePrompt = false;
            }
            return;
        }

        if (indicatorUI == null)
        {
            indicatorUI = FishingIndicatorUI.GetOrCreate();
        }

        if (currentState == FishingState.Idle || currentState == FishingState.Charging)
        {
            UpdateLandingPreview();
            HideFishingLine();
        }
        else
        {
            HidePreviews();
        }

        switch (currentState)
        {
            case FishingState.Idle:
                HandleIdleState();
                break;
            case FishingState.Charging:
                HandleChargingState();
                break;
            case FishingState.Casting:
                HandleCastingState();
                break;
            case FishingState.Waiting:
                HandleWaitingState();
                break;
            case FishingState.Hooked:
                HandleHookedState();
                break;
            case FishingState.Reeling:
                HandleReelingState();
                break;
        }

        UpdateFishingLine();
    }

    private bool CanFish()
    {
        if (PlayerWaterSwimming.IsPlayerSwimming) return false;
        if (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive) return false;
        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen) return false;
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return false;
        bool hasZone = activeZone != null && activeZone.IsPlayerInZone;
        bool hasRod = hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.FishingRod);
        return hasZone && hasRod && !hotbarManager.IsPlayerSprinting;
    }

    private void HandleIdleState()
    {
        indicatorUI?.Hide();
        DeadweightHUD.Instance?.HideFishingProgress();

        bool hasFishBox = FishBoxChest.HasFishBoxForFishing(transform);

        // While aboard the boat, BoatController displays the stopped-boat prompt; only drive the dock prompt on foot.
        bool onBoat = GetComponentInParent<BoatController>() != null;
        if (!hasFishBox)
        {
            if (!showingIdlePrompt)
            {
                DeadweightHUD.Instance?.ShowPrompt(onBoat
                    ? "No Fish Box aboard! Return to pier, pick up Fish Box [E], and board boat to fish."
                    : "Fishing requires your Fish Box! Pick up the Fish Box [E] beside the pier first.");
                showingIdlePrompt = true;
            }
        }
        else if (!onBoat && !showingIdlePrompt)
        {
            DeadweightHUD.Instance?.ShowPrompt("Look toward water  |  Hold [LMB] to Charge & Cast");
            showingIdlePrompt = true;
        }
        else if (onBoat && showingIdlePrompt)
        {
            showingIdlePrompt = false;
        }

        if (Input.GetMouseButtonDown(0))
        {
            if (!hasFishBox)
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "You need your Fish Box to store caught fish! Pick up the Fish Box [E] beside the pier (carry it onto your boat to fish at sea).",
                    3.6f);
                return;
            }
            chargeProgress = 0.08f;
            lockedCastHorizontalDir = GetAimHorizontalDirection();
            currentState = FishingState.Charging;
            DeadweightHUD.Instance?.HidePrompt();
            showingIdlePrompt = false;
        }
    }

    private void HandleChargingState()
    {
        // Cancel charge cleanly on RMB or Escape (consuming Escape so Pause doesn't trigger)
        if (Input.GetMouseButtonDown(1) || (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape()))
        {
            chargeProgress = 0f;
            currentState = FishingState.Idle;
            indicatorUI?.Hide();
            return;
        }

        lockedCastHorizontalDir = GetAimHorizontalDirection();
        SmoothFaceDirection(lockedCastHorizontalDir);

        if (Input.GetMouseButton(0))
        {
            chargeProgress = Mathf.Clamp01(chargeProgress + chargeRate * Time.deltaTime);
            DeadweightHUD.Instance?.HidePrompt();
            DeadweightHUD.Instance?.HideFishingProgress();
            indicatorUI?.ShowCharging(chargeProgress, lastPreviewDistance, lastPreviewHitWater);
        }

        if (Input.GetMouseButtonUp(0))
        {
            BeginCast();
        }
    }

    private void HandleCastingState()
    {
        SmoothFaceDirection(lockedCastHorizontalDir);

        if (activeBobber != null)
        {
            castFlightTimer += Time.deltaTime;
            if (castFlightTimer > maxCastFlightTime)
            {
                DeadweightHUD.Instance?.ShowNotification("Cast missed the water — try aiming out over the sea.", 2.0f);
                ResetFishing();
            }
        }
    }

    private void HandleWaitingState()
    {
        if (activeBobber == null)
        {
            ResetFishing();
            return;
        }

        FaceBobber();

        // Allow cleanly retrieving line anytime while waiting (consuming Escape so Pause doesn't trigger)
        if (Input.GetMouseButtonDown(1) || (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape()))
        {
            DeadweightHUD.Instance?.ShowNotification("Reeled line back in.", 1.2f);
            ResetFishing();
            return;
        }

        if (nibbleVisualTimer > 0f)
        {
            nibbleVisualTimer = Mathf.Max(0f, nibbleVisualTimer - Time.deltaTime);
        }

        if (biteTimer > 0f)
        {
            biteTimer -= Time.deltaTime;

            // Fire 1-2 realistic pre-bite teaser nibbles so the bobber feels alive
            if (nibblesRemaining > 0 && biteTimer <= nextNibbleAtRemaining && biteTimer > 0.7f)
            {
                nibblesRemaining--;
                nibbleVisualTimer = 0.65f;
                activeBobber.TriggerNibble();
                nextNibbleAtRemaining = biteTimer * 0.45f;
            }

            indicatorUI?.ShowWaiting(nibbleVisualTimer > 0f);

            if (biteTimer <= 0f)
            {
                // TRUE BITE!
                activeBobber.SetBiting(true);
                biteWindowTimer = biteWindowDuration;
                currentState = FishingState.Hooked;
                DeadweightHUD.Instance?.HidePrompt();
                indicatorUI?.ShowBiteAlert(1f);
            }
        }
    }

    private void HandleHookedState()
    {
        if (activeBobber == null)
        {
            ResetFishing();
            return;
        }

        FaceBobber();

        biteWindowTimer -= Time.deltaTime;
        float remaining01 = biteWindowDuration > 0f ? Mathf.Clamp01(biteWindowTimer / biteWindowDuration) : 0f;
        indicatorUI?.ShowBiteAlert(remaining01);

        if (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0))
        {
            // HOOK SET! Begin the fish fight along the water surface
            currentState = FishingState.Reeling;
            currentTension = 14f;
            isFishThrashing = false;
            fishPhaseTimer = Random.Range(1.4f, 2.2f);
            fishDartSeed = Random.Range(0f, 100f);
            activeBobber.SetReelingMode(true);

            Vector3 tipXZ = GetHorizontalRefPoint();
            Vector3 bobXZ = new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z);
            initialHookDistance = Mathf.Max(catchDistance + 1.5f, Vector3.Distance(tipXZ, bobXZ));
            catchProgress01 = 0f;
            return;
        }

        if (biteWindowTimer <= 0f)
        {
            DeadweightHUD.Instance?.ShowNotification("Too slow — the fish slipped off the hook!", 2.0f);
            ResetFishing();
        }
    }

    private void HandleReelingState()
    {
        if (catchInProgress) return;

        Transform tip = GetRodTipTransform();
        if (activeBobber == null || tip == null)
        {
            ResetFishing();
            return;
        }

        FaceBobber();

        // Cycle fish behavior between Calm (reel safely) and Thrashing (ease off to avoid snap)
        fishPhaseTimer -= Time.deltaTime;
        if (fishPhaseTimer <= 0f)
        {
            isFishThrashing = !isFishThrashing;
            fishPhaseTimer = isFishThrashing
                ? Random.Range(0.95f, 1.65f)
                : Random.Range(1.60f, 2.55f);
        }

        bool holdingReel = Input.GetMouseButton(0);
        Vector3 toBobberXZ = activeBobber.Position - transform.position;
        toBobberXZ.y = 0f;
        Vector3 awayDir = toBobberXZ.sqrMagnitude > 0.001f ? toBobberXZ.normalized : transform.forward;
        Vector3 lateralAxis = Vector3.Cross(Vector3.up, awayDir).normalized;

        float dartWave = Mathf.Sin((Time.time + fishDartSeed) * (isFishThrashing ? 7.5f : 3.2f));
        Vector3 lateralPull = lateralAxis * (dartWave * fishResistanceStrength * (isFishThrashing ? 1.35f : 0.35f));

        if (holdingReel)
        {
            float tensionRate = isFishThrashing ? thrashTensionRate : calmTensionRate;
            currentTension += tensionRate * Time.deltaTime;

            if (currentTension >= maxTension)
            {
                DeadweightHUD.Instance?.ShowNotification("The line snapped! Release [LMB] when the fish thrashes.", 2.6f);
                ResetFishing();
                return;
            }

            float activeSpeed = isFishThrashing ? thrashReelSpeed : calmReelSpeed;
            bool reachedBoat = activeBobber.ReelToward(
                tip.position,
                transform.position,
                activeSpeed,
                catchDistance,
                lateralPull,
                isFishThrashing);

            if (reachedBoat)
            {
                catchProgress01 = 1f;
                BeginCatch();
                return;
            }
        }
        else
        {
            currentTension = Mathf.Max(0f, currentTension - tensionDecayRate * Time.deltaTime);

            // While thrashing and player eases off, the fish pulls slightly out along the water
            float currentDist = Vector3.Distance(
                GetHorizontalRefPoint(),
                new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
            float maxRunDist = initialHookDistance + 3.0f;
            float driftSpeed = isFishThrashing && currentDist < maxRunDist ? thrashDriftBackSpeed : 0.15f;
            activeBobber.DriftAway(awayDir, driftSpeed, lateralPull * 0.65f);
        }

        float distNow = Vector3.Distance(
            GetHorizontalRefPoint(),
            new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
        float span = Mathf.Max(0.5f, initialHookDistance - catchDistance);
        catchProgress01 = Mathf.Clamp01(1f - (distNow - catchDistance) / span);

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HideFishingProgress();
        indicatorUI?.ShowReeling(catchProgress01, NormalizedTension, isFishThrashing, holdingReel);
    }

    private Vector3 GetHorizontalRefPoint()
    {
        Transform tip = GetRodTipTransform();
        Vector3 p = tip != null ? tip.position : transform.position;
        return new Vector3(p.x, 0f, p.z);
    }

    private Vector3 GetAimHorizontalDirection()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 camFwd = cam.transform.forward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude > 0.001f)
            {
                return camFwd.normalized;
            }
        }

        Vector3 charFwd = transform.forward;
        charFwd.y = 0f;
        return charFwd.sqrMagnitude > 0.001f ? charFwd.normalized : Vector3.forward;
    }

    private Vector3 GetCastVelocity(float charge01, Vector3 horizDir)
    {
        float force = Mathf.Lerp(minCastForce, maxCastForce, charge01);
        Vector3 dir = (horizDir.normalized + Vector3.up * castUpwardArc).normalized;
        return dir * force;
    }

    private void SmoothFaceDirection(Vector3 horizDir)
    {
        horizDir.y = 0f;
        if (horizDir.sqrMagnitude < 0.001f) return;

        Vector3 normalizedDir = horizDir.normalized;
        Quaternion targetRot = Quaternion.LookRotation(normalizedDir, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnTowardAimSpeed * Time.deltaTime);

        if (basicBehaviour != null && basicBehaviour.enabled)
        {
            basicBehaviour.SetLastDirection(normalizedDir);
        }
    }

    private void FaceBobber()
    {
        if (activeBobber == null) return;
        Vector3 toBobber = activeBobber.Position - transform.position;
        toBobber.y = 0f;
        if (toBobber.sqrMagnitude > 0.25f)
        {
            SmoothFaceDirection(toBobber.normalized);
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

    private void CreatePreviewRenderers()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        // 1. Water landing ring
        GameObject ringObj = new GameObject("FishingLandingPreview");
        landingPreviewLine = ringObj.AddComponent<LineRenderer>();
        landingPreviewLine.useWorldSpace = true;
        landingPreviewLine.loop = true;
        landingPreviewLine.positionCount = 32;
        landingPreviewLine.startWidth = 0.055f;
        landingPreviewLine.endWidth = 0.055f;
        landingPreviewLine.shadowCastingMode = ShadowCastingMode.Off;
        landingPreviewLine.receiveShadows = false;
        landingPreviewLine.enabled = false;
        landingPreviewMaterial = new Material(shader) { color = Color.white };
        landingPreviewLine.sharedMaterial = landingPreviewMaterial;

        // 2. Ballistic trajectory arc
        GameObject arcObj = new GameObject("FishingTrajectoryArc");
        trajectoryArcLine = arcObj.AddComponent<LineRenderer>();
        trajectoryArcLine.useWorldSpace = true;
        trajectoryArcLine.loop = false;
        trajectoryArcLine.positionCount = 0;
        trajectoryArcLine.startWidth = 0.03f;
        trajectoryArcLine.endWidth = 0.02f;
        trajectoryArcLine.shadowCastingMode = ShadowCastingMode.Off;
        trajectoryArcLine.receiveShadows = false;
        trajectoryArcLine.enabled = false;
        trajectoryArcMaterial = new Material(shader) { color = Color.white };
        trajectoryArcLine.sharedMaterial = trajectoryArcMaterial;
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
            catchHoldPoint.localPosition = new Vector3(0f, 0.08f, 0.14f);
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
        if (shader == null) return;

        if (runtimeFishingLineMaterial == null || runtimeFishingLineMaterial.shader != shader)
        {
            if (runtimeFishingLineMaterial != null) Destroy(runtimeFishingLineMaterial);
            runtimeFishingLineMaterial = new Material(shader) { name = "Fishing Line Runtime" };
        }

        fishingLine.sharedMaterial = runtimeFishingLineMaterial;
    }

    private void UpdateLandingPreview()
    {
        if (landingPreviewLine == null || trajectoryArcLine == null) return;

        Transform tip = GetRodTipTransform();
        if (tip == null)
        {
            HidePreviews();
            return;
        }

        Vector3 aimDir = GetAimHorizontalDirection();
        float previewCharge = currentState == FishingState.Charging ? chargeProgress : 0.30f;
        Vector3 launchOrigin = tip.position;
        Vector3 velocity = GetCastVelocity(previewCharge, aimDir);

        if (!TryFindLanding(launchOrigin, velocity, out RaycastHit landing, out bool hitWater))
        {
            lastPreviewHitWater = false;
            lastPreviewDistance = 0f;
            HidePreviews();
            return;
        }

        // Only draw the landing circle over water (or while actively charging a cast) so no stray ring appears on ghosts or shore objects
        if (!hitWater && currentState != FishingState.Charging)
        {
            lastPreviewHitWater = false;
            lastPreviewDistance = 0f;
            HidePreviews();
            return;
        }

        lastPreviewHitWater = hitWater;
        lastPreviewDistance = Vector3.Distance(
            new Vector3(transform.position.x, 0f, transform.position.z),
            new Vector3(landing.point.x, 0f, landing.point.z));

        Color previewColor = hitWater
            ? new Color(0.24f, 0.88f, 0.94f, currentState == FishingState.Charging ? 0.95f : 0.55f)
            : new Color(0.92f, 0.28f, 0.24f, 0.72f);

        // Draw smooth trajectory arc during Charging (subtle when Idle)
        if (arcPoints.Count >= 2)
        {
            trajectoryArcLine.positionCount = arcPoints.Count;
            for (int i = 0; i < arcPoints.Count; i++)
            {
                trajectoryArcLine.SetPosition(i, arcPoints[i]);
            }
            trajectoryArcLine.startColor = new Color(previewColor.r, previewColor.g, previewColor.b, previewColor.a * 0.25f);
            trajectoryArcLine.endColor = previewColor;
            trajectoryArcLine.enabled = currentState == FishingState.Charging;
        }

        // Animated pulsing landing ring on water/surface
        float pulseRadius = landingPreviewRadius * (1f + Mathf.Sin(Time.time * 5.5f) * 0.08f);
        Vector3 normal = landing.normal.sqrMagnitude > 0.001f ? landing.normal.normalized : Vector3.up;
        Vector3 reference = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) < 0.95f ? Vector3.up : Vector3.forward;
        Vector3 tangent = Vector3.Cross(reference, normal).normalized;
        Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
        Vector3 center = landing.point + normal * landingPreviewLift;

        int ringCount = landingPreviewLine.positionCount;
        for (int i = 0; i < ringCount; i++)
        {
            float angle = i * Mathf.PI * 2f / ringCount;
            Vector3 offset = (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * pulseRadius;
            landingPreviewLine.SetPosition(i, center + offset);
        }

        landingPreviewLine.startColor = previewColor;
        landingPreviewLine.endColor = previewColor;
        landingPreviewLine.enabled = true;
    }

    private bool TryFindLanding(Vector3 origin, Vector3 velocity, out RaycastHit landing, out bool hitWater)
    {
        arcPoints.Clear();
        arcPoints.Add(origin);

        Vector3 previousPoint = origin;
        float stepSize = Mathf.Max(0.02f, landingPreviewStep);
        int stepCount = Mathf.CeilToInt(Mathf.Max(stepSize, landingPreviewMaxTime) / stepSize);
        float castRadius = Mathf.Max(0.02f, bobberCollisionRadius);
        BoatController currentBoat = GetComponentInParent<BoatController>();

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
                    if (candidate.collider == null) continue;
                    if (time < 0.22f && currentBoat != null && candidate.collider.transform.IsChildOf(currentBoat.transform)) continue;
                    if (!IsLandingSurface(candidate.collider) || candidate.distance >= nearestDistance) continue;

                    nearestDistance = candidate.distance;
                    nearestIndex = hitIndex;
                }

                if (nearestIndex >= 0)
                {
                    landing = landingPreviewHits[nearestIndex];
                    arcPoints.Add(landing.point);
                    hitWater = IsWaterCollider(landing.collider);
                    return true;
                }
            }

            arcPoints.Add(point);
            previousPoint = point;
            if (point.y < origin.y - 20f) break;
        }

        landing = default;
        hitWater = false;
        return false;
    }

    private bool IsLandingSurface(Collider candidate)
    {
        if (candidate == null || candidate.CompareTag("Player") ||
            candidate.transform.IsChildOf(transform) ||
            candidate.GetComponentInParent<FishingZone>() != null ||
            candidate.GetComponentInParent<ShadowEnemy>() != null ||
            candidate.GetComponentInParent<BossEnemy>() != null ||
            candidate.GetComponentInParent<IDamageable>() != null ||
            candidate.GetComponentInParent<HarborNPC>() != null)
        {
            return false;
        }

        if (IsWaterCollider(candidate)) return true;
        return !candidate.isTrigger;
    }

    private bool IsWaterCollider(Collider candidate)
    {
        if (candidate == null) return false;
        int waterLayerIndex = LayerMask.NameToLayer("Water");
        if (waterLayerIndex >= 0 && candidate.gameObject.layer == waterLayerIndex) return true;
        if (waterLayer.value != 0 && waterLayer.value != ~0 && (waterLayer.value & (1 << candidate.gameObject.layer)) != 0) return true;
        return candidate.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               candidate.gameObject.name.IndexOf("Sea", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void HidePreviews()
    {
        if (landingPreviewLine != null) landingPreviewLine.enabled = false;
        if (trajectoryArcLine != null) trajectoryArcLine.enabled = false;
    }

    private void HideFishingLine()
    {
        if (fishingLine != null) fishingLine.enabled = false;
    }

    private void UpdateFishingAnimationLayer()
    {
        if (animator == null || animator.runtimeAnimatorController == null || !animator.isInitialized) return;

        if (fishingAnimatorLayerIndex < 0)
        {
            fishingAnimatorLayerIndex = animator.GetLayerIndex(FishingAnimatorLayerName);
        }

        // Let FishingArmIK (running cleanly on Base Layer with iKPass = true) drive the two-handed
        // rod hold, overhead cast windup, forward whip, and reeling crank without UpperBody fighting it.
        if (HasAnimatorParameter("IsFishing", AnimatorControllerParameterType.Bool))
        {
            animator.SetBool("IsFishing", false);
        }

        if (fishingAnimatorLayerIndex >= 0)
        {
            float targetLayerWeight = 0f;
            float currentLayerWeight = animator.GetLayerWeight(fishingAnimatorLayerIndex);
            if (Mathf.Abs(currentLayerWeight - targetLayerWeight) > 0.001f)
            {
                animator.SetLayerWeight(fishingAnimatorLayerIndex, Mathf.MoveTowards(currentLayerWeight, targetLayerWeight, 10f * Time.deltaTime));
            }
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

    private void BeginCast()
    {
        HidePreviews();
        HideFishingLine();
        indicatorUI?.Hide();
        currentState = FishingState.Casting;
        catchInProgress = false;
        castFlightTimer = 0f;

        if (castCoroutine != null) StopCoroutine(castCoroutine);
        castCoroutine = StartCoroutine(CastSequence());
    }

    private IEnumerator CastSequence()
    {
        // Release the bobber right at the snappy forward whip peak of FishingArmIK
        yield return new WaitForSeconds(Mathf.Max(0.02f, castReleaseDelay));
        LaunchBobber(chargeProgress);
        castCoroutine = null;
    }

    private void LaunchBobber(float charge01)
    {
        Transform spawnTip = GetRodTipTransform();
        Vector3 spawnPosition = spawnTip != null ? spawnTip.position : transform.position + Vector3.up * 1.5f;

        activeBobber = bobberPrefab != null
            ? Instantiate(bobberPrefab, spawnPosition, Quaternion.identity)
            : BobberController.CreateStyledRuntimeBobber(spawnPosition, 1.0f);

        activeBobber.OnHitWater += HandleBobberHitWater;
        activeBobber.OnHitInvalidSurface += HandleBobberHitInvalidSurface;

        // Ignore collisions with player colliders
        Collider[] bobberColliders = activeBobber.GetComponentsInChildren<Collider>();
        Collider[] playerColliders = GetComponentsInChildren<Collider>();
        foreach (Collider bc in bobberColliders)
        {
            if (bc == null) continue;
            foreach (Collider pc in playerColliders)
            {
                if (pc != null && pc != bc) Physics.IgnoreCollision(bc, pc, true);
            }
        }

        Vector3 launchVel = GetCastVelocity(charge01, lockedCastHorizontalDir);
        activeBobber.Launch(launchVel, waterLayer);

        DeadweightHUD.Instance?.HideFishingProgress();
        DeadweightHUD.Instance?.HidePrompt();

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

        // Respect FishingZone.maxBiteDelay (so Lobby perks & rod upgrades speed up bites)
        float maxDelay = activeZone != null && activeZone.maxBiteDelay > 0.5f
            ? Mathf.Min(maxBiteTime, activeZone.maxBiteDelay)
            : maxBiteTime;
        float minDelay = Mathf.Min(minBiteTime, maxDelay * 0.65f);

        biteTimer = Random.Range(minDelay, maxDelay);
        nibblesRemaining = biteTimer > 2.6f ? Random.Range(1, 3) : 1;
        nextNibbleAtRemaining = biteTimer * Random.Range(0.48f, 0.70f);
        nibbleVisualTimer = 0f;

        indicatorUI?.ShowWaiting(false);
    }

    private void HandleBobberHitInvalidSurface(Vector3 hitPosition)
    {
        if (currentState != FishingState.Casting) return;

        DeadweightHUD.Instance?.ShowNotification("Cast into open water!", 1.8f);
        ResetFishing();
    }

    private void BeginCatch()
    {
        if (catchInProgress) return;
        EnsureCatchHoldPoint();
        HideFishingLine();
        indicatorUI?.Hide();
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

    private GameObject CreateFallbackCatchPreview(InsanityManager.CatchEntry entry, float displayScale)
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

        Vector3 originalScale = entry.previewPrefab != null ? entry.previewPrefab.transform.localScale : Vector3.one;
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

    private void RegisterCatch(Vector3 catchPosition, InsanityManager.CatchEntry entry, float weight, bool isHighInsanity)
    {
        if (insanityManager != null)
        {
            if (insanityManager.IsBossCatchReady)
            {
                insanityManager.SpawnBossFromCatch(catchPosition, transform);
                ResetFishing();
                return;
            }
            insanityManager.RegisterCatch(catchPosition, entry, weight, transform, false);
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
            DeadweightHUD.Instance?.ShowNotification($"Caught: {entry.displayName} ({weight:F1} kg)!", 2.6f);
        }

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
        float tension = NormalizedTension;

        bool taut = currentState == FishingState.Reeling || currentState == FishingState.Hooked;
        float sag = taut
            ? Mathf.Lerp(0.10f, 0.01f, tension)
            : (activeBobber.IsInWater ? waterSlackSag : 0.08f);

        for (int i = 0; i < lineSegmentCount; i++)
        {
            float t = i / (float)(lineSegmentCount - 1);
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y -= Mathf.Sin(t * Mathf.PI) * sag;
            fishingLine.SetPosition(i, point);
        }

        // Dynamic tension color: subtle silver-white -> warm gold -> warning crimson
        Color lineCol;
        if (currentState == FishingState.Reeling)
        {
            lineCol = tension < 0.55f
                ? Color.Lerp(new Color(0.86f, 0.92f, 0.96f, 0.9f), new Color(1f, 0.78f, 0.24f, 0.95f), tension / 0.55f)
                : Color.Lerp(new Color(1f, 0.78f, 0.24f, 0.95f), new Color(1f, 0.22f, 0.18f, 1f), (tension - 0.55f) / 0.45f);
        }
        else if (currentState == FishingState.Hooked)
        {
            lineCol = new Color(1f, 0.85f, 0.35f, 0.95f);
        }
        else
        {
            lineCol = new Color(0.82f, 0.88f, 0.92f, 0.75f);
        }

        fishingLine.startColor = lineCol;
        fishingLine.endColor = lineCol;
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
            activeBobber.OnHitInvalidSurface -= HandleBobberHitInvalidSurface;
            Destroy(activeBobber.gameObject);
            activeBobber = null;
        }

        EnsureFishingLineComponent();
        HideFishingLine();
        HidePreviews();
        EnsureWaterLayerMask();

        chargeProgress = 0f;
        currentTension = 0f;
        catchProgress01 = 0f;
        isFishThrashing = false;
        nibbleVisualTimer = 0f;
        castFlightTimer = 0f;
        currentState = FishingState.Idle;

        indicatorUI?.Hide();
        DeadweightHUD.Instance?.HideFishingProgress();
        if (showingIdlePrompt)
        {
            DeadweightHUD.Instance?.HidePrompt();
            showingIdlePrompt = false;
        }
    }

    private void OnDisable()
    {
        ResetFishing();
        HidePreviews();
    }

    private void OnDestroy()
    {
        if (landingPreviewLine != null) Destroy(landingPreviewLine.gameObject);
        if (landingPreviewMaterial != null) Destroy(landingPreviewMaterial);
        if (trajectoryArcLine != null) Destroy(trajectoryArcLine.gameObject);
        if (trajectoryArcMaterial != null) Destroy(trajectoryArcMaterial);
        if (runtimeFishingLineMaterial != null) Destroy(runtimeFishingLineMaterial);
    }
}
