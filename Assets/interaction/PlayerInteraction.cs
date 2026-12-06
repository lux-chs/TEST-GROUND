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
    private bool isPickingUpItem;

    void Start()
    {
        // Permanently disable legacy center-screen pickup text; prompts render cleanly in the bottom HUD bar
        if (promptRoot != null) promptRoot.SetActive(false);
    }

    void Update()
    {
        if (promptRoot != null && promptRoot.activeSelf) promptRoot.SetActive(false);

        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            ClearCurrentTarget();
            return;
        }

        if (isPickingUpItem || PlayerCarryPickupAnimator.IsPlayerPickingUp)
        {
            return;
        }

        // Boat controls use [C] for Helm / Deck Walk, so [F] works everywhere including aboard the boat!
        FindClosestItem();

        if (currentTarget != null && Input.GetKeyDown(KeyCode.F) && BlackwaterInputGuard.TryConsumePickup())
        {
            PickupTarget();
        }
    }

    private void ClearCurrentTarget()
    {
        if (currentTarget != null)
        {
            currentTarget.SetHighlight(false);
            currentTarget = null;
        }
        SetUI(false, "");
    }

    private void FindClosestItem()
    {
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        float searchRadius = aboardBoat ? Mathf.Max(interactionRadius, 4.25f) : interactionRadius;
        Collider[] hits = Physics.OverlapSphere(transform.position, searchRadius, itemLayer, QueryTriggerInteraction.Collide);
        InteractableItem bestItem = null;
        float bestDistance = Mathf.Infinity;

        foreach (var hit in hits)
        {
            // Search this object and any parent
            InteractableItem item = hit.GetComponentInParent<InteractableItem>();
            if (item != null)
            {
                // When aboard the boat, prefer items resting on/bound to the boat or within direct reach
                if (aboardBoat && !item.transform.IsChildOf(BoatController.ActiveBoat.transform)
                    && Vector3.Distance(transform.position, item.transform.position) > interactionRadius)
                {
                    continue;
                }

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
        if (currentTarget == null || isPickingUpItem) return;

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

        if (!HotbarManager.IsItemUnlocked(data))
        {
            DeadweightHUD.Instance?.ShowNotification($"{data.itemName} is not unlocked yet.", 2.2f);
            return;
        }

        InteractableItem targetItem = currentTarget;
        Vector3 targetPos = targetItem.transform.position;
        currentTarget = null;
        targetItem.SetHighlight(false);
        SetUI(false, "");

        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        PlayerCarryPickupAnimator animDriver = aboardBoat ? null : PlayerCarryPickupAnimator.GetOrAdd(transform);
        if (animDriver != null)
        {
            isPickingUpItem = true;
            bool started = animDriver.PlayPickupSequence(
                targetPos,
                grabDelay: 0.24f,
                recoveryDuration: 0.12f,
                onGrabMoment: () =>
                {
                    if (targetItem != null && hotbar.AddItem(data))
                    {
                        targetItem.Pickup();
                    }
                },
                onFinished: () =>
                {
                    isPickingUpItem = false;
                });

            if (!started)
            {
                isPickingUpItem = false;
                if (hotbar.AddItem(data)) targetItem.Pickup();
            }
        }
        else
        {
            if (hotbar.AddItem(data)) targetItem.Pickup();
        }
    }

    private void SetUI(bool visible, string itemName)
    {
        if (promptRoot != null)
        {
            promptRoot.SetActive(false);
        }

        if (visible && !string.IsNullOrEmpty(itemName))
        {
            DeadweightHUD.Instance?.ShowPickupPrompt($"[F] Pick up {itemName}");
        }
        else
        {
            DeadweightHUD.Instance?.HidePickupPrompt();
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}