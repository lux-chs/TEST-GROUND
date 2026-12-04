using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Temporarily disables collision between the player and the exterior terrain/ground
/// while the player is inside the connected basement stairwell annex or underground basement.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BasementVolume : MonoBehaviour
{
    public Transform safeSpawnPoint;
    public float minSafeY = -20f;
    [Tooltip("Keep Basement3D always visible so the player can see straight down the stairs when opening the door.")]
    public bool alwaysKeepBasementVisible = true;

    private readonly List<Collider> ignoredGrounds = new List<Collider>();
    private Collider playerCollider;
    private Transform trackedPlayer;
    private int insideCount;
    private bool groundCollisionIgnored;
    private Transform basementVisualRoot;
    private bool basementVisualsVisible = true;

    void Start()
    {
        CacheBasementVisualRoot();
        UpdateBasementVisibility(force: true);
    }

    private void CacheBasementVisualRoot()
    {
        if (basementVisualRoot != null) return;
        Transform houseRoot = transform.root;
        if (houseRoot != null)
        {
            basementVisualRoot = houseRoot.Find(CabinHouseBuilder.BasementMarkerName);
        }
        if (basementVisualRoot == null)
        {
            GameObject found = GameObject.Find(CabinHouseBuilder.BasementMarkerName);
            if (found != null) basementVisualRoot = found.transform;
        }
    }

    private void UpdateBasementVisibility(bool force = false, bool forceVisible = false)
    {
        CacheBasementVisualRoot();
        if (basementVisualRoot == null) return;

        bool shouldBeVisible = alwaysKeepBasementVisible
            || forceVisible
            || insideCount > 0
            || (trackedPlayer != null && trackedPlayer.position.y <= -0.25f);

        if (!force && shouldBeVisible == basementVisualsVisible) return;

        basementVisualsVisible = shouldBeVisible;
        foreach (Renderer r in basementVisualRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.enabled = shouldBeVisible;
        }
        foreach (Light l in basementVisualRoot.GetComponentsInChildren<Light>(true))
        {
            if (l != null) l.enabled = shouldBeVisible;
        }
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    public void ForceIgnoreGroundForPlayer(Transform playerRoot)
    {
        if (playerRoot == null) return;
        trackedPlayer = playerRoot;
        if (playerCollider == null)
        {
            playerCollider = playerRoot.GetComponent<Collider>();
        }
        if (playerCollider != null)
        {
            SetGroundCollisionIgnored(true);
        }
        UpdateBasementVisibility(force: true, forceVisible: true);
    }

    void FixedUpdate()
    {
        if (trackedPlayer == null)
        {
            BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>();
            if (bb != null)
            {
                trackedPlayer = bb.transform;
                if (playerCollider == null) playerCollider = bb.GetComponent<Collider>();
            }
        }

        // Keep exterior ground collision disabled anytime the player is inside any stairwell/basement trigger
        // OR physically below ground level (prevents ever hitting the invisible Plane mid-staircase).
        bool underground = trackedPlayer != null && trackedPlayer.position.y < -0.18f;
        bool shouldIgnore = insideCount > 0 || underground;
        if (playerCollider != null && shouldIgnore != groundCollisionIgnored)
        {
            SetGroundCollisionIgnored(shouldIgnore);
        }

        UpdateBasementVisibility();

        if (safeSpawnPoint == null) return;

        if (trackedPlayer != null && trackedPlayer.position.y < minSafeY)
        {
            Rigidbody rb = trackedPlayer.GetComponent<Rigidbody>();
            if (rb != null)
            {
#if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
#else
                rb.velocity = Vector3.zero;
#endif
                rb.angularVelocity = Vector3.zero;
                rb.position = safeSpawnPoint.position;
            }
            trackedPlayer.position = safeSpawnPoint.position;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null) return;

        trackedPlayer = player.transform;
        if (playerCollider == null)
        {
            playerCollider = player.GetComponent<Collider>();
        }

        insideCount++;
        if (playerCollider != null && !groundCollisionIgnored)
        {
            SetGroundCollisionIgnored(true);
        }
        UpdateBasementVisibility();
    }

    void OnTriggerExit(Collider other)
    {
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null) return;

        insideCount = Mathf.Max(0, insideCount - 1);
        bool underground = trackedPlayer != null && trackedPlayer.position.y < -0.18f;
        if (insideCount == 0 && !underground && playerCollider != null && groundCollisionIgnored)
        {
            SetGroundCollisionIgnored(false);
        }
        UpdateBasementVisibility();
    }

    private void SetGroundCollisionIgnored(bool ignore)
    {
        groundCollisionIgnored = ignore;
        if (ignore)
        {
            ignoredGrounds.Clear();
            // Find any TerrainCollider or large ground colliders near y=0 not belonging to the cabin
            TerrainCollider[] terrains = FindObjectsByType<TerrainCollider>();
            foreach (TerrainCollider tc in terrains)
            {
                if (tc != null && tc.enabled)
                {
                    Physics.IgnoreCollision(playerCollider, tc, true);
                    ignoredGrounds.Add(tc);
                }
            }

            Collider[] allCols = FindObjectsByType<Collider>();
            foreach (Collider c in allCols)
            {
                if (c == null || c.isTrigger || c == playerCollider) continue;
                if (c.transform.IsChildOf(transform.root)) continue;
                bool isRootPlane = c.gameObject.name == "Plane" || c.gameObject.name == "Harbor_GroundCollider";
                if (isRootPlane || (c.bounds.size.x >= 20f && c.bounds.size.z >= 20f && c.bounds.max.y <= 0.5f))
                {
                    Physics.IgnoreCollision(playerCollider, c, true);
                    ignoredGrounds.Add(c);
                }
            }
        }
        else
        {
            foreach (Collider c in ignoredGrounds)
            {
                if (c != null && playerCollider != null)
                {
                    Physics.IgnoreCollision(playerCollider, c, false);
                }
            }
            ignoredGrounds.Clear();
        }
    }
}
