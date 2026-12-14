using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [Header("References")]
    public GameObject enemyPrefab;
    public GameObject robberEnemyPrefab;
    public Transform playerTransform;
    public List<Transform> shorelineSpawnPoints = new List<Transform>();

    [Header("Combat Spawning Rules (Day 3+)")]
    public float minInsanityToSpawn = 14f;
    public float baseSpawnInterval = 22f;
    public float minSpawnInterval = 12f;
    public float catchSpawnCooldown = 16f;
    public float postKillBreathingSeconds = 8f;
    public float shiftStartGraceSeconds = 10f;
    public int maxActiveAtPeak = 2;
    public float minPlayerSpawnDistance = 22f;
    public float fallbackMinRadius = 24f;
    public float fallbackMaxRadius = 36f;
    public float waterSpawnMinRadius = 19f;
    public float waterSpawnMaxRadius = 30f;
    public float cabinSafePadding = 5.5f;
    public LayerMask groundMask = ~0;

    [Header("Day 2 Harmless Jumpscare Rules")]
    [Tooltip("If enabled, Day 2 spawns harmless jumpscare apparitions that pop out and vanish with ZERO HP damage.")]
    public bool enableDay2JumpscareApparitions = true;
    public float day2JumpscareMinInsanity = 20f;
    public float day2JumpscareIntervalMin = 28f;
    public float day2JumpscareIntervalMax = 42f;
    public float day2JumpscareCatchCooldown = 26f;

    private readonly List<ShadowEnemy> activeEnemies = new List<ShadowEnemy>();
    private float nextSpawnTime;
    private float nextCatchSpawnTime;
    private float nextDay2JumpscareTime;
    private FishingController playerFishing;

    private static bool cachedCabinBoundsValid;
    private static Bounds cachedCabinBounds;

    /// <summary>
    /// The Cabin House safe zone has been removed — enemies can spawn while you are in the house
    /// and pursue you inside through the Main Door. Only the deep underground basement remains excluded.
    /// </summary>
    public static bool IsPositionInCabinSafeZone(Vector3 worldPos, float extraPadding = 5.5f)
    {
        return worldPos.y < -1.2f;
    }

    /// <summary>
    /// Used solely when picking enemy SPAWN points so enemies materialize outside the house walls
    /// and must approach and enter through the Main Door instead of spawning inside furniture/walls.
    /// </summary>
    public static bool IsPositionInsideCabinSpawnExclusion(Vector3 worldPos, float extraPadding = 2.5f)
    {
        if (worldPos.y < -1.2f) return true;
        if (CabinNavigationGrid.HasValidGrid)
        {
            return CabinNavigationGrid.IsPositionInsideCabinFootprint(worldPos, extraPadding);
        }

        Bounds b = GetCabinSafeBounds(extraPadding);
        return worldPos.x >= b.min.x && worldPos.x <= b.max.x
            && worldPos.z >= b.min.z && worldPos.z <= b.max.z;
    }

    public static Bounds GetCabinSafeBounds(float padding = 5.5f)
    {
        if (!cachedCabinBoundsValid)
        {
            GameObject house = GameObject.Find("Cabin_House");
            if (house != null)
            {
                Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
                Renderer[] rends = cabinRoot.GetComponentsInChildren<Renderer>(true);
                bool init = false;
                Bounds combined = new Bounds(new Vector3(-14f, 4f, -18f), new Vector3(24f, 10f, 36f));
                foreach (Renderer r in rends)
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
                cachedCabinBounds = combined;
                cachedCabinBoundsValid = true;
            }
            else
            {
                cachedCabinBounds = new Bounds(new Vector3(-14f, 4f, -18f), new Vector3(24f, 10f, 36f));
            }
        }

        Bounds padded = cachedCabinBounds;
        padded.Expand(new Vector3(padding * 2f, 8f, padding * 2f));
        // Keep the wooden pier (z >= 7) outside the cabin safe zone
        if (padded.max.z > 5.2f)
        {
            Vector3 min = padded.min;
            Vector3 max = padded.max;
            max.z = 5.2f;
            padded.SetMinMax(min, max);
        }
        return padded;
    }

    void Start()
    {
        cachedCabinBoundsValid = false;
        CabinNavigationGrid.Invalidate();
        if (playerTransform == null)
        {
            BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
            if (player != null)
            {
                playerTransform = player.transform;
                playerFishing = player.GetComponent<FishingController>();
            }
        }
        else
        {
            playerFishing = playerTransform.GetComponent<FishingController>();
        }

        // Enforce balanced minimum spawn parameters even if scene serialized older values
        fallbackMinRadius = Mathf.Max(fallbackMinRadius, 20f);
        fallbackMaxRadius = Mathf.Max(fallbackMaxRadius, 30f);
        minPlayerSpawnDistance = Mathf.Max(minPlayerSpawnDistance, 18f);
        minInsanityToSpawn = Mathf.Min(minInsanityToSpawn, 14f);
        baseSpawnInterval = Mathf.Clamp(baseSpawnInterval, 16f, 24f);
        minSpawnInterval = Mathf.Clamp(minSpawnInterval, 10f, 14f);
        catchSpawnCooldown = Mathf.Clamp(catchSpawnCooldown, 12f, 18f);
        shiftStartGraceSeconds = Mathf.Min(shiftStartGraceSeconds, 10f);

        nextSpawnTime = Time.time + shiftStartGraceSeconds;
        nextDay2JumpscareTime = Time.time + 22f;
    }

    void Update()
    {
        if (Time.timeScale == 0f || playerTransform == null) return;
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return;
        if (BlackwaterInputGuard.IsUiBlockingGameplay) return;

        InsanityManager insanityMgr = InsanityManager.Instance;
        if (insanityMgr == null) return;

        // Never spawn during Morning Free Roam, sky transitions, after turn-in (Night_ReadyToSleep), bed sequences, or Boss fight
        if (insanityMgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam
            || insanityMgr.CurrentPhase == InsanityManager.DailyPhase.TransitioningToSunset
            || insanityMgr.CurrentPhase == InsanityManager.DailyPhase.Night_ReadyToSleep
            || insanityMgr.IsBedSequenceActive
            || insanityMgr.IsBossActive
            || insanityMgr.IsBossDefeated
            || insanityMgr.IsBossCatchReady)
        {
            return;
        }

        // Only pause spawning while player is deep underground in the basement (house is NO LONGER a safe zone)
        if (playerTransform.position.y < -1.2f) return;

        // Pause timed spawns while player is mid-bite, reeling a fish, or reeling the Boss (calm before the storm)
        if (playerFishing != null && (playerFishing.CurrentState == FishingController.FishingState.Hooked
                                      || playerFishing.CurrentState == FishingController.FishingState.Reeling
                                      || playerFishing.IsReelingBoss))
        {
            return;
        }

        int day = insanityMgr.currentDay;

        // Day 1 is strictly calm waters — ZERO enemies or apparitions
        if (day <= 1) return;

        CleanupDeadReferences();

        // Day 2 (or any time before the player has obtained the gun on Day 3):
        // NEVER spawn swimming monsters or combat enemies — trigger a sudden, fast on-screen jumpscare flash (0 HP damage)
        if (!CanSpawnCombatEnemies(day))
        {
            if (day == 2 && enableDay2JumpscareApparitions
                && insanityMgr.insanity >= day2JumpscareMinInsanity
                && !Day2ScreenJumpscare.IsPlaying
                && Time.time >= nextDay2JumpscareTime)
            {
                TriggerDay2OnScreenJumpscare();
                nextDay2JumpscareTime = Time.time + Random.Range(day2JumpscareIntervalMin, day2JumpscareIntervalMax);
            }
            return;
        }

        // Invisible enemies removed — normal visible combat enemies spawn across all combat days (Day 3+)
        float requiredInsanity = GetMinInsanityForDay(day);
        if (insanityMgr.insanity < requiredInsanity) return;

        int allowed = GetMaxAllowedEnemies(day, insanityMgr.insanity);
        if (activeEnemies.Count < allowed && Time.time >= nextSpawnTime)
        {
            SpawnEnemy();
            nextSpawnTime = Time.time + GetSpawnInterval(day, insanityMgr.NormalizedInsanity);
        }
    }

    public void OnQuestShiftStarted(int day)
    {
        ClearAllEnemies();

        nextSpawnTime = Time.time + shiftStartGraceSeconds;
        nextCatchSpawnTime = Time.time + 14f;
        nextDay2JumpscareTime = Time.time + 22f;
    }

    public void SpawnInvisibleDay4Shadow()
    {
        // Invisible enemies have been removed; intentionally does not spawn invisible variants.
    }

    public void OnCatchTriggered(float currentInsanity)
    {
        if (playerTransform == null) return;
        if (playerTransform.position.y < -1.2f) return;

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null || mgr.IsBossActive || mgr.IsBossDefeated || mgr.IsBossCatchReady) return;

        int day = mgr.currentDay;

        // Day 1: completely safe
        if (day <= 1) return;

        CleanupDeadReferences();

        // Day 2 (no gun yet): NEVER spawn swimming/combat enemies — chance of a fast on-screen jumpscare (0 HP loss)
        if (!CanSpawnCombatEnemies(day))
        {
            if (day == 2 && enableDay2JumpscareApparitions
                && currentInsanity >= day2JumpscareMinInsanity
                && !Day2ScreenJumpscare.IsPlaying
                && Time.time >= nextCatchSpawnTime
                && Random.value < 0.42f)
            {
                TriggerDay2OnScreenJumpscare();
                nextCatchSpawnTime = Time.time + day2JumpscareCatchCooldown;
                nextDay2JumpscareTime = Mathf.Max(nextDay2JumpscareTime, Time.time + day2JumpscareIntervalMin);
            }
            return;
        }

        float requiredInsanity = GetMinInsanityForDay(day);
        if (currentInsanity < requiredInsanity || Time.time < nextCatchSpawnTime) return;

        int allowed = GetMaxAllowedEnemies(day, currentInsanity);
        if (activeEnemies.Count >= allowed) return;

        float catchChance = GetCatchSpawnChance(day);
        if (Random.value <= catchChance)
        {
            SpawnEnemy();
            nextCatchSpawnTime = Time.time + GetCatchCooldownForDay(day);
            nextSpawnTime = Mathf.Max(nextSpawnTime, Time.time + GetSpawnInterval(day, mgr.NormalizedInsanity) * 0.75f);
        }
    }

    public bool CanSpawnCombatEnemies(int day)
    {
        if (day < 3) return false;
        if (BlackwaterLoopManager.Instance != null && !BlackwaterLoopManager.Instance.gunUnlocked) return false;
        return true;
    }

    private float GetMinInsanityForDay(int day)
    {
        float baseThreshold = day switch
        {
            3 => 14f,
            4 => 10f,
            _ => 8f
        };
        return Mathf.Min(baseThreshold, Mathf.Max(8f, minInsanityToSpawn));
    }

    private float GetCatchSpawnChance(int day)
    {
        float baseChance = day switch
        {
            3 => 0.40f,
            4 => 0.55f,
            _ => 0.60f
        };

        return DeadweightMenuLobby.ActiveDifficulty switch
        {
            DeadweightMenuLobby.DifficultyTier.Story => baseChance * 0.72f,
            DeadweightMenuLobby.DifficultyTier.Nightmare => Mathf.Min(0.85f, baseChance * 1.25f),
            _ => baseChance
        };
    }

    private float GetCatchCooldownForDay(int day)
    {
        float baseCd = day switch
        {
            3 => 24f,
            4 => 20f,
            _ => 18f
        };
        float mult = DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Story ? 1.3f
                   : DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Nightmare ? 0.82f : 1.0f;
        return Mathf.Max(14f, baseCd * mult);
    }

    private float GetSpawnInterval(int day, float normalizedInsanity)
    {
        float dayBase = day switch
        {
            3 => 24f,
            4 => 19f,
            _ => 17f
        };
        float dayMin = day switch
        {
            3 => 15f,
            4 => 12f,
            _ => 11f
        };

        float interval = Mathf.Lerp(dayBase, dayMin, Mathf.Clamp01(normalizedInsanity));
        float diffMult = DeadweightMenuLobby.ActiveDifficulty switch
        {
            DeadweightMenuLobby.DifficultyTier.Story => 1.35f,
            DeadweightMenuLobby.DifficultyTier.Nightmare => 0.80f,
            _ => 1.0f
        };
        return Mathf.Max(12f, interval * diffMult);
    }

    private int GetMaxAllowedEnemies(int day, float insanity)
    {
        if (day < 3) return 0;

        float required = GetMinInsanityForDay(day);
        if (insanity < required) return 0;

        DeadweightMenuLobby.DifficultyTier diff = DeadweightMenuLobby.ActiveDifficulty;
        if (diff == DeadweightMenuLobby.DifficultyTier.Story)
        {
            return 1;
        }

        int standardCap;
        if (day == 3)
        {
            standardCap = insanity >= 65f ? 2 : 1;
        }
        else
        {
            // Day 4 & Day 5: escalates from 2 to 3 at low sanity (<=30% sanity)
            standardCap = insanity >= 70f ? 3 : 2;
        }

        if (diff == DeadweightMenuLobby.DifficultyTier.Nightmare)
        {
            standardCap = Mathf.Min(4, standardCap + 1);
        }

        int peakCap = Mathf.Max(1, maxActiveAtPeak + (day >= 4 && diff != DeadweightMenuLobby.DifficultyTier.Story ? 1 : 0));
        return Mathf.Min(standardCap, peakCap);
    }

    /// <summary>
    /// Fires the sudden Day 2 full-screen horror jumpscare (0.45–0.65s zoom punch + camera shake + stinger)
    /// without spawning any swimming monster or starting a combat encounter.
    /// </summary>
    public void TriggerDay2OnScreenJumpscare(float duration = -1f, string customWhisper = null, float intensity = 1.0f)
    {
        float chosenDuration = duration > 0f ? duration : Random.Range(0.46f, 0.66f);
        Day2ScreenJumpscare.Trigger(chosenDuration, customWhisper, intensity);
    }

    /// <summary>
    /// Compatibility wrapper: redirects any legacy Day 2 apparition calls to the fast on-screen
    /// jumpscare so a swimming monster is NEVER spawned in the water on Day 2.
    /// </summary>
    public ShadowEnemy SpawnJumpscareApparition(float maxLifetime = 4.6f)
    {
        TriggerDay2OnScreenJumpscare();
        return null;
    }

    public ShadowEnemy SpawnEnemy(bool isInvisibleVariant = false)
    {
        return SpawnEnemyInternal(forceRobber: false, forceShadow: false, overrideSpawnPos: null);
    }

    public ShadowEnemy SpawnRobberEnemy(Vector3? overrideSpawnPos = null)
    {
        return SpawnEnemyInternal(forceRobber: true, forceShadow: false, overrideSpawnPos: overrideSpawnPos);
    }

    public ShadowEnemy SpawnShadowEnemy(Vector3? overrideSpawnPos = null)
    {
        return SpawnEnemyInternal(forceRobber: false, forceShadow: true, overrideSpawnPos: overrideSpawnPos);
    }

    private ShadowEnemy SpawnEnemyInternal(bool forceRobber, bool forceShadow, Vector3? overrideSpawnPos)
    {
        // Safety guard: never spawn swimming/lethal enemies during Day 1/2 if gun is locked (unless explicitly forced by Dev Panel)
        int currentDay = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 3;
        bool gunUnlocked = BlackwaterLoopManager.Instance == null || BlackwaterLoopManager.Instance.gunUnlocked;
        if (!forceRobber && !forceShadow && currentDay <= 2 && !gunUnlocked)
        {
            if (currentDay == 2 && enableDay2JumpscareApparitions)
            {
                TriggerDay2OnScreenJumpscare();
            }
            return null;
        }

        bool spawnedInWater = false;
        Vector3 spawnPos = overrideSpawnPos.HasValue
            ? overrideSpawnPos.Value
            : ChooseSpawnPosition(out spawnedInWater);

        // On Day 4 & Day 5 (or when forced in Dev Panel), spawn the human Cabin Intruder (Robber) on land!
        bool spawnRobberVariant = forceRobber || (!forceShadow && !spawnedInWater && currentDay >= 4 && Random.value < 0.38f);
        GameObject resolvedPrefab = null;
        if (spawnRobberVariant)
        {
            resolvedPrefab = robberEnemyPrefab != null
                ? robberEnemyPrefab
                : Resources.Load<GameObject>("Deadweight/Robber_Enemy");
        }
        if (resolvedPrefab == null)
        {
            resolvedPrefab = enemyPrefab != null
                ? enemyPrefab
                : Resources.Load<GameObject>("Deadweight/Shadow_Enemy");
        }

        GameObject enemyObj = resolvedPrefab != null
            ? Instantiate(resolvedPrefab, spawnPos, Quaternion.identity)
            : CreatePlaceholderShadowEnemy(spawnPos);

        ShadowEnemy enemy = enemyObj.GetComponent<ShadowEnemy>();
        if (enemy == null) enemy = enemyObj.AddComponent<ShadowEnemy>();
        if (spawnRobberVariant)
        {
            enemy.archetype = ShadowEnemy.EnemyArchetype.Robber;
            if (string.IsNullOrWhiteSpace(enemy.displayName) || enemy.displayName == "Drowned Shadow")
            {
                enemy.displayName = "Cabin Intruder";
            }
        }

        enemy.ApplyDayAndDifficultyScaling(currentDay, DeadweightMenuLobby.ActiveDifficulty);
        enemy.SetInvisibleVariant(false);

        if (spawnedInWater && !spawnRobberVariant)
        {
            enemy.InitializeInWater(emergeFromBeneath: true);
        }

        enemy.OnDied += HandleEnemyDied;
        activeEnemies.Add(enemy);
        DeadweightAudioManager.Instance?.PlaySfx2D(
            DeadweightAudioManager.SfxId.JumpscareHorrorSlam,
            0.58f, 0.06f, 0.05f);
        DeadweightAudioManager.Instance?.PlaySfx3D(
            DeadweightAudioManager.SfxId.ShadowSpawnHorrorSting,
            enemy.transform.position,
            0.92f, 0.05f, 0.06f, 60f);
        DeadweightHUD.Instance?.ShowNotification(
            spawnedInWater
                ? $"<color=#FF6666>A {enemy.GetDisplayName()} surfaced in the dark water!</color>"
                : $"<color=#FF6666>A {enemy.GetDisplayName()} is stalking out of the mist!</color>",
            2.6f);
        return enemy;
    }

    private void HandleEnemyDied(ShadowEnemy enemy)
    {
        activeEnemies.Remove(enemy);
        // Give the player breathing room after killing an enemy so replacements never insta-spawn
        if (enemy != null && !enemy.IsJumpscareApparition)
        {
            nextSpawnTime = Mathf.Max(nextSpawnTime, Time.time + postKillBreathingSeconds);
        }
    }

    private void CleanupDeadReferences()
    {
        activeEnemies.RemoveAll(e => e == null || e.IsDead);
    }

    public void ClearAllEnemies()
    {
        foreach (ShadowEnemy enemy in activeEnemies)
        {
            if (enemy != null)
            {
                Destroy(enemy.gameObject);
            }
        }
        activeEnemies.Clear();

        // Also clear any stray ShadowEnemies not tracked in activeEnemies
        for (int i = ShadowEnemy.ActiveEnemies.Count - 1; i >= 0; i--)
        {
            ShadowEnemy stray = ShadowEnemy.ActiveEnemies[i];
            if (stray != null) Destroy(stray.gameObject);
        }
        ShadowEnemy.ActiveEnemies.Clear();

        // Clear any active Boss instances AND hide the Boss HUD bar so the Boss never leaks into endings or Dev restarts
        for (int i = BossEnemy.ActiveBosses.Count - 1; i >= 0; i--)
        {
            BossEnemy boss = BossEnemy.ActiveBosses[i];
            if (boss != null) Destroy(boss.gameObject);
        }
        BossEnemy.ActiveBosses.Clear();
        EnemyHorrorMotionOverlay.ClearAllActiveBursts();
        DeadweightHUD.Instance?.HideBossBar();
    }

    private bool IsPlayerOutOnWater()
    {
        if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard) return true;
        if (PlayerWaterSwimming.IsPlayerSwimming) return true;
        return playerTransform != null && playerTransform.position.z > BlackwaterWaterPhysics.ShorelineZ + 1.5f;
    }

    private Vector3 ChooseSpawnPosition(out bool spawnedInWater)
    {
        spawnedInWater = false;
        Vector3 origin = playerTransform != null ? playerTransform.position : Vector3.zero;

        // 1. If the player is aboard the boat or out in the sea, spawn directly in the surrounding water
        //    so enemies emerge cleanly from the dark waves and swim to climb onto the boat!
        if (IsPlayerOutOnWater())
        {
            Vector3 forwardRef = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard
                ? BoatController.ActiveBoat.VisualBowForward
                : (playerTransform != null ? playerTransform.forward : Vector3.forward);
            forwardRef.y = 0f;
            if (forwardRef.sqrMagnitude < 0.001f) forwardRef = Vector3.forward;
            forwardRef.Normalize();

            float minR = Mathf.Max(16f, waterSpawnMinRadius);
            float maxR = Mathf.Max(minR + 6f, waterSpawnMaxRadius);

            for (int attempt = 0; attempt < 16; attempt++)
            {
                // Bias toward front/flanking 220° arc so approaching shadows are visible in spotlight/fog
                float yawOffset = Random.Range(-115f, 115f);
                Vector3 dir = Quaternion.Euler(0f, yawOffset, 0f) * forwardRef;
                float dist = Random.Range(minR, maxR);
                Vector3 candidate = origin + dir * dist;

                candidate.x = Mathf.Clamp(candidate.x, -96f, 96f);
                candidate.z = Mathf.Clamp(candidate.z, BlackwaterWaterPhysics.ShorelineZ + 3.0f, 196f);

                if (Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(origin.x, origin.z)) < 14f) continue;

                float waveY = BlackwaterWaterPhysics.SampleWaveHeight(candidate);
                candidate.y = waveY - 1.25f;
                spawnedInWater = true;
                return candidate;
            }

            Vector3 fallbackWaterPos = new Vector3(
                Mathf.Clamp(origin.x + (Random.value < 0.5f ? -20f : 20f), -94f, 94f),
                BlackwaterWaterPhysics.SampleWaveHeight(origin) - 1.25f,
                Mathf.Clamp(origin.z + 18f, BlackwaterWaterPhysics.ShorelineZ + 5f, 194f));
            spawnedInWater = true;
            return fallbackWaterPos;
        }

        // 2. Player is on dry land / harbor / pier -> prefer valid shoreline spawn points or verified flat dry ground
        float minDist = Mathf.Max(20f, minPlayerSpawnDistance);
        if (shorelineSpawnPoints != null && shorelineSpawnPoints.Count > 0)
        {
            for (int attempt = 0; attempt < shorelineSpawnPoints.Count; attempt++)
            {
                Transform best = shorelineSpawnPoints[Random.Range(0, shorelineSpawnPoints.Count)];
                if (best == null) continue;
                if (IsPositionInsideCabinSpawnExclusion(best.position, 2.5f)) continue;
                if (playerTransform != null && Vector3.Distance(best.position, playerTransform.position) < minDist) continue;

                if (TryResolveGroundedSpawnPoint(best.position, out Vector3 grounded, out bool inWater))
                {
                    spawnedInWater = inWater;
                    return grounded;
                }
            }
        }

        float minLandR = Mathf.Max(minDist, fallbackMinRadius);
        float maxLandR = Mathf.Max(minLandR + 6f, fallbackMaxRadius);

        for (int attempt = 0; attempt < 30; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(minLandR, maxLandR);
            Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            candidate.x = Mathf.Clamp(candidate.x, -112f, 112f);
            candidate.z = Mathf.Clamp(candidate.z, -112f, 140f);
            if (IsPositionInsideCabinSpawnExclusion(candidate, 2.5f)) continue;

            if (TryResolveGroundedSpawnPoint(candidate, out Vector3 resolved, out bool inWater))
            {
                if (!IsPositionInsideCabinSpawnExclusion(resolved, 2.5f)
                    && Vector2.Distance(new Vector2(resolved.x, resolved.z), new Vector2(origin.x, origin.z)) >= minDist)
                {
                    spawnedInWater = inWater;
                    return resolved;
                }
            }
        }

        // Dry exterior fallback outside the Cabin House so enemy approaches via the Main Door
        Vector3 safeShore = new Vector3(Mathf.Max(24f, origin.x + minLandR), 0.04f, Mathf.Min(5.2f, origin.z));
        if (IsPositionInsideCabinSpawnExclusion(safeShore, 2.5f))
        {
            safeShore = new Vector3(Mathf.Clamp(origin.x - minLandR, -96f, 96f), 0.04f, Mathf.Min(5.2f, origin.z));
        }
        if (TryResolveGroundedSpawnPoint(safeShore, out Vector3 resolvedFallback, out bool fallbackWater))
        {
            spawnedInWater = fallbackWater;
            return resolvedFallback;
        }
        return safeShore;
    }

    private Vector3 ChooseJumpscareSpawnPosition(out bool spawnedInWater)
    {
        spawnedInWater = false;
        Vector3 origin = playerTransform != null ? playerTransform.position : Vector3.zero;
        Camera cam = Camera.main;

        Vector3 forwardRef = cam != null ? cam.transform.forward : (playerTransform != null ? playerTransform.forward : Vector3.forward);
        forwardRef.y = 0f;
        if (forwardRef.sqrMagnitude < 0.001f) forwardRef = Vector3.forward;
        forwardRef.Normalize();

        if (IsPlayerOutOnWater())
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float yaw = Random.Range(-55f, 55f);
                float dist = Random.Range(9.5f, 13.5f);
                Vector3 candidate = origin + (Quaternion.Euler(0f, yaw, 0f) * forwardRef) * dist;
                candidate.x = Mathf.Clamp(candidate.x, -96f, 96f);
                candidate.z = Mathf.Clamp(candidate.z, BlackwaterWaterPhysics.ShorelineZ + 2.5f, 196f);

                if (Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(origin.x, origin.z)) < 7.5f) continue;

                float waveY = BlackwaterWaterPhysics.SampleWaveHeight(candidate);
                candidate.y = waveY - 1.25f;
                spawnedInWater = true;
                return candidate;
            }

            Vector3 frontWater = origin + forwardRef * 10.5f;
            frontWater.z = Mathf.Max(frontWater.z, BlackwaterWaterPhysics.ShorelineZ + 3.0f);
            frontWater.y = BlackwaterWaterPhysics.SampleWaveHeight(frontWater) - 1.25f;
            spawnedInWater = true;
            return frontWater;
        }

        for (int attempt = 0; attempt < 16; attempt++)
        {
            float yaw = Random.Range(-65f, 65f);
            float dist = Random.Range(9.5f, 14.5f);
            Vector3 candidate = origin + (Quaternion.Euler(0f, yaw, 0f) * forwardRef) * dist;
            if (IsPositionInsideCabinSpawnExclusion(candidate, 2.5f)) continue;

            if (TryResolveGroundedSpawnPoint(candidate, out Vector3 resolved, out bool inWater))
            {
                spawnedInWater = inWater;
                return resolved;
            }
        }

        Vector3 fallback = origin + forwardRef * 11f;
        fallback.y = 0.04f;
        if (fallback.z >= BlackwaterWaterPhysics.ShorelineZ)
        {
            fallback.y = BlackwaterWaterPhysics.SampleWaveHeight(fallback) - 1.25f;
            spawnedInWater = true;
        }
        return fallback;
    }

    private bool TryResolveGroundedSpawnPoint(Vector3 xzCandidate, out Vector3 resolvedPos, out bool inWater)
    {
        resolvedPos = xzCandidate;
        inWater = false;

        int waterLayer = LayerMask.NameToLayer("Water");
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(xzCandidate);

        // If past shoreline, check if there is solid pier/dock; otherwise treat as open water swim spawn
        Ray ray = new Ray(new Vector3(xzCandidate.x, 8.0f, xzCandidate.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 16.0f, groundMask, QueryTriggerInteraction.Ignore);
        if (hits != null && hits.Length > 0)
        {
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null) continue;
                if (waterLayer >= 0 && hit.collider.gameObject.layer == waterLayer) continue;
                if (hit.collider.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (hit.collider.GetComponentInParent<BasicBehaviour>() != null) continue;
                if (hit.collider.GetComponentInParent<BoatController>() != null) continue;
                if (hit.collider.GetComponentInParent<ShadowEnemy>() != null) continue;
                if (hit.normal.y < 0.55f) continue;
                // Skip roofs/tree canopies high above normal harbor ground
                if (hit.point.y > 3.2f) continue;

                if (hit.point.y > waveY + 0.05f)
                {
                    Vector3 candidatePos = hit.point + Vector3.up * 0.04f;
                    // Reject spawn points inside tree trunks, building walls, fences, or rocks so enemies never spawn stuck!
                    if (!HasClearEnemySpawnSpace(candidatePos, hit.collider)) continue;

                    resolvedPos = candidatePos;
                    inWater = false;
                    return true;
                }
            }
        }

        if (xzCandidate.z >= BlackwaterWaterPhysics.ShorelineZ - 0.25f)
        {
            resolvedPos = new Vector3(xzCandidate.x, waveY - 1.25f, xzCandidate.z);
            inWater = true;
            return true;
        }

        return false;
    }

    private bool HasClearEnemySpawnSpace(Vector3 footPos, Collider groundCollider)
    {
        int waterLayer = LayerMask.NameToLayer("Water");
        Vector3 p1 = footPos + Vector3.up * 0.58f;
        Vector3 p2 = footPos + Vector3.up * 1.85f;
        Collider[] overlaps = Physics.OverlapCapsule(p1, p2, 0.72f, ~0, QueryTriggerInteraction.Ignore);
        if (overlaps == null || overlaps.Length == 0) return true;

        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider c = overlaps[i];
            if (c == null || c == groundCollider) continue;
            if (waterLayer >= 0 && c.gameObject.layer == waterLayer) continue;
            if (c.gameObject.name.IndexOf("Plane", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (c.gameObject.name.IndexOf("GroundCollider", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (c.GetComponentInParent<BasicBehaviour>() != null) continue;
            return false;
        }
        return true;
    }

    private GameObject CreatePlaceholderShadowEnemy(Vector3 position)
    {
        GameObject root = new GameObject("ShadowEnemy_Placeholder");
        root.transform.position = position;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 1f, 0f);
        body.transform.localScale = new Vector3(0.75f, 1f, 0.75f);
        Renderer bodyRend = body.GetComponent<Renderer>();
        if (bodyRend != null) bodyRend.material.color = new Color(0.06f, 0.06f, 0.08f);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.tag = "Untagged";
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 2.05f, 0f);
        head.transform.localScale = Vector3.one * 0.45f;
        Renderer headRend = head.GetComponent<Renderer>();
        if (headRend != null) headRend.material.color = new Color(0.04f, 0.04f, 0.05f);

        // Glowing eyes for silhouette readability in fog
        CreateEye(head.transform, new Vector3(-0.18f, 0.08f, 0.42f));
        CreateEye(head.transform, new Vector3(0.18f, 0.08f, 0.42f));

        root.AddComponent<ShadowEnemy>();
        return root;
    }

    private void CreateEye(Transform parent, Vector3 localPos)
    {
        GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        eye.name = "Eye";
        Destroy(eye.GetComponent<Collider>());
        eye.transform.SetParent(parent, false);
        eye.transform.localPosition = localPos;
        eye.transform.localScale = Vector3.one * 0.16f;
        Renderer r = eye.GetComponent<Renderer>();
        if (r != null)
        {
            r.material.color = Color.red;
            r.material.EnableKeyword("_EMISSION");
            r.material.SetColor("_EmissionColor", Color.red * 2.5f);
        }
    }
}
