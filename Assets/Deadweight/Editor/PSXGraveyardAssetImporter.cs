#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Configures PSXHorrorVol1Starter textures & materials in Assets/Deadweight/Models/PSXHorrorGraveyard/
/// and exports runtime-loadable prefabs to Assets/Resources/Deadweight/Graveyard/ with persistent
/// Standard/Lit materials mapped to each FBX model.
/// </summary>
[InitializeOnLoad]
public static class PSXGraveyardAssetImporter
{
    public const string AssetRoot = "Assets/Deadweight/Models/PSXHorrorGraveyard";
    public const string FbxRoot = AssetRoot + "/fbx";
    public const string TexturesRoot = AssetRoot + "/textures";
    public const string MaterialsRoot = AssetRoot + "/Materials";
    public const string ResourcesRoot = "Assets/Resources/Deadweight/Graveyard";

    public static readonly (string resourceName, string fbxRelativePath, string defaultTex, string secondaryTex, bool emissive)[] Manifest =
    {
        ("gravestone_cross",   "cemetery/gravestone_cross.fbx",   "stone_granite",   "engraving_granite", false),
        ("gravestone_rounded", "cemetery/gravestone_rounded.fbx", "stone_marble",    "engraving_marble",  false),
        ("cross_wood_crooked", "cemetery/cross_wood_crooked.fbx", "wood_weathered",  "rope",              false),
        ("grave_mound",        "cemetery/grave_mound.fbx",        "dirt",            "grass_dead",        false),
        ("coffin_closed",      "cemetery/coffin_closed.fbx",      "wood_dark",       "iron_dark",         false),
        ("fence_iron",         "cemetery/fence_iron.fbx",         "iron_dark",       "metal_rust",        false),
        ("fence_iron_b",       "cemetery/fence_iron_b.fbx",       "iron_dark",       "metal_rust",        false),
        ("fence_iron_post",    "cemetery/fence_iron_post.fbx",    "iron_dark",       "stone_granite",     false),
        ("lantern_grave",      "cemetery/lantern_grave.fbx",      "iron_dark",       "glow_warm",         true),
        ("dead_tree_twisted",  "nature/dead_tree_twisted.fbx",    "bark_dead",       "bark_dead_wear",    false),
        ("dead_stump",         "nature/dead_stump.fbx",           "bark_dead",       "wood_weathered",    false),
        ("grass_tuft_dry",     "nature/grass_tuft_dry.fbx",       "grass_tuft",      "grass_dead",        false),
        ("candles_cluster",    "props/candles_cluster.fbx",       "wax",             "flame",             true),
        ("pumpkin_carved",     "props/pumpkin_carved.fbx",        "pumpkin_carved",  "glow_warm",         true),
        ("shovel",             "tools/shovel.fbx",                "wood_weathered",  "metal_rust",        false),
        ("skull_human",        "bones/skull_human.fbx",           "bone",            "bone_dark",         false),
    };

    static PSXGraveyardAssetImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!AssetDatabase.IsValidFolder(FbxRoot)) return;

            if (!File.Exists($"{ResourcesRoot}/gravestone_cross.prefab") ||
                !File.Exists($"{ResourcesRoot}/fence_iron.prefab"))
            {
                EnsureAssetsPrepared(forceRebuild: false);
            }
        };
    }

    [MenuItem("Tools/Deadweight/13. Prepare PSX Horror Graveyard Assets")]
    public static void PrepareAssetsMenu()
    {
        EnsureAssetsPrepared(forceRebuild: true);
    }

    public static void EnsureAssetsPrepared(bool forceRebuild = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!AssetDatabase.IsValidFolder(FbxRoot))
        {
            Debug.LogWarning($"[PSXGraveyardAssetImporter] Folder not found: {FbxRoot}");
            return;
        }

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Graveyard");
        EnsureFolder(AssetRoot, "Materials");

        ConfigurePsxTextures();
        ConfigurePsxFbxAxisConversion();

        // Ensure ground dirt/dead-grass materials are also built in Resources for runtime ground plot
        Material dirtMat = GetOrCreateMaterial("dirt", false);
        Material grassDeadMat = GetOrCreateMaterial("grass_dead", false);
        Material ironDarkMat = GetOrCreateMaterial("iron_dark", false);
        ExportMaterialToResources(dirtMat, "Graveyard_Dirt_Mat");
        ExportMaterialToResources(grassDeadMat, "Graveyard_GrassDead_Mat");
        ExportMaterialToResources(ironDarkMat, "Graveyard_IronDark_Mat");

        int exported = 0;
        foreach (var entry in Manifest)
        {
            string fbxPath = $"{FbxRoot}/{entry.fbxRelativePath}";
            string targetPath = $"{ResourcesRoot}/{entry.resourceName}.prefab";

            if (!forceRebuild && File.Exists(targetPath)) continue;

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxAsset == null)
            {
                Debug.LogWarning($"[PSXGraveyardAssetImporter] Missing FBX: {fbxPath}");
                continue;
            }

            // Wrap the FBX inside a clean identity-rotation wrapper so the FBX's own upright
            // orientation is NEVER overwritten when PSXGraveyardBuilder rotates the root!
            GameObject wrapper = new GameObject(entry.resourceName);
            GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            if (temp == null)
            {
                Object.DestroyImmediate(wrapper);
                continue;
            }

            try
            {
                temp.transform.SetParent(wrapper.transform, true);
                AssignMappedMaterials(wrapper, entry.defaultTex, entry.secondaryTex, entry.emissive);
                PrefabUtility.SaveAsPrefabAsset(wrapper, targetPath);
                exported++;
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        if (exported > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[PSXGraveyardAssetImporter] Exported {exported} PSX Horror Graveyard prefab(s) to {ResourcesRoot}.");
        }
    }

    private static void ConfigurePsxTextures()
    {
        if (!AssetDatabase.IsValidFolder(TexturesRoot)) return;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool changed = false;
            if (importer.filterMode != FilterMode.Point)
            {
                importer.filterMode = FilterMode.Point;
                changed = true;
            }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
        }
    }

    private static void ConfigurePsxFbxAxisConversion()
    {
        if (!AssetDatabase.IsValidFolder(FbxRoot)) return;

        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { FbxRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) continue;

            if (!importer.bakeAxisConversion)
            {
                importer.bakeAxisConversion = true;
                importer.SaveAndReimport();
            }
        }
    }

    private static void AssignMappedMaterials(GameObject root, string defaultTex, string secondaryTex, bool allowEmissive)
    {
        Material defaultMat = GetOrCreateMaterial(defaultTex, false);
        Material secondaryMat = GetOrCreateMaterial(secondaryTex, allowEmissive);

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            Material[] mapped = new Material[mats.Length];

            for (int i = 0; i < mats.Length; i++)
            {
                string origName = mats[i] != null ? mats[i].name.ToLowerInvariant() : r.name.ToLowerInvariant();
                Material matched = MatchMaterialByName(origName);
                if (matched != null)
                {
                    mapped[i] = matched;
                }
                else
                {
                    mapped[i] = (i == 0 || secondaryMat == null) ? defaultMat : secondaryMat;
                }
            }

            r.sharedMaterials = mapped;
        }
    }

    private static Material MatchMaterialByName(string lowerName)
    {
        if (string.IsNullOrEmpty(lowerName)) return null;

        if (lowerName.Contains("flame")) return GetOrCreateMaterial("flame", true);
        if (lowerName.Contains("glow")) return GetOrCreateMaterial("glow_warm", true);
        if (lowerName.Contains("wax") || lowerName.Contains("candle")) return GetOrCreateMaterial("wax", false);
        if (lowerName.Contains("marble")) return GetOrCreateMaterial("stone_marble", false);
        if (lowerName.Contains("granite") || lowerName.Contains("stone")) return GetOrCreateMaterial("stone_granite", false);
        if (lowerName.Contains("engrav")) return GetOrCreateMaterial("engraving_granite", false);
        if (lowerName.Contains("iron")) return GetOrCreateMaterial("iron_dark", false);
        if (lowerName.Contains("rust") || lowerName.Contains("metal")) return GetOrCreateMaterial("metal_rust", false);
        if (lowerName.Contains("brass")) return GetOrCreateMaterial("brass_tarnished", false);
        if (lowerName.Contains("bark")) return GetOrCreateMaterial("bark_dead", false);
        if (lowerName.Contains("wood_dark") || lowerName.Contains("coffin")) return GetOrCreateMaterial("wood_dark", false);
        if (lowerName.Contains("wood")) return GetOrCreateMaterial("wood_weathered", false);
        if (lowerName.Contains("rope")) return GetOrCreateMaterial("rope", false);
        if (lowerName.Contains("dirt") || lowerName.Contains("mound") || lowerName.Contains("soil")) return GetOrCreateMaterial("dirt", false);
        if (lowerName.Contains("tuft")) return GetOrCreateMaterial("grass_tuft", false);
        if (lowerName.Contains("grass")) return GetOrCreateMaterial("grass_dead", false);
        if (lowerName.Contains("bone") || lowerName.Contains("skull")) return GetOrCreateMaterial("bone", false);
        if (lowerName.Contains("pumpkin")) return GetOrCreateMaterial("pumpkin_carved", false);
        if (lowerName.Contains("void") || lowerName.Contains("dark")) return GetOrCreateMaterial("dark_void", false);

        return null;
    }

    public static Material GetOrCreateMaterial(string textureBaseName, bool emissive)
    {
        if (string.IsNullOrEmpty(textureBaseName)) return null;

        EnsureFolder(AssetRoot, "Materials");

        Shader shader = GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");

        string matName = emissive ? $"PSX_{textureBaseName}_Emissive" : $"PSX_{textureBaseName}";
        string matPath = $"{MaterialsRoot}/{matName}.mat";

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = matName };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesRoot}/{textureBaseName}.png");
        if (tex != null)
        {
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        }

        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.12f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", textureBaseName.Contains("iron") || textureBaseName.Contains("metal") || textureBaseName.Contains("brass") ? 0.35f : 0f);

        if (emissive)
        {
            mat.EnableKeyword("_EMISSION");
            Color glow = new Color(1.0f, 0.72f, 0.30f) * 1.8f;
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", glow);
            if (tex != null && mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", tex);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ExportMaterialToResources(Material sourceMat, string resourceName)
    {
        if (sourceMat == null) return;
        string targetPath = $"{ResourcesRoot}/{resourceName}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
        if (existing == null)
        {
            Material copy = new Material(sourceMat) { name = resourceName };
            AssetDatabase.CreateAsset(copy, targetPath);
        }
        else
        {
            existing.CopyPropertiesFromMaterial(sourceMat);
            EditorUtility.SetDirty(existing);
        }
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = $"{parent}/{folderName}";
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
#endif
