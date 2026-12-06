using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Persists a Day 3 Checkpoint snapshot across scene reloads so dying on Day 3 or later
/// lets the player resume at Day 3 Morning with their earned money, gear, perks, pills, and Fish Box.
/// </summary>
public static class DeadweightCheckpoint
{
    public static bool HasDay3Checkpoint { get; private set; }
    public static bool PendingCheckpointRestore { get; set; }
    public static DeadweightMenuLobby.DifficultyTier SavedDifficulty { get; private set; } = DeadweightMenuLobby.DifficultyTier.Standard;

    private static int savedMoney;
    private static int savedEquippedRodTier;
    private static int savedEquippedGunTier;
    private static readonly List<bool> savedRodPurchased = new List<bool>();
    private static readonly List<bool> savedGunPurchased = new List<bool>();
    private static bool savedReinforcedTackle;
    private static bool savedHollowPointShells;
    private static bool savedHeavyRaincoat;
    private static int savedSanityPills = 0;
    private static int savedHpPills = 0;
    private static int savedSpotlightLevel;
    private static bool savedGunUnlocked;
    private static bool savedPillsUnlocked;
    private static bool savedSpotlightUnlocked;
    private static readonly List<DeadweightInventory.CaughtItem> savedStoredFish = new List<DeadweightInventory.CaughtItem>();

    public static void SaveDay3Checkpoint()
    {
        HasDay3Checkpoint = true;
        SavedDifficulty = DeadweightMenuLobby.ActiveDifficulty;

        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv != null)
        {
            savedMoney = inv.money;
            savedEquippedRodTier = inv.equippedRodTier;
            savedEquippedGunTier = inv.equippedGunTier;

            savedRodPurchased.Clear();
            foreach (DeadweightInventory.GearTier t in inv.rodTiers)
            {
                savedRodPurchased.Add(t != null && t.purchased);
            }

            savedGunPurchased.Clear();
            foreach (DeadweightInventory.GearTier t in inv.gunTiers)
            {
                savedGunPurchased.Add(t != null && t.purchased);
            }

            savedReinforcedTackle = inv.hasReinforcedTackle;
            savedHollowPointShells = inv.hasHollowPointShells;
            savedHeavyRaincoat = inv.hasHeavyRaincoat;

            savedStoredFish.Clear();
            foreach (DeadweightInventory.CaughtItem item in inv.StoredFish)
            {
                if (item == null) continue;
                savedStoredFish.Add(new DeadweightInventory.CaughtItem
                {
                    itemName = item.itemName,
                    flavorText = item.flavorText,
                    weightKg = item.weightKg,
                    rarity = item.rarity,
                    isHallucination = item.isHallucination,
                    sellValue = item.sellValue,
                    caughtOnDay = item.caughtOnDay
                });
            }
        }

        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null)
        {
            savedSanityPills = loop.sanityPills;
            savedHpPills = loop.hpPills;
            savedSpotlightLevel = loop.boatSpotlightLevel;
            savedGunUnlocked = loop.gunUnlocked;
            savedPillsUnlocked = loop.pillsUnlocked;
            savedSpotlightUnlocked = loop.spotlightUnlocked;
        }
    }

    public static void ApplyCheckpointToScene()
    {
        PendingCheckpointRestore = false;
        if (!HasDay3Checkpoint) return;

        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv != null)
        {
            inv.money = savedMoney;
            for (int i = 0; i < inv.rodTiers.Count && i < savedRodPurchased.Count; i++)
            {
                if (inv.rodTiers[i] != null) inv.rodTiers[i].purchased = savedRodPurchased[i];
            }
            for (int i = 0; i < inv.gunTiers.Count && i < savedGunPurchased.Count; i++)
            {
                if (inv.gunTiers[i] != null) inv.gunTiers[i].purchased = savedGunPurchased[i];
            }

            inv.hasReinforcedTackle = savedReinforcedTackle;
            inv.hasHollowPointShells = savedHollowPointShells;
            inv.hasHeavyRaincoat = savedHeavyRaincoat;

            inv.EquipRod(Mathf.Clamp(savedEquippedRodTier, 0, Mathf.Max(0, inv.rodTiers.Count - 1)));
            inv.EquipGun(Mathf.Clamp(savedEquippedGunTier, 0, Mathf.Max(0, inv.gunTiers.Count - 1)));
            inv.ApplyOwnedPerks(grantHeavyRaincoatHeal: false);
            inv.RestoreStoredFishSnapshot(savedStoredFish);
            DeadweightHUD.Instance?.UpdateBagSummary(inv.CaughtItems.Count, inv.money);
        }

        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null)
        {
            loop.currentDay = 3;
            loop.sanity = loop.maxSanity;
            loop.sanityPills = savedSanityPills;
            loop.hpPills = savedHpPills;
            loop.boatSpotlightLevel = savedSpotlightLevel;
            loop.ResetDailyFlags();
            loop.SetStoryUnlocksImmediate(savedGunUnlocked, savedPillsUnlocked, savedSpotlightUnlocked);
            BoatController.ActiveBoat?.RefreshSpotlightVisuals();
        }

        PlayerHealth hp = Object.FindAnyObjectByType<PlayerHealth>();
        if (hp != null)
        {
            hp.ReviveForDevPreview();
        }

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr != null)
        {
            mgr.RestoreFromDay3Checkpoint();
        }
    }

    public static void ClearCheckpoint()
    {
        HasDay3Checkpoint = false;
        PendingCheckpointRestore = false;
        savedStoredFish.Clear();
    }
}
