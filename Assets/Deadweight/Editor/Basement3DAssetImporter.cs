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

    static Basement3DAssetImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(ResourcesCabinPrefabPath) || !File.Exists(ResourcesBasementPrefabPath))
            {
                EnsureAssetsPrepared(forceRebuild: false);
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

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Deadweight/Models/Basement3D", "Materials");

        ConfigureBasementTextures();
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
            if (!isNormal) continue;

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }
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

        // Inspect embedded materials on the FBX and remap them to disk Material assets with wired textures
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

        if (remappedAny)
        {
            importer.SaveAndReimport();
            Debug.Log("[Deadweight] Configured Basement.fbx colliders and remapped Basement3D textures/materials.");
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
        string matName = (source != null ? source.name : target.name).ToLowerInvariant();
        string mainTexHint = (source != null && source.mainTexture != null)
            ? source.mainTexture.name.ToLowerInvariant()
            : string.Empty;
        string key = matName + " " + mainTexHint;

        Texture2D albedo = null;
        Texture2D normal = null;
        bool isGlass = false;
        float smoothness = 0.25f;
        float metallic = 0.0f;

        if (key.Contains("concrete_floor") || key.Contains("floor"))
        {
            albedo = FindTex(textures, "concrete_floor_painted_diff");
            normal = FindTex(textures, "concrete_floor_painted_nor");
            smoothness = 0.22f;
        }
        else if (key.Contains("rebar"))
        {
            albedo = FindTex(textures, "rebar_reinforced_concrete_diff");
            normal = FindTex(textures, "rebar_reinforced_concrete_nor");
            smoothness = 0.18f;
        }
        else if (key.Contains("dirty_concrete") || key.Contains("concrete") || key.Contains("wall") || key.Contains("ceiling"))
        {
            albedo = FindTex(textures, "dirty_concrete_diff");
            normal = FindTex(textures, "dirty_concrete_nor");
            smoothness = 0.16f;
        }
        else if (key.Contains("plywood") || key.Contains("wood") || key.Contains("shelf") || key.Contains("plank"))
        {
            albedo = FindTex(textures, "plywood_diff");
            normal = FindTex(textures, "plywood_nor");
            smoothness = 0.2f;
        }
        else if (key.Contains("rusty_metal_03") || key.Contains("metal_03"))
        {
            albedo = FindTex(textures, "rusty_metal_03_diff");
            normal = FindTex(textures, "rusty_metal_03_nor");
            metallic = 0.55f;
            smoothness = 0.32f;
        }
        else if (key.Contains("rusty") || key.Contains("metal") || key.Contains("pipe") || key.Contains("iron") || key.Contains("steel"))
        {
            albedo = FindTex(textures, "rusty_metal_02_diff");
            normal = FindTex(textures, "rusty_metal_02_nor");
            metallic = 0.55f;
            smoothness = 0.3f;
        }
        else if (key.Contains("electric"))
        {
            albedo = FindTex(textures, "Electric_Box_Old_Base");
            normal = FindTex(textures, "Electric_Box_Old_normal");
            metallic = 0.4f;
            smoothness = 0.35f;
        }
        else if (key.Contains("cardboard"))
        {
            albedo = FindTex(textures, "Box_Base");
            normal = FindTex(textures, "Cardboard_Box_Dirty_Normal") ?? FindTex(textures, "Box_Normal");
            smoothness = 0.1f;
        }
        else if (key.Contains("box") || key.Contains("crate"))
        {
            albedo = FindTex(textures, "Box_Base");
            normal = FindTex(textures, "Box_Normal");
            smoothness = 0.15f;
        }
        else if (key.Contains("glass") || key.Contains("bulb") || key.Contains("window"))
        {
            normal = FindTex(textures, "Glass_Dirty_01_Normal");
            isGlass = true;
            smoothness = 0.85f;
        }
        else if (key.Contains("plastic"))
        {
            normal = FindTex(textures, "Plastic_Industrial_01_Normal");
            smoothness = 0.45f;
        }

        // Preserve source base color if no albedo texture was matched
        Color baseColor = (source != null && source.HasProperty("_Color")) ? source.color : Color.white;
        if (albedo != null)
        {
            baseColor = Color.white;
        }
        else if (isGlass)
        {
            baseColor = new Color(0.75f, 0.85f, 0.88f, 0.32f);
        }

        if (target.HasProperty("_Color")) target.SetColor("_Color", baseColor);
        if (target.HasProperty("_BaseColor")) target.SetColor("_BaseColor", baseColor);

        if (albedo != null)
        {
            target.mainTexture = albedo;
            if (target.HasProperty("_BaseMap")) target.SetTexture("_BaseMap", albedo);
        }

        if (normal != null && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", normal);
            target.EnableKeyword("_NORMALMAP");
            if (target.HasProperty("_BumpScale")) target.SetFloat("_BumpScale", 1.0f);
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
