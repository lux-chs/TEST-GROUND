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
    public const string VersionMarkerName = "Pathways_V9_AlignedProportionalSigns";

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

        // 3. Directional wooden signposts (aligned to real world bearings: Upper arrow=+X, Lower arrow=+Z)
        // Crossroads (yaw 152): Upper (+X) points straight to Barnaby's Store; Lower (+Z) points down main road to Vance/Gunsmith/Church
        CreateSignpost(rt, "Sign_Crossroads", new Vector3(4.5f, 0f, 1.8f), 152f,
            "BARNABY'S STORE||VANCE OFFICE • GUNSMITH\nCHURCH • GRAVEYARD");
        // Pier & Lighthouse (yaw 322): Upper (+X) points straight to Pier & Boat; Lower (+Z) points straight across the bay to Lighthouse Island
        CreateSignpost(rt, "Sign_PierLighthouse", new Vector3(-4.2f, 0f, 5.2f), 322f,
            "PIER & BOAT||LIGHTHOUSE ISLAND\nSISTER MARA");
        // Church & Graveyard Fork (yaw 135): Upper (+X) points SW to St. Jude's Church; Lower (+Z) points SE to Graveyard
        CreateSignpost(rt, "Sign_ChurchGraveFork", new Vector3(95.0f, 0f, -84.0f), 135f,
            "ST. JUDE'S CHURCH||GRAVEYARD");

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
        EngravedSignpostBuilder.CreateEngravedSignpost(
            parent,
            name,
            new Vector3(pos.x, 0f, pos.z),
            yaw,
            label,
            uniformScale: 1.0f);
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

    // -------------------------------------------------------------------------
    // SHARED TOWN ROAD & STORE DOORWAY ROUTER (Used by Auto-Play Bot & Objective Trail!)
    // -------------------------------------------------------------------------
    private struct StoreDoorInfo
    {
        public string buildingName;
        public Bounds interiorBounds;
        public Vector3 frontDir;
        public Vector3 insideDoorPoint;
        public Vector3 outsideDoorThreshold;
        public Vector3 roadSpur;
    }

    private static readonly List<Vector3> cachedRoadNodes = new List<Vector3>(32);
    private static readonly List<List<(int to, float cost)>> cachedRoadAdj = new List<List<(int to, float cost)>>(32);
    private static readonly List<Bounds> cachedTownBuildingBounds = new List<Bounds>(12);
    private static readonly List<StoreDoorInfo> cachedStoreDoors = new List<StoreDoorInfo>(4);
    private static float nextTownGraphCacheTime = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTownNavigationCache()
    {
        cachedRoadNodes.Clear();
        cachedRoadAdj.Clear();
        cachedTownBuildingBounds.Clear();
        cachedStoreDoors.Clear();
        nextTownGraphCacheTime = -10f;
    }

    public static void InvalidateTownNavigationCache()
    {
        nextTownGraphCacheTime = -10f;
    }

    private static void EnsureTownNavigationGraph()
    {
        if (cachedRoadNodes.Count > 0 && Time.unscaledTime < nextTownGraphCacheTime) return;
        nextTownGraphCacheTime = Time.unscaledTime + 6.0f;

        cachedRoadNodes.Clear();
        cachedRoadAdj.Clear();
        cachedTownBuildingBounds.Clear();
        cachedStoreDoors.Clear();

        List<RoadEdge> edges = BuildConnectedRoadGraph(out _);
        List<Bounds> liveBounds = BlackwaterTownBuilder.CollectAllLiveBuildingBounds(padding: 1.05f);
        if (liveBounds != null) cachedTownBuildingBounds.AddRange(liveBounds);

        // Build compact undirected adjacency graph from the exact visual road edges
        for (int i = 0; i < edges.Count; i++)
        {
            int idxA = GetOrAddRoadNode(edges[i].a);
            int idxB = GetOrAddRoadNode(edges[i].b);
            if (idxA == idxB) continue;
            float dist = Vector2.Distance(
                new Vector2(cachedRoadNodes[idxA].x, cachedRoadNodes[idxA].z),
                new Vector2(cachedRoadNodes[idxB].x, cachedRoadNodes[idxB].z));
            AddRoadAdjacency(idxA, idxB, dist);
            AddRoadAdjacency(idxB, idxA, dist);
        }

        // Cache live enterable store bounds + doorway waypoints (Barnaby, Rusty Pete, Vance Office)
        CacheStoreDoor("Building_Barnaby_Store", BlackwaterTownBuilder.GetLiveBarnabyDoorThreshold(),
            BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_Barnaby_Store", Vector3.forward));
        CacheStoreDoor("Building_RustyPete_Gunsmith", BlackwaterTownBuilder.GetLiveRustyPeteDoorThreshold(),
            BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_RustyPete_Gunsmith", Vector3.forward));
        CacheStoreDoor("Building_Vance_HarborOffice", BlackwaterTownBuilder.GetLiveVanceDoorThreshold(),
            BlackwaterTownBuilder.GetLiveBuildingFrontDir("Building_Vance_HarborOffice", Vector3.forward));
    }

    private static void CacheStoreDoor(string buildingName, Vector3 doorThreshold, Vector3 frontDir)
    {
        GameObject obj = GameObject.Find(buildingName);
        if (obj == null) return;

        Transform floorTf = obj.transform.Find("Floor");
        Renderer[] rends = floorTf != null
            ? floorTf.GetComponentsInChildren<Renderer>(true)
            : obj.GetComponentsInChildren<Renderer>(true);
        bool init = false;
        Bounds b = default;
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null) continue;
            if (!init) { b = rends[i].bounds; init = true; }
            else b.Encapsulate(rends[i].bounds);
        }
        if (!init) return;

        b.Expand(new Vector3(0.45f, 6f, 0.45f));
        frontDir.y = 0f;
        if (frontDir.sqrMagnitude < 0.001f) frontDir = Vector3.forward;
        frontDir.Normalize();

        Vector3 threshold = new Vector3(doorThreshold.x, 0f, doorThreshold.z);
        Vector3 spur = threshold + frontDir * 4.8f;
        Vector3 inside = threshold - frontDir * 2.1f;

        cachedStoreDoors.Add(new StoreDoorInfo
        {
            buildingName = buildingName,
            interiorBounds = b,
            frontDir = frontDir,
            insideDoorPoint = inside,
            outsideDoorThreshold = threshold,
            roadSpur = spur
        });
    }

    private static int GetOrAddRoadNode(Vector3 pos)
    {
        Vector3 flat = new Vector3(pos.x, 0f, pos.z);
        for (int i = 0; i < cachedRoadNodes.Count; i++)
        {
            if (Vector2.Distance(new Vector2(cachedRoadNodes[i].x, cachedRoadNodes[i].z), new Vector2(flat.x, flat.z)) < 0.85f)
            {
                return i;
            }
        }
        cachedRoadNodes.Add(flat);
        cachedRoadAdj.Add(new List<(int to, float cost)>(4));
        return cachedRoadNodes.Count - 1;
    }

    private static void AddRoadAdjacency(int from, int to, float cost)
    {
        var list = cachedRoadAdj[from];
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].to == to) return;
        }
        list.Add((to, cost));
    }

    /// <summary>
    /// Returns true if worldPos is inside one of the enterable town stores (Barnaby, Rusty Pete, Vance Office)
    /// and outputs its clean interior-doorway, porch threshold, and road spur waypoints.
    /// </summary>
    public static bool TryGetStoreDoorwayForPoint(
        Vector3 worldPos,
        out string buildingName,
        out Vector3 insideDoorPoint,
        out Vector3 outsideDoorThreshold,
        out Vector3 roadSpur)
    {
        EnsureTownNavigationGraph();
        for (int i = 0; i < cachedStoreDoors.Count; i++)
        {
            StoreDoorInfo s = cachedStoreDoors[i];
            if (IsPointInBoundsXZ(worldPos, s.interiorBounds))
            {
                buildingName = s.buildingName;
                insideDoorPoint = s.insideDoorPoint;
                outsideDoorThreshold = s.outsideDoorThreshold;
                roadSpur = s.roadSpur;
                return true;
            }
        }
        buildingName = null;
        insideDoorPoint = worldPos;
        outsideDoorThreshold = worldPos;
        roadSpur = worldPos;
        return false;
    }

    public static bool DoesOutdoorSegmentHitAnyBuilding(Vector3 a, Vector3 b, float extraMargin = 0f)
    {
        EnsureTownNavigationGraph();
        for (int i = 0; i < cachedTownBuildingBounds.Count; i++)
        {
            Bounds box = cachedTownBuildingBounds[i];
            if (extraMargin > 0.01f) box.Expand(new Vector3(extraMargin * 2f, 0f, extraMargin * 2f));
            if (IsPointInBoundsXZ(a, box) || IsPointInBoundsXZ(b, box)) continue;
            if (SegmentIntersectsBoundsXZ(a, b, box)) return true;
        }
        return false;
    }

    /// <summary>
    /// Builds an obstacle-free outdoor town route from fromWorld to toWorld using the live road network,
    /// routing cleanly out of/into store front doors and around Cabin_House & all town buildings.
    /// </summary>
    public static bool TryBuildOutdoorTownRoute(Vector3 fromWorld, Vector3 toWorld, List<Vector3> outWaypoints)
    {
        outWaypoints.Clear();
        EnsureTownNavigationGraph();

        bool startInStore = TryGetStoreDoorwayForPoint(fromWorld, out string startStoreName, out Vector3 startInsideDoor, out Vector3 startDoorOut, out Vector3 startSpur);
        bool endInStore = TryGetStoreDoorwayForPoint(toWorld, out string endStoreName, out Vector3 endInsideDoor, out Vector3 endDoorOut, out Vector3 endSpur);

        // Same store interior -> straight line inside the store
        if (startInStore && endInStore && startStoreName == endStoreName)
        {
            outWaypoints.Add(toWorld);
            return true;
        }

        Vector3 outdoorStart = fromWorld;
        Vector3 outdoorEnd = toWorld;

        // 1. If starting inside a store, exit strictly FORWARD through its open front door onto the road spur
        //    (never add any exit staging waypoint that is already behind the player!)
        if (startInStore)
        {
            Vector3 exitDir = (startSpur - startInsideDoor);
            exitDir.y = 0f;
            if (exitDir.sqrMagnitude < 0.001f) exitDir = Vector3.forward;
            exitDir.Normalize();

            if (Vector3.Dot(startInsideDoor - fromWorld, exitDir) > 0.35f)
            {
                AppendUniqueWaypoint(outWaypoints, startInsideDoor, fromWorld);
            }
            if (Vector3.Dot(startDoorOut - fromWorld, exitDir) > 0.35f)
            {
                AppendUniqueWaypoint(outWaypoints, startDoorOut, fromWorld);
            }
            if (Vector3.Dot(startSpur - fromWorld, exitDir) > 0.35f)
            {
                AppendUniqueWaypoint(outWaypoints, startSpur, fromWorld);
            }
            outdoorStart = startSpur;
        }

        if (endInStore)
        {
            outdoorEnd = endSpur;
        }

        // 2. Check if outdoorStart -> outdoorEnd is blocked by ANY building (Cabin_House, stores, prop houses)
        //    or crosses onto/off the narrow wooden pier
        bool startOnPier = outdoorStart.z > 7.4f && Mathf.Abs(outdoorStart.x) < 2.8f;
        bool endOnPier = outdoorEnd.z > 7.4f && Mathf.Abs(outdoorEnd.x) < 2.8f;
        float outdoorDist = Vector2.Distance(new Vector2(outdoorStart.x, outdoorStart.z), new Vector2(outdoorEnd.x, outdoorEnd.z));
        bool blockedByBuilding = outdoorDist > 1.5f && DoesOutdoorSegmentHitAnyBuilding(outdoorStart, outdoorEnd, 0.35f);

        // Also follow road graph when traveling long distances across town (> 22m) OR whenever blocked by a building
        bool useRoadGraph = cachedRoadNodes.Count >= 2 && (blockedByBuilding || outdoorDist > 22f || startInStore || endInStore);

        if (useRoadGraph && outdoorDist > 2.5f)
        {
            int startNode = FindBestRoadNodeForPoint(outdoorStart, outdoorEnd, excludeStoreDoor: startInStore ? startDoorOut : (Vector3?)null);
            int endNode = FindBestRoadNodeForPoint(outdoorEnd, outdoorStart, excludeStoreDoor: endInStore ? endDoorOut : (Vector3?)null);

            if (startNode >= 0 && endNode >= 0)
            {
                var nodePath = RunRoadDijkstra(startNode, endNode);
                if (nodePath != null && nodePath.Count > 0)
                {
                    // Skip leading road node if walking to it backtracks behind our path to the second node
                    int firstIdx = 0;
                    if (nodePath.Count >= 2)
                    {
                        Vector3 n0 = cachedRoadNodes[nodePath[0]];
                        Vector3 n1 = cachedRoadNodes[nodePath[1]];
                        if (!DoesOutdoorSegmentHitAnyBuilding(outdoorStart, n1, 0.25f)
                            && Vector2.Distance(new Vector2(outdoorStart.x, outdoorStart.z), new Vector2(n1.x, n1.z))
                               < Vector2.Distance(new Vector2(n0.x, n0.z), new Vector2(n1.x, n1.z)) + 1.5f)
                        {
                            firstIdx = 1;
                        }
                    }

                    // Skip trailing road node if outdoorEnd is already past it without hitting a building
                    int lastIdx = nodePath.Count - 1;
                    if (lastIdx - firstIdx >= 1)
                    {
                        Vector3 nPrev = cachedRoadNodes[nodePath[lastIdx - 1]];
                        Vector3 nLast = cachedRoadNodes[nodePath[lastIdx]];
                        if (!DoesOutdoorSegmentHitAnyBuilding(nPrev, outdoorEnd, 0.25f)
                            && Vector2.Distance(new Vector2(nPrev.x, nPrev.z), new Vector2(outdoorEnd.x, outdoorEnd.z))
                               < Vector2.Distance(new Vector2(nPrev.x, nPrev.z), new Vector2(nLast.x, nLast.z)) + 1.5f)
                        {
                            lastIdx--;
                        }
                    }

                    for (int i = firstIdx; i <= lastIdx; i++)
                    {
                        Vector3 rn = cachedRoadNodes[nodePath[i]];
                        // Never bounce back onto the store door node we just exited!
                        if (startInStore && Vector2.Distance(new Vector2(rn.x, rn.z), new Vector2(startDoorOut.x, startDoorOut.z)) < 1.8f)
                        {
                            continue;
                        }
                        AppendUniqueWaypoint(outWaypoints, rn, fromWorld);
                    }
                }
            }
        }
        else if (startOnPier != endOnPier)
        {
            AppendUniqueWaypoint(outWaypoints, new Vector3(0f, 0f, 6.2f), fromWorld);
        }

        // 3. If destination is inside a store, enter cleanly through its road spur -> open door -> interior counter
        if (endInStore)
        {
            AppendUniqueWaypoint(outWaypoints, endSpur, fromWorld);
            AppendUniqueWaypoint(outWaypoints, endDoorOut, fromWorld);
            AppendUniqueWaypoint(outWaypoints, endInsideDoor, fromWorld);
            AppendUniqueWaypoint(outWaypoints, toWorld, fromWorld);
        }
        else
        {
            AppendUniqueWaypoint(outWaypoints, toWorld, fromWorld);
        }

        return outWaypoints.Count > 0;
    }

    private static int FindBestRoadNodeForPoint(Vector3 pt, Vector3 biasToward, Vector3? excludeStoreDoor = null)
    {
        int bestClear = -1;
        float bestClearScore = float.MaxValue;
        int bestAny = -1;
        float bestAnyDist = float.MaxValue;

        Vector2 p2 = new Vector2(pt.x, pt.z);
        Vector2 b2 = new Vector2(biasToward.x, biasToward.z);

        for (int i = 0; i < cachedRoadNodes.Count; i++)
        {
            Vector3 n = cachedRoadNodes[i];
            if (excludeStoreDoor.HasValue)
            {
                Vector3 ex = excludeStoreDoor.Value;
                if (Vector2.Distance(new Vector2(n.x, n.z), new Vector2(ex.x, ex.z)) < 1.8f) continue;
            }
            // Never pick any store's dead-end door threshold node as a road graph entry/exit
            // (store entry/exit staging is handled explicitly in steps 1 & 3, so picking a door node
            // only ever pulls the player backwards toward a porch/doorway!).
            bool isStoreDoorNode = false;
            for (int s = 0; s < cachedStoreDoors.Count; s++)
            {
                Vector3 dt = cachedStoreDoors[s].outsideDoorThreshold;
                if (Vector2.Distance(new Vector2(n.x, n.z), new Vector2(dt.x, dt.z)) < 1.8f)
                {
                    isStoreDoorNode = true;
                    break;
                }
            }
            if (isStoreDoorNode) continue;
            Vector2 n2 = new Vector2(n.x, n.z);
            float d = Vector2.Distance(p2, n2);
            if (d < bestAnyDist)
            {
                bestAnyDist = d;
                bestAny = i;
            }
            if (!DoesOutdoorSegmentHitAnyBuilding(pt, n, 0.15f))
            {
                float score = d + Vector2.Distance(n2, b2) * 0.12f;
                if (score < bestClearScore)
                {
                    bestClearScore = score;
                    bestClear = i;
                }
            }
        }
        return bestClear >= 0 ? bestClear : bestAny;
    }

    private static List<int> RunRoadDijkstra(int startIdx, int goalIdx)
    {
        int n = cachedRoadNodes.Count;
        float[] dist = new float[n];
        int[] prev = new int[n];
        bool[] visited = new bool[n];
        for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
        dist[startIdx] = 0f;

        for (int iter = 0; iter < n; iter++)
        {
            int u = -1;
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!visited[i] && dist[i] < best) { best = dist[i]; u = i; }
            }
            if (u < 0 || u == goalIdx) break;
            visited[u] = true;

            var adj = cachedRoadAdj[u];
            for (int j = 0; j < adj.Count; j++)
            {
                int v = adj[j].to;
                float alt = dist[u] + adj[j].cost;
                if (alt < dist[v])
                {
                    dist[v] = alt;
                    prev[v] = u;
                }
            }
        }

        if (prev[goalIdx] < 0 && goalIdx != startIdx) return null;
        var path = new List<int>(16);
        int cur = goalIdx;
        while (cur >= 0)
        {
            path.Add(cur);
            if (cur == startIdx) break;
            cur = prev[cur];
        }
        path.Reverse();
        return path;
    }

    private static void AppendUniqueWaypoint(List<Vector3> list, Vector3 wp, Vector3 startPos)
    {
        if (list.Count == 0)
        {
            if (Vector2.Distance(new Vector2(startPos.x, startPos.z), new Vector2(wp.x, wp.z)) > 0.65f)
            {
                list.Add(wp);
            }
            return;
        }
        Vector3 last = list[list.Count - 1];
        if (Vector2.Distance(new Vector2(last.x, last.z), new Vector2(wp.x, wp.z)) > 0.65f)
        {
            list.Add(wp);
        }
    }
}
