#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Auto-configures the upright 3D Signpost.fbx model exported directly from sign.blend,
/// wires its 2048x2048 PBR BaseColor & NormalMap into Mat_Signpost.mat, exports
/// Assets/Resources/Deadweight/Environment/Signpost.prefab, and automatically upgrades all scene signs.
/// </summary>
[InitializeOnLoad]
public static class DeadweightSignAssetImporter
{
    public const string FbxPath = "Assets/Deadweight/Models/Environment/Signs/Signpost.fbx";
    public const string TexturesDir = "Assets/Deadweight/Models/Environment/Signs/Textures";
    public const string BaseTexPath = TexturesDir + "/sign_tex_0_Image_0.png";
    public const string NormalTexPath = TexturesDir + "/sign_tex_2_Image_2.png";
    public const string MaterialPath = "Assets/Deadweight/Materials/Environment/Mat_Signpost.mat";
    public const string LegacyParallelMeshPath = "Assets/Deadweight/Materials/Environment/Signpost_ParallelMesh.asset";
    public const string ResourcesPrefabPath = "Assets/Resources/Deadweight/Environment/Signpost.prefab";

    static DeadweightSignAssetImporter()
    {
        EditorApplication.delayCall += AutoImportIfNeeded;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += AutoImportIfNeeded;
    }

    private static void AutoImportIfNeeded()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(FbxPath)) return;

        bool fbxNewerThanPrefab = !File.Exists(ResourcesPrefabPath)
            || File.GetLastWriteTimeUtc(FbxPath) > File.GetLastWriteTimeUtc(ResourcesPrefabPath);
        bool needsPrefab = fbxNewerThanPrefab || !File.Exists(MaterialPath) || File.Exists(LegacyParallelMeshPath);
        bool needsSceneUpgrade = DoesSceneHaveLegacySigns() || DoesSceneNeedEnvironmentRockFix();

        if (!needsPrefab && !needsSceneUpgrade) return;
        ImportSignAssetAndUpgradeScene();
    }

    [MenuItem("Tools/Deadweight/20. Import 3D Signpost & Upgrade Scene Signs")]
    public static void ImportSignAssetAndUpgradeScene()
    {
        EnsureFolder("Assets/Deadweight", "Materials");
        EnsureFolder("Assets/Deadweight/Materials", "Environment");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Environment");

        // Clean up any stale legacy mesh asset if it exists
        if (File.Exists(LegacyParallelMeshPath))
        {
            AssetDatabase.DeleteAsset(LegacyParallelMeshPath);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // Configure Normal map texture importer properly
        TextureImporter normalImporter = AssetImporter.GetAtPath(NormalTexPath) as TextureImporter;
        if (normalImporter != null && normalImporter.textureType != TextureImporterType.NormalMap)
        {
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.SaveAndReimport();
        }

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseTexPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
        Material mat = CreateOrUpdateSignMaterial(baseTex, normalTex);

        // Configure Signpost.fbx importer (isReadable = true so exact plank bounds are measured cleanly)
        ModelImporter modelImporter = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (modelImporter != null)
        {
            bool changed = false;
            if (!modelImporter.isReadable) { modelImporter.isReadable = true; changed = true; }
            if (modelImporter.importCameras) { modelImporter.importCameras = false; changed = true; }
            if (modelImporter.importLights) { modelImporter.importLights = false; changed = true; }
            if (modelImporter.importAnimation) { modelImporter.importAnimation = false; changed = true; }

            if (mat != null)
            {
                var existingMap = modelImporter.GetExternalObjectMap();
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
                {
                    if (sub is Material subMat)
                    {
                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                        if (!existingMap.TryGetValue(id, out Object cur) || cur != mat)
                        {
                            modelImporter.AddRemap(id, mat);
                            changed = true;
                        }
                    }
                }
            }

            if (changed) modelImporter.SaveAndReimport();
            else AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
        }

        // Export clean runtime-loadable Signpost.prefab directly from the upright Signpost.fbx
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbx != null)
        {
            MeshFilter srcFilter = fbx.GetComponentInChildren<MeshFilter>(true);
            Mesh sourceMesh = srcFilter != null ? srcFilter.sharedMesh : null;

            GameObject root = new GameObject("Signpost");
            GameObject meshObj = new GameObject("Mesh");
            meshObj.transform.SetParent(root.transform, false);
            meshObj.transform.localPosition = Vector3.zero;
            meshObj.transform.localRotation = Quaternion.identity;
            meshObj.transform.localScale = Vector3.one;

            MeshFilter mf = meshObj.AddComponent<MeshFilter>();
            mf.sharedMesh = sourceMesh;

            MeshRenderer mr = meshObj.AddComponent<MeshRenderer>();
            if (mat != null)
            {
                int subMeshCount = sourceMesh != null ? Mathf.Max(1, sourceMesh.subMeshCount) : 1;
                Material[] mats = new Material[subMeshCount];
                for (int i = 0; i < subMeshCount; i++) mats[i] = mat;
                mr.sharedMaterials = mats;
            }

            PrefabUtility.SaveAsPrefabAsset(root, ResourcesPrefabPath);
            Object.DestroyImmediate(root);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Upgrade all pathway, town signs, shoreline rocks & quay sidewalk in the active scene cleanly
        Scene scene = SceneManager.GetActiveScene();
        if (scene.IsValid() && scene.isLoaded && Object.FindAnyObjectByType<BasicBehaviour>() != null)
        {
            if (!LowPolyEnvironmentBuilder.IsEnvironmentBuilt())
            {
                LowPolyEnvironmentBuilder.BuildOrRebuildEnvironment(shorelineZ: 7.5f, forceRebuild: false);
            }
            HorrorEnvironmentStyler.ApplyHorrorStylingToWorld();
            BlackwaterTownBuilder.GroundExistingLighthouseIslandRocks();
            HarborPathwayBuilder.BuildOrRefreshPathways(forceRebuild: true);
            UpgradeTownSignsInScene();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        Debug.Log("[Deadweight] Imported upright 3D Signpost from sign.blend and upgraded all scene signs. Press Ctrl+S to save!");
    }

    public static void UpgradeTownSignsInScene()
    {
        GameObject churchSign = GameObject.Find("Sign_Church");
        if (churchSign != null && churchSign.transform.Find(EngravedSignpostBuilder.MarkerChildName) == null)
        {
            EngravedSignpostBuilder.UpgradeExistingSignInPlace(churchSign, "ST. JUDE'S CHURCH||BLACKWATER PARISH", 1.0f, 90f);
        }

        GameObject lighthouseSign = GameObject.Find("Sign_LighthouseIsland");
        if (lighthouseSign != null && lighthouseSign.transform.Find(EngravedSignpostBuilder.MarkerChildName) == null)
        {
            EngravedSignpostBuilder.UpgradeExistingSignInPlace(lighthouseSign, "LIGHTHOUSE ISLAND||SISTER MARA", 1.0f, 215f);
        }
    }

    private static bool DoesSceneHaveLegacySigns()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return false;
        if (Object.FindAnyObjectByType<BasicBehaviour>() == null) return false;

        GameObject pathways = GameObject.Find(HarborPathwayBuilder.PathwaysRootName);
        if (pathways != null && pathways.transform.Find(HarborPathwayBuilder.VersionMarkerName) == null)
        {
            return true;
        }

        string[] signNames = { "Sign_Crossroads", "Sign_PierLighthouse", "Sign_ChurchGraveFork", "Sign_Church", "Sign_LighthouseIsland" };
        for (int i = 0; i < signNames.Length; i++)
        {
            GameObject go = GameObject.Find(signNames[i]);
            if (go != null && go.transform.Find(EngravedSignpostBuilder.MarkerChildName) == null)
            {
                return true;
            }
        }
        return false;
    }

    private static bool DoesSceneNeedEnvironmentRockFix()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return false;
        if (Object.FindAnyObjectByType<BasicBehaviour>() == null) return false;

        if (!LowPolyEnvironmentBuilder.IsEnvironmentBuilt()) return true;

        GameObject seawall = GameObject.Find(HorrorEnvironmentStyler.SeawallObjectName);
        if (seawall == null || seawall.transform.Find(HorrorEnvironmentStyler.SeawallVersionMarker) == null)
        {
            return true;
        }

        GameObject island = GameObject.Find("Blackwater_LighthouseIsland");
        if (island != null && island.transform.Find(BlackwaterTownBuilder.IslandRocksGroundedMarker) == null)
        {
            return true;
        }

        return false;
    }

    private static Material CreateOrUpdateSignMaterial(Texture2D baseTex, Texture2D normalTex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = "Mat_Signpost" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (baseTex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
        }
        if (normalTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 0.85f);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
#endif
