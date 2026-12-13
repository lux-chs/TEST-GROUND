using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class SwingDoor : MonoBehaviour
{
    [Header("Door Settings")]
    public string doorLabel = "Door";
    public Transform doorPivot;
    public Vector3 openLocalEulerAngles = new Vector3(0f, 90f, 0f);
    public float swingSpeed = 5f;
    public bool startOpen = false;
    [Tooltip("Disable solid colliders on the swinging door leaf while open so 3rd-person characters never snag.")]
    public bool disableLeafCollidersWhenOpen = true;

    private readonly List<Collider> leafColliders = new List<Collider>();
    private bool isOpen;
    private bool playerInRange;
    private Transform trackedPlayer;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    public bool IsOpen => isOpen;

    public bool ContainsCollider(Collider col)
    {
        if (col == null) return false;
        if (col.gameObject == gameObject) return true;
        for (int i = 0; i < leafColliders.Count; i++)
        {
            if (leafColliders[i] == col) return true;
        }
        return doorPivot != null && col.transform.IsChildOf(doorPivot);
    }

    public bool OpenByEnemy()
    {
        if (isOpen) return false;
        isOpen = true;
        ApplyLeafColliderState();
        return true;
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Start()
    {
        if (doorPivot == null) doorPivot = transform;
        closedRotation = doorPivot.localRotation;
        openRotation = closedRotation * Quaternion.Euler(openLocalEulerAngles);
        isOpen = startOpen;
        if (isOpen) doorPivot.localRotation = openRotation;

        CacheLeafColliders();
        ApplyLeafColliderState();
    }

    void Update()
    {
        if (doorPivot != null)
        {
            Quaternion target = isOpen ? openRotation : closedRotation;
            doorPivot.localRotation = Quaternion.Slerp(doorPivot.localRotation, target, Time.deltaTime * swingSpeed);
        }

        if (playerInRange)
        {
            if (trackedPlayer == null)
            {
                BasicBehaviour p = FindAnyObjectByType<BasicBehaviour>();
                if (p != null) trackedPlayer = p.transform;
            }
            bool teleportedAway = trackedPlayer == null
                || Vector3.Distance(trackedPlayer.position, transform.position) > 4.2f
                || (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard);
            if (teleportedAway)
            {
                playerInRange = false;
                DeadweightHUD.Instance?.HidePrompt();
            }
        }

        if (!playerInRange || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        DeadweightHUD.Instance?.ShowPrompt(isOpen ? $"[E] Close {doorLabel}" : $"[E] Open {doorLabel}");
        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            ToggleDoor();
        }
    }

    public void ToggleDoor()
    {
        isOpen = !isOpen;
        DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CabinDoorCreak, transform.position, 0.65f);
        ApplyLeafColliderState();
    }

    private void CacheLeafColliders()
    {
        leafColliders.Clear();
        if (doorPivot == null) return;
        foreach (Collider c in doorPivot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger || c.gameObject == gameObject) continue;
            leafColliders.Add(c);
        }
    }

    private void ApplyLeafColliderState()
    {
        if (!disableLeafCollidersWhenOpen) return;
        for (int i = 0; i < leafColliders.Count; i++)
        {
            if (leafColliders[i] != null)
            {
                leafColliders[i].enabled = !isOpen;
            }
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }
}
