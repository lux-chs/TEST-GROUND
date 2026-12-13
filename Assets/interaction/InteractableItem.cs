using UnityEngine;

public class InteractableItem : MonoBehaviour
{
    public ItemData itemData;
    public Color outlineColor = new Color(0.55f, 0.98f, 0.95f, 1.0f);

    private Outline outline;

    void Awake()
    {
        SetupOutline();
    }

    private void SetupOutline()
    {
        if (outline == null)
        {
            outline = GetComponent<Outline>();
            if (outline == null)
            {
                outline = gameObject.AddComponent<Outline>();
            }
        }
        outline.OutlineColor = outlineColor;
        outline.ShowOutline(false);
    }

    public void SetHighlight(bool highlight)
    {
        if (outline == null) SetupOutline();
        if (outline != null)
        {
            outline.ShowOutline(highlight);
        }
    }

    public ItemData Pickup()
    {
        SetHighlight(false);
        Destroy(gameObject);
        return itemData;
    }

    void OnDisable()
    {
        if (outline != null) outline.ShowOutline(false);
    }
}