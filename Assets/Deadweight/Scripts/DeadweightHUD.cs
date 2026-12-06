using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeadweightHUD : MonoBehaviour
{
    public static DeadweightHUD Instance { get; private set; }

    [Header("Status Bars")]
    public TextMeshProUGUI dayText;
    public Slider healthSlider;
    public Image healthFillImage;
    public Image healthEcgImage;
    public TextMeshProUGUI healthText;
    public Slider staminaSlider;
    public Image staminaFillImage;
    public TextMeshProUGUI staminaText;
    public Slider insanitySlider;
    public TextMeshProUGUI insanityText;
    public TextMeshProUGUI sanityPillsText;
    public TextMeshProUGUI hpPillsText;
    public GameObject controlsQuickStripRoot;

    [Header("Prompts & Objectives")]
    public TextMeshProUGUI objectiveText;
    public GameObject promptRoot;
    public TextMeshProUGUI promptText;
    public GameObject pickupPromptRoot;
    public TextMeshProUGUI pickupPromptText;
    public GameObject activeItemRoot;
    public TextMeshProUGUI activeItemText;
    public GameObject notificationRoot;
    public TextMeshProUGUI notificationText;

    [Header("Fishing & Combat")]
    public GameObject fishingProgressRoot;
    public Slider fishingProgressSlider;
    public TextMeshProUGUI fishingProgressLabel;
    public GameObject ammoPanelRoot;
    public TextMeshProUGUI ammoText;
    public TextMeshProUGUI bagSummaryText;
    public GameObject hitmarkerObj;
    public Image vignetteOverlay;

    [Header("Boss HUD")]
    public GameObject bossHealthRoot;
    public Slider bossHealthSlider;
    public TextMeshProUGUI bossNameText;

    [Header("Cutscene Dialogue UI")]
    public GameObject dialogueRoot;
    public TextMeshProUGUI dialogueSpeakerText;
    public TextMeshProUGUI dialogueBodyText;
    public TextMeshProUGUI dialogueProgressText;
    public Button dialogueContinueButton;

    [Header("End / Pause Screens")]
    public GameObject endScreenRoot;
    public TextMeshProUGUI endTitleText;
    public TextMeshProUGUI endBodyText;
    public Button restartButton;
    public Button checkpointButton;

    [Header("Day Banner & Sleep Transition")]
    public GameObject dayBannerRoot;
    public TextMeshProUGUI dayBannerText;
    public GameObject sleepOverlayRoot;
    public CanvasGroup sleepOverlayGroup;
    public TextMeshProUGUI sleepOverlayText;

    private Coroutine notificationCoroutine;
    private Coroutine hitmarkerCoroutine;
    private Coroutine dayBannerCoroutine;
    private Coroutine endScreenRevealCoroutine;
    private Color notificationDefaultColor = new Color(0.56f, 0.62f, 0.68f, 0.94f);
    private bool cachedNotificationDefaultColor;
    private float targetVignetteAlpha;
    private float damageFlashAlpha;
    private float jumpscareFlashAlpha;
    private Color baseVignetteColor = new Color(0.45f, 0f, 0f, 0f);
    private bool tutorialElementsVisible = true;

    void Awake()
    {
        if (Instance != null && Instance != this && !Instance.gameObject.name.EndsWith("_PendingDestroy"))
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (promptRoot != null) promptRoot.SetActive(false);
        if (pickupPromptRoot != null) pickupPromptRoot.SetActive(false);
        if (controlsQuickStripRoot != null) controlsQuickStripRoot.SetActive(false);
        if (notificationRoot != null) notificationRoot.SetActive(false);
        if (fishingProgressRoot != null) fishingProgressRoot.SetActive(false);
        if (ammoPanelRoot != null) ammoPanelRoot.SetActive(false);
        if (hitmarkerObj != null) hitmarkerObj.SetActive(false);
        if (bossHealthRoot != null) bossHealthRoot.SetActive(false);
        if (dialogueRoot != null) dialogueRoot.SetActive(false);
        if (endScreenRoot != null) endScreenRoot.SetActive(false);
        if (dayBannerRoot != null) dayBannerRoot.SetActive(false);
        if (sleepOverlayRoot != null) sleepOverlayRoot.SetActive(false);

        ConfigureBottomLeftPromptAnchors();

        if (dialogueContinueButton != null)
        {
            if (dialogueContinueButton.GetComponent<UIButtonHoverFX>() == null)
            {
                UIButtonHoverFX fx = dialogueContinueButton.gameObject.AddComponent<UIButtonHoverFX>();
                Image img = dialogueContinueButton.GetComponent<Image>();
                if (img != null) fx.baseColor = img.color;
            }
            dialogueContinueButton.onClick.RemoveAllListeners();
            dialogueContinueButton.onClick.AddListener(() => CutsceneDialogueManager.Instance?.AdvanceLine());
        }

        if (restartButton != null)
        {
            if (restartButton.GetComponent<UIButtonHoverFX>() == null)
            {
                UIButtonHoverFX fx = restartButton.gameObject.AddComponent<UIButtonHoverFX>();
                Image img = restartButton.GetComponent<Image>();
                if (img != null) fx.baseColor = img.color;
            }
            restartButton.onClick.RemoveAllListeners();
            restartButton.onClick.AddListener(() => GameFlowManager.Instance?.RestartCurrentScene());
        }

        if (checkpointButton != null)
        {
            if (checkpointButton.GetComponent<UIButtonHoverFX>() == null)
            {
                UIButtonHoverFX fx = checkpointButton.gameObject.AddComponent<UIButtonHoverFX>();
                Image img = checkpointButton.GetComponent<Image>();
                if (img != null) fx.baseColor = img.color;
            }
            checkpointButton.onClick.RemoveAllListeners();
            checkpointButton.onClick.AddListener(() => GameFlowManager.Instance?.LoadDay3Checkpoint());
        }

        if (vignetteOverlay != null)
        {
            baseVignetteColor = vignetteOverlay.color;
            baseVignetteColor.a = 0f;
        }
        RefreshObjectiveBoxSize();
        RefreshBagBoxSize();
    }

    void Update()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            if (promptRoot != null && promptRoot.activeSelf) promptRoot.SetActive(false);
            if (pickupPromptRoot != null && pickupPromptRoot.activeSelf) pickupPromptRoot.SetActive(false);
        }

        // Keep bottom NotificationBanner cleanly above FishingIndicatorUI & CutsceneDialoguePanel so they NEVER overlap!
        if (notificationRoot != null && notificationRoot.activeSelf)
        {
            UpdateNotificationVerticalPosition();
        }

        if (vignetteOverlay != null)
        {
            damageFlashAlpha = Mathf.MoveTowards(damageFlashAlpha, 0f, Time.unscaledDeltaTime * 2.2f);
            jumpscareFlashAlpha = Mathf.MoveTowards(jumpscareFlashAlpha, 0f, Time.unscaledDeltaTime * 1.9f);
            float alpha = Mathf.Clamp01(Mathf.Max(targetVignetteAlpha, Mathf.Max(damageFlashAlpha, jumpscareFlashAlpha)));
            Color tint = jumpscareFlashAlpha > damageFlashAlpha + 0.02f
                ? new Color(0.06f, 0.08f, 0.14f, alpha)
                : new Color(baseVignetteColor.r, baseVignetteColor.g, baseVignetteColor.b, alpha);
            vignetteOverlay.color = tint;
        }
    }

    public void UpdateDay(int day)
    {
        if (dayText != null)
        {
            dayText.text = $"DAY {day}";
        }
    }

    public void UpdateHealth(float current, float max)
    {
        if (healthSlider != null)
        {
            healthSlider.maxValue = Mathf.Max(1f, max);
            healthSlider.value = current;
        }
        if (healthFillImage != null)
        {
            float pct = max > 0f ? current / max : 1f;
            Sprite statusSprite = pct <= 0.30f ? BlackwaterUITheme.BarCritical
                                : pct <= 0.65f ? BlackwaterUITheme.BarHurt
                                : BlackwaterUITheme.BarSteady;
            if (statusSprite != null) healthFillImage.sprite = statusSprite;
        }
        if (healthEcgImage != null)
        {
            float pct = max > 0f ? current / max : 1f;
            Sprite ecgSprite = pct <= 0.30f ? BlackwaterUITheme.EcgCritical
                             : pct <= 0.65f ? BlackwaterUITheme.EcgHurt
                             : BlackwaterUITheme.EcgSteady;
            if (ecgSprite != null)
            {
                healthEcgImage.sprite = ecgSprite;
                healthEcgImage.enabled = true;
            }
        }
        if (healthText != null)
        {
            healthText.text = $"HP  {Mathf.CeilToInt(current)}/{Mathf.CeilToInt(max)}";
        }
    }

    public void UpdateStamina(float current, float max, bool exhausted = false)
    {
        float safeMax = Mathf.Max(1f, max);
        float clamped = Mathf.Clamp(current, 0f, safeMax);
        if (staminaSlider != null)
        {
            staminaSlider.maxValue = safeMax;
            staminaSlider.value = clamped;
        }
        if (staminaFillImage != null)
        {
            float pct = clamped / safeMax;
            staminaFillImage.color = exhausted
                ? new Color(0.88f, 0.30f, 0.24f, 1f)
                : (pct <= 0.28f
                    ? new Color(0.95f, 0.68f, 0.24f, 1f)
                    : new Color(0.32f, 0.78f, 0.88f, 1f));
        }
        if (staminaText != null)
        {
            staminaText.text = exhausted
                ? $"STAMINA {Mathf.RoundToInt(clamped)}%"
                : $"STAMINA {Mathf.RoundToInt(clamped)}%";
            staminaText.color = exhausted
                ? new Color(1.0f, 0.56f, 0.50f, 1f)
                : new Color(0.76f, 0.94f, 0.98f, 1f);
        }
    }

    public void UpdateSanityPills(int pillCount)
    {
        if (sanityPillsText != null)
        {
            sanityPillsText.text = $"PILLS: {pillCount} [H]";
        }
    }

    public void UpdateHpPills(int pillCount)
    {
        if (hpPillsText != null)
        {
            hpPillsText.text = $"HP PILLS: {pillCount} [J]";
        }
    }

    public void SetPillsVisible(bool visible)
    {
        if (sanityPillsText != null)
        {
            sanityPillsText.gameObject.SetActive(visible);
            Transform parent = sanityPillsText.transform.parent;
            if (parent != null)
            {
                Transform badge = parent.Find("SanityPillsBadge");
                if (badge != null) badge.gameObject.SetActive(visible);
            }
        }
        if (hpPillsText != null)
        {
            hpPillsText.gameObject.SetActive(visible);
            Transform parent = hpPillsText.transform.parent;
            if (parent != null)
            {
                Transform badge = parent.Find("HpPillsBadge");
                if (badge != null) badge.gameObject.SetActive(visible);
            }
        }
    }

    public void RefreshControlsQuickStrip()
    {
        if (controlsQuickStripRoot == null) return;
        TextMeshProUGUI lbl = controlsQuickStripRoot.GetComponentInChildren<TextMeshProUGUI>(true);
        if (lbl == null) return;

        bool pillsUnlocked = BlackwaterLoopManager.Instance != null && BlackwaterLoopManager.Instance.pillsUnlocked;
        lbl.text = pillsUnlocked
            ? "[1-4] Slots  [I] Fish Cooler  [X] Drop Cooler  [H] Sanity Pill  [J] HP Pill  [Esc] Pause"
            : "[1-4] Slots  [I] Fish Cooler  [X] Drop Cooler  [Esc] Pause";
    }

    public void SetTutorialElementsVisible(bool visible)
    {
        tutorialElementsVisible = visible;
        // Keep the permanent bottom-left quick strip hidden so the screen stays uncluttered;
        // contextual keybind guides now pop up cleanly in the bottom-left only when interacted.
        if (controlsQuickStripRoot != null)
        {
            controlsQuickStripRoot.SetActive(false);
        }
    }

    public void SetSanityVisible(bool visible)
    {
        if (insanitySlider != null) insanitySlider.gameObject.SetActive(visible);
        if (insanityText != null) insanityText.gameObject.SetActive(visible);
    }

    public void SetInsanityVisible(bool visible) => SetSanityVisible(visible);

    public void UpdateSanity(float currentSanity, float maxSanity, float vignetteLoss01 = -1f)
    {
        float safeMax = Mathf.Max(1f, maxSanity);
        float clamped = Mathf.Clamp(currentSanity, 0f, safeMax);
        if (insanitySlider != null)
        {
            insanitySlider.maxValue = safeMax;
            insanitySlider.value = clamped;
        }
        if (insanityText != null)
        {
            insanityText.text = $"SANITY {Mathf.RoundToInt(clamped)}%";
        }
        float loss = vignetteLoss01 >= 0f ? Mathf.Clamp01(vignetteLoss01) : 1f - (clamped / safeMax);
        targetVignetteAlpha = loss * 0.35f;
    }

    public void UpdateInsanity(float currentLoss, float max)
    {
        float safeMax = Mathf.Max(1f, max);
        UpdateSanity(safeMax - currentLoss, safeMax, currentLoss / safeMax);
    }

    public void TriggerDamageFlash()
    {
        damageFlashAlpha = 0.65f;
    }

    /// <summary>Harmless eerie vignette flash used by Day 2 jumpscare apparitions (zero HP damage).</summary>
    public void TriggerJumpscareFlash(float intensity = 0.78f)
    {
        jumpscareFlashAlpha = Mathf.Max(jumpscareFlashAlpha, Mathf.Clamp01(intensity));
    }

    public void SetObjective(string text)
    {
        if (objectiveText != null)
        {
            objectiveText.text = text;
            RefreshObjectiveBoxSize();
        }
    }

    public void ShowPrompt(string message)
    {
        bool wasActive = promptRoot != null && promptRoot.activeSelf;
        if (promptRoot != null) promptRoot.SetActive(true);
        if (promptText != null)
        {
            bool changed = promptText.text != message;
            promptText.text = message;
            if (!wasActive || changed)
            {
                ConfigureBottomLeftPromptAnchors();
                FitBoxToText(promptRoot != null ? promptRoot.GetComponent<RectTransform>() : null, promptText, 280f, 680f, 40f, 44f, 18f);
                RefreshBottomLeftPromptStack();
            }
        }
    }

    public void HidePrompt()
    {
        if (promptRoot != null) promptRoot.SetActive(false);
        RefreshBottomLeftPromptStack();
    }

    public void ShowPickupPrompt(string message)
    {
        if (pickupPromptRoot != null) pickupPromptRoot.SetActive(true);
        if (pickupPromptText != null)
        {
            pickupPromptText.text = message;
            ConfigureBottomLeftPromptAnchors();
            FitBoxToText(pickupPromptRoot != null ? pickupPromptRoot.GetComponent<RectTransform>() : null, pickupPromptText, 240f, 540f, 38f, 40f, 16f);
            RefreshBottomLeftPromptStack();
        }
    }

    public void HidePickupPrompt()
    {
        if (pickupPromptRoot != null) pickupPromptRoot.SetActive(false);
        RefreshBottomLeftPromptStack();
    }

    public void UpdateActiveItemBanner(ItemData item)
    {
        if (activeItemRoot == null || activeItemText == null) return;
        if (item == null)
        {
            activeItemRoot.SetActive(false);
            return;
        }

        string actionHint = item.itemType == ItemType.FishingRod
            ? "[LMB] Cast/Reel  |  [G] Drop"
            : item.itemType == ItemType.Rifle
                ? "[RMB] Aim (ADS)  |  [LMB] Fire  |  [R] Reload  |  [G] Drop"
                : item.itemType == ItemType.FishCooler
                    ? "[X] / [G] Drop Cooler  |  [I] View Fish"
                    : "[G] Drop";

        activeItemRoot.SetActive(true);
        if (tutorialElementsVisible)
        {
            activeItemText.text = $"{item.itemName.ToUpperInvariant()}   <color=#9BB0BC>{actionHint}</color>";
        }
        else
        {
            activeItemText.text = item.itemName.ToUpperInvariant();
        }
        FitBoxToText(activeItemRoot.GetComponent<RectTransform>(), activeItemText, 280f, 760f, 30f, 40f, 12f);
    }

    public void ShowNotification(string message, float duration = 3f)
    {
        if (notificationRoot == null || notificationText == null) return;
        if (notificationCoroutine != null) StopCoroutine(notificationCoroutine);
        notificationCoroutine = StartCoroutine(NotificationRoutine(message, duration, isError: false));
    }

    /// <summary>
    /// Displays an unmistakable crimson action error indicator when a player attempts a blocked action
    /// (e.g. sleeping before talking to Foreman Vance, monsters nearby, fishing before shift start, selling without Fish Cooler).
    /// </summary>
    public void ShowActionError(string message, float duration = 3.2f)
    {
        if (notificationRoot == null || notificationText == null) return;
        if (notificationCoroutine != null) StopCoroutine(notificationCoroutine);
        damageFlashAlpha = Mathf.Max(damageFlashAlpha, 0.24f);
        string formatted = $"<color=#FF7A7A><b>[!]</b></color>  <color=#FFD8D8>{message}</color>";
        notificationCoroutine = StartCoroutine(NotificationRoutine(formatted, duration, isError: true));
    }

    private IEnumerator NotificationRoutine(string message, float duration, bool isError)
    {
        notificationRoot.SetActive(true);
        Image bg = notificationRoot.GetComponent<Image>();
        if (bg != null)
        {
            if (!cachedNotificationDefaultColor)
            {
                notificationDefaultColor = bg.color;
                cachedNotificationDefaultColor = true;
            }
            bg.color = isError
                ? new Color(0.42f, 0.10f, 0.12f, 0.97f)
                : notificationDefaultColor;
        }
        notificationText.text = message;
        // Large, easy-to-read bottom dialogue box that shifts cleanly above active fishing/dialogue UI
        FitBoxToText(notificationRoot.GetComponent<RectTransform>(), notificationText, 680f, 1180f, 84f, 64f, 32f);
        UpdateNotificationVerticalPosition();
        yield return new WaitForSecondsRealtime(duration);
        notificationRoot.SetActive(false);
    }

    private void UpdateNotificationVerticalPosition()
    {
        if (notificationRoot == null) return;
        RectTransform notifRt = notificationRoot.GetComponent<RectTransform>();
        if (notifRt == null) return;

        float targetY = 142f;
        if (FishingIndicatorUI.Instance != null && FishingIndicatorUI.Instance.IsVisible)
        {
            targetY = Mathf.Max(targetY, FishingIndicatorUI.Instance.CurrentTopEdgeY + 14f);
        }
        if (dialogueRoot != null && dialogueRoot.activeSelf)
        {
            targetY = Mathf.Max(targetY, 352f);
        }

        if (Mathf.Abs(notifRt.anchoredPosition.y - targetY) > 0.5f)
        {
            notifRt.anchoredPosition = new Vector2(notifRt.anchoredPosition.x, targetY);
        }
    }

    public void SetFishingProgress(float normalized)
    {
        if (fishingProgressRoot != null) fishingProgressRoot.SetActive(true);
        if (fishingProgressSlider != null) fishingProgressSlider.value = Mathf.Clamp01(normalized);
    }

    public void HideFishingProgress()
    {
        if (fishingProgressRoot != null) fishingProgressRoot.SetActive(false);
    }

    public void SetAmmoVisible(bool visible)
    {
        if (ammoPanelRoot != null) ammoPanelRoot.SetActive(visible);
        else if (ammoText != null) ammoText.gameObject.SetActive(visible);
    }

    public void SetAmmoText(string text)
    {
        if (ammoText != null) ammoText.text = text;
    }

    public void UpdateBagSummary(int catchCount, int money)
    {
        if (bagSummaryText != null)
        {
            bagSummaryText.text = $"FISH BOX: {catchCount}   |   <color=#8BE0A2>${money}</color>   <color=#A4B8C4>[I]</color>";
            RefreshBagBoxSize();
        }
    }

    private void RefreshObjectiveBoxSize()
    {
        if (objectiveText == null) return;
        RectTransform objBox = objectiveText.transform.parent as RectTransform;
        if (objBox != null && objBox.name == "ObjectivePanel")
        {
            // Keep maxWidth <= 840 so ObjectivePanel NEVER collides with StatusPanel (left) or BagPanel (right)
            FitBoxToText(objBox, objectiveText, 420f, 840f, 46f, 48f, 20f);
            RefreshTopStackOffsets();
        }
    }

    private void RefreshBagBoxSize()
    {
        if (bagSummaryText == null) return;
        RectTransform bagBox = bagSummaryText.transform.parent as RectTransform;
        if (bagBox != null && bagBox.name == "BagPanel")
        {
            FitBoxToText(bagBox, bagSummaryText, 270f, 440f, 48f, 40f, 16f);
        }
    }

    private void ConfigureBottomLeftPromptAnchors()
    {
        if (promptRoot != null)
        {
            RectTransform rt = promptRoot.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.zero;
                rt.pivot = Vector2.zero;
            }
        }

        if (pickupPromptRoot != null)
        {
            RectTransform rt = pickupPromptRoot.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.zero;
                rt.pivot = Vector2.zero;
            }
        }
    }

    private void RefreshBottomLeftPromptStack()
    {
        float cursorY = 20f;

        if (promptRoot != null)
        {
            RectTransform promptRt = promptRoot.GetComponent<RectTransform>();
            if (promptRt != null)
            {
                promptRt.anchoredPosition = new Vector2(20f, cursorY);
                if (promptRoot.activeSelf)
                {
                    cursorY += promptRt.sizeDelta.y + 8f;
                }
            }
        }

        if (pickupPromptRoot != null)
        {
            RectTransform pickupRt = pickupPromptRoot.GetComponent<RectTransform>();
            if (pickupRt != null)
            {
                pickupRt.anchoredPosition = new Vector2(20f, cursorY);
            }
        }
    }

    private void RefreshTopStackOffsets()
    {
        if (objectiveText == null) return;
        RectTransform objBox = objectiveText.transform.parent as RectTransform;
        if (objBox == null || objBox.name != "ObjectivePanel") return;

        float cursorY = objBox.anchoredPosition.y - objBox.sizeDelta.y - 10f;

        if (bossHealthRoot != null)
        {
            RectTransform bossRt = bossHealthRoot.GetComponent<RectTransform>();
            if (bossRt != null)
            {
                // Leave 34px clearance above bossHealthRoot so bossNameText never overlaps objective panel
                bossRt.anchoredPosition = new Vector2(bossRt.anchoredPosition.x, cursorY - 34f);
            }
        }
    }

    private static void FitBoxToText(
        RectTransform box,
        TextMeshProUGUI label,
        float minWidth,
        float maxWidth,
        float minHeight,
        float padX,
        float padY)
    {
        if (box == null || label == null) return;

        label.textWrappingMode = TextWrappingModes.Normal;
        label.ForceMeshUpdate();
        Vector2 singleLine = label.GetPreferredValues(label.text);
        float targetWidth = Mathf.Clamp(singleLine.x + padX, minWidth, maxWidth);
        float innerWidth = Mathf.Max(60f, targetWidth - padX);

        Vector2 wrapped = label.GetPreferredValues(label.text, innerWidth, 0f);
        float targetHeight = Mathf.Max(minHeight, wrapped.y + padY);

        box.sizeDelta = new Vector2(targetWidth, targetHeight);

        RectTransform labelRt = label.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.pivot = new Vector2(0.5f, 0.5f);
        labelRt.offsetMin = new Vector2(padX * 0.5f, padY * 0.5f);
        labelRt.offsetMax = new Vector2(-padX * 0.5f, -padY * 0.5f);
    }

    public void ShowHitmarker(bool headshot)
    {
        if (hitmarkerObj == null) return;
        if (hitmarkerCoroutine != null) StopCoroutine(hitmarkerCoroutine);
        hitmarkerCoroutine = StartCoroutine(HitmarkerRoutine(headshot));
    }

    private IEnumerator HitmarkerRoutine(bool headshot)
    {
        Image img = hitmarkerObj.GetComponent<Image>();
        if (img != null) img.color = headshot ? Color.red : Color.white;
        hitmarkerObj.SetActive(true);
        yield return new WaitForSeconds(0.12f);
        hitmarkerObj.SetActive(false);
    }

    public void ShowBossBar(string bossName, float current, float max)
    {
        if (bossHealthRoot != null) bossHealthRoot.SetActive(true);
        if (bossNameText != null) bossNameText.text = bossName;
        UpdateBossBar(current, max);
    }

    public void UpdateBossBar(float current, float max)
    {
        if (bossHealthSlider != null)
        {
            bossHealthSlider.maxValue = Mathf.Max(1f, max);
            bossHealthSlider.value = current;
        }
    }

    public void HideBossBar()
    {
        if (bossHealthRoot != null) bossHealthRoot.SetActive(false);
    }

    public void ShowDialogue(string speaker, string body, int index, int total, bool continueReady = true)
    {
        if (dialogueRoot != null) dialogueRoot.SetActive(true);
        if (dialogueSpeakerText != null) dialogueSpeakerText.text = speaker;
        if (dialogueBodyText != null) dialogueBodyText.text = body;
        SetDialogueContinueReady(continueReady, index, total);
    }

    public void SetDialogueContinueReady(bool ready, int index, int total)
    {
        if (dialogueContinueButton != null)
        {
            dialogueContinueButton.interactable = ready;
            dialogueContinueButton.gameObject.SetActive(ready);
        }
        if (dialogueProgressText != null)
        {
            dialogueProgressText.text = ready ? $"{index} / {total}" : "";
        }
    }

    public void HideDialogue()
    {
        if (dialogueRoot != null) dialogueRoot.SetActive(false);
    }

    public void ShowEndScreen(string title, string body, bool showCheckpointButton = false)
    {
        if (endScreenRoot != null) endScreenRoot.SetActive(true);
        if (endTitleText != null) endTitleText.text = title;

        if (endScreenRevealCoroutine != null)
        {
            StopCoroutine(endScreenRevealCoroutine);
            endScreenRevealCoroutine = null;
        }

        if (endBodyText != null && !string.IsNullOrEmpty(body))
        {
            endScreenRevealCoroutine = StartCoroutine(RevealEndScreenTextRoutine(body, showCheckpointButton));
        }
        else
        {
            if (endBodyText != null) endBodyText.text = body ?? "";
            if (restartButton != null)
            {
                restartButton.interactable = true;
                restartButton.gameObject.SetActive(true);
            }
            if (checkpointButton != null)
            {
                checkpointButton.interactable = showCheckpointButton;
                checkpointButton.gameObject.SetActive(showCheckpointButton);
            }
        }
    }

    private IEnumerator RevealEndScreenTextRoutine(string fullBody, bool showCheckpointButton)
    {
        // Hide/disable Continue / Restart / Checkpoint buttons until the ending text block has finished displaying
        if (restartButton != null)
        {
            restartButton.interactable = false;
            restartButton.gameObject.SetActive(false);
        }
        if (checkpointButton != null)
        {
            checkpointButton.interactable = false;
            checkpointButton.gameObject.SetActive(false);
        }

        endBodyText.text = fullBody;
        endBodyText.ForceMeshUpdate();
        int totalVisible = endBodyText.textInfo.characterCount;
        if (totalVisible <= 0) totalVisible = fullBody.Length;

        endBodyText.maxVisibleCharacters = 0;

        // Deliberate, comfortable reading pace (~24 characters per second)
        const float charsPerSecond = 24f;
        float visibleFloat = 0f;
        while (endBodyText.maxVisibleCharacters < totalVisible)
        {
            visibleFloat += Time.unscaledDeltaTime * charsPerSecond;
            endBodyText.maxVisibleCharacters = Mathf.Min(totalVisible, Mathf.FloorToInt(visibleFloat));
            yield return null;
        }
        endBodyText.maxVisibleCharacters = int.MaxValue;

        yield return new WaitForSecondsRealtime(0.45f);

        if (restartButton != null)
        {
            restartButton.gameObject.SetActive(true);
            restartButton.interactable = true;
        }
        if (checkpointButton != null && showCheckpointButton)
        {
            checkpointButton.gameObject.SetActive(true);
            checkpointButton.interactable = true;
        }
        endScreenRevealCoroutine = null;
    }

    public void ShowDayBanner(int day, float holdDuration = 1.6f)
    {
        ShowBannerText($"DAY {day}", holdDuration);
    }

    public void ShowTimeTransitionBanner(string bannerText, float holdDuration = 2.0f)
    {
        ShowBannerText(bannerText, holdDuration);
    }

    private void ShowBannerText(string text, float holdDuration)
    {
        if (dayBannerRoot == null || dayBannerText == null) return;
        if (dayBannerCoroutine != null) StopCoroutine(dayBannerCoroutine);
        dayBannerCoroutine = StartCoroutine(DayBannerRoutine(text, holdDuration));
    }

    public IEnumerator FadeSleepOverlay(float fromAlpha, float toAlpha, float duration, string labelText)
    {
        if (sleepOverlayRoot == null || sleepOverlayGroup == null)
        {
            yield return new WaitForSecondsRealtime(duration);
            yield break;
        }

        sleepOverlayRoot.SetActive(true);
        if (sleepOverlayText != null && !string.IsNullOrEmpty(labelText))
        {
            sleepOverlayText.text = labelText;
        }

        float elapsed = 0f;
        float safeDur = Mathf.Max(0.05f, duration);
        while (elapsed < safeDur)
        {
            elapsed += Time.unscaledDeltaTime;
            sleepOverlayGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(elapsed / safeDur));
            yield return null;
        }
        sleepOverlayGroup.alpha = toAlpha;

        if (toAlpha <= 0.01f)
        {
            if (sleepOverlayText != null) sleepOverlayText.text = "";
            sleepOverlayRoot.SetActive(false);
        }
    }

    private IEnumerator DayBannerRoutine(string bannerLabel, float holdDuration)
    {
        dayBannerRoot.SetActive(true);
        dayBannerText.text = bannerLabel;
        CanvasGroup cg = dayBannerRoot.GetComponent<CanvasGroup>();
        if (cg == null) cg = dayBannerRoot.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        // Fade in
        float t = 0f;
        while (t < 0.4f)
        {
            t += Time.unscaledDeltaTime;
            cg.alpha = Mathf.Clamp01(t / 0.4f);
            yield return null;
        }
        cg.alpha = 1f;

        yield return new WaitForSecondsRealtime(holdDuration);

        // Fade out
        t = 0f;
        while (t < 0.6f)
        {
            t += Time.unscaledDeltaTime;
            cg.alpha = 1f - Mathf.Clamp01(t / 0.6f);
            yield return null;
        }
        cg.alpha = 0f;
        dayBannerRoot.SetActive(false);
    }
}
