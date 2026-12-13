using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3rd-person friendly door interaction for FurnishedCabin animated doors
/// (PFB_DoorDouble, PFB_DoorSingle_Open). Replaces MoveObjectController's
/// FPS raycast/Fire1 logic with a proximity trigger + [E] key + DeadweightHUD prompt.
/// </summary>
[RequireComponent(typeof(Collider))]
public class FurnishedCabinDoor : MonoBehaviour
{
    public string doorLabel = "Cabin Door";
    public Animator doorAnimator;

    private readonly List<string> openBoolParams = new List<string>();
    private readonly List<Collider> leafColliders = new List<Collider>();
    private bool isOpen;
    private bool playerInRange;
    private Transform trackedPlayer;
    private Outline interactOutline;
    private Vector3 cachedStationaryCenter;
    private bool hasCachedStationaryCenter;

    public bool IsOpen => isOpen;

    public bool IsMainFrontDoor
    {
        get
        {
            if (!string.IsNullOrEmpty(doorLabel) &&
                doorLabel.IndexOf("Front", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            Transform doorRoot = doorAnimator != null ? doorAnimator.transform : transform.parent;
            if (doorRoot != null &&
                doorRoot.name.IndexOf("Double", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }
    }

    public Transform DoorRoot => doorAnimator != null ? doorAnimator.transform : (transform.parent != null ? transform.parent : transform);

    public IReadOnlyList<Collider> LeafColliders
    {
        get
        {
            if (leafColliders.Count == 0) CacheLeafColliders();
            return leafColliders;
        }
    }

    public bool ContainsCollider(Collider col)
    {
        if (col == null) return false;
        if (col.gameObject == gameObject) return true;
        if (leafColliders.Count == 0) CacheLeafColliders();
        for (int i = 0; i < leafColliders.Count; i++)
        {
            if (leafColliders[i] == col) return true;
        }
        Transform root = DoorRoot;
        return root != null && col.transform.IsChildOf(root);
    }

    public Vector3 GetDoorWorldCenter()
    {
        if (hasCachedStationaryCenter)
        {
            return cachedStationaryCenter;
        }

        if (gameObject.name.IndexOf("Trigger", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return transform.position;
        }

        Transform root = DoorRoot;
        if (root != null)
        {
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                if (r.gameObject.name.StartsWith("__DeadweightOutline")) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }
            if (hasBounds) return combined.center;
        }
        return transform.position;
    }

    public bool OpenByEnemy()
    {
        if (isOpen) return false;
        SetOpen(true);
        return true;
    }

    public void SetOpen(bool open)
    {
        if (isOpen == open)
        {
            ApplyLeafColliderState();
            return;
        }

        isOpen = open;
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CabinDoorCreak, transform.position, 0.65f);
        if (doorAnimator != null)
        {
            if (!doorAnimator.enabled) doorAnimator.enabled = true;
            if (openBoolParams.Count == 0) DiscoverBoolParameters();

            foreach (string param in openBoolParams)
            {
                doorAnimator.SetBool(param, isOpen);
            }
        }

        ApplyLeafColliderState();
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Awake()
    {
        if (doorAnimator == null)
        {
            doorAnimator = GetComponentInParent<Animator>() ?? GetComponentInChildren<Animator>();
        }

        DiscoverBoolParameters();
        CacheLeafColliders();
        SyncInitialOpenState();
        ApplyLeafColliderState();

        // Capture stationary doorway threshold center once while closed so swinging leaves never drift GetDoorWorldCenter()
        cachedStationaryCenter = GetDoorWorldCenter();
        hasCachedStationaryCenter = true;
    }

    private void DiscoverBoolParameters()
    {
        openBoolParams.Clear();
        if (doorAnimator == null || doorAnimator.runtimeAnimatorController == null) return;

        foreach (AnimatorControllerParameter p in doorAnimator.parameters)
        {
            if (p.type == AnimatorControllerParameterType.Bool &&
                p.name.StartsWith("isOpen_Obj_"))
            {
                openBoolParams.Add(p.name);
            }
        }

        // Fallback to standard FurnishedCabin parameter name
        if (openBoolParams.Count == 0)
        {
            openBoolParams.Add("isOpen_Obj_1");
        }
    }

    void Update()
    {
        // Guard against teleports (e.g., Dev Boss skip or boat board) that skip OnTriggerExit
        if (playerInRange)
        {
            if (trackedPlayer == null)
            {
                BasicBehaviour p = FindAnyObjectByType<BasicBehaviour>();
                if (p != null) trackedPlayer = p.transform;
            }
            bool teleportedAway = trackedPlayer == null
                || Vector3.Distance(trackedPlayer.position, GetDoorWorldCenter()) > 4.2f
                || (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard);
            if (teleportedAway)
            {
                playerInRange = false;
                DeadweightHUD.Instance?.HidePrompt();
            }
        }

        bool canHighlight = playerInRange && !BlackwaterInputGuard.IsUiBlockingGameplay;
        if (interactOutline == null)
        {
            Transform doorRoot = doorAnimator != null ? doorAnimator.transform : (transform.parent != null ? transform.parent : transform);
            interactOutline = doorRoot.GetComponent<Outline>();
            if (interactOutline == null) interactOutline = doorRoot.gameObject.AddComponent<Outline>();
            interactOutline.OutlineColor = new Color(1.0f, 0.90f, 0.42f, 0.34f);
            interactOutline.ShowOutline(false);
        }
        if (interactOutline != null && interactOutline.enabled != canHighlight)
        {
            interactOutline.ShowOutline(canHighlight);
        }

        if (!canHighlight) return;

        DeadweightHUD.Instance?.ShowPrompt(
            isOpen ? $"[E] Close {doorLabel}" : $"[E] Open {doorLabel}");

        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            ToggleDoor();
        }
    }

    public void ToggleDoor()
    {
        SetOpen(!isOpen);
    }

    private void CacheLeafColliders()
    {
        leafColliders.Clear();
        Transform doorRoot = doorAnimator != null ? doorAnimator.transform : transform.parent;
        if (doorRoot == null) return;

        foreach (Collider c in doorRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger || c.gameObject == gameObject) continue;
            leafColliders.Add(c);
        }
    }

    private void SyncInitialOpenState()
    {
        if (doorAnimator != null && openBoolParams.Count > 0)
        {
            foreach (string param in openBoolParams)
            {
                if (doorAnimator.GetBool(param))
                {
                    isOpen = true;
                    return;
                }
            }
        }

        // PFB_DoorSingle_Open prefabs start visually swung open (~88 deg)
        Transform doorRoot = doorAnimator != null ? doorAnimator.transform : transform.parent;
        if (doorRoot != null && doorRoot.name.IndexOf("Open", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            isOpen = true;
        }
    }

    private void ApplyLeafColliderState()
    {
        // Disable solid leaf colliders while open so a 3rd-person Rigidbody capsule never snags in doorways
        for (int i = 0; i < leafColliders.Count; i++)
        {
            Collider c = leafColliders[i];
            if (c == null) continue;
            // DoorSingle ships with duplicate BoxCollider + MeshCollider; keep MeshCollider off to prevent double-snags
            if (c is MeshCollider && c.GetComponent<BoxCollider>() != null)
            {
                c.enabled = false;
                continue;
            }
            c.enabled = !isOpen;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other))
        {
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other))
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
