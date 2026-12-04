using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds the Cabin_House hierarchy using the real FurnishedCabin asset
/// (Assets/FurnishedCabin/Prefabs/PFB_Building_Full.prefab) and the real 3D Basement asset
/// (Assets/Deadweight/Models/Basement3D/source/Basement.fbx), dynamically scaled to match
/// the 3rd-person player's height, grounded cleanly to y=0, with full non-convex colliders,
/// 3rd-person doors, real bed SleepBedZone, safe basement floor detection + safety floor,
/// BasementVolume, and the BasementDoor keepsake truth reveal.
/// </summary>
public static class CabinHouseBuilder
{
    public const string CabinMarkerName = "FurnishedCabin_Root";
    public const string BasementMarkerName = "Basement3D_Root";
    public const string VersionMarkerName = "CabinAsset_V8_WestShedCutsceneBasement";

    private const string ResourcesCabinPath = "Deadweight/FurnishedCabin_Full";
    private const string ResourcesBasementPath = "Deadweight/Basement_3D";
    private const string EditorCabinAssetPath = "Assets/FurnishedCabin/Prefabs/PFB_Building_Full.prefab";
    private const string EditorBasementAssetPath = "Assets/Deadweight/Models/Basement3D/source/Basement.fbx";

    public static bool IsUsingRealAssets(GameObject house)
    {
        return house != null
            && house.transform.Find(CabinMarkerName) != null
            && house.transform.Find(BasementMarkerName) != null
            && house.transform.Find(VersionMarkerName) != null
            && house.GetComponentInChildren<BasementVolume>(true) != null;
    }

    public static GameObject BuildOrRebuildHouse(Vector3 origin, bool removeLegacyRootWalls = false)
    {
        DestroyIfExists("Cabin_House");
        DestroyIfExists("Cabin_House_Placeholder");
        DestroyIfExists("Cabin_SleepBed_Placeholder");
        DestroyIfExists("Cabin_BasementDoor_Placeholder");

        // Always remove legacy root walls so they never cut invisibly through the FurnishedCabin
        string[] legacyNames = { "Wall_North", "Wall_South", "Wall_East", "Wall_West" };
        foreach (string n in legacyNames)
        {
            GameObject go = GameObject.Find(n);
            if (go != null && go.transform.parent == null)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        AlignPlayerCapsuleToFeet();
        float playerHeight = MeasurePlayerHeight();

        GameObject house = new GameObject("Cabin_House");
        house.transform.position = origin;
        Transform ht = house.transform;

        GameObject versionMarker = new GameObject(VersionMarkerName);
        versionMarker.transform.SetParent(ht, false);

        // ── 1. Instantiate & Scale FurnishedCabin (PFB_Building_Full) ────────
        Bounds cabinBounds = new Bounds(origin + new Vector3(0f, 2.2f, 0f), new Vector3(14f, 4.4f, 14f));
        GameObject cabinAsset = LoadPrefabAsset(ResourcesCabinPath, EditorCabinAssetPath);
        GameObject cabinInst = null;
        float cabinScale = 1.25f;

        if (cabinAsset != null)
        {
            cabinInst = InstantiateAsset(cabinAsset, ht);
            cabinInst.name = CabinMarkerName;
            cabinInst.transform.localPosition = Vector3.zero;
            cabinInst.transform.localRotation = Quaternion.identity;

            // Compute proper 3rd-person scale from player height vs bed & building height
            cabinScale = ComputeCabinScale(cabinInst, playerHeight);
            cabinInst.transform.localScale = Vector3.one * cabinScale;

            // Ensure non-convex colliders without duplicating existing _COL meshes
            EnsureCabinColliders(cabinInst);
            Physics.SyncTransforms();

            if (TryComputeRendererBounds(cabinInst, out Bounds scaledBounds))
            {
                // Detect the real interior walkable floor Y directly from PFB_Building_Base (never skewed by furniture)
                float detectedFloorY = MeasureCabinInteriorFloorY(cabinInst);
                if (float.IsNaN(detectedFloorY))
                {
                    detectedFloorY = DetectWalkableFloorY(cabinInst, scaledBounds, scaledBounds.min.y);
                }

                // Keep cabin cleanly inland away from Harbor_Seawall (at z = 7.5)
                float targetCenterZ = origin.z;
                float projectedMaxZ = targetCenterZ + scaledBounds.extents.z;
                if (projectedMaxZ > 4.5f)
                {
                    targetCenterZ -= (projectedMaxZ - 4.5f);
                }

                // Seat the interior floor flush just above exterior ground (origin.y + 0.004m) so the invisible
                // exterior Plane collider at y = 0 never sits above the cabin floor and blocks the player's feet.
                Vector3 offset = new Vector3(
                    origin.x - scaledBounds.center.x,
                    (origin.y + 0.004f) - detectedFloorY,
                    targetCenterZ - scaledBounds.center.z);
                cabinInst.transform.position += offset;
                Physics.SyncTransforms();
                TryComputeRendererBounds(cabinInst, out cabinBounds);

                // Disable overhead-only colliders and ankle-high floor/rug/threshold snags
                DisableWalkwaySnagColliders(cabinInst, origin.y, playerHeight);
            }

            WireFurnishedCabinInteractions(cabinInst, cabinBounds);
            AddCabinLighting(ht, cabinBounds);

            Debug.Log($"[Deadweight] FurnishedCabin built at scale {cabinScale:F2}x (playerHeight={playerHeight:F2}m, bounds={cabinBounds.size}).");
        }
        else
        {
            Debug.LogError($"[Deadweight] Could not load FurnishedCabin asset ({ResourcesCabinPath} / {EditorCabinAssetPath}). Run Tools/Deadweight/8. Prepare Furnished Cabin & Basement3D Assets.");
        }

        // ── 2. Instantiate Proportionally Scaled 3D Basement + Connected Brick Annex ──
        GameObject basementAsset = LoadPrefabAsset(ResourcesBasementPath, EditorBasementAssetPath);
        GameObject basementInst = null;
        if (basementAsset != null)
        {
            basementInst = InstantiateAsset(basementAsset, ht);
            basementInst.name = BasementMarkerName;
        }
        else
        {
            Debug.LogError($"[Deadweight] Could not load Basement3D asset ({ResourcesBasementPath} / {EditorBasementAssetPath}). Run Tools/Deadweight/8. Prepare Furnished Cabin & Basement3D Assets.");
        }

        BasementAnnexBuilder.CabinAnchorLayout cabinAnchors =
            BasementAnnexBuilder.MeasureCabinAnchors(cabinInst, cabinBounds, origin.y, cabinScale);

        BasementAnnexBuilder.BasementPlacementResult placement =
            BasementAnnexBuilder.SetupConnectedBasementAndAnnex(ht, basementInst, cabinAnchors, playerHeight);

        Bounds basementBounds = placement.basementWorldBounds;
        float basementFloorY = placement.basementFloorY;

        // ── 3. Anti-Void Safety Shell Beneath Main Underground Basement ──────
        CreateBasementSafetyEnclosure(ht, basementBounds, basementFloorY, placement.interiorMaxX + 1.2f);
        Physics.SyncTransforms();

        // Verified floor spawn point at the foot of the basement stairs (used by safe recovery & Dev Preview)
        GameObject basementSpawn = new GameObject("Basement_SpawnPoint");
        basementSpawn.transform.SetParent(ht, false);
        basementSpawn.transform.position = placement.bottomOfStairsPos;
        basementSpawn.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

        // ── 4. Basement Collision Volume (stairwell vestibule + underground hall) ──
        // Ignores exterior ground Plane whenever the player steps through the cellar door or is underground
        GameObject baseVol = new GameObject("BasementCollisionVolume");
        baseVol.transform.SetParent(ht, false);
        baseVol.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Trigger A: Underground main basement room (strictly below ground so it never affects the cabin above)
        float volMinY = basementFloorY - 2.0f;
        float volMaxY = Mathf.Min(basementBounds.max.y + 0.35f, origin.y - 0.65f);
        float volH = Mathf.Max(2.0f, volMaxY - volMinY);
        BoxCollider undergroundCol = baseVol.AddComponent<BoxCollider>();
        undergroundCol.isTrigger = true;
        undergroundCol.center = new Vector3(basementBounds.center.x, (volMinY + volMaxY) * 0.5f, basementBounds.center.z);
        undergroundCol.size = new Vector3(basementBounds.size.x + 4.0f, volH, basementBounds.size.z + 4.0f);

        // Trigger B: Connected stairwell annex shaft (from just inside the cellar entrance door all the way down)
        float stairVolMinY = basementFloorY - 0.5f;
        float stairVolMaxY = placement.shaftTopY + 0.2f;
        float stairVolMinX = placement.interiorMinX - 0.35f;
        float stairVolMaxX = placement.interiorMaxX + 0.25f;
        float stairVolMinZ = placement.interiorMinZ - 0.25f;
        float stairVolMaxZ = placement.doorPlaneZ + 0.12f;
        BoxCollider stairwellCol = baseVol.AddComponent<BoxCollider>();
        stairwellCol.isTrigger = true;
        stairwellCol.center = new Vector3(
            (stairVolMinX + stairVolMaxX) * 0.5f,
            (stairVolMinY + stairVolMaxY) * 0.5f,
            (stairVolMinZ + stairVolMaxZ) * 0.5f);
        stairwellCol.size = new Vector3(
            stairVolMaxX - stairVolMinX,
            stairVolMaxY - stairVolMinY,
            stairVolMaxZ - stairVolMinZ);

        BasementVolume bv = baseVol.AddComponent<BasementVolume>();
        bv.safeSpawnPoint = basementSpawn.transform;
        bv.minSafeY = basementFloorY - 2.5f;
        bv.alwaysKeepBasementVisible = true;

        // ── 5. Basement Hall Lighting (moody, atmospheric warm tungsten) ─────
        AddBasementLighting(ht, basementBounds, basementFloorY);

        // ── 6. Fallback SleepBedZone if PFB_Bed wasn't found inside cabin ────
        if (house.GetComponentInChildren<SleepBedZone>(true) == null)
        {
            GameObject sleepTrigger = new GameObject("SleepTrigger_Fallback");
            sleepTrigger.transform.SetParent(ht, false);
            sleepTrigger.transform.position = cabinBounds.center + new Vector3(cabinBounds.extents.x * 0.3f, -cabinBounds.extents.y * 0.35f, -cabinBounds.extents.z * 0.2f);
            BoxCollider bc = sleepTrigger.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(3.2f, 2.6f, 3.2f);
            sleepTrigger.AddComponent<SleepBedZone>();
        }

        return house;
    }

    public static void AlignPlayerCapsuleToFeet()
    {
        GameObject player = null;
        BasicBehaviour bb = UnityEngine.Object.FindAnyObjectByType<BasicBehaviour>();
        if (bb != null)
        {
            player = bb.gameObject;
        }
        else
        {
            try { player = GameObject.FindGameObjectWithTag("Player"); } catch { }
        }

        if (player == null) return;

        CapsuleCollider cap = player.GetComponent<CapsuleCollider>();
        if (cap == null) return;

        if (Application.isPlaying)
        {
            if (player.GetComponent<PlayerGroundAlignment>() == null)
            {
                player.AddComponent<PlayerGroundAlignment>();
            }
        }

        // Find the visual character's actual foot height from SkinnedMeshRenderers (ignoring held weapons/rods)
        SkinnedMeshRenderer[] smrs = player.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        if (smrs == null || smrs.Length == 0) return;

        Bounds visualBounds = new Bounds();
        bool hasAny = false;
        foreach (SkinnedMeshRenderer smr in smrs)
        {
            if (smr == null || !smr.enabled) continue;
            if (!hasAny)
            {
                visualBounds = smr.bounds;
                hasAny = true;
            }
            else
            {
                visualBounds.Encapsulate(smr.bounds);
            }
        }

        if (!hasAny || visualBounds.size.y < 0.8f) return;

        float scaleY = Mathf.Abs(player.transform.lossyScale.y);
        if (scaleY < 0.01f) scaleY = 1f;

        // The humanoid Animator always plants the feet on the transform pivot (local y = 0).
        // SkinnedMeshRenderer.bounds are conservative/padded (especially in bind/T-pose before the
        // Animator has evaluated), so using bounds.min.y pushed the capsule ~9cm BELOW the soles and
        // the player hovered above every floor. Anchor the capsule bottom to the pivot instead.
        const float feetLocalY = 0f;
        float visualTopLocalY = (visualBounds.max.y - player.transform.position.y) / scaleY;
        float visualLocalHeight = Mathf.Max(visualTopLocalY - feetLocalY, 0.8f);

        float currentBottomLocalY = cap.center.y - cap.height * 0.5f;
        // If capsule bottom is off from the feet pivot by more than 1cm, snap it cleanly to the feet
        if (Mathf.Abs(currentBottomLocalY - feetLocalY) > 0.01f || cap.height > visualLocalHeight * 1.15f)
        {
            float targetHeight = Mathf.Clamp(visualLocalHeight * 0.96f, 1.2f, 2.4f);
            cap.height = targetHeight;
            cap.center = new Vector3(cap.center.x, feetLocalY + targetHeight * 0.5f, cap.center.z);
            cap.radius = Mathf.Clamp(cap.radius, 0.22f, 0.34f);
#if UNITY_EDITOR
            if (!Application.isPlaying) EditorUtility.SetDirty(cap);
#endif
            Debug.Log($"[Deadweight] Aligned Player CapsuleCollider to visual feet (height={cap.height:F2}, center.y={cap.center.y:F2}, radius={cap.radius:F2}).");
        }

        if (Application.isPlaying)
        {
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null) rb.WakeUp();
        }
    }

    private static float MeasurePlayerHeight()
    {
        float height = 1.85f;
        GameObject player = null;

        BasicBehaviour bb = UnityEngine.Object.FindAnyObjectByType<BasicBehaviour>();
        if (bb != null)
        {
            player = bb.gameObject;
        }
        else
        {
            try { player = GameObject.FindGameObjectWithTag("Player"); } catch { }
        }

        if (player != null)
        {
            float measured = 0f;

            CapsuleCollider cap = player.GetComponent<CapsuleCollider>();
            if (cap != null)
            {
                measured = Mathf.Max(measured, cap.height * Mathf.Abs(player.transform.lossyScale.y));
            }

            if (TryComputeRendererBounds(player, out Bounds pb) && pb.size.y > 0.5f)
            {
                measured = Mathf.Max(measured, pb.size.y);
            }

            if (measured > 0.8f)
            {
                height = Mathf.Clamp(measured, 1.4f, 4.0f);
            }
        }

        return height;
    }

    private static float ComputeCabinScale(GameObject cabinInst, float playerHeight)
    {
        // FurnishedCabin (PFB_Building_Full) is authored near 1:1 metric scale.
        // Target realistic human proportions (~1.25x for a 1.89m player: waist-high tables/counters,
        // ~2.35m doorways, and comfortable 3rd-person camera ceiling clearance).
        float scaleFromBed = 1.25f;
        Transform bed = FindBedTransform(cabinInst.transform);
        if (bed != null && TryComputeRendererBounds(bed.gameObject, out Bounds bedBounds))
        {
            float nativeBedLen = Mathf.Max(bedBounds.size.x, bedBounds.size.z);
            if (nativeBedLen > 0.3f)
            {
                // Realistic bed length ~1.12x player height (~2.1m for a 1.89m player)
                scaleFromBed = (playerHeight * 1.12f) / nativeBedLen;
            }
        }

        float scaleFromHeight = 1.25f;
        if (TryComputeRendererBounds(cabinInst, out Bounds b) && b.size.y > 0.5f)
        {
            // Realistic single-story cabin roof peak ~2.45x player height (~4.6m exterior, ~2.8m interior ceiling)
            scaleFromHeight = (playerHeight * 2.45f) / b.size.y;
        }

        return Mathf.Clamp(Mathf.Min(scaleFromBed, scaleFromHeight), 1.15f, 1.38f);
    }

    private static void EnsureCabinColliders(GameObject cabinRoot)
    {
        // PFB_Building_Full already ships with artist-authored _COL collision meshes (Building_COL, Bed_COL, etc.).
        // Do NOT add duplicate MeshColliders onto the visual Building mesh (which includes low ceiling beams & trim).
        foreach (MeshCollider mc in cabinRoot.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc == null) continue;
            if (!mc.isTrigger && mc.convex)
            {
                mc.convex = false;
            }
        }

        // Check the FULL ancestor path (not just immediate parent) so nested child meshes under
        // chairs, carpets, rugs, coffee tables, lamps, and curtains never block the walkway.
        foreach (Collider c in cabinRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger) continue;
            string path = GetRelativeHierarchyPathLower(c.transform, cabinRoot.transform);

            if (path.Contains("chair") ||
                path.Contains("carpet") ||
                path.Contains("rug") ||
                path.Contains("towel") ||
                path.Contains("basket") ||
                path.Contains("light") ||
                path.Contains("lamp") ||
                path.Contains("curtain") ||
                path.Contains("fan") ||
                path.Contains("pillow") ||
                path.Contains("cushion") ||
                path.Contains("mirror") ||
                path.Contains("plant"))
            {
                c.enabled = false;
                continue;
            }

            // Slightly trim horizontal BoxColliders on sofas & tables so the living-to-dining aisle stays generous
            if (c is BoxCollider box && (path.Contains("sofa") || path.Contains("table")))
            {
                box.size = new Vector3(box.size.x * 0.86f, box.size.y, box.size.z * 0.86f);
            }
        }
    }

    public static void RefreshExistingCabinColliders(GameObject cabinRoot, float floorY)
    {
        if (cabinRoot == null) return;
        EnsureCabinColliders(cabinRoot);
        Physics.SyncTransforms();
        DisableWalkwaySnagColliders(cabinRoot, floorY, MeasurePlayerHeight());
    }

    public static float MeasureCabinInteriorFloorY(GameObject cabinRoot)
    {
        if (cabinRoot == null) return float.NaN;

        Collider shellCollider = null;
        foreach (MeshCollider mc in cabinRoot.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc == null || mc.isTrigger || !mc.enabled) continue;
            string n = mc.gameObject.name.ToLowerInvariant();
            string m = mc.sharedMesh != null ? mc.sharedMesh.name.ToLowerInvariant() : string.Empty;
            if (n.Contains("building_base") || m.Contains("building_col"))
            {
                shellCollider = mc;
                break;
            }
        }

        if (shellCollider != null)
        {
            Bounds sb = shellCollider.bounds;
            var hitYs = new List<float>();
            float startY = sb.min.y + Mathf.Min(sb.size.y * 0.45f, 2.0f);
            float maxDist = sb.size.y + 1.0f;

            for (int ix = -2; ix <= 2; ix++)
            {
                for (int iz = -2; iz <= 2; iz++)
                {
                    Vector3 origin = new Vector3(
                        sb.center.x + ix * sb.extents.x * 0.28f,
                        startY,
                        sb.center.z + iz * sb.extents.z * 0.28f);

                    Ray ray = new Ray(origin, Vector3.down);
                    if (shellCollider.Raycast(ray, out RaycastHit hit, maxDist) && hit.normal.y > 0.7f)
                    {
                        if (hit.point.y <= sb.min.y + sb.size.y * 0.25f)
                        {
                            hitYs.Add(hit.point.y);
                        }
                    }
                }
            }

            if (hitYs.Count > 0)
            {
                hitYs.Sort();
                return hitYs[hitYs.Count / 4];
            }
        }

        if (TryComputeRendererBounds(cabinRoot, out Bounds b))
        {
            return DetectWalkableFloorY(cabinRoot, b, float.NaN);
        }

        return float.NaN;
    }

    private static void DisableWalkwaySnagColliders(GameObject cabinRoot, float floorY, float playerHeight)
    {
        // 1. Disable overhead-only colliders (beams, hanging lights, exhaust hoods) above chest height.
        // 2. Disable ankle-high non-structural colliders (rugs, floor trims, threshold lips <= 0.25m high)
        //    that force a Rigidbody+CapsuleCollider player to jump just to walk across a room.
        float overheadThresholdY = floorY + playerHeight * 0.72f;
        float ankleSnagMaxY = floorY + 0.28f;

        foreach (Collider c in cabinRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            string objName = c.gameObject.name.ToLowerInvariant();
            if (objName.Contains("building_col") || objName.Contains("building_base")) continue; // Keep main architectural shell

            Bounds b = c.bounds;
            if (b.min.y > overheadThresholdY)
            {
                c.enabled = false;
            }
            else if (b.max.y <= ankleSnagMaxY && b.size.y <= 0.28f)
            {
                c.enabled = false;
            }
        }
    }

    private static string GetRelativeHierarchyPathLower(Transform t, Transform root)
    {
        var sb = new System.Text.StringBuilder(64);
        Transform cur = t;
        while (cur != null && cur != root)
        {
            if (sb.Length > 0) sb.Insert(0, '/');
            sb.Insert(0, cur.name);
            cur = cur.parent;
        }
        return sb.ToString().ToLowerInvariant();
    }

    private static void EnsureBasementColliders(GameObject basementRoot)
    {
        foreach (MeshCollider mc in basementRoot.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc == null) continue;
            if (!mc.isTrigger && mc.convex) mc.convex = false;
        }

        foreach (MeshFilter mf in basementRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
        }
    }

    private static float DetectWalkableFloorY(GameObject root, Bounds bounds, float fallbackY)
    {
        var hitYs = new List<float>();
        float startY = bounds.center.y + bounds.extents.y * 0.35f;
        float maxDist = bounds.size.y + 2.0f;

        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                Vector3 sampleOrigin = new Vector3(
                    bounds.center.x + ix * bounds.extents.x * 0.35f,
                    startY,
                    bounds.center.z + iz * bounds.extents.z * 0.35f);

                RaycastHit[] hits = Physics.RaycastAll(sampleOrigin, Vector3.down, maxDist, ~0, QueryTriggerInteraction.Ignore);
                float lowestFloorHit = float.PositiveInfinity;
                foreach (RaycastHit h in hits)
                {
                    if (h.collider == null || !h.collider.transform.IsChildOf(root.transform)) continue;
                    if (h.normal.y < 0.7f) continue;
                    // Floor should be in the lower 45% of the structure
                    if (h.point.y > bounds.min.y + bounds.size.y * 0.45f) continue;

                    if (h.point.y < lowestFloorHit)
                    {
                        lowestFloorHit = h.point.y;
                    }
                }

                if (lowestFloorHit < float.PositiveInfinity)
                {
                    hitYs.Add(lowestFloorHit);
                }
            }
        }

        if (hitYs.Count == 0) return fallbackY;
        hitYs.Sort();
        return hitYs[hitYs.Count / 2]; // Median walkable floor height
    }

    private static void CreateBasementSafetyEnclosure(Transform parent, Bounds b, float floorY, float eastClearX)
    {
        GameObject safety = new GameObject("Basement_SafetyColliders");
        safety.transform.SetParent(parent, false);

        float minX = b.min.x - 1.5f;
        float maxX = Mathf.Max(b.max.x + 1.5f, eastClearX);
        float centerX = (minX + maxX) * 0.5f;
        float padW = (maxX - minX) + 4.0f;
        float padD = b.size.z + 8.0f;

        // Solid invisible safety floor directly flush beneath the basement floor so player can NEVER fall into the void
        CreateInvisibleCollider(safety.transform, "Basement_SafetyFloor",
            new Vector3(centerX, floorY - 0.52f, b.center.z),
            new Vector3(padW, 1.0f, padD));

        // Safety perimeter walls strictly underground (never poking up through the cabin floor at y = 0)
        // and placed outside the entire stairwell footprint so they NEVER block the bottom of the stairs.
        float wallThick = 0.6f;
        float wallMinY = floorY - 0.5f;
        float wallMaxY = Mathf.Min(b.max.y + 0.3f, -1.5f);
        float wallH = Mathf.Max(2.2f, wallMaxY - wallMinY);
        float wallY = wallMinY + wallH * 0.5f;
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_N",
            new Vector3(centerX, wallY, b.min.z - 2.0f),
            new Vector3(padW, wallH, wallThick));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_S",
            new Vector3(centerX, wallY, b.max.z + 2.0f),
            new Vector3(padW, wallH, wallThick));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_W",
            new Vector3(minX - 0.5f, wallY, b.center.z),
            new Vector3(wallThick, wallH, padD));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_E",
            new Vector3(maxX + 0.5f, wallY, b.center.z),
            new Vector3(wallThick, wallH, padD));
    }

    /// <summary>
    /// Ensures any already-built Cabin_House underground basement safety walls stay
    /// strictly below ground level (y <= -1.5m) so they can never poke up through the cabin floor.
    /// Note: BasementCollisionVolume is intentionally NOT clamped so its stairwell vestibule trigger
    /// remains active at y = 0 inside the cellar doorway.
    /// </summary>
    public static void ClampExistingBasementSafetyColliders(GameObject houseRoot, float groundY = 0f)
    {
        if (houseRoot == null) return;

        float maxWallTopY = groundY - 1.5f;
        int fixedCount = 0;

        Transform safetyRoot = houseRoot.transform.Find("Basement_SafetyColliders");
        if (safetyRoot != null)
        {
            foreach (BoxCollider bc in safetyRoot.GetComponentsInChildren<BoxCollider>(true))
            {
                if (bc == null || !bc.gameObject.name.Contains("SafetyWall")) continue;
                Bounds b = bc.bounds;
                if (b.max.y > maxWallTopY)
                {
                    float minY = b.min.y;
                    float newH = Mathf.Max(2.0f, maxWallTopY - minY);
                    float scaleY = Mathf.Abs(bc.transform.lossyScale.y);
                    if (scaleY < 0.001f) scaleY = 1f;

                    Vector3 pos = bc.transform.position;
                    pos.y = minY + newH * 0.5f;
                    bc.transform.position = pos;
                    bc.center = new Vector3(bc.center.x, 0f, bc.center.z);
                    bc.size = new Vector3(bc.size.x, newH / scaleY, bc.size.z);
                    fixedCount++;
                }
            }
        }

        if (fixedCount > 0)
        {
            Physics.SyncTransforms();
            Debug.Log($"[Deadweight] Clamped {fixedCount} underground Basement_SafetyWall collider(s) below y={maxWallTopY:F2}m so they never block the cabin interior.");
        }
    }

    private static void CreateInvisibleCollider(Transform parent, string name, Vector3 worldPos, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = size;
    }

    private static void FindSafeBasementPoints(
        GameObject basementInst,
        Bounds b,
        float floorY,
        out Vector3 spawnPos,
        out Vector3 keepsakePos)
    {
        var openFloorPoints = new List<Vector3>();

        if (basementInst != null)
        {
            float rayStartY = Mathf.Min(b.max.y - 0.35f, floorY + 2.8f);
            for (int ix = -2; ix <= 2; ix++)
            {
                for (int iz = -2; iz <= 2; iz++)
                {
                    Vector3 probe = new Vector3(
                        b.center.x + ix * b.extents.x * 0.28f,
                        rayStartY,
                        b.center.z + iz * b.extents.z * 0.28f);

                    RaycastHit[] hits = Physics.RaycastAll(probe, Vector3.down, 4.5f, ~0, QueryTriggerInteraction.Ignore);
                    foreach (RaycastHit h in hits)
                    {
                        if (h.collider == null || !h.collider.transform.IsChildOf(basementInst.transform)) continue;
                        if (h.normal.y < 0.7f) continue;
                        if (Mathf.Abs(h.point.y - floorY) > 0.45f) continue;

                        Vector3 candidate = new Vector3(h.point.x, h.point.y + 0.1f, h.point.z);
                        // Check that chest/head space above the floor is unobstructed
                        if (!Physics.CheckSphere(candidate + Vector3.up * 1.1f, 0.48f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            openFloorPoints.Add(candidate);
                        }
                        break;
                    }
                }
            }
        }

        if (openFloorPoints.Count >= 2)
        {
            // Pick spawn closest to center-right and keepsake farthest from spawn
            spawnPos = openFloorPoints[0];
            float bestSpawnScore = float.PositiveInfinity;
            foreach (Vector3 p in openFloorPoints)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(b.center.x, b.center.z));
                if (d < bestSpawnScore)
                {
                    bestSpawnScore = d;
                    spawnPos = p;
                }
            }

            keepsakePos = openFloorPoints[openFloorPoints.Count - 1];
            float maxDist = -1f;
            foreach (Vector3 p in openFloorPoints)
            {
                float d = Vector3.Distance(spawnPos, p);
                if (d > maxDist)
                {
                    maxDist = d;
                    keepsakePos = p;
                }
            }
        }
        else if (openFloorPoints.Count == 1)
        {
            spawnPos = openFloorPoints[0];
            keepsakePos = spawnPos + new Vector3(-2.2f, 0f, 0f);
        }
        else
        {
            spawnPos = new Vector3(b.center.x + b.extents.x * 0.25f, floorY + 0.15f, b.center.z);
            keepsakePos = new Vector3(b.center.x - b.extents.x * 0.35f, floorY + 0.05f, b.center.z);
        }
    }

    private static void WireFurnishedCabinInteractions(GameObject cabinRoot, Bounds cabinBounds)
    {
        MoveObjectController[] controllers = cabinRoot.GetComponentsInChildren<MoveObjectController>(true);
        foreach (MoveObjectController moc in controllers)
        {
            if (moc == null) continue;
            moc.enabled = false;

            string objName = moc.gameObject.name;
            bool isDoor = objName.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isDoor) continue;

            EnsureDoorTrigger(moc.gameObject, objName);
        }

        foreach (Animator anim in cabinRoot.GetComponentsInChildren<Animator>(true))
        {
            if (anim == null) continue;
            string n = anim.gameObject.name;
            if (n.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 &&
                anim.GetComponentInChildren<FurnishedCabinDoor>(true) == null)
            {
                EnsureDoorTrigger(anim.gameObject, n);
            }
        }

        Transform bedTransform = FindBedTransform(cabinRoot.transform);
        if (bedTransform != null)
        {
            Bounds bedBounds;
            Vector3 bedCenter = TryComputeRendererBounds(bedTransform.gameObject, out bedBounds)
                ? bedBounds.center
                : bedTransform.position + Vector3.up * 0.6f;

            GameObject sleepTrigger = new GameObject("SleepTrigger");
            sleepTrigger.transform.SetParent(bedTransform, false);
            sleepTrigger.transform.position = bedCenter + Vector3.up * 0.7f;

            BoxCollider bc = sleepTrigger.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(
                Mathf.Max(3.2f, bedBounds.size.x + 1.2f),
                2.8f,
                Mathf.Max(3.2f, bedBounds.size.z + 1.2f));
            sleepTrigger.AddComponent<SleepBedZone>();
        }
    }

    private static void EnsureDoorTrigger(GameObject doorObj, string rawName)
    {
        if (doorObj.GetComponentInChildren<FurnishedCabinDoor>(true) != null) return;

        GameObject trigObj = new GameObject("DoorInteractTrigger");
        trigObj.transform.SetParent(doorObj.transform, false);

        if (TryComputeRendererBounds(doorObj, out Bounds b))
        {
            trigObj.transform.position = b.center;
        }
        else
        {
            trigObj.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        }

        BoxCollider trig = trigObj.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.size = new Vector3(2.8f, 2.8f, 2.8f);

        FurnishedCabinDoor door = trigObj.AddComponent<FurnishedCabinDoor>();
        door.doorAnimator = doorObj.GetComponent<Animator>() ?? doorObj.GetComponentInChildren<Animator>(true);
        door.doorLabel = rawName.IndexOf("Double", StringComparison.OrdinalIgnoreCase) >= 0
            ? "Cabin Front Door"
            : "Cabin Door";
    }

    private static Transform FindBedTransform(Transform root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.IndexOf("PFB_Bed", StringComparison.OrdinalIgnoreCase) >= 0 &&
                n.IndexOf("Bedside", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Sofa", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return t;
            }
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 &&
                n.IndexOf("Bedside", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Bedroom", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("Sofa", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return t;
            }
        }

        return null;
    }

    private static void AddCabinLighting(Transform parent, Bounds b)
    {
        float ceilingLightY = b.min.y + Mathf.Min(b.size.y * 0.68f, 3.3f);

        CreatePointLight(parent, "CabinLight_Main",
            new Vector3(b.center.x - b.extents.x * 0.25f, ceilingLightY, b.center.z),
            new Color(1f, 0.82f, 0.58f), 1.8f, 14f);

        CreatePointLight(parent, "CabinLight_Bedroom",
            new Vector3(b.center.x + b.extents.x * 0.30f, ceilingLightY, b.center.z - b.extents.z * 0.2f),
            new Color(1f, 0.80f, 0.55f), 1.4f, 11f);

        CreatePointLight(parent, "CabinLight_Porch",
            new Vector3(b.center.x, b.min.y + 3.0f, b.max.z + 1.2f),
            new Color(1f, 0.76f, 0.44f), 1.6f, 11f);
    }

    private static void AddBasementLighting(Transform parent, Bounds b, float floorY)
    {
        float bulbY = Mathf.Min(floorY + 2.48f, b.max.y - 0.28f);
        float spanX = b.extents.x * 0.58f;

        // Three moody warm hanging bulbs spaced along the textured concrete basement hall
        CreatePointLight(parent, "BasementBulb_StairEntry",
            new Vector3(b.center.x + spanX, bulbY, b.center.z),
            new Color(0.95f, 0.78f, 0.50f), 1.35f, 10.0f);

        CreatePointLight(parent, "BasementBulb_Center",
            new Vector3(b.center.x, bulbY, b.center.z),
            new Color(0.90f, 0.76f, 0.54f), 1.25f, 10.5f);

        CreatePointLight(parent, "BasementBulb_FarEnd",
            new Vector3(b.center.x - spanX, bulbY, b.center.z),
            new Color(0.84f, 0.68f, 0.46f), 1.10f, 9.5f);
    }

    private static void CreatePointLight(Transform parent, string name, Vector3 worldPos, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
    }

    private static bool TryComputeRendererBounds(GameObject root, out Bounds combined)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        combined = new Bounds();
        bool hasAny = false;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!hasAny)
            {
                combined = r.bounds;
                hasAny = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }
        return hasAny;
    }

    private static GameObject LoadPrefabAsset(string resourcesPath, string editorAssetPath)
    {
        GameObject res = Resources.Load<GameObject>(resourcesPath);
        if (res != null) return res;

#if UNITY_EDITOR
        return AssetDatabase.LoadAssetAtPath<GameObject>(editorAssetPath);
#else
        return null;
#endif
    }

    private static GameObject InstantiateAsset(GameObject asset, Transform parent)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            GameObject prefabInst = PrefabUtility.InstantiatePrefab(asset, parent) as GameObject;
            if (prefabInst != null) return prefabInst;
        }
#endif
        return UnityEngine.Object.Instantiate(asset, parent);
    }

    private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = scale;
        Renderer r = box.GetComponent<Renderer>();
        if (r != null)
        {
            Shader shader = Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(shader) { color = color };
            r.sharedMaterial = mat;
        }
        return box;
    }

    private static void DestroyIfExists(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null)
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
