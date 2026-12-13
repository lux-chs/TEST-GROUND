using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Self-building Achievement Toast Banner + Achievements & 30-Species Fish Log Panel.
/// Persists across scene reloads and integrates cleanly with Main Menu, Pause Menu, and gameplay [K].
/// </summary>
public class DeadweightAchievementUI : MonoBehaviour
{
    private enum FilterTab
    {
        All = 0,
        Fishing = 1,
        Endings = 2,
        Combat = 3,
        Harbor = 4,
        FishLog = 5
    }

    public static DeadweightAchievementUI Instance { get; private set; }

    public bool IsOpen => modalRoot != null && modalRoot.activeSelf;

    private Canvas rootCanvas;

    // Toast banner
    private RectTransform toastRect;
    private CanvasGroup toastCanvasGroup;
    private Image toastBorderImage;
    private TextMeshProUGUI toastHeaderText;
    private TextMeshProUGUI toastTitleText;
    private TextMeshProUGUI toastDescText;
    private readonly Queue<AchievementDef> toastQueue = new Queue<AchievementDef>();
    private Coroutine toastCoroutine;

    // Synthesized chime audio
    private AudioSource chimeSource;
    private AudioClip unlockChimeClip;

    // Modal panel
    private GameObject modalRoot;
    private TextMeshProUGUI summaryText;
    private Image summaryFillImage;
    private Transform listContent;
    private ScrollRect listScrollRect;
    private readonly List<GameObject> spawnedRows = new List<GameObject>();
    private readonly Dictionary<FilterTab, Button> tabButtons = new Dictionary<FilterTab, Button>();
    private FilterTab activeTab = FilterTab.All;

    // Context restore state when closing modal
    private bool openedFromGameplay;
    private float previousTimeScale = 1f;
    private GameObject hiddenParentPanel;

    public static DeadweightAchievementUI GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightAchievementUI existing = FindAnyObjectByType<DeadweightAchievementUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("Deadweight_AchievementUI");
        DontDestroyOnLoad(go);
        return go.AddComponent<DeadweightAchievementUI>();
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
        BuildCanvasAndPanels();
        BuildChimeAudio();
    }

    void OnEnable()
    {
        SubscribeToManager();
    }

    void Start()
    {
        SubscribeToManager();
    }

    void OnDisable()
    {
        if (DeadweightAchievementManager.Instance != null)
        {
            DeadweightAchievementManager.Instance.OnAchievementUnlocked -= HandleAchievementUnlocked;
            DeadweightAchievementManager.Instance.OnProgressChanged -= HandleProgressChanged;
        }
    }

    void Update()
    {
        if (IsOpen)
        {
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if ((Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
                || (openedFromGameplay && Input.GetKeyDown(KeyCode.K)))
            {
                Close();
            }
            return;
        }

        // Gameplay shortcut [K] to view Achievements & Fish Log when no other UI is open
        if (Input.GetKeyDown(KeyCode.K) && !BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            OpenFromGameplay();
        }
    }

    private void SubscribeToManager()
    {
        DeadweightAchievementManager mgr = DeadweightAchievementManager.GetOrCreate();
        if (mgr == null) return;
        mgr.OnAchievementUnlocked -= HandleAchievementUnlocked;
        mgr.OnAchievementUnlocked += HandleAchievementUnlocked;
        mgr.OnProgressChanged -= HandleProgressChanged;
        mgr.OnProgressChanged += HandleProgressChanged;
    }

    // ── Public Open / Close API ──────────────────────────────────────────────

    public void OpenFromMenuPanel(GameObject panelToTemporarilyHide = null)
    {
        DeadweightUIBuilder.EnsureEventSystemReady();
        openedFromGameplay = false;
        hiddenParentPanel = panelToTemporarilyHide;
        if (hiddenParentPanel != null) hiddenParentPanel.SetActive(false);

        if (modalRoot != null)
        {
            modalRoot.SetActive(true);
            modalRoot.transform.SetAsLastSibling();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshList();
    }

    public void OpenFromGameplay()
    {
        DeadweightUIBuilder.EnsureEventSystemReady();
        openedFromGameplay = true;
        hiddenParentPanel = null;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        if (modalRoot != null)
        {
            modalRoot.SetActive(true);
            modalRoot.transform.SetAsLastSibling();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshList();
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (modalRoot != null) modalRoot.SetActive(false);

        if (hiddenParentPanel != null)
        {
            hiddenParentPanel.SetActive(true);
            hiddenParentPanel = null;
        }

        if (openedFromGameplay)
        {
            openedFromGameplay = false;
            if (GameFlowManager.Instance != null && GameFlowManager.Instance.IsGameplayActive)
            {
                Time.timeScale = previousTimeScale > 0f ? previousTimeScale : 1f;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    // ── Toast Banner ─────────────────────────────────────────────────────────

    private void HandleAchievementUnlocked(AchievementDef def)
    {
        if (def == null) return;
        toastQueue.Enqueue(def);
        if (toastCoroutine == null)
        {
            toastCoroutine = StartCoroutine(RunToastQueue());
        }
    }

    private void HandleProgressChanged()
    {
        if (IsOpen) RefreshList();
    }

    private IEnumerator RunToastQueue()
    {
        while (toastQueue.Count > 0)
        {
            AchievementDef def = toastQueue.Dequeue();
            ShowToastContent(def);
            PlayUnlockChime();

            // Slide in directly below the Top-Left Stat Bar (StatusPanel ends at y=-222)
            Vector2 hiddenPos = new Vector2(-440f, -232f);
            Vector2 shownPos = new Vector2(20f, -232f);

            toastRect.gameObject.SetActive(true);
            toastRect.anchoredPosition = hiddenPos;
            toastCanvasGroup.alpha = 0f;

            // Slide in (unscaled so it works even if game is paused or in end screen)
            float t = 0f;
            const float slideInDur = 0.35f;
            while (t < slideInDur)
            {
                t += Time.unscaledDeltaTime;
                float u = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / slideInDur), 3f);
                toastRect.anchoredPosition = Vector2.Lerp(hiddenPos, shownPos, u);
                toastCanvasGroup.alpha = u;
                yield return null;
            }
            toastRect.anchoredPosition = shownPos;
            toastCanvasGroup.alpha = 1f;

            yield return new WaitForSecondsRealtime(4.0f);

            // Fade & slide out
            t = 0f;
            const float slideOutDur = 0.35f;
            while (t < slideOutDur)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / slideOutDur);
                toastRect.anchoredPosition = Vector2.Lerp(shownPos, hiddenPos, u * u);
                toastCanvasGroup.alpha = 1f - u;
                yield return null;
            }

            toastRect.gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(0.25f);
        }

        toastCoroutine = null;
    }

    private void ShowToastContent(AchievementDef def)
    {
        if (toastHeaderText != null)
        {
            toastHeaderText.text = def.isPlatinum
                ? "* PLATINUM ACHIEVEMENT UNLOCKED *"
                : "* ACHIEVEMENT UNLOCKED *";
            toastHeaderText.color = def.isPlatinum
                ? new Color(0.55f, 0.90f, 1f, 1f)
                : new Color(1f, 0.78f, 0.28f, 1f);
        }
        if (toastBorderImage != null)
        {
            toastBorderImage.color = def.isPlatinum
                ? new Color(0.45f, 0.85f, 1f, 0.95f)
                : new Color(0.95f, 0.72f, 0.22f, 0.95f);
        }
        if (toastTitleText != null) toastTitleText.text = def.title;
        if (toastDescText != null) toastDescText.text = def.description;
    }

    // ── List & Fish Log Rendering ────────────────────────────────────────────

    private void SelectTab(FilterTab tab)
    {
        activeTab = tab;
        RefreshList();
        if (listScrollRect != null)
        {
            listScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void RefreshList()
    {
        DeadweightAchievementManager mgr = DeadweightAchievementManager.GetOrCreate();
        if (mgr == null || listContent == null) return;

        // Update summary bar
        int unlocked = mgr.UnlockedCount;
        int total = Mathf.Max(1, mgr.TotalCount);
        int pct = Mathf.RoundToInt((unlocked / (float)total) * 100f);
        if (summaryText != null)
        {
            summaryText.text = $"ACHIEVEMENTS: <b>{unlocked} / {total}</b> ({pct}%)   |   FISH CATALOG: <b>{mgr.CaughtUniqueSpeciesCount} / {mgr.TotalCatalogSpeciesCount}</b>   |   ENDINGS: <b>{mgr.CompletedEndingsCount} / 3</b>";
        }
        if (summaryFillImage != null)
        {
            summaryFillImage.fillAmount = Mathf.Clamp01(unlocked / (float)total);
        }

        // Update tab highlight colors & fish log counter
        foreach (KeyValuePair<FilterTab, Button> kvp in tabButtons)
        {
            if (kvp.Value == null) continue;
            bool isSelected = kvp.Key == activeTab;
            Image img = kvp.Value.GetComponent<Image>();
            Color c = isSelected
                ? new Color(0.62f, 0.20f, 0.22f, 1f)
                : new Color(0.16f, 0.20f, 0.26f, 1f);
            Color effective = BlackwaterUITheme.ButtonNormal != null
                ? new Color(Mathf.Clamp01(c.r + 0.35f), Mathf.Clamp01(c.g + 0.35f), Mathf.Clamp01(c.b + 0.35f), 1f)
                : c;
            if (img != null) img.color = effective;
            UIButtonHoverFX fx = kvp.Value.GetComponent<UIButtonHoverFX>();
            if (fx != null) fx.baseColor = effective;

            if (kvp.Key == FilterTab.FishLog)
            {
                TextMeshProUGUI lbl = kvp.Value.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = $"FISH LOG ({mgr.CaughtUniqueSpeciesCount}/{mgr.TotalCatalogSpeciesCount})";
            }
        }

        // Clear existing rows
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null) Destroy(spawnedRows[i]);
        }
        spawnedRows.Clear();

        if (activeTab == FilterTab.FishLog)
        {
            BuildFishLogRows(mgr);
        }
        else
        {
            BuildAchievementRows(mgr);
        }
    }

    private void BuildAchievementRows(DeadweightAchievementManager mgr)
    {
        IReadOnlyList<AchievementDef> defs = mgr.Definitions;
        // Show unlocked first, then locked, keeping definition order within each group
        List<AchievementDef> filtered = new List<AchievementDef>();
        for (int i = 0; i < defs.Count; i++)
        {
            AchievementDef d = defs[i];
            if (!MatchesTab(d, activeTab)) continue;
            filtered.Add(d);
        }

        for (int i = 0; i < filtered.Count; i++)
        {
            CreateAchievementRow(mgr, filtered[i]);
        }
    }

    private static bool MatchesTab(AchievementDef def, FilterTab tab)
    {
        switch (tab)
        {
            case FilterTab.All: return true;
            case FilterTab.Fishing: return def.category == AchievementCategory.Fishing;
            case FilterTab.Endings: return def.category == AchievementCategory.Endings;
            case FilterTab.Combat: return def.category == AchievementCategory.Combat;
            case FilterTab.Harbor: return def.category == AchievementCategory.Harbor;
            default: return true;
        }
    }

    private void CreateAchievementRow(DeadweightAchievementManager mgr, AchievementDef def)
    {
        bool unlocked = mgr.IsUnlocked(def.id);
        int progress = mgr.GetProgress(def.id);
        int target = Mathf.Max(1, def.targetCount);
        float ratio = Mathf.Clamp01(progress / (float)target);

        GameObject row = new GameObject("AchRow_" + def.id);
        row.transform.SetParent(listContent, false);
        spawnedRows.Add(row);

        LayoutElement le = row.AddComponent<LayoutElement>();
        le.preferredHeight = target > 1 ? 86f : 72f;
        le.flexibleWidth = 1f;

        Image bg = row.AddComponent<Image>();
        bg.color = unlocked
            ? (def.isPlatinum ? new Color(0.10f, 0.22f, 0.28f, 0.92f) : new Color(0.14f, 0.19f, 0.14f, 0.90f))
            : new Color(0.08f, 0.09f, 0.12f, 0.85f);

        // Left accent stripe
        GameObject stripe = new GameObject("Accent");
        stripe.transform.SetParent(row.transform, false);
        RectTransform stripeRt = stripe.AddComponent<RectTransform>();
        stripeRt.anchorMin = new Vector2(0f, 0f);
        stripeRt.anchorMax = new Vector2(0f, 1f);
        stripeRt.pivot = new Vector2(0f, 0.5f);
        stripeRt.anchoredPosition = Vector2.zero;
        stripeRt.sizeDelta = new Vector2(6f, 0f);
        Image stripeImg = stripe.AddComponent<Image>();
        stripeImg.color = unlocked
            ? (def.isPlatinum ? new Color(0.45f, 0.88f, 1f, 1f) : new Color(0.95f, 0.74f, 0.24f, 1f))
            : new Color(0.28f, 0.30f, 0.36f, 1f);

        // Status badge on left
        string badgeStr = unlocked
            ? (def.isPlatinum ? "[PLAT]" : "[DONE]")
            : (def.isSecret ? "[???]" : "[LOCK]");
        Color badgeCol = unlocked
            ? (def.isPlatinum ? new Color(0.55f, 0.92f, 1f, 1f) : new Color(0.98f, 0.80f, 0.30f, 1f))
            : new Color(0.48f, 0.52f, 0.58f, 1f);

        TextMeshProUGUI badge = CreateAnchoredText(row.transform, "Badge", badgeStr,
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(18f, 0f), new Vector2(110f, 0f),
            18, TextAlignmentOptions.MidlineLeft, badgeCol);
        badge.fontStyle = FontStyles.Bold;

        // Title & Description
        string titleStr = (def.isSecret && !unlocked) ? "Secret Achievement" : def.title;
        string descStr = (def.isSecret && !unlocked)
            ? "Keep exploring Blackwater to uncover this hidden milestone."
            : def.description;

        Color titleCol = unlocked ? new Color(0.98f, 0.96f, 0.90f, 1f) : new Color(0.74f, 0.78f, 0.82f, 1f);
        Color descCol = unlocked ? new Color(0.78f, 0.86f, 0.80f, 1f) : new Color(0.56f, 0.60f, 0.66f, 1f);

        float rightMargin = target > 1 ? -230f : -130f;
        TextMeshProUGUI titleTmp = CreateAnchoredText(row.transform, "Title", titleStr,
            new Vector2(0f, 0.50f), new Vector2(1f, 1f), new Vector2(118f, -4f), new Vector2(rightMargin, -4f),
            21, TextAlignmentOptions.BottomLeft, titleCol);
        titleTmp.fontStyle = FontStyles.Bold;

        CreateAnchoredText(row.transform, "Desc", descStr,
            new Vector2(0f, 0f), new Vector2(1f, 0.50f), new Vector2(118f, 4f), new Vector2(rightMargin, 0f),
            16, TextAlignmentOptions.TopLeft, descCol);

        // Right-side progress bar / label
        if (target > 1)
        {
            string progLabel = $"{def.progressPrefix}{progress} / {def.progressPrefix}{target}";
            CreateAnchoredText(row.transform, "ProgText", progLabel,
                new Vector2(1f, 0.52f), new Vector2(1f, 1f), new Vector2(-220f, -4f), new Vector2(-18f, -4f),
                17, TextAlignmentOptions.BottomRight, unlocked ? new Color(0.58f, 0.92f, 0.66f) : new Color(0.80f, 0.84f, 0.90f));

            GameObject barBg = new GameObject("BarBg");
            barBg.transform.SetParent(row.transform, false);
            RectTransform barBgRt = barBg.AddComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(1f, 0.22f);
            barBgRt.anchorMax = new Vector2(1f, 0.42f);
            barBgRt.offsetMin = new Vector2(-216f, 0f);
            barBgRt.offsetMax = new Vector2(-18f, 0f);
            Image barBgImg = barBg.AddComponent<Image>();
            barBgImg.color = new Color(0.14f, 0.16f, 0.20f, 1f);

            GameObject barFill = new GameObject("BarFill");
            barFill.transform.SetParent(barBg.transform, false);
            RectTransform barFillRt = barFill.AddComponent<RectTransform>();
            barFillRt.anchorMin = Vector2.zero;
            barFillRt.anchorMax = new Vector2(ratio, 1f);
            barFillRt.offsetMin = Vector2.zero;
            barFillRt.offsetMax = Vector2.zero;
            Image barFillImg = barFill.AddComponent<Image>();
            barFillImg.color = unlocked ? new Color(0.32f, 0.78f, 0.46f, 1f) : new Color(0.82f, 0.60f, 0.22f, 1f);
        }
        else
        {
            string statusStr = unlocked ? "UNLOCKED" : "INCOMPLETE";
            CreateAnchoredText(row.transform, "StatusText", statusStr,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-150f, 0f), new Vector2(-18f, 0f),
                15, TextAlignmentOptions.MidlineRight, unlocked ? new Color(0.55f, 0.92f, 0.64f) : new Color(0.46f, 0.50f, 0.56f));
        }
    }

    private void BuildFishLogRows(DeadweightAchievementManager mgr)
    {
        BuildFishRaritySection(mgr, FishRarity.Common, "COMMON SPECIES (COASTAL & FRESHWATER)");
        BuildFishRaritySection(mgr, FishRarity.Rare, "RARE SPECIES (DEEP WATERS)");
        BuildFishRaritySection(mgr, FishRarity.Mythic, "MYTHIC SPECIES (LEGENDS OF THE ABYSS)");
    }

    private void BuildFishRaritySection(DeadweightAchievementManager mgr, FishRarity rarity, string headerTitle)
    {
        IReadOnlyList<DeepLureFishCatalog.FishSpeciesDef> all = DeepLureFishCatalog.AllSpecies;
        int caughtInTier = 0;
        int totalInTier = 0;
        List<DeepLureFishCatalog.FishSpeciesDef> tierList = new List<DeepLureFishCatalog.FishSpeciesDef>();

        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].rarity != rarity) continue;
            tierList.Add(all[i]);
            totalInTier++;
            if (mgr.HasCaughtSpecies(all[i].id)) caughtInTier++;
        }

        // Section header row
        GameObject headerObj = new GameObject("FishHeader_" + rarity);
        headerObj.transform.SetParent(listContent, false);
        spawnedRows.Add(headerObj);
        LayoutElement hle = headerObj.AddComponent<LayoutElement>();
        hle.preferredHeight = 38f;
        hle.flexibleWidth = 1f;
        Image hBg = headerObj.AddComponent<Image>();
        hBg.color = new Color(0.11f, 0.13f, 0.17f, 0.95f);

        Color rarityCol = DeepLureFishCatalog.GetRarityColor(rarity);
        TextMeshProUGUI hTxt = CreateAnchoredText(headerObj.transform, "HeaderLabel",
            $"{headerTitle}  —  {caughtInTier} / {totalInTier}",
            Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, 0f),
            18, TextAlignmentOptions.MidlineLeft, rarityCol);
        hTxt.fontStyle = FontStyles.Bold;

        // Species rows
        for (int i = 0; i < tierList.Count; i++)
        {
            DeepLureFishCatalog.FishSpeciesDef spec = tierList[i];
            bool caught = mgr.HasCaughtSpecies(spec.id);
            float bestKg = mgr.GetBestWeightForSpecies(spec.id);
            int count = mgr.GetCatchCountForSpecies(spec.id);

            GameObject row = new GameObject("FishRow_" + spec.id);
            row.transform.SetParent(listContent, false);
            spawnedRows.Add(row);

            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;
            le.flexibleWidth = 1f;

            Image bg = row.AddComponent<Image>();
            bg.color = caught ? new Color(0.12f, 0.16f, 0.15f, 0.88f) : new Color(0.07f, 0.08f, 0.10f, 0.78f);

            string nameLabel = caught
                ? $"[CAUGHT]  {spec.displayName}"
                : "[  ???  ]  Undiscovered Species";
            Color nameCol = caught ? rarityCol : new Color(0.46f, 0.50f, 0.56f, 1f);

            TextMeshProUGUI nameTmp = CreateAnchoredText(row.transform, "Name", nameLabel,
                new Vector2(0f, 0f), new Vector2(0.55f, 1f), new Vector2(18f, 0f), new Vector2(0f, 0f),
                18, TextAlignmentOptions.MidlineLeft, nameCol);
            if (caught) nameTmp.fontStyle = FontStyles.Bold;

            string rightInfo = caught
                ? $"Best: {bestKg:0.0} kg   |   Caught: x{count}"
                : $"Weight Range: {spec.minWeightKg:0.0}-{spec.maxWeightKg:0.0} kg";
            CreateAnchoredText(row.transform, "Stats", rightInfo,
                new Vector2(0.55f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-18f, 0f),
                16, TextAlignmentOptions.MidlineRight, caught ? new Color(0.84f, 0.90f, 0.86f) : new Color(0.42f, 0.46f, 0.52f));
        }
    }

    // ── Canvas & Widget Construction ─────────────────────────────────────────

    private void BuildCanvasAndPanels()
    {
        GameObject canvasObj = new GameObject("Deadweight_Achievements_Canvas");
        canvasObj.transform.SetParent(transform, false);
        rootCanvas = canvasObj.AddComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 95;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObj.AddComponent<GraphicRaycaster>();

        BuildToastBanner(canvasObj.transform);
        BuildModalPanel(canvasObj.transform);
    }

    private void BuildToastBanner(Transform canvasTransform)
    {
        GameObject toastObj = new GameObject("AchievementToast");
        toastObj.transform.SetParent(canvasTransform, false);
        toastRect = toastObj.AddComponent<RectTransform>();
        toastRect.anchorMin = new Vector2(0f, 1f);
        toastRect.anchorMax = new Vector2(0f, 1f);
        toastRect.pivot = new Vector2(0f, 1f);
        toastRect.sizeDelta = new Vector2(416f, 104f);
        toastRect.anchoredPosition = new Vector2(-440f, -232f);

        toastCanvasGroup = toastObj.AddComponent<CanvasGroup>();
        toastCanvasGroup.blocksRaycasts = false;
        toastCanvasGroup.interactable = false;

        Image bg = toastObj.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.06f, 0.09f, 0.95f);

        GameObject border = new GameObject("TopAccent");
        border.transform.SetParent(toastObj.transform, false);
        RectTransform bRt = border.AddComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0f, 1f);
        bRt.anchorMax = new Vector2(1f, 1f);
        bRt.pivot = new Vector2(0.5f, 1f);
        bRt.anchoredPosition = Vector2.zero;
        bRt.sizeDelta = new Vector2(0f, 5f);
        toastBorderImage = border.AddComponent<Image>();
        toastBorderImage.color = new Color(0.95f, 0.72f, 0.22f, 0.95f);

        toastHeaderText = CreateAnchoredText(toastObj.transform, "Header", "* ACHIEVEMENT UNLOCKED *",
            new Vector2(0f, 0.66f), new Vector2(1f, 0.94f), new Vector2(16f, 0f), new Vector2(-16f, 0f),
            14, TextAlignmentOptions.MidlineLeft, new Color(1f, 0.78f, 0.28f));
        toastHeaderText.fontStyle = FontStyles.Bold;

        toastTitleText = CreateAnchoredText(toastObj.transform, "Title", "First Cast",
            new Vector2(0f, 0.36f), new Vector2(1f, 0.68f), new Vector2(16f, 0f), new Vector2(-16f, 0f),
            22, TextAlignmentOptions.MidlineLeft, Color.white);
        toastTitleText.fontStyle = FontStyles.Bold;

        toastDescText = CreateAnchoredText(toastObj.transform, "Desc", "Catch your first fish.",
            new Vector2(0f, 0.06f), new Vector2(1f, 0.38f), new Vector2(16f, 0f), new Vector2(-16f, 0f),
            15, TextAlignmentOptions.MidlineLeft, new Color(0.80f, 0.84f, 0.88f));

        toastObj.SetActive(false);
    }

    private void BuildModalPanel(Transform canvasTransform)
    {
        modalRoot = DeadweightUIBuilder.CreatePanel(canvasTransform, "AchievementsModalRoot",
            Vector2.zero, Vector2.one, new Color(0.01f, 0.02f, 0.03f, 0.84f));

        GameObject window = DeadweightUIBuilder.CreatePanel(modalRoot.transform, "AchievementsWindow",
            new Vector2(0.11f, 0.07f), new Vector2(0.89f, 0.93f), new Color(0.03f, 0.04f, 0.06f, 0.96f));

        DeadweightUIBuilder.CreateLabel(window.transform, "Title", "ACHIEVEMENTS & FISH LOG",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -44f),
            36, TextAlignmentOptions.Center, 900f, new Color(0.96f, 0.93f, 0.88f));

        // Summary text + progress bar
        summaryText = DeadweightUIBuilder.CreateLabel(window.transform, "SummaryText", "",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f),
            18, TextAlignmentOptions.Center, 1280f, new Color(0.82f, 0.88f, 0.92f), 32f);

        GameObject progBg = new GameObject("OverallProgressBg");
        progBg.transform.SetParent(window.transform, false);
        RectTransform pBgRt = progBg.AddComponent<RectTransform>();
        pBgRt.anchorMin = new Vector2(0.04f, 0.855f);
        pBgRt.anchorMax = new Vector2(0.96f, 0.875f);
        pBgRt.offsetMin = Vector2.zero;
        pBgRt.offsetMax = Vector2.zero;
        Image pBgImg = progBg.AddComponent<Image>();
        pBgImg.color = new Color(0.14f, 0.16f, 0.20f, 1f);

        GameObject progFill = new GameObject("OverallProgressFill");
        progFill.transform.SetParent(progBg.transform, false);
        RectTransform pFillRt = progFill.AddComponent<RectTransform>();
        pFillRt.anchorMin = Vector2.zero;
        pFillRt.anchorMax = Vector2.one;
        pFillRt.offsetMin = Vector2.zero;
        pFillRt.offsetMax = Vector2.zero;
        summaryFillImage = progFill.AddComponent<Image>();
        summaryFillImage.color = new Color(0.92f, 0.70f, 0.24f, 1f);
        summaryFillImage.type = Image.Type.Filled;
        summaryFillImage.fillMethod = Image.FillMethod.Horizontal;
        summaryFillImage.fillAmount = 0f;

        // Filter Tab Buttons
        BuildTabButton(window.transform, FilterTab.All, "ALL", 0.11f);
        BuildTabButton(window.transform, FilterTab.Fishing, "FISHING", 0.26f);
        BuildTabButton(window.transform, FilterTab.Endings, "ENDINGS", 0.41f);
        BuildTabButton(window.transform, FilterTab.Combat, "COMBAT", 0.56f);
        BuildTabButton(window.transform, FilterTab.Harbor, "HARBOR", 0.71f);
        BuildTabButton(window.transform, FilterTab.FishLog, "FISH LOG (0/30)", 0.875f, 230f);

        // Scroll View
        GameObject scrollObj = new GameObject("AchievementsScrollView");
        scrollObj.transform.SetParent(window.transform, false);
        RectTransform scrollRt = scrollObj.AddComponent<RectTransform>();
        scrollRt.anchorMin = new Vector2(0.04f, 0.13f);
        scrollRt.anchorMax = new Vector2(0.96f, 0.76f);
        scrollRt.offsetMin = Vector2.zero;
        scrollRt.offsetMax = Vector2.zero;

        Image scrollBg = scrollObj.AddComponent<Image>();
        scrollBg.color = new Color(0.02f, 0.03f, 0.04f, 0.75f);

        listScrollRect = scrollObj.AddComponent<ScrollRect>();
        listScrollRect.horizontal = false;
        listScrollRect.vertical = true;
        listScrollRect.movementType = ScrollRect.MovementType.Clamped;
        listScrollRect.scrollSensitivity = 36f;

        GameObject viewport = new GameObject("Viewport");
        viewport.transform.SetParent(scrollObj.transform, false);
        RectTransform vpRt = viewport.AddComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(8f, 8f);
        vpRt.offsetMax = new Vector2(-8f, -8f);
        viewport.AddComponent<RectMask2D>();
        Image vpImg = viewport.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0.001f);
        listScrollRect.viewport = vpRt;

        GameObject content = new GameObject("Content");
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRt = content.AddComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(6, 6, 6, 6);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        listScrollRect.content = contentRt;
        listContent = content.transform;

        // Footer hint + Close button
        DeadweightUIBuilder.CreateLabel(window.transform, "FooterHint",
            "Progress saves automatically across runs. Press [K] in-game or [Esc] to close.",
            new Vector2(0.04f, 0.06f), new Vector2(0.04f, 0.06f), new Vector2(360f, 0f),
            16, TextAlignmentOptions.MidlineLeft, 720f, new Color(0.60f, 0.65f, 0.70f), 40f);

        Button closeBtn = DeadweightUIBuilder.CreateButton(window.transform, "CloseAchievementsBtn", "CLOSE [Esc]",
            new Vector2(0.87f, 0.065f), new Vector2(240f, 52f), new Color(0.55f, 0.15f, 0.18f, 1f), 20);
        closeBtn.onClick.AddListener(Close);

        modalRoot.SetActive(false);
    }

    private void BuildTabButton(Transform parent, FilterTab tab, string label, float anchorX, float width = 185f)
    {
        Button btn = DeadweightUIBuilder.CreateButton(parent, "Tab_" + tab, label,
            new Vector2(anchorX, 0.805f), new Vector2(width, 44f), new Color(0.16f, 0.20f, 0.26f, 1f), 17);
        FilterTab captured = tab;
        btn.onClick.AddListener(() => SelectTab(captured));
        tabButtons[tab] = btn;
    }

    private static TextMeshProUGUI CreateAnchoredText(
        Transform parent,
        string name,
        string initialText,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax,
        float fontSize,
        TextAlignmentOptions align,
        Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (tmp.font == null && TMP_Settings.defaultFontAsset != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
        }
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color;
        tmp.raycastTarget = false;
        if (tmp.fontSharedMaterial != null)
        {
            tmp.outlineWidth = 0.14f;
            tmp.outlineColor = new Color32(8, 10, 14, 210);
        }
        return tmp;
    }

    // ── Procedural Unlock Chime ──────────────────────────────────────────────

    private void BuildChimeAudio()
    {
        chimeSource = gameObject.AddComponent<AudioSource>();
        chimeSource.playOnAwake = false;
        chimeSource.spatialBlend = 0f;
        chimeSource.volume = 0.35f;

        const int sampleRate = 22050;
        const float duration = 0.55f;
        int samples = Mathf.RoundToInt(sampleRate * duration);
        float[] pcm = new float[samples];

        // Warm 2-note maritime bell chime (D5 -> A5)
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float n1 = Mathf.Sin(2f * Mathf.PI * 587.33f * t) * Mathf.Exp(-t * 7.5f);
            float t2 = Mathf.Max(0f, t - 0.11f);
            float n2 = t >= 0.11f ? Mathf.Sin(2f * Mathf.PI * 880f * t2) * Mathf.Exp(-t2 * 6.0f) : 0f;
            pcm[i] = Mathf.Clamp((n1 * 0.45f + n2 * 0.55f), -1f, 1f);
        }

        unlockChimeClip = AudioClip.Create("AchievementUnlockChime", samples, 1, sampleRate, false);
        unlockChimeClip.SetData(pcm, 0);
    }

    private void PlayUnlockChime()
    {
        // Delegated to DeadweightAudioManager UI bus (triggered by DeadweightAchievementManager) so no duplicate un-routed chime plays
        if (DeadweightAudioManager.Instance != null) return;
        if (chimeSource != null && unlockChimeClip != null)
        {
            chimeSource.PlayOneShot(unlockChimeClip, 0.35f);
        }
    }
}
