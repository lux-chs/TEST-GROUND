using System;
using System.Collections.Generic;
using UnityEngine;

public class DeadweightInventory : MonoBehaviour
{
    [Serializable]
    public class CaughtItem
    {
        public string itemName;
        public string flavorText;
        public float weightKg;
        public bool isHallucination;
        public int sellValue;
        public int caughtOnDay;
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
        new GearTier { gearName = "Fiberglass Rod", description = "25% faster bites & +1 reel power per tap.", price = 60, purchased = false },
        new GearTier { gearName = "Carbon Deep-Sea Rod", description = "45% faster bites, +2 reel power & 50% less line slip.", price = 150, purchased = false }
    };

    public List<GearTier> gunTiers = new List<GearTier>
    {
        new GearTier { gearName = "Old Hunting Rifle", description = "35 DMG, 12-round mag.", price = 0, purchased = true },
        new GearTier { gearName = "Tactical Carbine", description = "55 DMG, 18-round mag, faster fire & reload.", price = 90, purchased = false },
        new GearTier { gearName = "Heavy Magnum Rifle", description = "90 DMG, 24-round mag, rapid fire & quick reload.", price = 200, purchased = false }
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
    }

    public void AddCatch(string itemName, string flavorText, float weightKg, bool isHallucination, int day)
    {
        int value = Mathf.Max(5, Mathf.RoundToInt(weightKg * (isHallucination ? 18f : 12f)));
        caughtItems.Add(new CaughtItem
        {
            itemName = itemName,
            flavorText = flavorText,
            weightKg = weightKg,
            isHallucination = isHallucination,
            sellValue = value,
            caughtOnDay = day
        });

        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
    }

    public bool SellItem(int index)
    {
        if (index < 0 || index >= caughtItems.Count) return false;
        CaughtItem item = caughtItems[index];
        money += item.sellValue;
        caughtItems.RemoveAt(index);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {item.itemName} for ${item.sellValue}!", 2.2f);
        return true;
    }

    public int SellAll()
    {
        if (caughtItems.Count == 0) return 0;
        int totalEarned = 0;
        int count = caughtItems.Count;
        foreach (CaughtItem item in caughtItems)
        {
            totalEarned += item.sellValue;
        }
        money += totalEarned;
        caughtItems.Clear();
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(0, money);
        DeadweightHUD.Instance?.ShowNotification($"Sold {count} catches for ${totalEarned}!", 2.5f);
        return totalEarned;
    }

    public bool BuyOrEquipRod(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= rodTiers.Count) return false;
        GearTier tier = rodTiers[tierIndex];

        if (!tier.purchased)
        {
            if (money < tier.price)
            {
                DeadweightHUD.Instance?.ShowNotification($"Need ${tier.price} to buy {tier.gearName}.", 2.2f);
                return false;
            }
            money -= tier.price;
            tier.purchased = true;
        }

        equippedRodTier = tierIndex;
        ApplyRodStats(tierIndex);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Equipped {tier.gearName}!", 2.4f);
        return true;
    }

    public bool BuyOrEquipGun(int tierIndex)
    {
        if (tierIndex < 0 || tierIndex >= gunTiers.Count) return false;
        GearTier tier = gunTiers[tierIndex];

        if (!tier.purchased)
        {
            if (money < tier.price)
            {
                DeadweightHUD.Instance?.ShowNotification($"Need ${tier.price} to buy {tier.gearName}.", 2.2f);
                return false;
            }
            money -= tier.price;
            tier.purchased = true;
        }

        equippedGunTier = tierIndex;
        ApplyGunStats(tierIndex);
        OnInventoryChanged?.Invoke();
        DeadweightHUD.Instance?.UpdateBagSummary(caughtItems.Count, money);
        DeadweightHUD.Instance?.ShowNotification($"Equipped {tier.gearName}!", 2.4f);
        return true;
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
