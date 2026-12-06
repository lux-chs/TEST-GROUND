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
    public ItemData[] startingItems;
    [Header("Rod Hold Offset")]
    public Vector3 rodLocalPosition = Vector3.zero;
    [SerializeField] private float rodScale = 0.82f;
    [Header("Rod Grip Socket")]
    [SerializeField] private Transform rodGripSocket;
    [SerializeField] private Vector3 rodGripSocketLocalPosition;
    [SerializeField] private Vector3 rodGripSocketLocalEulerAngles;
    [Range(0f, 0.5f)]
    [Tooltip("Grip point as a fraction of rod length measured from the butt end.")]
    [SerializeField] private float rodGripPointFromBase = 0.14f;

    private ItemData[] slots;
    private int activeSlotIndex = 0;
    private GameObject currentEquippedInstance;
    private ItemData lockedRifleItem;
    private ItemData carriedCoolerItem;
    private int coolerSlotIndex = -1;
    private float nextCarryHintTime;
    private Vector3 currentRodLocalAxis = Vector3.forward;
    private float currentRodLength = 1.2f;
    private Vector3 currentRodGripPointInRod;
    private Vector3 currentRodGripTargetInSocket;
    private Quaternion currentRodBaseRotation;
    private Quaternion currentRodToCanonicalRotation = Quaternion.identity;
    private static Material cachedFishingRodMaterial;
    private BasicBehaviour playerBehaviour;
    private Animator playerAnimator;
    private FishingArmIK fishingArmIK;
    private Transform rightHandBone;
    private Transform rightMiddleBone;
    private Transform leftHandBone;
    private Transform leftMiddleBone;

    public ItemData ActiveItem => (slots != null && activeSlotIndex >= 0 && activeSlotIndex < slots.Length) ? slots[activeSlotIndex] : null;
    public GameObject CurrentEquippedInstance => currentEquippedInstance;
    public Transform RodGripSocket => rodGripSocket;
    public bool IsPlayerSprinting => (BoatController.ActiveBoat == null || !BoatController.ActiveBoat.IsPlayerAboard)
                                     && playerBehaviour != null
                                     && playerBehaviour.IsSprinting();
    public bool IsCarryingCooler => FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer;
    public event System.Action<int, ItemData> OnSlotChanged;

    public static bool IsItemUnlocked(ItemData item)
    {
        if (item == null) return true;
        if (item.itemType == ItemType.Rifle)
        {
            if (BlackwaterLoopManager.Instance != null) return BlackwaterLoopManager.Instance.gunUnlocked;
            if (InsanityManager.Instance != null) return InsanityManager.Instance.currentDay >= 3;
            return false;
        }
        return true;
    }

    public ItemData GetRifleItemDataForShowcase()
    {
        ItemData inSlot = FindSlotItemByType(ItemType.Rifle);
        if (inSlot != null) return inSlot;
        return lockedRifleItem;
    }

    void Awake()
    {
        slots = new ItemData[slotCount];
        UpgradeLegacySerializedRodDefaults();
        ResolvePlayerReferences();
    }

    private void UpgradeLegacySerializedRodDefaults()
    {
        // Upgrade older scene-serialized defaults (0.60 scale / 0.12 grip / (0, 0.02, 0.04) offset)
        // so the reworked two-handed FishingArmIK pose fits naturally without manual scene re-saves.
        if (rodScale > 0f && rodScale <= 0.65f)
        {
            rodScale = 0.82f;
        }
        if (Mathf.Abs(rodGripPointFromBase - 0.12f) < 0.005f)
        {
            rodGripPointFromBase = 0.14f;
        }
        if ((rodLocalPosition - new Vector3(0f, 0.02f, 0.04f)).sqrMagnitude < 0.0001f)
        {
            rodLocalPosition = Vector3.zero;
        }
    }

    private void ResolvePlayerReferences()
    {
        if (playerBehaviour == null)
        {
            playerBehaviour = GetComponent<BasicBehaviour>();
            if (playerBehaviour == null) playerBehaviour = GetComponentInParent<BasicBehaviour>();
            if (playerBehaviour == null) playerBehaviour = GetComponentInChildren<BasicBehaviour>();
            if (playerBehaviour == null && handTransform != null)
            {
                playerBehaviour = handTransform.GetComponentInParent<BasicBehaviour>();
            }
            if (playerBehaviour == null)
            {
                playerBehaviour = FindAnyObjectByType<BasicBehaviour>();
            }
        }

        if (playerAnimator == null)
        {
            if (playerBehaviour != null)
            {
                playerAnimator = playerBehaviour.GetComponentInChildren<Animator>();
            }
            if (playerAnimator == null && handTransform != null)
            {
                playerAnimator = handTransform.GetComponentInParent<Animator>();
            }
            if (playerAnimator == null)
            {
                FishingController fc = FindAnyObjectByType<FishingController>();
                if (fc != null) playerAnimator = fc.GetComponentInChildren<Animator>();
            }
            if (playerAnimator == null)
            {
                playerAnimator = GetComponentInChildren<Animator>();
            }
        }

        if (fishingArmIK == null && playerAnimator != null)
        {
            fishingArmIK = playerAnimator.GetComponent<FishingArmIK>();
            if (fishingArmIK == null)
            {
                fishingArmIK = playerAnimator.gameObject.AddComponent<FishingArmIK>();
            }
        }
    }

    void Start()
    {
        if (startingItems != null && startingItems.Length > 0)
        {
            // Keep Slot 1 (index 0) empty on game start: if the scene still has legacy
            // startingItems starting at index 0, shift them right by one slot automatically.
            bool shiftRightByOne = startingItems[0] != null && slotCount >= 2;
            for (int i = 0; i < startingItems.Length; i++)
            {
                if (startingItems[i] == null) continue;
                ItemData item = startingItems[i];
                if (!IsItemUnlocked(item))
                {
                    if (item.itemType == ItemType.Rifle) lockedRifleItem = item;
                    continue;
                }
                int targetSlot = shiftRightByOne ? i + 1 : i;
                if (targetSlot < 0 || targetSlot >= slotCount) continue;
                slots[targetSlot] = item;
                OnSlotChanged?.Invoke(targetSlot, slots[targetSlot]);
            }
        }
        EnsureDefaultStartingItems();
        SelectSlot(0);
        UpdateUI();
    }

    private void EnsureDefaultStartingItems()
    {
        if (slots == null || slots.Length < 3) return;

        if (FindSlotItemByType(ItemType.FishingRod) == null && slots[1] == null)
        {
            ItemData rod = ScriptableObject.CreateInstance<ItemData>();
            rod.itemName = "Old Fishing Rod";
            rod.itemType = ItemType.FishingRod;
            rod.equippedPrefab = CreatePlaceholderTool("FishingRod_Placeholder", true);
            slots[1] = rod;
            OnSlotChanged?.Invoke(1, rod);
        }

        // Preserve Rifle ItemData when locked on Days 1-2; do NOT place it in the hotbar until unlocked by story.
        if (FindSlotItemByType(ItemType.Rifle) == null && lockedRifleItem == null)
        {
            ItemData rifle = ScriptableObject.CreateInstance<ItemData>();
            rifle.itemName = "Hunting Rifle";
            rifle.itemType = ItemType.Rifle;
            rifle.icon = BlackwaterUITheme.IconPistol;
            rifle.equippedPrefab = CreatePlaceholderTool("Rifle_Placeholder", false);
            lockedRifleItem = rifle;
        }

        if (FindSlotItemByType(ItemType.Rifle) == null && lockedRifleItem != null && IsItemUnlocked(lockedRifleItem))
        {
            if (slots[2] == null)
            {
                slots[2] = lockedRifleItem;
                OnSlotChanged?.Invoke(2, lockedRifleItem);
            }
        }
    }

    /// <summary>Reveals and adds the Rifle to Slot 3 once unlocked in the story (Day 3 - Rusty Pete).</summary>
    public void UnlockRifleInHotbar(bool autoEquip = true)
    {
        if (slots == null) return;

        // Already present?
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].itemType == ItemType.Rifle)
            {
                if (autoEquip && !IsCarryingCooler) SelectSlot(i);
                else UpdateUI();
                return;
            }
        }

        if (lockedRifleItem == null)
        {
            lockedRifleItem = ScriptableObject.CreateInstance<ItemData>();
            lockedRifleItem.itemName = "Hunting Rifle";
            lockedRifleItem.itemType = ItemType.Rifle;
            lockedRifleItem.icon = BlackwaterUITheme.IconPistol;
            lockedRifleItem.equippedPrefab = CreatePlaceholderTool("Rifle_Placeholder", false);
        }
        else if (lockedRifleItem.icon == null)
        {
            lockedRifleItem.icon = BlackwaterUITheme.IconPistol;
        }

        int targetSlot = (slots.Length > 2 && slots[2] == null) ? 2 : -1;
        if (targetSlot < 0)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) { targetSlot = i; break; }
            }
        }
        if (targetSlot < 0 && slots.Length > 2) targetSlot = 2;

        if (targetSlot >= 0)
        {
            slots[targetSlot] = lockedRifleItem;
            OnSlotChanged?.Invoke(targetSlot, lockedRifleItem);
            if (autoEquip && !IsCarryingCooler)
            {
                SelectSlot(targetSlot);
            }
            else
            {
                UpdateUI();
            }
        }
    }

    /// <summary>Hides the Rifle from the hotbar while locked (Days 1-2).</summary>
    public void LockRifleInHotbar()
    {
        if (slots == null) return;
        bool changed = false;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].itemType == ItemType.Rifle)
            {
                lockedRifleItem = slots[i];
                slots[i] = null;
                OnSlotChanged?.Invoke(i, null);
                if (i == activeSlotIndex)
                {
                    activeSlotIndex = 0;
                    EquipItem(slots[0]);
                }
                changed = true;
            }
        }
        if (changed) UpdateUI();
    }

    /// <summary>Shows the Fish Cooler in the hotbar while carried, and clears it when dropped/stowed.</summary>
    public void SetCoolerCarriedInHotbar(bool carried)
    {
        if (slots == null) return;

        if (carried)
        {
            if (carriedCoolerItem == null)
            {
                carriedCoolerItem = ScriptableObject.CreateInstance<ItemData>();
                carriedCoolerItem.itemName = "Fish Cooler";
                carriedCoolerItem.itemType = ItemType.FishCooler;
                carriedCoolerItem.icon = BlackwaterUITheme.IconCooler;
            }
            else if (carriedCoolerItem.icon == null)
            {
                carriedCoolerItem.icon = BlackwaterUITheme.IconCooler;
            }

            // Clear any duplicate cooler reference first
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].itemType == ItemType.FishCooler)
                {
                    slots[i] = null;
                }
            }

            // Prefer Slot 4 (index 3), otherwise first open slot
            int preferred = slots.Length - 1;
            int chosen = (preferred >= 0 && slots[preferred] == null) ? preferred : -1;
            if (chosen < 0)
            {
                for (int i = slots.Length - 1; i >= 0; i--)
                {
                    if (slots[i] == null) { chosen = i; break; }
                }
            }
            if (chosen < 0) chosen = preferred;

            coolerSlotIndex = chosen;
            slots[coolerSlotIndex] = carriedCoolerItem;
            OnSlotChanged?.Invoke(coolerSlotIndex, carriedCoolerItem);

            activeSlotIndex = coolerSlotIndex;
            EquipItem(carriedCoolerItem); // Unequips any held weapon/rod cleanly
            UpdateUI();
        }
        else
        {
            bool wasOnCooler = coolerSlotIndex >= 0 && activeSlotIndex == coolerSlotIndex;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].itemType == ItemType.FishCooler)
                {
                    slots[i] = null;
                    OnSlotChanged?.Invoke(i, null);
                }
            }
            coolerSlotIndex = -1;

            if (wasOnCooler)
            {
                activeSlotIndex = 0;
                EquipItem(slots[0]);
            }
            UpdateUI();
        }
    }

    private static GameObject CreatePlaceholderTool(string name, bool isRod)
    {
        GameObject root = new GameObject(name);
        root.SetActive(false);

        if (isRod)
        {
            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "Shaft";
            shaft.transform.SetParent(root.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, 0.55f);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.03f, 0.65f, 0.03f);
            Destroy(shaft.GetComponent<Collider>());

            var reel = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            reel.name = "Reel";
            reel.transform.SetParent(root.transform, false);
            reel.transform.localPosition = new Vector3(0f, -0.05f, 0.15f);
            reel.transform.localScale = new Vector3(0.08f, 0.08f, 0.08f);
            Destroy(reel.GetComponent<Collider>());
        }
        else
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Stock";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0f, 0.18f);
            body.transform.localScale = new Vector3(0.06f, 0.1f, 0.45f);
            Destroy(body.GetComponent<Collider>());

            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "Barrel";
            barrel.transform.SetParent(root.transform, false);
            barrel.transform.localPosition = new Vector3(0f, 0.03f, 0.52f);
            barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            barrel.transform.localScale = new Vector3(0.03f, 0.35f, 0.03f);
            Destroy(barrel.GetComponent<Collider>());
        }

        return root;
    }

    void Update()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay) return;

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

        // Drop active item with [G] (moved off [Q] to avoid accidental drops next to [W]/[A])
        if (Input.GetKeyDown(KeyCode.G) && !PlayerCarryPickupAnimator.IsPlayerPickingUp)
        {
            if (ActiveItem != null && ActiveItem.itemType == ItemType.FishCooler)
            {
                FishBoxChest.Instance?.PlaceOnGroundInFrontOfPlayer();
                return;
            }

            FishingController fc = playerAnimator != null
                ? playerAnimator.GetComponentInParent<FishingController>()
                : FindAnyObjectByType<FishingController>();
            if (fc == null || fc.CurrentState == FishingController.FishingState.Idle)
            {
                DropActiveItem();
            }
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

        if (currentEquippedInstance != null && ActiveItem != null)
        {
            bool hideForFullBodyAnim = PlayerWaterSwimming.IsPlayerSwimming
                                       || PlayerCarryPickupAnimator.IsPlayerPickingUpOrCarrying
                                       || !IsItemUnlocked(ActiveItem)
                                       || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive);

            if (ActiveItem.itemType == ItemType.FishingRod)
            {
                bool shouldShowRod = !IsPlayerSprinting && !hideForFullBodyAnim;
                if (currentEquippedInstance.activeSelf != shouldShowRod)
                {
                    currentEquippedInstance.SetActive(shouldShowRod);
                }

                if (shouldShowRod)
                {
                    AlignRodToForward();
                }
            }
            else
            {
                bool shouldShow = !hideForFullBodyAnim;
                if (currentEquippedInstance.activeSelf != shouldShow)
                {
                    currentEquippedInstance.SetActive(shouldShow);
                }
            }
        }
    }

    public bool HasItemTypeEquipped(ItemType type)
    {
        ItemData active = ActiveItem;
        return active != null && active.itemType == type && IsItemUnlocked(active);
    }

    public ItemData GetSlotItem(int index)
    {
        if (slots == null || index < 0 || index >= slots.Length) return null;
        return slots[index];
    }

    public ItemData FindSlotItemByType(ItemType type)
    {
        if (slots == null) return null;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].itemType == type)
            {
                return slots[i];
            }
        }
        return null;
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

        // While carrying the two-handed Fish Cooler, keep the cooler slot active until set down
        if (IsCarryingCooler && coolerSlotIndex >= 0 && index != coolerSlotIndex)
        {
            activeSlotIndex = coolerSlotIndex;
            if (Time.time >= nextCarryHintTime)
            {
                nextCarryHintTime = Time.time + 2.2f;
                DeadweightHUD.Instance?.ShowNotification("Set down the Fish Cooler [X] or [G] before switching items.", 2.0f);
            }
            UpdateUI();
            return;
        }

        // Prevent equipping locked items even if somehow referenced
        if (slots != null && slots[index] != null && !IsItemUnlocked(slots[index]))
        {
            activeSlotIndex = index;
            EquipItem(null);
            UpdateUI();
            return;
        }

        activeSlotIndex = index;
        EquipItem(slots[activeSlotIndex]);
        UpdateUI();
    }

    private void EquipItem(ItemData item)
    {
        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (item == null || !IsItemUnlocked(item) || item.itemType == ItemType.FishCooler)
        {
            return;
        }

        if (item != null)
        {
            GameObject prefabToSpawn = item.equippedPrefab;
            if (prefabToSpawn == null)
            {
                if (item.itemType == ItemType.FishingRod)
                    prefabToSpawn = CreatePlaceholderTool("FishingRod_Placeholder", true);
                else if (item.itemType == ItemType.Rifle)
                    prefabToSpawn = CreatePlaceholderTool("Rifle_Placeholder", false);
            }

            if (prefabToSpawn != null)
            {
                Transform equipParent = item.itemType == ItemType.FishingRod ? EnsureRodGripSocket() : handTransform;
                if (equipParent == null) return;

                currentEquippedInstance = Instantiate(prefabToSpawn, equipParent);
                currentEquippedInstance.SetActive(true);
                if (item.itemType == ItemType.FishingRod)
                {
                    ApplyFishingRodTexture(currentEquippedInstance);
                    if (currentEquippedInstance.transform.localScale == Vector3.one && rodScale > 0f)
                    {
                        currentEquippedInstance.transform.localScale = Vector3.one * rodScale;
                    }

                    Quaternion baseRotation = Quaternion.Euler(item.equippedLocalEulerAngles);
                    GetRodGeometry(
                        currentEquippedInstance.transform,
                        out Vector3 detectedRodAxis,
                        out currentRodLength,
                        out Vector3 rodShaftCenter,
                        out Vector3 reelSideDir);
                    currentRodLocalAxis = detectedRodAxis;
                    float gripFraction = Mathf.Clamp(rodGripPointFromBase, 0f, 0.5f);
                    currentRodGripPointInRod = rodShaftCenter +
                        currentRodLocalAxis * (currentRodLength * (gripFraction - 0.5f));
                    currentRodGripTargetInSocket = rodLocalPosition + item.equippedLocalPosition;
                    currentRodBaseRotation = baseRotation;

                    Vector3 rodLocalForward = (baseRotation * currentRodLocalAxis).normalized;
                    Vector3 localUpRef;
                    if (reelSideDir.sqrMagnitude > 0.01f)
                    {
                        // Orient the spinning reel cleanly underneath the rod shaft
                        localUpRef = -(baseRotation * reelSideDir).normalized;
                    }
                    else
                    {
                        localUpRef = Mathf.Abs(Vector3.Dot(rodLocalForward, Vector3.up)) < 0.9f
                            ? Vector3.up
                            : Vector3.forward;
                    }
                    Vector3 rodLocalUp = Vector3.ProjectOnPlane(localUpRef, rodLocalForward).normalized;
                    if (rodLocalUp.sqrMagnitude < 0.001f)
                    {
                        rodLocalUp = Vector3.ProjectOnPlane(Vector3.up, rodLocalForward).normalized;
                    }
                    currentRodToCanonicalRotation = Quaternion.Inverse(Quaternion.LookRotation(rodLocalForward, rodLocalUp));

                    AlignRodToForward();

                    Transform rodTip = currentEquippedInstance.transform.Find("RodTip");
                    if (rodTip == null)
                    {
                        rodTip = new GameObject("RodTip").transform;
                        rodTip.SetParent(currentEquippedInstance.transform, false);
                    }
                    rodTip.localPosition = rodShaftCenter + currentRodLocalAxis * (currentRodLength * 0.5f);
                }
                else
                {
                    currentRodLocalAxis = Vector3.forward;
                    currentRodLength = 1.2f;
                    currentRodToCanonicalRotation = Quaternion.identity;
                    currentEquippedInstance.transform.localPosition = Vector3.zero;
                    currentEquippedInstance.transform.localRotation = Quaternion.identity;
                }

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
    }

    private Transform GetFacingTransform()
    {
        return playerAnimator != null
            ? playerAnimator.transform
            : playerBehaviour != null ? playerBehaviour.transform : transform;
    }

    private Vector3 GetRodDirection()
    {
        Transform facingTransform = GetFacingTransform();
        Vector3 playerForward = facingTransform.forward;
        playerForward.y = 0f;
        if (playerForward.sqrMagnitude < 0.0001f) playerForward = Vector3.forward;
        playerForward.Normalize();

        float rodElevation = 30f * Mathf.Deg2Rad;
        return (playerForward * Mathf.Cos(rodElevation) + Vector3.up * Mathf.Sin(rodElevation)).normalized;
    }

    private void AlignRodToForward()
    {
        if (currentEquippedInstance == null || rodGripSocket == null) return;

        if (playerAnimator == null || fishingArmIK == null)
        {
            ResolvePlayerReferences();
        }

        Transform facingTransform = GetFacingTransform();
        Vector3 playerForward = facingTransform.forward;
        playerForward.y = 0f;
        if (playerForward.sqrMagnitude < 0.0001f) playerForward = Vector3.forward;
        playerForward.Normalize();

        Vector3 targetGripWorld;
        Vector3 desiredDirection;
        Vector3 worldUpRef;

        if (fishingArmIK != null && fishingArmIK.HasActiveRodPose)
        {
            // Lock directly to the two-handed IK grip pose so the rod never flips backward over the shoulder
            // and both hands stay solidly wrapped around the handle across idle, windup, cast, and reeling.
            targetGripWorld = fishingArmIK.WorldGripPosition + facingTransform.TransformDirection(currentRodGripTargetInSocket);
            desiredDirection = fishingArmIK.WorldRodForward;
            worldUpRef = fishingArmIK.WorldRodUp;
        }
        else
        {
            Vector3 rightPalmWorld = rodGripSocket.position;
            if (rodGripSocketLocalPosition == Vector3.zero && rightHandBone != null && rightMiddleBone != null)
            {
                rightPalmWorld = Vector3.Lerp(rightHandBone.position, rightMiddleBone.position, 0.6f);
            }

            targetGripWorld = rightPalmWorld + facingTransform.TransformDirection(currentRodGripTargetInSocket);
            desiredDirection = GetRodDirection();
            worldUpRef = Mathf.Abs(Vector3.Dot(desiredDirection, Vector3.up)) < 0.95f
                ? Vector3.up
                : playerForward;
        }

        Quaternion desiredWorldRotation =
            Quaternion.LookRotation(desiredDirection, worldUpRef) * currentRodToCanonicalRotation * currentRodBaseRotation;
        currentEquippedInstance.transform.rotation = desiredWorldRotation;

        Vector3 currentGripWorld = currentEquippedInstance.transform.TransformPoint(currentRodGripPointInRod);
        currentEquippedInstance.transform.position += targetGripWorld - currentGripWorld;
    }

    private Transform EnsureRodGripSocket()
    {
        rightHandBone = null;
        rightMiddleBone = null;
        leftHandBone = null;
        leftMiddleBone = null;

        if (playerAnimator != null && playerAnimator.isHuman)
        {
            rightHandBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            rightMiddleBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            leftHandBone = playerAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            leftMiddleBone = playerAnimator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        }

        Transform socketParent = rightHandBone;
        if (socketParent == null)
        {
            Transform hierarchyRoot = handTransform != null
                ? handTransform.root
                : playerBehaviour != null ? playerBehaviour.transform : transform;
            Transform[] hierarchy = hierarchyRoot.GetComponentsInChildren<Transform>(true);
            foreach (Transform candidate in hierarchy)
            {
                if (candidate.name == "mixamorig:RightHand")
                {
                    socketParent = candidate;
                    rightHandBone = candidate;
                    break;
                }
            }
        }
        if (socketParent == null) socketParent = handTransform;
        if (socketParent == null) return null;

        if (rodGripSocket == null)
        {
            rodGripSocket = socketParent.Find("RodGripSocket");
            if (rodGripSocket == null)
            {
                rodGripSocket = new GameObject("RodGripSocket").transform;
            }
        }

        if (rodGripSocket.parent != socketParent)
        {
            rodGripSocket.SetParent(socketParent, false);
        }

        rodGripSocket.localPosition = rodGripSocketLocalPosition;
        rodGripSocket.localRotation = Quaternion.Euler(rodGripSocketLocalEulerAngles);
        return rodGripSocket;
    }

    private static void GetRodGeometry(
        Transform rodRoot,
        out Vector3 longAxis,
        out float length,
        out Vector3 shaftCenter,
        out Vector3 reelSideDir)
    {
        Renderer[] renderers = rodRoot.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = default;
        bool hasBounds = false;

        foreach (Renderer rodRenderer in renderers)
        {
            Bounds rendererBounds = rodRenderer.localBounds;
            Vector3 min = rendererBounds.min;
            Vector3 max = rendererBounds.max;
            for (int x = 0; x <= 1; x++)
            {
                for (int y = 0; y <= 1; y++)
                {
                    for (int z = 0; z <= 1; z++)
                    {
                        Vector3 corner = new Vector3(
                            x == 0 ? min.x : max.x,
                            y == 0 ? min.y : max.y,
                            z == 0 ? min.z : max.z);
                        Vector3 rootLocalCorner = rodRoot.InverseTransformPoint(
                            rodRenderer.transform.TransformPoint(corner));

                        if (!hasBounds)
                        {
                            bounds = new Bounds(rootLocalCorner, Vector3.zero);
                            hasBounds = true;
                        }
                        else
                        {
                            bounds.Encapsulate(rootLocalCorner);
                        }
                    }
                }
            }
        }

        if (!hasBounds)
        {
            longAxis = Vector3.forward;
            length = 1.2f;
            shaftCenter = Vector3.zero;
            reelSideDir = Vector3.zero;
            return;
        }

        Vector3 size = bounds.size;
        if (size.x >= size.y && size.x >= size.z)
        {
            longAxis = Vector3.right;
            length = size.x;
        }
        else if (size.y >= size.z)
        {
            longAxis = Vector3.up;
            length = size.y;
        }
        else
        {
            longAxis = Vector3.forward;
            length = size.z;
        }

        Vector3 boundsCenter = bounds.center;

        // Detect an off-axis spinning reel protrusion (e.g. Fishing_Rod.fbx where the shaft lies along origin axis
        // and the reel sticks out perpendicular to longAxis). Anchoring grip & tip to the shaft centerline keeps
        // the rod handle squarely inside the player's palm and the line attached exactly to the tip!
        Vector3 axisOriginPoint = longAxis * Vector3.Dot(boundsCenter, longAxis);
        Vector3 perpOffset = boundsCenter - axisOriginPoint;
        if (bounds.Contains(axisOriginPoint) && perpOffset.magnitude > 0.025f)
        {
            shaftCenter = axisOriginPoint;
            reelSideDir = perpOffset.normalized;
        }
        else
        {
            shaftCenter = boundsCenter;
            reelSideDir = Vector3.zero;
        }

        // Verify which end of longAxis is the thick butt/reel handle vs thin flexible tip by sampling readable mesh vertices
        float negSpread = 0f;
        float posSpread = 0f;
        int negCount = 0;
        int posCount = 0;
        float axisCenter = Vector3.Dot(shaftCenter, longAxis);
        float quarterSpan = length * 0.2f;

        foreach (MeshFilter mf in rodRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Vector3[] verts = mf.sharedMesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 localPt = rodRoot.InverseTransformPoint(mf.transform.TransformPoint(verts[i]));
                float along = Vector3.Dot(localPt, longAxis) - axisCenter;
                Vector3 perp = localPt - shaftCenter - longAxis * along;
                float radial = perp.magnitude;
                if (along < -quarterSpan)
                {
                    negSpread += radial;
                    negCount++;
                }
                else if (along > quarterSpan)
                {
                    posSpread += radial;
                    posCount++;
                }
            }
        }

        if (negCount > 0 && posCount > 0)
        {
            // Thickest end (handle + reel) should be on the -longAxis side so +longAxis points to the tip!
            float avgNeg = negSpread / negCount;
            float avgPos = posSpread / posCount;
            if (avgPos > avgNeg * 1.15f)
            {
                longAxis = -longAxis;
            }
        }
        else if (Vector3.Dot(boundsCenter, longAxis) < 0f)
        {
            longAxis = -longAxis;
        }
    }

    public void DropActiveItem()
    {
        if (slots[activeSlotIndex] == null) return;

        ResolvePlayerReferences();
        ItemData itemToDrop = slots[activeSlotIndex];
        slots[activeSlotIndex] = null;

        if (currentEquippedInstance != null)
        {
            Destroy(currentEquippedInstance);
            currentEquippedInstance = null;
        }

        if (itemToDrop.worldPrefab != null)
        {
            Transform playerTf = GetFacingTransform();
            Vector3 playerPos = playerTf != null ? playerTf.position : transform.position;
            Vector3 forward = playerTf != null ? playerTf.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();

            BoatController activeBoat = BoatController.ActiveBoat;
            bool aboardBoat = activeBoat != null && activeBoat.IsPlayerAboard;

            Vector3 restPos;
            Vector3 surfaceNormal;
            if (aboardBoat)
            {
                // Clamp dropped items squarely onto the boat's walkable deck in boat-local space
                // so items placed on the boat NEVER fall into the ocean or slide off while sailing.
                Vector3 localCandidate = activeBoat.transform.InverseTransformPoint(playerPos + forward * 0.55f);
                localCandidate.x = Mathf.Clamp(localCandidate.x, activeBoat.DeckBoundsX.x + 0.12f, activeBoat.DeckBoundsX.y - 0.12f);
                localCandidate.z = Mathf.Clamp(localCandidate.z, activeBoat.DeckBoundsZ.x + 0.12f, activeBoat.DeckBoundsZ.y - 0.12f);
                localCandidate.y = activeBoat.DeckFloorY;
                restPos = activeBoat.transform.TransformPoint(localCandidate);
                surfaceNormal = activeBoat.transform.up;
            }
            else
            {
                // Find solid landing spot in front of player; fall back to player's feet if facing over open water
                Vector3 preferredXZ = playerPos + forward * 0.78f;
                bool foundSurface = TryFindDropSurface(preferredXZ, playerPos.y, playerTf, out RaycastHit surfaceHit);
                if (!foundSurface)
                {
                    foundSurface = TryFindDropSurface(playerPos + forward * 0.25f, playerPos.y, playerTf, out surfaceHit);
                }

                restPos = foundSurface
                    ? surfaceHit.point
                    : new Vector3(playerPos.x + forward.x * 0.45f, playerPos.y + 0.05f, playerPos.z + forward.z * 0.45f);
                surfaceNormal = foundSurface && surfaceHit.normal.sqrMagnitude > 0.01f
                    ? surfaceHit.normal.normalized
                    : Vector3.up;
            }

            // Lay dropped item horizontally along the ground/deck with a natural slight angle
            Vector3 flatRight = Vector3.Cross(surfaceNormal, forward).normalized;
            if (flatRight.sqrMagnitude < 0.001f) flatRight = Vector3.right;
            Quaternion flatRot = Quaternion.LookRotation(
                Quaternion.AngleAxis(Random.Range(-18f, 18f), surfaceNormal) * flatRight,
                surfaceNormal);

            GameObject dropped = Instantiate(itemToDrop.worldPrefab, restPos, flatRot);
            dropped.SetActive(true);
            if (itemToDrop.itemType == ItemType.FishingRod)
            {
                ApplyFishingRodTexture(dropped);
                if (rodScale > 0f && dropped.transform.localScale == Vector3.one)
                {
                    dropped.transform.localScale = Vector3.one * rodScale;
                }
            }

            // Ensure long axis lies flat parallel to the ground instead of standing upright
            OrientDroppedItemFlat(dropped.transform, surfaceNormal, flatRight);

            // Compute exact lowest point so the mesh sits flush on the surface with zero floating
            Bounds worldBounds = ComputeHierarchyBounds(dropped.transform);
            float bottomLift = worldBounds.size.sqrMagnitude > 0.0001f
                ? Mathf.Max(0.02f, dropped.transform.position.y - worldBounds.min.y)
                : 0.08f;

            // Fit a snug BoxCollider to the visual mesh
            Collider existingCol = dropped.GetComponentInChildren<Collider>();
            if (existingCol == null)
            {
                BoxCollider box = dropped.AddComponent<BoxCollider>();
                Bounds localBounds = ComputeLocalBounds(dropped.transform);
                if (localBounds.size.sqrMagnitude > 0.0001f)
                {
                    box.center = localBounds.center;
                    box.size = Vector3.Max(localBounds.size, new Vector3(0.14f, 0.10f, 0.14f));
                }
                else
                {
                    box.size = new Vector3(0.25f, 0.14f, 0.75f);
                }
            }

            int interactableLayer = LayerMask.NameToLayer("Interactable");
            if (interactableLayer != -1)
            {
                SetLayerRecursively(dropped, interactableLayer);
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

            if (aboardBoat)
            {
                // Keep dropped item securely bound & parented to the moving/bobbing boat deck
                dropped.transform.position = restPos + surfaceNormal * (bottomLift + 0.015f);
                dropped.transform.SetParent(activeBoat.transform, true);
                foreach (Rigidbody childRb in dropped.GetComponentsInChildren<Rigidbody>(true))
                {
                    if (childRb == null) continue;
                    if (!childRb.isKinematic)
                    {
                        childRb.linearVelocity = Vector3.zero;
                        childRb.angularVelocity = Vector3.zero;
                    }
                    childRb.isKinematic = true;
                    childRb.useGravity = false;
                }

                Collider[] itemCols = dropped.GetComponentsInChildren<Collider>(true);
                Collider[] boatCols = activeBoat.GetComponentsInChildren<Collider>(true);
                foreach (Collider ic in itemCols)
                {
                    if (ic == null) continue;
                    foreach (Collider bc in boatCols)
                    {
                        if (bc != null && bc != ic && !bc.isTrigger) Physics.IgnoreCollision(ic, bc, true);
                    }
                }
            }
            else
            {
                // Drop from a short height with real gravity + safe floor clamp so it falls onto the ground and settles
                float floorY = restPos.y + bottomLift + 0.01f;
                dropped.transform.position = new Vector3(restPos.x, floorY + 0.34f, restPos.z);

                Rigidbody rb = dropped.GetComponent<Rigidbody>();
                if (rb == null) rb = dropped.AddComponent<Rigidbody>();
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.mass = 1.4f;
                rb.linearDamping = 1.4f;
                rb.angularDamping = 3.2f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.linearVelocity = forward * 0.65f + Vector3.down * 0.45f;

                // Ignore collision with player so the dropped item doesn't bounce off the player's legs
                if (playerTf != null)
                {
                    Collider[] itemCols = dropped.GetComponentsInChildren<Collider>();
                    Collider[] playerCols = playerTf.GetComponentsInChildren<Collider>();
                    foreach (Collider ic in itemCols)
                    {
                        if (ic == null) continue;
                        foreach (Collider pc in playerCols)
                        {
                            if (pc != null && pc != ic) Physics.IgnoreCollision(ic, pc, true);
                        }
                    }
                }

                DroppedItemSettler settler = dropped.AddComponent<DroppedItemSettler>();
                settler.Initialize(floorY);
            }
        }

        DeadweightHUD.Instance?.ShowNotification($"Dropped {itemToDrop.itemName}  ([F] to pick back up)", 2.0f);
        UpdateUI();
    }

    private static bool TryFindDropSurface(Vector3 xzPos, float playerY, Transform playerRoot, out RaycastHit bestHit)
    {
        bestHit = default;
        Vector3 rayOrigin = new Vector3(xzPos.x, playerY + 1.15f, xzPos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 4.5f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return false;

        int waterLayer = LayerMask.NameToLayer("Water");
        float bestDist = float.MaxValue;
        bool found = false;

        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (playerRoot != null && h.collider.transform.IsChildOf(playerRoot)) continue;
            if (h.collider.CompareTag("Player")) continue;
            if (waterLayer >= 0 && h.collider.gameObject.layer == waterLayer) continue;
            if (h.collider.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (h.normal.y < 0.45f) continue;

            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                bestHit = h;
                found = true;
            }
        }

        return found;
    }

    private static void OrientDroppedItemFlat(Transform itemTransform, Vector3 surfaceNormal, Vector3 targetFlatDir)
    {
        Bounds local = ComputeLocalBounds(itemTransform);
        if (local.size.sqrMagnitude < 0.0001f) return;

        Vector3 localLong = local.size.x >= local.size.y && local.size.x >= local.size.z ? Vector3.right
                          : local.size.y >= local.size.z ? Vector3.up
                          : Vector3.forward;
        Vector3 worldLong = itemTransform.TransformDirection(localLong).normalized;
        if (Mathf.Abs(Vector3.Dot(worldLong, surfaceNormal)) > 0.55f)
        {
            Quaternion tipFlat = Quaternion.FromToRotation(worldLong, targetFlatDir.normalized);
            itemTransform.rotation = tipFlat * itemTransform.rotation;
        }
    }

    private static Bounds ComputeHierarchyBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        Bounds b = default;
        bool has = false;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private static Bounds ComputeLocalBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        Bounds b = default;
        bool has = false;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            Bounds lb = r.localBounds;
            Vector3 min = lb.min;
            Vector3 max = lb.max;
            for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            for (int z = 0; z <= 1; z++)
            {
                Vector3 corner = new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                Vector3 pt = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                if (!has) { b = new Bounds(pt, Vector3.zero); has = true; }
                else b.Encapsulate(pt);
            }
        }
        return b;
    }

    private sealed class DroppedItemSettler : MonoBehaviour
    {
        private float minFloorY;
        private float timer;
        private Rigidbody rb;

        public void Initialize(float floorY)
        {
            minFloorY = floorY;
            rb = GetComponent<Rigidbody>();
        }

        private void FixedUpdate()
        {
            if (rb == null || rb.isKinematic)
            {
                Destroy(this);
                return;
            }

            timer += Time.fixedDeltaTime;

            if (transform.position.y < minFloorY)
            {
                Vector3 p = transform.position;
                p.y = minFloorY;
                transform.position = p;
                rb.linearVelocity = new Vector3(rb.linearVelocity.x * 0.4f, 0f, rb.linearVelocity.z * 0.4f);
            }

            if ((timer > 0.35f && rb.linearVelocity.sqrMagnitude < 0.004f && rb.angularVelocity.sqrMagnitude < 0.02f) || timer > 1.6f)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                rb.useGravity = false;
                Destroy(this);
            }
        }
    }

    private static void ApplyFishingRodTexture(GameObject rodInstance)
    {
        if (rodInstance == null) return;

        if (cachedFishingRodMaterial == null)
        {
            Texture2D paletteTex = Resources.Load<Texture2D>("FishingRod_ColorPalette")
                                   ?? Resources.Load<Texture2D>("Boat_ColorPalette");
#if UNITY_EDITOR
            if (paletteTex == null)
            {
                paletteTex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/FishingRod_ColorPalette.png");
            }
#endif
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;

            cachedFishingRodMaterial = new Material(shader) { name = "FishingRod_Textured_Mat" };
            if (paletteTex != null)
            {
                paletteTex.filterMode = FilterMode.Point;
                paletteTex.wrapMode = TextureWrapMode.Clamp;
                if (cachedFishingRodMaterial.HasProperty("_BaseMap")) cachedFishingRodMaterial.SetTexture("_BaseMap", paletteTex);
                if (cachedFishingRodMaterial.HasProperty("_MainTex")) cachedFishingRodMaterial.SetTexture("_MainTex", paletteTex);
            }
            if (cachedFishingRodMaterial.HasProperty("_BaseColor")) cachedFishingRodMaterial.SetColor("_BaseColor", Color.white);
            if (cachedFishingRodMaterial.HasProperty("_Color")) cachedFishingRodMaterial.SetColor("_Color", Color.white);
            if (cachedFishingRodMaterial.HasProperty("_Smoothness")) cachedFishingRodMaterial.SetFloat("_Smoothness", 0.42f);
            if (cachedFishingRodMaterial.HasProperty("_Metallic")) cachedFishingRodMaterial.SetFloat("_Metallic", 0.18f);
        }

        Renderer[] renderers = rodInstance.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in renderers)
        {
            if (r == null || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
            int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
            Material[] mats = new Material[count];
            for (int i = 0; i < count; i++) mats[i] = cachedFishingRodMaterial;
            r.sharedMaterials = mats;
        }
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
        if (slotIcons != null)
        {
            for (int i = 0; i < slotIcons.Length; i++)
            {
                if (slotIcons[i] == null) continue;

                if (i < slots.Length && slots[i] != null && IsItemUnlocked(slots[i]) && slots[i].icon != null)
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

        // Update PSX slot visual states (active slot highlighted with SlotSelected)
        if (slotRects != null)
        {
            for (int i = 0; i < slotRects.Length; i++)
            {
                if (slotRects[i] == null) continue;
                Image slotBg = slotRects[i].GetComponent<Image>();
                if (slotBg == null) continue;

                bool isSelected = i == activeSlotIndex;
                Sprite targetSprite = isSelected
                    ? (BlackwaterUITheme.SlotSelected ?? BlackwaterUITheme.Slot)
                    : BlackwaterUITheme.Slot;
                if (targetSprite != null)
                {
                    BlackwaterUITheme.ApplySlicedSprite(
                        slotBg,
                        targetSprite,
                        isSelected ? Color.white : new Color(0.76f, 0.80f, 0.84f, 0.90f));
                }
                else
                {
                    slotBg.color = isSelected
                        ? new Color(0.32f, 0.44f, 0.50f, 0.96f)
                        : new Color(0.10f, 0.12f, 0.15f, 0.88f);
                }
            }
        }

        ItemData visibleActive = (ActiveItem != null && IsItemUnlocked(ActiveItem)) ? ActiveItem : null;
        DeadweightHUD.Instance?.UpdateActiveItemBanner(visibleActive);
    }
}