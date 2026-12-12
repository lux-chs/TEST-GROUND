using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Reusable cinematic Hold-[E]-to-Skip widget with:
/// - First-time lock (persisted via PlayerPrefs): players cannot skip a cutscene on their first watch,
///   and the skip UI stays completely hidden. Once completed, repeat playthroughs show "HOLD [E] SKIP".
/// - Procedural anti-aliased circular donut progress ring that stays hidden until the player actually
///   holds [E], then fills smoothly clockwise around an "E" glyph and triggers skip on completion.
/// </summary>
public sealed class CutsceneSkipWidget
{
    private const string PrefPrefix = "Deadweight_CutsceneSeen_";
    private const float HoldDurationSeconds = 0.85f;
    private const float DrainSpeed = 3.2f;

    private static Sprite cachedDonutSprite;

    private readonly GameObject rootObj;
    private readonly GameObject donutRootObj;
    private readonly CanvasGroup donutCanvasGroup;
    private readonly Image donutFillImage;
    private readonly TextMeshProUGUI hintText;

    private string activeCutsceneId;
    private bool canSkip;
    private float holdProgress;
    private bool skipTriggered;

    public bool CanSkip => canSkip;
    public bool SkipTriggered => skipTriggered;

    public static bool HasSeenCutscene(string cutsceneId)
    {
        if (string.IsNullOrEmpty(cutsceneId)) return false;
        return PlayerPrefs.GetInt(PrefPrefix + cutsceneId, 0) == 1;
    }

    public static void MarkCutsceneSeen(string cutsceneId)
    {
        if (string.IsNullOrEmpty(cutsceneId)) return;
        if (PlayerPrefs.GetInt(PrefPrefix + cutsceneId, 0) != 1)
        {
            PlayerPrefs.SetInt(PrefPrefix + cutsceneId, 1);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Creates the bottom-right skip widget inside the specified parent RectTransform (e.g. bottom letterbox bar).
    /// </summary>
    public static CutsceneSkipWidget Create(Transform parent, Vector2 anchoredPos)
    {
        return new CutsceneSkipWidget(parent, anchoredPos);
    }

    private CutsceneSkipWidget(Transform parent, Vector2 anchoredPos)
    {
        Sprite donutSprite = GetOrCreateDonutSprite();

        // Bottom-right container
        rootObj = new GameObject("CutsceneSkipWidget", typeof(RectTransform));
        rootObj.transform.SetParent(parent, false);
        RectTransform rootRt = rootObj.GetComponent<RectTransform>();
        rootRt.anchorMin = new Vector2(1f, 0.5f);
        rootRt.anchorMax = new Vector2(1f, 0.5f);
        rootRt.pivot = new Vector2(1f, 0.5f);
        rootRt.anchoredPosition = anchoredPos;
        rootRt.sizeDelta = new Vector2(210f, 56f);

        // Subtle "HOLD [E] SKIP" prompt (shown only on repeat plays when skip is unlocked)
        GameObject hintObj = new GameObject("SkipHintLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        hintObj.transform.SetParent(rootObj.transform, false);
        RectTransform hintRt = hintObj.GetComponent<RectTransform>();
        hintRt.anchorMin = new Vector2(1f, 0.5f);
        hintRt.anchorMax = new Vector2(1f, 0.5f);
        hintRt.pivot = new Vector2(1f, 0.5f);
        hintRt.anchoredPosition = new Vector2(-58f, 0f);
        hintRt.sizeDelta = new Vector2(190f, 30f);

        hintText = hintObj.GetComponent<TextMeshProUGUI>();
        hintText.text = "HOLD [E] SKIP";
        hintText.fontSize = 14f;
        hintText.fontStyle = FontStyles.Bold;
        hintText.characterSpacing = 2.2f;
        hintText.alignment = TextAlignmentOptions.Right;
        hintText.color = new Color(0.86f, 0.88f, 0.90f, 0.78f);
        hintText.raycastTarget = false;

        // Circular donut progress bar (HIDDEN when not holding E; appears smoothly while holding E)
        donutRootObj = new GameObject("SkipDonutRoot", typeof(RectTransform), typeof(CanvasGroup));
        donutRootObj.transform.SetParent(rootObj.transform, false);
        RectTransform donutRt = donutRootObj.GetComponent<RectTransform>();
        donutRt.anchorMin = new Vector2(1f, 0.5f);
        donutRt.anchorMax = new Vector2(1f, 0.5f);
        donutRt.pivot = new Vector2(0.5f, 0.5f);
        donutRt.anchoredPosition = new Vector2(-24f, 0f);
        donutRt.sizeDelta = new Vector2(46f, 46f);

        donutCanvasGroup = donutRootObj.GetComponent<CanvasGroup>();
        donutCanvasGroup.alpha = 0f;
        donutCanvasGroup.interactable = false;
        donutCanvasGroup.blocksRaycasts = false;

        // Subtle dark-translucent track donut ring
        GameObject trackObj = new GameObject("DonutTrack", typeof(RectTransform), typeof(Image));
        trackObj.transform.SetParent(donutRootObj.transform, false);
        RectTransform trackRt = trackObj.GetComponent<RectTransform>();
        trackRt.anchorMin = Vector2.zero;
        trackRt.anchorMax = Vector2.one;
        trackRt.offsetMin = Vector2.zero;
        trackRt.offsetMax = Vector2.zero;
        Image trackImg = trackObj.GetComponent<Image>();
        trackImg.sprite = donutSprite;
        trackImg.color = new Color(1f, 1f, 1f, 0.22f);
        trackImg.raycastTarget = false;

        // Bright white radial-360 filled donut progress bar
        GameObject fillObj = new GameObject("DonutFill", typeof(RectTransform), typeof(Image));
        fillObj.transform.SetParent(donutRootObj.transform, false);
        RectTransform fillRt = fillObj.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        donutFillImage = fillObj.GetComponent<Image>();
        donutFillImage.sprite = donutSprite;
        donutFillImage.type = Image.Type.Filled;
        donutFillImage.fillMethod = Image.FillMethod.Radial360;
        donutFillImage.fillOrigin = (int)Image.Origin360.Top;
        donutFillImage.fillClockwise = true;
        donutFillImage.fillAmount = 0f;
        donutFillImage.color = new Color(0.98f, 0.96f, 0.92f, 0.98f);
        donutFillImage.raycastTarget = false;

        // Centered "E" key glyph inside the donut hole
        GameObject keyObj = new GameObject("DonutKeyE", typeof(RectTransform), typeof(TextMeshProUGUI));
        keyObj.transform.SetParent(donutRootObj.transform, false);
        RectTransform keyRt = keyObj.GetComponent<RectTransform>();
        keyRt.anchorMin = Vector2.zero;
        keyRt.anchorMax = Vector2.one;
        keyRt.offsetMin = Vector2.zero;
        keyRt.offsetMax = Vector2.zero;
        TextMeshProUGUI keyTxt = keyObj.GetComponent<TextMeshProUGUI>();
        keyTxt.text = "E";
        keyTxt.fontSize = 17f;
        keyTxt.fontStyle = FontStyles.Bold;
        keyTxt.alignment = TextAlignmentOptions.Center;
        keyTxt.color = new Color(0.98f, 0.96f, 0.92f, 0.96f);
        keyTxt.raycastTarget = false;

        donutRootObj.SetActive(false);
        rootObj.SetActive(false);
    }

    public void BeginCutscene(string cutsceneId)
    {
        activeCutsceneId = cutsceneId;
        canSkip = HasSeenCutscene(cutsceneId);
        holdProgress = 0f;
        skipTriggered = false;

        if (donutFillImage != null) donutFillImage.fillAmount = 0f;
        if (donutCanvasGroup != null) donutCanvasGroup.alpha = 0f;
        if (donutRootObj != null) donutRootObj.SetActive(false);
        if (rootObj != null) rootObj.SetActive(canSkip);
    }

    /// <summary>
    /// Polls Hold [E] each frame. Returns true once the donut bar fills completely (only if skip is unlocked).
    /// Keeps the circular donut bar hidden unless [E] is actively being held.
    /// </summary>
    public bool UpdateSkip()
    {
        if (!canSkip)
        {
            if (rootObj != null && rootObj.activeSelf) rootObj.SetActive(false);
            return false;
        }
        if (skipTriggered) return true;

        bool holdingE = Input.GetKey(KeyCode.E);
        float dt = Time.unscaledDeltaTime;

        if (holdingE)
        {
            holdProgress += dt / HoldDurationSeconds;
            if (holdProgress >= 1f)
            {
                holdProgress = 1f;
                skipTriggered = true;
            }
        }
        else if (holdProgress > 0f)
        {
            holdProgress = Mathf.Max(0f, holdProgress - dt * DrainSpeed);
        }

        bool showDonut = holdingE || holdProgress > 0.005f;
        if (donutRootObj != null && donutRootObj.activeSelf != showDonut)
        {
            donutRootObj.SetActive(showDonut);
        }

        if (donutFillImage != null)
        {
            donutFillImage.fillAmount = holdProgress;
        }

        if (donutCanvasGroup != null)
        {
            float targetAlpha = holdingE ? 1f : Mathf.Clamp01(holdProgress * 4f);
            donutCanvasGroup.alpha = showDonut
                ? Mathf.MoveTowards(donutCanvasGroup.alpha, targetAlpha, dt * 8f)
                : 0f;
        }

        return skipTriggered;
    }

    public void HideAndReset()
    {
        holdProgress = 0f;
        skipTriggered = false;
        if (donutFillImage != null) donutFillImage.fillAmount = 0f;
        if (donutCanvasGroup != null) donutCanvasGroup.alpha = 0f;
        if (donutRootObj != null) donutRootObj.SetActive(false);
        if (rootObj != null) rootObj.SetActive(false);
    }

    public void MarkCompleted()
    {
        MarkCutsceneSeen(activeCutsceneId);
    }

    private static Sprite GetOrCreateDonutSprite()
    {
        if (cachedDonutSprite != null) return cachedDonutSprite;

        const int size = 128;
        const float half = (size - 1) * 0.5f;
        const float outerR = 0.94f;
        const float innerR = 0.64f;
        const float aa = 0.032f;

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
        {
            name = "CutsceneSkipDonutTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float dy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);

                float outerAlpha = 1f - Mathf.SmoothStep(outerR - aa, outerR + aa, r);
                float innerAlpha = Mathf.SmoothStep(innerR - aa, innerR + aa, r);
                float a = Mathf.Clamp01(outerAlpha * innerAlpha);

                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

        cachedDonutSprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f);
        cachedDonutSprite.name = "CutsceneSkipDonutSprite";
        return cachedDonutSprite;
    }
}
