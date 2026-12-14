using System;
using System.Collections;
using UnityEngine;

public class BlackwaterLoopManager : MonoBehaviour
{
    public enum DayPhase
    {
        Phase1_Fishing,
        Phase2_VoyageBack,
        Phase3_Harbor
    }

    public static BlackwaterLoopManager Instance { get; private set; }

    [Header("5-Day Loop")]
    public int currentDay = 1;
    public int totalDays = 5;
    public DayPhase currentPhase = DayPhase.Phase1_Fishing;

    [Header("Sanity (100% -> 0%)")]
    [Range(0f, 100f)] public float sanity = 100f;
    public float maxSanity = 100f;
    public int sanityPills = 0;
    public int pillsUsedTotal = 0;
    public int pillPrice = 35;
    public float pillRestoreAmount = 10f;

    [Header("HP Pills")]
    public int hpPills = 0;
    public int hpPillPrice = 30;
    public float hpPillRestoreAmount = 30f;

    [Header("Upgrades & Story Unlocks (Day 3+)")]
    public int boatSpotlightLevel = 0; // 0..2, reduces darkness penalty
    public int debtAmount = 300;
    [SerializeField] private bool gunUnlockedFlag = false;
    [SerializeField] private bool pillsUnlockedFlag = false;
    [SerializeField] private bool spotlightUnlockedFlag = false;
    public bool gunUnlocked => gunUnlockedFlag;
    public bool pillsUnlocked => pillsUnlockedFlag;
    public bool spotlightUnlocked => spotlightUnlockedFlag;

    [Header("Phase 2 Voyage")]
    public float voyageDuration = 18f;

    private bool jumpscaredToday;
    private bool blessingUsedToday;
    private Coroutine voyageCoroutine;

    public bool JumpscaredToday => jumpscaredToday;
    public float NormalizedSanityLoss => 1f - Mathf.Clamp01(sanity / Mathf.Max(1f, maxSanity));
    public float NormalizedInsanity => NormalizedSanityLoss;

    public event Action OnStateChanged;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        totalDays = 5;
        pillRestoreAmount = 10f;
    }

    void Start()
    {
        // Enforce Day 1 story state: pills & gun start locked and hidden until Day 3 unlocks
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
        if (day < 3 && !pillsUnlockedFlag)
        {
            sanityPills = 0;
            hpPills = 0;
        }
        if (!gunUnlockedFlag)
        {
            FindAnyObjectByType<HotbarManager>()?.LockRifleInHotbar();
        }

        // Always display the Sanity Pills indicator (icon, count, and [H] keybind) directly on the HUD
        DeadweightHUD.Instance?.SetPillsVisible(true);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.RefreshControlsQuickStrip();
    }

    /// <summary>Day 3 Story Unlock: Rusty Pete gives the player the Hunting Rifle with a camera cutscene.</summary>
    public void UnlockGunFromStory(Transform rustyPeteTransform = null, bool playCutscene = true, Action onComplete = null)
    {
        bool firstTime = !gunUnlockedFlag;
        gunUnlockedFlag = true;

        if (DeadweightInventory.Instance != null && DeadweightInventory.Instance.gunTiers.Count > 0)
        {
            DeadweightInventory.Instance.gunTiers[0].purchased = true;
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        hotbar?.UnlockRifleInHotbar(autoEquip: true);
        if (firstTime) DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.GunUnlockRack, 0.90f);
        OnStateChanged?.Invoke();
        InsanityManager.Instance?.UpdateUI();
        DeadweightAutoSave.SaveCurrentRunIfSafe();

        if (firstTime && playCutscene)
        {
            ItemUnlockCutscene.PlayRifleUnlock(rustyPeteTransform, () =>
            {
                InsanityManager.Instance?.UpdateUI();
                DeadweightHUD.Instance?.ShowNotification(
                    "Hunting Rifle unlocked in Slot [3]! Hold [RMB] to Aim Down Sights (ADS), then [LMB] to fire.",
                    7.2f);
                onComplete?.Invoke();
            });
        }
        else
        {
            onComplete?.Invoke();
        }
    }

    /// <summary>Day 3 Story Unlock: Barnaby unlocks Sanity Pills & HP Pills with a camera cutscene.</summary>
    public void UnlockPillsFromStory(Transform barnabyTransform = null, bool playCutscene = true, Action onComplete = null)
    {
        bool firstTime = !pillsUnlockedFlag;
        pillsUnlockedFlag = true;

        if (firstTime)
        {
            sanityPills = Mathf.Max(1, sanityPills + 1);
            hpPills = Mathf.Max(1, hpPills + 1);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillUnlockShimmer, 0.96f, 0.02f, 0.03f);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillBottleRattle, 0.88f);
        }

        DeadweightHUD.Instance?.SetPillsVisible(true);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.RefreshControlsQuickStrip();
        OnStateChanged?.Invoke();
        InsanityManager.Instance?.UpdateUI();
        DeadweightAutoSave.SaveCurrentRunIfSafe();

        if (firstTime && playCutscene)
        {
            ItemUnlockCutscene.PlaySanityPillsUnlock(barnabyTransform, () =>
            {
                InsanityManager.Instance?.UpdateUI();
                DeadweightHUD.Instance?.ShowNotification(
                    "Sanity Pills [H] & HP Pills [J] unlocked! Barnaby gave you 1 of each to start.",
                    7.2f);
                onComplete?.Invoke();
            });
        }
        else
        {
            onComplete?.Invoke();
        }
    }

    /// <summary>Day 3 Story Unlock: Sister Mara unlocks the Boat Spotlight with a camera cutscene.</summary>
    public void UnlockSpotlightFromStory(Transform sisterMaraTransform = null, bool playCutscene = true, Action onComplete = null)
    {
        bool firstTime = !spotlightUnlockedFlag;
        spotlightUnlockedFlag = true;

        if (firstTime && boatSpotlightLevel < 1)
        {
            boatSpotlightLevel = 1;
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.88f);
        }

        OnStateChanged?.Invoke();
        InsanityManager.Instance?.UpdateUI();
        DeadweightAutoSave.SaveCurrentRunIfSafe();

        if (firstTime && playCutscene)
        {
            ItemUnlockCutscene.PlaySpotlightUnlock(
                sisterMaraTransform,
                onMidIgnite: () =>
                {
                    UpdateSanityVisuals();
                    BoatController.ActiveBoat?.RefreshSpotlightVisuals();
                },
                onCompleted: () =>
                {
                    InsanityManager.Instance?.UpdateUI();
                    DeadweightHUD.Instance?.ShowNotification(
                        "Boat Spotlight Lv.1 unlocked! Talk to Sister Mara again to reinforce it further.",
                        7.2f);
                    onComplete?.Invoke();
                });
        }
        else
        {
            UpdateSanityVisuals();
            BoatController.ActiveBoat?.RefreshSpotlightVisuals();
            onComplete?.Invoke();
        }
    }

    /// <summary>Silently restores unlock flags (used by Day 3 Checkpoint restore & Dev Preview).</summary>
    public void SetStoryUnlocksImmediate(bool gun, bool pills, bool spotlight)
    {
        gunUnlockedFlag = gun;
        pillsUnlockedFlag = pills;
        spotlightUnlockedFlag = spotlight;

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (gunUnlockedFlag) hotbar?.UnlockRifleInHotbar(autoEquip: false);
        else hotbar?.LockRifleInHotbar();

        // Always display the Sanity Pills indicator (icon, count, and [H] keybind) directly on the HUD
        DeadweightHUD.Instance?.SetPillsVisible(true);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.RefreshControlsQuickStrip();
        OnStateChanged?.Invoke();
        DeadweightAutoSave.SaveCurrentRunIfSafe();
    }

    void Update()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay) return;

        // Pop a Sanity Pill with [H] (+10% Sanity)
        if (Input.GetKeyDown(KeyCode.H))
        {
            if (pillsUnlockedFlag) UseSanityPill();
            else DeadweightHUD.Instance?.ShowActionError("Sanity Pills are not unlocked yet — visit Barnaby on Day 3!", 3.0f);
        }

        // Pop an HP Pill with [J] (+30 HP)
        if (Input.GetKeyDown(KeyCode.J))
        {
            if (pillsUnlockedFlag) UseHpPill();
            else DeadweightHUD.Instance?.ShowActionError("HP Pills are not unlocked yet — visit Barnaby on Day 3!", 3.0f);
        }

        // Return to Harbor from active Sunset shift with [V]
        InsanityManager mgr = InsanityManager.Instance;
        bool questActive = mgr == null || mgr.CurrentPhase == InsanityManager.DailyPhase.Sunset_QuestActive;
        if (questActive && currentPhase == DayPhase.Phase1_Fishing && Input.GetKeyDown(KeyCode.V))
        {
            BeginPhase2Voyage(fromJumpscare: false);
        }

        // Sleep shortcut [N] checks for monsters nearby & Foreman Vance turn-in before sleeping
        if (Input.GetKeyDown(KeyCode.N))
        {
            bool monstersNearby = ShadowEnemy.ActiveEnemies.Count > 0 || BossEnemy.ActiveBosses.Count > 0;
            if (monstersNearby)
            {
                DeadweightHUD.Instance?.ShowActionError("You may not rest now, there are monsters nearby", 3.6f);
            }
            else if (mgr != null && mgr.IsReadyToSleep)
            {
                mgr.SleepToNextDay();
            }
            else if (mgr != null && mgr.CanTurnInQuest)
            {
                DeadweightHUD.Instance?.ShowActionError("Report to Foreman Vance before resting", 3.6f);
            }
            else if (mgr != null && mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam)
            {
                DeadweightHUD.Instance?.ShowActionError("It's still morning — talk to Foreman Vance to start your shift first.", 3.2f);
            }
        }
    }

    public void DrainSanity(float amount)
    {
        if (amount <= 0f) return;

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.AddInsanity(amount);
            sanity = InsanityManager.Instance.SanityPercent;
        }
        else
        {
            sanity = Mathf.Clamp(sanity - amount, 0f, maxSanity);
            UpdateSanityVisuals();
        }

        OnStateChanged?.Invoke();

        if (sanity <= 0f)
        {
            int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
            bool bossAlreadyDefeated = InsanityManager.Instance != null && InsanityManager.Instance.IsBossDefeated;
            if (day >= totalDays && !bossAlreadyDefeated)
            {
                TriggerEnding3_OneOfTheDeep();
            }
            else if (currentPhase == DayPhase.Phase1_Fishing)
            {
                TriggerZeroSanityJumpscare();
            }
        }
    }

    public void HandleZeroSanityFromManager()
    {
        sanity = 0f;
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
        bool bossAlreadyDefeated = InsanityManager.Instance != null && InsanityManager.Instance.IsBossDefeated;
        if (day >= totalDays && !bossAlreadyDefeated)
        {
            TriggerEnding3_OneOfTheDeep();
            return;
        }
        if (currentPhase == DayPhase.Phase1_Fishing)
        {
            TriggerZeroSanityJumpscare();
        }
    }

    public void RestoreSanity(float amount)
    {
        if (amount <= 0f) return;

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.RestoreSanity(amount);
            sanity = InsanityManager.Instance.SanityPercent;
        }
        else
        {
            sanity = Mathf.Clamp(sanity + amount, 0f, maxSanity);
            UpdateSanityVisuals();
        }

        OnStateChanged?.Invoke();
    }

    public bool UseSanityPill()
    {
        if (sanityPills <= 0)
        {
            DeadweightHUD.Instance?.ShowNotification("No Sanity Pills left! Buy more from Barnaby.", 2.0f);
            return false;
        }

        float currentSanity = InsanityManager.Instance != null ? InsanityManager.Instance.SanityPercent : sanity;
        if (currentSanity >= maxSanity - 0.1f)
        {
            DeadweightHUD.Instance?.ShowNotification("Your Sanity is already at 100%.", 2.0f);
            return false;
        }

        sanityPills--;
        pillsUsedTotal++;
        RestoreSanity(pillRestoreAmount);
        DeadweightAudioManager.Instance?.OnSanityPillTaken();
        DeadweightVfxManager.Instance?.TriggerSanityPillRelief(1.55f);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.ShowNotification($"Took a Sanity Pill (+{Mathf.RoundToInt(pillRestoreAmount)}% Sanity). Pills left: {sanityPills}", 2.5f);
        return true;
    }

    public bool BuySanityPill()
    {
        int price = GetSanityPillPrice();
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null || inv.money < price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${price} for a Sanity Pill.", 2.0f);
            return false;
        }
        inv.money -= price;
        sanityPills++;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillUnlockShimmer, 0.90f, 0.03f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillBottleRattle, 0.82f);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        DeadweightHUD.Instance?.ShowNotification($"Bought Sanity Pill (${price}). Restores +{Mathf.RoundToInt(pillRestoreAmount)}% Sanity [H].", 2.4f);
        OnStateChanged?.Invoke();
        return true;
    }

    public int GetSanityPillPrice()
    {
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
        return day >= 4 ? pillPrice + 15 : pillPrice;
    }

    public bool UseHpPill()
    {
        if (hpPills <= 0)
        {
            DeadweightHUD.Instance?.ShowNotification("No HP Pills left! Buy more from Barnaby.", 2.0f);
            return false;
        }

        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp == null || hp.IsDead) return false;
        if (hp.CurrentHealth >= hp.maxHealth - 0.1f)
        {
            DeadweightHUD.Instance?.ShowNotification("Your HP is already full.", 2.0f);
            return false;
        }

        hpPills--;
        hp.Heal(hpPillRestoreAmount);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillSwallow, 0.82f);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.ShowNotification($"Took an HP Pill (+{Mathf.RoundToInt(hpPillRestoreAmount)} HP). HP Pills left: {hpPills}", 2.5f);
        OnStateChanged?.Invoke();
        return true;
    }

    public bool BuyHpPill()
    {
        int price = hpPillPrice;
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null || inv.money < price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${price} for an HP Pill.", 2.0f);
            return false;
        }
        inv.money -= price;
        hpPills++;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillUnlockShimmer, 0.90f, 0.03f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.PillBottleRattle, 0.82f);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        DeadweightHUD.Instance?.ShowNotification($"Bought HP Pill (${price}). Restores +{Mathf.RoundToInt(hpPillRestoreAmount)} HP [J].", 2.4f);
        OnStateChanged?.Invoke();
        return true;
    }

    public bool UpgradeSpotlight()
    {
        int cost = boatSpotlightLevel == 0 ? 75 : 160;
        if (boatSpotlightLevel >= 2)
        {
            DeadweightHUD.Instance?.ShowNotification("Boat Spotlight is already max level.", 2.0f);
            return false;
        }
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null || inv.money < cost)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${cost} to upgrade Boat Spotlight.", 2.0f);
            return false;
        }
        inv.money -= cost;
        boatSpotlightLevel++;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.90f);
        DeadweightAchievementManager.GetOrCreate()?.RecordSpotlightUpgraded(boatSpotlightLevel);
        BoatController.ActiveBoat?.RefreshSpotlightVisuals();
        UpdateSanityVisuals();
        DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        string benefits = boatSpotlightLevel >= 2
            ? "Beam reaches 68m, cuts fog/darkness -44%, lowers boat sanity drain -30%, & slows shadows in its beam!"
            : "Beam reaches 44m, cuts fog/darkness -22%, lowers boat sanity drain -15%, & slows shadows in its beam!";
        DeadweightHUD.Instance?.ShowNotification($"Boat Spotlight upgraded to Lv.{boatSpotlightLevel}! {benefits}", 4.5f);
        return true;
    }

    public void TrySisterMaraBlessing()
    {
        if (blessingUsedToday)
        {
            DeadweightHUD.Instance?.ShowNotification("Sister Mara: \"Rest now. I can only bless you once a day.\"", 2.5f);
            return;
        }
        blessingUsedToday = true;
        RestoreSanity(20f);
        DeadweightAchievementManager.GetOrCreate()?.RecordSisterMaraBlessing();
        DeadweightHUD.Instance?.ShowNotification("Sister Mara prays for calm waters (+20% Sanity).", 2.8f);
    }

    private void TriggerZeroSanityJumpscare()
    {
        jumpscaredToday = true;
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
        if (day >= totalDays)
        {
            TriggerEnding3_OneOfTheDeep();
            return;
        }

        // Day 1-2 (before gun is obtained on Day 3): sudden fast on-screen jumpscare with ZERO HP loss and NO swimming enemy!
        if (day <= 2 || !gunUnlockedFlag)
        {
            Day2ScreenJumpscare.Trigger(
                duration: 0.62f,
                customWhisper: "0% SANITY! SOMETHING FLASHED RIGHT IN FRONT OF YOU!\nNo wound... just terror. Return to Blackwater Harbor!",
                intensity: 1.15f);
            BeginPhase2Voyage(fromJumpscare: true);
            return;
        }

        DeadweightHUD.Instance?.TriggerDamageFlash();
        DeadweightHUD.Instance?.ShowNotification("0% SANITY! SOMETHING LUNGED AT THE BOAT!\nForced into the Voyage Back with low visibility!", 4.0f);
        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null) hp.TakeDamage(16f);
        BeginPhase2Voyage(fromJumpscare: true);
    }

    public void StopActiveVoyage()
    {
        if (voyageCoroutine != null)
        {
            StopCoroutine(voyageCoroutine);
            voyageCoroutine = null;
        }
    }

    public void BeginPhase2Voyage(bool fromJumpscare)
    {
        if (currentPhase != DayPhase.Phase1_Fishing) return;
        currentPhase = DayPhase.Phase2_VoyageBack;
        StopActiveVoyage();
        voyageCoroutine = StartCoroutine(VoyageBackRoutine(fromJumpscare));
    }

    private IEnumerator VoyageBackRoutine(bool fromJumpscare)
    {
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : currentDay;
        int startDay = day;
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();

        if (day <= 1)
        {
            DeadweightHUD.Instance?.SetObjective("Night Voyage: Calm waters — Returning to Blackwater Harbor...");
            yield return new WaitForSeconds(3.0f);
        }
        else if (day == 2 || !gunUnlockedFlag)
        {
            // Day 2: Tense return with NO swimming chase — optional single fast on-screen jumpscare flash only
            if (spawner != null) spawner.ClearAllEnemies();
            DeadweightHUD.Instance?.SetObjective("Night Voyage: Something watches from the dark water — Return to Blackwater Harbor!");
            yield return new WaitForSeconds(1.8f);
            if (!fromJumpscare && spawner != null && spawner.enableDay2JumpscareApparitions && sanity < 75f)
            {
                Day2ScreenJumpscare.Trigger(0.54f, null, 1.0f);
            }
            yield return new WaitForSeconds(2.2f);
            if (spawner != null) spawner.ClearAllEnemies();
        }
        else
        {
            bool bossActive = InsanityManager.Instance != null && (InsanityManager.Instance.IsBossActive || InsanityManager.Instance.IsBossCatchReady);
            if (bossActive)
            {
                DeadweightHUD.Instance?.SetObjective("SURVIVE & FIGHT: Defeat The Drowning Echo!");
                yield return new WaitForSeconds(2.0f);
            }
            else
            {
                // Shift sky & lighting to Night so Night Ambush genuinely looks dark and eerie
                InsanityManager.Instance?.SetNightAmbushAtmosphere();
                DeadweightMenuLobby.DifficultyTier diff = DeadweightMenuLobby.ActiveDifficulty;
                int monsterCount;
                if (diff == DeadweightMenuLobby.DifficultyTier.Story)
                {
                    monsterCount = (fromJumpscare && day >= 4) ? 2 : 1;
                }
                else if (day == 3)
                {
                    monsterCount = (sanity < 50f || fromJumpscare) ? 2 : 1;
                    if (diff == DeadweightMenuLobby.DifficultyTier.Nightmare) monsterCount = Mathf.Min(3, monsterCount + 1);
                }
                else
                {
                    // Day 4+: GDD "Escalated Ambush. Low Sanity spawns 2 to 3+ monsters"
                    monsterCount = (sanity < 45f || fromJumpscare) ? 3 : 2;
                    if (diff == DeadweightMenuLobby.DifficultyTier.Nightmare) monsterCount = Mathf.Min(4, monsterCount + 1);
                }

                DeadweightHUD.Instance?.SetObjective($"Night Ambush: Survive the Voyage Back! ({monsterCount} shadows lurking)");

                // Stagger water spawns so shadows emerge steadily instead of dumping all at once on frame 1
                int spawned = 0;
                float nextWaveSpawnTimer = 0f;
                float staggerDelay = Mathf.Clamp(voyageDuration / Mathf.Max(2, monsterCount + 1), 3.0f, 5.2f);
                float timer = voyageDuration;

                while (timer > 0f)
                {
                    if ((InsanityManager.Instance != null && InsanityManager.Instance.currentDay != startDay)
                        || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive))
                    {
                        voyageCoroutine = null;
                        yield break;
                    }

                    if (spawner != null && spawned < monsterCount && nextWaveSpawnTimer <= 0f && timer > 4.0f)
                    {
                        spawner.SpawnEnemy();
                        spawned++;
                        nextWaveSpawnTimer = staggerDelay;
                    }

                    timer -= Time.deltaTime;
                    nextWaveSpawnTimer -= Time.deltaTime;
                    DeadweightHUD.Instance?.SetObjective($"Night Ambush: Survive the Voyage Back! ({Mathf.Max(0, Mathf.CeilToInt(timer))}s)");
                    yield return null;
                }

                if (spawner != null) spawner.ClearAllEnemies();
            }
        }

        voyageCoroutine = null;
        if (InsanityManager.Instance != null && InsanityManager.Instance.currentDay != startDay)
        {
            yield break;
        }
        EnterPhase3Harbor(fromJumpscare);
    }

    public void EnterPhase3Harbor(bool fromJumpscare = false)
    {
        currentPhase = DayPhase.Phase3_Harbor;
        InsanityManager mgr = InsanityManager.Instance;
        if (fromJumpscare && mgr != null)
        {
            mgr.NotifyZeroSanityFallback();
        }

        int day = mgr != null ? mgr.currentDay : currentDay;
        // Standalone fallback only: when InsanityManager is active, Ending 1 finishes at the Basement Door
        // and Ending 2 triggers immediately on Boss defeat with Sanity < 50%.
        if (mgr == null && day >= totalDays)
        {
            EvaluateFinalEnding();
            return;
        }

        if (mgr != null && (mgr.IsPeaceRestored || mgr.IsBossDefeated))
        {
            mgr.UpdateUI();
            OnStateChanged?.Invoke();
            return;
        }

        if (mgr != null && mgr.CanTurnInQuest)
        {
            DeadweightHUD.Instance?.ShowNotification("Docked at Blackwater Harbor. Report to Foreman Vance by the pier to turn in your shift!", 4.5f);
            mgr.UpdateUI();
        }
        else
        {
            DeadweightHUD.Instance?.ShowNotification("Docked at Blackwater Harbor. Finish your quota or visit Barnaby, Pete, and Mara.", 4.0f);
            mgr?.UpdateUI();
        }
        OnStateChanged?.Invoke();
    }

    public void AdvanceToNextDay()
    {
        // Route through InsanityManager so the cabin sleep animation & +20 HP regen always play
        if (InsanityManager.Instance != null)
        {
            if (InsanityManager.Instance.IsReadyToSleep)
            {
                InsanityManager.Instance.SleepToNextDay();
            }
            return;
        }

        if (currentDay >= totalDays)
        {
            EvaluateFinalEnding();
            return;
        }
        currentDay++;
        currentPhase = DayPhase.Phase1_Fishing;
        jumpscaredToday = false;
        blessingUsedToday = false;
        BoatController.ActiveBoat?.ResetDailyObjectiveState();
        UpdateSanityVisuals();
        DeadweightHUD.Instance?.UpdateDay(currentDay);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateHpPills(hpPills);
        DeadweightHUD.Instance?.ShowDayBanner(currentDay);
        OnStateChanged?.Invoke();
    }

    public void ResetDailyFlags()
    {
        StopActiveVoyage();
        jumpscaredToday = false;
        blessingUsedToday = false;
        currentPhase = DayPhase.Phase1_Fishing;
    }

    public void EvaluateFinalEnding()
    {
        float finalSanity = InsanityManager.Instance != null ? InsanityManager.Instance.FinalEndingSanityPercent : sanity;
        if (finalSanity <= 0f)
        {
            TriggerEnding3_OneOfTheDeep();
        }
        else if (finalSanity >= 50f)
        {
            TriggerEnding1_ClearWaters();
        }
        else
        {
            TriggerEnding2_ThePillsLie();
        }
    }

    public void TriggerEnding1_ClearWaters()
    {
        BasementDoor door = FindAnyObjectByType<BasementDoor>();
        GameFlowManager.Instance?.TriggerGraveEnding(
            "ENDING 1: CLEAR WATERS",
            "After the truth of your guilt and the basement is laid to rest, she gently disappears from the water.\n\n" +
            "Standing at your family's grave with fresh flowers in hand, the dark fog finally lifts and you smile peacefully at them.",
            door != null ? door.graveCameraViewPoint : null);
    }

    public void TriggerEnding2_ThePillsLie()
    {
        GameFlowManager.Instance?.TriggerPillsLieEnding(
            "ENDING 2: THE PILL'S LIE",
            "You survive the fight, but your mind refuses to let go of the guilt. The next morning, the sun is shining and the dock looks peaceful.\n\n" +
            "You pop one last Sanity Pill. For a split second, the sunlight flickers out—the pier is rotting, the water is black, and an open front door flashes in your mind. " +
            "You swallow hard, force a smile at the empty dock, and step back onto your boat.");
    }

    public void TriggerEnding3_OneOfTheDeep()
    {
        StopActiveVoyage();
        GameFlowManager.Instance?.TriggerConsumedByTheDeepEnding(
            "ENDING 3: CONSUMED BY THE DEEP",
            "Your boat drifts back to the pier at dawn, engine dead, hull scarred. The tackle box is empty, and your gun lies rusted on the floorboards. There is no sign of you.\n\n" +
            "At the edge of the dock, the Boy in the yellow raincoat looks down into the black water, smiles, and waves.\n" +
            "\"Don't worry,\" he whispers to the ripples. \"He's with them now.\"");
    }

    public void UpdateSanityVisuals()
    {
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.UpdateUI();
            return;
        }
        float effectiveLoss = Mathf.Max(0f, NormalizedSanityLoss - boatSpotlightLevel * 0.22f);
        bool showSanity = currentDay >= 2 || sanity < maxSanity - 0.5f;
        DeadweightHUD.Instance?.SetSanityVisible(showSanity);
        DeadweightHUD.Instance?.UpdateSanity(sanity, maxSanity, effectiveLoss);
    }
}
