#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Auto-configures the FreeBodyParts FBX models (SeveredHand, Heart, Brain, Eyeball) with URP Lit
/// materials + textures and exports ready-to-load runtime prefabs into Assets/Resources/Deadweight/BodyParts/
/// so DeepLureFishCatalog uses real animated 3D body parts when fishing at high insanity.
/// </summary>
[InitializeOnLoad]
public static class DeadweightBodyPartAssetImporter
{
    public const string ModelsRoot = "Assets/Deadweight/Models/BodyParts";
    public const string TexturesRoot = ModelsRoot + "/Textures";
    public const string MaterialsRoot = "Assets/Deadweight/Materials/BodyParts";
    public const string ResourcesPrefabsRoot = "Assets/Resources/Deadweight/BodyParts";

    private readonly struct BodyPartSpec
    {
        public readonly string Key;
        public readonly string FbxFile;
        public readonly string TextureFile;
        public readonly float Smoothness;

        public BodyPartSpec(string key, string fbxFile, string textureFile, float smoothness)
        {
            Key = key;
            FbxFile = fbxFile;
            TextureFile = textureFile;
            Smoothness = smoothness;
        }
    }

    private static readonly BodyPartSpec[] Specs =
    {
        new BodyPartSpec("SeveredHand", "SeveredHand.fbx", "severed_hand.png", 0.36f),
        new BodyPartSpec("Heart",       "Heart.fbx",       "heart.png",        0.64f),
        new BodyPartSpec("Brain",       "Brain.fbx",       "brain.png",        0.58f),
        new BodyPartSpec("Eyeball",     "Eyeball.fbx",     "eyeball.png",      0.86f),
    };

    static DeadweightBodyPartAssetImporter()
    {
        EditorApplication.delayCall += AutoBuildIfMissing;
    }

    private static void AutoBuildIfMissing()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;

        bool needsBuild = false;
        for (int i = 0; i < Specs.Length; i++)
        {
            string prefabPath = $"{ResourcesPrefabsRoot}/BodyPart_{Specs[i].Key}.prefab";
            if (!File.Exists(prefabPath))
            {
                needsBuild = true;
                break;
            }
        }

        if (!needsBuild) return;
        ImportAndBuildAllBodyParts();
    }

    [MenuItem("Tools/Deadweight/19. Import FreeBodyParts Fishing Models")]
    public static void ImportAndBuildAllBodyParts()
    {
        EnsureFolder("Assets/Deadweight", "Materials");
        EnsureFolder("Assets/Deadweight/Materials", "BodyParts");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "BodyParts");

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        int built = 0;
        for (int i = 0; i < Specs.Length; i++)
        {
            BodyPartSpec spec = Specs[i];
            string fbxPath = $"{ModelsRoot}/{spec.FbxFile}";
            string texPath = $"{TexturesRoot}/{spec.TextureFile}";
            string matPath = $"{MaterialsRoot}/Mat_BodyPart_{spec.Key}.mat";
            string prefabPath = $"{ResourcesPrefabsRoot}/BodyPart_{spec.Key}.prefab";

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxAsset == null)
            {
                Debug.LogWarning($"[Deadweight] Body part FBX not found at {fbxPath}");
                continue;
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Material mat = CreateOrUpdateMaterial(matPath, tex, spec.Smoothness);

            // Remap embedded materials on the FBX importer
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer != null && mat != null)
            {
                bool changed = false;
                if (importer.importCameras) { importer.importCameras = false; changed = true; }
                if (importer.importLights) { importer.importLights = false; changed = true; }
                if (importer.importAnimation) { importer.importAnimation = false; changed = true; }

                var existingMap = importer.GetExternalObjectMap();
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                {
                    if (sub is Material subMat)
                    {
                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                        if (!existingMap.TryGetValue(id, out Object cur) || cur != mat)
                        {
                            importer.AddRemap(id, mat);
                            changed = true;
                        }
                    }
                }
                if (changed) importer.SaveAndReimport();
            }

            // Build clean runtime prefab centered on origin
            GameObject root = new GameObject($"BodyPart_{spec.Key}");
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            if (model == null) model = Object.Instantiate(fbxAsset, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(c)) Object.DestroyImmediate(c);
                else c.enabled = false;
            }

            if (mat != null)
            {
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                    Material[] mats = new Material[count];
                    for (int m = 0; m < count; m++) mats[m] = mat;
                    r.sharedMaterials = mats;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            built++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Deadweight] Imported & built {built}/4 FreeBodyParts fishing prefabs in {ResourcesPrefabsRoot}.");
    }

    private static Material CreateOrUpdateMaterial(string matPath, Texture2D tex, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(matPath) };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.04f);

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
