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
    private readonly List<GameObject> spawnedCatchRows = new List<GameObject>();
    private readonly List<GameObject> spawnedShopRows = new List<GameObject>();

    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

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

        if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
        }
    }

    public void Open(bool startOnShopPage = false)
    {
        if (panelRoot == null
            || (!FishmongerNPC.IsPlayerNearSeller && !HarborNPC.IsPlayerNearShopNpc)
            || (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen)) return;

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
            if (mgr.IsLastDay)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} (Final Day): {mgr.CatchesToday}/{mgr.TargetCatchesToday} caught";
            }
            else if (mgr.IsQuotaMetToday)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} Quota Met! Go to your cabin bed to sleep.";
            }
            else
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays}: {mgr.CatchesToday}/{mgr.TargetCatchesToday} caught";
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
            Color bgColor = selected
                ? new Color(0.28f, 0.42f, 0.52f, 1f)
                : (item.isHallucination ? new Color(0.28f, 0.10f, 0.12f, 0.9f) : new Color(0.12f, 0.15f, 0.20f, 0.9f));

            string label = $"{item.itemName}  ({item.weightKg:0.0} kg)  —  ${item.sellValue}";
            Button btn = CreateListButton(catchListContainer, label, bgColor, 46f);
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

        // Sanity Pills (Barnaby) — uses existing salve_tin.png icon
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        if (loop != null)
        {
            int pillCost = loop.currentDay >= 5 ? loop.pillPrice + 20 : loop.pillPrice;
            Button pillBtn = CreateListButton(shopListContainer,
                $"SANITY PILL (Owned: {loop.sanityPills})  [BUY ${pillCost}]\n<size=14><color=#B8D9C7>Restores +{Mathf.RoundToInt(loop.pillRestoreAmount)}% Sanity. Press [H] anytime.</color></size>",
                new Color(0.14f, 0.24f, 0.22f, 0.95f), 76f, BlackwaterUITheme.IconSanityPill);
            pillBtn.onClick.AddListener(() => { loop.BuySanityPill(); Refresh(); });
            spawnedShopRows.Add(pillBtn.gameObject);

            int spotCost = loop.boatSpotlightLevel == 0 ? 75 : 160;
            string spotStatus = loop.boatSpotlightLevel >= 2 ? "MAX LEVEL" : $"UPGRADE ${spotCost}";
            Button spotBtn = CreateListButton(shopListContainer,
                $"BOAT SPOTLIGHT Lv.{loop.boatSpotlightLevel}/2  [{spotStatus}]\n<size=14><color=#E5D8A8>Pierces dark sanity fog on the water (Sister Mara upgrade).</color></size>",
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

        // Guns section — uses existing Weapon_02_Icon / pistol.png icon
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
        if (inspectTitleText != null) inspectTitleText.text = item.itemName;
        if (inspectStatsText != null)
        {
            string kind = item.isHallucination ? "Unsettling Remains" : "Fresh Catch";
            inspectStatsText.text = $"Type: {kind}  |  Weight: {item.weightKg:0.0} kg  |  Day {item.caughtOnDay}  |  Value: ${item.sellValue}";
        }
        if (inspectFlavorText != null) inspectFlavorText.text = $"\"{item.flavorText}\"";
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
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.raycastTarget = false;

        return btn;
    }
}
