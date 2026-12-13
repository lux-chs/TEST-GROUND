using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Weighted 3D Blackwater Fishing Boat controller.
/// Features:
/// - Smooth FixedUpdate throttle, water drag, and SmoothDamp rudder steering.
/// - Clean HelmSeat player parenting with locomotion/physics/collider lock while sailing.
/// - SmoothDamp/Slerp sailing chase camera behind the stern with cursor lock.
/// - Anchor mode [F] for boat fishing & combat, plus Sister Mara spotlight upgrades.
/// </summary>
public class BoatController : MonoBehaviour
{
    public enum BowAxis
    {
        PositiveZ,
        NegativeZ,
        PositiveX,
        NegativeX
    }

    public static BoatController ActiveBoat { get; private set; }

    [Header("1. Throttle & Rudder Steering")]
    [Tooltip("Which local axis of this boat model points toward the visual bow (Fisher_Boat.fbx points along NegativeX).")]
    public BowAxis bowAxis = BowAxis.NegativeX;
    public float maxForwardSpeed = 14.5f;
    public float maxReverseSpeed = 7.0f;
    public float acceleration = 11.5f;
    public float waterDrag = 3.2f;
    public float turnSpeed = 95f;
    [Range(0.05f, 1.0f)]
    [Tooltip("SmoothDamp time (seconds) for rudder turn rate build-up and damping.")]
    public float turnSmoothness = 0.09f;
    public bool reverseTurnInvert = true;
    [Range(0.1f, 1.0f)]
    [Tooltip("Minimum turn authority when stationary/docking so you can pivot quickly away from fast enemies.")]
    public float minPivotTurnFactor = 0.85f;

    [Header("2. Water Buoyancy & Hull Stability")]
    public float waterSurfaceY = -0.42f;
    public float bobAmplitude = 0.06f;
    public float bobFrequency = 1.4f;
    public float maxBankAngle = 4.5f;
    public float maxPitchAngle = 2.5f;
    public float tiltSmoothSpeed = 4.0f;

    [Header("3. Playable Water Bounds (Expanded Plane)")]
    public float minX = -105f;
    public float maxX = 105f;
    public float minZ = 10.5f;
    public float maxZ = 210f;

    [Header("4. Boarding, Helm Seat & Pier Docking")]
    [Tooltip("Optional child Transform where the player stands/sits while steering. Auto-created if left empty.")]
    public Transform helmSeat;
    public Vector3 defaultHelmSeatLocalPos = new Vector3(0.95f, 0.45f, 0f);
    public Vector3 pierDisembarkPosition = new Vector3(0f, 0.9f, 10.5f);
    public float boardInteractDistance = 7.5f;
    public float pierDockRadius = 16f;
    [Tooltip("Maximum boat speed at which the player can cast their fishing rod directly from the boat.")]
    public float maxFishingSpeed = 1.6f;

    [Header("4b. Deck Movement Bounds (Stay Inside Boat)")]
    [Tooltip("Walk speed when moving around the boat deck in Deck Walk mode [F].")]
    public float deckWalkSpeed = 2.6f;
    public float deckTurnSpeed = 10f;
    [Tooltip("Automatically compute safe local deck bounds from the boat mesh so the player cannot fall out.")]
    public bool autoComputeDeckBounds = true;
    [Tooltip("Clamped local X range (min, max) on the boat deck.")]
    public Vector2 deckBoundsX = new Vector2(-1.35f, 1.35f);
    [Tooltip("Clamped local Z range (min, max) on the boat deck.")]
    public Vector2 deckBoundsZ = new Vector2(-0.65f, 0.65f);
    [Tooltip("Local Y height of the boat deck floor.")]
    public float deckFloorY = 0.45f;

    [Header("5. Sailing Chase Camera")]
    public float chaseCamDistance = 8.5f;
    public float chaseCamHeight = 3.8f;
    public float chaseCamLookAhead = 6.0f;
    public float chaseCamLookHeight = 1.4f;
    public float chaseCamPositionSmoothTime = 0.14f;
    public float chaseCamRotationSmooth = 9.5f;

    [Header("6. Deep Water Objective")]
    public Vector3 deepWaterBuoyPosition = new Vector3(0f, 0.25f, 48f);
    public float deepWaterRadius = 18f;

    // Player & Camera references
    private BasicBehaviour playerBehaviour;
    private MoveBehaviour playerMoveBehaviour;
    private AimBehaviourBasic playerAimBehaviour;
    private FlyBehaviour playerFlyBehaviour;
    private Animator playerAnimator;
    private Transform playerTransform;
    private Rigidbody playerRb;
    private FishingController playerFishing;
    private ThirdPersonOrbitCamBasic orbitCam;
    private Camera mainCamera;

    private readonly List<Collider> cachedPlayerColliders = new List<Collider>();
    private readonly List<bool> savedColliderStates = new List<bool>();
    private Transform savedPlayerParent;

    // Boat components
    private Rigidbody boatRb;
    private BoxCollider hullCollisionProxy;
    private Vector3 hullLocalCenter = new Vector3(0f, 0.45f, 0f);
    private Vector3 hullHalfExtents = new Vector3(2.8f, 0.55f, 1.25f);
    private readonly Collider[] hullOverlapBuffer = new Collider[24];
    private FishingZone boatFishingZone;
    private Light bowSpotlight;

    // Runtime state
    private bool isPlayerAboard;
    private bool isDrivingBoat = true;
    private bool usingOrbitCamAboard;
    private bool reachedDeepWaterToday;
    private bool showingShoreBoatPrompt;
    private Vector3 deckLocalPos;
    private Quaternion deckLocalRot = Quaternion.identity;

    private float throttleInput;
    private float steerInput;
    private bool botControlActive;
    private float botThrottleInput;
    private float botSteerInput;
    private float currentSpeed;
    private float currentTurnRate;
    private float turnRateVelocity;
    private float currentYaw;
    private float currentBank;
    private float currentPitch;
    private float baseY;
    private Vector3 chaseCamVelocity;

    public bool IsPlayerAboard => isPlayerAboard;
    public bool IsDrivingBoat => isPlayerAboard && isDrivingBoat;
    public bool IsStoppedForFishing => isPlayerAboard && Mathf.Abs(currentSpeed) <= maxFishingSpeed;
    public bool IsSailing => isPlayerAboard && isDrivingBoat;
    public float CurrentSpeed => currentSpeed;
    public Vector2 DeckBoundsX => deckBoundsX;
    public Vector2 DeckBoundsZ => deckBoundsZ;
    public float DeckFloorY => deckFloorY;
    public Vector3 HullLocalCenter => hullLocalCenter;
    public Vector3 HullHalfExtents => hullHalfExtents;

    /// <summary>
    /// Computes boat-local coordinates for a swimming enemy to latch onto the nearest outer hull
    /// side/stern, vault over the gunwale rim, and land firmly on the walkable boat deck.
    /// </summary>
    public void GetBoatBoardingPoints(
        Vector3 fromWorldPos,
        int slotSeed,
        out Vector3 waterApproachLocal,
        out Vector3 gunwaleApexLocal,
        out Vector3 deckLandingLocal)
    {
        Vector3 localFrom = transform.InverseTransformPoint(fromWorldPos);

        // Spread multiple boarding enemies slightly along the hull so they don't overlap identically
        float jitter = ((Mathf.Abs(slotSeed) % 5) - 2) * 0.28f;

        float hullMinX = hullLocalCenter.x - hullHalfExtents.x;
        float hullMaxX = hullLocalCenter.x + hullHalfExtents.x;
        float hullMinZ = hullLocalCenter.z - hullHalfExtents.z;
        float hullMaxZ = hullLocalCenter.z + hullHalfExtents.z;

        bool lengthAlongX = (bowAxis == BowAxis.PositiveX || bowAxis == BowAxis.NegativeX);

        float approachX;
        float approachZ;
        float apexX;
        float apexZ;
        float landX;
        float landZ;

        if (lengthAlongX)
        {
            // Boat length is along local X; port/starboard sides are -Z / +Z
            float sideSignZ = localFrom.z >= hullLocalCenter.z ? 1f : -1f;
            float clampedX = Mathf.Clamp(localFrom.x + jitter, deckBoundsX.x, deckBoundsX.y);
            float gunwaleZ = sideSignZ > 0f ? hullMaxZ : hullMinZ;
            float deckEdgeZ = sideSignZ > 0f ? deckBoundsZ.y : deckBoundsZ.x;

            // Check if approaching straight from the stern
            float sternSignX = bowAxis == BowAxis.NegativeX ? 1f : -1f;
            bool nearStern = (sternSignX > 0f && localFrom.x > hullMaxX - 0.15f)
                          || (sternSignX < 0f && localFrom.x < hullMinX + 0.15f);

            if (nearStern)
            {
                float sternX = sternSignX > 0f ? hullMaxX : hullMinX;
                float deckSternX = sternSignX > 0f ? deckBoundsX.y : deckBoundsX.x;
                float clampedZ = Mathf.Clamp(localFrom.z + jitter * 0.5f, deckBoundsZ.x, deckBoundsZ.y);

                approachX = sternX + sternSignX * 0.42f;
                approachZ = clampedZ;
                apexX = sternX - sternSignX * 0.05f;
                apexZ = clampedZ;
                landX = deckSternX;
                landZ = clampedZ;
            }
            else
            {
                approachX = clampedX;
                approachZ = gunwaleZ + sideSignZ * 0.42f;
                apexX = clampedX;
                apexZ = gunwaleZ - sideSignZ * 0.05f;
                landX = clampedX;
                landZ = deckEdgeZ;
            }
        }
        else
        {
            // Boat length is along local Z; port/starboard sides are -X / +X
            float sideSignX = localFrom.x >= hullLocalCenter.x ? 1f : -1f;
            float clampedZ = Mathf.Clamp(localFrom.z + jitter, deckBoundsZ.x, deckBoundsZ.y);
            float gunwaleX = sideSignX > 0f ? hullMaxX : hullMinX;
            float deckEdgeX = sideSignX > 0f ? deckBoundsX.y : deckBoundsX.x;

            approachX = gunwaleX + sideSignX * 0.42f;
            approachZ = clampedZ;
            apexX = gunwaleX - sideSignX * 0.05f;
            apexZ = clampedZ;
            landX = deckEdgeX;
            landZ = clampedZ;
        }

        waterApproachLocal = new Vector3(approachX, deckFloorY - 0.85f, approachZ);
        gunwaleApexLocal = new Vector3(apexX, deckFloorY + 0.42f, apexZ);
        deckLandingLocal = new Vector3(
            Mathf.Clamp(landX, deckBoundsX.x, deckBoundsX.y),
            deckFloorY,
            Mathf.Clamp(landZ, deckBoundsZ.x, deckBoundsZ.y));
    }

    /// <summary>
    /// Horizontal world-space forward direction aligned strictly with the boat's visual bow.
    /// </summary>
    public Vector3 VisualBowForward
    {
        get
        {
            Vector3 fwd = transform.TransformDirection(GetLocalBowDirection());
            fwd.y = 0f;
            return fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
        }
    }

    public bool IsInDeepWater => Vector3.Distance(
        new Vector3(transform.position.x, 0f, transform.position.z),
        new Vector3(deepWaterBuoyPosition.x, 0f, deepWaterBuoyPosition.z)) <= deepWaterRadius
        || transform.position.z >= 30f;

    public bool IsNearPier => Vector3.Distance(
        new Vector3(transform.position.x, 0f, transform.position.z),
        new Vector3(pierDisembarkPosition.x, 0f, pierDisembarkPosition.z)) <= pierDockRadius
        || transform.position.z <= 17.5f;

    public bool IsNearLighthouseDock
    {
        get
        {
            Vector3 dock = BlackwaterTownBuilder.GetLiveLighthouseDockCenter();
            return Vector3.Distance(
                new Vector3(transform.position.x, 0f, transform.position.z),
                new Vector3(dock.x, 0f, dock.z)) <= BlackwaterTownBuilder.LighthouseDockRadius;
        }
    }

    void Awake()
    {
        ActiveBoat = this;
        UpgradeLegacyHandlingDefaults();
        // Keep the keel seated inside the water surface rather than levitating above BaseWaterY (-0.15f)
        if (waterSurfaceY > -0.32f) waterSurfaceY = -0.42f;
        baseY = waterSurfaceY;
        currentYaw = transform.eulerAngles.y;

        boatRb = GetComponent<Rigidbody>();
        if (boatRb != null)
        {
            boatRb.useGravity = false;
            boatRb.isKinematic = true;
            boatRb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        ApplyBoatPaletteMaterial();
        EnsureHelmSeat();
        EnsureHullCollisionProxy();
        if (autoComputeDeckBounds) ComputeDeckBoundsFromMesh();
        EnsureBoatFishingZone();
        EnsureBowSpotlight();
    }

    private void UpgradeLegacyHandlingDefaults()
    {
        // Upgrade slower scene-serialized boat handling values so the rudder & throttle stay snappy against fast enemies
        if (turnSpeed < 70f)
        {
            maxForwardSpeed = Mathf.Max(maxForwardSpeed, 14.5f);
            maxReverseSpeed = Mathf.Max(maxReverseSpeed, 7.0f);
            acceleration = Mathf.Max(acceleration, 11.5f);
            waterDrag = Mathf.Max(waterDrag, 3.2f);
            turnSpeed = 95f;
            turnSmoothness = Mathf.Min(turnSmoothness, 0.09f);
            minPivotTurnFactor = Mathf.Max(minPivotTurnFactor, 0.85f);
            chaseCamPositionSmoothTime = Mathf.Min(chaseCamPositionSmoothTime, 0.14f);
            chaseCamRotationSmooth = Mathf.Max(chaseCamRotationSmooth, 9.5f);
        }
    }

    void Start()
    {
        CachePlayerAndCameraReferences();
        RefreshSpotlightVisuals();
        EnsureDeepWaterBuoy();
    }

    void OnDestroy()
    {
        if (ActiveBoat == this) ActiveBoat = null;
    }

    void Update()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay
            || Time.timeScale == 0f
            || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive))
        {
            throttleInput = 0f;
            steerInput = 0f;
            return;
        }

        if (playerTransform == null) CachePlayerAndCameraReferences();
        if (playerTransform == null) return;

        if (!isPlayerAboard)
        {
            throttleInput = 0f;
            steerInput = 0f;
            HandleShoreBoardingPrompt();
            return;
        }

        HandleAboardInputAndPrompts();
        UpdateBoatObjectives();
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // 1. Throttle & Water Drag (coasts smoothly to a stop)
        float activeThrottle = IsSailing ? throttleInput : 0f;
        if (Mathf.Abs(activeThrottle) > 0.05f)
        {
            float targetSpeed = activeThrottle > 0f
                ? activeThrottle * maxForwardSpeed
                : activeThrottle * maxReverseSpeed;
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * dt);
        }
        else
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, waterDrag * dt);
        }

        // 2. Rudder Steering with SmoothDamp angular damping & speed scaling
        float activeSteer = IsSailing ? steerInput : 0f;
        float speedRatio = Mathf.Clamp01(Mathf.Abs(currentSpeed) / Mathf.Max(0.1f, maxForwardSpeed));
        float speedTurnAuthority = Mathf.Lerp(minPivotTurnFactor, 1f, speedRatio);
        float reverseSign = (reverseTurnInvert && currentSpeed < -0.25f) ? -1f : 1f;

        float targetTurnRate = activeSteer * turnSpeed * speedTurnAuthority * reverseSign;
        currentTurnRate = Mathf.SmoothDamp(currentTurnRate, targetTurnRate, ref turnRateVelocity, Mathf.Max(0.02f, turnSmoothness), Mathf.Infinity, dt);

        currentYaw += currentTurnRate * dt;

        // 3. Wave-driven buoyancy + throttle pitch & rudder banking; X & Z never tumble
        Vector3 currentBoatPos = boatRb != null ? boatRb.position : transform.position;
        Vector3 bowDirNow = Quaternion.Euler(0f, currentYaw, 0f) * GetLocalBowDirection();
        Vector3 rightDirNow = Vector3.Cross(Vector3.up, bowDirNow).normalized;
        float waveCenter = BlackwaterWaterPhysics.SampleWaveHeight(currentBoatPos, Time.fixedTime);
        float waveBow = BlackwaterWaterPhysics.SampleWaveHeight(currentBoatPos + bowDirNow * 2.2f, Time.fixedTime);
        float waveStern = BlackwaterWaterPhysics.SampleWaveHeight(currentBoatPos - bowDirNow * 2.2f, Time.fixedTime);
        float waveRight = BlackwaterWaterPhysics.SampleWaveHeight(currentBoatPos + rightDirNow * 1.1f, Time.fixedTime);
        float waveLeft = BlackwaterWaterPhysics.SampleWaveHeight(currentBoatPos - rightDirNow * 1.1f, Time.fixedTime);

        float wavePitch = Mathf.Clamp((waveStern - waveBow) * 18f, -5.5f, 5.5f);
        float waveRoll = Mathf.Clamp((waveLeft - waveRight) * 20f, -6.5f, 6.5f);

        float targetBank = -Mathf.Clamp(currentTurnRate / Mathf.Max(1f, turnSpeed), -1f, 1f) * maxBankAngle * Mathf.Lerp(0.25f, 1f, speedRatio) + waveRoll;
        float targetPitch = -Mathf.Clamp(currentSpeed / Mathf.Max(1f, maxForwardSpeed), -1f, 1f) * maxPitchAngle + wavePitch;
        currentBank = Mathf.Lerp(currentBank, targetBank, 1f - Mathf.Exp(-tiltSmoothSpeed * dt));
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, 1f - Mathf.Exp(-tiltSmoothSpeed * dt));

        Quaternion nextRotation = BuildHullRotation(currentYaw, currentPitch, currentBank);

        // 4. Move strictly along the visual bow forward axis & resolve solid collisions (dock, pilings, shoreline, rocks)
        Vector3 moveForward = nextRotation * GetLocalBowDirection();
        moveForward.y = 0f;
        if (moveForward.sqrMagnitude > 0.0001f) moveForward.Normalize();

        Vector3 nextPos = currentBoatPos + moveForward * (currentSpeed * dt);
        nextPos.x = Mathf.Clamp(nextPos.x, minX, maxX);
        nextPos.z = Mathf.Clamp(nextPos.z, minZ, maxZ);
        float surfaceOffset = baseY - BlackwaterWaterPhysics.BaseWaterY;
        nextPos.y = waveCenter + surfaceOffset + Mathf.Sin(Time.fixedTime * bobFrequency) * (bobAmplitude * 0.45f);

        ResolveHullCollisions(ref nextPos, nextRotation, moveForward);
        nextPos.x = Mathf.Clamp(nextPos.x, minX, maxX);
        nextPos.z = Mathf.Clamp(nextPos.z, minZ, maxZ);

        if (boatRb != null)
        {
            boatRb.MovePosition(nextPos);
            boatRb.MoveRotation(nextRotation);
        }
        else
        {
            transform.SetPositionAndRotation(nextPos, nextRotation);
        }

        // Drive AimBehaviourBasic camera offsets while aboard (since BasicBehaviour is disabled aboard)
        if (isPlayerAboard && playerAimBehaviour != null && playerAimBehaviour.IsAiming)
        {
            playerAimBehaviour.LocalFixedUpdate();
        }
    }

    void LateUpdate()
    {
        if (!isPlayerAboard) return;

        bool isAimingRifle = playerAimBehaviour != null && playerAimBehaviour.IsAiming;
        bool isActivelyFishing = playerFishing != null && playerFishing.CurrentState != FishingController.FishingState.Idle;
        bool devFreeCam = BlackwaterInputGuard.IsDevFreeCamActive || BlackwaterInputGuard.IsCameraTransitionActive;
        bool wantOrbitCam = !isDrivingBoat || isAimingRifle || isActivelyFishing;

        if (!devFreeCam)
        {
            bool orbitOutOfSync = orbitCam != null && orbitCam.enabled != wantOrbitCam;
            if (wantOrbitCam != usingOrbitCamAboard || orbitOutOfSync)
            {
                usingOrbitCamAboard = wantOrbitCam;
                if (wantOrbitCam)
                {
                    SyncOrbitCamFromMainCamera();
                    SetChaseCameraActive(active: false);
                }
                else
                {
                    chaseCamVelocity = Vector3.zero;
                    SetChaseCameraActive(active: true);
                }
            }
        }

        // Keep player parented to boat and clamped safely inside the deck
        if (playerTransform != null)
        {
            if (playerTransform.parent != transform)
            {
                playerTransform.SetParent(transform, false);
            }

            if (isDrivingBoat)
            {
                deckLocalPos = helmSeat != null ? helmSeat.localPosition : defaultHelmSeatLocalPos;
                playerTransform.localPosition = deckLocalPos;

                if (!isAimingRifle && !isActivelyFishing)
                {
                    deckLocalRot = Quaternion.LookRotation(GetLocalBowDirection(), Vector3.up);
                    playerTransform.localRotation = deckLocalRot;
                }
            }
            else
            {
                deckLocalPos.x = Mathf.Clamp(deckLocalPos.x, deckBoundsX.x, deckBoundsX.y);
                deckLocalPos.z = Mathf.Clamp(deckLocalPos.z, deckBoundsZ.x, deckBoundsZ.y);
                deckLocalPos.y = deckFloorY;
                playerTransform.localPosition = deckLocalPos;

                if (!isAimingRifle && !isActivelyFishing)
                {
                    playerTransform.localRotation = deckLocalRot;
                }
            }

            if (isAimingRifle)
            {
                playerAimBehaviour.LocalLateUpdate();
                deckLocalRot = playerTransform.localRotation;
            }
            else if (isActivelyFishing)
            {
                deckLocalRot = playerTransform.localRotation;
            }
        }

        // Smooth Sailing Chase Camera behind the stern when driving and not aiming
        // Never fight or overwrite the camera during Mythic catch / Leviathan / unlock / dialogue cutscenes!
        if (!devFreeCam && !wantOrbitCam && !BlackwaterInputGuard.IsCameraTransitionActive && mainCamera != null)
        {
            UpdateSailingChaseCamera();
        }
    }

    private void SyncOrbitCamFromMainCamera()
    {
        if (orbitCam == null || mainCamera == null) return;
        Vector3 euler = mainCamera.transform.eulerAngles;
        float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        orbitCam.SetAngles(euler.y, -pitch);
    }

    private void UpdateSailingChaseCamera()
    {
        // Lock & hide cursor during active sailing (unless paused/menu is open)
        bool uiOpen = Time.timeScale == 0f
                      || (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
                      || (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen)
                      || (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen);

        if (!uiOpen && (Cursor.lockState != CursorLockMode.Locked || Cursor.visible))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        Vector3 bowFwd = VisualBowForward;
        Vector3 desiredCamPos = transform.position - bowFwd * chaseCamDistance + Vector3.up * chaseCamHeight;
        mainCamera.transform.position = Vector3.SmoothDamp(
            mainCamera.transform.position,
            desiredCamPos,
            ref chaseCamVelocity,
            Mathf.Max(0.02f, chaseCamPositionSmoothTime));

        Vector3 lookTarget = transform.position + bowFwd * chaseCamLookAhead + Vector3.up * chaseCamLookHeight;
        Vector3 lookDir = lookTarget - mainCamera.transform.position;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            mainCamera.transform.rotation = Quaternion.Slerp(
                mainCamera.transform.rotation,
                targetRot,
                1f - Mathf.Exp(-chaseCamRotationSmooth * Time.deltaTime));
        }
    }

    public void SetBotBoatInput(float throttle, float steer)
    {
        botControlActive = true;
        botThrottleInput = Mathf.Clamp(throttle, -1f, 1f);
        botSteerInput = Mathf.Clamp(steer, -1f, 1f);
    }

    public void ClearBotBoatInput()
    {
        botControlActive = false;
        botThrottleInput = 0f;
        botSteerInput = 0f;
    }

    private void HandleAboardInputAndPrompts()
    {
        // Clear, forgiving [E] to exit boat onto Blackwater Pier or Lighthouse Island Dock
        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            if (IsNearPier || IsNearLighthouseDock)
            {
                DisembarkBoat();
                return;
            }
            else
            {
                DeadweightHUD.Instance?.ShowActionError("Sail closer to Blackwater Pier or Lighthouse Island Dock and press [E] to exit.", 2.8f);
            }
        }

        // Disable boat movement while actively casting/reeling a fish
        bool activelyFishing = playerFishing != null && playerFishing.CurrentState != FishingController.FishingState.Idle;

        // Toggle between Helm (drive boat) and Deck Walk using [C] so [F] stays 100% free for picking up items on the boat
        if (!activelyFishing && Input.GetKeyDown(KeyCode.C))
        {
            isDrivingBoat = !isDrivingBoat;
            if (isDrivingBoat)
            {
                deckLocalPos = helmSeat != null ? helmSeat.localPosition : defaultHelmSeatLocalPos;
                ResetPlayerWalkAnimator();
            }
            else
            {
                throttleInput = 0f;
                steerInput = 0f;
                deckLocalPos = helmSeat != null ? helmSeat.localPosition : defaultHelmSeatLocalPos;
                deckLocalPos.x = Mathf.Clamp(deckLocalPos.x, deckBoundsX.x, deckBoundsX.y);
                deckLocalPos.z = Mathf.Clamp(deckLocalPos.z, deckBoundsZ.x, deckBoundsZ.y);
                deckLocalPos.y = deckFloorY;
            }
        }

        if (activelyFishing)
        {
            throttleInput = 0f;
            steerInput = 0f;
            ResetPlayerWalkAnimator();
        }
        else if (isDrivingBoat)
        {
            throttleInput = botControlActive ? botThrottleInput : Input.GetAxis("Vertical");
            steerInput = botControlActive ? botSteerInput : Input.GetAxis("Horizontal");
            ResetPlayerWalkAnimator();
        }
        else
        {
            throttleInput = 0f;
            steerInput = 0f;
            HandleDeckWalking();
        }

        // If the Fish Cooler ended up in CarriedByPlayer state (e.g. boarded mid-pickup animation),
        // immediately stow it onto the boat deck so it never blocks fishing or rifle ADS/firing.
        if (FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer)
        {
            FishBoxChest.Instance.OnPlayerBoardBoat(this);
        }

        // Automatically enable fishing whenever the boat slows down / stops
        if (boatFishingZone == null) EnsureBoatFishingZone();
        bool canFishNow = IsStoppedForFishing && Mathf.Abs(throttleInput) < 0.05f;
        if (boatFishingZone != null)
        {
            boatFishingZone.SetManualPlayerInZone(canFishNow);
        }
        if (playerFishing != null)
        {
            playerFishing.SetActiveZone(canFishNow ? boatFishingZone : null);
        }

        // Keep Rifle aiming & firing available at ALL times while aboard the boat
        if (playerAimBehaviour != null && !playerAimBehaviour.enabled)
        {
            playerAimBehaviour.enabled = true;
        }

        if (!activelyFishing)
        {
            bool gunUnlocked = BlackwaterLoopManager.Instance == null || BlackwaterLoopManager.Instance.gunUnlocked;
            bool nearDock = IsNearPier || IsNearLighthouseDock;
            string exitLabel = IsNearLighthouseDock ? "Lighthouse Island" : "Pier";
            if (!isDrivingBoat)
            {
                if (nearDock)
                {
                    DeadweightHUD.Instance?.ShowPrompt(gunUnlocked
                        ? $"DECK WALK — [W/A/S/D] Move   |   [C] Take Helm   |   [F] Pick Up   |   [RMB+LMB] ADS Shoot   |   [E] Exit to {exitLabel}"
                        : $"DECK WALK — [W/A/S/D] Move   |   [C] Take Helm   |   [F] Pick Up   |   [E] Exit to {exitLabel}");
                }
                else
                {
                    DeadweightHUD.Instance?.ShowPrompt(gunUnlocked
                        ? "DECK WALK — [W/A/S/D] Move   |   [C] Take Helm   |   [F] Pick Up   |   [2] Rod / [3] Rifle   |   [RMB+LMB] ADS Shoot"
                        : "DECK WALK — [W/A/S/D] Move   |   [C] Take Helm   |   [F] Pick Up   |   [2] Fishing Rod");
                }
            }
            else if (nearDock)
            {
                DeadweightHUD.Instance?.ShowPrompt(gunUnlocked
                    ? $"[E] Exit Boat onto {exitLabel}   |   [W/S] Sail   [A/D] Steer   |   [C] Walk Deck   |   [RMB+LMB] ADS Shoot"
                    : $"[E] Exit Boat onto {exitLabel}   |   [W/S] Sail   [A/D] Steer   |   [C] Walk Deck");
            }
            else if (canFishNow)
            {
                DeadweightHUD.Instance?.ShowPrompt(gunUnlocked
                    ? "BOAT STOPPED — [C] Walk Deck   |   [2] Fish [LMB]   |   [3] Rifle [RMB+LMB]   |   [W/S] Sail"
                    : "BOAT STOPPED — [C] Walk Deck   |   [2] Fish [LMB]   |   [W/S] Sail");
            }
            else
            {
                DeadweightHUD.Instance?.ShowPrompt(gunUnlocked
                    ? "SAILING — [W/S] Throttle   [A/D] Steer   |   [C] Walk Deck   |   [RMB+LMB] ADS Shoot   |   Pier [E] Exit"
                    : "SAILING — [W/S] Throttle   [A/D] Steer   |   [C] Walk Deck   |   Pier [E] Exit");
            }
        }
    }

    private void HandleDeckWalking()
    {
        float h = Input.GetAxis("Horizontal");
        float v = Input.GetAxis("Vertical");
        Vector2 input = new Vector2(h, v);
        if (input.sqrMagnitude > 1f) input.Normalize();

        bool isAiming = playerAimBehaviour != null && playerAimBehaviour.IsAiming;

        if (input.sqrMagnitude > 0.0025f)
        {
            // Move relative to the active camera's horizontal basis
            Vector3 camFwd = mainCamera != null ? mainCamera.transform.forward : VisualBowForward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude < 0.0001f) camFwd = VisualBowForward;
            camFwd.Normalize();

            Vector3 camRight = mainCamera != null ? mainCamera.transform.right : Vector3.Cross(Vector3.up, camFwd);
            camRight.y = 0f;
            if (camRight.sqrMagnitude < 0.0001f) camRight = Vector3.Cross(Vector3.up, camFwd);
            camRight.Normalize();

            Vector3 worldMove = (camFwd * input.y + camRight * input.x);
            Vector3 localMove = transform.InverseTransformDirection(worldMove);
            localMove.y = 0f;

            float speed = isAiming ? deckWalkSpeed * 0.65f : deckWalkSpeed;
            deckLocalPos += localMove * (speed * Time.deltaTime);

            // Strictly clamp inside the boat deck so the player can NEVER fall out
            deckLocalPos.x = Mathf.Clamp(deckLocalPos.x, deckBoundsX.x, deckBoundsX.y);
            deckLocalPos.z = Mathf.Clamp(deckLocalPos.z, deckBoundsZ.x, deckBoundsZ.y);
            deckLocalPos.y = deckFloorY;

            if (!isAiming && localMove.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(localMove.normalized, Vector3.up);
                deckLocalRot = Quaternion.Slerp(deckLocalRot, targetRot, 1f - Mathf.Exp(-deckTurnSpeed * Time.deltaTime));
            }
        }

        if (playerAnimator != null)
        {
            float animSpeed = input.magnitude * (isAiming ? 0.5f : 0.7f);
            SetAnimatorFloatIfExists(playerAnimator, "H", h);
            SetAnimatorFloatIfExists(playerAnimator, "V", v);
            SetAnimatorFloatIfExists(playerAnimator, "Speed", animSpeed);
            SetAnimatorBoolIfExists(playerAnimator, "Grounded", true);
        }
    }

    private void ResetPlayerWalkAnimator()
    {
        if (playerAnimator == null) return;
        SetAnimatorFloatIfExists(playerAnimator, "H", 0f);
        SetAnimatorFloatIfExists(playerAnimator, "V", 0f);
        SetAnimatorFloatIfExists(playerAnimator, "Speed", 0f);
        SetAnimatorBoolIfExists(playerAnimator, "Grounded", true);
    }

    public void BoardBoat()
    {
        if (playerTransform == null) CachePlayerAndCameraReferences();
        if (playerTransform == null) return;

        EnsureHelmSeat();

        isPlayerAboard = true;
        isDrivingBoat = true;
        usingOrbitCamAboard = false;
        deckLocalPos = helmSeat != null ? helmSeat.localPosition : defaultHelmSeatLocalPos;
        deckLocalRot = Quaternion.LookRotation(GetLocalBowDirection(), Vector3.up);
        currentSpeed = 0f;
        currentTurnRate = 0f;
        turnRateVelocity = 0f;
        chaseCamVelocity = Vector3.zero;
        savedPlayerParent = playerTransform.parent;

        SetPlayerSailingLock(lockedForSailing: true);
        SetChaseCameraActive(active: true);

        RefreshSpotlightVisuals();
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        cooler?.OnPlayerBoardBoat(this);

        bool hasCoolerAboard = cooler == null || cooler.IsOnBoat || cooler.IsCarriedByPlayer;
        if (!hasCoolerAboard)
        {
            DeadweightHUD.Instance?.ShowNotification(
                "<color=#FFD58A><b>Foreman Vance:</b></color> \"Hold on! You forgot your Fish Cooler—it's sitting on the table. Grab it [E] and bring it aboard or you won't be able to store any fish out there!\"",
                6.2f);
        }
    }

    public void DisembarkBoat()
    {
        if (!isPlayerAboard) return;

        if (boatFishingZone != null) boatFishingZone.SetManualPlayerInZone(false);
        if (playerFishing != null) playerFishing.SetActiveZone(null);

        isPlayerAboard = false;
        isDrivingBoat = true;
        usingOrbitCamAboard = false;
        botControlActive = false;
        botThrottleInput = 0f;
        botSteerInput = 0f;
        throttleInput = 0f;
        steerInput = 0f;
        currentSpeed = 0f;
        currentTurnRate = 0f;
        turnRateVelocity = 0f;

        SetChaseCameraActive(active: false);
        SetPlayerSailingLock(lockedForSailing: false);

        bool dockedAtLighthouse = IsNearLighthouseDock && !IsNearPier;

        if (playerTransform != null)
        {
            playerTransform.SetParent(savedPlayerParent, true);

            if (dockedAtLighthouse)
            {
                playerTransform.position = BlackwaterTownBuilder.GetLiveLighthouseDisembarkPos();
                playerTransform.rotation = Quaternion.Euler(0f, -90f, 0f);

                // Moor the boat cleanly beside the Lighthouse Island dock so the player & bot can always re-board without swimming!
                Vector3 lhDock = BlackwaterTownBuilder.GetLiveLighthouseDockCenter();
                TeleportBoat(new Vector3(lhDock.x + 1.5f, baseY, lhDock.z - 4.2f), 180f);
            }
            else
            {
                // Place the player safely on the pier or nearest shoreline land spot
                bool nearPier = Vector3.Distance(transform.position, pierDisembarkPosition) <= pierDockRadius;
                Vector3 exitPos = nearPier
                    ? pierDisembarkPosition
                    : new Vector3(Mathf.Clamp(transform.position.x, -100f, 100f), 0.5f, 6.2f);
                playerTransform.position = exitPos;
                playerTransform.rotation = Quaternion.Euler(0f, 180f, 0f);

                // Moor the boat cleanly right beside the wooden pier edge so it can be boarded directly next morning without swimming!
                if (nearPier)
                {
                    TeleportBoat(new Vector3(4.2f, baseY, 12.6f), 90f);
                }
            }
            FishBoxChest.Instance?.OnPlayerDisembarkBoat(playerTransform);
        }

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.ShowNotification(
            dockedAtLighthouse ? "Docked at Lighthouse Island (Sister Mara)." : "Exited boat onto Blackwater Pier.",
            2.2f);
    }

    private void SetPlayerSailingLock(bool lockedForSailing)
    {
        if (lockedForSailing)
        {
            if (playerBehaviour != null)
            {
                playerBehaviour.ClearMovementAndLocksForVehicle();
                playerBehaviour.enabled = false;
            }
            if (playerMoveBehaviour != null) playerMoveBehaviour.enabled = false;
            if (playerAimBehaviour != null) playerAimBehaviour.enabled = true;
            if (playerFlyBehaviour != null) playerFlyBehaviour.enabled = false;

            ResetPlayerWalkAnimator();

            if (playerRb != null)
            {
                if (!playerRb.isKinematic)
                {
                    playerRb.linearVelocity = Vector3.zero;
                    playerRb.angularVelocity = Vector3.zero;
                }
                playerRb.useGravity = false;
                playerRb.isKinematic = true;
            }

            CacheAndSetPlayerColliders(enabled: false);

            if (playerTransform != null)
            {
                playerTransform.SetParent(transform, false);
                playerTransform.localPosition = deckLocalPos;
                playerTransform.localRotation = deckLocalRot;
            }
        }
        else
        {
            CacheAndSetPlayerColliders(enabled: true);

            if (playerRb != null)
            {
                playerRb.isKinematic = false;
                playerRb.useGravity = true;
                playerRb.linearVelocity = Vector3.zero;
                playerRb.angularVelocity = Vector3.zero;
            }

            if (playerBehaviour != null) playerBehaviour.enabled = true;
            if (playerMoveBehaviour != null) playerMoveBehaviour.enabled = true;
            if (playerAimBehaviour != null) playerAimBehaviour.enabled = true;
            if (playerFlyBehaviour != null) playerFlyBehaviour.enabled = true;
        }
    }

    private void SetChaseCameraActive(bool active)
    {
        if (orbitCam != null)
        {
            orbitCam.enabled = !active;
        }

        if (active && Time.timeScale > 0f)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void CacheAndSetPlayerColliders(bool enabled)
    {
        if (playerTransform == null) return;

        if (!enabled)
        {
            cachedPlayerColliders.Clear();
            savedColliderStates.Clear();
            foreach (Collider col in playerTransform.GetComponentsInChildren<Collider>(true))
            {
                if (col == null) continue;
                cachedPlayerColliders.Add(col);
                savedColliderStates.Add(col.enabled);
                col.enabled = false;
            }
        }
        else
        {
            for (int i = 0; i < cachedPlayerColliders.Count; i++)
            {
                if (cachedPlayerColliders[i] != null)
                {
                    cachedPlayerColliders[i].enabled = savedColliderStates[i];
                }
            }
            cachedPlayerColliders.Clear();
            savedColliderStates.Clear();
        }
    }

    private void CachePlayerAndCameraReferences()
    {
        playerBehaviour = FindAnyObjectByType<BasicBehaviour>();
        if (playerBehaviour != null)
        {
            playerTransform = playerBehaviour.transform;
            playerMoveBehaviour = playerBehaviour.GetComponent<MoveBehaviour>();
            playerAimBehaviour = playerBehaviour.GetComponent<AimBehaviourBasic>();
            playerFlyBehaviour = playerBehaviour.GetComponent<FlyBehaviour>();
            playerAnimator = playerBehaviour.GetComponentInChildren<Animator>();
            playerRb = playerBehaviour.GetComponent<Rigidbody>();
            playerFishing = playerBehaviour.GetComponent<FishingController>();
        }

        mainCamera = Camera.main;
        if (mainCamera != null)
        {
            orbitCam = mainCamera.GetComponent<ThirdPersonOrbitCamBasic>();
        }
    }

    private void HandleShoreBoardingPrompt()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            if (showingShoreBoatPrompt)
            {
                DeadweightHUD.Instance?.HidePrompt();
                showingShoreBoatPrompt = false;
            }
            return;
        }

        float dist = Vector3.Distance(playerTransform.position, transform.position);
        if (dist <= boardInteractDistance)
        {
            DeadweightHUD.Instance?.ShowPrompt("Fishing Boat  —  [E] Board & Set Sail");
            showingShoreBoatPrompt = true;
            if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
            {
                DeadweightHUD.Instance?.HidePrompt();
                showingShoreBoatPrompt = false;
                BoardBoat();
            }
        }
        else if (showingShoreBoatPrompt)
        {
            DeadweightHUD.Instance?.HidePrompt();
            showingShoreBoatPrompt = false;
        }
    }

    private void UpdateBoatObjectives()
    {
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        InsanityManager mgr = InsanityManager.Instance;
        if (loop == null) return;
        if (mgr != null && mgr.CurrentPhase != InsanityManager.DailyPhase.Sunset_QuestActive) return;

        if (loop.currentPhase == BlackwaterLoopManager.DayPhase.Phase1_Fishing)
        {
            if (!reachedDeepWaterToday && IsInDeepWater)
            {
                reachedDeepWaterToday = true;
                if (mgr == null || mgr.IsTutorialEnabled)
                {
                    DeadweightHUD.Instance?.ShowNotification("Reached Deep Fishing Waters! Stop the boat, equip Rod [2], and hold [LMB] to fish.", 3.4f);
                }
            }
            else if (reachedDeepWaterToday && IsNearPier)
            {
                reachedDeepWaterToday = false;
                // Never trigger Night Ambush when Day 5 Boss is ready, active, or already defeated!
                if (mgr == null || (!mgr.IsBossCatchReady && !mgr.IsBossActive && !mgr.IsBossDefeated))
                {
                    loop.BeginPhase2Voyage(fromJumpscare: false);
                }
            }
        }
    }

    public void ResetDailyObjectiveState()
    {
        reachedDeepWaterToday = false;
    }

    public void TeleportBoat(Vector3 worldPos, float yawDegrees)
    {
        if (worldPos.z < 18f) reachedDeepWaterToday = false;
        currentYaw = yawDegrees;
        currentSpeed = 0f;
        currentTurnRate = 0f;
        turnRateVelocity = 0f;
        currentBank = 0f;
        currentPitch = 0f;
        Quaternion rot = BuildHullRotation(currentYaw, 0f, 0f);
        if (boatRb != null)
        {
            boatRb.position = worldPos;
            boatRb.rotation = rot;
        }
        transform.SetPositionAndRotation(worldPos, rot);
        Physics.SyncTransforms();
    }

    private Vector3 GetLocalBowDirection()
    {
        return bowAxis switch
        {
            BowAxis.NegativeZ => Vector3.back,
            BowAxis.PositiveX => Vector3.right,
            BowAxis.NegativeX => Vector3.left,
            _ => Vector3.forward
        };
    }

    private Quaternion BuildHullRotation(float yawDeg, float pitchDeg, float bankDeg)
    {
        // Apply pitch around local right of bow and bank around local bow axis so X/Z stay clamped regardless of bowAxis
        Quaternion yawRot = Quaternion.Euler(0f, yawDeg, 0f);
        Vector3 localBow = GetLocalBowDirection();
        Vector3 localRight = Vector3.Cross(Vector3.up, localBow).normalized;
        Quaternion tiltRot = Quaternion.AngleAxis(pitchDeg, localRight) * Quaternion.AngleAxis(bankDeg, localBow);
        return yawRot * tiltRot;
    }

    private void EnsureHullCollisionProxy()
    {
        // Fit a clean hull BoxCollider to the boat mesh so ComputePenetration blocks clipping into the dock, pilings & shoreline
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
        Bounds localBounds = default;
        bool hasBounds = false;

        foreach (MeshFilter mf in filters)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds b = mf.sharedMesh.bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;
            for (int ix = -1; ix <= 1; ix += 2)
            for (int iy = -1; iy <= 1; iy += 2)
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Vector3 localCorner = transform.InverseTransformPoint(
                    mf.transform.TransformPoint(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z)));
                if (!hasBounds) { localBounds = new Bounds(localCorner, Vector3.zero); hasBounds = true; }
                else localBounds.Encapsulate(localCorner);
            }
        }

        if (hasBounds && localBounds.size.x > 0.5f && localBounds.size.z > 0.5f)
        {
            // Keep vertical collision slice around the waterline/dock height (y = 0.0 .. 1.1m) so it reliably hits dock planks
            hullLocalCenter = new Vector3(localBounds.center.x, 0.52f, localBounds.center.z);
            hullHalfExtents = new Vector3(
                Mathf.Max(0.8f, localBounds.extents.x * 0.96f + 0.08f),
                0.55f,
                Mathf.Max(0.8f, localBounds.extents.z * 0.96f + 0.08f));
        }

        Transform existingProxy = transform.Find("BoatHullCollider");
        if (existingProxy != null)
        {
            hullCollisionProxy = existingProxy.GetComponent<BoxCollider>();
        }
        if (hullCollisionProxy == null)
        {
            GameObject proxyObj = new GameObject("BoatHullCollider");
            proxyObj.transform.SetParent(transform, false);
            hullCollisionProxy = proxyObj.AddComponent<BoxCollider>();
        }
        hullCollisionProxy.isTrigger = false;
        hullCollisionProxy.center = hullLocalCenter;
        hullCollisionProxy.size = hullHalfExtents * 2f;
    }

    private void ResolveHullCollisions(ref Vector3 candidatePos, Quaternion candidateRot, Vector3 moveForward)
    {
        if (hullCollisionProxy == null) return;

        int waterLayer = LayerMask.NameToLayer("Water");
        int interactableLayer = LayerMask.NameToLayer("Interactable");

        Vector3 lossy = transform.lossyScale;
        Vector3 worldHalfExtents = new Vector3(
            Mathf.Abs(hullHalfExtents.x * lossy.x),
            Mathf.Abs(hullHalfExtents.y * lossy.y),
            Mathf.Abs(hullHalfExtents.z * lossy.z));
        Vector3 scaledLocalCenter = Vector3.Scale(hullLocalCenter, lossy);

        // Run up to 3 depenetration iterations so corners (dock + shoreline) resolve cleanly with zero clipping
        for (int iter = 0; iter < 3; iter++)
        {
            Vector3 boxCenter = candidatePos + candidateRot * scaledLocalCenter;
            int hitCount = Physics.OverlapBoxNonAlloc(
                boxCenter,
                worldHalfExtents,
                hullOverlapBuffer,
                candidateRot,
                ~0,
                QueryTriggerInteraction.Ignore);

            bool pushedThisIter = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider other = hullOverlapBuffer[i];
                if (other == null || other == hullCollisionProxy) continue;
                if (other.transform.IsChildOf(transform)) continue;
                if (playerTransform != null && other.transform.IsChildOf(playerTransform)) continue;
                if (other.CompareTag("Player")) continue;
                if (waterLayer >= 0 && other.gameObject.layer == waterLayer) continue;
                if (interactableLayer >= 0 && other.gameObject.layer == interactableLayer) continue;
                if (other.GetComponentInParent<ShadowEnemy>() != null || other.GetComponentInParent<BossEnemy>() != null) continue;
                if (other.GetComponentInParent<FishingZone>() != null && other.isTrigger) continue;
                if (IsBuoyCollider(other)) continue;

                if (Physics.ComputePenetration(
                    hullCollisionProxy,
                    candidatePos,
                    candidateRot,
                    other,
                    other.transform.position,
                    other.transform.rotation,
                    out Vector3 pushDir,
                    out float pushDist))
                {
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 0.0001f)
                    {
                        Vector3 fallback = candidatePos - other.bounds.center;
                        fallback.y = 0f;
                        pushDir = fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
                    }
                    else
                    {
                        pushDir.Normalize();
                    }

                    candidatePos += pushDir * (pushDist + 0.03f);
                    pushedThisIter = true;

                    // Damp velocity pushing into the obstacle while preserving tangential slide along the dock
                    float intoObstacle = Vector3.Dot(moveForward * currentSpeed, -pushDir);
                    if (intoObstacle > 0f)
                    {
                        currentSpeed *= 0.25f;
                    }
                }
            }

            if (!pushedThisIter) break;
        }
    }

    private void EnsureHelmSeat()
    {
        if (helmSeat != null) return;
        Transform existing = transform.Find("HelmSeat");
        if (existing != null)
        {
            helmSeat = existing;
            return;
        }

        GameObject seatObj = new GameObject("HelmSeat");
        seatObj.transform.SetParent(transform, false);
        seatObj.transform.localPosition = defaultHelmSeatLocalPos;
        seatObj.transform.localRotation = Quaternion.identity;
        helmSeat = seatObj.transform;
    }

    private void ComputeDeckBoundsFromMesh()
    {
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
        bool foundAny = false;
        float minLocalX = float.MaxValue;
        float maxLocalX = float.MinValue;
        float minLocalZ = float.MaxValue;
        float maxLocalZ = float.MinValue;

        foreach (MeshFilter mf in filters)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds b = mf.sharedMesh.bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;

            for (int ix = -1; ix <= 1; ix += 2)
            for (int iy = -1; iy <= 1; iy += 2)
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Vector3 localCorner = transform.InverseTransformPoint(
                    mf.transform.TransformPoint(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z)));
                if (localCorner.x < minLocalX) minLocalX = localCorner.x;
                if (localCorner.x > maxLocalX) maxLocalX = localCorner.x;
                if (localCorner.z < minLocalZ) minLocalZ = localCorner.z;
                if (localCorner.z > maxLocalZ) maxLocalZ = localCorner.z;
                foundAny = true;
            }
        }

        if (!foundAny) return;

        float sizeX = maxLocalX - minLocalX;
        float sizeZ = maxLocalZ - minLocalZ;
        if (sizeX < 0.5f || sizeZ < 0.5f) return;

        bool lengthAlongX = (bowAxis == BowAxis.PositiveX || bowAxis == BowAxis.NegativeX);
        float insetX = sizeX * (lengthAlongX ? 0.22f : 0.30f);
        float insetZ = sizeZ * (lengthAlongX ? 0.30f : 0.22f);

        float safeMinX = minLocalX + insetX;
        float safeMaxX = maxLocalX - insetX;
        float safeMinZ = minLocalZ + insetZ;
        float safeMaxZ = maxLocalZ - insetZ;

        if (safeMinX >= safeMaxX)
        {
            float midX = (minLocalX + maxLocalX) * 0.5f;
            safeMinX = midX - 0.35f;
            safeMaxX = midX + 0.35f;
        }
        if (safeMinZ >= safeMaxZ)
        {
            float midZ = (minLocalZ + maxLocalZ) * 0.5f;
            safeMinZ = midZ - 0.35f;
            safeMaxZ = midZ + 0.35f;
        }

        // Always keep HelmSeat comfortably inside the deck bounds
        Vector3 seat = helmSeat != null ? helmSeat.localPosition : defaultHelmSeatLocalPos;
        safeMinX = Mathf.Min(safeMinX, seat.x);
        safeMaxX = Mathf.Max(safeMaxX, seat.x);
        safeMinZ = Mathf.Min(safeMinZ, seat.z);
        safeMaxZ = Mathf.Max(safeMaxZ, seat.z);

        deckBoundsX = new Vector2(safeMinX, safeMaxX);
        deckBoundsZ = new Vector2(safeMinZ, safeMaxZ);
        deckFloorY = seat.y;
    }

    public void ApplyBoatPaletteMaterial()
    {
        Texture2D paletteTex = Resources.Load<Texture2D>("Boat_ColorPalette");
#if UNITY_EDITOR
        if (paletteTex == null)
        {
            paletteTex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Deadweight/Models/Boat_ColorPalette.png");
        }
#endif
        if (paletteTex == null) return;

        paletteTex.wrapMode = TextureWrapMode.Clamp;

        Material paletteMat = null;
#if UNITY_EDITOR
        paletteMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Deadweight/Prefabs/Boat_Palette_Mat.mat");
#endif
        if (paletteMat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;
            paletteMat = new Material(shader) { name = "Boat_Palette_Mat_Runtime" };
        }

        if (paletteMat.HasProperty("_BaseMap")) paletteMat.SetTexture("_BaseMap", paletteTex);
        if (paletteMat.HasProperty("_MainTex")) paletteMat.SetTexture("_MainTex", paletteTex);
        if (paletteMat.HasProperty("_BaseColor")) paletteMat.SetColor("_BaseColor", Color.white);
        if (paletteMat.HasProperty("_Color")) paletteMat.SetColor("_Color", Color.white);
        if (paletteMat.HasProperty("_Smoothness")) paletteMat.SetFloat("_Smoothness", 0.25f);
        if (paletteMat.HasProperty("_Metallic")) paletteMat.SetFloat("_Metallic", 0.05f);

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;

            int slotCount = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
            Material[] mats = new Material[slotCount];
            for (int i = 0; i < slotCount; i++) mats[i] = paletteMat;
            r.sharedMaterials = mats;
        }
    }

    public void RefreshSpotlightVisuals()
    {
        EnsureBowSpotlight();
        if (bowSpotlight == null) return;

        int level = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.boatSpotlightLevel : 0;
        switch (level)
        {
            case 2:
                bowSpotlight.intensity = 9.0f;
                bowSpotlight.range = 68f;
                bowSpotlight.spotAngle = 78f;
                bowSpotlight.color = new Color(1.0f, 0.96f, 0.86f);
                break;
            case 1:
                bowSpotlight.intensity = 5.5f;
                bowSpotlight.range = 44f;
                bowSpotlight.spotAngle = 62f;
                bowSpotlight.color = new Color(1.0f, 0.92f, 0.74f);
                break;
            default:
                bowSpotlight.intensity = 2.6f;
                bowSpotlight.range = 24f;
                bowSpotlight.spotAngle = 48f;
                bowSpotlight.color = new Color(1.0f, 0.85f, 0.58f);
                break;
        }
    }

    /// <summary>
    /// Returns a movement speed multiplier (&lt; 1f) for enemies caught inside the upgraded Boat Spotlight cone
    /// while the player is aboard: Lv.1 slows by 16% up to 44m; Lv.2 slows by 28% up to 68m.
    /// </summary>
    public static float GetSpotlightShadowSlowFactor(Vector3 enemyWorldPos)
    {
        if (ActiveBoat == null || !ActiveBoat.IsPlayerAboard) return 1f;
        int level = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.boatSpotlightLevel : 0;
        if (level <= 0) return 1f;

        Vector3 boatPos = ActiveBoat.transform.position;
        Vector3 toEnemy = new Vector3(enemyWorldPos.x - boatPos.x, 0f, enemyWorldPos.z - boatPos.z);
        float dist = toEnemy.magnitude;
        float maxRange = level >= 2 ? 68f : 44f;
        if (dist < 0.5f || dist > maxRange) return 1f;

        Vector3 bowFwd = ActiveBoat.VisualBowForward;
        bowFwd.y = 0f;
        if (bowFwd.sqrMagnitude < 0.001f) return 1f;
        bowFwd.Normalize();

        float cosHalfCone = level >= 2 ? 0.72f : 0.82f; // ~44 deg / ~35 deg half-angle
        if (Vector3.Dot(toEnemy / dist, bowFwd) >= cosHalfCone)
        {
            return level >= 2 ? 0.72f : 0.84f;
        }
        return 1f;
    }

    private void EnsureBoatFishingZone()
    {
        Transform existing = transform.Find("BoatFishingZone");
        if (existing != null)
        {
            boatFishingZone = existing.GetComponent<FishingZone>();
            if (boatFishingZone != null) return;
        }

        GameObject zoneObj = new GameObject("BoatFishingZone");
        zoneObj.transform.SetParent(transform, false);
        zoneObj.transform.localPosition = new Vector3(0f, 1.0f, 0f);
        BoxCollider bc = zoneObj.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.size = new Vector3(3.4f, 2.8f, 6.2f);
        boatFishingZone = zoneObj.AddComponent<FishingZone>();
    }

    private void EnsureBowSpotlight()
    {
        Vector3 localBow = GetLocalBowDirection();
        Transform existing = transform.Find("BoatSpotlight");
        if (existing != null)
        {
            bowSpotlight = existing.GetComponent<Light>();
            existing.localPosition = localBow * 2.4f + Vector3.up * 1.35f;
            existing.localRotation = Quaternion.LookRotation(localBow + Vector3.down * 0.18f, Vector3.up);
            if (bowSpotlight != null) return;
        }

        GameObject lightObj = new GameObject("BoatSpotlight");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.localPosition = localBow * 2.4f + Vector3.up * 1.35f;
        lightObj.transform.localRotation = Quaternion.LookRotation(localBow + Vector3.down * 0.18f, Vector3.up);

        bowSpotlight = lightObj.AddComponent<Light>();
        bowSpotlight.type = LightType.Spot;
        bowSpotlight.shadows = LightShadows.Soft;
    }

    private static bool IsBuoyCollider(Collider col)
    {
        Transform t = col != null ? col.transform : null;
        for (int depth = 0; depth < 4 && t != null; depth++, t = t.parent)
        {
            if (t.name.IndexOf("Buoy", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    private void EnsureDeepWaterBuoy()
    {
        GameObject existingBuoy = GameObject.Find("DeepWater_FishingBuoy");
        if (existingBuoy != null)
        {
            foreach (Collider c in existingBuoy.GetComponentsInChildren<Collider>(true))
            {
                if (c != null) Destroy(c);
            }
            return;
        }

        GameObject buoy = new GameObject("DeepWater_FishingBuoy");
        buoy.transform.position = deepWaterBuoyPosition;

        GameObject baseFloat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseFloat.name = "BuoyBase";
        baseFloat.transform.SetParent(buoy.transform, false);
        baseFloat.transform.localScale = new Vector3(1.4f, 0.5f, 1.4f);
        Collider baseCol = baseFloat.GetComponent<Collider>();
        if (baseCol != null) Destroy(baseCol);
        Renderer br = baseFloat.GetComponent<Renderer>();
        if (br != null) br.sharedMaterial = CreateColoredMat(new Color(0.75f, 0.18f, 0.14f));

        GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        mast.name = "BuoyMast";
        mast.transform.SetParent(buoy.transform, false);
        mast.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        mast.transform.localScale = new Vector3(0.16f, 1.4f, 0.16f);
        Collider mastCol = mast.GetComponent<Collider>();
        if (mastCol != null) Destroy(mastCol);
        Renderer mr = mast.GetComponent<Renderer>();
        if (mr != null) mr.sharedMaterial = CreateColoredMat(new Color(0.85f, 0.82f, 0.78f));

        GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        beacon.name = "BuoyBeacon";
        beacon.transform.SetParent(buoy.transform, false);
        beacon.transform.localPosition = new Vector3(0f, 2.8f, 0f);
        beacon.transform.localScale = Vector3.one * 0.45f;
        Collider beaconCol = beacon.GetComponent<Collider>();
        if (beaconCol != null) Destroy(beaconCol);
        Renderer lr = beacon.GetComponent<Renderer>();
        if (lr != null)
        {
            Material mat = CreateColoredMat(new Color(0.25f, 0.95f, 0.65f));
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.25f, 0.95f, 0.65f) * 2.5f);
            lr.sharedMaterial = mat;
        }

        GameObject lightObj = new GameObject("BuoyLight");
        lightObj.transform.SetParent(beacon.transform, false);
        Light pt = lightObj.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = new Color(0.35f, 1f, 0.72f);
        pt.intensity = 3.5f;
        pt.range = 18f;
    }

    private static Material CreateColoredMat(Color color)
    {
        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        mat.color = color;
        return mat;
    }

    private static void SetAnimatorFloatIfExists(Animator anim, string paramName, float value)
    {
        foreach (AnimatorControllerParameter p in anim.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Float)
            {
                anim.SetFloat(paramName, value);
                return;
            }
        }
    }

    private static void SetAnimatorBoolIfExists(Animator anim, string paramName, bool value)
    {
        foreach (AnimatorControllerParameter p in anim.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Bool)
            {
                anim.SetBool(paramName, value);
                return;
            }
        }
    }

    void OnDrawGizmosSelected()
    {
        Vector3 bow = VisualBowForward;
        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(transform.position + Vector3.up * 1.2f, bow * 4.5f);
        Gizmos.DrawSphere(transform.position + Vector3.up * 1.2f + bow * 4.5f, 0.2f);

        Vector3 seatPos = helmSeat != null ? helmSeat.position : transform.TransformPoint(defaultHelmSeatLocalPos);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(seatPos, 0.35f);

        // Visualize safe clamped deck walk area
        Gizmos.color = Color.green;
        Vector3 p1 = transform.TransformPoint(new Vector3(deckBoundsX.x, deckFloorY, deckBoundsZ.x));
        Vector3 p2 = transform.TransformPoint(new Vector3(deckBoundsX.y, deckFloorY, deckBoundsZ.x));
        Vector3 p3 = transform.TransformPoint(new Vector3(deckBoundsX.y, deckFloorY, deckBoundsZ.y));
        Vector3 p4 = transform.TransformPoint(new Vector3(deckBoundsX.x, deckFloorY, deckBoundsZ.y));
        Gizmos.DrawLine(p1, p2);
        Gizmos.DrawLine(p2, p3);
        Gizmos.DrawLine(p3, p4);
        Gizmos.DrawLine(p4, p1);
    }
}
