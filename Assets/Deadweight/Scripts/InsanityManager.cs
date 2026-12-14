using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class InsanityManager : MonoBehaviour
{
    [Serializable]
    public class CatchEntry
    {
        public string speciesId;
        public string displayName;
        public string flavorText;
        public GameObject previewPrefab;
        public float minWeightKg = 1.0f;
        public float maxWeightKg = 4.0f;
        public FishRarity rarity = FishRarity.Common;
    }

    public enum DailyPhase
    {
        Morning_FreeRoam,
        TransitioningToSunset,
        Sunset_QuestActive,
        Night_TurnInRequired,
        Night_ReadyToSleep
    }

    public static InsanityManager Instance { get; private set; }

    [Header("Day & Sanity Progression")]
    public int currentDay = 1;
    public int totalDays = 5;
    public int minCatchesPerDay = 4;
    public int maxCatchesPerDay = 10;
    public int lastDayCatches = 10;
    [Tooltip("Number of days at the end of the run where sanity loss is active and catches turn into body parts.")]
    public int insanityActiveLastDays = 4;
    [Range(0f, 100f)] public float insanity = 0f;
    public float maxInsanity = 100f;
    public float insanityPerCatch = 25f;
    [Tooltip("Sanity loss threshold where catches begin turning into body parts.")]
    public float hallucinationThreshold = 50f;
    [Tooltip("HP regenerated each time the player sleeps for the night.")]
    public float sleepHpRestore = 20f;
    [Tooltip("Sanity % restored when sleeping to the next day (and minimum wake-up Sanity so you never start Day 4/5 soft-locked at 0%).")]
    public float sleepSanityRestore = 35f;
    public float minWakeUpSanity = 35f;

    [Header("Boss Encounter Settings")]
    public GameObject bossPrefab;
    public Transform bossSpawnPoint;

    [Header("Atmosphere Scaling (Fog & Darkness)")]
    public bool controlFogAndLighting = true;
    [Tooltip("Showcases the Hero Golden Sunset while on the Main Menu / Lobby screens.")]
    public bool showcaseSunsetInMenu = true;
    [Tooltip("Optional override: locks the Hero Golden Sunset atmosphere across all daily phases.")]
    public bool alwaysUseHeroSunset = false;
    public Light sunOrMoonLight;
    public float calmFogDensity = 0.008f;
    public float peakFogDensity = 0.065f;
    public Color calmFogColor = new Color(0.52f, 0.27f, 0.21f);
    public Color peakFogColor = new Color(0.06f, 0.015f, 0.022f);
    public Color calmAmbientColor = new Color(0.46f, 0.24f, 0.26f);
    public Color peakAmbientColor = new Color(0.06f, 0.02f, 0.028f);
    public Color peacefulDawnFogColor = new Color(0.70f, 0.66f, 0.62f);
    public Color peacefulDawnAmbient = new Color(0.50f, 0.60f, 0.74f);
    public float calmLightIntensity = 1.42f;
    public float peakLightIntensity = 0.18f;
    public float peacefulLightIntensity = 1.38f;
    public float atmosphereLerpSpeed = 1.85f;

    [Header("Audio Scaling (Optional)")]
    public AudioSource heartbeatSource;
    public AudioSource whispersSource;

    [Header("Enemy Integration")]
    public EnemySpawner enemySpawner;

    [Header("Catches: Normal Fish vs Hallucinated Body Parts")]
    public List<CatchEntry> normalCatches = new List<CatchEntry>
    {
        new CatchEntry { displayName = "Silver Lake Trout", flavorText = "An ordinary morning on the water. Quiet, just how you like it.", minWeightKg = 0.8f, maxWeightKg = 2.5f },
        new CatchEntry { displayName = "Freshwater Perch", flavorText = "A solid catch. Still, the empty cabin behind you feels too loud.", minWeightKg = 1.5f, maxWeightKg = 5.5f },
        new CatchEntry { displayName = "River Catfish", flavorText = "Its whiskers twitch. Something at the back of your mind stirs.", minWeightKg = 6.0f, maxWeightKg = 14.0f }
    };

    public List<CatchEntry> hallucinationCatches = new List<CatchEntry>
    {
        new CatchEntry { displayName = "Severed Hand", flavorText = "A gold wedding band glints on the finger... Why did you pull this up?", minWeightKg = 1.5f, maxWeightKg = 3.2f },
        new CatchEntry { displayName = "Still-Beating Heart", flavorText = "It pulses weakly on the hook, warm against the cold Blackwater mist.", minWeightKg = 1.2f, maxWeightKg = 2.8f },
        new CatchEntry { displayName = "Waterlogged Brain", flavorText = "Memories you tried to drown stare back in pale, throbbing folds.", minWeightKg = 1.8f, maxWeightKg = 3.6f },
        new CatchEntry { displayName = "Staring Eyeball", flavorText = "Its pupil twitches and locks onto yours. You couldn't save them in time.", minWeightKg = 0.8f, maxWeightKg = 2.2f }
    };

    private int totalCatches;
    private int catchesToday;
    private int targetCatchesToday;
    private int lastHallucinationIndex = -1;
    private bool quotaMetToday;
    private bool questTurnedInToday;
    private bool peakReached;
    private bool bossHooked;
    private bool bossDefeated;
    private bool peaceRestored;
    private float sanityAtBossDefeat = -1f;
    private bool isBedSequenceActive;
    private Coroutine bedSequenceCoroutine;
    private Coroutine sunsetTransitionCoroutine;
    private DailyPhase currentPhase = DailyPhase.Morning_FreeRoam;

    // 0 = Morning, 1 = Sunset, 2 = Night
    private float currentTimeOfDay = 0f;
    private float targetTimeOfDay = 0f;
    private Material runtimeSkyboxMaterial;
    private BlackwaterAtmosphereFX cachedAtmosphereFX;
    private BlackwaterAtmospherePresets.AtmosphereState activeAtmosphere;
    private bool hasInitializedAtmosphere;
    private float lastGiUpdateTime = -10f;
    private float lastGiTimeOfDay = -1f;

    // Optional cinematic override used by Boss transitions & Ending 1 cutscenes
    private bool hasCinematicAtmoOverride;
    private BlackwaterAtmospherePresets.AtmosphereState cinematicAtmoState;
    private float cinematicAtmoWeight;
    private float cinematicFilmGrain;
    private float cinematicWaveCalm;
    private static readonly int PropGlobalWaveCalm = Shader.PropertyToID("_BlackwaterWaveCalm");
    private static readonly int PropGlobalBloodPool = Shader.PropertyToID("_BlackwaterBloodPool");

    public bool IsBedSequenceActive => isBedSequenceActive;
    public DailyPhase CurrentPhase => currentPhase;
    public bool IsQuestActive => currentPhase == DailyPhase.Sunset_QuestActive;
    public bool IsQuestTurnedInToday => questTurnedInToday;
    public bool CanTurnInQuest => currentPhase == DailyPhase.Night_TurnInRequired
                                  || (currentPhase == DailyPhase.Sunset_QuestActive && quotaMetToday && !IsLastDay);
    public bool IsReadyToSleep => currentPhase == DailyPhase.Night_ReadyToSleep && !IsLastDay;
    public bool IsTutorialEnabled => currentDay <= 3;

    public int InsanityStartDay => Mathf.Max(2, totalDays - Mathf.Max(1, insanityActiveLastDays) + 1);
    public bool IsLastDay => currentDay >= totalDays;
    public bool IsQuotaMetToday => quotaMetToday;
    public bool IsInsanityVisible => !peaceRestored && currentDay >= InsanityStartDay;
    public bool HasSanityLoss => !peaceRestored && insanity > 0.5f;
    public bool IsHallucinating => !peaceRestored && currentDay >= 2 && (currentDay >= 3 || insanity >= 20f);
    public int CatchesToday => catchesToday;
    public int TargetCatchesToday => targetCatchesToday;
    public float NormalizedInsanity => maxInsanity > 0f ? Mathf.Clamp01(insanity / maxInsanity) : 0f;
    public float SanityPercent => Mathf.Clamp(maxInsanity - insanity, 0f, maxInsanity);
    public float NormalizedSanity => maxInsanity > 0f ? Mathf.Clamp01(SanityPercent / maxInsanity) : 1f;
    public bool IsPeakInsanity => peakReached || insanity >= maxInsanity;
    public bool IsPeaceRestored => peaceRestored;
    public bool IsBossCatchReady => IsLastDay && currentPhase == DailyPhase.Sunset_QuestActive && catchesToday >= targetCatchesToday && !bossHooked && !bossDefeated && SanityPercent > 0f;
    public bool IsBossActive => bossHooked && !bossDefeated;
    public bool IsBossDefeated => bossDefeated;
    /// <summary>Exact Sanity % snapshotted at the moment the Day 5 Boss was defeated (before Ending 1 clears fog/insanity).</summary>
    public float FinalEndingSanityPercent => sanityAtBossDefeat >= 0f ? sanityAtBossDefeat : SanityPercent;
    public int TotalCatches => totalCatches;
    public int LastShiftBaseWage { get; private set; }
    public int LastShiftBonus { get; private set; }

    public event Action<float> OnInsanityChanged;
    public event Action OnPeakInsanityReached;
    public event Action OnTruthRevealed;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        totalDays = 5;
        EnforceAccurateBodyPartLabels();
    }

    /// <summary>
    /// Overrides stale scene-serialized hallucination catch lists (such as old "Human Jawbone",
    /// "Torn Raincoat &amp; Ribs", or "Waterlogged Skull" labels) so every body part label matches
    /// one of the 4 real 3D body part prefabs 1:1 (Severed Hand, Heart, Brain, Eyeball).
    /// </summary>
    private void EnforceAccurateBodyPartLabels()
    {
        hallucinationCatches = new List<CatchEntry>
        {
            new CatchEntry
            {
                displayName = "Severed Hand",
                flavorText = "A gold wedding band glints on the finger... Why did you pull this up?",
                minWeightKg = 1.5f,
                maxWeightKg = 3.2f,
                rarity = FishRarity.Anomaly
            },
            new CatchEntry
            {
                displayName = "Still-Beating Heart",
                flavorText = "It pulses weakly on the hook, warm against the cold Blackwater mist.",
                minWeightKg = 1.2f,
                maxWeightKg = 2.8f,
                rarity = FishRarity.Anomaly
            },
            new CatchEntry
            {
                displayName = "Waterlogged Brain",
                flavorText = "Memories you tried to drown stare back in pale, throbbing folds.",
                minWeightKg = 1.8f,
                maxWeightKg = 3.6f,
                rarity = FishRarity.Anomaly
            },
            new CatchEntry
            {
                displayName = "Staring Eyeball",
                flavorText = "Its pupil twitches and locks onto yours. You couldn't save them in time.",
                minWeightKg = 0.8f,
                maxWeightKg = 2.2f,
                rarity = FishRarity.Anomaly
            }
        };
    }

    private CatchEntry PickNonRepeatingHallucinationCatch()
    {
        if (hallucinationCatches == null || hallucinationCatches.Count == 0)
        {
            EnforceAccurateBodyPartLabels();
        }

        int count = hallucinationCatches.Count;
        int idx = UnityEngine.Random.Range(0, count);
        if (count > 1 && idx == lastHallucinationIndex)
        {
            idx = (idx + UnityEngine.Random.Range(1, count)) % count;
        }
        lastHallucinationIndex = idx;

        CatchEntry picked = hallucinationCatches[idx];
        picked.rarity = FishRarity.Anomaly;
        return picked;
    }

    void Start()
    {
        if (enemySpawner == null) enemySpawner = FindAnyObjectByType<EnemySpawner>();
        EnsureDirectionalLightAndSkybox();
        if (controlFogAndLighting)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
        }

        currentPhase = DailyPhase.Morning_FreeRoam;
        currentTimeOfDay = 0f;
        targetTimeOfDay = 0f;
        RollTargetCatchesForCurrentDay();
        ApplyAtmosphereImmediate();
        SyncBlackwaterLoopDayAndSanity();
        UpdateUI();

        // Only wake up in bed on Start if there is no Menu/Lobby controller (direct gameplay scene)
        if (FindAnyObjectByType<DeadweightMenuLobby>() == null &&
            (GameFlowManager.Instance == null || GameFlowManager.Instance.IsGameplayActive))
        {
            TriggerWakeUpForDay(currentDay);
        }
    }

    private void EnsureDirectionalLightAndSkybox()
    {
        if (sunOrMoonLight == null || sunOrMoonLight.type != LightType.Directional)
        {
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (light != null && light.type == LightType.Directional)
                {
                    sunOrMoonLight = light;
                    break;
                }
            }
        }

        if (sunOrMoonLight != null)
        {
            RenderSettings.sun = sunOrMoonLight;
        }

        if (runtimeSkyboxMaterial == null || runtimeSkyboxMaterial.shader == null ||
            runtimeSkyboxMaterial.shader.name != BlackwaterAtmospherePresets.SkyboxShaderName)
        {
            Material createdSky = BlackwaterAtmospherePresets.CreateOrLoadRuntimeSkyboxMaterial();
            if (createdSky != null)
            {
                runtimeSkyboxMaterial = createdSky;
                RenderSettings.skybox = runtimeSkyboxMaterial;
            }
        }
        else if (RenderSettings.skybox != runtimeSkyboxMaterial)
        {
            RenderSettings.skybox = runtimeSkyboxMaterial;
        }

        if (cachedAtmosphereFX == null)
        {
            cachedAtmosphereFX = BlackwaterAtmosphereFX.EnsureOnMainCamera();
        }
    }

    void Update()
    {
        if (controlFogAndLighting)
        {
            if (currentPhase != DailyPhase.TransitioningToSunset)
            {
                currentTimeOfDay = Mathf.MoveTowards(currentTimeOfDay, targetTimeOfDay, Time.deltaTime * 0.65f);
            }
            float atmoStep = hasCinematicAtmoOverride
                ? Mathf.Max(Time.unscaledDeltaTime * 5.0f, Time.deltaTime * atmosphereLerpSpeed)
                : Time.deltaTime * atmosphereLerpSpeed;
            ApplyAtmosphereBlended(atmoStep);
        }

        if (heartbeatSource != null)
        {
            heartbeatSource.volume = peaceRestored ? 0f : Mathf.Clamp01((NormalizedInsanity - 0.2f) * 1.1f);
        }

        if (whispersSource != null)
        {
            whispersSource.volume = peaceRestored ? 0f : Mathf.Clamp01((NormalizedInsanity - 0.45f) * 1.4f);
        }
    }

    public void RollNextCatch(out CatchEntry entry, out float weightKg)
    {
        bool isDeepWater = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool isHallucination = IsHallucinating && (currentDay >= 3 || UnityEngine.Random.value < 0.35f);
        RollNextCatch(isDeepWater, isHallucination, out entry, out weightKg);
    }

    public void RollNextCatch(bool isDeepWater, bool allowHallucination, out CatchEntry entry, out float weightKg)
    {
        bool isHallucination = allowHallucination && currentPhase == DailyPhase.Sunset_QuestActive && IsHallucinating
                               && (currentDay >= 3 ? UnityEngine.Random.value < 0.32f : UnityEngine.Random.value < 0.22f);
        if (isHallucination && hallucinationCatches != null && hallucinationCatches.Count > 0)
        {
            entry = PickNonRepeatingHallucinationCatch();
            float minW = Mathf.Max(0.5f, entry.minWeightKg);
            float maxW = Mathf.Max(minW, entry.maxWeightKg);
            weightKg = Mathf.Round(UnityEngine.Random.Range(minW, maxW) * 10f) * 0.1f;
            return;
        }

        DeepLureFishCatalog.FishSpeciesDef rolled = DeepLureFishCatalog.RollRandomFish(isDeepWater, currentDay, out weightKg);
        entry = CreateEntryFromSpecies(rolled);
    }

    public static CatchEntry CreateEntryFromSpecies(DeepLureFishCatalog.FishSpeciesDef def)
    {
        if (def == null)
        {
            return new CatchEntry
            {
                speciesId = "Bass",
                displayName = "Bass",
                flavorText = "A sturdy harbor bass.",
                minWeightKg = 1.2f,
                maxWeightKg = 5.5f,
                rarity = FishRarity.Common
            };
        }

        return new CatchEntry
        {
            speciesId = def.id,
            displayName = def.displayName,
            flavorText = def.flavorText,
            minWeightKg = def.minWeightKg,
            maxWeightKg = def.maxWeightKg,
            rarity = def.rarity
        };
    }

    public void RegisterCatch(Vector3 catchWorldPosition)
    {
        RollNextCatch(out CatchEntry rolled, out float rolledWeight);
        RegisterCatch(catchWorldPosition, rolled, rolledWeight);
    }

    public void RegisterCatch(
        Vector3 catchWorldPosition,
        CatchEntry preRolledEntry,
        float weightKg,
        Transform characterTransform = null,
        bool showPreview = true)
    {
        int catchDay = currentDay;
        bool isQuestCatch = currentPhase == DailyPhase.Sunset_QuestActive;
        bool wasHallucination = preRolledEntry != null
            ? preRolledEntry.rarity == FishRarity.Anomaly
            : (isQuestCatch && IsHallucinating && (currentDay >= 3 ? UnityEngine.Random.value < 0.32f : UnityEngine.Random.value < 0.22f));

        totalCatches++;
        bool countTowardQuota = isQuestCatch || (currentPhase == DailyPhase.Night_TurnInRequired && !quotaMetToday);
        if (countTowardQuota)
        {
            // Count BOTH regular fish AND Body Parts (hallucination anomalies) toward the daily fish quota!
            catchesToday++;

            // Evaluate daily quota completion BEFORE applying sanity drain so a Body Part catch
            // that completes the quota always unlocks turn-in / Day 5 boss reliably.
            if (catchesToday >= Mathf.Max(1, targetCatchesToday))
            {
                if (!IsLastDay && !quotaMetToday)
                {
                    quotaMetToday = true;
                    currentPhase = DailyPhase.Night_TurnInRequired;
                    targetTimeOfDay = 2f; // Dusk deepens to Night
                    DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.ObjectiveChime, 0.95f);
                    DeadweightHUD.Instance?.ShowNotification($"Day {currentDay} quota complete ({catchesToday}/{targetCatchesToday})! Return to Foreman Vance by the pier to collect your shift pay.", 4.5f);
                }
                else if (IsLastDay && !bossHooked && !bossDefeated && SanityPercent > 0f)
                {
                    // Day 5 quota complete: calm before the storm — keep the player's REAL Sanity intact
                    if (enemySpawner != null) enemySpawner.ClearAllEnemies();
                    DeadweightHUD.Instance?.SetObjective("THE DEEP BITE: The water falls dead silent... Cast your line into the black water!");
                    DeadweightHUD.Instance?.ShowNotification("The shadows vanish... Something massive is stirring beneath the water. Cast your line!", 4.5f);
                }
            }

            if (currentDay >= 2 && !peaceRestored)
            {
                float sanityDrain = wasHallucination
                    ? (currentDay >= 4 ? 18f : 14f)
                    : (currentDay >= 4 ? 8f : 5f);

                // Boat Spotlight protects your mind on the open water (-15% drain at Lv.1, -30% at Lv.2)
                if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard
                    && BlackwaterLoopManager.Instance != null && BlackwaterLoopManager.Instance.boatSpotlightLevel > 0)
                {
                    float lightProtect = BlackwaterLoopManager.Instance.boatSpotlightLevel >= 2 ? 0.70f : 0.85f;
                    sanityDrain *= lightProtect;
                }

                AddInsanity(sanityDrain);
            }
        }
        else if (currentPhase == DailyPhase.Morning_FreeRoam)
        {
            DeadweightHUD.Instance?.ShowNotification("Caught during Morning Free Roam! Talk to Foreman Vance by the pier to start today's quota.", 3.4f);
        }

        CatchEntry picked = preRolledEntry ?? PickCatch(wasHallucination);

        if (picked != null)
        {
            DeepLureFishCatalog.FishSpeciesDef spec = wasHallucination
                ? null
                : DeepLureFishCatalog.FindSpecies(!string.IsNullOrEmpty(picked.speciesId) ? picked.speciesId : picked.displayName);
            FishRarity rarity = wasHallucination
                ? FishRarity.Anomaly
                : (spec != null ? spec.rarity : picked.rarity);
            int sellVal = DeepLureFishCatalog.CalculateSellValue(spec, weightKg, wasHallucination);

            FishItemData fishData = ScriptableObject.CreateInstance<FishItemData>();
            fishData.itemName = picked.displayName;
            fishData.fishName = picked.displayName;
            fishData.itemType = ItemType.Fish;
            fishData.flavorText = picked.flavorText;
            fishData.weightKg = weightKg;
            fishData.rarity = rarity;
            fishData.isHallucination = wasHallucination;
            fishData.sellValue = sellVal;
            fishData.caughtOnDay = catchDay;

            DeadweightInventory.Instance?.AddCatch(
                picked.displayName, picked.flavorText, weightKg, wasHallucination, catchDay, fishData, rarity, sellVal);

            string richName = DeepLureFishCatalog.FormatFishRichLabel(picked.displayName, rarity);
            float lenMeters = DeepLureFishCatalog.ComputeTargetLengthMeters(spec, weightKg);
            string sizeStr = wasHallucination ? $"{weightKg:0.0} kg" : $"{weightKg:0.0} kg  •  {lenMeters:0.00} m";
            if (wasHallucination)
            {
                string quotaTag = countTowardQuota ? $"  •  Quota {catchesToday}/{targetCatchesToday}" : "";
                DeadweightHUD.Instance?.ShowNotification(
                    $"<color=#FF4444><b>DAY {catchDay} — BODY PART RECOVERED: {picked.displayName}  ({sizeStr})  —  ${sellVal}{quotaTag}</b>\n<i>{picked.flavorText}</i></color>",
                    4.8f);
            }
            else
            {
                string header = rarity == FishRarity.Mythic
                    ? $"<b><color=#FFB830>* LEGENDARY CATCH — DAY {catchDay} *</color></b>\n"
                    : $"DAY {catchDay} — Stored in Fish Cooler: ";
                float notifDuration = rarity == FishRarity.Mythic ? 5.5f : (rarity == FishRarity.Rare ? 4.6f : 3.8f);
                DeadweightHUD.Instance?.ShowNotification(
                    $"{header}{richName}  ({sizeStr})  —  <color=#8BE0A2>${sellVal}</color>\n<i>{picked.flavorText}</i>",
                    notifDuration);
            }

            if (showPreview)
            {
                GameObject preview = CreateCatchPreview(
                    picked,
                    catchWorldPosition,
                    wasHallucination,
                    weightKg,
                    characterTransform,
                    null,
                    1f);
                if (preview != null) Destroy(preview, rarity == FishRarity.Mythic ? 3.0f : 1.8f);
            }
        }

        UpdateUI();

        if (isQuestCatch && enemySpawner != null && !IsBossCatchReady)
        {
            enemySpawner.OnCatchTriggered(insanity);
        }
    }

    public void BeginDailyQuestWithSunsetTransition()
    {
        if (currentPhase != DailyPhase.Morning_FreeRoam || sunsetTransitionCoroutine != null) return;
        sunsetTransitionCoroutine = StartCoroutine(MorningToSunsetTransitionRoutine());
    }

    public void NotifyZeroSanityFallback()
    {
        if (IsLastDay)
        {
            BlackwaterLoopManager.Instance?.TriggerEnding3_OneOfTheDeep();
            return;
        }
        if (currentPhase == DailyPhase.Sunset_QuestActive)
        {
            quotaMetToday = true;
            currentPhase = DailyPhase.Night_TurnInRequired;
            targetTimeOfDay = 2f;
            UpdateUI();
        }
    }

    public int TurnInDailyQuest()
    {
        if (!CanTurnInQuest) return 0;

        questTurnedInToday = true;
        currentPhase = DailyPhase.Night_ReadyToSleep;
        targetTimeOfDay = 2f;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.QuotaCompleteFanfare, 0.96f, 0.01f, 0.02f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CashRegisterChime, 0.85f, 0.02f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CoinClink, 0.82f, 0.04f, 0.04f);

        // Rebalanced Shift Payup: genuinely rewarding wage that beats raw common-fish selling!
        // Day 1: $160 + $50 quota bonus = $210 | Day 2: $240 + $70 = $310
        // Day 3: $330 + $90 = $420             | Day 4: $420 + $120 = $540
        int baseWage = currentDay switch
        {
            1 => 160,
            2 => 240,
            3 => 330,
            4 => 420,
            _ => 520
        };
        bool finishedFullQuota = catchesToday >= Mathf.Max(1, targetCatchesToday);
        int quotaBonus = finishedFullQuota
            ? currentDay switch
            {
                1 => 50,
                2 => 70,
                3 => 90,
                4 => 120,
                _ => 150
            }
            : 0;

        // If forced back early by 0% sanity without completing quota, grant 65% hazard pay
        if (!finishedFullQuota)
        {
            baseWage = Mathf.RoundToInt(baseWage * 0.65f);
        }

        LastShiftBaseWage = baseWage;
        LastShiftBonus = quotaBonus;
        int dailyWage = baseWage + quotaBonus;

        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.money += dailyWage;
            DeadweightHUD.Instance?.UpdateBagSummary(DeadweightInventory.Instance.CaughtItems.Count, DeadweightInventory.Instance.money);
        }

        if (enemySpawner != null)
        {
            enemySpawner.ClearAllEnemies();
        }

        if (BlackwaterLoopManager.Instance != null)
        {
            BlackwaterLoopManager.Instance.StopActiveVoyage();
            BlackwaterLoopManager.Instance.currentPhase = BlackwaterLoopManager.DayPhase.Phase3_Harbor;
        }

        UpdateUI();
        DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
        return dailyWage;
    }

    private IEnumerator MorningToSunsetTransitionRoutine()
    {
        currentPhase = DailyPhase.TransitioningToSunset;
        BlackwaterInputGuard.IsCameraTransitionActive = true;

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        SetPlayerMovementLockedForBed(player, locked: true);

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        if (orbitCam != null) orbitCam.enabled = false;

        Vector3 savedPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 savedEuler = savedRot.eulerAngles;
        float savedPitch = savedEuler.x > 180f ? savedEuler.x - 360f : savedEuler.x;
        float savedYaw = savedEuler.y;

        // 1. Pan camera smoothly out toward the sea horizon (+Z) with zero camera roll (level horizon, no tower tilt)
        float panUpDuration = 1.05f;
        const float skyStartPitch = -10.5f;
        const float skyEndPitch = -3.5f;
        Vector3 skyPos = savedPos + Vector3.up * 0.45f;

        float t = 0f;
        while (t < panUpDuration)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / panUpDuration));
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(savedPos, skyPos, s);
                float pitch = Mathf.Lerp(savedPitch, skyStartPitch, s);
                float yaw = Mathf.LerpAngle(savedYaw, 0f, s);
                cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            yield return null;
        }

        DeadweightHUD.Instance?.ShowTimeTransitionBanner($"DAY {currentDay}  —  SUNSET", 2.5f);

        // 2. Sweep sun down onto the sea horizon (+Z) while keeping horizon strictly level
        float sweepDuration = 2.3f;
        t = 0f;
        while (t < sweepDuration)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / sweepDuration));
            currentTimeOfDay = s;
            targetTimeOfDay = 1f;
            ApplyAtmosphereImmediate(updateGI: false);
            if (cam != null)
            {
                float pitch = Mathf.Lerp(skyStartPitch, skyEndPitch, s);
                cam.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            }
            yield return null;
        }

        currentTimeOfDay = 1f;
        targetTimeOfDay = 1f;
        ApplyAtmosphereImmediate(updateGI: true);
        yield return new WaitForSecondsRealtime(0.35f);

        // 3. Pan camera smoothly back down to player's gameplay view with zero roll
        float panDownDuration = 0.9f;
        t = 0f;
        while (t < panDownDuration)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / panDownDuration));
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(skyPos, savedPos, s);
                float pitch = Mathf.Lerp(skyEndPitch, savedPitch, s);
                float yaw = Mathf.LerpAngle(0f, savedYaw, s);
                cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            yield return null;
        }

        if (cam != null)
        {
            cam.transform.SetPositionAndRotation(savedPos, savedRot);
        }

        if (orbitCam != null)
        {
            orbitCam.SetAngles(savedEuler.y, -savedPitch);
            orbitCam.enabled = orbitWasEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
        }

        SetPlayerMovementLockedForBed(player, locked: false);
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        currentPhase = DailyPhase.Sunset_QuestActive;
        if (BlackwaterLoopManager.Instance != null)
        {
            BlackwaterLoopManager.Instance.currentDay = currentDay;
            BlackwaterLoopManager.Instance.currentPhase = BlackwaterLoopManager.DayPhase.Phase1_Fishing;
        }
        BoatController.ActiveBoat?.ResetDailyObjectiveState();

        UpdateUI();
        if (enemySpawner != null)
        {
            enemySpawner.OnQuestShiftStarted(currentDay);
        }

        sunsetTransitionCoroutine = null;
        DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
    }

    public void SleepToNextDay()
    {
        if (!IsReadyToSleep || currentDay >= totalDays || isBedSequenceActive) return;
        quotaMetToday = false;
        questTurnedInToday = false;
        catchesToday = 0;
        currentDay++;
        currentPhase = DailyPhase.Morning_FreeRoam;

        // Clear zero-sanity peak lock and restore resting Sanity overnight so the player NEVER wakes up
        // on Day 4 or Day 5 soft-locked at 0% Sanity or stuck with stale "Night Ambush" state!
        peakReached = false;
        float targetSanity = Mathf.Clamp(Mathf.Max(SanityPercent + sleepSanityRestore, minWakeUpSanity), 0f, maxInsanity);
        insanity = Mathf.Clamp(maxInsanity - targetSanity, 0f, maxInsanity);

        RollTargetCatchesForCurrentDay();
        BlackwaterLoopManager.Instance?.ResetDailyFlags();
        SyncBlackwaterLoopDayAndSanity();
        UpdateUI();

        if (bedSequenceCoroutine != null) StopCoroutine(bedSequenceCoroutine);
        bedSequenceCoroutine = StartCoroutine(SleepThenWakeRoutine(currentDay));
    }

    public void TriggerWakeUpForDay(int day)
    {
        if (bedSequenceCoroutine != null) StopCoroutine(bedSequenceCoroutine);
        bedSequenceCoroutine = StartCoroutine(WakeUpRoutine(day));
    }

    /// <summary>Developer preview helper: plays full Lying_Down_To_Bed -> Stand_Up sequence regardless of quota.</summary>
    public void PreviewSleepAndWakeSequence()
    {
        if (bedSequenceCoroutine != null) StopCoroutine(bedSequenceCoroutine);
        bedSequenceCoroutine = StartCoroutine(SleepThenWakeRoutine(currentDay));
    }

    private IEnumerator SleepThenWakeRoutine(int nextDay)
    {
        isBedSequenceActive = true;
        // Set down carried Fish Cooler onto the cabin table before climbing into bed!
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.PlaceOnDefaultTable();
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null) PlayerCarryPickupAnimator.GetOrAdd(player.transform)?.SetCarrying(false);
        Animator anim = player != null ? player.GetComponentInChildren<Animator>() : null;
        SetPlayerMovementLockedForBed(player, locked: true);

        ComputeBedAnchor(out Vector3 bedCenterPos, out Vector3 bedEdgePos, out Vector3 openOutDir, out float floorY, out float mattressTopY);
        Vector3 seatEdgePos = ComputeSeatedBedEdgePosition(bedEdgePos, openOutDir, floorY, mattressTopY);
        ApplyPlayerTransformForBed(player, seatEdgePos, openOutDir);

        bool hasBedSpeed = HasAnimatorParam(anim, "BedAnimSpeed");
        if (anim != null)
        {
            if (hasBedSpeed) anim.SetFloat("BedAnimSpeed", 1f);
            if (HasAnimatorParam(anim, "WakeUp")) anim.ResetTrigger("WakeUp");
            if (HasAnimatorParam(anim, "LieDown")) anim.ResetTrigger("LieDown");
            anim.CrossFadeInFixedTime("LyingDown", 0.16f, 0, 0f);
        }

        DeadweightHUD.Instance?.ShowNotification("Drifting off to sleep...", 2.2f);

        // Slide smoothly back onto the center of the mattress as Lying_Down_To_Bed (172 frames ~5.7s) reclines
        Vector3 lyingPos = ComputeLyingBedPosition(player, anim, bedCenterPos, openOutDir, floorY, mattressTopY);

        float elapsed = 0f;
        const float maxLieDuration = 5.4f;
        bool recalibratedLyingY = false;
        while (elapsed < maxLieDuration)
        {
            elapsed += Time.deltaTime;
            float normT = GetCurrentClipNormalizedTime(anim, "LyingDown", elapsed / maxLieDuration);
            if (!recalibratedLyingY && normT >= 0.70f)
            {
                recalibratedLyingY = true;
                lyingPos = ComputeLyingBedPosition(player, anim, bedCenterPos, openOutDir, floorY, mattressTopY);
            }
            float slideT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.85f, normT));
            ApplyPlayerTransformForBed(player, Vector3.Lerp(seatEdgePos, lyingPos, slideT), openOutDir);

            if (elapsed > 1.2f && normT >= 0.95f) break;
            yield return null;
        }

        ApplyPlayerTransformForBed(player, lyingPos, openOutDir);
        if (anim != null && hasBedSpeed) anim.SetFloat("BedAnimSpeed", 0f);

        // Fade to black while sleeping, restore +20 HP, and reset lighting to crisp Morning
        if (DeadweightHUD.Instance != null)
        {
            yield return DeadweightHUD.Instance.FadeSleepOverlay(0f, 1f, 0.75f, $"Sleeping until Day {nextDay}...\n+{Mathf.RoundToInt(sleepHpRestore)} HP Restored");
        }
        else
        {
            yield return new WaitForSeconds(0.45f);
        }

        // Regenerate +20 HP per day when sleeping
        PlayerHealth hp = player != null ? player.GetComponent<PlayerHealth>() : null;
        if (hp != null)
        {
            hp.Heal(sleepHpRestore);
        }

        // Reset time of day to Morning Free Roam and clear leftover night enemies
        currentTimeOfDay = 0f;
        targetTimeOfDay = 0f;
        ApplyAtmosphereImmediate();
        if (enemySpawner != null) enemySpawner.ClearAllEnemies();
        BoatController.ActiveBoat?.ResetDailyObjectiveState();
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.PlaceOnDefaultTable();

        // Save Day 3 Checkpoint automatically when reaching Day 3
        if (nextDay == 3)
        {
            DeadweightCheckpoint.SaveDay3Checkpoint();
        }

        ApplyTutorialStateForDay();
        UpdateUI();

        yield return new WaitForSeconds(0.55f);

        if (DeadweightHUD.Instance != null)
        {
            yield return DeadweightHUD.Instance.FadeSleepOverlay(1f, 0f, 0.75f, "");
        }

        if (nextDay == 3)
        {
            DeadweightHUD.Instance?.ShowNotification("Day 3 Checkpoint Saved! Speak to Rusty Pete for your rifle, Barnaby for Sanity Pills, and Sister Mara for the Boat Spotlight.", 8.5f);
        }
        else
        {
            DeadweightHUD.Instance?.ShowNotification($"Day {nextDay} Morning — Restored +{Mathf.RoundToInt(sleepHpRestore)} HP. Explore the harbor or speak to Foreman Vance.", 4.0f);
        }

        yield return WakeUpBodyRoutine(nextDay, player, anim);
        bedSequenceCoroutine = null;
    }

    private IEnumerator WakeUpRoutine(int day)
    {
        isBedSequenceActive = true;
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        Animator anim = player != null ? player.GetComponentInChildren<Animator>() : null;
        SetPlayerMovementLockedForBed(player, locked: true);
        yield return WakeUpBodyRoutine(day, player, anim);
        bedSequenceCoroutine = null;
    }

    private IEnumerator WakeUpBodyRoutine(int day, BasicBehaviour player, Animator anim)
    {
        ComputeBedAnchor(out Vector3 bedCenterPos, out Vector3 bedEdgePos, out Vector3 openOutDir, out float floorY, out float mattressTopY);
        Vector3 seatEdgePos = ComputeSeatedBedEdgePosition(bedEdgePos, openOutDir, floorY, mattressTopY);
        Vector3 stoodPos = new Vector3(bedEdgePos.x + openOutDir.x * 0.44f, floorY, bedEdgePos.z + openOutDir.z * 0.44f);

        bool hasBedSpeed = HasAnimatorParam(anim, "BedAnimSpeed");

        // Place player laying flat on the bed mattress first
        Vector3 lyingPos = new Vector3(bedCenterPos.x - openOutDir.x * 0.04f, floorY, bedCenterPos.z - openOutDir.z * 0.04f);
        ApplyPlayerTransformForBed(player, lyingPos, openOutDir);

        if (anim != null)
        {
            if (HasAnimatorParam(anim, "WakeUp")) anim.ResetTrigger("WakeUp");
            if (HasAnimatorParam(anim, "LieDown")) anim.ResetTrigger("LieDown");
            if (hasBedSpeed) anim.SetFloat("BedAnimSpeed", 0f);
            anim.Play("LyingDown", 0, 0.98f);
            anim.Update(0f);
        }

        // Calibrate lying height from the evaluated humanoid Hips bone so the player's back rests squarely on the mattress
        lyingPos = ComputeLyingBedPosition(player, anim, bedCenterPos, openOutDir, floorY, mattressTopY);
        ApplyPlayerTransformForBed(player, lyingPos, openOutDir);

        // Point the normal gameplay camera out into the bedroom (never into the headboard wall)
        if (!BlackwaterInputGuard.IsDevFreeCamActive && Camera.main != null)
        {
            ThirdPersonOrbitCamBasic orbitCam = Camera.main.GetComponent<ThirdPersonOrbitCamBasic>();
            if (orbitCam != null && orbitCam.enabled)
            {
                float wakeYaw = Quaternion.LookRotation(openOutDir, Vector3.up).eulerAngles.y;
                orbitCam.SetAngles(wakeYaw, -12f);
            }
        }

        DeadweightHUD.Instance?.ShowDayBanner(day);

        // 1. Hold lying down on the bed briefly so the wake-up clearly begins laying down
        float holdElapsed = 0f;
        const float holdLayDuration = 0.65f;
        while (holdElapsed < holdLayDuration)
        {
            holdElapsed += Time.deltaTime;
            ApplyPlayerTransformForBed(player, lyingPos, openOutDir);
            if (anim != null && !hasBedSpeed)
            {
                anim.Play("LyingDown", 0, 0.98f);
            }
            yield return null;
        }

        // 2. Sit up from lying flat on the mattress to sitting on the mattress edge (Lying_Down_To_Bed reversed 0.98 -> 0.0)
        float sitElapsed = 0f;
        const float sitUpDuration = 3.1f;
        float manualNorm = 0.98f;
        if (anim != null && hasBedSpeed)
        {
            anim.SetFloat("BedAnimSpeed", -1.75f);
        }

        while (sitElapsed < sitUpDuration + 0.6f)
        {
            sitElapsed += Time.deltaTime;
            float normT;
            if (anim != null && hasBedSpeed)
            {
                normT = GetCurrentClipNormalizedTime(anim, "LyingDown", Mathf.Clamp01(0.98f - sitElapsed / sitUpDuration));
            }
            else
            {
                manualNorm = Mathf.MoveTowards(manualNorm, 0f, Time.deltaTime / sitUpDuration);
                if (anim != null) anim.Play("LyingDown", 0, manualNorm);
                normT = manualNorm;
            }

            float slideT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 0.08f, normT));
            ApplyPlayerTransformForBed(player, Vector3.Lerp(lyingPos, seatEdgePos, slideT), openOutDir);

            if (sitElapsed > 0.35f && normT <= 0.03f) break;
            yield return null;
        }

        ApplyPlayerTransformForBed(player, seatEdgePos, openOutDir);

        // 3. Stand up from sitting on the mattress edge onto the bedroom floor (Stand_Up 0.0 -> 1.0)
        if (anim != null)
        {
            if (hasBedSpeed) anim.SetFloat("BedAnimSpeed", 1f);
            if (HasAnimatorParam(anim, "LieDown")) anim.ResetTrigger("LieDown");
            anim.CrossFadeInFixedTime("StandUp", 0.14f, 0, 0f);
        }

        float elapsed = 0f;
        const float maxStandDuration = 4.75f;
        while (elapsed < maxStandDuration)
        {
            elapsed += Time.deltaTime;
            float normT = GetCurrentClipNormalizedTime(anim, "StandUp", elapsed / maxStandDuration);
            float stepT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f, 0.58f, normT));
            ApplyPlayerTransformForBed(player, Vector3.Lerp(seatEdgePos, stoodPos, stepT), openOutDir);

            if (elapsed > 1.0f && normT >= 0.93f) break;
            yield return null;
        }

        ApplyPlayerTransformForBed(player, stoodPos, openOutDir);
        SetPlayerMovementLockedForBed(player, locked: false);
        isBedSequenceActive = false;
    }

    private static Vector3 ComputeSeatedBedEdgePosition(Vector3 bedEdgePos, Vector3 openOutDir, float floorY, float mattressTopY)
    {
        // Pull the seated pivot 28cm inward onto the mattress so the player sits squarely ON the bed
        // (knees right at the duvet edge, calves & feet hanging cleanly in front of the bed frame).
        float seatedY = Mathf.Clamp(mattressTopY - 0.66f, floorY - 0.05f, floorY);
        return new Vector3(
            bedEdgePos.x - openOutDir.x * 0.28f,
            seatedY,
            bedEdgePos.z - openOutDir.z * 0.28f);
    }

    private static Vector3 ComputeLyingBedPosition(
        BasicBehaviour player,
        Animator anim,
        Vector3 bedCenterPos,
        Vector3 openOutDir,
        float floorY,
        float mattressTopY)
    {
        float lyingY = Mathf.Clamp(mattressTopY - 0.72f, floorY - 0.18f, floorY + 0.24f);
        if (player != null && anim != null && anim.isHuman)
        {
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null)
            {
                float hipsAbovePivot = hips.position.y - player.transform.position.y;
                if (hipsAbovePivot > 0.25f && hipsAbovePivot < 1.5f)
                {
                    // Place the hips ~14cm above the mattress top so the player's back rests flush on the bed
                    lyingY = Mathf.Clamp((mattressTopY + 0.14f) - hipsAbovePivot, floorY - 0.22f, floorY + 0.30f);
                }
            }
        }

        return new Vector3(
            bedCenterPos.x - openOutDir.x * 0.04f,
            lyingY,
            bedCenterPos.z - openOutDir.z * 0.04f);
    }

    private static float GetCurrentClipNormalizedTime(Animator anim, string expectedStateName, float fallback01)
    {
        if (anim == null || !anim.isInitialized || anim.layerCount <= 0) return Mathf.Clamp01(fallback01);
        AnimatorStateInfo st = anim.GetCurrentAnimatorStateInfo(0);
        if (st.IsName(expectedStateName))
        {
            return Mathf.Clamp01(st.normalizedTime);
        }
        return Mathf.Clamp01(fallback01);
    }

    private static void SetPlayerMovementLockedForBed(BasicBehaviour player, bool locked)
    {
        if (player == null) return;
        MoveBehaviour move = player.GetComponent<MoveBehaviour>();
        AimBehaviourBasic aim = player.GetComponent<AimBehaviourBasic>();
        if (move != null) move.enabled = !locked;
        if (aim != null) aim.enabled = !locked;
        player.enabled = !locked;

        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = locked;
            rb.useGravity = !locked;
        }

        Animator anim = player.GetComponentInChildren<Animator>();
        if (anim != null && locked)
        {
            if (HasAnimatorParam(anim, "Speed")) anim.SetFloat("Speed", 0f);
            if (HasAnimatorParam(anim, "H")) anim.SetFloat("H", 0f);
            if (HasAnimatorParam(anim, "V")) anim.SetFloat("V", 0f);
        }
    }

    private static bool HasAnimatorParam(Animator anim, string paramName)
    {
        if (anim == null || anim.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in anim.parameters)
        {
            if (p.name == paramName) return true;
        }
        return false;
    }

    public void MovePlayerToBedWakePoint()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        ComputeBedAnchor(out Vector3 bedEdgePos, out Vector3 openOutDir, out float floorY, out _);
        bedEdgePos.y = floorY;
        ApplyPlayerTransformForBed(player, bedEdgePos + openOutDir * 0.45f, openOutDir);
    }

    /// <summary>
    /// Computes the exact bed center, open interior foot/side edge of the cabin bed,
    /// true bedroom floor Y, and mattress top Y. Casts rays FROM inside the bed center at
    /// multiple heights and verifies indoor cabin bounds + roof + floor so the player can
    /// NEVER wake up outside the house walls.
    /// </summary>
    public static void ComputeBedAnchor(out Vector3 bedEdgePos, out Vector3 openOutDir, out float floorY, out float mattressTopY)
    {
        ComputeBedAnchor(out _, out bedEdgePos, out openOutDir, out floorY, out mattressTopY);
    }

    public static void ComputeBedAnchor(
        out Vector3 bedCenterPos,
        out Vector3 bedEdgePos,
        out Vector3 openOutDir,
        out float floorY,
        out float mattressTopY)
    {
        bedCenterPos = new Vector3(-14f, 0.65f, -18f);
        bedEdgePos = new Vector3(-14f, 0.02f, -18f);
        openOutDir = Vector3.forward;
        floorY = 0.02f;
        mattressTopY = 0.65f;

        Transform bedRoot = FindActualBedRoot();
        if (bedRoot == null) return;

        Transform cabinRoot = FindCabinRootTransform(bedRoot);
        bool hasCabinBounds = TryComputeCabinShellBounds(cabinRoot, out Bounds cabinBounds);

        Renderer[] rends = bedRoot.GetComponentsInChildren<Renderer>(true);
        Bounds bedBounds = default;
        bool hasBounds = false;
        foreach (Renderer r in rends)
        {
            if (r == null) continue;
            if (!hasBounds) { bedBounds = r.bounds; hasBounds = true; }
            else bedBounds.Encapsulate(r.bounds);
        }

        if (!hasBounds)
        {
            bedCenterPos = bedRoot.position + Vector3.up * 0.65f;
            bedEdgePos = bedRoot.position;
            floorY = Mathf.Max(0.01f, bedRoot.position.y);
            return;
        }

        // Bed frame rests directly on the bedroom floor; cross-check against measured cabin interior floor
        floorY = bedBounds.min.y + 0.005f;
        if (cabinRoot != null)
        {
            float cabinFloorY = CabinHouseBuilder.MeasureCabinInteriorFloorY(cabinRoot.gameObject);
            if (!float.IsNaN(cabinFloorY) && Mathf.Abs(cabinFloorY - bedBounds.min.y) < 0.35f)
            {
                floorY = Mathf.Max(bedBounds.min.y, cabinFloorY) + 0.005f;
            }
        }

        // Measure the true mattress top directly at the center of the bed (avoiding the taller headboard)
        mattressTopY = bedBounds.min.y + bedBounds.size.y * 0.56f;
        Vector3 mattressProbe = new Vector3(bedBounds.center.x, bedBounds.max.y + 0.5f, bedBounds.center.z);
        RaycastHit[] mattressHits = Physics.RaycastAll(mattressProbe, Vector3.down, bedBounds.size.y + 1.0f, ~0, QueryTriggerInteraction.Ignore);
        float bestMattressY = float.NegativeInfinity;
        foreach (RaycastHit mh in mattressHits)
        {
            if (mh.collider == null || !mh.collider.transform.IsChildOf(bedRoot)) continue;
            if (mh.normal.y < 0.6f) continue;
            if (mh.point.y >= floorY + 0.25f && mh.point.y <= floorY + 1.15f && mh.point.y > bestMattressY)
            {
                bestMattressY = mh.point.y;
            }
        }
        if (bestMattressY > float.NegativeInfinity)
        {
            mattressTopY = bestMattressY;
        }

        bedCenterPos = new Vector3(bedBounds.center.x, mattressTopY, bedBounds.center.z);

        // Use the bed's own horizontal axes (paired as opposite directions: 0<->1, 2<->3)
        Vector3 fwd = new Vector3(bedRoot.forward.x, 0f, bedRoot.forward.z);
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3[] candidateDirs = { fwd, -fwd, right, -right };

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        Transform playerRoot = player != null ? player.transform : null;

        float[] halfExtents = new float[4];
        float[] clearPastBed = new float[4];
        float[] probeHeights = { floorY + 0.35f, floorY + 0.90f, floorY + 1.45f };

        // First pass: cast rays FROM INSIDE bedBounds.center outward at 3 heights so thin walls & windows
        // right behind the headboard or beside the bed are always hit on their interior face!
        for (int i = 0; i < 4; i++)
        {
            Vector3 dir = candidateDirs[i];
            float halfExt = Mathf.Abs(dir.x) * bedBounds.extents.x + Mathf.Abs(dir.z) * bedBounds.extents.z;
            halfExtents[i] = halfExt;

            float minDistFromCenter = halfExt + 5.0f;
            for (int hIdx = 0; hIdx < probeHeights.Length; hIdx++)
            {
                Vector3 origin = new Vector3(bedBounds.center.x, probeHeights[hIdx], bedBounds.center.z);
                RaycastHit[] hits = Physics.RaycastAll(origin, dir, halfExt + 5.0f, ~0, QueryTriggerInteraction.Ignore);
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider == null) continue;
                    if (hit.collider.transform.IsChildOf(bedRoot)) continue;
                    if (playerRoot != null && hit.collider.transform.IsChildOf(playerRoot)) continue;
                    if (hit.distance < minDistFromCenter) minDistFromCenter = hit.distance;
                }
            }

            clearPastBed[i] = Mathf.Max(0f, minDistFromCenter - halfExt);
        }

        // Second pass: score each side, strictly preferring verified INDOOR bedroom floor space
        float bestScore = float.NegativeInfinity;
        Vector3 bestDir = fwd;
        float bestExtent = halfExtents[0];

        for (int i = 0; i < 4; i++)
        {
            Vector3 dir = candidateDirs[i];
            float halfExt = halfExtents[i];
            float clear = clearPastBed[i];
            float oppositeClear = clearPastBed[i ^ 1];
            float perpExtent = halfExtents[(i + 2) % 4];

            Vector3 testStandPos = new Vector3(bedBounds.center.x, floorY, bedBounds.center.z) + dir * (halfExt + 0.56f);

            bool insideCabinHoriz = !hasCabinBounds || (
                testStandPos.x >= cabinBounds.min.x + 0.25f && testStandPos.x <= cabinBounds.max.x - 0.25f &&
                testStandPos.z >= cabinBounds.min.z + 0.25f && testStandPos.z <= cabinBounds.max.z - 0.25f);

            bool hasCabinRoof = cabinRoot == null;
            bool hasCabinFloor = cabinRoot == null;
            if (cabinRoot != null)
            {
                RaycastHit[] upHits = Physics.RaycastAll(testStandPos + Vector3.up * 0.9f, Vector3.up, 5.0f, ~0, QueryTriggerInteraction.Ignore);
                foreach (RaycastHit uh in upHits)
                {
                    if (uh.collider != null && uh.collider.transform.IsChildOf(cabinRoot))
                    {
                        hasCabinRoof = true;
                        break;
                    }
                }

                RaycastHit[] downHits = Physics.RaycastAll(testStandPos + Vector3.up * 0.8f, Vector3.down, 1.4f, ~0, QueryTriggerInteraction.Ignore);
                foreach (RaycastHit dh in downHits)
                {
                    if (dh.collider != null && dh.collider.transform.IsChildOf(cabinRoot) && Mathf.Abs(dh.point.y - floorY) < 0.28f)
                    {
                        hasCabinFloor = true;
                        break;
                    }
                }
            }

            bool capsuleBlocked = false;
            Collider[] overlapCols = Physics.OverlapCapsule(
                testStandPos + Vector3.up * 0.36f,
                testStandPos + Vector3.up * 1.55f,
                0.24f,
                ~0,
                QueryTriggerInteraction.Ignore);
            foreach (Collider c in overlapCols)
            {
                if (c == null) continue;
                if (c.transform.IsChildOf(bedRoot)) continue;
                if (playerRoot != null && c.transform.IsChildOf(playerRoot)) continue;
                if (c.bounds.max.y <= floorY + 0.18f) continue;
                capsuleBlocked = true;
                break;
            }

            // Cap clearance so an exterior side can never outscore an interior bedroom
            float score = Mathf.Min(clear, 3.5f);
            if (clear < 0.72f) score -= 12.0f;
            if (insideCabinHoriz && hasCabinRoof && hasCabinFloor) score += 20.0f;
            else if (insideCabinHoriz) score += 6.0f;
            else score -= 30.0f;

            if (!capsuleBlocked) score += 5.0f;
            else score -= 8.0f;

            // Strongly prefer the foot of the bed (opposite side is the headboard pressed against the wall)
            if (clear >= 0.85f && oppositeClear < 0.45f) score += 3.0f;
            if (halfExt >= perpExtent * 0.95f) score += 1.0f;

            if (score > bestScore)
            {
                bestScore = score;
                bestDir = dir;
                bestExtent = halfExt;
            }
        }

        openOutDir = bestDir;
        bedEdgePos = new Vector3(bedBounds.center.x, floorY, bedBounds.center.z) + bestDir * bestExtent;
    }

    private static Transform FindActualBedRoot()
    {
        SleepBedZone bedZone = FindAnyObjectByType<SleepBedZone>();
        if (bedZone != null)
        {
            Transform p = bedZone.transform.parent;
            if (p != null &&
                p.name.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 &&
                p.name.IndexOf("Cabin_House", StringComparison.OrdinalIgnoreCase) < 0 &&
                p.name.IndexOf("FurnishedCabin", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return p;
            }
        }

        GameObject house = GameObject.Find("Cabin_House") ?? GameObject.Find(CabinHouseBuilder.CabinMarkerName);
        if (house != null)
        {
            foreach (Transform t in house.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.IndexOf("PFB_Bed", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    n.IndexOf("Bedside", StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("Sofa", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return t;
                }
            }
        }

        if (bedZone != null)
        {
            return bedZone.transform.parent != null ? bedZone.transform.parent : bedZone.transform;
        }
        return null;
    }

    private static Transform FindCabinRootTransform(Transform bedRoot)
    {
        Transform cur = bedRoot;
        while (cur != null)
        {
            if (cur.name == CabinHouseBuilder.CabinMarkerName || cur.name == "PFB_Building_Full")
            {
                return cur;
            }
            cur = cur.parent;
        }

        GameObject house = GameObject.Find("Cabin_House") ?? GameObject.Find(CabinHouseBuilder.CabinMarkerName);
        if (house != null)
        {
            if (house.name == CabinHouseBuilder.CabinMarkerName) return house.transform;
            Transform cabin = house.transform.Find(CabinHouseBuilder.CabinMarkerName);
            if (cabin != null) return cabin;
            return house.transform;
        }
        return null;
    }

    private static bool TryComputeCabinShellBounds(Transform cabinRoot, out Bounds bounds)
    {
        bounds = default;
        if (cabinRoot == null) return false;

        foreach (MeshCollider mc in cabinRoot.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc == null || mc.isTrigger || !mc.enabled) continue;
            string n = mc.gameObject.name.ToLowerInvariant();
            string m = mc.sharedMesh != null ? mc.sharedMesh.name.ToLowerInvariant() : string.Empty;
            if (n.Contains("building_base") || m.Contains("building_col"))
            {
                bounds = mc.bounds;
                return true;
            }
        }

        bool hasAny = false;
        foreach (Renderer r in cabinRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            if (!hasAny) { bounds = r.bounds; hasAny = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return hasAny;
    }

    private static void ApplyPlayerTransformForBed(BasicBehaviour player, Vector3 worldPos, Vector3 faceDir)
    {
        if (player == null) return;
        faceDir.y = 0f;
        if (faceDir.sqrMagnitude < 0.001f) faceDir = Vector3.forward;
        faceDir.Normalize();

        Quaternion rot = Quaternion.LookRotation(faceDir, Vector3.up);
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.position = worldPos;
            rb.rotation = rot;
        }
        player.transform.SetPositionAndRotation(worldPos, rot);
        player.SetLastDirection(faceDir);
    }

    private void RollTargetCatchesForCurrentDay()
    {
        targetCatchesToday = currentDay switch
        {
            1 => 5,
            2 => 8,
            3 => 10,
            4 => 12,
            _ => Mathf.Max(1, lastDayCatches > 0 ? lastDayCatches : 10)
        };
    }

    public void AddInsanity(float amount)
    {
        if (amount <= 0f || peaceRestored) return;

        insanity = Mathf.Clamp(insanity + amount, 0f, maxInsanity);
        SyncBlackwaterLoopDayAndSanity();
        OnInsanityChanged?.Invoke(insanity);
        UpdateUI();

        if (insanity >= maxInsanity)
        {
            if (IsLastDay && !bossDefeated && !peaceRestored)
            {
                // Ending 3 Condition: Letting Sanity hit 0% on Day 5 immediately triggers "Consumed by the Deep"
                peakReached = true;
                OnPeakInsanityReached?.Invoke();
                BlackwaterLoopManager.Instance?.StopActiveVoyage();
                if (enemySpawner != null) enemySpawner.ClearAllEnemies();
                if (BlackwaterLoopManager.Instance != null)
                {
                    BlackwaterLoopManager.Instance.TriggerEnding3_OneOfTheDeep();
                }
                else
                {
                    GameFlowManager.Instance?.TriggerConsumedByTheDeepEnding("ENDING 3: CONSUMED BY THE DEEP", null);
                }
            }
            else if (!peakReached && !IsLastDay)
            {
                peakReached = true;
                OnPeakInsanityReached?.Invoke();
                BlackwaterLoopManager.Instance?.HandleZeroSanityFromManager();
            }
        }
    }

    public void RestoreSanity(float amount)
    {
        if (amount <= 0f) return;

        insanity = Mathf.Clamp(insanity - amount, 0f, maxInsanity);
        if (insanity < maxInsanity)
        {
            peakReached = false;
        }
        SyncBlackwaterLoopDayAndSanity();
        OnInsanityChanged?.Invoke(insanity);
        ApplyAtmosphereImmediate();
        UpdateUI();
    }

    /// <summary>Developer Auto-Play bot helper: sets Sanity % directly without side-effects (e.g., to shape Ending 1/2/3).</summary>
    public void SetSanityPercentExactForBot(float sanityPercent)
    {
        float clamped = Mathf.Clamp(sanityPercent, 0f, maxInsanity);
        insanity = Mathf.Clamp(maxInsanity - clamped, 0f, maxInsanity);
        if (insanity < maxInsanity) peakReached = false;
        SyncBlackwaterLoopDayAndSanity();
        OnInsanityChanged?.Invoke(insanity);
        UpdateUI();
    }

    /// <summary>Developer Auto-Play bot helper: jumps straight into Day 5 Sunset ready to hook & fight the Boss.</summary>
    public void PrepareDay5BossForBot(float startingSanityPercent = 85f)
    {
        if (bedSequenceCoroutine != null) { StopCoroutine(bedSequenceCoroutine); bedSequenceCoroutine = null; isBedSequenceActive = false; }
        if (sunsetTransitionCoroutine != null) { StopCoroutine(sunsetTransitionCoroutine); sunsetTransitionCoroutine = null; }
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        currentDay = totalDays;
        currentPhase = DailyPhase.Sunset_QuestActive;
        quotaMetToday = false;
        questTurnedInToday = false;
        bossHooked = false;
        bossDefeated = false;
        peaceRestored = false;
        sanityAtBossDefeat = -1f;
        peakReached = false;
        RollTargetCatchesForCurrentDay();
        catchesToday = targetCatchesToday; // Ready for IsBossCatchReady!
        insanity = Mathf.Clamp(maxInsanity - Mathf.Clamp(startingSanityPercent, 5f, maxInsanity), 0f, maxInsanity);

        currentTimeOfDay = 1f;
        targetTimeOfDay = 1f;
        ApplyAtmosphereImmediate(updateGI: true);
        if (enemySpawner != null) enemySpawner.ClearAllEnemies();
        BlackwaterLoopManager.Instance?.StopActiveVoyage();
        BlackwaterLoopManager.Instance?.ResetDailyFlags();
        BlackwaterLoopManager.Instance?.SetStoryUnlocksImmediate(gun: true, pills: true, spotlight: true);
        BoatController.ActiveBoat?.ResetDailyObjectiveState();
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.RestoreFromEndingHide();
        SyncBlackwaterLoopDayAndSanity();
        ApplyTutorialStateForDay();
        UpdateUI();
    }

    /// <summary>Smoothly shifts the sky/lighting to Night during a Night Ambush voyage.</summary>
    public void SetNightAmbushAtmosphere()
    {
        targetTimeOfDay = 2f;
    }

    public void RestoreFromDay3Checkpoint()
    {
        currentDay = 3;
        totalDays = 5;
        insanity = 0f;
        peakReached = false;
        bossHooked = false;
        bossDefeated = false;
        peaceRestored = false;
        sanityAtBossDefeat = -1f;
        catchesToday = 0;
        quotaMetToday = false;
        questTurnedInToday = false;
        currentPhase = DailyPhase.Morning_FreeRoam;
        currentTimeOfDay = 0f;
        targetTimeOfDay = 0f;

        RollTargetCatchesForCurrentDay();
        SyncBlackwaterLoopDayAndSanity();
        ApplyTutorialStateForDay();
        ApplyAtmosphereImmediate();
        FishBoxChest cpCooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (cpCooler != null)
        {
            cpCooler.RestoreFromEndingHide();
            cpCooler.PlaceOnDefaultTable();
        }
        UpdateUI();
    }

    /// <summary>Restores full day/phase/quota/sanity/boss state from DeadweightAutoSave.</summary>
    public void RestoreFromAutoSave(
        int day,
        DailyPhase phase,
        int catchesTodayVal,
        int targetCatchesTodayVal,
        int totalCatchesVal,
        bool quotaMet,
        bool questTurnedIn,
        float insanityVal,
        bool bossDefeatedFlag,
        bool peaceRestoredFlag)
    {
        if (bedSequenceCoroutine != null) { StopCoroutine(bedSequenceCoroutine); bedSequenceCoroutine = null; isBedSequenceActive = false; }
        if (sunsetTransitionCoroutine != null) { StopCoroutine(sunsetTransitionCoroutine); sunsetTransitionCoroutine = null; }
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        currentDay = Mathf.Clamp(day, 1, Mathf.Max(1, totalDays));
        currentPhase = phase;
        catchesToday = Mathf.Max(0, catchesTodayVal);
        RollTargetCatchesForCurrentDay();
        if (targetCatchesTodayVal > 0) targetCatchesToday = targetCatchesTodayVal;
        totalCatches = Mathf.Max(catchesToday, totalCatchesVal);
        quotaMetToday = quotaMet;
        questTurnedInToday = questTurnedIn;
        insanity = Mathf.Clamp(insanityVal, 0f, maxInsanity);
        peakReached = insanity >= maxInsanity;
        bossHooked = false;
        bossDefeated = bossDefeatedFlag;
        peaceRestored = peaceRestoredFlag;
        sanityAtBossDefeat = bossDefeatedFlag ? SanityPercent : -1f;

        currentTimeOfDay = phase switch
        {
            DailyPhase.Morning_FreeRoam => 0f,
            DailyPhase.Sunset_QuestActive => 1f,
            DailyPhase.Night_TurnInRequired => 2f,
            DailyPhase.Night_ReadyToSleep => 2f,
            _ => 0f
        };
        targetTimeOfDay = currentTimeOfDay;

        if (enemySpawner != null) enemySpawner.ClearAllEnemies();
        SyncBlackwaterLoopDayAndSanity();
        ApplyTutorialStateForDay();
        ApplyAtmosphereImmediate(updateGI: true);
        UpdateUI();
    }

    /// <summary>
    /// Keeps the developer cleanly on Day 5 Morning Free Roam after completing an ending while the
    /// Developer Panel is open, preserving gear & unlocks while resetting Day 5 boss/basement/ending state
    /// so all 3 endings can be played back-to-back without returning to the Main Menu.
    /// </summary>
    public void PrepareDay5MorningForDevTesting()
    {
        if (bedSequenceCoroutine != null) { StopCoroutine(bedSequenceCoroutine); bedSequenceCoroutine = null; isBedSequenceActive = false; }
        if (sunsetTransitionCoroutine != null) { StopCoroutine(sunsetTransitionCoroutine); sunsetTransitionCoroutine = null; }
        BlackwaterInputGuard.IsCameraTransitionActive = false;

        // Clear any leftover bosses or shadow enemies cleanly
        for (int i = BossEnemy.ActiveBosses.Count - 1; i >= 0; i--)
        {
            BossEnemy b = BossEnemy.ActiveBosses[i];
            if (b != null) Destroy(b.gameObject);
        }
        if (enemySpawner != null) enemySpawner.ClearAllEnemies();

        currentDay = totalDays;
        currentPhase = DailyPhase.Morning_FreeRoam;
        quotaMetToday = false;
        questTurnedInToday = false;
        catchesToday = 0;
        bossHooked = false;
        bossDefeated = false;
        peaceRestored = false;
        sanityAtBossDefeat = -1f;
        peakReached = false;
        RollTargetCatchesForCurrentDay();
        insanity = Mathf.Clamp(maxInsanity - 85f, 0f, maxInsanity);

        currentTimeOfDay = 0f;
        targetTimeOfDay = 0f;

        BlackwaterLoopManager.Instance?.ResetDailyFlags();
        BlackwaterLoopManager.Instance?.SetStoryUnlocksImmediate(gun: true, pills: true, spotlight: true);
        SyncBlackwaterLoopDayAndSanity();
        ApplyTutorialStateForDay();
        ApplyAtmosphereImmediate(updateGI: true);
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.RestoreFromEndingHide();
        DeadweightHUD.Instance?.SetSanityVisible(true);
        UpdateUI();
    }

    private void SyncBlackwaterLoopDayAndSanity()
    {
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop == null) return;
        loop.currentDay = currentDay;
        loop.totalDays = totalDays;
        loop.sanity = SanityPercent;
    }

    public void ApplyTutorialStateForDay()
    {
        bool showTutorials = IsTutorialEnabled;
        DeadweightHUD.Instance?.SetTutorialElementsVisible(showTutorials);
        ControlsTutorial legacyTut = FindAnyObjectByType<ControlsTutorial>();
        if (legacyTut != null)
        {
            legacyTut.enabled = showTutorials;
            legacyTut.SetShowMsg(false);
        }
    }

    public BossEnemy SpawnBossFromCatch(Vector3 waterPosition, Transform playerTransform)
    {
        if (bossHooked || bossDefeated) return null;
        bossHooked = true;

        // Guarantee zero regular shadows remain during the Boss breach and fight
        if (enemySpawner != null)
        {
            enemySpawner.ClearAllEnemies();
        }

        // Compute an open-water breach point directly in front of the player along the fishing line
        Vector3 breachPos = waterPosition;
        if (bossSpawnPoint != null && bossSpawnPoint.position.z >= BlackwaterWaterPhysics.ShorelineZ + 2.0f)
        {
            breachPos = bossSpawnPoint.position;
        }
        else if (playerTransform != null)
        {
            Vector3 dir = waterPosition - playerTransform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.25f)
            {
                dir = playerTransform.forward;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();

            float breachDist = Mathf.Clamp(
                Vector2.Distance(new Vector2(waterPosition.x, waterPosition.z), new Vector2(playerTransform.position.x, playerTransform.position.z)),
                8.5f,
                11.5f);
            breachPos = playerTransform.position + dir * breachDist;
        }

        // Always keep the breach point squarely over open ocean water so she erupts from the waves
        breachPos.x = Mathf.Clamp(breachPos.x, -92f, 92f);
        breachPos.z = Mathf.Clamp(breachPos.z, BlackwaterWaterPhysics.ShorelineZ + 3.5f, 195f);
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);
        breachPos.y = waveY;

        Vector3 underwaterStart = new Vector3(breachPos.x, waveY - 3.65f, breachPos.z);
        GameObject resolvedBossPrefab = bossPrefab != null ? bossPrefab : Resources.Load<GameObject>("Deadweight/Wife_Boss");
        GameObject bossObj = resolvedBossPrefab != null
            ? Instantiate(resolvedBossPrefab, underwaterStart, Quaternion.identity)
            : CreatePlaceholderBoss(underwaterStart);

        BossEnemy boss = bossObj.GetComponent<BossEnemy>();
        if (boss == null) boss = bossObj.AddComponent<BossEnemy>();

        // Explicitly stop calm exploration music & ocean waves and launch Act I Horror Boss Music!
        DeadweightAudioManager.Instance?.EnterBossFightMusic(1, 0.45f);
        boss.StartWaterBreachIntro(breachPos, playerTransform);
        return boss;
    }

    public void NotifyBossDefeated(BossEnemy boss)
    {
        if (bossDefeated) return;
        bossDefeated = true;
        DeadweightAchievementManager.GetOrCreate()?.RecordBossDefeated();

        // Snapshot true Sanity % BEFORE any ending cutscene or fog-clearing resets insanity!
        sanityAtBossDefeat = SanityPercent;

        if (enemySpawner != null)
        {
            enemySpawner.ClearAllEnemies();
        }

        // Ending 1 ("Clear Waters"): Defeat Day 5 Boss with Sanity >= 50%
        // Ending 2 ("The Pill's Lie"): Defeat Day 5 Boss with Sanity < 50%
        if (sanityAtBossDefeat < 50f)
        {
            if (boss != null)
            {
                boss.VanishAfterCutscene();
            }
            peaceRestored = true;
            if (BlackwaterLoopManager.Instance != null)
            {
                BlackwaterLoopManager.Instance.TriggerEnding2_ThePillsLie();
            }
            else
            {
                GameFlowManager.Instance?.TriggerPillsLieEnding("ENDING 2: THE PILL'S LIE", null);
            }
            return;
        }

        // Automatically stow & hide the Fish Cooler the instant Ending 1 begins so he walks empty-handed
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.StowAndHideForEnding();

        if (CutsceneDialogueManager.Instance != null)
        {
            CutsceneDialogueManager.Instance.StartTruthCutscene(boss);
        }
        else
        {
            CompleteTruthCutscene(boss);
        }
    }

    public void CompleteTruthCutscene(BossEnemy boss)
    {
        if (boss != null)
        {
            boss.VanishAfterCutscene();
        }

        peaceRestored = true;
        insanity = 0f;
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.StowAndHideForEnding();
        OnInsanityChanged?.Invoke(insanity);
        OnTruthRevealed?.Invoke();

        // Carry the gentle reflective solo piano theme continuously over a quiet coastal breeze as he walks
        // off the pier and across the grass toward his cabin (NEVER reverting to daytime fishing music!).
        DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_ClearWaters, 1.8f);

        DeadweightHUD.Instance?.SetSanityVisible(false);
        DeadweightHUD.Instance?.UpdateSanity(SanityPercent, maxInsanity, 0f);
        DeadweightHUD.Instance?.SetObjective("Return to the Cabin Basement — Face what you locked away");
        DeadweightHUD.Instance?.ShowNotification("The fog lifts. The basement padlock falls open.", 4.5f);
    }

    private CatchEntry PickCatch(bool hallucination)
    {
        if (hallucination)
        {
            return PickNonRepeatingHallucinationCatch();
        }

        bool isDeepWater = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        DeepLureFishCatalog.FishSpeciesDef rolled = DeepLureFishCatalog.RollRandomFish(isDeepWater, currentDay, out _);
        return CreateEntryFromSpecies(rolled);
    }

    public GameObject CreateCatchPreview(
        CatchEntry entry,
        Vector3 worldPos,
        bool isHallucination,
        float weightKg,
        Transform characterTransform,
        Transform catchHoldPoint,
        float displayScale)
    {
        if (entry == null) return null;

        DeepLureFishCatalog.FishSpeciesDef spec = isHallucination
            ? null
            : DeepLureFishCatalog.FindSpecies(!string.IsNullOrEmpty(entry.speciesId) ? entry.speciesId : entry.displayName);

        float realLengthMeters = DeepLureFishCatalog.ComputeTargetLengthMeters(spec, weightKg);
        bool isGiantTrophy = !isHallucination && spec != null && (spec.IsLeviathan || realLengthMeters > 1.45f);
        float previewLength = isGiantTrophy ? realLengthMeters : Mathf.Clamp(realLengthMeters, 0.28f, 0.88f);
        GameObject obj;

        if (entry.previewPrefab != null)
        {
            obj = Instantiate(entry.previewPrefab);
            obj.transform.localScale = entry.previewPrefab.transform.localScale * Mathf.Max(0.25f, previewLength);
        }
        else
        {
            obj = DeepLureFishCatalog.BuildFishVisual(
                spec,
                weightKg,
                isHallucination,
                overrideTargetLengthMeters: previewLength,
                buildArticulatedLeviathanJaws: spec != null && spec.IsLeviathan,
                catchDisplayName: entry.displayName);
        }

        obj.name = $"CatchPreview_{entry.displayName}";

        // Hold all regular, uncommon, rare, and anomaly catches right up close in front of the Fisherman's hands.
        // Only truly gigantic Leviathan / >2.6m trophies float slightly further out over the water.
        if (isGiantTrophy && characterTransform != null)
        {
            Vector3 fwd = characterTransform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();

            bool isLeviathan = spec != null && spec.IsLeviathan;
            float forwardDist = isLeviathan
                ? Mathf.Clamp(realLengthMeters * 0.92f + 2.0f, 6.2f, 10.5f)
                : Mathf.Clamp(realLengthMeters * 0.65f + 1.55f, 2.2f, 4.2f);
            float liftHeight = isLeviathan ? 2.6f : 1.55f;

            Vector3 trophyPos = characterTransform.position + fwd * forwardDist + Vector3.up * liftHeight;
            Quaternion broadsideRot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, fwd).normalized, Vector3.up);
            obj.transform.SetPositionAndRotation(trophyPos, broadsideRot);
        }
        else
        {
            if (characterTransform != null)
            {
                Vector3 fwd = characterTransform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

                // Always present caught fish close in front of the Fisherman's chest/hands (never floating far away!)
                Vector3 holdPos = characterTransform.position + fwd * 0.64f + Vector3.up * 1.18f;
                Quaternion uprightBroadsideRot = Quaternion.LookRotation(right, Vector3.up);
                obj.transform.SetParent(characterTransform, true);
                obj.transform.SetPositionAndRotation(holdPos, uprightBroadsideRot);
            }
            else
            {
                obj.transform.SetPositionAndRotation(worldPos + Vector3.up * 0.8f, Quaternion.identity);
            }
        }

        return obj;
    }

    private GameObject CreatePlaceholderBoss(Vector3 position)
    {
        GameObject root = new GameObject("WifeBoss_Manifestation");
        root.transform.position = position;

        GameObject cloak = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        cloak.name = "Body";
        cloak.transform.SetParent(root.transform, false);
        cloak.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        cloak.transform.localScale = new Vector3(1.1f, 1.35f, 1.1f);
        Renderer cloakRend = cloak.GetComponent<Renderer>();
        if (cloakRend != null) cloakRend.material.color = new Color(0.12f, 0.05f, 0.08f);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 2.75f, 0f);
        head.transform.localScale = Vector3.one * 0.62f;
        Renderer headRend = head.GetComponent<Renderer>();
        if (headRend != null)
        {
            headRend.material.color = new Color(0.72f, 0.68f, 0.72f);
            headRend.material.EnableKeyword("_EMISSION");
            headRend.material.SetColor("_EmissionColor", new Color(0.35f, 0.05f, 0.08f));
        }

        root.AddComponent<BossEnemy>();
        return root;
    }

    /// <summary>
    /// Preview helper: jumps immediately to Morning (0), Hero Sunset (1), or Moonlit Night (2).
    /// </summary>
    public void ForcePreviewTimeOfDay(float tod)
    {
        currentTimeOfDay = Mathf.Clamp(tod, 0f, 2f);
        targetTimeOfDay = currentTimeOfDay;
        ApplyAtmosphereImmediate();
    }

    private BlackwaterAtmospherePresets.AtmosphereState ComputeTargetAtmosphereState()
    {
        if (peaceRestored)
        {
            return BlackwaterAtmospherePresets.CreatePeacefulDawn();
        }

        bool inMenuShowcase = showcaseSunsetInMenu
            && DeadweightMenuLobby.Instance != null
            && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen;

        if (inMenuShowcase)
        {
            return BlackwaterAtmospherePresets.CreateHeroSunset();
        }

        bool bloodDay = currentDay >= totalDays;
        BlackwaterAtmospherePresets.AtmosphereState target;

        if (alwaysUseHeroSunset)
        {
            target = bloodDay
                ? BlackwaterAtmospherePresets.CreateBloodSunset()
                : BlackwaterAtmospherePresets.CreateHeroSunset();
        }
        else
        {
            // Morning Golden Dawn (0) -> Hero Golden-Crimson Sunset on Sea Horizon (1) -> Moonlit Harbor Night (2)
            float tod = Mathf.Clamp(currentTimeOfDay, 0f, 2f);
            BlackwaterAtmospherePresets.AtmosphereState morning = bloodDay
                ? BlackwaterAtmospherePresets.CreateBloodDawn()
                : BlackwaterAtmospherePresets.CreateCoastalGoldenDawn();
            BlackwaterAtmospherePresets.AtmosphereState sunset = bloodDay
                ? BlackwaterAtmospherePresets.CreateBloodSunset()
                : BlackwaterAtmospherePresets.CreateHeroSunset();
            BlackwaterAtmospherePresets.AtmosphereState night = BlackwaterAtmospherePresets.CreateMoonlitNight();

            target = tod <= 1f
                ? BlackwaterAtmospherePresets.Lerp(morning, sunset, tod)
                : BlackwaterAtmospherePresets.Lerp(sunset, night, tod - 1f);
        }

        // Apply low-Sanity horror darkening only when Sanity is depleted (mitigated by Boat Spotlight)
        int spotLv = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.boatSpotlightLevel : 0;
        float effectiveSanityLoss = Mathf.Max(0f, NormalizedInsanity - spotLv * 0.22f);
        if (effectiveSanityLoss > 0.001f)
        {
            target = BlackwaterAtmospherePresets.ApplySanityLossOverlay(
                target,
                effectiveSanityLoss,
                peakFogDensity,
                peakFogColor,
                peakAmbientColor,
                peakLightIntensity);
        }

        return target;
    }

    public BlackwaterAtmospherePresets.AtmosphereState GetCurrentBaseAtmosphereState()
    {
        return ComputeTargetAtmosphereState();
    }

    public void SetCinematicAtmosphereOverride(
        BlackwaterAtmospherePresets.AtmosphereState overrideState,
        float weight,
        float filmGrain = 0f,
        float waveCalm = 0f)
    {
        cinematicAtmoState = overrideState;
        cinematicAtmoWeight = Mathf.Clamp01(weight);
        hasCinematicAtmoOverride = cinematicAtmoWeight > 0.001f || filmGrain > 0.001f || waveCalm > 0.001f;
        cinematicFilmGrain = Mathf.Clamp(filmGrain, 0f, 0.35f);
        cinematicWaveCalm = Mathf.Clamp01(waveCalm);
        Shader.SetGlobalFloat(PropGlobalWaveCalm, cinematicWaveCalm);
        if (cachedAtmosphereFX != null)
        {
            cachedAtmosphereFX.filmGrainStrength = cinematicFilmGrain;
        }
    }

    public void ClearCinematicAtmosphereOverride()
    {
        hasCinematicAtmoOverride = false;
        cinematicAtmoWeight = 0f;
        cinematicFilmGrain = 0f;
        cinematicWaveCalm = 0f;
        Shader.SetGlobalFloat(PropGlobalWaveCalm, 0f);
        Shader.SetGlobalVector(PropGlobalBloodPool, Vector4.zero);
        if (cachedAtmosphereFX != null)
        {
            cachedAtmosphereFX.filmGrainStrength = 0f;
        }
    }

    private void ApplyAtmosphereBlended(float lerpFactor)
    {
        if (!controlFogAndLighting) return;

        if (runtimeSkyboxMaterial == null || cachedAtmosphereFX == null)
        {
            EnsureDirectionalLightAndSkybox();
        }

        BlackwaterAtmospherePresets.AtmosphereState target = ComputeTargetAtmosphereState();
        if (hasCinematicAtmoOverride && cinematicAtmoWeight > 0.001f)
        {
            target = BlackwaterAtmospherePresets.Lerp(target, cinematicAtmoState, cinematicAtmoWeight);
        }

        if (!hasInitializedAtmosphere)
        {
            activeAtmosphere = target;
            hasInitializedAtmosphere = true;
        }
        else
        {
            activeAtmosphere = BlackwaterAtmospherePresets.Lerp(activeAtmosphere, target, Mathf.Clamp01(lerpFactor));
        }

        bool shouldRefreshGI = Time.unscaledTime - lastGiUpdateTime >= 2.4f
            && Mathf.Abs(currentTimeOfDay - lastGiTimeOfDay) >= 0.08f;
        if (shouldRefreshGI)
        {
            lastGiUpdateTime = Time.unscaledTime;
            lastGiTimeOfDay = currentTimeOfDay;
        }

        BlackwaterAtmospherePresets.ApplyToScene(
            activeAtmosphere,
            sunOrMoonLight,
            runtimeSkyboxMaterial,
            cachedAtmosphereFX,
            enableFog: true,
            updateEnvironmentGI: shouldRefreshGI);

        if (cachedAtmosphereFX != null)
        {
            cachedAtmosphereFX.filmGrainStrength = hasCinematicAtmoOverride ? cinematicFilmGrain : 0f;
        }
        Shader.SetGlobalFloat(PropGlobalWaveCalm, hasCinematicAtmoOverride ? cinematicWaveCalm : 0f);
    }

    public void ApplyAtmosphereImmediate(bool updateGI = true)
    {
        if (!controlFogAndLighting) return;

        if (runtimeSkyboxMaterial == null || cachedAtmosphereFX == null)
        {
            EnsureDirectionalLightAndSkybox();
        }

        activeAtmosphere = ComputeTargetAtmosphereState();
        hasInitializedAtmosphere = true;
        if (updateGI)
        {
            lastGiUpdateTime = Time.unscaledTime;
            lastGiTimeOfDay = currentTimeOfDay;
        }

        BlackwaterAtmospherePresets.ApplyToScene(
            activeAtmosphere,
            sunOrMoonLight,
            runtimeSkyboxMaterial,
            cachedAtmosphereFX,
            enableFog: true,
            updateEnvironmentGI: updateGI);
    }

    public void UpdateUI()
    {
        int spotLv = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.boatSpotlightLevel : 0;
        float effectiveLoss = Mathf.Max(0f, NormalizedInsanity - spotLv * 0.22f);

        DeadweightHUD.Instance?.UpdateDay(currentDay);
        // Show the Sanity indicator only while Sanity is below 100%, so restoring to 100% with Sanity Pills cleanly clears it
        bool showSanityBar = !peaceRestored && (currentDay >= InsanityStartDay || HasSanityLoss);
        DeadweightHUD.Instance?.SetSanityVisible(showSanityBar);
        DeadweightHUD.Instance?.UpdateSanity(SanityPercent, maxInsanity, effectiveLoss);
        ApplyTutorialStateForDay();

        if (peaceRestored || bossDefeated)
        {
            DeadweightHUD.Instance?.SetObjective("Return to the Cabin Basement — Face what you locked away");
        }
        else if (IsLastDay && IsBossActive)
        {
            DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat the Manifestation on the water!");
        }
        else if (IsLastDay && IsBossCatchReady)
        {
            DeadweightHUD.Instance?.SetObjective("THE DEEP BITE: The water falls dead silent... Cast your line into the black water!");
        }
        else
        {
            string sanityTag = HasSanityLoss ? $" — {Mathf.RoundToInt(SanityPercent)}% Sanity" : "";
            BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
            DeadweightInventory inv = DeadweightInventory.Instance;
            switch (currentPhase)
            {
                case DailyPhase.Morning_FreeRoam:
                    if (currentDay >= 3 && loop != null && !loop.gunUnlocked)
                    {
                        DeadweightHUD.Instance?.SetObjective($"DAY {currentDay} PRIORITY 1: Visit Rusty Pete's Gunsmith for your Hunting Rifle (enemies hunt at night!){sanityTag}");
                    }
                    else if (currentDay >= 3 && loop != null && !loop.pillsUnlocked)
                    {
                        DeadweightHUD.Instance?.SetObjective($"DAY {currentDay} PRIORITY 2: Visit Barnaby's Store to unlock Sanity & HP Pills [H]/[J]{sanityTag}");
                    }
                    else if (currentDay >= 3 && loop != null && !loop.spotlightUnlocked)
                    {
                        DeadweightHUD.Instance?.SetObjective($"DAY {currentDay} PRIORITY 3: Sail to Lighthouse Island for Sister Mara's Boat Spotlight, or talk to Foreman Vance{sanityTag}");
                    }
                    else if (inv != null && inv.CaughtItems.Count > 0)
                    {
                        DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Morning): Sell fish & upgrade gear at Barnaby's Store, or talk to Foreman Vance to start shift{sanityTag}");
                    }
                    else
                    {
                        DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Morning): Talk to Foreman Vance by the pier to begin today's shift{sanityTag}");
                    }
                    break;
                case DailyPhase.Sunset_QuestActive:
                    if (currentDay >= 3 && loop != null && !loop.gunUnlocked)
                    {
                        DeadweightHUD.Instance?.SetObjective($"WARNING: Visit Rusty Pete's Gunsmith for your Rifle BEFORE hunting shadows attack! ({catchesToday}/{targetCatchesToday}){sanityTag}");
                    }
                    else
                    {
                        DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Sunset): Catch fish ({catchesToday}/{targetCatchesToday}) for Foreman Vance{sanityTag}");
                    }
                    break;
                case DailyPhase.Night_TurnInRequired:
                    DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Night): Quota Complete! Talk to Foreman Vance by the pier to turn in your job{sanityTag}");
                    break;
                case DailyPhase.Night_ReadyToSleep:
                    DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Night): Job complete! Go to your cabin bed to sleep for Day {currentDay + 1}{sanityTag}");
                    break;
            }
        }
    }
}
