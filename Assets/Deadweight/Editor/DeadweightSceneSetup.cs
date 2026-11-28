#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DeadweightSceneSetup
{
    [MenuItem("Tools/Deadweight/1. Create & Wire ItemData Assets")]
    public static void CreateAndWireItemData()
    {
        const string folder = "Assets/interaction";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.CreateFolder("Assets", "interaction");
        }

        string rodPath = $"{folder}/FishingRod_Data.asset";
        ItemData rodData = AssetDatabase.LoadAssetAtPath<ItemData>(rodPath);
        if (rodData == null)
        {
            rodData = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(rodData, rodPath);
        }
        rodData.itemName = "Fishing Rod";
        rodData.itemType = ItemType.FishingRod;
        EditorUtility.SetDirty(rodData);

        string riflePath = $"{folder}/Rifle_Data.asset";
        ItemData rifleData = AssetDatabase.LoadAssetAtPath<ItemData>(riflePath);
        if (rifleData == null)
        {
            rifleData = ScriptableObject.CreateInstance<ItemData>();
            AssetDatabase.CreateAsset(rifleData, riflePath);
        }
        rifleData.itemName = "Rifle";
        rifleData.itemType = ItemType.Rifle;

        if (rifleData.equippedPrefab == null)
        {
            GameObject weapon02 = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/LowPolyWeapons_LITE/Prefabs/Weapon_02.prefab");
            if (weapon02 != null)
            {
                rifleData.equippedPrefab = weapon02;
                rifleData.worldPrefab = weapon02;
            }
        }
        EditorUtility.SetDirty(rifleData);
        AssetDatabase.SaveAssets();

        HotbarManager hotbar = Object.FindAnyObjectByType<HotbarManager>();
        if (hotbar != null)
        {
            Undo.RecordObject(hotbar, "Wire Deadweight Starting Loadout");
            hotbar.startingItems = new ItemData[] { rodData, rifleData, null, null };
            EditorUtility.SetDirty(hotbar);
        }

        Debug.Log("[Deadweight] Created/updated FishingRod_Data and Rifle_Data and wired HotbarManager.");
    }

    [MenuItem("Tools/Deadweight/2. Setup Milestone Systems in Current Scene")]
    public static void SetupMilestonesInScene()
    {
        CleanMissingScriptsInScene(logIfZero: false);
        CreateAndWireItemData();
        DeadweightUIBuilder.EnsureEventSystemReady();
        DeadweightUIBuilder.EnsureGameplaySystemsAndUI();

        GameFlowManager flowMgr = Object.FindAnyObjectByType<GameFlowManager>();

        // Dock Fishing Zone placeholder
        if (Object.FindAnyObjectByType<FishingZone>() == null)
        {
            GameObject dock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dock.name = "Dock_FishingZone_Placeholder";
            dock.transform.position = new Vector3(0f, 0.25f, 8f);
            dock.transform.localScale = new Vector3(4f, 0.5f, 6f);

            GameObject triggerZone = new GameObject("FishingTrigger");
            triggerZone.transform.SetParent(dock.transform, false);
            triggerZone.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            BoxCollider bc = triggerZone.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(1.2f, 2f, 1.2f);
            triggerZone.AddComponent<FishingZone>();
            Undo.RegisterCreatedObjectUndo(dock, "Create Dock Fishing Zone");
        }

        // Grave Epilogue placeholder
        GameObject graveRoot = GameObject.Find("Grave_Epilogue_Placeholder");
        Transform graveCamPoint = null;
        if (graveRoot == null)
        {
            graveRoot = CreateGraveEpiloguePlaceholder(out graveCamPoint);
        }
        else
        {
            Transform foundCam = graveRoot.transform.Find("GraveCameraView");
            if (foundCam != null) graveCamPoint = foundCam;
        }
        if (flowMgr != null && flowMgr.graveEpilogueRoot == null) flowMgr.graveEpilogueRoot = graveRoot;

        // Rebuild multi-room Cabin House (with doors, windows, stairs & walkable basement)
        GameObject house = CabinHouseBuilder.BuildOrRebuildHouse(new Vector3(-14f, 0f, -4f), removeLegacyRootWalls: true);
        Undo.RegisterCreatedObjectUndo(house, "Build Cabin House");

        // Basement Door (wired inside Cabin_House if created, otherwise fallback)
        BasementDoor existingDoor = Object.FindAnyObjectByType<BasementDoor>();
        if (existingDoor == null)
        {
            GameObject doorFrame = new GameObject("Cabin_BasementDoor_Placeholder");
            doorFrame.transform.position = new Vector3(-8f, 0f, -6f);

            GameObject doorMesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            doorMesh.name = "DoorLeaf";
            doorMesh.transform.SetParent(doorFrame.transform, false);
            doorMesh.transform.localScale = new Vector3(1.4f, 2.4f, 0.15f);
            doorMesh.transform.localPosition = new Vector3(0f, 1.2f, 0f);

            GameObject keepsakes = CreateKeepsakesPlaceholder(doorFrame.transform);

            BoxCollider trigger = doorFrame.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.2f, 0f);
            trigger.size = new Vector3(2.8f, 2.4f, 2.8f);

            BasementDoor door = doorFrame.AddComponent<BasementDoor>();
            door.doorPivot = doorMesh.transform;
            door.keepsakeDisplayRoot = keepsakes;
            door.graveCameraViewPoint = graveCamPoint;
            Undo.RegisterCreatedObjectUndo(doorFrame, "Create Basement Door");
        }
        else if (existingDoor.graveCameraViewPoint == null && graveCamPoint != null)
        {
            existingDoor.graveCameraViewPoint = graveCamPoint;
            EditorUtility.SetDirty(existingDoor);
        }

        // Cabin Sleep Bed placeholder
        if (Object.FindAnyObjectByType<SleepBedZone>() == null)
        {
            GameObject bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bed.name = "Cabin_SleepBed_Placeholder";
            bed.transform.position = new Vector3(-5f, 0.35f, -6f);
            bed.transform.localScale = new Vector3(1.6f, 0.7f, 2.4f);

            GameObject bedTrigger = new GameObject("SleepTrigger");
            bedTrigger.transform.SetParent(bed.transform, false);
            BoxCollider bedCol = bedTrigger.AddComponent<BoxCollider>();
            bedCol.isTrigger = true;
            bedCol.size = new Vector3(1.8f, 2.5f, 1.8f);
            bedTrigger.AddComponent<SleepBedZone>();
            Undo.RegisterCreatedObjectUndo(bed, "Create Cabin Sleep Bed");
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Scene milestones + clickable Menu & Lobby setup complete!");
    }

    [MenuItem("Tools/Deadweight/3. Create or Rebuild Menu & Lobby UI")]
    public static void CreateOrRebuildMenuAndLobbyUI()
    {
        DeadweightUIBuilder.EnsureEventSystemReady();

        GameObject managersRoot = GameObject.Find("Deadweight_Managers");
        if (managersRoot == null)
        {
            managersRoot = new GameObject("Deadweight_Managers");
            Undo.RegisterCreatedObjectUndo(managersRoot, "Create Deadweight Managers");
        }

        DeadweightMenuLobby menuMgr = managersRoot.GetComponent<DeadweightMenuLobby>();
        if (menuMgr == null) menuMgr = Undo.AddComponent<DeadweightMenuLobby>(managersRoot);

        DeadweightUIBuilder.BuildMenuAndLobbyCanvas(menuMgr);
        EditorUtility.SetDirty(menuMgr);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Clickable Menu & Lobby UI rebuilt.");
    }

    [MenuItem("Tools/Deadweight/4. Clean Missing Scripts in Scene")]
    public static void CleanMissingScriptsMenu()
    {
        CleanMissingScriptsInScene(logIfZero: true);
    }

    [MenuItem("Tools/Deadweight/5. Rebuild Cabin House (Rooms, Windows & Basement)")]
    public static void RebuildCabinHouseMenu()
    {
        GameObject house = CabinHouseBuilder.BuildOrRebuildHouse(new Vector3(-14f, 0f, -4f), removeLegacyRootWalls: true);
        Undo.RegisterCreatedObjectUndo(house, "Rebuild Cabin House");
        Selection.activeGameObject = house;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Rebuilt Cabin_House with rooms, framed doors, glass windows, stairs, and walkable basement.");
    }

    private static void CleanMissingScriptsInScene(bool logIfZero)
    {
        int removedCount = 0;
        GameObject[] allObjects = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include);
        foreach (GameObject go in allObjects)
        {
            int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (count > 0)
            {
                Undo.RegisterCompleteObjectUndo(go, "Remove Missing Scripts");
                removedCount += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                EditorUtility.SetDirty(go);
            }
        }

        if (removedCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Deadweight] Removed {removedCount} missing script component(s) from the scene.");
        }
        else if (logIfZero)
        {
            Debug.Log("[Deadweight] No missing script components found in the scene.");
        }
    }

    private static GameObject CreateKeepsakesPlaceholder(Transform parent)
    {
        GameObject root = new GameObject("FamilyKeepsakes_Placeholder");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(0f, 0.4f, -1.2f);

        GameObject chest = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chest.name = "MemoryBox";
        chest.transform.SetParent(root.transform, false);
        chest.transform.localScale = new Vector3(0.7f, 0.45f, 0.5f);
        Renderer r = chest.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial.color = new Color(0.42f, 0.26f, 0.14f);

        GameObject photo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        photo.name = "FamilyPhotoFrame";
        photo.transform.SetParent(root.transform, false);
        photo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        photo.transform.localScale = new Vector3(0.28f, 0.32f, 0.04f);
        return root;
    }

    private static GameObject CreateGraveEpiloguePlaceholder(out Transform camView)
    {
        GameObject root = new GameObject("Grave_Epilogue_Placeholder");
        root.transform.position = new Vector3(30f, 0f, 30f);
        Undo.RegisterCreatedObjectUndo(root, "Create Grave Epilogue Placeholder");

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "GraveGround";
        ground.transform.SetParent(root.transform, false);
        ground.transform.localScale = new Vector3(2f, 1f, 2f);

        GameObject headstone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        headstone.name = "FamilyHeadstone";
        headstone.transform.SetParent(root.transform, false);
        headstone.transform.localPosition = new Vector3(0f, 0.9f, 2f);
        headstone.transform.localScale = new Vector3(1.4f, 1.8f, 0.3f);

        for (int i = -1; i <= 1; i++)
        {
            GameObject flower = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flower.name = $"Flower_{i + 1}";
            flower.transform.SetParent(root.transform, false);
            flower.transform.localPosition = new Vector3(i * 0.22f, 0.2f, 1.55f);
            flower.transform.localScale = Vector3.one * 0.18f;
            Renderer fr = flower.GetComponent<Renderer>();
            if (fr != null) fr.sharedMaterial.color = i == 0 ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.85f, 0.25f, 0.35f);
        }

        GameObject camObj = new GameObject("GraveCameraView");
        camObj.transform.SetParent(root.transform, false);
        camObj.transform.localPosition = new Vector3(0f, 1.45f, -1.6f);
        camObj.transform.LookAt(headstone.transform.position + Vector3.down * 0.2f);
        camView = camObj.transform;
        return root;
    }
}
#endif
