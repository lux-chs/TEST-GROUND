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
    [Tooltip("Keep Basement3D always visible even when the shed door is closed (disabled by default to prevent see-through ground/walls).")]
    public bool alwaysKeepBasementVisible = false;

    private readonly List<Collider> ignoredGrounds = new List<Collider>();
    private Collider playerCollider;
    private Transform trackedPlayer;
    private BasementDoor cachedDoor;
    private int insideCount;
    private bool groundCollisionIgnored;
    private bool forceIgnoreActive;
    private Transform basementVisualRoot;
    private Transform stairCollidersRoot;
    private bool basementVisualsVisible = true;

    private bool IsDoorOpenOrCutsceneActive()
    {
        if (forceIgnoreActive) return true;
        if (cachedDoor == null) cachedDoor = FindAnyObjectByType<BasementDoor>();
        return cachedDoor == null || cachedDoor.IsOpen || cachedDoor.IsCutscenePlaying;
    }

    void Start()
    {
        CacheBasementVisualRoot();
        UpdateBasementVisibility(force: true);
    }

    private void CacheBasementVisualRoot()
    {
        if (basementVisualRoot == null)
        {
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

        if (stairCollidersRoot == null)
        {
            Transform houseRoot = transform.root;
            Transform shed = houseRoot != null ? houseRoot.Find(BasementAnnexBuilder.AnnexRootName) : null;
            if (shed != null)
            {
                stairCollidersRoot = shed.Find("Basement_StairColliders");
            }
            if (stairCollidersRoot == null)
            {
                GameObject found = GameObject.Find("Basement_StairColliders");
                if (found != null) stairCollidersRoot = found.transform;
            }
        }
    }

    public void RefreshVisibilityForDoorState()
    {
        if (cachedDoor == null) cachedDoor = FindAnyObjectByType<BasementDoor>();
        if (cachedDoor != null && !cachedDoor.IsOpen && !cachedDoor.IsCutscenePlaying)
        {
            forceIgnoreActive = false;
        }
        UpdateBasementVisibility(force: true);
    }

    private void UpdateBasementVisibility(bool force = false, bool forceVisible = false)
    {
        CacheBasementVisualRoot();
        if (basementVisualRoot == null) return;

        // Keep underground Basement3D hidden while the locked cellar shed door is closed
        // so underground stairs/walls never show through the exterior ground or shed wall.
        bool shouldBeVisible = forceVisible || IsDoorOpenOrCutsceneActive();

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
        // Keep underground basement & stairwell colliders/triggers disabled while the shed door is closed
        // so high-friction landing slabs or protruding stair-assist triggers can never snag the player outside!
        foreach (Collider c in basementVisualRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c != null) c.enabled = shouldBeVisible;
        }
        if (stairCollidersRoot != null)
        {
            foreach (Collider c in stairCollidersRoot.GetComponentsInChildren<Collider>(true))
            {
                if (c != null) c.enabled = shouldBeVisible;
            }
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
        forceIgnoreActive = true;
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

    public void ClearGroundIgnoreForPlayer()
    {
        forceIgnoreActive = false;
        insideCount = 0;
        if (playerCollider != null)
        {
            SetGroundCollisionIgnored(false);
        }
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

        // Only disable exterior ground collision when the basement door is actually open/in-cutscene
        // so walking near the locked shed door can NEVER drop the player beneath the terrain!
        bool doorAllowsEntry = IsDoorOpenOrCutsceneActive();
        bool underground = doorAllowsEntry && trackedPlayer != null && trackedPlayer.position.y < -0.18f;
        bool shouldIgnore = doorAllowsEntry && (insideCount > 0 || underground);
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
        if (other == null || other.isTrigger) return;
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null) return;

        trackedPlayer = player.transform;
        if (playerCollider == null)
        {
            playerCollider = player.GetComponent<Collider>();
        }

        insideCount++;
        if (IsDoorOpenOrCutsceneActive() && playerCollider != null && !groundCollisionIgnored)
        {
            SetGroundCollisionIgnored(true);
        }
        UpdateBasementVisibility();
    }

    void OnTriggerExit(Collider other)
    {
        if (other == null || other.isTrigger) return;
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
