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
    public TextMeshProUGUI healthText;
    public Slider insanitySlider;
    public TextMeshProUGUI insanityText;
    public TextMeshProUGUI sanityPillsText;

    [Header("Prompts & Objectives")]
    public TextMeshProUGUI objectiveText;
    public GameObject promptRoot;
    public TextMeshProUGUI promptText;
    public GameObject notificationRoot;
    public TextMeshProUGUI notificationText;

    [Header("Fishing & Combat")]
    public GameObject fishingProgressRoot;
    public Slider fishingProgressSlider;
    public TextMeshProUGUI fishingProgressLabel;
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

    [Header("Day Banner Pop-up")]
    public GameObject dayBannerRoot;
    public TextMeshProUGUI dayBannerText;

    private Coroutine notificationCoroutine;
    private Coroutine hitmarkerCoroutine;
    private Coroutine dayBannerCoroutine;
    private float targetVignetteAlpha;
    private float damageFlashAlpha;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplySafeLayoutOffsets();
    }

    private void ApplySafeLayoutOffsets()
    {
        EnsureMinLeftOffset(dayText, 190f, -32f);
        EnsureMinLeftOffset(healthText, 190f, -66f);
        EnsureMinLeftOffset(insanityText, 190f, -98f);

        if (ammoText != null)
        {
            RectTransform rt = ammoText.rectTransform;
            if (rt.anchoredPosition.x > -185f)
            {
                rt.anchoredPosition = new Vector2(-190f, rt.anchoredPosition.y);
            }
        }

        if (fishingProgressRoot != null)
        {
            RectTransform rt = fishingProgressRoot.GetComponent<RectTransform>();
            if (rt != null && rt.anchoredPosition.y < 160f)
            {
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 165f);
            }
        }

        if (promptText != null)
        {
            RectTransform rt = promptText.rectTransform;
            if (rt.anchoredPosition.y < 210f)
            {
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 215f);
            }
        }
    }

    private static void EnsureMinLeftOffset(TextMeshProUGUI label, float minX, float posY)
    {
        if (label == null) return;
        RectTransform rt = label.rectTransform;
        if (rt.anchoredPosition.x < minX - 5f)
        {
            rt.anchoredPosition = new Vector2(minX, posY);
        }
    }

    void Start()
    {
        if (promptRoot != null) promptRoot.SetActive(false);
        if (notificationRoot != null) notificationRoot.SetActive(false);
        if (fishingProgressRoot != null) fishingProgressRoot.SetActive(false);
        if (hitmarkerObj != null) hitmarkerObj.SetActive(false);
        if (bossHealthRoot != null) bossHealthRoot.SetActive(false);
        if (dialogueRoot != null) dialogueRoot.SetActive(false);
        if (endScreenRoot != null) endScreenRoot.SetActive(false);
        if (dayBannerRoot != null) dayBannerRoot.SetActive(false);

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
    }

    void Update()
    {
        if (vignetteOverlay != null)
        {
            damageFlashAlpha = Mathf.MoveTowards(damageFlashAlpha, 0f, Time.unscaledDeltaTime * 2.2f);
            float alpha = Mathf.Clamp01(Mathf.Max(targetVignetteAlpha, damageFlashAlpha));
            Color c = vignetteOverlay.color;
            c.a = alpha;
            vignetteOverlay.color = c;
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
        if (healthText != null)
        {
            healthText.text = $"HP {Mathf.CeilToInt(current)}/{Mathf.CeilToInt(max)}";
        }
    }

    public void UpdateSanityPills(int pillCount)
    {
        if (sanityPillsText != null)
        {
            sanityPillsText.text = $"PILLS: {pillCount} [H]";
        }
    }

    public void SetInsanityVisible(bool visible)
    {
        if (insanitySlider != null) insanitySlider.gameObject.SetActive(visible);
        if (insanityText != null) insanityText.gameObject.SetActive(visible);
    }

    public void UpdateInsanity(float current, float max)
    {
        if (insanitySlider != null)
        {
            insanitySlider.maxValue = Mathf.Max(1f, max);
            insanitySlider.value = current;
        }
        if (insanityText != null)
        {
            insanityText.text = $"INSANITY {Mathf.RoundToInt(current)}%";
        }
        targetVignetteAlpha = (max > 0f) ? (current / max) * 0.35f : 0f;
    }

    public void TriggerDamageFlash()
    {
        damageFlashAlpha = 0.65f;
    }

    public void SetObjective(string text)
    {
        if (objectiveText != null)
        {
            objectiveText.text = text;
        }
    }

    public void ShowPrompt(string message)
    {
        if (promptRoot != null) promptRoot.SetActive(true);
        if (promptText != null) promptText.text = message;
    }

    public void HidePrompt()
    {
        if (promptRoot != null) promptRoot.SetActive(false);
    }

    public void ShowNotification(string message, float duration = 3f)
    {
        if (notificationRoot == null || notificationText == null) return;
        if (notificationCoroutine != null) StopCoroutine(notificationCoroutine);
        notificationCoroutine = StartCoroutine(NotificationRoutine(message, duration));
    }

    private IEnumerator NotificationRoutine(string message, float duration)
    {
        notificationRoot.SetActive(true);
        notificationText.text = message;
        yield return new WaitForSeconds(duration);
        notificationRoot.SetActive(false);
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
        if (ammoText != null) ammoText.gameObject.SetActive(visible);
    }

    public void SetAmmoText(string text)
    {
        if (ammoText != null) ammoText.text = text;
    }

    public void UpdateBagSummary(int catchCount, int money)
    {
        if (bagSummaryText != null)
        {
            bagSummaryText.text = $"BAG: {catchCount}  |  ${money}  [I] Inventory";
        }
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

    public void ShowDialogue(string speaker, string body, int index, int total)
    {
        if (dialogueRoot != null) dialogueRoot.SetActive(true);
        if (dialogueSpeakerText != null) dialogueSpeakerText.text = speaker;
        if (dialogueBodyText != null) dialogueBodyText.text = body;
        if (dialogueProgressText != null) dialogueProgressText.text = $"[{index}/{total}] Click Continue or press [Space] / [E]";
    }

    public void HideDialogue()
    {
        if (dialogueRoot != null) dialogueRoot.SetActive(false);
    }

    public void ShowEndScreen(string title, string body)
    {
        if (endScreenRoot != null) endScreenRoot.SetActive(true);
        if (endTitleText != null) endTitleText.text = title;
        if (endBodyText != null) endBodyText.text = body;
    }

    public void ShowDayBanner(int day, float holdDuration = 1.6f)
    {
        if (dayBannerRoot == null || dayBannerText == null) return;
        if (dayBannerCoroutine != null) StopCoroutine(dayBannerCoroutine);
        dayBannerCoroutine = StartCoroutine(DayBannerRoutine(day, holdDuration));
    }

    private IEnumerator DayBannerRoutine(int day, float holdDuration)
    {
        dayBannerRoot.SetActive(true);
        dayBannerText.text = $"DAY {day}";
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
