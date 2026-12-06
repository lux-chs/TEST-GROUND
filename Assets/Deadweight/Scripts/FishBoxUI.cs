using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FishBoxUI : MonoBehaviour
{
    public static FishBoxUI Instance { get; private set; }

    public GameObject panelRoot;
    public Transform bagListContainer;
    public Transform boxListContainer;
    public TextMeshProUGUI bagHeaderText;
    public TextMeshProUGUI boxHeaderText;
    public Button storeAllButton;
    public Button takeAllButton;
    public Button closeButton;

    private readonly List<GameObject> spawnedBagRows = new List<GameObject>();
    private readonly List<GameObject> spawnedBoxRows = new List<GameObject>();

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

        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.OnInventoryChanged += RefreshIfOpen;
        }

        if (storeAllButton != null) storeAllButton.onClick.AddListener(StoreAll);
        if (takeAllButton != null) takeAllButton.onClick.AddListener(TakeAll);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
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
        if (!IsOpen) return;

        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
        {
            Close();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
        {
            Close();
        }
    }

    public void Open()
    {
        if (panelRoot == null) return;
        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen) return;
        if (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen) return;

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

    private void StoreAll()
    {
        DeadweightInventory.Instance?.DepositAllFishToBox();
        Refresh();
    }

    private void TakeAll()
    {
        DeadweightInventory.Instance?.WithdrawAllFishFromBox();
        Refresh();
    }

    public void Refresh()
    {
        DeadweightInventory inv = DeadweightInventory.Instance;
        if (inv == null) return;

        foreach (GameObject go in spawnedBagRows) Destroy(go);
        spawnedBagRows.Clear();
        foreach (GameObject go in spawnedBoxRows) Destroy(go);
        spawnedBoxRows.Clear();

        IReadOnlyList<DeadweightInventory.CaughtItem> bag = inv.CaughtItems;
        IReadOnlyList<DeadweightInventory.CaughtItem> box = inv.StoredFish;

        if (bagHeaderText != null) bagHeaderText.text = $"YOUR BAG ({bag.Count}) — Click to Store";
        if (boxHeaderText != null) boxHeaderText.text = $"PORT FISH BOX ({box.Count}) — Click to Take";
        if (storeAllButton != null) storeAllButton.interactable = bag.Count > 0;
        if (takeAllButton != null) takeAllButton.interactable = box.Count > 0;

        if (bagListContainer != null)
        {
            for (int i = 0; i < bag.Count; i++)
            {
                int idx = i;
                DeadweightInventory.CaughtItem item = bag[i];
                FishRarity rarity = item.isHallucination
                    ? FishRarity.Anomaly
                    : DeepLureFishCatalog.ResolveRarity(item.itemName, false, item.rarity);
                Color bg = DeepLureFishCatalog.GetRarityRowBgColor(rarity, selected: false);
                string richName = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, rarity);
                Button row = CreateRowButton(
                    bagListContainer,
                    $"{richName} ({item.weightKg:0.0} kg)  <color=#8BE0A2>${item.sellValue}</color>   <color=#96E0B8>[STORE >]</color>",
                    bg);
                row.onClick.AddListener(() =>
                {
                    inv.DepositFishToBox(idx);
                    Refresh();
                });
                spawnedBagRows.Add(row.gameObject);
            }
        }

        if (boxListContainer != null)
        {
            for (int i = 0; i < box.Count; i++)
            {
                int idx = i;
                DeadweightInventory.CaughtItem item = box[i];
                FishRarity rarity = item.isHallucination
                    ? FishRarity.Anomaly
                    : DeepLureFishCatalog.ResolveRarity(item.itemName, false, item.rarity);
                Color bg = DeepLureFishCatalog.GetRarityRowBgColor(rarity, selected: false);
                string richName = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, rarity);
                Button row = CreateRowButton(
                    boxListContainer,
                    $"<color=#B8D4F0>[< TAKE]</color>   {richName} ({item.weightKg:0.0} kg)  <color=#8BE0A2>${item.sellValue}</color>",
                    bg);
                row.onClick.AddListener(() =>
                {
                    inv.WithdrawFishFromBox(idx);
                    Refresh();
                });
                spawnedBoxRows.Add(row.gameObject);
            }
        }
    }

    private static Button CreateRowButton(Transform parent, string label, Color bgColor)
    {
        GameObject obj = new GameObject("FishBoxRow");
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = 46f;
        le.minHeight = 46f;

        Image img = obj.AddComponent<Image>();
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        BlackwaterUITheme.ApplyButtonSprites(btn, img, bgColor);

        UIButtonHoverFX fx = obj.AddComponent<UIButtonHoverFX>();
        fx.targetImage = img;
        fx.baseColor = bgColor;

        GameObject txtObj = new GameObject("Label");
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform rt = txtObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(12f, 3f);
        rt.offsetMax = new Vector2(-12f, -3f);

        TextMeshProUGUI tmp = txtObj.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 15.5f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 11.5f;
        tmp.fontSizeMax = 15.5f;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.raycastTarget = false;
        return btn;
    }
}
