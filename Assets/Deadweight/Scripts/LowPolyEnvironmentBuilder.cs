using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Replaces the placeholder primitive terrain (Plane, Harbor_Seawall, Harbor_ShoreFoam)
/// and placeholder water (Blackwater_SeaPlane) with assets from the Low Poly Environment Starter Kit
/// (Prefabs/Standard). Preserves all gameplay bounds:
/// - Flat walkable harbor ground collider at y = 0 (compatible with BasementVolume ground-ignore)
/// - Shoreline at z = 7.5 with clear access for the wooden dock, boat launch, Cabin_House, and Harbor NPCs
/// - Navigable water surface at y = -0.15 on the Water layer covering x in [-150, 150], z in [5.5, 265]
/// </summary>
public static class LowPolyEnvironmentBuilder
{
    public const string EnvironmentRootName = "LowPoly_Environment";
    public const string VersionMarkerName = "LowPolyEnv_V10_InlandClustersNoBayStacks";
    public const string WaterRootName = "LowPoly_WaterRoot";
    public const string TerrainRootName = "LowPoly_TerrainRoot";

    private const string ResourcesPrefix = "Deadweight/Environment/";
    private const string EditorStandardRoot = "Assets/Low Poly Environment Starter Kit/Prefabs/Standard/";

    private static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>();
    private static readonly Dictionary<GameObject, Bounds> BoundsCache = new Dictionary<GameObject, Bounds>();
    private static Bounds ActiveCabinBounds;

    public static bool IsEnvironmentBuilt()
    {
        GameObject root = GameObject.Find(EnvironmentRootName);
        return root != null
            && root.transform.Find(VersionMarkerName) != null
            && root.transform.Find(WaterRootName) != null
            && root.transform.Find(TerrainRootName) != null;
    }

    public static GameObject BuildOrRebuildEnvironment(float shorelineZ = 7.5f, bool forceRebuild = false)
    {
        if (!forceRebuild && IsEnvironmentBuilt())
        {
            CleanupLegacyPlaceholders(shorelineZ, ensureFallbackGroundCollider: false);
            BlackwaterWaterPhysics.EnforceNonWalkableWaterColliders();
            return GameObject.Find(EnvironmentRootName);
        }

        PrefabCache.Clear();
        BoundsCache.Clear();
        ActiveCabinBounds = DetectCabinBounds();

        GameObject oldRoot = GameObject.Find(EnvironmentRootName);
        if (oldRoot != null)
        {
            Object.DestroyImmediate(oldRoot);
        }

        GameObject envRoot = new GameObject(EnvironmentRootName);
        Transform rootTf = envRoot.transform;

        GameObject versionMarker = new GameObject(VersionMarkerName);
        versionMarker.transform.SetParent(rootTf, false);

        // 1. Clean up or hide legacy primitive placeholders while keeping a BasementVolume-safe ground collider
        bool hasLegacyGroundCollider = CleanupLegacyPlaceholders(shorelineZ, ensureFallbackGroundCollider: false);
        if (!hasLegacyGroundCollider)
        {
            CreateFallbackHarborGroundCollider(rootTf, shorelineZ);
        }

        // 2. Build Low Poly Water expanse (Water.prefab tiled + Water-layer collider for FishingController)
        BuildLowPolyWater(rootTf, shorelineZ);

        // 3. Build Low Poly Terrain (Field shore, surrounding Forests & Mountains, shoreline rocks, trees & foliage)
        BuildLowPolyTerrainAndDressing(rootTf, shorelineZ);

        // 4. Preserve stairwell opening for the connected Cabin Basement Annex
        BasementAnnexBuilder.CarveGroundForExistingBasement();

        Debug.Log("[Deadweight] Built LowPoly_Environment (terrain & water) from Low Poly Environment Starter Kit.");
        return envRoot;
    }

    /// <summary>
    /// Hides the old gray Plane renderer (keeping its flat y=0 collider for BasementVolume compatibility)
    /// and removes the primitive seawall, shore foam, and old sea plane.
    /// Returns true if a valid flat ground collider already exists on the legacy Plane.
    /// </summary>
    private static bool CleanupLegacyPlaceholders(float shorelineZ, bool ensureFallbackGroundCollider)
    {
        bool hasGroundCollider = false;

        GameObject basePlane = FindRootPlane();
        if (basePlane != null)
        {
            basePlane.transform.position = new Vector3(0f, 0f, shorelineZ - 130f); // z = -252.5 .. +7.5
            basePlane.transform.localScale = new Vector3(44f, 1f, 26f);            // 440m wide x 260m deep land
            Renderer landRenderer = basePlane.GetComponent<Renderer>();
            if (landRenderer != null)
            {
                landRenderer.enabled = false;
            }
            // PhysX inflates a convex MeshCollider on a zero-thickness flat Plane to +/-0.5m (blocking the player at y=+0.50m).
            // Force convex = false so the ground collider stays razor-flat at y = 0.
            MeshCollider planeMc = basePlane.GetComponent<MeshCollider>();
            if (planeMc != null && planeMc.convex)
            {
                planeMc.convex = false;
#if UNITY_EDITOR
                if (!Application.isPlaying) EditorUtility.SetDirty(planeMc);
#endif
                Debug.Log("[Deadweight] Disabled Convex on root Plane MeshCollider (fixed +0.50m invisible floor slab).");
            }
            Collider col = basePlane.GetComponent<Collider>();
            if (col != null && col.enabled)
            {
                hasGroundCollider = true;
            }
            Physics.SyncTransforms();
        }

        DestroyByName("Harbor_Seawall");
        DestroyByName("Harbor_ShoreFoam");
        DestroyByName("Blackwater_SeaPlane");

        if (!hasGroundCollider && ensureFallbackGroundCollider)
        {
            GameObject root = GameObject.Find(EnvironmentRootName);
            if (root != null) CreateFallbackHarborGroundCollider(root.transform, shorelineZ);
        }

        return hasGroundCollider;
    }

    public static GameObject FindRootPlane()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.IsValid())
        {
            foreach (GameObject root in active.GetRootGameObjects())
            {
                if (root != null && root.name == "Plane")
                {
                    return root;
                }
            }
        }
        return GameObject.Find("Plane");
    }

    private static void CreateFallbackHarborGroundCollider(Transform parent, float shorelineZ)
    {
        GameObject groundColObj = new GameObject("Harbor_GroundCollider");
        groundColObj.transform.SetParent(parent, false);
        // BoxCollider with size >= 20x20 and max.y == 0.0f <= 0.5f so BasementVolume ignores it cleanly
        BoxCollider bc = groundColObj.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, -0.05f, shorelineZ - 130f);
        bc.size = new Vector3(440f, 0.1f, 260f);
    }

    private static void BuildLowPolyWater(Transform parent, float shorelineZ)
    {
        const float waterY = -0.15f;
        const float minX = -260f;
        const float maxX = 260f;
        const float minZ = 3.5f;   // extends slightly under shore edge so there is NEVER a black gap at the waterline
        const float maxZ = 340f;

        GameObject waterRoot = new GameObject(WaterRootName);
        waterRoot.transform.SetParent(parent, false);
        waterRoot.transform.position = new Vector3(0f, waterY, 0f);

        int waterLayer = LayerMask.NameToLayer("Water");
        if (waterLayer >= 0) waterRoot.layer = waterLayer;

        // Trigger-only Water-layer BoxCollider so FishingController & BobberController detect water via triggers,
        // while the player CANNOT walk on water and sinks cleanly into swimming mode!
        BoxCollider waterCollider = waterRoot.AddComponent<BoxCollider>();
        waterCollider.isTrigger = true;
        waterCollider.center = new Vector3(0f, -0.05f, (minZ + maxZ) * 0.5f);
        waterCollider.size = new Vector3(maxX - minX, 0.1f, maxZ - minZ);

        GameObject waterPrefab = LoadEnvPrefab("Water", "Other/Water.prefab");
        if (waterPrefab != null)
        {
            // Measure unscaled prefab bounds once
            Bounds rawBounds = MeasurePrefabBounds(waterPrefab);
            float rawW = Mathf.Max(0.1f, rawBounds.size.x);
            float rawD = Mathf.Max(0.1f, rawBounds.size.z);

            // Tile across the expanded sea in a clean 4x3 grid (12 tiles instead of 42 -> 70% fewer water draw calls)
            const int cols = 4;
            const int rows = 3;
            float tileW = (maxX - minX) / cols;
            float tileD = (maxZ - minZ) / rows;

            // Slight 2% overlap prevents hairline seams between tiles
            float scaleX = (tileW * 1.02f) / rawW;
            float scaleZ = (tileD * 1.02f) / rawD;
            float scaleY = Mathf.Clamp((scaleX + scaleZ) * 0.5f, 0.5f, 2.5f);

            // Create a slightly deeper moody teal instance of the starter kit's water material
            Material moodyWaterMat = CreateMoodyWaterMaterial(waterPrefab);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    float cx = minX + (c + 0.5f) * tileW;
                    float cz = minZ + (r + 0.5f) * tileD;

                    GameObject tile = InstantiateEnvPrefab(waterPrefab, waterRoot.transform);
                    tile.name = $"WaterTile_{r}_{c}";
                    StripColliders(tile);

                    // Alternate 180-degree rotations for natural low-poly facet variation
                    float yaw = ((r + c) % 2 == 0) ? 0f : 180f;
                    tile.transform.localPosition = new Vector3(cx, 0f, cz);
                    tile.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    tile.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

                    foreach (Renderer rend in tile.GetComponentsInChildren<Renderer>(true))
                    {
                        if (rend == null) continue;
                        if (moodyWaterMat != null) rend.sharedMaterial = moodyWaterMat;
                        rend.shadowCastingMode = ShadowCastingMode.Off;
                    }

                    if (waterLayer >= 0) SetLayerRecursive(tile, waterLayer);
                }
            }

            // Gentle living surface bobbing
            LowPolyWaterBob bob = waterRoot.AddComponent<LowPolyWaterBob>();
            bob.baseY = waterY;
            bob.amplitude = 0.025f;
            bob.frequency = 0.75f;
        }
        else
        {
            // Graceful fallback if starter kit Water prefab is unavailable
            GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Plane);
            fallback.name = "WaterFallback";
            fallback.transform.SetParent(waterRoot.transform, false);
            fallback.transform.localPosition = new Vector3(0f, 0f, (minZ + maxZ) * 0.5f);
            fallback.transform.localScale = new Vector3((maxX - minX) / 10f, 1f, (maxZ - minZ) / 10f);
            StripColliders(fallback);
            if (waterLayer >= 0) SetLayerRecursive(fallback, waterLayer);
        }
    }

    private static Material CreateMoodyWaterMaterial(GameObject waterPrefab)
    {
        Renderer r = waterPrefab.GetComponentInChildren<Renderer>(true);
        if (r == null || r.sharedMaterial == null) return null;

        Material mat = new Material(r.sharedMaterial);
        mat.name = "Blackwater_LowPolyWater_Mat";
        Color moodyTeal = new Color(0.06f, 0.30f, 0.40f, 1f);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", moodyTeal);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", moodyTeal);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.78f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.78f);
        return mat;
    }

    private static void BuildLowPolyTerrainAndDressing(Transform parent, float shorelineZ)
    {
        GameObject terrainRoot = new GameObject(TerrainRootName);
        terrainRoot.transform.SetParent(parent, false);
        Transform tr = terrainRoot.transform;

        // 1. Playable shore ground covered with Low Poly Field.prefab tiles flattened cleanly to y = -0.02
        BuildShoreTerrainTiles(tr, shorelineZ);

        // 2. Backdrop Mountains & Coastal Forests framing the harbor and far horizon
        BuildSurroundingMountainsAndForests(tr, shorelineZ);

        // 3. Natural rocky shoreline (replacing the gray Harbor_Seawall cube)
        BuildShorelineRocks(tr, shorelineZ);

        // 4. Harbor Pines, Trees, Bushes & Grass (respecting Cabin, NPC, and Pier clear zones)
        BuildHarborFoliage(tr, shorelineZ);
    }

    private static void BuildShoreTerrainTiles(Transform parent, float shorelineZ)
    {
        GameObject fieldPrefab = LoadEnvPrefab("Field", "Terrains/Field.prefab");

        GameObject shoreGroup = new GameObject("Shore_LowPolyFields");
        shoreGroup.transform.SetParent(parent, false);

        // Single clean, razor-flat seamless textured ground plane (eliminates the 30 overlapping
        // FieldTile meshes that caused floating terrain seams, height gaps, and high vertex overhead).
        CreateSeamlessGroundUnderlay(shoreGroup.transform, fieldPrefab, shorelineZ);
    }

    private static void CreateSeamlessGroundUnderlay(Transform parent, GameObject fieldPrefab, float shorelineZ)
    {
        GameObject underlay = GameObject.CreatePrimitive(PrimitiveType.Plane);
        underlay.name = "Shore_GroundUnderlay";
        underlay.transform.SetParent(parent, false);
        StripColliders(underlay);

        // Cover x in [-260, +260], z in [-290, shorelineZ - 0.14] cleanly behind the seawall (flush at y = -0.02)
        float maxZ = shorelineZ - 0.14f;
        float minZ = -290f;
        float depth = maxZ - minZ;
        underlay.transform.position = new Vector3(0f, -0.02f, (minZ + maxZ) * 0.5f);
        underlay.transform.localScale = new Vector3(52f, 1f, depth / 10f);

        Renderer ur = underlay.GetComponent<Renderer>();
        if (ur != null)
        {
            ur.shadowCastingMode = ShadowCastingMode.Off;
            Material groundMat = FindStarterKitGroundMaterial(fieldPrefab);
            if (groundMat != null)
            {
                ur.sharedMaterial = groundMat;
            }
        }
    }

    private static Material FindStarterKitGroundMaterial(GameObject fieldPrefab)
    {
#if UNITY_EDITOR
        Material kitMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Low Poly Environment Starter Kit/Source/Material/Standard/Ground.mat");
        if (kitMat != null) return kitMat;
#endif
        if (fieldPrefab != null)
        {
            foreach (Renderer r in fieldPrefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.name.ToLowerInvariant().Contains("ground"))
                    {
                        return m;
                    }
                }
            }
            Renderer first = fieldPrefab.GetComponentInChildren<Renderer>(true);
            if (first != null && first.sharedMaterial != null) return first.sharedMaterial;
        }
        return null;
    }

    private static void BuildSurroundingMountainsAndForests(Transform parent, float shorelineZ)
    {
        GameObject backdropGroup = new GameObject("Backdrop_Terrains");
        backdropGroup.transform.SetParent(parent, false);

        GameObject mtn1 = LoadEnvPrefab("Mountain_1", "Terrains/Mountain 1.prefab");
        GameObject mtn2 = LoadEnvPrefab("Mountain_2", "Terrains/Mountain 2.prefab");
        GameObject mtn3 = LoadEnvPrefab("Mountain_3", "Terrains/Mountain 3.prefab");

        // Keep mountains far behind both the inland Church/Graveyard woods and northern forest border,
        // and sink bases to y = -4.5 so sky NEVER peeks underneath the horizon terrain.
        // (Removed oversized Forest.prefab ridges that previously clipped through the Church woods.)
        float mountainBackZ = -242f;

        PlaceScaledTerrainPiece(mtn1, backdropGroup.transform, "SouthMountain_West", new Vector3(-165f, -4.5f, mountainBackZ + 12f), 15f, targetWidth: 150f, targetHeight: 58f, addCollider: false);
        PlaceScaledTerrainPiece(mtn2, backdropGroup.transform, "SouthMountain_Center", new Vector3(-8f, -4.5f, mountainBackZ - 12f), -20f, targetWidth: 170f, targetHeight: 68f, addCollider: false);
        PlaceScaledTerrainPiece(mtn3, backdropGroup.transform, "SouthMountain_East", new Vector3(160f, -4.5f, mountainBackZ + 10f), 40f, targetWidth: 155f, targetHeight: 60f, addCollider: false);

        // Distant coastal headland well outside the open bay
        PlaceScaledTerrainPiece(mtn2, backdropGroup.transform, "WestCoast_Headland", new Vector3(-232f, -4.0f, 44f), 85f, targetWidth: 68f, targetHeight: 24f, addCollider: false);

        foreach (Renderer r in backdropGroup.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static void BuildShorelineRocks(Transform parent, float shorelineZ)
    {
        GameObject rockGroup = new GameObject("Shoreline_Rocks");
        rockGroup.transform.SetParent(parent, false);

        GameObject[] anchorRocks = LoadPrefabArray(new[]
        {
            ("Rock_1", "Rocks/Rock 1.prefab"),
            ("Rock_2", "Rocks/Rock 2.prefab"),
            ("Rock_4", "Rocks/Rock 4.prefab"),
            ("Rock_6", "Rocks/Rock 6.prefab"),
            ("Rock_8", "Rocks/Rock 8.prefab"),
        });

        GameObject[] accentRocks = LoadPrefabArray(new[]
        {
            ("Rock_1", "Rocks/Rock 1.prefab"),
            ("Rock_2", "Rocks/Rock 2.prefab"),
            ("Rock_4", "Rocks/Rock 4.prefab"),
            ("Rock_6", "Rocks/Rock 6.prefab"),
            ("Rock_8", "Rocks/Rock 8.prefab"),
            ("Rock_Pile_1", "Rocks/Rock Pile 1.prefab"),
            ("Rock_Pile_2", "Rocks/Rock Pile 2.prefab"),
            ("Rock_Pile_3", "Rocks/Rock Pile 3.prefab"),
        });

        if (anchorRocks.Length == 0 && accentRocks.Length == 0) return;

        var rng = new System.Random(42424);

        // Curated organic INLAND rock cluster centers (grouped natural outcrops on the grassy coastal land —
        // NOT single evenly-spaced boulders marching in the water, and cleanly behind the z=6.00 harbor sidewalk).
        Vector2[] clusterCenters = new Vector2[]
        {
            // West coastal bluff inland of the harbor quay (clear of Cabin & Barnaby road)
            new Vector2(-34f,  2.2f),
            new Vector2(-48f, -1.8f),
            // Outer West wild coastline (varied inland depth & natural spacing)
            new Vector2(-68f,  1.6f),
            new Vector2(-92f, -3.5f),
            new Vector2(-118f, 2.0f),
            new Vector2(-146f, -4.8f),
            new Vector2(-174f, 0.8f),
            // East coastal bluff inland of the harbor quay (clear of Pier plaza & Vance road)
            new Vector2(26f,   2.1f),
            new Vector2(44f,  -2.2f),
            // Outer East wild coastline (varied inland depth & natural spacing)
            new Vector2(68f,   1.8f),
            new Vector2(94f,  -4.2f),
            new Vector2(122f,  1.4f),
            new Vector2(150f, -3.8f),
            new Vector2(178f,  1.2f),
        };

        // Keep every inland rock strictly behind the harbor sidewalk (z = 6.00) and outer shoreline bank (z = 7.0)
        const float quayInlandMaxZ = 5.35f;
        const float bankInlandMaxZ = 6.10f;

        for (int c = 0; c < clusterCenters.Length; c++)
        {
            float cx = clusterCenters[c].x + (float)(rng.NextDouble() * 4.0 - 2.0);
            float cz = clusterCenters[c].y + (float)(rng.NextDouble() * 2.0 - 1.0);

            if (IsInsideClearZone(cx, cz, treeMargin: false)) continue;

            bool behindQuay = cx >= -54f && cx <= 60f;
            float maxAllowedZ = behindQuay ? quayInlandMaxZ : bankInlandMaxZ;

            GameObject clusterRoot = new GameObject($"RockCluster_{c}");
            clusterRoot.transform.SetParent(rockGroup.transform, false);

            // 1. Primary anchor boulder(s) at the heart of the cluster (1-2 large boulders nestled together)
            int largeCount = 1 + rng.Next(2);
            for (int i = 0; i < largeCount; i++)
            {
                GameObject[] pool = anchorRocks.Length > 0 ? anchorRocks : accentRocks;
                GameObject prefab = pool[rng.Next(pool.Length)];
                float ox = i == 0 ? 0f : (float)(rng.NextDouble() * 2.4 - 1.2);
                float oz = i == 0 ? 0f : (float)(rng.NextDouble() * 1.8 - 1.2);
                float desiredH = (float)(1.9 + rng.NextDouble() * 1.2);
                // Sink firmly into the flat ground (y = -0.02) so ZERO underside edges ever float
                float sinkY = -0.26f - desiredH * 0.08f;

                PlaceInlandClusterRock(
                    prefab,
                    clusterRoot.transform,
                    $"Anchor_{i}",
                    new Vector3(cx + ox, sinkY, cz + oz),
                    (float)(rng.NextDouble() * 360.0),
                    desiredH,
                    maxAllowedZ,
                    addCollider: Mathf.Abs(cx) < 120f);
            }

            // 2. Medium & low flanking stones tightly clustered around the anchor(s) (3-5 supporting rocks)
            int flankCount = 3 + rng.Next(3);
            for (int f = 0; f < flankCount; f++)
            {
                GameObject[] pool = accentRocks.Length > 0 ? accentRocks : anchorRocks;
                GameObject prefab = pool[rng.Next(pool.Length)];
                float angle = (f / (float)flankCount) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.85 - 0.42);
                float radius = (float)(1.15 + rng.NextDouble() * 1.85);
                float rx = cx + Mathf.Cos(angle) * radius;
                float rz = cz + Mathf.Sin(angle) * (radius * 0.72f);

                if (IsInsideClearZone(rx, rz, treeMargin: false)) continue;

                float desiredH = (f < 2)
                    ? (float)(1.05 + rng.NextDouble() * 0.75)
                    : (float)(0.55 + rng.NextDouble() * 0.55);
                float sinkY = -0.18f - desiredH * 0.08f;

                PlaceInlandClusterRock(
                    prefab,
                    clusterRoot.transform,
                    $"Flank_{f}",
                    new Vector3(rx, sinkY, rz),
                    (float)(rng.NextDouble() * 360.0),
                    desiredH,
                    maxAllowedZ,
                    addCollider: false);
            }
        }

        foreach (Renderer r in rockGroup.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static void PlaceInlandClusterRock(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 position,
        float yaw,
        float desiredHeight,
        float maxAllowedZ,
        bool addCollider)
    {
        GameObject inst = PlacePropGrounded(prefab, parent, name, position, yaw, desiredHeight, addBoxCollider: addCollider);
        if (inst != null && TryComputeRendererBounds(inst, out Bounds rb))
        {
            // Guarantee NO boulder in any cluster ever extends onto the harbor sidewalk or over the waterline
            if (rb.max.z > maxAllowedZ)
            {
                float pullInland = rb.max.z - maxAllowedZ;
                inst.transform.position -= new Vector3(0f, 0f, pullInland);
            }
        }
    }

    private static void BuildHarborFoliage(Transform parent, float shorelineZ)
    {
        GameObject foliageGroup = new GameObject("Harbor_Foliage");
        foliageGroup.transform.SetParent(parent, false);

        GameObject[] trees = LoadPrefabArray(new[]
        {
            ("Pine_1", "Trees/Pine 1.prefab"),
            ("Pine_2", "Trees/Pine 2.prefab"),
            ("Pine_3", "Trees/Pine 3.prefab"),
            ("Pine_4", "Trees/Pine 4.prefab"),
            ("Tree_1", "Trees/Tree 1.prefab"),
            ("Tree_2", "Trees/Tree 2.prefab"),
            ("Tree_3", "Trees/Tree 3.prefab"),
        });

        GameObject[] bushes = LoadPrefabArray(new[]
        {
            ("Bush_1", "Other/Bush 1.prefab"),
            ("Bush_2", "Other/Bush 2.prefab"),
            ("Bush_3", "Other/Bush 3.prefab"),
        });

        GameObject[] grasses = LoadPrefabArray(new[]
        {
            ("Grass_1", "Other/Grass 1.prefab"),
            ("Grass_2", "Other/Grass 2.prefab"),
            ("Grass_3", "Other/Grass 3.prefab"),
        });

        var rng = new System.Random(77731);

        // Place ~36 outer-perimeter pines (BlackwaterTownBuilder places the dense Church & map woods cleanly)
        if (trees.Length > 0)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 220 && placed < 36; attempt++)
            {
                float x = (float)(rng.NextDouble() * 340.0 - 170.0);
                float z = (float)(rng.NextDouble() * 165.0 - 170.0); // z in [-170, -5]

                // Restrict random starter-kit pines to the far outer wilds outside the town core
                if (x > -118f && x < 138f && z > -132f) continue;
                if (IsInsideClearZone(x, z, treeMargin: true)) continue;

                GameObject prefab = trees[rng.Next(trees.Length)];
                float yaw = (float)(rng.NextDouble() * 360.0);
                float targetH = (float)(6.5 + rng.NextDouble() * 4.5);

                PlacePropGrounded(prefab, foliageGroup.transform, $"Tree_{placed}", new Vector3(x, -0.05f, z), yaw, targetH, addBoxCollider: false);
                placed++;
            }
        }

        // Place ~18 sparse outer bushes (no shadow casting for high FPS)
        if (bushes.Length > 0)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 110 && placed < 18; attempt++)
            {
                float x = (float)(rng.NextDouble() * 260.0 - 130.0);
                float z = (float)(rng.NextDouble() * 130.0 - 138.0);

                if (IsInsideClearZone(x, z, treeMargin: false)) continue;

                GameObject prefab = bushes[rng.Next(bushes.Length)];
                float yaw = (float)(rng.NextDouble() * 360.0);
                float targetH = (float)(0.8 + rng.NextDouble() * 0.7);

                PlacePropGrounded(prefab, foliageGroup.transform, $"Bush_{placed}", new Vector3(x, -0.04f, z), yaw, targetH, addBoxCollider: false);
                placed++;
            }
        }

        foreach (Renderer r in foliageGroup.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static bool IsInsideClearZone(float x, float z, bool treeMargin)
    {
        float pad = treeMargin ? 6.0f : 2.5f;

        // Cabin_House & Basement yard (using real measured Cabin_House bounds)
        if (x > ActiveCabinBounds.min.x - pad && x < ActiveCabinBounds.max.x + pad &&
            z > ActiveCabinBounds.min.z - pad && z < ActiveCabinBounds.max.z + pad)
        {
            return true;
        }

        // PSX Horror Graveyard plot on the east side of the harbor (keep trees/bushes outside fence)
        Bounds graveBounds = PSXGraveyardBuilder.GetGraveyardWorldBounds(treeMargin ? 4.0f : 1.5f);
        if (x > graveBounds.min.x && x < graveBounds.max.x &&
            z > graveBounds.min.z && z < graveBounds.max.z)
        {
            return true;
        }

        // Harbor Plaza, Player spawn (0,0,0), and Dock entrance
        float plazaPad = treeMargin ? 3.5f : 1.5f;
        if (x > -10f - plazaPad && x < 14f + plazaPad && z > -6f - plazaPad && z < 12f) return true;

        // Respect Blackwater Town building footprints, Church clearing, and Open Shoreline (Clear)
        if (BlackwaterTownBuilder.IsInsideTownClearZone(x, z, treeMargin)) return true;

        return false;
    }

    private static Bounds DetectCabinBounds()
    {
        GameObject house = GameObject.Find("Cabin_House");
        if (house != null)
        {
            Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
            if (TryComputeRendererBounds(cabinRoot.gameObject, out Bounds b))
            {
                return b;
            }
        }
        // Safe fallback matching FurnishedCabin (~25m x 12m x 45m) placed around (-14, 0, -18)
        return new Bounds(new Vector3(-14f, 6f, -18f), new Vector3(28f, 12f, 46f));
    }

    private static void PlaceScaledTerrainPiece(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 position,
        float yaw,
        float targetWidth,
        float targetHeight,
        bool addCollider)
    {
        if (prefab == null) return;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawHoriz = Mathf.Max(0.1f, Mathf.Max(raw.size.x, raw.size.z));
        float rawH = Mathf.Max(0.1f, raw.size.y);

        float horizScale = targetWidth / rawHoriz;
        float yScale = targetHeight / rawH;

        GameObject inst = InstantiateEnvPrefab(prefab, parent);
        inst.name = name;
        StripColliders(inst);
        inst.transform.position = position;
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = new Vector3(horizScale, yScale, horizScale);

        if (TryComputeRendererBounds(inst, out Bounds b))
        {
            inst.transform.position += new Vector3(position.x - b.center.x, position.y - b.min.y, position.z - b.center.z);
        }

        if (addCollider && TryComputeRendererBounds(inst, out Bounds cb))
        {
            BoxCollider bc = inst.AddComponent<BoxCollider>();
            bc.center = inst.transform.InverseTransformPoint(cb.center);
            bc.size = new Vector3(cb.size.x / horizScale, cb.size.y / yScale, cb.size.z / horizScale);
        }
    }

    private static GameObject PlacePropGrounded(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 position,
        float yaw,
        float targetHeight,
        bool addBoxCollider)
    {
        if (prefab == null) return null;

        Bounds raw = MeasurePrefabBounds(prefab);
        float rawH = Mathf.Max(0.1f, raw.size.y);
        float scale = Mathf.Clamp(targetHeight / rawH, 0.1f, 25f);

        GameObject inst = InstantiateEnvPrefab(prefab, parent);
        inst.name = name;
        StripColliders(inst);
        inst.transform.position = position;
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one * scale;

        if (TryComputeRendererBounds(inst, out Bounds b))
        {
            inst.transform.position += new Vector3(position.x - b.center.x, position.y - b.min.y, position.z - b.center.z);
        }

        if (addBoxCollider && TryComputeRendererBounds(inst, out Bounds cb))
        {
            BoxCollider bc = inst.AddComponent<BoxCollider>();
            bc.center = inst.transform.InverseTransformPoint(cb.center);
            bc.size = cb.size / scale;
        }

        return inst;
    }

    private static GameObject[] LoadPrefabArray((string resourceName, string relativePath)[] entries)
    {
        var list = new List<GameObject>(entries.Length);
        foreach (var e in entries)
        {
            GameObject p = LoadEnvPrefab(e.resourceName, e.relativePath);
            if (p != null) list.Add(p);
        }
        return list.ToArray();
    }

    private static GameObject LoadEnvPrefab(string resourceName, string editorRelativePath)
    {
        if (PrefabCache.TryGetValue(resourceName, out GameObject cached) && cached != null)
        {
            return cached;
        }

        GameObject loaded = Resources.Load<GameObject>(ResourcesPrefix + resourceName);
#if UNITY_EDITOR
        if (loaded == null)
        {
            loaded = AssetDatabase.LoadAssetAtPath<GameObject>(EditorStandardRoot + editorRelativePath);
        }
#endif
        if (loaded != null)
        {
            PrefabCache[resourceName] = loaded;
        }
        return loaded;
    }

    private static GameObject InstantiateEnvPrefab(GameObject prefab, Transform parent)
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
        if (BoundsCache.TryGetValue(prefab, out Bounds cached))
        {
            return cached;
        }

        GameObject temp = Object.Instantiate(prefab);
        temp.transform.position = Vector3.zero;
        temp.transform.rotation = Quaternion.identity;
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

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
        {
            SetLayerRecursive(child.gameObject, layer);
        }
    }

    private static void DestroyByName(string objectName)
    {
        GameObject go = GameObject.Find(objectName);
        if (go != null)
        {
            Object.DestroyImmediate(go);
        }
    }
}
