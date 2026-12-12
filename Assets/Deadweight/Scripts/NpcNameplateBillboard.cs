using TMPro;
using UnityEngine;

/// <summary>
/// Legacy world-space nameplate controller.
/// World-space floating interactable text has been replaced by interactable Outline highlights
/// and the centered HUD prompt, so any legacy 3D nameplate component hides itself cleanly.
/// </summary>
public class NpcNameplateBillboard : MonoBehaviour
{
    void Awake()
    {
        HideLegacyWorldLabel();
    }

    void OnEnable()
    {
        HideLegacyWorldLabel();
    }

    private void HideLegacyWorldLabel()
    {
        TMP_Text label = GetComponent<TMP_Text>();
        if (label != null) label.enabled = false;
        Renderer r = GetComponent<Renderer>();
        if (r != null) r.enabled = false;
        gameObject.SetActive(false);
    }
}
