using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Replaces the floating primitive Grave_Epilogue_Placeholder with a properly proportioned
/// PSX Horror Graveyard built from PSXHorrorVol1Starter assets on the east harbor clearing
/// (default world center: (28, 0, -14), 16m x 16m fenced plot, human-scaled to the 1.89m player).
/// Features a proper wrought-iron entrance archway with half-open gates, glowing gate lanterns,
/// dirt approach path, complete post-and-panel iron fence, 8 surrounding graves, hero family grave
/// shrine, coffin/shovel corner, upright twisted dead trees, and GraveCameraView for the epilogue.
/// </summary>
public static class PSXGraveyardBuilder
{
    public const string GraveRootName = "Grave_Epilogue_Placeholder";
    public const string VersionMarkerName = "PSXGraveyard_V3";
    public static readonly Vector3 DefaultWorldPosition = new Vector3(78f, 0f, -92f);
    public const float PlotHalfSize = 8.0f; // 16m x 16m graveyard (world x in [70..86], z in [-100..-84])

    private const string ResourcesPrefix = "Deadweight/Graveyard/";
    private const string EditorFbxPrefix = "Assets/Deadweight/Models/PSXHorrorGraveyard/fbx/";

    private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
    private static readonly Dictionary<GameObject, Bounds> BoundsCache = new Dictionary<GameObject, Bounds>();

    public static bool IsGraveyardBuilt()
    {
        GameObject root = GameObject.Find(GraveRootName);
        return root != null && root.transform.Find(VersionMarkerName) != null;
    }

    public static Bounds GetGraveyardWorldBounds(float padding = 0f)
    {
        float size = (PlotHalfSize + padding) * 2f;
        return new Bounds(DefaultWorldPosition + Vector3.up * 3f, new Vector3(size, 6f, size));
    }

    public static GameObject BuildOrRebuildGraveyard(bool forceRebuild = false)
    {
        if (!forceRebuild && IsGraveyardBuilt())
        {
            GameObject existing = GameObject.Find(GraveRootName);
            WireReferences(existing, existing.transform.Find("GraveCameraView"));
            return existing;
        }

        PrefabCache.Clear();
        BoundsCache.Clear();

        GameObject old = GameObject.Find(GraveRootName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        GameObject root = new GameObject(GraveRootName);
        root.transform.position = DefaultWorldPosition;
        root.transform.rotation = Quaternion.identity;
        Transform rt = root.transform;

        GameObject marker = new GameObject(VersionMarkerName);
        marker.transform.SetParent(rt, false);

        // 1. Graveyard dead-grass ground plot + dirt approach path from Harbor Plaza to Family Grave
        BuildGroundPlot(rt);

        // 2. Complete wrought-iron fence perimeter with posts at every joint + proper Entrance Gate & Archway
        BuildFenceAndEntranceGate(rt);

        // 3. Central Hero Family Grave Shrine + Candles + Lantern + GraveCameraView
        Transform camView = BuildHeroFamilyGrave(rt);

        // 4. 8 Surrounding graves, coffin + shovel corner, upright twisted dead trees & PSX details
        BuildSurroundingGravesAndProps(rt);

        // 5. Wire GameFlowManager and BasementDoor references automatically
        WireReferences(root, camView);

        Debug.Log($"[Deadweight] Built PSX Horror Graveyard (V2, human-proportioned) at {DefaultWorldPosition}.");
        return root;
    }

    private static void BuildGroundPlot(Transform parent)
    {
        // Main dead-grass cemetery ground patch flush just above y = 0
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Graveyard_GroundPlot";
        ground.transform.SetParent(parent, false);
        ground.transform.localPosition = new Vector3(0f, 0.015f, 0f);
        ground.transform.localScale = new Vector3(1.64f, 1f, 1.64f); // 16.4m x 16.4m
        StripColliders(ground);

        Renderer gr = ground.GetComponent<Renderer>();
        if (gr != null)
        {
            Material grassMat = LoadGraveyardMaterial("Graveyard_GrassDead_Mat", "PSX_grass_dead");
            if (grassMat != null)
            {
                Material inst = new Material(grassMat);
                inst.mainTextureScale = new Vector2(6f, 6f);
                gr.sharedMaterial = inst;
            }
        }

        // Dirt walkway extending from outside the West entrance gate (local x = -11.5) to the Family Grave (local x = +4.2)
        GameObject path = GameObject.CreatePrimitive(PrimitiveType.Plane);
        path.name = "Graveyard_DirtPath";
        path.transform.SetParent(parent, false);
        path.transform.localPosition = new Vector3(-3.6f, 0.025f, 0f);
        path.transform.localScale = new Vector3(1.56f, 1f, 0.28f); // 15.6m long x 2.8m wide
        StripColliders(path);

        Renderer pr = path.GetComponent<Renderer>();
        if (pr != null)
        {
            Material dirtMat = LoadGraveyardMaterial("Graveyard_Dirt_Mat", "PSX_dirt");
            if (dirtMat != null)
            {
                Material inst = new Material(dirtMat);
                inst.mainTextureScale = new Vector2(6f, 1.5f);
                pr.sharedMaterial = inst;
            }
        }

        // Small dirt shrine pad around the hero Family Grave
        GameObject shrinePad = GameObject.CreatePrimitive(PrimitiveType.Plane);
        shrinePad.name = "FamilyGrave_DirtPad";
        shrinePad.transform.SetParent(parent, false);
        shrinePad.transform.localPosition = new Vector3(4.3f, 0.024f, 0f);
        shrinePad.transform.localScale = new Vector3(0.42f, 1f, 0.44f);
        StripColliders(shrinePad);

        Renderer sr = shrinePad.GetComponent<Renderer>();
        if (sr != null)
        {
            Material dirtMat = LoadGraveyardMaterial("Graveyard_Dirt_Mat", "PSX_dirt");
            if (dirtMat != null)
            {
                Material inst = new Material(dirtMat);
                inst.mainTextureScale = new Vector2(2f, 2f);
                sr.sharedMaterial = inst;
            }
        }
    }

    private static void BuildFenceAndEntranceGate(Transform parent)
    {
        GameObject fenceGroup = new GameObject("IronFence_Perimeter");
        fenceGroup.transform.SetParent(parent, false);

        GameObject fenceA = LoadProp("fence_iron", "cemetery/fence_iron.fbx");
        GameObject fenceB = LoadProp("fence_iron_b", "cemetery/fence_iron_b.fbx");
        GameObject postPrefab = LoadProp("fence_iron_post", "cemetery/fence_iron_post.fbx");
        GameObject lanternPrefab = LoadProp("lantern_grave", "cemetery/lantern_grave.fbx");

        const float h = PlotHalfSize; // 8m
        const int segCount = 5;
        const float segLen = (h * 2f) / segCount; // 3.2m per panel
        const float fenceHeight = 1.65f;          // realistic wrought-iron fence height vs 1.89m player
        const float postHeight = 1.95f;

        // Place iron posts at EVERY joint along North, South, East, and West sides
        for (int i = 0; i <= segCount; i++)
        {
            float coord = -h + i * segLen;
            PlaceByHeight(postPrefab, fenceGroup.transform, $"Post_N_{i}", new Vector3(coord, 0f, h), 0f, postHeight, addCollider: true);
            PlaceByHeight(postPrefab, fenceGroup.transform, $"Post_S_{i}", new Vector3(coord, 0f, -h), 0f, postHeight, addCollider: true);

            if (i > 0 && i < segCount)
            {
                PlaceByHeight(postPrefab, fenceGroup.transform, $"Post_E_{i}", new Vector3(h, 0f, coord), 90f, postHeight, addCollider: true);
                // Skip intermediate posts on West side where the 3.4m entrance gate sits (i=2 and i=3 become tall gate pillars)
                if (i != 2 && i != 3)
                {
                    PlaceByHeight(postPrefab, fenceGroup.transform, $"Post_W_{i}", new Vector3(-h, 0f, coord), 90f, postHeight, addCollider: true);
                }
            }
        }

        // North, South, East fence panels (5 segments each)
        for (int i = 0; i < segCount; i++)
        {
            float coord = -h + (i + 0.5f) * segLen;
            GameObject segN = (i % 2 == 0) ? fenceA : (fenceB ?? fenceA);
            GameObject segS = (i % 2 == 1) ? fenceA : (fenceB ?? fenceA);
            GameObject segE = (i % 2 == 0) ? fenceA : (fenceB ?? fenceA);

            PlaceFenceSegment(segN, fenceGroup.transform, $"Fence_N_{i}", new Vector3(coord, 0f, h), 0f, segLen, fenceHeight, addCollider: true);
            PlaceFenceSegment(segS, fenceGroup.transform, $"Fence_S_{i}", new Vector3(coord, 0f, -h), 180f, segLen, fenceHeight, addCollider: true);
            PlaceFenceSegment(segE, fenceGroup.transform, $"Fence_E_{i}", new Vector3(h, 0f, coord), 90f, segLen, fenceHeight, addCollider: true);
        }

        // West fence panels (2 north of entrance, 2 south of entrance; center 3.2m is the open Entrance Gate)
        for (int i = 0; i < segCount; i++)
        {
            if (i == 2) continue;
            float coord = -h + (i + 0.5f) * segLen;
            GameObject segW = (i % 2 == 0) ? fenceA : (fenceB ?? fenceA);
            PlaceFenceSegment(segW, fenceGroup.transform, $"Fence_W_{i}", new Vector3(-h, 0f, coord), 90f, segLen, fenceHeight, addCollider: true);
        }

        // ── PROPER ENTRANCE GATE & OVERHEAD ARCHWAY (West side, z in [-1.6 .. +1.6]) ──
        GameObject gateRoot = new GameObject("Graveyard_EntranceGate");
        gateRoot.transform.SetParent(fenceGroup.transform, false);

        const float gateHalfWidth = 1.65f;
        const float pillarHeight = 2.45f;

        // Tall Entrance Gate Pillars
        PlaceByHeight(postPrefab, gateRoot.transform, "GatePillar_North", new Vector3(-h, 0f, gateHalfWidth), 90f, pillarHeight, addCollider: true);
        PlaceByHeight(postPrefab, gateRoot.transform, "GatePillar_South", new Vector3(-h, 0f, -gateHalfWidth), 90f, pillarHeight, addCollider: true);

        // Two half-open iron gate wings swung inward so the player can walk right through!
        PlaceFenceSegment(fenceA, gateRoot.transform, "OpenGateWing_North", new Vector3(-h + 0.65f, 0f, gateHalfWidth - 0.55f), 32f, 1.55f, fenceHeight, addCollider: true);
        PlaceFenceSegment(fenceA, gateRoot.transform, "OpenGateWing_South", new Vector3(-h + 0.65f, 0f, -gateHalfWidth + 0.55f), -32f, 1.55f, fenceHeight, addCollider: true);

        // Wrought-Iron Overhead Archway + Cross Finial (high enough at y=2.65m for player + 3rd-person camera)
        BuildEntranceArchway(gateRoot.transform, -h, gateHalfWidth, pillarHeight);

        // Standing Grave Lanterns flanking the outer approach to the gate
        GameObject gateLanternN = PlaceByHeight(lanternPrefab, gateRoot.transform, "GateLantern_North", new Vector3(-h - 0.75f, 0f, gateHalfWidth + 0.45f), -75f, 0.95f, addCollider: false);
        GameObject gateLanternS = PlaceByHeight(lanternPrefab, gateRoot.transform, "GateLantern_South", new Vector3(-h - 0.75f, 0f, -gateHalfWidth - 0.45f), -105f, 0.95f, addCollider: false);
        AddWarmPointLight(gateLanternN, new Vector3(0f, 0.75f, 0f), 1.6f, 8.5f);
        AddWarmPointLight(gateLanternS, new Vector3(0f, 0.75f, 0f), 1.6f, 8.5f);
    }

    private static void BuildEntranceArchway(Transform parent, float gateX, float halfWidth, float pillarHeight)
    {
        GameObject arch = new GameObject("Entrance_IronArch");
        arch.transform.SetParent(parent, false);
        arch.transform.localPosition = new Vector3(gateX, 0f, 0f);

        Material ironMat = LoadGraveyardMaterial("Graveyard_IronDark_Mat", "PSX_iron_dark");

        // Horizontal crossbar at top of gate pillars
        CreateIronBar(arch.transform, "Arch_Crossbar", new Vector3(0f, pillarHeight + 0.08f, 0f), new Vector3(0.14f, 0.14f, halfWidth * 2f + 0.3f), Quaternion.identity, ironMat);

        // Curved/gabled upper arch arms rising to y = pillarHeight + 0.75m
        CreateIronBar(arch.transform, "Arch_ArmNorth", new Vector3(0f, pillarHeight + 0.42f, halfWidth * 0.5f), new Vector3(0.12f, 0.12f, halfWidth * 1.12f), Quaternion.Euler(24f, 0f, 0f), ironMat);
        CreateIronBar(arch.transform, "Arch_ArmSouth", new Vector3(0f, pillarHeight + 0.42f, -halfWidth * 0.5f), new Vector3(0.12f, 0.12f, halfWidth * 1.12f), Quaternion.Euler(-24f, 0f, 0f), ironMat);

        // Vertical wrought-iron bars between crossbar and gable
        for (int i = -2; i <= 2; i++)
        {
            float z = i * 0.55f;
            float hBar = 0.62f - Mathf.Abs(i) * 0.18f;
            if (hBar < 0.15f) continue;
            CreateIronBar(arch.transform, $"Arch_Spindle_{i}", new Vector3(0f, pillarHeight + 0.12f + hBar * 0.5f, z), new Vector3(0.06f, hBar, 0.06f), Quaternion.identity, ironMat);
        }

        // Gothic Iron Cross finial at the peak of the archway
        CreateIronBar(arch.transform, "Arch_CrossV", new Vector3(0f, pillarHeight + 1.05f, 0f), new Vector3(0.08f, 0.65f, 0.08f), Quaternion.identity, ironMat);
        CreateIronBar(arch.transform, "Arch_CrossH", new Vector3(0f, pillarHeight + 1.15f, 0f), new Vector3(0.08f, 0.08f, 0.42f), Quaternion.identity, ironMat);
    }

    private static void CreateIronBar(Transform parent, string name, Vector3 localPos, Vector3 scale, Quaternion localRot, Material mat)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = name;
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = localPos;
        bar.transform.localRotation = localRot;
        bar.transform.localScale = scale;
        StripColliders(bar);
        Renderer r = bar.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Transform BuildHeroFamilyGrave(Transform parent)
    {
        GameObject heroGroup = new GameObject("FamilyGrave_Hero");
        heroGroup.transform.SetParent(parent, false);

        GameObject roundedStone = LoadProp("gravestone_rounded", "cemetery/gravestone_rounded.fbx");
        GameObject crossStone = LoadProp("gravestone_cross", "cemetery/gravestone_cross.fbx");
        GameObject mound = LoadProp("grave_mound", "cemetery/grave_mound.fbx");
        GameObject candles = LoadProp("candles_cluster", "props/candles_cluster.fbx");
        GameObject lantern = LoadProp("lantern_grave", "cemetery/lantern_grave.fbx");

        // Central Family Headstone at local (4.8, 0, 0), facing West (-X) toward the entrance gate
        GameObject headstone = PlaceByHeight(roundedStone, heroGroup.transform, "FamilyHeadstone", new Vector3(4.8f, 0f, 0f), -90f, 1.65f, addCollider: true);
        PlaceByHeight(mound, heroGroup.transform, "FamilyGraveMound", new Vector3(3.3f, 0f, 0f), -90f, 0.28f, addCollider: false);

        // Two smaller flanking family markers
        PlaceByHeight(crossStone, heroGroup.transform, "FamilyMarker_North", new Vector3(5.0f, 0f, 1.55f), -96f, 1.25f, addCollider: true);
        PlaceByHeight(crossStone, heroGroup.transform, "FamilyMarker_South", new Vector3(5.0f, 0f, -1.55f), -84f, 1.22f, addCollider: true);

        // Candle clusters + warm grave lantern lighting the family shrine
        GameObject candleN = PlaceByHeight(candles, heroGroup.transform, "FamilyGrave_CandlesN", new Vector3(4.15f, 0f, 0.72f), 25f, 0.36f, addCollider: false);
        PlaceByHeight(candles, heroGroup.transform, "FamilyGrave_CandlesS", new Vector3(4.25f, 0f, -0.68f), -35f, 0.32f, addCollider: false);
        AddWarmPointLight(candleN, new Vector3(0f, 0.45f, 0f), 1.8f, 7.0f);

        GameObject lanternInst = PlaceByHeight(lantern, heroGroup.transform, "FamilyGrave_Lantern", new Vector3(4.45f, 0f, -1.05f), -65f, 0.88f, addCollider: false);
        AddWarmPointLight(lanternInst, new Vector3(0f, 0.72f, 0f), 1.4f, 8.0f);

        // Epilogue camera point looking cleanly at the candlelit Family Headstone
        GameObject camObj = new GameObject("GraveCameraView");
        camObj.transform.SetParent(parent, false);
        camObj.transform.localPosition = new Vector3(1.1f, 1.45f, 0.35f);
        Vector3 lookTarget = headstone != null ? headstone.transform.position + Vector3.up * 0.85f : parent.TransformPoint(new Vector3(4.8f, 0.85f, 0f));
        camObj.transform.LookAt(lookTarget);
        return camObj.transform;
    }

    private static void BuildSurroundingGravesAndProps(Transform parent)
    {
        GameObject propsGroup = new GameObject("Graveyard_Props");
        propsGroup.transform.SetParent(parent, false);

        GameObject crossStone = LoadProp("gravestone_cross", "cemetery/gravestone_cross.fbx");
        GameObject roundedStone = LoadProp("gravestone_rounded", "cemetery/gravestone_rounded.fbx");
        GameObject woodCross = LoadProp("cross_wood_crooked", "cemetery/cross_wood_crooked.fbx");
        GameObject mound = LoadProp("grave_mound", "cemetery/grave_mound.fbx");
        GameObject coffin = LoadProp("coffin_closed", "cemetery/coffin_closed.fbx");
        GameObject shovel = LoadProp("shovel", "tools/shovel.fbx");
        GameObject lantern = LoadProp("lantern_grave", "cemetery/lantern_grave.fbx");
        GameObject deadTree = LoadProp("dead_tree_twisted", "nature/dead_tree_twisted.fbx");
        GameObject deadStump = LoadProp("dead_stump", "nature/dead_stump.fbx");
        GameObject dryGrass = LoadProp("grass_tuft_dry", "nature/grass_tuft_dry.fbx");
        GameObject candles = LoadProp("candles_cluster", "props/candles_cluster.fbx");
        GameObject pumpkin = LoadProp("pumpkin_carved", "props/pumpkin_carved.fbx");
        GameObject skull = LoadProp("skull_human", "bones/skull_human.fbx");

        // North half: 4 human-scaled graves (1.15m - 1.45m tall)
        PlaceGravePlot(propsGroup.transform, "Grave_N1", crossStone, mound, new Vector3(-4.4f, 0f, 4.8f), -86f, 1.38f);
        PlaceGravePlot(propsGroup.transform, "Grave_N2", roundedStone, mound, new Vector3(-1.8f, 0f, 5.0f), -94f, 1.24f);
        PlaceGravePlot(propsGroup.transform, "Grave_N3", woodCross, mound, new Vector3(0.8f, 0f, 4.7f), -80f, 1.32f);
        PlaceGravePlot(propsGroup.transform, "Grave_N4", crossStone, mound, new Vector3(3.4f, 0f, 4.9f), -92f, 1.42f);

        // South half: 4 human-scaled graves
        PlaceGravePlot(propsGroup.transform, "Grave_S1", woodCross, mound, new Vector3(-4.5f, 0f, -4.6f), -96f, 1.28f);
        PlaceGravePlot(propsGroup.transform, "Grave_S2", crossStone, mound, new Vector3(-1.9f, 0f, -4.9f), -86f, 1.44f);
        PlaceGravePlot(propsGroup.transform, "Grave_S3", roundedStone, mound, new Vector3(0.6f, 0f, -4.7f), -92f, 1.22f);
        PlaceGravePlot(propsGroup.transform, "Grave_S4", woodCross, mound, new Vector3(2.9f, 0f, -4.8f), -84f, 1.30f);

        // Freshly dug grave corner with closed coffin + shovel + lantern (South-East)
        PlaceByHeight(coffin, propsGroup.transform, "Coffin_Closed", new Vector3(5.6f, 0f, -5.4f), 22f, 0.56f, addCollider: true);
        PlaceByHeight(shovel, propsGroup.transform, "GraveShovel", new Vector3(4.5f, 0f, -5.8f), -40f, 1.25f, addCollider: false);
        GameObject cornerLantern = PlaceByHeight(lantern, propsGroup.transform, "Coffin_Lantern", new Vector3(4.9f, 0f, -4.4f), 15f, 0.80f, addCollider: false);
        AddWarmPointLight(cornerLantern, new Vector3(0f, 0.65f, 0f), 1.1f, 6.5f);

        // Upright twisted dead trees & stump framing the back corners
        PlaceByHeight(deadTree, propsGroup.transform, "DeadTree_NE", new Vector3(6.2f, 0f, 6.0f), 35f, 6.2f, addCollider: true);
        PlaceByHeight(deadTree, propsGroup.transform, "DeadTree_SW", new Vector3(-6.2f, 0f, -6.1f), -50f, 5.4f, addCollider: true);
        PlaceByHeight(deadStump, propsGroup.transform, "DeadStump_NW", new Vector3(-6.2f, 0f, 5.9f), 15f, 0.78f, addCollider: true);

        // Atmospheric details: carved pumpkins near entrance, skull, extra candles
        PlaceByHeight(pumpkin, propsGroup.transform, "Pumpkin_EntranceN", new Vector3(-7.0f, 0f, 2.35f), -105f, 0.38f, addCollider: false);
        PlaceByHeight(pumpkin, propsGroup.transform, "Pumpkin_EntranceS", new Vector3(-7.1f, 0f, -2.45f), -75f, 0.34f, addCollider: false);
        PlaceByHeight(skull, propsGroup.transform, "Skull_SouthGrave", new Vector3(-1.3f, 0f, -3.7f), -60f, 0.22f, addCollider: false);
        PlaceByHeight(candles, propsGroup.transform, "Candles_NorthGrave", new Vector3(-3.9f, 0f, 3.9f), 10f, 0.32f, addCollider: false);

        // Dry grass tufts scattered naturally around the stones, path edges, & fence
        Vector3[] grassSpots =
        {
            new Vector3(-6.2f, 0f, 3.4f), new Vector3(-3.0f, 0f, 6.4f), new Vector3(0.0f, 0f, 6.5f),
            new Vector3(3.2f, 0f, 6.3f),  new Vector3(6.4f, 0f, 3.2f),  new Vector3(-6.0f, 0f, -3.1f),
            new Vector3(-3.1f, 0f, -6.3f), new Vector3(0.2f, 0f, -6.4f), new Vector3(3.6f, 0f, -6.3f),
            new Vector3(6.4f, 0f, -2.5f), new Vector3(-9.2f, 0f, 2.2f), new Vector3(-9.4f, 0f, -2.1f)
        };
        for (int i = 0; i < grassSpots.Length; i++)
        {
            PlaceByHeight(dryGrass, propsGroup.transform, $"DryGrass_{i}", grassSpots[i], i * 47f, 0.38f + (i % 3) * 0.08f, addCollider: false);
        }
    }

    private static void PlaceGravePlot(Transform parent, string name, GameObject stonePrefab, GameObject moundPrefab, Vector3 localPos, float yaw, float stoneHeight)
    {
        PlaceByHeight(stonePrefab, parent, name + "_Stone", localPos, yaw, stoneHeight, addCollider: true);
        // Place mound cleanly in front of the headstone (facing West / along local +Z after yaw)
        Vector3 moundOffset = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, 1.15f);
        PlaceByHeight(moundPrefab, parent, name + "_Mound", localPos + moundOffset, yaw, 0.24f, addCollider: false);
    }

    private static void PlaceFenceSegment(GameObject prefab, Transform parent, string name, Vector3 localPos, float yaw, float targetLength, float targetHeight, bool addCollider)
    {
        if (prefab == null) return;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawLen = Mathf.Max(0.1f, Mathf.Max(raw.size.x, raw.size.z));
        float rawH = Mathf.Max(0.1f, raw.size.y);

        // Align the long horizontal axis of the fence panel with local X when yaw == 0
        float axisFixYaw = raw.size.z > raw.size.x ? 90f : 0f;
        float scaleHoriz = targetLength / rawLen;
        float scaleY = targetHeight / rawH;
        // Keep thickness proportional to height so the iron bars never look stretched into thick walls
        float scaleThick = scaleY;

        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        GameObject inst = InstantiateProp(prefab, holder.transform);
        StripColliders(inst);
        // Multiply by prefab's native rotation so upright FBX orientation is preserved!
        inst.transform.localRotation = Quaternion.Euler(0f, axisFixYaw, 0f) * prefab.transform.localRotation;

        // Scale along local X (length), Y (height), Z (thickness) cleanly via an intermediate axis node
        GameObject scaler = new GameObject("Mesh");
        scaler.transform.SetParent(holder.transform, false);
        scaler.transform.localScale = new Vector3(scaleHoriz, scaleY, scaleThick);
        inst.transform.SetParent(scaler.transform, true);

        if (TryComputeRendererBounds(holder, out Bounds b))
        {
            Vector3 worldTarget = parent.TransformPoint(localPos);
            holder.transform.position += new Vector3(worldTarget.x - b.center.x, worldTarget.y - b.min.y, worldTarget.z - b.center.z);
        }

        if (addCollider)
        {
            BoxCollider bc = holder.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, targetHeight * 0.5f, 0f);
            bc.size = new Vector3(targetLength, targetHeight, 0.28f);
        }
    }

    private static GameObject PlaceByHeight(GameObject prefab, Transform parent, string name, Vector3 localPos, float yaw, float targetHeight, bool addCollider)
    {
        if (prefab == null) return null;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawH = Mathf.Max(0.05f, raw.size.y);
        float scale = Mathf.Clamp(targetHeight / rawH, 0.05f, 15f);

        // Use a clean upright holder so yaw never overwrites the prefab's own localRotation!
        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = Vector3.one * scale;

        GameObject inst = InstantiateProp(prefab, holder.transform);
        StripColliders(inst);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = prefab.transform.localRotation;
        inst.transform.localScale = prefab.transform.localScale;

        if (TryComputeRendererBounds(holder, out Bounds b))
        {
            Vector3 worldTarget = parent.TransformPoint(localPos);
            holder.transform.position += new Vector3(worldTarget.x - b.center.x, worldTarget.y - b.min.y, worldTarget.z - b.center.z);
        }

        if (addCollider && TryComputeRendererBounds(holder, out Bounds cb))
        {
            BoxCollider bc = holder.AddComponent<BoxCollider>();
            bc.center = holder.transform.InverseTransformPoint(cb.center);
            bc.size = cb.size / scale;
        }

        return holder;
    }

    private static void AddWarmPointLight(GameObject host, Vector3 worldOffsetAboveBase, float intensity, float range)
    {
        if (host == null) return;
        GameObject lightObj = new GameObject("WarmGlowLight");
        lightObj.transform.SetParent(host.transform, false);
        float invScale = 1f / Mathf.Max(0.01f, host.transform.localScale.y);
        lightObj.transform.localPosition = worldOffsetAboveBase * invScale;
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1.0f, 0.74f, 0.36f);
        l.intensity = intensity;
        l.range = range;
    }

    private static void WireReferences(GameObject root, Transform camView)
    {
        if (root == null) return;

        GameFlowManager flowMgr = Object.FindAnyObjectByType<GameFlowManager>();
        if (flowMgr != null)
        {
            flowMgr.graveEpilogueRoot = root;
#if UNITY_EDITOR
            EditorUtility.SetDirty(flowMgr);
#endif
        }

        if (camView != null)
        {
            foreach (BasementDoor door in Object.FindObjectsByType<BasementDoor>(FindObjectsInactive.Include))
            {
                if (door == null) continue;
                door.graveCameraViewPoint = camView;
#if UNITY_EDITOR
                EditorUtility.SetDirty(door);
#endif
            }
        }
    }

    private static GameObject LoadProp(string resourceName, string editorRelativeFbxPath)
    {
        if (PrefabCache.TryGetValue(resourceName, out GameObject cached) && cached != null)
        {
            return cached;
        }

        GameObject loaded = Resources.Load<GameObject>(ResourcesPrefix + resourceName);
#if UNITY_EDITOR
        if (loaded == null)
        {
            loaded = AssetDatabase.LoadAssetAtPath<GameObject>(EditorFbxPrefix + editorRelativeFbxPath);
        }
#endif
        if (loaded != null) PrefabCache[resourceName] = loaded;
        return loaded;
    }

    private static Material LoadGraveyardMaterial(string resourceMatName, string editorMatName)
    {
        Material mat = Resources.Load<Material>(ResourcesPrefix + resourceMatName);
#if UNITY_EDITOR
        if (mat == null)
        {
            mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Deadweight/Models/PSXHorrorGraveyard/Materials/{editorMatName}.mat");
        }
#endif
        return mat;
    }

    private static GameObject InstantiateProp(GameObject prefab, Transform parent)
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

        // Preserve prefab's native upright rotation and scale when measuring!
        GameObject temp = Object.Instantiate(prefab);
        temp.transform.position = Vector3.zero;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        TryComputeRendererBounds(temp, out result);
        Object.DestroyImmediate(temp);
        BoundsCache[prefab] = result;
        return result;
    }

    private static bool TryComputeRendererBounds(GameObject go, out Bounds bounds)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        bool initialized = false;
        bounds = new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!initialized)
            {
                bounds = r.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }
        return initialized;
    }

    private static void StripColliders(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
        {
            if (c != null) Object.DestroyImmediate(c);
        }
    }
}
