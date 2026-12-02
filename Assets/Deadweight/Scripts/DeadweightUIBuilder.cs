using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class DeadweightUIBuilder
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapOnPlay()
    {
        // Only bootstrap in scenes that actually contain our player or Deadweight components
        BasicBehaviour player = Object.FindAnyObjectByType<BasicBehaviour>();
        HotbarManager hotbar = Object.FindAnyObjectByType<HotbarManager>();
        if (player == null && hotbar == null && Object.FindAnyObjectByType<DeadweightMenuLobby>() == null)
        {
            return;
        }

        EnsureEventSystemReady();
        EnsureGameplaySystemsAndUI();
    }

    public static void EnsureEventSystemReady()
    {
        EventSystem es = Object.FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            es = esObj.AddComponent<EventSystem>();
        }

        es.enabled = true;
        es.gameObject.SetActive(true);

        // Remove any conflicting non-legacy UI input modules so StandaloneInputModule works reliably with UnityEngine.Input
        BaseInputModule[] modules = es.GetComponents<BaseInputModule>();
        StandaloneInputModule standalone = null;
        foreach (BaseInputModule mod in modules)
        {
            if (mod is StandaloneInputModule sim)
            {
                standalone = sim;
            }
            else if (mod != null)
            {
                Object.DestroyImmediate(mod);
            }
        }

        if (standalone == null)
        {
            standalone = es.gameObject.AddComponent<StandaloneInputModule>();
        }

        standalone.enabled = true;
    }

    public static void EnsureGameplaySystemsAndUI()
    {
        BasicBehaviour player = Object.FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            if (player.GetComponent<RifleShooter>() == null) player.gameObject.AddComponent<RifleShooter>();
            if (player.GetComponent<PlayerHealth>() == null) player.gameObject.AddComponent<PlayerHealth>();
            if (player.GetComponent<FishingController>() == null) player.gameObject.AddComponent<FishingController>();
        }

        GameObject managersRoot = GameObject.Find("Deadweight_Managers");
        if (managersRoot == null)
        {
            managersRoot = new GameObject("Deadweight_Managers");
        }

        GameFlowManager flowMgr = Object.FindAnyObjectByType<GameFlowManager>();
        if (flowMgr == null) flowMgr = managersRoot.AddComponent<GameFlowManager>();

        InsanityManager insanity = Object.FindAnyObjectByType<InsanityManager>();
        if (insanity == null)
        {
            insanity = managersRoot.AddComponent<InsanityManager>();
            insanity.sunOrMoonLight = Object.FindAnyObjectByType<Light>();
        }

        EnemySpawner spawner = Object.FindAnyObjectByType<EnemySpawner>();
        if (spawner == null) spawner = managersRoot.AddComponent<EnemySpawner>();
        insanity.enemySpawner = spawner;

        if (Object.FindAnyObjectByType<CutsceneDialogueManager>() == null)
        {
            managersRoot.AddComponent<CutsceneDialogueManager>();
        }

        if (Object.FindAnyObjectByType<DeadweightInventory>() == null)
        {
            managersRoot.AddComponent<DeadweightInventory>();
        }

        if (Object.FindAnyObjectByType<BlackwaterLoopManager>() == null)
        {
            managersRoot.AddComponent<BlackwaterLoopManager>();
        }

        EnsureWorldPlaceholders();

        DeadweightHUD hud = Object.FindAnyObjectByType<DeadweightHUD>();
        DeadweightInventoryUI invUi = hud != null ? hud.GetComponentInChildren<DeadweightInventoryUI>(true) : null;
        PlayerInventoryUI playerInventoryUi = hud != null ? hud.GetComponentInChildren<PlayerInventoryUI>(true) : null;
        bool needsHudRebuild = hud == null || hud.dialogueRoot == null || hud.bossHealthRoot == null
                               || hud.bagSummaryText == null || hud.dayBannerRoot == null || flowMgr.pausePanel == null
                               || invUi == null || invUi.catchListContainer == null || invUi.sellPageRoot == null || invUi.shopPageRoot == null
                               || invUi.openShopButton == null || invUi.backToSellPageButton == null
                               || invUi.catchListContainer.GetComponentInParent<ScrollRect>(true) == null;
        needsHudRebuild = needsHudRebuild || playerInventoryUi == null || playerInventoryUi.itemListContainer == null;
        if (needsHudRebuild)
        {
            if (hud != null) Object.DestroyImmediate(hud.gameObject);
            BuildHUDCanvas(flowMgr);
        }

        DeadweightMenuLobby menuLobby = Object.FindAnyObjectByType<DeadweightMenuLobby>();
        if (menuLobby == null)
        {
            menuLobby = managersRoot.AddComponent<DeadweightMenuLobby>();
        }

        if (menuLobby.menuCanvasRoot == null || menuLobby.enterLobbyButton == null || menuLobby.startRunButton == null)
        {
            BuildMenuAndLobbyCanvas(menuLobby);
        }
    }

    public static DeadweightHUD BuildHUDCanvas(GameFlowManager flowMgr)
    {
        GameObject old = GameObject.Find("Deadweight_HUD_Canvas");
        if (old != null) Object.DestroyImmediate(old);

        GameObject canvasObj = new GameObject("Deadweight_HUD_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasObj.AddComponent<GraphicRaycaster>();
        DeadweightHUD hud = canvasObj.AddComponent<DeadweightHUD>();

        // Vignette overlay (non-blocking)
        GameObject vigObj = new GameObject("InsanityVignette");
        vigObj.transform.SetParent(canvasObj.transform, false);
        RectTransform vigRt = vigObj.AddComponent<RectTransform>();
        vigRt.anchorMin = Vector2.zero;
        vigRt.anchorMax = Vector2.one;
        vigRt.offsetMin = Vector2.zero;
        vigRt.offsetMax = Vector2.zero;
        Image vigImg = vigObj.AddComponent<Image>();
        vigImg.color = new Color(0.45f, 0f, 0f, 0f);
        vigImg.raycastTarget = false;
        hud.vignetteOverlay = vigImg;

        // PSX Horror Status Panel (top-left) with Health Bar, Sanity/Insanity Bar & Sanity Pills Icon
        GameObject statusPanel = CreatePanel(canvasObj.transform, "StatusPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Color(0.85f, 0.88f, 0.90f, 0.92f));
        RectTransform statusRt = statusPanel.GetComponent<RectTransform>();
        statusRt.pivot = new Vector2(0f, 1f);
        statusRt.anchoredPosition = new Vector2(18f, -14f);
        statusRt.sizeDelta = new Vector2(360f, 152f);
        Image statusBg = statusPanel.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(statusBg, BlackwaterUITheme.Panel, new Color(0.75f, 0.80f, 0.82f, 0.92f));
        statusBg.raycastTarget = false;

        hud.dayText = CreateLabel(canvasObj.transform, "DayText", "DAY 1", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(190f, -32f), 24, TextAlignmentOptions.Left);
        hud.healthText = CreateLabel(canvasObj.transform, "HealthText", "HP 100/100", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(190f, -66f), 20, TextAlignmentOptions.Left);
        hud.insanityText = CreateLabel(canvasObj.transform, "InsanityText", "INSANITY 0%", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(190f, -98f), 20, TextAlignmentOptions.Left);

        // Sanity Pills HUD badge using existing salve_tin.png icon
        GameObject pillBadge = new GameObject("SanityPillsBadge");
        pillBadge.transform.SetParent(statusPanel.transform, false);
        RectTransform pillRt = pillBadge.AddComponent<RectTransform>();
        pillRt.anchorMin = new Vector2(0f, 0f);
        pillRt.anchorMax = new Vector2(0f, 0f);
        pillRt.pivot = new Vector2(0f, 0f);
        pillRt.anchoredPosition = new Vector2(14f, 10f);
        pillRt.sizeDelta = new Vector2(32f, 32f);
        Image pillIcon = pillBadge.AddComponent<Image>();
        pillIcon.sprite = BlackwaterUITheme.IconSanityPill;
        pillIcon.preserveAspect = true;
        pillIcon.raycastTarget = false;
        pillIcon.enabled = pillIcon.sprite != null;

        int initialPills = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.sanityPills : 1;
        hud.sanityPillsText = CreateLabel(statusPanel.transform, "SanityPillsText", $"PILLS: {initialPills} [H]", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(165f, 26f), 18, TextAlignmentOptions.Left, 220f, new Color(0.76f, 0.94f, 0.82f));

        // PSX Status Bars inside StatusPanel
        hud.healthSlider = CreateStatusBar(statusPanel.transform, "HealthBar", new Vector2(215f, -54f), new Vector2(130f, 14f), BlackwaterUITheme.BarSteady, new Color(0.32f, 0.78f, 0.44f, 1f), out hud.healthFillImage);
        hud.insanitySlider = CreateStatusBar(statusPanel.transform, "InsanityBar", new Vector2(215f, -86f), new Vector2(130f, 14f), BlackwaterUITheme.BarPoison, new Color(0.68f, 0.25f, 0.78f, 1f), out _);

        hud.objectiveText = CreateLabel(canvasObj.transform, "ObjectiveText", "Day 1: Board your boat at the pier & sail to Deep Water", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), 24, TextAlignmentOptions.Center, 960f);

        // Boss Health Bar
        GameObject bossRoot = new GameObject("BossHealthBar");
        bossRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform bossRt = bossRoot.AddComponent<RectTransform>();
        bossRt.anchorMin = new Vector2(0.5f, 1f);
        bossRt.anchorMax = new Vector2(0.5f, 1f);
        bossRt.anchoredPosition = new Vector2(0f, -95f);
        bossRt.sizeDelta = new Vector2(540f, 22f);
        Image bossBg = bossRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bossBg, BlackwaterUITheme.ProgressBg, new Color(0.85f, 0.85f, 0.85f, 0.95f));
        bossBg.raycastTarget = false;
        Slider bossSlider = bossRoot.AddComponent<Slider>();
        bossSlider.interactable = false;
        GameObject bossFill = new GameObject("Fill");
        bossFill.transform.SetParent(bossRoot.transform, false);
        RectTransform bossFillRt = bossFill.AddComponent<RectTransform>();
        bossFillRt.anchorMin = Vector2.zero;
        bossFillRt.anchorMax = Vector2.one;
        bossFillRt.offsetMin = Vector2.zero;
        bossFillRt.offsetMax = Vector2.zero;
        Image bossFillImg = bossFill.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bossFillImg, BlackwaterUITheme.ProgressFill, new Color(0.82f, 0.16f, 0.20f, 1f));
        bossFillImg.raycastTarget = false;
        bossSlider.fillRect = bossFillRt;
        hud.bossHealthRoot = bossRoot;
        hud.bossHealthSlider = bossSlider;
        hud.bossNameText = CreateLabel(bossRoot.transform, "BossName", "THE DROWNING ECHO", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 18f), 20, TextAlignmentOptions.Center, 540f);

        // Prompt
        GameObject promptObj = new GameObject("InteractionPrompt");
        promptObj.transform.SetParent(canvasObj.transform, false);
        hud.promptRoot = promptObj;
        hud.promptText = CreateLabel(promptObj.transform, "PromptText", "", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 215f), 24, TextAlignmentOptions.Center, 900f);

        // Notification
        GameObject notifObj = new GameObject("NotificationBanner");
        notifObj.transform.SetParent(canvasObj.transform, false);
        hud.notificationRoot = notifObj;
        hud.notificationText = CreateLabel(notifObj.transform, "NotificationText", "", new Vector2(0.5f, 0.72f), new Vector2(0.5f, 0.72f), Vector2.zero, 26, TextAlignmentOptions.Center, 960f);

        // Ammo & Bag Summary
        hud.ammoText = CreateLabel(canvasObj.transform, "AmmoText", "AMMO: 12 / 12", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-190f, 60f), 24, TextAlignmentOptions.Right);
        hud.bagSummaryText = CreateLabel(canvasObj.transform, "BagSummaryText", "BAG: 0  |  $0  [I] Inventory", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-240f, -32f), 21, TextAlignmentOptions.Right, 420f);

        // Fishing Progress Bar
        GameObject progRoot = new GameObject("FishingProgressBar");
        progRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform progRt = progRoot.AddComponent<RectTransform>();
        progRt.anchorMin = new Vector2(0.5f, 0f);
        progRt.anchorMax = new Vector2(0.5f, 0f);
        progRt.anchoredPosition = new Vector2(0f, 165f);
        progRt.sizeDelta = new Vector2(300f, 20f);
        Image progBg = progRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(progBg, BlackwaterUITheme.ProgressBg, new Color(0.85f, 0.85f, 0.85f, 0.92f));
        progBg.raycastTarget = false;
        Slider progSlider = progRoot.AddComponent<Slider>();
        progSlider.interactable = false;
        progSlider.minValue = 0f;
        progSlider.maxValue = 1f;
        GameObject fillArea = new GameObject("Fill");
        fillArea.transform.SetParent(progRoot.transform, false);
        RectTransform fillRt = fillArea.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        Image fillImg = fillArea.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(fillImg, BlackwaterUITheme.ProgressFill, new Color(0.85f, 0.25f, 0.20f, 0.95f));
        fillImg.raycastTarget = false;
        progSlider.fillRect = fillRt;
        hud.fishingProgressRoot = progRoot;
        hud.fishingProgressSlider = progSlider;
        hud.fishingProgressLabel = CreateLabel(
            progRoot.transform,
            "FishingProgressLabel",
            "LINE TENSION — RELEASE TO EASE",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            12,
            TextAlignmentOptions.Center,
            300f,
            Color.white,
            20f);

        // Cutscene Dialogue Panel (uses PSX Horror UI dialogue sprite)
        GameObject dlgPanel = CreatePanel(canvasObj.transform, "CutsceneDialoguePanel", new Vector2(0.1f, 0.04f), new Vector2(0.9f, 0.30f), new Color(0.82f, 0.85f, 0.88f, 0.96f));
        BlackwaterUITheme.ApplySlicedSprite(dlgPanel.GetComponent<Image>(), BlackwaterUITheme.Dialogue, new Color(0.76f, 0.80f, 0.84f, 0.96f));
        hud.dialogueRoot = dlgPanel;
        hud.dialogueSpeakerText = CreateLabel(dlgPanel.transform, "Speaker", "His Wife", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(220f, -32f), 26, TextAlignmentOptions.Left, 400f);
        hud.dialogueBodyText = CreateLabel(dlgPanel.transform, "DialogueBody", "", new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.55f), Vector2.zero, 24, TextAlignmentOptions.Center, 1300f);
        hud.dialogueProgressText = CreateLabel(dlgPanel.transform, "DialogueProgress", "[1/9]", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(300f, 28f), 18, TextAlignmentOptions.Left, 550f);
        hud.dialogueContinueButton = CreateButton(dlgPanel.transform, "ContinueButton", "CONTINUE >", new Vector2(0.90f, 0.18f), new Vector2(190f, 48f), new Color(0.22f, 0.38f, 0.50f, 1f), 20);

        // Pause Panel
        GameObject pausePanel = CreatePanel(canvasObj.transform, "PausePanel", new Vector2(0.30f, 0.18f), new Vector2(0.70f, 0.82f), new Color(0.03f, 0.04f, 0.06f, 0.96f));
        CreateLabel(pausePanel.transform, "PauseTitle", "PAUSED", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), 40, TextAlignmentOptions.Center, 420f);
        if (flowMgr != null)
        {
            flowMgr.pausePanel = pausePanel;
            flowMgr.resumeButton = CreateButton(pausePanel.transform, "ResumeBtn", "RESUME GAME [Esc / P]", new Vector2(0.5f, 0.67f), new Vector2(420f, 56f), new Color(0.20f, 0.45f, 0.30f, 1f), 21);
            flowMgr.pauseSettingsButton = CreateButton(pausePanel.transform, "PauseSettingsBtn", "SETTINGS & CONTROLS", new Vector2(0.5f, 0.50f), new Vector2(420f, 56f), new Color(0.18f, 0.25f, 0.34f, 1f), 20);
            flowMgr.pauseLobbyButton = CreateButton(pausePanel.transform, "PauseLobbyBtn", "RETURN TO MAIN MENU", new Vector2(0.5f, 0.33f), new Vector2(420f, 56f), new Color(0.45f, 0.25f, 0.16f, 1f), 20);
            flowMgr.pauseQuitButton = CreateButton(pausePanel.transform, "PauseQuitBtn", "QUIT GAME", new Vector2(0.5f, 0.16f), new Vector2(420f, 56f), new Color(0.22f, 0.14f, 0.16f, 1f), 20);
            flowMgr.WirePauseButtons();
        }
        pausePanel.SetActive(false);

        // End Screen
        GameObject endPanel = CreatePanel(canvasObj.transform, "EndScreenPanel", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.82f));
        hud.endScreenRoot = endPanel;
        hud.endTitleText = CreateLabel(endPanel.transform, "EndTitle", "AT PEACE", new Vector2(0.5f, 0.72f), new Vector2(0.5f, 0.72f), Vector2.zero, 42, TextAlignmentOptions.Center, 1200f);
        hud.endBodyText = CreateLabel(endPanel.transform, "EndBody", "", new Vector2(0.5f, 0.50f), new Vector2(0.5f, 0.50f), Vector2.zero, 24, TextAlignmentOptions.Center, 1200f, Color.white, 220f);
        hud.restartButton = CreateButton(endPanel.transform, "RestartButton", "RETURN TO MAIN MENU", new Vector2(0.5f, 0.20f), new Vector2(320f, 60f), new Color(0.32f, 0.48f, 0.36f, 1f), 22);

        bossRoot.SetActive(false);
        promptObj.SetActive(false);
        notifObj.SetActive(false);
        progRoot.SetActive(false);
        dlgPanel.SetActive(false);
        endPanel.SetActive(false);

        // Day Banner Pop-up
        GameObject dayBanner = new GameObject("DayBanner");
        dayBanner.transform.SetParent(canvasObj.transform, false);
        RectTransform dbRt = dayBanner.AddComponent<RectTransform>();
        dbRt.anchorMin = new Vector2(0.5f, 0.58f);
        dbRt.anchorMax = new Vector2(0.5f, 0.58f);
        dbRt.sizeDelta = new Vector2(700f, 160f);
        CanvasGroup dbCg = dayBanner.AddComponent<CanvasGroup>();
        dbCg.alpha = 0f;
        dbCg.blocksRaycasts = false;
        dbCg.interactable = false;
        hud.dayBannerRoot = dayBanner;
        hud.dayBannerText = CreateLabel(dayBanner.transform, "DayBannerText", "DAY 1", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 96, TextAlignmentOptions.Center, 700f, new Color(0.95f, 0.93f, 0.88f), 150f);
        hud.dayBannerText.fontStyle = FontStyles.Bold;
        dayBanner.SetActive(false);

        BuildPlayerInventoryUI(canvasObj);
        BuildInventoryAndShopUI(canvasObj);
        BuildBlackwaterIntroUI(canvasObj);
        ApplyPsxThemeToExistingHotbar();
        return hud;
    }

    private static Slider CreateStatusBar(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Sprite fillSprite, Color fallbackFillColor, out Image fillImage)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        RectTransform rt = root.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image bg = root.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bg, BlackwaterUITheme.ProgressBg, new Color(0.8f, 0.8f, 0.8f, 0.9f));
        bg.raycastTarget = false;

        Slider slider = root.AddComponent<Slider>();
        slider.interactable = false;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.value = 100f;

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(root.transform, false);
        RectTransform fillRt = fillObj.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);

        fillImage = fillObj.AddComponent<Image>();
        if (fillSprite != null)
        {
            fillImage.sprite = fillSprite;
            fillImage.type = Image.Type.Simple;
            fillImage.color = Color.white;
        }
        else
        {
            fillImage.color = fallbackFillColor;
        }
        fillImage.raycastTarget = false;
        slider.fillRect = fillRt;
        return slider;
    }

    private static void ApplyPsxThemeToExistingHotbar()
    {
        HotbarManager hotbar = Object.FindAnyObjectByType<HotbarManager>();
        if (hotbar == null) return;

        if (hotbar.slotRects != null)
        {
            foreach (RectTransform slotRt in hotbar.slotRects)
            {
                if (slotRt == null) continue;
                Image slotBg = slotRt.GetComponent<Image>();
                if (slotBg != null && BlackwaterUITheme.Slot != null)
                {
                    BlackwaterUITheme.ApplySlicedSprite(slotBg, BlackwaterUITheme.Slot, new Color(0.85f, 0.88f, 0.90f, 0.92f));
                }
            }
        }

        if (hotbar.selectionIndicator != null)
        {
            Image selImg = hotbar.selectionIndicator.GetComponent<Image>();
            if (selImg != null && BlackwaterUITheme.SlotSelected != null)
            {
                BlackwaterUITheme.ApplySlicedSprite(selImg, BlackwaterUITheme.SlotSelected, Color.white);
            }
        }

        // Wire existing icons for starting Rod / Rifle if missing
        if (hotbar.startingItems != null)
        {
            foreach (ItemData item in hotbar.startingItems)
            {
                if (item == null || item.icon != null) continue;
                if (item.itemType == ItemType.Rifle && BlackwaterUITheme.IconPistol != null)
                {
                    item.icon = BlackwaterUITheme.IconPistol;
                }
                else if (item.itemType == ItemType.FishingRod && BlackwaterUITheme.IconNote != null)
                {
                    item.icon = BlackwaterUITheme.IconNote;
                }
            }
        }
    }

    private static void BuildBlackwaterIntroUI(GameObject canvasObj)
    {
        BlackwaterIntroUI intro = canvasObj.GetComponent<BlackwaterIntroUI>();
        if (intro == null) intro = canvasObj.AddComponent<BlackwaterIntroUI>();

        GameObject root = CreatePanel(canvasObj.transform, "BlackwaterIntroPanel", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 1f));
        TextMeshProUGUI txt = CreateLabel(root.transform, "IntroText", "", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 28, TextAlignmentOptions.Center, 1200f, new Color(0.92f, 0.90f, 0.86f), 260f);
        CanvasGroup cg = txt.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f;

        intro.introRoot = root;
        intro.introText = txt;
        intro.textCanvasGroup = cg;
        root.SetActive(false);
    }

    private static void BuildInventoryAndShopUI(GameObject canvasObj)
    {
        DeadweightInventoryUI ui = canvasObj.GetComponent<DeadweightInventoryUI>();
        if (ui == null) ui = canvasObj.AddComponent<DeadweightInventoryUI>();

        GameObject invPanel = CreatePanel(canvasObj.transform, "InventoryShopPanel", new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), new Color(0.04f, 0.05f, 0.08f, 0.96f));
        ui.panelRoot = invPanel;

        ui.titleText = CreateLabel(invPanel.transform, "InvTitle", "FISH SELLER", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(220f, -36f), 28, TextAlignmentOptions.Left, 380f);
        ui.moneyText = CreateLabel(invPanel.transform, "MoneyText", "CASH: $0", new Vector2(0.60f, 1f), new Vector2(0.60f, 1f), new Vector2(0f, -36f), 24, TextAlignmentOptions.Center, 220f, new Color(0.45f, 0.90f, 0.55f));
        ui.closeButton = CreateButton(invPanel.transform, "CloseSellerBtn", "CLOSE [ESC]", new Vector2(0.93f, 0.95f), new Vector2(140f, 40f), new Color(0.38f, 0.18f, 0.18f, 1f), 18);

        ui.quotaSleepStatusText = CreateLabel(invPanel.transform, "QuotaStatus", "Day 1/5: 0/4 caught", new Vector2(0.38f, 1f), new Vector2(0.38f, 1f), new Vector2(0f, -36f), 18, TextAlignmentOptions.Center, 360f);
        ui.openShopButton = CreateButton(invPanel.transform, "OpenShopBtn", "GEAR SHOP", new Vector2(0.79f, 0.95f), new Vector2(170f, 40f), new Color(0.20f, 0.32f, 0.42f, 1f), 17);
        ui.backToSellPageButton = CreateButton(invPanel.transform, "BackToSellPageBtn", "SELL FISH", new Vector2(0.79f, 0.95f), new Vector2(170f, 40f), new Color(0.20f, 0.32f, 0.42f, 1f), 17);

        ui.sellPageRoot = CreatePageRoot(invPanel.transform, "SellFishPage");
        CreateLabel(ui.sellPageRoot.transform, "CatchHeader", "CATCHES TO SELL (SELECT ONE TO INSPECT)", new Vector2(0.04f, 0.84f), new Vector2(0.04f, 0.84f), new Vector2(240f, 0f), 19, TextAlignmentOptions.Left, 480f);
        ui.catchListContainer = CreateScrollableList(ui.sellPageRoot.transform, "CatchListBox", new Vector2(0.04f, 0.34f), new Vector2(0.96f, 0.81f), 6f);

        GameObject inspectBox = CreatePanel(ui.sellPageRoot.transform, "InspectBox", new Vector2(0.04f, 0.12f), new Vector2(0.96f, 0.31f), new Color(0.08f, 0.10f, 0.14f, 0.95f));
        ui.inspectTitleText = CreateLabel(inspectBox.transform, "InspectTitle", "No Catch Selected", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(240f, -24f), 21, TextAlignmentOptions.Left, 440f);
        ui.inspectStatsText = CreateLabel(inspectBox.transform, "InspectStats", "", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(310f, -54f), 16, TextAlignmentOptions.Left, 580f, new Color(0.75f, 0.85f, 0.95f));
        ui.inspectFlavorText = CreateLabel(inspectBox.transform, "InspectFlavor", "", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(310f, -18f), 16, TextAlignmentOptions.Left, 580f, new Color(0.85f, 0.85f, 0.85f));
        ui.sellSelectedButton = CreateButton(ui.sellPageRoot.transform, "SellSelectedBtn", "SELL SELECTED", new Vector2(0.72f, 0.055f), new Vector2(220f, 42f), new Color(0.22f, 0.48f, 0.28f, 1f), 17);
        ui.sellAllButton = CreateButton(ui.sellPageRoot.transform, "SellAllBtn", "SELL ALL", new Vector2(0.91f, 0.055f), new Vector2(180f, 42f), new Color(0.48f, 0.36f, 0.16f, 1f), 17);

        ui.shopPageRoot = CreatePageRoot(invPanel.transform, "GearShopPage");
        CreateLabel(ui.shopPageRoot.transform, "ShopHeader", "BUY UPGRADES, THEN EQUIP THEM SEPARATELY", new Vector2(0.04f, 0.84f), new Vector2(0.04f, 0.84f), new Vector2(240f, 0f), 19, TextAlignmentOptions.Left, 540f);
        ui.shopListContainer = CreateScrollableList(ui.shopPageRoot.transform, "ShopListBox", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.81f), 8f);

        ui.sellPageRoot.SetActive(true);
        ui.shopPageRoot.SetActive(false);
        invPanel.SetActive(false);
    }

    private static void BuildPlayerInventoryUI(GameObject canvasObj)
    {
        PlayerInventoryUI ui = canvasObj.GetComponent<PlayerInventoryUI>();
        if (ui == null) ui = canvasObj.AddComponent<PlayerInventoryUI>();

        GameObject panel = CreatePanel(canvasObj.transform, "PlayerInventoryPanel", new Vector2(0.24f, 0.16f), new Vector2(0.76f, 0.84f), new Color(0.04f, 0.05f, 0.08f, 0.96f));
        ui.panelRoot = panel;
        CreateLabel(panel.transform, "InventoryTitle", "INVENTORY", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -42f), 30, TextAlignmentOptions.Center, 420f);
        ui.moneyText = CreateLabel(panel.transform, "InventoryMoney", "CASH: $0", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-210f, -40f), 21, TextAlignmentOptions.Right, 180f);
        ui.closeButton = CreateButton(panel.transform, "CloseInventoryBtn", "CLOSE [I]", new Vector2(0.91f, 0.92f), new Vector2(130f, 38f), new Color(0.38f, 0.18f, 0.18f, 1f), 16);
        CreateLabel(panel.transform, "InventoryHint", "Visit the fish seller and press [E] to sell catches.", new Vector2(0.5f, 0.86f), new Vector2(0.5f, 0.86f), Vector2.zero, 17, TextAlignmentOptions.Center, 600f);
        CreateLabel(panel.transform, "InventoryListHeader", "CAUGHT FISH", new Vector2(0.06f, 0.79f), new Vector2(0.06f, 0.79f), new Vector2(160f, 0f), 18, TextAlignmentOptions.Left, 320f);
        ui.itemListContainer = CreateScrollableList(panel.transform, "InventoryItemList", new Vector2(0.06f, 0.10f), new Vector2(0.94f, 0.75f), 6f);
        ui.emptyMessage = CreateLabel(panel.transform, "InventoryEmptyMessage", "No fish caught yet.", new Vector2(0.5f, 0.43f), new Vector2(0.5f, 0.43f), Vector2.zero, 20, TextAlignmentOptions.Center, 500f);
        panel.SetActive(false);
    }

    private static GameObject CreatePageRoot(Transform parent, string name)
    {
        GameObject page = new GameObject(name);
        page.transform.SetParent(parent, false);
        RectTransform rect = page.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return page;
    }

    private static Transform CreateScrollableList(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, float spacing)
    {
        GameObject box = CreatePanel(parent, name, anchorMin, anchorMax, new Color(0.07f, 0.08f, 0.11f, 0.95f));
        box.AddComponent<RectMask2D>();
        ScrollRect scroll = box.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.scrollSensitivity = 25f;
        scroll.movementType = ScrollRect.MovementType.Clamped;

        GameObject content = new GameObject("Content");
        content.transform.SetParent(box.transform, false);
        RectTransform crt = content.AddComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;

        VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = spacing;
        vlg.padding = new RectOffset(10, 10, 10, 10);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.content = crt;
        return content.transform;
    }

    public static void EnsureWorldPlaceholders()
    {
        EnsureExpandedPlaneAndSea();

        GameObject oldPlaceholder = GameObject.Find("Cabin_House_Placeholder");
        if (oldPlaceholder != null)
        {
            Object.DestroyImmediate(oldPlaceholder);
        }

        GameObject existingHouse = GameObject.Find("Cabin_House");
        if (existingHouse != null && !CabinHouseBuilder.IsUsingRealAssets(existingHouse))
        {
            Object.DestroyImmediate(existingHouse);
            existingHouse = null;
        }

        if (existingHouse == null)
        {
            // Position FurnishedCabin + 3D Basement at a useful spot in front-left of default origin
            CabinHouseBuilder.BuildOrRebuildHouse(new Vector3(-14f, 0f, -4f), removeLegacyRootWalls: false);
        }
        else
        {
            CabinHouseBuilder.AlignPlayerCapsuleToFeet();
        }

        EnsureBlackwaterNpcs();
        EnsurePlayableBoat();

        // Remove duplicate floor weapons if player already starts with a weapon in HotbarManager
        BasicBehaviour player = Object.FindAnyObjectByType<BasicBehaviour>();
        foreach (InteractableItem item in Object.FindObjectsByType<InteractableItem>())
        {
            if (item == null) continue;
            if (player != null && item.transform.IsChildOf(player.transform)) continue;
            if (item.itemData != null && item.itemData.itemType == ItemType.Rifle)
            {
                Object.DestroyImmediate(item.gameObject);
            }
        }
    }

    public static void EnsureExpandedPlaneAndSea()
    {
        const float shorelineZ = 7.5f;

        // 1. LAND: Keep the base Plane strictly on the shore side (z <= 7.5) so it NEVER covers the water!
        GameObject basePlane = GameObject.Find("Plane");
        if (basePlane != null)
        {
            basePlane.transform.position = new Vector3(0f, 0f, shorelineZ - 50f); // z = -92.5 .. +7.5
            basePlane.transform.localScale = new Vector3(24f, 1f, 10f);           // 240m wide x 100m shore
            Renderer landRenderer = basePlane.GetComponent<Renderer>();
            if (landRenderer != null)
            {
                landRenderer.sharedMaterial = CreateUrpLitMaterial(
                    "HarborLand_Mat",
                    new Color(0.24f, 0.26f, 0.20f, 1f),
                    smoothness: 0.12f);
            }
        }

        // 2. SHORELINE SEAWALL & FOAM EDGE: Clear visual boundary between Land and Water
        if (GameObject.Find("Harbor_Seawall") == null)
        {
            GameObject seawall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seawall.name = "Harbor_Seawall";
            seawall.transform.position = new Vector3(0f, 0.02f, shorelineZ);
            seawall.transform.localScale = new Vector3(240f, 0.48f, 0.9f);
            Renderer swr = seawall.GetComponent<Renderer>();
            if (swr != null)
            {
                swr.sharedMaterial = CreateUrpLitMaterial("HarborSeawall_Mat", new Color(0.32f, 0.31f, 0.29f, 1f), smoothness: 0.15f);
            }
        }

        if (GameObject.Find("Harbor_ShoreFoam") == null)
        {
            GameObject foam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            foam.name = "Harbor_ShoreFoam";
            foam.transform.position = new Vector3(0f, -0.13f, shorelineZ + 0.65f);
            foam.transform.localScale = new Vector3(240f, 0.04f, 0.65f);
            Object.DestroyImmediate(foam.GetComponent<Collider>());
            Renderer fr = foam.GetComponent<Renderer>();
            if (fr != null)
            {
                fr.sharedMaterial = CreateUrpLitMaterial("HarborShoreFoam_Mat", new Color(0.58f, 0.78f, 0.84f, 1f), smoothness: 0.4f);
            }
        }

        // 3. WATER: Deep ocean teal-blue sea extending from the shoreline (z = 7.5) out to z = 227.5
        GameObject sea = GameObject.Find("Blackwater_SeaPlane");
        if (sea == null)
        {
            sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
            sea.name = "Blackwater_SeaPlane";
        }
        sea.transform.position = new Vector3(0f, -0.15f, shorelineZ + 110f); // z = 7.5 .. 227.5
        sea.transform.localScale = new Vector3(24f, 1f, 22f);                // 240m x 220m navigable sea

        int waterLayer = LayerMask.NameToLayer("Water");
        if (waterLayer >= 0) sea.layer = waterLayer;

        Renderer seaRenderer = sea.GetComponent<Renderer>();
        if (seaRenderer != null)
        {
            seaRenderer.sharedMaterial = CreateUrpLitMaterial(
                "BlackwaterSea_Mat",
                new Color(0.04f, 0.22f, 0.34f, 1f),
                smoothness: 0.88f,
                metallic: 0.08f);
        }

        // 4. WOODEN PIER / FISHING DOCK jutting out from the seawall over the water
        EnsureWoodenFishingDock(shorelineZ);
    }

    private static void EnsureWoodenFishingDock(float shorelineZ)
    {
        GameObject dock = GameObject.Find("Dock_FishingZone_Placeholder");
        if (dock == null)
        {
            dock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dock.name = "Dock_FishingZone_Placeholder";
        }

        dock.transform.position = new Vector3(0f, 0.30f, shorelineZ + 3.6f); // extends from z=7.1 to z=15.1 over water
        dock.transform.localScale = new Vector3(4.2f, 0.36f, 8.0f);

        Renderer dockRenderer = dock.GetComponent<Renderer>();
        if (dockRenderer != null)
        {
            dockRenderer.sharedMaterial = CreateUrpLitMaterial("WoodenPierDeck_Mat", new Color(0.36f, 0.24f, 0.14f, 1f), smoothness: 0.18f);
        }

        // Ensure FishingZone trigger exists on the dock
        if (dock.GetComponentInChildren<FishingZone>(true) == null)
        {
            GameObject triggerZone = new GameObject("FishingTrigger");
            triggerZone.transform.SetParent(dock.transform, false);
            triggerZone.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            BoxCollider bc = triggerZone.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(1.25f, 4.5f, 1.25f);
            triggerZone.AddComponent<FishingZone>();
        }

        // Add wooden support pilings and mooring bollards so the pier visually stands over the water
        if (dock.transform.Find("PierPilings") == null)
        {
            GameObject pilingsRoot = new GameObject("PierPilings");
            pilingsRoot.transform.SetParent(dock.transform, false);
            Material pilingMat = CreateUrpLitMaterial("WoodenPierPiling_Mat", new Color(0.22f, 0.14f, 0.08f, 1f), smoothness: 0.12f);
            Material ropePostMat = CreateUrpLitMaterial("PierBollard_Mat", new Color(0.28f, 0.22f, 0.16f, 1f), smoothness: 0.20f);

            float[] xOffsets = { -0.46f, 0.46f };
            float[] zOffsets = { -0.42f, 0.0f, 0.44f };
            foreach (float x in xOffsets)
            {
                foreach (float z in zOffsets)
                {
                    GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    post.name = "Piling";
                    post.transform.SetParent(pilingsRoot.transform, false);
                    post.transform.localPosition = new Vector3(x, -0.6f, z);
                    post.transform.localScale = new Vector3(0.08f, 2.2f, 0.04f);
                    Renderer pr = post.GetComponent<Renderer>();
                    if (pr != null) pr.sharedMaterial = pilingMat;

                    GameObject bollard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    bollard.name = "Bollard";
                    bollard.transform.SetParent(pilingsRoot.transform, false);
                    bollard.transform.localPosition = new Vector3(x, 0.95f, z);
                    bollard.transform.localScale = new Vector3(0.06f, 0.85f, 0.03f);
                    Renderer br = bollard.GetComponent<Renderer>();
                    if (br != null) br.sharedMaterial = ropePostMat;
                }
            }
        }
    }

    private static Material CreateUrpLitMaterial(string name, Color color, float smoothness = 0.2f, float metallic = 0f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    public static void EnsureBlackwaterNpcs()
    {
        // Remove legacy generic fishmonger placeholder if it is not one of the 4 distinct HarborNPC prefabs
        GameObject legacyFishmonger = GameObject.Find("Fishmonger_NPC_Placeholder");
        if (legacyFishmonger != null && legacyFishmonger.GetComponent<HarborNPC>() == null)
        {
            Object.DestroyImmediate(legacyFishmonger);
        }

        HarborNPC[] existingNpcs = Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        bool hasBarnaby = false;
        bool hasPete = false;
        bool hasMara = false;
        bool hasBoy = false;

        foreach (HarborNPC npc in existingNpcs)
        {
            if (npc == null) continue;
            switch (npc.role)
            {
                case HarborNPC.NPCRole.Barnaby_Shopkeeper: hasBarnaby = true; break;
                case HarborNPC.NPCRole.RustyPete_Gunsmith: hasPete = true; break;
                case HarborNPC.NPCRole.SisterMara_Lighthouse: hasMara = true; break;
                case HarborNPC.NPCRole.BoyOnPier: hasBoy = true; break;
            }
        }

        if (!hasBarnaby)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.Barnaby_Shopkeeper, new Vector3(5.5f, 0f, 3.5f), Quaternion.Euler(0f, -150f, 0f));
        }
        if (!hasPete)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.RustyPete_Gunsmith, new Vector3(-5.8f, 0f, 3.8f), Quaternion.Euler(0f, 145f, 0f));
        }
        if (!hasMara)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.SisterMara_Lighthouse, new Vector3(9.5f, 0f, 8.2f), Quaternion.Euler(0f, -110f, 0f));
        }
        if (!hasBoy)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.BoyOnPier, new Vector3(-1.5f, 0.5f, 10.2f), Quaternion.Euler(0f, 15f, 0f));
        }
    }

    public static void EnsurePlayableBoat()
    {
        BoatController existing = Object.FindAnyObjectByType<BoatController>();
        if (existing != null)
        {
            existing.bowAxis = BoatController.BowAxis.NegativeX;
            existing.waterSurfaceY = -0.10f;
            if (Mathf.Approximately(existing.defaultHelmSeatLocalPos.x, 0f) && existing.defaultHelmSeatLocalPos.z < -0.5f)
            {
                existing.defaultHelmSeatLocalPos = new Vector3(0.95f, 0.45f, 0f);
            }
            return;
        }

        GameObject boat = null;
        Vector3 dockSidePos = new Vector3(4.2f, -0.10f, 12.8f);
        // Fisher_Boat.fbx bow points along -X, so Y=90 points the bow straight out toward +Z (deep water)
        Quaternion outwardRot = Quaternion.Euler(0f, 90f, 0f);

#if UNITY_EDITOR
        GameObject boatPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Prefabs/Boat_Placeholder.prefab")
                             ?? UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Models/Fisher_Boat.fbx");
        if (boatPrefab != null)
        {
            boat = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(boatPrefab);
            boat.name = "Blackwater_FishingBoat";
            boat.transform.SetPositionAndRotation(dockSidePos, outwardRot);
        }
#endif
        if (boat == null)
        {
            boat = new GameObject("Blackwater_FishingBoat");
            boat.transform.SetPositionAndRotation(dockSidePos, outwardRot);
            CreateBox(boat.transform, "Hull", new Vector3(0f, 0.35f, 0f), new Vector3(6.2f, 0.7f, 2.4f), new Color(0.84f, 0.85f, 0.87f));
            CreateBox(boat.transform, "Deck", new Vector3(0f, 0.72f, 0f), new Vector3(5.6f, 0.1f, 2.1f), new Color(0.76f, 0.78f, 0.80f));
            CreateBox(boat.transform, "Cabin", new Vector3(-1.1f, 1.35f, 0f), new Vector3(1.7f, 1.1f, 1.5f), new Color(0.24f, 0.29f, 0.33f));
        }

        BoatController ctrl = boat.GetComponent<BoatController>();
        if (ctrl == null) ctrl = boat.AddComponent<BoatController>();
        ctrl.bowAxis = BoatController.BowAxis.NegativeX;
        ctrl.waterSurfaceY = -0.10f;
    }

    private static void CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = scale;
        Renderer r = box.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = CreateUrpLitMaterial(name + "_Mat", color);
    }

    public static void BuildMenuAndLobbyCanvas(DeadweightMenuLobby menuMgr)
    {
        GameObject oldCanvas = GameObject.Find("Deadweight_MenuLobby_Canvas");
        if (oldCanvas != null) Object.DestroyImmediate(oldCanvas);

        GameObject canvasObj = new GameObject("Deadweight_MenuLobby_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50; // Always on top of HUD & Hotbar so clicks hit buttons cleanly
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasObj.AddComponent<GraphicRaycaster>();

        menuMgr.menuCanvasRoot = canvasObj;

        // 1. MAIN MENU PANEL
        GameObject mainPanel = CreatePanel(canvasObj.transform, "MainMenuPanel", new Vector2(0.05f, 0.08f), new Vector2(0.41f, 0.92f), new Color(0.03f, 0.04f, 0.06f, 0.90f));
        menuMgr.mainMenuPanel = mainPanel;

        CreateLabel(mainPanel.transform, "TitleText", "DEADWEIGHT", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), 56, TextAlignmentOptions.Center, 600f, new Color(0.95f, 0.91f, 0.89f));
        CreateLabel(mainPanel.transform, "SubtitleText", "<i>Every cast pulls the truth closer to the surface.</i>", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -148f), 20, TextAlignmentOptions.Center, 560f, new Color(0.82f, 0.38f, 0.38f));

        menuMgr.enterLobbyButton = CreateButton(mainPanel.transform, "EnterLobbyBtn", "PLAY — ENTER LOBBY", new Vector2(0.5f, 0.56f), new Vector2(460f, 68f), new Color(0.58f, 0.15f, 0.18f, 1f), 24);
        menuMgr.menuSettingsButton = CreateButton(mainPanel.transform, "MenuSettingsBtn", "SETTINGS & CONTROLS", new Vector2(0.5f, 0.42f), new Vector2(460f, 58f), new Color(0.18f, 0.24f, 0.32f, 1f), 22);
        menuMgr.menuQuitButton = CreateButton(mainPanel.transform, "MenuQuitBtn", "QUIT GAME", new Vector2(0.5f, 0.29f), new Vector2(460f, 58f), new Color(0.16f, 0.16f, 0.20f, 1f), 22);

        CreateLabel(mainPanel.transform, "FooterHint", "Click a button or press [Enter] to continue", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 42f), 17, TextAlignmentOptions.Center, 540f, new Color(0.60f, 0.64f, 0.68f));

        // 2. PRE-GAME LOBBY PANEL
        GameObject lobbyPanel = CreatePanel(canvasObj.transform, "LobbyPanel", new Vector2(0.43f, 0.06f), new Vector2(0.95f, 0.94f), new Color(0.03f, 0.04f, 0.06f, 0.92f));
        menuMgr.lobbyPanel = lobbyPanel;

        CreateLabel(lobbyPanel.transform, "LobbyHeader", "CABIN PREP LOBBY", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -48f), 38, TextAlignmentOptions.Center, 880f, new Color(0.95f, 0.93f, 0.89f));
        CreateLabel(lobbyPanel.transform, "LobbyBrief", "Preview your equipment on the Fisherman, pick your supply perk and difficulty, then launch Day 1.", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -106f), 19, TextAlignmentOptions.Center, 860f, new Color(0.76f, 0.80f, 0.84f), 70f);

        menuMgr.previewRodButton = CreateButton(lobbyPanel.transform, "PreviewRodBtn", "EQUIP PREVIEW: FISHING ROD", new Vector2(0.27f, 0.73f), new Vector2(410f, 56f), new Color(0.18f, 0.32f, 0.40f, 1f), 19);
        menuMgr.previewRifleButton = CreateButton(lobbyPanel.transform, "PreviewRifleBtn", "EQUIP PREVIEW: HUNTING RIFLE", new Vector2(0.73f, 0.73f), new Vector2(410f, 56f), new Color(0.40f, 0.22f, 0.22f, 1f), 19);

        menuMgr.loadoutInfoText = CreateLabel(lobbyPanel.transform, "LoadoutInfoText", "", new Vector2(0.5f, 0.61f), new Vector2(0.5f, 0.61f), Vector2.zero, 19, TextAlignmentOptions.Center, 850f, new Color(0.90f, 0.88f, 0.80f), 78f);

        menuMgr.perkCycleButton = CreateButton(lobbyPanel.transform, "PerkCycleBtn", "", new Vector2(0.5f, 0.46f), new Vector2(850f, 58f), new Color(0.17f, 0.24f, 0.32f, 1f), 20);
        menuMgr.perkLabelText = menuMgr.perkCycleButton.GetComponentInChildren<TextMeshProUGUI>();

        menuMgr.difficultyCycleButton = CreateButton(lobbyPanel.transform, "DifficultyCycleBtn", "", new Vector2(0.5f, 0.34f), new Vector2(850f, 58f), new Color(0.17f, 0.24f, 0.32f, 1f), 20);
        menuMgr.difficultyLabelText = menuMgr.difficultyCycleButton.GetComponentInChildren<TextMeshProUGUI>();

        menuMgr.backToMenuButton = CreateButton(lobbyPanel.transform, "BackToMenuBtn", "< BACK", new Vector2(0.22f, 0.13f), new Vector2(220f, 64f), new Color(0.20f, 0.20f, 0.24f, 1f), 20);

        menuMgr.startRunButton = CreateButton(lobbyPanel.transform, "StartRunBtn", "START DAY 1 >", new Vector2(0.74f, 0.13f), new Vector2(320f, 64f), new Color(0.62f, 0.16f, 0.18f, 1f), 23);

        // 3. SETTINGS PANEL
        GameObject settingsPanel = CreatePanel(canvasObj.transform, "SettingsPanel", new Vector2(0.20f, 0.11f), new Vector2(0.80f, 0.89f), new Color(0.03f, 0.04f, 0.06f, 0.96f));
        menuMgr.settingsPanel = settingsPanel;

        CreateLabel(settingsPanel.transform, "SettingsHeader", "SETTINGS & CONTROLS", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -50f), 36, TextAlignmentOptions.Center, 800f, Color.white);

        CreateLabel(settingsPanel.transform, "VolLabel", "MASTER VOLUME", new Vector2(0.22f, 0.77f), new Vector2(0.22f, 0.77f), Vector2.zero, 21, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.volumeSlider = CreateSlider(settingsPanel.transform, "VolumeSlider", new Vector2(0.58f, 0.77f), new Vector2(430f, 26f), 0f, 1f, 1f);
        menuMgr.volumeValueText = CreateLabel(settingsPanel.transform, "VolumeValue", "100%", new Vector2(0.89f, 0.77f), new Vector2(0.89f, 0.77f), Vector2.zero, 21, TextAlignmentOptions.Right, 110f, Color.white);

        CreateLabel(settingsPanel.transform, "SensLabel", "CAMERA SENSITIVITY", new Vector2(0.22f, 0.65f), new Vector2(0.22f, 0.65f), Vector2.zero, 21, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.sensitivitySlider = CreateSlider(settingsPanel.transform, "SensitivitySlider", new Vector2(0.58f, 0.65f), new Vector2(430f, 26f), 1f, 15f, 6f);
        menuMgr.sensitivityValueText = CreateLabel(settingsPanel.transform, "SensValue", "6.0", new Vector2(0.89f, 0.65f), new Vector2(0.89f, 0.65f), Vector2.zero, 21, TextAlignmentOptions.Right, 110f, Color.white);

        menuMgr.fullscreenToggleButton = CreateButton(settingsPanel.transform, "FullscreenBtn", "FULLSCREEN: ON", new Vector2(0.5f, 0.52f), new Vector2(430f, 52f), new Color(0.18f, 0.25f, 0.34f, 1f), 20);
        menuMgr.fullscreenValueText = menuMgr.fullscreenToggleButton.GetComponentInChildren<TextMeshProUGUI>();

        string controlsRef =
            "<b>CONTROLS REFERENCE</b>\n" +
            "Move / Steer Boat: [W A S D]   |   Sprint: [Left Shift]   |   Jump: [Space]\n" +
            "Boat: [E] Board / Exit at Pier   |   Stop Boat & Hold [LMB] to Fish   |   [V] Voyage Back\n" +
            "Hotbar: [1] Fishing Rod   [2] Rifle   |   Sanity Pill: [H]   |   Inventory: [I]\n" +
            "Aim: [Right Click]   |   Fire: [Left Click]   |   Reload: [R]   |   Pause: [Esc / P]";
        CreateLabel(settingsPanel.transform, "ControlsReference", controlsRef, new Vector2(0.5f, 0.30f), new Vector2(0.5f, 0.30f), Vector2.zero, 19, TextAlignmentOptions.Center, 940f, new Color(0.80f, 0.84f, 0.88f), 140f);

        menuMgr.closeSettingsButton = CreateButton(settingsPanel.transform, "CloseSettingsBtn", "DONE / BACK", new Vector2(0.5f, 0.10f), new Vector2(280f, 56f), new Color(0.55f, 0.15f, 0.18f, 1f), 22);

        lobbyPanel.SetActive(false);
        settingsPanel.SetActive(false);
    }

    public static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color bgColor)
    {
        GameObject panel = new GameObject(name);
        panel.transform.SetParent(parent, false);
        RectTransform rt = panel.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = panel.AddComponent<Image>();
        Sprite panelSprite = BlackwaterUITheme.Panel;
        if (panelSprite != null && bgColor.a < 0.99f && (bgColor.r + bgColor.g + bgColor.b) > 0.01f)
        {
            // Keep PSX fog texture visible instead of multiplying it to pure black
            Color psxTint = new Color(
                Mathf.Clamp01(bgColor.r * 2.2f + 0.38f),
                Mathf.Clamp01(bgColor.g * 2.2f + 0.40f),
                Mathf.Clamp01(bgColor.b * 2.2f + 0.44f),
                bgColor.a);
            BlackwaterUITheme.ApplySlicedSprite(img, panelSprite, psxTint);
        }
        else
        {
            img.color = bgColor;
        }
        img.raycastTarget = true;
        return panel;
    }

    public static Button CreateButton(Transform parent, string name, string label, Vector2 anchorCenter, Vector2 size, Color bgColor, float fontSize)
    {
        GameObject btnObj = new GameObject(name);
        btnObj.transform.SetParent(parent, false);
        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.anchorMin = anchorCenter;
        rt.anchorMax = anchorCenter;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        Image img = btnObj.AddComponent<Image>();
        img.raycastTarget = true;

        Button btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None; // Driven smoothly by UIButtonHoverFX

        Color effectiveColor = BlackwaterUITheme.ButtonNormal != null
            ? new Color(Mathf.Clamp01(bgColor.r + 0.42f), Mathf.Clamp01(bgColor.g + 0.42f), Mathf.Clamp01(bgColor.b + 0.42f), bgColor.a)
            : bgColor;
        BlackwaterUITheme.ApplyButtonSprites(btn, img, effectiveColor);

        UIButtonHoverFX hover = btnObj.AddComponent<UIButtonHoverFX>();
        hover.targetImage = img;
        hover.baseColor = effectiveColor;

        CreateLabel(btnObj.transform, "Label", label, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, fontSize, TextAlignmentOptions.Center, size.x - 16f, Color.white, size.y);
        return btn;
    }

    public static Slider CreateSlider(Transform parent, string name, Vector2 anchorCenter, Vector2 size, float min, float max, float initial)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        RectTransform rt = root.AddComponent<RectTransform>();
        rt.anchorMin = anchorCenter;
        rt.anchorMax = anchorCenter;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        Image bg = root.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bg, BlackwaterUITheme.SliderTrack, new Color(0.85f, 0.85f, 0.85f, 1f));
        bg.raycastTarget = true;

        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(root.transform, false);
        RectTransform fillAreaRt = fillArea.AddComponent<RectTransform>();
        fillAreaRt.anchorMin = Vector2.zero;
        fillAreaRt.anchorMax = Vector2.one;
        fillAreaRt.offsetMin = new Vector2(4f, 4f);
        fillAreaRt.offsetMax = new Vector2(-4f, -4f);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fillRt = fill.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        Image fillImg = fill.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(fillImg, BlackwaterUITheme.SliderFill, new Color(0.88f, 0.35f, 0.35f, 1f));
        fillImg.raycastTarget = false;

        GameObject handleSlide = new GameObject("Handle Slide Area");
        handleSlide.transform.SetParent(root.transform, false);
        RectTransform hsRt = handleSlide.AddComponent<RectTransform>();
        hsRt.anchorMin = Vector2.zero;
        hsRt.anchorMax = Vector2.one;
        hsRt.offsetMin = new Vector2(10f, 0f);
        hsRt.offsetMax = new Vector2(-10f, 0f);

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(handleSlide.transform, false);
        RectTransform handleRt = handle.AddComponent<RectTransform>();
        handleRt.sizeDelta = new Vector2(22f, size.y + 10f);
        Image handleImg = handle.AddComponent<Image>();
        if (BlackwaterUITheme.Grabber != null)
        {
            handleImg.sprite = BlackwaterUITheme.Grabber;
            handleImg.color = Color.white;
        }
        else
        {
            handleImg.color = new Color(0.95f, 0.93f, 0.90f, 1f);
        }
        handleImg.raycastTarget = true;

        Slider slider = root.AddComponent<Slider>();
        slider.fillRect = fillRt;
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = initial;

        root.AddComponent<UISliderDirectControl>();
        return slider;
    }

    public static TextMeshProUGUI CreateLabel(Transform parent, string name, string initialText, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, float fontSize, TextAlignmentOptions align, float width = 320f, Color? color = null, float height = 54f)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(width, height);

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color ?? Color.white;
        tmp.raycastTarget = false; // Never block button/slider pointer raycasts
        return tmp;
    }
}
