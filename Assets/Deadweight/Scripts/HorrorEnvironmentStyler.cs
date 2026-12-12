using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Replaces bright flat low-poly starter kit colors with gritty, weathered,
/// procedurally textured coastal horror materials (wet marsh dirt, dark abyssal sea,
/// mossy coastal basalt, rotten timber planks, desaturated dead pines).
/// </summary>
public static class HorrorEnvironmentStyler
{
    private static Texture2D dirtAlbedoTex;
    private static Texture2D dirtBumpTex;
    private static Texture2D rockAlbedoTex;
    private static Texture2D rockBumpTex;
    private static Texture2D woodAlbedoTex;
    private static Texture2D woodBumpTex;
    private static Texture2D waterAlbedoTex;
    private static Texture2D waterBumpTex;
    private static Texture2D foliageAlbedoTex;

    private static Material cachedWaterMat;
    private static Material cachedPierDeckMat;
    private static Material cachedPierPilingMat;
    private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();
    private const string EditorAssetFolder = "Assets/Deadweight/Materials/HorrorEnvironment";

    public static void ApplyHorrorStylingToWorld()
    {
        EnsureTextures();
        MaterialCache.Clear();
        cachedWaterMat = null;
        cachedPierDeckMat = null;
        cachedPierPilingMat = null;

        GameObject envRoot = GameObject.Find(LowPolyEnvironmentBuilder.EnvironmentRootName);
        if (envRoot != null)
        {
            StyleWater(envRoot.transform.Find(LowPolyEnvironmentBuilder.WaterRootName));
            Transform terrainRoot = envRoot.transform.Find(LowPolyEnvironmentBuilder.TerrainRootName);
            StyleTerrainAndProps(terrainRoot);
            TrimTerrainOverhangAtShoreline(terrainRoot, shorelineZ: 7.5f);
            BasementAnnexBuilder.CarveGroundForExistingBasement();
        }

        StylePier(GameObject.Find("Dock_FishingZone_Placeholder"));
        StyleFishBox(GameObject.Find("FishBox_PortChest"));
        EnsureShorelineSeawall(envRoot != null ? envRoot.transform : null);

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            AssetDatabase.SaveAssets();
        }
#endif
    }

    private static void StyleWater(Transform waterRoot)
    {
        if (waterRoot == null) return;

        if (cachedWaterMat == null)
        {
            Shader oceanShader = Shader.Find(BlackwaterAtmospherePresets.OceanShaderName);
            Material resOcean = Resources.Load<Material>(BlackwaterAtmospherePresets.OceanMaterialResourcePath);
            if (oceanShader == null && resOcean != null) oceanShader = resOcean.shader;

            if (oceanShader != null && oceanShader.isSupported)
            {
                cachedWaterMat = GetOrCreateMaterialWithShader("Blackwater_SunsetOcean_Mat", oceanShader);
                ApplyCalibratedOceanProperties(cachedWaterMat, waterBumpTex);
                MarkAssetDirty(cachedWaterMat);
            }
            else
            {
                cachedWaterMat = GetOrCreateMaterial("Blackwater_HorrorSea_Mat");
                ConfigureTransparentMaterial(cachedWaterMat);
                SetBaseColor(cachedWaterMat, new Color(0.08f, 0.055f, 0.068f, 0.85f));
                SetMainTexture(cachedWaterMat, waterAlbedoTex, new Vector2(8f, 8f));
                SetBumpTexture(cachedWaterMat, waterBumpTex, 0.55f);
                SetSmoothness(cachedWaterMat, 0.86f, metallic: 0.18f);
                MarkAssetDirty(cachedWaterMat);
            }
        }

        foreach (Renderer r in waterRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            if (r.gameObject.name == "Blackwater_Seabed" || r.gameObject.name == "Blackwater_ShoreUndergroundSkirt") continue;
            r.sharedMaterial = cachedWaterMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        EnsureUnderwaterSeabedAndShoreSkirt(waterRoot);
    }

    public static void ApplyCalibratedOceanProperties(Material mat, Texture2D bumpTex = null)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BumpMap") && bumpTex != null) mat.SetTexture("_BumpMap", bumpTex);
        if (mat.HasProperty("_ShorelineZ")) mat.SetFloat("_ShorelineZ", BlackwaterWaterPhysics.ShorelineZ);
        if (mat.HasProperty("_WaveScale")) mat.SetFloat("_WaveScale", 0.085f);
        if (mat.HasProperty("_WaveSpeed")) mat.SetFloat("_WaveSpeed", 0.42f);
        if (mat.HasProperty("_WaveStrength")) mat.SetFloat("_WaveStrength", 0.21f);
        if (mat.HasProperty("_VertexWaveAmp")) mat.SetFloat("_VertexWaveAmp", 0.022f);
        if (mat.HasProperty("_FresnelPower")) mat.SetFloat("_FresnelPower", 3.6f);
        if (mat.HasProperty("_ReflectionStrength")) mat.SetFloat("_ReflectionStrength", 0.64f);
        if (mat.HasProperty("_SunGlintSharpness")) mat.SetFloat("_SunGlintSharpness", 180f);
        if (mat.HasProperty("_SunGlintIntensity")) mat.SetFloat("_SunGlintIntensity", 1.65f);
        if (mat.HasProperty("_SunSheenSharpness")) mat.SetFloat("_SunSheenSharpness", 28f);
        if (mat.HasProperty("_SunSheenIntensity")) mat.SetFloat("_SunSheenIntensity", 0.48f);
        if (mat.HasProperty("_CrestFoamAmount")) mat.SetFloat("_CrestFoamAmount", 0.16f);
    }

    private static void EnsureUnderwaterSeabedAndShoreSkirt(Transform waterRoot)
    {
        if (waterRoot == null) return;

        Material seabedMat = GetOrCreateMaterial("Blackwater_Seabed_Mat");
        SetBaseColor(seabedMat, new Color(0.045f, 0.052f, 0.055f, 1f));
        SetMainTexture(seabedMat, dirtAlbedoTex, new Vector2(28f, 28f));
        SetBumpTexture(seabedMat, dirtBumpTex, 0.8f);
        SetSmoothness(seabedMat, 0.08f, metallic: 0f);
        MarkAssetDirty(seabedMat);

        Transform existingBed = waterRoot.Find("Blackwater_Seabed");
        if (existingBed == null)
        {
            GameObject bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bed.name = "Blackwater_Seabed";
            bed.transform.SetParent(waterRoot, false);
            bed.transform.localPosition = new Vector3(0f, -4.3f, 171.75f);
            bed.transform.localScale = new Vector3(520f, 0.25f, 340f);
            Collider col = bed.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            existingBed = bed.transform;
        }
        Renderer bedRend = existingBed.GetComponent<Renderer>();
        if (bedRend != null) bedRend.sharedMaterial = seabedMat;

        // Opaque underground coastal rock/mud wall strictly BELOW the seawall so it never peeks above water
        Transform existingSkirt = waterRoot.Find("Blackwater_ShoreUndergroundSkirt");
        if (existingSkirt == null)
        {
            GameObject skirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
            skirt.name = "Blackwater_ShoreUndergroundSkirt";
            skirt.transform.SetParent(waterRoot, false);
            Collider col = skirt.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            existingSkirt = skirt.transform;
        }
        existingSkirt.localPosition = new Vector3(0f, -9.8f, 7.15f);
        existingSkirt.localScale = new Vector3(520f, 16.5f, 0.45f);
        Renderer skirtRend = existingSkirt.GetComponent<Renderer>();
        if (skirtRend != null)
        {
            Material skirtMat = GetOrCreateMaterial("Blackwater_ShoreBank_Mat");
            SetBaseColor(skirtMat, new Color(0.07f, 0.075f, 0.08f, 1f));
            SetMainTexture(skirtMat, rockAlbedoTex, new Vector2(40f, 3f));
            SetBumpTexture(skirtMat, rockBumpTex, 0.85f);
            SetSmoothness(skirtMat, 0.12f, metallic: 0f);
            MarkAssetDirty(skirtMat);
            skirtRend.sharedMaterial = skirtMat;
        }
    }

    /// <summary>
    /// Clamps LowPoly_TerrainRoot's Shore_GroundUnderlay and overhanging FieldTiles strictly behind
    /// the shoreline seawall (z <= shorelineZ - 0.12) so NO dark ground slab protrudes over the water.
    /// </summary>
    private static void TrimTerrainOverhangAtShoreline(Transform terrainRoot, float shorelineZ)
    {
        if (terrainRoot == null) return;
        Transform fields = terrainRoot.Find("Shore_LowPolyFields");
        if (fields == null) return;

        float maxAllowedZ = shorelineZ - 0.14f;

        Transform underlay = fields.Find("Shore_GroundUnderlay");
        if (underlay != null)
        {
            const float minZ = -290f;
            float depth = maxAllowedZ - minZ;
            underlay.position = new Vector3(0f, -0.02f, (minZ + maxAllowedZ) * 0.5f);
            underlay.localScale = new Vector3(52f, 1f, depth / 10f);
        }

        for (int i = 0; i < fields.childCount; i++)
        {
            Transform child = fields.GetChild(i);
            if (child == null || !child.name.StartsWith("FieldTile_")) continue;

            Renderer[] rends = child.GetComponentsInChildren<Renderer>(true);
            if (rends == null || rends.Length == 0) continue;

            Bounds combined = rends[0].bounds;
            for (int r = 1; r < rends.Length; r++)
            {
                if (rends[r] != null) combined.Encapsulate(rends[r].bounds);
            }

            if (combined.max.z > maxAllowedZ)
            {
                float pullBack = combined.max.z - maxAllowedZ;
                child.position -= new Vector3(0f, 0f, pullBack);
            }
        }
    }

    /// <summary>
    /// Builds a distinct coastal separation between land and water:
    /// weathered stone-block harbor quay seawall + top coping slabs along the harbor front,
    /// muddy coastal cliff/dirt banks beyond the quay, and a subtle waterline sea-foam edge.
    /// </summary>
    public const string SeawallObjectName = "Blackwater_ShoreSeawall";
    public const string SeawallVersionMarker = "ShoreSeawall_V2_NoClip";

    private static void EnsureShorelineSeawall(Transform parent)
    {
        const string seawallName = SeawallObjectName;
        const string versionName = SeawallVersionMarker;

        GameObject existing = GameObject.Find(seawallName);
        if (existing != null && existing.transform.Find(versionName) != null)
        {
            return;
        }
        if (existing != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(existing);
        }

        GameObject root = new GameObject(seawallName);
        if (parent != null) root.transform.SetParent(parent, false);
        Transform rt = root.transform;

        GameObject marker = new GameObject(versionName);
        marker.transform.SetParent(rt, false);

        // Procedural segmented stone-block seawall texture & coping tile texture
        Texture2D quayWallTex = PersistTextureIfEditor(CreateQuayBlockTexture(256, verticalBlocks: true), "Blackwater_QuayWall_Albedo");
        Texture2D quayTopTex = PersistTextureIfEditor(CreateQuayBlockTexture(256, verticalBlocks: false), "Blackwater_QuayTop_Albedo");

        Material quayWallMat = GetOrCreateMaterial("Blackwater_QuayWall_Mat");
        SetBaseColor(quayWallMat, new Color(0.32f, 0.30f, 0.31f, 1f));
        SetMainTexture(quayWallMat, quayWallTex, new Vector2(24f, 1f));
        SetBumpTexture(quayWallMat, rockBumpTex, 0.9f);
        SetSmoothness(quayWallMat, 0.22f, metallic: 0.02f);
        MarkAssetDirty(quayWallMat);

        Material quayTopMat = GetOrCreateMaterial("Blackwater_QuayTop_Mat");
        SetBaseColor(quayTopMat, new Color(0.48f, 0.44f, 0.39f, 1f));
        SetMainTexture(quayTopMat, quayTopTex, new Vector2(36f, 1f));
        SetBumpTexture(quayTopMat, rockBumpTex, 0.55f);
        SetSmoothness(quayTopMat, 0.14f, metallic: 0f);
        MarkAssetDirty(quayTopMat);

        Material bankEarthMat = GetOrCreateMaterial("Blackwater_EarthBankLip_Mat");
        SetBaseColor(bankEarthMat, new Color(0.24f, 0.17f, 0.13f, 1f));
        SetMainTexture(bankEarthMat, dirtAlbedoTex, new Vector2(30f, 1.5f));
        SetBumpTexture(bankEarthMat, dirtBumpTex, 0.95f);
        SetSmoothness(bankEarthMat, 0.10f, metallic: 0f);
        MarkAssetDirty(bankEarthMat);

        Material foamMat = GetOrCreateMaterial("Blackwater_ShoreFoamLine_Mat");
        ConfigureTransparentMaterial(foamMat);
        SetBaseColor(foamMat, new Color(0.76f, 0.72f, 0.66f, 0.28f));
        SetMainTexture(foamMat, waterAlbedoTex, new Vector2(45f, 1f));
        SetSmoothness(foamMat, 0.32f, metallic: 0f);
        MarkAssetDirty(foamMat);

        Material bollardMat = GetOrCreateMaterial("Blackwater_QuayBollard_Mat");
        SetBaseColor(bollardMat, new Color(0.16f, 0.15f, 0.16f, 1f));
        SetSmoothness(bollardMat, 0.28f, metallic: 0.35f);
        MarkAssetDirty(bollardMat);

        // 1. Harbor Stone Quay Sections (West Quay x in [-52, -2.12], East Quay x in [2.12, 58]) — clean non-clipping gap for wooden pier
        BuildQuaySpan(rt, "WestQuay", -52f, -2.12f, quayWallMat, quayTopMat, bollardMat);
        BuildQuaySpan(rt, "EastQuay", 2.12f, 58f, quayWallMat, quayTopMat, bollardMat);

        // 2. Natural Muddy Earth / Cliff Banks extending beyond the harbor quay on both sides
        BuildEarthBankSpan(rt, "FarWestBank", -210f, -52.02f, bankEarthMat);
        BuildEarthBankSpan(rt, "FarEastBank", 58.02f, 210f, bankEarthMat);

        // 3. Subtle pale waterline foam edge cleanly seaward of the seawall & curb (z in [7.79, 8.21], y = -0.135)
        CreateSeawallBlock(rt, "Shoreline_WaterFoam", new Vector3(0f, -0.135f, 8.00f), new Vector3(420f, 0.015f, 0.42f), foamMat);
    }

    private static void BuildQuaySpan(Transform parent, string spanName, float minX, float maxX, Material wallMat, Material topMat, Material bollardMat)
    {
        float length = maxX - minX;
        float centerX = (minX + maxX) * 0.5f;

        // Vertical stone seawall embankment stopping cleanly UNDER the sidewalk & curb (y in [-2.10, -0.02], z in [7.02, 7.76])
        CreateSeawallBlock(parent, $"{spanName}_WallFace", new Vector3(centerX, -1.06f, 7.39f), new Vector3(length, 2.08f, 0.74f), wallMat);

        // Raised weathered stone/plank promenade sidewalk cleanly ending before CurbLip (y in [-0.015, 0.085], z in [6.00, 7.52])
        CreateSeawallBlock(parent, $"{spanName}_CopingTop", new Vector3(centerX, 0.035f, 6.76f), new Vector3(length, 0.10f, 1.52f), topMat);

        // Darker stone curb lip directly bordering the outer edge with ZERO overlap into CopingTop or WallFace (y in [-0.015, 0.115], z in [7.53, 7.78])
        CreateSeawallBlock(parent, $"{spanName}_CurbLip", new Vector3(centerX, 0.050f, 7.655f), new Vector3(length, 0.13f, 0.25f), wallMat);

        // Harbor iron/timber bollards seated flush on top of CurbLip (base at y = 0.115, zero clipping into sidewalk)
        float startX = minX + 4.0f;
        for (float x = startX; x <= maxX - 3.5f; x += 8.0f)
        {
            GameObject bollard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bollard.name = $"{spanName}_Bollard_{Mathf.RoundToInt(x)}";
            bollard.transform.SetParent(parent, false);
            bollard.transform.position = new Vector3(x, 0.335f, 7.65f);
            bollard.transform.localScale = new Vector3(0.22f, 0.22f, 0.22f);
            Collider col = bollard.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }
            Renderer r = bollard.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = bollardMat;
        }
    }

    private static void BuildEarthBankSpan(Transform parent, string spanName, float minX, float maxX, Material earthMat)
    {
        float length = maxX - minX;
        float centerX = (minX + maxX) * 0.5f;

        // Natural exposed coastal dirt/mud bank lip separating land from water
        CreateSeawallBlock(parent, $"{spanName}_BankFace", new Vector3(centerX, -0.82f, 7.42f), new Vector3(length, 1.74f, 0.90f), earthMat);
    }

    private static void CreateSeawallBlock(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.position = pos;
        obj.transform.localScale = scale;
        Collider col = obj.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private static Texture2D CreateQuayBlockTexture(int size, bool verticalBlocks)
    {
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float grain = TileableNoise(u, v, 14f) * 0.55f + TileableNoise(u, v, 34f) * 0.45f;

                // Crisp stone-block / slab mortar grooves + dark water-stain gradient near bottom
                float seamX = Mathf.Min(u % 0.5f, 0.5f - (u % 0.5f));
                float seamY = verticalBlocks
                    ? Mathf.Min(v, 1f - v)
                    : Mathf.Min(v % 0.5f, 0.5f - (v % 0.5f));
                bool inGroove = seamX < 0.022f || seamY < 0.028f;

                // Corner rivets / weathered pit marks like harbor quay slabs
                float cellU = (u * 2f) % 1f;
                float cellV = verticalBlocks ? v : (v * 2f) % 1f;
                bool cornerBolt = (cellU < 0.09f || cellU > 0.91f) && (cellV < 0.09f || cellV > 0.91f);

                float shade = Mathf.Lerp(0.58f, 0.96f, grain);
                if (verticalBlocks)
                {
                    // Wet dark algae/tide line toward the bottom where water laps
                    float tideDarken = Mathf.Lerp(0.45f, 1.0f, Mathf.SmoothStep(0.05f, 0.65f, v));
                    shade *= tideDarken;
                }
                if (inGroove) shade *= 0.36f;
                else if (cornerBolt) shade *= 0.62f;

                pixels[y * size + x] = new Color(shade, shade * 0.98f, shade * 0.95f, 1f);
            }
        }

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = verticalBlocks ? "Blackwater_QuayWall_Albedo" : "Blackwater_QuayTop_Albedo",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        tex.SetPixels(pixels);
        tex.Apply(true);
        return tex;
    }

    private static void StyleTerrainAndProps(Transform terrainRoot)
    {
        if (terrainRoot == null) return;

        foreach (Renderer r in terrainRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            string goName = r.gameObject.name.ToLowerInvariant();
            string parentName = r.transform.parent != null ? r.transform.parent.name.ToLowerInvariant() : "";
            string combined = goName + " " + parentName;

            Material[] srcMats = r.sharedMaterials;
            if (srcMats == null || srcMats.Length == 0) continue;

            Material[] styled = new Material[srcMats.Length];
            for (int i = 0; i < srcMats.Length; i++)
            {
                styled[i] = BuildHorrorVariant(srcMats[i], combined);
            }
            r.sharedMaterials = styled;
        }
    }

    private static void StylePier(GameObject dock)
    {
        if (dock == null) return;

        if (cachedPierDeckMat == null)
        {
            cachedPierDeckMat = GetOrCreateMaterial("Blackwater_RottenPierDeck_Mat");
            SetBaseColor(cachedPierDeckMat, new Color(0.24f, 0.19f, 0.15f, 1f));
            SetMainTexture(cachedPierDeckMat, woodAlbedoTex, new Vector2(2f, 4f));
            SetBumpTexture(cachedPierDeckMat, woodBumpTex, 0.85f);
            SetSmoothness(cachedPierDeckMat, 0.16f, metallic: 0f);
            MarkAssetDirty(cachedPierDeckMat);
        }

        if (cachedPierPilingMat == null)
        {
            cachedPierPilingMat = GetOrCreateMaterial("Blackwater_WetPiling_Mat");
            SetBaseColor(cachedPierPilingMat, new Color(0.15f, 0.12f, 0.09f, 1f));
            SetMainTexture(cachedPierPilingMat, woodAlbedoTex, new Vector2(1.5f, 2f));
            SetBumpTexture(cachedPierPilingMat, woodBumpTex, 0.9f);
            SetSmoothness(cachedPierPilingMat, 0.24f, metallic: 0f);
            MarkAssetDirty(cachedPierPilingMat);
        }

        Renderer dockRend = dock.GetComponent<Renderer>();
        if (dockRend != null) dockRend.sharedMaterial = cachedPierDeckMat;

        Transform pilings = dock.transform.Find("PierPilings");
        if (pilings != null)
        {
            foreach (Renderer r in pilings.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.sharedMaterial = cachedPierPilingMat;
            }
        }
    }

    private static void StyleFishBox(GameObject fishBox)
    {
        if (fishBox == null) return;
        // FishBox is now styled as an insulated marine fishing cooler via FishBoxChest.BuildCoolerVisuals.
        FishBoxChest.BuildCoolerVisuals(fishBox.transform);
    }

    private static Material BuildHorrorVariant(Material source, string contextName)
    {
        // Already a styled Horror_* material with a clean short name -> keep as-is (prevents recursive re-darkening & filename growth!)
        if (source != null && source.name.StartsWith("Horror_", System.StringComparison.OrdinalIgnoreCase) && source.name.Length <= 72)
        {
            return source;
        }

        Color orig = ExtractColor(source);
        string srcName = source != null ? source.name.ToLowerInvariant() : "null";
        if (srcName.StartsWith("horror_"))
        {
            // Collapse any previously stacked "horror_marsh_horror_marsh_..." name to a short stable key
            srcName = "styled";
        }
        string key = $"{srcName}_{Mathf.RoundToInt(orig.r * 20)}_{Mathf.RoundToInt(orig.g * 20)}_{Mathf.RoundToInt(orig.b * 20)}";

        bool isRock = contextName.Contains("rock") || contextName.Contains("mountain") || contextName.Contains("stone") || srcName.Contains("rock") || srcName.Contains("stone") || srcName.Contains("grey") || srcName.Contains("gray");
        bool isTree = contextName.Contains("tree") || contextName.Contains("bush") || contextName.Contains("foliage") || contextName.Contains("pine") || contextName.Contains("leaf") || srcName.Contains("leaf") || srcName.Contains("leaves");
        bool isBark = contextName.Contains("trunk") || contextName.Contains("wood") || contextName.Contains("log") || contextName.Contains("stump") || srcName.Contains("bark") || srcName.Contains("wood") || srcName.Contains("brown");
        bool isGround = contextName.Contains("field") || contextName.Contains("terrain") || contextName.Contains("ground") || contextName.Contains("grass") || contextName.Contains("forest");

        // Classify by hue when prefab shares generic material names
        bool looksGreen = orig.g > orig.r * 1.08f && orig.g > orig.b * 1.05f;
        bool looksBrown = orig.r > orig.b * 1.25f && orig.r > orig.g * 0.95f && orig.r < 0.65f;

        string category;
        if (isBark || (isTree && looksBrown)) category = "bark";
        else if (isTree || (looksGreen && !isGround)) category = "foliage";
        else if (isRock && !looksGreen) category = "rock";
        else if (isGround || looksGreen) category = "marsh";
        else category = "rock";

        string cacheKey = $"{category}_{key}";
        if (MaterialCache.TryGetValue(cacheKey, out Material cached) && cached != null)
        {
            return cached;
        }

        string safeMatName = SanitizeAssetName($"Horror_{category}_{key}");
        Material mat = GetOrCreateMaterial(safeMatName);

        switch (category)
        {
            case "marsh":
            {
                // Desaturated muddy coastal peat & dead marsh grass — kills cartoon neon green
                Color baseCol = DesaturateAndDarken(orig, saturationMult: 0.34f, valueMult: 0.42f, tint: new Color(0.58f, 0.56f, 0.44f));
                SetBaseColor(mat, baseCol);
                SetMainTexture(mat, dirtAlbedoTex, new Vector2(18f, 18f));
                SetBumpTexture(mat, dirtBumpTex, 0.78f);
                SetSmoothness(mat, 0.08f, metallic: 0f);
                break;
            }
            case "foliage":
            {
                // Dark moody northern spruce & dead coastal brush
                Color baseCol = DesaturateAndDarken(orig, saturationMult: 0.38f, valueMult: 0.36f, tint: new Color(0.46f, 0.55f, 0.44f));
                SetBaseColor(mat, baseCol);
                SetMainTexture(mat, foliageAlbedoTex, new Vector2(3f, 3f));
                SetBumpTexture(mat, dirtBumpTex, 0.55f);
                SetSmoothness(mat, 0.06f, metallic: 0f);
                break;
            }
            case "bark":
            {
                Color baseCol = DesaturateAndDarken(orig, saturationMult: 0.42f, valueMult: 0.38f, tint: new Color(0.52f, 0.44f, 0.36f));
                SetBaseColor(mat, baseCol);
                SetMainTexture(mat, woodAlbedoTex, new Vector2(2f, 4f));
                SetBumpTexture(mat, woodBumpTex, 0.85f);
                SetSmoothness(mat, 0.08f, metallic: 0f);
                break;
            }
            default: // rock / cliffs / mountains
            {
                Color baseCol = DesaturateAndDarken(orig, saturationMult: 0.25f, valueMult: 0.42f, tint: new Color(0.54f, 0.56f, 0.60f));
                SetBaseColor(mat, baseCol);
                SetMainTexture(mat, rockAlbedoTex, new Vector2(6f, 6f));
                SetBumpTexture(mat, rockBumpTex, 0.90f);
                SetSmoothness(mat, 0.18f, metallic: 0.04f);
                break;
            }
        }

        MarkAssetDirty(mat);
        MaterialCache[cacheKey] = mat;
        return mat;
    }

    public static Material GetOrCreateMaterial(string matName)
    {
        return GetOrCreateMaterialWithShader(matName, GetLitShader());
    }

    public static Material GetOrCreateMaterialWithShader(string matName, Shader shader)
    {
        if (shader == null) shader = GetLitShader();
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolder();
            string path = $"{EditorAssetFolder}/{SanitizeAssetName(matName)}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing == null)
            {
                existing = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(existing, path);
            }
            else if (existing.shader != shader)
            {
                existing.shader = shader;
            }
            return existing;
        }
#endif
        return new Material(shader) { name = matName };
    }

    public static Texture2D PersistTextureIfEditor(Texture2D tex, string assetName)
    {
        if (tex == null) return null;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolder();
            string path = $"{EditorAssetFolder}/{SanitizeAssetName(assetName)}.asset";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
            {
                Object.DestroyImmediate(tex);
                return existing;
            }
            AssetDatabase.CreateAsset(tex, path);
            EditorUtility.SetDirty(tex);
            return tex;
        }
#endif
        return tex;
    }

    public static void MarkAssetDirty(Object asset)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && asset != null)
        {
            EditorUtility.SetDirty(asset);
        }
#endif
    }

    private static string SanitizeAssetName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "HorrorMat";
        char[] chars = raw.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') chars[i] = '_';
        }
        string cleaned = new string(chars);
        if (cleaned.Length > 64)
        {
            string hash = ((uint)cleaned.GetHashCode()).ToString("X8");
            cleaned = cleaned.Substring(0, 55) + "_" + hash;
        }
        return cleaned;
    }

#if UNITY_EDITOR
    private static void EnsureEditorFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Deadweight/Materials"))
            AssetDatabase.CreateFolder("Assets/Deadweight", "Materials");
        if (!AssetDatabase.IsValidFolder(EditorAssetFolder))
            AssetDatabase.CreateFolder("Assets/Deadweight/Materials", "HorrorEnvironment");
    }
#endif

    private static Color ExtractColor(Material mat)
    {
        if (mat == null) return new Color(0.4f, 0.42f, 0.4f, 1f);
        if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
        if (mat.HasProperty("_Color")) return mat.GetColor("_Color");
        return new Color(0.4f, 0.42f, 0.4f, 1f);
    }

    private static Color DesaturateAndDarken(Color c, float saturationMult, float valueMult, Color tint)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        s *= saturationMult;
        v = Mathf.Clamp(v * valueMult, 0.10f, 0.42f);
        Color muted = Color.HSVToRGB(h, s, v);
        muted.r = Mathf.Lerp(muted.r, muted.r * tint.r * 1.6f, 0.55f);
        muted.g = Mathf.Lerp(muted.g, muted.g * tint.g * 1.6f, 0.55f);
        muted.b = Mathf.Lerp(muted.b, muted.b * tint.b * 1.6f, 0.55f);
        muted.a = 1f;
        return muted;
    }

    private static Shader GetLitShader()
    {
        return GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");
    }

    private static void ConfigureTransparentMaterial(Material mat)
    {
        if (mat == null) return;

        // URP Lit transparent surface setup
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_SrcBlendAlpha")) mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        if (mat.HasProperty("_DstBlendAlpha")) mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);

        // Built-in Standard fallback
        if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 3f);

        mat.SetOverrideTag("RenderType", "Transparent");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void SetBaseColor(Material mat, Color color)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
    }

    private static void SetMainTexture(Material mat, Texture2D tex, Vector2 tiling)
    {
        if (tex == null) return;
        if (mat.HasProperty("_BaseMap"))
        {
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", tiling);
        }
        if (mat.HasProperty("_MainTex"))
        {
            mat.SetTexture("_MainTex", tex);
            mat.SetTextureScale("_MainTex", tiling);
        }
    }

    private static void SetBumpTexture(Material mat, Texture2D bump, float scale)
    {
        if (bump == null) return;
        if (mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", bump);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", scale);
        }
    }

    private static void SetSmoothness(Material mat, float smoothness, float metallic)
    {
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
    }

    private static void EnsureTextures()
    {
        if (dirtAlbedoTex != null) return;

        GenerateNoisePair("HorrorDirt", 256, 7f, 19f, 43f, new Color(0.54f, 0.50f, 0.40f), new Color(0.88f, 0.86f, 0.76f), 2.4f, out dirtAlbedoTex, out dirtBumpTex);
        GenerateNoisePair("HorrorRock", 256, 5f, 15f, 37f, new Color(0.45f, 0.47f, 0.50f), new Color(0.86f, 0.88f, 0.90f), 3.0f, out rockAlbedoTex, out rockBumpTex);
        GenerateWoodPair("HorrorWood", 256, out woodAlbedoTex, out woodBumpTex);
        GenerateNoisePair("HorrorWater", 256, 10f, 24f, 52f, new Color(0.55f, 0.65f, 0.72f), new Color(0.95f, 0.98f, 1.0f), 1.8f, out waterAlbedoTex, out waterBumpTex);
        GenerateNoisePair("HorrorFoliage", 128, 12f, 28f, 56f, new Color(0.45f, 0.50f, 0.44f), new Color(0.85f, 0.88f, 0.80f), 1.6f, out foliageAlbedoTex, out _);
    }

    private static void GenerateNoisePair(
        string name,
        int size,
        float f1,
        float f2,
        float f3,
        Color darkCol,
        Color lightCol,
        float bumpStrength,
        out Texture2D albedo,
        out Texture2D normalMap)
    {
        float[] heights = new float[size * size];
        Color[] colors = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float n = TileableNoise(u, v, f1) * 0.52f
                        + TileableNoise(u, v, f2) * 0.30f
                        + TileableNoise(u, v, f3) * 0.18f;
                heights[y * size + x] = n;
                colors[y * size + x] = Color.Lerp(darkCol, lightCol, Mathf.Clamp01(n));
            }
        }

        albedo = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = name + "_Albedo",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        albedo.SetPixels(colors);
        albedo.Apply(true);
        albedo = PersistTextureIfEditor(albedo, name + "_Albedo");

        normalMap = BuildNormalMap(name + "_Normal", size, heights, bumpStrength);
        normalMap = PersistTextureIfEditor(normalMap, name + "_Normal");
    }

    private static void GenerateWoodPair(string name, int size, out Texture2D albedo, out Texture2D normalMap)
    {
        float[] heights = new float[size * size];
        Color[] colors = new Color[size * size];
        const int plankCount = 8;

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float plankU = (u * plankCount) % 1f;
                float seam = (plankU < 0.05f || plankU > 0.95f) ? 0.18f : 1.0f;
                float grain = TileableNoise(u * 2.5f, v * 0.5f, 18f) * 0.65f
                            + TileableNoise(u * 4f, v * 0.8f, 36f) * 0.35f;
                float h = grain * seam;
                heights[y * size + x] = h;
                colors[y * size + x] = Color.Lerp(new Color(0.32f, 0.27f, 0.22f), new Color(0.86f, 0.80f, 0.72f), Mathf.Clamp01(h));
            }
        }

        albedo = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = name + "_Albedo",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        albedo.SetPixels(colors);
        albedo.Apply(true);
        albedo = PersistTextureIfEditor(albedo, name + "_Albedo");

        normalMap = BuildNormalMap(name + "_Normal", size, heights, 3.2f);
        normalMap = PersistTextureIfEditor(normalMap, name + "_Normal");
    }

    private static Texture2D BuildNormalMap(string name, int size, float[] heights, float strength)
    {
        Color[] normals = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            int ym = (y - 1 + size) % size;
            int yp = (y + 1) % size;
            for (int x = 0; x < size; x++)
            {
                int xm = (x - 1 + size) % size;
                int xp = (x + 1) % size;
                float dx = (heights[y * size + xp] - heights[y * size + xm]) * strength;
                float dy = (heights[yp * size + x] - heights[ym * size + x]) * strength;
                Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        }

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, linear: true)
        {
            name = name,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        tex.SetPixels(normals);
        tex.Apply(true);
        return tex;
    }

    private static float TileableNoise(float u, float v, float freq)
    {
        // Seamless 2D periodic blend of Perlin noise
        float x = u * freq;
        float y = v * freq;
        float n00 = Mathf.PerlinNoise(x, y);
        float n10 = Mathf.PerlinNoise(x - freq, y);
        float n01 = Mathf.PerlinNoise(x, y - freq);
        float n11 = Mathf.PerlinNoise(x - freq, y - freq);
        float tx = u * u * (3f - 2f * u);
        float ty = v * v * (3f - 2f * v);
        return Mathf.Lerp(Mathf.Lerp(n00, n10, tx), Mathf.Lerp(n01, n11, tx), ty);
    }
}
