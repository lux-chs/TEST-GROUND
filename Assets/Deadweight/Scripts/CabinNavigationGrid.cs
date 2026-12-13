using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime dynamic 2D A* navigation grid and furniture/door geometry cache for Cabin_House.
/// Automatically tracks Cabin_House's live position, rotation, and scale (even if moved/rotated),
/// blocks all exterior walls, interior partition walls, windows, and solid furniture (including
/// dining chairs, tables, sofas, beds, counters, appliances, closets), and routes ShadowEnemies
/// cleanly through the Cabin Main Door and interior doorways.
/// </summary>
public static class CabinNavigationGrid
{
    public struct FurnitureObb
    {
        public float minU;
        public float maxU;
        public float minV;
        public float maxV;
        public float minY;
        public float maxY;
        public string name;
    }

    private const float CellSize = 0.28f;
    private const float ExteriorMargin = 4.5f;
    private const float EnemyNavRadius = 0.24f;

    // Direction bitmasks for orthogonal +X, -X, +Z, -Z passability
    private const byte DirPosU = 1 << 0;
    private const byte DirNegU = 1 << 1;
    private const byte DirPosV = 1 << 2;
    private const byte DirNegV = 1 << 3;

    private static Transform cachedCabinRoot;
    private static Vector3 cachedCabinPos;
    private static Quaternion cachedCabinRot;
    private static Vector3 cachedCabinScale;
    private static bool isBuilt;
    private static bool rebuiltAfterStartupSettle;
    private static int builtFrame;

    // Orthonormal horizontal grid basis aligned to Cabin_House yaw (world meters)
    private static Vector3 gridRight = Vector3.right;
    private static Vector3 gridForward = Vector3.forward;
    private static Vector3 basisOrigin = Vector3.zero;
    private static float cabinFloorY = 0f;

    // Tight metric bounds of the house structure in (U, V) coordinates relative to basisOrigin
    private static float houseMinU, houseMaxU, houseMinV, houseMaxV;
    // Enclosed interior bounds (excludes open front porch/patio extending beyond the Main Front Door wall)
    private static float interiorMinU, interiorMaxU, interiorMinV, interiorMaxV;
    // Expanded grid metric bounds in (U, V)
    private static float gridMinU, gridMinV;
    private static int gridWidth, gridHeight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        cachedCabinRoot = null;
        isBuilt = false;
        rebuiltAfterStartupSettle = false;
        hasMainDoor = false;
        mainFrontDoor = null;
        cabinDoors.Clear();
        swingDoors.Clear();
        doorLeafColliders.Clear();
        furnitureBoxes.Clear();
    }

    private static bool[] walkable;
    private static byte[] edgeMask;
    private static float[] cellFloorY;

    // Doors & furniture caches
    private static readonly List<FurnishedCabinDoor> cabinDoors = new List<FurnishedCabinDoor>();
    private static readonly List<SwingDoor> swingDoors = new List<SwingDoor>();
    private static readonly HashSet<Collider> doorLeafColliders = new HashSet<Collider>();
    private static readonly List<FurnitureObb> furnitureBoxes = new List<FurnitureObb>();

    private static FurnishedCabinDoor mainFrontDoor;
    private static Vector3 mainDoorCenterWorld;
    private static Vector3 mainDoorOutwardWorld = Vector3.forward;
    private static Vector3 mainDoorOutsideApproachWorld;
    private static Vector3 mainDoorInsideEntryWorld;
    private static bool hasMainDoor;

    // Reusable buffers (zero per-frame / per-bake GC)
    private static readonly RaycastHit[] rayBuffer = new RaycastHit[24];
    private static readonly Collider[] overlapBuffer = new Collider[32];

    // A* scratch buffers
    private static float[] gScore;
    private static int[] cameFrom;
    private static int[] openStamp;
    private static int[] closedStamp;
    private static int searchStamp;
    private static readonly List<int> openHeap = new List<int>(256);
    private static float[] fScore;

    public static bool HasValidGrid
    {
        get
        {
            EnsureFresh();
            return isBuilt && cachedCabinRoot != null && gridWidth > 0 && gridHeight > 0;
        }
    }

    public static bool HasMainDoor
    {
        get
        {
            EnsureFresh();
            return hasMainDoor;
        }
    }

    public static Vector3 MainDoorCenterWorld
    {
        get
        {
            EnsureFresh();
            return mainDoorCenterWorld;
        }
    }

    public static Vector3 MainDoorOutsideApproachWorld
    {
        get
        {
            EnsureFresh();
            return mainDoorOutsideApproachWorld;
        }
    }

    public static Vector3 MainDoorInsideEntryWorld
    {
        get
        {
            EnsureFresh();
            return mainDoorInsideEntryWorld;
        }
    }

    public static Vector3 MainDoorOutwardWorld
    {
        get
        {
            EnsureFresh();
            return mainDoorOutwardWorld;
        }
    }

    /// <summary>
    /// Returns true if worldPos is strictly on the exterior side of the Main Front Door plane
    /// (at least minOutwardDist meters past the doorway threshold along MainDoorOutwardWorld).
    /// </summary>
    public static bool IsPositionOnOutsideOfMainDoor(Vector3 worldPos, float minOutwardDist = 0.45f)
    {
        EnsureFresh();
        if (!isBuilt || !hasMainDoor) return false;
        Vector3 delta = worldPos - mainDoorCenterWorld;
        delta.y = 0f;
        return Vector3.Dot(delta, mainDoorOutwardWorld) >= minOutwardDist;
    }

    /// <summary>
    /// Checks whether a horizontal segment in XZ crosses the enclosed cabin interior footprint
    /// (useful for outdoor trail routing around the cabin walls instead of cutting through them).
    /// </summary>
    public static bool DoesSegmentIntersectCabinInterior(Vector3 fromWorld, Vector3 toWorld, float padding = 0.35f)
    {
        EnsureFresh();
        if (!isBuilt || cachedCabinRoot == null) return false;

        WorldToUV(fromWorld, out float u0, out float v0);
        WorldToUV(toWorld, out float u1, out float v1);

        float minU = interiorMinU - padding;
        float maxU = interiorMaxU + padding;
        float minV = interiorMinV - padding;
        float maxV = interiorMaxV + padding;

        float tMin = 0f;
        float tMax = 1f;
        float du = u1 - u0;
        float dv = v1 - v0;

        if (Mathf.Abs(du) < 1e-5f)
        {
            if (u0 < minU || u0 > maxU) return false;
        }
        else
        {
            float inv = 1f / du;
            float t1 = (minU - u0) * inv;
            float t2 = (maxU - u0) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        if (Mathf.Abs(dv) < 1e-5f)
        {
            if (v0 < minV || v0 > maxV) return false;
        }
        else
        {
            float inv = 1f / dv;
            float t1 = (minV - v0) * inv;
            float t2 = (maxV - v0) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        return tMax >= 0f && tMin <= 1f;
    }

    public static float CabinFloorY
    {
        get
        {
            EnsureFresh();
            return cabinFloorY;
        }
    }

    public static void Invalidate()
    {
        isBuilt = false;
        rebuiltAfterStartupSettle = false;
    }

    public static void EnsureFresh()
    {
        Transform liveRoot = FindLiveCabinRoot();
        if (liveRoot == null)
        {
            cachedCabinRoot = null;
            isBuilt = false;
            hasMainDoor = false;
            return;
        }

        // Rebuild once after startup collider/ground alignment has settled (PlayerGroundAlignment runs around frame 3)
        bool needsPostSettleRebuild = isBuilt && !rebuiltAfterStartupSettle && Time.frameCount >= 8 && builtFrame < 8;

        bool transformChanged = !isBuilt
            || liveRoot != cachedCabinRoot
            || (liveRoot.position - cachedCabinPos).sqrMagnitude > 0.0025f
            || Quaternion.Angle(liveRoot.rotation, cachedCabinRot) > 0.5f
            || (liveRoot.lossyScale - cachedCabinScale).sqrMagnitude > 0.0004f;

        if (transformChanged || needsPostSettleRebuild)
        {
            BuildForCabin(liveRoot);
            if (Time.frameCount >= 8)
            {
                rebuiltAfterStartupSettle = true;
            }
        }
    }

    /// <summary>
    /// Exact oriented bounding box check for whether a world position lies inside the enclosed
    /// Cabin_House interior (excludes the open exterior front porch beyond the main door wall).
    /// </summary>
    public static bool IsPositionInsideCabinFootprint(Vector3 worldPos, float extraPadding = 0f)
    {
        EnsureFresh();
        if (!isBuilt || cachedCabinRoot == null) return false;
        if (worldPos.y < cabinFloorY - 1.2f || worldPos.y > cabinFloorY + 6.0f) return false;

        WorldToUV(worldPos, out float u, out float v);
        return u >= interiorMinU - extraPadding && u <= interiorMaxU + extraPadding
            && v >= interiorMinV - extraPadding && v <= interiorMaxV + extraPadding;
    }

    /// <summary>
    /// Returns true if the position is within the Cabin_House navigation grid (house + exterior perimeter).
    /// </summary>
    public static bool IsPositionInGridBounds(Vector3 worldPos, float shrinkMargin = 0.25f)
    {
        EnsureFresh();
        if (!isBuilt || cachedCabinRoot == null) return false;
        if (worldPos.y < cabinFloorY - 1.2f || worldPos.y > cabinFloorY + 4.5f) return false;

        WorldToUV(worldPos, out float u, out float v);
        float maxU = gridMinU + gridWidth * CellSize;
        float maxV = gridMinV + gridHeight * CellSize;
        return u >= gridMinU + shrinkMargin && u <= maxU - shrinkMargin
            && v >= gridMinV + shrinkMargin && v <= maxV - shrinkMargin;
    }

    public static bool IsDoorLeafCollider(Collider col)
    {
        if (col == null) return false;
        EnsureFresh();
        if (doorLeafColliders.Contains(col)) return true;

        FurnishedCabinDoor fcd = col.GetComponentInParent<FurnishedCabinDoor>();
        if (fcd != null && fcd.ContainsCollider(col)) return true;

        SwingDoor sd = col.GetComponentInParent<SwingDoor>();
        if (sd != null && sd.ContainsCollider(col)) return true;

        return false;
    }

    /// <summary>
    /// Checks whether a world XZ position with the given radius overlaps any solid cabin furniture
    /// (beds, sofas, tables, chairs, kitchen benches, appliances, closets, drawers, fireplace, etc.),
    /// including furniture whose Unity Collider may be disabled for player comfort (such as dining chairs).
    /// </summary>
    public static bool IsBlockedByCabinFurniture(Vector3 worldPos, float radius = EnemyNavRadius)
    {
        EnsureFresh();
        if (!isBuilt || furnitureBoxes.Count == 0) return false;
        if (worldPos.y < cabinFloorY - 1.0f || worldPos.y > cabinFloorY + 3.2f) return false;

        WorldToUV(worldPos, out float u, out float v);
        if (u < houseMinU - 1.0f || u > houseMaxU + 1.0f || v < houseMinV - 1.0f || v > houseMaxV + 1.0f)
        {
            return false;
        }

        return IsUVBlockedByFurniture(u, v, radius);
    }

    /// <summary>
    /// Checks whether a horizontal segment crosses any solid cabin furniture OBB.
    /// </summary>
    public static bool DoesSegmentHitCabinFurniture(Vector3 fromWorld, Vector3 toWorld, float radius = EnemyNavRadius)
    {
        EnsureFresh();
        if (!isBuilt || furnitureBoxes.Count == 0) return false;

        float dist = Vector2.Distance(new Vector2(fromWorld.x, fromWorld.z), new Vector2(toWorld.x, toWorld.z));
        int samples = Mathf.Max(2, Mathf.CeilToInt(dist / 0.14f));
        for (int i = 1; i <= samples; i++)
        {
            float t = i / (float)samples;
            Vector3 p = Vector3.Lerp(fromWorld, toWorld, t);
            if (IsBlockedByCabinFurniture(p, radius))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Identifies if a collider belongs to a piece of furniture (cabin, town store, or church pew)
    /// so enemies never treat furniture tops as walkable ground and never walk through them.
    /// </summary>
    public static bool IsFurnitureCollider(Collider col)
    {
        if (col == null) return false;
        Transform t = col.transform;
        int depth = 0;
        while (t != null && depth < 5)
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("building_base") || n.Contains("building_col") || n == "plane" || n.Contains("groundcollider"))
            {
                return false;
            }
            if (IsSolidFurnitureName(n))
            {
                return true;
            }
            t = t.parent;
            depth++;
        }
        return false;
    }

    /// <summary>
    /// Opens any closed FurnishedCabinDoor or SwingDoor near the enemy when it reaches the doorway.
    /// Returns true if a closed door was just opened (so the enemy can pause briefly while the door swings).
    /// </summary>
    public static bool TryOpenClosedDoorNear(Vector3 enemyPos, Vector3 moveDir, float triggerRadius, out bool wasMainDoor)
    {
        wasMainDoor = false;
        EnsureFresh();

        Vector3 flatMove = moveDir;
        flatMove.y = 0f;
        bool hasMoveDir = flatMove.sqrMagnitude > 0.001f;
        if (hasMoveDir) flatMove.Normalize();

        for (int i = 0; i < cabinDoors.Count; i++)
        {
            FurnishedCabinDoor door = cabinDoors[i];
            if (door == null || door.IsOpen) continue;

            Vector3 dc = door.GetDoorWorldCenter();
            Vector3 toDoor = new Vector3(dc.x - enemyPos.x, 0f, dc.z - enemyPos.z);
            float horiz = toDoor.magnitude;
            float vert = Mathf.Abs(enemyPos.y - (dc.y - 1.0f));
            if (horiz <= triggerRadius && vert <= 2.4f)
            {
                if (hasMoveDir && horiz > 0.25f && Vector3.Dot(toDoor / horiz, flatMove) < 0.25f) continue;
                if (door.OpenByEnemy())
                {
                    wasMainDoor = door.IsMainFrontDoor;
                    return true;
                }
            }
        }

        for (int i = 0; i < swingDoors.Count; i++)
        {
            SwingDoor door = swingDoors[i];
            if (door == null || door.IsOpen) continue;
            // Never open the story BasementDoor
            if (door.GetComponent<BasementDoor>() != null || door.GetComponentInParent<BasementDoor>() != null) continue;

            Vector3 dc = door.transform.position;
            Vector3 toDoor = new Vector3(dc.x - enemyPos.x, 0f, dc.z - enemyPos.z);
            float horiz = toDoor.magnitude;
            if (horiz <= triggerRadius && Mathf.Abs(enemyPos.y - dc.y) <= 2.2f)
            {
                if (hasMoveDir && horiz > 0.25f && Vector3.Dot(toDoor / horiz, flatMove) < 0.25f) continue;
                if (door.OpenByEnemy())
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Computes an A* path across the Cabin_House navigation grid (routing around exterior walls,
    /// entering strictly via the Main Door, and navigating around interior walls and all furniture).
    /// </summary>
    public static bool TryFindPath(Vector3 startWorld, Vector3 goalWorld, List<Vector3> outWaypoints)
    {
        outWaypoints.Clear();
        EnsureFresh();
        if (!isBuilt || gridWidth <= 0 || gridHeight <= 0) return false;

        WorldToGridClamped(startWorld, out int sx, out int sz);
        WorldToGridClamped(goalWorld, out int gx, out int gz);

        if (!TryFindNearestWalkableCell(startWorld, sx, sz, 6, out sx, out sz)) return false;
        if (!TryFindNearestWalkableCell(goalWorld, gx, gz, 8, out gx, out gz)) return false;

        int startIdx = sz * gridWidth + sx;
        int goalIdx = gz * gridWidth + gx;
        if (startIdx == goalIdx)
        {
            outWaypoints.Add(CellToWorld(gx, gz));
            return true;
        }

        int total = gridWidth * gridHeight;
        EnsureAStarBuffers(total);
        searchStamp++;
        if (searchStamp == int.MaxValue)
        {
            Array.Clear(openStamp, 0, openStamp.Length);
            Array.Clear(closedStamp, 0, closedStamp.Length);
            searchStamp = 1;
        }

        openHeap.Clear();
        gScore[startIdx] = 0f;
        fScore[startIdx] = Heuristic(sx, sz, gx, gz);
        cameFrom[startIdx] = -1;
        openStamp[startIdx] = searchStamp;
        HeapPush(startIdx);

        int bestFallbackIdx = startIdx;
        float bestFallbackH = fScore[startIdx];
        bool reachedGoal = false;

        int expanded = 0;
        int maxExpansions = total;

        while (openHeap.Count > 0 && expanded < maxExpansions)
        {
            int current = HeapPop();
            if (closedStamp[current] == searchStamp) continue;
            closedStamp[current] = searchStamp;
            expanded++;

            if (current == goalIdx)
            {
                reachedGoal = true;
                break;
            }

            int cx = current % gridWidth;
            int cz = current / gridWidth;
            byte mask = edgeMask[current];
            float curG = gScore[current];

            float curH = Heuristic(cx, cz, gx, gz);
            if (curH < bestFallbackH)
            {
                bestFallbackH = curH;
                bestFallbackIdx = current;
            }

            // 4 orthogonal neighbors
            if ((mask & DirPosU) != 0) RelaxNeighbor(current, cx + 1, cz, curG + 1.0f, gx, gz);
            if ((mask & DirNegU) != 0) RelaxNeighbor(current, cx - 1, cz, curG + 1.0f, gx, gz);
            if ((mask & DirPosV) != 0) RelaxNeighbor(current, cx, cz + 1, curG + 1.0f, gx, gz);
            if ((mask & DirNegV) != 0) RelaxNeighbor(current, cx, cz - 1, curG + 1.0f, gx, gz);

            // 4 diagonal neighbors (strictly require both orthogonal L-paths clear -> zero wall/furniture corner cutting)
            if ((mask & DirPosU) != 0 && (mask & DirPosV) != 0)
            {
                int nU = current + 1;
                int nV = current + gridWidth;
                if ((edgeMask[nU] & DirPosV) != 0 && (edgeMask[nV] & DirPosU) != 0)
                {
                    RelaxNeighbor(current, cx + 1, cz + 1, curG + 1.4142f, gx, gz);
                }
            }
            if ((mask & DirNegU) != 0 && (mask & DirPosV) != 0)
            {
                int nU = current - 1;
                int nV = current + gridWidth;
                if ((edgeMask[nU] & DirPosV) != 0 && (edgeMask[nV] & DirNegU) != 0)
                {
                    RelaxNeighbor(current, cx - 1, cz + 1, curG + 1.4142f, gx, gz);
                }
            }
            if ((mask & DirPosU) != 0 && (mask & DirNegV) != 0)
            {
                int nU = current + 1;
                int nV = current - gridWidth;
                if ((edgeMask[nU] & DirNegV) != 0 && (edgeMask[nV] & DirPosU) != 0)
                {
                    RelaxNeighbor(current, cx + 1, cz - 1, curG + 1.4142f, gx, gz);
                }
            }
            if ((mask & DirNegU) != 0 && (mask & DirNegV) != 0)
            {
                int nU = current - 1;
                int nV = current - gridWidth;
                if ((edgeMask[nU] & DirNegV) != 0 && (edgeMask[nV] & DirNegU) != 0)
                {
                    RelaxNeighbor(current, cx - 1, cz - 1, curG + 1.4142f, gx, gz);
                }
            }
        }

        int endIdx = reachedGoal ? goalIdx : bestFallbackIdx;
        if (endIdx == startIdx && !reachedGoal) return false;

        // Reconstruct raw cell path
        List<int> cellPath = new List<int>(64);
        int trace = endIdx;
        int guard = 0;
        while (trace >= 0 && guard < total)
        {
            cellPath.Add(trace);
            if (trace == startIdx) break;
            trace = cameFrom[trace];
            guard++;
        }
        cellPath.Reverse();

        if (cellPath.Count == 0) return false;

        // Smooth collinear / grid-line-of-sight segments so enemy walks naturally without corner cutting
        int anchor = 0;
        while (anchor < cellPath.Count - 1)
        {
            int furthest = anchor + 1;
            int maxLook = Mathf.Min(cellPath.Count - 1, anchor + 14);
            for (int probe = maxLook; probe > anchor + 1; probe--)
            {
                if (HasClearGridLineOfSight(cellPath[anchor], cellPath[probe]))
                {
                    furthest = probe;
                    break;
                }
            }

            int idx = cellPath[furthest];
            outWaypoints.Add(CellToWorld(idx % gridWidth, idx / gridWidth));
            anchor = furthest;
        }

        return outWaypoints.Count > 0;
    }

    // -------------------------------------------------------------------------
    // GRID BAKING
    // -------------------------------------------------------------------------
    private static void BuildForCabin(Transform cabinRoot)
    {
        cachedCabinRoot = cabinRoot;
        cachedCabinPos = cabinRoot.position;
        cachedCabinRot = cabinRoot.rotation;
        cachedCabinScale = cabinRoot.lossyScale;
        builtFrame = Time.frameCount;

        // Orthonormal XZ basis aligned to cabinRoot yaw
        Vector3 fwd = cabinRoot.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        gridForward = fwd.normalized;
        gridRight = Vector3.Cross(Vector3.up, gridForward).normalized;
        basisOrigin = new Vector3(cabinRoot.position.x, 0f, cabinRoot.position.z);

        // Measure cabin interior floor Y
        float measuredFloor = CabinHouseBuilder.MeasureCabinInteriorFloorY(cabinRoot.gameObject);
        cabinFloorY = float.IsNaN(measuredFloor) ? cabinRoot.position.y : measuredFloor;

        // Measure tight oriented metric bounds of the cabin structure
        MeasureHouseMetricBounds(cabinRoot, out houseMinU, out houseMaxU, out houseMinV, out houseMaxV);
        interiorMinU = houseMinU;
        interiorMaxU = houseMaxU;
        interiorMinV = houseMinV;
        interiorMaxV = houseMaxV;

        // Collect tight oriented OBBs for ALL solid cabin furniture first (also helps identify interior side of front door)
        CollectCabinFurnitureBoxes(cabinRoot);

        // Cache doors, door leaf colliders, true outward doorway normal, and enclosed interior front wall bound
        CacheDoorsAndMainDoor(cabinRoot);

        // Allocate grid covering house + exterior margin on all 4 sides
        gridMinU = houseMinU - ExteriorMargin;
        gridMinV = houseMinV - ExteriorMargin;
        float spanU = (houseMaxU + ExteriorMargin) - gridMinU;
        float spanV = (houseMaxV + ExteriorMargin) - gridMinV;

        gridWidth = Mathf.Clamp(Mathf.CeilToInt(spanU / CellSize), 8, 140);
        gridHeight = Mathf.Clamp(Mathf.CeilToInt(spanV / CellSize), 8, 140);
        int total = gridWidth * gridHeight;

        if (walkable == null || walkable.Length != total)
        {
            walkable = new bool[total];
            edgeMask = new byte[total];
            cellFloorY = new float[total];
        }
        else
        {
            Array.Clear(walkable, 0, total);
            Array.Clear(edgeMask, 0, total);
        }

        int waterLayer = LayerMask.NameToLayer("Water");

        // Pass 1: Sample floor height and cell occupancy (furniture + solid wall/prop colliders)
        for (int z = 0; z < gridHeight; z++)
        {
            float v = gridMinV + (z + 0.5f) * CellSize;
            for (int x = 0; x < gridWidth; x++)
            {
                float u = gridMinU + (x + 0.5f) * CellSize;
                int idx = z * gridWidth + x;

                Vector3 worldXZ = basisOrigin + gridRight * u + gridForward * v;

                // Reject cells overlapping solid cabin furniture
                if (IsUVBlockedByFurniture(u, v, EnemyNavRadius))
                {
                    walkable[idx] = false;
                    cellFloorY[idx] = cabinFloorY;
                    continue;
                }

                // Sample walkable floor height at this cell (ignoring ceiling/roof, doors, furniture)
                float floorY = SampleCellFloorY(worldXZ, waterLayer, out bool validDryFloor);
                cellFloorY[idx] = floorY;

                // Reject deep basement openings or water
                if (!validDryFloor || floorY < cabinFloorY - 0.65f)
                {
                    walkable[idx] = false;
                    continue;
                }

                // Check capsule overlap against solid walls & static props (ignoring door leaves and flat floor)
                if (IsCellBlockedByPhysics(worldXZ, floorY, waterLayer))
                {
                    walkable[idx] = false;
                    continue;
                }

                walkable[idx] = true;
            }
        }

        // Pass 2: Orthogonal edge raycasts at 3 body heights so paper-thin MeshCollider walls & windows
        // NEVER leak between adjacent cells, while doorway openings stay 100% connected.
        for (int z = 0; z < gridHeight; z++)
        {
            for (int x = 0; x < gridWidth; x++)
            {
                int idx = z * gridWidth + x;
                if (!walkable[idx]) continue;

                Vector3 posA = CellToWorld(x, z);

                // +U neighbor
                if (x + 1 < gridWidth)
                {
                    int idxB = idx + 1;
                    if (walkable[idxB])
                    {
                        Vector3 posB = CellToWorld(x + 1, z);
                        if (Mathf.Abs(posA.y - posB.y) <= 0.42f && IsEdgeClearOfWalls(posA, posB, waterLayer))
                        {
                            edgeMask[idx] |= DirPosU;
                            edgeMask[idxB] |= DirNegU;
                        }
                    }
                }

                // +V neighbor
                if (z + 1 < gridHeight)
                {
                    int idxB = idx + gridWidth;
                    if (walkable[idxB])
                    {
                        Vector3 posB = CellToWorld(x, z + 1);
                        if (Mathf.Abs(posA.y - posB.y) <= 0.42f && IsEdgeClearOfWalls(posA, posB, waterLayer))
                        {
                            edgeMask[idx] |= DirPosV;
                            edgeMask[idxB] |= DirNegV;
                        }
                    }
                }
            }
        }

        isBuilt = true;
    }

    private static void MeasureHouseMetricBounds(Transform cabinRoot, out float minU, out float maxU, out float minV, out float maxV)
    {
        minU = float.PositiveInfinity;
        maxU = float.NegativeInfinity;
        minV = float.PositiveInfinity;
        maxV = float.NegativeInfinity;

        bool found = false;

        // Prefer Building_Base / Building_COL for razor-accurate wall footprint
        MeshFilter[] filters = cabinRoot.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            string n = mf.gameObject.name.ToLowerInvariant();
            if (!n.Contains("building_base") && !n.Contains("building_col") && !n.Contains("wall") && !n.Contains("porch")) continue;

            EncapsulateLocalBoundsInUV(mf.transform, mf.sharedMesh.bounds, ref minU, ref maxU, ref minV, ref maxV, out _, out _);
            found = true;
        }

        if (!found)
        {
            Renderer[] rends = cabinRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                EncapsulateWorldBoundsInUV(r.bounds, ref minU, ref maxU, ref minV, ref maxV);
                found = true;
            }
        }

        if (!found || minU >= maxU || minV >= maxV)
        {
            minU = -7f;
            maxU = 7f;
            minV = -7f;
            maxV = 7f;
        }
    }

    private static void CacheDoorsAndMainDoor(Transform cabinRoot)
    {
        cabinDoors.Clear();
        swingDoors.Clear();
        doorLeafColliders.Clear();
        mainFrontDoor = null;
        hasMainDoor = false;

        GameObject houseObj = GameObject.Find("Cabin_House");
        Transform searchRoot = houseObj != null ? houseObj.transform : cabinRoot;

        FurnishedCabinDoor[] foundCabinDoors = searchRoot.GetComponentsInChildren<FurnishedCabinDoor>(true);
        for (int i = 0; i < foundCabinDoors.Length; i++)
        {
            FurnishedCabinDoor d = foundCabinDoors[i];
            if (d == null) continue;
            cabinDoors.Add(d);

            IReadOnlyList<Collider> leaves = d.LeafColliders;
            for (int j = 0; j < leaves.Count; j++)
            {
                if (leaves[j] != null) doorLeafColliders.Add(leaves[j]);
            }

            if (d.IsMainFrontDoor && mainFrontDoor == null)
            {
                mainFrontDoor = d;
            }
        }

        SwingDoor[] foundSwingDoors = searchRoot.GetComponentsInChildren<SwingDoor>(true);
        for (int i = 0; i < foundSwingDoors.Length; i++)
        {
            SwingDoor sd = foundSwingDoors[i];
            if (sd == null) continue;
            if (sd.GetComponent<BasementDoor>() != null || sd.GetComponentInParent<BasementDoor>() != null) continue;
            swingDoors.Add(sd);

            Transform pivot = sd.doorPivot != null ? sd.doorPivot : sd.transform;
            foreach (Collider c in pivot.GetComponentsInChildren<Collider>(true))
            {
                if (c != null && !c.isTrigger) doorLeafColliders.Add(c);
            }
        }

        // Fallback if no door was explicitly labeled Front/Double: pick the cabin door closest to the exterior wall
        if (mainFrontDoor == null && cabinDoors.Count > 0)
        {
            float bestEdgeDist = float.PositiveInfinity;
            for (int i = 0; i < cabinDoors.Count; i++)
            {
                Vector3 dc = cabinDoors[i].GetDoorWorldCenter();
                WorldToUV(dc, out float du, out float dv);
                float edgeDist = Mathf.Min(
                    Mathf.Min(Mathf.Abs(du - houseMinU), Mathf.Abs(houseMaxU - du)),
                    Mathf.Min(Mathf.Abs(dv - houseMinV), Mathf.Abs(houseMaxV - dv)));
                if (edgeDist < bestEdgeDist)
                {
                    bestEdgeDist = edgeDist;
                    mainFrontDoor = cabinDoors[i];
                }
            }
        }

        if (mainFrontDoor != null)
        {
            Vector3 center = mainFrontDoor.GetDoorWorldCenter();
            center.y = cabinFloorY;
            mainDoorCenterWorld = center;

            int waterLayer = LayerMask.NameToLayer("Water");
            mainDoorOutwardWorld = DetermineMainDoorOutwardDirection(center, waterLayer);

            // Clamp the enclosed interior footprint along the Main Door's exterior wall plane so open front
            // porches / patios extending past the front door are NEVER misclassified as "inside the cabin".
            WorldToUV(center, out float du, out float dv);
            const float wallHalfThickness = 0.18f;
            float dotFwd = Vector3.Dot(mainDoorOutwardWorld, gridForward);
            float dotRight = Vector3.Dot(mainDoorOutwardWorld, gridRight);
            if (Mathf.Abs(dotFwd) >= Mathf.Abs(dotRight))
            {
                if (dotFwd > 0f) interiorMaxV = Mathf.Min(houseMaxV, dv + wallHalfThickness);
                else interiorMinV = Mathf.Max(houseMinV, dv - wallHalfThickness);
            }
            else
            {
                if (dotRight > 0f) interiorMaxU = Mathf.Min(houseMaxU, du + wallHalfThickness);
                else interiorMinU = Mathf.Max(houseMinU, du - wallHalfThickness);
            }

            // Pick a guaranteed clear exterior approach point straight out through the doorway
            float clearOut = MeasureDoorwayAxisClearance(center, mainDoorOutwardWorld, 3.2f, waterLayer);
            float approachDist = clearOut >= 2.35f ? 2.35f : Mathf.Max(1.55f, clearOut - 0.35f);
            mainDoorOutsideApproachWorld = mainDoorCenterWorld + mainDoorOutwardWorld * approachDist;
            mainDoorInsideEntryWorld = mainDoorCenterWorld - mainDoorOutwardWorld * 1.25f;
            hasMainDoor = true;
        }
    }

    /// <summary>
    /// Determines the true exterior outward horizontal unit normal of the Main Front Door by:
    /// 1) Testing doorway passage clearance along ±gridForward vs ±gridRight (walls block the wall axis;
    ///    the doorway passage is open along the perpendicular axis), and
    /// 2) Scoring the two passage directions by open sky above, distance from interior furniture centroid,
    ///    and outward horizontal clearance. Works regardless of porch depth or Cabin_House rotation.
    /// </summary>
    private static Vector3 DetermineMainDoorOutwardDirection(Vector3 doorCenter, int waterLayer)
    {
        float clearPosV = MeasureDoorwayAxisClearance(doorCenter, gridForward, 2.4f, waterLayer);
        float clearNegV = MeasureDoorwayAxisClearance(doorCenter, -gridForward, 2.4f, waterLayer);
        float clearPosU = MeasureDoorwayAxisClearance(doorCenter, gridRight, 2.4f, waterLayer);
        float clearNegU = MeasureDoorwayAxisClearance(doorCenter, -gridRight, 2.4f, waterLayer);

        float minClearV = Mathf.Min(clearPosV, clearNegV);
        float minClearU = Mathf.Min(clearPosU, clearNegU);

        Vector3 passageAxis;
        if (Mathf.Abs(minClearV - minClearU) > 0.25f)
        {
            passageAxis = minClearV > minClearU ? gridForward : gridRight;
        }
        else
        {
            passageAxis = (clearPosV + clearNegV) >= (clearPosU + clearNegU) ? gridForward : gridRight;
        }

        Vector3 candA = passageAxis;
        Vector3 candB = -passageAxis;

        float scoreA = ScoreExteriorDirection(doorCenter, candA, waterLayer);
        float scoreB = ScoreExteriorDirection(doorCenter, candB, waterLayer);

        return scoreA >= scoreB ? candA : candB;
    }

    private static float MeasureDoorwayAxisClearance(Vector3 doorCenter, Vector3 dir, float maxDist, int waterLayer)
    {
        float bestDist = maxDist;
        float[] heights = { cabinFloorY + 0.95f, cabinFloorY + 1.45f };
        for (int hi = 0; hi < heights.Length; hi++)
        {
            Vector3 origin = new Vector3(doorCenter.x, heights[hi], doorCenter.z);
            int count = Physics.RaycastNonAlloc(origin, dir, rayBuffer, maxDist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = rayBuffer[i];
                if (!IsBlockingStaticCollider(h.collider, cabinFloorY, waterLayer)) continue;
                if (IsFurnitureCollider(h.collider)) continue;
                if (h.distance < bestDist) bestDist = h.distance;
            }
        }
        return bestDist;
    }

    private static float ScoreExteriorDirection(Vector3 doorCenter, Vector3 dir, int waterLayer)
    {
        float score = 0f;

        // 1. Open sky test: outside the cabin has open sky above (especially 3.2m–5.0m past the doorway),
        //    whereas inside the cabin hits the interior ceiling/roof right above.
        float[] skyDists = { 2.0f, 3.4f, 5.0f };
        float[] skyWeights = { 1.5f, 3.0f, 3.5f };
        for (int i = 0; i < skyDists.Length; i++)
        {
            Vector3 probe = doorCenter + dir * skyDists[i];
            probe.y = cabinFloorY + 1.1f;
            if (!HasOverheadCabinRoof(probe))
            {
                score += skyWeights[i];
            }
        }

        // 2. Interior furniture centroid test: exterior moves AWAY from the furnished interior rooms.
        Vector2 interiorCentroidUV = ComputeInteriorCentroidUV();
        WorldToUV(doorCenter + dir * 2.5f, out float candU, out float candV);
        WorldToUV(doorCenter - dir * 2.5f, out float oppU, out float oppV);
        float distCand = Vector2.Distance(new Vector2(candU, candV), interiorCentroidUV);
        float distOpp = Vector2.Distance(new Vector2(oppU, oppV), interiorCentroidUV);
        if (distCand > distOpp + 0.1f)
        {
            score += 4.5f;
        }

        // 3. Long outward horizontal clearance
        score += MeasureDoorwayAxisClearance(doorCenter, dir, 5.0f, waterLayer) * 0.45f;
        return score;
    }

    private static bool HasOverheadCabinRoof(Vector3 origin)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.up, rayBuffer, 7.5f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = rayBuffer[i].collider;
            if (c == null || c.isTrigger) continue;
            if (c.GetComponentInParent<BasicBehaviour>() != null) continue;
            if (c.GetComponentInParent<ShadowEnemy>() != null) continue;
            if (cachedCabinRoot != null && c.transform.IsChildOf(cachedCabinRoot))
            {
                return true;
            }
        }
        return false;
    }

    private static Vector2 ComputeInteriorCentroidUV()
    {
        if (furnitureBoxes.Count > 0)
        {
            float sumU = 0f;
            float sumV = 0f;
            for (int i = 0; i < furnitureBoxes.Count; i++)
            {
                sumU += (furnitureBoxes[i].minU + furnitureBoxes[i].maxU) * 0.5f;
                sumV += (furnitureBoxes[i].minV + furnitureBoxes[i].maxV) * 0.5f;
            }
            return new Vector2(sumU / furnitureBoxes.Count, sumV / furnitureBoxes.Count);
        }

        return new Vector2((houseMinU + houseMaxU) * 0.5f, (houseMinV + houseMaxV) * 0.5f);
    }

    private static void CollectCabinFurnitureBoxes(Transform cabinRoot)
    {
        furnitureBoxes.Clear();
        HashSet<Transform> recordedRoots = new HashSet<Transform>();

        Transform[] all = cabinRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null || t == cabinRoot || !t.gameObject.activeInHierarchy) continue;

            // Skip if an ancestor was already recorded as a furniture root
            bool ancestorRecorded = false;
            Transform p = t.parent;
            while (p != null && p != cabinRoot)
            {
                if (recordedRoots.Contains(p))
                {
                    ancestorRecorded = true;
                    break;
                }
                p = p.parent;
            }
            if (ancestorRecorded) continue;

            string lower = t.name.ToLowerInvariant();
            if (!IsSolidFurnitureName(lower)) continue;

            // Compute tight oriented metric bounds across all child mesh filters (or renderers)
            float minU = float.PositiveInfinity;
            float maxU = float.NegativeInfinity;
            float minV = float.PositiveInfinity;
            float maxV = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            bool hasGeom = false;

            MeshFilter[] mfs = t.GetComponentsInChildren<MeshFilter>(false);
            for (int m = 0; m < mfs.Length; m++)
            {
                MeshFilter mf = mfs[m];
                if (mf == null || mf.sharedMesh == null) continue;
                Renderer mr = mf.GetComponent<Renderer>();
                if (mr != null && !mr.enabled) continue;

                EncapsulateLocalBoundsInUV(mf.transform, mf.sharedMesh.bounds,
                    ref minU, ref maxU, ref minV, ref maxV, out float localMinY, out float localMaxY);
                if (localMinY < minY) minY = localMinY;
                if (localMaxY > maxY) maxY = localMaxY;
                hasGeom = true;
            }

            if (!hasGeom) continue;

            float width = maxU - minU;
            float depth = maxV - minV;

            // Reject room-sized containers, overhead-only fixtures, and flat floor rugs/mats
            if (width > 4.6f || depth > 4.6f) continue;
            if (minY > cabinFloorY + 1.50f) continue;
            if (maxY < cabinFloorY + 0.24f) continue;

            // Tiny 2cm trim so snug doorways/aisles remain passable while visually preventing any furniture clip
            const float trim = 0.02f;
            if (width > trim * 3f)
            {
                minU += trim;
                maxU -= trim;
            }
            if (depth > trim * 3f)
            {
                minV += trim;
                maxV -= trim;
            }

            recordedRoots.Add(t);
            furnitureBoxes.Add(new FurnitureObb
            {
                minU = minU,
                maxU = maxU,
                minV = minV,
                maxV = maxV,
                minY = minY,
                maxY = maxY,
                name = t.name
            });
        }
    }

    private static bool IsSolidFurnitureName(string lower)
    {
        if (string.IsNullOrEmpty(lower)) return false;

        // Hard exclusions: architecture, doors, floor mats, lighting, curtains, switches, triggers
        if (lower.Contains("building") || lower.Contains("door") || lower.Contains("wall") ||
            lower.Contains("floor") || lower.Contains("roof") || lower.Contains("ceiling") ||
            lower.Contains("carpet") || lower.Contains("rug") || lower.Contains("towel") ||
            lower.Contains("curtain") || lower.Contains("lamp") || lower.Contains("light") ||
            lower.Contains("fan") || lower.Contains("pillow") || lower.Contains("cushion") ||
            lower.Contains("switch") || lower.Contains("exhaust") || lower.Contains("basket") ||
            lower.Contains("sleep") || lower.Contains("trigger") || lower.Contains("window") ||
            lower.Contains("furniture") || lower.Contains("props"))
        {
            return false;
        }

        // Solid furniture pieces (checked before room-name exclusions so PFB_BedroomSofa, PFB_BedsideTable,
        // PFB_BathroomSink, PFB_KitchenBench, etc. are always captured!)
        if (lower.Contains("sofa") || lower.Contains("table") || lower.Contains("chair") ||
            lower.Contains("bench") || lower.Contains("fridge") || lower.Contains("stove") ||
            lower.Contains("closet") || lower.Contains("chest") || lower.Contains("drawer") ||
            lower.Contains("draws") || lower.Contains("fireplace") || lower.Contains("tvstand") ||
            lower.Contains("shower") || lower.Contains("toilet") || lower.Contains("sink") ||
            lower.Contains("mirror") || lower.Contains("cabinet") || lower.Contains("counter") ||
            lower.Contains("pantry") || lower.Contains("shelf") || lower.Contains("desk") ||
            lower.Contains("pew") || lower.Contains("crate") || lower.Contains("barrel"))
        {
            return true;
        }

        // Exclude room parent folders before matching "bed"
        if (lower.Contains("bedroom") || lower.Contains("living") || lower.Contains("kitchen_room"))
        {
            return false;
        }

        // Bed (PFB_Bed, Bed_COL, etc.)
        if (lower.Contains("pfb_bed") || lower == "bed" || lower.StartsWith("bed_") || lower.EndsWith("_bed"))
        {
            return true;
        }

        return false;
    }

    private static bool IsUVBlockedByFurniture(float u, float v, float radius)
    {
        for (int i = 0; i < furnitureBoxes.Count; i++)
        {
            FurnitureObb b = furnitureBoxes[i];
            if (u >= b.minU - radius && u <= b.maxU + radius &&
                v >= b.minV - radius && v <= b.maxV + radius)
            {
                return true;
            }
        }
        return false;
    }

    private static float SampleCellFloorY(Vector3 worldXZ, int waterLayer, out bool validDryFloor)
    {
        validDryFloor = false;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(worldXZ);

        Vector3 origin = new Vector3(worldXZ.x, cabinFloorY + 1.45f, worldXZ.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, rayBuffer, 4.0f, ~0, QueryTriggerInteraction.Ignore);

        float bestY = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = rayBuffer[i];
            Collider c = h.collider;
            if (c == null) continue;
            if (waterLayer >= 0 && c.gameObject.layer == waterLayer) continue;
            if (c.gameObject.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (c.GetComponentInParent<BasicBehaviour>() != null) continue;
            if (c.GetComponentInParent<ShadowEnemy>() != null) continue;
            if (c.GetComponentInParent<BoatController>() != null) continue;
            if (doorLeafColliders.Contains(c)) continue;
            if (IsFurnitureCollider(c)) continue;
            if (h.normal.y < 0.55f) continue;
            if (h.point.y > cabinFloorY + 0.65f) continue;

            if (h.point.y > bestY)
            {
                bestY = h.point.y;
                validDryFloor = true;
            }
        }

        if (!validDryFloor)
        {
            if (worldXZ.z >= BlackwaterWaterPhysics.ShorelineZ - 0.15f)
            {
                return waveY;
            }
            validDryFloor = true;
            return cabinFloorY;
        }

        if (worldXZ.z >= BlackwaterWaterPhysics.ShorelineZ - 0.15f && bestY <= waveY + 0.04f)
        {
            validDryFloor = false;
        }

        return bestY;
    }

    private static bool IsCellBlockedByPhysics(Vector3 worldXZ, float floorY, int waterLayer)
    {
        Vector3 p1 = new Vector3(worldXZ.x, floorY + 0.34f + EnemyNavRadius, worldXZ.z);
        Vector3 p2 = new Vector3(worldXZ.x, floorY + 1.52f, worldXZ.z);
        int count = Physics.OverlapCapsuleNonAlloc(p1, p2, EnemyNavRadius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider c = overlapBuffer[i];
            if (IsBlockingStaticCollider(c, floorY, waterLayer))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsEdgeClearOfWalls(Vector3 posA, Vector3 posB, int waterLayer)
    {
        Vector3 delta = posB - posA;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist < 0.001f) return true;
        Vector3 dir = delta / dist;

        float baseY = Mathf.Max(posA.y, posB.y);
        // 3 heights catch low furniture (0.34m), tables/sofas/windowsills (0.80m), and tall walls/doorframes (1.38m)
        float h0 = baseY + 0.34f;
        float h1 = baseY + 0.80f;
        float h2 = baseY + 1.38f;

        if (DoesRayHitStaticWall(new Vector3(posA.x, h0, posA.z), dir, dist, baseY, waterLayer)) return false;
        if (DoesRayHitStaticWall(new Vector3(posA.x, h1, posA.z), dir, dist, baseY, waterLayer)) return false;
        if (DoesRayHitStaticWall(new Vector3(posA.x, h2, posA.z), dir, dist, baseY, waterLayer)) return false;

        return true;
    }

    private static bool DoesRayHitStaticWall(Vector3 origin, Vector3 dir, float dist, float baseY, int waterLayer)
    {
        int count = Physics.RaycastNonAlloc(origin, dir, rayBuffer, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = rayBuffer[i];
            Collider c = h.collider;
            if (!IsBlockingStaticCollider(c, baseY, waterLayer)) continue;

            // Allow low walkable threshold/porch slopes below knee height
            if (h.normal.y > 0.72f && h.point.y <= baseY + 0.28f && !IsFurnitureCollider(c)) continue;

            return true;
        }
        return false;
    }

    private static bool IsBlockingStaticCollider(Collider c, float floorY, int waterLayer)
    {
        if (c == null || !c.enabled || c.isTrigger) return false;
        if (waterLayer >= 0 && c.gameObject.layer == waterLayer) return false;
        if (doorLeafColliders.Contains(c)) return false;
        if (c.GetComponentInParent<BasicBehaviour>() != null) return false;
        if (c.GetComponentInParent<ShadowEnemy>() != null) return false;
        if (c.GetComponentInParent<BossEnemy>() != null) return false;
        if (c.GetComponentInParent<BoatController>() != null) return false;

        string n = c.gameObject.name.ToLowerInvariant();
        if (n == "plane" || n.Contains("groundcollider") || n.Contains("safetyfloor") || n.Contains("walkablefloorsafety"))
        {
            return false;
        }

        // Ignore flat floor slabs sitting entirely at or below foot level
        Bounds cb = c.bounds;
        if (cb.max.y <= floorY + 0.14f) return false;
        // Ignore overhead ceilings/beams well above enemy head
        if (cb.min.y >= floorY + 1.95f) return false;

        return true;
    }

    private static bool HasClearGridLineOfSight(int idxA, int idxB)
    {
        int x0 = idxA % gridWidth;
        int z0 = idxA / gridWidth;
        int x1 = idxB % gridWidth;
        int z1 = idxB / gridWidth;

        Vector3 a = CellToWorld(x0, z0);
        Vector3 b = CellToWorld(x1, z1);

        // Verify intermediate grid cells along the straight line are all walkable and no furniture/wall sits in between
        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(z1 - z0)) * 2;
        if (steps <= 1) return true;

        int waterLayer = LayerMask.NameToLayer("Water");
        float baseY = Mathf.Max(a.y, b.y);
        Vector3 flatDir = b - a;
        flatDir.y = 0f;
        float dist = flatDir.magnitude;
        if (dist < 0.01f) return true;
        flatDir /= dist;

        // Sample intermediate cells for walkability (keeps enemy well clear of corners)
        for (int s = 1; s < steps; s++)
        {
            float t = s / (float)steps;
            Vector3 p = Vector3.Lerp(a, b, t);
            WorldToGridClamped(p, out int cx, out int cz);
            if (!walkable[cz * gridWidth + cx]) return false;

            WorldToUV(p, out float u, out float v);
            if (IsUVBlockedByFurniture(u, v, EnemyNavRadius)) return false;
        }

        // Cast 3-height rays + side shoulder rays to guarantee zero wall clipping on smoothed segments
        Vector3 perp = Vector3.Cross(Vector3.up, flatDir).normalized * 0.20f;
        float[] heights = { baseY + 0.34f, baseY + 0.80f, baseY + 1.38f };
        for (int hi = 0; hi < heights.Length; hi++)
        {
            float y = heights[hi];
            Vector3 oCenter = new Vector3(a.x, y, a.z);
            if (DoesRayHitStaticWall(oCenter, flatDir, dist, baseY, waterLayer)) return false;
            if (DoesRayHitStaticWall(oCenter + perp, flatDir, dist, baseY, waterLayer)) return false;
            if (DoesRayHitStaticWall(oCenter - perp, flatDir, dist, baseY, waterLayer)) return false;
        }

        return true;
    }

    // -------------------------------------------------------------------------
    // COORDINATE & A* HELPERS
    // -------------------------------------------------------------------------
    private static Transform FindLiveCabinRoot()
    {
        GameObject house = GameObject.Find("Cabin_House");
        if (house == null) return null;
        return house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
    }

    private static void WorldToUV(Vector3 worldPos, out float u, out float v)
    {
        Vector3 rel = worldPos - basisOrigin;
        u = rel.x * gridRight.x + rel.z * gridRight.z;
        v = rel.x * gridForward.x + rel.z * gridForward.z;
    }

    private static void WorldToGridClamped(Vector3 worldPos, out int gx, out int gz)
    {
        WorldToUV(worldPos, out float u, out float v);
        gx = Mathf.Clamp(Mathf.FloorToInt((u - gridMinU) / CellSize), 0, gridWidth - 1);
        gz = Mathf.Clamp(Mathf.FloorToInt((v - gridMinV) / CellSize), 0, gridHeight - 1);
    }

    private static Vector3 CellToWorld(int gx, int gz)
    {
        float u = gridMinU + (gx + 0.5f) * CellSize;
        float v = gridMinV + (gz + 0.5f) * CellSize;
        float y = cellFloorY[gz * gridWidth + gx];
        return new Vector3(
            basisOrigin.x + gridRight.x * u + gridForward.x * v,
            y,
            basisOrigin.z + gridRight.z * u + gridForward.z * v);
    }

    private static bool TryFindNearestWalkableCell(Vector3 originWorld, int cx, int cz, int maxRadius, out int outX, out int outZ)
    {
        int waterLayer = LayerMask.NameToLayer("Water");
        Vector3 originFlat = new Vector3(originWorld.x, cabinFloorY, originWorld.z);

        if (walkable[cz * gridWidth + cx])
        {
            Vector3 cellW = CellToWorld(cx, cz);
            originFlat.y = cellW.y;
            if (IsEdgeClearOfWalls(originFlat, cellW, waterLayer))
            {
                outX = cx;
                outZ = cz;
                return true;
            }
        }

        float bestClearDistSq = float.PositiveInfinity;
        int bestClearX = cx;
        int bestClearZ = cz;
        bool foundClear = false;

        float bestAnyDistSq = float.PositiveInfinity;
        int bestAnyX = cx;
        int bestAnyZ = cz;
        bool foundAny = false;

        for (int r = 0; r <= maxRadius; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int nz = cz + dz;
                if (nz < 0 || nz >= gridHeight) continue;
                for (int dx = -r; dx <= r; dx++)
                {
                    if (r > 0 && Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                    int nx = cx + dx;
                    if (nx < 0 || nx >= gridWidth) continue;
                    if (!walkable[nz * gridWidth + nx]) continue;

                    Vector3 cellW = CellToWorld(nx, nz);
                    float dSq = (cellW.x - originWorld.x) * (cellW.x - originWorld.x)
                                + (cellW.z - originWorld.z) * (cellW.z - originWorld.z);

                    if (dSq < bestAnyDistSq)
                    {
                        bestAnyDistSq = dSq;
                        bestAnyX = nx;
                        bestAnyZ = nz;
                        foundAny = true;
                    }

                    // Strictly prefer cells on the SAME side of any wall as originWorld (never snap through a brick wall!)
                    originFlat.y = cellW.y;
                    if (dSq < bestClearDistSq && IsEdgeClearOfWalls(originFlat, cellW, waterLayer))
                    {
                        bestClearDistSq = dSq;
                        bestClearX = nx;
                        bestClearZ = nz;
                        foundClear = true;
                    }
                }
            }
            if (foundClear)
            {
                outX = bestClearX;
                outZ = bestClearZ;
                return true;
            }
        }

        if (foundAny)
        {
            outX = bestAnyX;
            outZ = bestAnyZ;
            return true;
        }

        outX = cx;
        outZ = cz;
        return false;
    }

    private static void EncapsulateLocalBoundsInUV(
        Transform t, Bounds localBounds,
        ref float minU, ref float maxU, ref float minV, ref float maxV,
        out float minY, out float maxY)
    {
        minY = float.PositiveInfinity;
        maxY = float.NegativeInfinity;
        Vector3 c = localBounds.center;
        Vector3 e = localBounds.extents;

        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 wp = t.TransformPoint(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                    WorldToUV(wp, out float u, out float v);
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                    if (wp.y < minY) minY = wp.y;
                    if (wp.y > maxY) maxY = wp.y;
                }
            }
        }
    }

    private static void EncapsulateWorldBoundsInUV(
        Bounds wb, ref float minU, ref float maxU, ref float minV, ref float maxV)
    {
        Vector3 c = wb.center;
        Vector3 e = wb.extents;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 wp = new Vector3(c.x + sx * e.x, 0f, c.z + sz * e.z);
                WorldToUV(wp, out float u, out float v);
                if (u < minU) minU = u;
                if (u > maxU) maxU = u;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
        }
    }

    private static void EnsureAStarBuffers(int total)
    {
        if (gScore == null || gScore.Length != total)
        {
            gScore = new float[total];
            fScore = new float[total];
            cameFrom = new int[total];
            openStamp = new int[total];
            closedStamp = new int[total];
        }
    }

    private static float Heuristic(int x0, int z0, int x1, int z1)
    {
        float dx = Mathf.Abs(x1 - x0);
        float dz = Mathf.Abs(z1 - z0);
        return (dx + dz) + (1.4142f - 2f) * Mathf.Min(dx, dz);
    }

    private static void RelaxNeighbor(int current, int nx, int nz, float tentativeG, int gx, int gz)
    {
        if (nx < 0 || nx >= gridWidth || nz < 0 || nz >= gridHeight) return;
        int nIdx = nz * gridWidth + nx;
        if (!walkable[nIdx] || closedStamp[nIdx] == searchStamp) return;

        if (openStamp[nIdx] != searchStamp || tentativeG < gScore[nIdx])
        {
            cameFrom[nIdx] = current;
            gScore[nIdx] = tentativeG;
            fScore[nIdx] = tentativeG + Heuristic(nx, nz, gx, gz);
            openStamp[nIdx] = searchStamp;
            HeapPush(nIdx);
        }
    }

    private static void HeapPush(int node)
    {
        openHeap.Add(node);
        int i = openHeap.Count - 1;
        while (i > 0)
        {
            int parent = (i - 1) >> 1;
            if (fScore[openHeap[i]] >= fScore[openHeap[parent]]) break;
            int tmp = openHeap[i];
            openHeap[i] = openHeap[parent];
            openHeap[parent] = tmp;
            i = parent;
        }
    }

    private static int HeapPop()
    {
        int top = openHeap[0];
        int last = openHeap[openHeap.Count - 1];
        openHeap.RemoveAt(openHeap.Count - 1);
        if (openHeap.Count > 0)
        {
            openHeap[0] = last;
            int i = 0;
            int count = openHeap.Count;
            while (true)
            {
                int left = (i << 1) + 1;
                int right = left + 1;
                int smallest = i;
                if (left < count && fScore[openHeap[left]] < fScore[openHeap[smallest]]) smallest = left;
                if (right < count && fScore[openHeap[right]] < fScore[openHeap[smallest]]) smallest = right;
                if (smallest == i) break;
                int tmp = openHeap[i];
                openHeap[i] = openHeap[smallest];
                openHeap[smallest] = tmp;
                i = smallest;
            }
        }
        return top;
    }
}
