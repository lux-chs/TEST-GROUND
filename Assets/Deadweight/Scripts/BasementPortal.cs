using UnityEngine;

/// <summary>
/// Interactive [E] transition point between the Furnished Cabin and the
/// underground 3D Basement asset (Basement.fbx).
/// </summary>
[RequireComponent(typeof(Collider))]
public class BasementPortal : MonoBehaviour
{
    public string promptText = "Press [E] to Enter Basement";
    public Transform destinationPoint;
    public float cooldownSeconds = 0.6f;

    private bool playerInRange;
    private Transform playerRoot;
    private static float lastTeleportTime = -10f;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        if (!playerInRange || destinationPoint == null || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        DeadweightHUD.Instance?.ShowPrompt(promptText);

        if (Input.GetKeyDown(KeyCode.E)
            && Time.unscaledTime - lastTeleportTime >= cooldownSeconds
            && BlackwaterInputGuard.TryConsumeInteract())
        {
            TeleportPlayer();
        }
    }

    private void TeleportPlayer()
    {
        if (playerRoot == null || destinationPoint == null) return;

        lastTeleportTime = Time.unscaledTime;
        Physics.SyncTransforms();

        Vector3 targetPos = destinationPoint.position;

        // Raycast downward from above destination to snap feet cleanly onto the walkable surface
        // (ignoring triggers and exterior ground Plane if teleporting underground)
        bool goingUnderground = targetPos.y < -0.5f;
        RaycastHit[] hits = Physics.RaycastAll(
            targetPos + Vector3.up * 2.0f,
            Vector3.down,
            6.0f,
            ~0,
            QueryTriggerInteraction.Ignore);

        float bestY = float.NegativeInfinity;
        bool foundFloor = false;
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(playerRoot)) continue;
            if (goingUnderground && (h.collider is TerrainCollider || h.collider.gameObject.name == "Plane")) continue;
            // Only accept upward-facing walkable surfaces
            if (h.normal.y < 0.5f) continue;

            if (h.point.y > bestY)
            {
                bestY = h.point.y;
                foundFloor = true;
            }
        }

        if (foundFloor)
        {
            targetPos.y = bestY + 0.08f;
        }

        // If entering the basement, pre-ignore exterior ground collision before moving the player
        if (goingUnderground)
        {
            BasementVolume vol = FindAnyObjectByType<BasementVolume>();
            if (vol != null)
            {
                vol.ForceIgnoreGroundForPlayer(playerRoot);
            }
        }

        Rigidbody rb = playerRoot.GetComponent<Rigidbody>();
        if (rb != null)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
            rb.angularVelocity = Vector3.zero;
            rb.position = targetPos;
        }

        playerRoot.position = targetPos;
        playerRoot.rotation = Quaternion.Euler(0f, destinationPoint.eulerAngles.y, 0f);
        Physics.SyncTransforms();

        playerInRange = false;
        DeadweightHUD.Instance?.HidePrompt();
    }

    void OnTriggerEnter(Collider other)
    {
        Transform root = FindPlayerRoot(other);
        if (root != null)
        {
            playerRoot = root;
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        Transform root = FindPlayerRoot(other);
        if (root != null && root == playerRoot)
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    private static Transform FindPlayerRoot(Collider other)
    {
        BasicBehaviour bb = other.GetComponentInParent<BasicBehaviour>();
        if (bb != null) return bb.transform;
        if (other.CompareTag("Player")) return other.transform.root;
        return null;
    }
}
