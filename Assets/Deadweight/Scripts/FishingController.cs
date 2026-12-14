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
[DefaultExecutionOrder(40)]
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
    [Tooltip("Seconds a hooked fish can be left unattended (not reeling during calm windows) before it breaks free.")]
    [SerializeField] private float unattendedEscapeDuration = 4.5f;
    [Tooltip("Extra drift-away speed while the player leaves the line slack during a calm window.")]
    [SerializeField] private float slackDriftAwaySpeed = 1.25f;

    [Header("Dynamic Fishing Line")]
    [SerializeField] private int lineSegmentCount = 20;
    [SerializeField] private float waterSlackSag = 0.42f;

    [Header("Secret Leviathan Easter Egg")]
    [Range(0f, 1f)]
    [Tooltip("Chance that reeling in a Mythic Leviathan triggers the secret ambush camera cutscene where it eats you instead.")]
    [SerializeField] private float leviathanAmbushChance = 0.35f;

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
    private bool isBossHooked;
    private float bossHaulProgress;

    // Pre-rolled hooked fish (rolled on bite so Rare & Mythic fish genuinely feel heavier and much harder to catch!)
    private InsanityManager.CatchEntry hookedEntry;
    private DeepLureFishCatalog.FishSpeciesDef hookedSpecies;
    private float hookedWeightKg;
    private bool hookedIsHallucination;
    private FishRarity hookedRarity = FishRarity.Common;
    private float hookedDifficulty = 1.0f;
    private float mythicHaulProgress;
    private float unattendedEscapeTimer;
    private bool showedEscapeWarning;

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

    // Auto-Play Bot real fishing input bridge (drives the exact same cast/bite/reel state machine)
    private bool botFishingActive;
    private bool botHoldReel;
    private bool botPrevHoldReel;
    private bool botTapQueued;

    private bool IsPrimaryPressedDown => Input.GetMouseButtonDown(0) || (botFishingActive && ((botHoldReel && !botPrevHoldReel) || botTapQueued));
    private bool IsPrimaryHeld => Input.GetMouseButton(0) || (botFishingActive && botHoldReel);
    private bool IsPrimaryReleased => Input.GetMouseButtonUp(0) || (botFishingActive && !botHoldReel && botPrevHoldReel);

    public FishingState CurrentState => currentState;
    public float ChargeProgress => chargeProgress;
    public float NormalizedTension => maxTension > 0f ? Mathf.Clamp01(currentTension / maxTension) : 0f;
    public bool HasActiveBobber => activeBobber != null;
    public Vector3 ActiveBobberPosition => activeBobber != null ? activeBobber.Position : transform.position + transform.forward * 4f;
    public bool IsActivelyReeling => currentState == FishingState.Reeling && IsPrimaryHeld && !catchInProgress;
    public bool IsFishThrashing => currentState == FishingState.Reeling && isFishThrashing;
    public bool IsReelingBoss => isBossHooked && (currentState == FishingState.Hooked || currentState == FishingState.Reeling);
    public bool IsNibbling => currentState == FishingState.Waiting && nibbleVisualTimer > 0f;
    public bool IsCatchPullUp => catchInProgress;

    public void SetBotFishingInput(bool holdReel, bool tapPulse = false)
    {
        botFishingActive = true;
        botHoldReel = holdReel;
        if (tapPulse) botTapQueued = true;
    }

    public void ClearBotFishingInput()
    {
        botFishingActive = false;
        botHoldReel = false;
        botPrevHoldReel = false;
        botTapQueued = false;
    }

    public void CancelFishingForBot()
    {
        ClearBotFishingInput();
        if (currentState != FishingState.Idle)
        {
            ResetFishing();
        }
    }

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

        fishingLine.useWorldSpace = true;
        fishingLine.numCapVertices = 4;
        fishingLine.startWidth = 0.008f;
        fishingLine.endWidth = 0.0065f;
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

    public void ClearActiveZone(FishingZone exitingZone)
    {
        // Only clear activeZone if we are exiting the currently active zone (prevents pier exit from cancelling boat fishing!)
        if (exitingZone != null && activeZone != exitingZone) return;
        SetActiveZone(null);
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

        if (botFishingActive)
        {
            botPrevHoldReel = botHoldReel;
            botTapQueued = false;
        }
    }

    private void LateUpdate()
    {
        if (!CanFish())
        {
            HidePreviews();
            HideFishingLine();
            return;
        }

        if (currentState == FishingState.Idle || currentState == FishingState.Charging)
        {
            UpdateLandingPreview();
            HideFishingLine();
        }
        else
        {
            HidePreviews();
            UpdateFishingLine();
        }
    }

    /// <summary>
    /// Immediately snaps the fishing line to the live world-space RodTip transform
    /// after HotbarManager.AlignRodToForward() positions the rod.
    /// </summary>
    public void RefreshFishingLineFromRodTip()
    {
        if (fishingLine != null && fishingLine.enabled && activeBobber != null)
        {
            UpdateFishingLine();
        }
    }

    private bool CanFish()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay) return false;
        if (PlayerWaterSwimming.IsPlayerSwimming) return false;
        if (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive) return false;
        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen) return false;
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return false;
        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        bool hasZone = activeZone != null && activeZone.IsPlayerInZone;
        bool hasRod = hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.FishingRod);
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool sprinting = !aboardBoat && hotbarManager != null && hotbarManager.IsPlayerSprinting;
        return hasZone && hasRod && !sprinting;
    }

    private bool IsShiftLockedByForeman()
    {
        InsanityManager mgr = insanityManager != null ? insanityManager : InsanityManager.Instance;
        return mgr != null && mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam;
    }

    private void HandleIdleState()
    {
        indicatorUI?.Hide();
        DeadweightHUD.Instance?.HideFishingProgress();

        bool shiftLocked = IsShiftLockedByForeman();
        bool hasFishBox = FishBoxChest.HasFishBoxForFishing(transform);

        // While aboard the boat, BoatController displays the stopped-boat prompt; only drive the dock prompt on foot.
        bool onBoat = GetComponentInParent<BoatController>() != null;
        if (shiftLocked)
        {
            if (!showingIdlePrompt)
            {
                DeadweightHUD.Instance?.ShowPrompt("Talk to Foreman Vance by the pier [E] to start your shift before fishing!");
                showingIdlePrompt = true;
            }
        }
        else if (!hasFishBox)
        {
            if (!showingIdlePrompt)
            {
                DeadweightHUD.Instance?.ShowPrompt(onBoat
                    ? "No Fish Cooler aboard! Return to pier, grab your Fish Cooler [E] from the table, and board boat to fish."
                    : "Fishing requires your Fish Cooler! Pick up the Fish Cooler [E] from the table first.");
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

        if (IsPrimaryPressedDown)
        {
            if (shiftLocked)
            {
                DeadweightHUD.Instance?.ShowActionError(
                    "You cannot fish yet — talk to Foreman Vance by the pier [E] to start your shift first!",
                    3.6f);
                return;
            }
            if (!hasFishBox)
            {
                DeadweightHUD.Instance?.ShowActionError(
                    "You need your Fish Cooler to store caught fish! Grab it from the table [E] and bring it with you.",
                    3.8f);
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

        if (IsPrimaryHeld)
        {
            chargeProgress = Mathf.Clamp01(chargeProgress + chargeRate * Time.deltaTime);
            DeadweightHUD.Instance?.HidePrompt();
            DeadweightHUD.Instance?.HideFishingProgress();
            indicatorUI?.ShowCharging(chargeProgress, lastPreviewDistance, lastPreviewHitWater);
        }

        if (IsPrimaryReleased)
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
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BobberNibble, 0.94f, 0.05f, 0.04f);
                DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BobberNibble, activeBobber.Position, 0.65f);
                DeadweightVfxManager.Instance?.SpawnBobberNibbleRing(activeBobber.Position);
                nextNibbleAtRemaining = biteTimer * 0.45f;
            }

            indicatorUI?.ShowWaiting(nibbleVisualTimer > 0f);

            if (biteTimer <= 0f)
            {
                // TRUE BITE! Check if this is the Day 5 Boss Deep Bite
                isBossHooked = insanityManager != null && insanityManager.IsBossCatchReady;
                if (isBossHooked)
                {
                    // Calm before the storm — clear any lingering shadow enemies before the Boss struggle
                    FindAnyObjectByType<EnemySpawner>()?.ClearAllEnemies();
                    activeBobber.SetBossStruggleMode(true);
                    activeBobber.SetBiting(true);
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BiteAlert, 0.95f, 0.03f, 0.04f);
                    DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BobberNibble, activeBobber.Position, 0.90f);
                    DeadweightVfxManager.Instance?.SpawnBloodInkWaterSwirl(activeBobber.Position);
                    biteWindowTimer = biteWindowDuration + 1.25f;
                    currentState = FishingState.Hooked;
                    DeadweightHUD.Instance?.HidePrompt();
                    DeadweightHUD.Instance?.ShowNotification("The water falls dead silent... SOMETHING MASSIVE JUST BIT YOUR LINE!", 3.2f);
                    indicatorUI?.ShowBossBiteAlert(1f);
                }
                else
                {
                    PreRollHookedFish();
                    // Never spoil fish rarity on the bobber or HUD before the fish is actually landed
                    activeBobber.SetBossStruggleMode(false);
                    activeBobber.SetBiting(true, FishRarity.Common);
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BiteAlert, 0.92f, 0.04f, 0.04f);
                    DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BobberNibble, activeBobber.Position, 0.78f);
                    if (hookedIsHallucination)
                    {
                        DeadweightVfxManager.Instance?.SpawnBloodInkWaterSwirl(activeBobber.Position);
                    }
                    else
                    {
                        DeadweightVfxManager.Instance?.SpawnBobberNibbleRing(activeBobber.Position);
                    }
                    biteWindowTimer = hookedRarity == FishRarity.Mythic
                        ? Mathf.Max(2.2f, biteWindowDuration - 0.55f)
                        : biteWindowDuration;
                    currentState = FishingState.Hooked;
                    DeadweightHUD.Instance?.HidePrompt();
                    indicatorUI?.ShowBiteAlert(1f, FishRarity.Common, false);
                }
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
        float maxWin = isBossHooked
            ? (biteWindowDuration + 1.25f)
            : (hookedRarity == FishRarity.Mythic ? Mathf.Max(2.2f, biteWindowDuration - 0.55f) : biteWindowDuration);
        float remaining01 = maxWin > 0f ? Mathf.Clamp01(biteWindowTimer / maxWin) : 0f;
        bool isLev = hookedSpecies != null && hookedSpecies.IsLeviathan;
        if (isBossHooked)
        {
            indicatorUI?.ShowBossBiteAlert(remaining01);
        }
        else
        {
            indicatorUI?.ShowBiteAlert(remaining01, hookedRarity, isLev);
        }

        if (IsPrimaryPressedDown || IsPrimaryHeld)
        {
            // HOOK SET! Begin the fish fight (or heavy Boss / Mythic struggle) along the water surface
            currentState = FishingState.Reeling;
            unattendedEscapeTimer = 0f;
            showedEscapeWarning = false;
            currentTension = isBossHooked ? 22f : (hookedRarity == FishRarity.Mythic ? 24f : (hookedRarity == FishRarity.Rare ? 16f : 12f));
            bossHaulProgress = isBossHooked ? 0.06f : 0f;
            mythicHaulProgress = hookedRarity == FishRarity.Mythic ? 0.06f : 0f;
            isFishThrashing = false;
            fishPhaseTimer = isBossHooked
                ? Random.Range(1.05f, 1.55f)
                : (hookedRarity == FishRarity.Mythic
                    ? Random.Range(0.95f, 1.45f)
                    : (hookedRarity == FishRarity.Rare ? Random.Range(1.15f, 1.85f) : Random.Range(1.4f, 2.2f)));
            fishDartSeed = Random.Range(0f, 100f);
            activeBobber.SetBossStruggleMode(isBossHooked || hookedRarity == FishRarity.Mythic);
            activeBobber.SetReelingMode(true);

            if (isBossHooked)
            {
                FindAnyObjectByType<EnemySpawner>()?.ClearAllEnemies();
            }

            Vector3 tipXZ = GetHorizontalRefPoint();
            Vector3 bobXZ = new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z);
            initialHookDistance = Mathf.Max(catchDistance + 1.5f, Vector3.Distance(tipXZ, bobXZ));
            catchProgress01 = isBossHooked ? bossHaulProgress : mythicHaulProgress;
            return;
        }

        if (biteWindowTimer <= 0f)
        {
            DeadweightHUD.Instance?.ShowNotification(
                isBossHooked
                    ? "Whatever was down there slipped back into the deep... Cast again!"
                    : "Too slow — the fish slipped off the hook!",
                2.5f);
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

        if (isBossHooked)
        {
            HandleBossReelingState(tip);
            return;
        }

        if (hookedRarity == FishRarity.Mythic)
        {
            HandleMythicReelingState(tip);
            return;
        }

        // Gear bonus from Fiberglass / Carbon rods + Reinforced Tackle
        GetGearFishingBonus(out float gearReelMult, out float gearTensionMult);
        float diff = Mathf.Clamp(hookedDifficulty, 0.85f, 2.2f);
        bool isRare = hookedRarity == FishRarity.Rare;

        // Cycle fish behavior between Calm (reel safely) and Thrashing (ease off to avoid snap)
        fishPhaseTimer -= Time.deltaTime;
        if (fishPhaseTimer <= 0f)
        {
            isFishThrashing = !isFishThrashing;
            fishPhaseTimer = isFishThrashing
                ? (isRare ? Random.Range(1.05f, 1.80f) : Random.Range(0.90f, 1.55f))
                : (isRare ? Random.Range(1.30f, 2.15f) : Random.Range(1.65f, 2.60f));
        }

        bool holdingReel = IsPrimaryHeld;
        Vector3 toBobberXZ = activeBobber.Position - transform.position;
        toBobberXZ.y = 0f;
        Vector3 awayDir = toBobberXZ.sqrMagnitude > 0.001f ? toBobberXZ.normalized : transform.forward;
        Vector3 lateralAxis = Vector3.Cross(Vector3.up, awayDir).normalized;

        float dartFreq = isFishThrashing ? (7.5f * Mathf.Lerp(1f, 1.25f, diff - 1f)) : 3.2f;
        float dartWave = Mathf.Sin((Time.time + fishDartSeed) * dartFreq);
        Vector3 lateralPull = lateralAxis * (dartWave * fishResistanceStrength * diff * (isFishThrashing ? 1.35f : 0.35f));

        if (holdingReel)
        {
            unattendedEscapeTimer = Mathf.Max(0f, unattendedEscapeTimer - Time.deltaTime * 2.5f);
            if (unattendedEscapeTimer <= 0.5f) showedEscapeWarning = false;

            float baseTensionRate = isFishThrashing ? thrashTensionRate : calmTensionRate;
            float rarityTensionMult = isRare ? Mathf.Lerp(1.18f, 1.38f, (diff - 1.4f) / 0.6f) : 1.0f;
            currentTension += baseTensionRate * rarityTensionMult * gearTensionMult * Time.deltaTime;

            if (currentTension >= maxTension)
            {
                DeadweightHUD.Instance?.ShowNotification(
                    isRare
                        ? "<color=#4AB8FF>A Rare fish snapped your line!</color> Release [LMB] when it thrashes."
                        : "The line snapped! Release [LMB] when the fish thrashes.",
                    2.8f);
                ResetFishing();
                return;
            }

            float weightDrag = isRare ? Mathf.Lerp(0.76f, 0.56f, (diff - 1.4f) / 0.6f) : Mathf.Lerp(1.08f, 0.85f, (diff - 0.85f) / 0.45f);
            float activeSpeed = (isFishThrashing ? thrashReelSpeed : calmReelSpeed) * weightDrag * gearReelMult;
            DeadweightAudioManager.Instance?.PlayReelRatchetTick(tip.position, Mathf.Clamp01(activeSpeed / 8.5f));
            if (NormalizedTension >= 0.72f) DeadweightAudioManager.Instance?.PlayLineTensionCreak(tip.position, NormalizedTension);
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

            // Track slack/unattended time: counts up fast during calm windows, slowly during thrash ease-off
            float escapeRate = isFishThrashing ? 0.25f : 1.0f;
            unattendedEscapeTimer += Time.deltaTime * escapeRate;

            float escapeLimit = isRare ? Mathf.Max(3.2f, unattendedEscapeDuration - 0.5f) : unattendedEscapeDuration;
            if (!showedEscapeWarning && unattendedEscapeTimer >= escapeLimit * 0.55f)
            {
                showedEscapeWarning = true;
                DeadweightHUD.Instance?.ShowNotification("Hold [LMB] to reel! The fish is slipping off the hook!", 2.0f);
            }

            // While unattended or thrashing, the fish swims away so catch progress visibly decays
            float currentDist = Vector3.Distance(
                GetHorizontalRefPoint(),
                new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
            float maxRunDist = initialHookDistance + (isRare ? 4.2f : 3.0f);
            float driftSpeed = isFishThrashing
                ? thrashDriftBackSpeed * (isRare ? 1.45f : 1.0f)
                : slackDriftAwaySpeed * (isRare ? 1.25f : 1.0f);
            activeBobber.DriftAway(awayDir, driftSpeed, lateralPull * 0.65f);

            float newDist = Vector3.Distance(
                GetHorizontalRefPoint(),
                new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
            if (unattendedEscapeTimer >= escapeLimit || (unattendedEscapeTimer >= 1.8f && newDist >= maxRunDist))
            {
                DeadweightHUD.Instance?.ShowNotification(
                    isRare
                        ? "<color=#4AB8FF>The line went slack — the Rare fish escaped!</color>"
                        : "The line went slack — the fish escaped!",
                    2.8f);
                ResetFishing();
                return;
            }
        }

        float distNow = Vector3.Distance(
            GetHorizontalRefPoint(),
            new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
        float span = Mathf.Max(0.5f, initialHookDistance - catchDistance);
        catchProgress01 = Mathf.Clamp01(1f - (distNow - catchDistance) / span);

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HideFishingProgress();
        indicatorUI?.ShowReeling(catchProgress01, NormalizedTension, isFishThrashing, holdingReel, hookedRarity, false);
    }

    /// <summary>
    /// Brutal heavy Mythic fight (Glowfin, Crystal Carp, Mistcat, and the colossal Leviathan):
    /// Violent rapid surges that snap lines quickly if over-reeled, heavy weight drag that pulls back
    /// when easing off, and burst heave progress for rhythmic tapping/holding during calm windows!
    /// </summary>
    private void HandleMythicReelingState(Transform tip)
    {
        GetGearFishingBonus(out float gearReelMult, out float gearTensionMult);
        bool isLev = hookedSpecies != null && hookedSpecies.IsLeviathan;
        float diff = Mathf.Clamp(hookedDifficulty, 2.2f, 3.4f);
        float levMult = isLev ? 1.24f : 1.0f;

        fishPhaseTimer -= Time.deltaTime;
        if (fishPhaseTimer <= 0f)
        {
            isFishThrashing = !isFishThrashing;
            // Mythics thrash longer and calm windows are tighter!
            fishPhaseTimer = isFishThrashing
                ? Random.Range(1.25f, 2.05f) * (isLev ? 1.12f : 1.0f)
                : Random.Range(1.10f, 1.75f) * (isLev ? 0.88f : 1.0f);
        }

        bool holdingReel = IsPrimaryHeld;
        bool tappedReel = IsPrimaryPressedDown;

        Vector3 toBobberXZ = activeBobber.Position - transform.position;
        toBobberXZ.y = 0f;
        Vector3 awayDir = toBobberXZ.sqrMagnitude > 0.001f ? toBobberXZ.normalized : transform.forward;
        Vector3 lateralAxis = Vector3.Cross(Vector3.up, awayDir).normalized;

        float dartWave = Mathf.Sin((Time.time + fishDartSeed) * (isFishThrashing ? 10.5f : 4.5f));
        Vector3 lateralPull = lateralAxis * (dartWave * fishResistanceStrength * (isFishThrashing ? 2.55f : 0.90f) * levMult);

        if (holdingReel)
        {
            unattendedEscapeTimer = Mathf.Max(0f, unattendedEscapeTimer - Time.deltaTime * 2.5f);
            if (unattendedEscapeTimer <= 0.5f) showedEscapeWarning = false;

            float baseRate = isFishThrashing
                ? (thrashTensionRate * Mathf.Lerp(1.42f, 1.78f, (diff - 2.2f) / 1.2f))
                : (calmTensionRate * 1.48f);
            currentTension += baseRate * gearTensionMult * Time.deltaTime;

            if (tappedReel)
            {
                currentTension += (isFishThrashing ? 11.5f : 3.4f) * gearTensionMult;
                if (!isFishThrashing)
                {
                    // Rhythmic tapping during calm windows helps heave massive Mythics up!
                    mythicHaulProgress += (0.042f / levMult) * gearReelMult;
                }
            }

            if (currentTension >= maxTension)
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "The line snapped! Ease off [LMB] when a heavy catch surges!",
                    3.0f);
                ResetFishing();
                return;
            }

            float haulSpeed = isFishThrashing
                ? 0.024f
                : ((0.145f / levMult) * gearReelMult);
            mythicHaulProgress = Mathf.Clamp01(mythicHaulProgress + haulSpeed * Time.deltaTime);

            float stopDist = isLev ? Mathf.Max(5.2f, catchDistance + 3.2f) : Mathf.Max(2.6f, catchDistance + 0.8f);
            float moveSpeed = (isFishThrashing ? thrashReelSpeed * 0.36f : calmReelSpeed * 0.34f) * gearReelMult;
            DeadweightAudioManager.Instance?.PlayReelRatchetTick(tip.position, isFishThrashing ? 0.35f : 0.85f);
            if (NormalizedTension >= 0.72f) DeadweightAudioManager.Instance?.PlayLineTensionCreak(tip.position, NormalizedTension);
            activeBobber.ReelToward(tip.position, transform.position, moveSpeed, stopDist, lateralPull, isFishThrashing);
        }
        else
        {
            currentTension = Mathf.Max(0f, currentTension - (tensionDecayRate * 0.82f) * Time.deltaTime);

            float escapeRate = isFishThrashing ? 0.25f : 1.0f;
            unattendedEscapeTimer += Time.deltaTime * escapeRate;
            float escapeLimit = Mathf.Max(3.2f, unattendedEscapeDuration - 0.5f);
            if (!showedEscapeWarning && unattendedEscapeTimer >= escapeLimit * 0.55f)
            {
                showedEscapeWarning = true;
                DeadweightHUD.Instance?.ShowNotification("<color=#FFB830>Reel it in! The Mythic catch is breaking free!</color>", 2.0f);
            }

            float currentDist = Vector3.Distance(
                GetHorizontalRefPoint(),
                new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
            float maxRunDist = Mathf.Max(initialHookDistance + 6.5f, 18f);
            float minFloor = unattendedEscapeTimer >= 1.5f ? 0f : 0.01f;

            if (isFishThrashing)
            {
                // Violent underwater pullback drags away hard during Mythic surges!
                float slipMult = (2f - Mathf.Clamp(gearReelMult, 0.9f, 1.45f));
                mythicHaulProgress = Mathf.Max(minFloor, mythicHaulProgress - (0.095f * levMult * slipMult) * Time.deltaTime);
                float dragSpeed = currentDist < maxRunDist ? (thrashDriftBackSpeed * 2.4f * levMult) : 0.25f;
                activeBobber.DriftAway(awayDir, dragSpeed, lateralPull * 0.9f);
            }
            else
            {
                mythicHaulProgress = Mathf.Max(minFloor, mythicHaulProgress - (0.065f * levMult) * Time.deltaTime);
                activeBobber.DriftAway(awayDir, slackDriftAwaySpeed * 1.1f, lateralPull * 0.45f);
            }

            if (unattendedEscapeTimer >= escapeLimit || (unattendedEscapeTimer >= 1.5f && mythicHaulProgress <= 0f))
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "<color=#FFB830>The line went slack — the Mythic catch broke free into the deep!</color>",
                    3.0f);
                ResetFishing();
                return;
            }
        }

        catchProgress01 = Mathf.Clamp01(mythicHaulProgress);
        if (mythicHaulProgress >= 1f)
        {
            catchProgress01 = 1f;
            BeginCatch();
            return;
        }

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HideFishingProgress();
        indicatorUI?.ShowReeling(catchProgress01, NormalizedTension, isFishThrashing, holdingReel, FishRarity.Mythic, isLev);
    }

    private void GetGearFishingBonus(out float reelPowerMult, out float tensionMult)
    {
        reelPowerMult = 1.0f;
        tensionMult = 1.0f;
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv != null)
        {
            if (inv.equippedRodTier == 1) { reelPowerMult += 0.18f; tensionMult *= 0.88f; }
            else if (inv.equippedRodTier >= 2) { reelPowerMult += 0.38f; tensionMult *= 0.74f; }

            if (inv.hasReinforcedTackle)
            {
                reelPowerMult += 0.16f;
                tensionMult *= 0.86f;
            }
        }
    }

    private void PreRollHookedFish()
    {
        bool isDeepWater = GetComponentInParent<BoatController>() != null ||
                           (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard);
        int day = insanityManager != null ? insanityManager.currentDay : 1;
        float currentInsanity = insanityManager != null ? insanityManager.insanity : 0f;
        bool allowHallucination = insanityManager != null
            ? (insanityManager.IsHallucinating && insanityManager.IsQuestActive)
            : (currentInsanity >= mediumHighInsanityThreshold);

        if (insanityManager != null)
        {
            insanityManager.RollNextCatch(isDeepWater, allowHallucination, out hookedEntry, out hookedWeightKg);
        }
        else
        {
            DeepLureFishCatalog.FishSpeciesDef rolled = DeepLureFishCatalog.RollRandomFish(isDeepWater, day, out hookedWeightKg);
            hookedEntry = InsanityManager.CreateEntryFromSpecies(rolled);
        }

        hookedIsHallucination = hookedEntry != null && hookedEntry.rarity == FishRarity.Anomaly;
        hookedSpecies = hookedIsHallucination || hookedEntry == null
            ? null
            : DeepLureFishCatalog.FindSpecies(!string.IsNullOrEmpty(hookedEntry.speciesId) ? hookedEntry.speciesId : hookedEntry.displayName);
        hookedRarity = hookedIsHallucination
            ? FishRarity.Anomaly
            : (hookedSpecies != null ? hookedSpecies.rarity : (hookedEntry != null ? hookedEntry.rarity : FishRarity.Common));
        hookedDifficulty = hookedSpecies != null ? hookedSpecies.fightDifficulty : (hookedIsHallucination ? 1.15f : 1.0f);
    }

    /// <summary>
    /// Heavy Day 5 Boss Struggle reel: violently drags the line during surges, rewards holding & tapping [LMB]
    /// during calm windows (scaled by rod upgrades & Reinforced Tackle), and skips the fish preview to breach straight out of the water.
    /// </summary>
    private void HandleBossReelingState(Transform tip)
    {
        int tapsReq = activeZone != null ? Mathf.Max(6, activeZone.bossReelTapsRequired) : 12;
        float decayFactor = activeZone != null ? Mathf.Clamp(activeZone.bossStruggleDecayRate, 0.35f, 1.5f) : 1.0f;

        fishPhaseTimer -= Time.deltaTime;
        if (fishPhaseTimer <= 0f)
        {
            isFishThrashing = !isFishThrashing;
            fishPhaseTimer = isFishThrashing
                ? Random.Range(1.15f, 1.80f)
                : Random.Range(1.55f, 2.35f);
        }

        bool holdingReel = IsPrimaryHeld;
        bool tappedReel = IsPrimaryPressedDown;

        Vector3 toBobberXZ = activeBobber.Position - transform.position;
        toBobberXZ.y = 0f;
        Vector3 awayDir = toBobberXZ.sqrMagnitude > 0.001f ? toBobberXZ.normalized : transform.forward;
        Vector3 lateralAxis = Vector3.Cross(Vector3.up, awayDir).normalized;

        float dartWave = Mathf.Sin((Time.time + fishDartSeed) * (isFishThrashing ? 9.5f : 4.2f));
        Vector3 lateralPull = lateralAxis * (dartWave * fishResistanceStrength * (isFishThrashing ? 2.45f : 0.85f));

        if (holdingReel)
        {
            unattendedEscapeTimer = Mathf.Max(0f, unattendedEscapeTimer - Time.deltaTime * 2.5f);
            if (unattendedEscapeTimer <= 0.5f) showedEscapeWarning = false;

            float tensionRate = isFishThrashing ? (thrashTensionRate * 1.28f) : (calmTensionRate * 1.35f);
            currentTension += tensionRate * Time.deltaTime;

            if (tappedReel)
            {
                currentTension += isFishThrashing ? 9.0f : 3.2f;
                if (!isFishThrashing)
                {
                    // Rapid tapping [LMB] during calm windows gives heavy heave bursts scaled by rod/tackle upgrades
                    bossHaulProgress += 0.48f / tapsReq;
                }
            }

            if (currentTension >= maxTension)
            {
                DeadweightHUD.Instance?.ShowNotification("THE LINE SNAPPED! Cast again and release [LMB] when she drags under!", 3.2f);
                ResetFishing();
                return;
            }

            float haulRate = isFishThrashing
                ? 0.042f
                : (0.165f * (12f / tapsReq));
            bossHaulProgress = Mathf.Clamp01(bossHaulProgress + haulRate * Time.deltaTime);

            // Keep bobber churning out in open water (stops ~5.8m away so the Boss breaches dramatically in front of you!)
            float bossPullStopDist = Mathf.Max(5.8f, catchDistance + 3.8f);
            float activeSpeed = isFishThrashing ? (thrashReelSpeed * 0.45f) : (calmReelSpeed * 0.38f);
            DeadweightAudioManager.Instance?.PlayReelRatchetTick(tip.position, isFishThrashing ? 0.45f : 0.95f);
            if (NormalizedTension >= 0.72f) DeadweightAudioManager.Instance?.PlayLineTensionCreak(tip.position, NormalizedTension);
            activeBobber.ReelToward(
                tip.position,
                transform.position,
                activeSpeed,
                bossPullStopDist,
                lateralPull,
                isFishThrashing);
        }
        else
        {
            currentTension = Mathf.Max(0f, currentTension - (tensionDecayRate * 0.86f) * Time.deltaTime);

            float escapeRate = isFishThrashing ? 0.25f : 1.0f;
            unattendedEscapeTimer += Time.deltaTime * escapeRate;
            float bossEscapeLimit = unattendedEscapeDuration + 1.0f;
            float minFloor = unattendedEscapeTimer >= 1.8f ? 0f : 0.02f;

            float currentDist = Vector3.Distance(
                GetHorizontalRefPoint(),
                new Vector3(activeBobber.Position.x, 0f, activeBobber.Position.z));
            float maxRunDist = Mathf.Max(initialHookDistance + 5.5f, 16f);

            if (isFishThrashing)
            {
                // Violent underwater pullback drags line back out if you're easing off during a surge
                bossHaulProgress = Mathf.Max(minFloor, bossHaulProgress - (0.082f * decayFactor) * Time.deltaTime);
                float dragSpeed = currentDist < maxRunDist ? (thrashDriftBackSpeed * 2.25f * decayFactor) : 0.25f;
                activeBobber.DriftAway(awayDir, dragSpeed, lateralPull * 0.85f);
            }
            else
            {
                bossHaulProgress = Mathf.Max(minFloor, bossHaulProgress - (0.055f * decayFactor) * Time.deltaTime);
                activeBobber.DriftAway(awayDir, slackDriftAwaySpeed, lateralPull * 0.40f);
            }

            if (unattendedEscapeTimer >= bossEscapeLimit || (unattendedEscapeTimer >= 1.8f && bossHaulProgress <= 0f))
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "Whatever was down there slipped back into the deep... Cast again!",
                    3.0f);
                ResetFishing();
                return;
            }
        }

        catchProgress01 = Mathf.Clamp01(bossHaulProgress);

        if (bossHaulProgress >= 1f)
        {
            // BOSS BREACH! Skip normal fish preview completely and erupt straight from the black water!
            Vector3 breachPos = activeBobber.Position;
            HideFishingLine();
            indicatorUI?.Hide();
            DeadweightHUD.Instance?.HidePrompt();
            DeadweightHUD.Instance?.HideFishingProgress();

            if (insanityManager != null)
            {
                insanityManager.SpawnBossFromCatch(breachPos, transform);
            }
            ResetFishing();
            return;
        }

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HideFishingProgress();
        indicatorUI?.ShowBossReeling(catchProgress01, NormalizedTension, isFishThrashing, holdingReel);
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
        // rod hold, overhead cast windup, forward whip, and reeling crank.
        // Do NOT force UpperBody layer weight to 0f here — AimBehaviourBasic owns UpperBody weight for Rifle ADS!
        if (HasAnimatorParameter("IsFishing", AnimatorControllerParameterType.Bool))
        {
            animator.SetBool("IsFishing", false);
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
        unattendedEscapeTimer = 0f;
        showedEscapeWarning = false;
        castFlightTimer = 0f;

        if (castCoroutine != null) StopCoroutine(castCoroutine);
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CastWhoosh, transform.position + Vector3.up * 1.4f, 0.78f);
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
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BobberPlop, hitPosition, 0.78f);
        DeadweightVfxManager.Instance?.SpawnBobberSplash(hitPosition, heavy: false);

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

        // Never show a normal fish preview when the Boss is hooked — breach directly out of the water!
        if (insanityManager != null && insanityManager.IsBossCatchReady)
        {
            Vector3 breachPos = activeBobber != null ? activeBobber.Position : transform.position + transform.forward * 8f;
            insanityManager.SpawnBossFromCatch(breachPos, transform);
            ResetFishing();
            return;
        }

        catchInProgress = true;
        catchCoroutine = StartCoroutine(CompleteCatchAfterPullUp());
    }

    private IEnumerator CompleteCatchAfterPullUp()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, catchPullUpDelay));

        Vector3 catchPosition = activeBobber != null ? activeBobber.Position : transform.position;
        if (hookedEntry == null)
        {
            PreRollHookedFish();
        }

        InsanityManager.CatchEntry entry = hookedEntry;
        DeepLureFishCatalog.FishSpeciesDef spec = hookedSpecies;
        float weight = hookedWeightKg;
        bool isHighInsanity = hookedIsHallucination;
        FishRarity rarity = hookedRarity;

        if (isHighInsanity)
        {
            // Human body part catch: sickening wet gore squelch + dissonant horror stinger + blood-ink water swirl + psychological screen pulse!
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BodyPartCatchStinger, 0.92f, 0.03f, 0.04f);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.ShadowSpawnHorrorSting, 0.85f, 0.03f, 0.04f);
            DeadweightAudioManager.Instance?.TriggerBodyPartDread(26f);
            DeadweightVfxManager.Instance?.SpawnBloodInkWaterSwirl(catchPosition);
            DeadweightVfxManager.Instance?.TriggerPsychologicalPulse(1.30f);
        }
        else
        {
            if (rarity == FishRarity.Mythic)
            {
                // Mythic Fish: dramatic heavy splash + rich shimmering triumphant harmonic fanfare
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FishSplashCatch, 0.88f, 0.03f, 0.03f);
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.MythicCatchFanfare, 0.98f, 0.02f, 0.02f);
            }
            else if (rarity == FishRarity.Rare)
            {
                // Rare Fish: bigger water splash + bright 3-note ascending chime chord
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FishSplashCatch, 0.72f, 0.04f, 0.04f);
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.RareCatchChime, 0.96f, 0.02f, 0.03f);
            }
            else
            {
                // Common Fish: light water splash + soft wooden marimba/pluck pop
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CommonCatchPop, 0.92f, 0.05f, 0.05f);
            }
            DeadweightVfxManager.Instance?.SpawnBobberSplash(catchPosition, heavy: rarity != FishRarity.Common);
        }

        // ── ALL 4 MYTHIC FISH PLAY THE CINEMATIC CAMERA CUTSCENE! ──
        // Because Glowfin, Crystal Carp, Mistcat, and normal Leviathan catches all open with
        // the exact same letterbox camera cut & water breach, the player never suspects when
        // a Mythic Leviathan twists mid-breach into the secret eat-you Easter egg!
        if (!isHighInsanity && rarity == FishRarity.Mythic && spec != null)
        {
            catchCoroutine = null;
            bool suppressBotEasterEggDeath = DeadweightAutoPlayBot.Instance != null
                && DeadweightAutoPlayBot.Instance.AutoFinishGameEnabled
                && DeadweightAutoPlayBot.Instance.BotGodModeAndInfAmmo;
            if (spec.IsLeviathan && !suppressBotEasterEggDeath && Random.value < leviathanAmbushChance)
            {
                ResetFishing();
                LeviathanAmbushCutscene.PlayAmbush(transform, catchPosition, weight);
                yield break;
            }

            // Capture local values before ResetFishing clears hooked fields
            InsanityManager.CatchEntry capturedEntry = entry;
            float capturedWeight = weight;
            Vector3 capturedPos = catchPosition;
            ResetFishing();
            LeviathanAmbushCutscene.PlayMythicCatchCutscene(
                transform,
                capturedPos,
                spec,
                capturedWeight,
                onCompleted: () => RegisterCatch(capturedPos, capturedEntry, capturedWeight, false));
            yield break;
        }

        // Register catch (including Body Parts!) IMMEDIATELY upon pull-up so moving, sprinting,
        // or swapping to the Rifle during the hold preview can NEVER drop the catch or skip quota counting!
        RegisterCatch(catchPosition, entry, weight, isHighInsanity, resetAfter: false);

        activeCatchPreview = insanityManager != null
            ? insanityManager.CreateCatchPreview(
                entry,
                catchPosition,
                isHighInsanity,
                weight,
                transform,
                catchHoldPoint,
                1f)
            : CreateFallbackCatchPreview(entry, weight);

        if (activeCatchPreview != null)
        {
            float displaySec = rarity == FishRarity.Rare ? 2.0f : caughtFishDisplayDuration;
            yield return new WaitForSeconds(Mathf.Max(0f, displaySec));
            Destroy(activeCatchPreview);
            activeCatchPreview = null;
        }

        catchCoroutine = null;
        ResetFishing();
    }

    private GameObject CreateFallbackCatchPreview(InsanityManager.CatchEntry entry, float weightKg)
    {
        DeepLureFishCatalog.FishSpeciesDef spec = entry != null
            ? DeepLureFishCatalog.FindSpecies(!string.IsNullOrEmpty(entry.speciesId) ? entry.speciesId : entry.displayName)
            : null;
        float realLen = DeepLureFishCatalog.ComputeTargetLengthMeters(spec, weightKg);
        bool isGiant = spec != null && (spec.IsLeviathan || realLen > 1.45f);
        float previewLen = isGiant ? realLen : Mathf.Clamp(realLen, 0.28f, 0.88f);
        GameObject preview = DeepLureFishCatalog.BuildFishVisual(
            spec,
            weightKg,
            entry != null && entry.rarity == FishRarity.Anomaly,
            overrideTargetLengthMeters: previewLen,
            catchDisplayName: entry != null ? entry.displayName : null);
        if (!isGiant)
        {
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 holdPos = transform.position + fwd * 0.64f + Vector3.up * 1.18f;
            preview.transform.SetParent(transform, true);
            preview.transform.SetPositionAndRotation(holdPos, Quaternion.LookRotation(right, Vector3.up));
        }
        else
        {
            float dist = Mathf.Clamp(DeepLureFishCatalog.ComputeTargetLengthMeters(spec, weightKg) * 0.8f + 1.4f, 1.8f, 9.5f);
            preview.transform.SetPositionAndRotation(
                transform.position + transform.forward * dist + Vector3.up * 1.6f,
                Quaternion.LookRotation(transform.right, Vector3.up));
        }
        return preview;
    }

    private void RegisterCatch(Vector3 catchPosition, InsanityManager.CatchEntry entry, float weight, bool isHighInsanity, bool resetAfter = true)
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
            FishRarity r = isHighInsanity ? FishRarity.Anomaly : entry.rarity;
            int val = DeepLureFishCatalog.CalculateSellValueByName(entry.displayName, weight, isHighInsanity);
            FishItemData fishData = ScriptableObject.CreateInstance<FishItemData>();
            fishData.itemName = entry.displayName;
            fishData.itemType = ItemType.Fish;
            fishData.fishName = entry.displayName;
            fishData.flavorText = entry.flavorText;
            fishData.weightKg = weight;
            fishData.rarity = r;
            fishData.isHallucination = isHighInsanity;
            fishData.sellValue = val;
            fishData.caughtOnDay = 1;

            DeadweightInventory.Instance?.AddCatch(
                entry.displayName, entry.flavorText, weight, isHighInsanity, fishData.caughtOnDay, fishData, r, val);
            hotbarManager?.AddItem(fishData);
            string richName = DeepLureFishCatalog.FormatFishRichLabel(entry.displayName, r);
            DeadweightHUD.Instance?.ShowNotification($"Caught: {richName} ({weight:F1} kg) — <color=#8BE0A2>${val}</color>!", 3.2f);
        }

        if (resetAfter)
        {
            ResetFishing();
        }
    }

    private InsanityManager.CatchEntry PickCatchEntry(bool isHighInsanity)
    {
        if (isHighInsanity && insanityManager != null && insanityManager.hallucinationCatches != null && insanityManager.hallucinationCatches.Count > 0)
        {
            return insanityManager.hallucinationCatches[Random.Range(0, insanityManager.hallucinationCatches.Count)];
        }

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

        bool heavyLine = isBossHooked || hookedRarity == FishRarity.Mythic;
        bool taut = currentState == FishingState.Reeling || currentState == FishingState.Hooked;
        float sag = taut
            ? Mathf.Lerp(heavyLine ? 0.04f : 0.10f, 0.005f, tension)
            : (activeBobber.IsInWater ? waterSlackSag : 0.08f);

        float baseWidth = (heavyLine && taut) ? 0.012f : 0.008f;
        fishingLine.startWidth = baseWidth;
        fishingLine.endWidth = baseWidth * 0.82f;

        for (int i = 0; i < lineSegmentCount; i++)
        {
            float t = i / (float)(lineSegmentCount - 1);
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y -= Mathf.Sin(t * Mathf.PI) * sag;
            if (heavyLine && currentState == FishingState.Reeling && i > 0 && i < lineSegmentCount - 1)
            {
                float vib = Mathf.Sin(Time.time * 48f + i * 1.4f) * (isFishThrashing ? 0.042f : 0.016f);
                point += Vector3.up * vib;
            }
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
        unattendedEscapeTimer = 0f;
        showedEscapeWarning = false;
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
        isBossHooked = false;
        bossHaulProgress = 0f;
        hookedEntry = null;
        hookedSpecies = null;
        hookedWeightKg = 0f;
        hookedIsHallucination = false;
        hookedRarity = FishRarity.Common;
        hookedDifficulty = 1.0f;
        mythicHaulProgress = 0f;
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
