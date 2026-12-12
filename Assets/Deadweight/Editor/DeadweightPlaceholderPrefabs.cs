using UnityEditor;
using UnityEngine;

public static class DeadweightPlaceholderPrefabs
{
    private const string PrefabFolder = "Assets/Deadweight/Prefabs";
    private const string ResourcesNpcFolder = "Assets/Resources/NPCs";

    [MenuItem("Tools/Deadweight/3. Create Storyboard Placeholder Prefabs")]
    public static void CreateAllPlaceholderPrefabs()
    {
        EnsureFolder("Assets/Deadweight", "Prefabs");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "NPCs");

        CreateBoatPrefab();
        CreateFishingRodPrefab();
        CreateDistinctNpcPrefabs();
        CreateWifeBossPrefab();
        CreateFlowersPrefab();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Deadweight] Created distinct NPC prefabs, Boat, Rod, Boss, and Flowers prefabs in " + PrefabFolder);
    }

    public static void CreateDistinctNpcPrefabs()
    {
        EnsureFolder("Assets/Deadweight", "Prefabs");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "NPCs");

        HarborNPC.NPCRole[] roles =
        {
            HarborNPC.NPCRole.Barnaby_Shopkeeper,
            HarborNPC.NPCRole.RustyPete_Gunsmith,
            HarborNPC.NPCRole.SisterMara_Lighthouse,
            HarborNPC.NPCRole.BoyOnPier,
            HarborNPC.NPCRole.ForemanVance_QuestGiver
        };

        foreach (HarborNPC.NPCRole role in roles)
        {
            string prefabName = BlackwaterNpcFactory.GetPrefabName(role);
            GameObject npcRoot = BlackwaterNpcFactory.BuildNpcHierarchy(role);
            SaveAsPrefab(npcRoot, prefabName, alsoSaveToResourcesNpc: true);
        }
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string fullPath = parent + "/" + folderName;
        if (!AssetDatabase.IsValidFolder(fullPath))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }

    private static void SaveAsPrefab(GameObject root, string prefabName, bool alsoSaveToResourcesNpc = false)
    {
        string path = $"{PrefabFolder}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);

        if (alsoSaveToResourcesNpc)
        {
            string resPath = $"{ResourcesNpcFolder}/{prefabName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, resPath);
        }

        Object.DestroyImmediate(root);
    }

    private static GameObject CreatePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        var renderer = go.GetComponent<Renderer>();
        if (renderer != null)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = color;
            renderer.sharedMaterial = mat;
        }
        return go;
    }

    public static Material GetOrCreateBoatPaletteMaterial()
    {
        const string texPath = "Assets/Deadweight/Models/Boat_ColorPalette.png";
        const string matPath = "Assets/Deadweight/Prefabs/Boat_Palette_Mat.mat";

        TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                changed = true;
            }
            if (!importer.sRGBTexture)
            {
                importer.sRGBTexture = true;
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
        }

        Texture2D paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        if (paletteTex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", paletteTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", paletteTex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    public static void ApplyBoatPaletteToHierarchy(GameObject boatRoot)
    {
        if (boatRoot == null) return;
        Material paletteMat = GetOrCreateBoatPaletteMaterial();
        if (paletteMat == null) return;

        foreach (Renderer r in boatRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
            Material[] mats = new Material[count];
            for (int i = 0; i < count; i++) mats[i] = paletteMat;
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
        }
    }

    private static void CreateBoatPrefab()
    {
        Material paletteMat = GetOrCreateBoatPaletteMaterial();
        GameObject boatModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Models/Fisher_Boat.fbx");
        if (boatModel != null)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(boatModel);
            instance.name = "Boat_Placeholder";
            if (paletteMat != null) ApplyBoatPaletteToHierarchy(instance);
            if (instance.GetComponent<BoatController>() == null)
            {
                instance.AddComponent<BoatController>();
            }
            SaveAsPrefab(instance, "Boat_Placeholder");
            return;
        }

        GameObject root = new GameObject("Boat_Placeholder");
        CreatePart("Hull", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.35f, 0f), new Vector3(2.4f, 0.7f, 6.2f), new Color(0.84f, 0.85f, 0.87f));
        CreatePart("KeelStripe", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.14f, 0f), new Vector3(2.42f, 0.24f, 6.22f), new Color(0.68f, 0.25f, 0.18f));
        CreatePart("Deck", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.72f, 0f), new Vector3(2.1f, 0.1f, 5.6f), new Color(0.76f, 0.78f, 0.80f));
        CreatePart("Cabin", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.4f, 1.1f), new Vector3(1.6f, 1.3f, 1.8f), new Color(0.24f, 0.29f, 0.33f));
        CreatePart("Bench", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.95f, -1.2f), new Vector3(1.8f, 0.15f, 0.5f), new Color(0.32f, 0.21f, 0.12f));
        CreatePart("Lantern", PrimitiveType.Sphere, root.transform, new Vector3(0.65f, 1.8f, 0.15f), new Vector3(0.22f, 0.28f, 0.22f), new Color(1f, 0.82f, 0.35f));
        root.AddComponent<BoatController>();
        SaveAsPrefab(root, "Boat_Placeholder");
    }

    private static void CreateFishingRodPrefab()
    {
        GameObject rodModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Models/Fishing_Rod.fbx");
        if (rodModel != null)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(rodModel);
            instance.name = "Fishing_Rod";
            SaveAsPrefab(instance, "Fishing_Rod");
        }
    }

    public static void CreateWifeBossPrefab()
    {
        EnsureFolder("Assets/Deadweight", "Prefabs");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");

        GameObject root = new GameObject("Wife_Boss_Placeholder");

        GameObject wifeModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Models/Characters/TheWife.fbx");
        if (wifeModel != null)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(wifeModel, root.transform);
            if (instance == null) instance = Object.Instantiate(wifeModel, root.transform);
            instance.name = "CharacterModel";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            foreach (Collider c in instance.GetComponentsInChildren<Collider>(true))
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(c)) Object.DestroyImmediate(c);
                else c.enabled = false;
            }
            foreach (Rigidbody rb in instance.GetComponentsInChildren<Rigidbody>(true))
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(rb)) Object.DestroyImmediate(rb);
            }

            Material wifeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Deadweight/Materials/Characters/Mat_TheWife.mat");
            if (wifeMat != null)
            {
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                    Material[] mats = new Material[count];
                    for (int i = 0; i < count; i++) mats[i] = wifeMat;
                    r.sharedMaterials = mats;
                }
            }

            Animator anim = instance.GetComponent<Animator>();
            if (anim == null) anim = instance.AddComponent<Animator>();
            RuntimeAnimatorController bossCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Deadweight/Animations/WifeBoss_Idle.controller");
            if (bossCtrl == null) bossCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Deadweight/Animations/NPC_Idle.controller");
            if (bossCtrl != null) anim.runtimeAnimatorController = bossCtrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }
        else
        {
            CreatePart("Body", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1f, 0f), new Vector3(0.95f, 1.05f, 0.95f), new Color(0.15f, 0.14f, 0.18f));
            CreatePart("Veil", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.65f, -0.1f), new Vector3(0.7f, 0.9f, 0.5f), new Color(0.65f, 0.68f, 0.75f));
        }

        var col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 0.96f, 0f);
        col.radius = 0.42f;
        col.height = 1.92f;
        root.AddComponent<BossEnemy>();

        string prefabPath = $"{PrefabFolder}/Wife_Boss_Placeholder.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Deadweight/Wife_Boss.prefab");
        Object.DestroyImmediate(root);
    }

    private static void CreateFlowersPrefab()
    {
        GameObject root = new GameObject("Flowers_Placeholder");
        CreatePart("Stems", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.2f, 0f), new Vector3(0.14f, 0.2f, 0.14f), new Color(0.18f, 0.45f, 0.2f));
        CreatePart("Blossom_A", PrimitiveType.Sphere, root.transform, new Vector3(0.08f, 0.45f, 0.05f), new Vector3(0.18f, 0.18f, 0.18f), new Color(0.9f, 0.85f, 0.92f));
        CreatePart("Blossom_B", PrimitiveType.Sphere, root.transform, new Vector3(-0.08f, 0.43f, -0.04f), new Vector3(0.16f, 0.16f, 0.16f), new Color(0.85f, 0.72f, 0.85f));
        SaveAsPrefab(root, "Flowers_Placeholder");
    }
}
