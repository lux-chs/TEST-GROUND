using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Carryable insulated Marine Fish Cooler that serves as the player's caught-fish storage/inventory.
/// - Styled as an insulated blue-and-white fishing cooler with hinged lid, side handles, latches, and drain plug.
/// - Pick up with [E] (plays Picking_Up animation, switches to Carrying pose, and displays the Cooler in the hotbar).
/// - Set down with [X] or [G] (hides the Cooler from the hotbar and ends the Carrying pose).
/// - Boarding the boat automatically stows the Cooler on deck (and hides it from the hotbar so tools can be used).
/// - Players must have the Fish Cooler (carried, aboard the boat, or nearby on the dock) to fish.
/// </summary>
[RequireComponent(typeof(Collider))]
public class FishBoxChest : MonoBehaviour
{
    public enum BoxState
    {
        PlacedOnGround,
        CarriedByPlayer,
        PlacedOnBoat
    }

    public static FishBoxChest Instance { get; private set; }

    private const string CoolerVisualRootName = "CoolerVisualRoot";

    [Header("Carry & Boat Attachment")]
    public float maxFishingProximity = 9.0f;
    public Vector3 carriedLocalPosition = new Vector3(0f, 0.94f, 0.46f);
    public Vector3 carriedLocalEuler = new Vector3(0f, 0f, 0f);
    public float carriedScale = 0.72f;
    public Vector3 boatDeckLocalPosition = new Vector3(-0.35f, 0.72f, 0.58f);
    public Vector3 boatDeckLocalEuler = new Vector3(0f, 90f, 0f);
    public float boatDeckScale = 0.86f;

    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();
    private BoxState state = BoxState.PlacedOnGround;
    private Transform carrierPlayer;
    private Animator carrierAnimator;
    private Transform leftHandBone;
    private Transform rightHandBone;
    private Transform nameplateTransform;
    private Outline interactOutline;
    private Vector3 originalScale = Vector3.one;
    private Collider[] solidColliders;
    private Collider[] triggerColliders;
    private bool isPickingUpPending;
    private bool hiddenForEnding;

    private bool PlayerInRange => playerColliders.Count > 0;
    public BoxState CurrentState => state;
    public bool IsCarriedByPlayer => state == BoxState.CarriedByPlayer;
    public bool IsOnBoat => state == BoxState.PlacedOnBoat;
    public bool IsHiddenForEnding => hiddenForEnding;

    void Awake()
    {
        if (Instance != null && Instance != this && !Instance.gameObject.name.EndsWith("_PendingDestroy"))
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Upgrade legacy wooden chest visuals saved in the scene into the marine cooler automatically
        BuildCoolerVisuals(transform);

        originalScale = transform.localScale;
        nameplateTransform = transform.Find("Nameplate");
        if (nameplateTransform != null)
        {
            nameplateTransform.gameObject.SetActive(false);
        }
        interactOutline = GetComponent<Outline>();
        if (interactOutline == null) interactOutline = gameObject.AddComponent<Outline>();
        interactOutline.OutlineColor = new Color(1.0f, 0.90f, 0.36f, 0.40f);
        interactOutline.RefreshRenderers();
        interactOutline.ShowOutline(false);
        CacheSolidColliders();
    }

    void Start()
    {
        if (state == BoxState.PlacedOnGround)
        {
            PlaceOnDefaultTable();
        }
    }

    /// <summary>
    /// Places the Fish Cooler cleanly on top of the cabin table by default at the start of the shift/day.
    /// Falls back to creating a weathered wooden table beside the pier if no cabin dining/coffee table exists.
    /// </summary>
    public void PlaceOnDefaultTable()
    {
        if (carrierPlayer != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(carrierPlayer)?.SetCarrying(false);
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        hotbar?.SetCoolerCarriedInHotbar(false);

        carrierPlayer = null;
        leftHandBone = null;
        rightHandBone = null;
        isPickingUpPending = false;
        playerColliders.Clear();

        transform.SetParent(null, true);
        transform.localScale = originalScale;
        state = BoxState.PlacedOnGround;
        SetSolidCollidersEnabled(true);
        SetTriggerCollidersEnabled(true);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);
        if (interactOutline != null) interactOutline.ShowOutline(false);

        if (TryFindCabinTableTop(out Vector3 tableTopPos, out float tableYaw))
        {
            transform.SetPositionAndRotation(tableTopPos, Quaternion.Euler(0f, tableYaw, 0f));
        }
        else
        {
            Vector3 fallbackTop = EnsureFallbackCoolerTable();
            transform.SetPositionAndRotation(fallbackTop, Quaternion.Euler(0f, -15f, 0f));
        }
    }

    /// <summary>
    /// Automatically stows and hides the Fish Cooler for Ending 1 ("Clear Waters") so the Fisherman
    /// walks completely empty-handed through the pier, cabin, basement, and graveyard epilogue.
    /// </summary>
    public void StowAndHideForEnding()
    {
        hiddenForEnding = true;

        if (carrierPlayer != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(carrierPlayer)?.SetCarrying(false);
        }
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(player.transform)?.SetCarrying(false);
        }

        FindAnyObjectByType<HotbarManager>()?.SetCoolerCarriedInHotbar(false);

        carrierPlayer = null;
        leftHandBone = null;
        rightHandBone = null;
        isPickingUpPending = false;
        playerColliders.Clear();

        transform.SetParent(null, true);
        transform.localScale = originalScale;
        state = BoxState.PlacedOnGround;

        SetSolidCollidersEnabled(false);
        SetTriggerCollidersEnabled(false);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);
        if (interactOutline != null) interactOutline.ShowOutline(false);

        Transform vr = transform.Find(CoolerVisualRootName);
        if (vr != null) vr.gameObject.SetActive(false);
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.enabled = false;
        }
        DeadweightHUD.Instance?.HidePrompt();
    }

    /// <summary>
    /// Restores the Fish Cooler visuals and table placement after leaving Ending 1 (e.g. Dev Preview reset or checkpoint reload).
    /// </summary>
    public void RestoreFromEndingHide()
    {
        if (!hiddenForEnding) return;
        hiddenForEnding = false;

        Transform vr = transform.Find(CoolerVisualRootName);
        if (vr != null) vr.gameObject.SetActive(true);
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.enabled = true;
        }
        PlaceOnDefaultTable();
    }

    public void RestorePlacedPositionForSave(Vector3 worldPos)
    {
        if (carrierPlayer != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(carrierPlayer)?.SetCarrying(false);
        }
        FindAnyObjectByType<HotbarManager>()?.SetCoolerCarriedInHotbar(false);

        carrierPlayer = null;
        leftHandBone = null;
        rightHandBone = null;
        isPickingUpPending = false;
        playerColliders.Clear();

        transform.SetParent(null, true);
        transform.localScale = originalScale;
        state = BoxState.PlacedOnGround;
        SetSolidCollidersEnabled(true);
        SetTriggerCollidersEnabled(true);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);
        if (interactOutline != null) interactOutline.ShowOutline(false);

        if (worldPos.y < -1.5f || worldPos.sqrMagnitude < 0.001f)
        {
            PlaceOnDefaultTable();
            return;
        }
        transform.position = worldPos;
    }

    private static bool TryFindCabinTableTop(out Vector3 topPos, out float yaw)
    {
        topPos = Vector3.zero;
        yaw = 0f;

        GameObject house = GameObject.Find("Cabin_House");
        if (house == null) return false;

        Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
        Transform bestTable = null;
        int bestPriority = -1;

        foreach (Transform t in cabinRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || !t.gameObject.activeInHierarchy) continue;
            string n = t.name;
            if (n.IndexOf("Table", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (n.IndexOf("Keepsake", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (n.IndexOf("Leg", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (n.IndexOf("Top", System.StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("PFB_", System.StringComparison.OrdinalIgnoreCase) < 0) continue;

            // Skip anything underground (basement)
            if (t.position.y < -0.5f) continue;

            int priority = 0;
            if (n.IndexOf("DiningTable", System.StringComparison.OrdinalIgnoreCase) >= 0) priority = 30;
            else if (n.IndexOf("CoffeeTable", System.StringComparison.OrdinalIgnoreCase) >= 0) priority = 20;
            else if (n.IndexOf("BedsideTable", System.StringComparison.OrdinalIgnoreCase) >= 0) priority = 10;
            else priority = 5;

            if (n.IndexOf("PFB_", System.StringComparison.OrdinalIgnoreCase) >= 0) priority += 5;

            if (priority > bestPriority)
            {
                bestPriority = priority;
                bestTable = t;
            }
        }

        if (bestTable == null) return false;

        Renderer[] rends = bestTable.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return false;

        Bounds b = default;
        bool hasAny = false;
        foreach (Renderer r in rends)
        {
            if (r == null || !r.enabled) continue;
            if (!hasAny) { b = r.bounds; hasAny = true; }
            else b.Encapsulate(r.bounds);
        }
        if (!hasAny) return false;

        topPos = new Vector3(b.center.x, b.max.y + 0.005f, b.center.z);
        yaw = bestTable.eulerAngles.y;
        return true;
    }

    private static Vector3 EnsureFallbackCoolerTable()
    {
        GameObject existing = GameObject.Find("FishCooler_Table");
        if (existing != null)
        {
            return existing.transform.position + Vector3.up * 0.805f;
        }

        GameObject table = new GameObject("FishCooler_Table");
        table.transform.SetPositionAndRotation(new Vector3(2.8f, 0f, 6.2f), Quaternion.Euler(0f, -15f, 0f));
        Material woodMat = CreateCoolerMaterial("CoolerTable_WoodMat", new Color(0.32f, 0.22f, 0.14f, 1f), 0.25f, 0.02f);

        CreatePart(table.transform, "TableTop", PrimitiveType.Cube, new Vector3(0f, 0.76f, 0f), new Vector3(1.25f, 0.08f, 0.78f), woodMat, withCollider: true);
        CreatePart(table.transform, "Leg_FL", PrimitiveType.Cube, new Vector3(-0.54f, 0.36f, 0.30f), new Vector3(0.08f, 0.72f, 0.08f), woodMat, withCollider: false);
        CreatePart(table.transform, "Leg_FR", PrimitiveType.Cube, new Vector3(0.54f, 0.36f, 0.30f), new Vector3(0.08f, 0.72f, 0.08f), woodMat, withCollider: false);
        CreatePart(table.transform, "Leg_BL", PrimitiveType.Cube, new Vector3(-0.54f, 0.36f, -0.30f), new Vector3(0.08f, 0.72f, 0.08f), woodMat, withCollider: false);
        CreatePart(table.transform, "Leg_BR", PrimitiveType.Cube, new Vector3(0.54f, 0.36f, -0.30f), new Vector3(0.08f, 0.72f, 0.08f), woodMat, withCollider: false);

        return table.transform.position + Vector3.up * 0.805f;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    private void UpdateNameplateForCooler()
    {
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);
    }

    /// <summary>
    /// Replaces legacy wooden crate parts with a recognizable insulated marine fishing cooler
    /// (marine-blue molded body, white overhanging hinged lid, side carry handles, front latches, skid base & drain plug).
    /// </summary>
    public static void BuildCoolerVisuals(Transform root)
    {
        if (root == null) return;
        if (root.Find(CoolerVisualRootName) != null) return;

        // Remove legacy wooden chest parts if present
        string[] legacyNames = { "ChestBody", "ChestLid", "IronBand_L", "IronBand_R", "IronLatch", "IceToteRim" };
        for (int i = 0; i < legacyNames.Length; i++)
        {
            Transform oldPart = root.Find(legacyNames[i]);
            if (oldPart != null)
            {
                if (Application.isPlaying) Destroy(oldPart.gameObject);
                else DestroyImmediate(oldPart.gameObject);
            }
        }

        GameObject visualRoot = new GameObject(CoolerVisualRootName);
        visualRoot.transform.SetParent(root, false);
        Transform vr = visualRoot.transform;

        Material bodyBlueMat = CreateCoolerMaterial("Cooler_BodyBlue_Mat", new Color(0.14f, 0.42f, 0.58f, 1f), 0.45f, 0.04f);
        Material ribBlueMat = CreateCoolerMaterial("Cooler_RibBlue_Mat", new Color(0.10f, 0.32f, 0.46f, 1f), 0.40f, 0.05f);
        Material lidWhiteMat = CreateCoolerMaterial("Cooler_LidWhite_Mat", new Color(0.90f, 0.92f, 0.94f, 1f), 0.50f, 0.02f);
        Material trimWhiteMat = CreateCoolerMaterial("Cooler_TrimWhite_Mat", new Color(0.80f, 0.84f, 0.87f, 1f), 0.38f, 0.04f);
        Material rubberDarkMat = CreateCoolerMaterial("Cooler_RubberDark_Mat", new Color(0.14f, 0.16f, 0.18f, 1f), 0.25f, 0.10f);
        Material metalLatchMat = CreateCoolerMaterial("Cooler_MetalLatch_Mat", new Color(0.70f, 0.74f, 0.78f, 1f), 0.65f, 0.75f);

        // 1. Dark non-slip base skirt / feet (y = 0.00..0.04)
        CreatePart(vr, "CoolerBase", PrimitiveType.Cube, new Vector3(0f, 0.022f, 0f), new Vector3(0.76f, 0.044f, 0.44f), rubberDarkMat, withCollider: false);

        // 2. Main marine-blue insulated tub (with single solid BoxCollider for ground collision)
        CreatePart(vr, "CoolerBody", PrimitiveType.Cube, new Vector3(0f, 0.225f, 0f), new Vector3(0.78f, 0.37f, 0.46f), bodyBlueMat, withCollider: true);

        // 3. White upper body collar / gasket lip
        CreatePart(vr, "CoolerRim", PrimitiveType.Cube, new Vector3(0f, 0.415f, 0f), new Vector3(0.80f, 0.036f, 0.48f), trimWhiteMat, withCollider: false);

        // 4. White hinged insulated lid with overhanging rim + slight top inset
        CreatePart(vr, "CoolerLid", PrimitiveType.Cube, new Vector3(0f, 0.465f, 0f), new Vector3(0.83f, 0.078f, 0.51f), lidWhiteMat, withCollider: false);
        CreatePart(vr, "CoolerLidTopCap", PrimitiveType.Cube, new Vector3(0f, 0.508f, 0f), new Vector3(0.72f, 0.018f, 0.40f), trimWhiteMat, withCollider: false);

        // 5. Recessed lid cup-holder rings (subtle cooler top detail)
        CreatePart(vr, "CupHolder_L", PrimitiveType.Cylinder, new Vector3(-0.24f, 0.514f, 0.08f), new Vector3(0.085f, 0.008f, 0.085f), rubberDarkMat, withCollider: false);
        CreatePart(vr, "CupHolder_R", PrimitiveType.Cylinder, new Vector3(0.24f, 0.514f, 0.08f), new Vector3(0.085f, 0.008f, 0.085f), rubberDarkMat, withCollider: false);

        // 6. Molded vertical reinforcement ribs on front and back
        float[] ribX = { -0.26f, -0.09f, 0.09f, 0.26f };
        for (int i = 0; i < ribX.Length; i++)
        {
            CreatePart(vr, $"FrontRib_{i}", PrimitiveType.Cube, new Vector3(ribX[i], 0.22f, 0.232f), new Vector3(0.035f, 0.29f, 0.014f), ribBlueMat, withCollider: false);
            CreatePart(vr, $"BackRib_{i}", PrimitiveType.Cube, new Vector3(ribX[i], 0.22f, -0.232f), new Vector3(0.035f, 0.29f, 0.014f), ribBlueMat, withCollider: false);
        }

        // 7. Two front draw latches spanning across the lid seam
        float[] latchX = { -0.22f, 0.22f };
        for (int i = 0; i < latchX.Length; i++)
        {
            CreatePart(vr, $"LatchBase_{i}", PrimitiveType.Cube, new Vector3(latchX[i], 0.405f, 0.252f), new Vector3(0.068f, 0.135f, 0.032f), rubberDarkMat, withCollider: false);
            CreatePart(vr, $"LatchClasp_{i}", PrimitiveType.Cube, new Vector3(latchX[i], 0.445f, 0.265f), new Vector3(0.048f, 0.055f, 0.018f), metalLatchMat, withCollider: false);
        }

        // 8. Rear lid hinges
        CreatePart(vr, "Hinge_L", PrimitiveType.Cube, new Vector3(-0.22f, 0.435f, -0.250f), new Vector3(0.08f, 0.08f, 0.025f), rubberDarkMat, withCollider: false);
        CreatePart(vr, "Hinge_R", PrimitiveType.Cube, new Vector3(0.22f, 0.435f, -0.250f), new Vector3(0.08f, 0.08f, 0.025f), rubberDarkMat, withCollider: false);

        // 9. Side carry handles (left & right brackets + grip bars)
        BuildSideHandle(vr, -1f, trimWhiteMat, rubberDarkMat);
        BuildSideHandle(vr, 1f, trimWhiteMat, rubberDarkMat);

        // 10. Lower-right drain plug
        GameObject plug = CreatePart(vr, "DrainPlug", PrimitiveType.Cylinder, new Vector3(0.398f, 0.095f, 0.12f), new Vector3(0.045f, 0.018f, 0.045f), trimWhiteMat, withCollider: false);
        plug.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
    }

    private static void BuildSideHandle(Transform parent, float sideSign, Material bracketMat, Material gripMat)
    {
        string side = sideSign < 0f ? "L" : "R";
        float xWall = sideSign * 0.405f;
        float xGrip = sideSign * 0.445f;

        CreatePart(parent, $"HandleMountF_{side}", PrimitiveType.Cube, new Vector3(xWall, 0.34f, 0.11f), new Vector3(0.05f, 0.045f, 0.04f), bracketMat, withCollider: false);
        CreatePart(parent, $"HandleMountB_{side}", PrimitiveType.Cube, new Vector3(xWall, 0.34f, -0.11f), new Vector3(0.05f, 0.045f, 0.04f), bracketMat, withCollider: false);
        CreatePart(parent, $"HandleGrip_{side}", PrimitiveType.Cube, new Vector3(xGrip, 0.305f, 0f), new Vector3(0.036f, 0.042f, 0.25f), gripMat, withCollider: false);
    }

    private static GameObject CreatePart(
        Transform parent,
        string name,
        PrimitiveType primitive,
        Vector3 localPos,
        Vector3 localScale,
        Material mat,
        bool withCollider)
    {
        GameObject obj = GameObject.CreatePrimitive(primitive);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;
        obj.transform.localScale = localScale;
        if (!withCollider)
        {
            Collider col = obj.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
        }
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return obj;
    }

    private static Material CreateCoolerMaterial(string name, Color color, float smoothness, float metallic)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        return mat;
    }

    private void CacheSolidColliders()
    {
        List<Collider> solids = new List<Collider>();
        List<Collider> triggers = new List<Collider>();
        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (c == null) continue;
            if (c.isTrigger) triggers.Add(c);
            else solids.Add(c);
        }
        solidColliders = solids.ToArray();
        triggerColliders = triggers.ToArray();
    }

    private void SetSolidCollidersEnabled(bool enabled)
    {
        if (solidColliders == null || solidColliders.Length == 0) CacheSolidColliders();
        for (int i = 0; i < solidColliders.Length; i++)
        {
            if (solidColliders[i] != null) solidColliders[i].enabled = enabled;
        }
    }

    private void SetTriggerCollidersEnabled(bool enabled)
    {
        if (triggerColliders == null || triggerColliders.Length == 0) CacheSolidColliders();
        for (int i = 0; i < triggerColliders.Length; i++)
        {
            if (triggerColliders[i] != null) triggerColliders[i].enabled = enabled;
        }
    }

    public static bool HasCoolerForSelling(Transform playerTransform)
    {
        FishBoxChest box = Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (box == null) return true; // graceful fallback if scene has no FishBox

        if (box.state == BoxState.CarriedByPlayer) return true;
        if (box.state == BoxState.PlacedOnBoat) return false;
        if (playerTransform == null) return false;

        return Vector3.Distance(playerTransform.position, box.transform.position) <= 4.5f;
    }

    public static bool HasFishBoxForFishing(Transform playerTransform)
    {
        FishBoxChest box = Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (box == null) return true; // graceful fallback if scene has no FishBox

        if (box.state == BoxState.CarriedByPlayer) return true;

        bool playerOnBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        if (playerOnBoat)
        {
            return box.state == BoxState.PlacedOnBoat;
        }

        if (playerTransform == null) return true;
        return Vector3.Distance(playerTransform.position, box.transform.position) <= box.maxFishingProximity;
    }

    void Update()
    {
        // Self-healing Ending 1 epilogue guard: automatically stow & hide the Fish Cooler once peace is restored
        if (!hiddenForEnding && InsanityManager.Instance != null && InsanityManager.Instance.IsPeaceRestored)
        {
            StowAndHideForEnding();
            return;
        }
        if (hiddenForEnding)
        {
            if (interactOutline != null && interactOutline.enabled) interactOutline.ShowOutline(false);
            return;
        }

        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool canHighlight = state == BoxState.PlacedOnGround
                            && !isPickingUpPending
                            && PlayerInRange
                            && !aboardBoat
                            && !BlackwaterInputGuard.IsUiBlockingGameplay;
        if (interactOutline != null && interactOutline.enabled != canHighlight)
        {
            interactOutline.ShowOutline(canHighlight);
        }

        if (BlackwaterInputGuard.IsUiBlockingGameplay) return;

        // Place carried Fish Cooler down on the ground with [X]
        if (state == BoxState.CarriedByPlayer)
        {
            if (Input.GetKeyDown(KeyCode.X) && !PlayerCarryPickupAnimator.IsPlayerPickingUp)
            {
                PlaceOnGroundInFrontOfPlayer();
            }
            return;
        }

        if (state == BoxState.PlacedOnBoat || isPickingUpPending) return;
        if (!PlayerInRange) return;
        if (aboardBoat) return;

        int fishCount = DeadweightInventory.Instance != null ? DeadweightInventory.Instance.CaughtItems.Count : 0;
        DeadweightHUD.Instance?.ShowPrompt($"Fish Cooler ({fishCount} caught)  —  [E] Pick Up & Carry  |  [I] View Fish");

        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            DeadweightHUD.Instance?.HidePrompt();
            BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
            if (player != null)
            {
                BeginPickUpWithAnimation(player.transform);
            }
        }
    }

    void LateUpdate()
    {
        if (state != BoxState.CarriedByPlayer || carrierPlayer == null) return;

        // Track between the player's hands during the Carrying animation so the cooler rides naturally in both arms
        if (leftHandBone != null && rightHandBone != null)
        {
            Vector3 handMid = (leftHandBone.position + rightHandBone.position) * 0.5f;
            Vector3 desiredWorldPos = handMid + carrierPlayer.forward * 0.14f - Vector3.up * 0.14f;

            // Keep cooler cleanly in front of the Fisherman's chest/forearms with zero torso clipping
            Vector3 localCheck = carrierPlayer.InverseTransformPoint(desiredWorldPos);
            localCheck.z = Mathf.Clamp(localCheck.z, 0.42f, 0.64f);
            localCheck.y = Mathf.Clamp(localCheck.y, 0.76f, 1.18f);
            localCheck.x = Mathf.Clamp(localCheck.x, -0.14f, 0.14f);

            transform.position = carrierPlayer.TransformPoint(localCheck);
            transform.rotation = carrierPlayer.rotation * Quaternion.Euler(carriedLocalEuler);
        }
    }

    public void BeginPickUpWithAnimation(Transform player)
    {
        if (player == null || isPickingUpPending || state == BoxState.CarriedByPlayer) return;

        PlayerCarryPickupAnimator animDriver = PlayerCarryPickupAnimator.GetOrAdd(player);
        if (animDriver == null)
        {
            PickUpByPlayer(player);
            return;
        }

        isPickingUpPending = true;
        bool started = animDriver.PlayPickupSequence(
            transform.position,
            grabDelay: 0.26f,
            recoveryDuration: 0.14f,
            onGrabMoment: () =>
            {
                isPickingUpPending = false;
                PickUpByPlayer(player);
            },
            onFinished: () =>
            {
                isPickingUpPending = false;
            });

        if (!started)
        {
            isPickingUpPending = false;
        }
    }

    public void PickUpByPlayer(Transform player)
    {
        if (player == null) return;
        carrierPlayer = player;
        state = BoxState.CarriedByPlayer;
        playerColliders.Clear();

        CacheCarrierHandBones(player);

        SetSolidCollidersEnabled(false);
        SetTriggerCollidersEnabled(false);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);

        transform.SetParent(player, false);
        transform.localPosition = carriedLocalPosition;
        transform.localRotation = Quaternion.Euler(carriedLocalEuler);
        transform.localScale = originalScale * carriedScale;

        PlayerCarryPickupAnimator.GetOrAdd(player)?.SetCarrying(true);
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CoolerPickup, transform.position, 0.78f);

        // Show Fish Cooler in the hotbar while carrying
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        hotbar?.SetCoolerCarriedInHotbar(true);

        // If the player boarded the boat while the pickup animation was finishing, immediately stow on deck!
        if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard)
        {
            OnPlayerBoardBoat(BoatController.ActiveBoat);
            return;
        }

        DeadweightHUD.Instance?.ShowNotification(
            "Carrying Fish Cooler! Bring it to the pier/boat to fish, press [I] to inspect catches, or [X] / [G] to drop.",
            3.4f);
    }

    private void CacheCarrierHandBones(Transform player)
    {
        carrierAnimator = player != null ? player.GetComponentInChildren<Animator>() : null;
        if (carrierAnimator != null && carrierAnimator.isHuman)
        {
            leftHandBone = carrierAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHandBone = carrierAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        }
        else
        {
            leftHandBone = null;
            rightHandBone = null;
        }
    }

    public void PlaceOnGroundInFrontOfPlayer()
    {
        // If aboard the boat, stow cleanly onto the boat deck instead of detaching into the water
        if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard)
        {
            OnPlayerBoardBoat(BoatController.ActiveBoat);
            return;
        }

        if (carrierPlayer == null)
        {
            BasicBehaviour p = FindAnyObjectByType<BasicBehaviour>();
            if (p != null) carrierPlayer = p.transform;
        }

        Vector3 dropPos = carrierPlayer != null
            ? carrierPlayer.position + carrierPlayer.forward * 1.15f
            : transform.position;
        Quaternion dropRot = carrierPlayer != null
            ? Quaternion.Euler(0f, carrierPlayer.eulerAngles.y, 0f)
            : Quaternion.identity;

        // Raycast downward to rest squarely on dock deck or shoreline ground
        if (Physics.Raycast(dropPos + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
        {
            dropPos.y = hit.point.y;
        }
        else
        {
            dropPos.y = 0f;
        }

        transform.SetParent(null, true);
        transform.SetPositionAndRotation(dropPos, dropRot);
        transform.localScale = originalScale;
        state = BoxState.PlacedOnGround;

        SetSolidCollidersEnabled(true);
        SetTriggerCollidersEnabled(true);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);
        if (interactOutline != null) interactOutline.ShowOutline(false);

        if (carrierPlayer != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(carrierPlayer)?.SetCarrying(false);
        }

        // Remove Fish Cooler from the hotbar when dropped
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        hotbar?.SetCoolerCarriedInHotbar(false);
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CoolerDrop, dropPos, 0.82f);

        DeadweightHUD.Instance?.ShowNotification("Dropped Fish Cooler. Fish near it or press [E] to pick it back up.", 2.6f);
    }

    public void OnPlayerBoardBoat(BoatController boat)
    {
        if (boat == null) return;
        if (state != BoxState.CarriedByPlayer) return;

        state = BoxState.PlacedOnBoat;
        SetSolidCollidersEnabled(false);
        SetTriggerCollidersEnabled(false);
        if (nameplateTransform != null) nameplateTransform.gameObject.SetActive(false);

        transform.SetParent(boat.transform, false);
        transform.localPosition = boatDeckLocalPosition;
        transform.localRotation = Quaternion.Euler(boatDeckLocalEuler);
        transform.localScale = originalScale * boatDeckScale;

        if (carrierPlayer != null)
        {
            PlayerCarryPickupAnimator.GetOrAdd(carrierPlayer)?.SetCarrying(false);
        }

        // Hide Cooler from the hotbar while stowed on the boat deck so Rod/Rifle can be used freely
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        hotbar?.SetCoolerCarriedInHotbar(false);

        DeadweightHUD.Instance?.ShowNotification("Stowed Fish Cooler onto the boat deck! Ready to fish in deep water.", 3.2f);
    }

    public void OnPlayerDisembarkBoat(Transform player)
    {
        if (state != BoxState.PlacedOnBoat || player == null) return;
        PickUpByPlayer(player);
    }

    void OnTriggerEnter(Collider other)
    {
        if (state == BoxState.PlacedOnGround && IsPlayer(other))
        {
            playerColliders.Add(other);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (playerColliders.Remove(other) && playerColliders.Count == 0)
        {
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    void OnDisable()
    {
        playerColliders.Clear();
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
