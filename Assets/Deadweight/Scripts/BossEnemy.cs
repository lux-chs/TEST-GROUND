using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class BossEnemy : MonoBehaviour, IDamageable
{
    public static readonly List<BossEnemy> ActiveBosses = new List<BossEnemy>();
    private static AudioClip cachedBreachRoarClip;

    [Header("Boss Identity & Stats")]
    public string bossDisplayName = "THE DROWNING ECHO";
    public string phase2DisplayName = "THE DROWNING ECHO — HIS WIFE";
    public float maxHealth = 350f;
    public float moveSpeed = 3.6f;
    public float phase2SpeedMultiplier = 1.35f;
    public float rotationSpeed = 7f;
    public float attackRange = 2.2f;
    public float boatAttackRange = 3.35f;
    public float attackDamage = 24f;
    public float attackCooldown = 1.5f;

    [Header("Over-Water Lunge")]
    public float lungeInterval = 6.2f;
    public float phase2LungeInterval = 4.2f;
    public float lungeSpeed = 12.0f;
    public float lungeDuration = 0.58f;
    public float lungeArcHeight = 1.70f;
    public float lungeTelegraphDuration = 0.44f;
    public float waterGlideSubmergeOffset = 0.45f;
    public LayerMask groundMask = ~0;

    [Header("Optional References")]
    public Animator animator;
    public AudioSource audioSource;
    public AudioClip hitClip;
    public AudioClip attackClip;
    public AudioClip phase2RoarClip;

    private float currentHealth;
    private Transform targetPlayer;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private float nextLungeTime;
    private bool isPhase2;
    private bool isDefeated;
    private bool isLunging;
    private bool isBreachingIntro;
    private bool bossBarShown;
    private bool cameraLockedByBreach;
    private Renderer[] cachedRenderers;
    private Color[] baseColors;

    // 2-Phase visual rig (Phase 1: Normal Ghost Form -> Phase 2: Wife's Face Reveal)
    private bool hasCustomCharacterModel;
    private GameObject phase1GhostFormRoot;
    private GameObject phase2WifeFaceRoot;
    private Light bossFaceLight;
    private Material wifeFaceTextureMat;
    private Texture2D wifeFacePortraitTex;

    // Animated water wake / breach splash ripple rings
    private LineRenderer wakeRippleRing;
    private Material wakeRippleMaterial;
    private float wakeRippleTimer;
    private float wakeRippleDuration = 1.0f;
    private float wakeRippleMaxRadius = 2.2f;
    private Color wakeRippleColor = new Color(0.85f, 0.22f, 0.24f, 0.78f);

    public bool IsDefeated => isDefeated;
    public bool IsBreachingIntro => isBreachingIntro;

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
        if (cameraLockedByBreach)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            cameraLockedByBreach = false;
        }
        if (wakeRippleRing != null) Destroy(wakeRippleRing.gameObject);
        if (wakeRippleMaterial != null) Destroy(wakeRippleMaterial);
        if (wifeFaceTextureMat != null) Destroy(wifeFaceTextureMat);
        if (wifeFacePortraitTex != null) Destroy(wifeFacePortraitTex);
    }

    void Awake()
    {
        currentHealth = maxHealth;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        BuildTwoPhaseAppearanceRig();
        RefreshCachedRenderers();
        CreateWakeRippleRing();
    }

    private void RefreshCachedRenderers()
    {
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        baseColors = new Color[cachedRenderers.Length];
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] == null) continue;
            Material mat = cachedRenderers[i].material;
            if (mat.HasProperty("_BaseColor"))
            {
                baseColors[i] = mat.GetColor("_BaseColor");
            }
            else if (mat.HasProperty("_Color"))
            {
                baseColors[i] = mat.color;
            }
            else
            {
                baseColors[i] = Color.white;
            }
        }
    }

    void Start()
    {
        CachePlayerReferences();
        nextLungeTime = Time.time + lungeInterval * 0.85f;

        if (!isBreachingIntro && !bossBarShown)
        {
            bossBarShown = true;
            DeadweightHUD.Instance?.ShowBossBar(bossDisplayName, currentHealth, maxHealth);
        }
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
    /// splash spray droplets, roar audio, and a brief cinematic camera beat before combat begins.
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

        // Face the player immediately from beneath the surface
        Vector3 toPlayer = targetPlayer != null ? (targetPlayer.position - surfacePos) : Vector3.back;
        toPlayer.y = 0f;
        Quaternion facePlayerRot = toPlayer.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up)
            : Quaternion.identity;

        transform.SetPositionAndRotation(underwaterPos, facePlayerRot * Quaternion.Euler(-22f, 0f, 0f));

        // Take brief cinematic camera beat (safe with both ThirdPersonOrbitCamBasic and BoatController)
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

        // Phase 1 (0.00 - 0.45s): Water churn & surface boil before she breaks through
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.04f, breachPos.z), 3.4f, 0.95f, new Color(0.92f, 0.22f, 0.22f, 0.92f), 0.10f);
        TriggerWakeRipple(2.8f, 0.70f, new Color(0.88f, 0.94f, 1.0f, 0.88f));
        PlayBreachRoar();

        Vector3 lookTargetChurn = new Vector3(breachPos.x, waveY + 0.95f, breachPos.z);
        float churnDur = 0.45f;
        float t = 0f;
        while (t < churnDur)
        {
            t += Time.deltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / churnDur));
            if (canDriveCam)
            {
                Quaternion targetLook = Quaternion.LookRotation((lookTargetChurn - savedCamPos).normalized, Vector3.up);
                Vector3 tremor = Random.insideUnitSphere * (0.04f * s);
                cam.transform.position = savedCamPos + tremor;
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, targetLook, s * 0.85f);
            }
            yield return null;
        }

        // Phase 2 (0.45 - 1.48s): Explosive water breach rise + splash rings & spray droplets!
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), 5.2f, 1.15f, new Color(0.86f, 0.94f, 1.0f, 0.95f), 0.14f);
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.06f, breachPos.z), 3.8f, 0.85f, new Color(0.95f, 0.20f, 0.18f, 0.90f), 0.11f);
        SpawnWaterSprayBurst(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), dropletCount: 16, upwardForce: 5.8f, spreadRadius: 2.6f);
        DeadweightHUD.Instance?.TriggerJumpscareFlash(0.68f);

        Vector3 crestPos = new Vector3(breachPos.x, waveY + 0.65f, breachPos.z);
        float riseDur = 0.68f;
        t = 0f;
        while (t < riseDur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / riseDur);
            float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
            transform.position = Vector3.Lerp(underwaterPos, crestPos, easeOut);
            float leanBack = Mathf.Lerp(-26f, 6f, easeOut);
            transform.rotation = facePlayerRot * Quaternion.Euler(leanBack, 0f, 0f);

            if (canDriveCam)
            {
                Vector3 bossFocus = transform.position + Vector3.up * 1.55f;
                Quaternion focusRot = Quaternion.LookRotation((bossFocus - savedCamPos).normalized, Vector3.up);
                float shakeAmp = Mathf.Lerp(0.11f, 0.02f, u);
                cam.transform.position = savedCamPos + Random.insideUnitSphere * shakeAmp;
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, focusRot, Time.deltaTime * 11f);
            }
            yield return null;
        }

        // Phase 3 (1.13 - 1.65s): Settle menacingly onto the live waves with a secondary splash ring
        SpawnTransientSplashRing(new Vector3(breachPos.x, waveY + 0.05f, breachPos.z), 4.6f, 1.05f, new Color(0.84f, 0.92f, 0.98f, 0.88f), 0.10f);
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
                Vector3 bossFocus = transform.position + Vector3.up * 1.45f;
                Quaternion focusRot = Quaternion.LookRotation((bossFocus - savedCamPos).normalized, Vector3.up);
                cam.transform.position = Vector3.Lerp(cam.transform.position, savedCamPos, Time.deltaTime * 10f);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, focusRot, Time.deltaTime * 9f);
            }
            yield return null;
        }

        // Reveal Boss Health Bar & combat callout
        if (!bossBarShown)
        {
            bossBarShown = true;
            DeadweightHUD.Instance?.ShowBossBar(bossDisplayName, currentHealth, maxHealth);
        }
        DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat the Manifestation (Swap to Rifle [3])");
        DeadweightHUD.Instance?.ShowNotification("SHE BREACHED THE BLACK WATER!\nSwap to your Rifle [3] and fight!", 4.2f);

        // Hold confrontation beat briefly then smoothly hand camera control back to the player
        yield return new WaitForSeconds(0.32f);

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

        nextLungeTime = Time.time + 3.6f;
        nextAttackTime = Time.time + 0.9f;
        isBreachingIntro = false;
    }

    void Update()
    {
        if (isDefeated || isBreachingIntro || targetPlayer == null || Time.timeScale == 0f)
        {
            UpdateWakeRippleRing(active: isBreachingIntro);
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

        // Over-water lunge available in BOTH Phase 1 (spaced) and Phase 2 (aggressive)
        if (!isLunging && Time.time >= nextLungeTime && distance > effectiveAttackRange + 1.6f && distance <= 28f)
        {
            StartCoroutine(WaterLungeRoutine(effectiveAttackRange));
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        if (isLunging)
        {
            UpdateWakeRippleRing(active: IsOverWater(transform.position));
            return;
        }

        if (distance > effectiveAttackRange)
        {
            float spd = moveSpeed * (isPhase2 ? phase2SpeedMultiplier : 1f);
            Vector3 nextPos = transform.position + toPlayer.normalized * (spd * Time.deltaTime);
            nextPos = KeepOutsideBoatHull(nextPos, activeBoat, playerOnBoat);
            transform.position = SnapToGroundOrWater(nextPos);
            SetAnimatorFloat("Speed", 1f);
        }
        else
        {
            // Keep riding live waves smoothly even while in strike range beside the boat
            Vector3 holdPos = KeepOutsideBoatHull(transform.position, activeBoat, playerOnBoat);
            transform.position = SnapToGroundOrWater(holdPos);
            SetAnimatorFloat("Speed", 0f);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
        }

        bool overWater = IsOverWater(transform.position);
        if (overWater && wakeRippleTimer >= wakeRippleDuration * 0.65f)
        {
            TriggerWakeRipple(isPhase2 ? 2.45f : 1.95f, 0.85f, new Color(0.86f, 0.24f, 0.24f, 0.72f));
        }
        UpdateWakeRippleRing(active: overWater);
    }

    private IEnumerator WaterLungeRoutine(float effectiveAttackRange)
    {
        isLunging = true;
        float cd = isPhase2 ? phase2LungeInterval : lungeInterval;
        nextLungeTime = Time.time + cd;

        // 1. Telegraph crouch / coil on the water with crimson warning ring
        Vector3 startPos = transform.position;
        bool startsOverWater = IsOverWater(startPos);
        if (startsOverWater)
        {
            float waveStart = BlackwaterWaterPhysics.SampleWaveHeight(startPos);
            SpawnTransientSplashRing(new Vector3(startPos.x, waveStart + 0.04f, startPos.z), 3.0f, 0.65f, new Color(1f, 0.22f, 0.18f, 0.92f), 0.10f);
        }
        if (isPhase2)
        {
            PlayBreachRoar(0.45f);
        }

        float teleT = 0f;
        while (teleT < lungeTelegraphDuration && !isDefeated && targetPlayer != null)
        {
            teleT += Time.deltaTime;
            float u = Mathf.Clamp01(teleT / Mathf.Max(0.1f, lungeTelegraphDuration));
            Vector3 aimDir = targetPlayer.position - transform.position;
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude > 0.001f)
            {
                Quaternion aimRot = Quaternion.LookRotation(aimDir.normalized, Vector3.up) * Quaternion.Euler(-16f * u, 0f, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, Time.deltaTime * 14f);
            }
            if (startsOverWater)
            {
                float w = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
                Vector3 p = transform.position;
                p.y = Mathf.Lerp(p.y, w - waterGlideSubmergeOffset - 0.52f * u, Time.deltaTime * 12f);
                transform.position = p;
            }
            yield return null;
        }

        if (isDefeated || targetPlayer == null)
        {
            isLunging = false;
            yield break;
        }

        // 2. Compute leap target over the water toward the player's current position (stopping outside boat hull)
        BoatController activeBoat = BoatController.ActiveBoat;
        bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;

        Vector3 launchPos = transform.position;
        Vector3 rawToPlayer = targetPlayer.position - launchPos;
        rawToPlayer.y = 0f;
        Vector3 lungeDir = rawToPlayer.sqrMagnitude > 0.001f ? rawToPlayer.normalized : transform.forward;
        float maxLeapDist = lungeSpeed * (isPhase2 ? 1.22f : 1.0f) * lungeDuration;
        float leapDist = Mathf.Clamp(rawToPlayer.magnitude - (playerOnBoat ? 1.35f : 0.4f), 2.8f, maxLeapDist);

        Vector3 landPosXZ = launchPos + lungeDir * leapDist;
        landPosXZ = KeepOutsideBoatHull(landPosXZ, activeBoat, playerOnBoat);
        float landBaseY = EvaluateSurfaceHeightAt(landPosXZ);
        Vector3 landPos = new Vector3(landPosXZ.x, landBaseY, landPosXZ.z);

        // Erupt launch splash ring & water spray
        if (IsOverWater(launchPos))
        {
            float launchWaveY = BlackwaterWaterPhysics.SampleWaveHeight(launchPos);
            SpawnTransientSplashRing(new Vector3(launchPos.x, launchWaveY + 0.05f, launchPos.z), 3.8f, 0.80f, new Color(0.86f, 0.94f, 1.0f, 0.92f), 0.11f);
            SpawnWaterSprayBurst(new Vector3(launchPos.x, launchWaveY + 0.05f, launchPos.z), dropletCount: 8, upwardForce: 4.2f, spreadRadius: 1.8f);
        }

        // 3. Parabolic water-skimming leap arc over the waves!
        bool dealtLungeHit = false;
        float dur = Mathf.Max(0.28f, lungeDuration);
        float timer = 0f;
        Quaternion leapForwardRot = Quaternion.LookRotation(lungeDir, Vector3.up);

        while (timer < dur && !isDefeated)
        {
            timer += Time.deltaTime;
            float u = Mathf.Clamp01(timer / dur);

            Vector3 horiz = Vector3.Lerp(launchPos, landPos, u);
            float baseY = Mathf.Lerp(launchPos.y, landPos.y, u);
            float arcLift = Mathf.Sin(u * Mathf.PI) * lungeArcHeight;
            transform.position = new Vector3(horiz.x, baseY + arcLift, horiz.z);

            // Pitch nose-up on launch, level at apex, dive forward toward water/player on descent
            float leapPitch = Mathf.Lerp(-12f, 28f, u);
            transform.rotation = leapForwardRot * Quaternion.Euler(leapPitch, 0f, 0f);

            if (!dealtLungeHit && targetPlayer != null)
            {
                float dHoriz = Vector2.Distance(
                    new Vector2(transform.position.x, transform.position.z),
                    new Vector2(targetPlayer.position.x, targetPlayer.position.z));
                float dVert = Mathf.Abs(transform.position.y - targetPlayer.position.y);
                if (dHoriz <= effectiveAttackRange + 0.35f && dVert <= 2.4f)
                {
                    dealtLungeHit = true;
                    PerformAttack();
                }
            }

            yield return null;
        }

        // 4. Splash-down into the waves!
        if (!isDefeated)
        {
            transform.position = new Vector3(landPos.x, EvaluateSurfaceHeightAt(landPos), landPos.z);
            transform.rotation = leapForwardRot;
            if (IsOverWater(transform.position))
            {
                float landWaveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
                SpawnTransientSplashRing(new Vector3(transform.position.x, landWaveY + 0.05f, transform.position.z), 4.2f, 0.90f, new Color(0.84f, 0.94f, 1.0f, 0.92f), 0.12f);
                SpawnWaterSprayBurst(new Vector3(transform.position.x, landWaveY + 0.05f, transform.position.z), dropletCount: 10, upwardForce: 4.5f, spreadRadius: 2.1f);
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
        float padX = ext.x + 0.85f;
        float padZ = ext.z + 0.85f;

        float dx = local.x - center.x;
        float dz = local.z - center.z;
        if (Mathf.Abs(dx) < padX && Mathf.Abs(dz) < padZ)
        {
            // Push cleanly to the closest hull side so the Boss hovers beside the gunwale without clipping into the deck
            float pushX = padX - Mathf.Abs(dx);
            float pushZ = padZ - Mathf.Abs(dz);
            if (pushX < pushZ)
            {
                local.x = center.x + (dx >= 0f ? padX : -padX);
            }
            else
            {
                local.z = center.z + (dz >= 0f ? padZ : -padZ);
            }
            Vector3 pushedWorld = boat.transform.TransformPoint(local);
            candidatePos.x = pushedWorld.x;
            candidatePos.z = pushedWorld.z;
        }

        return candidatePos;
    }

    private void PerformAttack()
    {
        nextAttackTime = Time.time + attackCooldown;
        SetAnimatorTrigger("Attack");

        if (audioSource != null && attackClip != null)
        {
            audioSource.PlayOneShot(attackClip);
        }

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(attackDamage);
        }
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isDefeated || isBreachingIntro) return;

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        DeadweightHUD.Instance?.UpdateBossBar(currentHealth, maxHealth);

        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }

        StartCoroutine(HitFlashRoutine());

        if (!isPhase2 && currentHealth <= maxHealth * 0.6f)
        {
            EnterPhase2WifeReveal();
        }

        if (currentHealth <= 0f)
        {
            OnDefeated();
        }
    }

    /// <summary>
    /// Transitions the boss from Phase 1 (normal spectral ghost form) to Phase 2 (revealing the protagonist's wife's face).
    /// </summary>
    public void EnterPhase2WifeReveal()
    {
        if (isPhase2) return;
        isPhase2 = true;
        ApplyPhaseVisualState(revealWifeFace: true);
        PlayBreachRoar(0.85f);

        DeadweightHUD.Instance?.ShowBossBar(phase2DisplayName, currentHealth, maxHealth);
        DeadweightHUD.Instance?.TriggerJumpscareFlash(0.55f);
        DeadweightHUD.Instance?.ShowNotification(
            "<color=#FFD8C8><b>PHASE II:</b> Her ghostly shroud tears away... Beneath the mist, you recognize her face. <b>IT'S YOUR WIFE!</b></color>",
            5.2f);

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
        SpawnTransientSplashRing(
            new Vector3(transform.position.x, waveY + 0.08f, transform.position.z),
            5.4f,
            1.15f,
            new Color(0.92f, 0.86f, 0.98f, 0.95f),
            0.16f);
    }

    /// <summary>Ensures the wife's face is visible during the truth revelation cutscene even if previewed directly.</summary>
    public void ForceRevealPhase2WifeFace()
    {
        isPhase2 = true;
        ApplyPhaseVisualState(revealWifeFace: true);
    }

    private void BuildTwoPhaseAppearanceRig()
    {
        // Hide any legacy blocky Veil cube from old placeholder prefabs so Phase 1/2 silhouettes look clean
        Transform legacyVeil = transform.Find("Veil");
        if (legacyVeil != null) legacyVeil.gameObject.SetActive(false);

        hasCustomCharacterModel = transform.Find("CharacterModel") != null || GetComponentInChildren<SkinnedMeshRenderer>(true) != null;

        // Determine head anchor height cleanly on either Humanoid rigs, placeholder Head, or Body capsule
        Transform anchorParent = transform;
        Vector3 headLocalPos = new Vector3(0f, 1.72f, 0f);

        Transform existingHead = transform.Find("Head");
        if (animator != null && animator.isHuman)
        {
            Transform headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            if (headBone != null)
            {
                anchorParent = headBone;
                headLocalPos = Vector3.zero;
            }
        }
        else if (existingHead != null)
        {
            headLocalPos = existingHead.localPosition;
            existingHead.gameObject.SetActive(false);
        }
        else
        {
            // Compute top of existing body mesh so the head sits naturally on the shoulders
            Bounds b = default;
            bool hasBounds = false;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(false))
            {
                if (r == null) continue;
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (hasBounds)
            {
                float topLocalY = transform.InverseTransformPoint(new Vector3(transform.position.x, b.max.y, transform.position.z)).y;
                headLocalPos = hasCustomCharacterModel
                    ? new Vector3(0f, Mathf.Clamp(topLocalY - 0.14f, 1.45f, 2.25f), 0f)
                    : new Vector3(0f, Mathf.Clamp(topLocalY + 0.24f, 1.85f, 2.85f), 0f);
            }
        }

        GameObject headPivot = new GameObject("BossTwoPhaseHeadAnchor");
        headPivot.transform.SetParent(anchorParent, false);
        headPivot.transform.localPosition = headLocalPos;
        headPivot.transform.localRotation = Quaternion.identity;

        if (hasCustomCharacterModel)
        {
            // Real 3D TheWife character model:
            // Keep headPivot directly under root (scale 1,1,1) at the head's local position so Mixamo 0.01 bone scale never distorts offsets.
            Vector3 customHeadPos = new Vector3(0f, 1.62f, 0f);
            if (animator != null && animator.isHuman)
            {
                Transform hb = animator.GetBoneTransform(HumanBodyBones.Head);
                if (hb != null)
                {
                    customHeadPos = transform.InverseTransformPoint(hb.position);
                }
            }
            headPivot.transform.SetParent(transform, false);
            headPivot.transform.localPosition = customHeadPos;
            headPivot.transform.localRotation = Quaternion.identity;

            // Phase 1 adds eerie spectral eye glints & dark ghostly mist aura without hiding her silhouette under giant spheres.
            // Phase 2 strips away the spectral shroud & dark tint to reveal her true 3D face brightly illuminated!
            phase1GhostFormRoot = new GameObject("Phase1_GhostForm");
            phase1GhostFormRoot.transform.SetParent(headPivot.transform, false);

            Material modelGhostEyeMat = CreateBossMat("Boss_GhostEyes", new Color(0.75f, 0.94f, 1.0f, 1f), new Color(0.55f, 0.92f, 1.0f) * 2.6f);
            Vector3 eyeSize = new Vector3(0.042f, 0.026f, 0.024f);
            CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostEye_L", PrimitiveType.Sphere, new Vector3(-0.048f, 0.055f, 0.115f), eyeSize, modelGhostEyeMat);
            CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostEye_R", PrimitiveType.Sphere, new Vector3(0.048f, 0.055f, 0.115f), eyeSize, modelGhostEyeMat);

            phase2WifeFaceRoot = null;

            GameObject modelLightObj = new GameObject("BossFaceAuraLight");
            modelLightObj.transform.SetParent(transform, false);
            modelLightObj.transform.localPosition = new Vector3(0f, customHeadPos.y + 0.05f, 0.85f);
            bossFaceLight = modelLightObj.AddComponent<Light>();
            bossFaceLight.type = LightType.Point;
            bossFaceLight.range = 6.5f;

            ApplyPhaseVisualState(revealWifeFace: false);
            return;
        }

        // ── PHASE 1: NORMAL GHOST FORM (shrouded hood, dark spectral mask, eerie glowing ghost eyes) ──
        phase1GhostFormRoot = new GameObject("Phase1_GhostForm");
        phase1GhostFormRoot.transform.SetParent(headPivot.transform, false);

        Material ghostShroudMat = CreateBossMat("Boss_GhostShroud", new Color(0.08f, 0.10f, 0.14f, 1f), new Color(0.04f, 0.10f, 0.14f));
        Material ghostMistMat = CreateBossMat("Boss_GhostMist", new Color(0.14f, 0.19f, 0.26f, 1f), new Color(0.10f, 0.22f, 0.30f));
        Material ghostEyeMat = CreateBossMat("Boss_GhostEyes", new Color(0.75f, 0.94f, 1.0f, 1f), new Color(0.55f, 0.92f, 1.0f) * 2.4f);

        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostHeadCore", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.58f, 0.68f, 0.56f), ghostShroudMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostHoodCrown", PrimitiveType.Sphere, new Vector3(0f, 0.12f, -0.06f), new Vector3(0.74f, 0.78f, 0.72f), ghostShroudMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostFaceVeil", PrimitiveType.Cube, new Vector3(0f, -0.08f, 0.24f), new Vector3(0.48f, 0.64f, 0.12f), ghostMistMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostDrape_L", PrimitiveType.Capsule, new Vector3(-0.34f, -0.32f, -0.02f), new Vector3(0.24f, 0.55f, 0.24f), ghostShroudMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostDrape_R", PrimitiveType.Capsule, new Vector3(0.34f, -0.32f, -0.02f), new Vector3(0.24f, 0.55f, 0.24f), ghostShroudMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostEye_L", PrimitiveType.Sphere, new Vector3(-0.12f, 0.04f, 0.31f), new Vector3(0.085f, 0.055f, 0.045f), ghostEyeMat);
        CreateBossPrimitive(phase1GhostFormRoot.transform, "GhostEye_R", PrimitiveType.Sphere, new Vector3(0.12f, 0.04f, 0.31f), new Vector3(0.085f, 0.055f, 0.045f), ghostEyeMat);

        // ── PHASE 2: WIFE'S FACE REVEAL (pale illuminated human face portrait, dark hair framing cheeks, sorrowful glow) ──
        phase2WifeFaceRoot = new GameObject("Phase2_WifeFaceReveal");
        phase2WifeFaceRoot.transform.SetParent(headPivot.transform, false);

        Material wifeSkinMat = CreateBossMat("Boss_WifeSkin", new Color(0.86f, 0.80f, 0.78f, 1f), new Color(0.14f, 0.13f, 0.16f));
        Material wifeHairMat = CreateBossMat("Boss_WifeHair", new Color(0.09f, 0.06f, 0.06f, 1f), new Color(0.02f, 0.01f, 0.02f));
        Material wifeVeilBackMat = CreateBossMat("Boss_WifeVeilBack", new Color(0.76f, 0.78f, 0.84f, 1f), new Color(0.12f, 0.15f, 0.22f));

        // Sculpted pale human head
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeHead", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.56f, 0.68f, 0.54f), wifeSkinMat);

        // Crisp front-facing painted portrait plate contoured onto the front of her face so her eyes, brows, lips & tears read clearly at combat distance
        wifeFacePortraitTex = BuildWifeFacePortraitTexture();
        Shader faceShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default");
        wifeFaceTextureMat = new Material(faceShader) { name = "Boss_WifeFacePortraitMat" };
        if (wifeFaceTextureMat.HasProperty("_BaseMap")) wifeFaceTextureMat.SetTexture("_BaseMap", wifeFacePortraitTex);
        if (wifeFaceTextureMat.HasProperty("_MainTex")) wifeFaceTextureMat.SetTexture("_MainTex", wifeFacePortraitTex);
        if (wifeFaceTextureMat.HasProperty("_BaseColor")) wifeFaceTextureMat.SetColor("_BaseColor", Color.white);
        if (wifeFaceTextureMat.HasProperty("_Color")) wifeFaceTextureMat.SetColor("_Color", Color.white);
        if (wifeFaceTextureMat.HasProperty("_Surface")) wifeFaceTextureMat.SetFloat("_Surface", 1f);
        if (wifeFaceTextureMat.HasProperty("_SrcBlend")) wifeFaceTextureMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (wifeFaceTextureMat.HasProperty("_DstBlend")) wifeFaceTextureMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (wifeFaceTextureMat.HasProperty("_ZWrite")) wifeFaceTextureMat.SetFloat("_ZWrite", 0f);
        wifeFaceTextureMat.renderQueue = 3000;

        GameObject faceQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        faceQuad.name = "WifeFacePortrait";
        faceQuad.transform.SetParent(phase2WifeFaceRoot.transform, false);
        faceQuad.transform.localPosition = new Vector3(0f, 0.01f, 0.285f);
        // Unity Quad faces -Z by default; rotate 180 deg around Y so the face looks forward along +Z toward the player!
        faceQuad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        faceQuad.transform.localScale = new Vector3(0.54f, 0.64f, 1f);
        Collider fqCol = faceQuad.GetComponent<Collider>();
        if (fqCol != null) Destroy(fqCol);
        Renderer fqRend = faceQuad.GetComponent<Renderer>();
        if (fqRend != null) fqRend.sharedMaterial = wifeFaceTextureMat;

        // Flowing dark hair framing her face (crown + left/right locks + back cascade)
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeHairTop", PrimitiveType.Sphere, new Vector3(0f, 0.14f, -0.05f), new Vector3(0.64f, 0.56f, 0.60f), wifeHairMat);
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeHairLock_L", PrimitiveType.Capsule, new Vector3(-0.29f, -0.24f, 0.03f), new Vector3(0.18f, 0.56f, 0.20f), wifeHairMat);
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeHairLock_R", PrimitiveType.Capsule, new Vector3(0.29f, -0.24f, 0.03f), new Vector3(0.18f, 0.56f, 0.20f), wifeHairMat);
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeHairBack", PrimitiveType.Capsule, new Vector3(0f, -0.34f, -0.22f), new Vector3(0.56f, 0.66f, 0.24f), wifeHairMat);
        // Trailing translucent bridal/memory veil behind her head (pulled back so her face is completely uncovered)
        CreateBossPrimitive(phase2WifeFaceRoot.transform, "WifeVeilTrailing", PrimitiveType.Cube, new Vector3(0f, -0.18f, -0.34f), new Vector3(0.62f, 1.05f, 0.08f), wifeVeilBackMat);

        // Soft face illumination light attached in front of the head anchor
        GameObject lightObj = new GameObject("BossFaceAuraLight");
        lightObj.transform.SetParent(headPivot.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 0.05f, 0.85f);
        bossFaceLight = lightObj.AddComponent<Light>();
        bossFaceLight.type = LightType.Point;
        bossFaceLight.range = 6.5f;

        ApplyPhaseVisualState(revealWifeFace: false);
    }

    private void ApplyPhaseVisualState(bool revealWifeFace)
    {
        if (phase1GhostFormRoot != null) phase1GhostFormRoot.SetActive(!revealWifeFace);
        if (phase2WifeFaceRoot != null) phase2WifeFaceRoot.SetActive(revealWifeFace);

        if (bossFaceLight != null)
        {
            if (revealWifeFace)
            {
                // Soft pale-moonlight glow illuminating the wife's face unmistakably in the dark fog
                bossFaceLight.color = new Color(0.92f, 0.90f, 1.0f);
                bossFaceLight.intensity = 3.2f;
            }
            else
            {
                // Dim eerie spectral blue-crimson glow for Phase 1 Ghost Form
                bossFaceLight.color = new Color(0.35f, 0.68f, 0.88f);
                bossFaceLight.intensity = 1.6f;
            }
        }

        if (hasCustomCharacterModel)
        {
            // Phase 1: eerie dark-drowned spectral shroud tint; Phase 2: crisp natural color revealing her real face
            Color modelTint = revealWifeFace ? Color.white : new Color(0.28f, 0.36f, 0.46f, 1f);
            Color modelEmission = revealWifeFace ? new Color(0.08f, 0.07f, 0.10f) : new Color(0.04f, 0.14f, 0.20f);
            Transform modelRoot = transform.Find("CharacterModel") ?? transform;
            foreach (Renderer r in modelRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer))) continue;
                if (phase1GhostFormRoot != null && r.transform.IsChildOf(phase1GhostFormRoot.transform)) continue;
                Material mat = r.material;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", modelTint);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", modelTint);
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", modelEmission);
            }
        }
        else
        {
            // Shift primitive placeholder body cloak tone slightly in Phase 2 toward her muted burgundy wool coat silhouette
            Transform body = transform.Find("Body");
            if (body != null)
            {
                Renderer bodyRend = body.GetComponent<Renderer>();
                if (bodyRend != null)
                {
                    Color target = revealWifeFace ? new Color(0.34f, 0.12f, 0.15f, 1f) : new Color(0.10f, 0.11f, 0.15f, 1f);
                    if (bodyRend.material.HasProperty("_BaseColor")) bodyRend.material.SetColor("_BaseColor", target);
                    if (bodyRend.material.HasProperty("_Color")) bodyRend.material.SetColor("_Color", target);
                }
            }
        }

        RefreshCachedRenderers();
    }

    private static GameObject CreateBossPrimitive(Transform parent, string name, PrimitiveType primitive, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(primitive);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    private static Material CreateBossMat(string name, Color color, Color emission)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(s) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
        if (emission.maxColorComponent > 0.001f)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        }
        return m;
    }

    /// <summary>
    /// Paints a clear, expressive, sorrowful human woman's face portrait onto a transparent 256x256 texture
    /// (pale skin oval, arched brows, sorrowful eyes with specular highlight, nose, parted lips, silver tear tracks)
    /// so Phase 2 unmistakably reveals the protagonist's wife's face.
    /// </summary>
    private static Texture2D BuildWifeFacePortraitTexture()
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "WifeFacePortraitTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color skinBase = new Color(0.90f, 0.83f, 0.80f, 1f);
        Color skinShadow = new Color(0.68f, 0.60f, 0.62f, 1f);
        Color eyeWhite = new Color(0.96f, 0.96f, 0.98f, 1f);
        Color irisCol = new Color(0.24f, 0.34f, 0.44f, 1f);
        Color pupilCol = new Color(0.05f, 0.04f, 0.06f, 1f);
        Color browCol = new Color(0.14f, 0.09f, 0.08f, 1f);
        Color lipCol = new Color(0.64f, 0.32f, 0.34f, 1f);
        Color tearCol = new Color(0.84f, 0.94f, 1.0f, 1f);

        for (int py = 0; py < size; py++)
        {
            float v = (py + 0.5f) / size; // 0 = chin/bottom, 1 = forehead/top
            float ny = (v - 0.5f) * 2f;   // -1..1
            for (int px = 0; px < size; px++)
            {
                float u = (px + 0.5f) / size;
                float nx = (u - 0.5f) * 2f; // -1..1

                // Soft oval face mask (narrower near chin for feminine jawline)
                float jawTaper = ny < 0f ? 1f + (-ny) * 0.28f : 1f;
                float ovalDist = Mathf.Sqrt((nx * jawTaper / 0.78f) * (nx * jawTaper / 0.78f) + (ny / 0.92f) * (ny / 0.92f));
                if (ovalDist > 1.0f)
                {
                    tex.SetPixel(px, py, new Color(0f, 0f, 0f, 0f));
                    continue;
                }

                float edgeAlpha = Mathf.Clamp01((1.0f - ovalDist) * 8.5f);
                float shade = Mathf.Clamp01(ovalDist * 0.85f);
                Color c = Color.Lerp(skinBase, skinShadow, shade * 0.58f);

                // Subtle sorrowful hollows beneath cheekbones
                float cheekL = Vector2.Distance(new Vector2(nx, ny), new Vector2(-0.34f, -0.06f));
                float cheekR = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.34f, -0.06f));
                float cheekHollow = Mathf.Clamp01(1f - Mathf.Min(cheekL, cheekR) / 0.24f);
                c = Color.Lerp(c, skinShadow, cheekHollow * 0.25f);

                // Eyes (left & right around nx = +-0.30, ny = 0.14)
                for (int side = -1; side <= 1; side += 2)
                {
                    float ex = side * 0.30f;
                    float ey = 0.14f;
                    float dx = (nx - ex) / 0.17f;
                    float dy = (ny - ey) / 0.095f;
                    float eyeR = Mathf.Sqrt(dx * dx + dy * dy);
                    if (eyeR < 1.05f)
                    {
                        // Dark upper eyelash outline
                        if (eyeR > 0.82f && dy > -0.15f)
                        {
                            c = Color.Lerp(c, pupilCol, 0.85f);
                        }
                        else if (eyeR <= 0.88f)
                        {
                            c = eyeWhite;
                            float irisDist = Vector2.Distance(new Vector2(nx, ny), new Vector2(ex, ey));
                            if (irisDist < 0.068f)
                            {
                                c = irisCol;
                                if (irisDist < 0.036f) c = pupilCol;
                                // Sorrowful glossy catchlight
                                if (Vector2.Distance(new Vector2(nx, ny), new Vector2(ex + 0.022f, ey + 0.024f)) < 0.018f)
                                {
                                    c = Color.white;
                                }
                            }
                        }
                    }

                    // Gentle sorrowful arched eyebrows (slightly upturned toward inner center)
                    float bx = (nx - ex) / 0.22f;
                    if (Mathf.Abs(bx) < 1f)
                    {
                        float archY = 0.31f + (1f - bx * bx) * 0.035f - (side * bx) * 0.025f;
                        float bDist = Mathf.Abs(ny - archY);
                        if (bDist < 0.026f)
                        {
                            float bMask = Mathf.Clamp01(1f - bDist / 0.026f) * Mathf.Clamp01(1f - Mathf.Abs(bx));
                            c = Color.Lerp(c, browCol, bMask * 0.85f);
                        }
                    }

                    // Subtle glistening tear tracks descending from inner corners of eyes
                    float tearX = ex - side * 0.04f;
                    if (ny < ey - 0.07f && ny > -0.45f)
                    {
                        float tDist = Mathf.Abs(nx - tearX);
                        if (tDist < 0.022f)
                        {
                            float tMask = Mathf.Clamp01(1f - tDist / 0.022f) * Mathf.InverseLerp(-0.45f, ey - 0.07f, ny);
                            c = Color.Lerp(c, tearCol, tMask * 0.55f);
                        }
                    }
                }

                // Delicate nose bridge & tip shadow
                if (ny > -0.18f && ny < 0.14f)
                {
                    float noseBridge = Mathf.Abs(nx) / 0.055f;
                    if (noseBridge < 1f)
                    {
                        c = Color.Lerp(c, Color.white, (1f - noseBridge) * 0.08f);
                    }
                }
                float noseTip = Vector2.Distance(new Vector2(nx * 1.4f, ny), new Vector2(0f, -0.18f));
                if (noseTip < 0.08f)
                {
                    c = Color.Lerp(c, skinShadow, (1f - noseTip / 0.08f) * 0.45f);
                }

                // Parted sorrowful lips (around ny = -0.42)
                float lx = nx / 0.23f;
                if (Mathf.Abs(lx) < 1f)
                {
                    float upperCurve = -0.39f + (1f - lx * lx) * 0.035f;
                    float lowerCurve = -0.46f - (1f - lx * lx) * 0.032f;
                    if (ny <= upperCurve && ny >= lowerCurve)
                    {
                        float lipCenterLine = Mathf.Abs(ny - (-0.425f));
                        c = lipCenterLine < 0.012f
                            ? Color.Lerp(lipCol, pupilCol, 0.55f)
                            : Color.Lerp(c, lipCol, 0.85f);
                    }
                }

                c.a = edgeAlpha;
                tex.SetPixel(px, py, c);
            }
        }

        tex.Apply();
        return tex;
    }

    private void OnDefeated()
    {
        isDefeated = true;
        isLunging = false;
        isBreachingIntro = false;
        ActiveBosses.Remove(this);
        SetAnimatorFloat("Speed", 0f);
        DeadweightHUD.Instance?.HideBossBar();

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        // Calm visual tint before dialogue
        foreach (Renderer r in cachedRenderers)
        {
            if (r == null) continue;
            Material mat = r.material;
            Color calm = hasCustomCharacterModel ? Color.white : new Color(0.82f, 0.85f, 0.9f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", calm);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", calm);
        }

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
        Vector3 startScale = transform.localScale;
        float duration = 1.2f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / duration);
            yield return null;
        }
        Destroy(gameObject);
    }

    private IEnumerator HitFlashRoutine()
    {
        Color flash = new Color(0.95f, 0.28f, 0.28f, 1f);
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
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColors[i]);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColors[i]);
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
        if (TryFindDryGroundHeight(position, out float dryY))
        {
            return dryY + 0.05f;
        }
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
            float bob = Mathf.Sin(Time.time * 3.2f) * 0.09f;
            float waterTargetY = waveY - waterGlideSubmergeOffset + bob;
            position.y = Mathf.Lerp(transform.position.y, waterTargetY, 1f - Mathf.Exp(-8.5f * Time.deltaTime));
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
        wakeRippleRing.startWidth = 0.07f;
        wakeRippleRing.endWidth = 0.07f;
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
        wakeRippleRing.startWidth = Mathf.Lerp(0.085f, 0.02f, t);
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

            float waveY = BlackwaterWaterPhysics.SampleWaveHeight(centerPos) + 0.05f;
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

    private void PlayBreachRoar(float volume = 0.72f)
    {
        if (audioSource != null && phase2RoarClip != null)
        {
            audioSource.PlayOneShot(phase2RoarClip, volume);
            return;
        }

        AudioClip clip = GetOrCreateBreachRoarClip();
        if (clip == null) return;

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
            audioSource.playOnAwake = false;
        }
        audioSource.PlayOneShot(clip, volume);
    }

    private static AudioClip GetOrCreateBreachRoarClip()
    {
        if (cachedBreachRoarClip != null) return cachedBreachRoarClip;

        const int sampleRate = 22050;
        const float duration = 1.25f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        // Deep ocean water-breach surge + haunting resonant wail
        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float env = Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 2.1f);
            float subSurge = Mathf.Sin(2f * Mathf.PI * (54f + 26f * Mathf.Exp(-t * 2.5f)) * t) * 0.55f;
            float wail = (Mathf.Sin(2f * Mathf.PI * (240f - 45f * t) * t) * 0.20f
                        + Mathf.Sin(2f * Mathf.PI * (257f - 42f * t) * t) * 0.18f) * Mathf.Clamp01((t - 0.12f) / 0.25f);
            float waterSprayNoise = (Random.value * 2f - 1f) * 0.34f * Mathf.Exp(-t * 2.8f);
            samples[i] = Mathf.Clamp((subSurge + wail + waterSprayNoise) * env, -1f, 1f);
        }

        cachedBreachRoarClip = AudioClip.Create("BossWaterBreachRoar", sampleCount, 1, sampleRate, false);
        cachedBreachRoarClip.SetData(samples, 0);
        return cachedBreachRoarClip;
    }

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
