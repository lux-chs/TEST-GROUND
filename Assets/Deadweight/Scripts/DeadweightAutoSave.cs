using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Silent automatic save & resume system for Deadweight (persisted via PlayerPrefs JSON for Windows & WebGL).
/// Saves automatically at key milestones, periodically during active gameplay, on pause/quit, and on app focus loss—
/// with zero manual Save button required.
/// </summary>
public class DeadweightAutoSave : MonoBehaviour
{
    private const string SaveKey = "Deadweight_AutoSave_V1";
    private const float AutoSaveIntervalSeconds = 12f;

    public static DeadweightAutoSave Instance { get; private set; }
    public static bool PendingAutoSaveRestore { get; set; }

    [Serializable]
    public class SavedFishRecord
    {
        public string itemName;
        public string flavorText;
        public float weightKg;
        public int rarity;
        public bool isHallucination;
        public int sellValue;
        public int caughtOnDay;
    }

    [Serializable]
    public class AutoSaveData
    {
        public int version = 1;
        public int difficulty = 1;
        public int currentDay = 1;
        public int dailyPhase = 0; // InsanityManager.DailyPhase
        public int catchesToday = 0;
        public int targetCatchesToday = 5;
        public int totalCatches = 0;
        public bool quotaMetToday;
        public bool questTurnedInToday;
        public float insanity = 0f;
        public bool bossDefeated;
        public bool peaceRestored;

        public int money = 0;
        public int equippedRodTier = 0;
        public int equippedGunTier = 0;
        public List<bool> rodPurchased = new List<bool>();
        public List<bool> gunPurchased = new List<bool>();
        public bool hasReinforcedTackle;
        public bool hasHollowPointShells;
        public bool hasHeavyRaincoat;

        public int sanityPills = 0;
        public int hpPills = 0;
        public int pillsUsedTotal = 0;
        public int boatSpotlightLevel = 0;
        public bool gunUnlocked;
        public bool pillsUnlocked;
        public bool spotlightUnlocked;

        public List<SavedFishRecord> caughtItems = new List<SavedFishRecord>();
        public List<SavedFishRecord> storedFish = new List<SavedFishRecord>();

        public float playerHealth = 100f;
        public Vector3 playerPos;
        public float playerYaw;
        public bool hasPlayerPos;

        public int coolerState = 0; // FishBoxChest.BoxState
        public Vector3 coolerPos;
        public bool hasCoolerPos;

        public Vector3 boatPos;
        public float boatYaw;
        public bool hasBoatPos;
        public bool playerAboardBoat;
    }

    private float nextPeriodicSaveTime;
    private float lastSaveRealtime = -999f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Instance = null;
        PendingAutoSaveRestore = false;
    }

    public static DeadweightAutoSave GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightAutoSave existing = FindAnyObjectByType<DeadweightAutoSave>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("Deadweight_AutoSave");
        Instance = go.AddComponent<DeadweightAutoSave>();
        return Instance;
    }

    public static bool HasSavedRun
    {
        get
        {
            if (!PlayerPrefs.HasKey(SaveKey)) return false;
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            return !string.IsNullOrEmpty(json) && json.Length > 10;
        }
    }

    public static AutoSaveData PeekSavedData()
    {
        if (!HasSavedRun) return null;
        try
        {
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return null;
            return JsonUtility.FromJson<AutoSaveData>(json);
        }
        catch
        {
            return null;
        }
    }

    public static void ClearSavedRun()
    {
        PendingAutoSaveRestore = false;
        if (PlayerPrefs.HasKey(SaveKey))
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        nextPeriodicSaveTime = Time.unscaledTime + AutoSaveIntervalSeconds;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextPeriodicSaveTime) return;
        nextPeriodicSaveTime = Time.unscaledTime + AutoSaveIntervalSeconds;
        SaveCurrentRunIfSafe();
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            SaveCurrentRunIfSafe(forceImmediate: true);
        }
    }

    private void OnApplicationQuit()
    {
        SaveCurrentRunIfSafe(forceImmediate: true);
    }

    /// <summary>
    /// Saves the active gameplay run automatically if the player is in a valid playable state.
    /// Never overwrites a valid save while on Main Menu, Lobby, dead, or during an ending screen.
    /// </summary>
    public static void SaveCurrentRunIfSafe(bool forceImmediate = false)
    {
        GameFlowManager flow = GameFlowManager.Instance;
        if (flow == null) return;
        if (flow.CurrentState != GameFlowManager.GameState.Playing &&
            flow.CurrentState != GameFlowManager.GameState.Paused)
        {
            return;
        }

        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen) return;
        if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying) return;
        if (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying) return;
        if (BasementDoor.IsAnyCutscenePlaying) return;

        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null && hp.IsDead) return;

        DeadweightAutoSave inst = Instance;
        if (!forceImmediate && inst != null && Time.unscaledTime - inst.lastSaveRealtime < 1.2f)
        {
            return;
        }

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null) return;

        // Avoid saving mid-bed-sleep coroutine or mid-sunset-fade
        if (mgr.IsBedSequenceActive || mgr.CurrentPhase == InsanityManager.DailyPhase.TransitioningToSunset)
        {
            return;
        }

        AutoSaveData data = new AutoSaveData
        {
            version = 1,
            difficulty = (int)DeadweightMenuLobby.ActiveDifficulty,
            currentDay = Mathf.Clamp(mgr.currentDay, 1, Mathf.Max(1, mgr.totalDays)),
            dailyPhase = (int)mgr.CurrentPhase,
            catchesToday = mgr.CatchesToday,
            targetCatchesToday = mgr.TargetCatchesToday,
            totalCatches = mgr.TotalCatches,
            quotaMetToday = mgr.IsQuotaMetToday,
            questTurnedInToday = mgr.IsQuestTurnedInToday,
            insanity = mgr.insanity,
            bossDefeated = mgr.IsBossDefeated,
            peaceRestored = mgr.IsPeaceRestored
        };

        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv != null)
        {
            data.money = inv.money;
            data.equippedRodTier = inv.equippedRodTier;
            data.equippedGunTier = inv.equippedGunTier;
            for (int i = 0; i < inv.rodTiers.Count; i++)
            {
                data.rodPurchased.Add(inv.rodTiers[i] != null && inv.rodTiers[i].purchased);
            }
            for (int i = 0; i < inv.gunTiers.Count; i++)
            {
                data.gunPurchased.Add(inv.gunTiers[i] != null && inv.gunTiers[i].purchased);
            }
            data.hasReinforcedTackle = inv.hasReinforcedTackle;
            data.hasHollowPointShells = inv.hasHollowPointShells;
            data.hasHeavyRaincoat = inv.hasHeavyRaincoat;

            foreach (DeadweightInventory.CaughtItem c in inv.CaughtItems)
            {
                if (c == null) continue;
                data.caughtItems.Add(ToSavedFish(c));
            }
            foreach (DeadweightInventory.CaughtItem s in inv.StoredFish)
            {
                if (s == null) continue;
                data.storedFish.Add(ToSavedFish(s));
            }
        }

        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null)
        {
            data.sanityPills = loop.sanityPills;
            data.hpPills = loop.hpPills;
            data.pillsUsedTotal = loop.pillsUsedTotal;
            data.boatSpotlightLevel = loop.boatSpotlightLevel;
            data.gunUnlocked = loop.gunUnlocked;
            data.pillsUnlocked = loop.pillsUnlocked;
            data.spotlightUnlocked = loop.spotlightUnlocked;
        }

        if (hp != null)
        {
            data.playerHealth = hp.CurrentHealth;
        }

        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null)
        {
            data.boatPos = boat.transform.position;
            data.boatYaw = boat.transform.eulerAngles.y;
            data.hasBoatPos = true;
            data.playerAboardBoat = boat.IsPlayerAboard;
        }

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>(FindObjectsInactive.Include);
        if (player != null)
        {
            // Never save a deep-water swimming position where the player would drown on reload
            if (PlayerWaterSwimming.IsPlayerSwimming || player.transform.position.y < -1.5f)
            {
                data.playerPos = CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.HasMainDoor
                    ? CabinNavigationGrid.MainDoorOutsideApproachWorld
                    : new Vector3(0f, 0.56f, 10.5f);
                data.playerYaw = 0f;
                data.hasPlayerPos = true;
                data.playerAboardBoat = false;
            }
            else
            {
                data.playerPos = player.transform.position;
                data.playerYaw = player.transform.eulerAngles.y;
                data.hasPlayerPos = true;
            }
        }

        FishBoxChest cooler = FishBoxChest.Instance != null ? FishBoxChest.Instance : FindAnyObjectByType<FishBoxChest>();
        if (cooler != null)
        {
            data.coolerState = (int)cooler.CurrentState;
            data.coolerPos = cooler.transform.position;
            data.hasCoolerPos = true;
        }

        try
        {
            string json = JsonUtility.ToJson(data);
            PlayerPrefs.SetString(SaveKey, json);
            PlayerPrefs.Save();
            if (inst != null) inst.lastSaveRealtime = Time.unscaledTime;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DeadweightAutoSave] Failed to persist autosave: {ex.Message}");
        }
    }

    public static bool ApplySavedRunToScene()
    {
        PendingAutoSaveRestore = false;
        AutoSaveData data = PeekSavedData();
        if (data == null) return false;

        // 1. Restore inventory, money, gear, perks, caught & stored fish
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv != null)
        {
            inv.money = Mathf.Max(0, data.money);
            for (int i = 0; i < inv.rodTiers.Count && i < data.rodPurchased.Count; i++)
            {
                if (inv.rodTiers[i] != null) inv.rodTiers[i].purchased = data.rodPurchased[i];
            }
            for (int i = 0; i < inv.gunTiers.Count && i < data.gunPurchased.Count; i++)
            {
                if (inv.gunTiers[i] != null) inv.gunTiers[i].purchased = data.gunPurchased[i];
            }

            inv.hasReinforcedTackle = data.hasReinforcedTackle;
            inv.hasHollowPointShells = data.hasHollowPointShells;
            inv.hasHeavyRaincoat = data.hasHeavyRaincoat;

            inv.EquipRod(Mathf.Clamp(data.equippedRodTier, 0, Mathf.Max(0, inv.rodTiers.Count - 1)));
            inv.EquipGun(Mathf.Clamp(data.equippedGunTier, 0, Mathf.Max(0, inv.gunTiers.Count - 1)));
            inv.ApplyOwnedPerks(grantHeavyRaincoatHeal: false);

            var caughtList = new List<DeadweightInventory.CaughtItem>(data.caughtItems.Count);
            for (int i = 0; i < data.caughtItems.Count; i++)
            {
                caughtList.Add(FromSavedFish(data.caughtItems[i]));
            }
            inv.RestoreCaughtItemsSnapshot(caughtList);

            var storedList = new List<DeadweightInventory.CaughtItem>(data.storedFish.Count);
            for (int i = 0; i < data.storedFish.Count; i++)
            {
                storedList.Add(FromSavedFish(data.storedFish[i]));
            }
            inv.RestoreStoredFishSnapshot(storedList);
            DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        }

        // 2. Restore BlackwaterLoopManager unlocks, pills, spotlight
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null)
        {
            loop.currentDay = Mathf.Clamp(data.currentDay, 1, loop.totalDays);
            loop.sanityPills = Mathf.Max(0, data.sanityPills);
            loop.hpPills = Mathf.Max(0, data.hpPills);
            loop.pillsUsedTotal = Mathf.Max(0, data.pillsUsedTotal);
            loop.boatSpotlightLevel = Mathf.Clamp(data.boatSpotlightLevel, 0, 2);
            loop.ResetDailyFlags();
            loop.SetStoryUnlocksImmediate(data.gunUnlocked, data.pillsUnlocked, data.spotlightUnlocked);
        }

        // 3. Restore InsanityManager day, phase, quota, sanity, boss/peace flags
        InsanityManager mgr = InsanityManager.Instance;
        if (mgr != null)
        {
            InsanityManager.DailyPhase restoredPhase = Enum.IsDefined(typeof(InsanityManager.DailyPhase), data.dailyPhase)
                ? (InsanityManager.DailyPhase)data.dailyPhase
                : InsanityManager.DailyPhase.Morning_FreeRoam;
            if (restoredPhase == InsanityManager.DailyPhase.TransitioningToSunset)
            {
                restoredPhase = InsanityManager.DailyPhase.Sunset_QuestActive;
            }

            mgr.RestoreFromAutoSave(
                day: data.currentDay,
                phase: restoredPhase,
                catchesTodayVal: data.catchesToday,
                targetCatchesTodayVal: data.targetCatchesToday,
                totalCatchesVal: data.totalCatches,
                quotaMet: data.quotaMetToday,
                questTurnedIn: data.questTurnedInToday,
                insanityVal: data.insanity,
                bossDefeatedFlag: data.bossDefeated,
                peaceRestoredFlag: data.peaceRestored);
        }

        // 4. Unlock basement door if boss was already defeated with peace restored
        BasementDoor basementDoor = FindAnyObjectByType<BasementDoor>();
        if (basementDoor != null && data.peaceRestored)
        {
            basementDoor.UnlockDoor();
        }

        // 5. Restore Player Health, Position, Boat & Fish Cooler state
        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null)
        {
            hp.ReviveForDevPreview();
            float targetHp = Mathf.Clamp(data.playerHealth, 15f, hp.maxHealth);
            float deficit = hp.CurrentHealth - targetHp;
            if (deficit > 0.5f) hp.TakeDamage(deficit);
        }

        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null && data.hasBoatPos)
        {
            boat.TeleportBoat(data.boatPos, data.boatYaw);
            boat.RefreshSpotlightVisuals();
        }

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>(FindObjectsInactive.Include);
        if (player != null && data.hasPlayerPos)
        {
            Vector3 restorePos = data.playerPos;
            if (!data.playerAboardBoat &&
                Physics.Raycast(restorePos + Vector3.up * 2.2f, Vector3.down, out RaycastHit hit, 6.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                restorePos.y = hit.point.y + 0.06f;
            }

            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = restorePos;
            }
            player.transform.SetPositionAndRotation(restorePos, Quaternion.Euler(0f, data.playerYaw, 0f));
            Physics.SyncTransforms();

            ThirdPersonOrbitCamBasic orbit = Camera.main != null ? Camera.main.GetComponent<ThirdPersonOrbitCamBasic>() : null;
            if (orbit != null)
            {
                orbit.SetAngles(data.playerYaw, -8f);
            }
        }

        FishBoxChest cooler = FishBoxChest.Instance != null ? FishBoxChest.Instance : FindAnyObjectByType<FishBoxChest>();
        if (cooler != null)
        {
            FishBoxChest.BoxState targetCoolerState = Enum.IsDefined(typeof(FishBoxChest.BoxState), data.coolerState)
                ? (FishBoxChest.BoxState)data.coolerState
                : FishBoxChest.BoxState.PlacedOnGround;

            if (data.playerAboardBoat && boat != null)
            {
                if (targetCoolerState == FishBoxChest.BoxState.CarriedByPlayer || targetCoolerState == FishBoxChest.BoxState.PlacedOnBoat)
                {
                    if (player != null) cooler.PickUpByPlayer(player.transform);
                }
                boat.BoardBoat();
            }
            else if (targetCoolerState == FishBoxChest.BoxState.CarriedByPlayer && player != null)
            {
                cooler.PickUpByPlayer(player.transform);
            }
            else if (targetCoolerState == FishBoxChest.BoxState.PlacedOnBoat && boat != null && player != null)
            {
                cooler.PickUpByPlayer(player.transform);
                cooler.OnPlayerBoardBoat(boat);
            }
            else if (data.hasCoolerPos)
            {
                cooler.RestorePlacedPositionForSave(data.coolerPos);
            }
        }
        else if (data.playerAboardBoat && boat != null)
        {
            boat.BoardBoat();
        }

        GetOrCreate();
        return true;
    }

    private static SavedFishRecord ToSavedFish(DeadweightInventory.CaughtItem c)
    {
        return new SavedFishRecord
        {
            itemName = c.itemName,
            flavorText = c.flavorText,
            weightKg = c.weightKg,
            rarity = (int)c.rarity,
            isHallucination = c.isHallucination,
            sellValue = c.sellValue,
            caughtOnDay = c.caughtOnDay
        };
    }

    private static DeadweightInventory.CaughtItem FromSavedFish(SavedFishRecord s)
    {
        return new DeadweightInventory.CaughtItem
        {
            itemName = s.itemName,
            flavorText = s.flavorText,
            weightKg = s.weightKg,
            rarity = Enum.IsDefined(typeof(FishRarity), s.rarity) ? (FishRarity)s.rarity : FishRarity.Common,
            isHallucination = s.isHallucination,
            sellValue = s.sellValue,
            caughtOnDay = s.caughtOnDay
        };
    }
}
