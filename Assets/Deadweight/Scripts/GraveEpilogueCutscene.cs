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
    private GameObject glitchOverlayRoot;
    private RectTransform[] glitchTearBars;
    private Image[] glitchTearImages;
    private bool isGlitchFlickerActive;

    // Spawned runtime cutscene props & VFX (cleaned up on Stop / DevPreview jump)
    private readonly List<GameObject> spawnedObjects = new List<GameObject>();
    private readonly List<Light> flickeringLights = new List<Light>();
    private readonly List<float> flickeringBaseIntensities = new List<float>();
    private GameObject bouquetInstance;
    private Transform boyWaveArmPivot;
    private Quaternion boyWaveArmBaseRot;
    private Transform boyWaveActorRoot;
    private Transform boyWaveHead;
    private Transform boyWaveNeck;
    private Transform boyWaveLeftUpperArm;
    private Transform boyWaveLeftLowerArm;
    private Transform boyWaveLeftHand;
    private Transform boyWaveRightUpperArm;
    private Transform boyWaveRightLowerArm;
    private Transform boyWaveRightHand;
    private float boyWaveStartTime;
    private bool boyWaveActive;

    // Ending 2 procedural Fisherman pose controller (tense walk, pocket-to-mouth pill swallow, exhale, helm grip)
    private enum FishermanEnding2PoseMode
    {
        None,
        TenseWalk,
        TakePill,
        ExhaleStraighten,
        HoldHelm
    }
    private FishermanEnding2PoseMode fishermanPoseMode = FishermanEnding2PoseMode.None;
    private float fishermanPoseProgress;
    private Transform fishermanSpine;
    private Transform fishermanChest;
    private Transform fishermanNeck;
    private Transform fishermanHead;
    private Transform fishermanLeftUpperArm;
    private Transform fishermanLeftLowerArm;
    private Transform fishermanLeftHand;
    private Transform fishermanRightUpperArm;
    private Transform fishermanRightLowerArm;
    private Transform fishermanRightHand;

    // Runtime synthesized audio for Ending 2 (heartbeat thud, boat engine hum) & Ending 3 (pier bump)
    private AudioSource cutsceneSfxSource;
    private AudioSource boatEngineLoopSource;
    private readonly List<LineRenderer> dawnRippleLines = new List<LineRenderer>();
    private Vector3 dawnRippleOrigin;

    private BoatController activeDriftingBoat;
    private Vector3 boatDriftBasePos;
    private float boatDriftBaseYaw;
    private bool boatGentleBobActive;
    private bool playerStandingOnEnding2Boat;
    private Vector3 playerEnding2BoatLocalPos;
    private Quaternion playerEnding2BoatLocalRot = Quaternion.identity;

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
    private readonly List<GameObject> hiddenEndingCoolers = new List<GameObject>();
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

        // Gentle lifeless bob for empty boat during Ending 3 (or humming boat in Ending 2)
        if (boatGentleBobActive && activeDriftingBoat != null)
        {
            float bobY = Mathf.Sin(time * 1.15f) * 0.045f;
            float roll = Mathf.Sin(time * 0.9f) * 1.8f;
            float yawSway = Mathf.Sin(time * 0.35f) * 1.6f;
            activeDriftingBoat.TeleportBoat(boatDriftBasePos + Vector3.up * bobY, boatDriftBaseYaw + yawSway);
            activeDriftingBoat.transform.rotation *= Quaternion.Euler(0f, 0f, roll);

            if (playerStandingOnEnding2Boat && cachedPlayerTf != null)
            {
                Vector3 wPos = activeDriftingBoat.transform.TransformPoint(playerEnding2BoatLocalPos);
                Quaternion wRot = activeDriftingBoat.transform.rotation * playerEnding2BoatLocalRot;
                cachedPlayerTf.SetPositionAndRotation(wPos, wRot);
            }
        }

        // Expanding thin golden-dawn water ripple rings on the black water beside the pier in Ending 3
        for (int i = 0; i < dawnRippleLines.Count; i++)
        {
            LineRenderer lr = dawnRippleLines[i];
            if (lr == null) continue;
            float phase = Mathf.Repeat(time * 0.28f + i * (1f / Mathf.Max(1, dawnRippleLines.Count)), 1f);
            float radius = Mathf.Lerp(0.32f, 2.15f, phase);
            float alpha = Mathf.Sin(phase * Mathf.PI) * 0.42f;
            int segs = lr.positionCount;
            for (int k = 0; k < segs; k++)
            {
                float ang = (k / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(k, dawnRippleOrigin + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius));
            }
            Color c = new Color(0.92f, 0.80f, 0.56f, alpha);
            lr.startColor = c;
            lr.endColor = c;
        }

        // Smooth typewriter reveal on active epilogue captions with faint muted paper-tap ticks
        if (captionLabel != null && captionTargetChars > 0 && captionLabel.maxVisibleCharacters < captionTargetChars)
        {
            int prevChars = captionLabel.maxVisibleCharacters;
            captionRevealChars += Time.unscaledDeltaTime * EpilogueCaptionCharsPerSec;
            int nextChars = Mathf.Min(captionTargetChars, Mathf.FloorToInt(captionRevealChars));
            captionLabel.maxVisibleCharacters = nextChars;
            if (!isGlitchFlickerActive && nextChars > prevChars && (nextChars % 6 == 0))
            {
                string txt = captionLabel.text;
                char ch = (!string.IsNullOrEmpty(txt) && nextChars - 1 < txt.Length) ? txt[nextChars - 1] : 'a';
                if (!char.IsWhiteSpace(ch) && !char.IsPunctuation(ch))
                {
                    DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.DialogueTick, 0.55f);
                }
            }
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
        ApplyFishermanEnding2Pose();
    }

    private void ApplyRealBoyArmWave()
    {
        if (boyWaveActorRoot == null) return;

        float elapsed = Mathf.Max(0f, Time.unscaledTime - boyWaveStartTime);
        Vector3 right = boyWaveActorRoot.right;
        Vector3 up = boyWaveActorRoot.up;
        Vector3 fwd = boyWaveActorRoot.forward;

        // 1. Always tilt the Child's head gently downward to look into the dark rippling water beside the pier
        if (boyWaveNeck != null)
        {
            float gentleLook = Mathf.Sin(elapsed * 0.75f) * 2.5f;
            boyWaveNeck.rotation = Quaternion.AngleAxis(9f, right) * Quaternion.AngleAxis(gentleLook, up) * boyWaveNeck.rotation;
        }
        if (boyWaveHead != null)
        {
            float headTilt = 14f + Mathf.Sin(elapsed * 0.95f) * 2.0f;
            boyWaveHead.rotation = Quaternion.AngleAxis(headTilt, right) * boyWaveHead.rotation;
        }

        // 2. Keep left arm naturally relaxed at his side (never stiff or T-posed)
        if (boyWaveLeftUpperArm != null && boyWaveLeftLowerArm != null)
        {
            Vector3 curLeftUpper = boyWaveLeftLowerArm.position - boyWaveLeftUpperArm.position;
            if (curLeftUpper.sqrMagnitude > 0.0001f)
            {
                Vector3 desiredLeftUpper = (-up * 0.93f - right * 0.22f + fwd * 0.08f).normalized;
                Quaternion delta = Quaternion.FromToRotation(curLeftUpper.normalized, desiredLeftUpper);
                boyWaveLeftUpperArm.rotation = Quaternion.Slerp(Quaternion.identity, delta, 0.85f) * boyWaveLeftUpperArm.rotation;
            }
            if (boyWaveLeftHand != null)
            {
                Vector3 curLeftLower = boyWaveLeftHand.position - boyWaveLeftLowerArm.position;
                if (curLeftLower.sqrMagnitude > 0.0001f)
                {
                    Vector3 desiredLeftLower = (-up * 0.88f - right * 0.14f + fwd * 0.28f).normalized;
                    Quaternion delta = Quaternion.FromToRotation(curLeftLower.normalized, desiredLeftLower);
                    boyWaveLeftLowerArm.rotation = Quaternion.Slerp(Quaternion.identity, delta, 0.85f) * boyWaveLeftLowerArm.rotation;
                }
            }
        }

        // 3. Natural, gentle child's wave with bent elbow at chest/shoulder height (NEVER locked straight up!)
        if (boyWaveRightUpperArm != null && boyWaveRightLowerArm != null && boyWaveRightHand != null)
        {
            float waveBlend = boyWaveActive ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.85f)) : 0f;

            Vector3 curUpper = boyWaveRightLowerArm.position - boyWaveRightUpperArm.position;
            if (curUpper.sqrMagnitude > 0.0001f)
            {
                Vector3 relaxedUpper = (-up * 0.93f + right * 0.22f + fwd * 0.08f).normalized;
                // Comfortable low-shoulder wave angle: slightly out and forward, elbows bent naturally
                Vector3 waveUpper = (right * 0.56f + fwd * 0.44f - up * 0.36f).normalized;
                Vector3 desiredUpper = Vector3.Slerp(relaxedUpper, waveUpper, waveBlend).normalized;
                Quaternion upperDelta = Quaternion.FromToRotation(curUpper.normalized, desiredUpper);
                boyWaveRightUpperArm.rotation = Quaternion.Slerp(Quaternion.identity, upperDelta, 0.90f) * boyWaveRightUpperArm.rotation;
            }

            Vector3 curForearm = boyWaveRightHand.position - boyWaveRightLowerArm.position;
            if (curForearm.sqrMagnitude > 0.0001f)
            {
                Vector3 relaxedForearm = (-up * 0.88f + right * 0.14f + fwd * 0.28f).normalized;
                // Slow, natural child's hand wave swaying gently side-to-side toward the ripples
                float wave = Mathf.Sin(elapsed * 2.25f) * 0.22f;
                Vector3 waveForearm = (up * 0.64f + fwd * 0.52f + right * (0.20f + wave)).normalized;
                Vector3 desiredForearm = Vector3.Slerp(relaxedForearm, waveForearm, waveBlend).normalized;
                Quaternion lowerDelta = Quaternion.FromToRotation(curForearm.normalized, desiredForearm);
                boyWaveRightLowerArm.rotation = Quaternion.Slerp(Quaternion.identity, lowerDelta, 0.90f) * boyWaveRightLowerArm.rotation;
            }
        }
    }

    private void CacheFishermanEnding2Bones(Animator anim)
    {
        fishermanSpine = null;
        fishermanChest = null;
        fishermanNeck = null;
        fishermanHead = null;
        fishermanLeftUpperArm = null;
        fishermanLeftLowerArm = null;
        fishermanLeftHand = null;
        fishermanRightUpperArm = null;
        fishermanRightLowerArm = null;
        fishermanRightHand = null;

        if (anim == null || !anim.isHuman) return;
        fishermanSpine = anim.GetBoneTransform(HumanBodyBones.Spine);
        fishermanChest = anim.GetBoneTransform(HumanBodyBones.Chest);
        fishermanNeck = anim.GetBoneTransform(HumanBodyBones.Neck);
        fishermanHead = anim.GetBoneTransform(HumanBodyBones.Head);
        fishermanLeftUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        fishermanLeftLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        fishermanLeftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        fishermanRightUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        fishermanRightLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        fishermanRightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
    }

    private static void AimLimbSegment(Transform upper, Transform child, Vector3 desiredWorldDir, float weight)
    {
        if (upper == null || child == null || weight <= 0.001f) return;
        Vector3 cur = child.position - upper.position;
        if (cur.sqrMagnitude < 0.0001f || desiredWorldDir.sqrMagnitude < 0.0001f) return;
        Quaternion delta = Quaternion.FromToRotation(cur.normalized, desiredWorldDir.normalized);
        upper.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) * upper.rotation;
    }

    private void ApplyFishermanEnding2Pose()
    {
        if (fishermanPoseMode == FishermanEnding2PoseMode.None || cachedPlayerTf == null) return;

        Vector3 right = cachedPlayerTf.right;
        Vector3 up = cachedPlayerTf.up;
        Vector3 fwd = cachedPlayerTf.forward;
        float p = Mathf.Clamp01(fishermanPoseProgress);

        switch (fishermanPoseMode)
        {
            case FishermanEnding2PoseMode.TenseWalk:
            {
                // Slightly tense forward shoulders while walking down the pier with empty hands
                if (fishermanChest != null)
                {
                    fishermanChest.rotation = Quaternion.AngleAxis(5.5f, right) * fishermanChest.rotation;
                }
                if (fishermanHead != null)
                {
                    float scanYaw = Mathf.Sin(Time.unscaledTime * 0.85f) * 8f;
                    fishermanHead.rotation = Quaternion.AngleAxis(scanYaw, up) * Quaternion.AngleAxis(-2f, right) * fishermanHead.rotation;
                }
                break;
            }

            case FishermanEnding2PoseMode.TakePill:
            {
                // 4-phase realistic pill-taking choreography:
                // 0.00..0.28: Reach right hand smoothly down to coat pocket
                // 0.28..0.58: Raise pill/bottle to mouth & tilt head slightly back to swallow
                // 0.58..0.80: Lower hand cleanly back to side
                // 0.80..1.00: Brief calm/eyes-closed slight head bow
                Vector3 relaxedUpper = (-up * 0.94f + right * 0.16f + fwd * 0.08f).normalized;
                Vector3 relaxedLower = (-up * 0.90f + right * 0.10f + fwd * 0.22f).normalized;

                Vector3 pocketUpper = (-up * 0.82f + right * 0.24f - fwd * 0.08f).normalized;
                Vector3 pocketLower = (-up * 0.72f - right * 0.24f + fwd * 0.36f).normalized;

                Vector3 mouthUpper = (fwd * 0.54f - up * 0.22f + right * 0.24f).normalized;
                Vector3 mouthLower = (up * 0.84f - right * 0.44f + fwd * 0.14f).normalized;

                Vector3 targetUpper;
                Vector3 targetLower;
                float armWeight;
                float headPitchDeg = 0f;

                if (p < 0.28f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, p / 0.28f);
                    targetUpper = Vector3.Slerp(relaxedUpper, pocketUpper, u);
                    targetLower = Vector3.Slerp(relaxedLower, pocketLower, u);
                    armWeight = Mathf.Lerp(0.25f, 0.95f, u);
                    headPitchDeg = Mathf.Lerp(0f, 6f, u);
                }
                else if (p < 0.58f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, (p - 0.28f) / 0.30f);
                    targetUpper = Vector3.Slerp(pocketUpper, mouthUpper, u);
                    targetLower = Vector3.Slerp(pocketLower, mouthLower, u);
                    armWeight = 0.95f;
                    // Tilt head gently upward as he pops the pill & swallows
                    float swallowTilt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, u));
                    headPitchDeg = Mathf.Lerp(6f, -13f, swallowTilt);
                }
                else if (p < 0.80f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, (p - 0.58f) / 0.22f);
                    targetUpper = Vector3.Slerp(mouthUpper, relaxedUpper, u);
                    targetLower = Vector3.Slerp(mouthLower, relaxedLower, u);
                    armWeight = Mathf.Lerp(0.95f, 0.55f, u);
                    headPitchDeg = Mathf.Lerp(-13f, 7f, u);
                }
                else
                {
                    float u = Mathf.SmoothStep(0f, 1f, (p - 0.80f) / 0.20f);
                    targetUpper = relaxedUpper;
                    targetLower = relaxedLower;
                    armWeight = Mathf.Lerp(0.55f, 0.20f, u);
                    // Brief eyes-closed / head-bowed swallow beat
                    headPitchDeg = Mathf.Lerp(7f, 4f, u);
                }

                AimLimbSegment(fishermanRightUpperArm, fishermanRightLowerArm, targetUpper, armWeight);
                AimLimbSegment(fishermanRightLowerArm, fishermanRightHand, targetLower, armWeight);
                // Keep left arm calmly relaxed at his side
                AimLimbSegment(fishermanLeftUpperArm, fishermanLeftLowerArm, (-up * 0.94f - right * 0.16f + fwd * 0.08f), 0.55f);
                AimLimbSegment(fishermanLeftLowerArm, fishermanLeftHand, (-up * 0.90f - right * 0.10f + fwd * 0.20f), 0.55f);

                if (fishermanHead != null)
                {
                    fishermanHead.rotation = Quaternion.AngleAxis(headPitchDeg, right) * fishermanHead.rotation;
                }
                break;
            }

            case FishermanEnding2PoseMode.ExhaleStraighten:
            {
                // Deep exhale -> shoulders relax & posture straightens -> bittersweet gaze over empty dock
                float chestLift = Mathf.Lerp(5f, -3.5f, Mathf.SmoothStep(0f, 1f, p));
                if (fishermanChest != null)
                {
                    fishermanChest.rotation = Quaternion.AngleAxis(chestLift, right) * fishermanChest.rotation;
                }
                if (fishermanHead != null)
                {
                    float lookYaw = Mathf.Sin(p * Mathf.PI) * 14f;
                    fishermanHead.rotation = Quaternion.AngleAxis(lookYaw, up) * Quaternion.AngleAxis(Mathf.Lerp(4f, -2f, p), right) * fishermanHead.rotation;
                }
                break;
            }

            case FishermanEnding2PoseMode.HoldHelm:
            {
                // Both hands reaching forward naturally onto the boat steering wheel/helm
                float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p));
                float steerMicro = Mathf.Sin(Time.unscaledTime * 1.15f) * 0.04f;
                AimLimbSegment(fishermanLeftUpperArm, fishermanLeftLowerArm, (fwd * 0.72f - up * 0.55f - right * 0.18f), 0.88f * w);
                AimLimbSegment(fishermanLeftLowerArm, fishermanLeftHand, (fwd * 0.86f + up * (0.14f + steerMicro) + right * 0.16f), 0.88f * w);
                AimLimbSegment(fishermanRightUpperArm, fishermanRightLowerArm, (fwd * 0.72f - up * 0.55f + right * 0.18f), 0.88f * w);
                AimLimbSegment(fishermanRightLowerArm, fishermanRightHand, (fwd * 0.86f + up * (0.14f - steerMicro) - right * 0.16f), 0.88f * w);
                if (fishermanChest != null)
                {
                    fishermanChest.rotation = Quaternion.AngleAxis(4f * w, right) * fishermanChest.rotation;
                }
                break;
            }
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

        // Drive adaptive Ending 1 / 2 / 3 music themes cleanly through DeadweightAudioManager
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.MusicTrack track = kind switch
            {
                EndingCutsceneKind.ThePillsLie => DeadweightAudioManager.MusicTrack.Ending2_PillsLie,
                EndingCutsceneKind.ConsumedByTheDeep => DeadweightAudioManager.MusicTrack.Ending3_Consumed,
                EndingCutsceneKind.ClearWatersGrave => DeadweightAudioManager.MusicTrack.Ending1_GraveElegy,
                _ => DeadweightAudioManager.MusicTrack.Ending1_ClearWaters
            };
            // Explicitly stop previous exploration/boss tracks so Endings 1, 2, and 3 play cleanly with zero bleed!
            bool hardStop = kind != EndingCutsceneKind.ClearWatersGrave;
            DeadweightAudioManager.Instance.SetMusicOverride(track, hardStop ? 0.55f : 2.2f, hardStopPrevious: hardStop);
        }
        if (kind == EndingCutsceneKind.ConsumedByTheDeep)
        {
            DeadweightVfxManager.Instance?.SetEnding3RollingDawnMist(true, new Vector3(0f, 0f, 11.5f));
        }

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
        playerStandingOnEnding2Boat = false;
        activeDriftingBoat = null;
        boyWaveArmPivot = null;
        ClearBoyRealArmWave();
        fishermanPoseMode = FishermanEnding2PoseMode.None;
        StopBoatEngineHumSfx();
        ClearGlitchTearOverlay();
        DeadweightVfxManager.Instance?.ClearEnding2GlitchSnap();
        skipWidget?.HideAndReset();
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        CleanupSpawnedObjects();
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.RestoreFromEndingHide();
        DeadweightAudioManager.Instance?.ClearMusicOverride(1.6f);
        DeadweightVfxManager.Instance?.SetEnding3RollingDawnMist(false, Vector3.zero);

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

        // Stow/hide carried Fish Cooler before ending cutscenes so he never hugs a cooler in the epilogue!
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (cooler != null)
        {
            if (kind == EndingCutsceneKind.ClearWatersGrave) cooler.StowAndHideForEnding();
            else if (cooler.IsCarriedByPlayer) cooler.PlaceOnDefaultTable();
        }
        BasicBehaviour epPlayer = FindAnyObjectByType<BasicBehaviour>();
        if (epPlayer != null) PlayerCarryPickupAnimator.GetOrAdd(epPlayer.transform)?.SetCarrying(false);

        CaptureAndLockSceneState();
        EnsureOverlayUI();

        PrepareEndingOverlayText(kind, title, summary);
        skipWidget?.BeginCutscene("Ending_" + kind);
        SetLetterboxProgress(1f);
        Color initialFadeColor = kind == EndingCutsceneKind.ThePillsLie
            ? new Color(0.99f, 0.97f, 0.92f)
            : kind == EndingCutsceneKind.ConsumedByTheDeep
                ? new Color(0.01f, 0.015f, 0.025f)
                : Color.black;
        SetFadeColor(initialFadeColor, 1f);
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
                livingAnchorPos = new Vector3(-2.85f, 4.10f, 6.80f);
                livingAnchorLook = new Vector3(2.85f, 1.15f, 12.25f);
                livingRightAxis = Vector3.right;
                livingSwayAmp = 0.42f;
                livingBobAmp = 0.10f;
                periodicPillsFlicker = true;
                break;

            case EndingCutsceneKind.ConsumedByTheDeep:
                yield return RunConsumedByTheDeepCutscene();
                Vector3 boyPos = boyWaveActorRoot != null ? boyWaveActorRoot.position : HarborPathwayBuilder.BoyOnPierPos;
                livingAnchorPos = boyPos + new Vector3(2.95f, 2.35f, 6.45f);
                livingAnchorLook = boyPos + new Vector3(1.85f, 0.65f, -0.35f);
                livingRightAxis = Vector3.right;
                livingSwayAmp = 0.48f;
                livingBobAmp = 0.14f;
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

        // Shot 1: Entrance Archway Establishing Glide (with soft grounded graveyard earth footsteps)
        float graveStepAccum = 0.65f;
        Vector3 prevGraveStepPos = walkStart;
        SetCaption("Inside the basement were never bodies—only your wife's coat, your child's toys, and framed memories you couldn't bear to lose.");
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
                graveStepAccum += Vector3.Distance(prevGraveStepPos, pPos);
                prevGraveStepPos = pPos;
                if (graveStepAccum >= 1.15f)
                {
                    graveStepAccum = 0f;
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FootstepGraveEarth, 0.20f, 0.07f, 0.06f);
                }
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
                graveStepAccum += Vector3.Distance(prevGraveStepPos, pPos);
                prevGraveStepPos = pPos;
                if (graveStepAccum >= 1.15f && u < 0.86f)
                {
                    graveStepAccum = 0f;
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FootstepGraveEarth, 0.19f, 0.07f, 0.06f);
                }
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
    // ENDING 2: THE PILL'S LIE — PSYCHOLOGICAL DENIAL CINEMATIC CUTSCENE
    // =============================================================================

    private IEnumerator RunThePillsLieCutscene()
    {
        Camera cam = cachedCam;
        Transform playerTf = cachedPlayerTf;
        Animator anim = cachedPlayerAnim;

        CacheFishermanEnding2Bones(anim);
        fishermanPoseMode = FishermanEnding2PoseMode.TenseWalk;
        fishermanPoseProgress = 0f;
        playerStandingOnEnding2Boat = false;

        // Dock boat cleanly beside the harbor pier (seated IN the water, bow pointing out to sea along +Z)
        Vector3 mooredBoatPos = new Vector3(4.15f, -0.42f, 12.2f);
        const float mooredBoatYaw = 90f;
        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(mooredBoatPos, mooredBoatYaw);
            activeDriftingBoat = cachedBoat;
            boatDriftBasePos = mooredBoatPos;
            boatDriftBaseYaw = mooredBoatYaw;
        }

        // Clear ALL NPCs (Foreman Vance, BoyOnPier, Barnaby, Rusty Pete, Sister Mara, Fishmonger) & Fish Cooler
        // so the dock is genuinely empty when the Fisherman forces a smile at the empty pier!
        HideAllHarborNpcsAndCoolers();

        ApplySunnyMorningLieAtmosphere();

        Vector3 pierStart = new Vector3(0.0f, 0.56f, 7.6f);
        Vector3 pierPause = new Vector3(0.0f, 0.56f, 12.1f);
        Vector3 pierBoatEdge = new Vector3(2.35f, 0.56f, 11.45f);
        Quaternion faceSea = Quaternion.Euler(0f, 0f, 0f);

        // Compute exact helm/deck world coordinates from BoatController so he genuinely steps onto the boat deck!
        Vector3 helmLocal = cachedBoat != null
            ? (cachedBoat.helmSeat != null ? cachedBoat.helmSeat.localPosition : cachedBoat.defaultHelmSeatLocalPos)
            : new Vector3(0.95f, 0.45f, 0f);
        float deckYLocal = cachedBoat != null ? cachedBoat.DeckFloorY : 0.45f;
        Vector3 boatStepOverGunwalePos = cachedBoat != null
            ? cachedBoat.transform.TransformPoint(new Vector3(helmLocal.x, deckYLocal + 0.34f, -0.82f))
            : new Vector3(3.35f, 0.62f, 11.45f);
        Vector3 boatHelmWorldPos = cachedBoat != null
            ? cachedBoat.transform.TransformPoint(new Vector3(helmLocal.x, deckYLocal, helmLocal.z))
            : new Vector3(4.15f, 0.05f, 11.25f);
        Vector3 boatBowDir = cachedBoat != null ? cachedBoat.VisualBowForward : Vector3.forward;
        Quaternion faceBoatHelm = Quaternion.LookRotation((boatHelmWorldPos - pierBoatEdge).normalized, Vector3.up);
        Quaternion faceBoatBow = Quaternion.LookRotation(boatBowDir, Vector3.up);

        PlacePlayerAt(playerTf, pierStart, faceSea);
        SetPlayerWalkAnim(anim, 0.24f);

        Color morningWhite = new Color(0.99f, 0.97f, 0.92f);

        // ── Shot 1: Bright, Eerie Morning Pier Walk (Empty Hands) ────────────────
        SetCaption("You survive the fight, but your mind refuses to let go of the guilt. The next morning, the sun is shining and the dock looks peaceful.");
        {
            Vector3 cStart = new Vector3(2.65f, 2.20f, 5.8f);
            Vector3 cEnd = new Vector3(1.85f, 1.56f, 10.95f);
            if (cam != null) cam.fieldOfView = 50f;

            const float dur = 5.6f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);

                ShowSkipHintAfter(t, 1.0f);
                if (t > 0.85f) PollSkipInput();

                // Fade smoothly from bright morning white sunlight onto the pier
                SetFadeColor(morningWhite, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.15f)));
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.86f));

                float walkU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.88f));
                Vector3 pPos = Vector3.Lerp(pierStart, pierPause, walkU);
                PlacePlayerAt(playerTf, pPos, faceSea);
                SetPlayerWalkAnim(anim, u < 0.78f ? 0.24f : Mathf.Lerp(0.24f, 0f, Mathf.InverseLerp(0.78f, 0.92f, u)));

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 lookTarget = Vector3.Lerp(pPos + Vector3.up * 1.18f + Vector3.forward * 1.2f, new Vector3(0.25f, 1.25f, 14.2f), s * 0.55f);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 2: Reaching Into Pocket & Popping One Last Sanity Pill ──────────
        GameObject pillBottle = null;
        if (!skipRequested)
        {
            SetCaption("You reach into your pocket and pop one last Sanity Pill.");
            PlacePlayerAt(playerTf, pierPause, Quaternion.Euler(0f, 18f, 0f));
            SetPlayerWalkAnim(anim, 0f);
            fishermanPoseMode = FishermanEnding2PoseMode.TakePill;
            fishermanPoseProgress = 0f;

            // Attach properly scaled pill bottle & small white pill to right hand (starts hidden while hand reaches into pocket)
            pillBottle = BuildSanityPillBottle();
            spawnedObjects.Add(pillBottle);
            AttachPropToRightHand(pillBottle, playerTf, anim, new Vector3(0.02f, 0.05f, 0.03f), new Vector3(0.20f, 1.20f, 0.24f), 0.72f);
            pillBottle.SetActive(false);

            Vector3 cStart = new Vector3(1.48f, 1.72f, 13.78f);
            Vector3 cEnd = new Vector3(0.95f, 1.62f, 13.24f);
            Vector3 lookTarget = pierPause + new Vector3(0.05f, 1.48f, 0.08f);

            const float dur = 4.6f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                fishermanPoseProgress = u;
                // Show pill bottle cleanly as his hand withdraws it from his coat pocket and hide it as he lowers his hand back
                if (pillBottle != null)
                {
                    bool showBottle = u >= 0.24f && u <= 0.78f;
                    if (pillBottle.activeSelf != showBottle)
                    {
                        pillBottle.SetActive(showBottle);
                        if (showBottle)
                        {
                            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillSwallow, 0.85f, 0.02f, 0.03f);
                        }
                    }
                }

                SetFadeColor(morningWhite, 0f);
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.10f, 0.88f));

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(45f, 40f, s);
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        if (pillBottle != null)
        {
            Destroy(pillBottle);
            pillBottle = null;
        }

        // ── Shot 3: Subliminal Guilt Flash (Crisp 0.70s Rapid Flicker + Heartbeat Thud) ──
        GameObject horrorLightObj = null;
        GameObject porchFlashLightObj = null;
        if (!skipRequested)
        {
            SetCaption("For a split second—just before the medicine kicks in—the sunlight flickers out—the pier is rotting, the water is black, and an open front door flashes in your mind.");
            SetCaptionAlpha(1f);

            // Brief anticipatory beat (1.1s) on his closed-eyes face so the player starts reading the caption before the sharp visual snap
            {
                float preT = 0f;
                while (preT < 1.05f && !skipRequested)
                {
                    preT += Time.deltaTime;
                    PollSkipInput();
                    fishermanPoseProgress = 0.92f;
                    yield return null;
                }
            }

            if (!skipRequested)
            {
                // ── TRIGGER 1 (IN-SCENE SUNLIGHT FLICKER): Frame-locked dark flicker audio + screen tear + RGB split ──
                // Exact start frame: immediately cut music to zero and fire bit-crushed static tear + crackle + sub-drop!
                const float frameADur = 0.36f;
                const float frameBDur = 0.36f;
                const float totalFlickerDur = frameADur + frameBDur;

                isGlitchFlickerActive = true;
                if (DeadweightAudioManager.Instance != null)
                {
                    DeadweightAudioManager.Instance.TriggerEnding2Warp(totalFlickerDur);
                }
                else
                {
                    PlayHeartbeatThudSfx();
                }
                DeadweightVfxManager.Instance?.TriggerEnding2GlitchSnap(totalFlickerDur);

                // ── Flicker Frame A (0.36s): Cold desaturated darkness, wet rotting pier & pitch-black water ──
                ApplyHorrorFlickerAtmosphere();
                UpdateGlitchTearOverlay(1.0f, redTint: false);
                horrorLightObj = new GameObject("Epilogue_HorrorPierPulse");
                horrorLightObj.transform.position = pierPause + new Vector3(0.35f, 2.2f, 0.95f);
                Light hl = horrorLightObj.AddComponent<Light>();
                hl.type = LightType.Point;
                hl.color = new Color(0.55f, 0.64f, 0.74f);
                hl.intensity = 1.6f;
                hl.range = 13f;
                spawnedObjects.Add(horrorLightObj);

                float t = 0f;
                while (t < frameADur && !skipRequested)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / frameADur);
                    PollSkipInput();
                    UpdateGlitchTearOverlay(1.0f, redTint: false);

                    if (cam != null)
                    {
                        Vector3 jitter = new Vector3(Mathf.Sin(t * 92f) * 0.042f, Mathf.Cos(t * 79f) * 0.032f, 0f);
                        float rollShake = 4.2f + Mathf.Sin(t * 115f) * 2.4f;
                        Vector3 camPos = new Vector3(-2.45f, 1.85f, 15.15f) + jitter;
                        // Frame the wet rotting pier planks and pitch-black water around his feet
                        Vector3 look = pierPause + new Vector3(0.10f, 0.75f, 0.0f);
                        cam.fieldOfView = Mathf.Lerp(52f, 56f, u);
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, rollShake);
                    }
                    yield return null;
                }

                // ── Flicker Frame B (0.36s): Clean WIDE-ANGLE flash of night cabin porch & slightly open front door ──
                if (!skipRequested)
                {
                    Vector3 doorPos = FindCabinFrontDoorPosition(out Vector3 outwardDir);
                    TryOpenCabinFrontDoorForFlash(doorPos);

                    // Dim warm interior cabin light spilling out through the slightly ajar front door onto the night porch
                    porchFlashLightObj = new GameObject("Epilogue_OpenDoorInteriorSpill");
                    porchFlashLightObj.transform.position = doorPos - outwardDir * 1.15f + Vector3.up * 0.65f;
                    Light dl = porchFlashLightObj.AddComponent<Light>();
                    dl.type = LightType.Point;
                    dl.color = new Color(1.0f, 0.76f, 0.44f);
                    dl.intensity = 3.8f;
                    dl.range = 11.5f;
                    spawnedObjects.Add(porchFlashLightObj);

                    // Clean wide-angle framing well back from the porch (>= 7.4m back, FOV 48°) — ZERO door-handle clipping!
                    Vector3 widePorchCam = doorPos + outwardDir * 7.6f + Vector3.up * 1.05f + Vector3.Cross(Vector3.up, outwardDir).normalized * 1.15f;
                    Vector3 widePorchLook = doorPos + Vector3.up * 0.20f;

                    t = 0f;
                    while (t < frameBDur && !skipRequested)
                    {
                        t += Time.unscaledDeltaTime;
                        PollSkipInput();
                        UpdateGlitchTearOverlay(0.95f, redTint: false);

                        if (cam != null)
                        {
                            Vector3 jitter = new Vector3(Mathf.Sin(t * 98f) * 0.036f, Mathf.Cos(t * 84f) * 0.026f, 0f);
                            float rollShake = Mathf.Sin(t * 108f) * 2.1f;
                            cam.fieldOfView = 48f;
                            cam.transform.position = widePorchCam + jitter;
                            cam.transform.rotation = Quaternion.LookRotation((widePorchLook - cam.transform.position).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, rollShake);
                        }
                        yield return null;
                    }
                }
            }
        }

        // ── EXACT WHITE FLASH / SNAP-BACK FRAME: Clear tears, snap back to bright daylight, fire tape-warp screech & resume music! ──
        if (horrorLightObj != null) Destroy(horrorLightObj);
        if (porchFlashLightObj != null) Destroy(porchFlashLightObj);
        RestoreToggledCabinDoor();
        ClearGlitchTearOverlay();
        DeadweightVfxManager.Instance?.ClearEnding2GlitchSnap();
        ApplySunnyMorningLieAtmosphere();
        isGlitchFlickerActive = false;

        if (!skipRequested)
        {
            // Sharp high-pitched tape-warp screech + hard digital snap the exact millisecond bright daylight returns!
            DeadweightAudioManager.Instance?.TriggerEnding2SnapBack();
            SetFadeColor(new Color(1.0f, 0.99f, 0.94f), 0.92f);

            fishermanPoseMode = FishermanEnding2PoseMode.ExhaleStraighten;
            fishermanPoseProgress = 0f;
            PlacePlayerAt(playerTf, pierPause, Quaternion.Euler(0f, 8f, 0f));

            Vector3 recoverCam = new Vector3(1.18f, 1.66f, 13.45f);
            Vector3 recoverLook = pierPause + new Vector3(0.04f, 1.48f, 0.04f);
            if (cam != null)
            {
                cam.fieldOfView = 43f;
                cam.transform.position = recoverCam;
                cam.transform.rotation = Quaternion.LookRotation((recoverLook - recoverCam).normalized, Vector3.up);
            }

            const float bloomDur = 1.65f;
            float blinkT = 0f;
            while (blinkT < bloomDur && !skipRequested)
            {
                blinkT += Time.deltaTime;
                float u = Mathf.Clamp01(blinkT / bloomDur);
                PollSkipInput();
                float bloomAlpha = Mathf.Lerp(0.92f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blinkT / 0.48f)));
                SetFadeColor(new Color(1.0f, 0.98f, 0.90f), bloomAlpha);
                SetCaptionAlpha(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1.0f, u)));
                fishermanPoseProgress = u * 0.45f;
                yield return null;
            }
        }
        SetFadeColor(morningWhite, 0f);

        // ── Shot 4: Forced Smile, Actually Stepping Onto Boat Deck & Engine Hum ──
        if (!skipRequested)
        {
            SetCaption("You swallow hard, force a smile at the empty dock, and step back onto your boat to keep fishing away the memory.");
            Vector3 cStart = new Vector3(-1.85f, 1.68f, 10.65f);
            Vector3 cMid = new Vector3(0.55f, 2.05f, 14.35f);
            Vector3 cEnd = new Vector3(1.65f, 2.35f, 15.10f);

            bool engineStarted = false;
            float nextBoardStepT = 0.26f;
            const float dur = 6.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.10f, 0.88f));

                if (u < 0.22f)
                {
                    // Exhale, straighten posture, forced bittersweet smile gazing out at the empty pier
                    fishermanPoseMode = FishermanEnding2PoseMode.ExhaleStraighten;
                    fishermanPoseProgress = Mathf.Lerp(0.45f, 1f, u / 0.22f);
                    PlacePlayerAt(playerTf, pierPause, Quaternion.Slerp(Quaternion.Euler(0f, 8f, 0f), faceBoatHelm, Mathf.InverseLerp(0.14f, 0.22f, u)));
                    SetPlayerWalkAnim(anim, 0f);
                }
                else if (u < 0.56f)
                {
                    // Walk briskly across pier planks toward the moored boat
                    fishermanPoseMode = FishermanEnding2PoseMode.None;
                    float walkU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.56f, u));
                    Vector3 pPos = Vector3.Lerp(pierPause, pierBoatEdge, walkU);
                    PlacePlayerAt(playerTf, pPos, faceBoatHelm);
                    SetPlayerWalkAnim(anim, 0.25f);
                    if (u >= nextBoardStepT)
                    {
                        nextBoardStepT = u + 0.085f;
                        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FootstepWood, 0.45f, 0.07f, 0.08f);
                    }
                }
                else if (u < 0.74f)
                {
                    // Step cleanly over the gunwale onto the open boat deck toward the steering helm!
                    fishermanPoseMode = FishermanEnding2PoseMode.None;
                    float stepU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.74f, u));
                    // Quadratic arc over the gunwale rim so his boots step cleanly into the boat (zero hull clip!)
                    Vector3 a = Vector3.Lerp(pierBoatEdge, boatStepOverGunwalePos, stepU);
                    Vector3 b = Vector3.Lerp(boatStepOverGunwalePos, boatHelmWorldPos, stepU);
                    Vector3 pPos = Vector3.Lerp(a, b, stepU);
                    Quaternion pRot = Quaternion.Slerp(faceBoatHelm, faceBoatBow, stepU);
                    PlacePlayerAt(playerTf, pPos, pRot);
                    SetPlayerWalkAnim(anim, 0.20f);
                    if (u >= nextBoardStepT)
                    {
                        nextBoardStepT = u + 0.095f;
                        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FootstepWood, 0.52f, 0.07f, 0.08f);
                    }
                }
                else
                {
                    // Planted aboard the boat at the helm: hands settle onto the steering wheel & engine hums to life!
                    float helmU = Mathf.InverseLerp(0.74f, 0.90f, u);
                    fishermanPoseMode = FishermanEnding2PoseMode.HoldHelm;
                    fishermanPoseProgress = Mathf.Clamp01(helmU);
                    PlacePlayerAt(playerTf, boatHelmWorldPos, faceBoatBow);
                    SetPlayerWalkAnim(anim, 0f);

                    if (!engineStarted)
                    {
                        engineStarted = true;
                        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BoatEngineIgnition, 0.85f, 0.03f, 0.04f);
                        StartBoatEngineHumSfx();
                        if (cachedBoat != null)
                        {
                            playerEnding2BoatLocalPos = cachedBoat.transform.InverseTransformPoint(boatHelmWorldPos);
                            playerEnding2BoatLocalRot = Quaternion.Inverse(cachedBoat.transform.rotation) * faceBoatBow;
                            playerStandingOnEnding2Boat = true;
                            boatGentleBobActive = true;
                        }
                    }
                }

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(45f, 50f, s);
                    Vector3 camPos = s < 0.55f
                        ? Vector3.Lerp(cStart, cMid, s / 0.55f)
                        : Vector3.Lerp(cMid, cEnd, (s - 0.55f) / 0.45f);
                    Vector3 playerFocus = playerTf != null ? playerTf.position + Vector3.up * 1.18f : boatHelmWorldPos + Vector3.up * 1.18f;
                    Vector3 look = Vector3.Lerp(playerFocus, boatHelmWorldPos + Vector3.up * 1.10f, s * 0.65f);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Guarantee final aboard-boat staging even if skipped
        fishermanPoseMode = FishermanEnding2PoseMode.HoldHelm;
        fishermanPoseProgress = 1f;
        PlacePlayerAt(playerTf, boatHelmWorldPos, faceBoatBow);
        SetPlayerWalkAnim(anim, 0f);
        if (cachedBoat != null)
        {
            playerEnding2BoatLocalPos = cachedBoat.transform.InverseTransformPoint(boatHelmWorldPos);
            playerEnding2BoatLocalRot = Quaternion.Inverse(cachedBoat.transform.rotation) * faceBoatBow;
            playerStandingOnEnding2Boat = true;
            boatGentleBobActive = true;
        }
        StartBoatEngineHumSfx();
        skipWidget?.HideAndReset();

        // ── Shot 5: Elevated Wide Pull-Back Over Sunny Empty Dock & Humming Boat ──
        yield return GlideToFinalFrame(new Vector3(-2.85f, 4.10f, 6.80f), new Vector3(2.85f, 1.15f, 12.25f), 50f, 2.8f);
    }

    // =============================================================================
    // ENDING 3: CONSUMED BY THE DEEP — TRAGIC DAWN & BOY IN YELLOW RAINCOAT
    // =============================================================================

    private IEnumerator RunConsumedByTheDeepCutscene()
    {
        Camera cam = cachedCam;

        // Player is gone — no sign of them
        SetPlayerVisible(false);

        // Hide ALL other NPCs (Foreman Vance, Barnaby, Rusty Pete, Sister Mara, Fishmonger, house NPCs) & Fish Coolers
        // while keeping the original untouched BoyOnPier NPC alone on the quiet dawn pier!
        HideAllHarborNpcsAndCoolers(keepBoyOnPier: true);

        ApplyConsumedDawnAtmosphere();

        // Keep the original untouched BoyOnPier model standing on the edge of the pier
        Transform boyTf = FindOrStageOriginalBoyOnPier();
        Vector3 boyPos = boyTf != null ? boyTf.position : new Vector3(-1.45f, 0.56f, 13.6f);

        // Wire his gentle downward-gaze posture right away (wave starts softly in Shot 4)
        AttachBoyWaveArm(boyTf, startWavingImmediately: false);

        // Spawn thin shimmering dawn water ripple rings on the open black water beside the pier & boat
        Vector3 rippleWaterCenter = new Vector3(2.85f, BlackwaterWaterPhysics.BaseWaterY + 0.03f, 14.35f);
        BuildDawnWaterRipples(rippleWaterCenter);

        // Place abandoned open empty tackle box + rusted Heavy Magnum Rifle cleanly on the open boat floorboards
        GameObject abandonedProps = null;
        if (cachedBoat != null)
        {
            abandonedProps = BuildAbandonedBoatDeckProps(cachedBoat.transform);
            spawnedObjects.Add(abandonedProps);
            activeDriftingBoat = cachedBoat;
        }

        Vector3 boatStartPos = new Vector3(5.8f, -0.42f, 24.4f);
        Vector3 boatBumpPos = new Vector3(4.35f, -0.42f, 13.55f);
        const float yawStart = 242f;
        const float yawBump = 204f;

        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(boatStartPos, yawStart);
        }

        Color abyssDark = new Color(0.01f, 0.015f, 0.025f);

        // ── Shot 2: The Empty Boat Drifts Home Out of Cold Dawn Mist & Bumps Pier ─
        SetCaption("Your boat drifts back to the pier at dawn, engine dead, hull scarred.");
        {
            Vector3 cStart = new Vector3(-1.45f, 1.85f, 23.6f);
            Vector3 cEnd = new Vector3(0.65f, 1.95f, 16.4f);
            if (cam != null) cam.fieldOfView = 50f;

            bool bumpedPier = false;
            bool hullCreak1 = false;
            bool hullCreak2 = false;
            const float dur = 5.8f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);

                ShowSkipHintAfter(t, 1.0f);
                if (t > 0.85f) PollSkipInput();

                SetFadeColor(abyssDark, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.25f)));
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.14f, 0.85f));

                // Slow, creaking wooden hull groans as the empty boat drifts in from the cold mist
                if (!hullCreak1 && t >= 0.85f)
                {
                    hullCreak1 = true;
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BoatHullCreak, 0.44f, 0.05f, 0.05f);
                }
                if (!hullCreak2 && t >= 2.95f)
                {
                    hullCreak2 = true;
                    DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BoatHullCreak, 0.38f, 0.05f, 0.05f);
                }

                // Drift smoothly until u = 0.84 when the hull bumps gently against the pier pilings and settles
                float driftU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.86f));
                float bumpImpulse = 0f;
                if (u >= 0.84f)
                {
                    if (!bumpedPier)
                    {
                        bumpedPier = true;
                        PlayWoodDockBumpSfx();
                    }
                    float post = (u - 0.84f) / 0.16f;
                    bumpImpulse = Mathf.Sin(post * Mathf.PI * 2.0f) * Mathf.Exp(-post * 3.2f);
                }

                Vector3 bPos = Vector3.Lerp(boatStartPos, boatBumpPos, driftU)
                    + Vector3.up * (Mathf.Sin(t * 1.35f) * 0.045f)
                    + Vector3.right * (bumpImpulse * 0.11f);
                float bYaw = Mathf.Lerp(yawStart, yawBump, driftU) + bumpImpulse * 2.8f;
                if (cachedBoat != null)
                {
                    cachedBoat.TeleportBoat(bPos, bYaw);
                    cachedBoat.transform.rotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.05f) * 2.1f + bumpImpulse * 3.4f);
                }

                if (cam != null)
                {
                    Vector3 camPos = Vector3.Lerp(cStart, cEnd, s);
                    Vector3 look = bPos + Vector3.up * 0.62f;
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Anchor the empty boat softly bobbing beside the pier pilings
        boatDriftBasePos = boatBumpPos;
        boatDriftBaseYaw = yawBump;
        if (cachedBoat != null)
        {
            cachedBoat.TeleportBoat(boatBumpPos, yawBump);
            boatGentleBobActive = true;
        }

        // ── Shot 3: High Over-the-Deck Inspection (Zero White Hull Clipping!) ────
        if (!skipRequested)
        {
            SetCaption("The tackle box is empty, and your gun lies rusted on the floorboards. There is no sign of you.");
            // Subtle tragic low string swell & faint wind whistling over the empty helm
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.Ending3DeckStringSwell, 0.56f, 0.01f, 0.02f);

            // Boat-local overhead crane trajectory strictly ABOVE the gunwale/cabin looking down onto open wet floorboards & empty helm
            Vector3 localCamStart = new Vector3(1.85f, 3.45f, 1.35f);
            Vector3 localCamEnd = new Vector3(0.42f, 3.18f, -1.28f);
            Vector3 localLookStart = new Vector3(0.18f, 0.30f, 0.02f);
            Vector3 localLookEnd = new Vector3(0.62f, 0.42f, 0.0f); // Ends framing both props & empty steering helm

            const float dur = 5.6f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float s = Mathf.SmoothStep(0f, 1f, u);
                PollSkipInput();

                SetFadeColor(abyssDark, 0f);
                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.12f, 0.86f));

                if (cam != null && cachedBoat != null)
                {
                    Vector3 camPos = cachedBoat.transform.TransformPoint(Vector3.Lerp(localCamStart, localCamEnd, s));
                    // Enforce strict minimum elevation well above the hull gunwale/cabin even during gentle wave roll
                    camPos.y = Mathf.Max(camPos.y, boatBumpPos.y + 3.05f);
                    Vector3 look = cachedBoat.transform.TransformPoint(Vector3.Lerp(localLookStart, localLookEnd, s));
                    cam.fieldOfView = Mathf.Lerp(42f, 39f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // ── Shot 4: Smooth Pan to the Boy in the Yellow Raincoat Alone on Pier ──
        if (!skipRequested)
        {
            SetCaption("At the edge of the dock, the Boy in the yellow raincoat looks down into the black water, smiles, and waves.");

            // Begin his slow, gentle child's hand wave smoothly as the camera arrives on him + single haunting crystal music-box chime
            boyWaveStartTime = Time.unscaledTime;
            boyWaveActive = true;
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.Ending3BoyNote, 0.84f, 0f, 0f);

            Vector3 boyForward = boyTf != null ? boyTf.forward : Vector3.right;
            Vector3 boyRight = boyTf != null ? boyTf.right : Vector3.back;
            Vector3 cStart = cam != null ? cam.transform.position : (boatBumpPos + new Vector3(-1.2f, 2.4f, 1.5f));
            Vector3 cEnd = boyPos + boyForward * 2.15f + boyRight * 0.85f + Vector3.up * 1.18f;
            Vector3 lookStart = boatBumpPos + Vector3.up * 0.55f;
            Vector3 lookBoy = boyPos + Vector3.up * 0.92f;

            const float dur = 5.8f;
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
                    Vector3 look = Vector3.Lerp(lookStart, lookBoy, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.45f)));
                    cam.fieldOfView = Mathf.Lerp(43f, 38f, s);
                    cam.transform.position = camPos;
                    cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                }

                yield return null;
            }
        }

        // Guarantee wave active even on skip
        boyWaveActive = true;

        // ── Shot 5: Medium-Close Profile / OTS Whisper -> Quiet Wide Dawn Pull-Back
        Vector3 finalWidePos = boyPos + new Vector3(2.95f, 2.35f, 6.45f);
        Vector3 finalWideLook = boyPos + new Vector3(1.85f, 0.65f, -0.35f);
        if (!skipRequested)
        {
            SetCaption("\"Don't worry,\" he whispers to the ripples. \"He's with them now.\"");
            // Faint, eerie, breathy whisper texture layered softly beneath final slow music-box notes
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.Ending3Whisper, 0.68f, 0.01f, 0.02f);

            Vector3 boyForward = boyTf != null ? boyTf.forward : Vector3.right;
            Vector3 boyRight = boyTf != null ? boyTf.right : Vector3.back;

            // Medium-close profile / over-the-shoulder angle framing the Boy looking down at the golden-dawn ripples on the black water
            Vector3 otsStart = boyPos - boyForward * 1.05f + boyRight * 0.95f + Vector3.up * 1.18f;
            Vector3 otsHold = boyPos - boyForward * 0.85f + boyRight * 1.15f + Vector3.up * 1.12f;
            Vector3 lookRipples = Vector3.Lerp(boyPos + Vector3.up * 0.78f, rippleWaterCenter, 0.42f);

            const float dur = 6.2f;
            float t = 0f;
            while (t < dur && !skipRequested)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                PollSkipInput();

                SetCaptionAlpha(ComputeCaptionEnvelope(u, 0.08f, 0.78f));

                if (cam != null)
                {
                    if (u < 0.56f)
                    {
                        // Hold intimate medium-close profile/OTS shot gazing down at the golden-dawn ripples as his whisper plays
                        float holdS = Mathf.SmoothStep(0f, 1f, u / 0.56f);
                        Vector3 camPos = Vector3.Lerp(otsStart, otsHold, holdS);
                        cam.fieldOfView = Mathf.Lerp(37f, 39f, holdS);
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((lookRipples - camPos).normalized, Vector3.up);
                    }
                    else
                    {
                        // Smoothly pull back into the wide, quiet shot of the misty dawn pier, empty boat, and lone Boy in yellow
                        float pullS = Mathf.SmoothStep(0f, 1f, (u - 0.56f) / 0.44f);
                        Vector3 camPos = Vector3.Lerp(otsHold, finalWidePos, pullS);
                        Vector3 look = Vector3.Lerp(lookRipples, finalWideLook, pullS);
                        cam.fieldOfView = Mathf.Lerp(39f, 49f, pullS);
                        cam.transform.position = camPos;
                        cam.transform.rotation = Quaternion.LookRotation((look - camPos).normalized, Vector3.up);
                    }
                }

                yield return null;
            }
        }

        SetFadeColor(abyssDark, 0f);
        SetCaptionAlpha(0f);
        skipWidget?.HideAndReset();

        // Snap cleanly if skipped
        if (skipRequested && cam != null)
        {
            cam.transform.position = finalWidePos;
            cam.transform.rotation = Quaternion.LookRotation((finalWideLook - finalWidePos).normalized, Vector3.up);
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
        float nextFlickerAt = 9.5f;
        bool titleCardRecapGlitchFired = false;
        int titleCardGlitchCharIndex = -1;
        if (periodicPillsFlicker && endingBodyLabel != null && !string.IsNullOrEmpty(endingBodyLabel.text))
        {
            string bodyTxt = endingBodyLabel.text;
            int idx = bodyTxt.IndexOf("the sunlight flickers out", System.StringComparison.OrdinalIgnoreCase);
            if (idx < 0) idx = bodyTxt.IndexOf("For a split second", System.StringComparison.OrdinalIgnoreCase);
            titleCardGlitchCharIndex = idx >= 0 ? idx + 4 : Mathf.Min(totalBodyChars - 1, 175);
        }
        const float cardFadeDur = 1.65f;

        while (IsPlaying)
        {
            driftTime += Time.unscaledDeltaTime;

            if (endingCardGroup != null && endingCardGroup.alpha < 1f)
            {
                endingCardGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(driftTime / cardFadeDur));
            }

            // Reveal the ending body text gradually with faint muted paper taps, then unlock Continue/Menu buttons
            if (!endingTextRevealComplete && driftTime >= 0.45f)
            {
                if (endingBodyLabel != null && endingBodyLabel.maxVisibleCharacters < totalBodyChars)
                {
                    int prevChars = endingBodyLabel.maxVisibleCharacters;
                    bodyRevealChars += Time.unscaledDeltaTime * EndingBodyCharsPerSec;
                    int nextChars = Mathf.Min(totalBodyChars, Mathf.FloorToInt(bodyRevealChars));
                    endingBodyLabel.maxVisibleCharacters = nextChars;

                    if (!isGlitchFlickerActive && nextChars > prevChars && (nextChars % 6 == 0))
                    {
                        string txt = endingBodyLabel.text;
                        char ch = (!string.IsNullOrEmpty(txt) && nextChars - 1 < txt.Length) ? txt[nextChars - 1] : 'a';
                        if (!char.IsWhiteSpace(ch) && !char.IsPunctuation(ch))
                        {
                            DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.DialogueTick, 0.50f);
                        }
                    }

                    // ── TRIGGER 2 (SUMMARY TITLE CARD FLICKER ~0:38): Exact frame recap hits "the sunlight flickers out..." ──
                    if (periodicPillsFlicker && !titleCardRecapGlitchFired && titleCardGlitchCharIndex >= 0 && nextChars >= titleCardGlitchCharIndex)
                    {
                        titleCardRecapGlitchFired = true;
                        nextFlickerAt = driftTime + 10.0f;
                        yield return PlaySyncedTitleCardGlitchFlicker(cam, anchorPos, anchorLook, rightAxis, swayAmp, bobAmp, driftTime, flickerDuration: 0.42f);
                    }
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

            // Periodic split-second audiovisual glitch dip if player lingers on Ending 2's living title card
            if (periodicPillsFlicker && titleCardRecapGlitchFired && driftTime >= nextFlickerAt)
            {
                nextFlickerAt = driftTime + 9.5f;
                yield return PlaySyncedTitleCardGlitchFlicker(cam, anchorPos, anchorLook, rightAxis, swayAmp, bobAmp, driftTime, flickerDuration: 0.32f);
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

    /// <summary>
    /// Frame-locked audiovisual glitch burst for the Ending 2 Summary Title Card ("For a split second, the sunlight flickers out..."):
    /// fires the exact same static-tear + sub-drop SFX, dark-red horror atmosphere, horizontal screen tearing,
    /// RGB chromatic split, card tear jitter, camera micro-shake, and snap-back tape screech!
    /// </summary>
    private IEnumerator PlaySyncedTitleCardGlitchFlicker(
        Camera cam,
        Vector3 anchorPos,
        Vector3 anchorLook,
        Vector3 rightAxis,
        float swayAmp,
        float bobAmp,
        float baseDriftTime,
        float flickerDuration)
    {
        isGlitchFlickerActive = true;
        RectTransform cardRt = endingCardGroup != null ? endingCardGroup.GetComponent<RectTransform>() : null;
        Vector2 savedCardOffsetMin = cardRt != null ? cardRt.offsetMin : Vector2.zero;
        Vector2 savedCardOffsetMax = cardRt != null ? cardRt.offsetMax : Vector2.zero;

        // Exact frame 0: cut warped music box to zero + fire bit-crushed static tear & chest-thumping sub-drop + visual tear!
        DeadweightAudioManager.Instance?.TriggerEnding2Warp(flickerDuration);
        DeadweightVfxManager.Instance?.TriggerEnding2GlitchSnap(flickerDuration);
        ApplyHorrorFlickerAtmosphere();
        SetFadeColor(new Color(0.24f, 0.02f, 0.02f), 0.44f);
        UpdateGlitchTearOverlay(1.0f, redTint: true);

        float ft = 0f;
        while (ft < flickerDuration && IsPlaying)
        {
            ft += Time.unscaledDeltaTime;
            UpdateGlitchTearOverlay(1.0f, redTint: true);

            // Subtle horizontal glitch tear jitter on the Ending 2 title card itself
            if (cardRt != null)
            {
                float jx = Random.Range(-14f, 14f);
                float jy = Random.Range(-4f, 4f);
                cardRt.offsetMin = savedCardOffsetMin + new Vector2(jx, jy);
                cardRt.offsetMax = savedCardOffsetMax + new Vector2(jx, jy);
            }

            if (cam != null)
            {
                float sway = Mathf.Sin((baseDriftTime + ft) * 0.24f) * swayAmp;
                float bob = Mathf.Sin((baseDriftTime + ft) * 0.18f + 0.6f) * bobAmp;
                Vector3 microShake = new Vector3(Mathf.Sin(ft * 96f) * 0.045f, Mathf.Cos(ft * 82f) * 0.032f, 0f);
                Vector3 pos = anchorPos + rightAxis * sway + Vector3.up * bob + microShake;
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation((anchorLook - pos).normalized, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(ft * 112f) * 2.2f);
            }
            yield return null;
        }

        // Exact snap-back frame: restore sunny daylight + white snap flash + tape-warp screech & hard digital snap!
        if (cardRt != null)
        {
            cardRt.offsetMin = savedCardOffsetMin;
            cardRt.offsetMax = savedCardOffsetMax;
        }
        ClearGlitchTearOverlay();
        DeadweightVfxManager.Instance?.ClearEnding2GlitchSnap();
        ApplySunnyMorningLieAtmosphere();
        DeadweightAudioManager.Instance?.TriggerEnding2SnapBack();
        isGlitchFlickerActive = false;

        // Crisp 0.09s white snap-back flash before returning cleanly to the sunlit dock
        float snapT = 0f;
        const float snapDur = 0.09f;
        while (snapT < snapDur && IsPlaying)
        {
            snapT += Time.unscaledDeltaTime;
            SetFadeColor(new Color(1.0f, 0.99f, 0.94f), Mathf.Lerp(0.62f, 0f, snapT / snapDur));
            yield return null;
        }
        SetFadeColor(Color.black, 0f);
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
        // Warm, oversaturated sunlit morning with calm blue water for Ending 2's psychological denial
        BlackwaterAtmospherePresets.AtmosphereState sunny = BlackwaterAtmospherePresets.CreatePeacefulDawn();
        sunny.sunLightIntensity = 1.62f;
        sunny.sunLightColor = new Color(1.0f, 0.96f, 0.85f);
        sunny.skyExposure = 1.24f;
        sunny.fogDensity = 0.0038f;
        sunny.vignetteStrength = 0.08f;
        sunny.saturation = 1.22f;
        ApplyBlackwaterAtmosphereState(sunny);
    }

    private void ApplyHorrorFlickerAtmosphere()
    {
        // Cold, desaturated wet darkness — rotting pier planks and pitch-black water around his feet
        BlackwaterAtmospherePresets.AtmosphereState horror = BlackwaterAtmospherePresets.CreateMoonlitNight();
        horror.fogDensity = 0.048f;
        horror.fogColor = new Color(0.025f, 0.030f, 0.038f);
        horror.fogSunColor = new Color(0.06f, 0.07f, 0.09f);
        horror.ambientSky = new Color(0.05f, 0.06f, 0.075f);
        horror.ambientEquator = new Color(0.035f, 0.040f, 0.048f);
        horror.ambientGround = new Color(0.015f, 0.018f, 0.022f);
        horror.sunLightIntensity = 0.12f;
        horror.sunLightColor = new Color(0.42f, 0.48f, 0.56f);
        horror.skyZenith = new Color(0.015f, 0.018f, 0.024f);
        horror.skyMid = new Color(0.028f, 0.032f, 0.040f);
        horror.skyHorizon = new Color(0.055f, 0.062f, 0.075f);
        horror.skyHorizonGlow = new Color(0.08f, 0.09f, 0.11f);
        horror.skyExposure = 0.28f;
        horror.waterDeep = new Color(0.004f, 0.005f, 0.008f);
        horror.waterShallow = new Color(0.012f, 0.014f, 0.018f);
        horror.vignetteStrength = 0.72f;
        horror.saturation = 0.24f;
        ApplyBlackwaterAtmosphereState(horror);
    }

    private void ApplyConsumedDawnAtmosphere()
    {
        // Cold, misty blue-grey dawn over black water with faint golden horizon shimmer
        BlackwaterAtmospherePresets.AtmosphereState dawn = BlackwaterAtmospherePresets.CreateMoonlitNight();
        dawn.fogDensity = 0.024f;
        dawn.fogColor = new Color(0.16f, 0.20f, 0.27f);
        dawn.ambientSky = new Color(0.22f, 0.27f, 0.35f);
        dawn.sunLightIntensity = 0.58f;
        dawn.sunLightColor = new Color(0.76f, 0.84f, 0.94f);
        dawn.skyHorizon = new Color(0.32f, 0.34f, 0.40f);
        dawn.skyHorizonGlow = new Color(0.68f, 0.58f, 0.42f);
        dawn.skyExposure = 0.74f;
        dawn.waterDeep = new Color(0.012f, 0.016f, 0.024f);
        dawn.waterShallow = new Color(0.032f, 0.040f, 0.052f);
        dawn.vignetteStrength = 0.32f;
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

    private void HideAllHarborNpcsAndCoolers(bool keepBoyOnPier = false)
    {
        // Hide ALL HarborNPCs (Foreman Vance, Barnaby, Rusty Pete, Sister Mara, etc.), optionally keeping BoyOnPier untouched
        HarborNPC[] allNpcs = FindObjectsByType<HarborNPC>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allNpcs.Length; i++)
        {
            HarborNPC npc = allNpcs[i];
            if (npc == null) continue;
            if (keepBoyOnPier && npc.role == HarborNPC.NPCRole.BoyOnPier) continue;
            if (npc.gameObject.activeSelf)
            {
                npc.gameObject.SetActive(false);
                if (!hiddenEnding2Npcs.Contains(npc.gameObject)) hiddenEnding2Npcs.Add(npc.gameObject);
            }
        }

        // Hide Fishmonger NPC as well so no stray background NPC stands near the pier/house
        FishmongerNPC[] mongers = FindObjectsByType<FishmongerNPC>(FindObjectsInactive.Exclude);
        for (int i = 0; i < mongers.Length; i++)
        {
            if (mongers[i] != null && mongers[i].gameObject.activeSelf)
            {
                mongers[i].gameObject.SetActive(false);
                if (!hiddenEnding2Npcs.Contains(mongers[i].gameObject)) hiddenEnding2Npcs.Add(mongers[i].gameObject);
            }
        }

        // Hide ALL Fish Cooler instances so he never carries or leaves a floating cooler during Ending 2 / Ending 3
        FishBoxChest[] coolers = FindObjectsByType<FishBoxChest>(FindObjectsInactive.Exclude);
        for (int i = 0; i < coolers.Length; i++)
        {
            if (coolers[i] != null)
            {
                if (coolers[i].IsCarriedByPlayer) coolers[i].PlaceOnDefaultTable();
                if (coolers[i].gameObject.activeSelf)
                {
                    coolers[i].gameObject.SetActive(false);
                    if (!hiddenEndingCoolers.Contains(coolers[i].gameObject)) hiddenEndingCoolers.Add(coolers[i].gameObject);
                }
            }
        }
    }

    private Transform FindOrStageOriginalBoyOnPier()
    {
        // Stage the actual child BoyOnPier model alone on the pier wearing his weathered yellow raincoat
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
                ApplyYellowRaincoatToBoy(cachedBoyTf);

                // Face him naturally toward the empty boat / dark water beside the pier
                Vector3 lookDir = new Vector3(4.35f, cachedBoyTf.position.y, 14.0f) - cachedBoyTf.position;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.01f)
                {
                    cachedBoyTf.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                }
                return cachedBoyTf;
            }
        }

        // Fallback: spawn the BoyOnPier child model if not currently in scene
        GameObject boyObj = BlackwaterNpcFactory.SpawnNpc(
            HarborNPC.NPCRole.BoyOnPier,
            HarborPathwayBuilder.BoyOnPierPos,
            Quaternion.Euler(0f, 65f, 0f));
        if (boyObj != null)
        {
            ApplyYellowRaincoatToBoy(boyObj.transform);
            spawnedObjects.Add(boyObj);
            return boyObj.transform;
        }
        return null;
    }

    private static void ApplyYellowRaincoatToBoy(Transform boyTf)
    {
        if (boyTf == null) return;
        Texture2D yellowTex = Resources.Load<Texture2D>("Deadweight/Characters/BoyOnPier_YellowRaincoat");
        if (yellowTex == null) return;
        foreach (Renderer r in boyTf.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))) continue;
            Material[] mats = r.materials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null) continue;
                if (mats[m].HasProperty("_BaseMap")) mats[m].SetTexture("_BaseMap", yellowTex);
                if (mats[m].HasProperty("_MainTex")) mats[m].SetTexture("_MainTex", yellowTex);
                if (mats[m].HasProperty("_BaseColor")) mats[m].SetColor("_BaseColor", Color.white);
                if (mats[m].HasProperty("_Color")) mats[m].SetColor("_Color", Color.white);
            }
        }
    }

    private static void AttachNormalizedToBone(GameObject prop, Transform bone, Vector3 worldMetersOffset, Quaternion localRot, Vector3 worldMetersScale)
    {
        if (prop == null || bone == null) return;
        Vector3 lossy = bone.lossyScale;
        float invX = Mathf.Abs(lossy.x) > 0.0001f ? 1f / Mathf.Abs(lossy.x) : 1f;
        float invY = Mathf.Abs(lossy.y) > 0.0001f ? 1f / Mathf.Abs(lossy.y) : 1f;
        float invZ = Mathf.Abs(lossy.z) > 0.0001f ? 1f / Mathf.Abs(lossy.z) : 1f;

        prop.transform.SetParent(bone, false);
        prop.transform.localPosition = new Vector3(worldMetersOffset.x * invX, worldMetersOffset.y * invY, worldMetersOffset.z * invZ);
        prop.transform.localRotation = localRot;
        prop.transform.localScale = new Vector3(worldMetersScale.x * invX, worldMetersScale.y * invY, worldMetersScale.z * invZ);
    }

    private void BuildDawnWaterRipples(Vector3 waterCenter)
    {
        dawnRippleLines.Clear();
        dawnRippleOrigin = waterCenter;

        GameObject root = new GameObject("Epilogue_GoldenDawnWaterRipples");
        root.transform.position = waterCenter;
        spawnedObjects.Add(root);

        Shader unlit = Shader.Find("Sprites/Default")
            ?? Shader.Find("Universal Render Pipeline/Unlit");

        for (int i = 0; i < 3; i++)
        {
            GameObject ringObj = new GameObject($"DawnRippleRing_{i}");
            ringObj.transform.SetParent(root.transform, false);
            LineRenderer lr = ringObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = 40;
            lr.startWidth = 0.032f;
            lr.endWidth = 0.032f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (unlit != null)
            {
                lr.material = new Material(unlit);
            }
            Color c = new Color(0.92f, 0.80f, 0.56f, 0.30f);
            lr.startColor = c;
            lr.endColor = c;
            dawnRippleLines.Add(lr);
        }
    }

    private void AttachBoyWaveArm(Transform boyTf, bool startWavingImmediately = true)
    {
        if (boyTf == null) return;
        boyWaveActorRoot = boyTf;
        boyWaveStartTime = Time.unscaledTime;
        boyWaveActive = startWavingImmediately;

        // Wire the Child's real 3D humanoid head, neck, left arm (relaxed) & right arm (gentle wave)
        Animator[] anims = boyTf.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < anims.Length; i++)
        {
            Animator a = anims[i];
            if (a != null && a.isHuman)
            {
                boyWaveNeck = a.GetBoneTransform(HumanBodyBones.Neck);
                boyWaveHead = a.GetBoneTransform(HumanBodyBones.Head);
                boyWaveLeftUpperArm = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                boyWaveLeftLowerArm = a.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                boyWaveLeftHand = a.GetBoneTransform(HumanBodyBones.LeftHand);
                boyWaveRightUpperArm = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
                boyWaveRightLowerArm = a.GetBoneTransform(HumanBodyBones.RightLowerArm);
                boyWaveRightHand = a.GetBoneTransform(HumanBodyBones.RightHand);
                if (boyWaveRightUpperArm != null && boyWaveRightLowerArm != null && boyWaveRightHand != null)
                {
                    return;
                }
            }
        }

        // Secondary lookup by Mixamo bone name if humanoid avatar isn't exposed on the Animator
        boyWaveNeck = FindChildTransformRecursive(boyTf, "mixamorig:Neck");
        boyWaveHead = FindChildTransformRecursive(boyTf, "mixamorig:Head");
        boyWaveLeftUpperArm = FindChildTransformRecursive(boyTf, "mixamorig:LeftArm");
        boyWaveLeftLowerArm = FindChildTransformRecursive(boyTf, "mixamorig:LeftForeArm");
        boyWaveLeftHand = FindChildTransformRecursive(boyTf, "mixamorig:LeftHand");
        boyWaveRightUpperArm = FindChildTransformRecursive(boyTf, "mixamorig:RightArm");
        boyWaveRightLowerArm = FindChildTransformRecursive(boyTf, "mixamorig:RightForeArm");
        boyWaveRightHand = FindChildTransformRecursive(boyTf, "mixamorig:RightHand");
    }

    private void ClearBoyRealArmWave()
    {
        boyWaveActorRoot = null;
        boyWaveNeck = null;
        boyWaveHead = null;
        boyWaveLeftUpperArm = null;
        boyWaveLeftLowerArm = null;
        boyWaveLeftHand = null;
        boyWaveRightUpperArm = null;
        boyWaveRightLowerArm = null;
        boyWaveRightHand = null;
        boyWaveActive = false;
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

        // Clear ALL lingering shadow enemies AND ALL Boss instances (even dying/unregistered ones!) so NO glowing red boss ever remains on the dock!
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
        if (spawner != null) spawner.ClearAllEnemies();
        BossEnemy[] allBosses = FindObjectsByType<BossEnemy>(FindObjectsInactive.Include);
        for (int i = 0; i < allBosses.Length; i++)
        {
            if (allBosses[i] != null) Destroy(allBosses[i].gameObject);
        }
        BossEnemy.ActiveBosses.Clear();
        ShadowEnemy[] allShadows = FindObjectsByType<ShadowEnemy>(FindObjectsInactive.Include);
        for (int i = 0; i < allShadows.Length; i++)
        {
            if (allShadows[i] != null) Destroy(allShadows[i].gameObject);
        }
        EnemyHorrorMotionOverlay.ClearAllActiveBursts();
        GameObject strayMorningFade = GameObject.Find("BossEnding2MorningFadeCanvas");
        if (strayMorningFade != null) Destroy(strayMorningFade);
        GameObject strayUnderwaterVeil = GameObject.Find("ConsumedUnderwaterVeilCanvas");
        if (strayUnderwaterVeil != null) Destroy(strayUnderwaterVeil);
        Shader.SetGlobalVector("_BlackwaterBloodPool", Vector4.zero);
        Shader.SetGlobalFloat("_BlackwaterWaveCalm", 0f);
        InsanityManager.Instance?.ClearCinematicAtmosphereOverride();
        DeadweightHUD.Instance?.HideBossBar();
        DeadweightHUD.Instance?.HidePrompt();
        ObjectiveDirectionalIndicator.HideAllImmediate();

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

        for (int i = 0; i < hiddenEndingCoolers.Count; i++)
        {
            if (hiddenEndingCoolers[i] != null) hiddenEndingCoolers[i].SetActive(true);
        }
        hiddenEndingCoolers.Clear();

        fishermanPoseMode = FishermanEnding2PoseMode.None;
        playerStandingOnEnding2Boat = false;
        StopBoatEngineHumSfx();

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
        Material pillMat = MakeLitMat(new Color(0.98f, 0.98f, 0.96f), 0.55f, 0f, new Color(0.14f, 0.14f, 0.12f));

        CreatePropPart("Bottle", PrimitiveType.Cylinder, root.transform, Vector3.zero, new Vector3(0.068f, 0.082f, 0.068f), Quaternion.identity, amberMat);
        CreatePropPart("Label", PrimitiveType.Cylinder, root.transform, Vector3.zero, new Vector3(0.071f, 0.040f, 0.071f), Quaternion.identity, labelMat);
        CreatePropPart("Cap", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.086f, 0f), new Vector3(0.060f, 0.020f, 0.060f), Quaternion.identity, capMat);
        CreatePropPart("CrossH", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.037f), new Vector3(0.028f, 0.009f, 0.004f), Quaternion.identity, crossMat);
        CreatePropPart("CrossV", PrimitiveType.Cube, root.transform, new Vector3(0f, 0f, 0.037f), new Vector3(0.009f, 0.028f, 0.004f), Quaternion.identity, crossMat);
        // Small white Sanity Pill clearly visible pinched at the fingertips above the bottle
        CreatePropPart("SanityPill", PrimitiveType.Capsule, root.transform, new Vector3(0.028f, 0.115f, 0.015f), new Vector3(0.018f, 0.016f, 0.018f), Quaternion.Euler(45f, 20f, 0f), pillMat);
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
            // Cancel out FBX Mixamo/Blender bone lossyScale (often 100x!) so handheld props stay strictly true-to-life size
            AttachNormalizedToBone(prop, handBone, boneOffset, Quaternion.Euler(22f, 0f, -15f), Vector3.one * scale);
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
        DeadweightVfxManager.Instance?.SetEnding3RollingDawnMist(false, Vector3.zero);
        flickeringLights.Clear();
        flickeringBaseIntensities.Clear();
        dawnRippleLines.Clear();
        bouquetInstance = null;
        boyWaveArmPivot = null;
        ClearBoyRealArmWave();
        fishermanPoseMode = FishermanEnding2PoseMode.None;
        playerStandingOnEnding2Boat = false;
        boatGentleBobActive = false;
        activeDriftingBoat = null;
        StopBoatEngineHumSfx();

        for (int i = 0; i < spawnedObjects.Count; i++)
        {
            if (spawnedObjects[i] != null) Destroy(spawnedObjects[i]);
        }
        spawnedObjects.Clear();
    }

    // =============================================================================
    // SYNTHESIZED CUTSCENE AUDIO (HEARTBEAT THUD, BOAT ENGINE HUM, DOCK BUMP)
    // =============================================================================

    private AudioSource EnsureCutsceneSfxSource()
    {
        if (cutsceneSfxSource == null)
        {
            cutsceneSfxSource = gameObject.AddComponent<AudioSource>();
            cutsceneSfxSource.spatialBlend = 0f;
            cutsceneSfxSource.playOnAwake = false;
        }
        return cutsceneSfxSource;
    }

    private void PlayHeartbeatThudSfx()
    {
        const int sr = 22050;
        int samples = Mathf.RoundToInt(sr * 0.72f);
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sr;
            // Double lub-dub sub-bass thump + dark shockwave transient
            float beat1 = Mathf.Exp(-t * 14f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 38f, Mathf.Clamp01(t * 4f)) * t);
            float t2 = Mathf.Max(0f, t - 0.24f);
            float beat2 = t >= 0.24f ? Mathf.Exp(-t2 * 16f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(82f, 34f, Mathf.Clamp01(t2 * 4f)) * t2) * 0.85f : 0f;
            data[i] = Mathf.Clamp((beat1 + beat2) * 0.92f, -0.98f, 0.98f);
        }
        AudioClip clip = AudioClip.Create("Ending2_HeartbeatThud", samples, 1, sr, false);
        clip.SetData(data, 0);
        EnsureCutsceneSfxSource().PlayOneShot(clip, 0.95f);
    }

    private void PlayWoodDockBumpSfx()
    {
        if (DeadweightAudioManager.Instance != null)
        {
            // Beat 2: Dull, hollow wooden hull thud + piling groan as the empty boat bumps the wooden pier pilings
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.Ending3PierThud, 0.78f, 0.03f, 0.04f);
            return;
        }
        const int sr = 22050;
        int samples = Mathf.RoundToInt(sr * 0.55f);
        float[] data = new float[samples];
        System.Random rng = new System.Random(42);
        float lp = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 9.5f);
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(115f, 52f, Mathf.Clamp01(t * 5f)) * t);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += 0.08f * (noise - lp);
            data[i] = Mathf.Clamp((thud * 0.55f + lp * 0.45f) * env * 0.78f, -0.95f, 0.95f);
        }
        AudioClip clip = AudioClip.Create("Ending3_WoodDockBump", samples, 1, sr, false);
        clip.SetData(data, 0);
        EnsureCutsceneSfxSource().PlayOneShot(clip, 0.75f);
    }

    private void StartBoatEngineHumSfx()
    {
        if (boatEngineLoopSource != null && boatEngineLoopSource.isPlaying) return;
        if (boatEngineLoopSource == null)
        {
            boatEngineLoopSource = gameObject.AddComponent<AudioSource>();
            boatEngineLoopSource.spatialBlend = 0f;
            boatEngineLoopSource.loop = true;
            boatEngineLoopSource.playOnAwake = false;
        }

        const int sr = 22050;
        int samples = sr * 2;
        float[] data = new float[samples];
        System.Random rng = new System.Random(77);
        float lp = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sr;
            // Warm fishing-boat diesel idle chug (harmonic low fundamental + soft chug modulation)
            float chug = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * 6.5f * t);
            float rumble = Mathf.Sin(2f * Mathf.PI * 46f * t) * 0.55f
                         + Mathf.Sin(2f * Mathf.PI * 92f * t) * 0.28f
                         + Mathf.Sin(2f * Mathf.PI * 138f * t) * 0.12f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += 0.05f * (noise - lp);
            data[i] = Mathf.Clamp((rumble * chug + lp * 0.22f) * 0.45f, -0.8f, 0.8f);
        }
        AudioClip clip = AudioClip.Create("Ending2_BoatEngineIdleHum", samples, 1, sr, false);
        clip.SetData(data, 0);
        boatEngineLoopSource.clip = clip;
        float sfxBus = DeadweightAudioManager.Instance != null ? DeadweightAudioManager.Instance.EffectiveSfxBus : 1f;
        boatEngineLoopSource.volume = 0.28f * sfxBus;
        boatEngineLoopSource.Play();
    }

    private void StopBoatEngineHumSfx()
    {
        if (boatEngineLoopSource != null && boatEngineLoopSource.isPlaying)
        {
            boatEngineLoopSource.Stop();
        }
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
                "Inside the basement were never bodies—only your wife's coat, your child's toys, and framed memories you couldn't bear to lose.\n\n" +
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
            checkpointButton.onClick.AddListener(() =>
            {
                DeadweightAudioManager.Instance?.ClearMusicOverride(0.8f);
                GameFlowManager.Instance?.LoadDay3Checkpoint();
            });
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
                DeadweightAudioManager.Instance?.ClearMusicOverride(0.8f);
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

        // Screen-space horizontal screen-tear & RGB chromatic split glitch overlay for Ending 2 flickers
        glitchOverlayRoot = new GameObject("Ending2GlitchTearOverlay", typeof(RectTransform));
        glitchOverlayRoot.transform.SetParent(canvasRoot.transform, false);
        RectTransform glitchRt = glitchOverlayRoot.GetComponent<RectTransform>();
        glitchRt.anchorMin = Vector2.zero;
        glitchRt.anchorMax = Vector2.one;
        glitchRt.offsetMin = Vector2.zero;
        glitchRt.offsetMax = Vector2.zero;

        const int tearCount = 10;
        glitchTearBars = new RectTransform[tearCount];
        glitchTearImages = new Image[tearCount];
        for (int i = 0; i < tearCount; i++)
        {
            GameObject barObj = new GameObject($"GlitchTearBar_{i}", typeof(RectTransform), typeof(Image));
            barObj.transform.SetParent(glitchOverlayRoot.transform, false);
            RectTransform rt = barObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.1f * i);
            rt.anchorMax = new Vector2(1f, 0.1f * i + 0.03f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = barObj.GetComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false;
            glitchTearBars[i] = rt;
            glitchTearImages[i] = img;
        }
        glitchOverlayRoot.SetActive(false);

        canvasRoot.SetActive(false);
    }

    private void UpdateGlitchTearOverlay(float intensity, bool redTint)
    {
        if (glitchOverlayRoot == null || glitchTearBars == null || glitchTearImages == null) return;
        if (intensity <= 0.01f)
        {
            ClearGlitchTearOverlay();
            return;
        }
        if (!glitchOverlayRoot.activeSelf) glitchOverlayRoot.SetActive(true);

        for (int i = 0; i < glitchTearBars.Length; i++)
        {
            RectTransform rt = glitchTearBars[i];
            Image img = glitchTearImages[i];
            if (rt == null || img == null) continue;

            float yCenter = Random.Range(0.05f, 0.95f);
            float h = (i % 3 == 0) ? Random.Range(0.018f, 0.068f) : Random.Range(0.004f, 0.018f);
            float xShift = Random.Range(-0.18f, 0.18f);
            rt.anchorMin = new Vector2(Mathf.Clamp01(xShift), Mathf.Clamp01(yCenter - h * 0.5f));
            rt.anchorMax = new Vector2(Mathf.Clamp01(1f + xShift), Mathf.Clamp01(yCenter + h * 0.5f));
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            // Alternating razor-sharp dark static rips, red chromatic ghost slices, cyan chromatic split slices, and faint white scan tears
            Color c;
            int mode = i % 4;
            if (mode == 0) c = new Color(0.02f, 0.02f, 0.03f, Random.Range(0.50f, 0.84f) * intensity);
            else if (mode == 1) c = new Color(0.95f, 0.10f, 0.14f, Random.Range(0.26f, 0.52f) * intensity);
            else if (mode == 2) c = redTint
                ? new Color(0.75f, 0.06f, 0.08f, Random.Range(0.24f, 0.48f) * intensity)
                : new Color(0.10f, 0.88f, 0.96f, Random.Range(0.22f, 0.44f) * intensity);
            else c = new Color(0.88f, 0.92f, 0.96f, Random.Range(0.14f, 0.30f) * intensity);

            img.color = c;
        }
    }

    private void ClearGlitchTearOverlay()
    {
        if (glitchOverlayRoot != null && glitchOverlayRoot.activeSelf)
        {
            glitchOverlayRoot.SetActive(false);
        }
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
