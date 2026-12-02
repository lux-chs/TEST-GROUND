using System;
using UnityEngine;
using UnityEngine.UI;

public class HotbarManager : MonoBehaviour
{
    [Header("Hotbar Configuration")]
    public int slotCount = 4;
    public Image[] slotIcons;                // Assign child 'Icon' images inside Slot_0 to Slot_3
    public RectTransform[] slotRects;        // Assign Slot_0, Slot_1, Slot_2, Slot_3
    public RectTransform selectionIndicator; // Assign SelectionIndicator (child of Canvas)
    public Transform handTransform;          // WeaponSocket on right hand
    public Transform dropPoint;              // DropPoint on player

    [Header("Starting Loadout (Slot_0 = Rod, Slot_1 = Rifle)")]
    public ItemData[] startingItems;
    public bool createPlaceholderIfEmpty = true;

    private ItemData[] slots;
    private int activeSlotIndex = 0;
    private GameObject currentEquippedInstance;
    private bool initializedLoadout = false;

    public int ActiveSlotIndex => activeSlotIndex;
    public GameObject CurrentEquippedInstance => currentEquippedInstance;
    public ItemData ActiveItem => (slots != null && activeSlotIndex >= 0 && activeSlotIndex < slots.Length) ? slots[activeSlotIndex] : null;

    public event Action<int, ItemData> OnSlotChanged;

    void Awake()
    {
        slots = new ItemData[slotCount];
    }

    void Start()
    {
        EnsureLoadoutInitialized();
        SelectSlot(activeSlotIndex);
        UpdateUI();
    }

    private void EnsureLoadoutInitialized()
    {
        if (initializedLoadout) return;
        initializedLoadout = true;
        PopulateStartingLoadout();
    }

    private void PopulateStartingLoadout()
    {
        if (startingItems != null && startingItems.Length > 0)
        {
            for (int i = 0; i < Mathf.Min(startingItems.Length, slotCount); i++)
            {
                if (startingItems[i] != null)
                {
                    slots[i] = startingItems[i];
                }
            }
        }

        if (!createPlaceholderIfEmpty) return;

        // Ensure Slot 0 has a Fishing Rod fallback if unassigned
        if (slots[0] == null)
        {
            slots[0] = CreateRuntimePlaceholderItem("Fishing Rod", ItemType.FishingRod);
        }

        // Ensure Slot 1 has a Rifle fallback if unassigned
        if (slotCount > 1 && slots[1] == null)
        {
            slots[1] = CreateRuntimePlaceholderItem("Rifle", ItemType.Rifle);
        }
    }

    private ItemData CreateRuntimePlaceholderItem(string itemName, ItemType type)
    {
        ItemData data = ScriptableObject.CreateInstance<ItemData>();
        data.itemName = itemName;
        data.itemType = type;
        return data;
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;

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
        if (item == null) return false;

        // Place directly into active slot if empty
        if (slots[activeSlotIndex] == null)
        {
            slots[activeSlotIndex] = item;
            EquipItem(item);
            UpdateUI();
            OnSlotChanged?.Invoke(activeSlotIndex, item);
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
        EnsureLoadoutInitialized();
        if (index < 0 || index >= slotCount) return;

        activeSlotIndex = index;
        EquipItem(slots[activeSlotIndex]);
        UpdateUI();
        OnSlotChanged?.Invoke(activeSlotIndex, slots[activeSlotIndex]);
    }

    private void EquipItem(ItemData item)
    {
        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (item == null || handTransform == null) return;

        if (item.equippedPrefab != null)
        {
            currentEquippedInstance = Instantiate(item.equippedPrefab, handTransform);
            currentEquippedInstance.transform.localPosition = item.equippedLocalPosition;
            currentEquippedInstance.transform.localRotation = Quaternion.Euler(item.equippedLocalEulerAngles);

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
        else if (createPlaceholderIfEmpty)
        {
            currentEquippedInstance = CreatePlaceholderVisual(item.itemType, handTransform);
        }
    }

    private GameObject CreatePlaceholderVisual(ItemType type, Transform parent)
    {
        if (type == ItemType.FishingRod)
        {
            GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rod.name = "Placeholder_FishingRod";
            Destroy(rod.GetComponent<Collider>());
            rod.transform.SetParent(parent, false);
            rod.transform.localScale = new Vector3(0.03f, 0.9f, 0.03f);
            rod.transform.localPosition = new Vector3(0f, 0.45f, 0.35f);
            rod.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
            return rod;
        }

        if (type == ItemType.Rifle)
        {
            GameObject rifle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rifle.name = "Placeholder_Rifle";
            Destroy(rifle.GetComponent<Collider>());
            rifle.transform.SetParent(parent, false);
            rifle.transform.localScale = new Vector3(0.08f, 0.14f, 0.85f);
            rifle.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            rifle.transform.localRotation = Quaternion.identity;
            return rifle;
        }

        if (type == ItemType.Fish)
        {
            // Mini held fish displayed in hand
            GameObject fishRoot = new GameObject("Held_Fish");
            fishRoot.transform.SetParent(parent, false);
            fishRoot.transform.localPosition = new Vector3(0.08f, -0.05f, 0.30f);
            fishRoot.transform.localRotation = Quaternion.Euler(0f, 90f, 90f);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "FishBody";
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(fishRoot.transform, false);
            body.transform.localScale = new Vector3(0.06f, 0.14f, 0.05f);
            body.GetComponent<Renderer>().material.color = new Color(0.38f, 0.65f, 0.78f);

            return fishRoot;
        }

        return null;
    }

    private Vector3 GetDropSpawnPosition()
    {
        if (dropPoint != null) return dropPoint.position;
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            return player.transform.position + player.transform.forward * 1.5f + Vector3.up * 0.6f;
        }
        return transform.position + transform.forward * 1.5f + Vector3.up * 0.5f;
    }

    public void DropActiveItem()
    {
        if (slots[activeSlotIndex] == null) return;

        ItemData itemToDrop = slots[activeSlotIndex];
        int interactableLayer = LayerMask.NameToLayer("Interactable");

        // Don't allow dropping essential tools without a world prefab defined
        // so the player can never permanently lose the rod or rifle.
        if (itemToDrop.worldPrefab == null &&
            (itemToDrop.itemType == ItemType.FishingRod || itemToDrop.itemType == ItemType.Rifle))
        {
            // Build a runtime world-object for the item so it can be picked back up
            Vector3 spawnPos = GetDropSpawnPosition();

            GameObject dropped = BuildDroppedItemVisual(itemToDrop, spawnPos);
            if (dropped != null)
            {
                if (interactableLayer != -1)
                {
                    SetLayerRecursively(dropped, interactableLayer);
                }

                // Generous trigger collider so PlayerInteraction OverlapSphere always detects it
                SphereCollider pickupTrig = dropped.AddComponent<SphereCollider>();
                pickupTrig.isTrigger = true;
                pickupTrig.radius = 0.65f;

                InteractableItem interactable = dropped.AddComponent<InteractableItem>();
                interactable.itemData = itemToDrop;
            }

            slots[activeSlotIndex] = null;
            if (currentEquippedInstance != null) { Destroy(currentEquippedInstance); currentEquippedInstance = null; }
            UpdateUI();
            OnSlotChanged?.Invoke(activeSlotIndex, null);
            return;
        }

        slots[activeSlotIndex] = null;

        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (itemToDrop.worldPrefab != null)
        {
            Vector3 spawnPos = GetDropSpawnPosition();
            Quaternion spawnRot = dropPoint != null ? dropPoint.rotation : Quaternion.identity;

            GameObject dropped = Instantiate(itemToDrop.worldPrefab, spawnPos, spawnRot);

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
        else if (itemToDrop is FishItemData)
        {
            // Drop a fish world object
            Vector3 spawnPos = GetDropSpawnPosition();
            FishItemData fish = (FishItemData)itemToDrop;
            GameObject fishObj = CaughtFishItem.CreateFishPrefab(fish.itemName, fish.weightKg, fish.isHallucination, spawnPos, Quaternion.identity);
            if (interactableLayer != -1)
            {
                SetLayerRecursively(fishObj, interactableLayer);
            }
            InteractableItem interactable = fishObj.AddComponent<InteractableItem>();
            interactable.itemData = fish;
        }

        UpdateUI();
        OnSlotChanged?.Invoke(activeSlotIndex, null);
    }

    private GameObject BuildDroppedItemVisual(ItemData item, Vector3 pos)
    {
        if (item.itemType == ItemType.FishingRod)
        {
            GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rod.name = $"Dropped_{item.itemName}";
            rod.transform.position = pos;
            rod.transform.localScale = new Vector3(0.06f, 0.75f, 0.06f);
            rod.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Renderer r = rod.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.35f, 0.22f, 0.10f);
            Collider col = rod.GetComponent<Collider>();
            if (col != null) col.isTrigger = false;
            return rod;
        }
        if (item.itemType == ItemType.Rifle)
        {
            GameObject rifle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rifle.name = $"Dropped_{item.itemName}";
            rifle.transform.position = pos;
            rifle.transform.localScale = new Vector3(0.10f, 0.14f, 0.90f);
            Renderer r = rifle.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.18f, 0.18f, 0.18f);
            return rifle;
        }
        return null;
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

            if (i < slots.Length && slots[i] != null)
            {
                if (slots[i].icon != null)
                {
                    slotIcons[i].sprite = slots[i].icon;
                    slotIcons[i].color = Color.white;
                    slotIcons[i].enabled = true;
                }
                else if (slots[i] is FishItemData fish)
                {
                    // Build a runtime texture icon for the fish slot
                    slotIcons[i].sprite  = null;
                    slotIcons[i].color   = fish.isHallucination
                        ? new Color(0.55f, 0.05f, 0.05f)
                        : new Color(0.30f, 0.65f, 0.80f);
                    slotIcons[i].enabled = true;
                }
                else
                {
                    slotIcons[i].sprite  = null;
                    slotIcons[i].enabled = false;
                }
            }
            else
            {
                slotIcons[i].sprite  = null;
                slotIcons[i].enabled = false;
            }
        }
    }
}
