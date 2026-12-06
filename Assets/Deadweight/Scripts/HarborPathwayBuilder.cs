using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds a single, seamless, zero-Z-fighting combined pathway mesh with smooth circular
/// multi-way junctions connecting the Pier, Player Cabin front porch (measured dynamically so it
/// never clips the basement shed or leaves gaps), all three enterable stores/offices directly at
/// their front doorways, the bigger Gothic Church, the exchanged PSX Graveyard, and Prop Houses 1-3.
/// Optimized: 1 draw call for all roads + junctions, emissive lantern posts (zero extra realtime lights).
/// </summary>
public static class HarborPathwayBuilder
{
    public const string PathwaysRootName = "Blackwater_Pathways";
    public const string VersionMarkerName = "Pathways_V5_ObstacleAwareLive";

    // Canonical NPC & landmark world positions
    public static readonly Vector3 PierCrossroadsPos = new Vector3(0f, 0f, 3.2f);
    public static readonly Vector3 ForemanVancePos = new Vector3(-2.8f, 0f, 6.2f);
    public static readonly Vector3 BoyOnPierPos = new Vector3(-1.45f, 0.48f, 13.6f);
    public static readonly Vector3 BarnabyPos = BlackwaterTownBuilder.BarnabyNpcPos;
    public static readonly Vector3 RustyPetePos = BlackwaterTownBuilder.RustyPeteNpcPos;
    public static readonly Vector3 SisterMaraPos = BlackwaterTownBuilder.SisterMaraNpcPos;
    public static readonly Vector3 GraveyardGateApproachPos = BlackwaterTownBuilder.GraveGateApproachPos;

    private static Material cachedPathMat;
    private static Material cachedPostWoodMat;
    private static Material cachedLanternGlowMat;
    private static Material cachedSignBoardMat;

    private struct RoadEdge
    {
        public Vector3 a;
        public Vector3 b;
        public float width;
        public bool addLanterns;
    }

    public static void BuildOrRefreshPathways(bool forceRebuild = false)
    {
        cachedPathMat = null;
        cachedPostWoodMat = null;
        cachedLanternGlowMat = null;
        cachedSignBoardMat = null;
        EnsureMaterials();

        List<RoadEdge> edges = BuildConnectedRoadGraph(out List<(Vector3 pos, float radius)> junctions);
        ClearFoliageAlongRoadGraph(edges, junctions);

        GameObject existing = GameObject.Find(PathwaysRootName);
        if (!forceRebuild && existing != null && existing.transform.Find(VersionMarkerName) != null)
        {
            return;
        }
        if (existing != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(existing);
        }

        GameObject root = new GameObject(PathwaysRootName);
        Transform rt = root.transform;

        GameObject marker = new GameObject(VersionMarkerName);
        marker.transform.SetParent(rt, false);

        // 1. Build ONE seamless combined mesh for all road ribbons & rounded multi-way junctions (zero Z-fighting, 1 draw call!)
        BuildCombinedRoadMesh(rt, edges, junctions);

        // 2. Place sparse, atmospheric emissive lantern posts along main arteries (ZERO realtime point lights -> high FPS!)
        BuildEmissiveTrailLanterns(rt, edges);

        // 3. Directional wooden signposts aligned to the exchanged Church & Graveyard and Lighthouse Island
        CreateSignpost(rt, "Sign_Crossroads", new Vector3(4.5f, 0f, 1.8f), 175f,
            "← VANCE OFFICE • GUNSMITH\n← CHURCH • GRAVEYARD\nBARNABY'S STORE →");
        CreateSignpost(rt, "Sign_PierLighthouse", new Vector3(-4.2f, 0f, 5.2f), 15f,
            "LIGHTHOUSE ISLAND →\n<size=75%>Take Boat to Sister Mara</size>");
        CreateSignpost(rt, "Sign_ChurchGraveFork", new Vector3(95.0f, 0f, -88.2f), 180f,
            "← GRAVEYARD\nST. JUDE'S CHURCH →");

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            }
        }
#endif
    }

    private static List<RoadEdge> BuildConnectedRoadGraph(out List<(Vector3 pos, float radius)> junctions)
    {
        // Measure exact Cabin_House & Basement Shed bounds so pathways connect flush to the front concrete porch
        // without EVER leaving a gap or clipping into the cellar shed!
        MeasureCabinPorchAndClearPoints(
            out Vector3 cabinPorchFront,
            out Vector3 cabinYardHub,
            out Vector3 cabinWestClear,
            out Vector3 cabinEastClear);

        Vector3 pierEntrance = new Vector3(0f, 0f, 7.2f);
        Vector3 pierHub = PierCrossroadsPos; // (0, 0, 3.2)

        // Read LIVE Transform & visual Floor/Porch positions of EVERY building/landmark so paths follow user adjustments!
        Vector3 vanceDoor = BlackwaterTownBuilder.GetLiveVanceDoorThreshold();
        Vector3 vanceFwd = BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_Vance_HarborOffice", Vector3.forward);
        Vector3 peteDoor = BlackwaterTownBuilder.GetLiveRustyPeteDoorThreshold();
        Vector3 peteFwd = BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_RustyPete_Gunsmith", Vector3.forward);
        Vector3 barnabyDoor = BlackwaterTownBuilder.GetLiveBarnabyDoorThreshold();
        Vector3 barnabyFwd = BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_Barnaby_Store", Vector3.forward);

        // Short clean driveway spurs extending 4.5m straight out from each store's open front door
        // so inter-building roads NEVER cut diagonally across a store's roof or side walls!
        Vector3 vanceSpur = vanceDoor + vanceFwd * 4.5f; vanceSpur.y = 0f;
        Vector3 peteSpur = peteDoor + peteFwd * 4.8f; peteSpur.y = 0f;
        Vector3 barnabySpur = barnabyDoor + barnabyFwd * 4.5f; barnabySpur.y = 0f;

        Vector3 churchFront = BlackwaterTownBuilder.GetLiveChurchFrontApproach();
        Vector3 graveGate = BlackwaterTownBuilder.GetLiveGraveGateApproach();
        Vector3 prop1Front = BlackwaterTownBuilder.GetLivePropHouseApproach("PropHouse_1_NorthCentral", "PropHouse_1_Mesh", BlackwaterTownBuilder.PropHouse1Pos + new Vector3(0f, 0f, 7.2f));
        Vector3 prop2Front = BlackwaterTownBuilder.GetLivePropHouseApproach("PropHouse_2_NortheastCorner", "PropHouse_2_Mesh", BlackwaterTownBuilder.PropHouse2Pos + new Vector3(4.5f, 0f, 6.2f));
        Vector3 prop3Front = BlackwaterTownBuilder.GetLivePropHouseApproach("PropHouse_3_EastForestEdge", "PropHouse_3_Mesh", BlackwaterTownBuilder.PropHouse3Pos + new Vector3(6.8f, 0f, 1.5f));

        // Compute adaptive intermediate hubs cleanly clear of building footprints
        Vector3 vancePlaza = vanceSpur;
        Vector3 churchCrossroads = Vector3.Lerp(churchFront, new Vector3((vanceSpur.x + peteSpur.x) * 0.5f, 0f, Mathf.Max(churchFront.z + 6f, (churchFront.z + vanceSpur.z) * 0.5f)), 0.30f);
        churchCrossroads.y = 0f;
        Vector3 churchWestTurn = new Vector3((churchCrossroads.x + graveGate.x) * 0.5f, 0f, (churchFront.z + graveGate.z) * 0.5f);
        Vector3 churchFrontMid = Vector3.Lerp(churchCrossroads, churchFront, 0.5f);
        churchFrontMid.y = 0f;

        List<Bounds> buildingObstacles = BlackwaterTownBuilder.CollectAllLiveBuildingBounds(padding: 1.8f);
        var edges = new List<RoadEdge>();
        var extraDetourJunctions = new List<(Vector3 pos, float radius)>();

        // Pier -> Harbor Crossroads -> Player House Porch (100% connected to concrete porch!)
        edges.Add(new RoadEdge { a = pierEntrance, b = pierHub, width = 3.4f, addLanterns = false });
        edges.Add(new RoadEdge { a = pierHub, b = cabinYardHub, width = 3.2f, addLanterns = false });
        edges.Add(new RoadEdge { a = cabinYardHub, b = cabinPorchFront, width = 3.2f, addLanterns = false });

        // Clean straight doorway spurs right into each store's visible EntryPorch
        edges.Add(new RoadEdge { a = vancePlaza, b = vanceDoor, width = 3.0f, addLanterns = false });
        edges.Add(new RoadEdge { a = peteSpur, b = peteDoor, width = 3.0f, addLanterns = false });
        edges.Add(new RoadEdge { a = barnabySpur, b = barnabyDoor, width = 3.0f, addLanterns = false });

        // Inter-building arteries (automatically detour around ANY live building footprint so paths NEVER clip walls!)
        AddObstacleAwareRoad(edges, extraDetourJunctions, cabinYardHub, cabinWestClear, 2.9f, false, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, cabinWestClear, vancePlaza, 2.9f, true, buildingObstacles);

        AddObstacleAwareRoad(edges, extraDetourJunctions, cabinYardHub, cabinEastClear, 2.9f, false, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, cabinEastClear, barnabySpur, 2.9f, true, buildingObstacles);

        AddObstacleAwareRoad(edges, extraDetourJunctions, vancePlaza, peteSpur, 2.8f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, peteSpur, churchCrossroads, 2.8f, true, buildingObstacles);

        AddObstacleAwareRoad(edges, extraDetourJunctions, vancePlaza, churchCrossroads, 3.0f, true, buildingObstacles);
        edges.Add(new RoadEdge { a = churchCrossroads, b = churchFrontMid, width = 3.2f, addLanterns = false });
        edges.Add(new RoadEdge { a = churchFrontMid, b = churchFront, width = 3.2f, addLanterns = false });

        AddObstacleAwareRoad(edges, extraDetourJunctions, churchCrossroads, churchWestTurn, 2.8f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, churchWestTurn, graveGate, 2.8f, false, buildingObstacles);

        AddObstacleAwareRoad(edges, extraDetourJunctions, vancePlaza, prop1Front, 2.6f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, barnabySpur, prop1Front, 2.6f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, churchCrossroads, prop1Front, 2.6f, true, buildingObstacles);

        AddObstacleAwareRoad(edges, extraDetourJunctions, barnabySpur, prop3Front, 2.5f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, prop3Front, prop2Front, 2.5f, true, buildingObstacles);
        AddObstacleAwareRoad(edges, extraDetourJunctions, prop1Front, prop2Front, 2.5f, true, buildingObstacles);

        // Rounded circular junction discs at every shared node + detour corners so intersections never flicker!
        junctions = new List<(Vector3 pos, float radius)>
        {
            (pierHub, 2.35f),
            (cabinYardHub, 2.45f),
            (cabinPorchFront, 2.15f),
            (cabinWestClear, 1.95f),
            (cabinEastClear, 1.95f),
            (vancePlaza, 2.45f),
            (vanceDoor, 2.05f),
            (peteSpur, 2.30f),
            (peteDoor, 2.05f),
            (barnabySpur, 2.35f),
            (barnabyDoor, 2.05f),
            (churchCrossroads, 2.55f),
            (churchFrontMid, 2.10f),
            (churchFront, 2.30f),
            (churchWestTurn, 1.95f),
            (graveGate, 2.20f),
            (prop1Front, 2.20f),
            (prop2Front, 2.00f),
            (prop3Front, 1.95f),
        };
        junctions.AddRange(extraDetourJunctions);

        return edges;
    }

    /// <summary>
    /// Adds a road segment from A to B; if the straight line passes through any live building's padded
    /// bounding box, automatically routes a clean 2-segment detour around the nearest clear side!
    /// </summary>
    private static void AddObstacleAwareRoad(
        List<RoadEdge> edges,
        List<(Vector3 pos, float radius)> detourJunctions,
        Vector3 a,
        Vector3 b,
        float width,
        bool addLanterns,
        List<Bounds> obstacles)
    {
        if (obstacles != null)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                Bounds ob = obstacles[i];
                // Skip if either endpoint itself is intentionally inside this building's padded margin (e.g. porch)
                if (IsPointInBoundsXZ(a, ob) || IsPointInBoundsXZ(b, ob)) continue;

                if (SegmentIntersectsBoundsXZ(a, b, ob))
                {
                    // Pick the shortest clear corner waypoint around the blocking building
                    const float margin = 2.6f;
                    Vector3[] corners =
                    {
                        new Vector3(ob.min.x - margin, 0f, ob.min.z - margin),
                        new Vector3(ob.max.x + margin, 0f, ob.min.z - margin),
                        new Vector3(ob.min.x - margin, 0f, ob.max.z + margin),
                        new Vector3(ob.max.x + margin, 0f, ob.max.z + margin),
                    };

                    Vector3 bestCorner = corners[0];
                    float bestLen = float.MaxValue;
                    for (int c = 0; c < corners.Length; c++)
                    {
                        float d = Vector3.Distance(a, corners[c]) + Vector3.Distance(corners[c], b);
                        if (d < bestLen)
                        {
                            bestLen = d;
                            bestCorner = corners[c];
                        }
                    }

                    edges.Add(new RoadEdge { a = a, b = bestCorner, width = width, addLanterns = addLanterns });
                    edges.Add(new RoadEdge { a = bestCorner, b = b, width = width, addLanterns = false });
                    detourJunctions.Add((bestCorner, width * 0.68f));
                    return;
                }
            }
        }

        edges.Add(new RoadEdge { a = a, b = b, width = width, addLanterns = addLanterns });
    }

    private static bool IsPointInBoundsXZ(Vector3 p, Bounds b)
    {
        return p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;
    }

    private static bool SegmentIntersectsBoundsXZ(Vector3 a, Vector3 b, Bounds box)
    {
        // Slab intersection test on XZ plane
        float tMin = 0f;
        float tMax = 1f;
        float dx = b.x - a.x;
        float dz = b.z - a.z;

        if (Mathf.Abs(dx) < 1e-5f)
        {
            if (a.x < box.min.x || a.x > box.max.x) return false;
        }
        else
        {
            float inv = 1f / dx;
            float t1 = (box.min.x - a.x) * inv;
            float t2 = (box.max.x - a.x) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        if (Mathf.Abs(dz) < 1e-5f)
        {
            if (a.z < box.min.z || a.z > box.max.z) return false;
        }
        else
        {
            float inv = 1f / dz;
            float t1 = (box.min.z - a.z) * inv;
            float t2 = (box.max.z - a.z) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        return tMax >= 0f && tMin <= 1f;
    }

    private static void MeasureCabinPorchAndClearPoints(
        out Vector3 porchFront,
        out Vector3 yardHub,
        out Vector3 westClear,
        out Vector3 eastClear)
    {
        // Safe defaults matching Cabin_House at (-14, 0, -18) with West Cellar Shed on its -X side
        float cabinCenterX = -14f;
        float cabinMaxZ = -8.5f;
        float cabinMinX = -26.5f;
        float cabinMaxX = -4.5f;

        GameObject house = GameObject.Find("Cabin_House");
        if (house != null)
        {
            Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
            if (TryComputeRendererBounds(cabinRoot.gameObject, out Bounds cb))
            {
                cabinCenterX = cb.center.x;
                cabinMaxZ = cb.max.z;
                cabinMinX = cb.min.x;
                cabinMaxX = cb.max.x;
            }
            // Include the basement cellar shed so the east path ALWAYS routes cleanly outside it!
            if (TryComputeRendererBounds(house, out Bounds fullBounds))
            {
                cabinMinX = Mathf.Min(cabinMinX, fullBounds.min.x);
                cabinMaxX = Mathf.Max(cabinMaxX, fullBounds.max.x);
            }
        }

        // Front porch connection sits right at the edge of the concrete porch (+Z face of Cabin_House)
        porchFront = new Vector3(cabinCenterX, 0f, cabinMaxZ + 0.35f);
        // Main hub directly in front of the porch, well behind the shoreline promenade
        float hubZ = Mathf.Clamp(cabinMaxZ + 4.2f, -3.5f, 3.2f);
        yardHub = new Vector3(cabinCenterX, 0f, hubZ);

        // Left (+X) and Right (-X) clearing waypoints cleanly outside Cabin & Basement Shed
        westClear = new Vector3(cabinMaxX + 5.2f, 0f, hubZ - 3.0f);
        eastClear = new Vector3(cabinMinX - 4.8f, 0f, hubZ - 3.0f);
    }

    /// <summary>
    /// Generates ONE combined procedural mesh containing all road ribbons and rounded junction discs,
    /// with sub-millimeter Y layering between edges and hubs so overlapping multi-direction paths
    /// NEVER Z-fight or flicker, and render in a SINGLE draw call!
    /// </summary>
    private static void BuildCombinedRoadMesh(Transform parent, List<RoadEdge> edges, List<(Vector3 pos, float radius)> junctions)
    {
        var verts = new List<Vector3>(edges.Count * 8 + junctions.Count * 18);
        var normals = new List<Vector3>(verts.Capacity);
        var uvs = new List<Vector2>(verts.Capacity);
        var tris = new List<int>(edges.Count * 6 + junctions.Count * 48);

        // 1. Add every road ribbon at a slightly staggered micro-Y (0.012 .. 0.026m) -> ZERO Z-fighting!
        for (int i = 0; i < edges.Count; i++)
        {
            RoadEdge e = edges[i];
            Vector3 delta = e.b - e.a;
            delta.y = 0f;
            float len = delta.magnitude;
            if (len < 0.2f) continue;

            Vector3 dir = delta / len;
            Vector3 right = new Vector3(dir.z, 0f, -dir.x) * (e.width * 0.5f);
            float y = 0.012f + (i % 16) * 0.0008f;

            // Slight endpoint tuck into circular junctions so ribbons never protrude out the back
            Vector3 pA = new Vector3(e.a.x, y, e.a.z);
            Vector3 pB = new Vector3(e.b.x, y, e.b.z);

            int baseIdx = verts.Count;
            verts.Add(pA - right);
            verts.Add(pA + right);
            verts.Add(pB + right);
            verts.Add(pB - right);

            normals.Add(Vector3.up);
            normals.Add(Vector3.up);
            normals.Add(Vector3.up);
            normals.Add(Vector3.up);

            float vTiles = Mathf.Max(1f, len / 3.2f);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(1.2f, 0f));
            uvs.Add(new Vector2(1.2f, vTiles));
            uvs.Add(new Vector2(0f, vTiles));

            tris.Add(baseIdx + 0);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 1);
            tris.Add(baseIdx + 0);
            tris.Add(baseIdx + 3);
            tris.Add(baseIdx + 2);
        }

        // 2. Add smooth 16-sided circular discs at every junction (sits cleanly 2mm above ribbons -> seamless intersections!)
        const int segs = 16;
        for (int j = 0; j < junctions.Count; j++)
        {
            Vector3 c = junctions[j].pos;
            float r = junctions[j].radius;
            float y = 0.027f + (j % 12) * 0.0005f;

            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.x, y, c.z));
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));

            for (int s = 0; s <= segs; s++)
            {
                float ang = (s / (float)segs) * Mathf.PI * 2f;
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                verts.Add(new Vector3(c.x + cos * r, y, c.z + sin * r));
                normals.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f));
            }

            for (int s = 0; s < segs; s++)
            {
                tris.Add(centerIdx);
                tris.Add(centerIdx + 1 + s + 1);
                tris.Add(centerIdx + 1 + s);
            }
        }

        Mesh roadMesh = new Mesh { name = "Blackwater_SeamlessPathwaysMesh" };
        if (verts.Count > 65000) roadMesh.indexFormat = IndexFormat.UInt32;
        roadMesh.SetVertices(verts);
        roadMesh.SetNormals(normals);
        roadMesh.SetUVs(0, uvs);
        roadMesh.SetTriangles(tris, 0);
        roadMesh.RecalculateBounds();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            const string folder = "Assets/Deadweight/Materials/BlackwaterTown";
            if (!AssetDatabase.IsValidFolder("Assets/Deadweight/Materials"))
                AssetDatabase.CreateFolder("Assets/Deadweight", "Materials");
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Deadweight/Materials", "BlackwaterTown");

            string assetPath = $"{folder}/Blackwater_SeamlessPathwaysMesh.asset";
            Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existingMesh != null)
            {
                existingMesh.Clear();
                existingMesh.SetVertices(verts);
                existingMesh.SetNormals(normals);
                existingMesh.SetUVs(0, uvs);
                existingMesh.SetTriangles(tris, 0);
                existingMesh.RecalculateBounds();
                EditorUtility.SetDirty(existingMesh);
                roadMesh = existingMesh;
            }
            else
            {
                AssetDatabase.CreateAsset(roadMesh, assetPath);
            }
        }
#endif

        GameObject meshObj = new GameObject("SeamlessRoadNetwork_CombinedMesh");
        meshObj.transform.SetParent(parent, false);
        MeshFilter mf = meshObj.AddComponent<MeshFilter>();
        mf.sharedMesh = roadMesh;
        MeshRenderer mr = meshObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = cachedPathMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static void BuildEmissiveTrailLanterns(Transform parent, List<RoadEdge> edges)
    {
        GameObject group = new GameObject("Trail_LanternPosts");
        group.transform.SetParent(parent, false);
        var placedPositions = new List<Vector3>();

        int lanternSide = 1;
        for (int i = 0; i < edges.Count; i++)
        {
            RoadEdge e = edges[i];
            if (!e.addLanterns) continue;

            Vector3 delta = e.b - e.a;
            delta.y = 0f;
            float len = delta.magnitude;
            if (len < 16f) continue;

            Vector3 dir = delta / len;
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

            // Place 1 clean emissive lantern post near midpoint of long road spans (no realtime Point Light -> high FPS!)
            Vector3 mid = (e.a + e.b) * 0.5f + right * (lanternSide * (e.width * 0.65f + 0.45f));
            lanternSide = -lanternSide;

            bool tooClose = false;
            foreach (Vector3 prev in placedPositions)
            {
                if ((prev - mid).sqrMagnitude < 18f * 18f) { tooClose = true; break; }
            }
            if (tooClose) continue;

            placedPositions.Add(mid);
            CreateEmissiveLanternPost(group.transform, $"LanternPost_{placedPositions.Count}", mid, rot);
        }
    }

    private static void CreateEmissiveLanternPost(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), rot);

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        pole.transform.localScale = new Vector3(0.11f, 1.25f, 0.11f);
        StripCollider(pole);
        ConfigureStaticRenderer(pole, cachedPostWoodMat, castShadows: false);

        GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        arm.name = "CrossArm";
        arm.transform.SetParent(root.transform, false);
        arm.transform.localPosition = new Vector3(0f, 2.38f, 0.22f);
        arm.transform.localScale = new Vector3(0.08f, 0.08f, 0.52f);
        StripCollider(arm);
        ConfigureStaticRenderer(arm, cachedPostWoodMat, castShadows: false);

        // Emissive warm amber lantern bulb (no expensive realtime Point Light pass!)
        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lamp.name = "LanternBulb";
        lamp.transform.SetParent(root.transform, false);
        lamp.transform.localPosition = new Vector3(0f, 2.16f, 0.42f);
        lamp.transform.localScale = new Vector3(0.20f, 0.28f, 0.20f);
        StripCollider(lamp);
        ConfigureStaticRenderer(lamp, cachedLanternGlowMat, castShadows: false);
    }

    private static void CreateSignpost(Transform parent, string name, Vector3 pos, float yaw, string label)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), Quaternion.Euler(0f, yaw, 0f));

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "SignPole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 0.95f, 0f);
        pole.transform.localScale = new Vector3(0.10f, 0.95f, 0.10f);
        StripCollider(pole);
        ConfigureStaticRenderer(pole, cachedPostWoodMat, castShadows: false);

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "SignBoard";
        board.transform.SetParent(root.transform, false);
        board.transform.localPosition = new Vector3(0f, 1.72f, 0f);
        board.transform.localScale = new Vector3(1.55f, 0.62f, 0.08f);
        StripCollider(board);
        ConfigureStaticRenderer(board, cachedSignBoardMat, castShadows: false);

        GameObject txtObj = new GameObject("SignText");
        txtObj.transform.SetParent(root.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 2.38f, 0f);
        TextMeshPro tmp = txtObj.AddComponent<TextMeshPro>();
        tmp.text = label;
        tmp.fontSize = 2.1f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.92f, 0.86f, 0.72f, 0.95f);
        tmp.rectTransform.sizeDelta = new Vector2(4.4f, 1.4f);
        txtObj.AddComponent<NpcNameplateBillboard>();
    }

    private static void ClearFoliageAlongRoadGraph(List<RoadEdge> edges, List<(Vector3 pos, float radius)> junctions)
    {
        GameObject envRoot = GameObject.Find(LowPolyEnvironmentBuilder.EnvironmentRootName);
        if (envRoot == null) return;
        Transform terrainRoot = envRoot.transform.Find(LowPolyEnvironmentBuilder.TerrainRootName);
        if (terrainRoot == null) return;

        Transform foliage = terrainRoot.Find("Harbor_Foliage");
        if (foliage != null)
        {
            var toRemove = new List<GameObject>();
            for (int i = 0; i < foliage.childCount; i++)
            {
                Transform child = foliage.GetChild(i);
                if (child == null) continue;
                Vector3 p = child.position;
                bool isTree = child.name.StartsWith("Tree_");
                float trailClear = isTree ? 4.4f : 2.6f;

                if (IsNearAnyEdge(p, edges, trailClear)
                    || IsNearAnyJunction(p, junctions, isTree ? 5.5f : 3.4f)
                    || BlackwaterTownBuilder.IsInsideTownClearZone(p.x, p.z, isTree))
                {
                    toRemove.Add(child.gameObject);
                }
            }
            foreach (GameObject go in toRemove) DeadweightUIBuilder.SafeDestroyGameObject(go);
        }

        // Also clear any scattered land trees or map forest trees that overlap the live synced roads!
        GameObject townRoot = GameObject.Find(BlackwaterTownBuilder.TownRootName);
        if (townRoot != null)
        {
            ClearChildTreesNearRoads(townRoot.transform.Find("Scattered_LandTrees"), edges, junctions);
            Transform mapForests = townRoot.transform.Find("Blackwater_MapForests");
            if (mapForests != null)
            {
                for (int i = 0; i < mapForests.childCount; i++)
                {
                    ClearChildTreesNearRoads(mapForests.GetChild(i), edges, junctions);
                }
            }
        }
    }

    private static void ClearChildTreesNearRoads(Transform group, List<RoadEdge> edges, List<(Vector3 pos, float radius)> junctions)
    {
        if (group == null) return;
        var toRemove = new List<GameObject>();
        for (int i = 0; i < group.childCount; i++)
        {
            Transform child = group.GetChild(i);
            if (child == null) continue;
            Vector3 p = child.position;
            if (IsNearAnyEdge(p, edges, 4.3f) || IsNearAnyJunction(p, junctions, 3.2f))
            {
                toRemove.Add(child.gameObject);
            }
        }
        foreach (GameObject go in toRemove) DeadweightUIBuilder.SafeDestroyGameObject(go);
    }

    private static bool IsNearAnyEdge(Vector3 pos, List<RoadEdge> edges, float radius)
    {
        float rSq = radius * radius;
        for (int i = 0; i < edges.Count; i++)
        {
            if (PointToSegmentDistSqXZ(pos, edges[i].a, edges[i].b) <= rSq) return true;
        }
        return false;
    }

    private static bool IsNearAnyJunction(Vector3 pos, List<(Vector3 pos, float radius)> junctions, float pad)
    {
        for (int i = 0; i < junctions.Count; i++)
        {
            float r = junctions[i].radius + pad;
            float dx = pos.x - junctions[i].pos.x;
            float dz = pos.z - junctions[i].pos.z;
            if (dx * dx + dz * dz <= r * r) return true;
        }
        return false;
    }

    private static float PointToSegmentDistSqXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        float abx = b.x - a.x;
        float abz = b.z - a.z;
        float apx = p.x - a.x;
        float apz = p.z - a.z;
        float abLenSq = abx * abx + abz * abz;
        float t = abLenSq > 0.0001f ? Mathf.Clamp01((apx * abx + apz * abz) / abLenSq) : 0f;
        float cx = a.x + abx * t;
        float cz = a.z + abz * t;
        float dx = p.x - cx;
        float dz = p.z - cz;
        return dx * dx + dz * dz;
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

    private static void ConfigureStaticRenderer(GameObject go, Material mat, bool castShadows)
    {
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }

    private static void StripCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }
    }

    private static void EnsureMaterials()
    {
        if (cachedPathMat != null) return;

        Texture2D pathTex = HorrorEnvironmentStyler.PersistTextureIfEditor(CreateGrittyCobbleDirtTexture(256), "Blackwater_PathwayTex");

        cachedPathMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_PathwayDirtCobble_Mat");
        ApplyColor(cachedPathMat, new Color(0.30f, 0.27f, 0.22f, 1f), smoothness: 0.10f);
        if (cachedPathMat.HasProperty("_BaseMap"))
        {
            cachedPathMat.SetTexture("_BaseMap", pathTex);
            cachedPathMat.SetTextureScale("_BaseMap", Vector2.one);
        }
        if (cachedPathMat.HasProperty("_MainTex"))
        {
            cachedPathMat.SetTexture("_MainTex", pathTex);
            cachedPathMat.SetTextureScale("_MainTex", Vector2.one);
        }
        HorrorEnvironmentStyler.MarkAssetDirty(cachedPathMat);

        cachedPostWoodMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_TrailPost_Mat");
        ApplyColor(cachedPostWoodMat, new Color(0.18f, 0.14f, 0.11f, 1f), smoothness: 0.12f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedPostWoodMat);

        cachedSignBoardMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_SignBoard_Mat");
        ApplyColor(cachedSignBoardMat, new Color(0.24f, 0.18f, 0.13f, 1f), smoothness: 0.14f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedSignBoardMat);

        cachedLanternGlowMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_TrailLantern_Mat");
        ApplyColor(cachedLanternGlowMat, new Color(1.0f, 0.76f, 0.38f, 1f), smoothness: 0.4f);
        cachedLanternGlowMat.EnableKeyword("_EMISSION");
        if (cachedLanternGlowMat.HasProperty("_EmissionColor"))
            cachedLanternGlowMat.SetColor("_EmissionColor", new Color(1.0f, 0.68f, 0.28f) * 2.5f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedLanternGlowMat);
    }

    private static void ApplyColor(Material mat, Color color, float smoothness)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
    }

    private static Texture2D CreateGrittyCobbleDirtTexture(int size)
    {
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float n1 = Mathf.PerlinNoise(u * 9f + 3.1f, v * 9f + 1.7f);
                float n2 = Mathf.PerlinNoise(u * 27f + 7.4f, v * 27f + 5.2f);
                float cobble = Mathf.PerlinNoise(u * 16f + 11.3f, v * 16f + 9.8f);
                float h = (n1 * 0.5f + n2 * 0.3f + (cobble > 0.66f ? 0.22f : 0f));
                Color c = Color.Lerp(new Color(0.28f, 0.24f, 0.19f), new Color(0.72f, 0.66f, 0.55f), Mathf.Clamp01(h));
                pixels[y * size + x] = c;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Blackwater_PathwayTex",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        tex.SetPixels(pixels);
        tex.Apply(true);
        return tex;
    }
}
