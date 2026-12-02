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
    public float maxForwardSpeed = 10f;
    public float maxReverseSpeed = 4f;
    public float acceleration = 4.5f;
    public float waterDrag = 1.8f;
    public float turnSpeed = 38f;
    [Range(0.05f, 1.0f)]
    [Tooltip("SmoothDamp time (seconds) for rudder turn rate build-up and damping.")]
    public float turnSmoothness = 0.28f;
    public bool reverseTurnInvert = true;
    [Range(0.1f, 0.8f)]
    [Tooltip("Minimum turn authority when stationary/docking so pivoting is gentle, not snappy.")]
    public float minPivotTurnFactor = 0.35f;

    [Header("2. Water Buoyancy & Hull Stability")]
    public float waterSurfaceY = -0.10f;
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
    public float boardInteractDistance = 6.0f;
    public float pierDockRadius = 16f;
    [Tooltip("Maximum boat speed at which the player can cast their fishing rod directly from the boat.")]
    public float maxFishingSpeed = 1.6f;

    [Header("5. Sailing Chase Camera")]
    public float chaseCamDistance = 8.5f;
    public float chaseCamHeight = 3.8f;
    public float chaseCamLookAhead = 6.0f;
    public float chaseCamLookHeight = 1.4f;
    public float chaseCamPositionSmoothTime = 0.22f;
    public float chaseCamRotationSmooth = 6.0f;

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
    private FishingZone boatFishingZone;
    private Light bowSpotlight;

    // Runtime state
    private bool isPlayerAboard;
    private bool reachedDeepWaterToday;

    private float throttleInput;
    private float steerInput;
    private float currentSpeed;
    private float currentTurnRate;
    private float turnRateVelocity;
    private float currentYaw;
    private float currentBank;
    private float currentPitch;
    private float baseY;
    private Vector3 chaseCamVelocity;

    public bool IsPlayerAboard => isPlayerAboard;
    public bool IsStoppedForFishing => isPlayerAboard && Mathf.Abs(currentSpeed) <= maxFishingSpeed;
    public bool IsSailing => isPlayerAboard;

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

    void Awake()
    {
        ActiveBoat = this;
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
        EnsureBoatFishingZone();
        EnsureBowSpotlight();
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
        if (Time.timeScale == 0f || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive))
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

        // 3. Gentle, clamped banking (roll) and pitching; X & Z never tumble
        float targetBank = -Mathf.Clamp(currentTurnRate / Mathf.Max(1f, turnSpeed), -1f, 1f) * maxBankAngle * Mathf.Lerp(0.25f, 1f, speedRatio);
        float targetPitch = -Mathf.Clamp(currentSpeed / Mathf.Max(1f, maxForwardSpeed), -1f, 1f) * maxPitchAngle;
        currentBank = Mathf.Lerp(currentBank, targetBank, 1f - Mathf.Exp(-tiltSmoothSpeed * dt));
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, 1f - Mathf.Exp(-tiltSmoothSpeed * dt));

        Quaternion nextRotation = BuildHullRotation(currentYaw, currentPitch, currentBank);

        // 4. Move strictly along the visual bow forward axis
        Vector3 moveForward = nextRotation * GetLocalBowDirection();
        moveForward.y = 0f;
        if (moveForward.sqrMagnitude > 0.0001f) moveForward.Normalize();

        Vector3 nextPos = (boatRb != null ? boatRb.position : transform.position) + moveForward * (currentSpeed * dt);
        nextPos.x = Mathf.Clamp(nextPos.x, minX, maxX);
        nextPos.z = Mathf.Clamp(nextPos.z, minZ, maxZ);
        nextPos.y = baseY + Mathf.Sin(Time.fixedTime * bobFrequency) * bobAmplitude;

        if (boatRb != null)
        {
            boatRb.MovePosition(nextPos);
            boatRb.MoveRotation(nextRotation);
        }
        else
        {
            transform.SetPositionAndRotation(nextPos, nextRotation);
        }
    }

    void LateUpdate()
    {
        if (!isPlayerAboard) return;

        // Keep player strictly snapped to HelmSeat during sailing
        if (IsSailing && playerTransform != null && helmSeat != null)
        {
            if (playerTransform.parent != helmSeat)
            {
                playerTransform.SetParent(helmSeat, false);
            }
            playerTransform.localPosition = Vector3.zero;
            playerTransform.localRotation = Quaternion.LookRotation(GetLocalBowDirection(), Vector3.up);
        }

        // Smooth Sailing Chase Camera behind the stern
        if (IsSailing && mainCamera != null)
        {
            UpdateSailingChaseCamera();
        }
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

    private void HandleAboardInputAndPrompts()
    {
        // Clear, forgiving [E] to exit boat onto the pier
        if (Input.GetKeyDown(KeyCode.E))
        {
            if (IsNearPier)
            {
                DisembarkBoat();
                return;
            }
            else
            {
                DeadweightHUD.Instance?.ShowNotification("Sail closer to the wooden pier (or shoreline) and press [E] to exit the boat.", 2.6f);
            }
        }

        // Disable boat movement while actively casting/reeling a fish
        bool activelyFishing = playerFishing != null && playerFishing.CurrentState != FishingController.FishingState.Idle;
        if (activelyFishing)
        {
            throttleInput = 0f;
            steerInput = 0f;
        }
        else
        {
            throttleInput = Input.GetAxis("Vertical");
            steerInput = Input.GetAxis("Horizontal");
        }

        // Automatically enable fishing whenever the boat slows down / stops — no anchor button needed!
        bool canFishNow = IsStoppedForFishing && Mathf.Abs(throttleInput) < 0.05f;
        if (boatFishingZone != null)
        {
            boatFishingZone.SetManualPlayerInZone(canFishNow);
        }
        if (playerFishing != null)
        {
            playerFishing.SetActiveZone(canFishNow ? boatFishingZone : null);
        }

        // Keep Rifle aiming available whenever the boat is stopped
        if (playerAimBehaviour != null)
        {
            playerAimBehaviour.enabled = canFishNow;
        }

        if (!activelyFishing)
        {
            if (IsNearPier)
            {
                DeadweightHUD.Instance?.ShowPrompt("[E] Exit Boat onto Pier   |   [W/S] Sail   [A/D] Steer   |   Stop & Hold [LMB] to Fish");
            }
            else if (canFishNow)
            {
                DeadweightHUD.Instance?.ShowPrompt("BOAT STOPPED — Equip Rod [1] & Hold [LMB] to Fish   |   [W/S] Sail   |   Return to Pier to Exit [E]");
            }
            else
            {
                DeadweightHUD.Instance?.ShowPrompt("SAILING — [W/S] Throttle   [A/D] Steer   |   Stop to Fish   |   Sail to Pier to Exit [E]");
            }
        }
    }

    public void BoardBoat()
    {
        if (playerTransform == null) CachePlayerAndCameraReferences();
        if (playerTransform == null) return;

        EnsureHelmSeat();

        isPlayerAboard = true;
        currentSpeed = 0f;
        currentTurnRate = 0f;
        turnRateVelocity = 0f;
        chaseCamVelocity = Vector3.zero;
        savedPlayerParent = playerTransform.parent;

        SetPlayerSailingLock(lockedForSailing: true);
        SetChaseCameraActive(active: true);

        RefreshSpotlightVisuals();
        DeadweightHUD.Instance?.ShowNotification(
            "Aboard the Boat! Steer with [W/A/S/D], stop anywhere to Fish [LMB], and press [E] near the Pier to Exit.",
            4.0f);
    }

    public void DisembarkBoat()
    {
        if (!isPlayerAboard) return;

        if (boatFishingZone != null) boatFishingZone.SetManualPlayerInZone(false);
        if (playerFishing != null) playerFishing.SetActiveZone(null);

        isPlayerAboard = false;
        throttleInput = 0f;
        steerInput = 0f;
        currentSpeed = 0f;
        currentTurnRate = 0f;
        turnRateVelocity = 0f;

        SetChaseCameraActive(active: false);
        SetPlayerSailingLock(lockedForSailing: false);

        if (playerTransform != null)
        {
            playerTransform.SetParent(savedPlayerParent, true);

            // Place the player safely on the pier or nearest shoreline land spot
            Vector3 exitPos = Vector3.Distance(transform.position, pierDisembarkPosition) <= pierDockRadius
                ? pierDisembarkPosition
                : new Vector3(Mathf.Clamp(transform.position.x, -100f, 100f), 0.5f, 6.2f);
            playerTransform.position = exitPos;
            playerTransform.rotation = Quaternion.Euler(0f, 180f, 0f);
        }

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.ShowNotification("Exited boat onto Blackwater Pier.", 2.0f);
    }

    private void SetPlayerSailingLock(bool lockedForSailing)
    {
        if (lockedForSailing)
        {
            if (playerBehaviour != null) playerBehaviour.enabled = false;
            if (playerMoveBehaviour != null) playerMoveBehaviour.enabled = false;
            if (playerAimBehaviour != null) playerAimBehaviour.enabled = false;
            if (playerFlyBehaviour != null) playerFlyBehaviour.enabled = false;

            if (playerAnimator != null)
            {
                SetAnimatorFloatIfExists(playerAnimator, "H", 0f);
                SetAnimatorFloatIfExists(playerAnimator, "V", 0f);
                SetAnimatorFloatIfExists(playerAnimator, "Speed", 0f);
                SetAnimatorBoolIfExists(playerAnimator, "Grounded", true);
            }

            if (playerRb != null)
            {
                playerRb.linearVelocity = Vector3.zero;
                playerRb.angularVelocity = Vector3.zero;
                playerRb.useGravity = false;
                playerRb.isKinematic = true;
            }

            CacheAndSetPlayerColliders(enabled: false);

            if (playerTransform != null && helmSeat != null)
            {
                playerTransform.SetParent(helmSeat, false);
                playerTransform.localPosition = Vector3.zero;
                playerTransform.localRotation = Quaternion.LookRotation(GetLocalBowDirection(), Vector3.up);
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
        float dist = Vector3.Distance(playerTransform.position, transform.position);
        if (dist <= boardInteractDistance)
        {
            DeadweightHUD.Instance?.ShowPrompt("Fishing Boat: Press [E] to Board & Set Sail");
            if (Input.GetKeyDown(KeyCode.E))
            {
                DeadweightHUD.Instance?.HidePrompt();
                BoardBoat();
            }
        }
    }

    private void UpdateBoatObjectives()
    {
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop == null) return;

        if (loop.currentPhase == BlackwaterLoopManager.DayPhase.Phase1_Fishing)
        {
            if (!reachedDeepWaterToday && IsInDeepWater)
            {
                reachedDeepWaterToday = true;
                DeadweightHUD.Instance?.ShowNotification("Reached Deep Fishing Waters! Stop the boat, equip Rod [1], and hold [LMB] to fish.", 3.4f);
                DeadweightHUD.Instance?.SetObjective($"Day {loop.currentDay}/{loop.totalDays} (Fishing): Stop to fish from the boat. Sail back to the pier to exit [E].");
            }
            else if (reachedDeepWaterToday && IsNearPier)
            {
                reachedDeepWaterToday = false;
                loop.BeginPhase2Voyage(fromJumpscare: false);
            }
        }
    }

    public void ResetDailyObjectiveState()
    {
        reachedDeepWaterToday = false;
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

    private void EnsureDeepWaterBuoy()
    {
        if (GameObject.Find("DeepWater_FishingBuoy") != null) return;

        GameObject buoy = new GameObject("DeepWater_FishingBuoy");
        buoy.transform.position = deepWaterBuoyPosition;

        GameObject baseFloat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseFloat.name = "BuoyBase";
        baseFloat.transform.SetParent(buoy.transform, false);
        baseFloat.transform.localScale = new Vector3(1.4f, 0.5f, 1.4f);
        Renderer br = baseFloat.GetComponent<Renderer>();
        if (br != null) br.sharedMaterial = CreateColoredMat(new Color(0.75f, 0.18f, 0.14f));

        GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        mast.name = "BuoyMast";
        mast.transform.SetParent(buoy.transform, false);
        mast.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        mast.transform.localScale = new Vector3(0.16f, 1.4f, 0.16f);
        Renderer mr = mast.GetComponent<Renderer>();
        if (mr != null) mr.sharedMaterial = CreateColoredMat(new Color(0.85f, 0.82f, 0.78f));

        GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        beacon.name = "BuoyBeacon";
        beacon.transform.SetParent(buoy.transform, false);
        beacon.transform.localPosition = new Vector3(0f, 2.8f, 0f);
        beacon.transform.localScale = Vector3.one * 0.45f;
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
    }
}
