using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class UIButtonHoverFX : MonoBehaviour, IPointerClickHandler
{
    public Image targetImage;
    public Color baseColor = new Color(0.2f, 0.2f, 0.25f, 1f);
    public float hoverBrightness = 1.38f;
    public float pressBrightness = 0.74f;
    public float hoverScale = 1.04f;
    public float pressScale = 0.96f;

    private RectTransform rectTransform;
    private Canvas rootCanvas;
    private Button button;
    private Vector3 initialScale = Vector3.one;
    private bool directPressedInside;
    private bool wasHoveredLastFrame;
    private int lastEventSystemClickFrame = -1;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        button = GetComponent<Button>();
        rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
        initialScale = transform.localScale;
        if (targetImage == null) targetImage = GetComponent<Image>();
        ApplyBaseColor();
    }

    void OnEnable()
    {
        directPressedInside = false;
        wasHoveredLastFrame = false;
        transform.localScale = initialScale;
        ApplyBaseColor();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        lastEventSystemClickFrame = Time.frameCount;
        PlayButtonClickSound();
    }

    private void PlayButtonClickSound()
    {
        DeadweightAudioManager audio = DeadweightAudioManager.Instance;
        if (audio == null) return;

        string n = gameObject.name.ToLowerInvariant();
        TMPro.TextMeshProUGUI tmp = GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        string txt = tmp != null && !string.IsNullOrEmpty(tmp.text) ? tmp.text.ToLowerInvariant() : "";

        if (n.Contains("back") || n.Contains("close") || n.Contains("cancel") || n.Contains("quit")
            || txt.Contains("back") || txt.Contains("close") || txt.Contains("cancel"))
        {
            audio.PlayUi(DeadweightAudioManager.UiSfxId.Back);
        }
        else if (n.Contains("toggle") || n.Contains("fullscreen") || txt.Contains(": on") || txt.Contains(": off") || txt.Contains("windowed"))
        {
            bool turnedOn = txt.Contains(": off") || txt.Contains("windowed");
            audio.PlayUi(turnedOn ? DeadweightAudioManager.UiSfxId.ToggleOn : DeadweightAudioManager.UiSfxId.ToggleOff);
        }
        else
        {
            audio.PlayUi(DeadweightAudioManager.UiSfxId.Click);
        }
    }

    void LateUpdate()
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
        if (button == null) button = GetComponent<Button>();
        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;

        bool interactable = button == null || button.interactable;
        bool hovered = interactable && IsMouseInside();

        if (hovered && !wasHoveredLastFrame)
        {
            DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.Hover);
        }
        wasHoveredLastFrame = hovered;

        if (hovered && Input.GetMouseButtonDown(0))
        {
            directPressedInside = true;
        }

        bool isHoldingDown = directPressedInside && hovered && Input.GetMouseButton(0);

        if (directPressedInside && Input.GetMouseButtonUp(0))
        {
            directPressedInside = false;
            if (hovered && interactable && button != null && Time.frameCount != lastEventSystemClickFrame)
            {
                lastEventSystemClickFrame = Time.frameCount;
                PlayButtonClickSound();
                button.onClick.Invoke();
            }
        }
        else if (!Input.GetMouseButton(0))
        {
            directPressedInside = false;
        }

        // Visual feedback driven directly by mouse position
        Vector3 desiredScale = isHoldingDown ? initialScale * pressScale
                             : hovered ? initialScale * hoverScale
                             : initialScale;
        transform.localScale = Vector3.Lerp(transform.localScale, desiredScale, Time.unscaledDeltaTime * 18f);

        if (!interactable)
        {
            if (targetImage != null)
            {
                targetImage.color = new Color(baseColor.r * 0.5f, baseColor.g * 0.5f, baseColor.b * 0.5f, 0.55f);
            }
        }
        else if (isHoldingDown)
        {
            ApplyMultipliedColor(pressBrightness, 0f);
        }
        else if (hovered)
        {
            ApplyMultipliedColor(hoverBrightness, 0.08f);
        }
        else
        {
            ApplyBaseColor();
        }
    }

    private bool IsMouseInside()
    {
        if (rectTransform == null || !gameObject.activeInHierarchy) return false;
        Camera cam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;
        return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, Input.mousePosition, cam);
    }

    public void SetBaseColor(Color c)
    {
        baseColor = c;
    }

    private void ApplyBaseColor()
    {
        if (targetImage != null) targetImage.color = baseColor;
    }

    private void ApplyMultipliedColor(float factor, float additive)
    {
        if (targetImage == null) return;
        targetImage.color = new Color(
            Mathf.Clamp01(baseColor.r * factor + additive),
            Mathf.Clamp01(baseColor.g * factor + additive),
            Mathf.Clamp01(baseColor.b * factor + additive),
            baseColor.a
        );
    }
}
