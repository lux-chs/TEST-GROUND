using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dedicated maritime fishing indicator UI (auto-built onto Deadweight_HUD_Canvas):
/// - Charging: Cast power bar + live landing distance + WATER / BLOCKED status
/// - Waiting: Subtle status pill (flashes on nibbles)
/// - Hooked: Pulsing rarity-styled bite alert + shrinking strike timer bar
/// - Reeling: Dual-gauge Fish Fight panel with distinguishable Common / Rare / Mythic styling
///   and non-overlapping auto-sized typography.
/// </summary>
public class FishingIndicatorUI : MonoBehaviour
{
    public static FishingIndicatorUI Instance { get; private set; }

    private GameObject panelRoot;
    private RectTransform panelRect;
    private Image panelBg;
    private Image borderAccent;

    private TextMeshProUGUI headerText;
    private TextMeshProUGUI subHintText;

    // Primary bar (Cast Power / Bite Window / Catch Progress)
    private GameObject primaryRow;
    private TextMeshProUGUI primaryLabel;
    private RectTransform primaryTrackRect;
    private Image primaryFillImage;
    private RectTransform fishMarkerRect;

    // Secondary bar (Line Tension during Reeling)
    private GameObject tensionRow;
    private TextMeshProUGUI tensionLabel;
    private Image tensionFillImage;

    // Docked cleanly above the Hotbar (y=18..88) and ActiveItemBanner (y=98..130)
    private readonly Vector2 baseAnchoredPos = new Vector2(0f, 144f);

    public bool IsVisible => panelRoot != null && panelRoot.activeSelf;
    public float CurrentTopEdgeY => IsVisible && panelRect != null
        ? baseAnchoredPos.y + panelRect.sizeDelta.y
        : 0f;

    public static FishingIndicatorUI GetOrCreate()
    {
        if (Instance != null) return Instance;

        DeadweightHUD hud = DeadweightHUD.Instance ?? FindAnyObjectByType<DeadweightHUD>();
        Transform canvasTransform = hud != null ? hud.transform : null;
        if (canvasTransform == null)
        {
            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas != null) canvasTransform = canvas.transform;
        }
        if (canvasTransform == null) return null;

        FishingIndicatorUI existing = canvasTransform.GetComponentInChildren<FishingIndicatorUI>(true);
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject host = new GameObject("FishingIndicatorUI");
        host.transform.SetParent(canvasTransform, false);
        RectTransform hostRt = host.AddComponent<RectTransform>();
        hostRt.anchorMin = Vector2.zero;
        hostRt.anchorMax = Vector2.one;
        hostRt.offsetMin = Vector2.zero;
        hostRt.offsetMax = Vector2.zero;
        FishingIndicatorUI ui = host.AddComponent<FishingIndicatorUI>();
        ui.BuildUI(host.transform);
        Instance = ui;
        return ui;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void BuildUI(Transform root)
    {
        panelRoot = new GameObject("FishingPanel");
        panelRoot.transform.SetParent(root, false);

        panelRect = panelRoot.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = baseAnchoredPos;
        panelRect.sizeDelta = new Vector2(468f, 134f);

        panelBg = panelRoot.AddComponent<Image>();
        Sprite psxPanel = BlackwaterUITheme.Panel ?? BlackwaterUITheme.Tooltip;
        if (psxPanel != null)
        {
            BlackwaterUITheme.ApplySlicedSprite(panelBg, psxPanel, new Color(0.55f, 0.62f, 0.68f, 0.94f));
        }
        else
        {
            panelBg.color = new Color(0.05f, 0.08f, 0.12f, 0.94f);
        }
        panelBg.raycastTarget = false;

        // Top accent bar
        GameObject accentObj = new GameObject("TopAccent");
        accentObj.transform.SetParent(panelRoot.transform, false);
        RectTransform accentRt = accentObj.AddComponent<RectTransform>();
        accentRt.anchorMin = new Vector2(0f, 1f);
        accentRt.anchorMax = new Vector2(1f, 1f);
        accentRt.pivot = new Vector2(0.5f, 1f);
        accentRt.anchoredPosition = Vector2.zero;
        accentRt.sizeDelta = new Vector2(0f, 4f);
        borderAccent = accentObj.AddComponent<Image>();
        borderAccent.color = new Color(0.28f, 0.78f, 0.88f, 0.95f);
        borderAccent.raycastTarget = false;

        // Header line (single-line auto-sized so it NEVER wraps into bars below)
        headerText = CreateText(
            panelRoot.transform, "Header", "",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -20f), new Vector2(440f, 26f),
            16f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white,
            autoSizeMin: 11f, autoSizeMax: 16.5f);

        // Primary gauge row (Cast Power / Strike Window / Reel Progress)
        primaryRow = CreateGaugeRow(
            panelRoot.transform, "PrimaryRow", -52f,
            out primaryLabel, out primaryTrackRect, out primaryFillImage, out fishMarkerRect, includeMarker: true);

        // Tension gauge row (only shown while Reeling)
        tensionRow = CreateGaugeRow(
            panelRoot.transform, "TensionRow", -84f,
            out tensionLabel, out _, out tensionFillImage, out _, includeMarker: false);

        // Sub-hint footer
        subHintText = CreateText(
            panelRoot.transform, "SubHint", "",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 15f), new Vector2(440f, 20f),
            12f, FontStyles.Normal, TextAlignmentOptions.Center, new Color(0.76f, 0.82f, 0.88f, 0.92f),
            autoSizeMin: 10f, autoSizeMax: 12.5f);

        panelRoot.SetActive(false);
    }

    private static GameObject CreateGaugeRow(
        Transform parent,
        string name,
        float posY,
        out TextMeshProUGUI label,
        out RectTransform trackRect,
        out Image fillImage,
        out RectTransform markerRect,
        bool includeMarker)
    {
        GameObject row = new GameObject(name);
        row.transform.SetParent(parent, false);
        RectTransform rowRt = row.AddComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 1f);
        rowRt.anchorMax = new Vector2(0.5f, 1f);
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.anchoredPosition = new Vector2(0f, posY);
        rowRt.sizeDelta = new Vector2(432f, 22f);

        label = CreateText(
            row.transform, "Label", "",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(62f, 0f), new Vector2(124f, 20f),
            11.5f, FontStyles.Bold, TextAlignmentOptions.Left, new Color(0.84f, 0.89f, 0.94f, 0.95f),
            autoSizeMin: 9.5f, autoSizeMax: 12f);

        GameObject track = new GameObject("Track");
        track.transform.SetParent(row.transform, false);
        trackRect = track.AddComponent<RectTransform>();
        trackRect.anchorMin = new Vector2(0f, 0.5f);
        trackRect.anchorMax = new Vector2(1f, 0.5f);
        trackRect.pivot = new Vector2(0.5f, 0.5f);
        trackRect.offsetMin = new Vector2(128f, -7f);
        trackRect.offsetMax = new Vector2(-4f, 7f);

        Image trackBg = track.AddComponent<Image>();
        if (BlackwaterUITheme.ProgressBg != null)
        {
            BlackwaterUITheme.ApplySlicedSprite(trackBg, BlackwaterUITheme.ProgressBg, new Color(0.75f, 0.80f, 0.84f, 0.96f));
        }
        else
        {
            trackBg.color = new Color(0.12f, 0.16f, 0.22f, 0.95f);
        }
        trackBg.raycastTarget = false;

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(track.transform, false);
        RectTransform fillRt = fill.AddComponent<RectTransform>();
        fillRt.anchorMin = new Vector2(0f, 0f);
        fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.pivot = new Vector2(0f, 0.5f);
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);
        fillImage = fill.AddComponent<Image>();
        if (BlackwaterUITheme.ProgressFill != null)
        {
            BlackwaterUITheme.ApplySlicedSprite(fillImage, BlackwaterUITheme.ProgressFill, new Color(0.26f, 0.78f, 0.85f, 1f));
        }
        else
        {
            fillImage.color = new Color(0.26f, 0.78f, 0.85f, 1f);
        }
        fillImage.raycastTarget = false;

        markerRect = null;
        if (includeMarker)
        {
            GameObject marker = new GameObject("Marker");
            marker.transform.SetParent(track.transform, false);
            markerRect = marker.AddComponent<RectTransform>();
            markerRect.anchorMin = new Vector2(0f, 0.5f);
            markerRect.anchorMax = new Vector2(0f, 0.5f);
            markerRect.pivot = new Vector2(0.5f, 0.5f);
            markerRect.anchoredPosition = Vector2.zero;
            markerRect.sizeDelta = new Vector2(10f, 18f);
            Image markerImg = marker.AddComponent<Image>();
            markerImg.color = Color.white;
            markerImg.raycastTarget = false;
            marker.SetActive(false);
        }

        return row;
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string name,
        string content,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pos,
        Vector2 size,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color,
        float autoSizeMin = 10f,
        float autoSizeMax = 16f)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = autoSizeMin;
        tmp.fontSizeMax = autoSizeMax;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.outlineWidth = 0.18f;
        tmp.outlineColor = new Color32(8, 12, 16, 220);
        tmp.raycastTarget = false;
        return tmp;
    }

    public void Hide()
    {
        if (panelRoot != null && panelRoot.activeSelf)
        {
            panelRoot.SetActive(false);
        }
    }

    public void ShowCharging(float power01, float estimatedDistanceMeters, bool isAimingAtWater)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        panelRect.sizeDelta = new Vector2(468f, 96f);
        panelRect.anchoredPosition = baseAnchoredPos;

        Color accent = isAimingAtWater
            ? Color.Lerp(new Color(0.24f, 0.76f, 0.88f, 1f), new Color(0.96f, 0.78f, 0.24f, 1f), power01)
            : new Color(0.88f, 0.30f, 0.26f, 1f);

        borderAccent.color = accent;
        headerText.text = isAimingAtWater
            ? $"CASTING  —  {estimatedDistanceMeters:F1}m  (WATER)"
            : "AIM OVER OPEN WATER";
        headerText.color = isAimingAtWater ? new Color(0.88f, 0.97f, 1f, 1f) : new Color(1f, 0.56f, 0.48f, 1f);

        primaryRow.SetActive(true);
        tensionRow.SetActive(false);
        primaryLabel.text = "CAST POWER";
        SetFill(primaryFillImage, power01, accent);
        if (fishMarkerRect != null) fishMarkerRect.gameObject.SetActive(false);

        bool showHint = InsanityManager.Instance == null || InsanityManager.Instance.IsTutorialEnabled;
        subHintText.gameObject.SetActive(showHint);
        subHintText.text = "Release [LMB] to Cast   |   [RMB] Cancel";
    }

    public void ShowWaiting(bool isNibbling)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        bool showHint = InsanityManager.Instance == null || InsanityManager.Instance.IsTutorialEnabled;
        panelRect.sizeDelta = new Vector2(410f, showHint ? 66f : 44f);
        panelRect.anchoredPosition = baseAnchoredPos;

        primaryRow.SetActive(false);
        tensionRow.SetActive(false);

        subHintText.gameObject.SetActive(showHint);
        if (isNibbling)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
            Color nibbleCol = Color.Lerp(new Color(0.92f, 0.78f, 0.36f, 1f), Color.white, pulse * 0.45f);
            borderAccent.color = nibbleCol;
            headerText.text = "... SOMETHING NIBBLED ...";
            headerText.color = nibbleCol;
            subHintText.text = "Get ready to strike on the bite!";
        }
        else
        {
            borderAccent.color = new Color(0.28f, 0.60f, 0.76f, 0.85f);
            headerText.text = "WAITING FOR A BITE...";
            headerText.color = new Color(0.84f, 0.92f, 0.96f, 0.95f);
            subHintText.text = "Watch the bobber   |   [RMB] Reel In";
        }
    }

    public void ShowBiteAlert(float remainingNormalized, FishRarity rarity = FishRarity.Common, bool isLeviathan = false)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        panelRect.sizeDelta = new Vector2(468f, 98f);

        float pulseSpeed = rarity == FishRarity.Mythic ? 30f : 22f;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        float shakeMag = rarity == FishRarity.Mythic ? 5.8f : (rarity == FishRarity.Rare ? 4.4f : 3.2f);
        float shakeX = Mathf.Sin(Time.time * 46f) * shakeMag;
        panelRect.anchoredPosition = baseAnchoredPos + new Vector2(shakeX, 0f);

        Color alertCol;
        if (rarity == FishRarity.Mythic)
        {
            alertCol = Color.Lerp(new Color(1f, 0.72f, 0.14f, 1f), new Color(1f, 0.96f, 0.68f, 1f), pulse);
            headerText.text = isLeviathan
                ? "*  SOMETHING COLOSSAL BIT — STRIKE [LMB]  *"
                : "*  MYTHIC BITE! CLICK [LMB] TO HOOK!  *";
            primaryLabel.text = "MYTHIC STRIKE";
        }
        else if (rarity == FishRarity.Rare)
        {
            alertCol = Color.Lerp(new Color(0.29f, 0.72f, 1f, 1f), Color.white, pulse * 0.45f);
            headerText.text = "!  RARE BITE — CLICK [LMB] TO HOOK  !";
            primaryLabel.text = "RARE STRIKE";
        }
        else
        {
            alertCol = Color.Lerp(new Color(1f, 0.78f, 0.16f, 1f), new Color(1f, 0.28f, 0.18f, 1f), pulse);
            headerText.text = "!  FISH ON — CLICK [LMB] TO HOOK  !";
            primaryLabel.text = "STRIKE WINDOW";
        }

        borderAccent.color = alertCol;
        headerText.color = alertCol;

        primaryRow.SetActive(true);
        tensionRow.SetActive(false);
        SetFill(primaryFillImage, remainingNormalized, Color.Lerp(new Color(0.95f, 0.22f, 0.18f, 1f), alertCol, remainingNormalized));
        if (fishMarkerRect != null) fishMarkerRect.gameObject.SetActive(false);

        bool showHint = rarity == FishRarity.Mythic || InsanityManager.Instance == null || InsanityManager.Instance.IsTutorialEnabled;
        subHintText.gameObject.SetActive(showHint);
        subHintText.text = rarity == FishRarity.Mythic
            ? "HOLD FAST! Brace for a brutal legendary fight — Click [LMB] NOW!"
            : "Click or Hold [LMB] NOW before it slips away!";
    }

    public void ShowReeling(
        float catchProgress01,
        float tension01,
        bool isThrashing,
        bool isReelingInput,
        FishRarity rarity = FishRarity.Common,
        bool isLeviathan = false)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        panelRect.sizeDelta = new Vector2(468f, 134f);

        float rarityShakeBoost = rarity == FishRarity.Mythic ? 1.75f : (rarity == FishRarity.Rare ? 1.25f : 1.0f);
        float shakeAmp = tension01 > 0.72f
            ? (tension01 - 0.62f) * 16f * rarityShakeBoost
            : (isThrashing && isReelingInput ? 3.2f * rarityShakeBoost : (rarity == FishRarity.Mythic && isThrashing ? 2.2f : 0f));
        Vector2 shake = shakeAmp > 0.05f
            ? new Vector2(Mathf.Sin(Time.time * 56f) * shakeAmp, Mathf.Cos(Time.time * 49f) * shakeAmp * 0.45f)
            : Vector2.zero;
        panelRect.anchoredPosition = baseAnchoredPos + shake;

        string tierPrefix = rarity == FishRarity.Mythic
            ? (isLeviathan ? "* LEVIATHAN *" : "* MYTHIC *")
            : (rarity == FishRarity.Rare ? "[RARE]" : "");

        Color stateCol;
        if (tension01 >= 0.78f)
        {
            float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * 28f);
            stateCol = Color.Lerp(new Color(1f, 0.24f, 0.18f, 1f), Color.white, flash * 0.35f);
            headerText.text = "!  LINE ABOUT TO SNAP — RELEASE [LMB]  !";
        }
        else if (isThrashing)
        {
            stateCol = rarity == FishRarity.Mythic
                ? new Color(1f, 0.44f, 0.16f, 1f)
                : new Color(1f, 0.58f, 0.20f, 1f);
            headerText.text = string.IsNullOrEmpty(tierPrefix)
                ? "!  FISH THRASHING — EASE OFF [LMB]  !"
                : $"{tierPrefix} SURGING — EASE OFF [LMB]!";
        }
        else
        {
            stateCol = rarity == FishRarity.Mythic
                ? new Color(1f, 0.76f, 0.20f, 1f)
                : (rarity == FishRarity.Rare ? new Color(0.32f, 0.76f, 1f, 1f) : new Color(0.28f, 0.88f, 0.68f, 1f));
            if (rarity == FishRarity.Mythic)
            {
                headerText.text = isReelingInput
                    ? $"{tierPrefix} — HEAVING HEAVY WEIGHT!"
                    : $"{tierPrefix} TIRED — HOLD OR TAP [LMB]!";
            }
            else if (rarity == FishRarity.Rare)
            {
                headerText.text = isReelingInput
                    ? "[RARE] REELING IN HEAVY CATCH..."
                    : "[RARE] CALM — HOLD [LMB] TO REEL!";
            }
            else
            {
                headerText.text = isReelingInput ? "REELING IN..." : "FISH TIRED — HOLD [LMB] TO REEL!";
            }
        }

        borderAccent.color = stateCol;
        headerText.color = stateCol;

        // Row 1: Catch Distance Progress
        primaryRow.SetActive(true);
        primaryLabel.text = rarity == FishRarity.Mythic
            ? $"HAUL  {Mathf.RoundToInt(catchProgress01 * 100f)}%"
            : $"REEL  {Mathf.RoundToInt(catchProgress01 * 100f)}%";
        Color barCol = rarity == FishRarity.Mythic
            ? new Color(1f, 0.72f, 0.18f, 1f)
            : (rarity == FishRarity.Rare ? new Color(0.28f, 0.70f, 1f, 1f) : new Color(0.24f, 0.80f, 0.72f, 1f));
        SetFill(primaryFillImage, catchProgress01, barCol);
        if (fishMarkerRect != null)
        {
            fishMarkerRect.gameObject.SetActive(true);
            float clamped = Mathf.Clamp01(catchProgress01);
            fishMarkerRect.anchorMin = new Vector2(clamped, 0.5f);
            fishMarkerRect.anchorMax = new Vector2(clamped, 0.5f);
            fishMarkerRect.anchoredPosition = Vector2.zero;
        }

        // Row 2: Line Tension
        tensionRow.SetActive(true);
        tensionLabel.text = $"TENSION  {Mathf.RoundToInt(tension01 * 100f)}%";
        Color tensionCol = tension01 < 0.5f
            ? Color.Lerp(new Color(0.22f, 0.78f, 0.66f, 1f), new Color(0.95f, 0.78f, 0.20f, 1f), tension01 * 2f)
            : Color.Lerp(new Color(0.95f, 0.78f, 0.20f, 1f), new Color(0.98f, 0.20f, 0.18f, 1f), (tension01 - 0.5f) * 2f);
        SetFill(tensionFillImage, tension01, tensionCol);

        bool showHint = rarity == FishRarity.Mythic || InsanityManager.Instance == null || InsanityManager.Instance.IsTutorialEnabled;
        subHintText.gameObject.SetActive(showHint);
        if (rarity == FishRarity.Mythic)
        {
            subHintText.text = isThrashing
                ? "RELEASE [LMB] NOW! Mythic thrashing snaps lines rapidly!"
                : "Hold & tap [LMB] during calm windows to drag this monster up!";
        }
        else
        {
            subHintText.text = isThrashing
                ? "Release [LMB] while thrashing to prevent line snap"
                : "Hold [LMB] to haul the fish in   |   Release to cool tension";
        }
    }

    public void ShowBossBiteAlert(float remainingNormalized)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        panelRect.sizeDelta = new Vector2(476f, 98f);

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 28f);
        float shakeX = Mathf.Sin(Time.time * 58f) * 5.5f;
        float shakeY = Mathf.Cos(Time.time * 51f) * 2.2f;
        panelRect.anchoredPosition = baseAnchoredPos + new Vector2(shakeX, shakeY);

        Color alertCol = Color.Lerp(new Color(1f, 0.22f, 0.18f, 1f), new Color(1f, 0.85f, 0.45f, 1f), pulse);
        borderAccent.color = alertCol;
        headerText.text = "!  SOMETHING MASSIVE BIT — CLICK [LMB]  !";
        headerText.color = alertCol;

        primaryRow.SetActive(true);
        tensionRow.SetActive(false);
        primaryLabel.text = "DEEP BITE";
        SetFill(primaryFillImage, remainingNormalized, Color.Lerp(new Color(0.85f, 0.08f, 0.10f, 1f), new Color(1f, 0.45f, 0.22f, 1f), remainingNormalized));
        if (fishMarkerRect != null) fishMarkerRect.gameObject.SetActive(false);

        subHintText.gameObject.SetActive(true);
        subHintText.text = "The water turns dead silent... Click [LMB] to set the hook!";
    }

    public void ShowBossReeling(float haulProgress01, float tension01, bool isThrashing, bool isReelingInput)
    {
        if (panelRoot == null) return;
        panelRoot.SetActive(true);
        panelRect.sizeDelta = new Vector2(476f, 134f);

        float shakeAmp = tension01 > 0.65f
            ? (tension01 - 0.55f) * 18f
            : (isThrashing ? (isReelingInput ? 7.5f : 3.2f) : (isReelingInput ? 1.8f : 0.8f));
        Vector2 shake = new Vector2(Mathf.Sin(Time.time * 60f) * shakeAmp, Mathf.Cos(Time.time * 53f) * shakeAmp * 0.5f);
        panelRect.anchoredPosition = baseAnchoredPos + shake;

        Color stateCol;
        if (tension01 >= 0.76f)
        {
            float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * 30f);
            stateCol = Color.Lerp(new Color(1f, 0.14f, 0.14f, 1f), Color.white, flash * 0.45f);
            headerText.text = "!  LINE SNAPPING — RELEASE [LMB] NOW  !";
        }
        else if (isThrashing)
        {
            stateCol = new Color(1f, 0.34f, 0.18f, 1f);
            headerText.text = "!  IT'S PULLING UNDER — EASE OFF [LMB]  !";
        }
        else
        {
            stateCol = new Color(0.98f, 0.74f, 0.28f, 1f);
            headerText.text = isReelingInput ? "HEAVING FROM THE DEEP..." : "PULL IT UP — HOLD OR TAP [LMB]!";
        }

        borderAccent.color = stateCol;
        headerText.color = stateCol;

        // Row 1: Deep Haul Progress
        primaryRow.SetActive(true);
        primaryLabel.text = $"DEEP HAUL  {Mathf.RoundToInt(haulProgress01 * 100f)}%";
        SetFill(primaryFillImage, haulProgress01, Color.Lerp(new Color(0.75f, 0.18f, 0.22f, 1f), new Color(1f, 0.62f, 0.22f, 1f), haulProgress01));
        if (fishMarkerRect != null)
        {
            fishMarkerRect.gameObject.SetActive(true);
            float clamped = Mathf.Clamp01(haulProgress01);
            fishMarkerRect.anchorMin = new Vector2(clamped, 0.5f);
            fishMarkerRect.anchorMax = new Vector2(clamped, 0.5f);
            fishMarkerRect.anchoredPosition = Vector2.zero;
        }

        // Row 2: Line Tension
        tensionRow.SetActive(true);
        tensionLabel.text = $"TENSION  {Mathf.RoundToInt(tension01 * 100f)}%";
        Color tensionCol = tension01 < 0.45f
            ? Color.Lerp(new Color(0.82f, 0.62f, 0.22f, 1f), new Color(1f, 0.45f, 0.18f, 1f), tension01 / 0.45f)
            : Color.Lerp(new Color(1f, 0.45f, 0.18f, 1f), new Color(1f, 0.10f, 0.12f, 1f), (tension01 - 0.45f) / 0.55f);
        SetFill(tensionFillImage, tension01, tensionCol);

        subHintText.gameObject.SetActive(true);
        subHintText.text = isThrashing
            ? "Release [LMB] while it surges violently, or the line will snap!"
            : "Hold or rapidly tap [LMB] to drag whatever is down there to the surface!";
    }

    private static void SetFill(Image fill, float value01, Color color)
    {
        if (fill == null) return;
        RectTransform rt = fill.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(Mathf.Clamp01(value01), 1f);
        rt.offsetMin = new Vector2(2f, 2f);
        rt.offsetMax = new Vector2(-2f, -2f);
        fill.color = color;
    }
}
