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
        EnsureAudioListenerReady();
        EnsureGameplaySystemsAndUI();
    }

    public static void EnsureAudioListenerReady()
    {
        if (Object.FindAnyObjectByType<AudioListener>() != null) return;
        Camera cam = Camera.main ?? Object.FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.gameObject.AddComponent<AudioListener>();
        }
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
                if (Application.isPlaying) Object.Destroy(mod);
                else Object.DestroyImmediate(mod);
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
            if (player.GetComponent<PlayerWaterSwimming>() == null) player.gameObject.AddComponent<PlayerWaterSwimming>();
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
        }
        if (insanity.sunOrMoonLight == null || insanity.sunOrMoonLight.type != LightType.Directional)
        {
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (light != null && light.type == LightType.Directional)
                {
                    insanity.sunOrMoonLight = light;
                    break;
                }
            }
        }

        // Ensure cinematic sunset haze, warm bloom & ACES filmic grading are attached to Main Camera
        BlackwaterAtmosphereFX.EnsureOnMainCamera();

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

        // Always present, but hidden & password-locked (Settings > DEVELOPER PANEL, password required)
        if (Object.FindAnyObjectByType<DeadweightDevPreviewPanel>() == null)
        {
            managersRoot.AddComponent<DeadweightDevPreviewPanel>();
        }

        EnsureWorldPlaceholders();

        BasicBehaviour playerComp = Object.FindAnyObjectByType<BasicBehaviour>();
        if (playerComp != null && playerComp.GetComponent<PlayerStamina>() == null)
        {
            playerComp.gameObject.AddComponent<PlayerStamina>();
        }

        DeadweightHUD hud = Object.FindAnyObjectByType<DeadweightHUD>();
        DeadweightInventoryUI invUi = hud != null ? hud.GetComponentInChildren<DeadweightInventoryUI>(true) : null;
        PlayerInventoryUI playerInventoryUi = hud != null ? hud.GetComponentInChildren<PlayerInventoryUI>(true) : null;
        FishBoxUI fishBoxUi = hud != null ? hud.GetComponentInChildren<FishBoxUI>(true) : null;
        EnemyDirectionalIndicator enemyArrow = hud != null ? hud.GetComponentInChildren<EnemyDirectionalIndicator>(true) : null;
        ObjectiveDirectionalIndicator objectiveArrow = hud != null ? hud.GetComponentInChildren<ObjectiveDirectionalIndicator>(true) : null;
        bool hasModernPsxHud = hud != null
                               && hud.transform.Find("HudLayout_V9") != null
                               && hud.transform.Find("StatusPanel") != null
                               && hud.transform.Find("ObjectivePanel") != null
                               && hud.transform.Find("BagPanel") != null
                               && hud.staminaSlider != null
                               && hud.pickupPromptRoot != null
                               && hud.activeItemRoot != null
                               && hud.ammoPanelRoot != null
                               && hud.hpPillsText != null
                               && hud.sleepOverlayRoot != null
                               && hud.checkpointButton != null
                               && hud.controlsQuickStripRoot != null
                               && fishBoxUi != null
                               && enemyArrow != null
                               && objectiveArrow != null;
        bool needsHudRebuild = !hasModernPsxHud
                               || hud.dialogueRoot == null || hud.bossHealthRoot == null
                               || hud.bagSummaryText == null || hud.dayBannerRoot == null || flowMgr.pausePanel == null
                               || invUi == null || invUi.catchListContainer == null || invUi.sellPageRoot == null || invUi.shopPageRoot == null
                               || invUi.openShopButton == null || invUi.backToSellPageButton == null
                               || invUi.catchListContainer.GetComponentInParent<ScrollRect>(true) == null
                               || playerInventoryUi == null || playerInventoryUi.itemListContainer == null;
        if (needsHudRebuild)
        {
            if (hud != null) SafeDestroyGameObject(hud.gameObject);
            BuildHUDCanvas(flowMgr);
        }
        else
        {
            ApplyPsxThemeToExistingHotbar();
        }

        DeadweightMenuLobby menuLobby = Object.FindAnyObjectByType<DeadweightMenuLobby>();
        if (menuLobby == null)
        {
            menuLobby = managersRoot.AddComponent<DeadweightMenuLobby>();
        }

        bool hasModernMenu = menuLobby.menuCanvasRoot != null
                             && menuLobby.menuCanvasRoot.transform.Find("MenuTheme_V5") != null
                             && menuLobby.storyDifficultyButton != null
                             && menuLobby.standardDifficultyButton != null
                             && menuLobby.nightmareDifficultyButton != null;
        if (!hasModernMenu || menuLobby.enterLobbyButton == null || menuLobby.startRunButton == null)
        {
            BuildMenuAndLobbyCanvas(menuLobby);
        }
    }

    public static DeadweightHUD BuildHUDCanvas(GameFlowManager flowMgr)
    {
        GameObject old = GameObject.Find("Deadweight_HUD_Canvas");
        if (old != null) SafeDestroyGameObject(old);

        GameObject canvasObj = new GameObject("Deadweight_HUD_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObj.AddComponent<GraphicRaycaster>();
        DeadweightHUD hud = canvasObj.AddComponent<DeadweightHUD>();
        GameObject layoutMarker = new GameObject("HudLayout_V9");
        layoutMarker.transform.SetParent(canvasObj.transform, false);

        // Vignette overlay (non-blocking)
        GameObject vigObj = new GameObject("SanityVignette");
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

        // Enemy Directional Indicator / Arrow Ring (QOL)
        GameObject enemyArrowRoot = new GameObject("EnemyDirectionIndicators");
        enemyArrowRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform arrowRootRt = enemyArrowRoot.AddComponent<RectTransform>();
        arrowRootRt.anchorMin = Vector2.zero;
        arrowRootRt.anchorMax = Vector2.one;
        arrowRootRt.offsetMin = Vector2.zero;
        arrowRootRt.offsetMax = Vector2.zero;
        enemyArrowRoot.AddComponent<EnemyDirectionalIndicator>();

        // Objective / Newly Unlocked NPC Directional Path Indicators
        GameObject objectiveArrowRoot = new GameObject("ObjectiveDirectionIndicators");
        objectiveArrowRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform objArrowRt = objectiveArrowRoot.AddComponent<RectTransform>();
        objArrowRt.anchorMin = Vector2.zero;
        objArrowRt.anchorMax = Vector2.one;
        objArrowRt.offsetMin = Vector2.zero;
        objArrowRt.offsetMax = Vector2.zero;
        objectiveArrowRoot.AddComponent<ObjectiveDirectionalIndicator>();

        // 1. TOP-LEFT: PSX Horror Survivor Status Card (Day, HP + ECG, Stamina Bar, Sanity Bar, Sanity & HP Pills)
        GameObject statusPanel = CreatePanel(canvasObj.transform, "StatusPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Color(0.08f, 0.11f, 0.14f, 0.94f));
        RectTransform statusRt = statusPanel.GetComponent<RectTransform>();
        statusRt.pivot = new Vector2(0f, 1f);
        statusRt.anchoredPosition = new Vector2(20f, -16f);
        statusRt.sizeDelta = new Vector2(416f, 206f);
        Image statusBg = statusPanel.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(statusBg, BlackwaterUITheme.Window ?? BlackwaterUITheme.Panel, new Color(0.62f, 0.68f, 0.72f, 0.95f));
        statusBg.raycastTarget = false;

        hud.dayText = CreateLabel(statusPanel.transform, "DayText", "DAY 1", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(96f, -20f), 20, TextAlignmentOptions.Left, 160f, new Color(0.95f, 0.92f, 0.84f), 28f);
        hud.dayText.fontStyle = FontStyles.Bold;

        // ECG vital icon in top-right of StatusPanel
        GameObject ecgObj = new GameObject("HealthEcgIcon");
        ecgObj.transform.SetParent(statusPanel.transform, false);
        RectTransform ecgRt = ecgObj.AddComponent<RectTransform>();
        ecgRt.anchorMin = new Vector2(1f, 1f);
        ecgRt.anchorMax = new Vector2(1f, 1f);
        ecgRt.pivot = new Vector2(1f, 1f);
        ecgRt.anchoredPosition = new Vector2(-14f, -8f);
        ecgRt.sizeDelta = new Vector2(64f, 24f);
        Image ecgImg = ecgObj.AddComponent<Image>();
        ecgImg.sprite = BlackwaterUITheme.EcgSteady;
        ecgImg.preserveAspect = true;
        ecgImg.raycastTarget = false;
        ecgImg.enabled = ecgImg.sprite != null;
        hud.healthEcgImage = ecgImg;

        hud.healthText = CreateLabel(statusPanel.transform, "HealthText", "HP  100/100", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -54f), 17, TextAlignmentOptions.Left, 152f, new Color(0.84f, 0.96f, 0.88f), 24f);
        hud.healthSlider = CreateStatusBar(statusPanel.transform, "HealthBar", new Vector2(174f, -54f), new Vector2(224f, 16f), BlackwaterUITheme.BarSteady, new Color(0.32f, 0.78f, 0.44f, 1f), out hud.healthFillImage);

        hud.staminaText = CreateLabel(statusPanel.transform, "StaminaText", "STAMINA 100%", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -86f), 16, TextAlignmentOptions.Left, 152f, new Color(0.76f, 0.94f, 0.98f), 24f);
        hud.staminaSlider = CreateStatusBar(statusPanel.transform, "StaminaBar", new Vector2(174f, -86f), new Vector2(224f, 15f), BlackwaterUITheme.BarSteady, new Color(0.32f, 0.78f, 0.88f, 1f), out hud.staminaFillImage);

        hud.insanityText = CreateLabel(statusPanel.transform, "SanityText", "SANITY 100%", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, -118f), 16, TextAlignmentOptions.Left, 152f, new Color(0.88f, 0.78f, 0.96f), 24f);
        hud.insanitySlider = CreateStatusBar(statusPanel.transform, "SanityBar", new Vector2(174f, -118f), new Vector2(224f, 16f), BlackwaterUITheme.BarPoison, new Color(0.68f, 0.25f, 0.78f, 1f), out _);

        // Sanity Pills badge (always visible on HUD with icon, count, and [H] keybind)
        GameObject pillBadge = new GameObject("SanityPillsBadge");
        pillBadge.transform.SetParent(statusPanel.transform, false);
        RectTransform pillRt = pillBadge.AddComponent<RectTransform>();
        pillRt.anchorMin = new Vector2(0f, 0f);
        pillRt.anchorMax = new Vector2(0f, 0f);
        pillRt.pivot = new Vector2(0f, 0f);
        pillRt.anchoredPosition = new Vector2(14f, 14f);
        pillRt.sizeDelta = new Vector2(26f, 26f);
        Image pillIcon = pillBadge.AddComponent<Image>();
        pillIcon.sprite = BlackwaterUITheme.IconSanityPill;
        pillIcon.preserveAspect = true;
        pillIcon.raycastTarget = false;
        pillIcon.enabled = pillIcon.sprite != null;

        int initialPills = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.sanityPills : 0;
        hud.sanityPillsText = CreateLabel(statusPanel.transform, "SanityPillsText", $"PILLS: {initialPills} [H]", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(124f, 27f), 15, TextAlignmentOptions.Left, 160f, new Color(0.76f, 0.94f, 0.82f), 24f);

        // HP Pills badge
        GameObject hpPillBadge = new GameObject("HpPillsBadge");
        hpPillBadge.transform.SetParent(statusPanel.transform, false);
        RectTransform hpPillRt = hpPillBadge.AddComponent<RectTransform>();
        hpPillRt.anchorMin = new Vector2(0f, 0f);
        hpPillRt.anchorMax = new Vector2(0f, 0f);
        hpPillRt.pivot = new Vector2(0f, 0f);
        hpPillRt.anchoredPosition = new Vector2(210f, 14f);
        hpPillRt.sizeDelta = new Vector2(26f, 26f);
        Image hpPillIcon = hpPillBadge.AddComponent<Image>();
        hpPillIcon.sprite = BlackwaterUITheme.IconFirstAid;
        hpPillIcon.preserveAspect = true;
        hpPillIcon.raycastTarget = false;
        hpPillIcon.enabled = hpPillIcon.sprite != null;

        int initialHpPills = BlackwaterLoopManager.Instance != null ? BlackwaterLoopManager.Instance.hpPills : 0;
        hud.hpPillsText = CreateLabel(statusPanel.transform, "HpPillsText", $"HP PILLS: {initialHpPills} [J]", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(320f, 27f), 15, TextAlignmentOptions.Left, 160f, new Color(0.98f, 0.78f, 0.78f), 24f);

        // 2. TOP-CENTER: Framed Objective Strip (never blends into bright sky/water)
        GameObject objPanel = CreatePanel(canvasObj.transform, "ObjectivePanel", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Color(0.06f, 0.09f, 0.12f, 0.92f));
        RectTransform objRt = objPanel.GetComponent<RectTransform>();
        objRt.pivot = new Vector2(0.5f, 1f);
        objRt.anchoredPosition = new Vector2(0f, -16f);
        objRt.sizeDelta = new Vector2(720f, 46f);
        Image objBg = objPanel.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(objBg, BlackwaterUITheme.Panel ?? BlackwaterUITheme.MenuBand, new Color(0.56f, 0.62f, 0.68f, 0.94f));
        objBg.raycastTarget = false;
        hud.objectiveText = CreateLabel(objPanel.transform, "ObjectiveText", "Day 1: Catch fish at the dock or board your boat [E]", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 19, TextAlignmentOptions.Center, 690f, new Color(0.95f, 0.94f, 0.90f), 38f);
        hud.objectiveText.fontStyle = FontStyles.Bold;

        // 3. TOP-RIGHT: Framed Bag & Cash Card (restored to top-right opposite StatusPanel)
        GameObject bagPanel = CreatePanel(canvasObj.transform, "BagPanel", new Vector2(1f, 1f), new Vector2(1f, 1f), new Color(0.06f, 0.09f, 0.12f, 0.92f));
        RectTransform bagRt = bagPanel.GetComponent<RectTransform>();
        bagRt.pivot = new Vector2(1f, 1f);
        bagRt.anchoredPosition = new Vector2(-20f, -16f);
        bagRt.sizeDelta = new Vector2(290f, 48f);
        Image bagBg = bagPanel.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bagBg, BlackwaterUITheme.Panel, new Color(0.58f, 0.64f, 0.70f, 0.94f));
        bagBg.raycastTarget = false;
        hud.bagSummaryText = CreateLabel(bagPanel.transform, "BagSummaryText", "FISH BOX: 0   |   <color=#8BE0A2>$0</color>   <color=#A4B8C4>[I]</color>", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 17, TextAlignmentOptions.Center, 274f, new Color(0.94f, 0.95f, 0.96f), 36f);
        hud.bagSummaryText.fontStyle = FontStyles.Bold;

        // 4. TOP-CENTER (below Objective & Trail Distance Pill): Boss Health Bar (only active during boss)
        GameObject bossRoot = new GameObject("BossHealthBar");
        bossRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform bossRt = bossRoot.AddComponent<RectTransform>();
        bossRt.anchorMin = new Vector2(0.5f, 1f);
        bossRt.anchorMax = new Vector2(0.5f, 1f);
        bossRt.pivot = new Vector2(0.5f, 1f);
        bossRt.anchoredPosition = new Vector2(0f, -124f);
        bossRt.sizeDelta = new Vector2(540f, 24f);
        Image bossBg = bossRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bossBg, BlackwaterUITheme.ProgressBg, new Color(0.85f, 0.85f, 0.85f, 0.96f));
        bossBg.raycastTarget = false;
        Slider bossSlider = bossRoot.AddComponent<Slider>();
        bossSlider.interactable = false;
        GameObject bossFill = new GameObject("Fill");
        bossFill.transform.SetParent(bossRoot.transform, false);
        RectTransform bossFillRt = bossFill.AddComponent<RectTransform>();
        bossFillRt.anchorMin = Vector2.zero;
        bossFillRt.anchorMax = Vector2.one;
        bossFillRt.offsetMin = new Vector2(2f, 2f);
        bossFillRt.offsetMax = new Vector2(-2f, -2f);
        Image bossFillImg = bossFill.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bossFillImg, BlackwaterUITheme.ProgressFill, new Color(0.82f, 0.16f, 0.20f, 1f));
        bossFillImg.raycastTarget = false;
        bossSlider.fillRect = bossFillRt;
        hud.bossHealthRoot = bossRoot;
        hud.bossHealthSlider = bossSlider;
        hud.bossNameText = CreateLabel(bossRoot.transform, "BossName", "THE DROWNING ECHO", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 16f), 17, TextAlignmentOptions.Center, 540f, new Color(1f, 0.78f, 0.76f), 26f);
        hud.bossNameText.fontStyle = FontStyles.Bold;

        // 5. BOTTOM-CENTER NOTIFICATION & NPC DIALOGUE BOX (styled distinctly when speaking NPC dialogue)
        GameObject notifObj = CreatePanel(canvasObj.transform, "NotificationBanner", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Color(0.04f, 0.05f, 0.07f, 0.96f));
        RectTransform notifRt = notifObj.GetComponent<RectTransform>();
        notifRt.pivot = new Vector2(0.5f, 0f);
        notifRt.anchoredPosition = new Vector2(0f, 140f);
        notifRt.sizeDelta = new Vector2(1040f, 108f);
        Image notifBg = notifObj.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(notifBg, BlackwaterUITheme.Dialogue ?? BlackwaterUITheme.Tooltip, new Color(0.74f, 0.70f, 0.62f, 0.97f));
        notifBg.raycastTarget = false;
        UnityEngine.UI.Outline notifBorder = notifObj.AddComponent<UnityEngine.UI.Outline>();
        notifBorder.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.85f);
        notifBorder.effectDistance = new Vector2(2f, -2f);
        notifBorder.enabled = false;

        GameObject notifAccentObj = new GameObject("DialogueAccentBar");
        notifAccentObj.transform.SetParent(notifObj.transform, false);
        RectTransform notifAccentRt = notifAccentObj.AddComponent<RectTransform>();
        notifAccentRt.anchorMin = new Vector2(0f, 1f);
        notifAccentRt.anchorMax = new Vector2(1f, 1f);
        notifAccentRt.pivot = new Vector2(0.5f, 1f);
        notifAccentRt.anchoredPosition = Vector2.zero;
        notifAccentRt.sizeDelta = new Vector2(0f, 4f);
        Image notifAccentImg = notifAccentObj.AddComponent<Image>();
        notifAccentImg.color = new Color(0.96f, 0.76f, 0.34f, 0.95f);
        notifAccentImg.raycastTarget = false;
        notifAccentObj.SetActive(false);

        hud.notificationRoot = notifObj;
        hud.notificationText = CreateLabel(notifObj.transform, "NotificationText", "", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 23, TextAlignmentOptions.Center, 960f, new Color(0.98f, 0.95f, 0.86f), 88f);

        // 6. BOTTOM-LEFT: Stacked Active Item Controls (frameless clean multi-line indicator)
        GameObject activeItemObj = CreatePanel(canvasObj.transform, "ActiveItemBanner", new Vector2(0f, 0f), new Vector2(0f, 0f), Color.clear);
        RectTransform activeItemRt = activeItemObj.GetComponent<RectTransform>();
        activeItemRt.pivot = new Vector2(0f, 0f);
        activeItemRt.anchoredPosition = new Vector2(28f, 26f);
        activeItemRt.sizeDelta = new Vector2(440f, 96f);
        Image activeItemBg = activeItemObj.GetComponent<Image>();
        activeItemBg.enabled = false;
        activeItemBg.raycastTarget = false;
        hud.activeItemRoot = activeItemObj;
        hud.activeItemText = CreateLabel(activeItemObj.transform, "ActiveItemText", "", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, 21f, TextAlignmentOptions.BottomLeft, 0f, new Color(0.95f, 0.96f, 0.97f, 0.96f), 0f);
        hud.activeItemText.fontStyle = FontStyles.Bold;
        activeItemObj.SetActive(false);

        // 7. BOTTOM-LEFT: Stacked Contextual Interaction Prompt (frameless multi-line text list)
        GameObject promptObj = CreatePanel(canvasObj.transform, "InteractionPrompt", new Vector2(0f, 0f), new Vector2(0f, 0f), Color.clear);
        RectTransform promptRt = promptObj.GetComponent<RectTransform>();
        promptRt.pivot = new Vector2(0f, 0f);
        promptRt.anchoredPosition = new Vector2(28f, 26f);
        promptRt.sizeDelta = new Vector2(440f, 64f);
        Image promptBg = promptObj.GetComponent<Image>();
        promptBg.enabled = false;
        promptBg.raycastTarget = false;
        hud.promptRoot = promptObj;
        hud.promptText = CreateLabel(promptObj.transform, "PromptText", "", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, 23f, TextAlignmentOptions.BottomLeft, 0f, new Color(0.98f, 0.98f, 0.97f, 1f), 0f);
        hud.promptText.fontStyle = FontStyles.Bold;
        promptObj.SetActive(false);

        // 8. BOTTOM-LEFT (stacked above Interaction Prompt): Dedicated Pickup Indicator [ F ]
        GameObject pickupObj = CreatePanel(canvasObj.transform, "PickupPromptPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), Color.clear);
        RectTransform pickupRt = pickupObj.GetComponent<RectTransform>();
        pickupRt.pivot = new Vector2(0f, 0f);
        pickupRt.anchoredPosition = new Vector2(28f, 70f);
        pickupRt.sizeDelta = new Vector2(440f, 36f);
        Image pickupBg = pickupObj.GetComponent<Image>();
        pickupBg.enabled = false;
        pickupBg.raycastTarget = false;
        hud.pickupPromptRoot = pickupObj;
        hud.pickupPromptText = CreateLabel(pickupObj.transform, "PickupPromptText", "Press [ F ] to pick up item", new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, 23f, TextAlignmentOptions.BottomLeft, 0f, new Color(0.92f, 1f, 0.94f, 1f), 0f);
        hud.pickupPromptText.fontStyle = FontStyles.Bold;
        pickupObj.SetActive(false);

        // 9. BOTTOM-RIGHT: Framed Ammo Card (clean corner dock so bottom-center belongs strictly to centered Hotbar)
        GameObject ammoPanel = CreatePanel(canvasObj.transform, "AmmoPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Color(0.06f, 0.09f, 0.12f, 0.92f));
        RectTransform ammoRt = ammoPanel.GetComponent<RectTransform>();
        ammoRt.pivot = new Vector2(1f, 0f);
        ammoRt.anchoredPosition = new Vector2(-20f, 24f);
        ammoRt.sizeDelta = new Vector2(236f, 48f);
        Image ammoBg = ammoPanel.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(ammoBg, BlackwaterUITheme.Panel, new Color(0.60f, 0.64f, 0.68f, 0.94f));
        ammoBg.raycastTarget = false;
        GameObject ammoIconObj = new GameObject("AmmoIcon");
        ammoIconObj.transform.SetParent(ammoPanel.transform, false);
        RectTransform ammoIconRt = ammoIconObj.AddComponent<RectTransform>();
        ammoIconRt.anchorMin = new Vector2(0f, 0.5f);
        ammoIconRt.anchorMax = new Vector2(0f, 0.5f);
        ammoIconRt.pivot = new Vector2(0f, 0.5f);
        ammoIconRt.anchoredPosition = new Vector2(14f, 0f);
        ammoIconRt.sizeDelta = new Vector2(28f, 28f);
        Image ammoIconImg = ammoIconObj.AddComponent<Image>();
        ammoIconImg.sprite = BlackwaterUITheme.IconAmmo;
        ammoIconImg.preserveAspect = true;
        ammoIconImg.raycastTarget = false;
        ammoIconImg.enabled = ammoIconImg.sprite != null;
        hud.ammoPanelRoot = ammoPanel;
        hud.ammoText = CreateLabel(ammoPanel.transform, "AmmoText", "AMMO: 10 / 10", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-104f, 0f), 18, TextAlignmentOptions.Right, 184f, new Color(0.98f, 0.92f, 0.78f), 36f);
        hud.ammoText.fontStyle = FontStyles.Bold;
        ammoPanel.SetActive(false);

        // 10. BOTTOM-LEFT: Legacy Controls Quick-Strip (kept hidden so only contextual interaction guides appear)
        GameObject ctrlStrip = CreatePanel(canvasObj.transform, "ControlsQuickStrip", new Vector2(0f, 0f), new Vector2(0f, 0f), new Color(0.05f, 0.08f, 0.11f, 0.86f));
        RectTransform ctrlRt = ctrlStrip.GetComponent<RectTransform>();
        ctrlRt.pivot = new Vector2(0f, 0f);
        ctrlRt.anchoredPosition = new Vector2(20f, 20f);
        ctrlRt.sizeDelta = new Vector2(560f, 38f);
        Image ctrlBg = ctrlStrip.GetComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(ctrlBg, BlackwaterUITheme.Tooltip ?? BlackwaterUITheme.Panel, new Color(0.52f, 0.58f, 0.64f, 0.88f));
        ctrlBg.raycastTarget = false;
        TextMeshProUGUI ctrlLbl = CreateLabel(ctrlStrip.transform, "ControlsQuickText", "[1-4] Slots  [I] Fish Box  [X] Place Box  [H] Sanity Pill  [J] HP Pill  [Esc] Pause", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 13.5f, TextAlignmentOptions.Center, 540f, new Color(0.86f, 0.90f, 0.94f), 30f);
        ctrlLbl.enableAutoSizing = true;
        ctrlLbl.fontSizeMin = 10.5f;
        ctrlLbl.fontSizeMax = 13.5f;
        ctrlLbl.textWrappingMode = TextWrappingModes.NoWrap;
        ctrlStrip.SetActive(false);
        hud.controlsQuickStripRoot = ctrlStrip;

        // Legacy Fishing Progress Bar (kept hidden; FishingIndicatorUI handles modern fishing UI)
        GameObject progRoot = new GameObject("FishingProgressBar");
        progRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform progRt = progRoot.AddComponent<RectTransform>();
        progRt.anchorMin = new Vector2(0.5f, 0f);
        progRt.anchorMax = new Vector2(0.5f, 0f);
        progRt.anchoredPosition = new Vector2(0f, 138f);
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

        // Cutscene Dialogue Bar (integrated seamlessly into the bottom black cinematic letterbox strip)
        GameObject dlgPanel = CreatePanel(canvasObj.transform, "CutsceneDialoguePanel", new Vector2(0f, 0f), new Vector2(1f, 0f), new Color(0.01f, 0.01f, 0.02f, 0.95f));
        RectTransform dlgRt = dlgPanel.GetComponent<RectTransform>();
        dlgRt.pivot = new Vector2(0.5f, 0f);
        dlgRt.anchoredPosition = Vector2.zero;
        dlgRt.sizeDelta = new Vector2(0f, 146f);

        hud.dialogueRoot = dlgPanel;
        hud.dialogueSpeakerText = CreateLabel(dlgPanel.transform, "Speaker", "HIS WIFE", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), 19, TextAlignmentOptions.Center, 520f, new Color(0.96f, 0.70f, 0.78f), 28f);
        hud.dialogueSpeakerText.fontStyle = FontStyles.Bold;
        hud.dialogueSpeakerText.characterSpacing = 3.2f;
        hud.dialogueBodyText = CreateLabel(dlgPanel.transform, "DialogueBody", "", new Vector2(0.5f, 0.42f), new Vector2(0.5f, 0.42f), Vector2.zero, 21, TextAlignmentOptions.Center, 1280f, new Color(0.95f, 0.94f, 0.91f), 86f);
        hud.dialogueBodyText.textWrappingMode = TextWrappingModes.Normal;
        hud.dialogueBodyText.enableAutoSizing = true;
        hud.dialogueBodyText.fontSizeMin = 15f;
        hud.dialogueBodyText.fontSizeMax = 21f;
        hud.dialogueProgressText = CreateLabel(dlgPanel.transform, "DialogueProgress", "[1/9]", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(120f, 24f), 15, TextAlignmentOptions.Left, 200f, new Color(0.75f, 0.78f, 0.82f, 0.75f), 26f);
        hud.dialogueContinueButton = CreateButton(dlgPanel.transform, "ContinueButton", "CONTINUE >", new Vector2(0.90f, 0.28f), new Vector2(170f, 40f), new Color(0.14f, 0.22f, 0.30f, 0.92f), 17);

        // Pause Panel
        GameObject pausePanel = CreatePanel(canvasObj.transform, "PausePanel", new Vector2(0.30f, 0.18f), new Vector2(0.70f, 0.82f), new Color(0.03f, 0.04f, 0.06f, 0.96f));
        CreateLabel(pausePanel.transform, "PauseTitle", "PAUSED", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), 40, TextAlignmentOptions.Center, 420f);
        if (flowMgr != null)
        {
            flowMgr.pausePanel = pausePanel;
            flowMgr.resumeButton = CreateButton(pausePanel.transform, "ResumeBtn", "RESUME GAME [Esc / P]", new Vector2(0.5f, 0.78f), new Vector2(420f, 44f), new Color(0.20f, 0.45f, 0.30f, 1f), 20);
            flowMgr.pauseRespawnButton = CreateButton(pausePanel.transform, "PauseRespawnBtn", "RESPAWN AT CABIN FRONT", new Vector2(0.5f, 0.655f), new Vector2(420f, 44f), new Color(0.16f, 0.36f, 0.42f, 1f), 19);
            flowMgr.pauseAchievementsButton = CreateButton(pausePanel.transform, "PauseAchievementsBtn", "ACHIEVEMENTS", new Vector2(0.5f, 0.53f), new Vector2(420f, 44f), new Color(0.32f, 0.25f, 0.14f, 1f), 19);
            flowMgr.pauseSettingsButton = CreateButton(pausePanel.transform, "PauseSettingsBtn", "SETTINGS & CONTROLS", new Vector2(0.5f, 0.405f), new Vector2(420f, 44f), new Color(0.18f, 0.25f, 0.34f, 1f), 19);
            flowMgr.pauseLobbyButton = CreateButton(pausePanel.transform, "PauseLobbyBtn", "RETURN TO MAIN MENU", new Vector2(0.5f, 0.28f), new Vector2(420f, 44f), new Color(0.45f, 0.25f, 0.16f, 1f), 19);
            flowMgr.pauseQuitButton = CreateButton(pausePanel.transform, "PauseQuitBtn", "QUIT GAME", new Vector2(0.5f, 0.155f), new Vector2(420f, 44f), new Color(0.22f, 0.14f, 0.16f, 1f), 19);
            flowMgr.WirePauseButtons();
        }
        pausePanel.SetActive(false);

        // End Screen
        GameObject endPanel = CreatePanel(canvasObj.transform, "EndScreenPanel", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.86f));
        hud.endScreenRoot = endPanel;
        hud.endTitleText = CreateLabel(endPanel.transform, "EndTitle", "AT PEACE", new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), Vector2.zero, 42, TextAlignmentOptions.Center, 1320f, Color.white, 92f);
        hud.endTitleText.enableAutoSizing = true;
        hud.endTitleText.fontSizeMin = 24f;
        hud.endTitleText.fontSizeMax = 44f;
        hud.endBodyText = CreateLabel(endPanel.transform, "EndBody", "", new Vector2(0.5f, 0.51f), new Vector2(0.5f, 0.51f), Vector2.zero, 23, TextAlignmentOptions.Center, 1240f, Color.white, 260f);
        hud.endBodyText.textWrappingMode = TextWrappingModes.Normal;
        hud.checkpointButton = CreateButton(endPanel.transform, "CheckpointButton", "LOAD DAY 3 CHECKPOINT", new Vector2(0.5f, 0.27f), new Vector2(360f, 60f), new Color(0.22f, 0.44f, 0.58f, 1f), 22);
        hud.checkpointButton.gameObject.SetActive(false);
        hud.restartButton = CreateButton(endPanel.transform, "RestartButton", "RETURN TO MAIN MENU", new Vector2(0.5f, 0.17f), new Vector2(340f, 56f), new Color(0.32f, 0.48f, 0.36f, 1f), 21);

        // Sleep Fade-to-Black Overlay
        GameObject sleepOverlay = CreatePanel(canvasObj.transform, "SleepOverlay", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 1f));
        CanvasGroup sleepCg = sleepOverlay.AddComponent<CanvasGroup>();
        sleepCg.alpha = 0f;
        sleepCg.blocksRaycasts = false;
        sleepCg.interactable = false;
        hud.sleepOverlayRoot = sleepOverlay;
        hud.sleepOverlayGroup = sleepCg;
        hud.sleepOverlayText = CreateLabel(sleepOverlay.transform, "SleepOverlayText", "", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 34, TextAlignmentOptions.Center, 900f, new Color(0.92f, 0.90f, 0.84f), 140f);
        sleepOverlay.SetActive(false);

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
        dbRt.sizeDelta = new Vector2(960f, 160f);
        CanvasGroup dbCg = dayBanner.AddComponent<CanvasGroup>();
        dbCg.alpha = 0f;
        dbCg.blocksRaycasts = false;
        dbCg.interactable = false;
        hud.dayBannerRoot = dayBanner;
        hud.dayBannerText = CreateLabel(dayBanner.transform, "DayBannerText", "DAY 1", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, 76, TextAlignmentOptions.Center, 940f, new Color(0.95f, 0.93f, 0.88f), 150f);
        hud.dayBannerText.fontStyle = FontStyles.Bold;
        dayBanner.SetActive(false);

        BuildPlayerInventoryUI(canvasObj);
        BuildInventoryAndShopUI(canvasObj);
        BuildFishBoxUI(canvasObj);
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

    public static void ApplyPsxThemeToExistingHotbar()
    {
        HotbarManager hotbar = Object.FindAnyObjectByType<HotbarManager>();
        if (hotbar == null) return;

        // Collect valid slot RectTransforms so we can center the entire slotbar cleanly at the bottom edge
        var validSlots = new System.Collections.Generic.List<RectTransform>();
        if (hotbar.slotRects != null)
        {
            for (int i = 0; i < hotbar.slotRects.Length; i++)
            {
                if (hotbar.slotRects[i] != null) validSlots.Add(hotbar.slotRects[i]);
            }
        }

        const float slotSize = 72f;
        const float slotGap = 10f;
        const float bottomMargin = 18f;
        int slotCount = validSlots.Count;
        float totalBarWidth = slotCount > 0 ? (slotCount * slotSize + (slotCount - 1) * slotGap) : 318f;

        RectTransform slotParent = slotCount > 0 ? validSlots[0].parent as RectTransform : hotbar.transform.parent as RectTransform;
        if (slotParent != null)
        {
            CanvasScaler hotbarScaler = slotParent.GetComponentInParent<CanvasScaler>();
            if (hotbarScaler != null)
            {
                hotbarScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                hotbarScaler.referenceResolution = new Vector2(1920f, 1080f);
                hotbarScaler.matchWidthOrHeight = 0.5f;
            }

            bool parentIsRootCanvas = slotParent.GetComponent<Canvas>() != null;
            if (!parentIsRootCanvas)
            {
                slotParent.anchorMin = new Vector2(0.5f, 0f);
                slotParent.anchorMax = new Vector2(0.5f, 0f);
                slotParent.pivot = new Vector2(0.5f, 0f);
                slotParent.anchoredPosition = new Vector2(0f, bottomMargin);
                slotParent.sizeDelta = new Vector2(totalBarWidth, slotSize);

                HorizontalLayoutGroup hlg = slotParent.GetComponent<HorizontalLayoutGroup>();
                if (hlg != null)
                {
                    hlg.childAlignment = TextAnchor.MiddleCenter;
                    hlg.spacing = slotGap;
                    hlg.padding = new RectOffset(0, 0, 0, 0);
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = false;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;
                }

                GridLayoutGroup glg = slotParent.GetComponent<GridLayoutGroup>();
                if (glg != null)
                {
                    glg.childAlignment = TextAnchor.MiddleCenter;
                    glg.cellSize = new Vector2(slotSize, slotSize);
                    glg.spacing = new Vector2(slotGap, slotGap);
                    glg.padding = new RectOffset(0, 0, 0, 0);
                }

                if (hotbar.selectionIndicator != null && hotbar.selectionIndicator.parent == slotParent)
                {
                    LayoutElement le = hotbar.selectionIndicator.GetComponent<LayoutElement>();
                    if (le == null) le = hotbar.selectionIndicator.gameObject.AddComponent<LayoutElement>();
                    le.ignoreLayout = true;
                }
            }

            float startX = slotCount > 0 ? -0.5f * (slotCount - 1) * (slotSize + slotGap) : 0f;
            for (int i = 0; i < slotCount; i++)
            {
                RectTransform slotRt = validSlots[i];
                if (parentIsRootCanvas)
                {
                    slotRt.anchorMin = new Vector2(0.5f, 0f);
                    slotRt.anchorMax = new Vector2(0.5f, 0f);
                    slotRt.pivot = new Vector2(0.5f, 0.5f);
                    slotRt.sizeDelta = new Vector2(slotSize, slotSize);
                    slotRt.anchoredPosition = new Vector2(startX + i * (slotSize + slotGap), bottomMargin + slotSize * 0.5f);
                }
                else
                {
                    slotRt.anchorMin = new Vector2(0.5f, 0.5f);
                    slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                    slotRt.pivot = new Vector2(0.5f, 0.5f);
                    slotRt.sizeDelta = new Vector2(slotSize, slotSize);
                    slotRt.anchoredPosition = new Vector2(startX + i * (slotSize + slotGap), 0f);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(slotParent);
        }

        if (hotbar.slotRects != null)
        {
            for (int i = 0; i < hotbar.slotRects.Length; i++)
            {
                RectTransform slotRt = hotbar.slotRects[i];
                if (slotRt == null) continue;
                Image slotBg = slotRt.GetComponent<Image>();
                if (slotBg != null && BlackwaterUITheme.Slot != null)
                {
                    BlackwaterUITheme.ApplySlicedSprite(slotBg, BlackwaterUITheme.Slot, new Color(0.82f, 0.86f, 0.90f, 0.94f));
                }

                // Add crisp [1]..[4] keycap number in top-left corner of each hotbar slot
                Transform existingNum = slotRt.Find("SlotNumberBadge");
                if (existingNum == null)
                {
                    TextMeshProUGUI numLabel = CreateLabel(
                        slotRt,
                        "SlotNumberBadge",
                        (i + 1).ToString(),
                        new Vector2(0f, 1f),
                        new Vector2(0f, 1f),
                        new Vector2(12f, -11f),
                        13,
                        TextAlignmentOptions.TopLeft,
                        22f,
                        new Color(0.90f, 0.93f, 0.96f, 0.92f),
                        18f);
                    numLabel.fontStyle = FontStyles.Bold;
                }
            }
        }

        if (hotbar.selectionIndicator != null)
        {
            hotbar.selectionIndicator.sizeDelta = new Vector2(slotSize + 6f, slotSize + 6f);
            Image selImg = hotbar.selectionIndicator.GetComponent<Image>();
            if (selImg != null && BlackwaterUITheme.SlotSelected != null)
            {
                BlackwaterUITheme.ApplySlicedSprite(selImg, BlackwaterUITheme.SlotSelected, Color.white);
            }
            if (slotCount > 0)
            {
                hotbar.selectionIndicator.position = validSlots[0].position;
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

        DeadweightHUD.Instance?.UpdateActiveItemBanner(hotbar.ActiveItem);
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

        // Clean 2-row header so Title, Cash, Quota Status, and Buttons NEVER overlap
        ui.titleText = CreateLabel(invPanel.transform, "InvTitle", "FISH SELLER", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(215f, -34f), 28, TextAlignmentOptions.Left, 360f, Color.white, 38f);
        ui.titleText.fontStyle = FontStyles.Bold;
        ui.moneyText = CreateLabel(invPanel.transform, "MoneyText", "CASH: $0", new Vector2(0.56f, 1f), new Vector2(0.56f, 1f), new Vector2(0f, -34f), 24, TextAlignmentOptions.Center, 260f, new Color(0.45f, 0.90f, 0.55f), 36f);
        ui.moneyText.fontStyle = FontStyles.Bold;
        ui.closeButton = CreateButton(invPanel.transform, "CloseSellerBtn", "CLOSE [ESC]", new Vector2(0.93f, 0.955f), new Vector2(146f, 40f), new Color(0.38f, 0.18f, 0.18f, 1f), 17);

        ui.openShopButton = CreateButton(invPanel.transform, "OpenShopBtn", "GEAR SHOP", new Vector2(0.79f, 0.955f), new Vector2(170f, 40f), new Color(0.20f, 0.32f, 0.42f, 1f), 17);
        ui.backToSellPageButton = CreateButton(invPanel.transform, "BackToSellPageBtn", "SELL FISH", new Vector2(0.79f, 0.955f), new Vector2(170f, 40f), new Color(0.20f, 0.32f, 0.42f, 1f), 17);

        ui.quotaSleepStatusText = CreateLabel(invPanel.transform, "QuotaStatus", "Day 1/5: 0/5 caught", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -74f), 16.5f, TextAlignmentOptions.Center, 1380f, new Color(0.84f, 0.90f, 0.95f), 28f);
        ui.quotaSleepStatusText.enableAutoSizing = true;
        ui.quotaSleepStatusText.fontSizeMin = 12f;
        ui.quotaSleepStatusText.fontSizeMax = 17f;
        ui.quotaSleepStatusText.textWrappingMode = TextWrappingModes.NoWrap;

        ui.sellPageRoot = CreatePageRoot(invPanel.transform, "SellFishPage");
        CreateLabel(ui.sellPageRoot.transform, "CatchHeader", "CATCHES TO SELL (SELECT ONE TO INSPECT)", new Vector2(0.04f, 0.84f), new Vector2(0.04f, 0.84f), new Vector2(260f, 0f), 18, TextAlignmentOptions.Left, 520f, new Color(0.90f, 0.93f, 0.96f), 28f);
        ui.catchListContainer = CreateScrollableList(ui.sellPageRoot.transform, "CatchListBox", new Vector2(0.04f, 0.35f), new Vector2(0.96f, 0.81f), 6f);

        // VerticalLayoutGroup inside InspectBox prevents Title / Stats / Flavor from EVER overlapping!
        GameObject inspectBox = CreatePanel(ui.sellPageRoot.transform, "InspectBox", new Vector2(0.04f, 0.115f), new Vector2(0.96f, 0.325f), new Color(0.08f, 0.10f, 0.14f, 0.95f));
        VerticalLayoutGroup inspectVlg = inspectBox.AddComponent<VerticalLayoutGroup>();
        inspectVlg.padding = new RectOffset(20, 20, 12, 12);
        inspectVlg.spacing = 6f;
        inspectVlg.childAlignment = TextAnchor.UpperLeft;
        inspectVlg.childControlWidth = true;
        inspectVlg.childControlHeight = true;
        inspectVlg.childForceExpandWidth = true;
        inspectVlg.childForceExpandHeight = false;

        ui.inspectTitleText = CreateLayoutBoxLabel(inspectBox.transform, "InspectTitle", "No Catch Selected", 21f, FontStyles.Bold, Color.white, 30f);
        ui.inspectStatsText = CreateLayoutBoxLabel(inspectBox.transform, "InspectStats", "", 16.5f, FontStyles.Normal, new Color(0.78f, 0.88f, 0.96f), 26f);
        ui.inspectFlavorText = CreateLayoutBoxLabel(inspectBox.transform, "InspectFlavor", "", 16f, FontStyles.Italic, new Color(0.86f, 0.86f, 0.88f), 54f, flexibleHeight: 1f);
        ui.inspectFlavorText.textWrappingMode = TextWrappingModes.Normal;

        ui.sellSelectedButton = CreateButton(ui.sellPageRoot.transform, "SellSelectedBtn", "SELL SELECTED", new Vector2(0.72f, 0.055f), new Vector2(220f, 42f), new Color(0.22f, 0.48f, 0.28f, 1f), 17);
        ui.sellAllButton = CreateButton(ui.sellPageRoot.transform, "SellAllBtn", "SELL ALL", new Vector2(0.91f, 0.055f), new Vector2(180f, 42f), new Color(0.48f, 0.36f, 0.16f, 1f), 17);

        ui.shopPageRoot = CreatePageRoot(invPanel.transform, "GearShopPage");
        CreateLabel(ui.shopPageRoot.transform, "ShopHeader", "BUY UPGRADES, THEN EQUIP THEM SEPARATELY", new Vector2(0.04f, 0.84f), new Vector2(0.04f, 0.84f), new Vector2(270f, 0f), 18, TextAlignmentOptions.Left, 540f, new Color(0.90f, 0.93f, 0.96f), 28f);
        ui.shopListContainer = CreateScrollableList(ui.shopPageRoot.transform, "ShopListBox", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.81f), 8f);

        ui.sellPageRoot.SetActive(true);
        ui.shopPageRoot.SetActive(false);
        invPanel.SetActive(false);
    }

    private static TextMeshProUGUI CreateLayoutBoxLabel(
        Transform parent,
        string name,
        string initialText,
        float fontSize,
        FontStyles style,
        Color color,
        float preferredHeight,
        float flexibleHeight = 0f)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.minHeight = preferredHeight * 0.8f;
        le.preferredHeight = preferredHeight;
        if (flexibleHeight > 0f) le.flexibleHeight = flexibleHeight;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (tmp.font == null && TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void BuildPlayerInventoryUI(GameObject canvasObj)
    {
        PlayerInventoryUI ui = canvasObj.GetComponent<PlayerInventoryUI>();
        if (ui == null) ui = canvasObj.AddComponent<PlayerInventoryUI>();

        GameObject panel = CreatePanel(canvasObj.transform, "PlayerInventoryPanel", new Vector2(0.20f, 0.14f), new Vector2(0.80f, 0.86f), new Color(0.04f, 0.05f, 0.08f, 0.96f));
        ui.panelRoot = panel;
        // Non-overlapping top bar: Title left, Cash right-center, Close button far-right
        TextMeshProUGUI invTitle = CreateLabel(panel.transform, "InventoryTitle", "FISH BOX STORAGE", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(215f, -38f), 28, TextAlignmentOptions.Left, 380f, Color.white, 38f);
        invTitle.fontStyle = FontStyles.Bold;
        ui.moneyText = CreateLabel(panel.transform, "InventoryMoney", "CASH: $0", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-280f, -38f), 21, TextAlignmentOptions.Right, 220f, new Color(0.45f, 0.90f, 0.55f), 34f);
        ui.moneyText.fontStyle = FontStyles.Bold;
        ui.closeButton = CreateButton(panel.transform, "CloseInventoryBtn", "CLOSE [I]", new Vector2(0.91f, 0.945f), new Vector2(138f, 38f), new Color(0.38f, 0.18f, 0.18f, 1f), 16);
        TextMeshProUGUI hint = CreateLabel(panel.transform, "InventoryHint", "Caught fish go into your Fish Box. Pick it up [E] to carry to the boat, [X] to set down, or sell at Barnaby.", new Vector2(0.5f, 0.865f), new Vector2(0.5f, 0.865f), Vector2.zero, 15.5f, TextAlignmentOptions.Center, 960f, new Color(0.80f, 0.86f, 0.92f), 42f);
        hint.textWrappingMode = TextWrappingModes.Normal;
        CreateLabel(panel.transform, "InventoryListHeader", "STORED IN FISH BOX", new Vector2(0.05f, 0.785f), new Vector2(0.05f, 0.785f), new Vector2(180f, 0f), 17.5f, TextAlignmentOptions.Left, 360f, new Color(0.90f, 0.93f, 0.96f), 28f);
        ui.itemListContainer = CreateScrollableList(panel.transform, "InventoryItemList", new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.75f), 6f);
        ui.emptyMessage = CreateLabel(panel.transform, "InventoryEmptyMessage", "Your Fish Box is empty. Bring it to the pier or boat to fish!", new Vector2(0.5f, 0.43f), new Vector2(0.5f, 0.43f), Vector2.zero, 20, TextAlignmentOptions.Center, 680f);
        panel.SetActive(false);
    }

    private static void BuildFishBoxUI(GameObject canvasObj)
    {
        FishBoxUI ui = canvasObj.GetComponent<FishBoxUI>();
        if (ui == null) ui = canvasObj.AddComponent<FishBoxUI>();

        GameObject panel = CreatePanel(canvasObj.transform, "FishBoxPanel", new Vector2(0.12f, 0.14f), new Vector2(0.88f, 0.86f), new Color(0.04f, 0.06f, 0.08f, 0.96f));
        BlackwaterUITheme.ApplySlicedSprite(panel.GetComponent<Image>(), BlackwaterUITheme.Window ?? BlackwaterUITheme.Panel, new Color(0.58f, 0.64f, 0.68f, 0.97f));
        ui.panelRoot = panel;

        CreateLabel(panel.transform, "FishBoxTitle", "PORT FISH BOX — STORAGE CHEST", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), 28, TextAlignmentOptions.Center, 720f, new Color(0.95f, 0.92f, 0.84f));
        ui.closeButton = CreateButton(panel.transform, "CloseFishBoxBtn", "CLOSE [Esc]", new Vector2(0.92f, 0.93f), new Vector2(140f, 38f), new Color(0.42f, 0.18f, 0.18f, 1f), 16);

        ui.bagHeaderText = CreateLabel(panel.transform, "BagHeader", "YOUR BAG (0) — Click to Store", new Vector2(0.26f, 0.84f), new Vector2(0.26f, 0.84f), Vector2.zero, 18, TextAlignmentOptions.Center, 520f, new Color(0.86f, 0.94f, 0.98f));
        ui.bagListContainer = CreateScrollableList(panel.transform, "FishBoxBagList", new Vector2(0.04f, 0.15f), new Vector2(0.48f, 0.80f), 6f);
        ui.storeAllButton = CreateButton(panel.transform, "StoreAllBtn", "STORE ALL FISH >", new Vector2(0.26f, 0.08f), new Vector2(250f, 44f), new Color(0.18f, 0.42f, 0.32f, 1f), 18);

        ui.boxHeaderText = CreateLabel(panel.transform, "BoxHeader", "PORT FISH BOX (0) — Click to Take", new Vector2(0.74f, 0.84f), new Vector2(0.74f, 0.84f), Vector2.zero, 18, TextAlignmentOptions.Center, 520f, new Color(0.92f, 0.96f, 0.86f));
        ui.boxListContainer = CreateScrollableList(panel.transform, "FishBoxStorageList", new Vector2(0.52f, 0.15f), new Vector2(0.96f, 0.80f), 6f);
        ui.takeAllButton = CreateButton(panel.transform, "TakeAllBtn", "< TAKE ALL FISH", new Vector2(0.74f, 0.08f), new Vector2(250f, 44f), new Color(0.22f, 0.34f, 0.48f, 1f), 18);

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
            SafeDestroyGameObject(oldPlaceholder);
        }

        GameObject existingHouse = GameObject.Find("Cabin_House");
        Vector3 houseOrigin = new Vector3(-14f, 0f, -18f);
        if (existingHouse != null && !CabinHouseBuilder.IsUsingRealAssets(existingHouse))
        {
            houseOrigin = existingHouse.transform.position;
            SafeDestroyGameObject(existingHouse);
            existingHouse = null;
        }

        if (existingHouse == null)
        {
            // Position FurnishedCabin + 3D Basement cleanly inland from the harbor shoreline
            CabinHouseBuilder.BuildOrRebuildHouse(houseOrigin, removeLegacyRootWalls: false);
        }
        else
        {
            CabinHouseBuilder.ClampExistingBasementSafetyColliders(existingHouse, 0f);
            CabinHouseBuilder.AlignPlayerCapsuleToFeet();
        }

        // Build Blackwater Inland Town (Church + dense woods, NPC buildings, Prop Houses 1-3) & Water Lighthouse Island
        BlackwaterTownBuilder.BuildOrRebuildTown(forceRebuild: false);

        EnsureBlackwaterNpcs();
        EnsurePortFishBox();
        EnsurePlayableBoat();
        HarborPathwayBuilder.BuildOrRefreshPathways();
        UpgradeLegacyTownSignsAtRuntime();
        HorrorEnvironmentStyler.ApplyHorrorStylingToWorld();
        BlackwaterPerformanceOptimizer.ApplyRuntimeOptimizations();

        // Remove duplicate floor weapons if player already starts with a weapon in HotbarManager
        BasicBehaviour player = Object.FindAnyObjectByType<BasicBehaviour>();
        foreach (InteractableItem item in Object.FindObjectsByType<InteractableItem>())
        {
            if (item == null) continue;
            if (player != null && item.transform.IsChildOf(player.transform)) continue;
            if (item.itemData != null && item.itemData.itemType == ItemType.Rifle)
            {
                SafeDestroyGameObject(item.gameObject);
            }
        }
    }

    private static void UpgradeLegacyTownSignsAtRuntime()
    {
        GameObject churchSign = GameObject.Find("Sign_Church");
        if (churchSign != null && churchSign.transform.Find(EngravedSignpostBuilder.MarkerChildName) == null)
        {
            EngravedSignpostBuilder.UpgradeExistingSignInPlace(churchSign, "ST. JUDE'S CHURCH||BLACKWATER PARISH", 1.0f, 90f);
        }

        GameObject lighthouseSign = GameObject.Find("Sign_LighthouseIsland");
        if (lighthouseSign != null && lighthouseSign.transform.Find(EngravedSignpostBuilder.MarkerChildName) == null)
        {
            EngravedSignpostBuilder.UpgradeExistingSignInPlace(lighthouseSign, "LIGHTHOUSE ISLAND||SISTER MARA", 1.0f, 215f);
        }
    }

    public static void EnsureExpandedPlaneAndSea()
    {
        const float shorelineZ = 7.5f;

        // 1. Replace placeholder terrain (Plane, Harbor_Seawall, Harbor_ShoreFoam) and placeholder sea
        //    with the Low Poly Environment Starter Kit (Field, Forest, Mountains, Rocks, Trees, Water)
        LowPolyEnvironmentBuilder.BuildOrRebuildEnvironment(shorelineZ, forceRebuild: false);
        BlackwaterTownBuilder.GroundExistingLighthouseIslandRocks();

        // 2. Replace floating Grave_Epilogue_Placeholder with the PSX Horror Graveyard on east harbor land
        PSXGraveyardBuilder.BuildOrRebuildGraveyard(forceRebuild: false);

        // 3. WOODEN PIER / FISHING DOCK jutting out from the shoreline over the water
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
        // Repair any existing HarborNPCs with missing/pink materials first
        BlackwaterNpcFactory.RepairBrokenSceneNpcs();

        // Remove legacy generic fishmonger placeholder if it is not one of the distinct HarborNPC prefabs
        GameObject legacyFishmonger = GameObject.Find("Fishmonger_NPC_Placeholder");
        if (legacyFishmonger != null && legacyFishmonger.GetComponent<HarborNPC>() == null)
        {
            SafeDestroyGameObject(legacyFishmonger);
        }

        // Remove any stray/unpacked duplicate NPC objects in the scene that lack a HarborNPC component
        // (e.g., old unpacked Barnaby stall copies left near the pier)
        string[] knownNpcPrefixes =
        {
            BlackwaterNpcFactory.BarnabyPrefabName,
            BlackwaterNpcFactory.RustyPetePrefabName,
            BlackwaterNpcFactory.SisterMaraPrefabName,
            BlackwaterNpcFactory.BoyOnPierPrefabName,
            BlackwaterNpcFactory.ForemanVancePrefabName
        };
        foreach (Transform tf in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (tf == null) continue;
            string n = tf.name;
            bool matchesNpcName = false;
            for (int i = 0; i < knownNpcPrefixes.Length; i++)
            {
                if (n == knownNpcPrefixes[i] || n.StartsWith(knownNpcPrefixes[i] + " ("))
                {
                    matchesNpcName = true;
                    break;
                }
            }
            if (matchesNpcName && tf.GetComponent<HarborNPC>() == null)
            {
                SafeDestroyGameObject(tf.gameObject);
            }
        }

        // Also sweep any orphaned outdoor stall pieces (ShopCounter/AwningRoof) left loose in the scene
        foreach (Transform tf in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (tf == null) continue;
            if (tf.name == "ShopCounter" || tf.name == "AwningRoof" || tf.name == "AwningPost_L" || tf.name == "AwningPost_R" || tf.name == "GunWorkbench" || tf.name == "RustedTackleBox" || tf.name == "SanityPillJar")
            {
                if (tf.GetComponentInParent<HarborNPC>() != null || tf.parent == null || tf.parent.name.StartsWith("NPC_"))
                {
#if UNITY_EDITOR
                    if (!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabInstance(tf.gameObject))
                    {
                        tf.gameObject.SetActive(false);
                        UnityEditor.EditorUtility.SetDirty(tf.gameObject);
                        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(tf.gameObject);
                        continue;
                    }
#endif
                    SafeDestroyGameObject(tf.gameObject);
                }
            }
        }

        HarborNPC[] existingNpcs = Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        bool hasBarnaby = false;
        bool hasPete = false;
        bool hasMara = false;
        bool hasBoy = false;
        bool hasVance = false;

        BlackwaterTownBuilder.GetLiveBarnabyNpcPose(out Vector3 liveBarnabyPos, out Quaternion liveBarnabyRot);
        BlackwaterTownBuilder.GetLiveRustyPeteNpcPose(out Vector3 livePetePos, out Quaternion livePeteRot);
        BlackwaterTownBuilder.GetLiveSisterMaraNpcPose(out Vector3 liveMaraPos, out Quaternion liveMaraRot);

        foreach (HarborNPC npc in existingNpcs)
        {
            if (npc == null) continue;
            switch (npc.role)
            {
                case HarborNPC.NPCRole.Barnaby_Shopkeeper:
                    if (hasBarnaby)
                    {
                        SafeDestroyGameObject(npc.gameObject);
                        break;
                    }
                    hasBarnaby = true;
                    npc.transform.SetPositionAndRotation(liveBarnabyPos, liveBarnabyRot);
                    BlackwaterNpcFactory.AdaptNpcForInteriorStore(npc);
                    MarkNpcTransformDirty(npc.transform);
                    break;
                case HarborNPC.NPCRole.RustyPete_Gunsmith:
                    if (hasPete)
                    {
                        SafeDestroyGameObject(npc.gameObject);
                        break;
                    }
                    hasPete = true;
                    npc.transform.SetPositionAndRotation(livePetePos, livePeteRot);
                    BlackwaterNpcFactory.AdaptNpcForInteriorStore(npc);
                    MarkNpcTransformDirty(npc.transform);
                    break;
                case HarborNPC.NPCRole.SisterMara_Lighthouse:
                    if (hasMara)
                    {
                        SafeDestroyGameObject(npc.gameObject);
                        break;
                    }
                    hasMara = true;
                    npc.transform.SetPositionAndRotation(liveMaraPos, liveMaraRot);
                    BlackwaterNpcFactory.EnsureNpcModelScaleAndOrientation(npc.transform, npc.role);
                    MarkNpcTransformDirty(npc.transform);
                    break;
                case HarborNPC.NPCRole.BoyOnPier:
                    if (hasBoy)
                    {
                        SafeDestroyGameObject(npc.gameObject);
                        break;
                    }
                    hasBoy = true;
                    npc.transform.SetPositionAndRotation(HarborPathwayBuilder.BoyOnPierPos, Quaternion.Euler(0f, 20f, 0f));
                    MarkNpcTransformDirty(npc.transform);
                    break;
                case HarborNPC.NPCRole.ForemanVance_QuestGiver:
                    if (hasVance)
                    {
                        SafeDestroyGameObject(npc.gameObject);
                        break;
                    }
                    hasVance = true;
                    break;
            }
        }

        if (!hasBarnaby)
        {
            GameObject spawned = BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.Barnaby_Shopkeeper, liveBarnabyPos, liveBarnabyRot);
            if (spawned != null) BlackwaterNpcFactory.AdaptNpcForInteriorStore(spawned.GetComponent<HarborNPC>());
        }
        if (!hasPete)
        {
            GameObject spawned = BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.RustyPete_Gunsmith, livePetePos, livePeteRot);
            if (spawned != null) BlackwaterNpcFactory.AdaptNpcForInteriorStore(spawned.GetComponent<HarborNPC>());
        }
        if (!hasMara)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.SisterMara_Lighthouse, liveMaraPos, liveMaraRot);
        }
        if (!hasBoy)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.BoyOnPier, HarborPathwayBuilder.BoyOnPierPos, Quaternion.Euler(0f, 20f, 0f));
        }
        if (!hasVance)
        {
            BlackwaterNpcFactory.SpawnNpc(HarborNPC.NPCRole.ForemanVance_QuestGiver, HarborPathwayBuilder.ForemanVancePos, Quaternion.Euler(0f, 160f, 0f));
        }
    }

    private static void MarkNpcTransformDirty(Transform tf)
    {
        if (tf == null) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(tf);
            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(tf))
            {
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(tf);
            }
        }
#endif
    }

    public static void EnsurePortFishBox()
    {
        FishBoxChest existing = Object.FindAnyObjectByType<FishBoxChest>();
        if (existing != null)
        {
            FishBoxChest.BuildCoolerVisuals(existing.transform);
            return;
        }

        GameObject root = new GameObject("FishBox_PortChest");
        root.transform.SetPositionAndRotation(new Vector3(2.8f, 0f, 6.2f), Quaternion.Euler(0f, -15f, 0f));

        // Insulated marine fishing cooler beside the port entrance
        FishBoxChest.BuildCoolerVisuals(root.transform);

        BoxCollider trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, 0.55f, 0f);
        trigger.size = new Vector3(3.0f, 2.0f, 3.0f);
        root.AddComponent<FishBoxChest>();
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
        if (oldCanvas != null) SafeDestroyGameObject(oldCanvas);

        GameObject canvasObj = new GameObject("Deadweight_MenuLobby_Canvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50; // Always on top of HUD & Hotbar so clicks hit buttons cleanly
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObj.AddComponent<GraphicRaycaster>();

        menuMgr.menuCanvasRoot = canvasObj;
        GameObject versionTag = new GameObject("MenuTheme_V5");
        versionTag.transform.SetParent(canvasObj.transform, false);

        // 1. MAIN MENU PANEL
        GameObject mainPanel = CreatePanel(canvasObj.transform, "MainMenuPanel", new Vector2(0.05f, 0.08f), new Vector2(0.41f, 0.92f), new Color(0.03f, 0.04f, 0.06f, 0.90f));
        menuMgr.mainMenuPanel = mainPanel;

        CreateLabel(mainPanel.transform, "TitleText", "DEADWEIGHT", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), 56, TextAlignmentOptions.Center, 600f, new Color(0.95f, 0.91f, 0.89f));
        CreateLabel(mainPanel.transform, "SubtitleText", "<i>Every cast pulls the truth closer to the surface.</i>", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -148f), 20, TextAlignmentOptions.Center, 560f, new Color(0.82f, 0.38f, 0.38f));

        menuMgr.enterLobbyButton = CreateButton(mainPanel.transform, "EnterLobbyBtn", "PLAY — ENTER LOBBY", new Vector2(0.5f, 0.58f), new Vector2(460f, 64f), new Color(0.58f, 0.15f, 0.18f, 1f), 24);
        menuMgr.menuAchievementsButton = CreateButton(mainPanel.transform, "MenuAchievementsBtn", "ACHIEVEMENTS", new Vector2(0.5f, 0.45f), new Vector2(460f, 56f), new Color(0.32f, 0.25f, 0.14f, 1f), 21);
        menuMgr.menuSettingsButton = CreateButton(mainPanel.transform, "MenuSettingsBtn", "SETTINGS & CONTROLS", new Vector2(0.5f, 0.33f), new Vector2(460f, 56f), new Color(0.18f, 0.24f, 0.32f, 1f), 21);
        menuMgr.menuQuitButton = CreateButton(mainPanel.transform, "MenuQuitBtn", "QUIT GAME", new Vector2(0.5f, 0.21f), new Vector2(460f, 56f), new Color(0.16f, 0.16f, 0.20f, 1f), 21);

        CreateLabel(mainPanel.transform, "FooterHint", "Click a button or press [Enter] to continue", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 42f), 17, TextAlignmentOptions.Center, 540f, new Color(0.60f, 0.64f, 0.68f));

        // 2. PRE-GAME LOBBY PANEL
        GameObject lobbyPanel = CreatePanel(canvasObj.transform, "LobbyPanel", new Vector2(0.43f, 0.06f), new Vector2(0.95f, 0.94f), new Color(0.03f, 0.04f, 0.06f, 0.92f));
        menuMgr.lobbyPanel = lobbyPanel;

        CreateLabel(lobbyPanel.transform, "LobbyHeader", "CABIN PREP LOBBY", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -48f), 38, TextAlignmentOptions.Center, 880f, new Color(0.95f, 0.93f, 0.89f));
        CreateLabel(lobbyPanel.transform, "LobbyBrief", "Choose your difficulty before heading out to Blackwater Harbor.\nEarn cash to buy gear, pills, perks, and upgrades from Barnaby, Rusty Pete, and Sister Mara.", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -106f), 19, TextAlignmentOptions.Center, 860f, new Color(0.76f, 0.80f, 0.84f), 64f);

        menuMgr.previewRodButton = null;
        menuMgr.previewRifleButton = null;
        menuMgr.loadoutInfoText = null;
        menuMgr.perkCycleButton = null;
        menuMgr.perkLabelText = null;
        menuMgr.difficultyCycleButton = null;
        menuMgr.difficultyLabelText = null;

        TextMeshProUGUI diffHeader = CreateLabel(lobbyPanel.transform, "DifficultyHeader", "SELECT DIFFICULTY", new Vector2(0.5f, 0.80f), new Vector2(0.5f, 0.80f), Vector2.zero, 20, TextAlignmentOptions.Center, 840f, new Color(0.86f, 0.82f, 0.72f), 30f);
        diffHeader.fontStyle = FontStyles.Bold;

        menuMgr.storyDifficultyButton = CreateDifficultyOptionButton(
            lobbyPanel.transform,
            "DifficultyStoryBtn",
            new Vector2(0.5f, 0.67f),
            new Vector2(840f, 96f),
            new Color(0.12f, 0.24f, 0.20f, 0.96f));

        menuMgr.standardDifficultyButton = CreateDifficultyOptionButton(
            lobbyPanel.transform,
            "DifficultyStandardBtn",
            new Vector2(0.5f, 0.51f),
            new Vector2(840f, 96f),
            new Color(0.14f, 0.20f, 0.30f, 0.96f));

        menuMgr.nightmareDifficultyButton = CreateDifficultyOptionButton(
            lobbyPanel.transform,
            "DifficultyNightmareBtn",
            new Vector2(0.5f, 0.35f),
            new Vector2(840f, 96f),
            new Color(0.28f, 0.12f, 0.14f, 0.96f));

        menuMgr.backToMenuButton = CreateButton(lobbyPanel.transform, "BackToMenuBtn", "< BACK", new Vector2(0.22f, 0.13f), new Vector2(220f, 64f), new Color(0.20f, 0.20f, 0.24f, 1f), 20);

        menuMgr.startRunButton = CreateButton(lobbyPanel.transform, "StartRunBtn", "START DAY 1 >", new Vector2(0.74f, 0.13f), new Vector2(320f, 64f), new Color(0.62f, 0.16f, 0.18f, 1f), 23);

        // 3. SETTINGS PANEL
        GameObject settingsPanel = CreatePanel(canvasObj.transform, "SettingsPanel", new Vector2(0.20f, 0.11f), new Vector2(0.80f, 0.89f), new Color(0.03f, 0.04f, 0.06f, 0.96f));
        menuMgr.settingsPanel = settingsPanel;

        CreateLabel(settingsPanel.transform, "SettingsHeader", "SETTINGS & CONTROLS", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -50f), 36, TextAlignmentOptions.Center, 800f, Color.white);

        CreateLabel(settingsPanel.transform, "VolLabel", "MASTER VOLUME", new Vector2(0.22f, 0.82f), new Vector2(0.22f, 0.82f), Vector2.zero, 19, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.volumeSlider = CreateSlider(settingsPanel.transform, "VolumeSlider", new Vector2(0.58f, 0.82f), new Vector2(420f, 22f), 0f, 1f, 0.85f);
        menuMgr.volumeValueText = CreateLabel(settingsPanel.transform, "VolumeValue", "85%", new Vector2(0.89f, 0.82f), new Vector2(0.89f, 0.82f), Vector2.zero, 19, TextAlignmentOptions.Right, 110f, Color.white);

        CreateLabel(settingsPanel.transform, "MusicVolLabel", "MUSIC VOLUME", new Vector2(0.22f, 0.75f), new Vector2(0.22f, 0.75f), Vector2.zero, 19, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.musicVolumeSlider = CreateSlider(settingsPanel.transform, "MusicVolumeSlider", new Vector2(0.58f, 0.75f), new Vector2(420f, 22f), 0f, 1f, 0.65f);
        menuMgr.musicVolumeValueText = CreateLabel(settingsPanel.transform, "MusicVolumeValue", "65%", new Vector2(0.89f, 0.75f), new Vector2(0.89f, 0.75f), Vector2.zero, 19, TextAlignmentOptions.Right, 110f, Color.white);

        CreateLabel(settingsPanel.transform, "SfxVolLabel", "SFX VOLUME", new Vector2(0.22f, 0.68f), new Vector2(0.22f, 0.68f), Vector2.zero, 19, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.sfxVolumeSlider = CreateSlider(settingsPanel.transform, "SfxVolumeSlider", new Vector2(0.58f, 0.68f), new Vector2(420f, 22f), 0f, 1f, 0.85f);
        menuMgr.sfxVolumeValueText = CreateLabel(settingsPanel.transform, "SfxVolumeValue", "85%", new Vector2(0.89f, 0.68f), new Vector2(0.89f, 0.68f), Vector2.zero, 19, TextAlignmentOptions.Right, 110f, Color.white);

        CreateLabel(settingsPanel.transform, "UiVolLabel", "UI VOLUME", new Vector2(0.22f, 0.61f), new Vector2(0.22f, 0.61f), Vector2.zero, 19, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.uiVolumeSlider = CreateSlider(settingsPanel.transform, "UiVolumeSlider", new Vector2(0.58f, 0.61f), new Vector2(420f, 22f), 0f, 1f, 0.78f);
        menuMgr.uiVolumeValueText = CreateLabel(settingsPanel.transform, "UiVolumeValue", "78%", new Vector2(0.89f, 0.61f), new Vector2(0.89f, 0.61f), Vector2.zero, 19, TextAlignmentOptions.Right, 110f, Color.white);

        CreateLabel(settingsPanel.transform, "SensLabel", "CAMERA SENSITIVITY", new Vector2(0.22f, 0.54f), new Vector2(0.22f, 0.54f), Vector2.zero, 19, TextAlignmentOptions.Left, 300f, Color.white);
        menuMgr.sensitivitySlider = CreateSlider(settingsPanel.transform, "SensitivitySlider", new Vector2(0.58f, 0.54f), new Vector2(420f, 22f), 1f, 15f, 6f);
        menuMgr.sensitivityValueText = CreateLabel(settingsPanel.transform, "SensValue", "6.0", new Vector2(0.89f, 0.54f), new Vector2(0.89f, 0.54f), Vector2.zero, 19, TextAlignmentOptions.Right, 110f, Color.white);

        menuMgr.fullscreenToggleButton = CreateButton(settingsPanel.transform, "FullscreenBtn", "FULLSCREEN: ON", new Vector2(0.5f, 0.45f), new Vector2(420f, 44f), new Color(0.18f, 0.25f, 0.34f, 1f), 19);
        menuMgr.fullscreenValueText = menuMgr.fullscreenToggleButton.GetComponentInChildren<TextMeshProUGUI>();

        string controlsRef =
            "<b>CONTROLS REFERENCE</b>\n" +
            "Move / Steer Boat: [W A S D]   |   Sprint (Stamina): [Left Shift]   |   Jump: [Space]\n" +
            "Interact (NPCs / Doors / Fish Cooler / Boat / Bed): [E]   |   Pick Up: [F]   |   Boat Deck Walk: [C]   |   Blessing: [B]\n" +
            "Hotbar: [1-4] or Scroll   |   Drop: [G]   |   Fish Cooler Bag: [I / Tab]   |   Sanity Pill: [H]   |   HP Pill: [J]\n" +
            "Fishing: Hold [LMB] Cast & Reel   [RMB] Cancel   |   Rifle: [RMB] Aim   [LMB] Fire   [R] Reload\n" +
            "Return to Harbor: [V]   |   Achievements: [K]   |   Pause: [Esc / P]";
        CreateLabel(settingsPanel.transform, "ControlsReference", controlsRef, new Vector2(0.5f, 0.26f), new Vector2(0.5f, 0.26f), Vector2.zero, 16, TextAlignmentOptions.Center, 960f, new Color(0.84f, 0.88f, 0.92f), 150f);

        menuMgr.closeSettingsButton = CreateButton(settingsPanel.transform, "CloseSettingsBtn", "DONE / BACK", new Vector2(0.5f, 0.09f), new Vector2(280f, 52f), new Color(0.55f, 0.15f, 0.18f, 1f), 21);

        lobbyPanel.SetActive(false);
        settingsPanel.SetActive(false);
    }

    private static Button CreateDifficultyOptionButton(Transform parent, string name, Vector2 anchorCenter, Vector2 size, Color baseColor)
    {
        // Use the exact same PSX Horror UI 9-sliced button & hover FX design as all other menu buttons
        Button btn = CreateButton(parent, name, "", anchorCenter, size, baseColor, 19);

        TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
        if (lbl != null)
        {
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.textWrappingMode = TextWrappingModes.Normal;
            RectTransform lblRt = lbl.rectTransform;
            lblRt.anchorMin = Vector2.zero;
            lblRt.anchorMax = Vector2.one;
            lblRt.pivot = new Vector2(0.5f, 0.5f);
            lblRt.offsetMin = new Vector2(26f, 10f);
            lblRt.offsetMax = new Vector2(-26f, -10f);
        }

        return btn;
    }

    public static void SafeDestroyGameObject(GameObject obj)
    {
        if (obj == null) return;
#if UNITY_EDITOR
        bool clearedSelection = false;
        Object[] currentSelection = UnityEditor.Selection.objects;
        if (currentSelection != null && currentSelection.Length > 0)
        {
            foreach (Object sel in currentSelection)
            {
                GameObject selGo = sel as GameObject ?? (sel as Component)?.gameObject;
                if (selGo != null && (selGo == obj || selGo.transform.IsChildOf(obj.transform)))
                {
                    clearedSelection = true;
                    break;
                }
            }
        }
        if (clearedSelection)
        {
            UnityEditor.Selection.objects = System.Array.Empty<Object>();
            UnityEditor.Selection.activeObject = null;
            UnityEditor.ActiveEditorTracker.sharedTracker.ForceRebuild();
        }
#endif
        if (Application.isPlaying)
        {
            obj.SetActive(false);
            obj.name = obj.name + "_PendingDestroy";
            Object.Destroy(obj);
        }
        else
        {
            Object.DestroyImmediate(obj);
        }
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
        if (tmp.font == null && TMP_Settings.defaultFontAsset != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
        }
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color ?? Color.white;
        if (tmp.fontSharedMaterial != null)
        {
            tmp.outlineWidth = 0.16f;
            tmp.outlineColor = new Color32(8, 10, 14, 210);
        }
        tmp.raycastTarget = false; // Never block button/slider pointer raycasts
        return tmp;
    }
}
