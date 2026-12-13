using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds the Blackwater Inland Town & Water Lighthouse Island using existing assets
/// (POLYGON - Sampler Pack, Cathedral and Cemetery Kit, Furnished Cabin, Low Poly Weapons Lite,
/// and Low Poly Environment Starter Pack), dynamically scaled to the player's height (~1.89m):
/// - Bigger enterable Gothic Church (exchanged with Grave at (78, 0, -92)) surrounded by dense dark woods
/// - Graveyard relocated to (118, 0, -92) directly west of the Church
/// - Unique, enterable, road-facing stores & office (Rusty Pete's Gunsmith, Barnaby's Store, Vance's Harbor Office)
///   with Rusty Pete and Barnaby stationed inside behind their counters
/// - Prop Houses 1-3 oriented toward their connecting roads
/// - Water Lighthouse Island with Stone Lighthouse + Dock + Sister Mara (no house on island)
/// - Optimized lighting, shadow casting, and static batching for smooth FPS.
/// </summary>
public static class BlackwaterTownBuilder
{
    public const string TownRootName = "Blackwater_TownAndLighthouse";
    public const string VersionMarkerName = "BlackwaterTown_V2_EnterableStoresOpt";

    private const string TownResourcesPrefix = "Deadweight/Town/";
    private const string EnvResourcesPrefix = "Deadweight/Environment/";
    private const string MaterialAssetFolder = "Assets/Deadweight/Materials/BlackwaterTown";

    // ── Canonical Map Coordinates (Church & Grave EXCHANGED per request!) ──
    public static readonly Vector3 ChurchPos = new Vector3(78f, 0f, -92f);             // Bigger Gothic Church (at end of main road)
    public static readonly Vector3 GravePos = new Vector3(118f, 0f, -92f);             // PSX Graveyard (West of Church, gate at x=110)

    public static readonly Vector3 RustyPeteBuildingPos = new Vector3(74f, 0f, -48f);  // Enterable Gunsmith
    public static readonly Vector3 VanceOfficePos = new Vector3(24f, 0f, -44f);        // Enterable Harbor Office
    public static readonly Vector3 BarnabyStorePos = new Vector3(-52f, 0f, -44f);      // Enterable General Store
    public static readonly Vector3 PropHouse1Pos = new Vector3(4f, 0f, -86f);          // North-Central Clearing
    public static readonly Vector3 PropHouse2Pos = new Vector3(-68f, 0f, -104f);       // Northeast Corner
    public static readonly Vector3 PropHouse3Pos = new Vector3(-94f, 0f, -56f);        // East Forest Edge

    // Road-facing target points so EVERY store's open front door faces directly onto its connecting path
    private static readonly Vector3 RustyPeteLookTarget = new Vector3(48f, 0f, -34f);
    private static readonly Vector3 VanceOfficeLookTarget = new Vector3(4f, 0f, -14f);
    private static readonly Vector3 BarnabyStoreLookTarget = new Vector3(-22f, 0f, -20f);

    // Building shell dimensions (generous interior & 4.0m ceiling for smooth 3rd-person camera)
    private const float StoreWidth = 10.6f;
    private const float StoreDepth = 9.4f;
    private const float StoreHeight = 4.0f;

    private const float OfficeWidth = 9.8f;
    private const float OfficeDepth = 8.6f;
    private const float OfficeHeight = 3.9f;

    // ── Water Lighthouse Island (NO house — Lighthouse Tower + Dock + Sister Mara only) ──
    public static readonly Vector3 LighthouseIslandCenter = new Vector3(-60f, 0f, 56f);
    public const float LighthouseIslandSurfaceY = 0.65f;
    public static readonly Vector3 LighthouseTowerPos = new Vector3(-63.5f, LighthouseIslandSurfaceY, 57.0f);
    public static readonly Vector3 LighthouseDockCenter = new Vector3(-42.5f, 0.35f, 54.0f);
    public static readonly Vector3 LighthouseBoatDisembarkPos = new Vector3(-43.0f, 0.95f, 54.0f);
    public const float LighthouseDockRadius = 15.5f;

    // ── Exact Computed Door Thresholds & Interior NPC Positions ──
    public static float RustyPeteYaw => ComputeYawToward(RustyPeteBuildingPos, RustyPeteLookTarget);
    public static float VanceOfficeYaw => ComputeYawToward(VanceOfficePos, VanceOfficeLookTarget);
    public static float BarnabyStoreYaw => ComputeYawToward(BarnabyStorePos, BarnabyStoreLookTarget);

    public static Vector3 RustyPeteDoorThreshold => RustyPeteBuildingPos + Quaternion.Euler(0f, RustyPeteYaw, 0f) * new Vector3(0f, 0f, StoreDepth * 0.5f + 1.9f);
    public static Vector3 VanceOfficeDoorThreshold => VanceOfficePos + Quaternion.Euler(0f, VanceOfficeYaw, 0f) * new Vector3(0f, 0f, OfficeDepth * 0.5f + 1.9f);
    public static Vector3 BarnabyDoorThreshold => BarnabyStorePos + Quaternion.Euler(0f, BarnabyStoreYaw, 0f) * new Vector3(0f, 0f, StoreDepth * 0.5f + 1.9f);

    public static Vector3 ChurchFrontApproachPos => new Vector3(ChurchPos.x, 0f, ChurchPos.z + 14.5f);
    public static Vector3 GraveGateApproachPos => new Vector3(GravePos.x - 9.5f, 0f, GravePos.z);

    // Rusty Pete & Barnaby stand INSIDE their respective stores behind their counters, facing the front door!
    public static Vector3 RustyPeteNpcPos => RustyPeteBuildingPos + Quaternion.Euler(0f, RustyPeteYaw, 0f) * new Vector3(0f, 0.03f, -1.85f);
    public static Quaternion RustyPeteNpcRot => Quaternion.Euler(0f, RustyPeteYaw, 0f);

    public static Vector3 BarnabyNpcPos => BarnabyStorePos + Quaternion.Euler(0f, BarnabyStoreYaw, 0f) * new Vector3(0f, 0.03f, -1.85f);
    public static Quaternion BarnabyNpcRot => Quaternion.Euler(0f, BarnabyStoreYaw, 0f);

    public static readonly Vector3 SisterMaraNpcPos = new Vector3(-52.5f, LighthouseIslandSurfaceY, 55.2f);
    public static readonly Quaternion SisterMaraNpcRot = Quaternion.Euler(0f, 95f, 0f);

    private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
    private static readonly Dictionary<GameObject, Bounds> BoundsCache = new Dictionary<GameObject, Bounds>();
    private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();

    public static bool IsTownBuilt()
    {
        GameObject root = GameObject.Find(TownRootName);
        return root != null && root.transform.Find(VersionMarkerName) != null;
    }

    public static GameObject BuildOrRebuildTown(bool forceRebuild = false)
    {
        if (!forceRebuild && IsTownBuilt())
        {
            GameObject existing = GameObject.Find(TownRootName);
            RepairExistingTownInPlace(existing);
            return existing;
        }

        PrefabCache.Clear();
        BoundsCache.Clear();
        MaterialCache.Clear();

        GameObject old = GameObject.Find(TownRootName);
        if (old != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(old);
        }

        float playerHeight = MeasurePlayerHeight();

        GameObject root = new GameObject(TownRootName);
        Transform rt = root.transform;

        GameObject marker = new GameObject(VersionMarkerName);
        marker.transform.SetParent(rt, false);

        // 1. Bigger Enterable Gothic Church (at (78, 0, -92), exchanged with Grave)
        BuildChurchCompound(rt, playerHeight);

        // 2. Three Unique, Enterable, Road-Facing Stores & Office (NPCs inside!)
        BuildRustyPeteGunsmith(rt, playerHeight);
        BuildVanceHarborOffice(rt, playerHeight);
        BuildBarnabyStore(rt, playerHeight);

        // 3. Prop Houses 1-3 (with properly oriented fronts facing connecting roads)
        BuildPropHouses(rt, playerHeight);

        // 4. Dense Dark Woods around Church & Graveyard + Northern Border + SW/SE Clusters
        BuildMapForestAndChurchWoods(rt, playerHeight);

        // 5. Water Lighthouse Island (NO house — Stone Lighthouse Tower + Dock + Route Buoys)
        BuildLighthouseIsland(rt, playerHeight);

        // 5b. Scattered land trees across open inland meadows (with slim trunk colliders)
        BuildOrRefreshScatteredLandTrees(rt, playerHeight);

        // 5c. Ensure Church has complete non-convex colliders on every floor/step/porch + grounded pews
        RepairChurchCollidersAndPews(root, playerHeight);
        EnsureTreeTrunkColliders(root);

        // 6. Mark static batching flags on static visual groups (excludes rotating beacon)
        MarkStaticForBatching(root);

        Physics.SyncTransforms();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            AssetDatabase.SaveAssets();
        }
#endif

        Debug.Log($"[Deadweight] Built Blackwater Town V2 (Enterable Stores, Bigger Church at {ChurchPos}, Grave at {GravePos}, Lighthouse without house, playerHeight={playerHeight:F2}m).");
        return root;
    }

    /// <summary>
    /// Non-destructively repairs the Church floor/step/pew colliders, adds trunk colliders to trees,
    /// and populates scattered land trees across the map while 100% PRESERVING all manual building
    /// positions and rotations adjusted by the user in the Scene View.
    /// </summary>
    public static void RepairExistingTownInPlace(GameObject townRoot = null, bool refreshScatteredTrees = false)
    {
        if (townRoot == null) townRoot = GameObject.Find(TownRootName);
        if (townRoot == null) return;

        float playerHeight = MeasurePlayerHeight();
        RepairChurchCollidersAndPews(townRoot, playerHeight);
        UpgradeLighthouseTowerInPlace(townRoot, playerHeight);

        if (refreshScatteredTrees || townRoot.transform.Find("Scattered_LandTrees") == null)
        {
            BuildOrRefreshScatteredLandTrees(townRoot.transform, playerHeight);
        }

        EnsureTreeTrunkColliders(townRoot);
        MarkStaticForBatching(townRoot);
        Physics.SyncTransforms();
    }

    // ── LIVE SCENE PLACEMENT READERS (anchored to ACTUAL visual Floor/Porch/Counter bounds!) ──

    private static bool TryGetLiveStoreFrame(string buildingObjectName, out Vector3 floorCenter, out Vector3 porchCenter, out Vector3 frontDir, out Bounds floorBounds)
    {
        floorCenter = Vector3.zero;
        porchCenter = Vector3.zero;
        frontDir = Vector3.forward;
        floorBounds = new Bounds();

        GameObject obj = GameObject.Find(buildingObjectName);
        if (obj == null) return false;

        Transform floorTf = obj.transform.Find("Floor");
        Transform porchTf = obj.transform.Find("EntryPorch") ?? obj.transform.Find("FasciaBacking");

        bool hasFloor = floorTf != null && TryComputeRendererBounds(floorTf.gameObject, out floorBounds);
        if (!hasFloor)
        {
            if (!TryComputeRendererBounds(obj, out floorBounds)) return false;
        }

        floorCenter = new Vector3(floorBounds.center.x, floorBounds.max.y, floorBounds.center.z);

        if (porchTf != null && TryComputeRendererBounds(porchTf.gameObject, out Bounds porchBounds))
        {
            porchCenter = new Vector3(porchBounds.center.x, 0f, porchBounds.center.z);
            Vector3 toPorch = porchCenter - new Vector3(floorCenter.x, 0f, floorCenter.z);
            toPorch.y = 0f;
            if (toPorch.sqrMagnitude > 0.05f)
            {
                frontDir = toPorch.normalized;
                return true;
            }
        }

        frontDir = (floorTf != null ? floorTf.forward : obj.transform.forward);
        frontDir.y = 0f;
        if (frontDir.sqrMagnitude < 0.001f) frontDir = Vector3.forward;
        frontDir.Normalize();
        porchCenter = new Vector3(floorCenter.x, 0f, floorCenter.z) + frontDir * (Mathf.Max(floorBounds.extents.x, floorBounds.extents.z) + 1.0f);
        return true;
    }

    public static Vector3 GetLiveBuildingDoorThreshold(string buildingObjectName, float defaultHalfDepth, Vector3 fallbackPos)
    {
        if (TryGetLiveStoreFrame(buildingObjectName, out _, out Vector3 porchCenter, out Vector3 frontDir, out _))
        {
            // Place path connection right at the outer front edge of the visible EntryPorch
            Vector3 threshold = porchCenter + frontDir * 1.45f;
            threshold.y = 0f;
            return threshold;
        }
        return fallbackPos;
    }

    public static Vector3 GetLiveBuildingFrontDir(string buildingObjectName, Vector3 fallbackDir)
    {
        if (TryGetLiveStoreFrame(buildingObjectName, out _, out _, out Vector3 frontDir, out _))
        {
            return frontDir;
        }
        return fallbackDir;
    }

    public static Vector3 GetLiveVanceDoorThreshold() => GetLiveBuildingDoorThreshold("Building_Vance_HarborOffice", OfficeDepth * 0.5f, VanceOfficeDoorThreshold);
    public static Vector3 GetLiveRustyPeteDoorThreshold() => GetLiveBuildingDoorThreshold("Building_RustyPete_Gunsmith", StoreDepth * 0.5f, RustyPeteDoorThreshold);
    public static Vector3 GetLiveBarnabyDoorThreshold() => GetLiveBuildingDoorThreshold("Building_Barnaby_Store", StoreDepth * 0.5f, BarnabyDoorThreshold);

    private static bool TryGetLiveStoreInteriorNpcPose(string buildingObjectName, string counterChildName, out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero;
        rot = Quaternion.identity;

        if (!TryGetLiveStoreFrame(buildingObjectName, out Vector3 floorCenter, out _, out Vector3 frontDir, out Bounds floorBounds))
        {
            return false;
        }

        // Compute NPC standing position strictly INSIDE the visible store behind the counter, facing out the front door
        GameObject obj = GameObject.Find(buildingObjectName);
        Transform counterTf = obj != null ? obj.transform.Find(counterChildName) : null;
        Vector3 anchorXZ = new Vector3(floorCenter.x, 0f, floorCenter.z) - frontDir * 1.85f;
        if (counterTf != null && TryComputeRendererBounds(counterTf.gameObject, out Bounds counterBounds))
        {
            Vector3 cPos = new Vector3(counterBounds.center.x, 0f, counterBounds.center.z);
            anchorXZ = cPos - frontDir * 1.25f;
        }

        // Clamp strictly inside the visible Floor bounds (1.4m margin from walls) so NPC can NEVER land outside!
        float clampedX = Mathf.Clamp(anchorXZ.x, floorBounds.min.x + 1.4f, floorBounds.max.x - 1.4f);
        float clampedZ = Mathf.Clamp(anchorXZ.z, floorBounds.min.z + 1.4f, floorBounds.max.z - 1.4f);
        float floorY = Mathf.Max(0.02f, floorBounds.max.y);

        pos = new Vector3(clampedX, floorY, clampedZ);
        rot = Quaternion.LookRotation(frontDir, Vector3.up);
        return true;
    }

    public static void GetLiveRustyPeteNpcPose(out Vector3 pos, out Quaternion rot)
    {
        if (TryGetLiveStoreInteriorNpcPose("Building_RustyPete_Gunsmith", "Int_GunCounter", out pos, out rot))
        {
            return;
        }
        pos = RustyPeteNpcPos;
        rot = RustyPeteNpcRot;
    }

    public static void GetLiveBarnabyNpcPose(out Vector3 pos, out Quaternion rot)
    {
        if (TryGetLiveStoreInteriorNpcPose("Building_Barnaby_Store", "Int_StoreCounter", out pos, out rot))
        {
            return;
        }
        pos = BarnabyNpcPos;
        rot = BarnabyNpcRot;
    }

    public static void GetLiveSisterMaraNpcPose(out Vector3 pos, out Quaternion rot)
    {
        GameObject island = GameObject.Find("Landmark_LighthouseIsland");
        if (island != null)
        {
            Transform plateau = island.transform.Find("LighthouseIsland_Plateau");
            Transform dock = island.transform.Find("LighthouseIsland_Dock");
            if (plateau != null)
            {
                Vector3 center = plateau.position;
                Vector3 toDock = dock != null ? (dock.position - center) : Vector3.right;
                toDock.y = 0f;
                if (toDock.sqrMagnitude < 0.01f) toDock = Vector3.right;
                toDock.Normalize();
                float topY = plateau.position.y + plateau.localScale.y;
                pos = new Vector3(center.x + toDock.x * 7.5f, topY, center.z + toDock.z * 7.5f);
                rot = Quaternion.LookRotation(toDock, Vector3.up);
                return;
            }
        }
        pos = SisterMaraNpcPos;
        rot = SisterMaraNpcRot;
    }

    public static Vector3 GetLiveChurchFrontApproach()
    {
        GameObject church = GameObject.Find("Blackwater_GrandChurch");
        if (church != null && TryComputeRendererBounds(church, out Bounds b))
        {
            Vector3 fwd = church.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            float reach = Mathf.Max(b.extents.x, b.extents.z) + 2.4f;
            return new Vector3(b.center.x + fwd.x * reach, 0f, b.center.z + fwd.z * reach);
        }
        return ChurchFrontApproachPos;
    }

    public static Vector3 GetLiveGraveGateApproach()
    {
        GameObject grave = GameObject.Find(PSXGraveyardBuilder.GraveRootName);
        if (grave != null)
        {
            // West Entrance Gate is at local (-8, 0, 0); approach sits 1.8m outside the gate
            Vector3 p = grave.transform.TransformPoint(new Vector3(-PSXGraveyardBuilder.PlotHalfSize - 1.8f, 0f, 0f));
            p.y = 0f;
            return p;
        }
        return GraveGateApproachPos;
    }

    public static Vector3 GetLivePropHouseApproach(string propHouseRootName, string childMeshName, Vector3 fallbackPos)
    {
        GameObject root = GameObject.Find(propHouseRootName);
        GameObject target = GameObject.Find(childMeshName) ?? root;
        if (target != null && TryComputeRendererBounds(target, out Bounds b))
        {
            Vector3 fwd = target.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            float reach = Mathf.Max(b.extents.x, b.extents.z) + 2.0f;
            return new Vector3(b.center.x + fwd.x * reach, 0f, b.center.z + fwd.z * reach);
        }
        return fallbackPos;
    }

    public static Vector3 GetLiveLighthouseDockCenter()
    {
        GameObject dock = GameObject.Find("LighthouseIsland_Dock");
        return dock != null ? dock.transform.position : LighthouseDockCenter;
    }

    public static Vector3 GetLiveLighthouseDisembarkPos()
    {
        GameObject dock = GameObject.Find("LighthouseIsland_Dock");
        if (dock != null)
        {
            return dock.transform.position + new Vector3(-0.5f, 0.60f, 0f);
        }
        return LighthouseBoatDisembarkPos;
    }

    public static List<Bounds> CollectAllLiveBuildingBounds(float padding)
    {
        var list = new List<Bounds>();
        string[] landmarkNames =
        {
            "Cabin_House",
            BasementAnnexBuilder.AnnexRootName,
            PSXGraveyardBuilder.GraveRootName,
            "Blackwater_GrandChurch",
            "Building_RustyPete_Gunsmith",
            "Building_Vance_HarborOffice",
            "Building_Barnaby_Store",
            "PropHouse_1_NorthCentral",
            "PropHouse_2_NortheastCorner",
            "PropHouse_3_EastForestEdge",
            "Town_VillageWell"
        };

        foreach (string n in landmarkNames)
        {
            GameObject go = GameObject.Find(n);
            if (go != null && TryComputeRendererBounds(go, out Bounds b))
            {
                b.Expand(new Vector3(padding * 2f, 4f, padding * 2f));
                list.Add(b);
            }
        }
        return list;
    }

    /// <summary>
    /// Ensures EVERY mesh inside Blackwater_GrandChurch has an accurate non-convex MeshCollider
    /// (fixing sinking through the wooden porch/steps/stone floor), adds a smooth step ramp at the
    /// entrance, and grounds all Church pews/podium on the true interior floor with solid colliders.
    /// </summary>
    private static void RepairChurchCollidersAndPews(GameObject townRoot, float playerHeight)
    {
        GameObject church = GameObject.Find("Blackwater_GrandChurch");
        if (church == null) return;

        // 1. Add non-convex MeshCollider to EVERY MeshFilter inside the Church (never skip floor/steps/porch!)
        foreach (MeshFilter mf in church.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;

            // Remove any invalid/convex-inflated colliders on this mesh object
            MeshCollider existingMc = mf.GetComponent<MeshCollider>();
            if (existingMc != null)
            {
                if (existingMc.sharedMesh == null) existingMc.sharedMesh = mf.sharedMesh;
                existingMc.convex = false;
                existingMc.enabled = true;
            }
            else
            {
                // Keep any non-MeshCollider only if absent; add exact MeshCollider so steps & floor are 100% solid
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
        }

        Physics.SyncTransforms();

        // 2. Measure the Church's actual raised interior floor Y by raycasting straight down inside its nave
        if (!TryComputeRendererBounds(church, out Bounds cb)) return;
        float floorY = 0.05f;
        var sampledYs = new List<float>();
        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                Vector3 rayStart = new Vector3(cb.center.x + ix * 1.8f, cb.min.y + 4.5f, cb.center.z + iz * 2.2f);
                RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 6.0f, ~0, QueryTriggerInteraction.Ignore);
                foreach (RaycastHit h in hits)
                {
                    if (h.collider == null || !h.collider.transform.IsChildOf(church.transform)) continue;
                    if (h.normal.y > 0.7f && h.point.y >= cb.min.y - 0.1f && h.point.y <= cb.min.y + 2.4f)
                    {
                        sampledYs.Add(h.point.y);
                    }
                }
            }
        }
        if (sampledYs.Count > 0)
        {
            sampledYs.Sort();
            floorY = sampledYs[sampledYs.Count / 2];
        }

        // 3. Add a rock-solid flat walkable interior floor safety slab right at floorY so player can NEVER fall through cracks
        Transform oldSafety = church.transform.Find("Church_WalkableFloorSafety");
        if (oldSafety != null) DeadweightUIBuilder.SafeDestroyGameObject(oldSafety.gameObject);

        GameObject floorSafety = new GameObject("Church_WalkableFloorSafety");
        floorSafety.transform.SetParent(church.transform, true);
        floorSafety.transform.position = new Vector3(cb.center.x, floorY - 0.08f, cb.center.z);
        floorSafety.transform.rotation = Quaternion.Euler(0f, church.transform.eulerAngles.y, 0f);
        BoxCollider safetyBox = floorSafety.AddComponent<BoxCollider>();
        safetyBox.size = new Vector3(cb.size.x * 0.64f, 0.16f, cb.size.z * 0.66f);

        // 3b. If the Church floor is raised above exterior ground, add a gentle walkable ramp collider
        //     over the front steps so the 3rd-person CapsuleCollider walks smoothly up without snagging or sinking.
        Transform oldRamp = church.transform.Find("Church_EntranceStepRamp");
        if (oldRamp != null) DeadweightUIBuilder.SafeDestroyGameObject(oldRamp.gameObject);
        if (floorY > 0.16f)
        {
            Vector3 fwd = church.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            float frontDist = Mathf.Max(cb.extents.x, cb.extents.z) * 0.88f;
            float rampLen = Mathf.Max(2.6f, floorY * 3.2f);
            float slopeDeg = Mathf.Atan2(floorY, rampLen) * Mathf.Rad2Deg;

            GameObject rampObj = new GameObject("Church_EntranceStepRamp");
            rampObj.transform.SetParent(church.transform, true);
            rampObj.transform.position = new Vector3(cb.center.x + fwd.x * (frontDist + rampLen * 0.25f), floorY * 0.5f - 0.06f, cb.center.z + fwd.z * (frontDist + rampLen * 0.25f));
            rampObj.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(slopeDeg, 0f, 0f);
            BoxCollider rampCol = rampObj.AddComponent<BoxCollider>();
            rampCol.size = new Vector3(4.2f, 0.14f, rampLen);
        }

        // 4. Re-seat any Church pews, podium, and altar cross onto floorY and give them solid BoxColliders
        Transform landmark = townRoot != null ? townRoot.transform.Find("Landmark_Church_NWClearing") : church.transform.parent;
        if (landmark != null)
        {
            for (int i = 0; i < landmark.childCount; i++)
            {
                Transform child = landmark.GetChild(i);
                if (child == null) continue;
                bool isPewOrAltar = child.name.StartsWith("Church_Pew_")
                                 || child.name == "Church_AltarPodium"
                                 || child.name == "Church_AltarCross";
                if (!isPewOrAltar) continue;

                if (TryComputeRendererBounds(child.gameObject, out Bounds pb))
                {
                    // Seat flush on the true church interior floorY
                    float deltaY = floorY - pb.min.y;
                    if (Mathf.Abs(deltaY) > 0.02f)
                    {
                        child.position += new Vector3(0f, deltaY, 0f);
                    }

                    // Ensure solid BoxCollider so player never clips waist-deep through pews or podium!
                    if (child.GetComponentInChildren<Collider>(true) == null && TryComputeRendererBounds(child.gameObject, out Bounds updatedB))
                    {
                        float s = Mathf.Max(0.05f, child.lossyScale.y);
                        BoxCollider bc = child.gameObject.AddComponent<BoxCollider>();
                        bc.center = child.InverseTransformPoint(updatedB.center);
                        bc.size = updatedB.size / s;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Adds a slim, accurate base-trunk CapsuleCollider (radius ~0.36m, height 3.2m) to all trees inside
    /// Blackwater_TownAndLighthouse so players and ShadowEnemies collide cleanly with trunks and steer around them.
    /// </summary>
    private static void EnsureTreeTrunkColliders(GameObject townRoot)
    {
        if (townRoot == null) return;
        foreach (Transform t in townRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t == null) continue;
            string n = t.name;
            bool isTree = n.StartsWith("ChurchTree_")
                       || n.StartsWith("NorthTree_")
                       || n.StartsWith("Tree_")
                       || n.StartsWith("LandTree_")
                       || n.StartsWith("Island_WindsweptTree_");
            if (!isTree) continue;

            // Skip if already has a trunk capsule collider
            if (t.GetComponent<CapsuleCollider>() != null) continue;

            // Remove any bloated Box/MeshCollider on the tree canopy so only the slim trunk blocks movement
            foreach (Collider old in t.GetComponentsInChildren<Collider>(true))
            {
                if (old == null) continue;
                if (Application.isPlaying) Object.Destroy(old);
                else Object.DestroyImmediate(old);
            }

            float scaleY = Mathf.Max(0.1f, Mathf.Abs(t.lossyScale.y));
            CapsuleCollider trunk = t.gameObject.AddComponent<CapsuleCollider>();
            trunk.radius = 0.36f / scaleY;
            trunk.height = 3.2f / scaleY;
            trunk.center = new Vector3(0f, 1.6f / scaleY, 0f);
        }
    }

    /// <summary>
    /// Scatters ~68 dark coastal pines & twisted trees naturally across the playable inland land
    /// while respecting EVERY live building's current user-adjusted bounds, Open Shoreline, and roads.
    /// </summary>
    public static void BuildOrRefreshScatteredLandTrees(Transform townRoot, float playerHeight)
    {
        if (townRoot == null) return;
        Transform existing = townRoot.Find("Scattered_LandTrees");
        if (existing != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(existing.gameObject);
        }

        GameObject[] darkPines = LoadTownPrefabArray(new[]
        {
            ("Adv_Pine_01", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_01.prefab"),
            ("Adv_Pine_02", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_02.prefab"),
            ("Adv_Pine_03", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_03.prefab"),
            ("Adv_Pine_04", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_04.prefab"),
        });
        GameObject[] spookyTrees = LoadTownPrefabArray(new[]
        {
            ("Adv_TreeDead_01",    "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_01.prefab"),
            ("Adv_TreeDead_02",    "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_02.prefab"),
            ("Knights_Twisted_01", "Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_01.prefab"),
            ("Knights_Twisted_02", "Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_02.prefab"),
        });

        if (darkPines.Length == 0) return;

        GameObject group = new GameObject("Scattered_LandTrees");
        group.transform.SetParent(townRoot, false);

        List<Bounds> liveBuildingBounds = CollectAllLiveBuildingBounds(padding: 5.5f);
        var placedPositions = new List<Vector2>();
        var rng = new System.Random(202612);

        int placed = 0;
        const int targetCount = 68;
        for (int attempt = 0; attempt < 650 && placed < targetCount; attempt++)
        {
            float x = (float)(rng.NextDouble() * 238.0 - 114.0); // x in [-114 .. +124]
            float z = (float)(rng.NextDouble() * 106.0 - 114.0); // z in [-114 .. -8]

            // Keep Open Shoreline (z > -8.5) & Harbor Pier plaza completely open
            if (z > -8.5f) continue;
            if (x > -18f && x < 18f && z > -22f) continue;

            // Keep clear of every live building's current bounds (including user-adjusted positions!)
            bool insideBuilding = false;
            for (int b = 0; b < liveBuildingBounds.Count; b++)
            {
                Bounds bb = liveBuildingBounds[b];
                if (x >= bb.min.x && x <= bb.max.x && z >= bb.min.z && z <= bb.max.z)
                {
                    insideBuilding = true;
                    break;
                }
            }
            if (insideBuilding) continue;

            // Keep natural spacing (~7.5m minimum between scattered trunks so enemies never get wedged!)
            bool tooClose = false;
            for (int p = 0; p < placedPositions.Count; p++)
            {
                float dx = x - placedPositions[p].x;
                float dz = z - placedPositions[p].y;
                if (dx * dx + dz * dz < 7.5f * 7.5f) { tooClose = true; break; }
            }
            if (tooClose) continue;

            bool useSpooky = spookyTrees.Length > 0 && rng.NextDouble() < 0.22;
            GameObject prefab = useSpooky
                ? spookyTrees[rng.Next(spookyTrees.Length)]
                : darkPines[rng.Next(darkPines.Length)];

            float targetH = useSpooky
                ? playerHeight * (3.6f + (float)rng.NextDouble() * 2.0f)
                : playerHeight * (4.2f + (float)rng.NextDouble() * 3.0f);

            bool castShadows = placed < 26;
            PlacePropByHeight(prefab, group.transform, $"LandTree_{placed}", new Vector3(x, -0.04f, z), (float)(rng.NextDouble() * 360.0), targetH, addCollider: false, castShadows: castShadows);
            placedPositions.Add(new Vector2(x, z));
            placed++;
        }

        EnsureTreeTrunkColliders(group);
    }

    public static bool IsInsideTownClearZone(float x, float z, bool treeMargin)
    {
        float pad = treeMargin ? 4.5f : 1.8f;

        // Open Shoreline (Clear) along both sides of the harbor front (z in [-5.5 .. 8.5])
        if (z > -5.5f && z < 8.5f && x > -125f && x < 125f) return true;

        // Bigger Church clearing at (78, -92)
        float churchClear = treeMargin ? 16.0f : 13.5f;
        if (HorizontalDistSq(x, z, ChurchPos.x, ChurchPos.z) < churchClear * churchClear) return true;

        // Exchanged Graveyard plot at (118, -92)
        Bounds graveBounds = PSXGraveyardBuilder.GetGraveyardWorldBounds(treeMargin ? 4.0f : 1.5f);
        if (x > graveBounds.min.x && x < graveBounds.max.x && z > graveBounds.min.z && z < graveBounds.max.z) return true;

        // Store & House footprints
        if (IsWithinRect(x, z, RustyPeteBuildingPos, 9.0f + pad, 9.0f + pad)) return true;
        if (IsWithinRect(x, z, VanceOfficePos, 8.8f + pad, 8.8f + pad)) return true;
        if (IsWithinRect(x, z, BarnabyStorePos, 9.0f + pad, 9.0f + pad)) return true;
        if (IsWithinRect(x, z, PropHouse1Pos, 8.5f + pad, 8.5f + pad)) return true;
        if (IsWithinRect(x, z, PropHouse2Pos, 9.0f + pad, 9.0f + pad)) return true;
        if (IsWithinRect(x, z, PropHouse3Pos, 8.5f + pad, 8.5f + pad)) return true;

        // Open central village square between stores & Player House
        if (x > -62f && x < 84f && z > -60f && z < -28f) return true;

        return false;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 1. BIGGER ENTERABLE GOTHIC CHURCH (AT (78, 0, -92))
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildChurchCompound(Transform parent, float playerHeight)
    {
        GameObject group = new GameObject("Landmark_Church_NWClearing");
        group.transform.SetParent(parent, false);
        Transform gt = group.transform;

        // Larger Gothic stone churchyard pad
        CreateGroundPad(gt, "Church_ClearingPad", ChurchPos, 28f, 28f, new Color(0.14f, 0.13f, 0.12f, 1f));

        // Use Church 1 Open (walkable open doors!) scaled MUCH BIGGER (~10.8x player height ≈ 20.4m steeple peak!)
        GameObject churchPrefab = LoadTownPrefab("Church_Open", "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 1 Open.prefab")
                               ?? LoadTownPrefab("Church_Open_2", "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 2 Open.prefab")
                               ?? LoadTownPrefab("Church_Main", "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 1 Closed.prefab");

        float churchTargetHeight = playerHeight * 10.8f; // ~20.4m tall grand Gothic parish church!
        PlaceBuildingGrounded(
            churchPrefab,
            gt,
            "Blackwater_GrandChurch",
            ChurchPos,
            yaw: 0f, // Open front doors face South (+Z) toward the main town road!
            targetHeight: churchTargetHeight,
            maxFootprint: 28.0f,
            makeMeshCollidersNonConvex: true,
            addSolidBoxFallback: false);

        // Interior Church Supplies (rows of pews, altar stage, podium, cross) + 1 warm sanctuary Point Light
        GameObject bench = LoadTownPrefab("Church_Bench", "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Bench 1.prefab");
        GameObject podium = LoadTownPrefab("Church_Podium", "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Podium.prefab");
        GameObject cross = LoadTownPrefab("Church_Cross", "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Cross.prefab");
        GameObject crossArch = LoadTownPrefab("Church_CrossArch", "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Cross Arch.prefab");
        GameObject lampost = LoadTownPrefab("Prop_Lampost", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Lampost_01.prefab");

        if (bench != null)
        {
            for (int row = 0; row < 3; row++)
            {
                float zOff = 3.2f - row * 2.4f;
                PlacePropByHeight(bench, gt, $"Church_Pew_L_{row}", ChurchPos + new Vector3(-2.6f, 0.04f, zOff), 180f, playerHeight * 0.52f, addCollider: false, castShadows: false);
                PlacePropByHeight(bench, gt, $"Church_Pew_R_{row}", ChurchPos + new Vector3(2.6f, 0.04f, zOff), 180f, playerHeight * 0.52f, addCollider: false, castShadows: false);
            }
        }
        PlacePropByHeight(podium, gt, "Church_AltarPodium", ChurchPos + new Vector3(0f, 0.05f, -4.8f), 0f, playerHeight * 0.72f, addCollider: false, castShadows: false);
        PlacePropByHeight(cross, gt, "Church_AltarCross", ChurchPos + new Vector3(0f, 0.05f, -6.2f), 0f, playerHeight * 1.85f, addCollider: false, castShadows: false);

        // 1 optimized realtime Point Light (no shadows) illuminating the grand church nave & porch
        AddOptimizedPointLight(gt, "Church_SanctuaryLight", ChurchPos + new Vector3(0f, 4.4f, 1.5f), new Color(1.0f, 0.68f, 0.34f), 2.4f, 18f);

        // Cross Arch & decorative iron lampposts framing the South approach & East/West graveyard arch
        PlacePropByHeight(crossArch, gt, "Church_FrontCrossArch", ChurchPos + new Vector3(0f, 0f, 13.8f), 0f, playerHeight * 2.25f, addCollider: false, castShadows: true);
        PlaceEmissiveLampost(lampost, gt, "Church_Lamp_L", ChurchPos + new Vector3(-4.2f, 0f, 13.2f), 0f, playerHeight * 2.2f);
        PlaceEmissiveLampost(lampost, gt, "Church_Lamp_R", ChurchPos + new Vector3(4.2f, 0f, 13.2f), 0f, playerHeight * 2.2f);

        CreateBuildingSign(gt, "Sign_Church", ChurchPos + new Vector3(-5.8f, 0f, 14.5f), 90f, "ST. JUDE'S CHURCH||BLACKWATER PARISH");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 2A. RUSTY PETE'S GUNSMITH (UNIQUE ENTERABLE WORKSHOP — PETE INSIDE!)
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildRustyPeteGunsmith(Transform parent, float playerHeight)
    {
        float yaw = RustyPeteYaw;
        GameObject root = BuildEnterableStoreShell(
            parent,
            "Building_RustyPete_Gunsmith",
            RustyPeteBuildingPos,
            yaw,
            StoreWidth,
            StoreDepth,
            StoreHeight,
            wallColor: new Color(0.18f, 0.16f, 0.15f, 1f),       // dark charred gunsmith timber
            trimColor: new Color(0.11f, 0.10f, 0.10f, 1f),       // soot-black wrought iron beams
            roofColor: new Color(0.14f, 0.15f, 0.17f, 1f),       // weathered corrugated iron slate
            floorColor: new Color(0.20f, 0.15f, 0.11f, 1f),      // oil-stained workshop planks
            accentColor: new Color(0.42f, 0.16f, 0.10f, 1f),     // rust-red foundry fascia trim
            fasciaTitle: "RUSTY PETE'S GUNSMITH",
            fasciaSubtitle: "RIFLES • AMMO • UPGRADES");

        Transform rt = root.transform;

        // Exterior corrugated awning & gunsmith workshop yard props (local +Z = front door!)
        GameObject awning = LoadTownPrefab("Shop_Cover_02", "Assets/SyntyStudios/PolygonCity/Prefabs/Buildings/SM_Bld_Shop_Cover_02.prefab");
        PlaceLocalProp(awning, rt, "Gunsmith_Awning", new Vector3(0f, 3.25f, StoreDepth * 0.5f + 0.85f), 0f, 1.0f, addCollider: false, castShadows: false);

        GameObject crate = LoadTownPrefab("Prop_Crate", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Crate_01.prefab");
        GameObject barrel = LoadTownPrefab("Prop_Barrel", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Barrel_01.prefab");
        GameObject logpile = LoadTownPrefab("Prop_Logpile", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Logpile_01.prefab");
        GameObject shopSign = LoadTownPrefab("Prop_ShopSign", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_ShopSign_01.prefab");
        GameObject lampost = LoadTownPrefab("Prop_Lampost", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Lampost_01.prefab");

        PlaceLocalProp(crate, rt, "Ext_AmmoCrate_L", new Vector3(-3.6f, 0f, StoreDepth * 0.5f + 1.1f), 14f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalProp(barrel, rt, "Ext_PowderBarrel_R", new Vector3(3.6f, 0f, StoreDepth * 0.5f + 1.1f), 0f, playerHeight * 0.58f, addCollider: true, castShadows: false);
        PlaceLocalProp(logpile, rt, "Ext_ForgeLogs", new Vector3(StoreWidth * 0.5f + 1.1f, 0f, -1.0f), 90f, playerHeight * 0.62f, addCollider: true, castShadows: false);
        PlaceLocalProp(shopSign, rt, "Ext_GunsmithSign", new Vector3(-4.2f, 0f, StoreDepth * 0.5f + 2.2f), 0f, playerHeight * 1.65f, addCollider: false, castShadows: false);
        PlaceLocalEmissiveLampost(lampost, rt, "Ext_Lamp", new Vector3(4.1f, 0f, StoreDepth * 0.5f + 2.2f), 0f, playerHeight * 2.0f);

        // ── UNIQUE GUNSMITH INTERIOR (walkable! Pete stands at local z = -1.85 behind counter at z = -0.65) ──
        GameObject desk = LoadTownPrefab("Shop_Desk_01", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Desk_01.prefab");
        GameObject shelf1 = LoadTownPrefab("Shop_Shelf_01", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_01.prefab");
        GameObject shelf2 = LoadTownPrefab("Shop_Shelf_02", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_02.prefab");
        GameObject brazier = LoadTownPrefab("Prop_Brazier", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Brazier_01.prefab");
        GameObject carpet = LoadTownPrefab("Cabin_Carpet", "Assets/FurnishedCabin/Prefabs/PFB_Carpet.prefab");
        GameObject rifle2 = LoadTownPrefab("Gun_Rifle_02", "Assets/LowPolyWeapons_LITE/Prefabs/Weapon_02.prefab");
        GameObject rifle1 = LoadTownPrefab("Gun_Rifle_01", "Assets/LowPolyWeapons_LITE/Prefabs/Weapon_01.prefab");
        GameObject knife = LoadTownPrefab("Gun_Knife_01", "Assets/LowPolyWeapons_LITE/Prefabs/Knife_01.prefab");
        GameObject ammo1 = LoadTownPrefab("Gun_Ammo_01", "Assets/LowPolyWeapons_LITE/Prefabs/BulletLite_01.prefab");
        GameObject ammo2 = LoadTownPrefab("Gun_Ammo_02", "Assets/LowPolyWeapons_LITE/Prefabs/BulletLite_02.prefab");

        // Gunsmith Counter across center-back (Pete stands behind it at z = -1.85 facing +Z doorway)
        PlaceLocalProp(desk, rt, "Int_GunCounter", new Vector3(0f, 0.03f, -0.55f), 0f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalProp(carpet, rt, "Int_WorkshopRug", new Vector3(0f, 0.035f, 1.9f), 0f, 0.06f, addCollider: false, castShadows: false, uniformScaleOverride: 1.15f);

        // Wall weapon & ammo shelves along Left (-X), Right (+X), and Back (-Z) walls
        PlaceLocalProp(shelf1, rt, "Int_GunRack_BackL", new Vector3(-2.8f, 0.03f, -3.95f), 0f, playerHeight * 1.15f, addCollider: true, castShadows: false);
        PlaceLocalProp(shelf2, rt, "Int_GunRack_BackR", new Vector3(2.8f, 0.03f, -3.95f), 0f, playerHeight * 1.15f, addCollider: true, castShadows: false);
        PlaceLocalProp(shelf1, rt, "Int_WeaponShelf_Left", new Vector3(-4.55f, 0.03f, 0.4f), 90f, playerHeight * 1.15f, addCollider: true, castShadows: false);
        PlaceLocalProp(shelf2, rt, "Int_WeaponShelf_Right", new Vector3(4.55f, 0.03f, 0.4f), -90f, playerHeight * 1.15f, addCollider: true, castShadows: false);

        // Real LowPolyWeapons_LITE rifles, knives & ammo displayed on counter and back gun wall!
        PlaceLocalWeaponDisplay(rifle2, rt, "Display_HuntingRifle_Wall1", new Vector3(-1.3f, 2.05f, -4.35f), Quaternion.Euler(0f, 0f, 0f), 1.35f);
        PlaceLocalWeaponDisplay(rifle1, rt, "Display_Shotgun_Wall2", new Vector3(1.3f, 2.05f, -4.35f), Quaternion.Euler(0f, 0f, 0f), 1.35f);
        PlaceLocalWeaponDisplay(rifle2, rt, "Display_CounterRifle", new Vector3(0.45f, 1.08f, -0.55f), Quaternion.Euler(0f, 75f, 90f), 1.0f);
        PlaceLocalWeaponDisplay(knife, rt, "Display_CounterKnife", new Vector3(-0.65f, 1.06f, -0.45f), Quaternion.Euler(90f, 25f, 0f), 1.25f);
        PlaceLocalWeaponDisplay(ammo1, rt, "Display_AmmoRow_1", new Vector3(-0.25f, 1.04f, -0.35f), Quaternion.identity, 2.6f);
        PlaceLocalWeaponDisplay(ammo2, rt, "Display_AmmoRow_2", new Vector3(-0.08f, 1.04f, -0.35f), Quaternion.identity, 2.6f);

        // Glowing Forge Brazier + ammo crates & powder barrels in corners
        PlaceLocalProp(brazier, rt, "Int_ForgeBrazier", new Vector3(-3.8f, 0.03f, -2.6f), 0f, playerHeight * 0.72f, addCollider: true, castShadows: false);
        PlaceLocalProp(crate, rt, "Int_AmmoCrate_R", new Vector3(3.7f, 0.03f, -2.5f), 20f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalProp(barrel, rt, "Int_PowderBarrel_L", new Vector3(-3.9f, 0.03f, 2.8f), 0f, playerHeight * 0.56f, addCollider: true, castShadows: false);

        // 1 warm forge/workshop overhead Point Light (no shadows for high FPS)
        AddOptimizedPointLight(rt, "Gunsmith_InteriorLight", new Vector3(0f, 3.35f, 0.2f), new Color(1.0f, 0.64f, 0.28f), 2.5f, 13f);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 2B. BARNABY'S STORE (UNIQUE ENTERABLE GENERAL STORE — BARNABY INSIDE!)
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildBarnabyStore(Transform parent, float playerHeight)
    {
        float yaw = BarnabyStoreYaw;
        GameObject root = BuildEnterableStoreShell(
            parent,
            "Building_Barnaby_Store",
            BarnabyStorePos,
            yaw,
            StoreWidth,
            StoreDepth,
            StoreHeight,
            wallColor: new Color(0.16f, 0.21f, 0.25f, 1f),       // weathered coastal slate-blue clapboard
            trimColor: new Color(0.28f, 0.21f, 0.14f, 1f),       // warm driftwood timber trim
            roofColor: new Color(0.22f, 0.14f, 0.12f, 1f),       // faded barn-red coastal shingles
            floorColor: new Color(0.26f, 0.19f, 0.13f, 1f),      // warm aged floorboards
            accentColor: new Color(0.16f, 0.36f, 0.28f, 1f),     // apothecary/provisions emerald trim
            fasciaTitle: "BARNABY'S STORE",
            fasciaSubtitle: "FISH BUYER • SANITY PILLS • PERKS");

        Transform rt = root.transform;

        // Exterior striped general-store awning + coastal fish market barrels & sacks
        GameObject awning = LoadTownPrefab("Shop_Cover_01", "Assets/SyntyStudios/PolygonCity/Prefabs/Buildings/SM_Bld_Shop_Cover_01.prefab");
        PlaceLocalProp(awning, rt, "Store_Awning", new Vector3(0f, 3.25f, StoreDepth * 0.5f + 0.85f), 0f, 1.0f, addCollider: false, castShadows: false);

        GameObject barrel = LoadTownPrefab("Prop_Barrel", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Barrel_01.prefab");
        GameObject crate = LoadTownPrefab("Prop_Crate", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Crate_01.prefab");
        GameObject sack = LoadTownPrefab("Prop_Sack", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Sack_01.prefab");
        GameObject shopSign = LoadTownPrefab("Prop_ShopSign", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_ShopSign_01.prefab");
        GameObject lampost = LoadTownPrefab("Prop_Lampost", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Lampost_01.prefab");

        PlaceLocalProp(barrel, rt, "Ext_FishBarrel_L1", new Vector3(-3.5f, 0f, StoreDepth * 0.5f + 1.1f), 0f, playerHeight * 0.58f, addCollider: true, castShadows: false);
        PlaceLocalProp(barrel, rt, "Ext_FishBarrel_L2", new Vector3(-4.3f, 0f, StoreDepth * 0.5f + 0.5f), 25f, playerHeight * 0.55f, addCollider: true, castShadows: false);
        PlaceLocalProp(crate, rt, "Ext_FishCrate_R", new Vector3(3.6f, 0f, StoreDepth * 0.5f + 1.1f), -18f, playerHeight * 0.54f, addCollider: true, castShadows: false);
        PlaceLocalProp(sack, rt, "Ext_SaltSack", new Vector3(2.8f, 0f, StoreDepth * 0.5f + 1.3f), 32f, playerHeight * 0.44f, addCollider: false, castShadows: false);
        PlaceLocalProp(shopSign, rt, "Ext_StoreSign", new Vector3(4.3f, 0f, StoreDepth * 0.5f + 2.2f), 0f, playerHeight * 1.65f, addCollider: false, castShadows: false);
        PlaceLocalEmissiveLampost(lampost, rt, "Ext_Lamp", new Vector3(-4.2f, 0f, StoreDepth * 0.5f + 2.2f), 0f, playerHeight * 2.0f);

        // ── UNIQUE GENERAL STORE INTERIOR (walkable! Barnaby stands at local z = -1.85 behind counter at z = -0.55) ──
        GameObject desk = LoadTownPrefab("Shop_Desk_02", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Desk_02.prefab");
        GameObject display1 = LoadTownPrefab("Shop_Display_01", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Display_01.prefab");
        GameObject display2 = LoadTownPrefab("Shop_Display_02", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Display_02.prefab");
        GameObject shelf3 = LoadTownPrefab("Shop_Shelf_03", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_03.prefab");
        GameObject basket = LoadTownPrefab("Prop_Basket", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Basket_01.prefab");
        GameObject chest = LoadTownPrefab("Prop_Chest", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Chest_01.prefab");
        GameObject cheese = LoadTownPrefab("Prop_Cheese", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Cheese_01.prefab");
        GameObject pot = LoadTownPrefab("Prop_Pot", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Pot_01.prefab");
        GameObject carpet = LoadTownPrefab("Cabin_Carpet", "Assets/FurnishedCabin/Prefabs/PFB_Carpet.prefab");

        PlaceLocalProp(desk, rt, "Int_StoreCounter", new Vector3(0f, 0.03f, -0.55f), 0f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalProp(carpet, rt, "Int_StoreRug", new Vector3(0f, 0.035f, 1.9f), 0f, 0.06f, addCollider: false, castShadows: false, uniformScaleOverride: 1.15f);

        // Display cases & stocked general-store shelves along walls
        PlaceLocalProp(display1, rt, "Int_Display_Left", new Vector3(-4.25f, 0.03f, 0.6f), 90f, playerHeight * 0.85f, addCollider: true, castShadows: false);
        PlaceLocalProp(display2, rt, "Int_Display_Right", new Vector3(4.25f, 0.03f, 0.6f), -90f, playerHeight * 0.85f, addCollider: true, castShadows: false);
        PlaceLocalProp(shelf3, rt, "Int_BackShelf_L", new Vector3(-2.7f, 0.03f, -3.95f), 0f, playerHeight * 1.15f, addCollider: true, castShadows: false);
        PlaceLocalProp(shelf3, rt, "Int_BackShelf_R", new Vector3(2.7f, 0.03f, -3.95f), 0f, playerHeight * 1.15f, addCollider: true, castShadows: false);

        // Provisions, baskets, chests & glowing Sanity/HP pill jars on the counter
        PlaceLocalProp(basket, rt, "Int_FishBasket", new Vector3(-3.6f, 0.03f, 2.9f), 20f, playerHeight * 0.45f, addCollider: false, castShadows: false);
        PlaceLocalProp(sack, rt, "Int_FlourSack", new Vector3(3.6f, 0.03f, 2.8f), -25f, playerHeight * 0.45f, addCollider: false, castShadows: false);
        PlaceLocalProp(chest, rt, "Int_SupplyChest", new Vector3(-3.8f, 0.03f, -2.5f), 15f, playerHeight * 0.48f, addCollider: true, castShadows: false);
        PlaceLocalProp(cheese, rt, "Int_Cheese", new Vector3(-0.72f, 1.05f, -0.52f), 12f, playerHeight * 0.16f, addCollider: false, castShadows: false);
        PlaceLocalProp(pot, rt, "Int_TonicPot", new Vector3(0.75f, 1.05f, -0.52f), 0f, playerHeight * 0.22f, addCollider: false, castShadows: false);

        // Iconic Sanity Pill (emerald) & HP Pill (crimson) apothecary jars on Barnaby's counter
        CreateCounterJar(rt, "Counter_SanityPillJar", new Vector3(0.32f, 1.14f, -0.45f), new Color(0.24f, 0.82f, 0.52f, 1f));
        CreateCounterJar(rt, "Counter_HpPillJar", new Vector3(0.08f, 1.14f, -0.45f), new Color(0.86f, 0.24f, 0.24f, 1f));

        // 1 warm general-store interior Point Light (no shadows)
        AddOptimizedPointLight(rt, "Store_InteriorLight", new Vector3(0f, 3.35f, 0.2f), new Color(1.0f, 0.82f, 0.52f), 2.5f, 13f);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 2C. VANCE'S HARBOR OFFICE (UNIQUE ENTERABLE MARITIME OFFICE)
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildVanceHarborOffice(Transform parent, float playerHeight)
    {
        float yaw = VanceOfficeYaw;
        GameObject root = BuildEnterableStoreShell(
            parent,
            "Building_Vance_HarborOffice",
            VanceOfficePos,
            yaw,
            OfficeWidth,
            OfficeDepth,
            OfficeHeight,
            wallColor: new Color(0.18f, 0.20f, 0.17f, 1f),       // maritime dark-olive timber siding
            trimColor: new Color(0.24f, 0.19f, 0.13f, 1f),       // weathered oak corner posts
            roofColor: new Color(0.13f, 0.15f, 0.18f, 1f),       // dark slate harbor roof
            floorColor: new Color(0.22f, 0.17f, 0.12f, 1f),      // waxed maritime planks
            accentColor: new Color(0.54f, 0.42f, 0.18f, 1f),     // harbor master brass fascia trim
            fasciaTitle: "VANCE'S HARBOR OFFICE",
            fasciaSubtitle: "HARBOR MASTER • PORT LOGS & QUOTAS");

        Transform rt = root.transform;

        // Exterior nautical props (rowboat beside office, cargo crates, mooring barrels)
        GameObject rowboat = LoadTownPrefab("Prop_Rowboat", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Rowboat_01.prefab");
        GameObject crate = LoadTownPrefab("Prop_Crate", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Crate_01.prefab");
        GameObject barrel = LoadTownPrefab("Prop_Barrel", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Barrel_01.prefab");
        GameObject lampost = LoadTownPrefab("Prop_Lampost", "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Lampost_01.prefab");

        PlaceLocalProp(rowboat, rt, "Ext_HarborRowboat", new Vector3(-OfficeWidth * 0.5f - 1.85f, 0f, 0.6f), 8f, playerHeight * 0.55f, addCollider: true, castShadows: false);
        PlaceLocalProp(crate, rt, "Ext_CargoCrate", new Vector3(3.4f, 0f, OfficeDepth * 0.5f + 1.0f), 12f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalProp(barrel, rt, "Ext_RopeBarrel", new Vector3(-3.3f, 0f, OfficeDepth * 0.5f + 1.0f), 0f, playerHeight * 0.56f, addCollider: true, castShadows: false);
        PlaceLocalEmissiveLampost(lampost, rt, "Ext_Lamp", new Vector3(3.9f, 0f, OfficeDepth * 0.5f + 2.1f), 0f, playerHeight * 2.0f);

        // ── UNIQUE HARBOR MASTER OFFICE INTERIOR (walkable!) ──
        GameObject table = LoadTownPrefab("Cabin_Table", "Assets/FurnishedCabin/Prefabs/PFB_DiningTable.prefab");
        GameObject chair = LoadTownPrefab("Cabin_Chair", "Assets/FurnishedCabin/Prefabs/PFB_DiningChair.prefab");
        GameObject shopChair = LoadTownPrefab("Shop_Chair_01", "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Chair_01.prefab");
        GameObject drawers = LoadTownPrefab("Cabin_Drawers", "Assets/FurnishedCabin/Prefabs/PFB_ChestOfDraws.prefab");
        GameObject lamp = LoadTownPrefab("Cabin_Lamp", "Assets/FurnishedCabin/Prefabs/PFB_Lamp.prefab");
        GameObject carpet = LoadTownPrefab("Cabin_Carpet", "Assets/FurnishedCabin/Prefabs/PFB_Carpet.prefab");
        GameObject book = LoadTownPrefab("Prop_Book", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Book_01.prefab");
        GameObject scroll = LoadTownPrefab("Prop_Scroll", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Scroll_01.prefab");

        PlaceLocalProp(table, rt, "Int_HarborDesk", new Vector3(0f, 0.03f, -1.25f), 0f, playerHeight * 0.48f, addCollider: true, castShadows: false);
        PlaceLocalProp(chair, rt, "Int_DeskChair", new Vector3(0f, 0.03f, -2.35f), 0f, playerHeight * 0.56f, addCollider: false, castShadows: false);
        PlaceLocalProp(shopChair, rt, "Int_VisitorChair_L", new Vector3(-1.35f, 0.03f, 0.25f), 160f, playerHeight * 0.54f, addCollider: false, castShadows: false);
        PlaceLocalProp(drawers, rt, "Int_LogCabinet_L", new Vector3(-3.8f, 0.03f, -2.9f), 90f, playerHeight * 0.68f, addCollider: true, castShadows: false);
        PlaceLocalProp(drawers, rt, "Int_LogCabinet_R", new Vector3(3.8f, 0.03f, -2.9f), -90f, playerHeight * 0.68f, addCollider: true, castShadows: false);
        PlaceLocalProp(lamp, rt, "Int_DeskLamp", new Vector3(0.75f, 0.92f, -1.25f), 0f, playerHeight * 0.34f, addCollider: false, castShadows: false);
        PlaceLocalProp(book, rt, "Int_LedgerBook", new Vector3(-0.45f, 0.92f, -1.15f), 18f, playerHeight * 0.14f, addCollider: false, castShadows: false);
        PlaceLocalProp(scroll, rt, "Int_SeaChart", new Vector3(0.10f, 0.92f, -1.30f), -22f, playerHeight * 0.12f, addCollider: false, castShadows: false);
        PlaceLocalProp(carpet, rt, "Int_OfficeRug", new Vector3(0f, 0.035f, 1.35f), 0f, 0.06f, addCollider: false, castShadows: false, uniformScaleOverride: 1.05f);

        // Wall-mounted Blackwater Port Quota Notice Board on back wall
        CreateInteriorWallBoard(rt, "Int_PortLogBoard", new Vector3(0f, 2.25f, -OfficeDepth * 0.5f + 0.18f),
            "BLACKWATER PORT LOG\n<size=68%>Daily Catch Quotas • Harbor Manifest\nReport to Foreman Vance at the Pier</size>");

        // 1 warm desk/ceiling interior Point Light (no shadows)
        AddOptimizedPointLight(rt, "Office_InteriorLight", new Vector3(0f, 3.25f, -0.3f), new Color(1.0f, 0.78f, 0.44f), 2.3f, 12.5f);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ENTERABLE BUILDING SHELL CONSTRUCTOR (GUARANTEED OPEN FRONT DOOR AT +Z!)
    // ─────────────────────────────────────────────────────────────────────────

    private static GameObject BuildEnterableStoreShell(
        Transform parent,
        string name,
        Vector3 worldPos,
        float facingYaw,
        float width,
        float depth,
        float wallHeight,
        Color wallColor,
        Color trimColor,
        Color roofColor,
        Color floorColor,
        Color accentColor,
        string fasciaTitle,
        string fasciaSubtitle)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, facingYaw, 0f));
        Transform rt = root.transform;

        Material wallMat = GetOrCreateColorMaterial(name + "_Wall_Mat", wallColor, smoothness: 0.14f);
        Material trimMat = GetOrCreateColorMaterial(name + "_Trim_Mat", trimColor, smoothness: 0.18f);
        Material roofMat = GetOrCreateColorMaterial(name + "_Roof_Mat", roofColor, smoothness: 0.16f);
        Material floorMat = GetOrCreateColorMaterial(name + "_Floor_Mat", floorColor, smoothness: 0.20f);
        Material accentMat = GetOrCreateColorMaterial(name + "_Accent_Mat", accentColor, smoothness: 0.22f);
        Material windowGlowMat = GetOrCreateColorMaterial("Store_WindowGlow_Mat", new Color(0.95f, 0.72f, 0.36f, 1f), smoothness: 0.5f, emission: new Color(0.95f, 0.65f, 0.28f) * 1.15f);

        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        const float wallT = 0.28f;
        const float doorW = 2.65f; // Wide enough for player + 3rd-person orbit camera!
        const float doorH = 2.95f;

        // 1. Floor + Front Entry Porch (flush steppable y = 0.02m, solid collider)
        CreateShellBlock(rt, "Floor", new Vector3(0f, -0.04f, 0f), new Vector3(width + 0.2f, 0.12f, depth + 0.2f), floorMat, hasCollider: true, castShadows: false);
        CreateShellBlock(rt, "EntryPorch", new Vector3(0f, -0.045f, hd + 1.05f), new Vector3(width + 0.2f, 0.11f, 2.2f), trimMat, hasCollider: true, castShadows: false);

        // 2. Back, Left & Right Solid Exterior Walls
        CreateShellBlock(rt, "Wall_Back", new Vector3(0f, wallHeight * 0.5f, -hd), new Vector3(width, wallHeight, wallT), wallMat, hasCollider: true, castShadows: true);
        CreateShellBlock(rt, "Wall_Left", new Vector3(-hw, wallHeight * 0.5f, 0f), new Vector3(wallT, wallHeight, depth), wallMat, hasCollider: true, castShadows: true);
        CreateShellBlock(rt, "Wall_Right", new Vector3(hw, wallHeight * 0.5f, 0f), new Vector3(wallT, wallHeight, depth), wallMat, hasCollider: true, castShadows: true);

        // 3. Front Wall (+Z) WITH OPEN WALKABLE DOORWAY IN CENTER!
        float sidePanelW = (width - doorW) * 0.5f;
        CreateShellBlock(rt, "Wall_Front_L", new Vector3(-doorW * 0.5f - sidePanelW * 0.5f, wallHeight * 0.5f, hd), new Vector3(sidePanelW, wallHeight, wallT), wallMat, hasCollider: true, castShadows: true);
        CreateShellBlock(rt, "Wall_Front_R", new Vector3(doorW * 0.5f + sidePanelW * 0.5f, wallHeight * 0.5f, hd), new Vector3(sidePanelW, wallHeight, wallT), wallMat, hasCollider: true, castShadows: true);
        float lintelH = wallHeight - doorH;
        CreateShellBlock(rt, "Wall_Front_Header", new Vector3(0f, doorH + lintelH * 0.5f, hd), new Vector3(doorW + 0.1f, lintelH, wallT), wallMat, hasCollider: true, castShadows: true);

        // Timber Doorframe Jambs + Accent Fascia Beam directly above the Front Door
        CreateShellBlock(rt, "DoorJamb_L", new Vector3(-doorW * 0.5f, doorH * 0.5f, hd + 0.04f), new Vector3(0.20f, doorH, 0.36f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "DoorJamb_R", new Vector3(doorW * 0.5f, doorH * 0.5f, hd + 0.04f), new Vector3(0.20f, doorH, 0.36f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "DoorHeaderBeam", new Vector3(0f, doorH + 0.12f, hd + 0.06f), new Vector3(doorW + 0.5f, 0.24f, 0.38f), trimMat, hasCollider: false, castShadows: false);

        // Front Storefront Windows flanking the doorway + Side Windows
        CreateFramedWindow(rt, "FrontWindow_L", new Vector3(-doorW * 0.5f - sidePanelW * 0.5f, 1.95f, hd + 0.15f), 0f, 1.75f, 1.35f, trimMat, windowGlowMat);
        CreateFramedWindow(rt, "FrontWindow_R", new Vector3(doorW * 0.5f + sidePanelW * 0.5f, 1.95f, hd + 0.15f), 0f, 1.75f, 1.35f, trimMat, windowGlowMat);
        CreateFramedWindow(rt, "SideWindow_L", new Vector3(-hw - 0.15f, 2.0f, 0f), 90f, 1.85f, 1.35f, trimMat, windowGlowMat);
        CreateFramedWindow(rt, "SideWindow_R", new Vector3(hw + 0.15f, 2.0f, 0f), -90f, 1.85f, 1.35f, trimMat, windowGlowMat);

        // Corner Timber Pilasters + Front Porch Posts
        CreateShellBlock(rt, "CornerPost_FL", new Vector3(-hw, wallHeight * 0.5f, hd), new Vector3(0.38f, wallHeight, 0.38f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "CornerPost_FR", new Vector3(hw, wallHeight * 0.5f, hd), new Vector3(0.38f, wallHeight, 0.38f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "CornerPost_BL", new Vector3(-hw, wallHeight * 0.5f, -hd), new Vector3(0.38f, wallHeight, 0.38f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "CornerPost_BR", new Vector3(hw, wallHeight * 0.5f, -hd), new Vector3(0.38f, wallHeight, 0.38f), trimMat, hasCollider: false, castShadows: false);
        CreateShellBlock(rt, "PorchPost_L", new Vector3(-hw + 0.3f, wallHeight * 0.44f, hd + 1.85f), new Vector3(0.22f, wallHeight * 0.88f, 0.22f), trimMat, hasCollider: true, castShadows: false);
        CreateShellBlock(rt, "PorchPost_R", new Vector3(hw - 0.3f, wallHeight * 0.44f, hd + 1.85f), new Vector3(0.22f, wallHeight * 0.88f, 0.22f), trimMat, hasCollider: true, castShadows: false);

        // 4. Flat Interior Ceiling + Pitched Gabled Overhanging Roof (clean low-poly timber roof)
        CreateShellBlock(rt, "Ceiling", new Vector3(0f, wallHeight + 0.08f, 0f), new Vector3(width + 0.4f, 0.18f, depth + 0.4f), trimMat, hasCollider: false, castShadows: true);
        float roofSlopeW = hw + 1.35f;
        float roofLenZ = depth + 3.2f;
        GameObject slopeL = CreateShellBlock(rt, "Roof_SlopeL", new Vector3(-hw * 0.52f, wallHeight + 0.95f, 0.6f), new Vector3(roofSlopeW, 0.22f, roofLenZ), roofMat, hasCollider: false, castShadows: true);
        slopeL.transform.localRotation = Quaternion.Euler(0f, 0f, 24f);
        GameObject slopeR = CreateShellBlock(rt, "Roof_SlopeR", new Vector3(hw * 0.52f, wallHeight + 0.95f, 0.6f), new Vector3(roofSlopeW, 0.22f, roofLenZ), roofMat, hasCollider: false, castShadows: true);
        slopeR.transform.localRotation = Quaternion.Euler(0f, 0f, -24f);
        CreateShellBlock(rt, "Roof_Ridge", new Vector3(0f, wallHeight + 2.02f, 0.6f), new Vector3(0.45f, 0.38f, roofLenZ + 0.15f), trimMat, hasCollider: false, castShadows: false);

        // 5. Bold Storefront Fascia Signboard mounted right above the Front Doorway (facing +Z road!)
        CreateShellBlock(rt, "FasciaBacking", new Vector3(0f, wallHeight + 0.35f, hd + 2.02f), new Vector3(width * 0.72f, 1.15f, 0.18f), accentMat, hasCollider: false, castShadows: false);
        GameObject signTxtObj = new GameObject("FasciaSignText");
        signTxtObj.transform.SetParent(rt, false);
        signTxtObj.transform.localPosition = new Vector3(0f, wallHeight + 0.36f, hd + 2.13f);
        signTxtObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Faces outward along +Z!
        TextMeshPro tmp = signTxtObj.AddComponent<TextMeshPro>();
        tmp.text = $"{fasciaTitle}\n<size=56%>{fasciaSubtitle}</size>";
        tmp.fontSize = 3.2f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.96f, 0.92f, 0.82f, 0.98f);
        tmp.rectTransform.sizeDelta = new Vector2(width * 0.68f, 1.05f);

        return root;
    }

    private static void CreateFramedWindow(Transform parent, string name, Vector3 localPos, float yaw, float w, float h, Material frameMat, Material glassMat)
    {
        GameObject win = new GameObject(name);
        win.transform.SetParent(parent, false);
        win.transform.localPosition = localPos;
        win.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        CreateShellBlock(win.transform, "Frame", Vector3.zero, new Vector3(w + 0.22f, h + 0.22f, 0.08f), frameMat, hasCollider: false, castShadows: false);
        CreateShellBlock(win.transform, "Glass", new Vector3(0f, 0f, 0.03f), new Vector3(w, h, 0.05f), glassMat, hasCollider: false, castShadows: false);
        CreateShellBlock(win.transform, "MullionV", new Vector3(0f, 0f, 0.06f), new Vector3(0.08f, h, 0.04f), frameMat, hasCollider: false, castShadows: false);
        CreateShellBlock(win.transform, "MullionH", new Vector3(0f, 0f, 0.06f), new Vector3(w, 0.08f, 0.04f), frameMat, hasCollider: false, castShadows: false);
    }

    private static void CreateCounterJar(Transform parent, string name, Vector3 localPos, Color color)
    {
        GameObject jar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        jar.name = name;
        jar.transform.SetParent(parent, false);
        jar.transform.localPosition = localPos;
        jar.transform.localScale = new Vector3(0.18f, 0.16f, 0.18f);
        StripColliders(jar);
        SetMaterial(jar, GetOrCreateColorMaterial(name + "_Mat", color, smoothness: 0.65f, emission: color * 0.65f), castShadows: false);
    }

    private static void CreateInteriorWallBoard(Transform parent, string name, Vector3 localPos, string text)
    {
        Material boardMat = GetOrCreateColorMaterial("Office_WallBoard_Mat", new Color(0.10f, 0.09f, 0.08f, 1f), smoothness: 0.12f);
        CreateShellBlock(parent, name, localPos, new Vector3(2.8f, 1.35f, 0.08f), boardMat, hasCollider: false, castShadows: false);

        GameObject txtObj = new GameObject(name + "_Text");
        txtObj.transform.SetParent(parent, false);
        txtObj.transform.localPosition = localPos + new Vector3(0f, 0f, 0.06f);
        txtObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        TextMeshPro tmp = txtObj.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = 2.0f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.94f, 0.89f, 0.78f, 0.95f);
        tmp.rectTransform.sizeDelta = new Vector2(2.6f, 1.2f);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 3. PROP HOUSES 1-3 (PROPERLY ORIENTED TOWARD CONNECTING ROADS)
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildPropHouses(Transform parent, float playerHeight)
    {
        GameObject group = new GameObject("Town_PropHouses");
        group.transform.SetParent(parent, false);
        Transform gt = group.transform;

        GameObject fence = LoadTownPrefab("Village_Fence", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Fence_01.prefab");
        GameObject well = LoadTownPrefab("Village_Well", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Well_01.prefab");
        GameObject cart = LoadTownPrefab("Prop_Cart", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Cart_01.prefab");
        GameObject logpile = LoadTownPrefab("Prop_Logpile", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Logpile_01.prefab");
        GameObject crate = LoadTownPrefab("Prop_Crate", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Crate_01.prefab");
        GameObject barrel = LoadTownPrefab("Prop_Barrel", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Barrel_01.prefab");

        // PROP HOUSE 1 (North-Central Clearing — faces South toward village crossroads)
        GameObject ph1 = new GameObject("PropHouse_1_NorthCentral");
        ph1.transform.SetParent(gt, false);
        CreateGroundPad(ph1.transform, "PropHouse1_Pad", PropHouse1Pos, 13.5f, 13.0f, new Color(0.14f, 0.13f, 0.11f, 1f));
        GameObject ph1Prefab = LoadTownPrefab("Village_02", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_02.prefab");
        PlaceBuildingGrounded(ph1Prefab, ph1.transform, "PropHouse_1_Mesh", PropHouse1Pos, yaw: 0f, targetHeight: playerHeight * 2.85f, maxFootprint: 10.5f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: true);
        PlacePropByHeight(well, ph1.transform, "Town_VillageWell", PropHouse1Pos + new Vector3(6.8f, 0f, 4.4f), 20f, playerHeight * 1.35f, addCollider: true, castShadows: false);
        PlacePropByHeight(fence, ph1.transform, "PH1_Fence_1", PropHouse1Pos + new Vector3(-5.8f, 0f, 4.2f), 90f, playerHeight * 0.68f, addCollider: true, castShadows: false);

        // PROP HOUSE 2 (Northeast Corner — faces South-West toward Prop House 1 & town)
        GameObject ph2 = new GameObject("PropHouse_2_NortheastCorner");
        ph2.transform.SetParent(gt, false);
        CreateGroundPad(ph2.transform, "PropHouse2_Pad", PropHouse2Pos, 13.5f, 13.0f, new Color(0.14f, 0.13f, 0.11f, 1f));
        GameObject ph2Prefab = LoadTownPrefab("House_Apocalypse", "Assets/SyntyStudios/PolygonStarter/Prefabs/SM_PolygonApocalypse_Bld_House_01.prefab")
                            ?? LoadTownPrefab("Village_04", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_04.prefab");
        PlaceBuildingGrounded(ph2Prefab, ph2.transform, "PropHouse_2_Mesh", PropHouse2Pos, yaw: 35f, targetHeight: playerHeight * 2.95f, maxFootprint: 11.0f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: true);
        PlacePropByHeight(cart, ph2.transform, "PH2_Cart", PropHouse2Pos + new Vector3(6.2f, 0f, 4.4f), 38f, playerHeight * 0.88f, addCollider: true, castShadows: false);
        PlacePropByHeight(crate, ph2.transform, "PH2_Crate", PropHouse2Pos + new Vector3(-5.0f, 0f, 4.0f), -18f, playerHeight * 0.55f, addCollider: true, castShadows: false);

        // PROP HOUSE 3 (East Forest Edge — faces West toward Barnaby's Store)
        GameObject ph3 = new GameObject("PropHouse_3_EastForestEdge");
        ph3.transform.SetParent(gt, false);
        CreateGroundPad(ph3.transform, "PropHouse3_Pad", PropHouse3Pos, 12.5f, 12.0f, new Color(0.13f, 0.12f, 0.11f, 1f));
        GameObject ph3Prefab = LoadTownPrefab("Village_06", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_06.prefab");
        PlaceBuildingGrounded(ph3Prefab, ph3.transform, "PropHouse_3_Mesh", PropHouse3Pos, yaw: 75f, targetHeight: playerHeight * 2.65f, maxFootprint: 10.0f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: true);
        PlacePropByHeight(logpile, ph3.transform, "PH3_Logpile", PropHouse3Pos + new Vector3(5.2f, 0f, -2.5f), 15f, playerHeight * 0.62f, addCollider: true, castShadows: false);
        PlacePropByHeight(barrel, ph3.transform, "PH3_Barrel", PropHouse3Pos + new Vector3(4.8f, 0f, 3.6f), 0f, playerHeight * 0.55f, addCollider: true, castShadows: false);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 4. DENSE DARK TREES NEAR CHURCH & GRAVEYARD + OPTIMIZED MAP CLUSTERS
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildMapForestAndChurchWoods(Transform parent, float playerHeight)
    {
        GameObject forestRoot = new GameObject("Blackwater_MapForests");
        forestRoot.transform.SetParent(parent, false);
        Transform fr = forestRoot.transform;

        // Cohesive dark Synty conifers & twisted trees ONLY (shared single material -> fast batching & no bright mint-green mismatch!)
        GameObject[] darkPines = LoadTownPrefabArray(new[]
        {
            ("Adv_Pine_01", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_01.prefab"),
            ("Adv_Pine_02", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_02.prefab"),
            ("Adv_Pine_03", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_03.prefab"),
            ("Adv_Pine_04", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_04.prefab"),
        });

        GameObject[] spookyTrees = LoadTownPrefabArray(new[]
        {
            ("Adv_TreeDead_01",    "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_01.prefab"),
            ("Adv_TreeDead_02",    "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_02.prefab"),
            ("Knights_Twisted_01", "Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_01.prefab"),
            ("Knights_Twisted_02", "Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_02.prefab"),
        });

        GameObject[] bushes = LoadTownPrefabArray(new[]
        {
            ("Adv_Bush_01", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_Bush_01.prefab"),
            ("Adv_Bush_02", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_Bush_02.prefab"),
        });

        if (darkPines.Length == 0) return;

        var rng = new System.Random(198706);

        // ── A. DENSE TREES AROUND THE BIGGER CHURCH (78, -92) & ADJACENT GRAVE (118, -92) ──
        GameObject churchWoods = new GameObject("Church_DenseWoods");
        churchWoods.transform.SetParent(fr, false);

        int churchTreeCount = 0;
        for (int attempt = 0; attempt < 360 && churchTreeCount < 76; attempt++)
        {
            // Dense band wrapping around Church (78, -92) and extending across Graveyard (118, -92)
            bool aroundChurch = rng.NextDouble() < 0.72;
            Vector3 anchor = aroundChurch ? ChurchPos : GravePos;
            float minR = aroundChurch ? 15.5f : 11.5f;
            float maxR = aroundChurch ? 33.0f : 26.0f;

            float angleRad = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float r = minR + Mathf.Pow((float)rng.NextDouble(), 0.82f) * (maxR - minR);
            float x = anchor.x + Mathf.Cos(angleRad) * r;
            float z = anchor.z + Mathf.Sin(angleRad) * r;

            // Keep Church footprint, Graveyard fenced plot, and connecting trails open
            if (HorizontalDistSq(x, z, ChurchPos.x, ChurchPos.z) < 15.2f * 15.2f) continue;
            Bounds graveBounds = PSXGraveyardBuilder.GetGraveyardWorldBounds(3.5f);
            if (x > graveBounds.min.x && x < graveBounds.max.x && z > graveBounds.min.z && z < graveBounds.max.z) continue;
            if (IsNearSegment(x, z, ChurchPos.x, ChurchPos.z, GravePos.x, GravePos.z, 4.8f)) continue;
            if (IsNearSegment(x, z, ChurchFrontApproachPos.x, ChurchFrontApproachPos.z, RustyPeteDoorThreshold.x, RustyPeteDoorThreshold.z, 4.6f)) continue;
            if (IsNearSegment(x, z, ChurchFrontApproachPos.x, ChurchFrontApproachPos.z, VanceOfficeDoorThreshold.x, VanceOfficeDoorThreshold.z, 4.6f)) continue;
            if (IsNearSegment(x, z, ChurchFrontApproachPos.x, ChurchFrontApproachPos.z, PropHouse1Pos.x, PropHouse1Pos.z + 6f, 4.5f)) continue;
            if (IsWithinRect(x, z, RustyPeteBuildingPos, 11.5f, 11.5f)) continue;

            bool useSpooky = spookyTrees.Length > 0 && rng.NextDouble() < 0.24;
            GameObject prefab = useSpooky
                ? spookyTrees[rng.Next(spookyTrees.Length)]
                : darkPines[rng.Next(darkPines.Length)];

            float targetH = useSpooky
                ? playerHeight * (3.8f + (float)rng.NextDouble() * 2.2f)
                : playerHeight * (4.6f + (float)rng.NextDouble() * 3.4f);

            // Cast shadows only on closer hero trees for optimal FPS
            bool castShadows = churchTreeCount < 32;
            PlacePropByHeight(prefab, churchWoods.transform, $"ChurchTree_{churchTreeCount}", new Vector3(x, -0.04f, z), (float)(rng.NextDouble() * 360.0), targetH, addCollider: false, castShadows: castShadows);
            churchTreeCount++;
        }

        if (bushes.Length > 0)
        {
            int bushCount = 0;
            for (int attempt = 0; attempt < 90 && bushCount < 22; attempt++)
            {
                float angleRad = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float r = 15.2f + (float)(rng.NextDouble() * 14.0);
                float x = ChurchPos.x + Mathf.Cos(angleRad) * r;
                float z = ChurchPos.z + Mathf.Sin(angleRad) * r;
                if (IsNearSegment(x, z, ChurchPos.x, ChurchPos.z, GravePos.x, GravePos.z, 4.2f)) continue;
                if (IsNearSegment(x, z, ChurchFrontApproachPos.x, ChurchFrontApproachPos.z, VanceOfficeDoorThreshold.x, VanceOfficeDoorThreshold.z, 4.2f)) continue;

                PlacePropByHeight(bushes[rng.Next(bushes.Length)], churchWoods.transform, $"ChurchBush_{bushCount}", new Vector3(x, -0.02f, z), (float)(rng.NextDouble() * 360.0), playerHeight * (0.55f + (float)rng.NextDouble() * 0.4f), addCollider: false, castShadows: false);
                bushCount++;
            }
        }

        // ── B. NORTHERN FOREST BORDER (optimized count, no shadow casting for high FPS) ──
        GameObject northWoods = new GameObject("Northern_ForestBorder");
        northWoods.transform.SetParent(fr, false);
        int northPlaced = 0;
        for (int attempt = 0; attempt < 180 && northPlaced < 50; attempt++)
        {
            float x = (float)(rng.NextDouble() * 260.0 - 118.0);
            float z = (float)(-118.0 - rng.NextDouble() * 28.0);
            if (IsWithinRect(x, z, PropHouse2Pos, 11.5f, 11.5f)) continue;
            if (HorizontalDistSq(x, z, ChurchPos.x, ChurchPos.z) < 16.5f * 16.5f) continue;

            GameObject prefab = (spookyTrees.Length > 0 && rng.NextDouble() < 0.15)
                ? spookyTrees[rng.Next(spookyTrees.Length)]
                : darkPines[rng.Next(darkPines.Length)];
            float targetH = playerHeight * (4.8f + (float)rng.NextDouble() * 3.2f);
            PlacePropByHeight(prefab, northWoods.transform, $"NorthTree_{northPlaced}", new Vector3(x, -0.04f, z), (float)(rng.NextDouble() * 360.0), targetH, addCollider: false, castShadows: false);
            northPlaced++;
        }

        // ── C. SW & SE TREE CLUSTERS (behind Open Shoreline) + East Forest Edge ──
        PlaceTreeCluster(fr, "SW_ShoreTreeCluster", new Vector3(98f, 0f, -18f), 19f, 10f, 16, darkPines, spookyTrees, playerHeight, rng);
        PlaceTreeCluster(fr, "SE_ShoreTreeCluster", new Vector3(-78f, 0f, -18f), 19f, 10f, 16, darkPines, spookyTrees, playerHeight, rng);
        PlaceTreeCluster(fr, "East_ForestEdge", new Vector3(-118f, 0f, -72f), 13f, 32f, 18, darkPines, spookyTrees, playerHeight, rng);
    }

    private static void PlaceTreeCluster(
        Transform parent,
        string groupName,
        Vector3 center,
        float radiusX,
        float radiusZ,
        int targetCount,
        GameObject[] darkPines,
        GameObject[] spookyTrees,
        float playerHeight,
        System.Random rng)
    {
        GameObject cluster = new GameObject(groupName);
        cluster.transform.SetParent(parent, false);

        int placed = 0;
        for (int attempt = 0; attempt < targetCount * 4 && placed < targetCount; attempt++)
        {
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float r = Mathf.Sqrt((float)rng.NextDouble());
            float x = center.x + Mathf.Cos(angle) * radiusX * r;
            float z = center.z + Mathf.Sin(angle) * radiusZ * r;

            if (z > -6.5f) continue; // Keep Open Shoreline completely clear
            if (IsWithinRect(x, z, RustyPeteBuildingPos, 11.5f, 11.5f)) continue;
            if (IsWithinRect(x, z, BarnabyStorePos, 11.5f, 11.5f)) continue;
            if (IsWithinRect(x, z, PropHouse3Pos, 11.0f, 11.0f)) continue;

            GameObject prefab = (spookyTrees.Length > 0 && rng.NextDouble() < 0.16)
                ? spookyTrees[rng.Next(spookyTrees.Length)]
                : darkPines[rng.Next(darkPines.Length)];
            float targetH = playerHeight * (4.0f + (float)rng.NextDouble() * 2.8f);
            PlacePropByHeight(prefab, cluster.transform, $"Tree_{placed}", new Vector3(x, -0.04f, z), (float)(rng.NextDouble() * 360.0), targetH, addCollider: false, castShadows: false);
            placed++;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 5. WATER LIGHTHOUSE ISLAND (NO HOUSE — TOWER + DOCK + SISTER MARA ONLY!)
    // ─────────────────────────────────────────────────────────────────────────

    private static void BuildLighthouseIsland(Transform parent, float playerHeight)
    {
        GameObject island = new GameObject("Landmark_LighthouseIsland");
        island.transform.SetParent(parent, false);
        Transform it = island.transform;

        Material islandEarthMat = GetOrCreateColorMaterial("Lighthouse_IslandGround_Mat", new Color(0.18f, 0.17f, 0.15f, 1f), smoothness: 0.12f);
        Material islandBasaltMat = GetOrCreateColorMaterial("Lighthouse_IslandBasalt_Mat", new Color(0.12f, 0.13f, 0.14f, 1f), smoothness: 0.18f);
        Material dockWoodMat = GetOrCreateColorMaterial("Lighthouse_DockPlanks_Mat", new Color(0.28f, 0.19f, 0.12f, 1f), smoothness: 0.16f);
        Material pilingWoodMat = GetOrCreateColorMaterial("Lighthouse_DockPiling_Mat", new Color(0.18f, 0.12f, 0.08f, 1f), smoothness: 0.12f);
        Material lanternBrassMat = GetOrCreateColorMaterial("Lighthouse_Brass_Mat", new Color(0.22f, 0.19f, 0.15f, 1f), smoothness: 0.45f, metallic: 0.65f);
        Material beaconGlowMat = GetOrCreateColorMaterial("Lighthouse_BeaconGlow_Mat", new Color(1.0f, 0.92f, 0.65f, 1f), smoothness: 0.9f, metallic: 0f, emission: new Color(1.0f, 0.86f, 0.48f) * 3.2f);
        Material buoyRedMat = GetOrCreateColorMaterial("Lighthouse_RouteBuoy_Mat", new Color(0.55f, 0.18f, 0.16f, 1f), smoothness: 0.25f);

        // Solid walkable rocky island plateau (y = 0.65m dry top)
        GameObject plateau = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        plateau.name = "LighthouseIsland_Plateau";
        plateau.transform.SetParent(it, false);
        plateau.transform.position = new Vector3(LighthouseIslandCenter.x, LighthouseIslandSurfaceY - 2.35f, LighthouseIslandCenter.z);
        plateau.transform.localScale = new Vector3(25.5f, 2.35f, 20.0f);
        SetMaterial(plateau, islandEarthMat, castShadows: false);
        StripColliders(plateau);
        BoxCollider walkTop = plateau.AddComponent<BoxCollider>();
        walkTop.center = Vector3.zero;
        walkTop.size = new Vector3(0.92f, 2.0f, 0.92f);

        GameObject baseSkirt = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseSkirt.name = "LighthouseIsland_BasaltBase";
        baseSkirt.transform.SetParent(it, false);
        baseSkirt.transform.position = new Vector3(LighthouseIslandCenter.x, -2.15f, LighthouseIslandCenter.z);
        baseSkirt.transform.localScale = new Vector3(30.5f, 2.25f, 24.5f);
        StripColliders(baseSkirt);
        SetMaterial(baseSkirt, islandBasaltMat, castShadows: false);

        // Coastal rocks ringing the island shoreline (clean gap on +X for dock)
        GameObject[] rocks = LoadEnvPrefabArray(new[]
        {
            ("Rock_1",      "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/Rocks/Rock 1.prefab"),
            ("Rock_2",      "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/Rocks/Rock 2.prefab"),
            ("Rock_4",      "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/Rocks/Rock 4.prefab"),
            ("Rock_6",      "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/Rocks/Rock 6.prefab"),
            ("Rock_Pile_1", "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/Rocks/Rock Pile 1.prefab"),
        });

        var islandRng = new System.Random(55123);
        if (rocks.Length > 0)
        {
            const int rockSlots = 16;
            for (int i = 0; i < rockSlots; i++)
            {
                float angleDeg = (360f / rockSlots) * i;
                if (angleDeg < 28f || angleDeg > 332f) continue;

                float rad = angleDeg * Mathf.Deg2Rad;
                float rx = LighthouseIslandCenter.x + Mathf.Cos(rad) * 12.2f;
                float rz = LighthouseIslandCenter.z + Mathf.Sin(rad) * 9.5f;
                GameObject rockPrefab = rocks[islandRng.Next(rocks.Length)];
                float rockH = playerHeight * (1.45f + (float)islandRng.NextDouble() * 1.25f);
                PlacePropByHeight(rockPrefab, it, $"IslandRock_{i}", new Vector3(rx, -0.85f, rz), (float)(islandRng.NextDouble() * 360.0), rockH, addCollider: true, castShadows: false);
            }
        }

        // Windswept coastal twisted trees
        GameObject twistedTree = LoadTownPrefab("Knights_Twisted_01", "Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_01.prefab")
                              ?? LoadTownPrefab("Adv_TreeDead_01", "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_01.prefab");
        if (twistedTree != null)
        {
            PlacePropByHeight(twistedTree, it, "Island_WindsweptTree_1", new Vector3(LighthouseIslandCenter.x - 8.8f, LighthouseIslandSurfaceY - 0.05f, LighthouseIslandCenter.z - 5.2f), 40f, playerHeight * 3.1f, addCollider: false, castShadows: false);
            PlacePropByHeight(twistedTree, it, "Island_WindsweptTree_2", new Vector3(LighthouseIslandCenter.x - 4.0f, LighthouseIslandSurfaceY - 0.05f, LighthouseIslandCenter.z + 6.8f), 195f, playerHeight * 2.5f, addCollider: false, castShadows: false);
        }

        // Stone Lighthouse Tower ONLY (no keeper's house on the island!)
        BuildStoneLighthouseTower(it, LighthouseTowerPos, playerHeight, lanternBrassMat, beaconGlowMat);

        // Island Wooden Dock + emissive route buoys (no Point Lights on buoys for high FPS)
        BuildLighthouseIslandDock(it, dockWoodMat, pilingWoodMat, beaconGlowMat);
        BuildBoatRouteBuoys(it, buoyRedMat, beaconGlowMat);
    }

    public const string IslandRocksGroundedMarker = "IslandRocks_Grounded_V1";

    /// <summary>
    /// Grounds existing Lighthouse Island rocks deeply into the basalt cliff/seabed without rebuilding the town.
    /// </summary>
    public static void GroundExistingLighthouseIslandRocks()
    {
        GameObject island = GameObject.Find("Blackwater_LighthouseIsland");
        if (island == null) return;
        if (island.transform.Find(IslandRocksGroundedMarker) != null) return;

        for (int i = 0; i < island.transform.childCount; i++)
        {
            Transform child = island.transform.GetChild(i);
            if (child == null || !child.name.StartsWith("IslandRock_")) continue;

            Renderer[] rends = child.GetComponentsInChildren<Renderer>(true);
            if (rends == null || rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            for (int r = 1; r < rends.Length; r++)
            {
                if (rends[r] != null) b.Encapsulate(rends[r].bounds);
            }

            // Sink rock base deeply below waterline (-0.85m) and pull slightly inward onto the basalt skirt
            Vector3 toCenter = new Vector3(LighthouseIslandCenter.x - b.center.x, 0f, LighthouseIslandCenter.z - b.center.z);
            Vector3 inward = toCenter.sqrMagnitude > 0.01f ? toCenter.normalized * 0.75f : Vector3.zero;
            float dy = -0.85f - b.min.y;
            child.position += new Vector3(inward.x, dy, inward.z);
        }

        GameObject marker = new GameObject(IslandRocksGroundedMarker);
        marker.transform.SetParent(island.transform, false);
    }

    private const string LighthouseVersionMarker = "Lighthouse_V5_SkyHighBeacon";

    private static void UpgradeLighthouseTowerInPlace(GameObject townRoot, float playerHeight)
    {
        if (townRoot == null) return;
        Transform island = townRoot.transform.Find("Landmark_LighthouseIsland");
        if (island == null) return;

        Transform existingTower = island.Find("Blackwater_LighthouseTower");
        if (existingTower != null && existingTower.Find(LighthouseVersionMarker) != null)
        {
            return;
        }

        Vector3 towerPos = existingTower != null ? existingTower.position : LighthouseTowerPos;
        if (existingTower != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(existingTower.gameObject);
        }

        Material lanternBrassMat = GetOrCreateColorMaterial("Lighthouse_Brass_Mat", new Color(0.22f, 0.19f, 0.14f), 0.35f, 0.55f);
        Material beaconGlowMat = GetOrCreateColorMaterial("Lighthouse_BeaconGlow_Mat", new Color(1.0f, 0.94f, 0.74f), 0.15f, 0f, new Color(1.0f, 0.88f, 0.56f) * 2.4f);
        BuildStoneLighthouseTower(island, towerPos, playerHeight, lanternBrassMat, beaconGlowMat);
    }

    private static void BuildStoneLighthouseTower(Transform parent, Vector3 basePos, float playerHeight, Material brassMat, Material beaconGlowMat)
    {
        GameObject towerRoot = new GameObject("Blackwater_LighthouseTower");
        towerRoot.transform.SetParent(parent, false);
        towerRoot.transform.position = basePos;

        GameObject versionMarker = new GameObject(LighthouseVersionMarker);
        versionMarker.transform.SetParent(towerRoot.transform, false);

        // Towering 4-tier coastal stone lighthouse (~38-40m tall) so the sweeping beacon sails high above
        // all town houses & trees and serves as a landmark from far out at sea!
        float lowerSectionHeight = playerHeight * 6.8f;
        float mid1SectionHeight = playerHeight * 5.8f;
        float mid2SectionHeight = playerHeight * 5.0f;
        float upperSectionHeight = playerHeight * 4.4f;
        float lanternBaseY = lowerSectionHeight + mid1SectionHeight + mid2SectionHeight + upperSectionHeight - 1.5f;

        GameObject towerBasePrefab = LoadTownPrefab("Tower_Round_01", "Assets/SyntyStudios/PolygonKnights/Prefabs/Buildings/SM_Bld_Castle_Tower_Round_01.prefab");
        GameObject towerMidPrefab = LoadTownPrefab("Tower_Round_02", "Assets/SyntyStudios/PolygonKnights/Prefabs/Buildings/SM_Bld_Castle_Tower_Round_02.prefab")
                                 ?? towerBasePrefab;

        if (towerBasePrefab != null)
        {
            GameObject lower = PlaceBuildingGrounded(towerBasePrefab, towerRoot.transform, "Tower_LowerStone", basePos, 0f, lowerSectionHeight, maxFootprint: 8.2f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: true);
            float mid1BaseY = basePos.y + lowerSectionHeight - 0.40f;
            if (lower != null && TryComputeRendererBounds(lower, out Bounds lb))
            {
                mid1BaseY = lb.max.y - 0.45f;
            }

            if (towerMidPrefab != null)
            {
                GameObject mid1 = PlaceBuildingGrounded(towerMidPrefab, towerRoot.transform, "Tower_Mid1Stone", new Vector3(basePos.x, mid1BaseY, basePos.z), 45f, mid1SectionHeight, maxFootprint: 7.2f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: false);
                float mid2BaseY = mid1BaseY + mid1SectionHeight - 0.40f;
                if (mid1 != null && TryComputeRendererBounds(mid1, out Bounds m1b))
                {
                    mid2BaseY = m1b.max.y - 0.45f;
                }

                GameObject mid2 = PlaceBuildingGrounded(towerMidPrefab, towerRoot.transform, "Tower_Mid2Stone", new Vector3(basePos.x, mid2BaseY, basePos.z), 90f, mid2SectionHeight, maxFootprint: 6.3f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: false);
                float upperBaseY = mid2BaseY + mid2SectionHeight - 0.40f;
                if (mid2 != null && TryComputeRendererBounds(mid2, out Bounds m2b))
                {
                    upperBaseY = m2b.max.y - 0.45f;
                }

                GameObject upper = PlaceBuildingGrounded(towerMidPrefab, towerRoot.transform, "Tower_UpperStone", new Vector3(basePos.x, upperBaseY, basePos.z), 135f, upperSectionHeight, maxFootprint: 5.5f, makeMeshCollidersNonConvex: false, addSolidBoxFallback: false);
                if (upper != null && TryComputeRendererBounds(upper, out Bounds ub))
                {
                    lanternBaseY = ub.max.y - basePos.y - 0.15f;
                }
            }
        }

        // Gallery Catwalk Deck + Railing Ring + Tall Glowing Lantern Room + Brass Mullions + Roof Dome + Spire
        GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        deck.name = "Lighthouse_GalleryDeck";
        deck.transform.SetParent(towerRoot.transform, false);
        deck.transform.localPosition = new Vector3(0f, lanternBaseY, 0f);
        deck.transform.localScale = new Vector3(6.2f, 0.28f, 6.2f);
        StripColliders(deck);
        SetMaterial(deck, brassMat, castShadows: false);

        GameObject lanternGlass = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lanternGlass.name = "Lighthouse_LanternGlass";
        lanternGlass.transform.SetParent(towerRoot.transform, false);
        lanternGlass.transform.localPosition = new Vector3(0f, lanternBaseY + 1.65f, 0f);
        lanternGlass.transform.localScale = new Vector3(3.5f, 1.45f, 3.5f);
        StripColliders(lanternGlass);
        SetMaterial(lanternGlass, beaconGlowMat, castShadows: false);

        for (int i = 0; i < 8; i++)
        {
            float rad = (i * 45f) * Mathf.Deg2Rad;
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = $"LanternMullion_{i}";
            post.transform.SetParent(towerRoot.transform, false);
            post.transform.localPosition = new Vector3(Mathf.Cos(rad) * 1.85f, lanternBaseY + 1.65f, Mathf.Sin(rad) * 1.85f);
            post.transform.localScale = new Vector3(0.15f, 1.55f, 0.15f);
            StripColliders(post);
            SetMaterial(post, brassMat, castShadows: false);

            // Outer catwalk railing stanchions
            GameObject railPost = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            railPost.name = $"GalleryRailPost_{i}";
            railPost.transform.SetParent(towerRoot.transform, false);
            railPost.transform.localPosition = new Vector3(Mathf.Cos(rad) * 2.95f, lanternBaseY + 0.65f, Mathf.Sin(rad) * 2.95f);
            railPost.transform.localScale = new Vector3(0.10f, 0.55f, 0.10f);
            StripColliders(railPost);
            SetMaterial(railPost, brassMat, castShadows: false);
        }

        GameObject roofCap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        roofCap.name = "Lighthouse_RoofDome";
        roofCap.transform.SetParent(towerRoot.transform, false);
        roofCap.transform.localPosition = new Vector3(0f, lanternBaseY + 3.15f, 0f);
        roofCap.transform.localScale = new Vector3(4.3f, 2.0f, 4.3f);
        StripColliders(roofCap);
        SetMaterial(roofCap, brassMat, castShadows: false);

        GameObject spire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        spire.name = "Lighthouse_Spire";
        spire.transform.SetParent(towerRoot.transform, false);
        spire.transform.localPosition = new Vector3(0f, lanternBaseY + 4.75f, 0f);
        spire.transform.localScale = new Vector3(0.14f, 1.15f, 0.14f);
        StripColliders(spire);
        SetMaterial(spire, brassMat, castShadows: false);

        // 1 optimized omni beacon glow illuminating the upper tower & island rocks at night
        AddOptimizedPointLight(towerRoot.transform, "Lighthouse_BeaconOmni", new Vector3(0f, lanternBaseY + 1.70f, 0f), new Color(1.0f, 0.90f, 0.62f), 5.5f, 55f);

        // Rotating Fresnel Beacon Assembly (Dual opposing volumetric light cones + dual sweeping Spot lights)
        GameObject spinner = new GameObject("Lighthouse_RotatingBeacon");
        spinner.transform.SetParent(towerRoot.transform, false);
        spinner.transform.localPosition = new Vector3(0f, lanternBaseY + 1.70f, 0f);
        LighthouseBeaconSpinner beaconSpinner = spinner.AddComponent<LighthouseBeaconSpinner>();
        beaconSpinner.degreesPerSecond = 20f;
        beaconSpinner.lanternGlassRenderer = lanternGlass.GetComponent<Renderer>();

        Material beamMat = CreateOrLoadLighthouseBeamMaterial();
        Mesh beamMesh = BuildLighthouseBeamConeMesh(length: 185f, startRadius: 1.35f, endRadius: 16.5f, segments: 28);

        var beamRends = new List<Renderer>(2);
        var spotLights = new List<Light>(2);

        for (int side = 0; side < 2; side++)
        {
            float yaw = side * 180f;

            // Horizontal sweeping volumetric beam (~1.5° tilt) so it slices cleanly across the night sky
            // high above all houses & trees on land without shining down into the town!
            GameObject beamObj = new GameObject($"Lighthouse_VolumetricBeam_{side}");
            beamObj.transform.SetParent(spinner.transform, false);
            beamObj.transform.localPosition = Vector3.zero;
            beamObj.transform.localRotation = Quaternion.Euler(1.5f, yaw, 0f);

            MeshFilter mf = beamObj.AddComponent<MeshFilter>();
            mf.sharedMesh = beamMesh;
            MeshRenderer mr = beamObj.AddComponent<MeshRenderer>();
            if (beamMat != null) mr.sharedMaterial = beamMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            beamRends.Add(mr);

            // Narrow horizontal Spot light (0° pitch, 20° cone) kept strictly high above all town roofs
            GameObject spotObj = new GameObject($"BeaconSpot_{side}");
            spotObj.transform.SetParent(spinner.transform, false);
            spotObj.transform.localPosition = Vector3.zero;
            spotObj.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Light spot = spotObj.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1.0f, 0.91f, 0.65f);
            spot.intensity = 7.5f;
            spot.range = 140f;
            spot.spotAngle = 20f;
            spot.shadows = LightShadows.None;
            spotLights.Add(spot);
        }

        beaconSpinner.beamRenderers = beamRends.ToArray();
        beaconSpinner.sweepingSpotLights = spotLights.ToArray();
    }

    private static Material CreateOrLoadLighthouseBeamMaterial()
    {
        Material res = Resources.Load<Material>(LighthouseBeaconSpinner.BeamMaterialResourcePath);
        if (res != null && res.shader != null && res.shader.isSupported)
        {
            return res;
        }
        Shader s = Shader.Find(LighthouseBeaconSpinner.BeamShaderName);
        if (s != null && s.isSupported)
        {
            return new Material(s) { name = "BlackwaterLighthouseBeam_Runtime" };
        }
        return null;
    }

    /// <summary>
    /// Builds an open-ended tapered cone mesh extending along +Z (uv.y = 0 at lantern lens -> 1 at beam tip)
    /// for silky Fresnel-faded volumetric lighthouse beams.
    /// </summary>
    private static Mesh BuildLighthouseBeamConeMesh(float length, float startRadius, float endRadius, int segments)
    {
        Mesh mesh = new Mesh { name = "LighthouseBeamCone" };
        int vertsPerRing = segments + 1;
        Vector3[] verts = new Vector3[vertsPerRing * 2];
        Vector3[] norms = new Vector3[vertsPerRing * 2];
        Vector2[] uvs = new Vector2[vertsPerRing * 2];
        int[] tris = new int[segments * 6];

        float slope = (endRadius - startRadius) / Mathf.Max(0.1f, length);
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float rad = u * Mathf.PI * 2f;
            float cx = Mathf.Cos(rad);
            float cy = Mathf.Sin(rad);
            Vector3 n = new Vector3(cx, cy, -slope).normalized;

            int i0 = i;
            int i1 = i + vertsPerRing;

            verts[i0] = new Vector3(cx * startRadius, cy * startRadius, 0.8f);
            norms[i0] = n;
            uvs[i0] = new Vector2(u, 0f);

            verts[i1] = new Vector3(cx * endRadius, cy * endRadius, length);
            norms[i1] = n;
            uvs[i1] = new Vector2(u, 1f);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int a = i;
            int b = i + 1;
            int c = i + vertsPerRing;
            int d = i + 1 + vertsPerRing;

            tris[ti++] = a;
            tris[ti++] = c;
            tris[ti++] = b;

            tris[ti++] = b;
            tris[ti++] = c;
            tris[ti++] = d;
        }

        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void BuildLighthouseIslandDock(Transform parent, Material deckMat, Material pilingMat, Material glowMat)
    {
        GameObject dock = new GameObject("LighthouseIsland_Dock");
        dock.transform.SetParent(parent, false);
        dock.transform.position = LighthouseDockCenter;

        GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.name = "IslandDock_Deck";
        deck.transform.SetParent(dock.transform, false);
        deck.transform.localPosition = Vector3.zero;
        deck.transform.localScale = new Vector3(9.0f, 0.34f, 4.0f);
        SetMaterial(deck, deckMat, castShadows: false);

        GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ramp.name = "IslandDock_Ramp";
        ramp.transform.SetParent(dock.transform, false);
        ramp.transform.localPosition = new Vector3(-5.0f, 0.08f, 0f);
        ramp.transform.localRotation = Quaternion.Euler(0f, 0f, -4.5f);
        ramp.transform.localScale = new Vector3(2.4f, 0.24f, 3.8f);
        SetMaterial(ramp, deckMat, castShadows: false);

        float[] xOffsets = { -3.8f, 0f, 3.8f };
        float[] zOffsets = { -1.75f, 1.75f };
        foreach (float ox in xOffsets)
        {
            foreach (float oz in zOffsets)
            {
                GameObject piling = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                piling.name = "DockPiling";
                piling.transform.SetParent(dock.transform, false);
                piling.transform.localPosition = new Vector3(ox, -1.35f, oz);
                piling.transform.localScale = new Vector3(0.32f, 1.75f, 0.32f);
                StripColliders(piling);
                SetMaterial(piling, pilingMat, castShadows: false);

                GameObject bollard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bollard.name = "DockBollard";
                bollard.transform.SetParent(dock.transform, false);
                bollard.transform.localPosition = new Vector3(ox, 0.36f, oz);
                bollard.transform.localScale = new Vector3(0.24f, 0.28f, 0.24f);
                StripColliders(bollard);
                SetMaterial(bollard, pilingMat, castShadows: false);
            }
        }

        // Emissive dock beacon lantern (no extra realtime point light needed)
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        post.name = "DockLanternPost";
        post.transform.SetParent(dock.transform, false);
        post.transform.localPosition = new Vector3(4.1f, 1.25f, -1.6f);
        post.transform.localScale = new Vector3(0.14f, 1.25f, 0.14f);
        StripColliders(post);
        SetMaterial(post, pilingMat, castShadows: false);

        GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bulb.name = "DockLanternBulb";
        bulb.transform.SetParent(dock.transform, false);
        bulb.transform.localPosition = new Vector3(4.1f, 2.55f, -1.6f);
        bulb.transform.localScale = new Vector3(0.38f, 0.44f, 0.38f);
        StripColliders(bulb);
        SetMaterial(bulb, glowMat, castShadows: false);

        CreateBuildingSign(dock.transform, "Sign_LighthouseIsland", LighthouseDockCenter + new Vector3(-3.8f, 0.18f, -2.1f), 215f, "LIGHTHOUSE ISLAND||SISTER MARA");
    }

    private static void BuildBoatRouteBuoys(Transform parent, Material buoyMat, Material glowMat)
    {
        Vector3[] buoyPositions =
        {
            new Vector3(-8f, -0.05f, 22f),
            new Vector3(-22f, -0.05f, 36f),
            new Vector3(-33f, -0.05f, 47f)
        };

        GameObject buoyGroup = new GameObject("Lighthouse_BoatRouteBuoys");
        buoyGroup.transform.SetParent(parent, false);

        for (int i = 0; i < buoyPositions.Length; i++)
        {
            GameObject buoy = new GameObject($"ChannelBuoy_{i + 1}");
            buoy.transform.SetParent(buoyGroup.transform, false);
            buoy.transform.position = buoyPositions[i];

            GameObject floatBase = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floatBase.name = "BuoyBase";
            floatBase.transform.SetParent(buoy.transform, false);
            floatBase.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            floatBase.transform.localScale = new Vector3(0.95f, 0.35f, 0.95f);
            StripColliders(floatBase);
            SetMaterial(floatBase, buoyMat, castShadows: false);

            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "BuoyMast";
            mast.transform.SetParent(buoy.transform, false);
            mast.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            mast.transform.localScale = new Vector3(0.14f, 0.65f, 0.14f);
            StripColliders(mast);
            SetMaterial(mast, buoyMat, castShadows: false);

            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "BuoyLamp";
            lamp.transform.SetParent(buoy.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            lamp.transform.localScale = new Vector3(0.36f, 0.36f, 0.36f);
            StripColliders(lamp);
            SetMaterial(lamp, glowMat, castShadows: false);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // PLACEMENT, PROPORTIONAL SCALING & OPTIMIZATION HELPERS
    // ─────────────────────────────────────────────────────────────────────────

    private static GameObject PlaceBuildingGrounded(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 worldPos,
        float yaw,
        float targetHeight,
        float maxFootprint,
        bool makeMeshCollidersNonConvex,
        bool addSolidBoxFallback)
    {
        if (prefab == null) return null;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawH = Mathf.Max(0.1f, raw.size.y);
        float rawHoriz = Mathf.Max(0.1f, Mathf.Max(raw.size.x, raw.size.z));

        float scaleByHeight = targetHeight / rawH;
        float scaleByFootprint = maxFootprint / rawHoriz;
        float scale = Mathf.Clamp(Mathf.Min(scaleByHeight, scaleByFootprint), 0.15f, 25f);

        GameObject inst = InstantiateTownPrefab(prefab, parent);
        inst.name = name;
        inst.transform.position = worldPos;
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one * scale;

        if (TryComputeRendererBounds(inst, out Bounds b))
        {
            inst.transform.position += new Vector3(
                worldPos.x - b.center.x,
                worldPos.y - b.min.y,
                worldPos.z - b.center.z);
        }

        bool hasValidCollider = false;
        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            if (c == null) continue;
            if (c is MeshCollider mc)
            {
                if (mc.sharedMesh == null)
                {
                    if (Application.isPlaying) Object.Destroy(mc);
                    else Object.DestroyImmediate(mc);
                    continue;
                }
                if (makeMeshCollidersNonConvex && mc.convex)
                {
                    mc.convex = false;
                }
            }
            if (c.enabled && !c.isTrigger) hasValidCollider = true;
        }

        if (makeMeshCollidersNonConvex)
        {
            // Ensure EVERY MeshFilter on enterable buildings (like Church 1 Open) gets a non-convex MeshCollider
            foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                MeshCollider mc = mf.GetComponent<MeshCollider>();
                if (mc == null)
                {
                    mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
                else if (mc.sharedMesh == null)
                {
                    mc.sharedMesh = mf.sharedMesh;
                }
                mc.convex = false;
            }
        }
        else if (!hasValidCollider && addSolidBoxFallback && TryComputeRendererBounds(inst, out Bounds cb))
        {
            BoxCollider box = inst.AddComponent<BoxCollider>();
            box.center = inst.transform.InverseTransformPoint(cb.center);
            box.size = new Vector3(cb.size.x * 0.88f, cb.size.y * 0.92f, cb.size.z * 0.88f) / scale;
        }

        return inst;
    }

    private static GameObject PlacePropByHeight(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 worldPos,
        float yaw,
        float targetHeight,
        bool addCollider,
        bool castShadows)
    {
        if (prefab == null) return null;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawH = Mathf.Max(0.05f, raw.size.y);
        float scale = Mathf.Clamp(targetHeight / rawH, 0.08f, 25f);

        GameObject inst = InstantiateTownPrefab(prefab, parent);
        inst.name = name;
        StripColliders(inst);
        inst.transform.position = worldPos;
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one * scale;

        if (TryComputeRendererBounds(inst, out Bounds b))
        {
            inst.transform.position += new Vector3(
                worldPos.x - b.center.x,
                worldPos.y - b.min.y,
                worldPos.z - b.center.z);
        }

        if (!castShadows)
        {
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        if (addCollider && TryComputeRendererBounds(inst, out Bounds cb))
        {
            BoxCollider bc = inst.AddComponent<BoxCollider>();
            bc.center = inst.transform.InverseTransformPoint(cb.center);
            bc.size = cb.size / scale;
        }

        return inst;
    }

    private static GameObject PlaceLocalProp(
        GameObject prefab,
        Transform localParent,
        string name,
        Vector3 localPos,
        float localYaw,
        float targetHeight,
        bool addCollider,
        bool castShadows,
        float uniformScaleOverride = -1f)
    {
        if (prefab == null) return null;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawH = Mathf.Max(0.05f, raw.size.y);
        float scale = uniformScaleOverride > 0f ? uniformScaleOverride : Mathf.Clamp(targetHeight / rawH, 0.08f, 15f);

        GameObject inst = InstantiateTownPrefab(prefab, localParent);
        inst.name = name;
        StripColliders(inst);
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
        inst.transform.localScale = Vector3.one * scale;

        Vector3 desiredWorld = localParent.TransformPoint(localPos);
        if (TryComputeRendererBounds(inst, out Bounds b))
        {
            inst.transform.position += new Vector3(
                desiredWorld.x - b.center.x,
                desiredWorld.y - b.min.y,
                desiredWorld.z - b.center.z);
        }

        if (!castShadows)
        {
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        if (addCollider && TryComputeRendererBounds(inst, out Bounds cb))
        {
            BoxCollider bc = inst.AddComponent<BoxCollider>();
            bc.center = inst.transform.InverseTransformPoint(cb.center);
            bc.size = cb.size / scale;
        }

        return inst;
    }

    private static void PlaceLocalWeaponDisplay(GameObject prefab, Transform localParent, string name, Vector3 localPos, Quaternion localRot, float scale)
    {
        if (prefab == null) return;
        GameObject inst = InstantiateTownPrefab(prefab, localParent);
        inst.name = name;
        StripColliders(inst);
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = localRot;
        inst.transform.localScale = Vector3.one * scale;
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static void PlaceEmissiveLampost(GameObject lampPrefab, Transform parent, string name, Vector3 pos, float yaw, float targetHeight)
    {
        if (lampPrefab != null)
        {
            PlacePropByHeight(lampPrefab, parent, name, pos, yaw, targetHeight, addCollider: false, castShadows: false);
        }
        GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bulb.name = name + "_Glow";
        bulb.transform.SetParent(parent, false);
        bulb.transform.position = pos + new Vector3(0f, targetHeight * 0.85f, 0f);
        bulb.transform.localScale = Vector3.one * 0.28f;
        StripColliders(bulb);
        SetMaterial(bulb, GetOrCreateColorMaterial("Town_LampGlow_Mat", new Color(1.0f, 0.80f, 0.42f, 1f), smoothness: 0.6f, emission: new Color(1.0f, 0.72f, 0.30f) * 2.4f), castShadows: false);
    }

    private static void PlaceLocalEmissiveLampost(GameObject lampPrefab, Transform localParent, string name, Vector3 localPos, float localYaw, float targetHeight)
    {
        Vector3 worldPos = localParent.TransformPoint(localPos);
        float worldYaw = localParent.eulerAngles.y + localYaw;
        PlaceEmissiveLampost(lampPrefab, localParent, name, worldPos, worldYaw, targetHeight);
    }

    private static GameObject CreateShellBlock(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool hasCollider, bool castShadows)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (!hasCollider) StripColliders(go);
        SetMaterial(go, mat, castShadows);
        return go;
    }

    private static void CreateGroundPad(Transform parent, string name, Vector3 center, float widthX, float depthZ, Color color)
    {
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = name;
        pad.transform.SetParent(parent, false);
        pad.transform.position = new Vector3(center.x, 0.004f, center.z);
        pad.transform.localScale = new Vector3(widthX, 0.006f, depthZ);
        StripColliders(pad);
        SetMaterial(pad, GetOrCreateColorMaterial("Blackwater_YardPad_Mat", color, smoothness: 0.08f), castShadows: false);
    }

    private static void CreateBuildingSign(Transform parent, string name, Vector3 pos, float yaw, string label)
    {
        EngravedSignpostBuilder.CreateEngravedSignpost(
            parent,
            name,
            pos,
            yaw,
            label,
            uniformScale: 1.0f);
    }

    private static void CreateSignText(Transform board, string name, string text, Vector3 localPos, Quaternion localRot)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(board, false);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = localRot;
        obj.transform.localScale = new Vector3(1f / 2.2f, 1f / 0.72f, 1f);
        TextMeshPro tmp = obj.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = 2.15f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.95f, 0.90f, 0.78f, 0.96f);
        tmp.rectTransform.sizeDelta = new Vector2(2.05f, 0.64f);
    }

    private static void AddOptimizedPointLight(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range)
    {
        GameObject lightObj = new GameObject(name);
        lightObj.transform.SetParent(parent, false);
        lightObj.transform.localPosition = localPos;
        Light pt = lightObj.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = color;
        pt.intensity = intensity;
        pt.range = range;
        pt.shadows = LightShadows.None; // Critical for smooth FPS in Forward rendering
    }

    private static void MarkStaticForBatching(GameObject root)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                if (t.GetComponent<LighthouseBeaconSpinner>() != null || t.GetComponentInParent<LighthouseBeaconSpinner>() != null) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            }
        }
#endif
    }

    public static float MeasurePlayerHeight()
    {
        float height = 1.89f;
        GameObject player = null;

        BasicBehaviour bb = Object.FindAnyObjectByType<BasicBehaviour>();
        if (bb != null) player = bb.gameObject;
        else { try { player = GameObject.FindGameObjectWithTag("Player"); } catch { } }

        if (player != null)
        {
            float measured = 0f;
            CapsuleCollider cap = player.GetComponent<CapsuleCollider>();
            if (cap != null) measured = Mathf.Max(measured, cap.height * Mathf.Abs(player.transform.lossyScale.y));
            if (TryComputeRendererBounds(player, out Bounds pb) && pb.size.y > 0.5f) measured = Mathf.Max(measured, pb.size.y);
            if (measured > 0.8f) height = Mathf.Clamp(measured, 1.4f, 3.2f);
        }

        return height;
    }

    private static float ComputeYawToward(Vector3 from, Vector3 to)
    {
        Vector3 dir = to - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return 0f;
        return Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
    }

    private static GameObject[] LoadTownPrefabArray((string resourceName, string editorPath)[] entries)
    {
        var list = new List<GameObject>(entries.Length);
        foreach (var e in entries)
        {
            GameObject p = LoadTownPrefab(e.resourceName, e.editorPath);
            if (p != null) list.Add(p);
        }
        return list.ToArray();
    }

    private static GameObject[] LoadEnvPrefabArray((string resourceName, string editorPath)[] entries)
    {
        var list = new List<GameObject>(entries.Length);
        foreach (var e in entries)
        {
            GameObject p = LoadEnvPrefab(e.resourceName, e.editorPath);
            if (p != null) list.Add(p);
        }
        return list.ToArray();
    }

    private static GameObject LoadTownPrefab(string resourceName, string editorFallbackPath)
    {
        string key = "town:" + resourceName;
        if (PrefabCache.TryGetValue(key, out GameObject cached) && cached != null) return cached;

        GameObject loaded = Resources.Load<GameObject>(TownResourcesPrefix + resourceName);
#if UNITY_EDITOR
        if (loaded == null && !string.IsNullOrEmpty(editorFallbackPath))
            loaded = AssetDatabase.LoadAssetAtPath<GameObject>(editorFallbackPath);
#endif
        if (loaded != null) PrefabCache[key] = loaded;
        return loaded;
    }

    private static GameObject LoadEnvPrefab(string resourceName, string editorFallbackPath)
    {
        string key = "env:" + resourceName;
        if (PrefabCache.TryGetValue(key, out GameObject cached) && cached != null) return cached;

        GameObject loaded = Resources.Load<GameObject>(EnvResourcesPrefix + resourceName);
#if UNITY_EDITOR
        if (loaded == null && !string.IsNullOrEmpty(editorFallbackPath))
            loaded = AssetDatabase.LoadAssetAtPath<GameObject>(editorFallbackPath);
#endif
        if (loaded != null) PrefabCache[key] = loaded;
        return loaded;
    }

    private static GameObject InstantiateTownPrefab(GameObject prefab, Transform parent)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            if (inst != null) return inst;
        }
#endif
        return Object.Instantiate(prefab, parent);
    }

    private static Bounds MeasurePrefabBounds(GameObject prefab)
    {
        if (BoundsCache.TryGetValue(prefab, out Bounds cached)) return cached;

        GameObject temp = Object.Instantiate(prefab);
        temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        temp.transform.localScale = Vector3.one;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        TryComputeRendererBounds(temp, out result);
        Object.DestroyImmediate(temp);
        BoundsCache[prefab] = result;
        return result;
    }

    private static bool TryComputeRendererBounds(GameObject go, out Bounds bounds)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        bool init = false;
        bounds = new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!init) { bounds = r.bounds; init = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return init;
    }

    private static Material GetOrCreateColorMaterial(string matName, Color color, float smoothness = 0.2f, float metallic = 0f, Color? emission = null)
    {
        if (MaterialCache.TryGetValue(matName, out Material cached) && cached != null) return cached;

        Shader shader = GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");

        Material mat = null;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Deadweight/Materials"))
                AssetDatabase.CreateFolder("Assets/Deadweight", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialAssetFolder))
                AssetDatabase.CreateFolder("Assets/Deadweight/Materials", "BlackwaterTown");

            string path = $"{MaterialAssetFolder}/{matName}.mat";
            mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
        }
#endif
        if (mat == null) mat = new Material(shader) { name = matName };

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission.Value);
        }

#if UNITY_EDITOR
        if (!Application.isPlaying) EditorUtility.SetDirty(mat);
#endif
        MaterialCache[matName] = mat;
        return mat;
    }

    private static void SetMaterial(GameObject go, Material mat, bool castShadows)
    {
        if (go == null) return;
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            if (c == null) continue;
            if (Application.isPlaying) Object.Destroy(c);
            else Object.DestroyImmediate(c);
        }
    }

    private static bool IsWithinRect(float x, float z, Vector3 center, float halfW, float halfD)
    {
        return x > center.x - halfW && x < center.x + halfW && z > center.z - halfD && z < center.z + halfD;
    }

    private static float HorizontalDistSq(float ax, float az, float bx, float bz)
    {
        float dx = ax - bx;
        float dz = az - bz;
        return dx * dx + dz * dz;
    }

    private static bool IsNearSegment(float px, float pz, float ax, float az, float bx, float bz, float radius)
    {
        float abx = bx - ax;
        float abz = bz - az;
        float lenSq = abx * abx + abz * abz;
        float t = lenSq > 0.0001f ? Mathf.Clamp01(((px - ax) * abx + (pz - az) * abz) / lenSq) : 0f;
        float cx = ax + abx * t;
        float cz = az + abz * t;
        return HorizontalDistSq(px, pz, cx, cz) <= radius * radius;
    }
}
