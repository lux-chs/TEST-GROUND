using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeadweightInventoryUI : MonoBehaviour
{
    public static DeadweightInventoryUI Instance { get; private set; }

    public GameObject panelRoot;
    public TextMeshProUGUI moneyText;
    public TextMeshProUGUI quotaSleepStatusText;
    public Button sleepButton;
    public Button sellAllButton;
    public Button closeButton;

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

        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.OnInventoryChanged += RefreshIfOpen;
        }

        if (sellSelectedButton != null) sellSelectedButton.onClick.AddListener(SellSelectedCatch);
        if (sellAllButton != null) sellAllButton.onClick.AddListener(SellAllCatches);
        if (sleepButton != null) sleepButton.onClick.AddListener(TrySleepFromUI);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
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

        if (Input.GetKeyDown(KeyCode.I) || Input.GetKeyDown(KeyCode.Tab))
        {
            if (IsOpen) Close();
            else Open();
        }
        else if (IsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
        }
        else if (!IsOpen && Input.GetKeyDown(KeyCode.N))
        {
            InsanityManager mgr = InsanityManager.Instance;
            if (mgr != null && mgr.IsQuotaMetToday && !mgr.IsLastDay)
            {
                mgr.SleepToNextDay();
            }
        }
    }

    public void Open()
    {
        if (panelRoot == null) return;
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
                if (sleepButton != null) sleepButton.gameObject.SetActive(false);
            }
            else if (mgr.IsQuotaMetToday)
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays} Quota Met! Ready to sleep.";
                if (sleepButton != null) sleepButton.gameObject.SetActive(true);
            }
            else
            {
                quotaSleepStatusText.text = $"Day {mgr.currentDay}/{mgr.totalDays}: {mgr.CatchesToday}/{mgr.TargetCatchesToday} caught";
                if (sleepButton != null) sleepButton.gameObject.SetActive(false);
            }
        }

        RebuildCatchList(inv);
        RebuildShopList(inv);
        UpdateInspectArea(inv);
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

        // Rods section
        for (int i = 0; i < inv.rodTiers.Count; i++)
        {
            int tierIdx = i;
            DeadweightInventory.GearTier tier = inv.rodTiers[i];
            bool isEquipped = inv.equippedRodTier == i;
            string status = isEquipped ? "[EQUIPPED]" : tier.purchased ? "[EQUIP]" : $"[BUY ${tier.price}]";
            Color bgColor = isEquipped ? new Color(0.18f, 0.38f, 0.26f, 1f) : new Color(0.14f, 0.18f, 0.24f, 0.95f);

            Button btn = CreateListButton(shopListContainer, $"ROD: {tier.gearName}  {status}\n<size=14><color=#B8C7D9>{tier.description}</color></size>", bgColor, 76f);
            btn.onClick.AddListener(() => inv.BuyOrEquipRod(tierIdx));
            spawnedShopRows.Add(btn.gameObject);
        }

        // Guns section
        for (int i = 0; i < inv.gunTiers.Count; i++)
        {
            int tierIdx = i;
            DeadweightInventory.GearTier tier = inv.gunTiers[i];
            bool isEquipped = inv.equippedGunTier == i;
            string status = isEquipped ? "[EQUIPPED]" : tier.purchased ? "[EQUIP]" : $"[BUY ${tier.price}]";
            Color bgColor = isEquipped ? new Color(0.18f, 0.38f, 0.26f, 1f) : new Color(0.20f, 0.15f, 0.16f, 0.95f);

            Button btn = CreateListButton(shopListContainer, $"GUN: {tier.gearName}  {status}\n<size=14><color=#D9B8B8>{tier.description}</color></size>", bgColor, 76f);
            btn.onClick.AddListener(() => inv.BuyOrEquipGun(tierIdx));
            spawnedShopRows.Add(btn.gameObject);
        }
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

    private void TrySleepFromUI()
    {
        InsanityManager mgr = InsanityManager.Instance;
        if (mgr != null && mgr.IsQuotaMetToday && !mgr.IsLastDay)
        {
            Close();
            mgr.SleepToNextDay();
        }
    }

    private Button CreateListButton(Transform parent, string label, Color bgColor, float height)
    {
        GameObject obj = new GameObject("ListItemBtn");
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;

        Image img = obj.AddComponent<Image>();
        img.color = bgColor;

        Button btn = obj.AddComponent<Button>();
        UIButtonHoverFX fx = obj.AddComponent<UIButtonHoverFX>();
        fx.baseColor = bgColor;

        GameObject txtObj = new GameObject("Label");
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform rt = txtObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(12f, 4f);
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
