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
        transform.localScale = initialScale;
        ApplyBaseColor();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        lastEventSystemClickFrame = Time.frameCount;
    }

    void LateUpdate()
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
        if (button == null) button = GetComponent<Button>();
        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;

        bool interactable = button == null || button.interactable;
        bool hovered = interactable && IsMouseInside();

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

public class UISliderDirectControl : MonoBehaviour
{
    private Slider slider;
    private RectTransform rectTransform;
    private Canvas rootCanvas;
    private bool isDragging;

    void Awake()
    {
        slider = GetComponent<Slider>();
        rectTransform = GetComponent<RectTransform>();
        rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
    }

    void OnDisable()
    {
        isDragging = false;
    }

    void LateUpdate()
    {
        if (slider == null || !slider.interactable || rectTransform == null || !gameObject.activeInHierarchy) return;
        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;

        Camera cam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        Vector2 mousePos = Input.mousePosition;

        if (Input.GetMouseButtonDown(0) && RectTransformUtility.RectangleContainsScreenPoint(rectTransform, mousePos, cam))
        {
            isDragging = true;
        }

        if (isDragging && Input.GetMouseButton(0))
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, mousePos, cam, out Vector2 localPoint))
            {
                Rect r = rectTransform.rect;
                if (r.width > 1f)
                {
                    float t = Mathf.Clamp01((localPoint.x - r.xMin) / r.width);
                    slider.value = Mathf.Lerp(slider.minValue, slider.maxValue, t);
                }
            }
        }

        if (!Input.GetMouseButton(0))
        {
            isDragging = false;
        }
    }
}
