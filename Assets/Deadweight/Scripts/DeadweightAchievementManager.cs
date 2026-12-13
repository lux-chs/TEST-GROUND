using System;
using System.Collections.Generic;
using UnityEngine;

public enum AchievementCategory
{
    Fishing = 0,
    Endings = 1,
    Combat = 2,
    Harbor = 3
}

[Serializable]
public sealed class AchievementDef
{
    public string id;
    public string title;
    public string description;
    public AchievementCategory category;
    public int targetCount = 1;
    public bool isSecret;
    public bool isPlatinum;
    public string progressPrefix = "";
}

/// <summary>
/// Persistent cross-run achievement & Fish Catalog tracker for Deadweight.
/// Auto-bootstraps on scene load, persists progress to PlayerPrefs as JSON,
/// and raises OnAchievementUnlocked for UI toast banners.
/// </summary>
public class DeadweightAchievementManager : MonoBehaviour
{
    private const string SaveKey = "Deadweight_Achievements_V1";

    [Serializable]
    private class FishRecord
    {
        public string speciesId;
        public float bestWeightKg;
        public int catchCount;
    }

    [Serializable]
    private class SaveData
    {
        public List<string> unlockedIds = new List<string>();
        public List<FishRecord> fishRecords = new List<FishRecord>();
        public List<string> completedEndings = new List<string>();
        public int totalFishCaught;
        public int totalAnomaliesCaught;
        public int totalShadowsKilled;
        public int totalMoneyEarned;
        public float heaviestFishKg;
        public bool leviathanSecretDiscovered;
        public bool bossDefeatedEver;
        public bool nightmareClearedEver;
        public bool clearWatersNoPillsEver;
        public bool maxRodPurchasedEver;
        public bool maxGunPurchasedEver;
        public bool allPerksInRunEver;
        public bool spotlightMaxEver;
        public bool maraBlessingEver;
    }

    public static DeadweightAchievementManager Instance { get; private set; }

    public event Action<AchievementDef> OnAchievementUnlocked;
    public event Action OnProgressChanged;

    private readonly List<AchievementDef> definitions = new List<AchievementDef>();
    private readonly Dictionary<string, AchievementDef> defById = new Dictionary<string, AchievementDef>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> unlockedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FishRecord> fishRecordMap = new Dictionary<string, FishRecord>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> completedEndingsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private SaveData data = new SaveData();

    public IReadOnlyList<AchievementDef> Definitions => definitions;
    public int TotalCount => definitions.Count;
    public int UnlockedCount => unlockedSet.Count;
    public int CaughtUniqueSpeciesCount => CountCaughtSpecies(null);
    public int TotalCatalogSpeciesCount => DeepLureFishCatalog.AllSpecies.Count;
    public int CompletedEndingsCount => completedEndingsSet.Count;
    public int TotalFishCaught => data.totalFishCaught;
    public int TotalShadowsKilled => data.totalShadowsKilled;
    public int TotalMoneyEarned => data.totalMoneyEarned;
    public float HeaviestFishKg => data.heaviestFishKg;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        GetOrCreate();
        DeadweightAchievementUI.GetOrCreate();
    }

    public static DeadweightAchievementManager GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightAchievementManager existing = FindAnyObjectByType<DeadweightAchievementManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("Deadweight_AchievementManager");
        DontDestroyOnLoad(go);
        return go.AddComponent<DeadweightAchievementManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        BuildDefinitions();
        Load();
    }

    private void BuildDefinitions()
    {
        definitions.Clear();
        defById.Clear();

        int commonCount = CountCatalogByRarity(FishRarity.Common);
        int rareCount = CountCatalogByRarity(FishRarity.Rare);
        int mythicCount = CountCatalogByRarity(FishRarity.Mythic);
        int totalSpecies = DeepLureFishCatalog.AllSpecies.Count;

        // ── FISHING & CATALOG ────────────────────────────────────────────────
        AddDef("first_catch", "First Cast",
            "Catch your first fish in the waters of Blackwater.",
            AchievementCategory.Fishing, 1);

        AddDef("angler_25", "Seasoned Angler",
            "Reel in 25 fish across all voyages.",
            AchievementCategory.Fishing, 25);

        AddDef("rare_catch", "Deep-Water Hunter",
            "Catch any Rare fish species.",
            AchievementCategory.Fishing, 1);

        AddDef("mythic_catch", "Myth of the Abyss",
            "Catch any Mythic fish species.",
            AchievementCategory.Fishing, 1);

        AddDef("all_common_fish", "Coastal Regular",
            $"Collect all {commonCount} Common fish species in the catalog.",
            AchievementCategory.Fishing, commonCount);

        AddDef("all_rare_fish", "Trench Explorer",
            $"Collect all {rareCount} Rare fish species in the catalog.",
            AchievementCategory.Fishing, rareCount);

        AddDef("all_mythic_fish", "Living Legends",
            $"Collect all {mythicCount} Mythic fish species in the catalog.",
            AchievementCategory.Fishing, mythicCount);

        AddDef("all_fish_catalog", "Master of the Deep",
            $"Collect all {totalSpecies} fish species in the Blackwater catalog.",
            AchievementCategory.Fishing, totalSpecies);

        AddDef("heavy_catch", "Deadweight Haul",
            "Reel in a single fish weighing 25 kg or more.",
            AchievementCategory.Fishing, 25);

        AddDef("first_anomaly", "Something in the Net",
            "Pull an Anomaly from the black water during high insanity.",
            AchievementCategory.Fishing, 1);

        // ── ENDINGS & STORY ──────────────────────────────────────────────────
        AddDef("ending_clear_waters", "Clear Waters",
            "Complete Ending 1: Clear Waters.",
            AchievementCategory.Endings, 1);

        AddDef("ending_pills_lie", "The Pill's Lie",
            "Complete Ending 2: The Pill's Lie.",
            AchievementCategory.Endings, 1);

        AddDef("ending_consumed_deep", "Consumed by the Deep",
            "Complete Ending 3: Consumed by the Deep.",
            AchievementCategory.Endings, 1);

        AddDef("all_endings", "Every Truth Beneath",
            "Complete all 3 endings of Deadweight.",
            AchievementCategory.Endings, 3);

        AddDef("clear_mind", "Unmedicated Truth",
            "Reach Ending 1: Clear Waters without taking a single Sanity Pill.",
            AchievementCategory.Endings, 1);

        AddDef("leviathan_secret", "Swallowed Whole",
            "Discover the secret Leviathan ambush death.",
            AchievementCategory.Endings, 1, isSecret: true);

        // ── COMBAT & SURVIVAL ────────────────────────────────────────────────
        AddDef("first_shadow_kill", "Back to the Dark",
            "Defeat your first Drowned Shadow or Cabin Intruder.",
            AchievementCategory.Combat, 1);

        AddDef("shadow_slayer_15", "Harbor Watchman",
            "Defeat 15 Drowned Shadows or Cabin Intruders across all voyages.",
            AchievementCategory.Combat, 15);

        AddDef("boss_slayer", "Face the Echo",
            "Defeat The Drowning Echo on Day 5.",
            AchievementCategory.Combat, 1);

        AddDef("nightmare_survivor", "Blackwater Nightmare",
            "Defeat The Drowning Echo and finish on Nightmare difficulty.",
            AchievementCategory.Combat, 1);

        // ── ECONOMY, GEAR & HARBOR ───────────────────────────────────────────
        AddDef("big_earner", "Saltwater Tycoon",
            "Earn $1,500 total from selling catches to Barnaby.",
            AchievementCategory.Harbor, 1500, progressPrefix: "$");

        AddDef("max_rod", "Carbon Mastery",
            "Purchase the Carbon Deep-Sea Rod from the harbor gear shop.",
            AchievementCategory.Harbor, 1);

        AddDef("max_rifle", "Heavy Caliber",
            "Purchase the Heavy Magnum Rifle from Rusty Pete.",
            AchievementCategory.Harbor, 1);

        AddDef("all_perks", "Fully Outfitted",
            "Own all 3 Barnaby supply perks in a single run.",
            AchievementCategory.Harbor, 1);

        AddDef("spotlight_max", "Piercing the Fog",
            "Upgrade your Boat Spotlight to Lv. 2 with Sister Mara.",
            AchievementCategory.Harbor, 1);

        AddDef("mara_blessing", "Grace in the Fog",
            "Receive Sister Mara's blessing at Lighthouse Island.",
            AchievementCategory.Harbor, 1);

        // ── COMPLETIONIST META ───────────────────────────────────────────────
        AddDef("platinum_deadweight", "Deadweight",
            "Unlock every other achievement in Deadweight.",
            AchievementCategory.Endings, definitions.Count, isPlatinum: true);
    }

    private void AddDef(
        string id,
        string title,
        string description,
        AchievementCategory category,
        int targetCount,
        bool isSecret = false,
        bool isPlatinum = false,
        string progressPrefix = "")
    {
        AchievementDef def = new AchievementDef
        {
            id = id,
            title = title,
            description = description,
            category = category,
            targetCount = Mathf.Max(1, targetCount),
            isSecret = isSecret,
            isPlatinum = isPlatinum,
            progressPrefix = progressPrefix ?? ""
        };
        definitions.Add(def);
        defById[id] = def;
    }

    // ── Public Queries ───────────────────────────────────────────────────────

    public bool IsUnlocked(string id)
    {
        return !string.IsNullOrEmpty(id) && unlockedSet.Contains(id);
    }

    public bool HasCaughtSpecies(string speciesId)
    {
        return !string.IsNullOrEmpty(speciesId) && fishRecordMap.ContainsKey(speciesId);
    }

    public float GetBestWeightForSpecies(string speciesId)
    {
        if (string.IsNullOrEmpty(speciesId)) return 0f;
        return fishRecordMap.TryGetValue(speciesId, out FishRecord rec) ? rec.bestWeightKg : 0f;
    }

    public int GetCatchCountForSpecies(string speciesId)
    {
        if (string.IsNullOrEmpty(speciesId)) return 0;
        return fishRecordMap.TryGetValue(speciesId, out FishRecord rec) ? rec.catchCount : 0;
    }

    public int GetProgress(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        if (IsUnlocked(id) && defById.TryGetValue(id, out AchievementDef unlockedDef))
        {
            return unlockedDef.targetCount;
        }

        switch (id)
        {
            case "first_catch": return Mathf.Min(1, data.totalFishCaught);
            case "angler_25": return Mathf.Min(25, data.totalFishCaught);
            case "rare_catch": return CountCaughtSpecies(FishRarity.Rare) > 0 ? 1 : 0;
            case "mythic_catch": return CountCaughtSpecies(FishRarity.Mythic) > 0 ? 1 : 0;
            case "all_common_fish": return CountCaughtSpecies(FishRarity.Common);
            case "all_rare_fish": return CountCaughtSpecies(FishRarity.Rare);
            case "all_mythic_fish": return CountCaughtSpecies(FishRarity.Mythic);
            case "all_fish_catalog": return CountCaughtSpecies(null);
            case "heavy_catch": return Mathf.Min(25, Mathf.FloorToInt(data.heaviestFishKg));
            case "first_anomaly": return Mathf.Min(1, data.totalAnomaliesCaught);
            case "ending_clear_waters": return completedEndingsSet.Contains("clear_waters") ? 1 : 0;
            case "ending_pills_lie": return completedEndingsSet.Contains("pills_lie") ? 1 : 0;
            case "ending_consumed_deep": return completedEndingsSet.Contains("consumed_deep") ? 1 : 0;
            case "all_endings": return Mathf.Min(3, completedEndingsSet.Count);
            case "clear_mind": return data.clearWatersNoPillsEver ? 1 : 0;
            case "leviathan_secret": return data.leviathanSecretDiscovered ? 1 : 0;
            case "first_shadow_kill": return Mathf.Min(1, data.totalShadowsKilled);
            case "shadow_slayer_15": return Mathf.Min(15, data.totalShadowsKilled);
            case "boss_slayer": return data.bossDefeatedEver ? 1 : 0;
            case "nightmare_survivor": return data.nightmareClearedEver ? 1 : 0;
            case "big_earner": return Mathf.Min(1500, data.totalMoneyEarned);
            case "max_rod": return data.maxRodPurchasedEver ? 1 : 0;
            case "max_rifle": return data.maxGunPurchasedEver ? 1 : 0;
            case "all_perks": return data.allPerksInRunEver ? 1 : 0;
            case "spotlight_max": return data.spotlightMaxEver ? 1 : 0;
            case "mara_blessing": return data.maraBlessingEver ? 1 : 0;
            case "platinum_deadweight": return CountNonPlatinumUnlocked();
            default: return 0;
        }
    }

    // ── Gameplay Recording Hooks ─────────────────────────────────────────────

    public void RecordFishCatch(string itemName, float weightKg, FishRarity rarity, bool isHallucination)
    {
        if (isHallucination || rarity == FishRarity.Anomaly)
        {
            data.totalAnomaliesCaught++;
            TryUnlock("first_anomaly");
            SaveAndNotify();
            return;
        }

        data.totalFishCaught++;
        if (weightKg > data.heaviestFishKg)
        {
            data.heaviestFishKg = weightKg;
        }

        DeepLureFishCatalog.FishSpeciesDef spec = DeepLureFishCatalog.FindSpecies(itemName);
        if (spec != null)
        {
            if (!fishRecordMap.TryGetValue(spec.id, out FishRecord rec))
            {
                rec = new FishRecord { speciesId = spec.id, bestWeightKg = weightKg, catchCount = 1 };
                fishRecordMap[spec.id] = rec;
                data.fishRecords.Add(rec);
            }
            else
            {
                rec.catchCount++;
                if (weightKg > rec.bestWeightKg) rec.bestWeightKg = weightKg;
            }
        }

        EvaluateFishingAchievements(rarity, weightKg);
        SaveAndNotify();
    }

    public void RecordEndingCompleted(string endingKey)
    {
        if (string.IsNullOrEmpty(endingKey)) return;

        if (completedEndingsSet.Add(endingKey))
        {
            data.completedEndings.Add(endingKey);
        }

        if (endingKey == "clear_waters")
        {
            TryUnlock("ending_clear_waters");

            int pillsUsed = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.pillsUsedTotal : -1;
            if (pillsUsed == 0)
            {
                data.clearWatersNoPillsEver = true;
                TryUnlock("clear_mind");
            }

            if (DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Nightmare
                && (InsanityManager.Instance == null || InsanityManager.Instance.IsBossDefeated))
            {
                data.nightmareClearedEver = true;
                TryUnlock("nightmare_survivor");
            }
        }
        else if (endingKey == "pills_lie")
        {
            TryUnlock("ending_pills_lie");

            if (DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Nightmare
                && (InsanityManager.Instance == null || InsanityManager.Instance.IsBossDefeated))
            {
                data.nightmareClearedEver = true;
                TryUnlock("nightmare_survivor");
            }
        }
        else if (endingKey == "consumed_deep")
        {
            TryUnlock("ending_consumed_deep");
        }

        if (completedEndingsSet.Contains("clear_waters")
            && completedEndingsSet.Contains("pills_lie")
            && completedEndingsSet.Contains("consumed_deep"))
        {
            TryUnlock("all_endings");
        }

        SaveAndNotify();
    }

    public void RecordLeviathanSecretDeath()
    {
        data.leviathanSecretDiscovered = true;
        TryUnlock("leviathan_secret");
        SaveAndNotify();
    }

    public void RecordShadowEnemyDefeated()
    {
        data.totalShadowsKilled++;
        if (data.totalShadowsKilled >= 1) TryUnlock("first_shadow_kill");
        if (data.totalShadowsKilled >= 15) TryUnlock("shadow_slayer_15");
        SaveAndNotify();
    }

    public void RecordBossDefeated()
    {
        data.bossDefeatedEver = true;
        TryUnlock("boss_slayer");
        SaveAndNotify();
    }

    public void RecordMoneyEarnedFromSales(int amount)
    {
        if (amount <= 0) return;
        data.totalMoneyEarned += amount;
        if (data.totalMoneyEarned >= 1500) TryUnlock("big_earner");
        SaveAndNotify();
    }

    public void RecordRodUpgraded(int tierIndex)
    {
        if (tierIndex >= 2)
        {
            data.maxRodPurchasedEver = true;
            TryUnlock("max_rod");
            SaveAndNotify();
        }
    }

    public void RecordGunUpgraded(int tierIndex)
    {
        if (tierIndex >= 2)
        {
            data.maxGunPurchasedEver = true;
            TryUnlock("max_rifle");
            SaveAndNotify();
        }
    }

    public void RecordAllPerksOwned()
    {
        data.allPerksInRunEver = true;
        TryUnlock("all_perks");
        SaveAndNotify();
    }

    public void RecordSpotlightUpgraded(int level)
    {
        if (level >= 2)
        {
            data.spotlightMaxEver = true;
            TryUnlock("spotlight_max");
            SaveAndNotify();
        }
    }

    public void RecordSisterMaraBlessing()
    {
        data.maraBlessingEver = true;
        TryUnlock("mara_blessing");
        SaveAndNotify();
    }

    public void ResetAllProgress()
    {
        data = new SaveData();
        unlockedSet.Clear();
        fishRecordMap.Clear();
        completedEndingsSet.Clear();
        PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.Save();
        OnProgressChanged?.Invoke();
    }

    // ── Evaluation & Persistence ─────────────────────────────────────────────

    private void EvaluateFishingAchievements(FishRarity rarity, float weightKg)
    {
        if (data.totalFishCaught >= 1) TryUnlock("first_catch");
        if (data.totalFishCaught >= 25) TryUnlock("angler_25");
        if (rarity == FishRarity.Rare) TryUnlock("rare_catch");
        if (rarity == FishRarity.Mythic) TryUnlock("mythic_catch");
        if (weightKg >= 25f) TryUnlock("heavy_catch");

        int commonTarget = CountCatalogByRarity(FishRarity.Common);
        int rareTarget = CountCatalogByRarity(FishRarity.Rare);
        int mythicTarget = CountCatalogByRarity(FishRarity.Mythic);
        int allTarget = DeepLureFishCatalog.AllSpecies.Count;

        if (CountCaughtSpecies(FishRarity.Common) >= commonTarget && commonTarget > 0)
            TryUnlock("all_common_fish");
        if (CountCaughtSpecies(FishRarity.Rare) >= rareTarget && rareTarget > 0)
            TryUnlock("all_rare_fish");
        if (CountCaughtSpecies(FishRarity.Mythic) >= mythicTarget && mythicTarget > 0)
            TryUnlock("all_mythic_fish");
        if (CountCaughtSpecies(null) >= allTarget && allTarget > 0)
            TryUnlock("all_fish_catalog");
    }

    private bool TryUnlock(string id)
    {
        if (string.IsNullOrEmpty(id) || unlockedSet.Contains(id)) return false;
        if (!defById.TryGetValue(id, out AchievementDef def)) return false;

        unlockedSet.Add(id);
        if (!data.unlockedIds.Contains(id))
        {
            data.unlockedIds.Add(id);
        }

        OnAchievementUnlocked?.Invoke(def);
        DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.Achievement);

        // Check platinum completionist achievement
        if (!def.isPlatinum && !unlockedSet.Contains("platinum_deadweight"))
        {
            int nonPlatTotal = definitions.Count - 1;
            if (CountNonPlatinumUnlocked() >= nonPlatTotal && nonPlatTotal > 0)
            {
                TryUnlock("platinum_deadweight");
            }
        }

        return true;
    }

    private int CountNonPlatinumUnlocked()
    {
        int count = 0;
        for (int i = 0; i < definitions.Count; i++)
        {
            if (!definitions[i].isPlatinum && unlockedSet.Contains(definitions[i].id))
            {
                count++;
            }
        }
        return count;
    }

    private int CountCatalogByRarity(FishRarity rarity)
    {
        int count = 0;
        IReadOnlyList<DeepLureFishCatalog.FishSpeciesDef> all = DeepLureFishCatalog.AllSpecies;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].rarity == rarity) count++;
        }
        return count;
    }

    private int CountCaughtSpecies(FishRarity? filterRarity)
    {
        int count = 0;
        IReadOnlyList<DeepLureFishCatalog.FishSpeciesDef> all = DeepLureFishCatalog.AllSpecies;
        for (int i = 0; i < all.Count; i++)
        {
            DeepLureFishCatalog.FishSpeciesDef spec = all[i];
            if (filterRarity.HasValue && spec.rarity != filterRarity.Value) continue;
            if (fishRecordMap.ContainsKey(spec.id)) count++;
        }
        return count;
    }

    private void SaveAndNotify()
    {
        Save();
        OnProgressChanged?.Invoke();
    }

    private void Save()
    {
        try
        {
            string json = JsonUtility.ToJson(data);
            PlayerPrefs.SetString(SaveKey, json);
            PlayerPrefs.Save();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DeadweightAchievements] Failed to save progress: {ex.Message}");
        }
    }

    private void Load()
    {
        unlockedSet.Clear();
        fishRecordMap.Clear();
        completedEndingsSet.Clear();

        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                SaveData loaded = JsonUtility.FromJson<SaveData>(json);
                if (loaded != null) data = loaded;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DeadweightAchievements] Failed to load progress, resetting: {ex.Message}");
                data = new SaveData();
            }
        }

        if (data.unlockedIds != null)
        {
            for (int i = 0; i < data.unlockedIds.Count; i++)
            {
                if (!string.IsNullOrEmpty(data.unlockedIds[i]) && defById.ContainsKey(data.unlockedIds[i]))
                {
                    unlockedSet.Add(data.unlockedIds[i]);
                }
            }
        }
        else data.unlockedIds = new List<string>();

        if (data.fishRecords != null)
        {
            for (int i = 0; i < data.fishRecords.Count; i++)
            {
                FishRecord rec = data.fishRecords[i];
                if (rec != null && !string.IsNullOrEmpty(rec.speciesId))
                {
                    fishRecordMap[rec.speciesId] = rec;
                }
            }
        }
        else data.fishRecords = new List<FishRecord>();

        if (data.completedEndings != null)
        {
            for (int i = 0; i < data.completedEndings.Count; i++)
            {
                if (!string.IsNullOrEmpty(data.completedEndings[i]))
                {
                    completedEndingsSet.Add(data.completedEndings[i]);
                }
            }
        }
        else data.completedEndings = new List<string>();
    }
}
