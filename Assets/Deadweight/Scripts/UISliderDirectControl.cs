using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Allows clicking/dragging directly anywhere along a UI Slider track.
/// (Must live in its own matching .cs file so Unity serializes a valid MonoScript in builds.)
/// </summary>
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
