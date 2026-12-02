using System;
using System.Collections.Generic;
using UnityEngine;

public class InsanityManager : MonoBehaviour
{
    [Serializable]
    public class CatchEntry
    {
        public string displayName;
        public string flavorText;
        public GameObject previewPrefab;
        public float minWeightKg = 1.0f;
        public float maxWeightKg = 4.0f;
    }

    public static InsanityManager Instance { get; private set; }

    [Header("Day & Insanity Progression")]
    public int currentDay = 1;
    public int totalDays = 5;
    public int minCatchesPerDay = 4;
    public int maxCatchesPerDay = 10;
    public int lastDayCatches = 3;
    [Tooltip("Number of days at the end of the run where insanity is visible, rises, and catches turn into body parts.")]
    public int insanityActiveLastDays = 3;
    [Range(0f, 100f)] public float insanity = 0f;
    public float maxInsanity = 100f;
    public float insanityPerCatch = 25f;
    [Tooltip("Insanity threshold where catches begin turning into body parts.")]
    public float hallucinationThreshold = 50f;

    [Header("Boss Encounter Settings")]
    public GameObject bossPrefab;
    public Transform bossSpawnPoint;

    [Header("Atmosphere Scaling (Fog & Darkness)")]
    public bool controlFogAndLighting = true;
    public Light sunOrMoonLight;
    public float calmFogDensity = 0.01f;
    public float peakFogDensity = 0.085f;
    public Color calmFogColor = new Color(0.16f, 0.20f, 0.24f);
    public Color peakFogColor = new Color(0.05f, 0.015f, 0.02f);
    public Color calmAmbientColor = new Color(0.28f, 0.30f, 0.34f);
    public Color peakAmbientColor = new Color(0.05f, 0.02f, 0.025f);
    public Color peacefulDawnFogColor = new Color(0.58f, 0.52f, 0.45f);
    public Color peacefulDawnAmbient = new Color(0.45f, 0.42f, 0.38f);
    public float calmLightIntensity = 0.9f;
    public float peakLightIntensity = 0.12f;
    public float peacefulLightIntensity = 1.1f;
    public float atmosphereLerpSpeed = 1.5f;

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
        new CatchEntry { displayName = "Child's Torn Sleeve & Arm", flavorText = "Your chest tightens. You couldn't save them in time.", minWeightKg = 3.5f, maxWeightKg = 7.5f },
        new CatchEntry { displayName = "Bloodied Jawbone", flavorText = "Guilt whispers from the ripples—every catch feels heavier.", minWeightKg = 1.2f, maxWeightKg = 2.8f },
        new CatchEntry { displayName = "Waterlogged Skull", flavorText = "Hollow eyes stare back at you. Is this what you've become?", minWeightKg = 5.5f, maxWeightKg = 12.0f }
    };

    private int totalCatches;
    private int catchesToday;
    private int targetCatchesToday;
    private bool quotaMetToday;
    private bool peakReached;
    private bool bossHooked;
    private bool bossDefeated;
    private bool peaceRestored;

    public int InsanityStartDay => Mathf.Max(1, totalDays - Mathf.Max(1, insanityActiveLastDays) + 1);
    public bool IsLastDay => currentDay >= totalDays;
    public bool IsQuotaMetToday => quotaMetToday;
    public bool IsInsanityVisible => !peaceRestored && currentDay >= InsanityStartDay;
    public bool IsHallucinating => IsInsanityVisible || insanity >= hallucinationThreshold;
    public int CatchesToday => catchesToday;
    public int TargetCatchesToday => targetCatchesToday;
    public float NormalizedInsanity => maxInsanity > 0f ? Mathf.Clamp01(insanity / maxInsanity) : 0f;
    public bool IsPeakInsanity => peakReached || insanity >= maxInsanity;
    public bool IsBossCatchReady => IsPeakInsanity && !bossHooked && !bossDefeated;
    public bool IsBossActive => bossHooked && !bossDefeated;
    public bool IsBossDefeated => bossDefeated;
    public int TotalCatches => totalCatches;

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
    }

    void Start()
    {
        if (enemySpawner == null) enemySpawner = FindAnyObjectByType<EnemySpawner>();
        if (controlFogAndLighting)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
        }

        RollTargetCatchesForCurrentDay();
        ApplyAtmosphereImmediate();
        UpdateUI();

        // Only wake up in bed on Start if there is no Menu/Lobby controller (direct gameplay scene)
        if (FindAnyObjectByType<DeadweightMenuLobby>() == null &&
            (GameFlowManager.Instance == null || GameFlowManager.Instance.IsGameplayActive))
        {
            TriggerWakeUpForDay(currentDay);
        }
    }

    void Update()
    {
        if (controlFogAndLighting)
        {
            if (peaceRestored)
            {
                RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, 0.006f, Time.deltaTime * atmosphereLerpSpeed);
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, peacefulDawnFogColor, Time.deltaTime * atmosphereLerpSpeed);
                RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, peacefulDawnAmbient, Time.deltaTime * atmosphereLerpSpeed);
                if (sunOrMoonLight != null)
                {
                    sunOrMoonLight.intensity = Mathf.Lerp(sunOrMoonLight.intensity, peacefulLightIntensity, Time.deltaTime * atmosphereLerpSpeed);
                }
            }
            else
            {
                float t = NormalizedInsanity;
                RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, Mathf.Lerp(calmFogDensity, peakFogDensity, t), Time.deltaTime * atmosphereLerpSpeed);
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, Color.Lerp(calmFogColor, peakFogColor, t), Time.deltaTime * atmosphereLerpSpeed);
                RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, Color.Lerp(calmAmbientColor, peakAmbientColor, t), Time.deltaTime * atmosphereLerpSpeed);

                if (sunOrMoonLight != null)
                {
                    sunOrMoonLight.intensity = Mathf.Lerp(sunOrMoonLight.intensity, Mathf.Lerp(calmLightIntensity, peakLightIntensity, t), Time.deltaTime * atmosphereLerpSpeed);
                }
            }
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
        bool isHallucination = IsHallucinating;
        entry = PickCatch(isHallucination);
        if (entry != null && entry.maxWeightKg > 0.1f)
        {
            float minW = Mathf.Max(0.5f, entry.minWeightKg);
            float maxW = Mathf.Max(minW, entry.maxWeightKg);
            weightKg = UnityEngine.Random.Range(minW, maxW);
        }
        else
        {
            weightKg = UnityEngine.Random.Range(1.0f, 12.0f);
        }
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
        bool wasHallucination = IsHallucinating;

        totalCatches++;
        catchesToday++;

        if (IsInsanityVisible)
        {
            int activeDayIndex = currentDay - InsanityStartDay + 1;
            int totalActiveDays = Mathf.Max(1, totalDays - InsanityStartDay + 1);
            float dayEndTarget = maxInsanity * ((float)activeDayIndex / totalActiveDays);
            int remainingCatchesInDay = Mathf.Max(1, targetCatchesToday - catchesToday + 1);
            float insanityGain = Mathf.Max(0f, (dayEndTarget - insanity) / remainingCatchesInDay);
            AddInsanity(insanityGain);
        }

        // Sync anomaly catches with BlackwaterLoopManager sanity drain (Day 2+)
        BlackwaterLoopManager loopMgr = BlackwaterLoopManager.Instance;
        if (loopMgr != null && loopMgr.currentDay >= 2)
        {
            float sanityDrain = wasHallucination ? 24f : (loopMgr.currentDay >= 5 ? 10f : 6f);
            loopMgr.DrainSanity(sanityDrain);
        }

        if (catchesToday >= Mathf.Max(1, targetCatchesToday))
        {
            if (currentDay < totalDays && !quotaMetToday)
            {
                quotaMetToday = true;
                DeadweightHUD.Instance?.ShowNotification($"Day {currentDay} quota complete! Go to your cabin bed to sleep for Day {currentDay + 1}.", 4.0f);
            }
        }

        CatchEntry picked = preRolledEntry ?? PickCatch(wasHallucination);

        if (picked != null)
        {
            FishItemData fishData = ScriptableObject.CreateInstance<FishItemData>();
            fishData.itemName = picked.displayName;
            fishData.itemType = ItemType.Fish;
            fishData.flavorText = picked.flavorText;
            fishData.weightKg = weightKg;
            fishData.isHallucination = wasHallucination;
            fishData.sellValue = Mathf.Max(5, Mathf.RoundToInt(weightKg * (wasHallucination ? 18f : 12f)));
            fishData.caughtOnDay = catchDay;
            DeadweightInventory.Instance?.AddCatch(picked.displayName, picked.flavorText, weightKg, wasHallucination, catchDay, fishData);
            string prefix = wasHallucination ? $"DAY {catchDay} — HALLUCINATION: " : $"DAY {catchDay} — Caught: ";
            DeadweightHUD.Instance?.ShowNotification($"{prefix}{picked.displayName} ({weightKg:0.0} kg)\n<i>{picked.flavorText}</i>", 4.0f);

            // Add fish to hotbar (slots 2-3) so it's visible
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            if (hotbar != null)
            {
                hotbar.AddItem(fishData);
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
                    0.2f);
                if (preview != null) Destroy(preview, 1.5f);
            }
        }

        UpdateUI();

        if (enemySpawner != null && !IsBossCatchReady)
        {
            enemySpawner.OnCatchTriggered(insanity);
        }
    }

    public void SleepToNextDay()
    {
        if (!quotaMetToday || currentDay >= totalDays) return;
        quotaMetToday = false;
        catchesToday = 0;
        currentDay++;
        RollTargetCatchesForCurrentDay();
        UpdateUI();
        TriggerWakeUpForDay(currentDay);
    }

    public void TriggerWakeUpForDay(int day)
    {
        MovePlayerToBedWakePoint();
        DeadweightHUD.Instance?.ShowDayBanner(day);
    }

    public void MovePlayerToBedWakePoint()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        SleepBedZone bed = FindAnyObjectByType<SleepBedZone>();
        if (player == null || bed == null) return;

        // Place character on the bed inside the bedroom waking up
        Vector3 wakePos = bed.transform.position + new Vector3(0f, 0.72f, 0f);
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = wakePos;
        }
        player.transform.position = wakePos;
        player.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
    }

    private void RollTargetCatchesForCurrentDay()
    {
        if (currentDay >= totalDays)
        {
            targetCatchesToday = Mathf.Max(1, lastDayCatches);
        }
        else
        {
            int minC = Mathf.Max(1, minCatchesPerDay);
            int maxC = Mathf.Max(minC, maxCatchesPerDay);
            targetCatchesToday = UnityEngine.Random.Range(minC, maxC + 1);
        }
    }

    public void AddInsanity(float amount)
    {
        if (amount <= 0f || peaceRestored) return;

        insanity = Mathf.Clamp(insanity + amount, 0f, maxInsanity);
        OnInsanityChanged?.Invoke(insanity);
        UpdateUI();

        if (!peakReached && insanity >= maxInsanity)
        {
            peakReached = true;
            OnPeakInsanityReached?.Invoke();
            DeadweightHUD.Instance?.SetObjective("PEAK INSANITY: Something massive lurks under the dock. Cast your line!");
            DeadweightHUD.Instance?.ShowNotification("Something heavy is thrashing beneath the dock...", 4.5f);
        }
    }

    public BossEnemy SpawnBossFromCatch(Vector3 waterPosition, Transform playerTransform)
    {
        if (bossHooked || bossDefeated) return null;
        bossHooked = true;

        Vector3 spawnPos = bossSpawnPoint != null ? bossSpawnPoint.position : waterPosition;
        if (playerTransform != null && bossSpawnPoint == null)
        {
            // Place boss on shoreline/dock edge facing the player
            Vector3 dir = (waterPosition - playerTransform.position);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.1f) dir = playerTransform.forward;
            spawnPos = playerTransform.position + dir.normalized * 6f;
            spawnPos.y = playerTransform.position.y;
        }

        GameObject bossObj = bossPrefab != null
            ? Instantiate(bossPrefab, spawnPos, Quaternion.identity)
            : CreatePlaceholderBoss(spawnPos);

        BossEnemy boss = bossObj.GetComponent<BossEnemy>();
        if (boss == null) boss = bossObj.AddComponent<BossEnemy>();

        DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat the Manifestation (Swap to Rifle [2])");
        DeadweightHUD.Instance?.ShowNotification("IT CAME OUT OF THE WATER!\nSwap to your Rifle [2] and fight!", 4.0f);
        return boss;
    }

    public void NotifyBossDefeated(BossEnemy boss)
    {
        if (bossDefeated) return;
        bossDefeated = true;

        if (enemySpawner != null)
        {
            enemySpawner.ClearAllEnemies();
        }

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
        OnInsanityChanged?.Invoke(insanity);
        OnTruthRevealed?.Invoke();

        DeadweightHUD.Instance?.SetInsanityVisible(false);
        DeadweightHUD.Instance?.UpdateInsanity(insanity, maxInsanity);
        DeadweightHUD.Instance?.SetObjective("Return to the Cabin Basement — Face what you locked away");
        DeadweightHUD.Instance?.ShowNotification("The fog lifts. The basement padlock falls open.", 4.5f);
    }

    private CatchEntry PickCatch(bool hallucination)
    {
        List<CatchEntry> pool = (hallucination && hallucinationCatches.Count > 0) ? hallucinationCatches : normalCatches;
        if (pool == null || pool.Count == 0) return null;
        return pool[UnityEngine.Random.Range(0, pool.Count)];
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

        Transform parent = catchHoldPoint != null ? catchHoldPoint : characterTransform;
        Vector3 localPosition = catchHoldPoint != null
            ? Vector3.zero
            : new Vector3(0f, 1.05f, 0.35f);
        GameObject obj;
        if (entry.previewPrefab != null)
        {
            if (parent != null)
            {
                obj = Instantiate(entry.previewPrefab, parent, false);
                obj.transform.localPosition = localPosition;
                obj.transform.localRotation = Quaternion.identity;
            }
            else
            {
                obj = Instantiate(entry.previewPrefab, worldPos, Quaternion.identity);
            }

            obj.transform.localScale = entry.previewPrefab.transform.localScale * displayScale;
        }
        else
        {
            obj = new GameObject($"CatchPreview_{entry.displayName}");
            if (parent != null)
            {
                obj.transform.SetParent(parent, false);
                obj.transform.localPosition = localPosition;
                obj.transform.localRotation = Quaternion.identity;
            }
            else
            {
                obj.transform.SetPositionAndRotation(worldPos, Quaternion.identity);
            }
            obj.transform.localScale = Vector3.one * displayScale;

            float sizeScale = Mathf.Lerp(0.85f, 1.85f, Mathf.InverseLerp(0.8f, 14.0f, weightKg));

            if (isHallucination)
            {
                GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                core.transform.SetParent(obj.transform, false);
                Destroy(core.GetComponent<Collider>());
                core.transform.localScale = Vector3.one * 0.42f * sizeScale;
                Renderer rend = core.GetComponent<Renderer>();
                if (rend != null) rend.material.color = new Color(0.55f, 0.05f, 0.05f);
            }
            else
            {
                // Fish body
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(obj.transform, false);
                Destroy(body.GetComponent<Collider>());
                body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                body.transform.localScale = new Vector3(0.22f, 0.42f, 0.16f) * sizeScale;
                Renderer br = body.GetComponent<Renderer>();
                if (br != null) br.material.color = new Color(0.42f, 0.65f, 0.78f);

                // Tail fin
                GameObject tail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tail.transform.SetParent(obj.transform, false);
                Destroy(tail.GetComponent<Collider>());
                tail.transform.localPosition = new Vector3(-0.46f * sizeScale, 0f, 0f);
                tail.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                tail.transform.localScale = new Vector3(0.20f, 0.20f, 0.06f) * sizeScale;
                Renderer tr = tail.GetComponent<Renderer>();
                if (tr != null) tr.material.color = new Color(0.30f, 0.50f, 0.65f);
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

    private void ApplyAtmosphereImmediate()
    {
        if (!controlFogAndLighting) return;
        float t = NormalizedInsanity;
        RenderSettings.fogDensity = Mathf.Lerp(calmFogDensity, peakFogDensity, t);
        RenderSettings.fogColor = Color.Lerp(calmFogColor, peakFogColor, t);
        RenderSettings.ambientLight = Color.Lerp(calmAmbientColor, peakAmbientColor, t);
        if (sunOrMoonLight != null)
        {
            sunOrMoonLight.intensity = Mathf.Lerp(calmLightIntensity, peakLightIntensity, t);
        }
    }

    private void UpdateUI()
    {
        DeadweightHUD.Instance?.UpdateDay(currentDay);
        DeadweightHUD.Instance?.SetInsanityVisible(IsInsanityVisible);
        DeadweightHUD.Instance?.UpdateInsanity(insanity, maxInsanity);
        if (!peakReached && !peaceRestored)
        {
            if (quotaMetToday && !IsLastDay)
            {
                DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays}: Quota Complete! Go to your cabin bed to sleep for Day {currentDay + 1}");
            }
            else if (IsInsanityVisible)
            {
                DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays}: Fish at the dock ({catchesToday}/{targetCatchesToday}) — {Mathf.RoundToInt(insanity)}% Insanity");
            }
            else
            {
                DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays}: Catch fish at the dock ({catchesToday}/{targetCatchesToday})");
            }
        }
    }
}
