using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerInventoryUI : MonoBehaviour
{
    public static PlayerInventoryUI Instance { get; private set; }

    public GameObject panelRoot;
    public Transform itemListContainer;
    public TextMeshProUGUI moneyText;
    public TextMeshProUGUI emptyMessage;
    public Button closeButton;

    private readonly List<GameObject> spawnedRows = new List<GameObject>();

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
        if (closeButton != null) closeButton.onClick.AddListener(Close);

        if (DeadweightInventory.Instance != null)
        {
            DeadweightInventory.Instance.OnInventoryChanged += RefreshIfOpen;
        }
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

        if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying)
        {
            if (IsOpen) Close();
            return;
        }

        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen)
        {
            if (IsOpen) Close();
            return;
        }

        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen) return;
        if (FishBoxUI.Instance != null && FishBoxUI.Instance.IsOpen) return;

        if (Input.GetKeyDown(KeyCode.I) || Input.GetKeyDown(KeyCode.Tab))
        {
            if (IsOpen) Close();
            else Open();
        }
        else if (IsOpen && Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
        {
            Close();
        }
    }

    public void Open()
    {
        if (panelRoot == null || (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)) return;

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

    private void Refresh()
    {
        DeadweightInventory inventory = DeadweightInventory.Instance;
        if (inventory == null) return;

        if (moneyText != null) moneyText.text = $"CASH: ${inventory.money}";

        foreach (GameObject row in spawnedRows) Destroy(row);
        spawnedRows.Clear();

        IReadOnlyList<DeadweightInventory.CaughtItem> items = inventory.CaughtItems;
        if (emptyMessage != null) emptyMessage.gameObject.SetActive(items.Count == 0);

        if (itemListContainer == null) return;

        for (int i = 0; i < items.Count; i++)
        {
            DeadweightInventory.CaughtItem item = items[i];
            FishRarity rarity = item.isHallucination
                ? FishRarity.Anomaly
                : DeepLureFishCatalog.ResolveRarity(item.itemName, false, item.rarity);
            DeepLureFishCatalog.FishSpeciesDef spec = item.isHallucination ? null : DeepLureFishCatalog.FindSpecies(item.itemName);
            float lenMeters = DeepLureFishCatalog.ComputeTargetLengthMeters(spec, item.weightKg);

            GameObject row = new GameObject("InventoryItem");
            row.transform.SetParent(itemListContainer, false);
            LayoutElement layout = row.AddComponent<LayoutElement>();
            layout.preferredHeight = 48f;
            layout.minHeight = 48f;

            Image background = row.AddComponent<Image>();
            background.color = DeepLureFishCatalog.GetRarityRowBgColor(rarity, selected: false);
            background.raycastTarget = false;

            GameObject labelObject = new GameObject("ItemLabel");
            labelObject.transform.SetParent(row.transform, false);
            RectTransform rect = labelObject.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(14f, 4f);
            rect.offsetMax = new Vector2(-14f, -4f);

            TextMeshProUGUI label = labelObject.AddComponent<TextMeshProUGUI>();
            string richName = DeepLureFishCatalog.FormatFishRichLabel(item.itemName, rarity);
            string sizeStr = item.isHallucination ? $"{item.weightKg:0.0} kg" : $"{item.weightKg:0.0} kg ({lenMeters:0.00} m)";
            label.text = $"{richName}  |  {sizeStr}  |  <color=#8BE0A2>${item.sellValue}</color>  |  Day {item.caughtOnDay}";
            label.fontSize = 16.5f;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = 16.5f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Left;
            label.raycastTarget = false;

            spawnedRows.Add(row);
        }
    }
}
