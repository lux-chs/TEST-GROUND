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
        if (!playerInRange || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        DeadweightHUD.Instance?.ShowPrompt(
            isOpen ? $"[E] Close {doorLabel}" : $"[E] Open {doorLabel}");

        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            ToggleDoor();
        }
    }

    public void ToggleDoor()
    {
        isOpen = !isOpen;
        if (doorAnimator == null) return;

        if (!doorAnimator.enabled) doorAnimator.enabled = true;
        if (openBoolParams.Count == 0) DiscoverBoolParameters();

        foreach (string param in openBoolParams)
        {
            doorAnimator.SetBool(param, isOpen);
        }

        ApplyLeafColliderState();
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
