using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Temporarily disables collision between the player and the exterior terrain/ground
/// while the player is inside the cabin stairwell or underground basement.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BasementVolume : MonoBehaviour
{
    public Transform safeSpawnPoint;
    public float minSafeY = -20f;

    private readonly List<Collider> ignoredGrounds = new List<Collider>();
    private Collider playerCollider;
    private Transform trackedPlayer;
    private int insideCount;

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
    }

    void FixedUpdate()
    {
        if (safeSpawnPoint == null) return;

        if (trackedPlayer == null)
        {
            BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>();
            if (bb != null) trackedPlayer = bb.transform;
        }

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
        if (insideCount == 1 && playerCollider != null)
        {
            SetGroundCollisionIgnored(true);
        }
    }

    void OnTriggerExit(Collider other)
    {
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null) return;

        insideCount = Mathf.Max(0, insideCount - 1);
        if (insideCount == 0 && playerCollider != null)
        {
            SetGroundCollisionIgnored(false);
        }
    }

    private void SetGroundCollisionIgnored(bool ignore)
    {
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
                if (c.bounds.size.x >= 20f && c.bounds.size.z >= 20f && c.bounds.max.y <= 0.5f)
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
