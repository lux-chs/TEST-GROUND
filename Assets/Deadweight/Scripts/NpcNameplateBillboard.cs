using TMPro;
using UnityEngine;

/// <summary>
/// Keeps NPC world-space nameplates facing the active camera cleanly,
/// and fades/hides them when the camera is very close or too far so 3D labels
/// never blow up across the HUD.
/// </summary>
public class NpcNameplateBillboard : MonoBehaviour
{
    [SerializeField] private float minVisibleDistance = 2.6f;
    [SerializeField] private float maxVisibleDistance = 16f;

    private TMP_Text label;
    private Vector3 initialScale;

    void Awake()
    {
        label = GetComponent<TMP_Text>();
        initialScale = transform.localScale;
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 toLabel = transform.position - cam.transform.position;
        float dist = toLabel.magnitude;

        if (label != null)
        {
            bool visible = dist >= minVisibleDistance && dist <= maxVisibleDistance && !BlackwaterInputGuard.IsUiBlockingGameplay;
            if (label.enabled != visible) label.enabled = visible;
            if (!visible) return;

            // Keep nameplate subtle and readable instead of ballooning at close range
            float scaleFactor = Mathf.Clamp(dist / 7.5f, 0.55f, 1.0f);
            transform.localScale = initialScale * scaleFactor;
        }

        Vector3 dir = toLabel;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(dir);
        }
    }
}
