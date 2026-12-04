using System.Collections.Generic;
using UnityEngine;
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
    public const string VersionMarkerName = "LowPolyEnv_V5";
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

            // Tile across the expanded sea in ~74m x 56m tiles so low-poly water facets stay crisp
            const int cols = 7;
            const int rows = 6;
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

                    // Alternate 90-degree rotations for natural low-poly facet variation
                    float yaw = ((r + c) % 2 == 0) ? 0f : 180f;
                    tile.transform.localPosition = new Vector3(cx, 0f, cz);
                    tile.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    tile.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

                    if (moodyWaterMat != null)
                    {
                        foreach (Renderer rend in tile.GetComponentsInChildren<Renderer>(true))
                        {
                            if (rend != null) rend.sharedMaterial = moodyWaterMat;
                        }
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

        // 5. Distant bay sea stacks / rocky islets outside the boat's playable lane
        BuildBaySeaStacks(tr);
    }

    private static void BuildShoreTerrainTiles(Transform parent, float shorelineZ)
    {
        GameObject fieldPrefab = LoadEnvPrefab("Field", "Terrains/Field.prefab");
        if (fieldPrefab == null) return;

        GameObject shoreGroup = new GameObject("Shore_LowPolyFields");
        shoreGroup.transform.SetParent(parent, false);

        // Seamless ground underlay using the Starter Kit's own Ground material so there are NEVER
        // black void strips between irregular low-poly Field tile edges or along the waterline.
        CreateSeamlessGroundUnderlay(shoreGroup.transform, fieldPrefab, shorelineZ);

        Bounds rawBounds = MeasurePrefabBounds(fieldPrefab);
        float rawW = Mathf.Max(0.1f, rawBounds.size.x);
        float rawH = Mathf.Max(0.1f, rawBounds.size.y);
        float rawD = Mathf.Max(0.1f, rawBounds.size.z);

        // Tile 6 wide x 5 deep across x in [-220, 220], z in [-255, shorelineZ + 1.0]
        const float minX = -220f;
        const float maxX = 220f;
        const float minZ = -255f;
        float maxZ = shorelineZ + 1.0f;

        const int cols = 6;
        const int rows = 5;
        float tileW = (maxX - minX) / cols;
        float tileD = (maxZ - minZ) / rows;

        // Generous 1.48x overlap compensates for decorative edge geometry on Field.prefab
        float scaleX = (tileW * 1.48f) / rawW;
        float scaleZ = (tileD * 1.48f) / rawD;
        float scaleY = Mathf.Clamp(0.10f / rawH, 0.01f, 0.5f);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float cx = minX + (c + 0.5f) * tileW;
                float cz = minZ + (r + 0.5f) * tileD;

                GameObject tile = InstantiateEnvPrefab(fieldPrefab, shoreGroup.transform);
                tile.name = $"FieldTile_{r}_{c}";
                StripColliders(tile);

                tile.transform.position = new Vector3(cx, 0f, cz);
                tile.transform.rotation = Quaternion.Euler(0f, ((r + c) % 2 == 0) ? 0f : 180f, 0f);
                tile.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);

                // Align top of the low-poly field right at y = -0.03f and clamp front edge strictly behind shorelineZ
                if (TryComputeRendererBounds(tile, out Bounds b))
                {
                    float zPullBack = b.max.z > (shorelineZ - 0.14f) ? (b.max.z - (shorelineZ - 0.14f)) : 0f;
                    Vector3 shift = new Vector3(cx - b.center.x, -0.03f - b.max.y, cz - b.center.z - zPullBack);
                    tile.transform.position += shift;
                }
            }
        }
    }

    private static void CreateSeamlessGroundUnderlay(Transform parent, GameObject fieldPrefab, float shorelineZ)
    {
        GameObject underlay = GameObject.CreatePrimitive(PrimitiveType.Plane);
        underlay.name = "Shore_GroundUnderlay";
        underlay.transform.SetParent(parent, false);
        StripColliders(underlay);

        // Cover x in [-260, +260], z in [-290, shorelineZ - 0.14] cleanly behind the seawall (never overhanging water)
        float maxZ = shorelineZ - 0.14f;
        float minZ = -290f;
        float depth = maxZ - minZ;
        underlay.transform.position = new Vector3(0f, -0.06f, (minZ + maxZ) * 0.5f);
        underlay.transform.localScale = new Vector3(52f, 1f, depth / 10f);

        Renderer ur = underlay.GetComponent<Renderer>();
        if (ur != null)
        {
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
        GameObject forest = LoadEnvPrefab("Forest", "Terrains/Forest.prefab");

        // Keep all hills & mountains far behind both Cabin_House and the distant PSX Graveyard!
        float cabinBackZ = ActiveCabinBounds.min.z;
        float graveBackZ = PSXGraveyardBuilder.GetGraveyardWorldBounds(0f).min.z;
        float furthestBackZ = Mathf.Min(cabinBackZ, graveBackZ); // around -100

        float forestBackZ = furthestBackZ - 48f;      // ~-148, well behind both cabin & graveyard
        float mountainBackZ = furthestBackZ - 120f;   // ~-220, majestic distant mountain range!
        float westForestX = -135f;
        float eastForestX = 148f;

        // Coastal Forest hills flanking far west/east & behind the inland woods
        if (forest != null)
        {
            PlaceScaledTerrainPiece(forest, backdropGroup.transform, "WestForestHill", new Vector3(westForestX, -0.4f, -38f), 25f, targetWidth: 72f, targetHeight: 8.5f, addCollider: false);
            PlaceScaledTerrainPiece(forest, backdropGroup.transform, "EastForestHill", new Vector3(eastForestX, -0.4f, -42f), -35f, targetWidth: 72f, targetHeight: 8.5f, addCollider: false);
            PlaceScaledTerrainPiece(forest, backdropGroup.transform, "SouthForestRidge_W", new Vector3(-82f, -0.4f, forestBackZ), 12f, targetWidth: 80f, targetHeight: 9.5f, addCollider: false);
            PlaceScaledTerrainPiece(forest, backdropGroup.transform, "SouthForestRidge_C", new Vector3(0f, -0.4f, forestBackZ - 8f), -5f, targetWidth: 85f, targetHeight: 10.0f, addCollider: false);
            PlaceScaledTerrainPiece(forest, backdropGroup.transform, "SouthForestRidge_E", new Vector3(88f, -0.4f, forestBackZ), -18f, targetWidth: 80f, targetHeight: 9.5f, addCollider: false);
        }

        // Dramatic low-poly mountain range far behind the inland woods (south horizon)
        PlaceScaledTerrainPiece(mtn1, backdropGroup.transform, "SouthMountain_West", new Vector3(-158f, -1.5f, mountainBackZ + 12f), 15f, targetWidth: 138f, targetHeight: 54f, addCollider: false);
        PlaceScaledTerrainPiece(mtn2, backdropGroup.transform, "SouthMountain_Center", new Vector3(-8f, -1.5f, mountainBackZ - 12f), -20f, targetWidth: 158f, targetHeight: 64f, addCollider: false);
        PlaceScaledTerrainPiece(mtn3, backdropGroup.transform, "SouthMountain_East", new Vector3(148f, -1.5f, mountainBackZ + 10f), 40f, targetWidth: 142f, targetHeight: 56f, addCollider: false);

        // Keep the open sea wide and unobstructed — just one modest distant headland far off the west coast
        PlaceScaledTerrainPiece(mtn2, backdropGroup.transform, "WestCoast_Headland", new Vector3(-232f, -2.0f, 44f), 85f, targetWidth: 68f, targetHeight: 22f, addCollider: false);
    }

    private static void BuildShorelineRocks(Transform parent, float shorelineZ)
    {
        GameObject rockGroup = new GameObject("Shoreline_Rocks");
        rockGroup.transform.SetParent(parent, false);

        GameObject[] rocks = LoadPrefabArray(new[]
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

        if (rocks.Length == 0) return;

        var rng = new System.Random(42424);

        // Line both sides of the expanded shoreline with natural low-poly rocks
        for (float x = -196f; x <= 196f; x += 6.0f)
        {
            // Keep open gap for the wooden dock (x=0), boat mooring (x=4.2), and Sister Mara (x=9.5, z=8.2)
            if (x > -4.8f && x < 12.8f) continue;

            GameObject prefab = rocks[rng.Next(rocks.Length)];
            float jitterX = (float)(rng.NextDouble() * 2.4 - 1.2);
            float jitterZ = (float)(rng.NextDouble() * 1.4 - 0.5);
            float yaw = (float)(rng.NextDouble() * 360.0);
            float desiredHeight = (float)(1.0 + rng.NextDouble() * 1.8);

            PlacePropGrounded(
                prefab,
                rockGroup.transform,
                $"ShoreRock_{Mathf.RoundToInt(x)}",
                new Vector3(x + jitterX, -0.18f, shorelineZ + jitterZ),
                yaw,
                desiredHeight,
                addBoxCollider: true);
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

        // Place ~125 low-poly pines & trees across the expanded inland forest
        if (trees.Length > 0)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 420 && placed < 125; attempt++)
            {
                float x = (float)(rng.NextDouble() * 360.0 - 180.0);
                float z = (float)(rng.NextDouble() * 170.0 - 165.0); // z in [-165, +5]

                if (IsInsideClearZone(x, z, treeMargin: true)) continue;

                GameObject prefab = trees[rng.Next(trees.Length)];
                float yaw = (float)(rng.NextDouble() * 360.0);
                float targetH = (float)(5.5 + rng.NextDouble() * 4.5);

                PlacePropGrounded(prefab, foliageGroup.transform, $"Tree_{placed}", new Vector3(x, -0.05f, z), yaw, targetH, addBoxCollider: false);
                placed++;
            }
        }

        // Place ~75 bushes across the expanded forest, cabin edges, and shoreline
        if (bushes.Length > 0)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 280 && placed < 75; attempt++)
            {
                float x = (float)(rng.NextDouble() * 320.0 - 160.0);
                float z = (float)(rng.NextDouble() * 150.0 - 144.0); // z in [-144, +6]

                if (IsInsideClearZone(x, z, treeMargin: false)) continue;

                GameObject prefab = bushes[rng.Next(bushes.Length)];
                float yaw = (float)(rng.NextDouble() * 360.0);
                float targetH = (float)(0.8 + rng.NextDouble() * 0.7);

                PlacePropGrounded(prefab, foliageGroup.transform, $"Bush_{placed}", new Vector3(x, -0.04f, z), yaw, targetH, addBoxCollider: false);
                placed++;
            }
        }

        // Place ~95 grass tufts across the expanded shore & woods (no colliders)
        if (grasses.Length > 0)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 320 && placed < 95; attempt++)
            {
                float x = (float)(rng.NextDouble() * 260.0 - 130.0);
                float z = (float)(rng.NextDouble() * 136.0 - 130.0); // z in [-130, +6]

                // Allow grass near the plaza, just keep it strictly outside Cabin_House, Graveyard & dock
                if (x > ActiveCabinBounds.min.x - 1.5f && x < ActiveCabinBounds.max.x + 1.5f &&
                    z > ActiveCabinBounds.min.z - 1.5f && z < ActiveCabinBounds.max.z + 1.5f) continue;
                Bounds graveGrassBounds = PSXGraveyardBuilder.GetGraveyardWorldBounds(1.5f);
                if (x > graveGrassBounds.min.x && x < graveGrassBounds.max.x &&
                    z > graveGrassBounds.min.z && z < graveGrassBounds.max.z) continue;
                if (Mathf.Abs(x) < 3.5f && z > 3f) continue;

                GameObject prefab = grasses[rng.Next(grasses.Length)];
                float yaw = (float)(rng.NextDouble() * 360.0);
                float targetH = (float)(0.35 + rng.NextDouble() * 0.35);

                PlacePropGrounded(prefab, foliageGroup.transform, $"Grass_{placed}", new Vector3(x, -0.03f, z), yaw, targetH, addBoxCollider: false);
                placed++;
            }
        }
    }

    private static void BuildBaySeaStacks(Transform parent)
    {
        GameObject stackGroup = new GameObject("Bay_SeaStacks");
        stackGroup.transform.SetParent(parent, false);

        GameObject rockArc = LoadEnvPrefab("Rock_Arc", "Rocks/Rock Arc.prefab");
        GameObject pile1 = LoadEnvPrefab("Rock_Pile_1", "Rocks/Rock Pile 1.prefab");
        GameObject pile2 = LoadEnvPrefab("Rock_Pile_2", "Rocks/Rock Pile 2.prefab");
        GameObject pine = LoadEnvPrefab("Pine_2", "Trees/Pine 2.prefab");

        // Scenic rock arch & stacks safely outside BoatController playable bounds (minX=-105, maxX=105)
        if (rockArc != null)
        {
            PlacePropGrounded(rockArc, stackGroup.transform, "WestBay_RockArc", new Vector3(-116f, -0.8f, 88f), 25f, 14f, addBoxCollider: false);
            PlacePropGrounded(rockArc, stackGroup.transform, "EastBay_RockArc", new Vector3(118f, -0.8f, 125f), -40f, 16f, addBoxCollider: false);
        }

        if (pile1 != null)
        {
            PlacePropGrounded(pile1, stackGroup.transform, "WestBay_Islet1", new Vector3(-114f, -0.6f, 42f), 12f, 8f, addBoxCollider: false);
            PlacePropGrounded(pile1, stackGroup.transform, "EastBay_Islet1", new Vector3(116f, -0.6f, 66f), 115f, 9f, addBoxCollider: false);
        }

        if (pile2 != null)
        {
            PlacePropGrounded(pile2, stackGroup.transform, "WestBay_Islet2", new Vector3(-118f, -0.6f, 168f), 70f, 10f, addBoxCollider: false);
            PlacePropGrounded(pile2, stackGroup.transform, "EastBay_Islet2", new Vector3(115f, -0.6f, 178f), -25f, 9.5f, addBoxCollider: false);
        }

        if (pine != null)
        {
            PlacePropGrounded(pine, stackGroup.transform, "WestIslet_Pine", new Vector3(-114f, 4.2f, 42f), 30f, 8f, addBoxCollider: false);
            PlacePropGrounded(pine, stackGroup.transform, "EastIslet_Pine", new Vector3(116f, 4.5f, 66f), 140f, 8.5f, addBoxCollider: false);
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

        // Harbor Plaza, Player spawn (0,0,0), Barnaby (5.5,3.5), Rusty Pete (-5.8,3.8), Sister Mara (9.5,8.2)
        float plazaPad = treeMargin ? 3.5f : 1.5f;
        if (x > -10f - plazaPad && x < 14f + plazaPad && z > -6f - plazaPad && z < 12f) return true;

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

    private static void PlacePropGrounded(
        GameObject prefab,
        Transform parent,
        string name,
        Vector3 position,
        float yaw,
        float targetHeight,
        bool addBoxCollider)
    {
        if (prefab == null) return;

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
