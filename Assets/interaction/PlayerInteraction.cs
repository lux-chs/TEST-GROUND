using UnityEngine;
using TMPro;

public class PlayerInteraction : MonoBehaviour
{
    [Header("Detection Range")]
    public float interactionRadius = 3.5f;
    public LayerMask itemLayer = ~0; // Everything by default
    public HotbarManager hotbar;

    [Header("UI References")]
    public GameObject promptRoot;          // GameObject containing your text (e.g. PickupPrompt)
    public TextMeshProUGUI promptText;      // The actual TextMeshPro component

    private InteractableItem currentTarget;

    void Start()
    {
        if (promptRoot != null) promptRoot.SetActive(false);
    }

    void Update()
    {
        FindClosestItem();

        if (currentTarget != null && Input.GetKeyDown(KeyCode.E))
        {
            PickupTarget();
        }
    }

    private void FindClosestItem()
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, interactionRadius, itemLayer, QueryTriggerInteraction.Collide);
        InteractableItem bestItem = null;
        float bestDistance = Mathf.Infinity;

        foreach (var hit in hits)
        {
            // Search this object and any parent
            InteractableItem item = hit.GetComponentInParent<InteractableItem>();
            if (item != null)
            {
                float dist = Vector3.Distance(transform.position, item.transform.position);
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    bestItem = item;
                }
            }
        }

        // Changed target?
        if (bestItem != currentTarget)
        {
            if (currentTarget != null)
            {
                currentTarget.SetHighlight(false);
            }

            currentTarget = bestItem;

            if (currentTarget != null)
            {
                currentTarget.SetHighlight(true);
                SetUI(true, currentTarget.itemData != null ? currentTarget.itemData.itemName : "Weapon");
            }
            else
            {
                SetUI(false, "");
            }
        }
    }

    private void PickupTarget()
    {
        if (currentTarget == null) return;

        if (hotbar == null)
        {
            Debug.LogError("Hotbar reference is missing on PlayerInteraction component!");
            return;
        }

        ItemData data = currentTarget.itemData;
        if (data == null)
        {
            Debug.LogError("The weapon on floor does not have an ItemData assigned to InteractableItem!");
            return;
        }

        if (hotbar.AddItem(data))
        {
            InteractableItem toDestroy = currentTarget;
            currentTarget = null;
            SetUI(false, "");
            toDestroy.Pickup();
        }
    }

    private void SetUI(bool visible, string itemName)
    {
        if (promptRoot != null)
        {
            promptRoot.SetActive(visible);
        }

        if (promptText != null && visible)
        {
            promptText.text = $"Press [E] to pick up {itemName}";
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}