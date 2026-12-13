using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeadweightInventoryUI : MonoBehaviour
{
    public static DeadweightInventoryUI Instance { get; private set; }

    public GameObject panelRoot;
    public GameObject sellPageRoot;
    public GameObject shopPageRoot;
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI moneyText;
    public TextMeshProUGUI quotaSleepStatusText;
    public Button sellAllButton;
    public Button closeButton;
    public Button openShopButton;
    public Button backToSellPageButton;

    // Catch list & inspect area
    public Transform catchListContainer;
    public TextMeshProUGUI inspectTitleText;
    public TextMeshProUGUI inspectStatsText;
    public TextMeshProUGUI inspectFlavorText;
    public Button sellSelectedButton;

    // Shop area
    public Transform shopListContainer;

    private int selectedCatchIndex = -1;
    private bool currentShopIsBarnaby = true;
    private readonly List<GameObject> spawnedCatchRows = new List<GameObject>();
    private readonly List<GameObject> spawnedShopRows = new List<GameObject>();

    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    void Awake()
    {
        if (Instance != null && Instance != this && !Instance.gameObject.name.EndsWith("_PendingDestroy"))
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        if (panelRoot != null) panelRoot.SetActive(false);
        ShowSellPage();

        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.OnInventoryChanged += RefreshIfOpen;
        }

        if (sellSelectedButton != null) sellSelectedButton.onClick.AddListener(SellSelectedCatch);
        if (sellAllButton != null) sellAllButton.onClick.AddListener(SellAllCatches);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (openShopButton != null) openShopButton.onClick.AddListener(ShowShopPage);
        if (backToSellPageButton != null) backToSellPageButton.onClick.AddListener(ShowSellPage);
    }

    void OnDestroy()
    {
        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.OnInventoryChanged -= RefreshIfOpen;
        }
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
        {
            if (IsOpen) Close();
            return;
        }

        if (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlayingCutscene)
        {
            if (IsOpen) Close();
            return;
        }

        if (IsOpen && Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
        {
            Close();
        }
    }

    public void Open(bool startOnShopPage = false, bool isBarnabyShop = true)
    {
        if (panelRoot == null
            || (!FishmongerNPC.IsPlayerNearSeller && !HarborNPC.IsPlayerNearShopNpc)
            || (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen)
            || (FishBoxUI.Instance != null && FishBoxUI.Instance.IsOpen)) return;

        currentShopIsBarnaby = isBarnabyShop;
        if (startOnShopPage) ShowShopPage();
        else ShowSellPage();

        panelRoot.SetActive(true);
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Refresh();
    }

    public void Close()
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(false);
        if (GameFlowManager.Instance != null && GameFlowManager.Instance.IsGameplayActive)
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void RefreshIfOpen()
    {
        if (IsOpen) Refresh();
    }

    public void Refresh()
    {
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null) return;

        inv.ApplyConfiguredGearPrices();

        if (moneyText != null)
        {
            moneyText.text = $"CASH: ${inv.money}";
        }

        InsanityManager mgr = InsanityManager.Instance;
        if (quotaSleepStatusText != null && mgr != null)
        {
            bool hasCooler = DeadweightInventory.HasCoolerForSellingNow();
            string coolerNote = (!hasCooler && inv.CaughtItems.Count > 0)
                ? "   |   <color=#FF6B6B>Bring your Fish Cooler to sell fish!</color>"
                : "";
            if (mgr.IsPeaceRestored || mgr.IsBossDefeated)
            {
                quotaSleepStatusText.text = $"The fog has lifted — return to the cabin basement to face what you locked away.{coolerNote}";
            }
            else if (mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} (Morning Free Roam): Talk to Foreman Vance to start shift{coolerNote}";
            }
            else if (mgr.IsLastDay)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} (Final Day): {mgr.CatchesToday}/{mgr.TargetCatchesToday} caught{coolerNote}";
            }
            else if (mgr.IsReadyToSleep)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} Complete! Go to your cabin bed to sleep.{coolerNote}";
            }
            else if (mgr.CanTurnInQuest)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} Quota Met! Report to Foreman Vance to turn in.{coolerNote}";
            }
            else
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays}: {mgr.CatchesToday}/{mgr.TargetCatchesToday} caught{coolerNote}";
            }
        }

        RebuildCatchList(inv);
        RebuildShopList(inv);
        UpdateInspectArea(inv);
    }

    private void ShowSellPage()
    {
        if (sellPageRoot != null) sellPageRoot.SetActive(true);
        if (shopPageRoot != null) shopPageRoot.SetActive(false);
        if (titleText != null) titleText.text = "FISH SELLER";
        if (openShopButton != null) openShopButton.gameObject.SetActive(true);
        if (backToSellPageButton != null) backToSellPageButton.gameObject.SetActive(false);
    }

    private void ShowShopPage()
    {
        if (sellPageRoot != null) sellPageRoot.SetActive(false);
        if (shopPageRoot != null) shopPageRoot.SetActive(true);
        if (titleText != null) titleText.text = "GEAR SHOP";
        if (openShopButton != null) openShopButton.gameObject.SetActive(false);
        if (backToSellPageButton != null) backToSellPageButton.gameObject.SetActive(true);
        Refresh();
    }

    private void EnsureLayoutGroupStretches(Transform container)
    {
        if (container == null) return;
        VerticalLayoutGroup vlg = container.GetComponent<VerticalLayoutGroup>();
        if (vlg != null)
        {
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
        }
    }

    private void RebuildCatchList(DeadweightInventory inv)
    {
        foreach (GameObject go in spawnedCatchRows) Destroy(go);
        spawnedCatchRows.Clear();

        if (catchListContainer == null) return;
        EnsureLayoutGroupStretches(catchListContainer);

        IReadOnlyList<DeadweightInventory.CaughtItem> items = inv.CaughtItems;
        if (selectedCatchIndex >= items.Count) selectedCatchIndex = items.Count - 1;
        if (selectedCatchIndex < 0 && items.Count > 0) selectedCatchIndex = 0;

        for (int i = 0; i < items.Count; i++)
        {
            int idx = i;
            DeadweightInventory.CaughtItem item = items[i];
            bool selected = idx == selectedCatchIndex;
            FishRarity rarity = item.isHallucination
                ? FishRarity.Anomaly
                : DeepLureFishCatalog.ResolveRarity(item.itemName, false, item.rarity);
            Color bgColor = DeepLureFishCatalog.GetRarityRowBgColor(rarity, selected);

            string richName = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, rarity);
            string label = $"{richName}  ({item.weightKg:0.0} kg)  —  <color=#8BE0A2>${item.sellValue}</color>";
            Button btn = CreateListButton(catchListContainer, label, bgColor, 48f);
            btn.onClick.AddListener(() =>
            {
                selectedCatchIndex = idx;
                Refresh();
            });
            spawnedCatchRows.Add(btn.gameObject);
        }

        if (sellAllButton != null)
        {
            sellAllButton.interactable = items.Count > 0;
        }
    }

    private void RebuildShopList(DeadweightInventory inv)
    {
        foreach (GameObject go in spawnedShopRows) Destroy(go);
        spawnedShopRows.Clear();

        if (shopListContainer == null) return;
        EnsureLayoutGroupStretches(shopListContainer);

        // Sanity Pills & HP Pills (Barnaby — ONLY shown once unlocked on Day 3)
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        bool pillsUnlocked = loop == null || loop.pillsUnlocked;
        bool gunUnlocked = loop == null || loop.gunUnlocked;
        bool spotlightUnlocked = loop == null || loop.spotlightUnlocked;

        if (loop != null)
        {
            if (pillsUnlocked)
            {
                int pillCost = loop.GetSanityPillPrice();
                Button pillBtn = CreateListButton(shopListContainer,
                    $"SANITY PILL (Owned: {loop.sanityPills})  [BUY ${pillCost}]\n<size=14><color=#B8D9C7>Restores +{Mathf.RoundToInt(loop.pillRestoreAmount)}% Sanity. Press [H] anytime.</color></size>",
                    new Color(0.14f, 0.24f, 0.22f, 0.95f), 76f, BlackwaterUITheme.IconSanityPill);
                pillBtn.onClick.AddListener(() => { loop.BuySanityPill(); Refresh(); });
                spawnedShopRows.Add(pillBtn.gameObject);

                Button hpPillBtn = CreateListButton(shopListContainer,
                    $"HP PILL (Owned: {loop.hpPills})  [BUY ${loop.hpPillPrice}]\n<size=14><color=#F0C4C4>Restores +{Mathf.RoundToInt(loop.hpPillRestoreAmount)} HP immediately. Press [J] anytime.</color></size>",
                    new Color(0.28f, 0.14f, 0.16f, 0.95f), 76f, BlackwaterUITheme.IconFirstAid);
                hpPillBtn.onClick.AddListener(() => { loop.BuyHpPill(); Refresh(); });
                spawnedShopRows.Add(hpPillBtn.gameObject);
            }

            // Barnaby's Perks (sold in-game by Barnaby instead of the main lobby)
            if (currentShopIsBarnaby)
            {
                AddPerkShopButton(inv,
                    DeadweightMenuLobby.SupplyPerk.ReinforcedTackle,
                    "PERK: REINFORCED TACKLE",
                    "Faster bites, +16% reel power, 14% less tension & easier boss reel.",
                    new Color(0.16f, 0.24f, 0.34f, 0.95f),
                    BlackwaterUITheme.IconNote);

                if (gunUnlocked)
                {
                    AddPerkShopButton(inv,
                        DeadweightMenuLobby.SupplyPerk.HollowPointShells,
                        "PERK: HOLLOW-POINT SHELLS",
                        "+30% Rifle Damage across all gun upgrades.",
                        new Color(0.30f, 0.17f, 0.18f, 0.95f),
                        BlackwaterUITheme.IconAmmo);
                }

                AddPerkShopButton(inv,
                    DeadweightMenuLobby.SupplyPerk.HeavyRaincoat,
                    "PERK: HEAVY RAINCOAT",
                    "Increases Max HP to 140 & restores +40 HP.",
                    new Color(0.18f, 0.26f, 0.20f, 0.95f),
                    BlackwaterUITheme.IconFirstAid);
            }

            if (spotlightUnlocked)
            {
                int spotCost = loop.boatSpotlightLevel == 0 ? 75 : 160;
                string spotStatus = loop.boatSpotlightLevel >= 2 ? "MAX LEVEL" : $"UPGRADE ${spotCost}";
                Button spotBtn = CreateListButton(shopListContainer,
                    $"BOAT SPOTLIGHT Lv.{loop.boatSpotlightLevel}/2  [{spotStatus}]\n<size=14><color=#E5D8A8>Pierces dark fog, lowers boat sanity drain & slows shadows in its beam.</color></size>",
                    new Color(0.22f, 0.21f, 0.14f, 0.95f), 76f, BlackwaterUITheme.IconSpotlight);
                spotBtn.interactable = loop.boatSpotlightLevel < 2;
                spotBtn.onClick.AddListener(() =>
                {
                    if (loop.UpgradeSpotlight() && BoatController.ActiveBoat != null)
                    {
                        BoatController.ActiveBoat.RefreshSpotlightVisuals();
                    }
                    Refresh();
                });
                spawnedShopRows.Add(spotBtn.gameObject);
            }
        }

        // Rods section
        for (int i = 0; i < inv.rodTiers.Count; i++)
        {
            int tierIdx = i;
            DeadweightInventory.GearTier tier = inv.rodTiers[i];
            bool isEquipped = inv.equippedRodTier == i;
            CreateGearRow(
                $"ROD: {tier.gearName}\n<size=14><color=#B8C7D9>{tier.description}</color></size>",
                new Color(0.14f, 0.18f, 0.24f, 0.95f),
                tier.purchased,
                tier.price,
                isEquipped,
                BlackwaterUITheme.IconNote,
                () =>
                {
                    inv.UpgradeRod(tierIdx);
                },
                () =>
                {
                    inv.EquipRod(tierIdx);
                });
        }

        // Guns section — ONLY shown once the gun has been unlocked by Rusty Pete (Day 3+)
        if (gunUnlocked)
        {
            for (int i = 0; i < inv.gunTiers.Count; i++)
            {
                int tierIdx = i;
                DeadweightInventory.GearTier tier = inv.gunTiers[i];
                bool isEquipped = inv.equippedGunTier == i;
                CreateGearRow(
                    $"GUN: {tier.gearName}\n<size=14><color=#D9B8B8>{tier.description}</color></size>",
                    new Color(0.20f, 0.15f, 0.16f, 0.95f),
                    tier.purchased,
                    tier.price,
                    isEquipped,
                    BlackwaterUITheme.IconPistol,
                    () =>
                    {
                        inv.UpgradeGun(tierIdx);
                    },
                    () =>
                    {
                        inv.EquipGun(tierIdx);
                    });
            }
        }
    }

    private void CreateGearRow(string label, Color bgColor, bool purchased, int price, bool equipped, Sprite iconSprite, UnityEngine.Events.UnityAction upgradeAction, UnityEngine.Events.UnityAction equipAction)
    {
        GameObject row = new GameObject("GearRow");
        row.transform.SetParent(shopListContainer, false);
        LayoutElement rowLayout = row.AddComponent<LayoutElement>();
        rowLayout.preferredHeight = 76f;
        rowLayout.minHeight = 76f;
        Image rowImage = row.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(rowImage, BlackwaterUITheme.Panel, equipped ? new Color(0.24f, 0.48f, 0.34f, 1f) : bgColor);

        HorizontalLayoutGroup rowGroup = row.AddComponent<HorizontalLayoutGroup>();
        rowGroup.padding = new RectOffset(10, 10, 5, 5);
        rowGroup.spacing = 10f;
        rowGroup.childAlignment = TextAnchor.MiddleCenter;
        rowGroup.childControlWidth = true;
        rowGroup.childControlHeight = true;
        rowGroup.childForceExpandWidth = false;
        rowGroup.childForceExpandHeight = true;

        if (iconSprite != null)
        {
            GameObject iconObj = new GameObject("ItemIcon");
            iconObj.transform.SetParent(row.transform, false);
            LayoutElement iconLe = iconObj.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 54f;
            iconLe.minWidth = 54f;
            Image iconImg = iconObj.AddComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
        }

        GameObject labelObject = new GameObject("GearDescription");
        labelObject.transform.SetParent(row.transform, false);
        LayoutElement labelLayout = labelObject.AddComponent<LayoutElement>();
        labelLayout.flexibleWidth = 1f;
        TextMeshProUGUI labelText = labelObject.AddComponent<TextMeshProUGUI>();
        labelText.text = label;
        labelText.fontSize = 17f;
        labelText.color = Color.white;
        labelText.alignment = TextAlignmentOptions.Left;
        labelText.raycastTarget = false;

        Button upgradeButton = CreateActionButton(row.transform, purchased ? "OWNED" : $"UPGRADE ${price}", purchased ? new Color(0.20f, 0.24f, 0.28f, 1f) : new Color(0.48f, 0.36f, 0.16f, 1f));
        upgradeButton.interactable = !purchased;
        upgradeButton.onClick.AddListener(upgradeAction);

        Button equipButton = CreateActionButton(row.transform, equipped ? "EQUIPPED" : "EQUIP", new Color(0.22f, 0.42f, 0.30f, 1f));
        equipButton.interactable = purchased && !equipped;
        equipButton.onClick.AddListener(equipAction);
        spawnedShopRows.Add(row);
    }

    private void AddPerkShopButton(
        DeadweightInventory inv,
        DeadweightMenuLobby.SupplyPerk perk,
        string title,
        string description,
        Color color,
        Sprite iconSprite)
    {
        bool owned = inv.HasPerk(perk);
        int price = inv.GetPerkPrice(perk);
        string statusTag = owned ? "OWNED" : $"BUY ${price}";
        Color btnColor = owned ? new Color(0.22f, 0.36f, 0.26f, 0.95f) : color;
        Button btn = CreateListButton(
            shopListContainer,
            $"{title}  [{statusTag}]\n<size=14><color=#DCE4EC>{description}</color></size>",
            btnColor,
            76f,
            iconSprite);
        btn.interactable = !owned;
        btn.onClick.AddListener(() =>
        {
            if (inv.BuyPerk(perk))
            {
                Refresh();
            }
        });
        spawnedShopRows.Add(btn.gameObject);
    }

    private Button CreateActionButton(Transform parent, string label, Color color)
    {
        GameObject buttonObject = new GameObject(label.Replace(' ', '_'));
        buttonObject.transform.SetParent(parent, false);
        LayoutElement layout = buttonObject.AddComponent<LayoutElement>();
        layout.preferredWidth = 118f;
        layout.minWidth = 118f;

        Image image = buttonObject.AddComponent<Image>();
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        BlackwaterUITheme.ApplyButtonSprites(button, image, color);
        UIButtonHoverFX hover = buttonObject.AddComponent<UIButtonHoverFX>();
        hover.targetImage = image;
        hover.baseColor = color;

        GameObject textObject = new GameObject("Label");
        textObject.transform.SetParent(buttonObject.transform, false);
        RectTransform rect = textObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(4f, 2f);
        rect.offsetMax = new Vector2(-4f, -2f);
        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = label;
        text.fontSize = 15f;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return button;
    }

    private void UpdateInspectArea(DeadweightInventory inv)
    {
        IReadOnlyList<DeadweightInventory.CaughtItem> items = inv.CaughtItems;
        if (selectedCatchIndex < 0 || selectedCatchIndex >= items.Count)
        {
            if (inspectTitleText != null) inspectTitleText.text = "No Catch Selected";
            if (inspectStatsText != null) inspectStatsText.text = "Catch fish at the dock to inspect and sell them here.";
            if (inspectFlavorText != null) inspectFlavorText.text = "";
            if (sellSelectedButton != null) sellSelectedButton.interactable = false;
            return;
        }

        DeadweightInventory.CaughtItem item = items[selectedCatchIndex];
        FishRarity rarity = item.isHallucination
            ? FishRarity.Anomaly
            : DeepLureFishCatalog.ResolveRarity(item.itemName, false, item.rarity);
        DeepLureFishCatalog.FishSpeciesDef spec = item.isHallucination ? null : DeepLureFishCatalog.FindSpecies(item.itemName);
        float lenMeters = DeepLureFishCatalog.ComputeTargetLengthMeters(spec, item.weightKg);

        if (inspectTitleText != null)
        {
            inspectTitleText.text = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, rarity);
        }
        if (inspectStatsText != null)
        {
            string tierText = rarity == FishRarity.Mythic
                ? "<color=#FFB830><b>LEGENDARY MYTHIC</b></color>"
                : (rarity == FishRarity.Rare
                    ? "<color=#4AB8FF><b>RARE</b></color>"
                    : (rarity == FishRarity.Anomaly
                        ? "<color=#FF5454><b>UNSETTLING ANOMALY</b></color>"
                        : "<color=#D4E2EC>COMMON</color>"));
            string sizeInfo = item.isHallucination ? $"{item.weightKg:0.0} kg" : $"{item.weightKg:0.0} kg  ({lenMeters:0.00} m)";
            inspectStatsText.text = $"Tier: {tierText}  |  Size: {sizeInfo}  |  Day {item.caughtOnDay}  |  Value: <color=#8BE0A2><b>${item.sellValue}</b></color>";
        }
        if (inspectFlavorText != null)
        {
            inspectFlavorText.text = DeadweightInventory.HasCoolerForSellingNow()
                ? $"\"{item.flavorText}\""
                : $"\"{item.flavorText}\"\n<color=#FF6B6B><b>Requires Fish Cooler:</b> Carry or bring your Fish Cooler to Barnaby to sell.</color>";
        }
        if (sellSelectedButton != null) sellSelectedButton.interactable = true;
    }

    private void SellSelectedCatch()
    {
        DeadweightInventory.Instance?.SellItem(selectedCatchIndex);
    }

    private void SellAllCatches()
    {
        DeadweightInventory.Instance?.SellAll();
    }

    private Button CreateListButton(Transform parent, string label, Color bgColor, float height, Sprite iconSprite = null)
    {
        GameObject obj = new GameObject("ListItemBtn");
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;

        Image img = obj.AddComponent<Image>();
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        BlackwaterUITheme.ApplyButtonSprites(btn, img, bgColor);
        UIButtonHoverFX fx = obj.AddComponent<UIButtonHoverFX>();
        fx.targetImage = img;
        fx.baseColor = bgColor;

        float leftOffset = 12f;
        if (iconSprite != null)
        {
            GameObject iconObj = new GameObject("Icon");
            iconObj.transform.SetParent(obj.transform, false);
            RectTransform iconRt = iconObj.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(10f, 0f);
            iconRt.sizeDelta = new Vector2(height - 16f, height - 16f);
            Image iconImg = iconObj.AddComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            leftOffset = height + 4f;
        }

        GameObject txtObj = new GameObject("Label");
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform rt = txtObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(leftOffset, 4f);
        rt.offsetMax = new Vector2(-12f, -4f);

        TextMeshProUGUI tmp = txtObj.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 17f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 12f;
        tmp.fontSizeMax = 17f;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.raycastTarget = false;

        return btn;
    }
}
