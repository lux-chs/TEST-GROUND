using System;
using System.Collections.Generic;
using UnityEngine;

public class DeadweightInventory : MonoBehaviour
{
    private const int FiberglassRodPrice = 150;
    private const int CarbonRodPrice = 350;
    private const int TacticalCarbinePrice = 225;
    private const int MagnumRiflePrice = 500;

    [Serializable]
    public class CaughtItem
    {
        public string itemName;
        public string flavorText;
        public float weightKg;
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
        new GearTier { gearName = "Fiberglass Rod", description = "25% faster bites & +1 reel power per tap.", price = FiberglassRodPrice, purchased = false },
        new GearTier { gearName = "Carbon Deep-Sea Rod", description = "45% faster bites, +2 reel power & 50% less line slip.", price = CarbonRodPrice, purchased = false }
    };

    public List<GearTier> gunTiers = new List<GearTier>
    {
        new GearTier { gearName = "Old Hunting Rifle", description = "35 DMG, 12-round mag.", price = 0, purchased = true },
        new GearTier { gearName = "Tactical Carbine", description = "55 DMG, 18-round mag, faster fire & reload.", price = TacticalCarbinePrice, purchased = false },
        new GearTier { gearName = "Heavy Magnum Rifle", description = "90 DMG, 24-round mag, rapid fire & quick reload.", price = MagnumRiflePrice, purchased = false }
    };

    private readonly List<CaughtItem> caughtItems = new List<CaughtItem>();
    public IReadOnlyList<CaughtItem> CaughtItems => caughtItems;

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

    public void AddCatch(string itemName, string flavorText, float weightKg, bool isHallucination, int day, FishItemData hotbarItem = null)
    {
        int value = Mathf.Max(5, Mathf.RoundToInt(weightKg * (isHallucination ? 18f : 12f)));
        if (hotbarItem != null)
        {
            hotbarItem.itemName = itemName;
            hotbarItem.itemType = ItemType.Fish;
            hotbarItem.flavorText = flavorText;
            hotbarItem.weightKg = weightKg;
            hotbarItem.isHallucination = isHallucination;
            hotbarItem.sellValue = value;
            hotbarItem.caughtOnDay = day;
        }

        caughtItems.Add(new CaughtItem
        {
            itemName = itemName,
            flavorText = flavorText,
            weightKg = weightKg,
            isHallucination = isHallucination,
            sellValue = value,
            caughtOnDay = day,
            hotbarItem = hotbarItem
        });

        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
    }

    public bool SellItem(int index)
    {
        if (!CanSellAtFishmonger())
        {
            DeadweightHUD.Instance?.ShowNotification("Visit the fish seller to sell your catches.", 2.2f);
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
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {item.itemName} for ${item.sellValue}!", 2.2f);
        return true;
    }

    public int SellAll()
    {
        if (!CanSellAtFishmonger())
        {
            DeadweightHUD.Instance?.ShowNotification("Visit the fish seller to sell your catches.", 2.2f);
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
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(0, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {count} catches for ${totalEarned}!", 2.5f);
        return totalEarned;
    }

    private static bool CanSellAtFishmonger()
    {
        return (FishmongerNPC.IsPlayerNearSeller || HarborNPC.IsPlayerNearShopNpc)
               && DeadweightInventoryUI.Instance != null
               && DeadweightInventoryUI.Instance.IsOpen;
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
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Purchased {tier.gearName}. Equip it from the gear shop.", 2.4f);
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
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Purchased {tier.gearName}. Equip it from the gear shop.", 2.4f);
        return true;
    }

    public bool EquipGun(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= gunTiers.Count || !gunTiers[tierIndex].purchased) return false;
        GearTier tier = gunTiers[tierIndex];
        equippedGunTier = tierIndex;
        ApplyGunStats(tierIndex);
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

    private void ApplyRodStats(int tierIndex)
    {
        FishingZone zone = FindAnyObjectByType<FishingZone>();
        if (zone != null)
        {
            zone.ApplyRodUpgrade(tierIndex);
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null)
        {
            ItemData rodItem = hotbar.GetSlotItem(0);
            if (rodItem != null && tierIndex >= 0 && tierIndex < rodTiers.Count)
            {
                rodItem.itemName = rodTiers[tierIndex].gearName;
            }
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
            ItemData gunItem = hotbar.GetSlotItem(1);
            if (gunItem != null && tierIndex >= 0 && tierIndex < gunTiers.Count)
            {
                gunItem.itemName = gunTiers[tierIndex].gearName;
            }
        }
    }
}
