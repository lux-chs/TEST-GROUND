using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class ShadowEnemy : MonoBehaviour, IDamageable
{
    public enum MovementState
    {
        Land,
        Swimming,
        ClimbingPier,
        ClimbingBoat,
        OnBoatDeck
    }

    public static readonly List<ShadowEnemy> ActiveEnemies = new List<ShadowEnemy>();
    private static float lastBoatBoardWarningTime = -10f;
    private static float lastCabinDoorBreachNotifyTime = -10f;
    private static int nextBoardingSlotSeed;
    private static AudioClip cachedProceduralJumpscareClip;

    [Header("Stats")]
    public float maxHealth = 55f;
    public float moveSpeed = 2.45f;
    public float swimSpeed = 3.15f;
    public float deckMoveSpeed = 2.15f;
    public float rotationSpeed = 8f;
    public float attackRange = 1.85f;
    public float attackDamage = 14f;
    public float attackCooldown = 1.85f;
    public float groundSnapOffset = 0.04f;
    public LayerMask groundMask = ~0;

    [Header("Water & Boat Boarding")]
    public float boatClimbDuration = 1.15f;
    public float pierClimbDuration = 0.80f;
    public float boatLatchDistance = 1.45f;
    public float maxWaterChaseDistance = 74f;

    [Header("Day 2 Jumpscare Apparition")]
    public float jumpscareTriggerDistance = 3.4f;
    public float jumpscarePopDuration = 0.42f;

    [Header("Optional References")]
    public Animator animator;
    public AudioSource audioSource;
    public AudioClip hitClip;
    public AudioClip attackClip;
    public AudioClip deathClip;

    private float currentHealth;
    private Transform targetPlayer;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private bool isDead;
    private bool isInvisibleVariant;
    private bool isJumpscareApparition;
    private bool jumpscareTriggered;
    private float jumpscareExpireTime;
    private float staggerUntil;
    private Renderer[] cachedRenderers;
    private Color[] baseColors;

    // Grounded / Swimming / Boat-Climbing state machine
    private MovementState movementState = MovementState.Land;
    private float enemyVisualHeight = 2.1f;
    private float swimSubmergeDepth = 1.28f;
    private float currentPitchTilt;
    private float currentRollTilt;
    private float swimBobPhase;
    private int boardingSlotSeed;
    private float farFromPlayerTimer;
    private float obstacleStrafeSign = 1f;
    private Vector3 stuckCheckPos;
    private float stuckCheckTimer;
    private float committedSteerTimer;
    private Vector3 committedSteerDir;

    // Cabin doorway & furniture A* navigation state
    private readonly List<Vector3> cabinPathWaypoints = new List<Vector3>(32);
    private int cabinPathIndex;
    private float nextCabinRepathTime;
    private float doorOpenPauseUntil;
    private static readonly RaycastHit[] obstacleRayBuffer = new RaycastHit[24];
    private static readonly Collider[] obstacleOverlapBuffer = new Collider[24];

    // Boat boarding state (tracked in boat local space WITHOUT parenting, so RifleShooter never ignores us)
    private BoatController boardedBoat;
    private Vector3 boatLocalPos;
    private Quaternion boatLocalRot = Quaternion.identity;
    private Vector3 climbStartLocal;
    private Vector3 climbApexLocal;
    private Vector3 climbEndLocal;
    private float climbTimer;

    // Pier climbing state
    private Vector3 pierClimbStartWorld;
    private Vector3 pierClimbApexWorld;
    private Vector3 pierClimbEndWorld;
    private float pierClimbTimer;
    private Collider cachedDockCollider;

    // Water wake ripple visual
    private LineRenderer swimRippleRing;
    private Material swimRippleMaterial;
    private float swimRippleTimer;
    private float swimRippleDuration = 0.95f;
    private float swimRippleMaxRadius = 1.15f;

    private static readonly string[] Day2JumpscareWhispers =
    {
        "Something breached the fog right beside you... then vanished into the dark.",
        "Pale eyes flashed just beneath the surface—gone before you could blink.",
        "A hollow silhouette lunged out of the mist and dissolved into cold spray."
    };

    public bool IsDead => isDead;
    public bool IsInvisibleVariant => isInvisibleVariant;
    public bool IsJumpscareApparition => isJumpscareApparition;
    public MovementState CurrentMovementState => movementState;

    public event System.Action<ShadowEnemy> OnDied;

    void OnEnable()
    {
        if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this);
    }

    void OnDisable()
    {
        ActiveEnemies.Remove(this);
    }

    void OnDestroy()
    {
        ActiveEnemies.Remove(this);
        if (swimRippleRing != null) Destroy(swimRippleRing.gameObject);
        if (swimRippleMaterial != null) Destroy(swimRippleMaterial);
    }

    public void SetInvisibleVariant(bool invisible)
    {
        // Invisible enemies are disabled — always keep ShadowEnemy visible!
        isInvisibleVariant = false;
        if (cachedRenderers == null || cachedRenderers.Length == 0)
        {
            cachedRenderers = GetComponentsInChildren<Renderer>(true);
        }
        foreach (Renderer r in cachedRenderers)
        {
            if (r != null) r.enabled = true;
        }
    }

    /// <summary>
    /// Configures this shadow as a harmless Day 2 apparition: surges toward the player
    /// (swimming if in water), pops out for a brief jumpscare, and vanishes with ZERO HP damage.
    /// </summary>
    public void ConfigureAsJumpscareApparition(float maxLifetime = 4.6f)
    {
        isJumpscareApparition = true;
        jumpscareTriggered = false;
        jumpscareExpireTime = Time.time + Mathf.Max(2.2f, maxLifetime);
        attackDamage = 0f;
        moveSpeed = Mathf.Max(moveSpeed, 3.1f);
        swimSpeed = Mathf.Max(swimSpeed, 3.9f);
        gameObject.name = "ShadowApparition_Day2";

        if (cachedRenderers == null || cachedRenderers.Length == 0)
        {
            cachedRenderers = GetComponentsInChildren<Renderer>(true);
        }
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            Renderer r = cachedRenderers[i];
            if (r == null || r.gameObject.name == "Eye") continue;
            if (r.material.HasProperty("_Color"))
            {
                Color eerie = new Color(0.05f, 0.07f, 0.11f, 1f);
                r.material.color = eerie;
                if (baseColors != null && i < baseColors.Length) baseColors[i] = eerie;
            }
        }
    }

    /// <summary>
    /// Scales stats cleanly based on the active day (Day 3-5) and lobby difficulty tier.
    /// </summary>
    public void ApplyDayAndDifficultyScaling(int day, DeadweightMenuLobby.DifficultyTier difficulty)
    {
        if (isJumpscareApparition) return;

        float daySpeedMult = day >= 5 ? 1.16f : (day == 4 ? 1.08f : 1.0f);
        float dayHpMult = day >= 5 ? 1.18f : (day == 4 ? 1.08f : 1.0f);

        float diffHpMult = difficulty == DeadweightMenuLobby.DifficultyTier.Story ? 0.80f
                         : difficulty == DeadweightMenuLobby.DifficultyTier.Nightmare ? 1.18f : 1.0f;
        float diffDmgMult = difficulty == DeadweightMenuLobby.DifficultyTier.Story ? 0.72f
                          : difficulty == DeadweightMenuLobby.DifficultyTier.Nightmare ? 1.22f : 1.0f;
        float diffSpdMult = difficulty == DeadweightMenuLobby.DifficultyTier.Story ? 0.90f
                          : difficulty == DeadweightMenuLobby.DifficultyTier.Nightmare ? 1.10f : 1.0f;

        maxHealth = Mathf.Round(55f * dayHpMult * diffHpMult);
        currentHealth = maxHealth;
        attackDamage = Mathf.Round(14f * diffDmgMult);
        moveSpeed = 2.45f * daySpeedMult * diffSpdMult;
        swimSpeed = 3.15f * daySpeedMult * diffSpdMult;
        deckMoveSpeed = 2.15f * daySpeedMult * diffSpdMult;
    }

    /// <summary>
    /// Initializes an enemy directly in the ocean so it emerges smoothly from beneath the waves.
    /// </summary>
    public void InitializeInWater(bool emergeFromBeneath = true)
    {
        movementState = MovementState.Swimming;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
        float startY = waveY - swimSubmergeDepth - (emergeFromBeneath ? 0.75f : 0f);
        Vector3 p = transform.position;
        p.y = startY;
        transform.position = p;
        TriggerSwimRipple(1.45f, 0.85f);
    }

    void Awake()
    {
        currentHealth = maxHealth;
        boardingSlotSeed = nextBoardingSlotSeed++;
        obstacleStrafeSign = (boardingSlotSeed % 2 == 0) ? 1f : -1f;
        stuckCheckPos = transform.position;
        swimBobPhase = Random.Range(0f, Mathf.PI * 2f);

        if (animator == null) animator = GetComponentInChildren<Animator>();
        cachedRenderers = GetComponentsInChildren<Renderer>(true);
        baseColors = new Color[cachedRenderers.Length];
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
            {
                baseColors[i] = cachedRenderers[i].material.color;
            }
        }

        MeasureVisualHeight();
        CreateSwimRippleRing();
    }

    void Start()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            targetPlayer = player.transform;
            playerHealth = player.GetComponent<PlayerHealth>();
        }

        CacheDockCollider();

        // Ensure spawn placement never starts floating in mid-air above water
        if (movementState == MovementState.Land)
        {
            float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
            if (!TrySampleDryGround(transform.position, transform.position.y + 1.5f, out float dryY, out _))
            {
                if (transform.position.z >= BlackwaterWaterPhysics.ShorelineZ - 0.5f)
                {
                    InitializeInWater(emergeFromBeneath: true);
                }
                else
                {
                    Vector3 p = transform.position;
                    p.y = Mathf.Max(0.04f, waveY);
                    transform.position = p;
                }
            }
            else
            {
                Vector3 p = transform.position;
                p.y = dryY + groundSnapOffset;
                transform.position = p;
            }
        }
    }

    void Update()
    {
        if (isDead || targetPlayer == null || Time.timeScale == 0f)
        {
            UpdateSwimRippleRing(active: false);
            return;
        }

        if (jumpscareTriggered)
        {
            UpdateSwimRippleRing(active: movementState == MovementState.Swimming);
            return;
        }

        // Day 2 jumpscare apparition lifetime expiration -> pop & vanish with zero HP damage
        if (isJumpscareApparition && Time.time >= jumpscareExpireTime)
        {
            TriggerHarmlessJumpscareAndVanish(closeRangePop: false);
            return;
        }

        if (Time.time < staggerUntil)
        {
            UpdateSwimRippleRing(active: movementState == MovementState.Swimming);
            return;
        }

        // Pause while player is deep underground in the basement or in the sleep-bed sequence
        // (Cabin House is NO LONGER a safe zone — enemies enter through the Main Door!)
        bool inBedSeq = InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive;
        if (targetPlayer.position.y < -1.2f || inBedSeq)
        {
            if (isJumpscareApparition)
            {
                TriggerHarmlessJumpscareAndVanish(closeRangePop: false);
                return;
            }
            SetAnimatorFloat("Speed", 0f);
            UpdateSwimRippleRing(active: movementState == MovementState.Swimming);
            return;
        }

        if (Time.time < doorOpenPauseUntil)
        {
            SetAnimatorFloat("Speed", 0f);
            UpdateSwimRippleRing(active: movementState == MovementState.Swimming);
            return;
        }

        switch (movementState)
        {
            case MovementState.Land:
                UpdateLandMovement();
                break;
            case MovementState.Swimming:
                UpdateSwimmingMovement();
                break;
            case MovementState.ClimbingPier:
                UpdateClimbingPier();
                break;
            case MovementState.ClimbingBoat:
                UpdateClimbingBoat();
                break;
            case MovementState.OnBoatDeck:
                UpdateOnBoatDeck();
                break;
        }

        UpdateSwimRippleRing(active: movementState == MovementState.Swimming);
    }

    void LateUpdate()
    {
        // Keep enemies climbing or standing on the boat strictly synced to the boat transform
        // (even after BoatController moves in FixedUpdate and updates player in LateUpdate)
        if (boardedBoat != null && (movementState == MovementState.ClimbingBoat || movementState == MovementState.OnBoatDeck))
        {
            SyncTransformToBoat();
        }
    }

    // -------------------------------------------------------------------------
    // 1. LAND MOVEMENT (with seamless Shoreline/Pier -> Water transition)
    // -------------------------------------------------------------------------
    private void UpdateLandMovement()
    {
        BoatController activeBoat = BoatController.ActiveBoat;
        bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        float playerHorizDist = new Vector2(toPlayer.x, toPlayer.z).magnitude;
        float playerVertDist = Mathf.Abs(targetPlayer.position.y - transform.position.y);

        // Day 2 harmless jumpscare trigger on land (only if not separated by a solid wall)
        if (isJumpscareApparition && playerHorizDist <= jumpscareTriggerDistance && playerVertDist <= 2.2f
            && !IsWallBetween(transform.position, targetPlayer.position))
        {
            TriggerHarmlessJumpscareAndVanish(closeRangePop: true);
            return;
        }

        // Smoothly level out any residual swim/climb tilt
        currentPitchTilt = Mathf.Lerp(currentPitchTilt, 0f, Time.deltaTime * 8f);
        currentRollTilt = Mathf.Lerp(currentRollTilt, 0f, Time.deltaTime * 8f);

        // Cannot attack a player who is aboard a boat from land, OR through a solid wall/closed door!
        if (!playerOnBoat && playerHorizDist <= attackRange && playerVertDist <= 1.35f
            && !IsWallBetween(transform.position, targetPlayer.position))
        {
            if (playerHorizDist > 0.05f)
            {
                Vector3 facePlayer = toPlayer;
                facePlayer.y = 0f;
                RotateTowardDirection(facePlayer.normalized, currentPitchTilt, currentRollTilt);
            }
            SetAnimatorFloat("Speed", 0f);
            SetAnimatorBool("IsSwimming", false);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
            return;
        }

        // Resolve navigation target: route around Cabin_House exterior walls, strictly through the Main Door,
        // and cleanly around interior walls and ALL furniture (sofas, beds, tables, chairs, counters, etc.).
        Vector3 targetPoint = playerOnBoat ? activeBoat.transform.position : targetPlayer.position;
        bool usingCabinNavPath = false;

        if (!playerOnBoat && CabinNavigationGrid.HasValidGrid)
        {
            bool playerInCabin = CabinNavigationGrid.IsPositionInsideCabinFootprint(targetPlayer.position, 0.35f);
            bool enemyInCabin = CabinNavigationGrid.IsPositionInsideCabinFootprint(transform.position, 0.35f);
            bool enemyInGrid = CabinNavigationGrid.IsPositionInGridBounds(transform.position, 0.05f);
            bool playerInGrid = CabinNavigationGrid.IsPositionInGridBounds(targetPlayer.position, 0.05f);

            if (!enemyInGrid && playerInCabin && CabinNavigationGrid.HasMainDoor)
            {
                // Far outside the cabin while player is inside -> head straight to the Main Door porch approach
                targetPoint = CabinNavigationGrid.MainDoorOutsideApproachWorld;
                cabinPathWaypoints.Clear();
                cabinPathIndex = 0;
            }
            else if (enemyInGrid && (playerInCabin || enemyInCabin || playerInGrid))
            {
                // Inside the cabin navigation zone -> compute/follow A* path through Main Door & around furniture
                Vector3 navGoal = playerInGrid
                    ? targetPlayer.position
                    : (CabinNavigationGrid.HasMainDoor ? CabinNavigationGrid.MainDoorOutsideApproachWorld : targetPlayer.position);

                if (Time.time >= nextCabinRepathTime || cabinPathWaypoints.Count == 0 || cabinPathIndex >= cabinPathWaypoints.Count)
                {
                    if (CabinNavigationGrid.TryFindPath(transform.position, navGoal, cabinPathWaypoints))
                    {
                        cabinPathIndex = 0;
                    }
                    else
                    {
                        cabinPathWaypoints.Clear();
                        cabinPathIndex = 0;
                    }
                    nextCabinRepathTime = Time.time + 0.32f;
                }

                // Advance reached waypoints
                while (cabinPathIndex < cabinPathWaypoints.Count)
                {
                    Vector3 wp = cabinPathWaypoints[cabinPathIndex];
                    float wpDist = Vector2.Distance(
                        new Vector2(transform.position.x, transform.position.z),
                        new Vector2(wp.x, wp.z));
                    if (wpDist <= 0.36f)
                    {
                        cabinPathIndex++;
                    }
                    else
                    {
                        break;
                    }
                }

                if (cabinPathIndex < cabinPathWaypoints.Count)
                {
                    targetPoint = cabinPathWaypoints[cabinPathIndex];
                    usingCabinNavPath = true;
                }
                else if (playerInCabin && !enemyInCabin && CabinNavigationGrid.HasMainDoor)
                {
                    targetPoint = CabinNavigationGrid.MainDoorCenterWorld;
                }
            }
            else
            {
                cabinPathWaypoints.Clear();
                cabinPathIndex = 0;
            }
        }

        Vector3 toTarget = targetPoint - transform.position;
        toTarget.y = 0f;
        float horizDist = toTarget.magnitude;

        if (horizDist > 0.05f)
        {
            RotateTowardDirection(toTarget.normalized, currentPitchTilt, currentRollTilt);
        }

        if (horizDist > 0.08f)
        {
            Vector3 desiredDir = toTarget.normalized;
            float stepDist = Mathf.Min(moveSpeed * Time.deltaTime, usingCabinNavPath ? horizDist + 0.08f : moveSpeed * Time.deltaTime);

            // Open closed Main Door or interior cabin door smoothly when reaching the threshold
            if (!playerOnBoat && CabinNavigationGrid.HasValidGrid
                && CabinNavigationGrid.IsPositionInGridBounds(transform.position, -1.5f))
            {
                if (CabinNavigationGrid.TryOpenClosedDoorNear(transform.position, desiredDir, 1.55f, out bool wasMainDoor))
                {
                    doorOpenPauseUntil = Time.time + 0.38f;
                    SetAnimatorFloat("Speed", 0f);
                    if (wasMainDoor && !isJumpscareApparition && Time.time - lastCabinDoorBreachNotifyTime >= 6.0f)
                    {
                        lastCabinDoorBreachNotifyTime = Time.time;
                        DeadweightHUD.Instance?.ShowNotification("The front door swung open—something entered the cabin!", 2.8f);
                    }
                    return;
                }
            }

            // Follow exact A* cabin waypoints inside/around the house; use reactive steering in open harbor/woods
            bool blockedStraight = false;
            Vector3 moveDir;
            if (usingCabinNavPath)
            {
                moveDir = desiredDir;
                blockedStraight = IsPathBlockedBySolidObstacle(transform.position, desiredDir, Mathf.Max(0.45f, stepDist + 0.28f), out _);
            }
            else
            {
                moveDir = ResolveLandObstacleSteering(desiredDir, stepDist, out blockedStraight);
            }

            if (moveDir.sqrMagnitude > 0.001f)
            {
                RotateTowardDirection(moveDir, currentPitchTilt, currentRollTilt);
            }

            Vector3 nextPos = transform.position + moveDir * stepDist;
            bool canMove = CanEnemyMoveTo(transform.position, nextPos, out Vector3 blockerNormal);

            // Strict anti-penetration guard: NEVER pass through walls, closed doors, or furniture!
            if (!canMove)
            {
                Vector3 slideDir = Vector3.ProjectOnPlane(moveDir, blockerNormal);
                slideDir.y = 0f;
                bool slid = false;

                if (slideDir.sqrMagnitude > 0.01f)
                {
                    Vector3 slideCandidate = transform.position + slideDir.normalized * (stepDist * 0.78f);
                    if (CanEnemyMoveTo(transform.position, slideCandidate, out _))
                    {
                        nextPos = slideCandidate;
                        slid = true;
                    }
                }

                if (!slid)
                {
                    // Stay strictly outside the wall/furniture and force immediate repath / strafe flip
                    obstacleStrafeSign = -obstacleStrafeSign;
                    committedSteerTimer = 0f;
                    nextCabinRepathTime = 0f;
                    SetAnimatorFloat("Speed", 0f);
                    return;
                }
            }

            float waveY = BlackwaterWaterPhysics.SampleWaveHeight(nextPos);
            bool hasDryGround = TrySampleDryGround(nextPos, transform.position.y + 0.50f, out float groundY, out _);

            if (hasDryGround && groundY > waveY + 0.04f)
            {
                // Stay smoothly grounded on dry terrain, cabin floor, or wooden pier planks
                nextPos.y = Mathf.Lerp(transform.position.y, groundY + groundSnapOffset, 1f - Mathf.Exp(-18f * Time.deltaTime));
                transform.position = nextPos;
                SetAnimatorFloat("Speed", 1f);
                SetAnimatorBool("IsSwimming", false);
            }
            else if (nextPos.z >= BlackwaterWaterPhysics.ShorelineZ - 0.55f || playerOnBoat || PlayerWaterSwimming.IsPlayerSwimming)
            {
                // Stepped off the shoreline or wooden pier into the sea -> enter Swimming!
                transform.position = nextPos;
                EnterSwimming();
            }
            else
            {
                // Still on dry land side without a collider hit (safety floor fallback)
                nextPos.y = Mathf.Lerp(transform.position.y, 0.04f, 1f - Mathf.Exp(-14f * Time.deltaTime));
                transform.position = nextPos;
                SetAnimatorFloat("Speed", 1f);
                SetAnimatorBool("IsSwimming", false);
            }

            // Anti-stuck watchdog: if horizontal progress stalls against corners/furniture/trees, force repath & flip bias
            stuckCheckTimer += Time.deltaTime;
            if (stuckCheckTimer >= 1.0f)
            {
                float movedHoriz = Vector2.Distance(
                    new Vector2(transform.position.x, transform.position.z),
                    new Vector2(stuckCheckPos.x, stuckCheckPos.z));
                stuckCheckPos = transform.position;
                stuckCheckTimer = 0f;

                if (movedHoriz < 0.24f && (blockedStraight || playerHorizDist > attackRange + 0.4f))
                {
                    obstacleStrafeSign = -obstacleStrafeSign;
                    nextCabinRepathTime = 0f;
                    if (!usingCabinNavPath)
                    {
                        committedSteerDir = FindClearestEscapeDirection(desiredDir);
                        committedSteerTimer = 1.0f;
                    }
                }
            }
        }
    }

    private Vector3 ResolveLandObstacleSteering(Vector3 desiredDir, float stepDist, out bool blockedStraight)
    {
        float lookAhead = Mathf.Max(1.25f, stepDist + 0.95f);

        if (committedSteerTimer > 0f)
        {
            committedSteerTimer -= Time.deltaTime;
            if (!IsPathBlockedBySolidObstacle(transform.position, committedSteerDir, lookAhead * 0.85f, out _))
            {
                blockedStraight = IsPathBlockedBySolidObstacle(transform.position, desiredDir, lookAhead, out _);
                if (!blockedStraight)
                {
                    committedSteerTimer = 0f;
                    return desiredDir;
                }
                return committedSteerDir;
            }
            committedSteerTimer = 0f;
        }

        blockedStraight = IsPathBlockedBySolidObstacle(transform.position, desiredDir, lookAhead, out Vector3 hitNormal);
        if (!blockedStraight)
        {
            return desiredDir;
        }

        // Fan-probe steering angles around obstacles (tree trunks, building corners, fences)
        float[] fanAngles = { 30f, -30f, 60f, -60f, 92f, -92f, 125f, -125f };
        for (int i = 0; i < fanAngles.Length; i++)
        {
            float yaw = fanAngles[i] * obstacleStrafeSign;
            Vector3 candidate = Quaternion.Euler(0f, yaw, 0f) * desiredDir;
            candidate.y = 0f;
            if (candidate.sqrMagnitude < 0.001f) continue;
            candidate.Normalize();

            if (!IsPathBlockedBySolidObstacle(transform.position, candidate, lookAhead, out _))
            {
                committedSteerDir = candidate;
                committedSteerTimer = 0.45f;
                return candidate;
            }
        }

        // Fallback: slide smoothly along the blocking wall's tangent
        Vector3 tangent = Vector3.ProjectOnPlane(desiredDir, hitNormal);
        tangent.y = 0f;
        return tangent.sqrMagnitude > 0.001f ? tangent.normalized : (Quaternion.Euler(0f, 90f * obstacleStrafeSign, 0f) * desiredDir);
    }

    private Vector3 FindClearestEscapeDirection(Vector3 desiredDir)
    {
        float[] angles = { 75f, -75f, 115f, -115f, 155f, -155f, 180f };
        for (int i = 0; i < angles.Length; i++)
        {
            Vector3 cand = Quaternion.Euler(0f, angles[i] * obstacleStrafeSign, 0f) * desiredDir;
            cand.y = 0f;
            if (cand.sqrMagnitude < 0.001f) continue;
            cand.Normalize();
            if (!IsPathBlockedBySolidObstacle(transform.position, cand, 1.5f, out _))
            {
                return cand;
            }
        }
        return -desiredDir;
    }

    private bool IsPathBlockedBySolidObstacle(Vector3 origin, Vector3 horizDir, float distance, out Vector3 blockerNormal)
    {
        blockerNormal = -horizDir;
        horizDir.y = 0f;
        if (horizDir.sqrMagnitude < 0.0001f) return false;
        horizDir.Normalize();

        // 1. Check solid cabin furniture OBBs (includes dining chairs, tables, sofas, beds, counters)
        Vector3 endProbe = origin + horizDir * Mathf.Min(distance, 1.35f);
        if (CabinNavigationGrid.DoesSegmentHitCabinFurniture(origin, endProbe, 0.24f))
        {
            blockerNormal = -horizDir;
            return true;
        }

        // 2. Multi-height horizontal raycasts catch paper-thin MeshCollider walls, windowsills,
        //    closed doors, and low furniture (coffee tables, beds, sofas) without normal.y bypass!
        int waterLayer = LayerMask.NameToLayer("Water");
        float rayDist = distance + 0.22f;
        float[] probeHeights = { 0.34f, 0.78f, 1.36f };
        Vector3 perp = Vector3.Cross(Vector3.up, horizDir).normalized * 0.19f;

        float bestDist = float.MaxValue;
        bool blocked = false;

        for (int hi = 0; hi < probeHeights.Length; hi++)
        {
            float y = origin.y + probeHeights[hi];
            Vector3 baseOrigin = new Vector3(origin.x, y, origin.z);
            for (int side = -1; side <= 1; side++)
            {
                Vector3 rayOrigin = side == 0 ? baseOrigin : (baseOrigin + perp * side);
                int hitCount = Physics.RaycastNonAlloc(rayOrigin, horizDir, obstacleRayBuffer, rayDist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit h = obstacleRayBuffer[i];
                    if (!IsColliderSolidBlocker(h.collider, origin.y, waterLayer, out bool isFurniture)) continue;
                    // Allow walkable floor/ramps ONLY when not furniture and below knee height
                    if (!isFurniture && h.normal.y > 0.65f && h.point.y <= origin.y + 0.28f) continue;

                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        blockerNormal = h.normal;
                        blocked = true;
                    }
                }
            }
        }

        if (blocked) return true;

        // 3. CapsuleCast sweep for wider props (tree trunks, fence posts, building pillars)
        Vector3 p1 = origin + Vector3.up * 0.56f;
        Vector3 p2 = origin + Vector3.up * 1.56f;
        const float radius = 0.26f;

        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, radius, horizDir, distance, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (!IsColliderSolidBlocker(h.collider, origin.y, waterLayer, out bool isFurniture)) continue;
            if (!isFurniture && h.normal.y > 0.65f && h.point.y <= origin.y + 0.28f) continue;

            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                blockerNormal = h.normal;
                blocked = true;
            }
        }

        return blocked;
    }

    private bool CanEnemyMoveTo(Vector3 fromPos, Vector3 toPos, out Vector3 blockerNormal)
    {
        blockerNormal = (fromPos - toPos);
        blockerNormal.y = 0f;
        if (blockerNormal.sqrMagnitude > 0.0001f) blockerNormal.Normalize();
        else blockerNormal = -transform.forward;

        Vector3 delta = toPos - fromPos;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist < 0.0005f) return true;
        Vector3 dir = delta / dist;

        // 1. Strict furniture OBB check (blocks ALL cabin furniture including chairs & table footprints,
        //    with 2cm hysteresis relative to CabinNavigationGrid's 0.24m bake radius so waypoints never snag)
        if (CabinNavigationGrid.IsBlockedByCabinFurniture(toPos, 0.22f)
            || CabinNavigationGrid.DoesSegmentHitCabinFurniture(fromPos, toPos, 0.21f))
        {
            return false;
        }

        int waterLayer = LayerMask.NameToLayer("Water");

        // 2. Multi-height segment raycast from current position through destination + body radius
        float rayLen = dist + 0.24f;
        float[] heights = { 0.34f, 0.78f, 1.36f };
        Vector3 perp = Vector3.Cross(Vector3.up, dir).normalized * 0.18f;
        for (int hi = 0; hi < heights.Length; hi++)
        {
            Vector3 oCenter = new Vector3(fromPos.x, fromPos.y + heights[hi], fromPos.z);
            for (int side = -1; side <= 1; side++)
            {
                Vector3 ro = side == 0 ? oCenter : (oCenter + perp * side);
                int count = Physics.RaycastNonAlloc(ro, dir, obstacleRayBuffer, rayLen, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = obstacleRayBuffer[i];
                    if (!IsColliderSolidBlocker(h.collider, fromPos.y, waterLayer, out bool isFurniture)) continue;
                    if (!isFurniture && h.normal.y > 0.65f && h.point.y <= fromPos.y + 0.28f) continue;
                    blockerNormal = h.normal;
                    return false;
                }
            }
        }

        // 3. Destination capsule overlap check so enemy never lands inside any solid wall or furniture collider
        Vector3 capBottom = new Vector3(toPos.x, toPos.y + 0.56f, toPos.z);
        Vector3 capTop = new Vector3(toPos.x, toPos.y + 1.56f, toPos.z);
        int overlapCount = Physics.OverlapCapsuleNonAlloc(capBottom, capTop, 0.23f, obstacleOverlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overlapCount; i++)
        {
            Collider c = obstacleOverlapBuffer[i];
            if (!IsColliderSolidBlocker(c, toPos.y, waterLayer, out _)) continue;
            return false;
        }

        return true;
    }

    private bool IsWallBetween(Vector3 fromPos, Vector3 toPos)
    {
        Vector3 a = new Vector3(fromPos.x, fromPos.y + 1.15f, fromPos.z);
        Vector3 b = new Vector3(toPos.x, toPos.y + 1.15f, toPos.z);
        Vector3 delta = b - a;
        float dist = delta.magnitude;
        if (dist < 0.05f) return false;
        Vector3 dir = delta / dist;

        int waterLayer = LayerMask.NameToLayer("Water");
        int count = Physics.RaycastNonAlloc(a, dir, obstacleRayBuffer, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = obstacleRayBuffer[i];
            if (!IsColliderSolidBlocker(h.collider, fromPos.y, waterLayer, out bool isFurniture)) continue;
            // Walls and closed doors block attacks across them; low waist-height furniture does not block chest-level swing
            if (isFurniture && h.collider.bounds.max.y < fromPos.y + 1.25f) continue;
            return true;
        }
        return false;
    }

    private bool IsColliderSolidBlocker(Collider col, float footY, int waterLayer, out bool isFurniture)
    {
        isFurniture = false;
        if (col == null || !col.enabled || col.isTrigger) return false;
        if (col.transform.IsChildOf(transform)) return false;
        if (waterLayer >= 0 && col.gameObject.layer == waterLayer) return false;
        if (col.GetComponentInParent<BasicBehaviour>() != null) return false;
        if (col.GetComponentInParent<ShadowEnemy>() != null) return false;
        if (col.GetComponentInParent<BossEnemy>() != null) return false;
        if (col.GetComponentInParent<BoatController>() != null) return false;

        string n = col.gameObject.name.ToLowerInvariant();
        if (n == "plane" || n.Contains("groundcollider") || n.Contains("safetyfloor") || n.Contains("walkablefloorsafety"))
        {
            return false;
        }

        Bounds b = col.bounds;
        if (b.max.y <= footY + 0.14f) return false;
        if (b.min.y >= footY + 1.95f) return false;

        isFurniture = CabinNavigationGrid.IsFurnitureCollider(col);
        return true;
    }

    // -------------------------------------------------------------------------
    // 2. SWIMMING MOVEMENT (Wave-locked, never floating, pursues boat or shore)
    // -------------------------------------------------------------------------
    private void EnterSwimming()
    {
        if (movementState == MovementState.Swimming) return;
        movementState = MovementState.Swimming;
        boardedBoat = null;
        farFromPlayerTimer = 0f;
        SetAnimatorBool("IsSwimming", true);
        SetAnimatorFloat("SwimSpeed", 1f);
        SetAnimatorFloat("Speed", 0f);
        TriggerSwimRipple(1.35f, 0.75f);
    }

    private void UpdateSwimmingMovement()
    {
        BoatController activeBoat = BoatController.ActiveBoat;
        bool playerOnBoat = activeBoat != null && activeBoat.IsPlayerAboard;
        bool playerSwimming = PlayerWaterSwimming.IsPlayerSwimming;

        // If player sailed very far away, quietly sink back into the black water so spawner slots stay healthy
        float distToPlayerHoriz = Vector2.Distance(
            new Vector2(transform.position.x, transform.position.z),
            new Vector2(targetPlayer.position.x, targetPlayer.position.z));

        if (!isJumpscareApparition && distToPlayerHoriz > maxWaterChaseDistance)
        {
            farFromPlayerTimer += Time.deltaTime;
            if (farFromPlayerTimer >= 4.0f)
            {
                SilentSinkAndDespawn();
                return;
            }
        }
        else
        {
            farFromPlayerTimer = 0f;
        }

        Vector3 swimTargetWorld;
        Vector3 cachedApproachLocal = Vector3.zero;
        Vector3 cachedApexLocal = Vector3.zero;
        Vector3 cachedLandingLocal = Vector3.zero;

        if (playerOnBoat)
        {
            activeBoat.GetBoatBoardingPoints(
                transform.position,
                boardingSlotSeed,
                out cachedApproachLocal,
                out cachedApexLocal,
                out cachedLandingLocal);
            swimTargetWorld = activeBoat.transform.TransformPoint(cachedApproachLocal);
        }
        else
        {
            swimTargetWorld = targetPlayer.position;
        }

        Vector3 toTarget = swimTargetWorld - transform.position;
        toTarget.y = 0f;
        float distToTarget = toTarget.magnitude;

        // Day 2 harmless jumpscare apparition: once close to boat hull or player, pop up & vanish!
        if (isJumpscareApparition)
        {
            bool closeToBoatHull = playerOnBoat && distToTarget <= boatLatchDistance + 1.15f;
            bool closeToPlayer = distToPlayerHoriz <= jumpscareTriggerDistance;
            if (closeToBoatHull || closeToPlayer)
            {
                TriggerHarmlessJumpscareAndVanish(closeRangePop: true);
                return;
            }
        }

        // Check if we reached the boat hull -> start climbing onto the boat!
        if (playerOnBoat && distToTarget <= boatLatchDistance)
        {
            BeginBoatClimb(activeBoat, cachedApexLocal, cachedLandingLocal);
            return;
        }

        // Check if the player is swimming in the water right next to us (can attack water-to-water)
        if (!playerOnBoat && playerSwimming && distToPlayerHoriz <= attackRange + 0.25f)
        {
            RotateTowardDirection(toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : transform.forward, 12f, 0f);
            float waveYAtAttack = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
            Vector3 holdPos = transform.position;
            holdPos.y = Mathf.Lerp(holdPos.y, waveYAtAttack - swimSubmergeDepth, 1f - Mathf.Exp(-7f * Time.deltaTime));
            transform.position = holdPos;
            SetAnimatorBool("IsSwimming", true);
            SetAnimatorFloat("SwimSpeed", 0.25f);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
            return;
        }

        // Move horizontally through the water
        Vector3 moveDir = distToTarget > 0.05f ? toTarget.normalized : transform.forward;
        float speedNow = swimSpeed;
        Vector3 nextPos = transform.position + moveDir * (speedNow * Time.deltaTime);

        // Keep strictly on the wave surface — NEVER floating in mid-air!
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(nextPos);
        float bob = Mathf.Sin(Time.time * 4.8f + swimBobPhase) * 0.07f;
        float desiredWaterY = waveY - swimSubmergeDepth + bob;
        nextPos.y = Mathf.Lerp(transform.position.y, desiredWaterY, 1f - Mathf.Exp(-8.5f * Time.deltaTime));
        transform.position = nextPos;

        // Forward-leaning swim posture with gentle rhythmic shoulder roll
        currentPitchTilt = Mathf.Lerp(currentPitchTilt, 20f, Time.deltaTime * 6f);
        currentRollTilt = Mathf.Lerp(currentRollTilt, Mathf.Sin(Time.time * 5.2f + swimBobPhase) * 7f, Time.deltaTime * 8f);
        RotateTowardDirection(moveDir, currentPitchTilt, currentRollTilt);

        SetAnimatorBool("IsSwimming", true);
        SetAnimatorFloat("SwimSpeed", 1f);
        SetAnimatorFloat("Speed", 0f);

        // Periodic wake ripples while swimming
        if (swimRippleTimer >= swimRippleDuration * 0.62f)
        {
            TriggerSwimRipple(1.25f, 0.72f);
        }

        // If player is NOT aboard the boat and NOT swimming, check if we can climb back onto the pier or shoreline
        if (!playerOnBoat && !playerSwimming)
        {
            // 1. Reached dry shoreline beach (z <= ShorelineZ)
            if (nextPos.z <= BlackwaterWaterPhysics.ShorelineZ - 0.10f)
            {
                if (TrySampleDryGround(nextPos, waveY + 2.0f, out float shoreY, out _))
                {
                    nextPos.y = shoreY + groundSnapOffset;
                    transform.position = nextPos;
                    movementState = MovementState.Land;
                    SetAnimatorBool("IsSwimming", false);
                    return;
                }
            }

            // 2. Reached the Wooden Pier while player is standing on the pier -> climb onto pier!
            CacheDockCollider();
            if (cachedDockCollider != null && targetPlayer.position.z >= BlackwaterWaterPhysics.ShorelineZ - 1.0f)
            {
                Vector3 closest = cachedDockCollider.ClosestPoint(new Vector3(nextPos.x, cachedDockCollider.bounds.center.y, nextPos.z));
                float horizToDock = Vector2.Distance(new Vector2(nextPos.x, nextPos.z), new Vector2(closest.x, closest.z));
                if (horizToDock <= 1.25f)
                {
                    BeginPierClimb(closest);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // 3. CLIMBING ONTO WOODEN PIER
    // -------------------------------------------------------------------------
    private void BeginPierClimb(Vector3 closestDockPoint)
    {
        if (cachedDockCollider == null) return;
        movementState = MovementState.ClimbingPier;
        pierClimbTimer = 0f;

        Bounds db = cachedDockCollider.bounds;
        pierClimbStartWorld = transform.position;
        Vector3 clampedEnd = new Vector3(
            Mathf.Clamp(closestDockPoint.x, db.min.x + 0.45f, db.max.x - 0.45f),
            db.max.y + groundSnapOffset,
            Mathf.Clamp(closestDockPoint.z, db.min.z + 0.45f, db.max.z - 0.45f));
        pierClimbEndWorld = clampedEnd;
        pierClimbApexWorld = Vector3.Lerp(pierClimbStartWorld, pierClimbEndWorld, 0.5f);
        pierClimbApexWorld.y = db.max.y + 0.42f;

        SetAnimatorBool("IsSwimming", false);
        TriggerSwimRipple(1.3f, 0.65f);
    }

    private void UpdateClimbingPier()
    {
        pierClimbTimer += Time.deltaTime;
        float t = Mathf.Clamp01(pierClimbTimer / Mathf.Max(0.25f, pierClimbDuration));
        float smoothT = Mathf.SmoothStep(0f, 1f, t);

        transform.position = EvaluateQuadraticBezier(pierClimbStartWorld, pierClimbApexWorld, pierClimbEndWorld, smoothT);

        Vector3 faceDir = pierClimbEndWorld - pierClimbStartWorld;
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude > 0.001f)
        {
            float climbLean = Mathf.Sin(smoothT * Mathf.PI) * 24f;
            RotateTowardDirection(faceDir.normalized, climbLean, 0f);
        }

        SetAnimatorFloat("Speed", 0.65f);

        if (t >= 1f)
        {
            transform.position = pierClimbEndWorld;
            movementState = MovementState.Land;
        }
    }

    // -------------------------------------------------------------------------
    // 4. CLIMBING ONTO THE BOAT (Locked to boat local space, NO attacks during climb)
    // -------------------------------------------------------------------------
    private void BeginBoatClimb(BoatController boat, Vector3 apexLocal, Vector3 landingLocal)
    {
        if (boat == null) return;

        boardedBoat = boat;
        movementState = MovementState.ClimbingBoat;
        climbTimer = 0f;

        climbStartLocal = boat.transform.InverseTransformPoint(transform.position);
        climbApexLocal = apexLocal;
        climbEndLocal = landingLocal + Vector3.up * groundSnapOffset;

        boatLocalPos = climbStartLocal;
        Vector3 toDeckLocal = climbEndLocal - climbStartLocal;
        toDeckLocal.y = 0f;
        boatLocalRot = toDeckLocal.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(toDeckLocal.normalized, Vector3.up)
            : Quaternion.identity;

        SetAnimatorBool("IsSwimming", false);
        SetAnimatorFloat("SwimSpeed", 0f);
        SetAnimatorFloat("Speed", 0.6f);
        TriggerSwimRipple(1.55f, 0.85f);

        if (!isJumpscareApparition && Time.time - lastBoatBoardWarningTime >= 5.0f)
        {
            lastBoatBoardWarningTime = Time.time;
            DeadweightHUD.Instance?.ShowNotification("A shadow is climbing onto your boat!", 2.4f);
        }

        SyncTransformToBoat();
    }

    private void UpdateClimbingBoat()
    {
        if (boardedBoat == null || !boardedBoat.IsPlayerAboard)
        {
            // Player disembarked mid-climb -> drop back into water
            DismountBoatToWater();
            return;
        }

        climbTimer += Time.deltaTime;
        float t = Mathf.Clamp01(climbTimer / Mathf.Max(0.35f, boatClimbDuration));
        float smoothT = Mathf.SmoothStep(0f, 1f, t);

        boatLocalPos = EvaluateQuadraticBezier(climbStartLocal, climbApexLocal, climbEndLocal, smoothT);

        // Lean forward over the gunwale while hauling itself aboard, then straighten onto the deck
        Vector3 inwardDir = climbEndLocal - climbStartLocal;
        inwardDir.y = 0f;
        if (inwardDir.sqrMagnitude > 0.001f)
        {
            float climbLean = Mathf.Sin(smoothT * Mathf.PI) * 28f;
            float scrambleRoll = Mathf.Sin(smoothT * Mathf.PI * 3f) * 8f;
            Quaternion baseFace = Quaternion.LookRotation(inwardDir.normalized, Vector3.up);
            boatLocalRot = baseFace * Quaternion.Euler(climbLean, 0f, scrambleRoll);
        }

        SyncTransformToBoat();

        if (t >= 1f)
        {
            boatLocalPos = climbEndLocal;
            boatLocalPos.y = boardedBoat.DeckFloorY + groundSnapOffset;
            movementState = MovementState.OnBoatDeck;
            // Short telegraph delay right after finishing the climb so player can react
            nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 0.55f);
            SyncTransformToBoat();
        }
    }

    // -------------------------------------------------------------------------
    // 5. ON BOAT DECK (Rides moving boat smoothly, stalks across deck, CAN attack!)
    // -------------------------------------------------------------------------
    private void UpdateOnBoatDeck()
    {
        if (boardedBoat == null || !boardedBoat.IsPlayerAboard)
        {
            // Player disembarked onto the pier/shore — leap off the boat to pursue!
            DismountBoatToWater();
            return;
        }

        Vector3 playerLocal = boardedBoat.transform.InverseTransformPoint(targetPlayer.position);
        Vector3 toPlayerLocal = playerLocal - boatLocalPos;
        toPlayerLocal.y = 0f;
        float deckDist = toPlayerLocal.magnitude;

        if (deckDist > 0.05f)
        {
            Quaternion targetLocalRot = Quaternion.LookRotation(toPlayerLocal.normalized, Vector3.up);
            boatLocalRot = Quaternion.Slerp(boatLocalRot, targetLocalRot, Time.deltaTime * rotationSpeed);
        }

        float boatAttackRange = Mathf.Min(attackRange, 1.65f);
        if (deckDist > boatAttackRange)
        {
            Vector3 nextLocal = boatLocalPos + toPlayerLocal.normalized * (deckMoveSpeed * Time.deltaTime);
            Vector2 bx = boardedBoat.DeckBoundsX;
            Vector2 bz = boardedBoat.DeckBoundsZ;
            nextLocal.x = Mathf.Clamp(nextLocal.x, bx.x - 0.15f, bx.y + 0.15f);
            nextLocal.z = Mathf.Clamp(nextLocal.z, bz.x - 0.15f, bz.y + 0.15f);
            nextLocal.y = boardedBoat.DeckFloorY + groundSnapOffset;
            boatLocalPos = nextLocal;
            SetAnimatorFloat("Speed", 0.85f);
        }
        else
        {
            boatLocalPos.y = boardedBoat.DeckFloorY + groundSnapOffset;
            SetAnimatorFloat("Speed", 0f);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
        }

        SyncTransformToBoat();
    }

    private void DismountBoatToWater()
    {
        boardedBoat = null;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);
        if (TrySampleDryGround(transform.position, transform.position.y + 1.2f, out float dryY, out _) && dryY > waveY + 0.04f)
        {
            Vector3 p = transform.position;
            p.y = dryY + groundSnapOffset;
            transform.position = p;
            movementState = MovementState.Land;
        }
        else
        {
            EnterSwimming();
        }
    }

    private void SyncTransformToBoat()
    {
        if (boardedBoat == null) return;
        transform.position = boardedBoat.transform.TransformPoint(boatLocalPos);
        transform.rotation = boardedBoat.transform.rotation * boatLocalRot;
    }

    // -------------------------------------------------------------------------
    // COMBAT & HARMLESS DAY 2 JUMPSCARE
    // -------------------------------------------------------------------------
    private void PerformAttack()
    {
        nextAttackTime = Time.time + attackCooldown;

        // Hard safety guard: Day 2 apparitions or pre-gun days NEVER deal health damage!
        if (isJumpscareApparition || !CanDealLethalDamage())
        {
            TriggerHarmlessJumpscareAndVanish(closeRangePop: true);
            return;
        }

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

    private bool CanDealLethalDamage()
    {
        if (isJumpscareApparition) return false;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        InsanityManager mgr = InsanityManager.Instance;
        if (loop != null && loop.gunUnlocked) return true;
        if (mgr != null && mgr.currentDay <= 2) return false;
        return loop == null || loop.gunUnlocked;
    }

    private void TriggerHarmlessJumpscareAndVanish(bool closeRangePop)
    {
        if (jumpscareTriggered || isDead) return;
        jumpscareTriggered = true;
        isDead = true;
        ActiveEnemies.Remove(this);

        // Disable colliders immediately so it cannot block the player
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            if (col != null) col.enabled = false;
        }

        if (closeRangePop)
        {
            SetAnimatorTrigger("Attack");
            DeadweightHUD.Instance?.TriggerJumpscareFlash(0.82f);
            PlayJumpscareStinger();
            string msg = Day2JumpscareWhispers[Random.Range(0, Day2JumpscareWhispers.Length)];
            DeadweightHUD.Instance?.ShowNotification(msg, 3.0f);
        }

        OnDied?.Invoke(this);
        StartCoroutine(JumpscarePopAndDissolveRoutine(closeRangePop));
    }

    private IEnumerator JumpscarePopAndDissolveRoutine(bool closeRangePop)
    {
        Vector3 startPos = transform.position;
        Vector3 startScale = transform.localScale;

        if (closeRangePop && targetPlayer != null)
        {
            Vector3 toPlayer = targetPlayer.position - startPos;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            }

            // Brief pop-up lunge out of the water/fog (strictly visual, zero HP loss)
            Vector3 popPos = startPos + (toPlayer.sqrMagnitude > 0.001f ? toPlayer.normalized * 0.65f : Vector3.zero) + Vector3.up * (movementState == MovementState.Swimming ? 0.95f : 0.25f);
            Vector3 popScale = startScale * 1.18f;
            float popIn = Mathf.Max(0.10f, jumpscarePopDuration * 0.35f);
            float t = 0f;
            while (t < popIn)
            {
                t += Time.deltaTime;
                float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / popIn));
                transform.position = Vector3.Lerp(startPos, popPos, s);
                transform.localScale = Vector3.Lerp(startScale, popScale, s);
                yield return null;
            }

            yield return new WaitForSeconds(Mathf.Max(0.08f, jumpscarePopDuration * 0.45f));
            startPos = transform.position;
            startScale = transform.localScale;
        }

        // Rapidly sink/dissolve into the fog/water and vanish
        float dissolveDur = 0.32f;
        float elapsed = 0f;
        while (elapsed < dissolveDur)
        {
            elapsed += Time.deltaTime;
            float s = Mathf.Clamp01(elapsed / dissolveDur);
            transform.position = startPos + Vector3.down * (s * 0.9f);
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, s);
            yield return null;
        }

        Destroy(gameObject);
    }

    private void PlayJumpscareStinger()
    {
        if (audioSource != null && attackClip != null)
        {
            audioSource.PlayOneShot(attackClip);
            return;
        }

        AudioClip clip = GetOrCreateProceduralJumpscareClip();
        if (clip == null) return;

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
            audioSource.playOnAwake = false;
        }
        audioSource.PlayOneShot(clip, 0.55f);
    }

    private static AudioClip GetOrCreateProceduralJumpscareClip()
    {
        if (cachedProceduralJumpscareClip != null) return cachedProceduralJumpscareClip;

        const int sampleRate = 22050;
        const float duration = 0.55f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        // Dissonant horror metallic screech + low sub thump (procedural fallback when no AudioClip is wired)
        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 5.2f) * Mathf.Clamp01(t / 0.015f);
            float sub = Mathf.Sin(2f * Mathf.PI * (68f - t * 28f) * t) * 0.55f;
            float dissonance = Mathf.Sin(2f * Mathf.PI * 415f * t) * 0.25f
                             + Mathf.Sin(2f * Mathf.PI * 442f * t) * 0.22f
                             + Mathf.Sin(2f * Mathf.PI * 873f * t) * 0.14f;
            float noise = (Random.value * 2f - 1f) * 0.22f * Mathf.Exp(-t * 8f);
            samples[i] = Mathf.Clamp((sub + dissonance + noise) * env, -1f, 1f);
        }

        cachedProceduralJumpscareClip = AudioClip.Create("Day2JumpscareStinger", sampleCount, 1, sampleRate, false);
        cachedProceduralJumpscareClip.SetData(samples, 0);
        return cachedProceduralJumpscareClip;
    }

    private void SilentSinkAndDespawn()
    {
        if (isDead) return;
        isDead = true;
        ActiveEnemies.Remove(this);
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            if (col != null) col.enabled = false;
        }
        OnDied?.Invoke(this);
        StartCoroutine(DissolveAndDestroy());
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isDead) return;

        if (isJumpscareApparition)
        {
            TriggerHarmlessJumpscareAndVanish(closeRangePop: false);
            return;
        }

        currentHealth -= amount;
        staggerUntil = Time.time + 0.14f;

        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }

        StartCoroutine(HitFlashRoutine());

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null)
            {
                if (isInvisibleVariant) cachedRenderers[i].enabled = true;
                if (cachedRenderers[i].material.HasProperty("_Color"))
                {
                    cachedRenderers[i].material.color = isInvisibleVariant
                        ? new Color(0.85f, 0.72f, 1.0f)
                        : new Color(0.85f, 0.12f, 0.12f);
                }
            }
        }

        yield return new WaitForSeconds(isInvisibleVariant ? 0.14f : 0.1f);

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null)
            {
                if (cachedRenderers[i].material.HasProperty("_Color"))
                {
                    cachedRenderers[i].material.color = baseColors[i];
                }
                if (isInvisibleVariant && !isDead) cachedRenderers[i].enabled = false;
            }
        }
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        ActiveEnemies.Remove(this);

        if (isInvisibleVariant && cachedRenderers != null)
        {
            foreach (Renderer r in cachedRenderers)
            {
                if (r != null) r.enabled = true;
            }
        }

        SetAnimatorTrigger("Die");
        if (audioSource != null && deathClip != null)
        {
            audioSource.PlayOneShot(deathClip);
        }

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        OnDied?.Invoke(this);
        DeadweightAchievementManager.GetOrCreate()?.RecordShadowEnemyDefeated();
        StartCoroutine(DissolveAndDestroy());
    }

    private IEnumerator DissolveAndDestroy()
    {
        Vector3 startScale = transform.localScale;
        float duration = 0.45f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / duration);
            yield return null;
        }
        Destroy(gameObject);
    }

    // -------------------------------------------------------------------------
    // GROUND, WATER & VISUAL HELPERS
    // -------------------------------------------------------------------------
    private bool TrySampleDryGround(Vector3 position, float maxAcceptableY, out float groundY, out Collider hitCollider)
    {
        groundY = 0f;
        hitCollider = null;

        int waterLayer = LayerMask.NameToLayer("Water");
        float rayOriginY = Mathf.Max(position.y + 1.8f, 2.5f);
        Ray ray = new Ray(new Vector3(position.x, rayOriginY, position.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 12f, groundMask, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null) continue;
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BasicBehaviour>() != null) continue;
            if (hit.collider.GetComponentInParent<ShadowEnemy>() != null) continue;
            if (hit.collider.GetComponentInParent<BossEnemy>() != null) continue;
            if (hit.collider.GetComponentInParent<BoatController>() != null) continue;
            if (CabinNavigationGrid.IsFurnitureCollider(hit.collider)) continue;
            if (CabinNavigationGrid.IsDoorLeafCollider(hit.collider)) continue;
            if (waterLayer >= 0 && hit.collider.gameObject.layer == waterLayer) continue;
            if (hit.collider.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (hit.normal.y < 0.45f) continue;
            if (hit.point.y > maxAcceptableY) continue;

            groundY = hit.point.y;
            hitCollider = hit.collider;
            return true;
        }

        return false;
    }

    private void RotateTowardDirection(Vector3 flatDir, float pitchDeg, float rollDeg)
    {
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.0001f) return;
        Quaternion lookRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
        Quaternion targetRot = lookRot * Quaternion.Euler(pitchDeg, 0f, rollDeg);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * rotationSpeed);
    }

    private static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    private void MeasureVisualHeight()
    {
        if (cachedRenderers == null || cachedRenderers.Length == 0) return;
        Bounds combined = default;
        bool init = false;
        foreach (Renderer r in cachedRenderers)
        {
            if (r == null) continue;
            if (!init)
            {
                combined = r.bounds;
                init = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }
        if (init && combined.size.y > 0.8f && combined.size.y < 4.5f)
        {
            enemyVisualHeight = combined.size.y;
            // Submerge torso beneath waves while keeping shoulders, head, and glowing red eyes clearly visible
            swimSubmergeDepth = Mathf.Clamp(enemyVisualHeight * 0.60f, 1.05f, 1.55f);
        }
    }

    private void CacheDockCollider()
    {
        if (cachedDockCollider != null) return;
        GameObject dock = GameObject.Find("Dock_FishingZone_Placeholder");
        if (dock != null)
        {
            cachedDockCollider = dock.GetComponent<Collider>();
        }
    }

    private void CreateSwimRippleRing()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        GameObject ringObj = new GameObject("EnemySwimRipple");
        swimRippleRing = ringObj.AddComponent<LineRenderer>();
        swimRippleRing.useWorldSpace = true;
        swimRippleRing.loop = true;
        swimRippleRing.positionCount = 24;
        swimRippleRing.startWidth = 0.045f;
        swimRippleRing.endWidth = 0.045f;
        swimRippleRing.shadowCastingMode = ShadowCastingMode.Off;
        swimRippleRing.receiveShadows = false;
        swimRippleRing.enabled = false;

        swimRippleMaterial = new Material(shader) { color = Color.white };
        swimRippleRing.sharedMaterial = swimRippleMaterial;
    }

    private void TriggerSwimRipple(float maxRadius, float duration)
    {
        swimRippleMaxRadius = maxRadius;
        swimRippleDuration = Mathf.Max(0.25f, duration);
        swimRippleTimer = 0f;
        if (swimRippleRing != null) swimRippleRing.enabled = true;
    }

    private void UpdateSwimRippleRing(bool active)
    {
        if (swimRippleRing == null) return;
        if (!active || isInvisibleVariant)
        {
            if (swimRippleRing.enabled) swimRippleRing.enabled = false;
            return;
        }

        swimRippleTimer += Time.deltaTime;
        if (swimRippleTimer > swimRippleDuration)
        {
            swimRippleRing.enabled = false;
            return;
        }

        float t = Mathf.Clamp01(swimRippleTimer / swimRippleDuration);
        float radius = Mathf.Lerp(0.32f, swimRippleMaxRadius, 1f - (1f - t) * (1f - t));
        float alpha = 0.58f * (1f - t);
        Color col = isJumpscareApparition
            ? new Color(0.62f, 0.80f, 0.96f, alpha)
            : new Color(0.86f, 0.42f, 0.42f, alpha);

        swimRippleRing.startColor = col;
        swimRippleRing.endColor = col;
        swimRippleRing.startWidth = Mathf.Lerp(0.055f, 0.015f, t);
        swimRippleRing.endWidth = swimRippleRing.startWidth;

        float surfaceY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position) + 0.03f;
        Vector3 center = new Vector3(transform.position.x, surfaceY, transform.position.z);
        int count = swimRippleRing.positionCount;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            swimRippleRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        swimRippleRing.enabled = true;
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
