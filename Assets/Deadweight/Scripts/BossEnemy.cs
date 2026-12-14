using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Full 3-Act horror Boss Fight ("THE DROWNING ECHO") powered by the real 3D ORIG CHAR BossMonster rig
/// and Boss_Monster.controller Humanoid animations, with automatic Story / Standard / Nightmare scaling:
/// - Story: 2 Acts (accessible health & speed, no fake-out resurrection)
/// - Standard: 3 Acts (tough health built to challenge fully upgraded rifles, fast pursuit, fake-out defeat
///   at the end of Act II followed by a shocking Act III health regeneration & terrifying rage awakening!)
/// - Nightmare: 3 Acts (brutal health, full 100% Act III regeneration, relentless speed & double-lunge combos)
/// </summary>
public class BossEnemy : MonoBehaviour, IDamageable
{
    public static readonly List<BossEnemy> ActiveBosses = new List<BossEnemy>();
    public static bool IsAnyBossDying { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBossStatics()
    {
        ActiveBosses.Clear();
        ActiveIndoorHazards.Clear();
        IsAnyBossDying = false;
        Shader.SetGlobalFloat("_BlackwaterWaveCalm", 0f);
        Shader.SetGlobalVector("_BlackwaterBloodPool", Vector4.zero);
        BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
    }
    private static AudioClip cachedBreachRoarClip;
    private static AudioClip cachedHeavySmashClip;
    private static AudioClip cachedSlashClip;
    private static AudioClip cachedDeathClip;

    [Header("Boss Identity & 3-Act Titles")]
    public string act1DisplayName = "THE DROWNING ECHO  —  ACT I";
    public string act2DisplayName = "THE DROWNING ECHO  —  ACT II: UNLEASHED";
    public string act3DisplayName = "THE DROWNING ECHO  —  ACT III: RESURRECTED";
    public string bossDisplayName = "THE DROWNING ECHO";
    public string phase2DisplayName = "THE DROWNING ECHO — HIS WIFE";

    [Header("Standard Baseline Stats (Auto-scaled by Difficulty)")]
    public float maxHealth = 2200f;
    public float act3RegenHealth = 1600f;
    public float moveSpeed = 5.4f;
    public float act2SpeedMultiplier = 1.24f;
    public float act3SpeedMultiplier = 1.38f;
    public float rotationSpeed = 11.0f;
    public float attackRange = 2.65f;
    public float boatAttackRange = 4.25f;
    public float attackDamage = 14f;
    public float act3AttackDamage = 18f;
    public float attackCooldown = 1.65f;
    public float act2AttackCooldown = 1.35f;
    public float act3AttackCooldown = 1.15f;

    [Header("Progressive Scale (Acts I -> II -> III)")]
    public float act1Scale = 1.5f;
    public float act2Scale = 2.0f;
    public float act3Scale = 2.5f;

    [Header("Over-Water Lunge & Heavy Smash")]
    public float lungeInterval = 4.6f;
    public float act2LungeInterval = 3.3f;
    public float act3LungeInterval = 2.45f;
    public float lungeSpeed = 16.5f;
    public float lungeDuration = 0.50f;
    public float lungeArcHeight = 1.85f;
    public float lungeTelegraphDuration = 0.36f;
    public float waterGlideSubmergeOffset = 0.0f;
    public LayerMask groundMask = ~0;

    [Header("Optional References")]
    public Animator animator;
    public AudioSource audioSource;
    public AudioClip hitClip;
    public AudioClip attackClip;
    public AudioClip phase2RoarClip;

    private float currentHealth;
    private float currentActMaxHealth;
    private int currentAct = 1; // 1, 2, or 3
    private bool hasAct3Resurrection = true;
    private bool allowDoubleLungeInAct3;
    private bool isPhase2;
    private bool isDefeated;
    private bool isLunging;
    private bool isBreachingIntro;
    private bool isTransitioningAct;
    private bool bossBarShown;
    private bool cameraLockedByBreach;
    private int attacksPerformedCount;

    private Transform targetPlayer;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private float nextLungeTime;
    private float nextPainShriekTime;
    private Renderer[] cachedRenderers;
    private Color[] baseColors;
    private EnemyHorrorMotionOverlay horrorOverlay;

    // Visual aura & optional Truth-Cutscene wife-form reveal
    private bool hasCustomCharacterModel;
    private GameObject phase1GhostFormRoot;
    private GameObject phase2WifeFaceRoot;
    private GameObject cutsceneWifeModel;
    private GameObject bossMonsterModel;
    private Light bossFaceLight;
    private Color currentTintColor = new Color(0.84f, 0.93f, 1.0f, 1f);
    private Color currentEmissionColor = new Color(0.08f, 0.16f, 0.24f);
    private Color currentLightColor = new Color(0.54f, 0.80f, 1.0f);
    private float currentLightIntensity = 2.6f;

    // 2.39:1 Cinematic Letterbox Overlay for Boss Transitions & Seamless Ending 1 Handoff
    private GameObject bossLetterboxRoot;
    private GameObject activeEnding2FadeCanvas;
    private GameObject activeEnding2SeaMistVfx;
    private RectTransform bossLetterboxTop;
    private RectTransform bossLetterboxBottom;
    private float bossLetterboxProgress;
    private bool handoffLetterboxToEnding1;
    private static readonly int PropGlobalBloodPool = Shader.PropertyToID("_BlackwaterBloodPool");

    // Animated water wake / breach splash ripple rings
    private LineRenderer wakeRippleRing;
    private Material wakeRippleMaterial;
    private float wakeRippleTimer;
    private float wakeRippleDuration = 1.0f;
    private float wakeRippleMaxRadius = 2.4f;
    private Color wakeRippleColor = new Color(0.90f, 0.18f, 0.20f, 0.82f);

    private enum WraithPoseMode
    {
        Locomotion,
        BreachEmerge,
        Act2Stagger,
        Act2Shriek,
        FakeDeathFloat,
        ResurrectLevitate,
        AttackProjectileCast,
        AttackWaveSweep,
        SummonCabinBreach,
        PursuitDash,
        RevelationRelax
    }

    private float currentBossScale = 1.5f;
    private WraithPoseMode wraithPoseMode = WraithPoseMode.Locomotion;
    private float wraithPoseProgress;
    private float wraithPoseBlend;
    private Vector3 summonGestureTargetDir = Vector3.forward;
    private bool isPerformingTelegraphedAttack;
    private float orbitDirectionSign = 1f;
    private float nextOrbitFlipTime;
    private Vector3 lastFrameWorldPos;
    private Vector3 smoothedMoveVelocity;
    private float smoothedBankDeg;
    private float smoothedSurgePitchDeg;
    private float wraithLegCyclePhase;
    private float smoothedLandWalkBlend;
    private ThirdPersonOrbitCamBasic cachedOrbitCam;
    private readonly List<Bounds> cachedBuildingObstacleBounds = new List<Bounds>();
    private bool hasCachedBuildingObstacles;

    // Anti-House-Hiding ("Cabin Siege") state: when player camps inside Cabin_House,
    // the giant Boss stalks the porch/doorway (never clipping walls), blows open the front door,
    // erupts telegraphed spectral floor sigils inside the cabin, and summons door-breaching Shadows!
    public static readonly List<Vector3> ActiveIndoorHazards = new List<Vector3>();
    private bool isPlayerHidingInCabin;
    private float playerCabinHideDuration;
    private float nextCabinFloorSurgeTime;
    private float nextCabinShadowSummonTime;
    private float nextCabinWarningTime;
    private bool slammedCabinDoorThisSiege;
    private Vector3 cachedCabinCenterWorld;
    private Vector3 cachedCabinHalfExtents;
    private bool hasCachedCabinBounds;

    public bool IsDefeated => isDefeated;
    public bool IsBreachingIntro => isBreachingIntro || isTransitioningAct;
    public bool IsPhase2 => isPhase2;
    public int CurrentAct => currentAct;
    public bool HasAct3Resurrection => hasAct3Resurrection;
    public float CurrentScale => currentBossScale;
    public bool IsSiegingCabin => isPlayerHidingInCabin;
    public GameObject BossMonsterModel => bossMonsterModel;
    public GameObject CutsceneWifeModel => cutsceneWifeModel;
    public Light BossFaceLight => bossFaceLight;
    public bool HasSeamlessEndingHandoff => handoffLetterboxToEnding1;

    public Vector3 GetCenterMassWorldPoint()
    {
        return transform.position + Vector3.up * (1.10f * Mathf.Max(0.8f, currentBossScale));
    }

    public Vector3 GetHeadWorldPoint()
    {
        return transform.position + Vector3.up * (1.66f * Mathf.Max(0.8f, currentBossScale));
    }

    public void SetScaleForCutscene(float scale)
    {
        ApplyBossScale(scale);
    }

    /// <summary>
    /// Immediately clears all combat/monstrous triggers and smoothly relaxes the boss's posture
    /// into a calm upright human stance (arms lowered naturally at sides) for "THE REVELATION".
    /// </summary>
    public void BeginRevelationRelaxation()
    {
        isLunging = false;
        isPerformingTelegraphedAttack = false;
        ResetCombatCameraZoom();
        horrorOverlay?.SetSuppressMotion(true);

        SetAnimatorBool("IsDead", false);
        SetAnimatorBool("IsLunging", false);
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 0f);
        ClearAllAnimatorTriggers();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.CrossFadeInFixedTime("Idle", 0.25f, 0);
        }

        wraithPoseMode = WraithPoseMode.RevelationRelax;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 1f;
    }

    void OnEnable()
    {
        if (!ActiveBosses.Contains(this)) ActiveBosses.Add(this);
    }

    void OnDisable()
    {
        ActiveBosses.Remove(this);
        ResetCombatCameraZoom();
        if (cameraLockedByBreach)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
            cameraLockedByBreach = false;
        }
        if (Time.timeScale < 0.99f && !BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            Time.timeScale = 1f;
        }
    }

    void OnDestroy()
    {
        ActiveBosses.Remove(this);
        ResetCombatCameraZoom();
        if (ActiveBosses.Count == 0)
        {
            IsAnyBossDying = false;
            DeadweightHUD.Instance?.HideBossBar();
            Shader.SetGlobalVector(PropGlobalBloodPool, Vector4.zero);
        }
        if (cameraLockedByBreach)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
            cameraLockedByBreach = false;
        }
        if (bossLetterboxRoot != null) Destroy(bossLetterboxRoot);
        if (activeEnding2FadeCanvas != null) Destroy(activeEnding2FadeCanvas);
        if (activeEnding2SeaMistVfx != null) Destroy(activeEnding2SeaMistVfx);
        if (wakeRippleRing != null) Destroy(wakeRippleRing.gameObject);
        if (wakeRippleMaterial != null) Destroy(wakeRippleMaterial);
    }

    void Awake()
    {
        ApplyDifficultyProfile(DeadweightMenuLobby.ActiveDifficulty);
        currentAct = 1;
        currentActMaxHealth = maxHealth;
        currentHealth = maxHealth;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        horrorOverlay = GetComponent<EnemyHorrorMotionOverlay>();
        if (horrorOverlay == null) horrorOverlay = gameObject.AddComponent<EnemyHorrorMotionOverlay>();
        horrorOverlay.isBossEntity = true;
        // Clamp horror overlay head twitch to keep joint rotations tasteful & non-distorted
        horrorOverlay.maxTwitchAngleDeg = 10f;

        // Ensure center-mass rifle hit capsule scales cleanly with the giant boss mesh
        CapsuleCollider rootCap = GetComponent<CapsuleCollider>();
        if (rootCap != null)
        {
            rootCap.center = new Vector3(0f, 1.04f, 0f);
            rootCap.radius = 0.58f;
            rootCap.height = 2.04f;
        }

        BuildAppearanceRig();
        ApplyBossScale(act1Scale);
        RefreshCachedRenderers();
        CreateWakeRippleRing();
        lastFrameWorldPos = transform.position;
        nextOrbitFlipTime = Time.time + 7.5f;
    }

    private void ApplyBossScale(float scale)
    {
        currentBossScale = Mathf.Clamp(scale, 0.5f, 8.0f);
        transform.localScale = Vector3.one * currentBossScale;
        if (bossFaceLight != null)
        {
            bossFaceLight.range = 6.5f + currentBossScale * 3.2f;
        }
    }

    private void UpdateCombatCameraZoom()
    {
        if (cachedOrbitCam == null)
        {
            Camera cam = Camera.main;
            if (cam != null) cachedOrbitCam = cam.GetComponent<ThirdPersonOrbitCamBasic>();
        }
        if (cachedOrbitCam == null) return;

        // Subtle combat camera zoom-out matching her refined 1.5x -> 2.0x -> 2.5x scale
        float scaleT = Mathf.InverseLerp(act1Scale, act3Scale, currentBossScale);
        float extraBack = Mathf.Lerp(0.55f, 1.85f, scaleT);
        float extraHeight = Mathf.Lerp(0.18f, 0.52f, scaleT);
        float extraFov = Mathf.Lerp(2.0f, 6.5f, scaleT);
        float extraPitch = Mathf.Lerp(8f, 16f, scaleT);
        cachedOrbitCam.SetBossCombatZoomOut(extraBack, extraHeight, extraFov, extraPitch);
    }

    private void ResetCombatCameraZoom()
    {
        if (cachedOrbitCam == null)
        {
            Camera cam = Camera.main;
            if (cam != null) cachedOrbitCam = cam.GetComponent<ThirdPersonOrbitCamBasic>();
        }
        if (cachedOrbitCam != null)
        {
            cachedOrbitCam.ResetBossCombatZoomOut();
        }
    }

    /// <summary>
    /// Automatically tunes Boss health, speed, attack tempo, lunges, and 3-Act Resurrection
    /// based on the active lobby difficulty tier (Standard is the 3-Act baseline).
    /// </summary>
    public void ApplyDifficultyProfile(DeadweightMenuLobby.DifficultyTier difficulty)
    {
        switch (difficulty)
        {
            case DeadweightMenuLobby.DifficultyTier.Story:
                // Accessible 2-Act narrative encounter (no fake-out health regeneration)
                hasAct3Resurrection = false;
                allowDoubleLungeInAct3 = false;
                maxHealth = 1400f;
                act3RegenHealth = 0f;
                moveSpeed = 4.4f;
                act2SpeedMultiplier = 1.18f;
                act3SpeedMultiplier = 1.25f;
                attackDamage = 10f;
                act3AttackDamage = 13f;
                attackCooldown = 1.85f;
                act2AttackCooldown = 1.55f;
                act3AttackCooldown = 1.35f;
                lungeInterval = 5.6f;
                act2LungeInterval = 4.4f;
                act3LungeInterval = 3.8f;
                lungeSpeed = 13.0f;
                lungeTelegraphDuration = 0.48f;
                break;

            case DeadweightMenuLobby.DifficultyTier.Nightmare:
                // Brutal 3-Act Nightmare: high HP, Act III resurrection, high speed & double-lunges
                hasAct3Resurrection = true;
                allowDoubleLungeInAct3 = true;
                maxHealth = 3600f;
                act3RegenHealth = 2800f;
                moveSpeed = 6.4f;
                act2SpeedMultiplier = 1.32f;
                act3SpeedMultiplier = 1.48f;
                attackDamage = 22f;
                act3AttackDamage = 28f;
                attackCooldown = 1.25f;
                act2AttackCooldown = 1.02f;
                act3AttackCooldown = 0.88f;
                lungeInterval = 3.8f;
                act2LungeInterval = 2.85f;
                act3LungeInterval = 2.20f;
                lungeSpeed = 18.0f;
                lungeTelegraphDuration = 0.30f;
                break;

            default:
                // Standard: Balanced 3-Act climax winnable legitimately without God Mode!
                hasAct3Resurrection = true;
                allowDoubleLungeInAct3 = false;
                maxHealth = 2200f;
                act3RegenHealth = 1600f;
                moveSpeed = 5.40f;
                act2SpeedMultiplier = 1.24f;
                act3SpeedMultiplier = 1.38f;
                attackDamage = 14f;
                act3AttackDamage = 18f;
                attackCooldown = 1.65f;
                act2AttackCooldown = 1.35f;
                act3AttackCooldown = 1.15f;
                lungeInterval = 4.8f;
                act2LungeInterval = 3.60f;
                act3LungeInterval = 2.80f;
                lungeSpeed = 15.5f;
                lungeTelegraphDuration = 0.38f;
                break;
        }
    }

    private void RefreshCachedRenderers()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        baseColors = new Color[cachedRenderers.Length];
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] == null) continue;
            Material mat = cachedRenderers[i].material;
            if (mat.HasProperty("_BaseColor")) baseColors[i] = mat.GetColor("_BaseColor");
            else if (mat.HasProperty("_Color")) baseColors[i] = mat.color;
            else baseColors[i] = Color.white;
        }
    }

    void Start()
    {
        CachePlayerReferences();
        nextLungeTime = Time.time + lungeInterval * 0.72f;
        SetAnimatorInt("ActIndex", currentAct);

        if (!isBreachingIntro && !bossBarShown)
        {
            bossBarShown = true;
            ShowCurrentActBossBar();
        }
    }

    private void ShowCurrentActBossBar()
    {
        string title = currentAct switch
        {
            1 => hasAct3Resurrection ? act1DisplayName : bossDisplayName,
            2 => hasAct3Resurrection ? act2DisplayName : phase2DisplayName,
            _ => act3DisplayName
        };
        Color barCol = currentAct switch
        {
            1 => new Color(0.58f, 0.78f, 0.92f, 1f),
            2 => new Color(0.84f, 0.18f, 0.54f, 1f),
            _ => new Color(1.00f, 0.06f, 0.14f, 1f)
        };
        DeadweightHUD.Instance?.ShowBossBar(title, currentHealth, currentActMaxHealth);
        DeadweightHUD.Instance?.SetBossBarAccent(barCol, title);
    }

    private void CachePlayerReferences()
    {
        if (targetPlayer != null) return;
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            targetPlayer = player.transform;
            playerHealth = player.GetComponent<PlayerHealth>();
        }
    }

    /// <summary>
    /// Act I Breach (Intro): Letterboxed in-world camera push-in as the black water boils and swells
    /// in front of the boat, followed by the pale spectral figure rising smoothly out of the dark water
    /// with a rigged emerging animation, expanding water ripples, and drifting mist.
    /// </summary>
    public void StartWaterBreachIntro(Vector3 breachWorldPos, Transform player)
    {
        if (player != null)
        {
            targetPlayer = player;
            playerHealth = player.GetComponent<PlayerHealth>();
        }
        else
        {
            CachePlayerReferences();
        }

        isBreachingIntro = true;
        // Explicitly stop & fade out exploration piano and loud ocean waves the instant the Boss Fight starts!
        DeadweightAudioManager.Instance?.EnterBossFightMusic(1, 0.45f);
        StartCoroutine(WaterBreachIntroRoutine(breachWorldPos));
    }

    private IEnumerator WaterBreachIntroRoutine(Vector3 breachPos)
    {
        // Act I spawns at 2.5x towering human scale anchored at water surface (feet at y = waterSurfaceY)
        ApplyBossScale(act1Scale);
        float s = currentBossScale;

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);
        Vector3 surfacePos = new Vector3(breachPos.x, waveY, breachPos.z);
        Vector3 underwaterPos = new Vector3(breachPos.x, waveY - 2.30f * s, breachPos.z);

        Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - surfacePos) : Vector3.back;
        toPlayer.y = 0f;
        Quaternion facePlayerRot = toPlayer.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up)
            : Quaternion.identity;

        transform.SetPositionAndRotation(underwaterPos, facePlayerRot);
        ApplyActVisualState(act: 1);
        wraithPoseMode = WraithPoseMode.BreachEmerge;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 1f;
        horrorOverlay?.SetSuppressMotion(true);

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
        Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        float savedCamFov = cam != null ? cam.fieldOfView : 60f;

        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = true;
            BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
            cameraLockedByBreach = true;
            if (orbitCam != null) orbitCam.enabled = false;
        }

        // Compute smooth in-world camera push-in target scaled cleanly for 2.5x giant silhouette
        Vector3 fromPlayerToBreach = (surfacePos - (targetPlayer != null ? targetPlayer.position : savedCamPos));
        fromPlayerToBreach.y = 0f;
        Vector3 breachDir = fromPlayerToBreach.sqrMagnitude > 0.01f ? fromPlayerToBreach.normalized : Vector3.forward;
        Vector3 breachRight = Vector3.Cross(Vector3.up, breachDir).normalized;

        Vector3 pushCamPos = surfacePos - breachDir * (6.8f + s * 1.95f) + breachRight * (1.8f + s * 0.45f) + Vector3.up * (1.65f + s * 0.40f);
        pushCamPos = KeepCameraClearOfBoat(pushCamPos, BoatController.ActiveBoat);
        Vector3 boilLookTarget = new Vector3(breachPos.x, waveY + 0.65f, breachPos.z);

        // Create churning black-water swell mound scaled to giant breach
        GameObject swellMound = CreateBoilingWaterSwell(new Vector3(breachPos.x, waveY - 0.55f, breachPos.z));

        // ── Phase 1: Black water boils & swells in front of the boat as camera pushes in + letterbox slides in (1.15s) ──
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.04f, breachPos.z), 4.5f * s * 0.6f, 0.95f, new Color(0.70f, 0.86f, 0.98f, 0.88f), 0.14f);
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), 3.2f * s * 0.6f, 0.72f, new Color(0.10f, 0.14f, 0.20f, 0.92f), 0.18f);
        horrorOverlay?.PlaySpawnMistVfx(new Vector3(breachPos.x, waveY + 0.25f, breachPos.z), isCrimson: false);

        float boilDur = 1.15f;
        float nextBoilPulse = 0.24f;
        float t = 0f;
        while (t < boilDur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / boilDur);
            float smooth = Mathf.SmoothStep(0f, 1f, u);

            SetBossLetterboxProgress(Mathf.Clamp01(t / 0.45f));

            float liveWave = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);
            if (swellMound != null)
            {
                float swellRise = Mathf.SmoothStep(0f, 1f, u);
                float churnPulse = Mathf.Sin(t * 14f) * 0.18f;
                swellMound.transform.position = new Vector3(breachPos.x, liveWave - 0.45f + swellRise * 0.72f, breachPos.z);
                swellMound.transform.localScale = new Vector3(
                    Mathf.Lerp(1.8f, 5.4f, swellRise) + churnPulse,
                    Mathf.Lerp(0.32f, 1.25f, swellRise) + churnPulse * 0.4f,
                    Mathf.Lerp(1.8f, 5.4f, swellRise) - churnPulse);
            }

            if (t >= nextBoilPulse)
            {
                nextBoilPulse += 0.28f;
                SpawnTransientSplashRing(new Vector3(breachPos.x, liveWave + 0.05f, breachPos.z), 4.6f + u * 2.8f, 0.95f, new Color(0.76f, 0.88f, 0.98f, 0.86f), 0.14f);
                SpawnWaterSprayBurst(new Vector3(breachPos.x, liveWave + 0.06f, breachPos.z), dropletCount: 10, upwardForce: 4.5f, spreadRadius: 2.6f,
                    customColor: new Color(0.22f, 0.30f, 0.38f, 0.88f));
            }

            if (canDriveCam)
            {
                Vector3 desiredPos = Vector3.Lerp(savedCamPos, pushCamPos, smooth) + Random.insideUnitSphere * (0.03f * smooth);
                Quaternion desiredLook = Quaternion.LookRotation((boilLookTarget - desiredPos).normalized, Vector3.up);
                cam.transform.position = desiredPos;
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, desiredLook, smooth);
                cam.fieldOfView = Mathf.Lerp(savedCamFov, 48f, smooth);
            }
            yield return null;
        }

        // ── Phase 2: Towering 2.5x pale spectral apparition rises smoothly out of dark water (1.75s) ──
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 0f);
        if (HasAnimatorParameter("BreachEmerge")) SetAnimatorTrigger("BreachEmerge");
        else SetAnimatorTrigger("Roar");

        PlayBreachRoar(0.78f);
        horrorOverlay?.PlaySpawnMistVfx(new Vector3(breachPos.x, waveY + 0.35f, breachPos.z), isCrimson: false);
        SpawnMistDriftRing(new Vector3(breachPos.x, waveY + 0.35f, breachPos.z), new Color(0.70f, 0.82f, 0.92f, 0.62f), count: 24, duration: 2.1f);
        SpawnWaterSprayBurst(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), dropletCount: 18, upwardForce: 5.8f, spreadRadius: 3.2f,
            customColor: new Color(0.78f, 0.88f, 0.96f, 0.86f));

        Vector3 emergeCamEnd = surfacePos - breachDir * (6.2f + s * 2.15f) + breachRight * (1.25f + s * 0.35f) + Vector3.up * (1.85f + s * 0.50f);
        emergeCamEnd = KeepCameraClearOfBoat(emergeCamEnd, BoatController.ActiveBoat);

        float emergeDur = 1.75f;
        float nextRipple = 0.05f;
        t = 0f;
        while (t < emergeDur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / emergeDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);
            float liveWave = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);

            wraithPoseProgress = u;
            wraithPoseBlend = u < 0.80f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.80f) / 0.20f);

            // Feet grounded cleanly at y = waterSurfaceY when emergence completes
            Vector3 targetSurface = new Vector3(breachPos.x, liveWave, breachPos.z);
            transform.position = Vector3.Lerp(underwaterPos, targetSurface, ease);
            transform.rotation = facePlayerRot;

            if (swellMound != null)
            {
                float subside = 1f - Mathf.SmoothStep(0f, 1f, u);
                swellMound.transform.position = new Vector3(breachPos.x, liveWave - 0.35f + subside * 0.65f, breachPos.z);
                swellMound.transform.localScale = Vector3.Lerp(new Vector3(6.2f, 0.06f, 6.2f), new Vector3(5.4f, 1.20f, 5.4f), subside);
            }

            if (t >= nextRipple)
            {
                nextRipple += 0.34f;
                SpawnTransientSplashRing(new Vector3(breachPos.x, liveWave + 0.05f, breachPos.z), 5.6f + u * 2.6f, 1.25f, new Color(0.76f, 0.90f, 1.0f, 0.86f), 0.15f);
            }

            // Keep natural pale spectral mesh appearance across breach (zero neon color wash)
            ApplyBlendedBossAppearance(
                Color.white,
                new Color(0.03f, 0.045f, 0.06f),
                new Color(0.76f, 0.86f, 0.94f),
                Mathf.Lerp(0.6f, 1.35f, ease));

            if (canDriveCam)
            {
                Vector3 bossFocus = transform.position + Vector3.up * (Mathf.Lerp(0.95f, 1.20f, ease) * s);
                Vector3 desiredPos = ResolveClearTransitionCameraPosition(bossFocus, Vector3.Lerp(pushCamPos, emergeCamEnd, ease));
                Quaternion focusRot = Quaternion.LookRotation((bossFocus - desiredPos).normalized, Vector3.up);
                cam.transform.position = desiredPos;
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, focusRot, 1f - Mathf.Exp(-7.5f * dt));
                cam.fieldOfView = Mathf.Lerp(48f, 44f, ease);
            }
            yield return null;
        }

        if (swellMound != null) Destroy(swellMound);
        wraithPoseMode = WraithPoseMode.Locomotion;
        wraithPoseBlend = 0f;
        horrorOverlay?.SetSuppressMotion(false);

        // ── Phase 3: Show Act I Boss Bar, glide camera smoothly back behind Fisherman & retract letterbox (0.85s) ──
        BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = true;
        if (!bossBarShown)
        {
            bossBarShown = true;
            ShowCurrentActBossBar();
        }
        DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat The Drowning Echo (Swap to Rifle [3])");

        Vector3 returnCamPos = savedCamPos;
        Quaternion returnCamRot = savedCamRot;
        if (canDriveCam)
        {
            ComputeCombatReturnFraming(savedCamPos, savedCamRot, out returnCamPos, out returnCamRot);
        }

        Vector3 pullStartPos = cam != null ? cam.transform.position : returnCamPos;
        Quaternion pullStartRot = cam != null ? cam.transform.rotation : returnCamRot;
        float pullStartFov = cam != null ? cam.fieldOfView : savedCamFov;

        float pullDur = 0.85f;
        t = 0f;
        while (t < pullDur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / pullDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);

            float liveWave = BlackwaterWaterPhysics.SampleWaveHeight(surfacePos);
            transform.position = new Vector3(surfacePos.x, liveWave, surfacePos.z);

            SetBossLetterboxProgress(1f - ease);

            if (canDriveCam)
            {
                cam.transform.position = Vector3.Lerp(pullStartPos, returnCamPos, ease);
                cam.transform.rotation = Quaternion.Slerp(pullStartRot, returnCamRot, ease);
                cam.fieldOfView = Mathf.Lerp(pullStartFov, savedCamFov, ease);
            }
            yield return null;
        }

        SetBossLetterboxProgress(0f);

        if (canDriveCam)
        {
            ReleaseTransitionCameraToOrbit(cam, orbitCam, orbitWasEnabled, returnCamPos, returnCamRot, savedCamFov);
        }

        DeadweightHUD.Instance?.ShowNotification("SHE BREACHED THE BLACK WATER!\nSwap to your Rifle [3] — keep moving!", 4.2f);
        nextLungeTime = Time.time + Mathf.Min(3.5f, lungeInterval * 0.78f);
        nextAttackTime = Time.time + 0.95f;
        lastFrameWorldPos = transform.position;
        isBreachingIntro = false;
    }

    void Update()
    {
        if (isDefeated || isBreachingIntro || isTransitioningAct || EnemyKillSequence.IsPlaying || targetPlayer == null || Time.timeScale == 0f)
        {
            UpdateWakeRippleRing(active: isBreachingIntro || isTransitioningAct);
            return;
        }

        // Smoothly pull combat camera back proportionally to giant scale (2.5x -> 4.0x -> 5.5x)
        UpdateCombatCameraZoom();

        BoatController activeBoat = BoatController.ActiveBoat;
        bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;
        bool hidingInCabin = !playerOnBoat && IsTargetPlayerInsideCabin();
        UpdateCabinSiegeState(hidingInCabin);

        // Scale combat orbit radius & attack envelope cleanly for 1.5x / 2.0x / 2.5x scale (works on boat, pier & island!)
        float scaleFactor = currentBossScale;
        float preferredOrbitRadius = (playerOnBoat ? 5.6f : 4.2f) + scaleFactor * 1.15f;
        float effectiveRangedAttackDist = preferredOrbitRadius + 9.5f;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;
        Vector3 dirToPlayer = distance > 0.05f ? (toPlayer / distance) : transform.forward;
        Vector3 orbitTangent = Vector3.Cross(Vector3.up, dirToPlayer) * orbitDirectionSign;

        if (Time.time >= nextOrbitFlipTime)
        {
            nextOrbitFlipTime = Time.time + Random.Range(6.5f, 11.0f);
            orbitDirectionSign = -orbitDirectionSign;
        }

        if (isLunging)
        {
            UpdateVelocityTracking();
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        // ── CABIN SIEGE MODE: Player is hiding inside the Cabin House! ─────────
        // Boss stalks outside the front porch/doorway (never clipping walls), blows the door open,
        // erupts telegraphed floor sigils inside the cabin, and summons Drowned Shadows through the doorway!
        if (hidingInCabin)
        {
            RunCabinSiegeUpdate(activeBoat, scaleFactor);
            UpdateVelocityTracking();
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        // Periodic sweeping pursuit surge across water OR dry land
        float minLungeDist = preferredOrbitRadius + 2.6f;
        if (!isPerformingTelegraphedAttack && Time.time >= nextLungeTime && distance > minLungeDist && distance <= 42f)
        {
            StartCoroutine(WaterLungeRoutine(preferredOrbitRadius * 0.78f, canChainDoubleLunge: currentAct >= 3 && allowDoubleLungeInAct3));
            UpdateVelocityTracking();
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        bool overWaterNow = IsOverWater(transform.position);
        SetAnimatorBool("IsSwimming", false);

        // Smooth spectral glide / pursuit speed scaled cleanly for 1.5x -> 2.0x -> 2.5x
        float actMult = currentAct >= 3 ? act3SpeedMultiplier : (currentAct == 2 ? act2SpeedMultiplier : 1f);
        float scaleSpeedFactor = Mathf.Lerp(1.00f, 1.18f, Mathf.InverseLerp(act1Scale, act3Scale, scaleFactor));
        bool isPursuingFast = !isPerformingTelegraphedAttack && distance > preferredOrbitRadius + 3.2f;
        float glideSpeed = moveSpeed * actMult * scaleSpeedFactor * (isPerformingTelegraphedAttack ? 0.38f : (isPursuingFast ? 1.18f : 1.0f));

        // Fluid spectral glide on water & full land pursuit across pier/island with building obstacle avoidance!
        float radialError = distance - preferredOrbitRadius;
        float radialWeight = Mathf.Clamp(radialError / 4.2f, -0.45f, 1.0f);
        float tangentWeight = isPerformingTelegraphedAttack ? 0.25f : (distance < preferredOrbitRadius + 4.5f ? 0.85f : 0.28f);
        Vector3 desiredMoveDir = (dirToPlayer * radialWeight + orbitTangent * tangentWeight);
        if (desiredMoveDir.sqrMagnitude > 0.001f) desiredMoveDir.Normalize();

        // Steer cleanly around Cabin_House, Lighthouse, and harbor buildings so she NEVER clips inside walls on land!
        desiredMoveDir = SteerAroundLandObstacles(transform.position, desiredMoveDir);

        Vector3 nextPos = transform.position + desiredMoveDir * (glideSpeed * Time.deltaTime);
        nextPos = KeepOutsideBoatHull(nextPos, activeBoat, playerOnBoat);
        nextPos = KeepOutsideAllBuildings(nextPos);
        transform.position = SnapToGroundOrWater(nextPos);
        SetAnimatorFloat("Speed", desiredMoveDir.sqrMagnitude > 0.01f ? 0.85f : 0f);

        // Toggle PursuitDash lean when actively closing distance between attacks
        if (!isPerformingTelegraphedAttack && !isTransitioningAct && !isDefeated)
        {
            if (isPursuingFast)
            {
                wraithPoseMode = WraithPoseMode.PursuitDash;
                wraithPoseBlend = Mathf.MoveTowards(wraithPoseBlend, 1f, Time.deltaTime * 4.0f);
            }
            else if (wraithPoseMode == WraithPoseMode.PursuitDash)
            {
                wraithPoseBlend = Mathf.MoveTowards(wraithPoseBlend, 0f, Time.deltaTime * 4.5f);
                if (wraithPoseBlend <= 0.01f) wraithPoseMode = WraithPoseMode.Locomotion;
            }
        }

        UpdateVelocityTracking();

        // Always orient torso & gaze cleanly toward the Fisherman while banking subtly into movement
        if (distance > 0.05f)
        {
            Quaternion baseFace = Quaternion.LookRotation(dirToPlayer, Vector3.up);
            float lateralSpeed = Vector3.Dot(smoothedMoveVelocity, Vector3.Cross(Vector3.up, dirToPlayer));
            float forwardSpeed = Vector3.Dot(smoothedMoveVelocity, dirToPlayer);
            float targetBank = Mathf.Clamp(-lateralSpeed * 1.45f, -10f, 10f);
            float targetPitch = Mathf.Clamp(forwardSpeed * 1.25f, -3f, 12f);
            smoothedBankDeg = Mathf.Lerp(smoothedBankDeg, targetBank, 1f - Mathf.Exp(-5.5f * Time.deltaTime));
            smoothedSurgePitchDeg = Mathf.Lerp(smoothedSurgePitchDeg, targetPitch, 1f - Mathf.Exp(-5.5f * Time.deltaTime));

            Quaternion bankedRot = baseFace * Quaternion.Euler(smoothedSurgePitchDeg, 0f, smoothedBankDeg);
            transform.rotation = Quaternion.Slerp(transform.rotation, bankedRot, 1f - Mathf.Exp(-8.0f * Time.deltaTime));
        }

        // Trigger telegraphed ranged projectiles or downward-sweep shockwave zone on BOTH water & land!
        if (!isPerformingTelegraphedAttack && Time.time >= nextAttackTime && distance <= effectiveRangedAttackDist)
        {
            PerformAttack();
        }

        // Subtle phase-indicative water/ground ripples at her feet (keeps body natural pale!)
        if (wakeRippleTimer >= wakeRippleDuration * 0.60f)
        {
            Color ripCol = currentAct >= 3
                ? new Color(0.75f, 0.12f, 0.16f, 0.68f)
                : (currentAct == 2 ? new Color(0.42f, 0.24f, 0.44f, 0.62f) : new Color(0.62f, 0.78f, 0.88f, 0.55f));
            TriggerWakeRipple(1.25f * scaleFactor, 0.95f, ripCol);
        }
        UpdateWakeRippleRing(active: true);
    }

    private void UpdateVelocityTracking()
    {
        float dt = Mathf.Max(0.001f, Time.deltaTime);
        Vector3 rawVel = (transform.position - lastFrameWorldPos) / dt;
        rawVel.y = 0f;
        smoothedMoveVelocity = Vector3.Lerp(smoothedMoveVelocity, rawVel, 1f - Mathf.Exp(-5.5f * dt));
        lastFrameWorldPos = transform.position;

        // Advance lower-body stride/drift cadence proportionally to movement speed & giant scale
        float speedMag = smoothedMoveVelocity.magnitude;
        bool onDryLand = !IsOverWater(transform.position);
        float targetLandBlend = onDryLand ? 1f : 0f;
        smoothedLandWalkBlend = Mathf.Lerp(smoothedLandWalkBlend, targetLandBlend, 1f - Mathf.Exp(-5.0f * dt));

        float scaleInv = Mathf.Lerp(1.0f, 0.62f, Mathf.InverseLerp(act1Scale, act3Scale, currentBossScale));
        float baseCadence = onDryLand ? (0.85f + speedMag * 0.72f) : (1.75f + speedMag * 0.34f);
        wraithLegCyclePhase += dt * baseCadence * scaleInv;
    }

    // -------------------------------------------------------------------------
    // ANTI-HOUSE-HIDING SOLUTION: "THE CABIN SIEGE"
    // -------------------------------------------------------------------------
    private bool IsTargetPlayerInsideCabin()
    {
        if (targetPlayer == null) return false;
        Vector3 p = targetPlayer.position;
        if (p.y < -1.1f) return true; // Underground basement beneath the cabin also counts as sheltering indoors

        if (CabinNavigationGrid.HasValidGrid)
        {
            bool outsideFrontDoor = CabinNavigationGrid.HasMainDoor
                && CabinNavigationGrid.IsPositionOnOutsideOfMainDoor(p, 0.75f);
            if (!outsideFrontDoor && CabinNavigationGrid.IsPositionInsideCabinFootprint(p, extraPadding: 0.45f))
            {
                return true;
            }
        }
        return false;
    }

    private void EnsureCabinBoundsCached()
    {
        if (hasCachedCabinBounds) return;
        GameObject cabin = GameObject.Find(CabinHouseBuilder.CabinMarkerName) ?? GameObject.Find("Cabin_House");
        if (cabin == null) return;

        Bounds b = default;
        bool found = false;
        foreach (Renderer r in cabin.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            if (!found) { b = r.bounds; found = true; }
            else b.Encapsulate(r.bounds);
        }
        if (found)
        {
            cachedCabinCenterWorld = new Vector3(b.center.x, 0f, b.center.z);
            cachedCabinHalfExtents = new Vector3(Mathf.Max(3.5f, b.extents.x), 3.0f, Mathf.Max(3.5f, b.extents.z));
            hasCachedCabinBounds = true;
        }
    }

    private void EnsureBuildingObstaclesCached()
    {
        if (hasCachedBuildingObstacles) return;
        hasCachedBuildingObstacles = true;
        cachedBuildingObstacleBounds.Clear();

        string[] landmarkNames =
        {
            CabinHouseBuilder.CabinMarkerName,
            "Cabin_House",
            "Building_Barnaby_Shop",
            "Building_RustyPete_Gunsmith",
            "Building_Vance_HarborOffice",
            "Landmark_LighthouseIsland",
            "Landmark_Church"
        };

        HashSet<Transform> seen = new HashSet<Transform>();
        for (int i = 0; i < landmarkNames.Length; i++)
        {
            GameObject go = GameObject.Find(landmarkNames[i]);
            if (go == null || seen.Contains(go.transform)) continue;
            seen.Add(go.transform);

            Bounds b = default;
            bool found = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                // Skip huge ground planes or distant lights
                if (r.bounds.size.x > 40f || r.bounds.size.z > 40f) continue;
                if (!found) { b = r.bounds; found = true; }
                else b.Encapsulate(r.bounds);
            }
            if (found && b.size.x > 1.5f && b.size.z > 1.5f)
            {
                cachedBuildingObstacleBounds.Add(b);
            }
        }
    }

    private Vector3 KeepOutsideAllBuildings(Vector3 candidatePos)
    {
        candidatePos = KeepOutsideCabinWalls(candidatePos);
        EnsureBuildingObstaclesCached();
        float margin = 1.05f + currentBossScale * 0.35f;

        for (int i = 0; i < cachedBuildingObstacleBounds.Count; i++)
        {
            Bounds b = cachedBuildingObstacleBounds[i];
            float padX = b.extents.x + margin;
            float padZ = b.extents.z + margin;
            float dx = candidatePos.x - b.center.x;
            float dz = candidatePos.z - b.center.z;
            if (Mathf.Abs(dx) < padX && Mathf.Abs(dz) < padZ)
            {
                float pushX = padX - Mathf.Abs(dx);
                float pushZ = padZ - Mathf.Abs(dz);
                if (pushX < pushZ) candidatePos.x = b.center.x + (dx >= 0f ? padX : -padX);
                else candidatePos.z = b.center.z + (dz >= 0f ? padZ : -padZ);
            }
        }
        return candidatePos;
    }

    private Vector3 SteerAroundLandObstacles(Vector3 curPos, Vector3 desiredDir)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return desiredDir;
        EnsureBuildingObstaclesCached();
        EnsureCabinBoundsCached();

        // Check a short look-ahead probe along desiredDir against cabin/buildings; if blocked, steer smoothly around tangent!
        float lookAhead = 2.6f + currentBossScale * 0.65f;
        Vector3 probePos = curPos + desiredDir * lookAhead;
        Vector3 pushed = KeepOutsideAllBuildings(probePos);
        Vector3 deflect = pushed - probePos;
        deflect.y = 0f;
        if (deflect.sqrMagnitude > 0.02f)
        {
            Vector3 normal = deflect.normalized;
            Vector3 tangentA = new Vector3(-normal.z, 0f, normal.x);
            Vector3 tangentB = -tangentA;
            Vector3 bestTangent = Vector3.Dot(tangentA, desiredDir) >= Vector3.Dot(tangentB, desiredDir) ? tangentA : tangentB;
            return (bestTangent * 0.82f + normal * 0.35f).normalized;
        }
        return desiredDir;
    }

    private Vector3 KeepOutsideCabinWalls(Vector3 candidatePos)
    {
        EnsureCabinBoundsCached();
        if (!hasCachedCabinBounds) return candidatePos;

        // Keep Boss cleanly outside the Cabin's walls/roof so she NEVER clips through the house!
        float margin = 1.15f + currentBossScale * 0.42f;
        float padX = cachedCabinHalfExtents.x + margin;
        float padZ = cachedCabinHalfExtents.z + margin;

        float dx = candidatePos.x - cachedCabinCenterWorld.x;
        float dz = candidatePos.z - cachedCabinCenterWorld.z;
        if (Mathf.Abs(dx) < padX && Mathf.Abs(dz) < padZ)
        {
            float pushX = padX - Mathf.Abs(dx);
            float pushZ = padZ - Mathf.Abs(dz);
            if (pushX < pushZ)
            {
                candidatePos.x = cachedCabinCenterWorld.x + (dx >= 0f ? padX : -padX);
            }
            else
            {
                candidatePos.z = cachedCabinCenterWorld.z + (dz >= 0f ? padZ : -padZ);
            }
        }
        return candidatePos;
    }

    private void UpdateCabinSiegeState(bool hidingNow)
    {
        if (hidingNow)
        {
            if (!isPlayerHidingInCabin)
            {
                isPlayerHidingInCabin = true;
                playerCabinHideDuration = 0f;
                slammedCabinDoorThisSiege = false;
                nextCabinFloorSurgeTime = Time.time + 2.35f;
                nextCabinShadowSummonTime = Time.time + 3.25f;
                if (Time.time >= nextCabinWarningTime)
                {
                    nextCabinWarningTime = Time.time + 12f;
                    DeadweightHUD.Instance?.ShowNotification(
                        "<color=#FF4B55><b>NO SHELTER!</b> The Cabin cannot hold her back — watch the floor & doorway!</color>",
                        4.2f);
                }
            }
            else
            {
                playerCabinHideDuration += Time.deltaTime;
            }

            // Steady claustrophobic dread pressure if player camps inside the cabin for > 4s
            if (playerCabinHideDuration > 4.0f && InsanityManager.Instance != null)
            {
                InsanityManager.Instance.AddInsanity(Time.deltaTime * 2.1f);
            }
        }
        else
        {
            isPlayerHidingInCabin = false;
            playerCabinHideDuration = 0f;
            slammedCabinDoorThisSiege = false;
        }
    }

    private void RunCabinSiegeUpdate(BoatController activeBoat, float scaleFactor)
    {
        // 1. Stalk menacingly outside the Cabin's front porch / doorway so player can see & shoot her through the doorway/windows!
        Vector3 doorOutward = CabinNavigationGrid.HasMainDoor ? CabinNavigationGrid.MainDoorOutwardWorld : Vector3.forward;
        Vector3 doorRef = CabinNavigationGrid.HasMainDoor ? CabinNavigationGrid.MainDoorOutsideApproachWorld : new Vector3(-12f, 0f, 3.5f);
        Vector3 porchRight = Vector3.Cross(Vector3.up, doorOutward).normalized;

        // Pace ominously side-to-side outside the front porch at a clean standoff distance
        float paceSway = Mathf.Sin(Time.time * 0.55f) * 3.2f;
        Vector3 siegeVantage = doorRef + doorOutward * (3.6f + scaleFactor * 0.72f) + porchRight * paceSway;
        siegeVantage = KeepOutsideAllBuildings(siegeVantage);

        Vector3 toVantage = siegeVantage - transform.position;
        toVantage.y = 0f;
        float distToVantage = toVantage.magnitude;

        float actMult = currentAct >= 3 ? act3SpeedMultiplier : (currentAct == 2 ? act2SpeedMultiplier : 1f);
        float stalkSpeed = moveSpeed * actMult * (distToVantage > 4.5f ? 1.28f : 0.78f);
        if (distToVantage > 0.45f)
        {
            Vector3 moveDir = SteerAroundLandObstacles(transform.position, toVantage.normalized);
            Vector3 step = moveDir * Mathf.Min(distToVantage, stalkSpeed * Time.deltaTime);
            Vector3 nextPos = KeepOutsideAllBuildings(KeepOutsideBoatHull(transform.position + step, activeBoat, false));
            transform.position = SnapToGroundOrWater(nextPos);
            SetAnimatorFloat("Speed", 0.85f);
        }
        else
        {
            SetAnimatorFloat("Speed", 0.15f);
        }

        // Face directly toward the Cabin doorway / hiding player
        Vector3 lookTarget = targetPlayer != null ? targetPlayer.position : doorRef;
        Vector3 faceDir = lookTarget - transform.position;
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(faceDir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-6.0f * Time.deltaTime));
        }

        // 2. Once within stalking distance of the Cabin, blow the front door open!
        if (!slammedCabinDoorThisSiege && distToVantage <= 9.5f)
        {
            slammedCabinDoorThisSiege = true;
            ForceOpenCabinFrontDoorForSiege(doorRef);
        }

        // 3. Attack A — Telegraphed Spectral Floor Eruption directly beneath the hiding player inside the Cabin!
        if (!isPerformingTelegraphedAttack && Time.time >= nextCabinFloorSurgeTime)
        {
            float surgeCd = currentAct >= 3 ? 3.2f : (currentAct == 2 ? 3.8f : 4.4f);
            nextCabinFloorSurgeTime = Time.time + surgeCd;
            StartCoroutine(CabinFloorEruptionAttackRoutine());
            return;
        }

        // 4. Attack B — Summon a door-breaching Drowned Shadow outside the open Cabin door to flush the player out!
        if (!isPerformingTelegraphedAttack && Time.time >= nextCabinShadowSummonTime && ShadowEnemy.ActiveEnemies.Count < 2)
        {
            float summonCd = currentAct >= 3 ? 7.5f : 9.5f;
            nextCabinShadowSummonTime = Time.time + summonCd;
            StartCoroutine(SummonCabinBreachShadowRoutine(doorRef, doorOutward));
        }
    }

    private void ForceOpenCabinFrontDoorForSiege(Vector3 doorRef)
    {
        FurnishedCabinDoor[] doors = FindObjectsByType<FurnishedCabinDoor>(FindObjectsInactive.Exclude);
        FurnishedCabinDoor best = null;
        float bestDist = 7.0f;
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) continue;
            float d = Vector3.Distance(doors[i].transform.position, doorRef);
            if (d < bestDist)
            {
                bestDist = d;
                best = doors[i];
            }
        }
        if (best != null && !best.IsOpen)
        {
            best.SetOpen(true);
            PlayHeavySmashAudio();
            SpawnMistDriftRing(best.transform.position + Vector3.up * 0.4f, new Color(0.62f, 0.08f, 0.14f, 0.85f), count: 14, duration: 1.5f);
        }
    }

    /// <summary>
    /// Anti-Hide Attack A: Boss channels dark energy through the cabin floorboards directly beneath
    /// the hiding player. Displays a clear 1.15s crimson warning sigil on the cabin floor so the player
    /// can dodge aside or sprint outside before the crimson geyser erupts!
    /// </summary>
    private IEnumerator CabinFloorEruptionAttackRoutine()
    {
        if (targetPlayer == null) yield break;
        isPerformingTelegraphedAttack = true;
        wraithPoseMode = WraithPoseMode.AttackProjectileCast;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 0f;

        Vector3 targetSpot = targetPlayer.position;
        targetSpot.y = EvaluateSurfaceHeightAt(targetSpot);
        if (Mathf.Abs(targetSpot.y - targetPlayer.position.y) > 1.2f)
        {
            targetSpot.y = targetPlayer.position.y;
        }

        // Register hazard so AutoPlayBot can realistically see and dodge out of the warning sigil!
        ActiveIndoorHazards.Add(targetSpot);

        // Visual telegraphed crimson floor sigil + boiling mist inside the cabin
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossCabinFloorSigil", 2.6f);
        const float telegraphDur = 1.15f;
        const float hazardRadius = 2.35f;

        GameObject sigil = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(sigil.GetComponent<Collider>());
        sigil.transform.SetParent(runner.transform, false);
        sigil.transform.position = targetSpot + Vector3.up * 0.04f;
        sigil.transform.localScale = new Vector3(0.4f, 0.015f, 0.4f);

        Renderer sr = sigil.GetComponent<Renderer>();
        Material sigilMat = null;
        if (sr != null)
        {
            sr.shadowCastingMode = ShadowCastingMode.Off;
            Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (s != null)
            {
                sigilMat = new Material(s) { color = new Color(0.95f, 0.14f, 0.18f, 0.55f) };
                runner.TrackMaterial(sigilMat);
                sr.sharedMaterial = sigilMat;
            }
        }

        PlaySlashAudio();
        float t = 0f;
        while (t < telegraphDur && !isDefeated && !isTransitioningAct)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / telegraphDur);
            wraithPoseProgress = u * 0.65f;
            wraithPoseBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.30f));

            if (sigil != null)
            {
                float dia = Mathf.Lerp(0.75f, hazardRadius * 2.0f, Mathf.SmoothStep(0f, 1f, u));
                sigil.transform.localScale = new Vector3(dia, 0.018f, dia);
                if (sigilMat != null)
                {
                    float pulse = 0.45f + 0.35f * Mathf.Sin(t * 22f);
                    sigilMat.color = new Color(1.0f, Mathf.Lerp(0.28f, 0.06f, u), 0.12f, pulse);
                }
            }
            yield return null;
        }

        ActiveIndoorHazards.Remove(targetSpot);

        // Erupt crimson spectral geyser from the cabin floor!
        if (!isDefeated && !isTransitioningAct)
        {
            PlayHeavySmashAudio();
            SpawnTransientSplashRing(targetSpot + Vector3.up * 0.06f, hazardRadius * 1.45f, 0.72f, new Color(1.0f, 0.14f, 0.18f, 0.96f), 0.16f);
            SpawnMistDriftRing(targetSpot + Vector3.up * 0.25f, new Color(0.82f, 0.08f, 0.14f, 0.88f), count: 16, duration: 1.25f);
            SpawnRisingCrimsonEmbersAndDroplets(targetSpot + Vector3.up * 0.1f, count: 16, duration: 1.1f);

            if (targetPlayer != null && playerHealth != null)
            {
                float dHoriz = Vector2.Distance(
                    new Vector2(targetPlayer.position.x, targetPlayer.position.z),
                    new Vector2(targetSpot.x, targetSpot.z));
                if (dHoriz <= hazardRadius)
                {
                    float dmg = (currentAct >= 3 ? act3AttackDamage : attackDamage) * 0.92f;
                    playerHealth.TakeDamage(dmg, transform, animator, Day2ScreenJumpscare.JumpscareFace.Boss);
                    InsanityManager.Instance?.AddInsanity(6.5f);
                }
            }
        }

        if (runner != null) Destroy(runner.gameObject);

        // Smooth blend-out back to neutral stance
        float outT = 0f;
        while (outT < 0.35f && !isDefeated && !isTransitioningAct)
        {
            outT += Time.deltaTime;
            wraithPoseBlend = Mathf.SmoothStep(1f, 0f, outT / 0.35f);
            yield return null;
        }
        if (!isTransitioningAct && !isDefeated)
        {
            wraithPoseMode = WraithPoseMode.Locomotion;
            wraithPoseBlend = 0f;
        }
        isPerformingTelegraphedAttack = false;
    }

    /// <summary>
    /// Anti-Hide Attack B: Boss extends one arm cleanly toward the cabin doorway with a dark summoning
    /// gesture to conjure a Drowned Shadow outside the open front door, then returns cleanly to neutral hover!
    /// </summary>
    private IEnumerator SummonCabinBreachShadowRoutine(Vector3 doorRef, Vector3 doorOutward)
    {
        isPerformingTelegraphedAttack = true;
        wraithPoseMode = WraithPoseMode.SummonCabinBreach;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 0f;

        Vector3 toDoor = doorRef - transform.position;
        toDoor.y = 0f;
        summonGestureTargetDir = toDoor.sqrMagnitude > 0.01f ? toDoor.normalized : transform.forward;

        bool summoned = false;
        const float dur = 1.25f;
        float t = 0f;
        while (t < dur && !isDefeated && !isTransitioningAct)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            wraithPoseProgress = u;
            wraithPoseBlend = u < 0.26f
                ? Mathf.SmoothStep(0f, 1f, u / 0.26f)
                : (u > 0.72f ? Mathf.SmoothStep(1f, 0f, (u - 0.72f) / 0.28f) : 1f);

            // Orient smoothly toward the cabin doorway during the summon gesture
            Quaternion doorRot = Quaternion.LookRotation(summonGestureTargetDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, doorRot, Time.deltaTime * 8f);

            if (!summoned && u >= 0.45f)
            {
                summoned = true;
                DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BossSummonRift, doorRef, 0.90f, 0.05f, 0.06f, 55f);
                DeadweightVfxManager.Instance?.SpawnCabinPortalWisps(doorRef);
                ForceOpenCabinFrontDoorForSiege(doorRef);

                Vector3 spawnPos = doorRef + doorOutward * 1.45f;
                spawnPos.y = EvaluateSurfaceHeightAt(spawnPos);
                SpawnMistDriftRing(spawnPos + Vector3.up * 0.35f, new Color(0.14f, 0.06f, 0.16f, 0.88f), count: 16, duration: 1.4f);

                EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
                if (spawner != null)
                {
                    spawner.SpawnShadowEnemy(spawnPos);
                    DeadweightHUD.Instance?.ShowNotification(
                        "<color=#FF5866><b>CABIN BREACH!</b> She summoned a Drowned Shadow through your front door!</color>",
                        3.4f);
                }
            }
            yield return null;
        }

        if (!isTransitioningAct && !isDefeated)
        {
            wraithPoseMode = WraithPoseMode.Locomotion;
            wraithPoseBlend = 0f;
        }
        isPerformingTelegraphedAttack = false;
    }

    private IEnumerator WaterLungeRoutine(float effectiveAttackRange, bool canChainDoubleLunge)
    {
        isLunging = true;
        float cd = currentAct >= 3 ? act3LungeInterval : (currentAct == 2 ? act2LungeInterval : lungeInterval);
        nextLungeTime = Time.time + cd;

        int leapCount = canChainDoubleLunge ? 2 : 1;
        for (int leapIdx = 0; leapIdx < leapCount; leapIdx++)
        {
            if (isDefeated || isTransitioningAct || targetPlayer == null) break;

            // 1. Telegraph coil animation + crimson danger splash ring
            SetAnimatorTrigger("LungeTelegraph");
            Vector3 startPos = transform.position;
            bool startsOverWater = IsOverWater(startPos);
            if (startsOverWater)
            {
                float waveStart = BlackwaterWaterPhysics.SampleWaveHeight(startPos);
                SpawnTransientSplashRing(new Vector3(startPos.x, waveStart + 0.04f, startPos.z), 3.4f, 0.60f, new Color(1f, 0.16f, 0.14f, 0.95f), 0.12f);
            }
            PlayBreachRoar(currentAct >= 3 ? 0.95f : (currentAct == 2 ? 0.80f : 0.68f));

            float teleDur = leapIdx > 0 ? lungeTelegraphDuration * 0.65f : lungeTelegraphDuration;
            float teleT = 0f;
            while (teleT < teleDur && !isDefeated && !isTransitioningAct && targetPlayer != null)
            {
                teleT += Time.deltaTime;
                float u = Mathf.Clamp01(teleT / Mathf.Max(0.08f, teleDur));
                Vector3 aimDir = targetPlayer.position - transform.position;
                aimDir.y = 0f;
                if (aimDir.sqrMagnitude > 0.001f)
                {
                    Quaternion aimRot = Quaternion.LookRotation(aimDir.normalized, Vector3.up) * Quaternion.Euler(-14f * u, 0f, 0f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, Time.deltaTime * 16f);
                }
                if (startsOverWater)
                {
                    float w = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
                    Vector3 p = transform.position;
                    p.y = Mathf.Lerp(p.y, w - waterGlideSubmergeOffset - 0.50f * u, Time.deltaTime * 13f);
                    transform.position = p;
                }
                yield return null;
            }

            if (isDefeated || isTransitioningAct || targetPlayer == null) break;

            // 2. Parabolic predatory leap arc
            SetAnimatorBool("IsLunging", true);
            BoatController activeBoat = BoatController.ActiveBoat;
            bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;

            Vector3 launchPos = transform.position;
            Vector3 rawToPlayer = targetPlayer.position - launchPos;
            rawToPlayer.y = 0f;
            Vector3 lungeDir = rawToPlayer.sqrMagnitude > 0.001f ? rawToPlayer.normalized : transform.forward;

            float actLeapMult = currentAct >= 3 ? 1.38f : (currentAct == 2 ? 1.18f : 1.0f);
            float maxLeapDist = lungeSpeed * actLeapMult * lungeDuration;
            float leapDist = Mathf.Clamp(rawToPlayer.magnitude - (playerOnBoat ? 1.35f : 0.35f), 3.2f, maxLeapDist);

            Vector3 landPosXZ = KeepOutsideAllBuildings(KeepOutsideBoatHull(launchPos + lungeDir * leapDist, activeBoat, playerOnBoat));
            Vector3 landPos = new Vector3(landPosXZ.x, EvaluateSurfaceHeightAt(landPosXZ), landPosXZ.z);

            if (IsOverWater(launchPos))
            {
                float launchWaveY = BlackwaterWaterPhysics.SampleWaveHeight(launchPos);
                SpawnTransientSplashRing(new Vector3(launchPos.x, launchWaveY + 0.05f, launchPos.z), 4.0f, 0.78f, new Color(0.86f, 0.94f, 1.0f, 0.94f), 0.12f);
                SpawnWaterSprayBurst(new Vector3(launchPos.x, launchWaveY + 0.05f, launchPos.z), dropletCount: 10, upwardForce: 4.8f, spreadRadius: 2.0f);
            }

            bool dealtLungeHit = false;
            float dur = Mathf.Max(0.24f, lungeDuration * (currentAct >= 3 ? 0.88f : 1.0f));
            float timer = 0f;
            Quaternion leapForwardRot = Quaternion.LookRotation(lungeDir, Vector3.up);

            while (timer < dur && !isDefeated && !isTransitioningAct)
            {
                timer += Time.deltaTime;
                float u = Mathf.Clamp01(timer / dur);

                Vector3 horiz = Vector3.Lerp(launchPos, landPos, u);
                horiz = KeepOutsideAllBuildings(KeepOutsideBoatHull(horiz, activeBoat, playerOnBoat));
                float baseY = Mathf.Lerp(launchPos.y, landPos.y, u);
                float arcLift = Mathf.Sin(u * Mathf.PI) * lungeArcHeight;
                transform.position = new Vector3(horiz.x, baseY + arcLift, horiz.z);

                float leapPitch = Mathf.Lerp(-12f, 26f, u);
                transform.rotation = leapForwardRot * Quaternion.Euler(leapPitch, 0f, 0f);

                if (!dealtLungeHit && targetPlayer != null)
                {
                    float dHoriz = Vector2.Distance(
                        new Vector2(transform.position.x, transform.position.z),
                        new Vector2(targetPlayer.position.x, targetPlayer.position.z));
                    float dVert = Mathf.Abs(transform.position.y - targetPlayer.position.y);
                    if (dHoriz <= effectiveAttackRange + 0.45f && dVert <= 2.5f)
                    {
                        dealtLungeHit = true;
                        PerformAttack(forceHeavy: currentAct >= 2);
                    }
                }

                yield return null;
            }

            SetAnimatorBool("IsLunging", false);

            // 3. Splash-down shockwave
            if (!isDefeated && !isTransitioningAct)
            {
                transform.position = new Vector3(landPos.x, EvaluateSurfaceHeightAt(landPos), landPos.z);
                transform.rotation = leapForwardRot;
                if (IsOverWater(transform.position))
                {
                    float landWaveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
                    SpawnTransientSplashRing(new Vector3(transform.position.x, landWaveY + 0.05f, transform.position.z), 4.6f, 0.88f, new Color(0.95f, 0.24f, 0.20f, 0.94f), 0.14f);
                    SpawnWaterSprayBurst(new Vector3(transform.position.x, landWaveY + 0.05f, transform.position.z), dropletCount: 12, upwardForce: 5.0f, spreadRadius: 2.3f);
                }
            }
        }

        isLunging = false;
    }

    private Vector3 KeepOutsideBoatHull(Vector3 candidatePos, BoatController boat, bool playerOnBoat)
    {
        if (!playerOnBoat || boat == null) return candidatePos;

        Vector3 local = boat.transform.InverseTransformPoint(candidatePos);
        Vector3 ext = boat.HullHalfExtents;
        Vector3 center = boat.HullLocalCenter;
        // Scale hull clearance proportionally with giant scale (2.5x / 4.0x / 5.5x) so her towering body NEVER clips the boat!
        float scaleClearance = 1.65f + currentBossScale * 0.85f;
        float padX = ext.x + scaleClearance;
        float padZ = ext.z + scaleClearance;

        float dx = local.x - center.x;
        float dz = local.z - center.z;
        if (Mathf.Abs(dx) < padX && Mathf.Abs(dz) < padZ)
        {
            float pushX = padX - Mathf.Abs(dx);
            float pushZ = padZ - Mathf.Abs(dz);
            if (pushX < pushZ) local.x = center.x + (dx >= 0f ? padX : -padX);
            else local.z = center.z + (dz >= 0f ? padZ : -padZ);
            Vector3 pushedWorld = boat.transform.TransformPoint(local);
            candidatePos.x = pushedWorld.x;
            candidatePos.z = pushedWorld.z;
        }
        return candidatePos;
    }

    private void PerformAttack(bool forceHeavy = false)
    {
        if (isPerformingTelegraphedAttack || isDefeated || isTransitioningAct) return;

        float cd = currentAct >= 3 ? act3AttackCooldown : (currentAct == 2 ? act2AttackCooldown : attackCooldown);
        nextAttackTime = Time.time + cd + 1.15f;
        attacksPerformedCount++;

        bool useWaveSweep = forceHeavy || (attacksPerformedCount % 2 == 0);
        if (useWaveSweep)
        {
            StartCoroutine(WaveSweepAttackRoutine());
        }
        else
        {
            StartCoroutine(ProjectileCastAttackRoutine());
        }
    }

    /// <summary>
    /// Telegraphed Wraith Attack A: Smoothly raises both hands forward with open palms to gather & launch
    /// glowing water/crimson energy projectiles toward the player, then blends arms cleanly back to neutral drift.
    /// </summary>
    private IEnumerator ProjectileCastAttackRoutine()
    {
        isPerformingTelegraphedAttack = true;
        wraithPoseMode = WraithPoseMode.AttackProjectileCast;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 0f;

        bool launched = false;
        const float dur = 1.35f;
        float t = 0f;
        while (t < dur && !isDefeated && !isTransitioningAct)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            wraithPoseProgress = u;
            // Smooth blend-in (0..0.30), hold cast (0.30..0.68), smooth blend-out back to relaxed hanging arms (0.68..1.0)
            wraithPoseBlend = u < 0.30f
                ? Mathf.SmoothStep(0f, 1f, u / 0.30f)
                : (u > 0.68f ? Mathf.SmoothStep(1f, 0f, (u - 0.68f) / 0.32f) : 1f);

            if (!launched && u >= 0.44f)
            {
                launched = true;
                PlaySlashAudio();
                int orbCount = currentAct >= 3 ? 3 : (currentAct == 2 ? 2 : 1);
                float dmg = (currentAct >= 3 ? act3AttackDamage : attackDamage) / Mathf.Max(1f, orbCount * 0.72f);
                Vector3 castOrigin = GetCenterMassWorldPoint() + transform.forward * (0.85f * currentBossScale);
                Color orbCol = currentAct >= 3
                    ? new Color(1.0f, 0.14f, 0.18f, 0.95f)
                    : (currentAct == 2 ? new Color(0.92f, 0.18f, 0.64f, 0.95f) : new Color(0.55f, 0.86f, 1.0f, 0.95f));

                for (int k = 0; k < orbCount; k++)
                {
                    float spread = (k - (orbCount - 1) * 0.5f) * 1.45f;
                    SpawnWaterCrimsonProjectile(castOrigin + transform.right * spread, orbCol, dmg);
                }
            }
            yield return null;
        }

        // Always reset pose cleanly back to neutral floating locomotion
        if (!isTransitioningAct && !isDefeated)
        {
            wraithPoseMode = WraithPoseMode.Locomotion;
            wraithPoseBlend = 0f;
        }
        isPerformingTelegraphedAttack = false;
    }

    /// <summary>
    /// Telegraphed Wraith Attack B: Smoothly sweeps one arm across the horizon to unleash a surging
    /// crimson-water wave burst, then smoothly lowers her arm back into relaxed spectral drift.
    /// </summary>
    private IEnumerator WaveSweepAttackRoutine()
    {
        isPerformingTelegraphedAttack = true;
        wraithPoseMode = WraithPoseMode.AttackWaveSweep;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 0f;

        bool waveSent = false;
        const float dur = 1.30f;
        float t = 0f;
        while (t < dur && !isDefeated && !isTransitioningAct)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            wraithPoseProgress = u;
            wraithPoseBlend = u < 0.28f
                ? Mathf.SmoothStep(0f, 1f, u / 0.28f)
                : (u > 0.70f ? Mathf.SmoothStep(1f, 0f, (u - 0.70f) / 0.30f) : 1f);

            if (!waveSent && u >= 0.46f)
            {
                waveSent = true;
                PlayHeavySmashAudio();
                float surfY = EvaluateSurfaceHeightAt(transform.position) + 0.08f;
                Color ringCol = currentAct >= 3
                    ? new Color(0.86f, 0.14f, 0.18f, 0.90f)
                    : (currentAct == 2 ? new Color(0.54f, 0.24f, 0.56f, 0.88f) : new Color(0.62f, 0.84f, 0.96f, 0.86f));
                SpawnTransientSplashRing(
                    new Vector3(transform.position.x, surfY, transform.position.z),
                    4.6f * currentBossScale, 1.05f, ringCol, 0.18f);

                float dmg = (currentAct >= 3 ? act3AttackDamage : attackDamage) * 1.15f;
                if (targetPlayer != null && playerHealth != null)
                {
                    float dist = Vector2.Distance(
                        new Vector2(transform.position.x, transform.position.z),
                        new Vector2(targetPlayer.position.x, targetPlayer.position.z));
                    if (dist <= 7.5f + currentBossScale * 2.4f)
                    {
                        playerHealth.TakeDamage(dmg, transform, animator, Day2ScreenJumpscare.JumpscareFace.Boss);
                    }
                }
            }
            yield return null;
        }

        if (!isTransitioningAct && !isDefeated)
        {
            wraithPoseMode = WraithPoseMode.Locomotion;
            wraithPoseBlend = 0f;
        }
        isPerformingTelegraphedAttack = false;
    }

    private void SpawnWaterCrimsonProjectile(Vector3 startPos, Color orbColor, float dmg)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossWraithOrb", 3.5f);
        runner.RunRoutine(WraithProjectileRoutine(runner, startPos, orbColor, dmg));
    }

    private IEnumerator WraithProjectileRoutine(EnemyTransientVfxRunner runner, Vector3 startPos, Color orbColor, float dmg)
    {
        if (runner == null || targetPlayer == null) yield break;

        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(orb.GetComponent<Collider>());
        orb.transform.SetParent(runner.transform, false);
        orb.transform.position = startPos;
        orb.transform.localScale = Vector3.one * (0.28f + currentBossScale * 0.08f);

        Renderer r = orb.GetComponent<Renderer>();
        if (r != null)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (s != null)
            {
                Material m = new Material(s) { color = orbColor };
                runner.TrackMaterial(m);
                r.sharedMaterial = m;
            }
        }

        Vector3 targetSnapshot = targetPlayer.position + Vector3.up * 1.15f;
        float dist = Vector3.Distance(startPos, targetSnapshot);
        float travelDur = Mathf.Clamp(dist / 16.5f, 0.45f, 1.55f);
        float t = 0f;
        while (t < travelDur && orb != null && !isDefeated)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / travelDur);
            if (targetPlayer != null)
            {
                targetSnapshot = Vector3.Lerp(targetSnapshot, targetPlayer.position + Vector3.up * 1.15f, Time.deltaTime * 2.4f);
            }
            Vector3 p = Vector3.Lerp(startPos, targetSnapshot, u);
            p.y += Mathf.Sin(u * Mathf.PI) * 1.35f;
            orb.transform.position = p;
            yield return null;
        }

        if (!isDefeated && targetPlayer != null && playerHealth != null && orb != null)
        {
            if (Vector3.Distance(orb.transform.position, targetPlayer.position + Vector3.up * 1.1f) <= 2.45f)
            {
                playerHealth.TakeDamage(dmg, transform, animator, Day2ScreenJumpscare.JumpscareFace.Boss);
            }
        }
        if (runner != null) Destroy(runner.gameObject);
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isDefeated || isBreachingIntro || isTransitioningAct) return;

        // Boss armored hide: prevents Tier 2 headshot spam from melting an entire Act in 1 second
        float maxSingleHit = currentAct >= 3 ? 115f : 128f;
        float appliedDamage = Mathf.Min(amount, maxSingleHit);

        currentHealth = Mathf.Max(0f, currentHealth - appliedDamage);
        DeadweightHUD.Instance?.UpdateBossBar(currentHealth, currentActMaxHealth);

        horrorOverlay?.TriggerHitImpact(hitPoint, hitDirection);
        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }
        else if (DeadweightAudioManager.Instance != null)
        {
            // Crisp wet/spectral impact thud (hybrid 2D + 3D so boss hits stay visceral from any distance on the water)
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.ImpactEnemy, 0.72f, 0.06f, 0.05f);
            DeadweightAudioManager.Instance.PlaySfx3D(DeadweightAudioManager.SfxId.ImpactEnemy, hitPoint, 0.94f, 0.06f, 0.05f, 80f);
        }

        // Pained aquatic spectral shriek when shot (rate-limited so rapid fire sounds dramatic, never spammy)
        if (Time.time >= nextPainShriekTime && currentHealth > 0f)
        {
            nextPainShriekTime = Time.time + Random.Range(0.75f, 1.15f);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BossPainShriek, 0.72f, 0.09f, 0.06f);
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.BossPainShriek, transform.position + Vector3.up * 1.6f, 0.92f, 0.08f, 0.06f, 80f);
        }

        // Play crisp hit recoil on heavier strikes without interrupting mid-lunge
        if (!isLunging && amount >= 45f)
        {
            SetAnimatorTrigger("Hit");
        }
        StartCoroutine(HitFlashRoutine());

        // ACT I -> ACT II transition at 50% HP
        if (currentAct == 1 && currentHealth > 0f && currentHealth <= currentActMaxHealth * 0.50f)
        {
            EnterAct2Unleashed();
            return;
        }

        // Health hit 0! Check if Act III Fake-Out Resurrection triggers!
        if (currentHealth <= 0f)
        {
            if (hasAct3Resurrection && currentAct < 3)
            {
                StartCoroutine(Act3FakeDeathAndResurrectionRoutine());
            }
            else
            {
                OnDefeated();
            }
        }
    }

    /// <summary>
    /// Act I -> Act II Transition ("ACT II: UNLEASHED"):
    /// 0.4s slow-motion hit-stop -> letterboxed medium-close shot -> rigged stagger backward clutching head
    /// -> shockwave shriek while pale spectral shader smoothly lerps into agitated violet-crimson glow
    /// & dark mist erupts from the water -> smooth pull-back behind the fisherman on the boat.
    /// </summary>
    public void EnterAct2Unleashed()
    {
        if (currentAct >= 2 || isTransitioningAct) return;
        currentAct = 2;
        isPhase2 = true;
        DeadweightAudioManager.Instance?.EnterBossFightMusic(2, 0.65f);
        StartCoroutine(Act2UnleashedTransitionRoutine());
    }

    private IEnumerator Act2UnleashedTransitionRoutine()
    {
        isTransitioningAct = true;
        isLunging = false;
        SetAnimatorBool("IsLunging", false);
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 0f);
        SetAnimatorInt("ActIndex", 2);

        CachePlayerReferences();

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
        Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        float savedCamFov = cam != null ? cam.fieldOfView : 60f;

        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = true;
            BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = true;
            cameraLockedByBreach = true;
            if (orbitCam != null) orbitCam.enabled = false;
        }

        // Face player cleanly
        Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - transform.position) : -transform.forward;
        toPlayer.y = 0f;
        Vector3 faceDir = toPlayer.sqrMagnitude > 0.001f ? toPlayer.normalized : transform.forward;
        Quaternion facePlayerRot = Quaternion.LookRotation(faceDir, Vector3.up);
        Vector3 rightDir = Vector3.Cross(Vector3.up, faceDir).normalized;

        // Medium-close camera framing scaled for 1.5x -> 2.0x growth with strict obstacle & head collision avoidance!
        float act2StartScale = currentBossScale;
        Vector3 focusBase = transform.position + Vector3.up * (1.22f * act2StartScale);
        Vector3 closeCamPos = transform.position + faceDir * (4.6f + act2StartScale * 2.1f) + rightDir * (1.6f + act2StartScale * 0.45f) + Vector3.up * (1.45f + act2StartScale * 0.50f);
        closeCamPos = ResolveClearTransitionCameraPosition(focusBase, closeCamPos);
        horrorOverlay?.SetSuppressMotion(true);

        // ── Phase 1: 0.40s Slow-Motion Hit-Stop while gliding camera & sliding in 2.39:1 letterbox ──
        const float hitStopDur = 0.40f;
        float rt = 0f;
        while (rt < hitStopDur)
        {
            float udt = Time.unscaledDeltaTime;
            rt += udt;
            float u = Mathf.Clamp01(rt / hitStopDur);
            Time.timeScale = Mathf.Lerp(0.14f, 0.42f, u * u);

            SetBossLetterboxProgress(Mathf.SmoothStep(0f, 1f, u));
            if (canDriveCam)
            {
                float glide = Mathf.SmoothStep(0f, 1f, u * 0.55f);
                Vector3 focus = transform.position + Vector3.up * (1.22f * currentBossScale);
                Vector3 pos = ResolveClearTransitionCameraPosition(focus, Vector3.Lerp(savedCamPos, closeCamPos, glide));
                Quaternion rot = Quaternion.LookRotation((focus - pos).normalized, Vector3.up);
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, rot, glide);
                cam.fieldOfView = Mathf.Lerp(savedCamFov, 46f, glide);
            }
            yield return null;
        }
        Time.timeScale = 1f;

        // ── Phase 2: Stagger backward clutching head -> shockwave shriek + smooth scale up (1.5x -> 2.0x), keeping natural pale appearance! ──
        if (HasAnimatorParameter("Act2Unleash")) SetAnimatorTrigger("Act2Unleash");
        else SetAnimatorTrigger("Roar");
        wraithPoseMode = WraithPoseMode.Act2Stagger;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 1f;

        Vector3 staggerStart = transform.position;
        Vector3 staggerBackPos = staggerStart - faceDir * 2.1f;
        staggerBackPos = KeepOutsideAllBuildings(KeepOutsideBoatHull(staggerBackPos, BoatController.ActiveBoat, BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard));

        bool shriekFired = false;
        Vector3 camAtPhase2Start = cam != null ? cam.transform.position : closeCamPos;
        Quaternion rotAtPhase2Start = cam != null ? cam.transform.rotation : Quaternion.identity;
        float fovAtPhase2Start = cam != null ? cam.fieldOfView : 46f;
        Vector3 closeCamEnd = staggerBackPos + faceDir * (4.8f + act2Scale * 2.15f) - rightDir * (1.35f + act2Scale * 0.35f) + Vector3.up * (1.55f + act2Scale * 0.50f);
        closeCamEnd = ResolveClearTransitionCameraPosition(staggerBackPos + Vector3.up * (1.22f * act2Scale), closeCamEnd);

        const float act2AnimDur = 2.20f;
        float t = 0f;
        while (t < act2AnimDur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / act2AnimDur);
            SetBossLetterboxProgress(1f);

            // Smoothly grow boss from Act I (1.5x) -> Act II (2.0x), grounded cleanly at surfaceY!
            float growU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.15f) / 1.75f));
            ApplyBossScale(Mathf.Lerp(act2StartScale, act2Scale, growU));

            // Drive fluid clamped pose: Stagger+ClutchHead (0.0..0.85s) -> Shriek (0.85..1.75s) -> Relax smoothly back to Locomotion (1.75..2.20s)
            if (t < 0.85f)
            {
                wraithPoseMode = WraithPoseMode.Act2Stagger;
                wraithPoseProgress = Mathf.Clamp01(t / 0.85f);
                wraithPoseBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.20f));
            }
            else
            {
                wraithPoseMode = WraithPoseMode.Act2Shriek;
                wraithPoseProgress = Mathf.Clamp01((t - 0.85f) / (act2AnimDur - 0.85f));
                wraithPoseBlend = t < 1.72f ? 1f : Mathf.SmoothStep(1f, 0f, (t - 1.72f) / (act2AnimDur - 1.72f));
            }

            float staggerU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.85f));
            Vector3 curXZ = Vector3.Lerp(staggerStart, staggerBackPos, staggerU);
            curXZ = KeepOutsideAllBuildings(KeepOutsideBoatHull(curXZ, BoatController.ActiveBoat, BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard));
            float liveY = EvaluateSurfaceHeightAt(curXZ);
            transform.position = new Vector3(curXZ.x, liveY, curXZ.z);
            transform.rotation = Quaternion.Slerp(transform.rotation, facePlayerRot, 1f - Mathf.Exp(-8f * dt));

            // Keep natural pale spectral appearance (NEVER neon purple/magenta mesh tint!)
            ApplyBlendedBossAppearance(
                Color.white,
                new Color(0.03f, 0.045f, 0.06f),
                new Color(0.76f, 0.86f, 0.94f),
                1.40f);

            // Shockwave shriek peak (~0.85s): roar + dark environmental ripples & mist at her feet (HUD bar indicates Act II!)
            if (!shriekFired && t >= 0.85f)
            {
                shriekFired = true;
                PlayBreachRoar(0.95f);
                ShowCurrentActBossBar();

                float waveY = EvaluateSurfaceHeightAt(transform.position);
                Vector3 waveOrigin = new Vector3(transform.position.x, waveY + 0.08f, transform.position.z);
                SpawnTransientSplashRing(waveOrigin, 3.6f * act2Scale, 1.35f, new Color(0.46f, 0.28f, 0.50f, 0.85f), 0.22f);
                SpawnTransientSplashRing(waveOrigin, 2.6f * act2Scale, 1.05f, new Color(0.18f, 0.20f, 0.26f, 0.88f), 0.16f);
                SpawnMistDriftRing(waveOrigin + Vector3.up * 0.25f, new Color(0.10f, 0.11f, 0.15f, 0.82f), count: 28, duration: 2.0f);
                horrorOverlay?.PlaySpawnMistVfx(waveOrigin, isCrimson: false);
                SpawnWaterSprayBurst(waveOrigin, dropletCount: 18, upwardForce: 6.2f, spreadRadius: 3.6f,
                    customColor: new Color(0.20f, 0.24f, 0.30f, 0.85f));
            }

            if (canDriveCam)
            {
                float camEase = Mathf.SmoothStep(0f, 1f, u);
                float shakeAmp = (t >= 0.85f && t <= 1.65f) ? Mathf.Lerp(0.07f, 0.01f, (t - 0.85f) / 0.80f) : 0f;
                Vector3 focus = transform.position + Vector3.up * (1.20f * currentBossScale);
                Vector3 desiredPos = ResolveClearTransitionCameraPosition(focus, Vector3.Lerp(camAtPhase2Start, closeCamEnd, camEase) + Random.insideUnitSphere * shakeAmp);
                Quaternion desiredRot = Quaternion.LookRotation((focus - desiredPos).normalized, Vector3.up);
                cam.transform.position = desiredPos;
                cam.transform.rotation = Quaternion.Slerp(rotAtPhase2Start, desiredRot, Mathf.Clamp01(u * 2.2f));
                cam.fieldOfView = Mathf.Lerp(fovAtPhase2Start, 45f, camEase);
            }
            yield return null;
        }

        // Cleanly reset pose to neutral floating locomotion before resuming combat!
        ApplyBossScale(act2Scale);
        wraithPoseMode = WraithPoseMode.Locomotion;
        wraithPoseBlend = 0f;
        horrorOverlay?.SetSuppressMotion(false);
        ClearAllAnimatorTriggers();
        if (animator != null && animator.runtimeAnimatorController != null) animator.CrossFadeInFixedTime("Idle", 0.22f, 0);

        // ── Phase 3: Smoothly pull camera back behind the fisherman on the boat & retract letterbox (0.85s) ──
        ComputeCombatReturnFraming(savedCamPos, savedCamRot, out Vector3 returnPos, out Quaternion returnRot);
        Vector3 pullStartPos = cam != null ? cam.transform.position : returnPos;
        Quaternion pullStartRot = cam != null ? cam.transform.rotation : returnRot;
        float pullStartFov = cam != null ? cam.fieldOfView : savedCamFov;

        const float pullDur = 0.85f;
        t = 0f;
        while (t < pullDur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / pullDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);
            SetBossLetterboxProgress(1f - ease);

            if (canDriveCam)
            {
                Vector3 rawPullPos = Vector3.Lerp(pullStartPos, returnPos, ease);
                Vector3 pullFocus = transform.position + Vector3.up * (1.05f * currentBossScale);
                cam.transform.position = ease < 0.88f
                    ? ResolveClearTransitionCameraPosition(pullFocus, rawPullPos)
                    : rawPullPos;
                cam.transform.rotation = Quaternion.Slerp(pullStartRot, returnRot, ease);
                cam.fieldOfView = Mathf.Lerp(pullStartFov, savedCamFov, ease);
            }
            yield return null;
        }

        SetBossLetterboxProgress(0f);
        if (canDriveCam)
        {
            ReleaseTransitionCameraToOrbit(cam, orbitCam, orbitWasEnabled, returnPos, returnRot, savedCamFov);
        }

        DeadweightHUD.Instance?.ShowNotification(
            hasAct3Resurrection
                ? "<color=#FF9EC8><b>ACT II — UNLEASHED:</b> She shrieks across the water! Her speed surges—stay sharp!</color>"
                : "<color=#FFD8C8><b>PHASE II:</b> Her shroud tears away... Stay sharp!</color>",
            4.2f);

        nextLungeTime = Time.time + Mathf.Min(2.4f, act2LungeInterval * 0.7f);
        nextAttackTime = Time.time + 0.65f;
        isTransitioningAct = false;
    }

    /// <summary>Legacy compatibility alias for Act II transition.</summary>
    public void EnterPhase2WifeReveal() => EnterAct2Unleashed();

    /// <summary>
    /// Act II -> Act III Transition ("ACT III: RESURRECTED"):
    /// Smooth letterboxed camera tracks her collapse onto the water surface -> floats motionless for 2 seconds
    /// as the sunset fog briefly softens -> continuous 3-second resurrection animation (water turns blood-red,
    /// violent twitching, levitating upright with head tilted back, rising crimson embers & water droplets,
    /// smooth health bar refill) -> smooth camera glide back into combat framing.
    /// </summary>
    private IEnumerator Act3FakeDeathAndResurrectionRoutine()
    {
        isTransitioningAct = true;
        isLunging = false;
        SetAnimatorBool("IsLunging", false);
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 0f);

        CachePlayerReferences();

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
        Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        float savedCamFov = cam != null ? cam.fieldOfView : 60f;

        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = true;
            BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = true;
            cameraLockedByBreach = true;
            if (orbitCam != null) orbitCam.enabled = false;
        }

        Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - transform.position) : -transform.forward;
        toPlayer.y = 0f;
        Vector3 faceDir = toPlayer.sqrMagnitude > 0.001f ? toPlayer.normalized : transform.forward;
        Quaternion facePlayerRot = Quaternion.LookRotation(faceDir, Vector3.up);
        Vector3 rightDir = Vector3.Cross(Vector3.up, faceDir).normalized;

        // ── Phase 1: Collapse smoothly onto the water surface ("DEFEATED...?") (1.50s) ──
        SetAnimatorTrigger("FakeDeath");
        horrorOverlay?.SetSuppressMotion(true);
        wraithPoseMode = WraithPoseMode.FakeDeathFloat;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 1f;
        DeadweightHUD.Instance?.UpdateBossBar(0f, currentActMaxHealth);
        DeadweightHUD.Instance?.SetBossBarAccent(new Color(0.42f, 0.44f, 0.48f, 0.88f), "THE DROWNING ECHO  —  DEFEATED...?");

        Color collapseStartTint = currentTintColor;
        Color collapseStartEmis = currentEmissionColor;
        Color collapseStartLight = currentLightColor;
        float collapseStartLightInt = currentLightIntensity;

        float act3StartScale = currentBossScale;
        Vector3 bossAnchorXZ = KeepOutsideAllBuildings(KeepOutsideBoatHull(transform.position, BoatController.ActiveBoat, BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard));
        Vector3 collapseFocusRef = bossAnchorXZ + Vector3.up * (0.95f * act3StartScale);
        Vector3 collapseCamTarget = ResolveClearTransitionCameraPosition(
            collapseFocusRef,
            bossAnchorXZ + faceDir * (4.8f + act3StartScale * 2.15f) + rightDir * (1.9f + act3StartScale * 0.40f) + Vector3.up * (1.85f + act3StartScale * 0.65f));
        bool hitWaterSplash = false;

        const float collapseDur = 1.50f;
        float t = 0f;
        while (t < collapseDur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / collapseDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);
            wraithPoseProgress = ease;

            SetBossLetterboxProgress(Mathf.Clamp01(t / 0.50f));

            float waveY = EvaluateSurfaceHeightAt(bossAnchorXZ);
            transform.position = new Vector3(bossAnchorXZ.x, Mathf.Lerp(transform.position.y, waveY, 1f - Mathf.Exp(-5.5f * dt)), bossAnchorXZ.z);
            transform.rotation = Quaternion.Slerp(transform.rotation, facePlayerRot, 1f - Mathf.Exp(-5f * dt));

            if (!hitWaterSplash && u >= 0.72f)
            {
                hitWaterSplash = true;
                SpawnTransientSplashRing(new Vector3(bossAnchorXZ.x, waveY + 0.06f, bossAnchorXZ.z), 2.0f * act3StartScale, 1.35f, new Color(0.74f, 0.80f, 0.88f, 0.78f), 0.14f);
                if (IsOverWater(bossAnchorXZ))
                {
                    SpawnWaterSprayBurst(new Vector3(bossAnchorXZ.x, waveY + 0.05f, bossAnchorXZ.z), dropletCount: 14, upwardForce: 3.4f, spreadRadius: 2.5f);
                }
            }

            // Keep her natural pale drowned appearance (no colored skin tinting)
            ApplyBlendedBossAppearance(
                Color.white,
                Color.Lerp(collapseStartEmis, new Color(0.02f, 0.028f, 0.038f), ease),
                Color.Lerp(collapseStartLight, new Color(0.62f, 0.70f, 0.80f), ease),
                Mathf.Lerp(collapseStartLightInt, 0.65f, ease));

            if (canDriveCam)
            {
                Vector3 focus = transform.position + Vector3.up * (Mathf.Lerp(1.12f, 0.35f, ease) * act3StartScale);
                Vector3 camPos = ResolveClearTransitionCameraPosition(focus, Vector3.Lerp(savedCamPos, collapseCamTarget, ease));
                Quaternion rot = Quaternion.LookRotation((focus - camPos).normalized, Vector3.up);
                cam.transform.position = camPos;
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, rot, ease);
                cam.fieldOfView = Mathf.Lerp(savedCamFov, 48f, ease);
            }
            yield return null;
        }

        // ── Phase 2: Motionless floating for 2.0 seconds while sunset fog briefly softens ──
        InsanityManager insanityMgr = InsanityManager.Instance;
        BlackwaterAtmospherePresets.AtmosphereState softenedAtmo = BlackwaterAtmospherePresets.CreateHeroSunset();
        if (insanityMgr != null)
        {
            softenedAtmo = insanityMgr.GetCurrentBaseAtmosphereState();
            softenedAtmo.fogDensity *= 0.42f;
            softenedAtmo.hazeStrength *= 0.48f;
            softenedAtmo.fogColor = Color.Lerp(softenedAtmo.fogColor, new Color(0.72f, 0.46f, 0.34f, 1f), 0.55f);
            softenedAtmo.sunLightIntensity *= 1.18f;
        }

        Vector3 floatCamEnd = ResolveClearTransitionCameraPosition(
            bossAnchorXZ + Vector3.up * (0.45f * act3StartScale),
            bossAnchorXZ + faceDir * (4.6f + act3StartScale * 2.05f) + rightDir * (0.95f + act3StartScale * 0.25f) + Vector3.up * (1.85f + act3StartScale * 0.52f));
        Vector3 floatCamStart = cam != null ? cam.transform.position : collapseCamTarget;

        const float floatWaitDur = 2.00f;
        t = 0f;
        float nextCalmRipple = 0.25f;
        while (t < floatWaitDur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / floatWaitDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);
            wraithPoseProgress = 1f;

            float waveY = EvaluateSurfaceHeightAt(bossAnchorXZ);
            transform.position = new Vector3(bossAnchorXZ.x, waveY, bossAnchorXZ.z);

            if (t >= nextCalmRipple)
            {
                nextCalmRipple += 0.65f;
                SpawnTransientSplashRing(new Vector3(bossAnchorXZ.x, waveY + 0.05f, bossAnchorXZ.z), 1.9f * act3StartScale, 1.35f, new Color(0.78f, 0.82f, 0.86f, 0.42f), 0.08f);
            }

            float fogSoftWeight = Mathf.Sin(u * Mathf.PI * 0.82f);
            insanityMgr?.SetCinematicAtmosphereOverride(softenedAtmo, fogSoftWeight * 0.85f, filmGrain: 0f, waveCalm: fogSoftWeight * 0.30f);

            if (canDriveCam)
            {
                Vector3 focus = transform.position + Vector3.up * (0.35f * act3StartScale);
                Vector3 camPos = ResolveClearTransitionCameraPosition(focus, Vector3.Lerp(floatCamStart, floatCamEnd, ease));
                Quaternion rot = Quaternion.LookRotation((focus - camPos).normalized, Vector3.up);
                cam.transform.position = camPos;
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, rot, 1f - Mathf.Exp(-5.5f * dt));
                cam.fieldOfView = Mathf.Lerp(48f, 46f, ease);
            }
            yield return null;
        }

        // ── Phase 3: Continuous 3.0-Second Resurrection + Scale-Up (2.0x -> 2.5x) ──
        currentAct = 3;
        isPhase2 = true;
        currentActMaxHealth = Mathf.Max(800f, act3RegenHealth);
        // Brief dramatic music duck + deep sub-boom + blood-curdling echoing banshee shriek as Act III resurrection begins
        DeadweightAudioManager.Instance?.TriggerMusicDuck(0.20f, 2.2f);
        DeadweightAudioManager.Instance?.EnterBossFightMusic(3, 0.65f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BossShockwave, 0.96f, 0.03f, 0.04f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BossBreachScream, 0.98f, 0.03f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.BossShriek, 0.85f, 0.04f, 0.03f);
        SetAnimatorInt("ActIndex", 3);
        SetAnimatorTrigger("Resurrect");
        wraithPoseMode = WraithPoseMode.ResurrectLevitate;
        wraithPoseProgress = 0f;
        wraithPoseBlend = 1f;

        DeadweightHUD.Instance?.ShowBossBar(act3DisplayName, 0f, currentActMaxHealth);
        DeadweightHUD.Instance?.SetBossBarAccent(new Color(1.0f, 0.06f, 0.14f, 1f), act3DisplayName);

        BlackwaterAtmospherePresets.AtmosphereState bloodResAtmo = BlackwaterAtmospherePresets.CreateBloodSunset();
        bloodResAtmo.waterDeep = new Color(0.24f, 0.015f, 0.02f, 1f);
        bloodResAtmo.waterShallow = new Color(0.42f, 0.03f, 0.04f, 1f);
        bloodResAtmo.fogColor = new Color(0.30f, 0.05f, 0.06f, 1f);
        bloodResAtmo.hazeStrength = 0.86f;

        Color resStartEmis = currentEmissionColor;
        Color resStartLight = currentLightColor;
        float resStartLightInt = currentLightIntensity;

        // Keep Boss's natural pale drowned look (no red body tint!) — environmental water & foot mist carry the phase mood.
        Color act3NaturalEmis = new Color(0.035f, 0.045f, 0.06f);
        Color act3NaturalLight = new Color(0.78f, 0.86f, 0.94f);
        float act3NaturalLightInt = 1.55f;

        // Frame her 2.5x silhouette clearly with obstacle/head collision avoidance
        Vector3 resCamStart = cam != null ? cam.transform.position : floatCamEnd;
        Vector3 resCamLowHero = ResolveClearTransitionCameraPosition(
            bossAnchorXZ + Vector3.up * (1.15f * act3Scale),
            bossAnchorXZ + faceDir * (5.2f + act3Scale * 2.25f) - rightDir * (1.35f + act3Scale * 0.30f) + Vector3.up * (1.55f + act3Scale * 0.36f));

        bool roarPlayed = false;
        float nextEmberBurst = 0.15f;
        float nextBloodRing = 0.08f;

        const float resDuration = 3.00f;
        t = 0f;
        while (t < resDuration)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / resDuration);
            float ease = Mathf.SmoothStep(0f, 1f, u);

            // Smoothly scale up from Act II (2.0x) -> Act III (2.5x) while feet stay anchored cleanly at surfaceY!
            float scaleGrowU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 2.25f));
            ApplyBossScale(Mathf.Lerp(act3StartScale, act3Scale, scaleGrowU));

            // Keep boss cleanly clear of boat hull & buildings as she expands to 2.5x
            bossAnchorXZ = KeepOutsideAllBuildings(KeepOutsideBoatHull(bossAnchorXZ, BoatController.ActiveBoat, BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard));

            // Pose smoothly transitions through twitch -> levitate upright head-back -> cleanly lower arms back to relaxed hanging sides!
            wraithPoseProgress = u;
            wraithPoseBlend = u < 0.82f ? 1f : Mathf.SmoothStep(1f, 0f, (u - 0.82f) / 0.18f);

            float waveY = EvaluateSurfaceHeightAt(bossAnchorXZ);

            float levitateLift = 0f;
            Vector3 twitchJitter = Vector3.zero;
            if (t < 0.85f)
            {
                float twU = t / 0.85f;
                float spasm = Mathf.Sin(t * 48f) * Mathf.Lerp(0.03f, 0.12f, twU);
                twitchJitter = rightDir * spasm;
                levitateLift = Mathf.Lerp(0f, 0.24f, twU * twU);
            }
            else if (t < 2.35f)
            {
                float lvU = Mathf.Clamp01((t - 0.85f) / 1.50f);
                levitateLift = Mathf.Lerp(0.24f, 1.35f, Mathf.SmoothStep(0f, 1f, lvU));
                if (!roarPlayed && t >= 1.05f)
                {
                    roarPlayed = true;
                    PlayBreachRoar(1.0f);
                    horrorOverlay?.PlaySpawnMistVfx(transform.position, isCrimson: false);
                }
            }
            else
            {
                float landU = Mathf.Clamp01((t - 2.35f) / 0.65f);
                levitateLift = Mathf.Lerp(1.35f, 0f, Mathf.SmoothStep(0f, 1f, landU));
            }

            transform.position = new Vector3(bossAnchorXZ.x, waveY + levitateLift, bossAnchorXZ.z) + twitchJitter;
            transform.rotation = facePlayerRot;

            // Environmental cues: subtle dark crimson water pool & rising mist at her feet (body stays natural pale!)
            float bloodFactor = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.15f));
            Shader.SetGlobalVector(PropGlobalBloodPool, new Vector4(bossAnchorXZ.x, waveY, bossAnchorXZ.z, bloodFactor));
            insanityMgr?.SetCinematicAtmosphereOverride(bloodResAtmo, bloodFactor * 0.58f, filmGrain: 0f, waveCalm: 0f);

            if (t >= nextEmberBurst)
            {
                nextEmberBurst += 0.26f;
                SpawnRisingCrimsonEmbersAndDroplets(
                    new Vector3(bossAnchorXZ.x, waveY + 0.08f, bossAnchorXZ.z),
                    count: 14,
                    duration: 1.65f);
            }
            if (t >= nextBloodRing)
            {
                nextBloodRing += 0.44f;
                SpawnTransientSplashRing(
                    new Vector3(bossAnchorXZ.x, waveY + 0.06f, bossAnchorXZ.z),
                    Mathf.Lerp(1.8f, 3.2f, u) * currentBossScale,
                    1.35f,
                    new Color(0.55f, 0.08f, 0.12f, 0.78f),
                    0.16f);
            }

            ApplyBlendedBossAppearance(
                Color.white,
                Color.Lerp(resStartEmis, act3NaturalEmis, ease),
                Color.Lerp(resStartLight, act3NaturalLight, ease),
                Mathf.Lerp(resStartLightInt, act3NaturalLightInt, ease));

            currentHealth = Mathf.Lerp(0f, currentActMaxHealth, ease);
            DeadweightHUD.Instance?.UpdateBossBar(currentHealth, currentActMaxHealth);

            if (canDriveCam)
            {
                float shake = t < 0.85f ? 0.03f : (t < 2.25f ? 0.045f : 0.015f);
                Vector3 focus = transform.position + Vector3.up * (Mathf.Lerp(0.35f, 1.18f, ease) * currentBossScale);
                Vector3 camPos = ResolveClearTransitionCameraPosition(focus, Vector3.Lerp(resCamStart, resCamLowHero, ease) + Random.insideUnitSphere * shake);
                Quaternion rot = Quaternion.LookRotation((focus - camPos).normalized, Vector3.up);
                cam.transform.position = camPos;
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, rot, 1f - Mathf.Exp(-7.0f * dt));
                cam.fieldOfView = Mathf.Lerp(46f, 50f, ease);
            }
            yield return null;
        }

        // Cleanly reset pose to neutral floating locomotion at full 2.5x scale!
        ApplyBossScale(act3Scale);
        wraithPoseMode = WraithPoseMode.Locomotion;
        wraithPoseBlend = 0f;
        horrorOverlay?.SetSuppressMotion(false);
        ClearAllAnimatorTriggers();
        if (animator != null && animator.runtimeAnimatorController != null) animator.CrossFadeInFixedTime("Idle", 0.22f, 0);
        currentHealth = currentActMaxHealth;
        DeadweightHUD.Instance?.UpdateBossBar(currentHealth, currentActMaxHealth);

        // ── Phase 4: Glide camera smoothly back into combat framing & retract letterbox (0.90s) ──
        ComputeCombatReturnFraming(savedCamPos, savedCamRot, out Vector3 returnPos, out Quaternion returnRot);
        Vector3 pullStartPos = cam != null ? cam.transform.position : returnPos;
        Quaternion pullStartRot = cam != null ? cam.transform.rotation : returnRot;
        float pullStartFov = cam != null ? cam.fieldOfView : savedCamFov;

        const float pullDur = 0.90f;
        t = 0f;
        while (t < pullDur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / pullDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);

            SetBossLetterboxProgress(1f - ease);
            Shader.SetGlobalVector(PropGlobalBloodPool, new Vector4(bossAnchorXZ.x, BlackwaterWaterPhysics.BaseWaterY, bossAnchorXZ.z, Mathf.Lerp(1f, 0.35f, ease)));
            insanityMgr?.SetCinematicAtmosphereOverride(bloodResAtmo, Mathf.Lerp(0.58f, 0f, ease), filmGrain: 0f, waveCalm: 0f);

            if (canDriveCam)
            {
                Vector3 rawPullPos = Vector3.Lerp(pullStartPos, returnPos, ease);
                Vector3 pullFocus = transform.position + Vector3.up * (1.05f * currentBossScale);
                cam.transform.position = ease < 0.88f
                    ? ResolveClearTransitionCameraPosition(pullFocus, rawPullPos)
                    : rawPullPos;
                cam.transform.rotation = Quaternion.Slerp(pullStartRot, returnRot, ease);
                cam.fieldOfView = Mathf.Lerp(pullStartFov, savedCamFov, ease);
            }
            yield return null;
        }

        SetBossLetterboxProgress(0f);
        insanityMgr?.ClearCinematicAtmosphereOverride();
        // Keep a subtle crimson aura stain on the water fading out over 3s once combat resumes
        StartCoroutine(FadeOutBloodWaterPoolRoutine(bossAnchorXZ, 0.35f, 3.0f));

        if (canDriveCam)
        {
            ReleaseTransitionCameraToOrbit(cam, orbitCam, orbitWasEnabled, returnPos, returnRot, savedCamFov);
        }

        DeadweightHUD.Instance?.ShowNotification(
            "<color=#FF3A44><b>ACT III — RESURRECTED:</b> She rises from the blood-red water — FIGHT FOR YOUR LIFE!</color>",
            4.5f);

        nextLungeTime = Time.time + 1.45f;
        nextAttackTime = Time.time + 0.60f;
        isTransitioningAct = false;
    }

    private IEnumerator FadeOutBloodWaterPoolRoutine(Vector3 center, float startIntensity, float duration)
    {
        float t = 0f;
        while (t < duration && !isDefeated)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            Shader.SetGlobalVector(PropGlobalBloodPool, new Vector4(center.x, BlackwaterWaterPhysics.BaseWaterY, center.z, Mathf.Lerp(startIntensity, 0f, u)));
            yield return null;
        }
        Shader.SetGlobalVector(PropGlobalBloodPool, Vector4.zero);
    }

    /// <summary>
    /// Prepares His Wife's natural human model (Actor_TheWife) as a child with its Animator initialized
    /// cleanly (zero T-pose!) so CutsceneDialogueManager can perform the continuous Boss-to-Wife transformation.
    /// </summary>
    public GameObject EnsureCutsceneWifeModelPrepared(bool initiallyVisible)
    {
        isPhase2 = true;
        if (cutsceneWifeModel == null)
        {
            GameObject wifeActor = Resources.Load<GameObject>("Deadweight/Characters/Actor_TheWife");
            if (wifeActor != null)
            {
                cutsceneWifeModel = Instantiate(wifeActor, transform);
                cutsceneWifeModel.name = "Cutscene_TheWifeModel";
                cutsceneWifeModel.transform.localPosition = Vector3.zero;
                cutsceneWifeModel.transform.localRotation = Quaternion.identity;
                cutsceneWifeModel.transform.localScale = Vector3.one;

                Animator wifeAnim = cutsceneWifeModel.GetComponentInChildren<Animator>(true);
                if (wifeAnim != null)
                {
                    wifeAnim.applyRootMotion = false;
                    wifeAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    wifeAnim.Rebind();
                    wifeAnim.Update(0.05f);
                }
            }
        }
        if (cutsceneWifeModel != null)
        {
            // Guarantee the human Wife model ALWAYS renders with full skin, hair, and clothing textures (never flat grey-white!)
            Texture2D wifeAlbedo = Resources.Load<Texture2D>("Deadweight/Characters/TheWife_Albedo");
#if UNITY_EDITOR
            if (wifeAlbedo == null)
            {
                wifeAlbedo = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Deadweight/Models/Characters/Textures/TheWife.png");
            }
#endif
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            foreach (Renderer r in cutsceneWifeModel.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))) continue;
                Material[] mats = r.materials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null) continue;
                    if (urpLit != null && (mat.shader == null || mat.shader.name.Contains("Error") || mat.shader.name.Contains("Unlit") || mat.shader.name == "Standard"))
                    {
                        Texture existingTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : (mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null);
                        mat.shader = urpLit;
                        if (existingTex != null)
                        {
                            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", existingTex);
                            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", existingTex);
                        }
                    }

                    Texture curTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : (mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null);
                    if (curTex == null && wifeAlbedo != null)
                    {
                        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", wifeAlbedo);
                        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", wifeAlbedo);
                    }

                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.16f);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
                }
            }
            cutsceneWifeModel.SetActive(initiallyVisible);
        }
        return cutsceneWifeModel;
    }

    public void SetBossMonsterVisible(bool visible)
    {
        if (bossMonsterModel != null) bossMonsterModel.SetActive(visible);
    }

    public void SetCutsceneWifeVisible(bool visible)
    {
        if (cutsceneWifeModel != null)
        {
            cutsceneWifeModel.SetActive(visible);
            if (visible)
            {
                Animator wifeAnim = cutsceneWifeModel.GetComponentInChildren<Animator>(true);
                if (wifeAnim != null)
                {
                    wifeAnim.applyRootMotion = false;
                    wifeAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    wifeAnim.Update(0.02f);
                }
            }
        }
    }

    public void SetBossVisualGlow(Color tint, Color emission, Color lightColor, float lightIntensity)
    {
        ApplyBlendedBossAppearance(tint, emission, lightColor, lightIntensity);
    }

    public void ReleaseHandoffLetterboxToCutscene()
    {
        handoffLetterboxToEnding1 = false;
        if (bossLetterboxRoot != null)
        {
            bossLetterboxRoot.SetActive(false);
        }
        if (cameraLockedByBreach)
        {
            cameraLockedByBreach = false;
        }
    }

    /// <summary>
    /// Reveals His Wife's true human appearance for the emotional Truth Cutscene after final defeat
    /// (while keeping the terrifying BossMonster model active during the actual combat fight).
    /// </summary>
    public void ForceRevealPhase2WifeFace()
    {
        EnsureCutsceneWifeModelPrepared(initiallyVisible: true);
        if (bossMonsterModel != null) bossMonsterModel.SetActive(false);

        if (bossFaceLight != null)
        {
            bossFaceLight.transform.localPosition = new Vector3(0.48f, 1.64f, 1.24f);
            bossFaceLight.color = new Color(1.0f, 0.86f, 0.66f);
            bossFaceLight.intensity = 0.65f;
            bossFaceLight.range = 4.6f;
        }
        RefreshCachedRenderers();
    }

    private void BuildAppearanceRig()
    {
        Transform legacyVeil = transform.Find("Veil");
        if (legacyVeil != null) legacyVeil.gameObject.SetActive(false);

        Transform charModel = transform.Find("CharacterModel");
        bossMonsterModel = charModel != null ? charModel.gameObject : null;
        hasCustomCharacterModel = bossMonsterModel != null || GetComponentInChildren<SkinnedMeshRenderer>(true) != null;

        Vector3 headLocalPos = new Vector3(0f, 1.92f, 0f);
        if (animator != null && animator.isHuman)
        {
            Transform hb = animator.GetBoneTransform(HumanBodyBones.Head);
            if (hb != null) headLocalPos = transform.InverseTransformPoint(hb.position);
        }

        GameObject lightObj = new GameObject("BossFaceAuraLight");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.localPosition = new Vector3(0f, headLocalPos.y + 0.08f, 0.95f);
        bossFaceLight = lightObj.AddComponent<Light>();
        bossFaceLight.type = LightType.Point;
        bossFaceLight.range = 8.5f;

        ApplyActVisualState(act: 1);
    }

    private void ApplyActVisualState(int act)
    {
        // Keep the Boss's natural pale drowned/spectral appearance across ALL 3 acts!
        // Never tint her skin/clothes neon purple or solid red — only HUD boss bar & subtle environmental cues signal phases.
        Color lightCol = new Color(0.76f, 0.86f, 0.94f);
        float lightInt = act >= 3 ? 1.55f : (act == 2 ? 1.40f : 1.25f);
        Color tint = Color.white;
        Color emission = new Color(0.03f, 0.045f, 0.06f);

        ApplyBlendedBossAppearance(tint, emission, lightCol, lightInt);
        RefreshCachedRenderers();
    }

    private void ApplyBlendedBossAppearance(Color tint, Color emission, Color lightColor, float lightIntensity)
    {
        currentTintColor = tint;
        currentEmissionColor = emission;
        currentLightColor = lightColor;
        currentLightIntensity = lightIntensity;

        if (bossFaceLight != null)
        {
            bossFaceLight.color = lightColor;
            bossFaceLight.intensity = lightIntensity;
        }

        Transform modelRoot = bossMonsterModel != null ? bossMonsterModel.transform : transform;
        foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))) continue;
            if (cutsceneWifeModel != null && r.transform.IsChildOf(cutsceneWifeModel.transform)) continue;
            Material mat = r.material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission);
        }
    }

    private void OnDefeated()
    {
        if (isDefeated) return;
        isDefeated = true;
        isLunging = false;
        isPerformingTelegraphedAttack = false;
        isBreachingIntro = false;
        isTransitioningAct = false;
        ActiveBosses.Remove(this);
        ResetCombatCameraZoom();
        Shader.SetGlobalVector(PropGlobalBloodPool, Vector4.zero);

        bool isEnding1ClearWaters = InsanityManager.Instance == null || InsanityManager.Instance.SanityPercent >= 50f;
        horrorOverlay?.SetSuppressMotion(true);
        PlayDeathAudio();

        if (isEnding1ClearWaters)
        {
            // Ending 1: immediately relax posture (lower arms naturally to sides, upright calm stance — ZERO arm locked up!)
            BeginRevelationRelaxation();
        }
        else
        {
            // Ending 2: also relax posture cleanly so she dissolves peacefully into morning sea mist instead of snapping into a jarring collapse
            BeginRevelationRelaxation();
        }

        DeadweightHUD.Instance?.HideBossBar();
        IsAnyBossDying = true;

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        StartCoroutine(FinalDeathSequenceRoutine());
    }

    private IEnumerator FinalDeathSequenceRoutine()
    {
        bool isEnding1ClearWaters = InsanityManager.Instance == null || InsanityManager.Instance.SanityPercent >= 50f;

        if (isEnding1ClearWaters)
        {
            // Seamless Ending 1 transition into letterbox cinematic mode WITHOUT cutting to black!
            Camera cam = Camera.main;
            ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
            bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
            if (canDriveCam)
            {
                BlackwaterInputGuard.IsCameraTransitionActive = true;
                BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
                cameraLockedByBreach = true;
                handoffLetterboxToEnding1 = true;
                if (orbitCam != null) orbitCam.enabled = false;
            }

            Quaternion startCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float startCamFov = cam != null ? cam.fieldOfView : 60f;
            Quaternion startBossRot = transform.rotation;
            Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - transform.position) : -transform.forward;
            toPlayer.y = 0f;
            Quaternion uprightFaceRot = toPlayer.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up) : Quaternion.identity;

            // Smoothly plant her feet at y = waterSurfaceY and relax her colossal silhouette while letterbox slides in
            const float relaxBeatDur = 1.15f;
            float t = 0f;
            while (t < relaxBeatDur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float u = Mathf.Clamp01(t / relaxBeatDur);
                float ease = Mathf.SmoothStep(0f, 1f, u);
                wraithPoseProgress = ease;

                SetBossLetterboxProgress(Mathf.Clamp01(t / 0.55f));

                float waveY = IsOverWater(transform.position)
                    ? BlackwaterWaterPhysics.SampleWaveHeight(transform.position)
                    : EvaluateSurfaceHeightAt(transform.position);
                transform.position = new Vector3(transform.position.x, Mathf.Lerp(transform.position.y, waveY, 1f - Mathf.Exp(-6.0f * dt)), transform.position.z);
                transform.rotation = Quaternion.Slerp(startBossRot, uprightFaceRot, ease);

                if (canDriveCam)
                {
                    Vector3 focus = transform.position + Vector3.up * (1.18f * currentBossScale);
                    Quaternion lookRot = Quaternion.LookRotation((focus - cam.transform.position).normalized, Vector3.up);
                    cam.transform.rotation = Quaternion.Slerp(startCamRot, lookRot, ease * 0.85f);
                    cam.fieldOfView = Mathf.Lerp(startCamFov, 52f, ease);
                }
                yield return null;
            }

            SetBossLetterboxProgress(1f);
            IsAnyBossDying = false;

            if (InsanityManager.Instance != null)
            {
                InsanityManager.Instance.NotifyBossDefeated(this);
            }
            else if (CutsceneDialogueManager.Instance != null)
            {
                CutsceneDialogueManager.Instance.StartTruthCutscene(this);
            }
            else
            {
                VanishAfterCutscene();
            }
            yield break;
        }

        // Ending 2 ("The Pill's Lie"): smoothly dissolve crimson silhouette into pale sea mist under rising morning sunlight
        {
            Camera cam = Camera.main;
            ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
            bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
            if (canDriveCam)
            {
                BlackwaterInputGuard.IsCameraTransitionActive = true;
                BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
                cameraLockedByBreach = true;
                if (orbitCam != null) orbitCam.enabled = false;
            }

            // Spawn soft pale sea mist rising around her dissolving figure
            GameObject seaMistVfx = SpawnEnding2SeaMistVfx(transform.position);
            activeEnding2SeaMistVfx = seaMistVfx;
            horrorOverlay?.PlayDeathDissolveVfx(transform.position, isCrimson: false);

            // Create a morning-light white fade overlay so the scene blooms cleanly into Ending 2's sunny pier
            GameObject fadeCanvasObj = new GameObject("BossEnding2MorningFadeCanvas");
            activeEnding2FadeCanvas = fadeCanvasObj;
            Canvas fadeCanvas = fadeCanvasObj.AddComponent<Canvas>();
            fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            fadeCanvas.sortingOrder = 490;
            GameObject fadeImgObj = new GameObject("MorningFadeImage");
            fadeImgObj.transform.SetParent(fadeCanvasObj.transform, false);
            UnityEngine.UI.Image morningFade = fadeImgObj.AddComponent<UnityEngine.UI.Image>();
            morningFade.raycastTarget = false;
            morningFade.color = new Color(0.99f, 0.97f, 0.92f, 0f);
            RectTransform fadeRt = fadeImgObj.GetComponent<RectTransform>();
            fadeRt.anchorMin = Vector2.zero;
            fadeRt.anchorMax = Vector2.one;
            fadeRt.offsetMin = Vector2.zero;
            fadeRt.offsetMax = Vector2.zero;

            InsanityManager insanityMgr = InsanityManager.Instance;
            BlackwaterAtmospherePresets.AtmosphereState morningTarget = BlackwaterAtmospherePresets.CreatePeacefulDawn();
            morningTarget.sunLightIntensity = 1.55f;
            morningTarget.skyExposure = 1.24f;
            morningTarget.fogDensity = 0.008f;

            Vector3 startPos = transform.position;
            Vector3 startScale = transform.localScale;
            Quaternion startCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float startCamFov = cam != null ? cam.fieldOfView : 60f;
            Color startTint = Color.white;
            Color mistTint = new Color(0.94f, 0.96f, 0.99f, 1f);
            Color startEmis = currentEmissionColor;
            Color mistEmis = new Color(0.32f, 0.36f, 0.40f);

            const float dissolveDur = 2.45f;
            float t = 0f;
            while (t < dissolveDur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float u = Mathf.Clamp01(t / dissolveDur);
                float ease = Mathf.SmoothStep(0f, 1f, u);
                wraithPoseProgress = ease;

                SetBossLetterboxProgress(Mathf.Clamp01(t / 0.50f));

                // Dissolve natural pale spectral figure into sea mist & settle gently into the calming ocean
                ApplyBlendedBossAppearance(
                    Color.Lerp(startTint, mistTint, ease),
                    Color.Lerp(startEmis, mistEmis, ease) * (1f - ease * 0.65f),
                    Color.Lerp(currentLightColor, new Color(1.0f, 0.96f, 0.88f), ease),
                    Mathf.Lerp(currentLightIntensity, 0.25f, ease));

                float sinkY = Mathf.Lerp(0f, -1.65f * Mathf.Max(1f, currentBossScale * 0.32f), ease * ease);
                transform.position = startPos + Vector3.up * sinkY;
                float shrinkMul = Mathf.Lerp(1f, 0.42f, ease * ease);
                transform.localScale = new Vector3(startScale.x * shrinkMul, startScale.y * Mathf.Lerp(1f, 0.72f, ease), startScale.z * shrinkMul);

                insanityMgr?.SetCinematicAtmosphereOverride(morningTarget, ease, filmGrain: 0f, waveCalm: ease);

                if (canDriveCam)
                {
                    Vector3 focus = startPos + Vector3.up * (1.10f * currentBossScale * (1f - ease * 0.35f));
                    Quaternion lookRot = Quaternion.LookRotation((focus - cam.transform.position).normalized, Vector3.up);
                    cam.transform.rotation = Quaternion.Slerp(startCamRot, lookRot, ease * 0.75f);
                    cam.fieldOfView = Mathf.Lerp(startCamFov, 54f, ease);
                }

                // Wash smoothly into warm morning sunlight over the final 1.15s
                float fadeU = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 1.0f, u));
                morningFade.color = new Color(0.99f, 0.97f, 0.92f, fadeU);

                yield return null;
            }

            morningFade.color = new Color(0.99f, 0.97f, 0.92f, 1f);
            SetBossLetterboxProgress(0f);
            if (bossLetterboxRoot != null) bossLetterboxRoot.SetActive(false);
            if (seaMistVfx != null) Destroy(seaMistVfx);
            activeEnding2SeaMistVfx = null;

            // Release camera lock cleanly before Ending 2 cutscene takes over from white morning light
            cameraLockedByBreach = false;
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            insanityMgr?.ClearCinematicAtmosphereOverride();

            IsAnyBossDying = false;
            if (InsanityManager.Instance != null)
            {
                // NotifyBossDefeated synchronously starts GraveEpilogueCutscene which raises its own white morning fade!
                InsanityManager.Instance.NotifyBossDefeated(this);
            }
            else
            {
                VanishAfterCutscene();
            }

            // Destroy our transition canvas immediately so it can NEVER remain stuck on screen if Boss is destroyed!
            if (fadeCanvasObj != null) Destroy(fadeCanvasObj);
            activeEnding2FadeCanvas = null;
        }
    }

    private static GameObject SpawnEnding2SeaMistVfx(Vector3 center)
    {
        GameObject obj = new GameObject("BossEnding2SeaMistVfx");
        obj.transform.position = new Vector3(center.x, BlackwaterWaterPhysics.BaseWaterY + 0.4f, center.z);
        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.9f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.90f, 0.94f, 0.98f, 0.42f),
            new Color(1.0f, 0.97f, 0.90f, 0.34f));
        main.gravityModifier = -0.14f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 140;

        var emission = ps.emission;
        emission.rateOverTime = 55f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 32f;
        shape.radius = 2.6f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 0.95f, 1.0f), 0f), new GradientColorKey(new Color(1.0f, 0.98f, 0.92f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer r = obj.GetComponent<ParticleSystemRenderer>();
        if (r != null)
        {
            Shader s = Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit");
            if (s != null)
            {
                Material m = new Material(s);
                r.sharedMaterial = m;
            }
        }

        ps.Play();
        return obj;
    }

    public void VanishAfterCutscene()
    {
        StartCoroutine(FadeOutAndDestroy());
    }

    private IEnumerator FadeOutAndDestroy()
    {
        horrorOverlay?.PlayDeathDissolveVfx(transform.position, isCrimson: false);
        Vector3 startPos = transform.position;
        Vector3 startScale = transform.localScale;
        float duration = 1.35f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);
            float ease = u * u;
            transform.position = startPos + Vector3.down * (ease * 1.1f);
            transform.localScale = Vector3.Lerp(startScale, startScale * 0.15f, ease);
            yield return null;
        }
        Destroy(gameObject);
    }

    private IEnumerator HitFlashRoutine()
    {
        // Brief subtle pale impact shimmer without overriding her natural look with solid red
        Color flash = new Color(1.0f, 0.88f, 0.86f, 1f);
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] == null) continue;
            Material mat = cachedRenderers[i].material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", flash);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", flash);
        }

        yield return new WaitForSeconds(0.06f);

        if (!isDefeated)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                if (cachedRenderers[i] == null) continue;
                Material mat = cachedRenderers[i].material;
                Color restore = Color.white;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", restore);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", restore);
            }
        }
    }

    // -------------------------------------------------------------------------
    // GROUND / WATER HEIGHT & SPLASH VFX HELPERS
    // -------------------------------------------------------------------------
    private bool IsOverWater(Vector3 position)
    {
        if (position.z < BlackwaterWaterPhysics.ShorelineZ - 0.5f) return false;
        return !TryFindDryGroundHeight(position, out _);
    }

    private float EvaluateSurfaceHeightAt(Vector3 position)
    {
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(position);
        if (TryFindDryGroundHeight(position, out float dryY))
        {
            return Mathf.Max(waveY, dryY + 0.04f);
        }
        return waveY;
    }

    private Vector3 SnapToGroundOrWater(Vector3 position)
    {
        // Continuous dynamic surface tracking: surfaceY = max(waterSurfaceY, groundOrPierY)
        // Smoothly rises from ocean water onto Blackwater Pier & island terrain without sinking into ground!
        float surfaceY = EvaluateSurfaceHeightAt(position);
        float scaleT = Mathf.InverseLerp(act1Scale, act3Scale, currentBossScale);
        float bobFreq = Mathf.Lerp(1.85f, 1.35f, scaleT);
        float bobAmp = Mathf.Lerp(0.14f, 0.24f, scaleT);
        float hoverLift = 0.10f + (Mathf.Sin(Time.time * bobFreq) * 0.5f + 0.5f) * bobAmp;
        float targetY = surfaceY + hoverLift;
        position.y = Mathf.Lerp(transform.position.y, targetY, 1f - Mathf.Exp(-9.5f * Time.deltaTime));
        return position;
    }

    private bool TryFindDryGroundHeight(Vector3 position, out float groundY)
    {
        groundY = 0f;
        int waterLayer = LayerMask.NameToLayer("Water");
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(position);

        Ray ray = new Ray(new Vector3(position.x, Mathf.Max(position.y + 2.5f, 3.0f), position.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 12f, groundMask, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BasicBehaviour>() != null) continue;
            if (hit.collider.GetComponentInParent<BoatController>() != null) continue;
            if (hit.collider.GetComponentInParent<ShadowEnemy>() != null) continue;
            if (waterLayer >= 0 && hit.collider.gameObject.layer == waterLayer) continue;
            if (hit.collider.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (hit.normal.y < 0.45f) continue;

            if (hit.point.y > waveY + 0.04f)
            {
                groundY = hit.point.y;
                return true;
            }
        }
        return false;
    }

    private void CreateWakeRippleRing()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        GameObject ringObj = new GameObject("BossWakeRipple");
        wakeRippleRing = ringObj.AddComponent<LineRenderer>();
        wakeRippleRing.useWorldSpace = true;
        wakeRippleRing.loop = true;
        wakeRippleRing.positionCount = 32;
        wakeRippleRing.startWidth = 0.08f;
        wakeRippleRing.endWidth = 0.08f;
        wakeRippleRing.shadowCastingMode = ShadowCastingMode.Off;
        wakeRippleRing.receiveShadows = false;
        wakeRippleRing.enabled = false;

        wakeRippleMaterial = new Material(shader) { color = Color.white };
        wakeRippleRing.sharedMaterial = wakeRippleMaterial;
    }

    private void TriggerWakeRipple(float maxRadius, float duration, Color color)
    {
        wakeRippleMaxRadius = maxRadius;
        wakeRippleDuration = Mathf.Max(0.25f, duration);
        wakeRippleColor = color;
        wakeRippleTimer = 0f;
        if (wakeRippleRing != null) wakeRippleRing.enabled = true;
    }

    private void UpdateWakeRippleRing(bool active)
    {
        if (wakeRippleRing == null) return;
        if (!active)
        {
            if (wakeRippleRing.enabled) wakeRippleRing.enabled = false;
            return;
        }

        wakeRippleTimer += Time.deltaTime;
        if (wakeRippleTimer > wakeRippleDuration)
        {
            wakeRippleRing.enabled = false;
            return;
        }

        float t = Mathf.Clamp01(wakeRippleTimer / wakeRippleDuration);
        float radius = Mathf.Lerp(0.45f, wakeRippleMaxRadius, 1f - (1f - t) * (1f - t));
        float alpha = wakeRippleColor.a * (1f - t);
        Color c = new Color(wakeRippleColor.r, wakeRippleColor.g, wakeRippleColor.b, alpha);

        wakeRippleRing.startColor = c;
        wakeRippleRing.endColor = c;
        wakeRippleRing.startWidth = Mathf.Lerp(0.095f, 0.02f, t);
        wakeRippleRing.endWidth = wakeRippleRing.startWidth;

        float surfaceY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position) + 0.04f;
        Vector3 center = new Vector3(transform.position.x, surfaceY, transform.position.z);
        int count = wakeRippleRing.positionCount;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            wakeRippleRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        wakeRippleRing.enabled = true;
    }

    private void SpawnTransientSplashRing(Vector3 centerPos, float maxRadius, float duration, Color color, float startWidth)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossBreachSplashRing", duration + 0.45f);
        runner.RunRoutine(TransientSplashRingRoutine(runner, centerPos, maxRadius, duration, color, startWidth));
    }

    private static IEnumerator TransientSplashRingRoutine(EnemyTransientVfxRunner runner, Vector3 centerPos, float maxRadius, float duration, Color color, float startWidth)
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null || runner == null) yield break;

        GameObject obj = runner.gameObject;
        LineRenderer lr = obj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 32;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material mat = new Material(shader) { color = Color.white };
        runner.TrackMaterial(mat);
        lr.sharedMaterial = mat;

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            float radius = Mathf.Lerp(0.35f, maxRadius, 1f - (1f - u) * (1f - u));
            float alpha = color.a * (1f - u);
            Color col = new Color(color.r, color.g, color.b, alpha);
            lr.startColor = col;
            lr.endColor = col;
            lr.startWidth = Mathf.Lerp(startWidth, 0.015f, u);
            lr.endWidth = lr.startWidth;

            float waveY = centerPos.z > BlackwaterWaterPhysics.ShorelineZ - 0.1f
                ? BlackwaterWaterPhysics.SampleWaveHeight(centerPos) + 0.05f
                : centerPos.y;
            for (int i = 0; i < 32; i++)
            {
                float ang = i * Mathf.PI * 2f / 32f;
                lr.SetPosition(i, new Vector3(centerPos.x + Mathf.Cos(ang) * radius, waveY, centerPos.z + Mathf.Sin(ang) * radius));
            }
            yield return null;
        }

        if (obj != null) Destroy(obj);
    }

    private void SpawnWaterSprayBurst(Vector3 origin, int dropletCount, float upwardForce, float spreadRadius, Color? customColor = null)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossWaterSprayBurst", 1.45f);
        Color col = customColor ?? new Color(0.84f, 0.92f, 0.98f, 0.85f);
        runner.RunRoutine(WaterSprayBurstRoutine(runner, origin, dropletCount, upwardForce, spreadRadius, col));
    }

    private static IEnumerator WaterSprayBurstRoutine(EnemyTransientVfxRunner runner, Vector3 origin, int dropletCount, float upwardForce, float spreadRadius, Color dropletColor)
    {
        if (runner == null) yield break;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Material dropletMat = shader != null ? new Material(shader) { color = dropletColor } : null;
        runner.TrackMaterial(dropletMat);

        Transform[] droplets = new Transform[dropletCount];
        Vector3[] velocities = new Vector3[dropletCount];
        Vector3[] baseScales = new Vector3[dropletCount];

        for (int i = 0; i < dropletCount; i++)
        {
            GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            drop.name = "BossWaterSpray";
            drop.transform.SetParent(runner.transform, false);
            Destroy(drop.GetComponent<Collider>());
            Renderer r = drop.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (dropletMat != null) r.sharedMaterial = dropletMat;
            }

            float angle = (i / (float)dropletCount) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
            float horizSpeed = Random.Range(spreadRadius * 0.45f, spreadRadius * 1.15f);
            float vertSpeed = Random.Range(upwardForce * 0.65f, upwardForce * 1.15f);

            drop.transform.position = origin + new Vector3(Mathf.Cos(angle) * 0.35f, 0.05f, Mathf.Sin(angle) * 0.35f);
            float sz = Random.Range(0.11f, 0.26f);
            drop.transform.localScale = Vector3.one * sz;

            droplets[i] = drop.transform;
            velocities[i] = new Vector3(Mathf.Cos(angle) * horizSpeed, vertSpeed, Mathf.Sin(angle) * horizSpeed);
            baseScales[i] = drop.transform.localScale;
        }

        float dur = 0.95f;
        float t = 0f;
        while (t < dur)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / dur);
            for (int i = 0; i < dropletCount; i++)
            {
                if (droplets[i] == null) continue;
                velocities[i].y -= 13.5f * dt;
                droplets[i].position += velocities[i] * dt;
                droplets[i].localScale = Vector3.Lerp(baseScales[i], Vector3.zero, u * u);
            }
            yield return null;
        }

        if (runner != null) Destroy(runner.gameObject);
    }

    // -------------------------------------------------------------------------
    // SYNTHESIZED BOSS AUDIO
    // -------------------------------------------------------------------------
    private void EnsureAudio()
    {
        if (audioSource != null) return;
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0f;
        audioSource.playOnAwake = false;
    }

    private void PlayBreachRoar(float volume = 0.80f)
    {
        if (DeadweightAudioManager.Instance != null && phase2RoarClip == null)
        {
            // Hybrid 2D + 3D blood-curdling echoing aquatic banshee scream + monstrous roar so it reverberates across the water!
            float punch2D = Mathf.Clamp01(volume * 0.96f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossBreachScream, punch2D, 0.04f, 0.03f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossShriek, Mathf.Clamp01(volume * 0.84f), 0.06f, 0.04f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossAttackWail, Mathf.Clamp01(volume * 0.78f), 0.05f, 0.04f);
            DeadweightAudioManager.Instance.PlaySfx3D(DeadweightAudioManager.SfxId.BossBreachScream, transform.position + Vector3.up * 1.8f, volume, 0.04f, 0.05f, 90f);
            return;
        }
        EnsureAudio();
        if (phase2RoarClip != null)
        {
            audioSource.PlayOneShot(phase2RoarClip, volume);
            return;
        }
        if (cachedBreachRoarClip == null)
        {
            const int sr = 22050;
            const float dur = 1.40f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.09f) * Mathf.Exp(-t * 1.85f);
                float sub = Mathf.Sin(2f * Mathf.PI * (48f + 34f * Mathf.Exp(-t * 2.8f)) * t) * 0.72f;
                float wail = (Mathf.Sin(2f * Mathf.PI * (310f - 65f * t) * t) * 0.28f
                            + Mathf.Sin(2f * Mathf.PI * (332f - 58f * t) * t) * 0.26f) * Mathf.Clamp01((t - 0.08f) / 0.18f);
                float spray = (Random.value * 2f - 1f) * 0.36f * Mathf.Exp(-t * 2.4f);
                s[i] = Mathf.Clamp((sub + wail + spray) * env * 1.4f, -1f, 1f);
            }
            cachedBreachRoarClip = AudioClip.Create("BossWaterBreachRoar", n, 1, sr, false);
            cachedBreachRoarClip.SetData(s, 0);
        }
        audioSource.PlayOneShot(cachedBreachRoarClip, volume);
    }

    private void PlaySlashAudio()
    {
        if (DeadweightAudioManager.Instance != null && attackClip == null)
        {
            // Enraged spectral banshee wail + roaring water surge when launching attacks
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossAttackWail, 0.80f, 0.07f, 0.05f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossDashSurge, 0.78f, 0.06f, 0.05f);
            DeadweightAudioManager.Instance.PlaySfx3D(DeadweightAudioManager.SfxId.BossDashSurge, transform.position + Vector3.up * 1.2f, 0.94f, 0.05f, 0.06f, 75f);
            return;
        }
        EnsureAudio();
        if (attackClip != null)
        {
            audioSource.PlayOneShot(attackClip);
            return;
        }
        if (cachedSlashClip == null)
        {
            const int sr = 22050;
            const float dur = 0.42f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 7.5f);
                float whoosh = Mathf.Sin(2f * Mathf.PI * (380f - 240f * t) * t) * 0.55f + (Random.value * 2f - 1f) * 0.45f;
                s[i] = Mathf.Clamp(whoosh * env * 1.3f, -1f, 1f);
            }
            cachedSlashClip = AudioClip.Create("BossSlashAttack", n, 1, sr, false);
            cachedSlashClip.SetData(s, 0);
        }
        audioSource.PlayOneShot(cachedSlashClip, 0.85f);
    }

    private void PlayHeavySmashAudio()
    {
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossShockwave, 0.96f, 0.04f, 0.04f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossAttackWail, 0.82f, 0.06f, 0.04f);
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.BossRoar, 0.74f, 0.06f, 0.05f);
            DeadweightAudioManager.Instance.PlaySfx3D(DeadweightAudioManager.SfxId.BossShockwave, transform.position, 1.0f, 0.04f, 0.05f, 90f);
            return;
        }
        EnsureAudio();
        if (cachedHeavySmashClip == null)
        {
            const int sr = 22050;
            const float dur = 0.68f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 4.5f);
                float slam = Mathf.Sin(2f * Mathf.PI * (95f * Mathf.Exp(-t * 7f) + 32f) * t) * 0.95f
                           + (Random.value * 2f - 1f) * 0.42f * Mathf.Exp(-t * 5f);
                s[i] = Mathf.Clamp(slam * env * 1.5f, -1f, 1f);
            }
            cachedHeavySmashClip = AudioClip.Create("BossHeavySmash", n, 1, sr, false);
            cachedHeavySmashClip.SetData(s, 0);
        }
        audioSource.PlayOneShot(cachedHeavySmashClip, 0.95f);
    }

    private void PlayDeathAudio()
    {
        EnsureAudio();
        if (cachedDeathClip == null)
        {
            const int sr = 22050;
            const float dur = 1.90f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.65f);
                float freq = Mathf.Lerp(420f, 68f, t / dur);
                float wail = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.48f
                           + Mathf.Sin(2f * Mathf.PI * (freq * 1.25f) * t) * 0.30f;
                s[i] = Mathf.Clamp(wail * env * 1.3f, -1f, 1f);
            }
            cachedDeathClip = AudioClip.Create("BossFinalDeathWail", n, 1, sr, false);
            cachedDeathClip.SetData(s, 0);
        }
        audioSource.PlayOneShot(cachedDeathClip, 0.90f);
    }

    // -------------------------------------------------------------------------
    // CINEMATIC LETTERBOX, CAMERA FRAMING & TRANSITION VFX HELPERS
    // -------------------------------------------------------------------------
    private void EnsureBossLetterboxUI()
    {
        if (bossLetterboxRoot != null) return;

        Canvas hostCanvas = null;
        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud != null)
        {
            hostCanvas = hud.GetComponentInParent<Canvas>() ?? FindAnyObjectByType<Canvas>();
        }
        if (hostCanvas == null) hostCanvas = FindAnyObjectByType<Canvas>();
        if (hostCanvas == null) return;

        bossLetterboxRoot = new GameObject("BossCinemaLetterbox", typeof(RectTransform));
        bossLetterboxRoot.transform.SetParent(hostCanvas.transform, false);
        RectTransform rootRt = bossLetterboxRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // Place behind bossHealthRoot so the Boss HP Bar stays readable during Act II & Act III transitions
        if (hud != null && hud.bossHealthRoot != null && hud.bossHealthRoot.transform.parent == hostCanvas.transform)
        {
            bossLetterboxRoot.transform.SetSiblingIndex(Mathf.Max(0, hud.bossHealthRoot.transform.GetSiblingIndex()));
        }

        // Exact 2.39:1 top & bottom cinema bars (12.5% each on 16:9)
        GameObject topBar = new GameObject("LetterboxTop", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(bossLetterboxRoot.transform, false);
        bossLetterboxTop = topBar.GetComponent<RectTransform>();
        bossLetterboxTop.anchorMin = new Vector2(0f, 1f);
        bossLetterboxTop.anchorMax = new Vector2(1f, 1.125f);
        bossLetterboxTop.offsetMin = Vector2.zero;
        bossLetterboxTop.offsetMax = Vector2.zero;
        Image topImg = topBar.GetComponent<Image>();
        topImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        topImg.raycastTarget = false;

        GameObject botBar = new GameObject("LetterboxBottom", typeof(RectTransform), typeof(Image));
        botBar.transform.SetParent(bossLetterboxRoot.transform, false);
        bossLetterboxBottom = botBar.GetComponent<RectTransform>();
        bossLetterboxBottom.anchorMin = new Vector2(0f, -0.125f);
        bossLetterboxBottom.anchorMax = new Vector2(1f, 0f);
        bossLetterboxBottom.offsetMin = Vector2.zero;
        bossLetterboxBottom.offsetMax = Vector2.zero;
        Image botImg = botBar.GetComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        botImg.raycastTarget = false;
    }

    private void SetBossLetterboxProgress(float p)
    {
        bossLetterboxProgress = Mathf.Clamp01(p);
        if (bossLetterboxProgress <= 0.001f)
        {
            if (bossLetterboxRoot != null) bossLetterboxRoot.SetActive(false);
            return;
        }
        EnsureBossLetterboxUI();
        if (bossLetterboxRoot == null) return;
        if (!bossLetterboxRoot.activeSelf) bossLetterboxRoot.SetActive(true);

        float s = Mathf.SmoothStep(0f, 1f, bossLetterboxProgress);
        float barH = 0.125f;
        if (bossLetterboxTop != null)
        {
            float minY = Mathf.Lerp(1f, 1f - barH, s);
            bossLetterboxTop.anchorMin = new Vector2(0f, minY);
            bossLetterboxTop.anchorMax = new Vector2(1f, minY + barH);
            bossLetterboxTop.offsetMin = Vector2.zero;
            bossLetterboxTop.offsetMax = Vector2.zero;
        }
        if (bossLetterboxBottom != null)
        {
            float maxY = Mathf.Lerp(0f, barH, s);
            bossLetterboxBottom.anchorMin = new Vector2(0f, maxY - barH);
            bossLetterboxBottom.anchorMax = new Vector2(1f, maxY);
            bossLetterboxBottom.offsetMin = Vector2.zero;
            bossLetterboxBottom.offsetMax = Vector2.zero;
        }
    }

    /// <summary>
    /// Guarantees a clear, unobstructed cinematic camera position during boss transitions:
    /// avoids boat hull, keeps >= 1.85m clear of the Fisherman's head, and sphere-casts from
    /// focusPoint -> desiredPos so the camera NEVER clips inside the cabin roof, walls, or props!
    /// </summary>
    private Vector3 ResolveClearTransitionCameraPosition(Vector3 focusPoint, Vector3 desiredPos)
    {
        Vector3 candidate = KeepCameraClearOfBoat(desiredPos, BoatController.ActiveBoat);

        // 1. Keep strictly clear of the Fisherman's head/body so the camera never clips inside his skull!
        if (targetPlayer != null)
        {
            Vector3 playerHead = targetPlayer.position + Vector3.up * 1.52f;
            Vector3 fromHead = candidate - playerHead;
            float distHead = fromHead.magnitude;
            if (distHead < 1.95f)
            {
                Vector3 pushDir = fromHead.sqrMagnitude > 0.001f ? fromHead.normalized : Vector3.up;
                pushDir.y = Mathf.Max(pushDir.y, 0.45f);
                candidate = playerHead + pushDir.normalized * 2.05f;
            }
        }

        // 2. SphereCast from focusPoint -> candidate to guarantee unobstructed sightline (no cabin roof/wall clipping!)
        Vector3 toCam = candidate - focusPoint;
        float camDist = toCam.magnitude;
        if (camDist > 0.6f)
        {
            Vector3 dir = toCam / camDist;
            int waterLayer = LayerMask.NameToLayer("Water");
            RaycastHit[] hits = Physics.SphereCastAll(focusPoint, 0.36f, dir, camDist, ~0, QueryTriggerInteraction.Ignore);
            float closestHit = camDist;
            bool blocked = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.transform.IsChildOf(transform)) continue;
                if (targetPlayer != null && c.transform.IsChildOf(targetPlayer)) continue;
                if (c.GetComponentInParent<ShadowEnemy>() != null) continue;
                if (waterLayer >= 0 && c.gameObject.layer == waterLayer) continue;
                if (hits[i].distance > 0.35f && hits[i].distance < closestHit)
                {
                    closestHit = hits[i].distance;
                    blocked = true;
                }
            }
            if (blocked)
            {
                // Pull camera cleanly in front of the obstructing wall/roof (at least 2.4m from boss focus)
                float safeDist = Mathf.Max(2.4f, closestHit - 0.55f);
                candidate = focusPoint + dir * safeDist;
            }
        }

        // Keep comfortably above ground/water surface
        float minSurfaceY = EvaluateSurfaceHeightAt(candidate) + 0.85f;
        if (candidate.y < minSurfaceY) candidate.y = minSurfaceY;
        return candidate;
    }

    private Vector3 KeepCameraClearOfBoat(Vector3 camPos, BoatController boat)
    {
        if (boat == null) return camPos;
        Vector3 local = boat.transform.InverseTransformPoint(camPos);
        Vector3 ext = boat.HullHalfExtents;
        Vector3 center = boat.HullLocalCenter;
        float padX = ext.x + 1.15f;
        float padZ = ext.z + 1.15f;
        if (Mathf.Abs(local.x - center.x) < padX && Mathf.Abs(local.z - center.z) < padZ && local.y < boat.DeckFloorY + 2.0f)
        {
            local.y = boat.DeckFloorY + 2.15f;
            camPos = boat.transform.TransformPoint(local);
        }
        float minWaveY = BlackwaterWaterPhysics.SampleWaveHeight(camPos) + 0.75f;
        if (camPos.y < minWaveY) camPos.y = minWaveY;
        return camPos;
    }

    private void ComputeCombatReturnFraming(Vector3 fallbackPos, Quaternion fallbackRot, out Vector3 returnPos, out Quaternion returnRot)
    {
        if (targetPlayer == null)
        {
            returnPos = fallbackPos;
            returnRot = fallbackRot;
            return;
        }

        Vector3 toBoss = transform.position - targetPlayer.position;
        toBoss.y = 0f;
        Vector3 dir = toBoss.sqrMagnitude > 0.01f ? toBoss.normalized : targetPlayer.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;

        // Pull combat framing back proportionally in Acts II (4.0x) and III (5.5x) so her giant silhouette fits on screen!
        float scaleT = Mathf.InverseLerp(act1Scale, act3Scale, currentBossScale);
        float backDist = Mathf.Lerp(4.4f, 7.6f, scaleT);
        float heightOffset = Mathf.Lerp(2.25f, 3.10f, scaleT);

        returnPos = targetPlayer.position - dir * backDist + right * 0.55f + Vector3.up * heightOffset;
        Vector3 lookPoint = GetCenterMassWorldPoint();
        Vector3 lookVec = lookPoint - returnPos;
        returnRot = lookVec.sqrMagnitude > 0.001f ? Quaternion.LookRotation(lookVec.normalized, Vector3.up) : fallbackRot;
    }

    private void ReleaseTransitionCameraToOrbit(Camera cam, ThirdPersonOrbitCamBasic orbitCam, bool orbitWasEnabled, Vector3 finalPos, Quaternion finalRot, float finalFov)
    {
        if (cam != null)
        {
            cam.transform.SetPositionAndRotation(finalPos, finalRot);
            cam.fieldOfView = finalFov;
            Vector3 euler = cam.transform.eulerAngles;
            float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            if (orbitCam != null)
            {
                orbitCam.SetAngles(euler.y, -pitch);
                bool aboardDriving = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsDrivingBoat;
                orbitCam.enabled = orbitWasEnabled || !aboardDriving;
            }
        }
        BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        cameraLockedByBreach = false;
    }

    private static GameObject CreateBoilingWaterSwell(Vector3 pos)
    {
        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = "BossBreachWaterSwell";
        Destroy(dome.GetComponent<Collider>());
        dome.transform.position = pos;
        dome.transform.localScale = new Vector3(1.2f, 0.25f, 1.2f);
        Renderer r = dome.GetComponent<Renderer>();
        if (r != null)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (s != null)
            {
                Material m = new Material(s);
                Color darkWater = new Color(0.03f, 0.06f, 0.09f, 1f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", darkWater);
                if (m.HasProperty("_Color")) m.SetColor("_Color", darkWater);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.85f);
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.85f);
                r.sharedMaterial = m;
            }
        }
        return dome;
    }

    private void SpawnMistDriftRing(Vector3 origin, Color mistColor, int count, float duration)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossMistDriftRing", duration + 0.4f);
        runner.RunRoutine(MistDriftRingRoutine(runner, origin, mistColor, count, duration));
    }

    private static IEnumerator MistDriftRingRoutine(EnemyTransientVfxRunner runner, Vector3 origin, Color mistColor, int count, float duration)
    {
        if (runner == null) yield break;
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = shader != null ? new Material(shader) { color = mistColor } : null;
        runner.TrackMaterial(mat);

        Transform[] puffs = new Transform[count];
        Vector3[] vel = new Vector3[count];
        Vector3[] startScale = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            p.name = "BossMistPuff";
            p.transform.SetParent(runner.transform, false);
            Destroy(p.GetComponent<Collider>());
            Renderer r = p.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (mat != null) r.sharedMaterial = mat;
            }

            float ang = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
            float rad = Random.Range(0.35f, 1.35f);
            p.transform.position = origin + new Vector3(Mathf.Cos(ang) * rad, Random.Range(-0.08f, 0.35f), Mathf.Sin(ang) * rad);
            float sz = Random.Range(0.32f, 0.72f);
            p.transform.localScale = Vector3.one * sz;

            puffs[i] = p.transform;
            startScale[i] = p.transform.localScale;
            vel[i] = new Vector3(Mathf.Cos(ang) * Random.Range(0.9f, 2.4f), Random.Range(0.65f, 1.85f), Mathf.Sin(ang) * Random.Range(0.9f, 2.4f));
        }

        float t = 0f;
        while (t < duration)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            if (mat != null)
            {
                mat.color = new Color(mistColor.r, mistColor.g, mistColor.b, mistColor.a * (1f - u));
            }
            for (int i = 0; i < count; i++)
            {
                if (puffs[i] == null) continue;
                vel[i] *= (1f - dt * 0.9f);
                puffs[i].position += vel[i] * dt;
                float s = (1f + u * 1.15f) * (1f - u * u);
                puffs[i].localScale = startScale[i] * Mathf.Max(0.01f, s);
            }
            yield return null;
        }
        if (runner != null) Destroy(runner.gameObject);
    }

    private void SpawnRisingCrimsonEmbersAndDroplets(Vector3 origin, int count, float duration)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("BossCrimsonEmbers", duration + 0.4f);
        runner.RunRoutine(RisingCrimsonEmbersRoutine(runner, origin, count, duration));
    }

    private static IEnumerator RisingCrimsonEmbersRoutine(EnemyTransientVfxRunner runner, Vector3 origin, int count, float duration)
    {
        if (runner == null) yield break;
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material emberMat = shader != null ? new Material(shader) { color = new Color(1.0f, 0.22f, 0.14f, 0.95f) } : null;
        Material dropMat = shader != null ? new Material(shader) { color = new Color(0.82f, 0.06f, 0.10f, 0.88f) } : null;
        runner.TrackMaterial(emberMat);
        runner.TrackMaterial(dropMat);

        Transform[] items = new Transform[count];
        float[] angles = new float[count];
        float[] radii = new float[count];
        float[] riseSpeeds = new float[count];
        float[] spinSpeeds = new float[count];
        Vector3[] baseScales = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            bool isEmber = (i % 2 == 0);
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            p.name = isEmber ? "ResurrectEmber" : "ResurrectCrimsonDrop";
            p.transform.SetParent(runner.transform, false);
            Destroy(p.GetComponent<Collider>());
            Renderer r = p.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sharedMaterial = isEmber ? emberMat : dropMat;
            }

            angles[i] = Random.Range(0f, Mathf.PI * 2f);
            radii[i] = Random.Range(0.45f, 2.25f);
            riseSpeeds[i] = Random.Range(1.4f, 3.2f);
            spinSpeeds[i] = Random.Range(-2.2f, 2.2f);
            float sz = isEmber ? Random.Range(0.055f, 0.12f) : Random.Range(0.07f, 0.15f);
            baseScales[i] = isEmber ? Vector3.one * sz : new Vector3(sz * 0.7f, sz * 1.45f, sz * 0.7f);
            p.transform.localScale = baseScales[i];
            p.transform.position = origin + new Vector3(Mathf.Cos(angles[i]) * radii[i], Random.Range(0f, 0.35f), Mathf.Sin(angles[i]) * radii[i]);
            items[i] = p.transform;
        }

        float t = 0f;
        while (t < duration)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            for (int i = 0; i < count; i++)
            {
                if (items[i] == null) continue;
                angles[i] += spinSpeeds[i] * dt;
                float curR = radii[i] * Mathf.Lerp(1.0f, 0.65f, u);
                Vector3 pos = items[i].position;
                pos.x = origin.x + Mathf.Cos(angles[i]) * curR;
                pos.z = origin.z + Mathf.Sin(angles[i]) * curR;
                pos.y += riseSpeeds[i] * dt;
                items[i].position = pos;
                items[i].localScale = baseScales[i] * (1f - u * u);
            }
            yield return null;
        }
        if (runner != null) Destroy(runner.gameObject);
    }

    private bool HasAnimatorParameter(string param)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param) return true;
        }
        return false;
    }

    // -------------------------------------------------------------------------
    // FLUID WRAITH PROCEDURAL POSE & JOINT-CLAMP CONTROLLER (ZERO STUCK ARMS!)
    // -------------------------------------------------------------------------
    void LateUpdate()
    {
        if (bossMonsterModel == null || !bossMonsterModel.activeInHierarchy) return;
        if (animator == null || !animator.isHuman) return;
        ApplyFluidWraithRigPose();
    }

    private void ApplyFluidWraithRigPose()
    {
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
        Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        Vector3 fwd = transform.forward;
        Vector3 right = transform.right;
        Vector3 up = transform.up;

        // 1. Base neutral haunting floating drift pose (arms relaxed at sides, elbows softly bent, trailing behind movement!)
        float t = Time.unscaledTime;
        float sway = Mathf.Sin(t * 1.55f);
        float driftWave = Mathf.Sin(t * 2.15f + 0.6f);

        Vector3 localTrail = Vector3.ClampMagnitude(-smoothedMoveVelocity * 0.09f, 0.34f);
        float trailFwd = Vector3.Dot(localTrail, fwd);
        float trailRight = Vector3.Dot(localTrail, right);
        float speedMag = smoothedMoveVelocity.magnitude;
        float moveWeight = Mathf.Clamp01(speedMag / 1.85f);

        Vector3 baseSpineDir = (up + fwd * (0.07f + sway * 0.03f) + right * (sway * 0.04f)).normalized;
        Vector3 baseLArm = (-up * 0.90f - right * (0.14f + sway * 0.03f) + fwd * (trailFwd * 0.75f - 0.06f) + right * (trailRight * 0.45f)).normalized;
        Vector3 baseLFore = (-up * 0.84f - right * 0.06f + fwd * (0.18f + trailFwd * 0.95f + driftWave * 0.06f)).normalized;
        Vector3 baseRArm = (-up * 0.90f + right * (0.14f - sway * 0.03f) + fwd * (trailFwd * 0.75f - 0.06f) + right * (trailRight * 0.45f)).normalized;
        Vector3 baseRFore = (-up * 0.84f + right * 0.06f + fwd * (0.18f + trailFwd * 0.95f - driftWave * 0.06f)).normalized;

        // ── DYNAMIC LOWER-BODY GAIT & SPECTRAL FLOAT-STRIDE (ELIMINATES STIFF MANNEQUIN LEGS/FEET!) ──
        float legSin = Mathf.Sin(wraithLegCyclePhase);
        float legCos = Mathf.Cos(wraithLegCyclePhase);

        // A) Over-Water Spectral Hover-Stride: knees softly bent & alternating, trailing gracefully behind movement, toes pointed downward!
        float hoverLeftSwing = legSin * (0.20f + 0.18f * moveWeight);
        float hoverRightSwing = -legSin * (0.20f + 0.18f * moveWeight);
        float hoverLeftKneeBend = 0.24f + Mathf.Max(0f, legCos) * (0.24f + 0.18f * moveWeight);
        float hoverRightKneeBend = 0.24f + Mathf.Max(0f, -legCos) * (0.24f + 0.18f * moveWeight);

        Vector3 hoverLLeg = (-up * 0.92f + fwd * (hoverLeftSwing + trailFwd * 0.55f - 0.08f) + right * (-0.08f + trailRight * 0.35f)).normalized;
        Vector3 hoverLKnee = (-up * 0.82f + fwd * (hoverLeftSwing * 0.35f - hoverLeftKneeBend + trailFwd * 0.72f) + right * (-0.06f + trailRight * 0.45f)).normalized;
        Vector3 hoverRLeg = (-up * 0.92f + fwd * (hoverRightSwing + trailFwd * 0.55f - 0.08f) + right * (0.08f + trailRight * 0.35f)).normalized;
        Vector3 hoverRKnee = (-up * 0.82f + fwd * (hoverRightSwing * 0.35f - hoverRightKneeBend + trailFwd * 0.72f) + right * (0.06f + trailRight * 0.45f)).normalized;
        float hoverLFootPitch = 30f + legCos * 11f;
        float hoverRFootPitch = 30f - legCos * 11f;

        // B) On-Land Giant Stalking Walk Cycle: full bipedal stride (hip swing, active knee lift, heel-strike/toe-off ankle articulation!)
        float walkAmp = Mathf.Lerp(0.08f, 0.42f, moveWeight);
        float walkLeftThigh = legSin * walkAmp + 0.06f;
        float walkRightThigh = -legSin * walkAmp + 0.06f;
        // Knee flexes backward strongly during forward swing phase so feet lift cleanly off the ground
        float walkLeftKneeFlex = 0.14f + Mathf.Max(0f, legCos) * Mathf.Lerp(0.10f, 0.52f, moveWeight);
        float walkRightKneeFlex = 0.14f + Mathf.Max(0f, -legCos) * Mathf.Lerp(0.10f, 0.52f, moveWeight);

        Vector3 landLLeg = (-up * 0.92f + fwd * walkLeftThigh - right * 0.08f).normalized;
        Vector3 landLKnee = (-up * 0.86f + fwd * (walkLeftThigh * 0.42f - walkLeftKneeFlex) - right * 0.06f).normalized;
        Vector3 landRLeg = (-up * 0.92f + fwd * walkRightThigh + right * 0.08f).normalized;
        Vector3 landRKnee = (-up * 0.86f + fwd * (walkRightThigh * 0.42f - walkRightKneeFlex) + right * 0.06f).normalized;
        // Heel-strike (-10°) on forward extension -> toe-off (+22°) during push-off!
        float landLFootPitch = Mathf.Lerp(2f, -10f * legSin + 14f * Mathf.Max(0f, -legSin), moveWeight);
        float landRFootPitch = Mathf.Lerp(2f, 10f * legSin + 14f * Mathf.Max(0f, legSin), moveWeight);

        Vector3 baseLLeg = Vector3.Slerp(hoverLLeg, landLLeg, smoothedLandWalkBlend);
        Vector3 baseLKnee = Vector3.Slerp(hoverLKnee, landLKnee, smoothedLandWalkBlend);
        Vector3 baseRLeg = Vector3.Slerp(hoverRLeg, landRLeg, smoothedLandWalkBlend);
        Vector3 baseRKnee = Vector3.Slerp(hoverRKnee, landRKnee, smoothedLandWalkBlend);
        float baseLFootPitch = Mathf.Lerp(hoverLFootPitch, landLFootPitch, smoothedLandWalkBlend);
        float baseRFootPitch = Mathf.Lerp(hoverRFootPitch, landRFootPitch, smoothedLandWalkBlend);

        // If mid-lunge, sweep legs dynamically backward in a predatory aerial leap!
        if (isLunging)
        {
            baseLLeg = (-up * 0.72f - fwd * 0.62f - right * 0.12f).normalized;
            baseLKnee = (-up * 0.42f - fwd * 0.88f - right * 0.10f).normalized;
            baseRLeg = (-up * 0.78f - fwd * 0.52f + right * 0.12f).normalized;
            baseRKnee = (-up * 0.48f - fwd * 0.82f + right * 0.10f).normalized;
            baseLFootPitch = 42f;
            baseRFootPitch = 42f;
        }

        // 2. Compute mode-specific target directions (ALL clamped to anatomically safe cones — NEVER inverted or locked up!)
        Vector3 targetSpine = baseSpineDir;
        Vector3 targetLArm = baseLArm;
        Vector3 targetLFore = baseLFore;
        Vector3 targetRArm = baseRArm;
        Vector3 targetRFore = baseRFore;
        Vector3 targetLLeg = baseLLeg;
        Vector3 targetLKnee = baseLKnee;
        Vector3 targetRLeg = baseRLeg;
        Vector3 targetRKnee = baseRKnee;
        float targetLFootPitch = baseLFootPitch;
        float targetRFootPitch = baseRFootPitch;
        float hipYawTwistDeg = legSin * Mathf.Lerp(6f, 11f, moveWeight);
        float hipRollDeg = -legSin * Mathf.Lerp(3f, 5.5f, moveWeight);
        float blend = Mathf.Clamp01(wraithPoseBlend);

        switch (wraithPoseMode)
        {
            case WraithPoseMode.BreachEmerge:
            {
                float u = Mathf.Clamp01(wraithPoseProgress);
                float lift = Mathf.Sin(u * Mathf.PI);
                targetSpine = (up + fwd * Mathf.Lerp(0.22f, -0.05f, u)).normalized;
                targetLArm = (-up * Mathf.Lerp(0.75f, 0.90f, u) - right * (0.18f + lift * 0.24f) + fwd * (0.10f * lift)).normalized;
                targetLFore = (-up * 0.72f + fwd * (0.28f + lift * 0.20f)).normalized;
                targetRArm = (-up * Mathf.Lerp(0.75f, 0.90f, u) + right * (0.18f + lift * 0.24f) + fwd * (0.10f * lift)).normalized;
                targetRFore = (-up * 0.72f + fwd * (0.28f + lift * 0.20f)).normalized;
                targetLLeg = (-up * 0.86f + fwd * (0.24f * lift) - right * 0.10f).normalized;
                targetLKnee = (-up * 0.74f - fwd * (0.38f * lift + 0.12f) - right * 0.08f).normalized;
                targetRLeg = (-up * 0.88f - fwd * (0.18f * lift) + right * 0.10f).normalized;
                targetRKnee = (-up * 0.78f - fwd * (0.32f * lift + 0.10f) + right * 0.08f).normalized;
                targetLFootPitch = 36f;
                targetRFootPitch = 36f;
                break;
            }
            case WraithPoseMode.Act2Stagger:
            {
                // Staggered hunched torso with hands clutching head + knees buckling backward
                float shake = Mathf.Sin(t * 20f) * 0.08f;
                targetSpine = (up * 0.88f + fwd * 0.34f + right * shake).normalized;
                targetLArm = (-up * 0.12f + fwd * 0.76f - right * 0.42f).normalized;
                targetLFore = (up * 0.82f - fwd * 0.22f + right * 0.48f).normalized;
                targetRArm = (-up * 0.12f + fwd * 0.76f + right * 0.42f).normalized;
                targetRFore = (up * 0.82f - fwd * 0.22f - right * 0.48f).normalized;
                targetLLeg = (-up * 0.82f + fwd * 0.34f - right * 0.14f).normalized;
                targetLKnee = (-up * 0.80f - fwd * 0.36f - right * 0.12f).normalized;
                targetRLeg = (-up * 0.84f - fwd * 0.28f + right * 0.14f).normalized;
                targetRKnee = (-up * 0.76f - fwd * 0.44f + right * 0.12f).normalized;
                targetLFootPitch = 20f;
                targetRFootPitch = 28f;
                break;
            }
            case WraithPoseMode.Act2Shriek:
            {
                // Shockwave shriek: chest arched back, arms opened downward-outward, legs suspended with knees softly bent & pointed toes
                targetSpine = (up * 0.94f - fwd * 0.26f).normalized;
                targetLArm = (-up * 0.56f - right * 0.68f - fwd * 0.18f).normalized;
                targetLFore = (-up * 0.44f - right * 0.58f + fwd * 0.34f).normalized;
                targetRArm = (-up * 0.56f + right * 0.68f - fwd * 0.18f).normalized;
                targetRFore = (-up * 0.44f + right * 0.58f + fwd * 0.34f).normalized;
                targetLLeg = (-up * 0.88f + fwd * 0.18f - right * 0.14f).normalized;
                targetLKnee = (-up * 0.78f - fwd * 0.34f - right * 0.10f).normalized;
                targetRLeg = (-up * 0.90f - fwd * 0.14f + right * 0.14f).normalized;
                targetRKnee = (-up * 0.80f - fwd * 0.30f + right * 0.10f).normalized;
                targetLFootPitch = 38f;
                targetRFootPitch = 38f;
                break;
            }
            case WraithPoseMode.FakeDeathFloat:
            {
                // Collapsed limp posture on water surface — knees bent & folded cleanly instead of standing straight up!
                targetSpine = (up * 0.92f + fwd * 0.28f).normalized;
                targetLArm = (-up * 0.88f - right * 0.24f + fwd * 0.12f).normalized;
                targetLFore = (-up * 0.84f + fwd * 0.24f).normalized;
                targetRArm = (-up * 0.88f + right * 0.24f + fwd * 0.12f).normalized;
                targetRFore = (-up * 0.84f + fwd * 0.24f).normalized;
                targetLLeg = (-up * 0.72f + fwd * 0.52f - right * 0.16f).normalized;
                targetLKnee = (-up * 0.66f - fwd * 0.54f - right * 0.14f).normalized;
                targetRLeg = (-up * 0.78f + fwd * 0.36f + right * 0.16f).normalized;
                targetRKnee = (-up * 0.68f - fwd * 0.48f + right * 0.14f).normalized;
                targetLFootPitch = 34f;
                targetRFootPitch = 34f;
                break;
            }
            case WraithPoseMode.ResurrectLevitate:
            {
                // 0..0.30 twitching -> 0.30..0.80 levitating upright with head tilted back & legs dangling weightlessly with pointed toes!
                float u = Mathf.Clamp01(wraithPoseProgress);
                float spasm = u < 0.30f ? Mathf.Sin(t * 42f) * 0.16f : 0f;
                float arch = Mathf.Sin(Mathf.Clamp01((u - 0.25f) / 0.65f) * Mathf.PI);
                targetSpine = (up * 0.92f - fwd * (0.30f * arch) + right * spasm).normalized;
                targetLArm = (-up * Mathf.Lerp(0.86f, 0.52f, arch) - right * (0.18f + 0.56f * arch) - fwd * (0.14f * arch)).normalized;
                targetLFore = (-up * Mathf.Lerp(0.82f, 0.44f, arch) - right * (0.12f + 0.42f * arch) + fwd * 0.24f).normalized;
                targetRArm = (-up * Mathf.Lerp(0.86f, 0.52f, arch) + right * (0.18f + 0.56f * arch) - fwd * (0.14f * arch)).normalized;
                targetRFore = (-up * Mathf.Lerp(0.82f, 0.44f, arch) + right * (0.12f + 0.42f * arch) + fwd * 0.24f).normalized;
                targetLLeg = (-up * 0.86f + fwd * (0.16f * arch) - right * 0.10f).normalized;
                targetLKnee = (-up * 0.76f - fwd * (0.42f * arch + 0.12f) - right * 0.08f).normalized;
                targetRLeg = (-up * 0.90f - fwd * (0.10f * arch) + right * 0.10f).normalized;
                targetRKnee = (-up * 0.80f - fwd * (0.34f * arch + 0.10f) + right * 0.08f).normalized;
                targetLFootPitch = 42f;
                targetRFootPitch = 42f;
                break;
            }
            case WraithPoseMode.AttackProjectileCast:
            {
                // Telegraphed open-palm cast with dynamic combat stance (lead knee bent forward, trailing leg braced back)
                targetSpine = (up * 0.96f + fwd * 0.14f).normalized;
                targetLArm = (fwd * 0.82f - up * 0.32f - right * 0.24f).normalized;
                targetLFore = (fwd * 0.94f + up * 0.14f + right * 0.12f).normalized;
                targetRArm = (fwd * 0.82f - up * 0.32f + right * 0.24f).normalized;
                targetRFore = (fwd * 0.94f + up * 0.14f - right * 0.12f).normalized;
                targetLLeg = (-up * 0.84f + fwd * 0.32f - right * 0.14f).normalized;
                targetLKnee = (-up * 0.86f - fwd * 0.24f - right * 0.10f).normalized;
                targetRLeg = (-up * 0.84f - fwd * 0.30f + right * 0.14f).normalized;
                targetRKnee = (-up * 0.74f - fwd * 0.48f + right * 0.10f).normalized;
                targetLFootPitch = Mathf.Lerp(26f, 6f, smoothedLandWalkBlend);
                targetRFootPitch = Mathf.Lerp(34f, 18f, smoothedLandWalkBlend);
                break;
            }
            case WraithPoseMode.AttackWaveSweep:
            {
                // Shockwave / Ripple Zone: raise both arms briefly (0..0.38) then sweep BOTH arms firmly downward as the ring spawns!
                float u = Mathf.Clamp01(wraithPoseProgress);
                if (u < 0.38f)
                {
                    float lift = Mathf.SmoothStep(0f, 1f, u / 0.38f);
                    targetSpine = (up * 0.94f - fwd * (0.14f * lift)).normalized;
                    targetLArm = (fwd * (0.45f * lift) + up * Mathf.Lerp(-0.78f, 0.24f, lift) - right * (0.34f + 0.28f * lift)).normalized;
                    targetLFore = (fwd * 0.42f + up * Mathf.Lerp(-0.70f, 0.52f, lift) - right * 0.30f).normalized;
                    targetRArm = (fwd * (0.45f * lift) + up * Mathf.Lerp(-0.78f, 0.24f, lift) + right * (0.34f + 0.28f * lift)).normalized;
                    targetRFore = (fwd * 0.42f + up * Mathf.Lerp(-0.70f, 0.52f, lift) + right * 0.30f).normalized;
                }
                else
                {
                    float down = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.38f) / 0.34f));
                    targetSpine = (up * 0.92f + fwd * (0.24f * down)).normalized;
                    targetLArm = (-up * Mathf.Lerp(0.10f, 0.86f, down) - right * Mathf.Lerp(0.62f, 0.30f, down) + fwd * 0.32f).normalized;
                    targetLFore = (-up * Mathf.Lerp(0.05f, 0.90f, down) - right * 0.18f + fwd * 0.28f).normalized;
                    targetRArm = (-up * Mathf.Lerp(0.10f, 0.86f, down) + right * Mathf.Lerp(0.62f, 0.30f, down) + fwd * 0.32f).normalized;
                    targetRFore = (-up * Mathf.Lerp(0.05f, 0.90f, down) + right * 0.18f + fwd * 0.28f).normalized;
                }
                targetLLeg = (-up * 0.84f + fwd * 0.22f - right * 0.16f).normalized;
                targetLKnee = (-up * 0.80f - fwd * 0.30f - right * 0.12f).normalized;
                targetRLeg = (-up * 0.84f - fwd * 0.22f + right * 0.16f).normalized;
                targetRKnee = (-up * 0.80f - fwd * 0.30f + right * 0.12f).normalized;
                targetLFootPitch = Mathf.Lerp(26f, 8f, smoothedLandWalkBlend);
                targetRFootPitch = Mathf.Lerp(26f, 8f, smoothedLandWalkBlend);
                break;
            }
            case WraithPoseMode.SummonCabinBreach:
            {
                // Dark summoning gesture: extend right arm cleanly toward the cabin doorway while left arm stays relaxed at side
                Vector3 aimDoor = summonGestureTargetDir.sqrMagnitude > 0.01f ? summonGestureTargetDir.normalized : fwd;
                targetSpine = (up * 0.96f + aimDoor * 0.16f).normalized;
                targetRArm = (aimDoor * 0.90f - up * 0.12f + right * 0.14f).normalized;
                targetRFore = (aimDoor * 0.96f + up * 0.08f).normalized;
                targetLArm = (-up * 0.90f - right * 0.18f - aimDoor * 0.10f).normalized;
                targetLFore = (-up * 0.84f + aimDoor * 0.16f).normalized;
                break;
            }
            case WraithPoseMode.PursuitDash:
            {
                // Pursuit Surge: lean torso smoothly forward into movement vector with arms trailing naturally behind her
                Vector3 moveDir = smoothedMoveVelocity.sqrMagnitude > 0.04f ? smoothedMoveVelocity.normalized : fwd;
                targetSpine = (up * 0.86f + moveDir * 0.38f).normalized;
                targetLArm = (-up * 0.72f - moveDir * 0.56f - right * 0.20f).normalized;
                targetLFore = (-up * 0.62f - moveDir * 0.70f - right * 0.14f).normalized;
                targetRArm = (-up * 0.72f - moveDir * 0.56f + right * 0.20f).normalized;
                targetRFore = (-up * 0.62f - moveDir * 0.70f + right * 0.14f).normalized;
                targetLLeg = (-up * 0.82f - moveDir * 0.42f - right * 0.10f).normalized;
                targetLKnee = (-up * 0.66f - moveDir * 0.66f - right * 0.08f).normalized;
                targetRLeg = (-up * 0.86f - moveDir * 0.32f + right * 0.10f).normalized;
                targetRKnee = (-up * 0.70f - moveDir * 0.58f + right * 0.08f).normalized;
                targetLFootPitch = 36f;
                targetRFootPitch = 36f;
                break;
            }
            case WraithPoseMode.RevelationRelax:
            {
                // Calm, gentle human posture with straight spine, arms lowered at sides, and feet planted flat & natural!
                float calmBreath = Mathf.Sin(t * 2.0f) * 0.025f;
                targetSpine = (up + fwd * calmBreath).normalized;
                targetLArm = (-up * 0.95f - right * 0.12f + fwd * 0.05f).normalized;
                targetLFore = (-up * 0.92f + fwd * 0.16f + right * 0.06f).normalized;
                targetRArm = (-up * 0.95f + right * 0.12f + fwd * 0.05f).normalized;
                targetRFore = (-up * 0.92f + fwd * 0.16f - right * 0.06f).normalized;
                targetLLeg = (-up * 0.99f - right * 0.05f).normalized;
                targetLKnee = (-up * 0.99f - right * 0.04f).normalized;
                targetRLeg = (-up * 0.99f + right * 0.05f).normalized;
                targetRKnee = (-up * 0.99f + right * 0.04f).normalized;
                targetLFootPitch = 0f;
                targetRFootPitch = 0f;
                hipYawTwistDeg = 0f;
                hipRollDeg = 0f;
                blend = 1f;
                break;
            }
            default:
                blend = 0f;
                break;
        }

        Vector3 finalSpine = Vector3.Slerp(baseSpineDir, targetSpine, blend);
        Vector3 finalLArm = Vector3.Slerp(baseLArm, targetLArm, blend);
        Vector3 finalLFore = Vector3.Slerp(baseLFore, targetLFore, blend);
        Vector3 finalRArm = Vector3.Slerp(baseRArm, targetRArm, blend);
        Vector3 finalRFore = Vector3.Slerp(baseRFore, targetRFore, blend);
        Vector3 finalLLeg = Vector3.Slerp(baseLLeg, targetLLeg, blend);
        Vector3 finalLKnee = Vector3.Slerp(baseLKnee, targetLKnee, blend);
        Vector3 finalRLeg = Vector3.Slerp(baseRLeg, targetRLeg, blend);
        Vector3 finalRKnee = Vector3.Slerp(baseRKnee, targetRKnee, blend);
        float finalLFootPitch = Mathf.Lerp(baseLFootPitch, targetLFootPitch, blend);
        float finalRFootPitch = Mathf.Lerp(baseRFootPitch, targetRFootPitch, blend);

        // Hard anatomical shoulder/arm clamp: NEVER allow upper arms to invert straight up overhead (y > 0.32)!
        finalLArm = ClampArmDirectionSafe(finalLArm, up, maxUpDot: 0.32f);
        finalRArm = ClampArmDirectionSafe(finalRArm, up, maxUpDot: 0.32f);

        // Organic pelvis/hip sway & rotation driving full-body weight transfer
        if (hips != null && wraithPoseMode != WraithPoseMode.RevelationRelax)
        {
            hips.rotation = Quaternion.AngleAxis(hipYawTwistDeg, up) * Quaternion.AngleAxis(hipRollDeg, fwd) * hips.rotation;
        }

        AlignBoneWorld(spine, chest ?? head, finalSpine, 0.88f);
        AlignBoneWorld(chest, neck ?? head, finalSpine, 0.80f);
        AlignBoneWorld(lArm, lFore, finalLArm, 1f);
        AlignBoneWorld(lFore, lHand, finalLFore, 1f);
        AlignBoneWorld(rArm, rFore, finalRArm, 1f);
        AlignBoneWorld(rFore, rHand, finalRFore, 1f);

        // Apply full fluid lower-body leg & ankle/foot articulation across ALL combat & cinematic states!
        AlignBoneWorld(lLeg, lKnee, finalLLeg, 0.94f);
        AlignBoneWorld(lKnee, lFoot, finalLKnee, 0.94f);
        AlignBoneWorld(rLeg, rKnee, finalRLeg, 0.94f);
        AlignBoneWorld(rKnee, rFoot, finalRKnee, 0.94f);

        if (lFoot != null)
        {
            lFoot.rotation = Quaternion.AngleAxis(finalLFootPitch, right) * lFoot.rotation;
        }
        if (rFoot != null)
        {
            rFoot.rotation = Quaternion.AngleAxis(finalRFootPitch, right) * rFoot.rotation;
        }

        // Gentle head tilt-back during ResurrectLevitate; calm level head during RevelationRelax
        if (head != null)
        {
            if (wraithPoseMode == WraithPoseMode.ResurrectLevitate)
            {
                float arch = Mathf.Sin(Mathf.Clamp01((wraithPoseProgress - 0.25f) / 0.65f) * Mathf.PI);
                head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(-38f * arch, 0f, 0f), 0.75f);
            }
            else if (wraithPoseMode == WraithPoseMode.RevelationRelax)
            {
                head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.identity, 0.85f);
            }
        }
    }

    private static Vector3 ClampArmDirectionSafe(Vector3 dir, Vector3 up, float maxUpDot)
    {
        Vector3 n = dir.sqrMagnitude > 0.0001f ? dir.normalized : -up;
        float upDot = Vector3.Dot(n, up);
        if (upDot > maxUpDot)
        {
            Vector3 horiz = n - up * upDot;
            if (horiz.sqrMagnitude < 0.001f) horiz = Vector3.forward;
            horiz.Normalize();
            float hLen = Mathf.Sqrt(Mathf.Max(0.01f, 1f - maxUpDot * maxUpDot));
            n = (horiz * hLen + up * maxUpDot).normalized;
        }
        return n;
    }

    private static void AlignBoneWorld(Transform bone, Transform childBone, Vector3 desiredWorldDir, float weight = 1f)
    {
        if (bone == null || childBone == null) return;
        Vector3 cur = childBone.position - bone.position;
        if (cur.sqrMagnitude < 0.00005f || desiredWorldDir.sqrMagnitude < 0.00005f) return;
        Quaternion delta = Quaternion.FromToRotation(cur.normalized, desiredWorldDir.normalized);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) * bone.rotation;
    }

    private void ClearAllAnimatorTriggers()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Trigger)
            {
                animator.ResetTrigger(p.name);
            }
        }
    }

    // -------------------------------------------------------------------------
    // SAFE ANIMATOR HELPERS
    // -------------------------------------------------------------------------
    private void SetAnimatorFloat(string param, float value)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Float)
            {
                animator.SetFloat(param, value);
                return;
            }
        }
    }

    private void SetAnimatorBool(string param, bool value)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Bool)
            {
                animator.SetBool(param, value);
                return;
            }
        }
    }

    private void SetAnimatorInt(string param, int value)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Int)
            {
                animator.SetInteger(param, value);
                return;
            }
        }
    }

    private void SetAnimatorTrigger(string param)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Trigger)
            {
                animator.SetTrigger(param);
                return;
            }
        }
    }
}
