using System;
using System.Collections.Generic;
using UnityEngine;

public class DeadweightInventory : MonoBehaviour
{
    private const int FiberglassRodPrice = 150;
    private const int CarbonRodPrice = 350;
    private const int TacticalCarbinePrice = 225;
    private const int MagnumRiflePrice = 500;
    public const int ReinforcedTacklePrice = 120;
    public const int HollowPointShellsPrice = 150;
    public const int HeavyRaincoatPrice = 140;

    [Serializable]
    public class CaughtItem
    {
        public string itemName;
        public string flavorText;
        public float weightKg;
        public FishRarity rarity = FishRarity.Common;
        public bool isHallucination;
        public int sellValue;
        public int caughtOnDay;
        public FishItemData hotbarItem;
    }

    [Serializable]
    public class GearTier
    {
        public string gearName;
        public string description;
        public int price;
        public bool purchased;
    }

    public static DeadweightInventory Instance { get; private set; }

    [Header("Economy")]
    public int money = 0;

    [Header("Gear Progression")]
    public int equippedRodTier = 0;
    public int equippedGunTier = 0;

    public List<GearTier> rodTiers = new List<GearTier>
    {
        new GearTier { gearName = "Wooden Fishing Rod", description = "Starter rod. Reliable for calm waters.", price = 0, purchased = true },
        new GearTier { gearName = "Fiberglass Rod", description = "Faster bites, +18% reel power & 12% less line tension.", price = FiberglassRodPrice, purchased = false },
        new GearTier { gearName = "Carbon Deep-Sea Rod", description = "Fastest bites, +38% reel power & 26% less line tension.", price = CarbonRodPrice, purchased = false }
    };

    public List<GearTier> gunTiers = new List<GearTier>
    {
        new GearTier { gearName = "Old Hunting Rifle", description = "38 DMG, 10-round mag, 1.45s reload.", price = 0, purchased = true },
        new GearTier { gearName = "Tactical Carbine", description = "52 DMG, 15-round mag, faster fire & 1.15s reload.", price = TacticalCarbinePrice, purchased = false },
        new GearTier { gearName = "Heavy Magnum Rifle", description = "68 DMG, 18-round mag, rapid fire & 0.95s reload.", price = MagnumRiflePrice, purchased = false }
    };

    [Header("Barnaby In-Game Perks")]
    public bool hasReinforcedTackle;
    public bool hasHollowPointShells;
    public bool hasHeavyRaincoat;

    private readonly List<CaughtItem> caughtItems = new List<CaughtItem>();
    private readonly List<CaughtItem> storedFish = new List<CaughtItem>();
    public IReadOnlyList<CaughtItem> CaughtItems => caughtItems;
    public IReadOnlyList<CaughtItem> StoredFish => storedFish;

    public event Action OnInventoryChanged;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyConfiguredGearPrices();
    }

    void Start()
    {
        // Always sync starting rod & gun names/stats on run start so ScriptableObject names
        // mutated in a previous Editor Play session never leak into Day 1!
        ApplyRodStats(Mathf.Clamp(equippedRodTier, 0, Mathf.Max(0, rodTiers.Count - 1)));
        ApplyGunStats(Mathf.Clamp(equippedGunTier, 0, Mathf.Max(0, gunTiers.Count - 1)));
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            // Restore baseline tier-0 names on shared ItemData ScriptableObjects when leaving Play mode
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            if (hotbar != null)
            {
                ItemData rodItem = hotbar.FindSlotItemByType(ItemType.FishingRod) ?? hotbar.GetSlotItem(1);
                if (rodItem != null && rodTiers != null && rodTiers.Count > 0 && rodTiers[0] != null)
                {
                    rodItem.itemName = rodTiers[0].gearName;
                }
                ItemData gunItem = hotbar.FindSlotItemByType(ItemType.Rifle) ?? hotbar.GetSlotItem(2);
                if (gunItem != null && gunTiers != null && gunTiers.Count > 0 && gunTiers[0] != null)
                {
                    gunItem.itemName = gunTiers[0].gearName;
                }
            }
            Instance = null;
        }
    }

    public void ApplyConfiguredGearPrices()
    {
        if (rodTiers != null)
        {
            if (rodTiers.Count > 1 && rodTiers[1] != null) rodTiers[1].price = FiberglassRodPrice;
            if (rodTiers.Count > 2 && rodTiers[2] != null) rodTiers[2].price = CarbonRodPrice;
        }

        if (gunTiers != null)
        {
            if (gunTiers.Count > 1 && gunTiers[1] != null) gunTiers[1].price = TacticalCarbinePrice;
            if (gunTiers.Count > 2 && gunTiers[2] != null) gunTiers[2].price = MagnumRiflePrice;
        }
    }

    public void AddCatch(
        string itemName,
        string flavorText,
        float weightKg,
        bool isHallucination,
        int day,
        FishItemData hotbarItem = null,
        FishRarity rarityOverride = FishRarity.Common,
        int sellValueOverride = -1)
    {
        FishRarity resolvedRarity = isHallucination
            ? FishRarity.Anomaly
            : (rarityOverride != FishRarity.Common ? rarityOverride : DeepLureFishCatalog.ResolveRarity(itemName, false));
        int value = sellValueOverride > 0
            ? sellValueOverride
            : DeepLureFishCatalog.CalculateSellValueByName(itemName, weightKg, isHallucination);
        if (hotbarItem != null)
        {
            hotbarItem.itemName = itemName;
            hotbarItem.fishName = itemName;
            hotbarItem.itemType = ItemType.Fish;
            hotbarItem.flavorText = flavorText;
            hotbarItem.weightKg = weightKg;
            hotbarItem.rarity = resolvedRarity;
            hotbarItem.isHallucination = isHallucination;
            hotbarItem.sellValue = value;
            hotbarItem.caughtOnDay = day;
        }

        caughtItems.Add(new CaughtItem
        {
            itemName = itemName,
            flavorText = flavorText,
            weightKg = weightKg,
            rarity = resolvedRarity,
            isHallucination = isHallucination,
            sellValue = value,
            caughtOnDay = day,
            hotbarItem = hotbarItem
        });

        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightAchievementManager.GetOrCreate()?.RecordFishCatch(itemName, weightKg, resolvedRarity, isHallucination);
        DeadweightAutoSave.SaveCurrentRunIfSafe();
    }

    public bool SellItem(int index)
    {
        if (!IsAtFishmongerSellScreen())
        {
            DeadweightHUD.Instance?.ShowActionError("Visit Barnaby to sell your catches.", 2.6f);
            return false;
        }
        if (!HasCoolerForSellingNow())
        {
            DeadweightHUD.Instance?.ShowActionError("You must carry or bring your Fish Cooler to Barnaby to sell fish!", 3.6f);
            return false;
        }
        if (index < 0 || index >= caughtItems.Count) return false;
        CaughtItem item = caughtItems[index];
        money += item.sellValue;
        if (item.hotbarItem != null)
        {
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            if (hotbar != null) hotbar.RemoveItem(item.hotbarItem);
        }
        caughtItems.RemoveAt(index);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CashRegisterChime, 0.96f, 0.02f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CoinClink, 0.88f, 0.05f, 0.05f);
        if (item.isHallucination) DeadweightAudioManager.Instance?.EaseBodyPartDread();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        string richName = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, item.rarity);
        DeadweightHUD.Instance?.ShowNotification($"Sold {richName} for <color=#8BE0A2>${item.sellValue}</color>!", 2.4f);
        DeadweightAchievementManager.GetOrCreate()?.RecordMoneyEarnedFromSales(item.sellValue);
        return true;
    }

    public int SellAll()
    {
        if (!IsAtFishmongerSellScreen())
        {
            DeadweightHUD.Instance?.ShowActionError("Visit Barnaby to sell your catches.", 2.6f);
            return 0;
        }
        if (!HasCoolerForSellingNow())
        {
            DeadweightHUD.Instance?.ShowActionError("You must carry or bring your Fish Cooler to Barnaby to sell fish!", 3.6f);
            return 0;
        }
        if (caughtItems.Count == 0) return 0;
        int totalEarned = 0;
        int count = caughtItems.Count;
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        foreach (CaughtItem item in caughtItems)
        {
            totalEarned += item.sellValue;
            if (item.hotbarItem != null && hotbar != null) hotbar.RemoveItem(item.hotbarItem);
        }
        money += totalEarned;
        caughtItems.Clear();
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CashRegisterChime, 0.96f, 0.02f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CoinClink, 0.88f, 0.05f, 0.05f);
        DeadweightAudioManager.Instance?.EaseBodyPartDread();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(0, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {count} catches for ${totalEarned}!", 2.5f);
        DeadweightAchievementManager.GetOrCreate()?.RecordMoneyEarnedFromSales(totalEarned);
        DeadweightAutoSave.SaveCurrentRunIfSafe();
        return totalEarned;
    }

    /// <summary>
    /// Auto-Play Bot helper: sells all caught fish when physically standing near Barnaby with the Fish Cooler.
    /// </summary>
    public int BotSellAllCaughtFish()
    {
        if (caughtItems.Count == 0) return 0;
        if (!HasCoolerForSellingNow()) return 0;
        int totalEarned = 0;
        int count = caughtItems.Count;
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        foreach (CaughtItem item in caughtItems)
        {
            totalEarned += item.sellValue;
            if (item.hotbarItem != null && hotbar != null) hotbar.RemoveItem(item.hotbarItem);
        }
        money += totalEarned;
        caughtItems.Clear();
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CashRegisterChime, 0.96f, 0.02f, 0.03f);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CoinClink, 0.88f, 0.05f, 0.05f);
        DeadweightAudioManager.Instance?.EaseBodyPartDread();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(0, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {count} catches to Barnaby for <color=#8BE0A2>${totalEarned}</color>!", 2.6f);
        DeadweightAchievementManager.GetOrCreate()?.RecordMoneyEarnedFromSales(totalEarned);
        DeadweightAutoSave.SaveCurrentRunIfSafe();
        return totalEarned;
    }

    private static bool IsAtFishmongerSellScreen()
    {
        return (FishmongerNPC.IsPlayerNearSeller || HarborNPC.IsPlayerNearShopNpc)
               && DeadweightInventoryUI.Instance != null
               && DeadweightInventoryUI.Instance.IsOpen;
    }

    public static bool HasCoolerForSellingNow()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        return FishBoxChest.HasCoolerForSelling(player != null ? player.transform : null);
    }

    public bool UpgradeRod(int tierIndex)
    {
        ApplyConfiguredGearPrices();
        if (tierIndex < 0 || tierIndex >= rodTiers.Count) return false;
        GearTier tier = rodTiers[tierIndex];
        if (tier.purchased) return false;
        if (money < tier.price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${tier.price} to buy {tier.gearName}.", 2.2f);
            return false;
        }

        money -= tier.price;
        tier.purchased = true;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.85f);
        DeadweightAchievementManager.GetOrCreate()?.RecordRodUpgraded(tierIndex);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightAutoSave.SaveCurrentRunIfSafe();
        ItemUnlockCutscene.PlayGearUpgradeUnlock(
            tier.gearName,
            tier.description,
            ItemUnlockCutscene.ShowcasePropKind.FishingRod,
            () => DeadweightHUD.Instance?.ShowNotification($"Unlocked {tier.gearName}! Equip it from the gear shop.", 2.8f));
        return true;
    }

    public bool EquipRod(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= rodTiers.Count || !rodTiers[tierIndex].purchased) return false;
        GearTier tier = rodTiers[tierIndex];
        equippedRodTier = tierIndex;
        ApplyRodStats(tierIndex);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Equipped {tier.gearName}!", 2.4f);
        return true;
    }

    public bool UpgradeGun(int tierIndex)
    {
        ApplyConfiguredGearPrices();
        if (tierIndex < 0 || tierIndex >= gunTiers.Count) return false;
        GearTier tier = gunTiers[tierIndex];
        if (tier.purchased) return false;
        if (money < tier.price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${tier.price} to buy {tier.gearName}.", 2.2f);
            return false;
        }

        money -= tier.price;
        tier.purchased = true;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.GunUnlockRack, 0.96f, 0.02f, 0.03f);
        DeadweightAchievementManager.GetOrCreate()?.RecordGunUpgraded(tierIndex);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightAutoSave.SaveCurrentRunIfSafe();
        ItemUnlockCutscene.PlayGearUpgradeUnlock(
            tier.gearName,
            tier.description,
            ItemUnlockCutscene.ShowcasePropKind.Rifle,
            () => DeadweightHUD.Instance?.ShowNotification($"Unlocked {tier.gearName}! Equip it from the gear shop.", 2.8f));
        return true;
    }

    public bool EquipGun(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= gunTiers.Count || !gunTiers[tierIndex].purchased) return false;
        GearTier tier = gunTiers[tierIndex];
        equippedGunTier = tierIndex;
        ApplyGunStats(tierIndex);
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.GunUnlockRack, 0.82f);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Equipped {tier.gearName}!", 2.4f);
        return true;
    }

    public bool BuyOrEquipRod(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= rodTiers.Count) return false;
        if (!rodTiers[tierIndex].purchased && !UpgradeRod(tierIndex)) return false;
        return EquipRod(tierIndex);
    }

    public bool BuyOrEquipGun(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= gunTiers.Count) return false;
        if (!gunTiers[tierIndex].purchased && !UpgradeGun(tierIndex)) return false;
        return EquipGun(tierIndex);
    }

    public bool DepositFishToBox(int bagIndex)
    {
        if (bagIndex < 0 || bagIndex >= caughtItems.Count) return false;
        CaughtItem item = caughtItems[bagIndex];
        if (item.hotbarItem != null)
        {
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            if (hotbar != null) hotbar.RemoveItem(item.hotbarItem);
        }
        caughtItems.RemoveAt(bagIndex);
        storedFish.Add(item);
        DeadweightAudioManager.Instance?.EaseBodyPartDread();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        return true;
    }

    public int DepositAllFishToBox()
    {
        if (caughtItems.Count == 0) return 0;
        int count = caughtItems.Count;
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        foreach (CaughtItem item in caughtItems)
        {
            if (item.hotbarItem != null && hotbar != null) hotbar.RemoveItem(item.hotbarItem);
            storedFish.Add(item);
        }
        caughtItems.Clear();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(0, money);
        DeadweightHUD.Instance?.ShowNotification($"Stored {count} fish in the Port Fish Box.", 2.4f);
        return count;
    }

    public bool WithdrawFishFromBox(int boxIndex)
    {
        if (boxIndex < 0 || boxIndex >= storedFish.Count) return false;
        CaughtItem item = storedFish[boxIndex];
        storedFish.RemoveAt(boxIndex);
        caughtItems.Add(item);
        if (item.hotbarItem != null)
        {
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            if (hotbar != null) hotbar.AddItem(item.hotbarItem);
        }
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        return true;
    }

    public int WithdrawAllFishFromBox()
    {
        if (storedFish.Count == 0) return 0;
        int count = storedFish.Count;
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        foreach (CaughtItem item in storedFish)
        {
            caughtItems.Add(item);
            if (item.hotbarItem != null && hotbar != null) hotbar.AddItem(item.hotbarItem);
        }
        storedFish.Clear();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Retrieved {count} fish from the Port Fish Box.", 2.4f);
        return count;
    }

    public void RestoreCaughtItemsSnapshot(List<CaughtItem> snapshot)
    {
        caughtItems.Clear();
        if (snapshot != null)
        {
            foreach (CaughtItem src in snapshot)
            {
                if (src == null) continue;
                caughtItems.Add(new CaughtItem
                {
                    itemName = src.itemName,
                    flavorText = src.flavorText,
                    weightKg = src.weightKg,
                    rarity = src.rarity,
                    isHallucination = src.isHallucination,
                    sellValue = src.sellValue,
                    caughtOnDay = src.caughtOnDay
                });
            }
        }
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
    }

    public void RestoreStoredFishSnapshot(List<CaughtItem> snapshot)
    {
        storedFish.Clear();
        if (snapshot == null) return;
        foreach (CaughtItem src in snapshot)
        {
            if (src == null) continue;
            storedFish.Add(new CaughtItem
            {
                itemName = src.itemName,
                flavorText = src.flavorText,
                weightKg = src.weightKg,
                rarity = src.rarity,
                isHallucination = src.isHallucination,
                sellValue = src.sellValue,
                caughtOnDay = src.caughtOnDay
            });
        }
        OnInventoryChanged?.Invoke();
    }

    public bool HasPerk(DeadweightMenuLobby.SupplyPerk perk)
    {
        return perk switch
        {
            DeadweightMenuLobby.SupplyPerk.ReinforcedTackle => hasReinforcedTackle,
            DeadweightMenuLobby.SupplyPerk.HollowPointShells => hasHollowPointShells,
            DeadweightMenuLobby.SupplyPerk.HeavyRaincoat => hasHeavyRaincoat,
            _ => false
        };
    }

    public int GetPerkPrice(DeadweightMenuLobby.SupplyPerk perk)
    {
        return perk switch
        {
            DeadweightMenuLobby.SupplyPerk.ReinforcedTackle => ReinforcedTacklePrice,
            DeadweightMenuLobby.SupplyPerk.HollowPointShells => HollowPointShellsPrice,
            DeadweightMenuLobby.SupplyPerk.HeavyRaincoat => HeavyRaincoatPrice,
            _ => 120
        };
    }

    public bool BuyPerk(DeadweightMenuLobby.SupplyPerk perk)
    {
        if (HasPerk(perk)) return false;
        int price = GetPerkPrice(perk);
        if (money < price)
        {
            DeadweightHUD.Instance?.ShowNotification($"Need ${price} to buy this perk from Barnaby.", 2.2f);
            return false;
        }

        money -= price;
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.82f);
        string perkName;
        switch (perk)
        {
            case DeadweightMenuLobby.SupplyPerk.ReinforcedTackle:
                hasReinforcedTackle = true;
                perkName = "Reinforced Tackle";
                break;
            case DeadweightMenuLobby.SupplyPerk.HollowPointShells:
                hasHollowPointShells = true;
                perkName = "Hollow-Point Shells";
                break;
            case DeadweightMenuLobby.SupplyPerk.HeavyRaincoat:
                hasHeavyRaincoat = true;
                perkName = "Heavy Raincoat";
                break;
            default:
                return false;
        }

        ApplyOwnedPerks(grantHeavyRaincoatHeal: perk == DeadweightMenuLobby.SupplyPerk.HeavyRaincoat);
        if (hasReinforcedTackle && hasHollowPointShells && hasHeavyRaincoat)
        {
            DeadweightAchievementManager.GetOrCreate()?.RecordAllPerksOwned();
        }
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Barnaby: \"Pleasure doing business!\" Unlocked {perkName}.", 2.8f);
        return true;
    }

    public void ApplyOwnedPerks(bool grantHeavyRaincoatHeal = false)
    {
        if (hasReinforcedTackle)
        {
            foreach (FishingZone zone in FindObjectsByType<FishingZone>(FindObjectsInactive.Include))
            {
                if (zone != null) zone.ApplyReinforcedTacklePerk();
            }
        }

        if (hasHollowPointShells)
        {
            RifleShooter shooter = FindAnyObjectByType<RifleShooter>();
            if (shooter != null) shooter.perkDamageMultiplier = 1.3f;
        }

        if (hasHeavyRaincoat)
        {
            PlayerHealth health = FindAnyObjectByType<PlayerHealth>();
            if (health != null)
            {
                if (health.maxHealth < 140f)
                {
                    health.maxHealth = 140f;
                    if (grantHeavyRaincoatHeal)
                    {
                        health.Heal(40f);
                    }
                    else
                    {
                        DeadweightHUD.Instance?.UpdateHealth(health.CurrentHealth, health.maxHealth);
                    }
                }
            }
        }
    }

    private void ApplyRodStats(int tierIndex)
    {
        foreach (FishingZone zone in FindObjectsByType<FishingZone>(FindObjectsInactive.Include))
        {
            if (zone != null)
            {
                zone.ApplyRodUpgrade(tierIndex);
                if (hasReinforcedTackle) zone.ApplyReinforcedTacklePerk();
            }
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null)
        {
            ItemData rodItem = hotbar.FindSlotItemByType(ItemType.FishingRod) ?? hotbar.GetSlotItem(1);
            if (rodItem != null && tierIndex >= 0 && tierIndex < rodTiers.Count)
            {
                rodItem.itemName = rodTiers[tierIndex].gearName;
            }
            hotbar.RefreshEquippedRodVisuals();
        }
    }

    private void ApplyGunStats(int tierIndex)
    {
        RifleShooter shooter = FindAnyObjectByType<RifleShooter>();
        if (shooter != null)
        {
            shooter.ApplyGunUpgrade(tierIndex);
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null)
        {
            ItemData gunItem = hotbar.FindSlotItemByType(ItemType.Rifle) ?? hotbar.GetSlotItem(2);
            if (gunItem != null && tierIndex >= 0 && tierIndex < gunTiers.Count)
            {
                gunItem.itemName = gunTiers[tierIndex].gearName;
            }
        }
    }
}
