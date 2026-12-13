using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Audits and fixes player grounding at runtime after the Animator has evaluated:
/// 1. Ensures Cabin_House's interior floor is seated flush with (never sunk below) the invisible exterior Plane collider.
/// 2. Detects and disables any stray low/snag colliders inside the cabin blocking the player above the floor.
/// 3. Aligns the player's CapsuleCollider bottom to the true animated shoe soles (measured via humanoid foot/toe bones
///    and cross-checked with SkinnedMeshRenderer.BakeMesh), then wakes and settles the Rigidbody onto the floor.
/// </summary>
[DefaultExecutionOrder(20)]
public class PlayerGroundAlignment : MonoBehaviour
{
    private const int SettleDelayFrames = 3;
    private const float ToeToSoleOffset = 0.004f;
    private const float AnkleToSoleOffset = 0.086f;

    private CapsuleCollider capsule;
    private Rigidbody rb;
    private Animator animator;
    private int frameCounter;
    private bool alignedOnce;
    private bool recheckedAfterGameplayStart;

    // Single-chain Mixamo finger stabilizer (prevents bendy/twisted fingers on 33-bone Fisherman rig)
    private Transform[] leftFingerChain;
    private Transform[] rightFingerChain;
    private bool fingerChainCached;
    private HotbarManager cachedHotbar;

    void Awake()
    {
        capsule = GetComponent<CapsuleCollider>();
        rb = GetComponent<Rigidbody>();
        animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();

        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr != null)
            {
                smr.enabled = true;
                smr.updateWhenOffscreen = true;
            }
        }
    }

    void LateUpdate()
    {
        StabilizeSingleChainFingers();

        frameCounter++;
        if (frameCounter < SettleDelayFrames) return;

        if (!alignedOnce)
        {
            alignedOnce = true;
            PerformGroundAuditAndFix("Startup");
            return;
        }

        // Re-verify once when leaving the Lobby into active gameplay, after any bed wake-up animation completes
        bool inBed = InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive;
        if (!recheckedAfterGameplayStart && !inBed && GameFlowManager.Instance != null && GameFlowManager.Instance.IsGameplayActive)
        {
            recheckedAfterGameplayStart = true;
            PerformGroundAuditAndFix("GameplayStart");
        }
    }

    private void StabilizeSingleChainFingers()
    {
        if (!fingerChainCached)
        {
            fingerChainCached = true;
            leftFingerChain = new Transform[]
            {
                FindChildRecursive(transform, "mixamorig:LeftHandIndex1"),
                FindChildRecursive(transform, "mixamorig:LeftHandIndex2"),
                FindChildRecursive(transform, "mixamorig:LeftHandIndex3"),
                FindChildRecursive(transform, "mixamorig:LeftHandIndex4"),
            };
            rightFingerChain = new Transform[]
            {
                FindChildRecursive(transform, "mixamorig:RightHandIndex1"),
                FindChildRecursive(transform, "mixamorig:RightHandIndex2"),
                FindChildRecursive(transform, "mixamorig:RightHandIndex3"),
                FindChildRecursive(transform, "mixamorig:RightHandIndex4"),
            };
        }

        if (cachedHotbar == null) cachedHotbar = FindAnyObjectByType<HotbarManager>();
        bool holdingRod = cachedHotbar != null && cachedHotbar.HasItemTypeEquipped(ItemType.FishingRod) && !cachedHotbar.IsPlayerSprinting;
        bool holdingRifle = cachedHotbar != null && cachedHotbar.HasItemTypeEquipped(ItemType.Rifle);
        bool carryingCooler = cachedHotbar != null && cachedHotbar.IsCarryingCooler;

        // Wrap fingers snugly around the fishing rod shaft when holding a rod, crisp pistol/foregrip curl for rifle,
        // moderate grip for cooler, and relaxed slight curve when empty-handed.
        if (holdingRod)
        {
            ApplyRodGripFingerPose(leftFingerChain);
            ApplyRodGripFingerPose(rightFingerChain);
        }
        else if (holdingRifle)
        {
            ApplyCustomFingerPose(leftFingerChain, 20f, 30f, 26f, 14f);
            ApplyCustomFingerPose(rightFingerChain, 26f, 38f, 34f, 16f);
        }
        else
        {
            float curlDeg = carryingCooler ? 22f : 4f;
            ApplyCleanFingerChainPose(leftFingerChain, curlDeg);
            ApplyCleanFingerChainPose(rightFingerChain, curlDeg);
        }
    }

    private static void ApplyRodGripFingerPose(Transform[] chain)
    {
        ApplyCustomFingerPose(chain, 30f, 44f, 38f, 18f);
    }

    private static void ApplyCustomFingerPose(Transform[] chain, float j0, float j1, float j2, float j3)
    {
        if (chain == null) return;
        float[] jointAngles = { j0, j1, j2, j3 };
        for (int i = 0; i < chain.Length; i++)
        {
            Transform bone = chain[i];
            if (bone == null) continue;
            float angle = i < jointAngles.Length ? jointAngles[i] : j2;
            bone.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }
    }

    private static void ApplyCleanFingerChainPose(Transform[] chain, float curlPerJointDeg)
    {
        if (chain == null) return;
        for (int i = 0; i < chain.Length; i++)
        {
            Transform bone = chain[i];
            if (bone == null) continue;
            float angle = i == 0 ? curlPerJointDeg * 0.7f : curlPerJointDeg;
            bone.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform c = root.GetChild(i);
            if (c.name == targetName) return c;
            Transform found = FindChildRecursive(c, targetName);
            if (found != null) return found;
        }
        return null;
    }

    public void PerformGroundAuditAndFix(string phase)
    {
        if (capsule == null) capsule = GetComponent<CapsuleCollider>();
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
        if (capsule == null) return;

        // 1. Ensure root Plane is non-convex (convex flat Plane inflates to y=+0.50m!) and Cabin_House floor is flush above it
        float planeY = FindAndSanitizeExteriorPlaneY(out Collider planeCollider);
        float cabinFloorY = EnsureCabinFloorAbovePlane(planeY);

        // 2. Measure the player's true live animated shoe sole Y in world space
        bool hasSole = TryMeasureLiveSoleWorldY(out float soleWorldY, out float headWorldY, out string soleSource);
        float scaleY = Mathf.Abs(transform.lossyScale.y);
        if (scaleY < 0.01f) scaleY = 1f;

        float capBottomBefore = capsule.bounds.min.y;
        float soleLocalY = hasSole ? Mathf.Clamp((soleWorldY - transform.position.y) / scaleY, -0.45f, 0.55f) : 0f;

        // Align CapsuleCollider bottom to the true animated sole height
        float currentBottomLocalY = capsule.center.y - capsule.height * 0.5f;
        float desiredHeight = hasSole && headWorldY > soleWorldY + 0.8f
            ? Mathf.Clamp((headWorldY - soleWorldY) / scaleY * 0.96f, 1.35f, 2.25f)
            : Mathf.Clamp(capsule.height, 1.35f, 2.25f);

        if (Mathf.Abs(currentBottomLocalY - soleLocalY) > 0.005f || Mathf.Abs(capsule.height - desiredHeight) > 0.08f || capsule.radius > 0.245f)
        {
            capsule.height = desiredHeight;
            capsule.center = new Vector3(capsule.center.x, soleLocalY + desiredHeight * 0.5f, capsule.center.z);
            capsule.radius = Mathf.Clamp(capsule.radius, 0.22f, 0.24f);
            Physics.SyncTransforms();
        }

        // 3. Inspect everything directly beneath the player to find what collider is supporting/blocking them
        bool hitSupport = FindGroundSupportBelowPlayer(
            out Collider supportCol,
            out float supportY,
            out string allHitsSummary);

        // If the highest hit directly under the player is a non-structural low snag inside Cabin_House
        // (e.g. a carpet/rug/trim or invisible collider floating above the true cabin floor), disable it and re-probe
        if (hitSupport && !float.IsNaN(cabinFloorY) && IsCabinFloorBlocker(supportCol, supportY, cabinFloorY, planeCollider))
        {
            Debug.LogWarning($"[Deadweight] Disabled cabin floor blocker '{GetHierarchyPath(supportCol.transform)}' at y={supportY:F3} (cabinFloorY={cabinFloorY:F3}).");
            supportCol.enabled = false;
            Physics.SyncTransforms();
            hitSupport = FindGroundSupportBelowPlayer(out supportCol, out supportY, out allHitsSummary);
        }

        // If the invisible exterior Plane is STILL higher than the cabin floor while the player is inside Cabin_House,
        // ignore Plane only while inside? Better: raise the cabin floor flush with Plane above, which already ran in step 1.
        // Now settle the player gently onto the support surface if hovering slightly above it (not jumping / not in boat)
        if (hitSupport && rb != null && !rb.isKinematic && rb.useGravity)
        {
            float capBottomAfter = capsule.bounds.min.y;
            float gap = capBottomAfter - supportY;
            if (gap > 0.005f && gap < 0.75f)
            {
                Vector3 settledPos = transform.position;
                settledPos.y -= gap;
                rb.position = settledPos;
                transform.position = settledPos;
#if UNITY_6000_0_OR_NEWER
                Vector3 vel = rb.linearVelocity;
                if (vel.y > 0f) vel.y = 0f;
                rb.linearVelocity = vel;
#else
                Vector3 vel = rb.velocity;
                if (vel.y > 0f) vel.y = 0f;
                rb.velocity = vel;
#endif
                Physics.SyncTransforms();
            }
            rb.WakeUp();
        }

        Debug.Log(
            $"[Deadweight] GroundAudit({phase}): playerY={transform.position.y:F3}, " +
            $"capBottom={capBottomBefore:F3}->{capsule.bounds.min.y:F3} (centerY={capsule.center.y:F3}, h={capsule.height:F3}), " +
            $"soleLocalY={soleLocalY:F3} ({soleSource}), " +
            $"support={(supportCol != null ? GetHierarchyPath(supportCol.transform) : "none")}@{supportY:F3}, " +
            $"cabinFloorY={(float.IsNaN(cabinFloorY) ? "n/a" : cabinFloorY.ToString("F3"))}, " +
            $"planeY={(float.IsNaN(planeY) ? "n/a" : planeY.ToString("F3"))}, hits=[{allHitsSummary}]");
    }

    private float FindAndSanitizeExteriorPlaneY(out Collider planeCol)
    {
        planeCol = null;
        GameObject plane = LowPolyEnvironmentBuilder.FindRootPlane();
        if (plane != null)
        {
            MeshCollider mc = plane.GetComponent<MeshCollider>();
            if (mc != null && mc.convex)
            {
                mc.convex = false;
                Physics.SyncTransforms();
                Debug.Log("[Deadweight] Disabled Convex on root Plane MeshCollider (removed +0.50m invisible floor blocker).");
            }

            Collider c = plane.GetComponent<Collider>();
            if (c != null && c.enabled && !c.isTrigger)
            {
                planeCol = c;
                return c.bounds.max.y;
            }
        }

        GameObject fallback = GameObject.Find("Harbor_GroundCollider");
        if (fallback != null)
        {
            Collider c = fallback.GetComponent<Collider>();
            if (c != null && c.enabled && !c.isTrigger)
            {
                planeCol = c;
                return c.bounds.max.y;
            }
        }

        return float.NaN;
    }

    private float EnsureCabinFloorAbovePlane(float planeY)
    {
        GameObject house = GameObject.Find("Cabin_House");
        if (house == null) return float.NaN;

        // Keep underground Basement_SafetyWall colliders strictly below y = -1.5m so they never block the cabin floor
        CabinHouseBuilder.ClampExistingBasementSafetyColliders(house, float.IsNaN(planeY) ? 0f : planeY);

        Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName);
        if (cabinRoot == null) return float.NaN;

        CabinHouseBuilder.RefreshExistingCabinColliders(cabinRoot.gameObject, float.IsNaN(planeY) ? 0f : planeY);

        float floorY = CabinHouseBuilder.MeasureCabinInteriorFloorY(cabinRoot.gameObject);
        if (float.IsNaN(floorY)) return float.NaN;

        float targetY = float.IsNaN(planeY) ? 0.004f : planeY + 0.004f;
        // Seat FurnishedCabin_Root so the cabin floor is cleanly flush above exterior ground.
        if (floorY < targetY - 0.004f || floorY > targetY + 0.08f)
        {
            float shiftY = targetY - floorY;
            cabinRoot.position += new Vector3(0f, shiftY, 0f);
            Physics.SyncTransforms();
            Debug.Log($"[Deadweight] Adjusted FurnishedCabin_Root Y by {shiftY:+0.000;-0.000}m so interior floor ({floorY:F3} -> {targetY:F3}) sits flush above Plane ({planeY:F3}).");
            floorY = targetY;
        }

        return floorY;
    }

    private bool TryMeasureLiveSoleWorldY(out float soleWorldY, out float headWorldY, out string source)
    {
        soleWorldY = transform.position.y;
        headWorldY = transform.position.y + 1.75f;
        source = "pivot";

        bool hasBoneSole = false;
        float boneSoleY = float.PositiveInfinity;
        float boneHeadY = float.NegativeInfinity;

        if (animator != null && animator.isHuman)
        {
            Transform lToe = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            Transform rToe = animator.GetBoneTransform(HumanBodyBones.RightToes);
            Transform lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);

            if (lToe != null)
            {
                boneSoleY = Mathf.Min(boneSoleY, lToe.position.y - ToeToSoleOffset);
                hasBoneSole = true;
            }
            if (rToe != null)
            {
                boneSoleY = Mathf.Min(boneSoleY, rToe.position.y - ToeToSoleOffset);
                hasBoneSole = true;
            }
            if (!hasBoneSole)
            {
                if (lFoot != null)
                {
                    boneSoleY = Mathf.Min(boneSoleY, lFoot.position.y - AnkleToSoleOffset);
                    hasBoneSole = true;
                }
                if (rFoot != null)
                {
                    boneSoleY = Mathf.Min(boneSoleY, rFoot.position.y - AnkleToSoleOffset);
                    hasBoneSole = true;
                }
            }
            if (head != null)
            {
                boneHeadY = head.position.y + 0.22f;
            }
        }

        // Cross-check with exact skinned mesh vertices via BakeMesh(tempMesh, true)
        bool hasBaked = false;
        float bakedMinY = float.PositiveInfinity;
        float bakedMaxY = float.NegativeInfinity;

        SkinnedMeshRenderer[] smrs = GetComponentsInChildren<SkinnedMeshRenderer>(false);
        if (smrs != null && smrs.Length > 0)
        {
            Mesh tempMesh = new Mesh();
            var verts = new List<Vector3>(256);
            try
            {
                foreach (SkinnedMeshRenderer smr in smrs)
                {
                    if (smr == null || !smr.enabled) continue;
                    string path = GetHierarchyPath(smr.transform).ToLowerInvariant();
                    if (path.Contains("weaponsocket") || path.Contains("rod") || path.Contains("rifle") || path.Contains("weapon"))
                    {
                        continue;
                    }

                    tempMesh.Clear();
                    smr.BakeMesh(tempMesh, true);
                    verts.Clear();
                    tempMesh.GetVertices(verts);
                    if (verts.Count == 0) continue;

                    Vector3 smrPos = smr.transform.position;
                    Quaternion smrRot = smr.transform.rotation;
                    for (int i = 0; i < verts.Count; i++)
                    {
                        float wy = (smrPos + smrRot * verts[i]).y;
                        if (wy < bakedMinY) bakedMinY = wy;
                        if (wy > bakedMaxY) bakedMaxY = wy;
                        hasBaked = true;
                    }
                }
            }
            finally
            {
                Destroy(tempMesh);
            }
        }

        if (hasBaked && hasBoneSole)
        {
            // Prefer BakeMesh when it agrees with the humanoid toe/foot bones (exact sole vertices);
            // otherwise trust the world-space humanoid bones (immune to FBX 100x mesh-node scaling quirks).
            if (Mathf.Abs(bakedMinY - boneSoleY) <= 0.12f)
            {
                soleWorldY = bakedMinY;
                headWorldY = Mathf.Max(bakedMaxY, boneHeadY);
                source = $"baked(bone={boneSoleY:F3})";
            }
            else
            {
                soleWorldY = boneSoleY;
                headWorldY = boneHeadY > boneSoleY + 0.8f ? boneHeadY : transform.position.y + 1.75f;
                source = $"bone(baked={bakedMinY:F3})";
            }
            return true;
        }

        if (hasBoneSole)
        {
            soleWorldY = boneSoleY;
            headWorldY = boneHeadY > boneSoleY + 0.8f ? boneHeadY : transform.position.y + 1.75f;
            source = "bone";
            return true;
        }

        if (hasBaked && bakedMaxY - bakedMinY > 0.8f)
        {
            soleWorldY = bakedMinY;
            headWorldY = bakedMaxY;
            source = "baked";
            return true;
        }

        return false;
    }

    private bool FindGroundSupportBelowPlayer(out Collider bestCol, out float bestY, out string summary)
    {
        bestCol = null;
        bestY = float.NegativeInfinity;

        Vector3 centerXZ = new Vector3(capsule.bounds.center.x, capsule.bounds.min.y + 1.0f, capsule.bounds.center.z);
        float radius = Mathf.Max(0.12f, capsule.radius * 0.85f);
        RaycastHit[] hits = Physics.SphereCastAll(centerXZ, radius, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore);

        var valid = new List<RaycastHit>(hits.Length);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c.transform.IsChildOf(transform)) continue;
            if (hits[i].normal.y < 0.4f) continue;
            // Ignore ceiling / overhead surfaces above chest height
            if (hits[i].point.y > capsule.bounds.min.y + 0.65f) continue;
            valid.Add(hits[i]);
        }

        valid.Sort((a, b) => b.point.y.CompareTo(a.point.y));

        var sb = new System.Text.StringBuilder(128);
        for (int i = 0; i < valid.Count && i < 4; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(valid[i].collider.name).Append('@').Append(valid[i].point.y.ToString("F3"));
        }
        summary = sb.ToString();

        if (valid.Count > 0)
        {
            bestCol = valid[0].collider;
            bestY = valid[0].point.y;
            return true;
        }

        return false;
    }

    private static bool IsCabinFloorBlocker(Collider col, float hitY, float cabinFloorY, Collider exteriorPlane)
    {
        if (col == null || col == exteriorPlane) return false;
        if (hitY <= cabinFloorY + 0.03f) return false;

        string path = GetHierarchyPath(col.transform).ToLowerInvariant();
        if (!path.Contains("furnishedcabin_root") && !path.Contains("cabin_house")) return false;
        if (path.Contains("building_base") || path.Contains("building_col") || path.Contains("bed") ||
            path.Contains("sofa") || path.Contains("table") || path.Contains("bench") ||
            path.Contains("fridge") || path.Contains("stove") || path.Contains("closet") ||
            path.Contains("chest") || path.Contains("tvstand") || path.Contains("pantry"))
        {
            return false;
        }

        // Low floor-covering snag (rug, carpet, threshold, invisible mat) sitting above the real cabin floor
        return col.bounds.max.y <= cabinFloorY + 0.35f;
    }

    private static string GetHierarchyPath(Transform t)
    {
        if (t == null) return string.Empty;
        var sb = new System.Text.StringBuilder(64);
        Transform cur = t;
        int depth = 0;
        while (cur != null && depth < 6)
        {
            if (sb.Length > 0) sb.Insert(0, '/');
            sb.Insert(0, cur.name);
            cur = cur.parent;
            depth++;
        }
        return sb.ToString();
    }
}
