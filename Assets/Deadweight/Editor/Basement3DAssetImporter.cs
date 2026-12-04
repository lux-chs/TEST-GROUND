#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Configures Basement.fbx colliders, wires its textures from Assets/Deadweight/Models/Basement3D/textures/
/// into proper Material assets, and exports runtime-loadable prefabs to Assets/Resources/Deadweight/
/// for both FurnishedCabin (PFB_Building_Full) and Basement3D (Basement.fbx).
/// </summary>
[InitializeOnLoad]
public static class Basement3DAssetImporter
{
    public const string FurnishedCabinPrefabPath = "Assets/FurnishedCabin/Prefabs/PFB_Building_Full.prefab";
    public const string BasementFbxPath = "Assets/Deadweight/Models/Basement3D/source/Basement.fbx";
    public const string BasementTexturesFolder = "Assets/Deadweight/Models/Basement3D/textures";
    public const string BasementMaterialsFolder = "Assets/Deadweight/Models/Basement3D/Materials";

    public const string ResourcesFolder = "Assets/Resources/Deadweight";
    public const string ResourcesCabinPrefabPath = "Assets/Resources/Deadweight/FurnishedCabin_Full.prefab";
    public const string ResourcesBasementPrefabPath = "Assets/Resources/Deadweight/Basement_3D.prefab";
    public const string AnnexResourcesFolder = "Assets/Resources/Deadweight/BasementAnnex";
    public const string AnnexTexturesFolder = "Assets/Resources/Deadweight/BasementAnnex/Textures";
    private const string MaterialFixMarkerAsset = "Assets/Resources/Deadweight/BasementAnnex/Annex_BasementWall.mat";
    private const string MaterialRebuildSessionKey = "Deadweight_Basement3D_MatFix_V3";

    static Basement3DAssetImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool missingCore = !File.Exists(ResourcesCabinPrefabPath)
                || !File.Exists(ResourcesBasementPrefabPath)
                || !File.Exists(MaterialFixMarkerAsset);
            bool needsMatRefresh = !SessionState.GetBool(MaterialRebuildSessionKey, false);
            if (missingCore || needsMatRefresh)
            {
                SessionState.SetBool(MaterialRebuildSessionKey, true);
                EnsureAssetsPrepared(forceRebuild: true);
            }
        };
    }

    [MenuItem("Tools/Deadweight/8. Prepare Furnished Cabin & Basement3D Assets")]
    public static void PrepareAssetsMenu()
    {
        EnsureAssetsPrepared(forceRebuild: true);
    }

    public static void EnsureAssetsPrepared(bool forceRebuild = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        if (!SessionState.GetBool(MaterialRebuildSessionKey, false))
        {
            SessionState.SetBool(MaterialRebuildSessionKey, true);
            forceRebuild = true;
        }

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "BasementAnnex");
        EnsureFolder("Assets/Deadweight/Models/Basement3D", "Materials");

        ConfigureBasementTextures();
        ConfigureAnnexTexturesAndMaterials(forceRebuild);
        ConfigureBasementFbxAndMaterials(forceRebuild);
        BuildResourcesPrefabs(forceRebuild);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void ConfigureBasementTextures()
    {
        if (!AssetDatabase.IsValidFolder(BasementTexturesFolder)) return;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { BasementTexturesFolder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool isNormal = fileName.Contains("_nor") || fileName.Contains("normal");

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool dirty = false;
            if (isNormal && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                dirty = true;
            }
            if (importer.wrapMode != TextureWrapMode.Repeat)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                dirty = true;
            }
            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static void ConfigureAnnexTexturesAndMaterials(bool forceRebuild)
    {
        if (AssetDatabase.IsValidFolder(AnnexTexturesFolder))
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { AnnexTexturesFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                bool isNormal = fileName.EndsWith("_normal") || fileName.Contains("normal");

                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                bool dirty = false;
                if (isNormal && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (importer.wrapMode != TextureWrapMode.Repeat)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    dirty = true;
                }
                if (dirty)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        // Persist house-matching architectural materials for the connected Basement Annex
        CreateOrUpdateAnnexMaterial("Annex_Brick", "CabinAnnex_Brick_Albedo", "CabinAnnex_Brick_Normal",
            Color.white, metallic: 0.0f, smoothness: 0.16f, bumpScale: 1.0f, forceRebuild);
        CreateOrUpdateAnnexMaterial("Annex_Slate", "CabinAnnex_Slate_Albedo", "CabinAnnex_Slate_Normal",
            new Color(0.92f, 0.92f, 0.94f, 1f), metallic: 0.05f, smoothness: 0.24f, bumpScale: 0.9f, forceRebuild);
        CreateOrUpdateAnnexMaterial("Annex_Stucco", "CabinAnnex_Stucco_Albedo", "CabinAnnex_Stucco_Normal",
            Color.white, metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.8f, forceRebuild);
        CreateOrUpdateAnnexMaterial("Annex_RoofShingles", "CabinAnnex_RoofShingles_Albedo", "CabinAnnex_RoofShingles_Normal",
            Color.white, metallic: 0.05f, smoothness: 0.22f, bumpScale: 1.0f, forceRebuild);
        CreateOrUpdateAnnexMaterial("Annex_RoofFascia", "CabinAnnex_RoofFascia_Albedo", "CabinAnnex_RoofFascia_Normal",
            new Color(0.95f, 0.95f, 0.95f, 1f), metallic: 0.08f, smoothness: 0.25f, bumpScale: 0.6f, forceRebuild);
        CreateOrUpdateAnnexMaterial("Annex_DoorWood", "CabinAnnex_DoorWood_Albedo", "CabinAnnex_DoorWood_Normal",
            new Color(0.86f, 0.80f, 0.74f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 0.9f, forceRebuild);

        // Dark weathered iron & concrete materials backed by Basement3D textures for hinges, trim, stairs & keepsakes
        Dictionary<string, Texture2D> baseTex = LoadBasementTextures();
        CreateOrUpdateDirectMaterial("Annex_DarkIron",
            FindTex(baseTex, "rusty_metal_03_diff"), FindTex(baseTex, "rusty_metal_03_nor"),
            new Color(0.32f, 0.32f, 0.35f, 1f), metallic: 0.72f, smoothness: 0.38f, bumpScale: 0.9f, Vector2.one, forceRebuild);
        CreateOrUpdateDirectMaterial("Annex_Concrete",
            FindTex(baseTex, "dirty_concrete_diff"), FindTex(baseTex, "dirty_concrete_nor"),
            new Color(0.82f, 0.82f, 0.80f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 1.0f, new Vector2(1.5f, 1.5f), forceRebuild);
        CreateOrUpdateDirectMaterial("Annex_Plywood",
            FindTex(baseTex, "plywood_diff"), FindTex(baseTex, "plywood_nor"),
            new Color(0.82f, 0.76f, 0.68f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.85f, Vector2.one, forceRebuild);

        // Moody basement interior concrete fallbacks (persisted in Resources so interior is NEVER white)
        CreateOrUpdateDirectMaterial("Annex_BasementFloor",
            FindTex(baseTex, "concrete_floor_painted_diff"), FindTex(baseTex, "concrete_floor_painted_nor"),
            new Color(0.76f, 0.77f, 0.75f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 1.15f, new Vector2(4.0f, 4.0f), forceRebuild);
        CreateOrUpdateDirectMaterial("Annex_BasementWall",
            FindTex(baseTex, "dirty_concrete_diff"), FindTex(baseTex, "dirty_concrete_nor"),
            new Color(0.72f, 0.71f, 0.69f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 1.15f, new Vector2(1.5f, 1.5f), forceRebuild);
        CreateOrUpdateDirectMaterial("Annex_BasementCeiling",
            FindTex(baseTex, "rebar_reinforced_concrete_diff") ?? FindTex(baseTex, "dirty_concrete_diff"),
            FindTex(baseTex, "rebar_reinforced_concrete_nor") ?? FindTex(baseTex, "dirty_concrete_nor"),
            new Color(0.64f, 0.65f, 0.67f, 1f), metallic: 0.0f, smoothness: 0.34f, bumpScale: 1.15f, new Vector2(2.2f, 2.2f), forceRebuild);

        // Ensure Fields.fbx (Low Poly Environment Starter Kit ground tiles) is readable for runtime stairwell cutout
        const string fieldsFbxPath = "Assets/Low Poly Environment Starter Kit/Source/Meshes/Terrains/Fields.fbx";
        ModelImporter fieldsImporter = AssetImporter.GetAtPath(fieldsFbxPath) as ModelImporter;
        if (fieldsImporter != null && !fieldsImporter.isReadable)
        {
            fieldsImporter.isReadable = true;
            fieldsImporter.SaveAndReimport();
        }

        // Warm emissive bulb glass material for annex porch lantern & stairwell bulbs
        CreateOrUpdateEmissiveMaterial("Annex_WarmBulbGlow", new Color(1.0f, 0.84f, 0.52f, 1f), 2.2f, forceRebuild);
    }

    private static void CreateOrUpdateEmissiveMaterial(string matName, Color color, float emissionIntensity, bool forceRebuild)
    {
        string matPath = $"{AnnexResourcesFolder}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null && !forceRebuild) return;

        bool created = false;
        if (mat == null)
        {
            mat = new Material(GetDefaultLitShader());
            mat.name = matName;
            created = true;
        }

        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * emissionIntensity);
        }

        if (created) AssetDatabase.CreateAsset(mat, matPath);
        else EditorUtility.SetDirty(mat);
    }

    private static void CreateOrUpdateAnnexMaterial(
        string matName,
        string albedoBaseName,
        string normalBaseName,
        Color tint,
        float metallic,
        float smoothness,
        float bumpScale,
        bool forceRebuild)
    {
        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{AnnexTexturesFolder}/{albedoBaseName}.png");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{AnnexTexturesFolder}/{normalBaseName}.png");
        CreateOrUpdateDirectMaterial(matName, albedo, normal, tint, metallic, smoothness, bumpScale, Vector2.one, forceRebuild);
    }

    private static void CreateOrUpdateDirectMaterial(
        string matName,
        Texture2D albedo,
        Texture2D normal,
        Color tint,
        float metallic,
        float smoothness,
        float bumpScale,
        Vector2 tiling,
        bool forceRebuild)
    {
        string matPath = $"{AnnexResourcesFolder}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null && !forceRebuild) return;

        bool created = false;
        if (mat == null)
        {
            mat = new Material(GetDefaultLitShader());
            mat.name = matName;
            created = true;
        }

        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);

        if (albedo != null)
        {
            mat.mainTexture = albedo;
            mat.mainTextureScale = tiling;
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", tiling);
            }
        }

        if (normal != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        }

        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

        if (created) AssetDatabase.CreateAsset(mat, matPath);
        else EditorUtility.SetDirty(mat);
    }

    private static void ConfigureBasementFbxAndMaterials(bool forceRebuild)
    {
        ModelImporter importer = AssetImporter.GetAtPath(BasementFbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[Deadweight] Basement FBX not found at {BasementFbxPath}");
            return;
        }

        bool needsReimport = false;
        if (!importer.addCollider)
        {
            importer.addCollider = true;
            needsReimport = true;
        }
        if (!importer.isReadable)
        {
            importer.isReadable = true;
            needsReimport = true;
        }

        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            needsReimport = true;
        }

        if (needsReimport)
        {
            importer.SaveAndReimport();
        }

        // Load all available Basement3D textures indexed by normalized base name
        Dictionary<string, Texture2D> textures = LoadBasementTextures();
        if (textures.Count == 0) return;

        // 1. Update EVERY existing .mat asset already extracted/remapped in BasementMaterialsFolder!
        //    (Once an FBX has externalObjects remaps, LoadAllAssetsAtPath(fbx) may no longer return
        //    embedded Material sub-assets, so updating the disk .mat files directly is essential!)
        int updatedDiskMats = 0;
        if (AssetDatabase.IsValidFolder(BasementMaterialsFolder))
        {
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { BasementMaterialsFolder });
            foreach (string guid in matGuids)
            {
                string matPath = AssetDatabase.GUIDToAssetPath(guid);
                Material diskMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (diskMat == null) continue;

                if (forceRebuild || diskMat.mainTexture == null)
                {
                    ApplyTexturesToMaterial(diskMat, diskMat, textures);
                    EditorUtility.SetDirty(diskMat);
                    updatedDiskMats++;
                }
            }
        }

        // 2. Also inspect embedded materials on the FBX (in case any haven't been remapped yet)
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(BasementFbxPath);
        bool remappedAny = false;

        foreach (UnityEngine.Object sub in subAssets)
        {
            Material embeddedMat = sub as Material;
            if (embeddedMat == null) continue;

            string safeName = SanitizeFileName(embeddedMat.name);
            string matPath = $"{BasementMaterialsFolder}/{safeName}.mat";
            Material diskMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);

            if (diskMat == null || forceRebuild)
            {
                bool created = false;
                if (diskMat == null)
                {
                    Shader shader = GetDefaultLitShader();
                    diskMat = new Material(shader);
                    diskMat.name = embeddedMat.name;
                    created = true;
                }

                ApplyTexturesToMaterial(diskMat, embeddedMat, textures);

                if (created)
                {
                    AssetDatabase.CreateAsset(diskMat, matPath);
                }
                else
                {
                    EditorUtility.SetDirty(diskMat);
                }
            }

            if (diskMat != null)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embeddedMat.name);
                importer.AddRemap(id, diskMat);
                remappedAny = true;
            }
        }

        if (updatedDiskMats > 0 || remappedAny)
        {
            AssetDatabase.SaveAssets();
            importer.SaveAndReimport();
            Debug.Log($"[Deadweight] Configured Basement.fbx colliders and textured {updatedDiskMats} Basement3D material(s).");
        }
    }

    private static void BuildResourcesPrefabs(bool forceRebuild)
    {
        // 1. FurnishedCabin_Full.prefab in Resources/Deadweight/
        if (forceRebuild || AssetDatabase.LoadAssetAtPath<GameObject>(ResourcesCabinPrefabPath) == null)
        {
            GameObject cabinSource = AssetDatabase.LoadAssetAtPath<GameObject>(FurnishedCabinPrefabPath);
            if (cabinSource != null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(cabinSource);
                if (instance != null)
                {
                    instance.name = "FurnishedCabin_Full";
                    PrefabUtility.SaveAsPrefabAsset(instance, ResourcesCabinPrefabPath);
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            else
            {
                Debug.LogWarning($"[Deadweight] FurnishedCabin prefab not found at {FurnishedCabinPrefabPath}");
            }
        }

        // 2. Basement_3D.prefab in Resources/Deadweight/
        if (forceRebuild || AssetDatabase.LoadAssetAtPath<GameObject>(ResourcesBasementPrefabPath) == null)
        {
            GameObject basementSource = AssetDatabase.LoadAssetAtPath<GameObject>(BasementFbxPath);
            if (basementSource != null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(basementSource);
                if (instance != null)
                {
                    instance.name = "Basement_3D";
                    EnsureMeshColliders(instance);
                    PrefabUtility.SaveAsPrefabAsset(instance, ResourcesBasementPrefabPath);
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            else
            {
                Debug.LogWarning($"[Deadweight] Basement3D FBX not found at {BasementFbxPath}");
            }
        }
    }

    private static void EnsureMeshColliders(GameObject root)
    {
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
        }
    }

    private static Dictionary<string, Texture2D> LoadBasementTextures()
    {
        var map = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        if (!AssetDatabase.IsValidFolder(BasementTexturesFolder)) return map;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { BasementTexturesFolder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) continue;

            string key = Path.GetFileNameWithoutExtension(path);
            map[key] = tex;
        }
        return map;
    }

    private static void ApplyTexturesToMaterial(Material target, Material source, Dictionary<string, Texture2D> textures)
    {
        string rawMatName = (source != null ? source.name : target.name).Trim();
        string matName = rawMatName.ToLowerInvariant();
        string mainTexHint = (source != null && source.mainTexture != null)
            ? source.mainTexture.name.ToLowerInvariant()
            : string.Empty;
        string key = matName + " " + mainTexHint;

        Texture2D albedo = null;
        Texture2D normal = null;
        bool isGlass = false;
        float smoothness = 0.22f;
        float metallic = 0.0f;
        float bumpScale = 1.0f;
        Vector2 tiling = Vector2.one;
        Color tint = Color.white;
        bool hasExplicitTint = false;

        // Exact handling for Basement.fbx's authored material names (including typos like "Concreat",
        // "Card bord", "Metal_Rusy_01", "Miirror", "Material.001", "Material", "Fuse_Box", "No Name").
        if (matName == "concreat" || key.Contains("concrete_floor") || key.Contains("floor"))
        {
            // Main basement floor slab (Plane) & floor hose
            albedo = FindTex(textures, "concrete_floor_painted_diff");
            normal = FindTex(textures, "concrete_floor_painted_nor");
            tiling = new Vector2(4.0f, 4.0f);
            tint = new Color(0.84f, 0.85f, 0.83f, 1f);
            hasExplicitTint = true;
            smoothness = 0.28f;
            bumpScale = 1.1f;
        }
        else if (matName.Contains("concreat_wet") || key.Contains("wet") || key.Contains("rebar"))
        {
            // Damp basement ceiling & stairwell shaft lining (Plane.015 / 018 / 023-026)
            albedo = FindTex(textures, "rebar_reinforced_concrete_diff") ?? FindTex(textures, "dirty_concrete_diff");
            normal = FindTex(textures, "rebar_reinforced_concrete_nor") ?? FindTex(textures, "dirty_concrete_nor");
            tiling = new Vector2(2.2f, 2.2f);
            tint = new Color(0.76f, 0.77f, 0.79f, 1f);
            hasExplicitTint = true;
            smoothness = 0.38f;
            bumpScale = 1.15f;
        }
        else if (matName.Contains("concreat") || matName == "material.001"
            || key.Contains("dirty_concrete") || key.Contains("concrete")
            || key.Contains("wall") || key.Contains("ceiling"))
        {
            // All basement concrete walls (Plane.001..017 incl. Plane.005=Material.001) & concrete stairs (Cube.002, Cube.050)
            albedo = FindTex(textures, "dirty_concrete_diff");
            normal = FindTex(textures, "dirty_concrete_nor");
            tiling = new Vector2(1.5f, 1.5f);
            tint = new Color(0.86f, 0.85f, 0.83f, 1f);
            hasExplicitTint = true;
            smoothness = 0.18f;
            bumpScale = 1.1f;
        }
        else if (key.Contains("plywood") || key.Contains("wood") || key.Contains("shelf") || key.Contains("plank"))
        {
            albedo = FindTex(textures, "plywood_diff");
            normal = FindTex(textures, "plywood_nor");
            tint = new Color(0.88f, 0.84f, 0.78f, 1f);
            hasExplicitTint = true;
            smoothness = 0.22f;
        }
        else if (matName == "black metal")
        {
            // Wall switches / dark industrial fixtures
            albedo = FindTex(textures, "rusty_metal_02_diff");
            normal = FindTex(textures, "rusty_metal_02_nor");
            tint = new Color(0.22f, 0.23f, 0.25f, 1f);
            hasExplicitTint = true;
            metallic = 0.72f;
            smoothness = 0.40f;
        }
        else if (matName == "iron")
        {
            // Door latches, handles & heavy hardware
            albedo = FindTex(textures, "rusty_metal_03_diff");
            normal = FindTex(textures, "rusty_metal_03_nor");
            tint = new Color(0.42f, 0.43f, 0.46f, 1f);
            hasExplicitTint = true;
            metallic = 0.78f;
            smoothness = 0.44f;
        }
        else if (matName.Contains("rusty_01.a") || key.Contains("rusty_metal_03") || key.Contains("metal_03"))
        {
            // Grilles, exhaust fans, metal racks, door panels
            albedo = FindTex(textures, "rusty_metal_03_diff");
            normal = FindTex(textures, "rusty_metal_03_nor");
            tint = new Color(0.84f, 0.80f, 0.76f, 1f);
            hasExplicitTint = true;
            metallic = 0.60f;
            smoothness = 0.34f;
        }
        else if (matName == "material" || key.Contains("rusy") || key.Contains("rusty")
            || key.Contains("metal") || key.Contains("pipe") || key.Contains("steel"))
        {
            // Overhead ventilation ducts, ceiling pipes, conduits (Material), metal frames
            albedo = FindTex(textures, "rusty_metal_02_diff");
            normal = FindTex(textures, "rusty_metal_02_nor");
            tint = new Color(0.82f, 0.80f, 0.78f, 1f);
            hasExplicitTint = true;
            metallic = 0.58f;
            smoothness = 0.32f;
        }
        else if (key.Contains("fuse") || key.Contains("electric"))
        {
            // Fuse box panel & old fuse cylinders
            albedo = FindTex(textures, "Electric_Box_Old_Base");
            normal = FindTex(textures, "Electric_Box_Old_normal");
            tint = new Color(0.92f, 0.92f, 0.90f, 1f);
            hasExplicitTint = true;
            metallic = 0.42f;
            smoothness = 0.34f;
        }
        else if (key.Contains("cardboard") || key.Contains("card bord"))
        {
            // Flattened dirty cardboard sheets
            albedo = FindTex(textures, "Box_Base");
            normal = FindTex(textures, "Cardboard_Box_Dirty_Normal") ?? FindTex(textures, "Box_Normal");
            tint = new Color(0.82f, 0.76f, 0.68f, 1f);
            hasExplicitTint = true;
            smoothness = 0.10f;
        }
        else if (key.Contains("box") || key.Contains("crate"))
        {
            // Storage cardboard crates
            albedo = FindTex(textures, "Box_Base");
            normal = FindTex(textures, "Box_Normal");
            tint = new Color(0.88f, 0.83f, 0.76f, 1f);
            hasExplicitTint = true;
            smoothness = 0.14f;
        }
        else if (key.Contains("miirror") || key.Contains("mirror"))
        {
            // Dusty reflective basement wall mirror (opaque high-metallic reflective glass)
            normal = FindTex(textures, "Glass_Dirty_01_Normal");
            tint = new Color(0.72f, 0.78f, 0.80f, 1f);
            hasExplicitTint = true;
            metallic = 0.88f;
            smoothness = 0.84f;
            bumpScale = 0.35f;
        }
        else if (key.Contains("glass") || key.Contains("bulb") || key.Contains("window"))
        {
            normal = FindTex(textures, "Glass_Dirty_01_Normal");
            isGlass = true;
            smoothness = 0.85f;
        }
        else if (key.Contains("plastic") || matName == "no name")
        {
            // Industrial circuit breakers & electrical switches
            normal = FindTex(textures, "Plastic_Industrial_01_Normal");
            tint = new Color(0.24f, 0.25f, 0.28f, 1f);
            hasExplicitTint = true;
            smoothness = 0.42f;
            bumpScale = 0.7f;
        }
        else
        {
            // Safety fallback so NO material in Basement.fbx is ever left untextured default gray
            albedo = FindTex(textures, "dirty_concrete_diff");
            normal = FindTex(textures, "dirty_concrete_nor");
            tint = new Color(0.80f, 0.80f, 0.80f, 1f);
            hasExplicitTint = true;
            smoothness = 0.20f;
        }

        Color baseColor = hasExplicitTint
            ? tint
            : (albedo != null ? Color.white : (source != null && source.HasProperty("_Color") ? source.color : Color.white));
        if (isGlass)
        {
            baseColor = new Color(0.75f, 0.85f, 0.88f, 0.32f);
        }

        if (target.HasProperty("_Color")) target.SetColor("_Color", baseColor);
        if (target.HasProperty("_BaseColor")) target.SetColor("_BaseColor", baseColor);

        if (albedo != null)
        {
            target.mainTexture = albedo;
            target.mainTextureScale = tiling;
            if (target.HasProperty("_BaseMap"))
            {
                target.SetTexture("_BaseMap", albedo);
                target.SetTextureScale("_BaseMap", tiling);
            }
        }
        else
        {
            target.mainTexture = null;
            if (target.HasProperty("_BaseMap")) target.SetTexture("_BaseMap", null);
        }

        if (normal != null && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", normal);
            target.SetTextureScale("_BumpMap", tiling);
            target.EnableKeyword("_NORMALMAP");
            if (target.HasProperty("_BumpScale")) target.SetFloat("_BumpScale", bumpScale);
        }

        if (target.HasProperty("_Metallic")) target.SetFloat("_Metallic", metallic);
        if (target.HasProperty("_Glossiness")) target.SetFloat("_Glossiness", smoothness);
        if (target.HasProperty("_Smoothness")) target.SetFloat("_Smoothness", smoothness);

        if (isGlass)
        {
            target.SetFloat("_Mode", 3f);
            target.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            target.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            target.SetInt("_ZWrite", 0);
            target.DisableKeyword("_ALPHATEST_ON");
            target.EnableKeyword("_ALPHABLEND_ON");
            target.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            target.renderQueue = 3000;
        }
        else
        {
            // Ensure opaque render mode (in case an old material was previously flagged transparent)
            if (target.HasProperty("_Mode")) target.SetFloat("_Mode", 0f);
            if (target.HasProperty("_SrcBlend")) target.SetInt("_SrcBlend", (int)BlendMode.One);
            if (target.HasProperty("_DstBlend")) target.SetInt("_DstBlend", (int)BlendMode.Zero);
            if (target.HasProperty("_ZWrite")) target.SetInt("_ZWrite", 1);
            target.DisableKeyword("_ALPHATEST_ON");
            target.DisableKeyword("_ALPHABLEND_ON");
            target.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            target.renderQueue = -1;
        }
    }

    private static Texture2D FindTex(Dictionary<string, Texture2D> textures, string partialName)
    {
        foreach (var kv in textures)
        {
            if (kv.Key.IndexOf(partialName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return kv.Value;
            }
        }
        return null;
    }

    private static Shader GetDefaultLitShader()
    {
        if (GraphicsSettings.currentRenderPipeline != null)
        {
            Shader urp = Shader.Find("Universal Render Pipeline/Lit");
            if (urp != null) return urp;
        }
        return Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = parent + "/" + folderName;
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Basement_Mat";
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        return name.Trim();
    }
}
#endif
