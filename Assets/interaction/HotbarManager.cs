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
    [SerializeField] private float rodScale = 0.6f;
    [Header("Rod Grip Socket")]
    [SerializeField] private Transform rodGripSocket;
    [SerializeField] private Vector3 rodGripSocketLocalPosition;
    [SerializeField] private Vector3 rodGripSocketLocalEulerAngles;
    [Range(0f, 0.5f)]
    [Tooltip("Grip point as a fraction of rod length measured from the butt end.")]
    [SerializeField] private float rodGripPointFromBase = 0.12f;

    private ItemData[] slots;
    private int activeSlotIndex = 0;
    private GameObject currentEquippedInstance;
    private Vector3 currentRodLocalAxis = Vector3.forward;
    private float currentRodLength = 1.2f;
    private Vector3 currentRodGripPointInRod;
    private Vector3 currentRodGripTargetInSocket;
    private Quaternion currentRodBaseRotation;
    private Quaternion currentRodToCanonicalRotation = Quaternion.identity;
    private BasicBehaviour playerBehaviour;
    private Animator playerAnimator;
    private Transform rightHandBone;
    private Transform rightMiddleBone;
    private Transform leftHandBone;
    private Transform leftMiddleBone;

    public ItemData ActiveItem => (slots != null && activeSlotIndex >= 0 && activeSlotIndex < slots.Length) ? slots[activeSlotIndex] : null;
    public GameObject CurrentEquippedInstance => currentEquippedInstance;
    public Transform RodGripSocket => rodGripSocket;
    public bool IsPlayerSprinting => playerBehaviour != null && playerBehaviour.IsSprinting();
    public event System.Action<int, ItemData> OnSlotChanged;

    void Awake()
    {
        slots = new ItemData[slotCount];
        playerBehaviour = GetComponent<BasicBehaviour>();
        if (playerBehaviour == null) playerBehaviour = GetComponentInParent<BasicBehaviour>();
        if (playerBehaviour == null) playerBehaviour = GetComponentInChildren<BasicBehaviour>();
        playerAnimator = playerBehaviour != null
            ? playerBehaviour.GetComponentInChildren<Animator>()
            : GetComponentInChildren<Animator>();
    }

    void Start()
    {
        if (startingItems != null)
        {
            for (int i = 0; i < Mathf.Min(startingItems.Length, slotCount); i++)
            {
                if (startingItems[i] != null)
                {
                    slots[i] = startingItems[i];
                    OnSlotChanged?.Invoke(i, slots[i]);
                }
            }
        }
        EnsureDefaultStartingItems();
        SelectSlot(0);
        UpdateUI();
    }

    private void EnsureDefaultStartingItems()
    {
        if (slots == null || slots.Length < 2) return;

        if (slots[0] == null)
        {
            ItemData rod = ScriptableObject.CreateInstance<ItemData>();
            rod.itemName = "Old Fishing Rod";
            rod.itemType = ItemType.FishingRod;
            rod.equippedPrefab = CreatePlaceholderTool("FishingRod_Placeholder", true);
            slots[0] = rod;
            OnSlotChanged?.Invoke(0, rod);
        }

        if (slots[1] == null)
        {
            ItemData rifle = ScriptableObject.CreateInstance<ItemData>();
            rifle.itemName = "Hunting Rifle";
            rifle.itemType = ItemType.Rifle;
            rifle.equippedPrefab = CreatePlaceholderTool("Rifle_Placeholder", false);
            slots[1] = rifle;
            OnSlotChanged?.Invoke(1, rifle);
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

        if (currentEquippedInstance != null && ActiveItem != null &&
            ActiveItem.itemType == ItemType.FishingRod)
        {
            bool shouldShowRod = !IsPlayerSprinting;
            if (currentEquippedInstance.activeSelf != shouldShowRod)
            {
                currentEquippedInstance.SetActive(shouldShowRod);
            }

            if (shouldShowRod)
            {
                AlignRodToForward();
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
                    if (currentEquippedInstance.transform.localScale == Vector3.one && rodScale > 0f)
                    {
                        currentEquippedInstance.transform.localScale = Vector3.one * rodScale;
                    }

                    Quaternion baseRotation = Quaternion.Euler(item.equippedLocalEulerAngles);
                    GetRodGeometry(currentEquippedInstance.transform, out Vector3 detectedRodAxis, out currentRodLength, out Vector3 rodBoundsCenter);
                    currentRodLocalAxis = detectedRodAxis;
                    float gripFraction = Mathf.Clamp(rodGripPointFromBase, 0f, 0.5f);
                    currentRodGripPointInRod = rodBoundsCenter +
                        currentRodLocalAxis * (currentRodLength * (gripFraction - 0.5f));
                    currentRodGripTargetInSocket = rodLocalPosition + item.equippedLocalPosition;
                    currentRodBaseRotation = baseRotation;

                    Vector3 rodLocalForward = (baseRotation * currentRodLocalAxis).normalized;
                    Vector3 localUpRef = Mathf.Abs(Vector3.Dot(rodLocalForward, Vector3.up)) < 0.9f
                        ? Vector3.up
                        : Vector3.forward;
                    Vector3 rodLocalUp = Vector3.ProjectOnPlane(localUpRef, rodLocalForward).normalized;
                    currentRodToCanonicalRotation = Quaternion.Inverse(Quaternion.LookRotation(rodLocalForward, rodLocalUp));

                    AlignRodToForward();

                    Transform rodTip = currentEquippedInstance.transform.Find("RodTip");
                    if (rodTip == null)
                    {
                        rodTip = new GameObject("RodTip").transform;
                        rodTip.SetParent(currentEquippedInstance.transform, false);
                    }
                    rodTip.localPosition = rodBoundsCenter + currentRodLocalAxis * (currentRodLength * 0.5f);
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

        Transform facingTransform = GetFacingTransform();
        Vector3 playerForward = facingTransform.forward;
        playerForward.y = 0f;
        if (playerForward.sqrMagnitude < 0.0001f) playerForward = Vector3.forward;
        playerForward.Normalize();

        Vector3 rightPalmWorld = rodGripSocket.position;
        if (rodGripSocketLocalPosition == Vector3.zero && rightHandBone != null && rightMiddleBone != null)
        {
            rightPalmWorld = Vector3.Lerp(rightHandBone.position, rightMiddleBone.position, 0.6f);
        }

        Vector3 desiredDirection = GetRodDirection();
        if (leftHandBone != null)
        {
            Vector3 leftPalmWorld = leftMiddleBone != null
                ? Vector3.Lerp(leftHandBone.position, leftMiddleBone.position, 0.6f)
                : leftHandBone.position;
            Vector3 handToHand = leftPalmWorld - rightPalmWorld;
            float sqrDist = handToHand.sqrMagnitude;
            if (sqrDist > 0.0036f && sqrDist < 0.49f)
            {
                Vector3 candidateDir = handToHand.normalized;
                // Follow both hands through forward idle/reeling and overhead cast windup.
                if (Vector3.Dot(candidateDir, playerForward) > 0.15f || candidateDir.y > 0.35f)
                {
                    desiredDirection = candidateDir;
                }
            }
        }

        Vector3 worldUpRef = Mathf.Abs(Vector3.Dot(desiredDirection, Vector3.up)) < 0.95f
            ? Vector3.up
            : playerForward;
        Quaternion desiredWorldRotation =
            Quaternion.LookRotation(desiredDirection, worldUpRef) * currentRodToCanonicalRotation * currentRodBaseRotation;
        currentEquippedInstance.transform.rotation = desiredWorldRotation;

        Vector3 targetGripWorld = rightPalmWorld + facingTransform.TransformDirection(currentRodGripTargetInSocket);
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

    private static void GetRodGeometry(Transform rodRoot, out Vector3 longAxis, out float length, out Vector3 center)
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
            center = Vector3.zero;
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
        center = bounds.center;
        if (Vector3.Dot(center, longAxis) < 0f)
        {
            longAxis = -longAxis;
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