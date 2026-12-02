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

    [Header("7-Day Loop")]
    public int currentDay = 1;
    public int totalDays = 7;
    public DayPhase currentPhase = DayPhase.Phase1_Fishing;

    [Header("Sanity (100% -> 0%)")]
    [Range(0f, 100f)] public float sanity = 100f;
    public float maxSanity = 100f;
    public int sanityPills = 1;
    public int pillsUsedTotal = 0;
    public int pillPrice = 35;
    public float pillRestoreAmount = 30f;

    [Header("Upgrades & Debt")]
    public int boatSpotlightLevel = 0; // 0..2, reduces darkness penalty
    public int debtAmount = 300;
    public bool gunUnlocked => currentDay >= 3;
    public bool pillsUnlocked => currentDay >= 3;

    [Header("Phase 2 Voyage")]
    public float voyageDuration = 18f;

    private bool jumpscaredToday;
    private bool blessingUsedToday;
    private Coroutine voyageCoroutine;

    public bool JumpscaredToday => jumpscaredToday;
    public float NormalizedInsanity => 1f - Mathf.Clamp01(sanity / Mathf.Max(1f, maxSanity));

    public event Action OnStateChanged;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;

        // Pop a Sanity Pill with [H]
        if (Input.GetKeyDown(KeyCode.H))
        {
            UseSanityPill();
        }

        // Return to Harbor from Phase 1 with [V]
        if (currentPhase == DayPhase.Phase1_Fishing && Input.GetKeyDown(KeyCode.V))
        {
            BeginPhase2Voyage(fromJumpscare: false);
        }

        // Sleep / advance to next day from Phase 3 Harbor Night with [N]
        if (currentPhase == DayPhase.Phase3_Harbor && Input.GetKeyDown(KeyCode.N))
        {
            AdvanceToNextDay();
        }
    }

    public void DrainSanity(float amount)
    {
        if (amount <= 0f) return;
        sanity = Mathf.Clamp(sanity - amount, 0f, maxSanity);
        UpdateSanityVisuals();
        OnStateChanged?.Invoke();

        if (sanity <= 0f && currentPhase == DayPhase.Phase1_Fishing)
        {
            TriggerZeroSanityJumpscare();
        }
    }

    public void RestoreSanity(float amount)
    {
        sanity = Mathf.Clamp(sanity + amount, 0f, maxSanity);
        UpdateSanityVisuals();
        OnStateChanged?.Invoke();
    }

    public bool UseSanityPill()
    {
        if (sanityPills <= 0)
        {
            DeadweightHUD.Instance?.ShowNotification("No Sanity Pills left! Buy more from Barnaby.", 2.0f);
            return false;
        }
        sanityPills--;
        pillsUsedTotal++;
        RestoreSanity(pillRestoreAmount);
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.ShowNotification($"Took a Sanity Pill (+{Mathf.RoundToInt(pillRestoreAmount)}% Sanity). Pills left: {sanityPills}", 2.5f);
        return true;
    }

    public bool BuySanityPill()
    {
        int price = currentDay >= 5 ? pillPrice + 20 : pillPrice;
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null || inv.money < price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${price} for a Sanity Pill.", 2.0f);
            return false;
        }
        inv.money -= price;
        sanityPills++;
        DeadweightHUD.Instance?.UpdateSanityPills(sanityPills);
        DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        DeadweightHUD.Instance?.ShowNotification($"Bought Sanity Pill (${price}). Press [H] to use.", 2.4f);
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
        UpdateSanityVisuals();
        DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        DeadweightHUD.Instance?.ShowNotification($"Boat Spotlight upgraded to Lv.{boatSpotlightLevel}!", 2.5f);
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
        DeadweightHUD.Instance?.ShowNotification("Sister Mara prays for calm waters (+20% Sanity).", 2.8f);
    }

    private void TriggerZeroSanityJumpscare()
    {
        jumpscaredToday = true;
        if (currentDay >= totalDays)
        {
            TriggerEnding3_OneOfTheDeep();
            return;
        }

        DeadweightHUD.Instance?.TriggerDamageFlash();
        DeadweightHUD.Instance?.ShowNotification("0% SANITY! SOMETHING LUNGED AT THE BOAT!\nForced into the Voyage Back with low visibility!", 4.0f);
        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null) hp.TakeDamage(20f);
        BeginPhase2Voyage(fromJumpscare: true);
    }

    public void BeginPhase2Voyage(bool fromJumpscare)
    {
        if (currentPhase != DayPhase.Phase1_Fishing) return;
        currentPhase = DayPhase.Phase2_VoyageBack;
        if (voyageCoroutine != null) StopCoroutine(voyageCoroutine);
        voyageCoroutine = StartCoroutine(VoyageBackRoutine(fromJumpscare));
    }

    private IEnumerator VoyageBackRoutine(bool fromJumpscare)
    {
        if (currentDay == 1)
        {
            DeadweightHUD.Instance?.SetObjective("Phase 2: Calm waters — Returning to Blackwater Harbor...");
            yield return new WaitForSeconds(3.0f);
        }
        else if (currentDay == 2)
        {
            DeadweightHUD.Instance?.SetObjective("Phase 2: Fins circle your boat in the dark water...");
            yield return new WaitForSeconds(5.0f);
        }
        else
        {
            int monsterCount = sanity < 35f ? 3 : (sanity < 65f ? 2 : 1);
            if (fromJumpscare) monsterCount++;
            DeadweightHUD.Instance?.SetObjective($"Phase 2: Survive the Voyage Back! ({monsterCount} monsters lurking)");

            EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
            if (spawner != null)
            {
                for (int i = 0; i < monsterCount; i++)
                {
                    spawner.SpawnEnemy();
                }
            }

            float timer = voyageDuration;
            while (timer > 0f)
            {
                timer -= Time.deltaTime;
                DeadweightHUD.Instance?.SetObjective($"Phase 2: Survive the Voyage Back! ({Mathf.CeilToInt(timer)}s)");
                yield return null;
            }

            if (spawner != null) spawner.ClearAllEnemies();
        }

        EnterPhase3Harbor();
    }

    public void EnterPhase3Harbor()
    {
        currentPhase = DayPhase.Phase3_Harbor;
        if (currentDay >= totalDays)
        {
            EvaluateFinalEnding();
            return;
        }

        DeadweightHUD.Instance?.SetObjective($"Phase 3 (Harbor Night): Sell fish, buy pills/upgrades, or Sleep for Day {currentDay + 1} [N]");
        DeadweightHUD.Instance?.ShowNotification("Docked at Blackwater Harbor. Visit Barnaby, Pete, Mara, or Sleep [N].", 4.0f);
        OnStateChanged?.Invoke();
    }

    public void AdvanceToNextDay()
    {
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
        DeadweightHUD.Instance?.ShowDayBanner(currentDay);
        DeadweightHUD.Instance?.SetObjective($"Day {currentDay}/{totalDays} (Fishing): Board boat [E], sail to Deep Water, stop & fish [LMB].");
        OnStateChanged?.Invoke();
    }

    public void EvaluateFinalEnding()
    {
        int money = DeadweightInventory.Instance != null ? DeadweightInventory.Instance.money : 0;
        if (sanity > 50f && money >= debtAmount && pillsUsedTotal <= 4)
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
        GameFlowManager.Instance?.TriggerEnding(
            "ENDING 1: CLEAR WATERS",
            "Day 8.\n\nWhen your boat touches the pier, the black water behind you is gone—replaced by calm, sunlit waves.\n" +
            "You drop the heavy sack of coins onto Barnaby's counter. He slides your debt ledger across the wood, stamped PAID.\n" +
            "Whatever sleeps beneath the lake, it didn't get you.");
    }

    public void TriggerEnding2_ThePillsLie()
    {
        GameFlowManager.Instance?.TriggerEnding(
            "ENDING 2: THE PILL'S LIE",
            "Day 8.\n\nYou paid the debt. You survived the seven nights. You reach into your pocket and pop one last pill.\n" +
            "For a split second—just before the medicine kicks in—the sunlight flickers out. Barnaby's shop is boarded up and abandoned.\n" +
            "Beneath the black water, dozens of glowing eyes are staring right at you. After all... the fishing is great today.");
    }

    public void TriggerEnding3_OneOfTheDeep()
    {
        GameFlowManager.Instance?.TriggerGameOver(
            "ENDING 3: ONE OF THE DEEP\n\nDay 8.\nYour boat drifts back to the pier at dawn, engine dead, hull covered in claw marks.\n" +
            "At the edge of the dock, the Boy in the yellow raincoat looks down into the black water, smiles, and waves.\n" +
            "\"Don't worry,\" he whispers to the ripples. \"Another boat will come tomorrow.\"");
    }

    private void UpdateSanityVisuals()
    {
        // Spotlight reduces the darkness penalty
        float effectiveInsanity = Mathf.Max(0f, NormalizedInsanity - boatSpotlightLevel * 0.22f);
        DeadweightHUD.Instance?.UpdateInsanity(effectiveInsanity * 100f, 100f);
    }
}
