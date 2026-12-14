using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(30)]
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
    [SerializeField] private float rodGripPointFromBase = 0.17f;

    private ItemData[] slots;
    private bool slotsInitialized;
    private int activeSlotIndex = 0;
    private GameObject currentEquippedInstance;
    private ItemData lockedRifleItem;
    private ItemData carriedCoolerItem;
    private int coolerSlotIndex = -1;
    private float nextCarryHintTime;
    private Vector3 currentRodLocalAxis = Vector3.forward;
    private float currentRodLength = 1.2f;
    private Vector3 currentRodGripPointInRod;
    private Vector3 currentRodTipInRod;
    private Vector3 currentRodGripTargetInSocket;
    private Quaternion currentRodBaseRotation;
    private Quaternion currentRodToCanonicalRotation = Quaternion.identity;
    private bool hasEquippedReelOffset;
    private float currentRodReelForwardFromGrip = 0.10f;
    private float currentRodReelDropFromShaft = 0.065f;
    private static Material cachedFishingRodMaterial;
    private BasicBehaviour playerBehaviour;
    private Animator playerAnimator;
    private AimBehaviourBasic cachedAimBehaviour;
    private FishingArmIK fishingArmIK;
    private FishingController cachedFishingController;
    private Transform rightForeArmBone;
    private Transform rightHandBone;
    private Transform rightIndexBone;
    private Transform rightMiddleBone;
    private Transform leftHandBone;
    private Transform leftIndexBone;
    private Transform leftMiddleBone;
    private bool handBonesSearched;

    private bool hasEquippedRifleGeometry;
    private Vector3 currentRifleGripLocal;
    private Vector3 currentRifleCarryGripLocal;
    private Vector3 currentRifleForegripLocal;
    private Vector3 currentRifleMuzzleLocal;
    private Quaternion currentRifleGripToForegripCanonical = Quaternion.identity;
    private Quaternion currentRifleBarrelCanonical = Quaternion.identity;

    public bool TryGetEquippedReelLocalOffsetFromGrip(out float forwardFromGrip, out float dropFromShaft)
    {
        forwardFromGrip = currentRodReelForwardFromGrip;
        dropFromShaft = currentRodReelDropFromShaft;
        return hasEquippedReelOffset && currentEquippedInstance != null;
    }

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
        if (Mathf.Abs(rodGripPointFromBase - 0.12f) < 0.005f
            || Mathf.Abs(rodGripPointFromBase - 0.14f) < 0.005f
            || Mathf.Abs(rodGripPointFromBase - 0.19f) < 0.005f)
        {
            rodGripPointFromBase = 0.17f;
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

        if (cachedFishingController == null)
        {
            if (playerBehaviour != null) cachedFishingController = playerBehaviour.GetComponent<FishingController>();
            if (cachedFishingController == null) cachedFishingController = FindAnyObjectByType<FishingController>();
        }

        if (cachedAimBehaviour == null)
        {
            if (playerBehaviour != null) cachedAimBehaviour = playerBehaviour.GetComponent<AimBehaviourBasic>();
            if (cachedAimBehaviour == null) cachedAimBehaviour = FindAnyObjectByType<AimBehaviourBasic>();
        }
    }

    void Start()
    {
        EnsureSlotsInitialized();
        // Only default to empty Slot 0 if nothing (e.g. Lobby preview) has already equipped an item
        if (currentEquippedInstance == null && activeSlotIndex == 0)
        {
            SelectSlot(0);
        }
        UpdateUI();
    }

    public void EnsureSlotsInitialized()
    {
        if (slotsInitialized) return;
        slotsInitialized = true;

        if (slots == null || slots.Length != slotCount)
        {
            slots = new ItemData[slotCount];
        }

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
    }

    /// <summary>
    /// Keeps the equipped Fishing Rod aligned to the Fisherman's live hand IK pose during
    /// Menu/Lobby previews when hotbar input is disabled (hotbar.enabled == false).
    /// </summary>
    public void RefreshEquippedPoseForPreview()
    {
        if (currentEquippedInstance != null && ActiveItem != null)
        {
            if (ActiveItem.itemType == ItemType.FishingRod)
            {
                if (!currentEquippedInstance.activeSelf) currentEquippedInstance.SetActive(true);
                AlignRodToForward();
            }
            else if (ActiveItem.itemType == ItemType.Rifle)
            {
                if (!currentEquippedInstance.activeSelf) currentEquippedInstance.SetActive(true);
                AlignRifleToHands();
            }
        }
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

                if (shouldShow && ActiveItem.itemType == ItemType.Rifle)
                {
                    AlignRifleToHands();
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
        EnsureSlotsInitialized();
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
                    NormalizeRodWorldScale(currentEquippedInstance.transform);

                    Quaternion baseRotation = Quaternion.Euler(item.equippedLocalEulerAngles);
                    GetRodGeometry(
                        currentEquippedInstance.transform,
                        out Vector3 detectedRodAxis,
                        out currentRodLength,
                        out Vector3 rodShaftCenter,
                        out Vector3 reelSideDir,
                        out Vector3 detectedTipLocal,
                        out bool hasReelPos,
                        out Vector3 reelLocalPos);
                    currentRodLocalAxis = detectedRodAxis;
                    float gripFraction = Mathf.Clamp(rodGripPointFromBase, 0f, 0.5f);
                    currentRodGripPointInRod = rodShaftCenter +
                        currentRodLocalAxis * (currentRodLength * (gripFraction - 0.5f));
                    currentRodTipInRod = detectedTipLocal;
                    currentRodGripTargetInSocket = rodLocalPosition + item.equippedLocalPosition;
                    currentRodBaseRotation = baseRotation;

                    hasEquippedReelOffset = hasReelPos;
                    if (hasReelPos)
                    {
                        float worldScaleAlongRod = currentEquippedInstance.transform.TransformVector(currentRodLocalAxis).magnitude;
                        Vector3 reelDeltaLocal = reelLocalPos - currentRodGripPointInRod;
                        currentRodReelForwardFromGrip = Vector3.Dot(reelDeltaLocal, currentRodLocalAxis) * worldScaleAlongRod;
                        Vector3 reelPerpLocal = Vector3.ProjectOnPlane(reelDeltaLocal, currentRodLocalAxis);
                        currentRodReelDropFromShaft = reelPerpLocal.magnitude * worldScaleAlongRod;
                    }
                    else
                    {
                        currentRodReelForwardFromGrip = 0.10f;
                        currentRodReelDropFromShaft = 0.065f;
                    }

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

                    Transform rodTip = currentEquippedInstance.transform.Find("RodTip");
                    if (rodTip == null)
                    {
                        rodTip = new GameObject("RodTip").transform;
                        rodTip.SetParent(currentEquippedInstance.transform, false);
                    }
                    rodTip.localPosition = currentRodTipInRod;

                    AlignRodToForward();
                }
                else
                {
                    currentRodLocalAxis = Vector3.forward;
                    currentRodLength = 1.2f;
                    currentRodToCanonicalRotation = Quaternion.identity;
                    hasEquippedRifleGeometry = false;
                    currentEquippedInstance.transform.localPosition = Vector3.zero;
                    currentEquippedInstance.transform.localRotation = Quaternion.identity;
                    if (item.itemType == ItemType.Rifle)
                    {
                        NormalizeRifleWorldScale(currentEquippedInstance.transform);
                        InitializeEquippedRifleGeometry(currentEquippedInstance.transform);
                        AlignRifleToHands();
                    }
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

        if (fishingArmIK != null && fishingArmIK.TryGetSolvedGripPose(out Vector3 solvedGripWorld, out Vector3 solvedForward, out Vector3 solvedUp))
        {
            // Lock directly to the live solved hand palm positions so the rod shaft stays centered inside
            // both gripping palms with zero gap, drift, or backward flips.
            targetGripWorld = solvedGripWorld + facingTransform.TransformDirection(currentRodGripTargetInSocket);
            desiredDirection = solvedForward;
            worldUpRef = solvedUp;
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

        if (cachedFishingController != null)
        {
            cachedFishingController.RefreshFishingLineFromRodTip();
        }
    }

    private void EnsureHandBonesCached()
    {
        if (playerAnimator == null || cachedAimBehaviour == null)
        {
            ResolvePlayerReferences();
        }

        if (handBonesSearched && rightHandBone != null)
        {
            return;
        }
        handBonesSearched = true;

        if (playerAnimator != null && playerAnimator.isHuman)
        {
            if (rightForeArmBone == null) rightForeArmBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (rightHandBone == null) rightHandBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            if (rightIndexBone == null) rightIndexBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            if (rightMiddleBone == null) rightMiddleBone = playerAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            if (leftHandBone == null) leftHandBone = playerAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (leftIndexBone == null) leftIndexBone = playerAnimator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            if (leftMiddleBone == null) leftMiddleBone = playerAnimator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        }

        Transform hierarchyRoot = playerAnimator != null
            ? playerAnimator.transform
            : handTransform != null ? handTransform.root
            : playerBehaviour != null ? playerBehaviour.transform : transform;

        if ((rightHandBone == null || leftHandBone == null || rightIndexBone == null || leftIndexBone == null || rightForeArmBone == null) && hierarchyRoot != null)
        {
            foreach (Transform candidate in hierarchyRoot.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name == "mixamorig:RightForeArm" && rightForeArmBone == null) rightForeArmBone = candidate;
                else if (candidate.name == "mixamorig:RightHand" && rightHandBone == null) rightHandBone = candidate;
                else if (candidate.name == "mixamorig:RightHandIndex1" && rightIndexBone == null) rightIndexBone = candidate;
                else if (candidate.name == "mixamorig:RightHandMiddle1" && rightMiddleBone == null) rightMiddleBone = candidate;
                else if (candidate.name == "mixamorig:LeftHand" && leftHandBone == null) leftHandBone = candidate;
                else if (candidate.name == "mixamorig:LeftHandIndex1" && leftIndexBone == null) leftIndexBone = candidate;
                else if (candidate.name == "mixamorig:LeftHandMiddle1" && leftMiddleBone == null) leftMiddleBone = candidate;
            }
        }

        if (rightIndexBone == null && rightHandBone != null && rightHandBone.childCount > 0)
        {
            for (int i = 0; i < rightHandBone.childCount; i++)
            {
                Transform c = rightHandBone.GetChild(i);
                if (c.name.IndexOf("Socket", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    rightIndexBone = c;
                    break;
                }
            }
        }

        if (leftIndexBone == null && leftHandBone != null && leftHandBone.childCount > 0)
        {
            leftIndexBone = leftHandBone.GetChild(0);
        }
    }

    private void InitializeEquippedRifleGeometry(Transform rifleRoot)
    {
        hasEquippedRifleGeometry = false;
        if (rifleRoot == null) return;

        Bounds localBounds = ComputeLocalBounds(rifleRoot);
        Vector3 size = localBounds.size;
        if (size.sqrMagnitude < 0.0001f)
        {
            currentRifleGripLocal = Vector3.zero;
            currentRifleCarryGripLocal = Vector3.forward * 0.12f;
            currentRifleForegripLocal = Vector3.forward * 0.28f;
            currentRifleMuzzleLocal = Vector3.forward * 0.65f;
            currentRifleGripToForegripCanonical = Quaternion.identity;
            currentRifleBarrelCanonical = Quaternion.identity;
            hasEquippedRifleGeometry = true;
            return;
        }

        Vector3 longAxis;
        if (size.x >= size.y && size.x >= size.z) longAxis = Vector3.right;
        else if (size.y >= size.z) longAxis = Vector3.up;
        else longAxis = Vector3.forward;

        float minAlong = Vector3.Dot(localBounds.min, longAxis);
        float maxAlong = Vector3.Dot(localBounds.max, longAxis);
        // The barrel extends significantly farther from the grip/origin than the buttstock
        // (e.g. Weapon_02 in Unity spans X=[-0.662, +0.322], so barrel is along -X; placeholder spans Z=[-0.045, +0.87], so +Z).
        Vector3 barrelAxis = (-minAlong > maxAlong * 1.05f) ? -longAxis : longAxis;

        Vector3 upRef = Mathf.Abs(Vector3.Dot(barrelAxis, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward;
        Vector3 upAxis = Vector3.ProjectOnPlane(upRef, barrelAxis).normalized;
        Vector3 rightAxis = Vector3.Cross(upAxis, barrelAxis).normalized;

        float minFwd = float.PositiveInfinity, maxFwd = float.NegativeInfinity;
        float minUp = float.PositiveInfinity, maxUp = float.NegativeInfinity;
        float minRight = float.PositiveInfinity, maxRight = float.NegativeInfinity;

        Vector3 bMin = localBounds.min;
        Vector3 bMax = localBounds.max;
        for (int x = 0; x <= 1; x++)
        for (int y = 0; y <= 1; y++)
        for (int z = 0; z <= 1; z++)
        {
            Vector3 c = new Vector3(x == 0 ? bMin.x : bMax.x, y == 0 ? bMin.y : bMax.y, z == 0 ? bMin.z : bMax.z);
            float f = Vector3.Dot(c, barrelAxis);
            float u = Vector3.Dot(c, upAxis);
            float r = Vector3.Dot(c, rightAxis);
            if (f < minFwd) minFwd = f;
            if (f > maxFwd) maxFwd = f;
            if (u < minUp) minUp = u;
            if (u > maxUp) maxUp = u;
            if (r < minRight) minRight = r;
            if (r > maxRight) maxRight = r;
        }

        float length = Mathf.Max(0.15f, maxFwd - minFwd);
        float height = Mathf.Max(0.05f, maxUp - minUp);
        float midRight = 0.5f * (minRight + maxRight);

        // Pistol grip (~31% from buttstock, lower grip region) and foregrip (~60% from buttstock, handguard underside).
        // Aligning grip->foregrip along RightPalm->LeftPalm cancels the natural +11° grip-to-handguard rise so the barrel sits dead level!
        currentRifleGripLocal = rightAxis * midRight + barrelAxis * (minFwd + length * 0.31f) + upAxis * (minUp + height * 0.35f);
        currentRifleForegripLocal = rightAxis * midRight + barrelAxis * (minFwd + length * 0.60f) + upAxis * (minUp + height * 0.56f);
        currentRifleCarryGripLocal = Vector3.Lerp(currentRifleGripLocal, currentRifleForegripLocal, 0.25f);
        currentRifleMuzzleLocal = rightAxis * midRight + barrelAxis * maxFwd + upAxis * (minUp + height * 0.77f);

        Vector3 spanLocal = (currentRifleForegripLocal - currentRifleGripLocal).normalized;
        Vector3 spanUpLocal = Vector3.ProjectOnPlane(upAxis, spanLocal).normalized;
        if (spanUpLocal.sqrMagnitude < 0.001f) spanUpLocal = upAxis;

        currentRifleGripToForegripCanonical = Quaternion.Inverse(Quaternion.LookRotation(spanLocal, spanUpLocal));
        currentRifleBarrelCanonical = Quaternion.Inverse(Quaternion.LookRotation(barrelAxis, upAxis));

        Transform muzzle = rifleRoot.Find("Muzzle");
        if (muzzle == null)
        {
            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(rifleRoot, false);
        }
        muzzle.localPosition = currentRifleMuzzleLocal;
        muzzle.localRotation = Quaternion.LookRotation(barrelAxis, upAxis);

        hasEquippedRifleGeometry = true;
    }

    private void AlignRifleToHands()
    {
        if (currentEquippedInstance == null) return;

        EnsureHandBonesCached();
        if (!hasEquippedRifleGeometry)
        {
            InitializeEquippedRifleGeometry(currentEquippedInstance.transform);
        }

        Transform rightAnchor = rightHandBone != null ? rightHandBone : handTransform;
        if (rightAnchor == null) return;

        Vector3 rightPalmWorld = rightHandBone != null && rightIndexBone != null
            ? Vector3.Lerp(rightHandBone.position, rightIndexBone.position, 0.45f)
            : rightAnchor.position;

        Transform facingTransform = GetFacingTransform();
        Vector3 facingFwd = facingTransform.forward;
        facingFwd.y = 0f;
        if (facingFwd.sqrMagnitude < 0.0001f) facingFwd = Vector3.forward;
        facingFwd.Normalize();
        Vector3 facingRight = Vector3.Cross(Vector3.up, facingFwd).normalized;

        // 1. Hip-carry pose (not aiming): natural one-handed right-side hold angled forward-and-down,
        //    gently following the right forearm swing during walk/run so it never clips through the torso or head.
        Vector3 swingDelta = Vector3.zero;
        if (rightForeArmBone != null && rightHandBone != null)
        {
            Vector3 forearmDir = rightHandBone.position - rightForeArmBone.position;
            if (forearmDir.sqrMagnitude > 0.0001f)
            {
                swingDelta = (forearmDir.normalized - Vector3.down) * 0.42f;
            }
        }

        Vector3 hipBarrelDir = facingFwd * 0.78f + Vector3.down * 0.56f + facingRight * 0.14f + swingDelta;
        if (hipBarrelDir.sqrMagnitude < 0.0001f) hipBarrelDir = facingFwd;
        hipBarrelDir.Normalize();

        Vector3 hipUpRef = Vector3.ProjectOnPlane(Vector3.up, hipBarrelDir);
        if (hipUpRef.sqrMagnitude < 0.001f) hipUpRef = facingFwd;
        Quaternion hipRot = Quaternion.LookRotation(hipBarrelDir, hipUpRef.normalized) * currentRifleBarrelCanonical;

        // 2. Two-handed ADS pose: lock pistol grip to right palm and foregrip cleanly through the left palm.
        float aimBlend = cachedAimBehaviour != null ? Mathf.Clamp01(cachedAimBehaviour.UpperBodyAimWeight) : 0f;
        if (cachedAimBehaviour != null && cachedAimBehaviour.IsAiming && aimBlend < 0.02f)
        {
            aimBlend = 0.02f;
        }

        Quaternion finalRot = hipRot;
        Vector3 localGripPoint = currentRifleCarryGripLocal;

        if (aimBlend > 0.001f)
        {
            Vector3 leftPalmWorld = leftHandBone != null
                ? (leftIndexBone != null ? Vector3.Lerp(leftHandBone.position, leftIndexBone.position, 0.45f) : leftHandBone.position)
                : rightPalmWorld + facingFwd * 0.29f + Vector3.up * 0.055f;

            Vector3 handSpan = leftPalmWorld - rightPalmWorld;
            if (handSpan.sqrMagnitude > 0.01f)
            {
                Vector3 spanDir = handSpan.normalized;
                Vector3 adsUpRef = Vector3.ProjectOnPlane(Vector3.up, spanDir);
                if (adsUpRef.sqrMagnitude < 0.001f) adsUpRef = facingTransform.up;
                Quaternion adsRot = Quaternion.LookRotation(spanDir, adsUpRef.normalized) * currentRifleGripToForegripCanonical;

                float smoothBlend = Mathf.SmoothStep(0f, 1f, aimBlend);
                finalRot = Quaternion.Slerp(hipRot, adsRot, smoothBlend);
                localGripPoint = Vector3.Lerp(currentRifleCarryGripLocal, currentRifleGripLocal, smoothBlend);
            }
        }

        currentEquippedInstance.transform.rotation = finalRot;
        Vector3 currentGripWorld = currentEquippedInstance.transform.TransformPoint(localGripPoint);
        currentEquippedInstance.transform.position += rightPalmWorld - currentGripWorld;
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
        rodGripSocket.localScale = Vector3.one;
        return rodGripSocket;
    }

    private void NormalizeRodWorldScale(Transform rodRoot)
    {
        if (rodRoot == null) return;

        // Target realistic angler spinning rod length (~2.08 m at default rodScale = 0.82),
        // completely independent of prefab scale, FBX units, or rig RightHand bone lossyScale.
        float effectiveScale = rodScale > 0f ? Mathf.Clamp(rodScale, 0.4f, 1.5f) : 0.82f;
        float desiredWorldLength = 2.54f * effectiveScale;

        float currentWorldLength = GetWorldLongestDimension(rodRoot);
        if (currentWorldLength > 0.0001f)
        {
            float correction = desiredWorldLength / currentWorldLength;
            rodRoot.localScale *= correction;
        }
        else
        {
            rodRoot.localScale = Vector3.one * effectiveScale;
        }
    }

    private static void NormalizeRifleWorldScale(Transform rifleRoot)
    {
        if (rifleRoot == null) return;

        // Guard against 100x rig-scale mismatch (cm vs m hand bone) when swapping humanoid rigs
        float currentWorldLength = GetWorldLongestDimension(rifleRoot);
        if (currentWorldLength > 0.0001f && (currentWorldLength < 0.55f || currentWorldLength > 1.25f))
        {
            const float desiredRifleWorldLength = 0.85f;
            rifleRoot.localScale *= (desiredRifleWorldLength / currentWorldLength);
        }
    }

    private static float GetWorldLongestDimension(Transform root)
    {
        if (root == null) return 0f;

        Bounds localBounds = ComputeLocalBounds(root);
        Vector3 size = localBounds.size;
        if (size.sqrMagnitude < 0.000001f) return 0f;

        float wx = root.TransformVector(Vector3.right * size.x).magnitude;
        float wy = root.TransformVector(Vector3.up * size.y).magnitude;
        float wz = root.TransformVector(Vector3.forward * size.z).magnitude;
        return Mathf.Max(wx, Mathf.Max(wy, wz));
    }

    private static void GetRodGeometry(
        Transform rodRoot,
        out Vector3 longAxis,
        out float length,
        out Vector3 shaftCenter,
        out Vector3 reelSideDir,
        out Vector3 tipLocalPos,
        out bool hasReelPos,
        out Vector3 reelLocalPos)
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
            tipLocalPos = Vector3.forward * 0.6f;
            hasReelPos = false;
            reelLocalPos = Vector3.zero;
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
        Vector3 axisOriginPoint = longAxis * Vector3.Dot(boundsCenter, longAxis);
        Vector3 perpOffset = boundsCenter - axisOriginPoint;
        if (bounds.Contains(axisOriginPoint) && perpOffset.magnitude > Mathf.Max(0.025f, length * 0.01f))
        {
            shaftCenter = axisOriginPoint;
            reelSideDir = perpOffset.normalized;
        }
        else
        {
            shaftCenter = boundsCenter;
            reelSideDir = Vector3.zero;
        }

        // Collect all readable mesh vertices in rodRoot local space so we accurately locate the straight handle
        // centerline, the spinning reel, and the EXACT curved rod tip (e.g. Fishing_Rod.fbx bends ~21cm at the tip!).
        var localVerts = new System.Collections.Generic.List<Vector3>(320);
        foreach (MeshFilter mf in rodRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Vector3[] verts = mf.sharedMesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                localVerts.Add(rodRoot.InverseTransformPoint(mf.transform.TransformPoint(verts[i])));
            }
        }

        hasReelPos = false;
        reelLocalPos = Vector3.zero;

        if (localVerts.Count > 0)
        {
            float minAlong = float.PositiveInfinity;
            float maxAlong = float.NegativeInfinity;
            for (int i = 0; i < localVerts.Count; i++)
            {
                float a = Vector3.Dot(localVerts[i], longAxis);
                if (a < minAlong) minAlong = a;
                if (a > maxAlong) maxAlong = a;
            }
            length = Mathf.Max(0.01f, maxAlong - minAlong);
            float midAlong = 0.5f * (minAlong + maxAlong);

            // Identify which end is the thick handle + reel vs thin tapered tip by comparing radial spread
            float negSpread = 0f;
            float posSpread = 0f;
            int negCount = 0;
            int posCount = 0;
            float band = length * 0.30f;

            // Compute centroids of each extreme end first so a curved tip isn't misread as "thick"
            Vector3 negEndSum = Vector3.zero; int negEndN = 0;
            Vector3 posEndSum = Vector3.zero; int posEndN = 0;
            float endSlice = length * 0.04f;
            for (int i = 0; i < localVerts.Count; i++)
            {
                float a = Vector3.Dot(localVerts[i], longAxis);
                if (a <= minAlong + endSlice) { negEndSum += localVerts[i]; negEndN++; }
                if (a >= maxAlong - endSlice) { posEndSum += localVerts[i]; posEndN++; }
            }
            Vector3 negEndCenter = negEndN > 0 ? negEndSum / negEndN : shaftCenter - longAxis * (length * 0.5f);
            Vector3 posEndCenter = posEndN > 0 ? posEndSum / posEndN : shaftCenter + longAxis * (length * 0.5f);

            for (int i = 0; i < localVerts.Count; i++)
            {
                Vector3 pt = localVerts[i];
                float a = Vector3.Dot(pt, longAxis);
                if (a <= minAlong + endSlice)
                {
                    negSpread += Vector3.ProjectOnPlane(pt - negEndCenter, longAxis).magnitude;
                    negCount++;
                }
                else if (a >= maxAlong - endSlice)
                {
                    posSpread += Vector3.ProjectOnPlane(pt - posEndCenter, longAxis).magnitude;
                    posCount++;
                }
                else if (a < midAlong - band * 0.3f)
                {
                    // Also count lower-half reel mass near butt end
                    float r = Vector3.ProjectOnPlane(pt - negEndCenter, longAxis).magnitude;
                    if (r > length * 0.02f) { negSpread += r * 0.25f; negCount++; }
                }
                else if (a > midAlong + band * 0.3f)
                {
                    float r = Vector3.ProjectOnPlane(pt - posEndCenter, longAxis).magnitude;
                    if (r > length * 0.02f) { posSpread += r * 0.25f; posCount++; }
                }
            }

            if (negCount > 0 && posCount > 0)
            {
                float avgNeg = negSpread / negCount;
                float avgPos = posSpread / posCount;
                if (avgPos > avgNeg * 1.15f)
                {
                    longAxis = -longAxis;
                    float oldMin = minAlong;
                    minAlong = -maxAlong;
                    maxAlong = -oldMin;
                    midAlong = 0.5f * (minAlong + maxAlong);
                }
            }
            else if (Vector3.Dot(boundsCenter, longAxis) < 0f)
            {
                longAxis = -longAxis;
                float oldMin = minAlong;
                minAlong = -maxAlong;
                maxAlong = -oldMin;
                midAlong = 0.5f * (minAlong + maxAlong);
            }

            // 1. Straight handle centerline (first 17.5% behind the reel)
            Vector3 handleSum = Vector3.zero;
            int handleCount = 0;
            float handleEndAlong = minAlong + length * 0.175f;
            for (int i = 0; i < localVerts.Count; i++)
            {
                float a = Vector3.Dot(localVerts[i], longAxis);
                if (a <= handleEndAlong)
                {
                    handleSum += localVerts[i];
                    handleCount++;
                }
            }
            Vector3 handlePerp = handleCount > 0
                ? Vector3.ProjectOnPlane(handleSum / handleCount, longAxis)
                : Vector3.ProjectOnPlane(shaftCenter, longAxis);
            shaftCenter = handlePerp + longAxis * midAlong;

            // 2. Exact curved tip centroid (outermost 1.8% of vertices at the +longAxis tip end)
            Vector3 tipSum = Vector3.zero;
            int tipCount = 0;
            float tipStartAlong = maxAlong - length * 0.018f;
            for (int i = 0; i < localVerts.Count; i++)
            {
                float a = Vector3.Dot(localVerts[i], longAxis);
                if (a >= tipStartAlong)
                {
                    tipSum += localVerts[i];
                    tipCount++;
                }
            }
            tipLocalPos = tipCount > 0
                ? (tipSum / tipCount)
                : (shaftCenter + longAxis * (length * 0.5f));

            // 3. Exact spinning reel center & droop symmetry plane
            Vector3 reelSum = Vector3.zero;
            int reelCount = 0;
            float reelMaxAlong = minAlong + length * 0.42f;
            float reelMinRadial = Mathf.Max(0.025f, length * 0.014f);
            for (int i = 0; i < localVerts.Count; i++)
            {
                Vector3 pt = localVerts[i];
                float a = Vector3.Dot(pt, longAxis);
                if (a <= reelMaxAlong)
                {
                    Vector3 radial = Vector3.ProjectOnPlane(pt - handlePerp, longAxis);
                    if (radial.magnitude >= reelMinRadial)
                    {
                        reelSum += pt;
                        reelCount++;
                    }
                }
            }

            Vector3 tipPerp = Vector3.ProjectOnPlane(tipLocalPos - handlePerp, longAxis);
            if (reelCount > 0)
            {
                reelLocalPos = reelSum / reelCount;
                hasReelPos = true;
                Vector3 reelPerp = Vector3.ProjectOnPlane(reelLocalPos - handlePerp, longAxis);
                if (tipPerp.magnitude > length * 0.02f && Vector3.Dot(tipPerp, reelPerp) > 0f)
                {
                    // Use the clean rod-bend symmetry plane so an off-center reel crank doesn't tilt rod roll
                    reelSideDir = tipPerp.normalized;
                }
                else if (reelPerp.sqrMagnitude > 0.0001f)
                {
                    reelSideDir = reelPerp.normalized;
                }
            }
            else if (tipPerp.magnitude > length * 0.02f)
            {
                reelSideDir = tipPerp.normalized;
            }
        }
        else
        {
            if (Vector3.Dot(boundsCenter, longAxis) < 0f)
            {
                longAxis = -longAxis;
            }
            tipLocalPos = shaftCenter + longAxis * (length * 0.5f);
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
                NormalizeRodWorldScale(dropped.transform);
            }
            else if (itemToDrop.itemType == ItemType.Rifle)
            {
                NormalizeRifleWorldScale(dropped.transform);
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

    public void RefreshEquippedRodVisuals()
    {
        if (currentEquippedInstance != null && ActiveItem != null && ActiveItem.itemType == ItemType.FishingRod)
        {
            // Re-instantiate cleanly so switching between Wooden -> Fiberglass -> Carbon Deep-Sea updates PBR materials & accents
            EquipItem(ActiveItem);
        }
    }

    private static void ApplyFishingRodTexture(GameObject rodInstance)
    {
        if (rodInstance == null) return;

        int rodTier = DeadweightInventory.Instance != null ? DeadweightInventory.Instance.equippedRodTier : 0;
        if (rodTier >= 1)
        {
            ItemUnlockCutscene.ApplyUpgradedFishingRodPBR(rodInstance, rodTier);
            return;
        }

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