using UnityEngine;
using UnityEngine.UI;

public class HotbarManager : MonoBehaviour
{
    [Header("Hotbar Configuration")]
    public int slotCount = 4;
    public Image[] slotIcons;              // Assign child 'Icon' images inside Slot_0 to Slot_3
    public RectTransform[] slotRects;      // Assign Slot_0, Slot_1, Slot_2, Slot_3
    public RectTransform selectionIndicator; // Assign SelectionIndicator (child of Canvas)
    public Transform handTransform;         // WeaponSocket on right hand
    public Transform dropPoint;             // DropPoint on player

    private ItemData[] slots;
    private int activeSlotIndex = 0;
    private GameObject currentEquippedInstance;

    void Awake()
    {
        slots = new ItemData[slotCount];
    }

    void Start()
    {
        SelectSlot(0);
        UpdateUI();
    }

    void Update()
    {
        // Mouse Scroll Wheel Navigation
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scroll, 0f))
        {
            scroll = Input.GetAxis("Mouse ScrollWheel");
        }

        if (scroll > 0.05f) // Scroll up -> Previous slot
        {
            int prev = (activeSlotIndex - 1 + slotCount) % slotCount;
            SelectSlot(prev);
        }
        else if (scroll < -0.05f) // Scroll down -> Next slot
        {
            int next = (activeSlotIndex + 1) % slotCount;
            SelectSlot(next);
        }

        // Number Keys 1 - 4
        for (int i = 0; i < slotCount; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                SelectSlot(i);
            }
        }

        // Drop item with Q
        if (Input.GetKeyDown(KeyCode.Q))
        {
            DropActiveItem();
        }
    }

    void LateUpdate()
    {
        // Keep the indicator centered directly over the active slot
        if (selectionIndicator != null && slotRects != null && activeSlotIndex < slotRects.Length)
        {
            if (slotRects[activeSlotIndex] != null)
            {
                selectionIndicator.position = slotRects[activeSlotIndex].position;
            }
        }
    }

    public bool HasItemTypeEquipped(ItemType type)
    {
        ItemData active = ActiveItem;
        return active != null && active.itemType == type;
    }

    public ItemData GetSlotItem(int index)
    {
        if (slots == null || index < 0 || index >= slots.Length) return null;
        return slots[index];
    }

    public bool RemoveItem(ItemData item)
    {
        if (item == null || slots == null) return false;

        bool removed = false;
        bool removedActiveItem = false;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != item) continue;

            slots[i] = null;
            removed = true;
            if (i == activeSlotIndex) removedActiveItem = true;
            OnSlotChanged?.Invoke(i, null);
        }

        if (!removed) return false;
        if (removedActiveItem && currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }
        UpdateUI();
        return true;
    }
    public bool AddItem(ItemData item)
    {
        // Place directly into active slot if empty
        if (slots[activeSlotIndex] == null)
        {
            slots[activeSlotIndex] = item;
            EquipItem(item);
            UpdateUI();
            return true;
        }

        // Otherwise find first open slot
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null)
            {
                slots[i] = item;
                UpdateUI();
                return true;
            }
        }

        Debug.Log("Hotbar is full!");
        return false;
    }

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= slotCount) return;

        activeSlotIndex = index;
        EquipItem(slots[activeSlotIndex]);
    }

    private void EquipItem(ItemData item)
    {
        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (item != null && item.equippedPrefab != null && handTransform != null)
        {
            currentEquippedInstance = Instantiate(item.equippedPrefab, handTransform);
            currentEquippedInstance.transform.localPosition = Vector3.zero;
            currentEquippedInstance.transform.localRotation = Quaternion.identity;

            Collider[] heldColliders = currentEquippedInstance.GetComponentsInChildren<Collider>();
            foreach (var col in heldColliders)
            {
                Destroy(col);
            }

            Rigidbody rb = currentEquippedInstance.GetComponent<Rigidbody>();
            if (rb != null)
            {
                Destroy(rb);
            }
        }
    }

    public void DropActiveItem()
    {
        if (slots[activeSlotIndex] == null) return;

        ItemData itemToDrop = slots[activeSlotIndex];
        slots[activeSlotIndex] = null;

        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (itemToDrop.worldPrefab != null)
        {
            Vector3 spawnPos = dropPoint != null ? dropPoint.position : (transform.position + transform.forward * 1.5f + Vector3.up * 0.5f);
            Quaternion spawnRot = dropPoint != null ? dropPoint.rotation : Quaternion.identity;

            GameObject dropped = Instantiate(itemToDrop.worldPrefab, spawnPos, spawnRot);

            int interactableLayer = LayerMask.NameToLayer("Interactable");
            if (interactableLayer != -1)
            {
                SetLayerRecursively(dropped, interactableLayer);
            }

            Collider col = dropped.GetComponent<Collider>();
            if (col == null)
            {
                BoxCollider box = dropped.AddComponent<BoxCollider>();
                box.size = new Vector3(0.4f, 0.4f, 1.2f);
            }

            InteractableItem interactable = dropped.GetComponent<InteractableItem>();
            if (interactable == null)
            {
                interactable = dropped.AddComponent<InteractableItem>();
            }
            interactable.itemData = itemToDrop;

            Outline outline = dropped.GetComponent<Outline>();
            if (outline == null)
            {
                outline = dropped.AddComponent<Outline>();
            }
            outline.ShowOutline(false);
        }

        UpdateUI();
    }

    private void SetLayerRecursively(GameObject obj, int newLayer)
    {
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, newLayer);
        }
    }

    private void UpdateUI()
    {
        if (slotIcons == null) return;

        for (int i = 0; i < slotIcons.Length; i++)
        {
            if (slotIcons[i] == null) continue;

            if (i < slots.Length && slots[i] != null && slots[i].icon != null)
            {
                slotIcons[i].sprite = slots[i].icon;
                slotIcons[i].color = Color.white;
                slotIcons[i].enabled = true;
            }
            else
            {
                slotIcons[i].sprite = null;
                slotIcons[i].enabled = false;
            }
        }
    }
}