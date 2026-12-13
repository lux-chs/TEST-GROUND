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
    private Sprite notificationDefaultSprite;
    private Image.Type notificationDefaultImageType = Image.Type.Sliced;
    private bool cachedNotificationDefaultStyle;
    private float targetVignetteAlpha;
    private float damageFlashAlpha;
    private float jumpscareFlashAlpha;
    private Color baseVignetteColor = new Color(0.45f, 0f, 0f, 0f);
    private bool tutorialElementsVisible = true;
    private bool gameplayHudHiddenForCutscene;
    private readonly System.Collections.Generic.List<CanvasGroup> cutsceneHiddenGroups = new System.Collections.Generic.List<CanvasGroup>();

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
        ConfigureRestoredPanelPositions();
        DeadweightUIBuilder.ApplyPsxThemeToExistingHotbar();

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
            restartButton.onClick.AddListener(() =>
            {
                if (GameFlowManager.IsDevPanelOpen)
                {
                    GameFlowManager.Instance?.HandleDevEndScreenContinue();
                }
                else
                {
                    GameFlowManager.Instance?.RestartCurrentScene();
                }
            });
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
        UpdateCutsceneHudSuppression();

        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            bool hidAny = false;
            if (promptRoot != null && promptRoot.activeSelf) { promptRoot.SetActive(false); hidAny = true; }
            if (pickupPromptRoot != null && pickupPromptRoot.activeSelf) { pickupPromptRoot.SetActive(false); hidAny = true; }
            if (hidAny) RefreshBottomLeftPromptStack();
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
            bool changed = !string.Equals(objectiveText.text, text, System.StringComparison.Ordinal);
            objectiveText.text = text;
            RefreshObjectiveBoxSize();
            if (changed && !string.IsNullOrWhiteSpace(text))
            {
                DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.ObjectiveChime);
            }
        }
    }

    public void ShowPrompt(string message)
    {
        bool wasActive = promptRoot != null && promptRoot.activeSelf;
        if (promptRoot != null) promptRoot.SetActive(true);
        if (promptText != null)
        {
            string formatted = FormatStackedInteractionPrompt(message);
            bool changed = promptText.text != formatted;
            promptText.text = formatted;
            if (!wasActive || changed)
            {
                ConfigureBottomLeftPromptAnchors();
                FitBottomLeftStackedText(promptRoot != null ? promptRoot.GetComponent<RectTransform>() : null, promptText, 440f);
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
        bool wasActive = pickupPromptRoot != null && pickupPromptRoot.activeSelf;
        if (pickupPromptRoot != null) pickupPromptRoot.SetActive(true);
        if (pickupPromptText != null)
        {
            string formatted = FormatStackedInteractionPrompt(message);
            bool changed = pickupPromptText.text != formatted;
            pickupPromptText.text = formatted;
            if (!wasActive || changed)
            {
                ConfigureBottomLeftPromptAnchors();
                FitBottomLeftStackedText(pickupPromptRoot != null ? pickupPromptRoot.GetComponent<RectTransform>() : null, pickupPromptText, 440f);
                RefreshBottomLeftPromptStack();
            }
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
            RefreshBottomLeftPromptStack();
            return;
        }

        string title = $"<color=#DCE6EE>{item.itemName.ToUpperInvariant()}</color>";
        string stackedControls;
        if (!tutorialElementsVisible)
        {
            stackedControls = title;
        }
        else if (item.itemType == ItemType.FishingRod)
        {
            stackedControls = $"{title}\nHold [ LMB ] to cast / reel\nPress [ G ] to drop";
        }
        else if (item.itemType == ItemType.Rifle)
        {
            stackedControls = $"{title}\nHold [ RMB ] to aim (ADS)\nPress [ LMB ] to fire\nPress [ R ] to reload\nPress [ G ] to drop";
        }
        else if (item.itemType == ItemType.FishCooler)
        {
            stackedControls = $"{title}\nPress [ X ] or [ G ] to drop cooler\nPress [ I ] to view fish";
        }
        else
        {
            stackedControls = $"{title}\nPress [ G ] to drop";
        }

        activeItemRoot.SetActive(true);
        activeItemText.text = stackedControls;
        ConfigureBottomLeftPromptAnchors();
        FitBottomLeftStackedText(activeItemRoot.GetComponent<RectTransform>(), activeItemText, 440f);
        RefreshBottomLeftPromptStack();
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
        if (bg != null && !cachedNotificationDefaultStyle)
        {
            notificationDefaultColor = bg.color;
            notificationDefaultSprite = bg.sprite;
            notificationDefaultImageType = bg.type;
            cachedNotificationDefaultStyle = true;
        }

        UnityEngine.UI.Outline borderOutline = notificationRoot.GetComponent<UnityEngine.UI.Outline>();
        Transform accentTr = notificationRoot.transform.Find("DialogueAccentBar");
        Image accentImg = accentTr != null ? accentTr.GetComponent<Image>() : null;

        string speaker = null;
        string speechBody = null;
        bool isDialogue = !isError && TryParseDialogueLine(message, out speaker, out speechBody);

        if (isDialogue)
        {
            Color accentColor = GetSpeakerAccentColor(speaker);
            string speakerHex = ColorUtility.ToHtmlStringRGB(accentColor);

            // Distinct deep maritime slate-indigo dialogue box so speech stands apart from dark system banners
            if (bg != null)
            {
                bg.sprite = null;
                bg.type = Image.Type.Simple;
                bg.color = new Color(0.09f, 0.15f, 0.24f, 0.96f);
            }
            if (borderOutline == null)
            {
                borderOutline = notificationRoot.AddComponent<UnityEngine.UI.Outline>();
                borderOutline.effectDistance = new Vector2(2f, -2f);
            }
            borderOutline.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.80f);
            borderOutline.enabled = true;

            if (accentTr != null)
            {
                accentTr.gameObject.SetActive(true);
                if (accentImg != null) accentImg.color = accentColor;
            }

            string formatted = $"<b><color=#{speakerHex}>{speaker}:</color></b>  <color=#F8F3E6>{speechBody}</color>";
            notificationText.text = formatted;
            notificationText.maxVisibleCharacters = int.MaxValue;
            FitBoxToText(notificationRoot.GetComponent<RectTransform>(), notificationText, 700f, 1180f, 88f, 68f, 36f);
            UpdateNotificationVerticalPosition();

            // Force mesh layout on full text before starting typewriter reveal so the box never resizes mid-type
            notificationText.ForceMeshUpdate();
            int totalVisible = notificationText.textInfo.characterCount;
            if (totalVisible <= 0) totalVisible = speaker.Length + 3 + speechBody.Length;

            int speakerPrefixChars = Mathf.Clamp(speaker.Length + 2, 0, totalVisible);
            notificationText.maxVisibleCharacters = speakerPrefixChars;

            // Smooth typewriter typing animation with natural punctuation cadence
            const float charsPerSecond = 36f;
            float charDelay = 1f / charsPerSecond;
            TMP_CharacterInfo[] charInfos = notificationText.textInfo.characterInfo;
            for (int c = speakerPrefixChars + 1; c <= totalVisible; c++)
            {
                notificationText.maxVisibleCharacters = c;
                float stepWait = charDelay;
                int infoIdx = c - 1;
                if (charInfos != null && infoIdx >= 0 && infoIdx < charInfos.Length)
                {
                    char ch = charInfos[infoIdx].character;
                    if (!char.IsWhiteSpace(ch) && (c % 2 == 0))
                    {
                        DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.DialogueTick);
                    }
                    if (ch == '.' || ch == '!' || ch == '?' || ch == '—') stepWait += 0.13f;
                    else if (ch == ',' || ch == ';') stepWait += 0.055f;
                }
                yield return new WaitForSecondsRealtime(stepWait);
            }
            notificationText.maxVisibleCharacters = int.MaxValue;

            // Guarantee comfortable reading time AFTER the typewriter finishes
            int bodyVisibleChars = Mathf.Max(1, totalVisible - speakerPrefixChars);
            float postTypeReadTime = Mathf.Clamp(
                Mathf.Max(duration * 0.65f, 2.5f + bodyVisibleChars * 0.028f),
                2.8f,
                6.8f);
            yield return new WaitForSecondsRealtime(postTypeReadTime);
        }
        else
        {
            if (bg != null)
            {
                bg.sprite = notificationDefaultSprite;
                bg.type = notificationDefaultImageType;
                bg.color = isError
                    ? new Color(0.42f, 0.10f, 0.12f, 0.97f)
                    : notificationDefaultColor;
            }
            if (borderOutline != null) borderOutline.enabled = false;
            if (accentTr != null) accentTr.gameObject.SetActive(false);

            notificationText.text = message;
            notificationText.maxVisibleCharacters = int.MaxValue;
            FitBoxToText(notificationRoot.GetComponent<RectTransform>(), notificationText, 560f, 1140f, 76f, 60f, 28f);
            UpdateNotificationVerticalPosition();
            yield return new WaitForSecondsRealtime(duration);
        }

        notificationRoot.SetActive(false);
    }

    private static bool TryParseDialogueLine(string rawMessage, out string speaker, out string speechBody)
    {
        speaker = null;
        speechBody = null;
        if (string.IsNullOrWhiteSpace(rawMessage)) return false;

        string trimmed = rawMessage.Trim();
        int colonIdx = trimmed.IndexOf(':');
        if (colonIdx <= 1 || colonIdx > 28) return false;

        string prefix = trimmed.Substring(0, colonIdx).Trim();
        if (string.IsNullOrEmpty(prefix)) return false;
        if (prefix.IndexOf('<') >= 0 || prefix.IndexOf('[') >= 0 || prefix.IndexOf('(') >= 0) return false;

        // Exclude common system notification prefixes
        string lower = prefix.ToLowerInvariant();
        if (lower == "caught" || lower == "sold" || lower == "bought" || lower == "day" ||
            lower == "quota" || lower == "tip" || lower == "warning" || lower == "note" ||
            lower == "objective" || lower.StartsWith("day ") || lower.StartsWith("0%"))
        {
            return false;
        }

        string rest = trimmed.Substring(colonIdx + 1).Trim();
        if (string.IsNullOrEmpty(rest)) return false;

        bool isKnownSpeaker = lower.Contains("foreman") || lower.Contains("vance") ||
                              lower.Contains("barnaby") || lower.Contains("pete") ||
                              lower.Contains("mara") || lower.Contains("boy") ||
                              lower.Contains("wife") || lower.Contains("fisherman") ||
                              lower == "you";
        bool isQuotedSpeech = rest.StartsWith("\"") || rest.StartsWith("“");

        if (!isKnownSpeaker && !isQuotedSpeech) return false;

        speaker = prefix;
        speechBody = rest;
        return true;
    }

    public static Color GetSpeakerAccentColor(string speaker)
    {
        if (string.IsNullOrWhiteSpace(speaker)) return new Color(0.95f, 0.79f, 0.45f, 1f);
        string s = speaker.Trim().ToLowerInvariant();
        if (s.Contains("foreman") || s.Contains("vance")) return new Color(0.96f, 0.76f, 0.34f, 1f);   // Warm Harbor Gold
        if (s.Contains("barnaby")) return new Color(0.95f, 0.60f, 0.29f, 1f);                          // Warm Copper Amber
        if (s.Contains("pete")) return new Color(0.94f, 0.45f, 0.35f, 1f);                             // Forge Rust Coral
        if (s.Contains("mara")) return new Color(0.62f, 0.84f, 1.00f, 1f);                             // Moonlit Ice Blue
        if (s.Contains("boy")) return new Color(0.49f, 0.88f, 0.83f, 1f);                              // Seafoam Aqua
        if (s.Contains("wife")) return new Color(0.96f, 0.70f, 0.78f, 1f);                             // Ethereal Rose
        if (s.Contains("fisherman") || s == "you") return new Color(0.55f, 0.88f, 0.64f, 1f);          // Seafoam Mint
        return new Color(0.95f, 0.79f, 0.45f, 1f);
    }

    private void UpdateNotificationVerticalPosition()
    {
        if (notificationRoot == null) return;
        RectTransform notifRt = notificationRoot.GetComponent<RectTransform>();
        if (notifRt == null) return;

        // Sits cleanly above the centered Hotbar (y=18..90) and ActiveItemBanner (y=98..128)
        float targetY = 140f;
        if (FishingIndicatorUI.Instance != null && FishingIndicatorUI.Instance.IsVisible)
        {
            targetY = Mathf.Max(targetY, FishingIndicatorUI.Instance.CurrentTopEdgeY + 14f);
        }
        if (PlayerWaterSwimming.IsDrownUiVisible)
        {
            // DrowningBreathPanel occupies y = 142..218; float notifications cleanly above it
            targetY = Mathf.Max(targetY, 228f);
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

    private void ConfigureRestoredPanelPositions()
    {
        // Keep Fish Box / Cash summary cleanly docked at Top-Right
        if (bagSummaryText != null)
        {
            RectTransform bagRt = bagSummaryText.transform.parent as RectTransform;
            if (bagRt != null && bagRt.name == "BagPanel")
            {
                bagRt.anchorMin = new Vector2(1f, 1f);
                bagRt.anchorMax = new Vector2(1f, 1f);
                bagRt.pivot = new Vector2(1f, 1f);
                bagRt.anchoredPosition = new Vector2(-20f, -16f);
            }
        }

        // Keep Ammo Card docked cleanly at Bottom-Right so Bottom-Center belongs to the centered Hotbar
        if (ammoPanelRoot != null)
        {
            RectTransform ammoRt = ammoPanelRoot.GetComponent<RectTransform>();
            if (ammoRt != null)
            {
                ammoRt.anchorMin = new Vector2(1f, 0f);
                ammoRt.anchorMax = new Vector2(1f, 0f);
                ammoRt.pivot = new Vector2(1f, 0f);
                ammoRt.anchoredPosition = new Vector2(-20f, 24f);
            }
        }

        // Keep ActiveItemBanner docked in the bottom-left interaction indicator stack
        ConfigureBottomLeftPromptAnchors();
        RefreshBottomLeftPromptStack();
    }

    private void ConfigureBottomLeftPromptAnchors()
    {
        ConfigureBottomLeftIndicatorObject(promptRoot, promptText, 23f, new Color(0.98f, 0.98f, 0.97f, 1f));
        ConfigureBottomLeftIndicatorObject(pickupPromptRoot, pickupPromptText, 23f, new Color(0.92f, 1.0f, 0.94f, 1f));
        ConfigureBottomLeftIndicatorObject(activeItemRoot, activeItemText, 21f, new Color(0.95f, 0.96f, 0.97f, 0.96f));
    }

    private static void ConfigureBottomLeftIndicatorObject(GameObject root, TextMeshProUGUI label, float fontSize, Color textColor)
    {
        if (root != null)
        {
            RectTransform rt = root.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0f, 0f);
            }

            // Frameless clean text overlay matching the reference video (no heavy horizontal bar)
            Image bg = root.GetComponent<Image>();
            if (bg != null)
            {
                bg.sprite = null;
                bg.color = Color.clear;
                bg.enabled = false;
                bg.raycastTarget = false;
            }
        }

        if (label != null)
        {
            label.alignment = TextAlignmentOptions.BottomLeft;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.color = textColor;
            label.lineSpacing = 8f;
            label.enableAutoSizing = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;

            // Strong dark TMP outline + drop shadow so frameless white text pops cleanly on bright wood, sunset, & dark night
            label.outlineWidth = 0.30f;
            label.outlineColor = new Color32(3, 4, 6, 255);
            Material mat = label.fontMaterial;
            if (mat != null)
            {
                mat.EnableKeyword("OUTLINE_ON");
                if (mat.HasProperty(ShaderUtilities.ID_OutlineWidth))
                    mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.30f);
                if (mat.HasProperty(ShaderUtilities.ID_OutlineColor))
                    mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.01f, 0.01f, 0.02f, 1f));
                if (mat.HasProperty(ShaderUtilities.ID_OutlineSoftness))
                    mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.03f);
                if (mat.HasProperty(ShaderUtilities.ID_FaceDilate))
                    mat.SetFloat(ShaderUtilities.ID_FaceDilate, 0.12f);
                if (mat.HasProperty(ShaderUtilities.ID_UnderlayColor))
                {
                    mat.EnableKeyword("UNDERLAY_ON");
                    mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.88f));
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.60f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.60f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.32f);
                    mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.18f);
                }
            }
            label.UpdateMeshPadding();
            label.SetMaterialDirty();
        }
    }

    private static void FitBottomLeftStackedText(RectTransform box, TextMeshProUGUI label, float maxWidth)
    {
        if (box == null || label == null) return;

        label.textWrappingMode = TextWrappingModes.Normal;
        label.ForceMeshUpdate();
        Vector2 preferred = label.GetPreferredValues(label.text, maxWidth, 0f);
        float width = Mathf.Clamp(preferred.x + 8f, 120f, maxWidth);
        float height = Mathf.Max(28f, preferred.y + 4f);

        box.sizeDelta = new Vector2(width, height);

        RectTransform labelRt = label.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.pivot = new Vector2(0f, 0f);
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;
    }

    private static string FormatStackedInteractionPrompt(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var lines = new System.Collections.Generic.List<string>();
        string[] initialLines = raw.Replace("\r\n", "\n").Split('\n');

        foreach (string rawLine in initialLines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line)) continue;

            // Split pipe-delimited actions onto separate stacked lines so prompts are never one long horizontal strip
            string[] pipeSegments = line.Split('|');
            for (int i = 0; i < pipeSegments.Length; i++)
            {
                string seg = pipeSegments[i].Trim();
                if (string.IsNullOrEmpty(seg)) continue;

                // First segment may contain a header prefix like "Fish Cooler (2) — [E] Pick Up" or "Sister Mara: [E] Talk"
                if (i == 0)
                {
                    int dashIdx = seg.IndexOf("—");
                    if (dashIdx > 0)
                    {
                        string header = seg.Substring(0, dashIdx).Trim();
                        string rest = seg.Substring(dashIdx + 1).Trim();
                        if (!string.IsNullOrEmpty(header)) lines.Add($"<color=#DCE6EE>{header}</color>");
                        if (!string.IsNullOrEmpty(rest)) AddFormattedActionLine(lines, rest);
                        continue;
                    }

                    int colonBracketIdx = seg.IndexOf(": [");
                    if (colonBracketIdx > 0)
                    {
                        string header = seg.Substring(0, colonBracketIdx).Trim();
                        string rest = seg.Substring(colonBracketIdx + 1).Trim();
                        if (!string.IsNullOrEmpty(header)) lines.Add($"<color=#DCE6EE>{header}</color>");
                        if (!string.IsNullOrEmpty(rest)) AddFormattedActionLine(lines, rest);
                        continue;
                    }
                }

                AddFormattedActionLine(lines, seg);
            }
        }

        return string.Join("\n", lines);
    }

    private static void AddFormattedActionLine(System.Collections.Generic.List<string> lines, string segment)
    {
        if (string.IsNullOrWhiteSpace(segment)) return;

        // Split double-space separated bracket pairs like "[W/S] Sail   [A/D] Steer" onto separate lines
        string s = segment.Trim();
        int secondBracket = s.IndexOf("  [");
        if (secondBracket > 0)
        {
            AddFormattedActionLine(lines, s.Substring(0, secondBracket).Trim());
            AddFormattedActionLine(lines, s.Substring(secondBracket).Trim());
            return;
        }

        // Convert leading "[KEY] Action" into "Press [ KEY ] to Action" (or "[ KEY ] Action" for multi-key/noun hints)
        if (s.StartsWith("["))
        {
            int close = s.IndexOf(']');
            if (close > 1)
            {
                string key = s.Substring(1, close - 1).Trim();
                string rest = s.Substring(close + 1).Trim();
                string spacedKey = $"[ {key} ]";

                if (string.IsNullOrEmpty(rest))
                {
                    lines.Add(spacedKey);
                    return;
                }

                bool isMultiOrCombo = key.Contains("/") || key.Contains("+");
                if (isMultiOrCombo || !StartsWithActionVerb(rest))
                {
                    lines.Add($"{spacedKey} {rest}");
                }
                else
                {
                    lines.Add($"Press {spacedKey} to {LowerFirstIfSafe(rest)}");
                }
                return;
            }
        }

        // Space out inline brackets like "Hold [LMB] to Charge & Cast" -> "Hold [ LMB ] to Charge & Cast"
        lines.Add(FormatInlineBrackets(s));
    }

    private static string FormatInlineBrackets(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('[') < 0) return text;
        var sb = new System.Text.StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '[')
            {
                int close = text.IndexOf(']', i + 1);
                if (close > i + 1)
                {
                    string inner = text.Substring(i + 1, close - i - 1).Trim();
                    sb.Append("[ ").Append(inner).Append(" ]");
                    i = close;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool StartsWithActionVerb(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        string lower = text.ToLowerInvariant();
        string[] verbs =
        {
            "open ", "close ", "talk", "sell ", "buy ", "claim ", "upgrade ", "unlock ",
            "pick ", "view ", "board ", "exit ", "climb ", "rest", "sleep ", "take ",
            "walk ", "enter ", "drop ", "fire", "aim", "reload", "cast", "fish ", "use ",
            "place ", "collect", "carry", "interact", "read ", "grab ", "leave "
        };
        for (int i = 0; i < verbs.Length; i++)
        {
            if (lower.StartsWith(verbs[i])) return true;
        }
        return false;
    }

    private static string LowerFirstIfSafe(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (text.Length > 1 && char.IsUpper(text[0]) && char.IsUpper(text[1])) return text; // Preserve acronyms like ADS
        // Keep clean lowercase phrasing ("pick up & carry", "view fish") matching reference prompt style
        string[] words = text.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            string w = words[i];
            if (string.IsNullOrEmpty(w)) continue;
            if (w.Length >= 2 && char.IsUpper(w[0]) && char.IsUpper(w[1])) continue; // Keep acronyms (HP, ADS)
            if (w.StartsWith("(") || w.StartsWith("[")) continue;
            // Preserve proper names / story nouns
            string wl = w.ToLowerInvariant();
            if (wl == "day" || wl == "vance" || wl == "foreman" || wl == "barnaby" || wl == "pete" || wl == "mara" || wl == "pier" || wl == "lighthouse" || wl == "island")
                continue;
            words[i] = char.ToLowerInvariant(w[0]) + w.Substring(1);
        }
        return string.Join(" ", words);
    }

    private void RefreshBottomLeftPromptStack()
    {
        const float leftX = 28f;
        float cursorY = 26f;

        if (promptRoot != null)
        {
            RectTransform promptRt = promptRoot.GetComponent<RectTransform>();
            if (promptRt != null)
            {
                promptRt.anchoredPosition = new Vector2(leftX, cursorY);
                if (promptRoot.activeSelf)
                {
                    cursorY += promptRt.sizeDelta.y + 12f;
                }
            }
        }

        if (pickupPromptRoot != null)
        {
            RectTransform pickupRt = pickupPromptRoot.GetComponent<RectTransform>();
            if (pickupRt != null)
            {
                pickupRt.anchoredPosition = new Vector2(leftX, cursorY);
                if (pickupPromptRoot.activeSelf)
                {
                    cursorY += pickupRt.sizeDelta.y + 12f;
                }
            }
        }

        if (activeItemRoot != null)
        {
            RectTransform activeRt = activeItemRoot.GetComponent<RectTransform>();
            if (activeRt != null)
            {
                activeRt.anchoredPosition = new Vector2(leftX, cursorY);
            }
        }
    }

    private void RefreshTopStackOffsets()
    {
        if (objectiveText == null) return;
        RectTransform objBox = objectiveText.transform.parent as RectTransform;
        if (objBox == null || objBox.name != "ObjectivePanel") return;

        float objBottomY = objBox.anchoredPosition.y - objBox.sizeDelta.y;
        float pillTopY = objBottomY - 8f;
        float pillHeight = 26f;

        // Immediately keep the top-center distance pill docked right below ObjectivePanel (even for 2+ wrapped lines)
        Transform hudParent = objBox.parent;
        if (hudParent != null)
        {
            ObjectiveDirectionalIndicator indicator = hudParent.GetComponent<ObjectiveDirectionalIndicator>();
            if (indicator != null)
            {
                indicator.SyncDistancePillBelowObjectivePanel();
            }
            Transform pillTr = hudParent.Find("ObjectiveTrailDistancePill");
            if (pillTr != null)
            {
                RectTransform pillRt = pillTr as RectTransform;
                if (pillRt != null)
                {
                    pillRt.anchoredPosition = new Vector2(0f, pillTopY);
                    pillHeight = Mathf.Max(26f, pillRt.sizeDelta.y);
                }
            }
        }

        if (bossHealthRoot != null)
        {
            RectTransform bossRt = bossHealthRoot.GetComponent<RectTransform>();
            if (bossRt != null)
            {
                // Leave clean clearance below ObjectivePanel + ObjectiveTrailDistancePill so bossNameText never overlaps
                bossRt.anchoredPosition = new Vector2(bossRt.anchoredPosition.x, pillTopY - pillHeight - 36f);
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

    public void SetBossBarAccent(Color fillColor, string overrideName = null)
    {
        if (!string.IsNullOrEmpty(overrideName) && bossNameText != null)
        {
            bossNameText.text = overrideName;
        }
        if (bossHealthSlider != null && bossHealthSlider.fillRect != null)
        {
            Image fillImg = bossHealthSlider.fillRect.GetComponent<Image>();
            if (fillImg != null) fillImg.color = fillColor;
        }
    }

    public void HideBossBar()
    {
        if (bossHealthRoot != null) bossHealthRoot.SetActive(false);
    }

    public void ShowDialogue(string speaker, string body, int index, int total, bool continueReady = true)
    {
        Color accent = GetSpeakerAccentColor(speaker);
        if (dialogueRoot != null)
        {
            dialogueRoot.SetActive(true);

            // Integrate cutscene dialogue seamlessly inside the bottom black letterbox bar (no giant floating blue box!)
            RectTransform rt = dialogueRoot.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(0f, 146f);
            }

            Image bg = dialogueRoot.GetComponent<Image>();
            if (bg != null)
            {
                bg.sprite = null;
                bg.type = Image.Type.Simple;
                bg.color = new Color(0.01f, 0.01f, 0.02f, 0.94f);
            }
            UnityEngine.UI.Outline outline = dialogueRoot.GetComponent<UnityEngine.UI.Outline>();
            if (outline != null) outline.enabled = false;

            Transform accentBar = dialogueRoot.transform.Find("DialogueAccentBar");
            if (accentBar != null)
            {
                accentBar.gameObject.SetActive(false);
            }
        }
        if (dialogueSpeakerText != null)
        {
            RectTransform spkRt = dialogueSpeakerText.GetComponent<RectTransform>();
            if (spkRt != null)
            {
                spkRt.anchorMin = new Vector2(0.5f, 1f);
                spkRt.anchorMax = new Vector2(0.5f, 1f);
                spkRt.pivot = new Vector2(0.5f, 1f);
                spkRt.anchoredPosition = new Vector2(0f, -14f);
                spkRt.sizeDelta = new Vector2(520f, 28f);
            }
            dialogueSpeakerText.alignment = TextAlignmentOptions.Center;
            dialogueSpeakerText.fontSize = 19f;
            dialogueSpeakerText.characterSpacing = 3.2f;
            dialogueSpeakerText.text = string.IsNullOrEmpty(speaker) ? "" : speaker.ToUpperInvariant();
            dialogueSpeakerText.color = accent;
        }
        if (dialogueBodyText != null)
        {
            RectTransform bodyRt = dialogueBodyText.GetComponent<RectTransform>();
            if (bodyRt != null)
            {
                bodyRt.anchorMin = new Vector2(0.14f, 0.08f);
                bodyRt.anchorMax = new Vector2(0.86f, 0.72f);
                bodyRt.pivot = new Vector2(0.5f, 0.5f);
                bodyRt.offsetMin = Vector2.zero;
                bodyRt.offsetMax = Vector2.zero;
            }
            dialogueBodyText.alignment = TextAlignmentOptions.Center;
            dialogueBodyText.enableAutoSizing = true;
            dialogueBodyText.fontSizeMin = 15f;
            dialogueBodyText.fontSizeMax = 21f;
            dialogueBodyText.text = body;
            dialogueBodyText.color = new Color(0.95f, 0.94f, 0.91f, 1f);
        }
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
                TextMeshProUGUI rLbl = restartButton.GetComponentInChildren<TextMeshProUGUI>();
                if (rLbl != null) rLbl.text = GameFlowManager.GetEndScreenPrimaryButtonLabel();
                restartButton.interactable = true;
                restartButton.gameObject.SetActive(true);
            }
            if (checkpointButton != null)
            {
                bool showCp = showCheckpointButton && !GameFlowManager.ShouldContinueOnDay5ForDev;
                checkpointButton.interactable = showCp;
                checkpointButton.gameObject.SetActive(showCp);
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
            TextMeshProUGUI rLbl = restartButton.GetComponentInChildren<TextMeshProUGUI>();
            if (rLbl != null) rLbl.text = GameFlowManager.GetEndScreenPrimaryButtonLabel();
            restartButton.gameObject.SetActive(true);
            restartButton.interactable = true;
        }
        if (checkpointButton != null && showCheckpointButton && !GameFlowManager.ShouldContinueOnDay5ForDev)
        {
            checkpointButton.gameObject.SetActive(true);
            checkpointButton.interactable = true;
        }
        endScreenRevealCoroutine = null;
    }

    void LateUpdate()
    {
        UpdateCutsceneHudSuppression();
    }

    private void UpdateCutsceneHudSuppression()
    {
        bool inMenuOrLobby = GameFlowManager.Instance != null
            && (GameFlowManager.Instance.CurrentState == GameFlowManager.GameState.MainMenu
                || GameFlowManager.Instance.CurrentState == GameFlowManager.GameState.Lobby
                || GameFlowManager.Instance.CurrentState == GameFlowManager.GameState.Ended);
        bool hideForCutscene = BlackwaterInputGuard.IsCutsceneActive || inMenuOrLobby;

        if (hideForCutscene)
        {
            RefreshCutsceneHiddenGroups();
            for (int i = 0; i < cutsceneHiddenGroups.Count; i++)
            {
                CanvasGroup cg = cutsceneHiddenGroups[i];
                if (cg == null) continue;
                cg.alpha = 0f;
                cg.blocksRaycasts = false;
                cg.interactable = false;
            }
            gameplayHudHiddenForCutscene = true;
        }
        else if (gameplayHudHiddenForCutscene)
        {
            for (int i = 0; i < cutsceneHiddenGroups.Count; i++)
            {
                CanvasGroup cg = cutsceneHiddenGroups[i];
                if (cg == null) continue;
                cg.alpha = 1f;
                cg.blocksRaycasts = true;
                cg.interactable = true;
            }
            gameplayHudHiddenForCutscene = false;
        }
    }

    private void RefreshCutsceneHiddenGroups()
    {
        cutsceneHiddenGroups.Clear();

        // Top-Left Status Panel (Day, HP, Stamina, Sanity, Sanity Pills, HP Pills)
        if (dayText != null && dayText.transform.parent != null && dayText.transform.parent != transform)
            AddCutsceneGroup(dayText.transform.parent.gameObject);
        else
        {
            Transform sp = transform.Find("StatusPanel");
            if (sp != null) AddCutsceneGroup(sp.gameObject);
        }

        // Top-Center Objective Panel & Top-Right Bag/Cash Panel
        if (objectiveText != null && objectiveText.transform.parent != null && objectiveText.transform.parent != transform)
            AddCutsceneGroup(objectiveText.transform.parent.gameObject);
        if (bagSummaryText != null && bagSummaryText.transform.parent != null && bagSummaryText.transform.parent != transform)
            AddCutsceneGroup(bagSummaryText.transform.parent.gameObject);

        // Combat, Fishing, Prompts, Active Item, Notifications, Boss Bar, Controls Strip
        AddCutsceneGroup(activeItemRoot);
        AddCutsceneGroup(ammoPanelRoot);
        AddCutsceneGroup(promptRoot);
        AddCutsceneGroup(pickupPromptRoot);
        AddCutsceneGroup(controlsQuickStripRoot);
        AddCutsceneGroup(fishingProgressRoot);
        if (!BlackwaterInputGuard.KeepBossBarVisibleDuringTransition)
        {
            AddCutsceneGroup(bossHealthRoot);
        }
        else if (bossHealthRoot != null)
        {
            CanvasGroup bossCg = bossHealthRoot.GetComponent<CanvasGroup>();
            if (bossCg != null)
            {
                bossCg.alpha = 1f;
            }
        }
        AddCutsceneGroup(hitmarkerObj);
        AddCutsceneGroup(notificationRoot);

        // Fishing indicator UI (if present)
        FishingIndicatorUI fishInd = FindAnyObjectByType<FishingIndicatorUI>();
        if (fishInd != null) AddCutsceneGroup(fishInd.gameObject);

        // Bottom Hotbar UI strip (hidden via CanvasGroup so HotbarManager scripts keep running cleanly)
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null)
        {
            if (hotbar.transform.parent != null && hotbar.transform.parent.name.IndexOf("Hotbar", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AddCutsceneGroup(hotbar.transform.parent.gameObject);
            }
            else if (hotbar.slotRects != null && hotbar.slotRects.Length > 0 && hotbar.slotRects[0] != null)
            {
                Transform slotParent = hotbar.slotRects[0].parent;
                if (slotParent != null && slotParent.GetComponent<Canvas>() == null)
                {
                    AddCutsceneGroup(slotParent.gameObject);
                }
                else
                {
                    for (int i = 0; i < hotbar.slotRects.Length; i++)
                    {
                        if (hotbar.slotRects[i] != null) AddCutsceneGroup(hotbar.slotRects[i].gameObject);
                    }
                    if (hotbar.selectionIndicator != null) AddCutsceneGroup(hotbar.selectionIndicator.gameObject);
                }
            }
        }
    }

    private void AddCutsceneGroup(GameObject go)
    {
        if (go == null) return;
        // Never suppress cutscene dialogue, intro, sleep overlay, or end screen!
        if (go == dialogueRoot || go == sleepOverlayRoot || go == endScreenRoot || go == dayBannerRoot) return;
        CanvasGroup cg = go.GetComponent<CanvasGroup>();
        if (cg == null) cg = go.AddComponent<CanvasGroup>();
        if (!cutsceneHiddenGroups.Contains(cg))
        {
            cutsceneHiddenGroups.Add(cg);
        }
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
