using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        IsAnyBossDying = false;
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

    [Header("Over-Water Lunge & Heavy Smash")]
    public float lungeInterval = 4.6f;
    public float act2LungeInterval = 3.3f;
    public float act3LungeInterval = 2.45f;
    public float lungeSpeed = 16.5f;
    public float lungeDuration = 0.50f;
    public float lungeArcHeight = 1.85f;
    public float lungeTelegraphDuration = 0.36f;
    public float waterGlideSubmergeOffset = 0.35f;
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

    // Animated water wake / breach splash ripple rings
    private LineRenderer wakeRippleRing;
    private Material wakeRippleMaterial;
    private float wakeRippleTimer;
    private float wakeRippleDuration = 1.0f;
    private float wakeRippleMaxRadius = 2.4f;
    private Color wakeRippleColor = new Color(0.90f, 0.18f, 0.20f, 0.82f);

    public bool IsDefeated => isDefeated;
    public bool IsBreachingIntro => isBreachingIntro || isTransitioningAct;
    public bool IsPhase2 => isPhase2;
    public int CurrentAct => currentAct;
    public bool HasAct3Resurrection => hasAct3Resurrection;

    void OnEnable()
    {
        if (!ActiveBosses.Contains(this)) ActiveBosses.Add(this);
    }

    void OnDisable()
    {
        ActiveBosses.Remove(this);
        if (cameraLockedByBreach)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            cameraLockedByBreach = false;
        }
    }

    void OnDestroy()
    {
        ActiveBosses.Remove(this);
        if (ActiveBosses.Count == 0)
        {
            IsAnyBossDying = false;
            DeadweightHUD.Instance?.HideBossBar();
        }
        if (cameraLockedByBreach)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            cameraLockedByBreach = false;
        }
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

        BuildAppearanceRig();
        RefreshCachedRenderers();
        CreateWakeRippleRing();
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
            1 => new Color(0.76f, 0.14f, 0.18f, 1f),
            2 => new Color(0.92f, 0.24f, 0.12f, 1f),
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
    /// Dramatically breaches the Boss up out of the dark water with churning ripples,
    /// splash spray droplets, roar animation, face flash, and cinematic camera beat.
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
        StartCoroutine(WaterBreachIntroRoutine(breachWorldPos));
    }

    private IEnumerator WaterBreachIntroRoutine(Vector3 breachPos)
    {
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);
        Vector3 surfacePos = new Vector3(breachPos.x, waveY - waterGlideSubmergeOffset, breachPos.z);
        Vector3 underwaterPos = new Vector3(breachPos.x, waveY - 3.65f, breachPos.z);

        Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - surfacePos) : Vector3.back;
        toPlayer.y = 0f;
        Quaternion facePlayerRot = toPlayer.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up)
            : Quaternion.identity;

        transform.SetPositionAndRotation(underwaterPos, facePlayerRot * Quaternion.Euler(-22f, 0f, 0f));

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
        Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;

        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = true;
            cameraLockedByBreach = true;
            if (orbitCam != null) orbitCam.enabled = false;
        }

        // Phase 1: Churning boil before eruption
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.04f, breachPos.z), 3.6f, 0.95f, new Color(0.95f, 0.18f, 0.20f, 0.94f), 0.11f);
        TriggerWakeRipple(3.0f, 0.72f, new Color(0.88f, 0.94f, 1.0f, 0.90f));
        PlayBreachRoar(0.85f);

        Vector3 lookTargetChurn = new Vector3(breachPos.x, waveY + 1.15f, breachPos.z);
        float churnDur = 0.44f;
        float t = 0f;
        while (t < churnDur)
        {
            t += Time.deltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / churnDur));
            if (canDriveCam)
            {
                Quaternion targetLook = Quaternion.LookRotation((lookTargetChurn - savedCamPos).normalized, Vector3.up);
                cam.transform.position = savedCamPos + Random.insideUnitSphere * (0.05f * s);
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, targetLook, s * 0.88f);
            }
            yield return null;
        }

        // Phase 2: Explosive water breach + menacing upright surge & heavy claw slam (NEVER horizontal swimming!)
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 1.2f);
        SetAnimatorTrigger("HeavyAttack");
        horrorOverlay?.PlaySpawnMistVfx(new Vector3(breachPos.x, waveY + 0.2f, breachPos.z), isCrimson: true);
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), 5.6f, 1.20f, new Color(0.86f, 0.94f, 1.0f, 0.96f), 0.15f);
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.06f, breachPos.z), 4.2f, 0.90f, new Color(0.98f, 0.16f, 0.16f, 0.92f), 0.12f);
        SpawnWaterSprayBurst(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), dropletCount: 20, upwardForce: 6.4f, spreadRadius: 2.9f);
        Day2ScreenJumpscare.TriggerFace(Day2ScreenJumpscare.JumpscareFace.Boss, duration: 0.44f, customWhisper: null, intensity: 1.18f, showWhisperNotification: false);

        Vector3 crestPos = new Vector3(breachPos.x, waveY + 0.72f, breachPos.z);
        float riseDur = 0.65f;
        t = 0f;
        while (t < riseDur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / riseDur);
            float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
            transform.position = Vector3.Lerp(underwaterPos, crestPos, easeOut);
            float leanBack = Mathf.Lerp(-24f, 5f, easeOut);
            transform.rotation = facePlayerRot * Quaternion.Euler(leanBack, 0f, 0f);

            if (canDriveCam)
            {
                Vector3 bossFocus = transform.position + Vector3.up * 1.70f;
                Quaternion focusRot = Quaternion.LookRotation((bossFocus - savedCamPos).normalized, Vector3.up);
                cam.transform.position = savedCamPos + Random.insideUnitSphere * Mathf.Lerp(0.12f, 0.02f, u);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, focusRot, Time.deltaTime * 11f);
            }
            yield return null;
        }

        // Phase 3: Settle onto the live waves
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), 4.8f, 1.05f, new Color(0.84f, 0.92f, 0.98f, 0.90f), 0.11f);
        float settleDur = 0.42f;
        t = 0f;
        while (t < settleDur)
        {
            t += Time.deltaTime;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / settleDur));
            float liveWave = BlackwaterWaterPhysics.SampleWaveHeight(surfacePos);
            Vector3 liveSettle = new Vector3(surfacePos.x, liveWave - waterGlideSubmergeOffset, surfacePos.z);
            transform.position = Vector3.Lerp(crestPos, liveSettle, u);
            transform.rotation = Quaternion.Slerp(transform.rotation, facePlayerRot, u);

            if (canDriveCam)
            {
                Vector3 bossFocus = transform.position + Vector3.up * 1.55f;
                Quaternion focusRot = Quaternion.LookRotation((bossFocus - savedCamPos).normalized, Vector3.up);
                cam.transform.position = Vector3.Lerp(cam.transform.position, savedCamPos, Time.deltaTime * 10f);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, focusRot, Time.deltaTime * 9f);
            }
            yield return null;
        }

        if (!bossBarShown)
        {
            bossBarShown = true;
            ShowCurrentActBossBar();
        }
        DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat the Manifestation (Swap to Rifle [3])");
        DeadweightHUD.Instance?.ShowNotification("SHE BREACHED THE BLACK WATER!\nSwap to your Rifle [3] — keep moving!", 4.2f);

        yield return new WaitForSeconds(0.26f);

        if (canDriveCam)
        {
            cam.transform.position = savedCamPos;
            Vector3 euler = cam.transform.eulerAngles;
            float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            if (orbitCam != null)
            {
                orbitCam.SetAngles(euler.y, -pitch);
                bool aboardDriving = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsDrivingBoat;
                orbitCam.enabled = orbitWasEnabled || !aboardDriving;
            }
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            cameraLockedByBreach = false;
        }

        nextLungeTime = Time.time + Mathf.Min(3.0f, lungeInterval * 0.72f);
        nextAttackTime = Time.time + 0.75f;
        isBreachingIntro = false;
    }

    void Update()
    {
        if (isDefeated || isBreachingIntro || isTransitioningAct || EnemyKillSequence.IsPlaying || targetPlayer == null || Time.timeScale == 0f)
        {
            UpdateWakeRippleRing(active: isBreachingIntro || isTransitioningAct);
            return;
        }

        BoatController activeBoat = BoatController.ActiveBoat;
        bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;
        float effectiveAttackRange = playerOnBoat ? Mathf.Max(attackRange, boatAttackRange) : attackRange;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        if (!isLunging && distance > 0.05f)
        {
            Quaternion lookRot = Quaternion.LookRotation(toPlayer.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * rotationSpeed);
        }

        // Aggressive over-water/over-land lunge available across ALL Acts (fastest & deadliest in Act 3!)
        float minLungeDist = effectiveAttackRange + (currentAct >= 3 ? 1.15f : 1.55f);
        if (!isLunging && Time.time >= nextLungeTime && distance > minLungeDist && distance <= 34f)
        {
            StartCoroutine(WaterLungeRoutine(effectiveAttackRange, canChainDoubleLunge: currentAct >= 3 && allowDoubleLungeInAct3));
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        if (isLunging)
        {
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        bool overWaterNow = IsOverWater(transform.position);
        // Keep the Boss upright in her menacing Boss_Chase / Boss_Idle glide over the waves — NEVER horizontal freestyle swimming!
        SetAnimatorBool("IsSwimming", false);

        if (distance > effectiveAttackRange)
        {
            float actMult = currentAct >= 3 ? act3SpeedMultiplier : (currentAct == 2 ? act2SpeedMultiplier : 1f);
            float spd = moveSpeed * actMult;
            // Subtle zig-zag flanking weave during Act 2/3 when mid-distance so she's harder to line up easy headshots on!
            Vector3 moveDir = toPlayer.normalized;
            if (currentAct >= 2 && distance > effectiveAttackRange + 2.2f && distance < 18f)
            {
                Vector3 rightPerp = Vector3.Cross(Vector3.up, moveDir);
                float weaveAmp = currentAct >= 3 ? 0.42f : 0.24f;
                float weaveFreq = currentAct >= 3 ? 3.4f : 2.2f;
                moveDir = (moveDir + rightPerp * (Mathf.Sin(Time.time * weaveFreq) * weaveAmp)).normalized;
            }

            Vector3 nextPos = transform.position + moveDir * (spd * Time.deltaTime);
            nextPos = KeepOutsideBoatHull(nextPos, activeBoat, playerOnBoat);
            transform.position = SnapToGroundOrWater(nextPos);
            SetAnimatorFloat("Speed", currentAct >= 3 ? 1.45f : (currentAct == 2 ? 1.22f : 1.0f));
        }
        else
        {
            Vector3 holdPos = KeepOutsideBoatHull(transform.position, activeBoat, playerOnBoat);
            transform.position = SnapToGroundOrWater(holdPos);
            SetAnimatorFloat("Speed", 0f);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
        }

        if (overWaterNow && wakeRippleTimer >= wakeRippleDuration * 0.58f)
        {
            Color ripCol = currentAct >= 3
                ? new Color(1.0f, 0.08f, 0.14f, 0.88f)
                : new Color(0.88f, 0.22f, 0.24f, 0.76f);
            TriggerWakeRipple(currentAct >= 3 ? 3.1f : (currentAct == 2 ? 2.55f : 2.0f), 0.78f, ripCol);
        }
        UpdateWakeRippleRing(active: overWaterNow);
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
            if (currentAct >= 2)
            {
                PlayBreachRoar(currentAct >= 3 ? 0.58f : 0.42f);
            }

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

            Vector3 landPosXZ = KeepOutsideBoatHull(launchPos + lungeDir * leapDist, activeBoat, playerOnBoat);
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
                horiz = KeepOutsideBoatHull(horiz, activeBoat, playerOnBoat);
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
        // Generous hull clearance (including overhanging bow nose) so the Boss NEVER clips inside the boat deck!
        float padX = ext.x + 1.85f;
        float padZ = ext.z + 1.85f;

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
        float cd = currentAct >= 3 ? act3AttackCooldown : (currentAct == 2 ? act2AttackCooldown : attackCooldown);
        nextAttackTime = Time.time + cd;
        attacksPerformedCount++;

        bool useHeavySmash = forceHeavy || (currentAct >= 2 && attacksPerformedCount % 3 == 0);
        SetAnimatorTrigger(useHeavySmash ? "HeavyAttack" : "Attack");

        if (useHeavySmash)
        {
            PlayHeavySmashAudio();
            float waveY = IsOverWater(transform.position)
                ? BlackwaterWaterPhysics.SampleWaveHeight(transform.position) + 0.06f
                : transform.position.y + 0.06f;
            SpawnTransientSplashRing(
                new Vector3(transform.position.x, waveY, transform.position.z),
                4.8f, 0.75f, new Color(1.0f, 0.16f, 0.14f, 0.95f), 0.15f);
        }
        else
        {
            PlaySlashAudio();
        }

        float dmg = currentAct >= 3 ? act3AttackDamage : attackDamage;
        if (useHeavySmash) dmg *= 1.22f;

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(dmg, transform, animator, Day2ScreenJumpscare.JumpscareFace.Boss);
        }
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

    /// <summary>Act II escalation (50% HP): enraged roar, crimson aura, faster movement & heavy smash combos.</summary>
    public void EnterAct2Unleashed()
    {
        if (currentAct >= 2) return;
        currentAct = 2;
        isPhase2 = true;
        SetAnimatorInt("ActIndex", 2);
        SetAnimatorTrigger("Roar");
        ApplyActVisualState(act: 2);
        PlayBreachRoar(0.92f);

        ShowCurrentActBossBar();
        DeadweightHUD.Instance?.TriggerJumpscareFlash(0.65f);
        DeadweightHUD.Instance?.ShowNotification(
            hasAct3Resurrection
                ? "<color=#FF9E8A><b>ACT II — UNLEASHED:</b> She shrieks across the water! Her speed surges—stay sharp!</color>"
                : "<color=#FFD8C8><b>PHASE II:</b> Her shroud tears away... Beneath the mist, it's <b>YOUR WIFE!</b></color>",
            4.5f);

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
        SpawnTransientSplashRing(
            new Vector3(transform.position.x, waveY + 0.08f, transform.position.z),
            5.8f, 1.15f, new Color(1.0f, 0.34f, 0.16f, 0.96f), 0.17f);
    }

    /// <summary>Legacy compatibility alias for Act II transition.</summary>
    public void EnterPhase2WifeReveal() => EnterAct2Unleashed();

    /// <summary>
    /// THE 3-ACT PLOT TWIST (Standard & Nightmare):
    /// Player drains Boss HP to 0 at end of Act II -> Boss collapses motionless onto its knees ("DEFEATED...?")
    /// -> 1.8 seconds of false relief -> SUDDEN BOSS FACE JUMPSCARE + ROAR + EXPLOSIVE HEALTH REGENERATION into Act III!!
    /// </summary>
    private IEnumerator Act3FakeDeathAndResurrectionRoutine()
    {
        isTransitioningAct = true;
        isLunging = false;
        SetAnimatorBool("IsLunging", false);
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("Speed", 0f);

        // 1. Fake-out collapse onto knees! Health bar reads 0 and dims to dead grey.
        SetAnimatorTrigger("FakeDeath");
        DeadweightHUD.Instance?.UpdateBossBar(0f, currentActMaxHealth);
        DeadweightHUD.Instance?.SetBossBarAccent(new Color(0.35f, 0.36f, 0.40f, 0.85f), "THE DROWNING ECHO  —  DEFEATED...?");
        DeadweightHUD.Instance?.ShowNotification("She collapses into the black water... Is it finally over?", 2.2f);
        if (bossFaceLight != null) bossFaceLight.intensity = 0.25f;

        // Wait 1.85s of eerie false victory so the player genuinely thinks they won!
        yield return new WaitForSeconds(1.85f);

        // 2. SUDDEN NIGHTMARE TWIST: ULTRA-FAST BOSS FACE JUMPSCARE + EXPLOSIVE RESURRECTION!
        currentAct = 3;
        isPhase2 = true;
        currentActMaxHealth = Mathf.Max(800f, act3RegenHealth);
        SetAnimatorInt("ActIndex", 3);
        SetAnimatorTrigger("Resurrect");

        Day2ScreenJumpscare.TriggerFace(
            Day2ScreenJumpscare.JumpscareFace.Boss,
            duration: 0.56f,
            customWhisper: null,
            intensity: 1.35f,
            showWhisperNotification: false);
        PlayBreachRoar(1.0f);

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
        Vector3 burstOrigin = new Vector3(transform.position.x, IsOverWater(transform.position) ? waveY + 0.08f : transform.position.y + 0.12f, transform.position.z);
        SpawnTransientSplashRing(burstOrigin, 7.2f, 1.35f, new Color(1.0f, 0.05f, 0.12f, 1.0f), 0.22f);
        SpawnTransientSplashRing(burstOrigin, 5.2f, 1.05f, new Color(1.0f, 0.85f, 0.85f, 0.95f), 0.16f);
        SpawnWaterSprayBurst(burstOrigin, dropletCount: 24, upwardForce: 7.4f, spreadRadius: 3.6f);
        horrorOverlay?.PlaySpawnMistVfx(transform.position, isCrimson: true);

        ApplyActVisualState(act: 3);
        DeadweightHUD.Instance?.ShowBossBar(act3DisplayName, 0f, currentActMaxHealth);
        DeadweightHUD.Instance?.SetBossBarAccent(new Color(1.0f, 0.05f, 0.14f, 1f), act3DisplayName);
        DeadweightHUD.Instance?.ShowNotification(
            "<color=#FF3A44><b>ACT III — IT'S NOT OVER!</b>\nShe violently snaps back up — HER HEALTH IS REGENERATING! FIGHT FOR YOUR LIFE!</color>",
            5.0f);

        // 3. Visibly regenerate Boss Health Bar from 0 -> 100% during her Resurrection Scream!
        float regenDuration = 1.65f;
        float t = 0f;
        while (t < regenDuration)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / regenDuration);
            float ease = 1f - (1f - u) * (1f - u);
            currentHealth = Mathf.Lerp(0f, currentActMaxHealth, ease);
            DeadweightHUD.Instance?.UpdateBossBar(currentHealth, currentActMaxHealth);

            if (bossFaceLight != null)
            {
                bossFaceLight.intensity = Mathf.Lerp(2.0f, 6.2f, ease) + Mathf.Sin(t * 26f) * 1.2f;
            }
            yield return null;
        }

        currentHealth = currentActMaxHealth;
        DeadweightHUD.Instance?.UpdateBossBar(currentHealth, currentActMaxHealth);
        nextLungeTime = Time.time + 1.45f;
        nextAttackTime = Time.time + 0.60f;
        isTransitioningAct = false;
    }

    /// <summary>
    /// Reveals His Wife's true human appearance for the emotional Truth Cutscene after final defeat
    /// (while keeping the terrifying BossMonster model active during the actual combat fight).
    /// </summary>
    public void ForceRevealPhase2WifeFace()
    {
        isPhase2 = true;
        if (bossMonsterModel != null && cutsceneWifeModel == null)
        {
            GameObject wifeActor = Resources.Load<GameObject>("Deadweight/Characters/Actor_TheWife");
            if (wifeActor != null)
            {
                cutsceneWifeModel = Instantiate(wifeActor, transform);
                cutsceneWifeModel.name = "Cutscene_TheWifeModel";
                cutsceneWifeModel.transform.localPosition = Vector3.zero;
                cutsceneWifeModel.transform.localRotation = Quaternion.identity;
                cutsceneWifeModel.transform.localScale = Vector3.one;
                bossMonsterModel.SetActive(false);
            }
        }
        else if (cutsceneWifeModel != null)
        {
            if (bossMonsterModel != null) bossMonsterModel.SetActive(false);
            cutsceneWifeModel.SetActive(true);
        }

        if (bossFaceLight != null)
        {
            bossFaceLight.color = new Color(1.0f, 0.94f, 0.88f);
            bossFaceLight.intensity = 0.75f;
            bossFaceLight.range = 4.5f;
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
        if (bossFaceLight != null)
        {
            if (act >= 3)
            {
                bossFaceLight.color = new Color(1.0f, 0.14f, 0.16f);
                bossFaceLight.intensity = 5.6f;
            }
            else if (act == 2)
            {
                bossFaceLight.color = new Color(1.0f, 0.36f, 0.22f);
                bossFaceLight.intensity = 3.8f;
            }
            else
            {
                bossFaceLight.color = new Color(0.45f, 0.72f, 0.95f);
                bossFaceLight.intensity = 2.4f;
            }
        }

        Color tint = act >= 3
            ? new Color(1.0f, 0.74f, 0.74f, 1f)
            : act == 2
                ? new Color(0.95f, 0.88f, 0.86f, 1f)
                : Color.white;
        Color emission = act >= 3
            ? new Color(0.32f, 0.03f, 0.05f)
            : act == 2
                ? new Color(0.16f, 0.04f, 0.04f)
                : new Color(0.03f, 0.07f, 0.10f);

        Transform modelRoot = transform.Find("CharacterModel") ?? transform;
        foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))) continue;
            Material mat = r.material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission);
        }

        RefreshCachedRenderers();
    }

    private void OnDefeated()
    {
        if (isDefeated) return;
        isDefeated = true;
        isLunging = false;
        isBreachingIntro = false;
        isTransitioningAct = false;
        ActiveBosses.Remove(this);

        SetAnimatorBool("IsLunging", false);
        SetAnimatorBool("IsSwimming", false);
        SetAnimatorBool("IsDead", true);
        SetAnimatorFloat("Speed", 0f);
        SetAnimatorTrigger("Die");
        horrorOverlay?.SetSuppressMotion(true);
        PlayDeathAudio();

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
        // Let the dramatic Boss_Death collapse animation play out cleanly (never pop out!)
        horrorOverlay?.PlayDeathDissolveVfx(transform.position, isCrimson: true);
        yield return new WaitForSeconds(2.15f);

        foreach (Renderer r in cachedRenderers)
        {
            if (r == null) continue;
            Material mat = r.material;
            Color calm = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", calm);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", calm);
        }

        IsAnyBossDying = false;
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.NotifyBossDefeated(this);
        }
        else
        {
            VanishAfterCutscene();
        }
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
        Color flash = new Color(1.0f, 0.24f, 0.22f, 1f);
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] == null) continue;
            Material mat = cachedRenderers[i].material;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", flash);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", flash);
        }

        yield return new WaitForSeconds(0.08f);

        if (!isDefeated)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                if (cachedRenderers[i] == null) continue;
                Material mat = cachedRenderers[i].material;
                Color restore = (baseColors != null && i < baseColors.Length) ? baseColors[i] : Color.white;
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
        if (TryFindDryGroundHeight(position, out float dryY)) return dryY + 0.05f;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(position);
        return waveY - waterGlideSubmergeOffset;
    }

    private Vector3 SnapToGroundOrWater(Vector3 position)
    {
        if (TryFindDryGroundHeight(position, out float dryY))
        {
            position.y = Mathf.Lerp(transform.position.y, dryY + 0.05f, 1f - Mathf.Exp(-14f * Time.deltaTime));
            return position;
        }

        if (position.z >= BlackwaterWaterPhysics.ShorelineZ - 0.5f)
        {
            float waveY = BlackwaterWaterPhysics.SampleWaveHeight(position);
            float bob = Mathf.Sin(Time.time * 3.6f) * 0.09f;
            float waterTargetY = waveY - waterGlideSubmergeOffset + bob;
            position.y = Mathf.Lerp(transform.position.y, waterTargetY, 1f - Mathf.Exp(-9f * Time.deltaTime));
        }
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
        StartCoroutine(TransientSplashRingRoutine(centerPos, maxRadius, duration, color, startWidth));
    }

    private IEnumerator TransientSplashRingRoutine(Vector3 centerPos, float maxRadius, float duration, Color color, float startWidth)
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) yield break;

        GameObject obj = new GameObject("BossBreachSplashRing");
        LineRenderer lr = obj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 32;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material mat = new Material(shader) { color = Color.white };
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

            float waveY = IsOverWater(centerPos) ? BlackwaterWaterPhysics.SampleWaveHeight(centerPos) + 0.05f : centerPos.y;
            for (int i = 0; i < 32; i++)
            {
                float ang = i * Mathf.PI * 2f / 32f;
                lr.SetPosition(i, new Vector3(centerPos.x + Mathf.Cos(ang) * radius, waveY, centerPos.z + Mathf.Sin(ang) * radius));
            }
            yield return null;
        }

        Destroy(mat);
        Destroy(obj);
    }

    private void SpawnWaterSprayBurst(Vector3 origin, int dropletCount, float upwardForce, float spreadRadius)
    {
        StartCoroutine(WaterSprayBurstRoutine(origin, dropletCount, upwardForce, spreadRadius));
    }

    private IEnumerator WaterSprayBurstRoutine(Vector3 origin, int dropletCount, float upwardForce, float spreadRadius)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Material dropletMat = shader != null ? new Material(shader) { color = new Color(0.84f, 0.92f, 0.98f, 0.85f) } : null;

        Transform[] droplets = new Transform[dropletCount];
        Vector3[] velocities = new Vector3[dropletCount];
        Vector3[] baseScales = new Vector3[dropletCount];

        for (int i = 0; i < dropletCount; i++)
        {
            GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            drop.name = "BossWaterSpray";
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

        for (int i = 0; i < dropletCount; i++)
        {
            if (droplets[i] != null) Destroy(droplets[i].gameObject);
        }
        if (dropletMat != null) Destroy(dropletMat);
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
