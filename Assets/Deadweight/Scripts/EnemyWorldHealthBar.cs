using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Clean, atmospheric world-space health bar floating above combat enemies (Shadow / Robber).
/// Billboards smoothly toward the active camera, features a smooth delayed damage-drain bar,
/// scales subtly with distance, and fades out cleanly when the enemy dies.
/// </summary>
public class EnemyWorldHealthBar : MonoBehaviour
{
    [Header("Layout")]
    public float heightOffset = 2.38f;
    public float maxVisibleDistance = 42f;
    public Vector2 barSize = new Vector2(1.18f, 0.13f);

    private Transform barRoot;
    private Canvas worldCanvas;
    private CanvasGroup canvasGroup;
    private Image fillImage;
    private Image trailImage;
    private TextMeshProUGUI labelText;

    private float targetNormalized = 1f;
    private float trailNormalized = 1f;
    private float hitFlashTimer;
    private bool isHidden;

    public void Initialize(string displayName, float currentHp, float maxHp, float customHeightOffset = -1f)
    {
        if (customHeightOffset > 0.5f) heightOffset = customHeightOffset;
        EnsureBuilt();
        if (labelText != null)
        {
            labelText.text = string.IsNullOrEmpty(displayName) ? "SHADOW" : displayName.ToUpperInvariant();
        }
        SetHealth(currentHp, maxHp, immediate: true);
        SetHidden(false);
    }

    public void SetHealth(float currentHp, float maxHp, bool immediate = false)
    {
        EnsureBuilt();
        float norm = maxHp > 0.001f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        if (!immediate && norm < targetNormalized)
        {
            hitFlashTimer = 0.22f;
        }
        targetNormalized = norm;
        if (immediate)
        {
            trailNormalized = norm;
        }
        ApplyBarValues();
    }

    public void SetHidden(bool hidden)
    {
        isHidden = hidden;
        if (barRoot != null && hidden)
        {
            barRoot.gameObject.SetActive(false);
        }
    }

    void OnDestroy()
    {
        if (barRoot != null)
        {
            Destroy(barRoot.gameObject);
        }
    }

    void LateUpdate()
    {
        if (barRoot == null) return;

        if (isHidden || BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            if (barRoot.gameObject.activeSelf) barRoot.gameObject.SetActive(false);
            return;
        }

        Camera cam = Camera.main;
        if (cam == null) return;
        if (worldCanvas != null && worldCanvas.worldCamera != cam) worldCanvas.worldCamera = cam;

        Vector3 anchorPos = transform.position + Vector3.up * heightOffset;
        float dist = Vector3.Distance(cam.transform.position, anchorPos);
        if (dist > maxVisibleDistance)
        {
            if (barRoot.gameObject.activeSelf) barRoot.gameObject.SetActive(false);
            return;
        }

        if (!barRoot.gameObject.activeSelf) barRoot.gameObject.SetActive(true);

        barRoot.position = anchorPos;
        barRoot.rotation = Quaternion.LookRotation(barRoot.position - cam.transform.position, Vector3.up);

        // Keep bar crisp and legible at both close boat range and mid-distance
        float scaleFactor = Mathf.Clamp(0.75f + dist * 0.024f, 0.74f, 1.65f);
        barRoot.localScale = Vector3.one * (0.01f * scaleFactor);

        // Distance fade near outer visibility edge
        if (canvasGroup != null)
        {
            float distFade = 1f - Mathf.InverseLerp(maxVisibleDistance * 0.78f, maxVisibleDistance, dist);
            canvasGroup.alpha = Mathf.Clamp01(distFade);
        }

        // Smooth delayed damage trail & impact flash
        if (trailNormalized > targetNormalized)
        {
            trailNormalized = Mathf.MoveTowards(trailNormalized, targetNormalized, Time.deltaTime * 0.65f);
        }
        else
        {
            trailNormalized = targetNormalized;
        }

        if (hitFlashTimer > 0f)
        {
            hitFlashTimer = Mathf.Max(0f, hitFlashTimer - Time.deltaTime);
        }

        ApplyBarValues();
    }

    private void ApplyBarValues()
    {
        if (fillImage != null)
        {
            fillImage.fillAmount = targetNormalized;
            Color healthy = new Color(0.82f, 0.14f, 0.16f, 0.96f);
            Color critical = new Color(1.0f, 0.34f, 0.12f, 0.98f);
            Color baseCol = Color.Lerp(critical, healthy, Mathf.Clamp01(targetNormalized / 0.45f));
            fillImage.color = hitFlashTimer > 0f ? Color.Lerp(baseCol, Color.white, hitFlashTimer / 0.22f * 0.65f) : baseCol;
        }
        if (trailImage != null)
        {
            trailImage.fillAmount = trailNormalized;
        }
    }

    private void EnsureBuilt()
    {
        if (barRoot != null) return;

        // Create WITH RectTransform + Canvas upfront so AddComponent<Canvas>() never replaces and destroys barRoot!
        GameObject rootObj = new GameObject("EnemyWorldHealthBar", typeof(RectTransform), typeof(Canvas));
        barRoot = rootObj.transform;
        barRoot.SetParent(transform, false);
        barRoot.localPosition = Vector3.up * heightOffset;
        barRoot.localScale = Vector3.one * 0.01f;

        worldCanvas = rootObj.GetComponent<Canvas>();
        worldCanvas.renderMode = RenderMode.WorldSpace;
        worldCanvas.worldCamera = Camera.main;
        worldCanvas.sortingOrder = 45;

        canvasGroup = rootObj.AddComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        RectTransform rootRt = rootObj.GetComponent<RectTransform>();
        float pxW = barSize.x * 100f;
        float pxH = barSize.y * 100f;
        rootRt.sizeDelta = new Vector2(pxW, pxH + 24f);

        // Enemy label above bar
        GameObject lblObj = new GameObject("EnemyLabel");
        lblObj.transform.SetParent(barRoot, false);
        RectTransform lblRt = lblObj.AddComponent<RectTransform>();
        lblRt.anchorMin = new Vector2(0f, 1f);
        lblRt.anchorMax = new Vector2(1f, 1f);
        lblRt.pivot = new Vector2(0.5f, 1f);
        lblRt.sizeDelta = new Vector2(40f, 20f);
        lblRt.anchoredPosition = new Vector2(0f, 4f);

        labelText = lblObj.AddComponent<TextMeshProUGUI>();
        labelText.text = "SHADOW";
        labelText.fontSize = 14f;
        labelText.fontStyle = FontStyles.Bold;
        labelText.alignment = TextAlignmentOptions.Center;
        labelText.color = new Color(0.95f, 0.88f, 0.84f, 0.94f);
        labelText.outlineWidth = 0.28f;
        labelText.outlineColor = new Color32(5, 4, 6, 255);
        labelText.raycastTarget = false;

        // Outer iron frame
        GameObject frameObj = new GameObject("Frame");
        frameObj.transform.SetParent(barRoot, false);
        RectTransform frameRt = frameObj.AddComponent<RectTransform>();
        frameRt.anchorMin = new Vector2(0f, 0f);
        frameRt.anchorMax = new Vector2(1f, 0f);
        frameRt.pivot = new Vector2(0.5f, 0f);
        frameRt.sizeDelta = new Vector2(0f, pxH);
        frameRt.anchoredPosition = Vector2.zero;

        Image frameBg = frameObj.AddComponent<Image>();
        frameBg.color = new Color(0.05f, 0.04f, 0.06f, 0.90f);
        frameBg.raycastTarget = false;

        UnityEngine.UI.Outline border = frameObj.AddComponent<UnityEngine.UI.Outline>();
        border.effectColor = new Color(0.45f, 0.10f, 0.12f, 0.88f);
        border.effectDistance = new Vector2(1.5f, -1.5f);

        Sprite whiteSprite = CreateSolidWhiteSprite();

        // Delayed damage trail bar
        GameObject trailObj = new GameObject("DamageTrail");
        trailObj.transform.SetParent(frameObj.transform, false);
        RectTransform trailRt = trailObj.AddComponent<RectTransform>();
        trailRt.anchorMin = Vector2.zero;
        trailRt.anchorMax = Vector2.one;
        trailRt.offsetMin = new Vector2(2f, 2f);
        trailRt.offsetMax = new Vector2(-2f, -2f);

        trailImage = trailObj.AddComponent<Image>();
        trailImage.sprite = whiteSprite;
        trailImage.type = Image.Type.Filled;
        trailImage.fillMethod = Image.FillMethod.Horizontal;
        trailImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        trailImage.color = new Color(1.0f, 0.78f, 0.42f, 0.88f);
        trailImage.raycastTarget = false;

        // Primary crimson health fill
        GameObject fillObj = new GameObject("HealthFill");
        fillObj.transform.SetParent(frameObj.transform, false);
        RectTransform fillRt = fillObj.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);

        fillImage = fillObj.AddComponent<Image>();
        fillImage.sprite = whiteSprite;
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImage.color = new Color(0.84f, 0.14f, 0.16f, 0.96f);
        fillImage.raycastTarget = false;
    }

    private static Sprite cachedWhiteSprite;
    private static Sprite CreateSolidWhiteSprite()
    {
        if (cachedWhiteSprite != null) return cachedWhiteSprite;
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        tex.Apply();
        cachedWhiteSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
        return cachedWhiteSprite;
    }
}
