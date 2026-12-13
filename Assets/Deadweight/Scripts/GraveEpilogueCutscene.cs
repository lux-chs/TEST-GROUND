using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Directs full multi-shot cinematic camera cutscenes for all 3 canonical Blackwater endings:
///   1. Ending 1 — Clear Waters (Grave Epilogue): Fisherman walks through the graveyard archway,
///      lays fresh flowers beside the candles at his family's grave, and smiles peacefully.
///   2. Ending 2 — The Pill's Lie: Deceptively sunny morning on the harbor pier -> popping one
///      last Sanity Pill -> split-second pitch-black horror flicker across the rotting pier &
///      open cabin front door -> forced sunny smile & stepping back onto the boat.
///   3. Ending 3 — Consumed by the Deep: Empty scarred boat drifts back to the pier through dawn
///      mist -> close-up on the empty tackle box & rusted rifle on the floorboards -> the Boy in
///      the yellow raincoat gazing into the black water, smiling and waving.
/// </summary>
public class GraveEpilogueCutscene : MonoBehaviour
{
    public enum EndingCutsceneKind
    {
        ClearWatersGrave,
        ThePillsLie,
        ConsumedByTheDeep
    }

    public static GraveEpilogueCutscene Instance { get; private set; }

    public bool IsPlaying { get; private set; }
    public bool IsEndingCardVisible { get; private set; }
    public EndingCutsceneKind CurrentKind { get; private set; } = EndingCutsceneKind.ClearWatersGrave;

    private Coroutine activeRoutine;

    // Cinematic overlay UI
    private GameObject canvasRoot;
    private Image fadeImage;
    private RectTransform topBar;
    private RectTransform bottomBar;
    private CanvasGroup captionGroup;
    private TextMeshProUGUI captionLabel;
    private CutsceneSkipWidget skipWidget;
    private CanvasGroup endingCardGroup;
    private Image endingScrimImage;
    private TextMeshProUGUI endingTitleLabel;
    private TextMeshProUGUI endingBodyLabel;
    private TextMeshProUGUI endingHintLabel;
    private Button checkpointButton;
    private Button returnMenuButton;

    // Spawned runtime cutscene props & VFX (cleaned up on Stop / DevPreview jump)
    private readonly List<GameObject> spawnedObjects = new List<GameObject>();
    private readonly List<Light> flickeringLights = new List<Light>();
    private readonly List<float> flickeringBaseIntensities = new List<float>();
    private GameObject bouquetInstance;
    private Transform boyWaveArmPivot;
    private Quaternion boyWaveArmBaseRot;
    private Transform boyWaveActorRoot;
    private Transform boyWaveRightUpperArm;
    private Transform boyWaveRightLowerArm;
    private Transform boyWaveRightHand;
    private float boyWaveStartTime;
    private BoatController activeDriftingBoat;
    private Vector3 boatDriftBasePos;
    private float boatDriftBaseYaw;
    private bool boatGentleBobActive;

    // Saved state so Dev Preview can cleanly cancel & restore normal gameplay
    private bool hasSavedState;
    private Camera cachedCam;
    private ThirdPersonOrbitCamBasic cachedOrbitCam;
    private bool savedOrbitEnabled;
    private float savedCamFov = 60f;
    private bool savedHudActive;
    private HotbarManager cachedHotbar;
    private bool savedHotbarEnabled;
    private GameObject savedEquippedInstance;
    private bool savedEquippedActive;
    private Transform cachedPlayerTf;
    private Vector3 savedPlayerPos;
    private Quaternion savedPlayerRot;
    private readonly List<Renderer> hiddenPlayerRenderers = new List<Renderer>();
    private BasicBehaviour cachedBasicBehav;
    private MoveBehaviour cachedMoveBehav;
    private AimBehaviourBasic cachedAimBehav;
    private PlayerInteraction cachedPlayerInteract;
    private RifleShooter cachedRifleShooter;
    private FishingController cachedFishing;
    private FishingArmIK cachedFishingArmIK;
    private PlayerWaterSwimming cachedSwim;
    private Rigidbody cachedPlayerRb;
    private Animator cachedPlayerAnim;
    private bool savedBasicEnabled;
    private bool savedMoveEnabled;
    private bool savedAimEnabled;
    private bool savedInteractEnabled;
    private bool savedRifleEnabled;
    private bool savedFishingEnabled;
    private bool savedFishingArmIKEnabled;
    private bool savedSwimEnabled;
    private bool savedRbKinematic;
    private bool savedRbUseGravity;
    private bool savedApplyRootMotion;

    // Saved boat, NPC, cabin door & atmosphere state
    private BoatController cachedBoat;
    private Vector3 savedBoatPos;
    private Quaternion savedBoatRot;
    private bool savedBoatEnabled;
    private Transform cachedBoyTf;
    private Vector3 savedBoyPos;
    private Quaternion savedBoyRot;
    private Vector3 savedBoyScale = Vector3.one;
    private readonly List<GameObject> hiddenEnding2Npcs = new List<GameObject>();
    private FurnishedCabinDoor toggledCabinDoor;
    private bool savedCabinDoorWasOpen;
    private bool savedInsanityControlsLighting;
    private bool savedFogEnabled;
    private float savedFogDensity;
    private Color savedFogColor;
    private Color savedAmbientLight;
    private Light cachedSunLight;
    private float savedSunIntensity;
    private Color savedSunColor;
    private Quaternion savedSunRot;
    private Color savedSkyTint;
    private Color savedSkyGround;
    private float savedSkyExposure;
    private float savedSkyAtmo;
    private bool hasSavedSkyProps;

    private bool skipRequested;
    private bool activeCanLoadCheckpoint;
    private float endingCardVisibleTime;
    private bool endingTextRevealComplete;
    private float captionRevealChars;
    private int captionTargetChars;
    private const float EpilogueCaptionCharsPerSec = 24f;
    private const float EndingBodyCharsPerSec = 22f;

    public static GraveEpilogueCutscene GetOrCreate()
    {
        if (Instance != null) return Instance;
        GraveEpilogueCutscene existing = FindAnyObjectByType<GraveEpilogueCutscene>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("GraveEpilogueCutsceneManager");
        Instance = go.AddComponent<GraveEpilogueCutscene>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        CleanupSpawnedObjects();
        if (canvasRoot != null) Destroy(canvasRoot);
    }

    private void Update()
    {
        if (!IsPlaying) return;

        float time = Time.unscaledTime;

        // Organic candlelight / horror light flicker
        for (int i = 0; i < flickeringLights.Count; i++)
        {
            Light l = flickeringLights[i];
            if (l == null) continue;
            float baseInt = flickeringBaseIntensities[i];
            float wave = Mathf.Sin(time * (3.1f + i * 0.7f)) * 0.08f
                       + Mathf.Sin(time * (7.3f + i * 1.1f)) * 0.04f;
            l.intensity = Mathf.Max(0.15f, baseInt * (1f + wave));
        }

        // Gentle haunting wave for legacy fallback Boy without 3D humanoid rig
        if (boyWaveArmPivot != null)
        {
            float waveAngle = Mathf.Sin(time * 2.8f) * 18f;
            boyWaveArmPivot.localRotation = boyWaveArmBaseRot * Quaternion.Euler(0f, 0f, waveAngle);
        }

        // Gentle lifeless bob for empty boat during Ending 3
        if (boatGentleBobActive && activeDriftingBoat != null)
        {
            float bobY = Mathf.Sin(time * 1.15f) * 0.055f;
            float roll = Mathf.Sin(time * 0.9f) * 2.2f;
            float yawSway = Mathf.Sin(time * 0.35f) * 2.5f;
            activeDriftingBoat.TeleportBoat(boatDriftBasePos + Vector3.up * bobY, boatDriftBaseYaw + yawSway);
            activeDriftingBoat.transform.rotation *= Quaternion.Euler(0f, 0f, roll);
        }

        // Smooth typewriter reveal on active epilogue captions so ending pacing feels calm and readable
        if (captionLabel != null && captionTargetChars > 0 && captionLabel.maxVisibleCharacters < captionTargetChars)
        {
            captionRevealChars += Time.unscaledDeltaTime * EpilogueCaptionCharsPerSec;
            captionLabel.maxVisibleCharacters = Mathf.Min(captionTargetChars, Mathf.FloorToInt(captionRevealChars));
        }

        if (IsEndingCardVisible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (endingTextRevealComplete && Time.unscaledTime - endingCardVisibleTime > 0.35f && Input.GetKeyDown(KeyCode.Return))
            {
                if (GameFlowManager.IsDevPanelOpen)
                {
                    GameFlowManager.Instance?.HandleDevEndScreenContinue();
                }
                else if (activeCanLoadCheckpoint)
                {
                    GameFlowManager.Instance?.LoadDay3Checkpoint();
                }
                else
                {
                    GameFlowManager.Instance?.RestartCurrentScene();
                }
            }
        }
    }

    private void LateUpdate()
    {
        if (!IsPlaying) return;
        ApplyRealBoyArmWave();
    }

    private void ApplyRealBoyArmWave()
    {
        if (boyWaveActorRoot == null || boyWaveRightUpperArm == null || boyWaveRightLowerArm == null || boyWaveRightHand == null)
            return;

        float elapsed = Mathf.Max(0f, Time.unscaledTime - boyWaveStartTime);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.55f));

        Vector3 right = boyWaveActorRoot.right;
        Vector3 up = boyWaveActorRoot.up;
        Vector3 fwd = boyWaveActorRoot.forward;

        // 1. Gently raise the Boy's real 3D right upper arm toward shoulder/wave height
        Vector3 curUpper = boyWaveRightLowerArm.position - boyWaveRightUpperArm.position;
        if (curUpper.sqrMagnitude > 0.0001f)
        {
            Vector3 desiredUpper = (right * 0.62f + up * 0.68f + fwd * 0.38f).normalized;
            Quaternion upperDelta = Quaternion.FromToRotation(curUpper.normalized, desiredUpper);
            boyWaveRightUpperArm.rotation = Quaternion.Slerp(Quaternion.identity, upperDelta, blend) * boyWaveRightUpperArm.rotation;
        }

        // 2. Bend the real 3D forearm upward and wave smoothly side-to-side toward the dark water
        Vector3 curForearm = boyWaveRightHand.position - boyWaveRightLowerArm.position;
        if (curForearm.sqrMagnitude > 0.0001f)
        {
            float wave = Mathf.Sin(elapsed * 3.2f) * 0.32f;
            Vector3 desiredForearm = (up * 0.88f + right * (0.24f + wave) + fwd * 0.34f).normalized;
            Quaternion lowerDelta = Quaternion.FromToRotation(curForearm.normalized, desiredForearm);
            boyWaveRightLowerArm.rotation = Quaternion.Slerp(Quaternion.identity, lowerDelta, blend) * boyWaveRightLowerArm.rotation;
        }
    }

    public void PlayCutscene(string title, string summary, GameObject graveRoot, Transform graveCameraPoint)
    {
        PlayEnding(EndingCutsceneKind.ClearWatersGrave, title, summary, graveRoot, graveCameraPoint, showCheckpointButton: false);
    }

    public void PlayEnding(
        EndingCutsceneKind kind,
        string title,
        string summary,
        GameObject graveRoot = null,
        Transform graveCameraPoint = null,
        bool showCheckpointButton = false)
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        CleanupSpawnedObjects();
        CurrentKind = kind;
        activeCanLoadCheckpoint = showCheckpointButton && DeadweightCheckpoint.HasDay3Checkpoint;

        if (kind == EndingCutsceneKind.ClearWatersGrave)
        {
            if (graveRoot == null)
            {
                graveRoot = GameObject.Find(PSXGraveyardBuilder.GraveRootName);
            }
            if (graveRoot != null)
            {
                graveRoot.SetActive(true);
            }
        }

        activeRoutine = StartCoroutine(CutsceneMasterRoutine(kind, title, summary, graveRoot, graveCameraPoint));
    }

    /// <summary>
    /// Stops any active ending cutscene cleanly and restores player, boat, camera, lighting, HUD, and hotbar
    /// (used by Developer Preview Panel when switching scenarios).
    /// </summary>
    public void ForceStopForDevPreview()
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        IsPlaying = false;
        IsEndingCardVisible = false;
        skipRequested = false;
        boatGentleBobActive = false;
        activeDriftingBoat = null;
        boyWaveArmPivot = null;
        ClearBoyRealArmWave();
        skipWidget?.HideAndReset();
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        CleanupSpawnedObjects();

        if (canvasRoot != null)
        {
            canvasRoot.SetActive(false);
        }

        RestoreSavedState();
    }

    private IEnumerator CutsceneMasterRoutine(
        EndingCutsceneKind kind,
        string title,
        string summary,
        GameObject graveRoot,
        Transform graveCameraPoint)
    {
        IsPlaying = true;
        IsEndingCardVisible = false;
        skipRequested = false;
        boatGentleBobActive = false;
        Time.timeScale = 1f;
        BlackwaterInputGuard.IsCameraTransitionActive = true;

        // Stow carried Fish Cooler before ending cutscenes so he never hugs a cooler while popping pills or laying flowers!
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (cooler != null && cooler.IsCarriedByPlayer)
        {
            cooler.PlaceOnDefaultTable();
        }
        BasicBehaviour epPlayer = FindAnyObjectByType<BasicBehaviour>();
        if (epPlayer != null) PlayerCarryPickupAnimator.GetOrAdd(epPlayer.transform)?.SetCarrying(false);

        CaptureAndLockSceneState();
        EnsureOverlayUI();

        PrepareEndingOverlayText(kind, title, summary);
        skipWidget?.BeginCutscene("Ending_" + kind);
        SetLetterboxProgress(1f);
        SetFadeColor(Color.black, 1f);
        canvasRoot.SetActive(true);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        Vector3 livingAnchorPos;
        Vector3 livingAnchorLook;
        Vector3 livingRightAxis;
        float livingSwayAmp = 0.50f;
        float livingBobAmp = 0.14f;
        bool periodicPillsFlicker = false;

        switch (kind)
        {
            case EndingCutsceneKind.ThePillsLie:
                yield return RunThePillsLieCutscene();
                livingAnchorPos = new Vector3(-2.65f, 3.15f, 7.60f);
                livingAnchorLook = new Vector3(1.85f, 1.05f, 12.80f);
                livingRightAxis = Vector3.right;
                livingSwayAmp = 0.45f;
                livingBobAmp = 0.10f;
                periodicPillsFlicker = true;
                break;

            case EndingCutsceneKind.ConsumedByTheDeep:
                yield return RunConsumedByTheDeepCutscene();
                Vector3 boyPos = cachedBoyTf != null ? cachedBoyTf.position : HarborPathwayBuilder.BoyOnPierPos;
                livingAnchorPos = boyPos + new Vector3(2.45f, 1.95f, 5.75f);
                livingAnchorLook = boyPos + new Vector3(1.65f, 0.72f, -0.25f);
                livingRightAxis = Vector3.right;
                livingSwayAmp = 0.52f;
                livingBobAmp = 0.16f;
                break;

            case EndingCutsceneKind.ClearWatersGrave:
            default:
                bool isPsxGraveyard = graveRoot != null && graveRoot.transform.Find(PSXGraveyardBuilder.VersionMarkerName) != null;
                if (isPsxGraveyard)
                {
                    yield return RunPsxGraveyardCutscene(graveRoot.transform);
                    livingAnchorPos = graveRoot.transform.TransformPoint(new Vector3(-1.35f, 2.38f, -0.45f));
                    livingAnchorLook = graveRoot.transform.TransformPoint(new Vector3(3.95f, 0.95f, 0.12f));
                    livingRightAxis = graveRoot.transform.forward;
                }
                else
                {
                    yield return RunFallbackGraveCutscene(graveRoot != null ? graveRoot.transform : null, graveCameraPoint);
                    livingAnchorPos = cachedCam != null ? cachedCam.transform.position : Vector3.zero;
                    livingAnchorLook = cachedCam != null ? livingAnchorPos + cachedCam.transform.forward * 3.5f : Vector3.forward;
                    livingRightAxis = cachedCam != null ? cachedCam.transform.right : Vector3.right;
                }
                break;
        }

        skipWidget?.MarkCompleted();
        skipWidget?.HideAndReset();
        yield return RunLivingEndingScreen(livingAnchorPos, livingAnchorLook, livingRightAxis, livingSwayAmp, livingBobAmp, periodicPillsFlicker);
    }

    // =============================================================================
    // ENDING 1: CLEAR WATERS — GRAVE EPILOGUE CAMERA CUTSCENE
    // =============================================================================

    private IEnumerator RunPsxGraveyardCutscene(Transform graveTf)
    {
        Camera cam = cachedCam;
        Transform playerTf = cachedPlayerTf;
        Animator anim = cachedPlayerAnim;

        // Soft peaceful twilight/dawn atmosphere over the graveyard (using live BlackwaterAtmospherePresets + FX!)
        BlackwaterAtmospherePresets.AtmosphereState graveAtmo = BlackwaterAtmospherePresets.CreatePeacefulDawn();
        graveAtmo.sunLightIntensity = 0.72f;
        graveAtmo.skyExposure = 0.84f;
        graveAtmo.bloomIntensity = 0.22f;
        graveAtmo.fogDensity = 0.011f;
        ApplyBlackwaterAtmosphereState(graveAtmo);

        // Prevent gravestone overexposure & hide any stray green terrain hump poking inside the graveyard fence
        PolishGraveyardShrineForCutscene(graveTf);

        Vector3 W(float x, float y, float z) => graveTf.TransformPoint(new Vector3(x, y, z));

        Vector3 headstoneFocus = W(4.65f, 0.88f, 0.0f);
        Vector3 flowersRestPos = W(3.58f, 0.24f, 0.08f);
        Quaternion flowersRestRot = graveTf.rotation * Quaternion.Euler(28f, -72f, 8f);
        Vector3 playerFinalPos = W(1.92f, 0.025f, 0.68f);
        Vector3 dirToHeadstone = W(4.8f, 0.025f, 0.0f) - playerFinalPos;
        dirToHeadstone.y = 0f;
        Quaternion playerFinalRot = dirToHeadstone.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(dirToHeadstone.normalized, Vector3.up)
            : graveTf.rotation * Quaternion.Euler(0f, 90f, 0f);

        SpawnShrineAtmosphere(graveTf, W(3.9f, 1.35f, 0.1f));

        bouquetInstance = BuildFreshFlowerBouquet();
        spawnedObjects.Add(bouquetInstance);
        AttachBouquetToPlayerHand(bouquetInstance, playerTf, anim);

        Vector3 walkStart = W(-6.8f, 0.025f, 0.18f);
        Vector3 walkMid = W(-2.1f, 0.025f, 0.35f);
        Quaternion walkEastRot = graveTf.rotation * Quaternion.Euler(0f, 90f, 0f);
        PlacePlayerAt(playerTf, walkStart, walkEastRot);
        SetPlayerWalkAnim(anim, 0.24f);

        // Shot 1: Entrance Archway Establishing Glide
        SetCaption("Inside the basement were never bodies—only your wife's coat, your children's toys, and framed memories you couldn't bear to lose.");
        {
            Vector3 cStart = W(-11.3f, 2.02f, -0.82f);
            Vector3 cEnd = W(-5.5f, 1.62f, -0.52f);
            if (cam != null) cam.fieldOfView = 52f;

            const float dur = 6.2f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);

                ShowSkipHintAfter(t, 1.0f);
                if (t > 0.85f) PollSkipInput();

                SetFadeColor(Color.black, 1f - Mathf.Clamp01(t / 0.95f));
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.14f, 0.84f));

                Vector3 pPos = Vector3.Lerp(walkStart, walkMid, u);
                PlacePlayerAt(playerTf, pPos, walkEastRot);
                SetPlayerWalkAnim(anim, 0.25f);

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 lookTarget = Vector3.Lerp(pPos + Vector3.up * 1.15f + graveTf.right * 1.2f, headstoneFocus, s * 0.55f);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Shot 2: Low-Angle Side Tracking Shot Along the Dirt Path
        if (!skipRequested)
        {
            SetCaption("For the first time in years, the fog lifts—and the quiet no longer feels like a punishment.");
            Vector3 cStart = W(-1.75f, 1.10f, -2.55f);
            Vector3 cEnd = W(1.55f, 1.28f, -2.18f);

            const float dur = 5.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetFadeColor(Color.black, 0f);
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.85f));

                float walkProgress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.88f));
                Vector3 pPos = Vector3.Lerp(walkMid, playerFinalPos, walkProgress);
                Quaternion pRot = Quaternion.Slerp(walkEastRot, playerFinalRot, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.96f, u)));
                PlacePlayerAt(playerTf, pPos, pRot);
                float walkSpeed = u < 0.72f ? 0.25f : Mathf.Lerp(0.25f, 0f, Mathf.InverseLerp(0.72f, 0.90f, u));
                SetPlayerWalkAnim(anim, walkSpeed);

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(50f, 47f, s);
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 lookTarget = Vector3.Lerp(pPos + Vector3.up * 1.12f + graveTf.right * 0.7f, W(3.55f, 0.95f, 0.12f), s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Shot 3: Laying the Fresh Flowers Beside the Candles
        bool flowersPlaced = false;
        if (!skipRequested)
        {
            SetCaption("Standing at their grave with fresh flowers in hand...");
            PlacePlayerAt(playerTf, playerFinalPos, playerFinalRot);
            SetPlayerWalkAnim(anim, 0f);
            TriggerPlayerPlaceFlowersAnim(anim);

            Vector3 cStart = W(1.10f, 1.48f, 1.92f);
            Vector3 cEnd = W(2.35f, 1.02f, 1.56f);
            Vector3 lookStart = W(3.35f, 0.80f, 0.25f);
            Vector3 lookEnd = W(3.95f, 0.52f, 0.02f);

            const float dur = 5.2f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.88f));

                if (!flowersPlaced && t >= 0.92f)
                {
                    flowersPlaced = true;
                    PlaceBouquetOnGrave(bouquetInstance, flowersRestPos, flowersRestRot);
                }

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(46f, 43f, s);
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 lookTarget = Vector3.Lerp(lookStart, lookEnd, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        PlacePlayerAt(playerTf, playerFinalPos, playerFinalRot);
        SetPlayerWalkAnim(anim, 0f);
        if (!flowersPlaced)
        {
            PlaceBouquetOnGrave(bouquetInstance, flowersRestPos, flowersRestRot);
        }

        // Shot 4: Hero Candlelit Orbit Around the Family Shrine
        if (!skipRequested)
        {
            SetCaption("...you finally forgive yourself and smile at them.");

            const float dur = 5.4f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.86f));

                if (cam != null)
                {
                    float angleRad = Mathf.Lerp(-0.42f, 0.14f, s);
                    float radius = Mathf.Lerp(3.75f, 3.55f, s);
                    float camX = 4.65f - Mathf.Cos(angleRad) * radius;
                    float camZ = Mathf.Sin(angleRad) * radius;
                    float camY = Mathf.Lerp(1.36f, 1.54f, s);

                    Vector3 camPos = W(camX, camY, camZ);
                    Vector3 lookTarget = Vector3.Lerp(W(4.35f, 0.72f, 0.05f), W(4.15f, 0.96f, 0.14f), s);
                    cam.fieldOfView = Mathf.Lerp(44f, 48f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Shot 5: Slow Rising Crane Pull-Back
        SetFadeColor(Color.black, 0f);
        skipWidget?.HideAndReset();

        Vector3 pullEndPos = W(-1.35f, 2.38f, -0.45f);
        Vector3 pullEndLook = W(3.95f, 0.95f, 0.12f);
        yield return GlideToFinalFrame(pullEndPos, pullEndLook, 50f, 3.2f);
    }

    private IEnumerator RunFallbackGraveCutscene(Transform graveTf, Transform graveCameraPoint)
    {
        Camera cam = cachedCam;
        Vector3 basePos = graveCameraPoint != null
            ? graveCameraPoint.position
            : (graveTf != null ? graveTf.position + new Vector3(0f, 1.5f, -2.2f) : (cam != null ? cam.transform.position : Vector3.zero));
        Quaternion baseRot = graveCameraPoint != null
            ? graveCameraPoint.rotation
            : (graveTf != null ? Quaternion.LookRotation((graveTf.position + Vector3.up * 0.8f - basePos).normalized, Vector3.up) : Quaternion.identity);

        Vector3 forward = baseRot * Vector3.forward;
        Vector3 right = baseRot * Vector3.right;
        Vector3 lookTarget = basePos + forward * 3.5f;

        if (graveTf != null)
        {
            SpawnShrineAtmosphere(graveTf, lookTarget + Vector3.up * 0.4f);
        }

        SetCaption("Standing at their grave with fresh flowers in hand, you finally forgive yourself and smile at them.");
        Vector3 startPos = basePos - forward * 2.2f - right * 1.1f + Vector3.up * 0.55f;
        Vector3 endPos = basePos + right * 0.55f + Vector3.up * 0.25f;

        const float dur = 7.5f;
        float t = 0f;
        while (t < dur && !skipRequested)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            float s = Mathf.SmoothStep(0f, 1f, u);
            ShowSkipHintAfter(t, 1.0f);
            if (t > 0.85f) PollSkipInput();

            SetFadeColor(Color.black, 1f - Mathf.Clamp01(t / 0.9f));
            SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.14f, 0.84f));

            if (cam != null)
            {
                Vector3 pos = Vector3.Lerp(startPos, endPos, s);
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
            }

            yield return null;
        }

        SetFadeColor(Color.black, 0f);
        SetCaptionAlpha(0f);
        skipWidget?.HideAndReset();
    }

    // =============================================================================
    // ENDING 2: THE PILL'S LIE — PSYCHOLOGICAL TWIST CAMERA CUTSCENE
    // =============================================================================

    private IEnumerator RunThePillsLieCutscene()
    {
        Camera cam = cachedCam;
        Transform playerTf = cachedPlayerTf;
        Animator anim = cachedPlayerAnim;

        // Dock boat cleanly beside the harbor pier (seated IN the water)
        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(new Vector3(4.2f, -0.42f, 12.6f), 90f);
        }

        // Hide pier NPCs (BoyOnPier & ForemanVance) so the "empty dock" is genuinely empty during Ending 2!
        hiddenEnding2Npcs.Clear();
        HarborNPC[] allNpcs = FindObjectsByType<HarborNPC>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allNpcs.Length; i++)
        {
            HarborNPC npc = allNpcs[i];
            if (npc != null && (npc.role == HarborNPC.NPCRole.BoyOnPier || npc.role == HarborNPC.NPCRole.ForemanVance_QuestGiver))
            {
                if (npc.gameObject.activeSelf)
                {
                    npc.gameObject.SetActive(false);
                    hiddenEnding2Npcs.Add(npc.gameObject);
                }
            }
        }

        ApplySunnyMorningLieAtmosphere();

        Vector3 pierStart = new Vector3(0.0f, 0.56f, 8.2f);
        Vector3 pierPause = new Vector3(0.0f, 0.56f, 12.2f);
        Vector3 pierBoatEdge = new Vector3(2.95f, 0.52f, 12.65f);
        Quaternion faceSea = Quaternion.Euler(0f, 0f, 0f);
        Quaternion faceBoat = Quaternion.LookRotation((new Vector3(4.4f, 0.56f, 12.8f) - pierBoatEdge).normalized, Vector3.up);

        PlacePlayerAt(playerTf, pierStart, faceSea);
        SetPlayerWalkAnim(anim, 0.24f);

        // ── Shot 1: Deceptively Bright Morning Walk Out Onto the Pier (3.6s) ─────
        SetCaption("You survive the fight, but your mind refuses to let go of the guilt. The next morning, the sun is shining and the dock looks peaceful.");
        {
            Vector3 cStart = new Vector3(2.85f, 2.25f, 6.2f);
            Vector3 cEnd = new Vector3(1.85f, 1.54f, 11.1f);
            if (cam != null) cam.fieldOfView = 50f;

            const float dur = 6.2f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);

                ShowSkipHintAfter(t, 1.0f);
                if (t > 0.85f) PollSkipInput();

                SetFadeColor(Color.black, 1f - Mathf.Clamp01(t / 0.90f));
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.85f));

                float walkU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.90f));
                Vector3 pPos = Vector3.Lerp(pierStart, pierPause, walkU);
                PlacePlayerAt(playerTf, pPos, faceSea);
                SetPlayerWalkAnim(anim, u < 0.78f ? 0.24f : Mathf.Lerp(0.24f, 0f, Mathf.InverseLerp(0.78f, 0.92f, u)));

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 lookTarget = Vector3.Lerp(pPos + Vector3.up * 1.15f + Vector3.forward * 1.4f, new Vector3(0.4f, 1.18f, 14.0f), s * 0.6f);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 2: Reaching Into Pocket & Popping One Last Sanity Pill (3.0s) ───
        GameObject pillBottle = null;
        if (!skipRequested)
        {
            SetCaption("You reach into your pocket and pop one last Sanity Pill...");
            PlacePlayerAt(playerTf, pierPause, Quaternion.Euler(0f, 16f, 0f));
            SetPlayerWalkAnim(anim, 0f);

            pillBottle = BuildSanityPillBottle();
            spawnedObjects.Add(pillBottle);
            AttachPropToRightHand(pillBottle, playerTf, anim, new Vector3(0.03f, 0.06f, 0.04f), new Vector3(0.22f, 1.24f, 0.28f), 1.0f);

            Vector3 cStart = new Vector3(1.52f, 1.76f, 13.85f);
            Vector3 cEnd = new Vector3(0.92f, 1.62f, 13.22f);
            Vector3 lookTarget = pierPause + new Vector3(0.06f, 1.48f, 0.12f);

            const float dur = 4.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetFadeColor(Color.black, 0f);
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.88f));

                // Subtle nervous tension tremor building in the final second
                float tremble = u > 0.65f ? Mathf.InverseLerp(0.65f, 1f, u) * 0.018f : 0f;
                Vector3 jitter = tremble > 0f
                    ? new Vector3(Mathf.Sin(t * 43f) * tremble, Mathf.Cos(t * 37f) * tremble, 0f)
                    : Vector3.zero;

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(45f, 40f, s);
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s) + jitter;
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 3: SPLIT-SECOND HORROR FLICKER — Rotting Pier & Open Front Door ─
        GameObject horrorLightObj = null;
        GameObject porchFlashLightObj = null;
        if (!skipRequested)
        {
            SetCaption("For a split second—just before the medicine kicks in—the sunlight flickers out. The pier is rotting, the water is black, and an open front door flashes in your mind.");
            SetCaptionAlpha(1f);

            // Brief harsh crimson-white strobe before plunging into pitch-black nightmare
            SetFadeColor(new Color(0.85f, 0.12f, 0.12f), 0.72f);
            yield return new WaitForSeconds(0.11f);
            SetFadeColor(Color.black, 0f);

            ApplyHorrorFlickerAtmosphere();

            horrorLightObj = new GameObject("Epilogue_HorrorPierPulse");
            horrorLightObj.transform.position = pierPause + new Vector3(0.4f, 1.8f, 0.6f);
            Light hl = horrorLightObj.AddComponent<Light>();
            hl.type = LightType.Point;
            hl.color = new Color(0.95f, 0.16f, 0.14f);
            hl.intensity = 3.2f;
            hl.range = 12f;
            spawnedObjects.Add(horrorLightObj);

            // Sub-shot 3A: Rotting pier & pitch-black water with unsettling Dutch angle (kept clear of player body!)
            {
                Vector3 cStart = new Vector3(-2.35f, 1.54f, 14.85f);
                Vector3 cEnd = new Vector3(-0.72f, 1.66f, 15.25f);
                const float dur = 2.8f;
                float t = 0f;
                while (t < dur && !skipRequested)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    PollSkipInput();

                    // Flicker the crimson horror light rapidly
                    hl.intensity = (Mathf.Sin(t * 38f) > -0.25f) ? 3.4f : 0.45f;

                    if (cam != null)
                    {
                        Vector3 jitter = new Vector3(Mathf.Sin(t * 52f) * 0.026f, Mathf.Cos(t * 47f) * 0.020f, 0f);
                        Vector3 camPos = Vector3.Lerp(cStart, cEnd, u) + jitter;
                        Vector3 look = pierPause + new Vector3(0.15f, 1.25f, 0.10f);
                        cam.fieldOfView = Mathf.Lerp(52f, 58f, u);
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, 5.5f);
                    }

                    yield return null;
                }
            }

            // Hard flash-cut to the Open Cabin Front Door memory
            if (!skipRequested)
            {
                SetFadeColor(new Color(0.95f, 0.92f, 0.90f), 0.78f);
                yield return new WaitForSeconds(0.09f);
                SetFadeColor(Color.black, 0f);

                // Locate Cabin Front Door / Porch
                Vector3 doorPos = FindCabinFrontDoorPosition(out Vector3 outwardDir);
                TryOpenCabinFrontDoorForFlash(doorPos);

                porchFlashLightObj = new GameObject("Epilogue_OpenDoorMemoryLight");
                porchFlashLightObj.transform.position = doorPos - outwardDir * 0.65f + Vector3.up * 0.55f;
                Light dl = porchFlashLightObj.AddComponent<Light>();
                dl.type = LightType.Point;
                dl.color = new Color(1.0f, 0.24f, 0.16f);
                dl.intensity = 4.2f;
                dl.range = 10f;
                spawnedObjects.Add(porchFlashLightObj);

                Vector3 cStart = doorPos + outwardDir * 5.2f + Vector3.up * 0.18f;
                Vector3 cEnd = doorPos + outwardDir * 1.95f + Vector3.up * 0.08f;

                const float dur = 2.8f;
                float t = 0f;
                while (t < dur && !skipRequested)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float s = Mathf.SmoothStep(0f, 1f, u);
                    PollSkipInput();

                    dl.intensity = (Mathf.Sin(t * 44f) > -0.35f) ? 4.4f : 0.8f;

                    if (cam != null)
                    {
                        Vector3 jitter = new Vector3(Mathf.Sin(t * 58f) * 0.028f, Mathf.Cos(t * 51f) * 0.022f, 0f);
                        Vector3 camPos = Vector3.Lerp(cStart, cEnd, s) + jitter;
                        cam.fieldOfView = Mathf.Lerp(46f, 32f, s);
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((doorPos - camPos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, -5.5f);
                    }

                    yield return null;
                }
            }
        }

        // Clean up horror flash props & snap back into artificial bright morning sunshine
        if (horrorLightObj != null) Destroy(horrorLightObj);
        if (porchFlashLightObj != null) Destroy(porchFlashLightObj);
        if (pillBottle != null) Destroy(pillBottle);
        RestoreToggledCabinDoor();
        ApplySunnyMorningLieAtmosphere();

        // Soft white medicine blink back to sunny dock
        if (!skipRequested)
        {
            SetFadeColor(new Color(0.98f, 0.97f, 0.93f), 0.90f);
            float blinkT = 0f;
            while (blinkT < 0.42f && !skipRequested)
            {
                blinkT += Time.deltaTime;
                SetFadeColor(new Color(0.98f, 0.97f, 0.93f), Mathf.Lerp(0.90f, 0f, blinkT / 0.42f));
                yield return null;
            }
        }
        SetFadeColor(Color.black, 0f);

        // ── Shot 4: Forced Smile & Stepping Back Onto the Boat (3.6s) ────────────
        if (!skipRequested)
        {
            SetCaption("You swallow hard, force a smile at the empty dock, and step back onto your boat to keep fishing away the memory.");
            Vector3 cStart = new Vector3(-1.85f, 1.65f, 11.0f);
            Vector3 cEnd = new Vector3(0.75f, 1.78f, 14.25f);

            const float dur = 6.0f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.85f));

                float moveU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.92f, u));
                Vector3 pPos = Vector3.Lerp(pierPause, pierBoatEdge, moveU);
                Quaternion pRot = Quaternion.Slerp(faceSea, faceBoat, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.45f, u)));
                PlacePlayerAt(playerTf, pPos, pRot);
                bool walking = u > 0.22f && u < 0.88f;
                SetPlayerWalkAnim(anim, walking ? 0.22f : 0f);

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(46f, 49f, s);
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 look = Vector3.Lerp(pPos + Vector3.up * 1.15f, new Vector3(3.0f, 1.05f, 12.75f), s * 0.72f);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Guarantee final staging even if skipped
        PlacePlayerAt(playerTf, pierBoatEdge, faceBoat);
        SetPlayerWalkAnim(anim, 0f);
        skipWidget?.HideAndReset();

        // ── Shot 5: Pull-Back Over the Sunlit Dock ───────────────────────────────
        yield return GlideToFinalFrame(new Vector3(-2.65f, 3.15f, 7.60f), new Vector3(1.85f, 1.05f, 12.80f), 50f, 2.8f);
    }

    // =============================================================================
    // ENDING 3: CONSUMED BY THE DEEP — HAUNTING DAWN CAMERA CUTSCENE
    // =============================================================================

    private IEnumerator RunConsumedByTheDeepCutscene()
    {
        Camera cam = cachedCam;

        // Player is gone — no sign of them
        SetPlayerVisible(false);

        ApplyConsumedDawnAtmosphere();

        // Find or spawn the Boy in the Yellow Raincoat on the pier edge
        Transform boyTf = FindOrStageBoyOnPier();
        Vector3 boyPos = boyTf != null ? boyTf.position : HarborPathwayBuilder.BoyOnPierPos;

        // Place abandoned empty tackle box + rusted rifle on the boat floorboards
        GameObject abandonedProps = null;
        if (cachedBoat != null)
        {
            abandonedProps = BuildAbandonedBoatDeckProps(cachedBoat.transform);
            spawnedObjects.Add(abandonedProps);
            activeDriftingBoat = cachedBoat;
        }

        Vector3 boatStartPos = new Vector3(5.4f, -0.42f, 23.6f);
        Vector3 boatMidPos = new Vector3(4.55f, -0.42f, 14.8f);
        Vector3 boatEndPos = new Vector3(4.35f, -0.42f, 13.4f);
        const float yawStart = 248f;
        const float yawMid = 216f;
        const float yawEnd = 208f;

        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(boatStartPos, yawStart);
        }

        // ── Shot 1: Empty Scarred Boat Drifting Back Through Dawn Mist (4.0s) ────
        SetCaption("Your boat drifts back to the pier at dawn, engine dead, hull scarred.");
        {
            Vector3 cStart = new Vector3(-1.55f, 1.48f, 22.8f);
            Vector3 cEnd = new Vector3(0.85f, 1.65f, 17.0f);
            if (cam != null) cam.fieldOfView = 50f;

            const float dur = 5.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);

                ShowSkipHintAfter(t, 1.0f);
                if (t > 0.85f) PollSkipInput();

                SetFadeColor(Color.black, 1f - Mathf.Clamp01(t / 1.0f));
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.14f, 0.85f));

                Vector3 bPos = Vector3.Lerp(boatStartPos, boatMidPos, s) + Vector3.up * (Mathf.Sin(t * 1.4f) * 0.05f);
                float bYaw = Mathf.Lerp(yawStart, yawMid, s);
                if (cachedBoat != null)
                {
                    cachedBoat.TeleportBoat(bPos, bYaw);
                    cachedBoat.transform.rotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.1f) * 2.4f);
                }

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 look = bPos + Vector3.up * 0.65f;
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 2: Over-Deck Glide — Empty Tackle Box & Rusted Gun (3.8s) ───────
        if (!skipRequested)
        {
            SetCaption("The tackle box is empty, and your gun lies rusted on the floorboards. There is no sign of you.");

            const float dur = 5.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetFadeColor(Color.black, 0f);
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.86f));

                Vector3 bPos = Vector3.Lerp(boatMidPos, boatEndPos, s) + Vector3.up * (Mathf.Sin(t * 1.3f) * 0.04f);
                float bYaw = Mathf.Lerp(yawMid, yawEnd, s);
                if (cachedBoat != null)
                {
                    cachedBoat.TeleportBoat(bPos, bYaw);
                    cachedBoat.transform.rotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.0f) * 1.8f);
                }

                if (cam != null)
                {
                    // Stay cleanly ABOVE the boat cabin/rail looking down onto the floorboards (zero hull clipping!)
                    Vector3 offsetStart = new Vector3(-2.15f, 2.55f, -1.65f);
                    Vector3 offsetEnd = new Vector3(1.55f, 2.25f, 1.55f);
                    Vector3 camPos = bPos + Vector3.Lerp(offsetStart, offsetEnd, s);
                    Vector3 look = bPos + Vector3.up * 0.35f;
                    cam.fieldOfView = Mathf.Lerp(43f, 40f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Anchor the empty boat softly bobbing beside the pier
        boatDriftBasePos = boatEndPos;
        boatDriftBaseYaw = yawEnd;
        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(boatEndPos, yawEnd);
            boatGentleBobActive = true;
        }

        // Attach the Boy's waving yellow raincoat arm so he waves down at the dark ripples
        AttachBoyWaveArm(boyTf);

        // ── Shot 3: The Boy in the Yellow Raincoat Looking Into Black Water (3.8s)
        if (!skipRequested)
        {
            SetCaption("At the edge of the dock, the Boy in the yellow raincoat looks down into the black water, smiles, and waves.");
            Vector3 cStart = boyPos + new Vector3(1.85f, 0.78f, 2.55f);
            Vector3 cEnd = boyPos + new Vector3(1.18f, 1.10f, 1.62f);
            Vector3 lookWater = boyPos + new Vector3(0.55f, -0.35f, 1.45f);
            Vector3 lookBoy = boyPos + new Vector3(0.0f, 1.12f, 0.0f);

            const float dur = 6.0f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.88f));

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 look = Vector3.Lerp(lookWater, lookBoy, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.35f)));
                    cam.fieldOfView = Mathf.Lerp(44f, 40f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 4: Whisper to the Ripples & Slow Pull-Back Over Black Water (3.4s)
        if (!skipRequested)
        {
            SetCaption("\"Don't worry,\" he whispers to the ripples. \"He's with them now.\"");
            Vector3 cStart = cam != null ? cam.transform.position : boyPos + new Vector3(1.18f, 1.10f, 1.62f);
            Vector3 cEnd = boyPos + new Vector3(2.45f, 1.95f, 5.75f);
            Vector3 lookStart = boyPos + new Vector3(0.0f, 1.12f, 0.0f);
            Vector3 lookEnd = boyPos + new Vector3(1.65f, 0.72f, -0.25f);

            const float dur = 5.4f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.10f, 0.82f));

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 look = Vector3.Lerp(lookStart, lookEnd, s);
                    cam.fieldOfView = Mathf.Lerp(42f, 49f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        SetFadeColor(Color.black, 0f);
        SetCaptionAlpha(0f);
        skipWidget?.HideAndReset();

        // Snap cleanly if skipped
        if (skipRequested && cam != null)
        {
            Vector3 finalPos = boyPos + new Vector3(2.45f, 1.95f, 5.75f);
            Vector3 finalLook = boyPos + new Vector3(1.65f, 0.72f, -0.25f);
            cam.transform.position = finalPos;
            cam.transform.rotation = Quaternion.LookRotation((finalLook - finalPos).normalized, Vector3.up);
            cam.fieldOfView = 49f;
        }
    }

    // =============================================================================
    // SHARED CAMERA GLIDE & LIVING ENDING CARD LOOP
    // =============================================================================

    private IEnumerator GlideToFinalFrame(Vector3 endPos, Vector3 endLook, float endFov, float duration)
    {
        Camera cam = cachedCam;
        if (cam == null) yield break;

        if (skipRequested)
        {
            SetCaptionAlpha(0f);
            cam.transform.position = endPos;
            cam.transform.rotation = Quaternion.LookRotation((endLook - endPos).normalized, Vector3.up);
            cam.fieldOfView = endFov;
            yield break;
        }

        Vector3 startPos = cam.transform.position;
        Quaternion startRot = cam.transform.rotation;
        float startFov = cam.fieldOfView;
        float startCaptionAlpha = captionGroup != null ? captionGroup.alpha : 0f;

        float t = 0f;
        while (t < duration && !skipRequested)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / duration);
            float s = Mathf.SmoothStep(0f, 1f, u);
            PollSkipInput();

            SetCaptionAlpha(Mathf.Lerp(startCaptionAlpha, 0f, Mathf.Clamp01(u * 2.5f)));

            Vector3 camPos = Vector3.Lerp(startPos, endPos, s);
            Quaternion targetRot = Quaternion.LookRotation((endLook - camPos).normalized, Vector3.up);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.Slerp(startRot, targetRot, s);
            cam.fieldOfView = Mathf.Lerp(startFov, endFov, s);
            yield return null;
        }

        if (skipRequested)
        {
            SetCaptionAlpha(0f);
            cam.transform.position = endPos;
            cam.transform.rotation = Quaternion.LookRotation((endLook - endPos).normalized, Vector3.up);
            cam.fieldOfView = endFov;
        }
    }

    private IEnumerator RunLivingEndingScreen(
        Vector3 anchorPos,
        Vector3 anchorLook,
        Vector3 rightAxis,
        float swayAmp,
        float bobAmp,
        bool periodicPillsFlicker)
    {
        Camera cam = cachedCam;

        IsEndingCardVisible = true;
        endingCardVisibleTime = Time.unscaledTime;
        endingTextRevealComplete = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Hide & disable Continue/Return/Checkpoint buttons until the ending text block has finished displaying
        if (returnMenuButton != null)
        {
            returnMenuButton.interactable = false;
            returnMenuButton.gameObject.SetActive(false);
        }
        if (checkpointButton != null)
        {
            checkpointButton.interactable = false;
            checkpointButton.gameObject.SetActive(false);
        }
        if (endingHintLabel != null)
        {
            endingHintLabel.gameObject.SetActive(false);
        }

        int totalBodyChars = 0;
        if (endingBodyLabel != null)
        {
            endingBodyLabel.ForceMeshUpdate();
            totalBodyChars = endingBodyLabel.textInfo.characterCount;
            if (totalBodyChars <= 0 && !string.IsNullOrEmpty(endingBodyLabel.text))
            {
                totalBodyChars = endingBodyLabel.text.Length;
            }
            endingBodyLabel.maxVisibleCharacters = 0;
        }
        float bodyRevealChars = 0f;
        float postRevealDelay = 0f;

        if (endingCardGroup != null)
        {
            endingCardGroup.interactable = true;
            endingCardGroup.blocksRaycasts = true;
        }

        float driftTime = 0f;
        float nextFlickerAt = 6.5f;
        const float cardFadeDur = 1.65f;

        while (IsPlaying)
        {
            driftTime += Time.unscaledDeltaTime;

            if (endingCardGroup != null && endingCardGroup.alpha < 1f)
            {
                endingCardGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(driftTime / cardFadeDur));
            }

            // Reveal the ending body text gradually after the card begins fading in, then unlock the Continue/Menu buttons
            if (!endingTextRevealComplete && driftTime >= 0.45f)
            {
                if (endingBodyLabel != null && endingBodyLabel.maxVisibleCharacters < totalBodyChars)
                {
                    bodyRevealChars += Time.unscaledDeltaTime * EndingBodyCharsPerSec;
                    endingBodyLabel.maxVisibleCharacters = Mathf.Min(totalBodyChars, Mathf.FloorToInt(bodyRevealChars));
                }
                else
                {
                    if (endingBodyLabel != null) endingBodyLabel.maxVisibleCharacters = int.MaxValue;
                    postRevealDelay += Time.unscaledDeltaTime;
                    if (postRevealDelay >= 0.45f)
                    {
                        endingTextRevealComplete = true;
                        endingCardVisibleTime = Time.unscaledTime;
                        if (returnMenuButton != null)
                        {
                            TextMeshProUGUI btnLbl = returnMenuButton.GetComponentInChildren<TextMeshProUGUI>();
                            if (btnLbl != null)
                            {
                                btnLbl.text = GameFlowManager.GetEndScreenPrimaryButtonLabel();
                            }
                            returnMenuButton.gameObject.SetActive(true);
                            returnMenuButton.interactable = true;
                        }
                        if (checkpointButton != null && activeCanLoadCheckpoint && !GameFlowManager.ShouldContinueOnDay5ForDev)
                        {
                            checkpointButton.gameObject.SetActive(true);
                            checkpointButton.interactable = true;
                        }
                    }
                }
            }

            // Subtle periodic split-second horror dip on Ending 2's sunny dock
            if (periodicPillsFlicker && driftTime >= nextFlickerAt)
            {
                nextFlickerAt = driftTime + 7.2f;
                ApplyHorrorFlickerAtmosphere();
                SetFadeColor(new Color(0.18f, 0.02f, 0.02f), 0.35f);
                yield return new WaitForSecondsRealtime(0.12f);
                ApplySunnyMorningLieAtmosphere();
                SetFadeColor(Color.black, 0f);
            }

            if (cam != null)
            {
                float sway = Mathf.Sin(driftTime * 0.24f) * swayAmp;
                float bob = Mathf.Sin(driftTime * 0.18f + 0.6f) * bobAmp;
                Vector3 pos = anchorPos + rightAxis * sway + Vector3.up * bob;
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation((anchorLook - pos).normalized, Vector3.up);
            }

            yield return null;
        }
    }

    private void ShowSkipHintAfter(float elapsed, float threshold)
    {
        // Managed automatically by CutsceneSkipWidget (hidden on first play; donut appears while holding [E] on replays)
    }

    private void PollSkipInput()
    {
        if (skipRequested) return;
        if (skipWidget != null && skipWidget.UpdateSkip())
        {
            skipRequested = true;
        }
    }

    private static float ComputeCaptionEnvelope(float u, float fadeInEnd, float fadeOutStart)
    {
        if (u < fadeInEnd) return Mathf.SmoothStep(0f, 1f, u / Mathf.Max(0.01f, fadeInEnd));
        if (u > fadeOutStart) return 1f - Mathf.SmoothStep(0f, 1f, (u - fadeOutStart) / Mathf.Max(0.01f, 1f - fadeOutStart));
        return 1f;
    }

    // =============================================================================
    // ATMOSPHERE PRESETS & SCENE HELPERS
    // =============================================================================

    private void ApplySunnyMorningLieAtmosphere()
    {
        // Drive the REAL BlackwaterAtmospherePresets + BlackwaterAtmosphereFX sky/ocean/bloom/fog
        // so Ending 2 genuinely looks like a bright, blue-sky, peaceful sunlit morning (NOT crimson Day 5 sunset!)
        BlackwaterAtmospherePresets.AtmosphereState sunny = BlackwaterAtmospherePresets.CreatePeacefulDawn();
        sunny.sunLightIntensity = 1.48f;
        sunny.skyExposure = 1.18f;
        sunny.fogDensity = 0.0045f;
        sunny.vignetteStrength = 0.10f;
        sunny.saturation = 1.08f;
        ApplyBlackwaterAtmosphereState(sunny);
    }

    private void ApplyHorrorFlickerAtmosphere()
    {
        BlackwaterAtmospherePresets.AtmosphereState horror = BlackwaterAtmospherePresets.CreateMoonlitNight();
        horror.fogDensity = 0.058f;
        horror.fogColor = new Color(0.05f, 0.014f, 0.018f);
        horror.fogSunColor = new Color(0.22f, 0.03f, 0.04f);
        horror.ambientSky = new Color(0.06f, 0.02f, 0.024f);
        horror.ambientEquator = new Color(0.05f, 0.016f, 0.020f);
        horror.ambientGround = new Color(0.02f, 0.01f, 0.012f);
        horror.sunLightIntensity = 0.14f;
        horror.sunLightColor = new Color(0.85f, 0.14f, 0.12f);
        horror.skyZenith = new Color(0.03f, 0.01f, 0.016f);
        horror.skyMid = new Color(0.06f, 0.015f, 0.022f);
        horror.skyHorizon = new Color(0.14f, 0.02f, 0.025f);
        horror.skyHorizonGlow = new Color(0.24f, 0.03f, 0.03f);
        horror.skyExposure = 0.35f;
        horror.waterDeep = new Color(0.01f, 0.01f, 0.015f);
        horror.waterShallow = new Color(0.03f, 0.015f, 0.02f);
        horror.vignetteStrength = 0.68f;
        horror.saturation = 0.65f;
        ApplyBlackwaterAtmosphereState(horror);
    }

    private void ApplyConsumedDawnAtmosphere()
    {
        BlackwaterAtmospherePresets.AtmosphereState dawn = BlackwaterAtmospherePresets.CreateMoonlitNight();
        dawn.fogDensity = 0.026f;
        dawn.fogColor = new Color(0.14f, 0.18f, 0.25f);
        dawn.ambientSky = new Color(0.20f, 0.24f, 0.32f);
        dawn.sunLightIntensity = 0.52f;
        dawn.sunLightColor = new Color(0.72f, 0.80f, 0.92f);
        dawn.skyExposure = 0.68f;
        dawn.vignetteStrength = 0.34f;
        ApplyBlackwaterAtmosphereState(dawn);
    }

    private void ApplyBlackwaterAtmosphereState(BlackwaterAtmospherePresets.AtmosphereState state)
    {
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.controlFogAndLighting = false;
        }
        BlackwaterAtmosphereFX fx = cachedCam != null
            ? cachedCam.GetComponent<BlackwaterAtmosphereFX>()
            : FindAnyObjectByType<BlackwaterAtmosphereFX>();
        BlackwaterAtmospherePresets.ApplyToScene(
            state,
            cachedSunLight,
            RenderSettings.skybox,
            fx,
            enableFog: true,
            updateEnvironmentGI: true);
    }

    private static void PolishGraveyardShrineForCutscene(Transform graveTf)
    {
        if (graveTf == null) return;

        // Dial back baked shrine point lights so the central headstone NEVER blows out to pure white
        foreach (Light l in graveTf.GetComponentsInChildren<Light>(true))
        {
            if (l != null && l.type == LightType.Point)
            {
                l.intensity = Mathf.Min(l.intensity, 0.85f);
            }
        }

        // Gently weather the FamilyHeadstone material so its carved stone surface reads clearly under candlelight
        Transform headstone = FindChildTransformRecursive(graveTf, "FamilyHeadstone");
        if (headstone != null)
        {
            foreach (Renderer r in headstone.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material m = r.material;
                Color weathered = new Color(0.66f, 0.65f, 0.63f, 1f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", weathered);
                if (m.HasProperty("_Color")) m.SetColor("_Color", weathered);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            }
        }

        // Hide any legacy/stray bright-green terrain mound poking up inside the graveyard perimeter
        Bounds gravePlot = new Bounds(graveTf.position, new Vector3(17f, 8f, 17f));
        GameObject terrainRoot = GameObject.Find("LowPoly_TerrainRoot");
        if (terrainRoot != null)
        {
            foreach (Renderer r in terrainRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("ground") || n.Contains("plane") || n.Contains("underlay") || n.Contains("floor")) continue;
                if (gravePlot.Contains(new Vector3(r.bounds.center.x, graveTf.position.y, r.bounds.center.z)) && r.bounds.size.x < 12f)
                {
                    r.gameObject.SetActive(false);
                }
            }
        }
    }

    private void ApplyAtmospherePreset(
        float fogDensity,
        Color fogColor,
        Color ambient,
        float sunIntensity,
        Color sunColor,
        Quaternion sunRot,
        Color skyTint,
        Color groundTint,
        float exposure,
        float atmoThickness)
    {
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.controlFogAndLighting = false;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogColor = fogColor;
        RenderSettings.ambientLight = ambient;

        if (cachedSunLight != null)
        {
            cachedSunLight.intensity = sunIntensity;
            cachedSunLight.color = sunColor;
            cachedSunLight.transform.rotation = sunRot;
        }

        Material sky = RenderSettings.skybox;
        if (sky != null)
        {
            if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", skyTint);
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", groundTint);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", exposure);
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", atmoThickness);
        }
    }

    private Vector3 FindCabinFrontDoorPosition(out Vector3 outwardDir)
    {
        outwardDir = Vector3.forward;

        // 1. Prefer the live FurnishedCabin_Root / PFB_Building_Full transform so moving OR rotating
        //    the house in the Scene View always frames the true front entrance door and outward porch direction!
        GameObject cabinObj = GameObject.Find(CabinHouseBuilder.CabinMarkerName) ?? GameObject.Find("PFB_Building_Full");
        GameObject house = GameObject.Find("Cabin_House");
        Transform houseTf = cabinObj != null ? cabinObj.transform : (house != null ? house.transform : null);

        if (houseTf != null)
        {
            Vector3 fwd = houseTf.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.001f)
            {
                outwardDir = fwd.normalized;
            }

            // Compute cabin shell center to distinguish the exterior front entrance from interior doors
            Bounds cabinBounds = default;
            bool hasBounds = false;
            foreach (Renderer r in houseTf.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (!hasBounds) { cabinBounds = r.bounds; hasBounds = true; }
                else cabinBounds.Encapsulate(r.bounds);
            }

            FurnishedCabinDoor[] doors = houseTf.GetComponentsInChildren<FurnishedCabinDoor>(true);
            FurnishedCabinDoor bestFrontDoor = null;
            float bestScore = float.NegativeInfinity;
            Vector3 refCenter = hasBounds ? cabinBounds.center : houseTf.position;

            foreach (FurnishedCabinDoor d in doors)
            {
                if (d == null) continue;
                Vector3 toDoor = d.transform.position - refCenter;
                float proj = Vector3.Dot(new Vector3(toDoor.x, 0f, toDoor.z), outwardDir);
                bool isDouble = d.name.IndexOf("Double", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || (d.transform.parent != null && d.transform.parent.name.IndexOf("Double", System.StringComparison.OrdinalIgnoreCase) >= 0);
                float score = proj + (isDouble ? 3.5f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestFrontDoor = d;
                }
            }

            if (bestFrontDoor != null)
            {
                Vector3 p = bestFrontDoor.transform.position;
                float doorY = hasBounds ? cabinBounds.min.y + 1.32f : p.y + 0.15f;
                return new Vector3(p.x, doorY, p.z);
            }

            if (hasBounds)
            {
                float extentAlongFwd = Mathf.Abs(outwardDir.x) * cabinBounds.extents.x + Mathf.Abs(outwardDir.z) * cabinBounds.extents.z;
                Vector3 frontFace = cabinBounds.center + outwardDir * extentAlongFwd;
                return new Vector3(frontFace.x, cabinBounds.min.y + 1.32f, frontFace.z);
            }
        }

        GameObject porchLight = GameObject.Find("CabinLight_Porch");
        if (porchLight != null)
        {
            Vector3 p = porchLight.transform.position;
            return p - outwardDir * 1.15f + Vector3.down * 1.65f;
        }

        return new Vector3(-14.0f, 1.32f, 2.8f);
    }

    private void TryOpenCabinFrontDoorForFlash(Vector3 doorRefPos)
    {
        FurnishedCabinDoor[] doors = FindObjectsByType<FurnishedCabinDoor>(FindObjectsInactive.Exclude);
        FurnishedCabinDoor closest = null;
        float bestDist = 7.5f;
        foreach (FurnishedCabinDoor d in doors)
        {
            if (d == null) continue;
            float dist = Vector3.Distance(d.transform.position, doorRefPos);
            if (dist < bestDist)
            {
                bestDist = dist;
                closest = d;
            }
        }
        if (closest != null)
        {
            savedCabinDoorWasOpen = closest.IsOpen;
            toggledCabinDoor = closest;
            // Always force the cabin front door OPEN (never toggle an already-open door shut!)
            closest.SetOpen(true);
            if (closest.doorAnimator != null)
            {
                closest.doorAnimator.Update(2.0f);
            }
        }
    }

    private void RestoreToggledCabinDoor()
    {
        if (toggledCabinDoor != null)
        {
            toggledCabinDoor.SetOpen(savedCabinDoorWasOpen);
            toggledCabinDoor = null;
        }
    }

    private Transform FindOrStageBoyOnPier()
    {
        HarborNPC[] npcs = FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] != null && npcs[i].role == HarborNPC.NPCRole.BoyOnPier)
            {
                cachedBoyTf = npcs[i].transform;
                savedBoyPos = cachedBoyTf.position;
                savedBoyRot = cachedBoyTf.rotation;
                savedBoyScale = cachedBoyTf.localScale;
                cachedBoyTf.gameObject.SetActive(true);
                // Scale to child proportions for the "Boy in the yellow raincoat" ending shot
                cachedBoyTf.localScale = savedBoyScale * 0.78f;
                // Face the boy toward the drifting boat / black water
                Vector3 lookDir = new Vector3(4.35f, cachedBoyTf.position.y, 14.2f) - cachedBoyTf.position;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.01f)
                {
                    cachedBoyTf.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                }
                return cachedBoyTf;
            }
        }

        // Fallback: spawn a temporary Boy in Yellow Raincoat at the pier edge
        GameObject boyObj = BlackwaterNpcFactory.SpawnNpc(
            HarborNPC.NPCRole.BoyOnPier,
            HarborPathwayBuilder.BoyOnPierPos,
            Quaternion.Euler(0f, 35f, 0f));
        if (boyObj != null)
        {
            spawnedObjects.Add(boyObj);
            return boyObj.transform;
        }
        return null;
    }

    private void AttachBoyWaveArm(Transform boyTf)
    {
        if (boyTf == null || boyWaveArmPivot != null || boyWaveRightUpperArm != null) return;

        // Prefer animating the Boy's real 3D humanoid arm bones instead of spawning a primitive yellow capsule arm
        Animator[] anims = boyTf.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < anims.Length; i++)
        {
            Animator a = anims[i];
            if (a != null && a.isHuman)
            {
                Transform upper = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
                Transform lower = a.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform hand = a.GetBoneTransform(HumanBodyBones.RightHand);
                if (upper != null && lower != null && hand != null)
                {
                    boyWaveActorRoot = boyTf;
                    boyWaveRightUpperArm = upper;
                    boyWaveRightLowerArm = lower;
                    boyWaveRightHand = hand;
                    boyWaveStartTime = Time.unscaledTime;
                    return;
                }
            }
        }

        // Secondary lookup by Mixamo bone name if humanoid avatar isn't exposed on the Animator
        Transform namedUpper = FindChildTransformRecursive(boyTf, "mixamorig:RightArm");
        Transform namedLower = FindChildTransformRecursive(boyTf, "mixamorig:RightForeArm");
        Transform namedHand = FindChildTransformRecursive(boyTf, "mixamorig:RightHand");
        if (namedUpper != null && namedLower != null && namedHand != null)
        {
            boyWaveActorRoot = boyTf;
            boyWaveRightUpperArm = namedUpper;
            boyWaveRightLowerArm = namedLower;
            boyWaveRightHand = namedHand;
            boyWaveStartTime = Time.unscaledTime;
            return;
        }

        // Never attach a floating primitive capsule arm onto a 3D CharacterModel
        if (boyTf.Find("CharacterModel") != null || boyTf.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
        {
            return;
        }

        // Legacy primitive capsule fallback ONLY when no 3D character model is present
        GameObject pivot = new GameObject("Epilogue_BoyWaveArmPivot");
        pivot.transform.SetParent(boyTf, false);
        pivot.transform.localPosition = new Vector3(0.28f, 1.02f, 0.06f);
        boyWaveArmBaseRot = Quaternion.Euler(14f, 0f, -142f);
        pivot.transform.localRotation = boyWaveArmBaseRot;

        Material coatMat = MakeLitMat(new Color(0.94f, 0.77f, 0.10f), 0.35f, 0f);
        Material handMat = MakeLitMat(new Color(0.84f, 0.74f, 0.66f), 0.25f, 0f);
        CreatePropPart("Sleeve", PrimitiveType.Capsule, pivot.transform, new Vector3(0f, -0.20f, 0f), new Vector3(0.14f, 0.24f, 0.14f), Quaternion.identity, coatMat);
        CreatePropPart("Hand", PrimitiveType.Sphere, pivot.transform, new Vector3(0f, -0.44f, 0f), new Vector3(0.11f, 0.11f, 0.11f), Quaternion.identity, handMat);

        spawnedObjects.Add(pivot);
        boyWaveArmPivot = pivot.transform;
    }

    private void ClearBoyRealArmWave()
    {
        boyWaveActorRoot = null;
        boyWaveRightUpperArm = null;
        boyWaveRightLowerArm = null;
        boyWaveRightHand = null;
    }

    private static Transform FindChildTransformRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == targetName) return child;
            Transform found = FindChildTransformRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }

    // =============================================================================
    // STATE CAPTURE & RESTORATION
    // =============================================================================

    private void CaptureAndLockSceneState()
    {
        if (hasSavedState)
        {
            RestoreSavedState();
        }
        hasSavedState = true;

        // Clear ALL lingering shadow enemies AND any active Boss + Boss HUD bar so nothing intrudes on ending cutscenes!
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
        if (spawner != null) spawner.ClearAllEnemies();
        for (int i = BossEnemy.ActiveBosses.Count - 1; i >= 0; i--)
        {
            BossEnemy boss = BossEnemy.ActiveBosses[i];
            if (boss != null) Destroy(boss.gameObject);
        }
        BossEnemy.ActiveBosses.Clear();
        DeadweightHUD.Instance?.HideBossBar();
        DeadweightHUD.Instance?.HidePrompt();

        // Disembark boat first if player is currently aboard so player/boat transforms are clean
        cachedBoat = BoatController.ActiveBoat ?? FindAnyObjectByType<BoatController>();
        if (cachedBoat != null)
        {
            if (cachedBoat.IsPlayerAboard)
            {
                cachedBoat.DisembarkBoat();
            }
            savedBoatPos = cachedBoat.transform.position;
            savedBoatRot = cachedBoat.transform.rotation;
            savedBoatEnabled = cachedBoat.enabled;
            cachedBoat.enabled = false;
        }

        // Stow the Fish Cooler back on the cabin table so the player's hands are 100% free during endings (no floating cooler!)
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.PlaceOnDefaultTable();

        // Capture atmosphere & directional sun light
        if (InsanityManager.Instance != null)
        {
            savedInsanityControlsLighting = InsanityManager.Instance.controlFogAndLighting;
            cachedSunLight = InsanityManager.Instance.sunOrMoonLight;
        }
        if (cachedSunLight == null)
        {
            foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.type == LightType.Directional)
                {
                    cachedSunLight = l;
                    break;
                }
            }
        }
        savedFogEnabled = RenderSettings.fog;
        savedFogDensity = RenderSettings.fogDensity;
        savedFogColor = RenderSettings.fogColor;
        savedAmbientLight = RenderSettings.ambientLight;
        if (cachedSunLight != null)
        {
            savedSunIntensity = cachedSunLight.intensity;
            savedSunColor = cachedSunLight.color;
            savedSunRot = cachedSunLight.transform.rotation;
        }
        Material sky = RenderSettings.skybox;
        hasSavedSkyProps = sky != null;
        if (sky != null)
        {
            if (sky.HasProperty("_SkyTint")) savedSkyTint = sky.GetColor("_SkyTint");
            if (sky.HasProperty("_GroundColor")) savedSkyGround = sky.GetColor("_GroundColor");
            if (sky.HasProperty("_Exposure")) savedSkyExposure = sky.GetFloat("_Exposure");
            if (sky.HasProperty("_AtmosphereThickness")) savedSkyAtmo = sky.GetFloat("_AtmosphereThickness");
        }

        cachedCam = Camera.main;
        if (cachedCam != null)
        {
            savedCamFov = cachedCam.fieldOfView;
            cachedOrbitCam = cachedCam.GetComponent<ThirdPersonOrbitCamBasic>();
            if (cachedOrbitCam != null)
            {
                savedOrbitEnabled = cachedOrbitCam.enabled;
                cachedOrbitCam.enabled = false;
            }
        }

        // Hide gameplay HUD
        if (DeadweightHUD.Instance != null)
        {
            savedHudActive = DeadweightHUD.Instance.gameObject.activeSelf;
            DeadweightHUD.Instance.HidePrompt();
            DeadweightHUD.Instance.HidePickupPrompt();
            if (DeadweightHUD.Instance.endScreenRoot != null)
            {
                DeadweightHUD.Instance.endScreenRoot.SetActive(false);
            }
            DeadweightHUD.Instance.gameObject.SetActive(false);
        }

        // Hide hotbar slots & any held fishing rod / rifle
        cachedHotbar = FindAnyObjectByType<HotbarManager>();
        if (cachedHotbar != null)
        {
            savedHotbarEnabled = cachedHotbar.enabled;
            cachedHotbar.enabled = false;
            SetHotbarUiVisible(cachedHotbar, false);

            savedEquippedInstance = cachedHotbar.CurrentEquippedInstance;
            if (savedEquippedInstance != null)
            {
                savedEquippedActive = savedEquippedInstance.activeSelf;
                savedEquippedInstance.SetActive(false);
            }
        }

        // Lock player physics & movement
        cachedBasicBehav = FindAnyObjectByType<BasicBehaviour>();
        cachedPlayerTf = cachedBasicBehav != null ? cachedBasicBehav.transform : null;
        if (cachedPlayerTf == null)
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null) cachedPlayerTf = tagged.transform;
        }

        if (cachedPlayerTf != null)
        {
            savedPlayerPos = cachedPlayerTf.position;
            savedPlayerRot = cachedPlayerTf.rotation;

            cachedMoveBehav = cachedPlayerTf.GetComponent<MoveBehaviour>();
            cachedAimBehav = cachedPlayerTf.GetComponent<AimBehaviourBasic>();
            cachedPlayerInteract = cachedPlayerTf.GetComponent<PlayerInteraction>();
            cachedRifleShooter = cachedPlayerTf.GetComponent<RifleShooter>();
            cachedFishing = cachedPlayerTf.GetComponent<FishingController>();
            cachedFishingArmIK = cachedPlayerTf.GetComponent<FishingArmIK>() ?? cachedPlayerTf.GetComponentInChildren<FishingArmIK>();
            cachedSwim = cachedPlayerTf.GetComponent<PlayerWaterSwimming>();
            cachedPlayerRb = cachedPlayerTf.GetComponent<Rigidbody>();
            cachedPlayerAnim = cachedPlayerTf.GetComponent<Animator>() ?? cachedPlayerTf.GetComponentInChildren<Animator>();

            if (cachedBasicBehav != null) { savedBasicEnabled = cachedBasicBehav.enabled; cachedBasicBehav.enabled = false; }
            if (cachedMoveBehav != null) { savedMoveEnabled = cachedMoveBehav.enabled; cachedMoveBehav.enabled = false; }
            if (cachedAimBehav != null) { savedAimEnabled = cachedAimBehav.enabled; cachedAimBehav.enabled = false; }
            if (cachedPlayerInteract != null)
            {
                savedInteractEnabled = cachedPlayerInteract.enabled;
                if (cachedPlayerInteract.promptRoot != null) cachedPlayerInteract.promptRoot.SetActive(false);
                cachedPlayerInteract.enabled = false;
            }
            if (cachedRifleShooter != null) { savedRifleEnabled = cachedRifleShooter.enabled; cachedRifleShooter.enabled = false; }
            if (cachedFishing != null) { savedFishingEnabled = cachedFishing.enabled; cachedFishing.enabled = false; }
            if (cachedFishingArmIK != null) { savedFishingArmIKEnabled = cachedFishingArmIK.enabled; cachedFishingArmIK.enabled = false; }
            if (cachedSwim != null) { savedSwimEnabled = cachedSwim.enabled; cachedSwim.enabled = false; }

            if (cachedPlayerRb != null)
            {
                savedRbKinematic = cachedPlayerRb.isKinematic;
                savedRbUseGravity = cachedPlayerRb.useGravity;
#if UNITY_6000_0_OR_NEWER
                cachedPlayerRb.linearVelocity = Vector3.zero;
#else
                cachedPlayerRb.velocity = Vector3.zero;
#endif
                cachedPlayerRb.angularVelocity = Vector3.zero;
                cachedPlayerRb.useGravity = false;
                cachedPlayerRb.isKinematic = true;
            }

            if (cachedPlayerAnim != null)
            {
                savedApplyRootMotion = cachedPlayerAnim.applyRootMotion;
                cachedPlayerAnim.applyRootMotion = false;
                SetAnimBoolSafe(cachedPlayerAnim, "Grounded", true);
                SetAnimBoolSafe(cachedPlayerAnim, "Jump", false);
                SetAnimBoolSafe(cachedPlayerAnim, "IsSwimming", false);
                SetAnimBoolSafe(cachedPlayerAnim, "IsCarrying", false);
                SetAnimFloatSafe(cachedPlayerAnim, "Speed", 0f);
            }
        }
    }

    private void RestoreSavedState()
    {
        if (!hasSavedState) return;
        hasSavedState = false;

        RestoreToggledCabinDoor();
        SetPlayerVisible(true);

        if (cachedBoyTf != null)
        {
            cachedBoyTf.SetPositionAndRotation(savedBoyPos, savedBoyRot);
            cachedBoyTf.localScale = savedBoyScale;
            cachedBoyTf = null;
        }

        for (int i = 0; i < hiddenEnding2Npcs.Count; i++)
        {
            if (hiddenEnding2Npcs[i] != null) hiddenEnding2Npcs[i].SetActive(true);
        }
        hiddenEnding2Npcs.Clear();

        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(savedBoatPos, savedBoatRot.eulerAngles.y);
            cachedBoat.enabled = savedBoatEnabled;
        }

        // Restore atmosphere
        RenderSettings.fog = savedFogEnabled;
        RenderSettings.fogDensity = savedFogDensity;
        RenderSettings.fogColor = savedFogColor;
        RenderSettings.ambientLight = savedAmbientLight;
        if (cachedSunLight != null)
        {
            cachedSunLight.intensity = savedSunIntensity;
            cachedSunLight.color = savedSunColor;
            cachedSunLight.transform.rotation = savedSunRot;
        }
        Material sky = RenderSettings.skybox;
        if (hasSavedSkyProps && sky != null)
        {
            if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", savedSkyTint);
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", savedSkyGround);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", savedSkyExposure);
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", savedSkyAtmo);
        }
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.controlFogAndLighting = savedInsanityControlsLighting;
            InsanityManager.Instance.ApplyAtmosphereImmediate(updateGI: true);
        }

        if (DeadweightHUD.Instance != null)
        {
            DeadweightHUD.Instance.gameObject.SetActive(savedHudActive);
        }

        if (cachedHotbar != null)
        {
            cachedHotbar.enabled = savedHotbarEnabled;
            SetHotbarUiVisible(cachedHotbar, true);
            if (savedEquippedInstance != null)
            {
                savedEquippedInstance.SetActive(savedEquippedActive);
            }
        }

        if (cachedPlayerTf != null)
        {
            cachedPlayerTf.SetPositionAndRotation(savedPlayerPos, savedPlayerRot);
            if (cachedPlayerRb != null)
            {
                cachedPlayerRb.isKinematic = savedRbKinematic;
                cachedPlayerRb.useGravity = savedRbUseGravity;
            }
            if (cachedPlayerAnim != null)
            {
                cachedPlayerAnim.applyRootMotion = savedApplyRootMotion;
                SetAnimFloatSafe(cachedPlayerAnim, "Speed", 0f);
            }
            if (cachedBasicBehav != null) cachedBasicBehav.enabled = savedBasicEnabled;
            if (cachedMoveBehav != null) cachedMoveBehav.enabled = savedMoveEnabled;
            if (cachedAimBehav != null) cachedAimBehav.enabled = savedAimEnabled;
            if (cachedPlayerInteract != null) cachedPlayerInteract.enabled = savedInteractEnabled;
            if (cachedRifleShooter != null) cachedRifleShooter.enabled = savedRifleEnabled;
            if (cachedFishing != null) cachedFishing.enabled = savedFishingEnabled;
            if (cachedFishingArmIK != null) cachedFishingArmIK.enabled = savedFishingArmIKEnabled;
            if (cachedSwim != null) cachedSwim.enabled = savedSwimEnabled;
        }

        if (cachedCam != null)
        {
            cachedCam.fieldOfView = savedCamFov;
        }
        if (cachedOrbitCam != null)
        {
            cachedOrbitCam.enabled = savedOrbitEnabled;
        }
    }

    private void SetPlayerVisible(bool visible)
    {
        if (!visible)
        {
            hiddenPlayerRenderers.Clear();
            if (cachedPlayerTf == null) return;
            foreach (Renderer r in cachedPlayerTf.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    hiddenPlayerRenderers.Add(r);
                }
            }
        }
        else
        {
            for (int i = 0; i < hiddenPlayerRenderers.Count; i++)
            {
                if (hiddenPlayerRenderers[i] != null) hiddenPlayerRenderers[i].enabled = true;
            }
            hiddenPlayerRenderers.Clear();
        }
    }

    private static void SetHotbarUiVisible(HotbarManager hotbar, bool visible)
    {
        if (hotbar == null) return;
        if (hotbar.slotRects != null)
        {
            foreach (RectTransform rt in hotbar.slotRects)
            {
                if (rt != null) rt.gameObject.SetActive(visible);
            }
        }
        if (hotbar.selectionIndicator != null)
        {
            hotbar.selectionIndicator.gameObject.SetActive(visible);
        }
    }

    private static void PlacePlayerAt(Transform playerTf, Vector3 pos, Quaternion rot)
    {
        if (playerTf == null) return;
        playerTf.SetPositionAndRotation(pos, rot);
    }

    private static void SetPlayerWalkAnim(Animator anim, float speed)
    {
        if (anim == null || !anim.isInitialized) return;
        SetAnimBoolSafe(anim, "Grounded", true);
        SetAnimFloatSafe(anim, "Speed", speed);
    }

    private static void TriggerPlayerPlaceFlowersAnim(Animator anim)
    {
        if (anim == null || !anim.isInitialized) return;
        if (HasAnimParameter(anim, "PickUp", AnimatorControllerParameterType.Trigger))
        {
            anim.SetTrigger("PickUp");
        }
    }

    private static bool HasAnimParameter(Animator anim, string name, AnimatorControllerParameterType type)
    {
        foreach (AnimatorControllerParameter p in anim.parameters)
        {
            if (p.name == name && p.type == type) return true;
        }
        return false;
    }

    private static void SetAnimFloatSafe(Animator anim, string name, float value)
    {
        if (anim != null && anim.isInitialized && HasAnimParameter(anim, name, AnimatorControllerParameterType.Float))
        {
            anim.SetFloat(name, value);
        }
    }

    private static void SetAnimBoolSafe(Animator anim, string name, bool value)
    {
        if (anim != null && anim.isInitialized && HasAnimParameter(anim, name, AnimatorControllerParameterType.Bool))
        {
            anim.SetBool(name, value);
        }
    }

    // =============================================================================
    // PROCEDURAL CUTSCENE PROPS & ATMOSPHERE VFX
    // =============================================================================

    private static GameObject BuildFreshFlowerBouquet()
    {
        GameObject root = new GameObject("Epilogue_FreshFlowerBouquet");

        Material stemMat = MakeLitMat(new Color(0.18f, 0.44f, 0.20f), 0.25f, 0f);
        Material wrapMat = MakeLitMat(new Color(0.76f, 0.68f, 0.56f), 0.15f, 0f);
        Material ribbonMat = MakeLitMat(new Color(0.72f, 0.24f, 0.28f), 0.35f, 0f);
        Material whiteLilyMat = MakeLitMat(new Color(0.96f, 0.95f, 0.90f), 0.30f, 0f, new Color(0.14f, 0.13f, 0.10f));
        Material lavenderMat = MakeLitMat(new Color(0.78f, 0.66f, 0.92f), 0.25f, 0f, new Color(0.10f, 0.08f, 0.14f));
        Material roseMat = MakeLitMat(new Color(0.92f, 0.52f, 0.58f), 0.28f, 0f, new Color(0.14f, 0.07f, 0.08f));
        Material goldCenterMat = MakeLitMat(new Color(0.96f, 0.82f, 0.30f), 0.35f, 0f, new Color(0.18f, 0.14f, 0.04f));

        CreatePropPart("StemBundle", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.055f, 0.14f, 0.055f), Quaternion.identity, stemMat);
        CreatePropPart("PaperWrap", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.14f, 0f), new Vector3(0.082f, 0.09f, 0.082f), Quaternion.identity, wrapMat);
        CreatePropPart("Ribbon", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.11f, 0f), new Vector3(0.088f, 0.018f, 0.088f), Quaternion.identity, ribbonMat);

        for (int i = 0; i < 6; i++)
        {
            float ang = i * 60f * Mathf.Deg2Rad;
            Vector3 lp = new Vector3(Mathf.Cos(ang) * 0.095f, 0.25f, Mathf.Sin(ang) * 0.095f);
            Quaternion lr = Quaternion.Euler(35f, -i * 60f, 0f);
            CreatePropPart($"Leaf_{i}", PrimitiveType.Cube, root.transform, lp, new Vector3(0.038f, 0.12f, 0.014f), lr, stemMat);
        }

        Vector3[] bloomOffsets =
        {
            new Vector3(0.00f, 0.34f, 0.00f),
            new Vector3(0.08f, 0.31f, 0.04f),
            new Vector3(-0.08f, 0.31f, 0.05f),
            new Vector3(0.05f, 0.30f, -0.07f),
            new Vector3(-0.06f, 0.30f, -0.06f),
            new Vector3(0.00f, 0.28f, 0.10f),
            new Vector3(0.11f, 0.27f, -0.02f),
            new Vector3(-0.11f, 0.27f, -0.01f),
            new Vector3(0.00f, 0.28f, -0.10f)
        };

        for (int i = 0; i < bloomOffsets.Length; i++)
        {
            Material mat = (i % 3 == 0) ? whiteLilyMat : (i % 3 == 1 ? roseMat : lavenderMat);
            float sz = i == 0 ? 0.095f : (0.072f + (i % 2) * 0.014f);
            CreatePropPart($"Blossom_{i}", PrimitiveType.Sphere, root.transform, bloomOffsets[i], new Vector3(sz, sz * 0.85f, sz), Quaternion.identity, mat);
            if (i < 5)
            {
                CreatePropPart($"Center_{i}", PrimitiveType.Sphere, root.transform, bloomOffsets[i] + Vector3.up * (sz * 0.36f), Vector3.one * (sz * 0.35f), Quaternion.identity, goldCenterMat);
            }
        }

        return root;
    }

    private static GameObject BuildSanityPillBottle()
    {
        GameObject root = new GameObject("Epilogue_SanityPillBottle");
        Material amberMat = MakeLitMat(new Color(0.68f, 0.36f, 0.08f), 0.75f, 0.05f);
        Material capMat = MakeLitMat(new Color(0.92f, 0.93f, 0.94f), 0.45f, 0.02f);
        Material labelMat = MakeLitMat(new Color(0.86f, 0.92f, 0.86f), 0.20f, 0f);
        Material crossMat = MakeLitMat(new Color(0.18f, 0.62f, 0.38f), 0.30f, 0f);

        CreatePropPart("Bottle", PrimitiveType.Cylinder, root.transform, Vector3.zero, new Vector3(0.075f, 0.09f, 0.075f), Quaternion.identity, amberMat);
        CreatePropPart("Label", PrimitiveType.Cylinder, root.transform, Vector3.zero, new Vector3(0.078f, 0.045f, 0.078f), Quaternion.identity, labelMat);
        CreatePropPart("Cap", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.095f, 0f), new Vector3(0.068f, 0.022f, 0.068f), Quaternion.identity, capMat);
        CreatePropPart("CrossH", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.041f), new Vector3(0.032f, 0.010f, 0.004f), Quaternion.identity, crossMat);
        CreatePropPart("CrossV", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.041f), new Vector3(0.010f, 0.032f, 0.004f), Quaternion.identity, crossMat);
        return root;
    }

    private GameObject BuildAbandonedBoatDeckProps(Transform boatTf)
    {
        GameObject root = new GameObject("Epilogue_AbandonedBoatProps");
        root.transform.SetParent(boatTf, false);
        // Sit squarely on the open center floorboards (y = 0.24) instead of bench height (0.48) so nothing clips benches!
        root.transform.localPosition = new Vector3(0f, 0.24f, 0f);

        Material boxMat = MakeLitMat(new Color(0.16f, 0.24f, 0.20f), 0.25f, 0.25f);
        Material darkInsideMat = MakeLitMat(new Color(0.04f, 0.05f, 0.05f), 0.10f, 0.05f);
        Material rustSteelMat = MakeLitMat(new Color(0.32f, 0.17f, 0.10f), 0.22f, 0.48f);
        Material wetWoodMat = MakeLitMat(new Color(0.22f, 0.14f, 0.09f), 0.18f, 0.05f);

        // Open, empty tackle box sitting in the center aisle floorboards
        GameObject tackle = new GameObject("EmptyTackleBox");
        tackle.transform.SetParent(root.transform, false);
        tackle.transform.localPosition = new Vector3(-0.36f, 0.09f, 0.05f);
        tackle.transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
        CreatePropPart("Body", PrimitiveType.Cube, tackle.transform, Vector3.zero, new Vector3(0.46f, 0.18f, 0.28f), Quaternion.identity, boxMat);
        CreatePropPart("EmptyHollow", PrimitiveType.Cube, tackle.transform, new Vector3(0f, 0.07f, 0f), new Vector3(0.40f, 0.06f, 0.22f), Quaternion.identity, darkInsideMat);
        CreatePropPart("OpenLid", PrimitiveType.Cube, tackle.transform, new Vector3(0f, 0.22f, -0.15f), new Vector3(0.46f, 0.03f, 0.28f), Quaternion.Euler(-104f, 0f, 0f), boxMat);

        // Rusted hunting rifle lying flat along the center floorboards (clear of side benches!)
        GameObject rifle = new GameObject("RustedRifle");
        rifle.transform.SetParent(root.transform, false);
        rifle.transform.localPosition = new Vector3(0.22f, 0.045f, -0.04f);
        rifle.transform.localRotation = Quaternion.Euler(0f, 78f, 90f);
        CreatePropPart("Stock", PrimitiveType.Cube, rifle.transform, new Vector3(0f, 0f, -0.26f), new Vector3(0.055f, 0.11f, 0.44f), Quaternion.identity, wetWoodMat);
        CreatePropPart("Receiver", PrimitiveType.Cube, rifle.transform, new Vector3(0f, 0.02f, 0.04f), new Vector3(0.05f, 0.08f, 0.24f), Quaternion.identity, rustSteelMat);
        CreatePropPart("Barrel", PrimitiveType.Cylinder, rifle.transform, new Vector3(0f, 0.03f, 0.42f), new Vector3(0.032f, 0.34f, 0.032f), Quaternion.Euler(90f, 0f, 0f), rustSteelMat);

        // Soft pale cold dawn light over the empty floorboards so the abandoned props read clearly in mist
        GameObject deckLightObj = new GameObject("DeckDawnRimLight");
        deckLightObj.transform.SetParent(root.transform, false);
        deckLightObj.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        Light dl = deckLightObj.AddComponent<Light>();
        dl.type = LightType.Point;
        dl.color = new Color(0.68f, 0.78f, 0.92f);
        dl.intensity = 2.0f;
        dl.range = 6.5f;

        return root;
    }

    private static void AttachBouquetToPlayerHand(GameObject bouquet, Transform playerTf, Animator anim)
    {
        AttachPropToRightHand(bouquet, playerTf, anim, new Vector3(0.02f, 0.08f, 0.03f), new Vector3(0.28f, 0.95f, 0.32f), 1.15f);
    }

    private static void AttachPropToRightHand(GameObject prop, Transform playerTf, Animator anim, Vector3 boneOffset, Vector3 fallbackOffset, float scale)
    {
        if (prop == null || playerTf == null) return;

        Transform handBone = (anim != null && anim.isHuman) ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (handBone != null)
        {
            prop.transform.SetParent(handBone, false);
            prop.transform.localPosition = boneOffset;
            prop.transform.localRotation = Quaternion.Euler(22f, 0f, -15f);
            prop.transform.localScale = Vector3.one * scale;
        }
        else
        {
            prop.transform.SetParent(playerTf, false);
            prop.transform.localPosition = fallbackOffset;
            prop.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            prop.transform.localScale = Vector3.one * scale;
        }
    }

    private void PlaceBouquetOnGrave(GameObject bouquet, Vector3 worldPos, Quaternion worldRot)
    {
        if (bouquet == null) return;
        bouquet.transform.SetParent(null, true);
        bouquet.transform.SetPositionAndRotation(worldPos, worldRot);
        bouquet.transform.localScale = Vector3.one * 1.35f;

        GameObject flowerLightObj = new GameObject("Epilogue_FlowersWarmLight");
        flowerLightObj.transform.position = worldPos + Vector3.up * 0.45f;
        Light fl = flowerLightObj.AddComponent<Light>();
        fl.type = LightType.Point;
        fl.color = new Color(1.0f, 0.86f, 0.62f);
        fl.intensity = 0.58f;
        fl.range = 3.8f;
        spawnedObjects.Add(flowerLightObj);
        flickeringLights.Add(fl);
        flickeringBaseIntensities.Add(fl.intensity);
    }

    private void SpawnShrineAtmosphere(Transform graveTf, Vector3 shrineCenterWorld)
    {
        GameObject keyLightObj = new GameObject("Epilogue_ShrineKeyLight");
        keyLightObj.transform.position = shrineCenterWorld + Vector3.up * 1.15f + (graveTf != null ? -graveTf.right * 1.65f : Vector3.zero);
        Light keyLight = keyLightObj.AddComponent<Light>();
        keyLight.type = LightType.Point;
        keyLight.color = new Color(1.0f, 0.80f, 0.52f);
        keyLight.intensity = 0.88f;
        keyLight.range = 9.5f;
        spawnedObjects.Add(keyLightObj);
        flickeringLights.Add(keyLight);
        flickeringBaseIntensities.Add(keyLight.intensity);

        GameObject rimLightObj = new GameObject("Epilogue_MoonRimLight");
        rimLightObj.transform.position = shrineCenterWorld + Vector3.up * 4.4f + (graveTf != null ? graveTf.right * 2.4f : Vector3.forward * 2f);
        Light rimLight = rimLightObj.AddComponent<Light>();
        rimLight.type = LightType.Point;
        rimLight.color = new Color(0.68f, 0.78f, 0.96f);
        rimLight.intensity = 0.68f;
        rimLight.range = 14.0f;
        spawnedObjects.Add(rimLightObj);

        GameObject vfxObj = new GameObject("Epilogue_PeacefulMotes");
        vfxObj.transform.position = shrineCenterWorld;
        ParticleSystem ps = vfxObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.10f, 0.28f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.085f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1.0f, 0.92f, 0.68f, 0.78f),
            new Color(0.95f, 0.96f, 1.0f, 0.65f));
        main.gravityModifier = -0.02f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;

        var emission = ps.emission;
        emission.rateOverTime = 8f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(4.2f, 0.6f, 3.8f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.18f;
        noise.frequency = 0.45f;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.92f, 0.75f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.22f), new GradientAlphaKey(0.65f, 0.75f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

        ParticleSystemRenderer psr = vfxObj.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            Shader pShader = Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit");
            if (pShader != null)
            {
                Material mat = new Material(pShader);
                mat.mainTexture = CreateSoftCircleTexture(32);
                psr.sharedMaterial = mat;
            }
        }

        ps.Play();
        spawnedObjects.Add(vfxObj);
    }

    private static Texture2D CreateSoftCircleTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - dist);
                a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    private static GameObject CreatePropPart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Quaternion localRot, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    private static Material MakeLitMat(Color color, float smoothness, float metallic, Color? emission = null)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
        }
        return m;
    }

    private void CleanupSpawnedObjects()
    {
        flickeringLights.Clear();
        flickeringBaseIntensities.Clear();
        bouquetInstance = null;
        boyWaveArmPivot = null;
        ClearBoyRealArmWave();
        boatGentleBobActive = false;
        activeDriftingBoat = null;

        for (int i = 0; i < spawnedObjects.Count; i++)
        {
            if (spawnedObjects[i] != null) Destroy(spawnedObjects[i]);
        }
        spawnedObjects.Clear();
    }

    // =============================================================================
    // CINEMATIC LETTERBOX, SUBTITLES & LIVING ENDING CARD UI
    // =============================================================================

    private void PrepareEndingOverlayText(EndingCutsceneKind kind, string title, string summary)
    {
        string defaultTitle = kind switch
        {
            EndingCutsceneKind.ThePillsLie => "ENDING 2: THE PILL'S LIE",
            EndingCutsceneKind.ConsumedByTheDeep => "ENDING 3: CONSUMED BY THE DEEP",
            _ => "ENDING 1: CLEAR WATERS — FLOWERS AT THEIR GRAVE"
        };

        string defaultSummary = kind switch
        {
            EndingCutsceneKind.ThePillsLie =>
                "You survive the fight, but your mind refuses to let go of the guilt. The next morning, the sun is shining and the dock looks peaceful.\n\n" +
                "You pop one last Sanity Pill. For a split second, the sunlight flickers out—the pier is rotting, the water is black, and an open front door flashes in your mind. " +
                "You swallow hard, force a smile at the empty dock, and step back onto your boat.",
            EndingCutsceneKind.ConsumedByTheDeep =>
                "Your boat drifts back to the pier at dawn, engine dead, hull scarred. The tackle box is empty, and your gun lies rusted on the floorboards. There is no sign of you.\n\n" +
                "At the edge of the dock, the Boy in the yellow raincoat looks down into the black water, smiles, and waves.\n\"Don't worry,\" he whispers to the ripples. \"He's with them now.\"",
            _ =>
                "Inside the basement were never bodies—only your wife's coat, your children's toys, and framed memories you couldn't bear to lose.\n\n" +
                "Standing at their grave with fresh flowers in hand, you finally forgive yourself and smile at them."
        };

        if (endingTitleLabel != null)
        {
            endingTitleLabel.text = string.IsNullOrEmpty(title) ? defaultTitle : title;
            endingTitleLabel.color = kind switch
            {
                EndingCutsceneKind.ThePillsLie => new Color(0.98f, 0.88f, 0.64f),
                EndingCutsceneKind.ConsumedByTheDeep => new Color(0.86f, 0.42f, 0.42f),
                _ => new Color(0.98f, 0.96f, 0.90f)
            };
        }

        if (endingBodyLabel != null)
        {
            endingBodyLabel.text = string.IsNullOrEmpty(summary) ? defaultSummary : summary;
        }

        if (endingHintLabel != null)
        {
            endingHintLabel.text = "";
            endingHintLabel.gameObject.SetActive(false);
        }

        if (checkpointButton != null)
        {
            checkpointButton.gameObject.SetActive(activeCanLoadCheckpoint);
        }

        if (endingScrimImage != null)
        {
            endingScrimImage.color = kind switch
            {
                EndingCutsceneKind.ThePillsLie => new Color(0.02f, 0.025f, 0.035f, 0.48f),
                EndingCutsceneKind.ConsumedByTheDeep => new Color(0.01f, 0.015f, 0.025f, 0.52f),
                _ => new Color(0.01f, 0.015f, 0.025f, 0.44f)
            };
        }

        if (endingCardGroup != null)
        {
            endingCardGroup.alpha = 0f;
            endingCardGroup.interactable = false;
            endingCardGroup.blocksRaycasts = false;
        }
        if (captionGroup != null) captionGroup.alpha = 0f;
        skipWidget?.HideAndReset();
    }

    private void EnsureOverlayUI()
    {
        if (canvasRoot != null) return;

        DeadweightUIBuilder.EnsureEventSystemReady();

        canvasRoot = new GameObject("GraveEpilogueCutsceneCanvas");
        Canvas canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 98;
        CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRoot.AddComponent<GraphicRaycaster>();

        GameObject topObj = new GameObject("TopLetterbox");
        topObj.transform.SetParent(canvasRoot.transform, false);
        topBar = topObj.AddComponent<RectTransform>();
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 1f);
        topBar.sizeDelta = new Vector2(0f, 108f);
        Image topImg = topObj.AddComponent<Image>();
        topImg.color = new Color(0.015f, 0.018f, 0.025f, 0.96f);
        topImg.raycastTarget = false;

        GameObject botObj = new GameObject("BottomLetterbox");
        botObj.transform.SetParent(canvasRoot.transform, false);
        bottomBar = botObj.AddComponent<RectTransform>();
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.sizeDelta = new Vector2(0f, 134f);
        Image botImg = botObj.AddComponent<Image>();
        botImg.color = new Color(0.015f, 0.018f, 0.025f, 0.96f);
        botImg.raycastTarget = false;

        GameObject capObj = new GameObject("CaptionGroup");
        capObj.transform.SetParent(canvasRoot.transform, false);
        RectTransform capRt = capObj.AddComponent<RectTransform>();
        capRt.anchorMin = Vector2.zero;
        capRt.anchorMax = Vector2.one;
        capRt.offsetMin = Vector2.zero;
        capRt.offsetMax = Vector2.zero;
        captionGroup = capObj.AddComponent<CanvasGroup>();
        captionGroup.alpha = 0f;
        captionGroup.blocksRaycasts = false;

        captionLabel = DeadweightUIBuilder.CreateLabel(
            capObj.transform, "EpilogueCaption", "",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 68f),
            24f, TextAlignmentOptions.Center, 1460f, new Color(0.94f, 0.93f, 0.89f), 96f);
        captionLabel.textWrappingMode = TextWrappingModes.Normal;
        captionLabel.fontStyle = FontStyles.Italic;

        skipWidget = CutsceneSkipWidget.Create(botObj.transform, new Vector2(-34f, 0f));

        GameObject cardObj = new GameObject("EpilogueEndingCard");
        cardObj.transform.SetParent(canvasRoot.transform, false);
        RectTransform cardRt = cardObj.AddComponent<RectTransform>();
        cardRt.anchorMin = Vector2.zero;
        cardRt.anchorMax = Vector2.one;
        cardRt.offsetMin = Vector2.zero;
        cardRt.offsetMax = Vector2.zero;
        endingCardGroup = cardObj.AddComponent<CanvasGroup>();
        endingCardGroup.alpha = 0f;
        endingCardGroup.interactable = false;
        endingCardGroup.blocksRaycasts = false;

        endingScrimImage = cardObj.AddComponent<Image>();
        endingScrimImage.color = new Color(0.01f, 0.015f, 0.025f, 0.44f);
        endingScrimImage.raycastTarget = false;

        endingTitleLabel = DeadweightUIBuilder.CreateLabel(
            cardObj.transform, "EndingTitle", "AT PEACE — FLOWERS AT THEIR GRAVE",
            new Vector2(0.5f, 0.76f), new Vector2(0.5f, 0.76f), Vector2.zero,
            44f, TextAlignmentOptions.Center, 1360f, new Color(0.98f, 0.96f, 0.90f), 64f);
        endingTitleLabel.fontStyle = FontStyles.Bold;

        endingBodyLabel = DeadweightUIBuilder.CreateLabel(
            cardObj.transform, "EndingBody", "",
            new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.55f), Vector2.zero,
            24f, TextAlignmentOptions.Center, 1280f, new Color(0.93f, 0.94f, 0.96f), 240f);
        endingBodyLabel.textWrappingMode = TextWrappingModes.Normal;

        endingHintLabel = DeadweightUIBuilder.CreateLabel(
            cardObj.transform, "EndingHint", "",
            new Vector2(0.5f, 0.37f), new Vector2(0.5f, 0.37f), Vector2.zero,
            20f, TextAlignmentOptions.Center, 920f, new Color(0.84f, 0.87f, 0.90f, 0.92f), 36f);
        endingHintLabel.gameObject.SetActive(false);

        checkpointButton = DeadweightUIBuilder.CreateButton(
            cardObj.transform, "LoadCheckpointButton", "LOAD DAY 3 CHECKPOINT",
            new Vector2(0.5f, 0.295f), new Vector2(360f, 56f), new Color(0.22f, 0.44f, 0.58f, 0.96f), 21f);
        if (checkpointButton != null)
        {
            if (checkpointButton.GetComponent<UIButtonHoverFX>() == null)
            {
                UIButtonHoverFX fx = checkpointButton.gameObject.AddComponent<UIButtonHoverFX>();
                Image btnImg = checkpointButton.GetComponent<Image>();
                if (btnImg != null) fx.baseColor = btnImg.color;
            }
            checkpointButton.onClick.RemoveAllListeners();
            checkpointButton.onClick.AddListener(() => GameFlowManager.Instance?.LoadDay3Checkpoint());
            checkpointButton.gameObject.SetActive(false);
        }

        returnMenuButton = DeadweightUIBuilder.CreateButton(
            cardObj.transform, "ReturnToMenuButton", "RETURN TO MAIN MENU",
            new Vector2(0.5f, 0.21f), new Vector2(360f, 56f), new Color(0.28f, 0.44f, 0.34f, 0.96f), 21f);
        if (returnMenuButton != null)
        {
            if (returnMenuButton.GetComponent<UIButtonHoverFX>() == null)
            {
                UIButtonHoverFX fx = returnMenuButton.gameObject.AddComponent<UIButtonHoverFX>();
                Image btnImg = returnMenuButton.GetComponent<Image>();
                if (btnImg != null) fx.baseColor = btnImg.color;
            }
            returnMenuButton.onClick.RemoveAllListeners();
            returnMenuButton.onClick.AddListener(() =>
            {
                if (GameFlowManager.IsDevPanelOpen)
                {
                    GameFlowManager.Instance?.HandleDevEndScreenContinue();
                }
                else
                {
                    GameFlowManager.Instance?.RestartCurrentScene();
                }
            });
        }

        GameObject fadeObj = new GameObject("FadeVeil");
        fadeObj.transform.SetParent(canvasRoot.transform, false);
        RectTransform fadeRt = fadeObj.AddComponent<RectTransform>();
        fadeRt.anchorMin = Vector2.zero;
        fadeRt.anchorMax = Vector2.one;
        fadeRt.offsetMin = Vector2.zero;
        fadeRt.offsetMax = Vector2.zero;
        fadeImage = fadeObj.AddComponent<Image>();
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = false;

        canvasRoot.SetActive(false);
    }

    private void SetLetterboxProgress(float p)
    {
        float clamped = Mathf.Clamp01(p);
        if (topBar != null) topBar.sizeDelta = new Vector2(0f, 108f * clamped);
        if (bottomBar != null) bottomBar.sizeDelta = new Vector2(0f, 134f * clamped);
    }

    private void SetFadeColor(Color color, float alpha)
    {
        if (fadeImage == null) return;
        color.a = Mathf.Clamp01(alpha);
        fadeImage.color = color;
    }

    private void SetCaption(string text)
    {
        if (captionLabel != null)
        {
            captionLabel.text = text ?? "";
            captionLabel.ForceMeshUpdate();
            captionTargetChars = captionLabel.textInfo.characterCount;
            if (captionTargetChars <= 0 && !string.IsNullOrEmpty(captionLabel.text))
            {
                captionTargetChars = captionLabel.text.Length;
            }
            captionRevealChars = 0f;
            captionLabel.maxVisibleCharacters = 0;
        }
    }

    private void SetCaptionAlpha(float a)
    {
        if (captionGroup != null) captionGroup.alpha = Mathf.Clamp01(a);
    }
}
