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
    public const string VersionMarkerName = "CabinAsset_V4_ClearWalkway";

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

        if (cabinAsset != null)
        {
            GameObject cabinInst = InstantiateAsset(cabinAsset, ht);
            cabinInst.name = CabinMarkerName;
            cabinInst.transform.localPosition = Vector3.zero;
            cabinInst.transform.localRotation = Quaternion.identity;

            // Compute proper 3rd-person scale from player height vs bed & building height
            float cabinScale = ComputeCabinScale(cabinInst, playerHeight);
            cabinInst.transform.localScale = Vector3.one * cabinScale;

            // Ensure non-convex colliders without duplicating existing _COL meshes
            EnsureCabinColliders(cabinInst);
            Physics.SyncTransforms();

            if (TryComputeRendererBounds(cabinInst, out Bounds scaledBounds))
            {
                // Detect the real interior walkable floor Y (instead of raw min.y which can include foundations)
                float detectedFloorY = DetectWalkableFloorY(cabinInst, scaledBounds, scaledBounds.min.y);

                // Keep cabin cleanly inland away from Harbor_Seawall (at z = 7.5)
                float targetCenterZ = origin.z;
                float projectedMaxZ = targetCenterZ + scaledBounds.extents.z;
                if (projectedMaxZ > 4.5f)
                {
                    targetCenterZ -= (projectedMaxZ - 4.5f);
                }

                // Seat the interior floor right near ground level (origin.y + 0.02m) so the player touches the floor cleanly
                Vector3 offset = new Vector3(
                    origin.x - scaledBounds.center.x,
                    (origin.y + 0.02f) - detectedFloorY,
                    targetCenterZ - scaledBounds.center.z);
                cabinInst.transform.position += offset;
                Physics.SyncTransforms();
                TryComputeRendererBounds(cabinInst, out cabinBounds);

                // Disable any overhead-only colliders (hanging lights, fans, beams) that could block walking between rooms
                DisableOverheadColliders(cabinInst, origin.y + 0.02f, playerHeight);
            }

            WireFurnishedCabinInteractions(cabinInst, cabinBounds);
            AddCabinLighting(ht, cabinBounds);

            Debug.Log($"[Deadweight] FurnishedCabin built at scale {cabinScale:F2}x (playerHeight={playerHeight:F2}m, bounds={cabinBounds.size}).");
        }
        else
        {
            Debug.LogError($"[Deadweight] Could not load FurnishedCabin asset ({ResourcesCabinPath} / {EditorCabinAssetPath}). Run Tools/Deadweight/8. Prepare Furnished Cabin & Basement3D Assets.");
        }

        // ── 2. Instantiate & Scale 3D Basement (Basement.fbx) Underground ────
        Bounds basementBounds = new Bounds(origin + new Vector3(0f, -5.0f, 0f), new Vector3(12f, 4.5f, 12f));
        GameObject basementAsset = LoadPrefabAsset(ResourcesBasementPath, EditorBasementAssetPath);
        GameObject basementInst = null;

        if (basementAsset != null)
        {
            basementInst = InstantiateAsset(basementAsset, ht);
            basementInst.name = BasementMarkerName;
            basementInst.transform.localPosition = Vector3.zero;
            basementInst.transform.localRotation = Quaternion.identity;

            // Scale basement comfortably for 3rd-person player (ceiling ~2.4x playerHeight, min 4.4m)
            if (TryComputeRendererBounds(basementInst, out Bounds rawBaseBounds) && rawBaseBounds.size.y > 0.001f)
            {
                float targetHeight = Mathf.Max(4.4f, playerHeight * 2.4f);
                float scaleFromHeight = targetHeight / rawBaseBounds.size.y;
                float rawHoriz = Mathf.Max(rawBaseBounds.size.x, rawBaseBounds.size.z);
                float scaleFromWidth = rawHoriz > 0.001f ? (9.5f / rawHoriz) : scaleFromHeight;
                float baseScale = Mathf.Max(scaleFromHeight, scaleFromWidth);
                basementInst.transform.localScale *= baseScale;
            }

            // Position basement centered under cabin, ceiling safely below ground (origin.y - 2.5m)
            if (TryComputeRendererBounds(basementInst, out Bounds scaledBaseBounds))
            {
                float targetMaxY = origin.y - 2.5f;
                Vector3 offset = new Vector3(
                    cabinBounds.center.x - scaledBaseBounds.center.x,
                    targetMaxY - scaledBaseBounds.max.y,
                    cabinBounds.center.z - scaledBaseBounds.center.z);
                basementInst.transform.position += offset;
                TryComputeRendererBounds(basementInst, out basementBounds);
            }

            EnsureBasementColliders(basementInst);
            Physics.SyncTransforms();
        }
        else
        {
            Debug.LogError($"[Deadweight] Could not load Basement3D asset ({ResourcesBasementPath} / {EditorBasementAssetPath}). Run Tools/Deadweight/8. Prepare Furnished Cabin & Basement3D Assets.");
        }

        // ── 3. Detect Real Basement Floor & Build Anti-Void Safety Shell ─────
        float basementFloorY = basementInst != null
            ? DetectWalkableFloorY(basementInst, basementBounds, basementBounds.min.y + 0.15f)
            : basementBounds.min.y + 0.15f;

        CreateBasementSafetyEnclosure(ht, basementBounds, basementFloorY);
        Physics.SyncTransforms();

        // Pick guaranteed unobstructed floor points inside the basement
        FindSafeBasementPoints(
            basementInst,
            basementBounds,
            basementFloorY,
            out Vector3 basementSpawnPos,
            out Vector3 keepsakePos);

        // ── 4. Basement Entry / Return Portals (Cabin <-> Basement3D) ────────
        Transform basementSpawnTransform = SetupBasementPortals(
            ht,
            origin,
            cabinBounds,
            basementSpawnPos,
            basementFloorY);

        // ── 5. Basement Collision Volume (ignores exterior terrain/plane while underground) ──
        GameObject baseVol = new GameObject("BasementCollisionVolume");
        baseVol.transform.SetParent(ht, false);
        baseVol.transform.position = basementBounds.center;
        BoxCollider volCol = baseVol.AddComponent<BoxCollider>();
        volCol.isTrigger = true;
        volCol.size = basementBounds.size + new Vector3(4.0f, 4.0f, 4.0f);
        BasementVolume bv = baseVol.AddComponent<BasementVolume>();
        bv.safeSpawnPoint = basementSpawnTransform;
        bv.minSafeY = basementFloorY - 2.0f;

        // ── 6. Basement Lighting ─────────────────────────────────────────────
        AddBasementLighting(ht, basementBounds, basementFloorY);

        // ── 7. Basement Keepsake / Truth Door inside Basement3D ──────────────
        CreateBasementKeepsakeDoor(ht, keepsakePos);

        // ── 8. Fallback SleepBedZone if PFB_Bed wasn't found inside cabin ────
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

        // Convert world-space foot Y and visual height to player-local space
        float feetLocalY = (visualBounds.min.y - player.transform.position.y) / scaleY;
        float visualLocalHeight = visualBounds.size.y / scaleY;

        float currentBottomLocalY = cap.center.y - cap.height * 0.5f;
        // If capsule bottom is off from the visual feet by more than 3cm, snap it cleanly to the feet
        if (Mathf.Abs(currentBottomLocalY - feetLocalY) > 0.03f || cap.height > visualLocalHeight * 1.15f)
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
        float scaleFromBed = 2.15f;
        Transform bed = FindBedTransform(cabinInst.transform);
        if (bed != null && TryComputeRendererBounds(bed.gameObject, out Bounds bedBounds))
        {
            float nativeBedLen = Mathf.Max(bedBounds.size.x, bedBounds.size.z);
            if (nativeBedLen > 0.3f)
            {
                // Bed ~1.6x player height so rooms and ceiling beams clear the 3rd-person capsule comfortably
                scaleFromBed = (playerHeight * 1.60f) / nativeBedLen;
            }
        }

        float scaleFromHeight = 2.15f;
        if (TryComputeRendererBounds(cabinInst, out Bounds b) && b.size.y > 0.5f)
        {
            // Exterior cabin height >= 3.15x player height so even the low living/dining drop beam clears the player's capsule
            scaleFromHeight = (playerHeight * 3.15f) / b.size.y;
        }

        return Mathf.Clamp(Mathf.Max(scaleFromBed, scaleFromHeight), 2.15f, 3.2f);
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

        // Disable colliders on dining chairs and overhead fixtures so the dining-to-living walkway is completely open
        foreach (Collider c in cabinRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger) continue;
            string n = c.gameObject.name.ToLowerInvariant();
            string pn = c.transform.parent != null ? c.transform.parent.name.ToLowerInvariant() : string.Empty;
            if (n.Contains("chair") || pn.Contains("chair") ||
                n.Contains("light") || pn.Contains("light") ||
                n.Contains("lamp") || pn.Contains("lamp") ||
                n.Contains("curtain") || pn.Contains("curtain") ||
                n.Contains("carpet") || pn.Contains("carpet") ||
                n.Contains("rug") || pn.Contains("rug") ||
                n.Contains("fan") || pn.Contains("fan"))
            {
                c.enabled = false;
            }
        }
    }

    private static void DisableOverheadColliders(GameObject cabinRoot, float floorY, float playerHeight)
    {
        // Any non-wall collider whose bottom sits above waist/chest height (beams, hanging lights, exhaust hoods)
        // can block the player's capsule when walking between rooms — disable those overhead colliders.
        float overheadThresholdY = floorY + playerHeight * 0.72f;
        foreach (Collider c in cabinRoot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            string n = c.gameObject.name.ToLowerInvariant();
            if (n.Contains("building_col")) continue; // Keep main architectural shell

            if (c.bounds.min.y > overheadThresholdY)
            {
                c.enabled = false;
            }
        }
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

    private static void CreateBasementSafetyEnclosure(Transform parent, Bounds b, float floorY)
    {
        GameObject safety = new GameObject("Basement_SafetyColliders");
        safety.transform.SetParent(parent, false);

        float padW = b.size.x + 6.0f;
        float padD = b.size.z + 6.0f;
        float wallH = b.size.y + 4.0f;

        // Solid invisible safety floor directly flush beneath the basement floor so player can NEVER fall into the void
        CreateInvisibleCollider(safety.transform, "Basement_SafetyFloor",
            new Vector3(b.center.x, floorY - 0.52f, b.center.z),
            new Vector3(padW, 1.0f, padD));

        // Safety perimeter walls around outer bounds
        float wallThick = 0.6f;
        float wallY = floorY + wallH * 0.5f - 0.5f;
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_N",
            new Vector3(b.center.x, wallY, b.min.z - 0.5f),
            new Vector3(padW, wallH, wallThick));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_S",
            new Vector3(b.center.x, wallY, b.max.z + 0.5f),
            new Vector3(padW, wallH, wallThick));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_W",
            new Vector3(b.min.x - 0.5f, wallY, b.center.z),
            new Vector3(wallThick, wallH, padD));
        CreateInvisibleCollider(safety.transform, "Basement_SafetyWall_E",
            new Vector3(b.max.x + 0.5f, wallY, b.center.z),
            new Vector3(wallThick, wallH, padD));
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

    private static Transform SetupBasementPortals(
        Transform houseRoot,
        Vector3 origin,
        Bounds cabinBounds,
        Vector3 basementSpawnPos,
        float basementFloorY)
    {
        // Spawn point inside the 3D basement on verified solid floor
        GameObject basementSpawn = new GameObject("Basement_SpawnPoint");
        basementSpawn.transform.SetParent(houseRoot, false);
        basementSpawn.transform.position = new Vector3(basementSpawnPos.x, basementFloorY + 0.15f, basementSpawnPos.z);
        basementSpawn.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

        // Exterior Cellar Hatch grounded cleanly at origin.y right beside the FurnishedCabin
        Vector3 cellarWorldPos = new Vector3(
            cabinBounds.max.x + 1.4f,
            origin.y,
            cabinBounds.center.z);

        GameObject cabinReturnSpawn = new GameObject("Cabin_CellarReturnSpawn");
        cabinReturnSpawn.transform.SetParent(houseRoot, false);
        cabinReturnSpawn.transform.position = cellarWorldPos + new Vector3(1.4f, 0.15f, 0f);
        cabinReturnSpawn.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        CreateBasementHatchVisualAndPortal(
            houseRoot,
            "BasementHatch_Exterior",
            cellarWorldPos,
            "Press [E] to Enter Basement",
            basementSpawn.transform);

        CreateBasementHatchVisualAndPortal(
            houseRoot,
            "BasementReturn_Portal",
            new Vector3(basementSpawnPos.x + 1.1f, basementFloorY, basementSpawnPos.z),
            "Press [E] to Return to Cabin",
            cabinReturnSpawn.transform);

        return basementSpawn.transform;
    }

    private static void CreateBasementHatchVisualAndPortal(
        Transform parent,
        string name,
        Vector3 worldPos,
        string promptText,
        Transform destination)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;

        Color woodDark = new Color(0.22f, 0.14f, 0.09f);
        Color ironCol = new Color(0.24f, 0.24f, 0.26f);

        GameObject hatchDeck = CreateBox(root.transform, "HatchDoor", new Vector3(0f, 0.05f, 0f), new Vector3(1.6f, 0.10f, 1.6f), woodDark);
        Collider deckCol = hatchDeck.GetComponent<Collider>();
        if (deckCol != null) deckCol.enabled = false;

        GameObject handle = CreateBox(root.transform, "HatchRing", new Vector3(0.48f, 0.12f, 0f), new Vector3(0.18f, 0.04f, 0.28f), ironCol);
        Collider handleCol = handle.GetComponent<Collider>();
        if (handleCol != null) handleCol.enabled = false;

        GameObject lampObj = new GameObject("HatchLantern");
        lampObj.transform.SetParent(root.transform, false);
        lampObj.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        Light lantern = lampObj.AddComponent<Light>();
        lantern.type = LightType.Point;
        lantern.color = new Color(1f, 0.78f, 0.45f);
        lantern.intensity = 1.2f;
        lantern.range = 5f;

        BoxCollider trig = root.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0f, 1.1f, 0f);
        trig.size = new Vector3(2.6f, 2.4f, 2.6f);

        BasementPortal portal = root.AddComponent<BasementPortal>();
        portal.promptText = promptText;
        portal.destinationPoint = destination;
    }

    private static void CreateBasementKeepsakeDoor(Transform parent, Vector3 worldPos)
    {
        Color doorCol = new Color(0.28f, 0.17f, 0.10f);
        Color trimCol = new Color(0.20f, 0.13f, 0.08f);

        GameObject root = new GameObject("Basement_KeepsakeDoor");
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;

        GameObject frame = new GameObject("KeepsakeFrame");
        frame.transform.SetParent(root.transform, false);
        CreateBox(frame.transform, "Jamb_L", new Vector3(0f, 1.25f, -0.82f), new Vector3(0.20f, 2.5f, 0.09f), trimCol);
        CreateBox(frame.transform, "Jamb_R", new Vector3(0f, 1.25f,  0.82f), new Vector3(0.20f, 2.5f, 0.09f), trimCol);
        CreateBox(frame.transform, "Lintel", new Vector3(0f, 2.46f, 0f),     new Vector3(0.22f, 0.11f, 1.72f), trimCol);

        GameObject pivot = new GameObject("DoorPivot");
        pivot.transform.SetParent(root.transform, false);
        pivot.transform.localPosition = new Vector3(0f, 0f, -0.76f);
        CreateBox(pivot.transform, "DoorLeaf", new Vector3(0f, 1.22f, 0.76f), new Vector3(0.09f, 2.42f, 1.52f), doorCol);

        GameObject keepsakes = new GameObject("FamilyKeepsakes");
        keepsakes.transform.SetParent(root.transform, false);
        keepsakes.transform.localPosition = new Vector3(-0.70f, 0.35f, 0f);
        CreateBox(keepsakes.transform, "MemoryBox", Vector3.zero, new Vector3(0.55f, 0.45f, 0.75f), new Color(0.42f, 0.26f, 0.14f));
        CreateBox(keepsakes.transform, "FamilyPhotoFrame", new Vector3(0f, 0.36f, 0f), new Vector3(0.05f, 0.32f, 0.28f), new Color(0.85f, 0.80f, 0.72f));

        GameObject lightObj = new GameObject("BasementRevealLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(-0.35f, 1.9f, 0f);
        Light revealLight = lightObj.AddComponent<Light>();
        revealLight.type = LightType.Point;
        revealLight.intensity = 2.0f;
        revealLight.range = 7f;
        revealLight.enabled = false;

        BoxCollider trig = root.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0.35f, 1.2f, 0f);
        trig.size = new Vector3(3.0f, 2.6f, 3.0f);

        BasementDoor bd = root.AddComponent<BasementDoor>();
        bd.doorPivot = pivot.transform;
        bd.keepsakeDisplayRoot = keepsakes;
        bd.basementRevealLight = revealLight;

        GameObject graveRoot = GameObject.Find("Grave_Epilogue_Placeholder");
        if (graveRoot != null)
        {
            Transform cam = graveRoot.transform.Find("GraveCameraView");
            if (cam != null) bd.graveCameraViewPoint = cam;
        }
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
        float bulbY = Mathf.Max(floorY + 2.6f, b.max.y - 0.65f);

        CreatePointLight(parent, "BasementBulb_Center",
            new Vector3(b.center.x, bulbY, b.center.z),
            new Color(0.95f, 0.84f, 0.65f), 2.2f, Mathf.Max(14f, b.size.magnitude * 0.9f));

        CreatePointLight(parent, "BasementBulb_Accent",
            new Vector3(b.center.x - b.extents.x * 0.4f, bulbY, b.center.z),
            new Color(0.85f, 0.72f, 0.55f), 1.4f, 11f);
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
