#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DeadweightSceneSetup
{
    private const string FishingAnimatorLayerName = "UpperBody";
    private const string LegacyFishingAnimatorLayerName = "Fishing Upper Body";
    private const string FishingAvatarMaskPath = "Assets/Deadweight/Animations/Fishing_UpperBody.mask";

    [MenuItem("Tools/Deadweight/1. Create & Wire ItemData Assets")]
    public static void CreateAndWireItemData()
    {
        BlackwaterUITheme.BuildOrRefreshEditorAsset();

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
        if (rodData.icon == null) rodData.icon = BlackwaterUITheme.IconNote;
        if (rodData.equippedPrefab == null)
        {
            GameObject rodPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Prefabs/Fishing_Rod.prefab")
                                ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Models/Fishing_Rod.fbx");
            if (rodPrefab != null)
            {
                rodData.equippedPrefab = rodPrefab;
                rodData.worldPrefab = rodPrefab;
            }
        }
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
        if (rifleData.icon == null) rifleData.icon = BlackwaterUITheme.IconPistol;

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
            hotbar.startingItems = new ItemData[] { null, rodData, rifleData, null };
            EditorUtility.SetDirty(hotbar);
        }

        Debug.Log("[Deadweight] Created/updated FishingRod_Data and Rifle_Data and wired HotbarManager.");
    }

    [MenuItem("Tools/Deadweight/2. Setup Milestone Systems in Current Scene")]
    public static void SetupMilestonesInScene()
    {
        CleanMissingScriptsInScene(logIfZero: false);
        CreateAndWireItemData();
        LowPolyEnvironmentAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        DeadweightPlaceholderPrefabs.CreateAllPlaceholderPrefabs();
        DeadweightUIBuilder.EnsureEventSystemReady();
        DeadweightUIBuilder.EnsureGameplaySystemsAndUI();
        foreach (BoatController boat in Object.FindObjectsByType<BoatController>(FindObjectsInactive.Include))
        {
            if (boat != null) DeadweightPlaceholderPrefabs.ApplyBoatPaletteToHierarchy(boat.gameObject);
        }
        WireFishingAnimations();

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

        // Prepare FurnishedCabin + Basement3D assets & rebuild Cabin_House
        Basement3DAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        GameObject house = CabinHouseBuilder.BuildOrRebuildHouse(new Vector3(-14f, 0f, -18f), removeLegacyRootWalls: true);
        Undo.RegisterCreatedObjectUndo(house, "Build Furnished Cabin & Basement");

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

    [MenuItem("Tools/Deadweight/5. Rebuild Cabin House (FurnishedCabin + Basement3D)")]
    public static void RebuildCabinHouseMenu()
    {
        Basement3DAssetImporter.EnsureAssetsPrepared(forceRebuild: true);
        GameObject house = CabinHouseBuilder.BuildOrRebuildHouse(new Vector3(-14f, 0f, -18f), removeLegacyRootWalls: true);
        Undo.RegisterCreatedObjectUndo(house, "Rebuild Furnished Cabin & Basement");
        Selection.activeGameObject = house;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Rebuilt Cabin_House using FurnishedCabin (PFB_Building_Full) and Basement3D (Basement.fbx).");
    }

    [MenuItem("Tools/Deadweight/12. Rebuild Low Poly Environment (Terrain & Water)")]
    public static void RebuildLowPolyEnvironmentMenu()
    {
        LowPolyEnvironmentAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        PSXGraveyardAssetImporter.EnsureAssetsPrepared(forceRebuild: true);
        BlackwaterTownAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        DeadweightPlaceholderPrefabs.CreateDistinctNpcPrefabs();
        BlackwaterNpcFactory.RepairBrokenSceneNpcs();
        GameObject env = LowPolyEnvironmentBuilder.BuildOrRebuildEnvironment(shorelineZ: 7.5f, forceRebuild: true);
        GameObject grave = PSXGraveyardBuilder.BuildOrRebuildGraveyard(forceRebuild: true);
        GameObject town = BlackwaterTownBuilder.BuildOrRebuildTown(forceRebuild: true);
        DeadweightUIBuilder.EnsureBlackwaterNpcs();
        HarborPathwayBuilder.BuildOrRefreshPathways();
        HorrorEnvironmentStyler.ApplyHorrorStylingToWorld();
        if (env != null)
        {
            Undo.RegisterCreatedObjectUndo(env, "Rebuild Low Poly Environment");
            Selection.activeGameObject = env;
        }
        if (grave != null)
        {
            Undo.RegisterCreatedObjectUndo(grave, "Rebuild PSX Horror Graveyard");
        }
        if (town != null)
        {
            Undo.RegisterCreatedObjectUndo(town, "Rebuild Blackwater Town & Lighthouse");
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Rebuilt LowPoly_Environment, Blackwater Town & Lighthouse Island, PSX Horror Graveyard, and Harbor NPCs.");
    }

    [MenuItem("Tools/Deadweight/14. Rebuild PSX Horror Graveyard")]
    public static void RebuildPSXGraveyardMenu()
    {
        PSXGraveyardAssetImporter.EnsureAssetsPrepared(forceRebuild: true);
        GameObject grave = PSXGraveyardBuilder.BuildOrRebuildGraveyard(forceRebuild: true);
        if (grave != null)
        {
            Undo.RegisterCreatedObjectUndo(grave, "Rebuild PSX Horror Graveyard");
            Selection.activeGameObject = grave;
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Rebuilt PSX Horror Graveyard on the east harbor clearing.");
    }

    [MenuItem("Tools/Deadweight/16. Rebuild Blackwater Town & Lighthouse Island")]
    public static void RebuildBlackwaterTownMenu()
    {
        LowPolyEnvironmentAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        BlackwaterTownAssetImporter.EnsureAssetsPrepared(forceRebuild: false);
        GameObject town = BlackwaterTownBuilder.BuildOrRebuildTown(forceRebuild: true);
        DeadweightUIBuilder.EnsureBlackwaterNpcs();
        HarborPathwayBuilder.BuildOrRefreshPathways(forceRebuild: true);
        if (town != null)
        {
            Undo.RegisterCreatedObjectUndo(town, "Rebuild Blackwater Town & Lighthouse Island");
            Selection.activeGameObject = town;
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Rebuilt Blackwater Town (Church + dense woods, NPC buildings, Prop Houses 1-3) & Water Lighthouse Island.");
    }

    [MenuItem("Tools/Deadweight/17. Refresh Pathways & Land Trees (Follow Live Placements)")]
    public static void RefreshPathwaysToLivePlacementsMenu()
    {
        BlackwaterTownBuilder.RepairExistingTownInPlace(refreshScatteredTrees: true);
        DeadweightUIBuilder.EnsureBlackwaterNpcs();
        HarborPathwayBuilder.BuildOrRefreshPathways(forceRebuild: true);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Refreshed Church colliders, NPC interior poses, scattered land trees, and pathways to match your current building placements.");
    }

    [MenuItem("Tools/Deadweight/6. Apply Boat Color Palette")]
    public static void ApplyBoatColorPaletteMenu()
    {
        DeadweightPlaceholderPrefabs.CreateAllPlaceholderPrefabs();

        foreach (BoatController boat in Object.FindObjectsByType<BoatController>(FindObjectsInactive.Include))
        {
            if (boat == null) continue;
            DeadweightPlaceholderPrefabs.ApplyBoatPaletteToHierarchy(boat.gameObject);
        }

        GameObject legacyBoat = GameObject.Find("Fisher_Boat") ?? GameObject.Find("Boat_Placeholder") ?? GameObject.Find("Blackwater_FishingBoat");
        if (legacyBoat != null)
        {
            DeadweightPlaceholderPrefabs.ApplyBoatPaletteToHierarchy(legacyBoat);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Deadweight] Applied Boat_ColorPalette.png to Boat_Palette_Mat, Boat_Placeholder.prefab, and scene boat(s).");
    }

    [MenuItem("Tools/Deadweight/7. Fix Deprecated Asset Warnings (Force Reserialize)")]
    public static void ForceReserializeDeprecatedAssetsMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Deadweight] Stop Play Mode before re-serializing assets.");
            return;
        }

        string[] targetFolders =
        {
            "Assets/FurnishedCabin",
            "Assets/3rdPerson+Fly",
            "Assets/LowPolyWeapons_LITE"
        };

        var validFolders = new System.Collections.Generic.List<string>();
        foreach (string folder in targetFolders)
        {
            if (AssetDatabase.IsValidFolder(folder)) validFolders.Add(folder);
        }

        if (validFolders.Count == 0)
        {
            Debug.Log("[Deadweight] No target legacy asset folders found to re-serialize.");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("", validFolders.ToArray());
        var pathsToReserialize = new System.Collections.Generic.List<string>();
        var scenePathsToResave = new System.Collections.Generic.List<string>();

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) continue;

            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".prefab" || ext == ".mat" || ext == ".controller" || ext == ".anim"
                || ext == ".asset" || ext == ".overridecontroller" || ext == ".lighting"
                || ext == ".physicmaterial" || ext == ".mask")
            {
                pathsToReserialize.Add(path);
            }
            else if (ext == ".unity")
            {
                scenePathsToResave.Add(path);
            }
        }

        if (pathsToReserialize.Count > 0)
        {
            AssetDatabase.ForceReserializeAssets(pathsToReserialize, ForceReserializeAssetsOptions.ReserializeAssetsAndMetadata);
        }

        // Also re-save any legacy .unity scene inside those folders without losing the active scene
        string activeScenePath = EditorSceneManager.GetActiveScene().path;
        if (scenePathsToResave.Count > 0 && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            foreach (string scenePath in scenePathsToResave)
            {
                if (scenePath == activeScenePath) continue;
                var opened = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                EditorSceneManager.SaveScene(opened);
                EditorSceneManager.CloseScene(opened, true);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Deadweight] Force re-serialized {pathsToReserialize.Count} asset(s) and {scenePathsToResave.Count} scene(s). Clear the Console to verify 0 deprecation warnings.");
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

    [MenuItem("Tools/Deadweight/4. Wire Fishing Animations to Player Animator")]
    public static void WireFishingAnimations()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Deadweight] Stop Play Mode before wiring fishing animations.");
            return;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        Animator animator = player != null ? player.GetComponentInChildren<Animator>() : Object.FindAnyObjectByType<Animator>();
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            Debug.LogWarning("[Deadweight] No Player Animator with a RuntimeAnimatorController found in the scene.");
            return;
        }

        var controller = animator.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
        if (controller == null)
        {
            Debug.LogWarning("[Deadweight] Player AnimatorController is not an editable AnimatorController asset.");
            return;
        }

        ConfigureFishingFbxImporter(
            "Assets/Deadweight/Animations/Fishing_Cast.fbx",
            loop: false,
            sourceAvatar: animator.avatar);
        ConfigureFishingFbxImporter(
            "Assets/Deadweight/Animations/Fishing_Idle.fbx",
            loop: true,
            sourceAvatar: animator.avatar);

        AnimationClip castClip = GetOrExtractFishingClip(
            "Assets/Deadweight/Animations/Fishing_Cast.fbx",
            "Assets/Deadweight/Animations/Fishing_Cast.anim",
            "Fishing_Cast");
        AnimationClip idleClip = GetOrExtractFishingClip(
            "Assets/Deadweight/Animations/Fishing_Idle.fbx",
            "Assets/Deadweight/Animations/Fishing_Idle.anim",
            "Fishing_Idle");
        if (castClip == null || idleClip == null)
        {
            Debug.LogWarning("[Deadweight] Could not load Fishing_Cast.fbx or Fishing_Idle.fbx from Assets/Deadweight/Animations/.");
            return;
        }

        if (!System.Array.Exists(controller.parameters, p => p.name == "IsFishing"))
            controller.AddParameter("IsFishing", AnimatorControllerParameterType.Bool);
        if (!System.Array.Exists(controller.parameters, p => p.name == "CastTrigger"))
            controller.AddParameter("CastTrigger", AnimatorControllerParameterType.Trigger);

        var rootSM = controller.layers[0].stateMachine;
        RemoveBaseLayerFishingTransitions(rootSM);

        AvatarMask fishingMask = GetOrCreateFishingAvatarMask();
        var layers = controller.layers;
        int upperBodyLayerIndex = System.Array.FindIndex(layers, layer => layer.name == FishingAnimatorLayerName);
        int legacyLayerIndex = System.Array.FindIndex(layers, layer => layer.name == LegacyFishingAnimatorLayerName);
        if (upperBodyLayerIndex < 0 && legacyLayerIndex >= 0)
        {
            layers[legacyLayerIndex].name = FishingAnimatorLayerName;
            controller.layers = layers;
            upperBodyLayerIndex = legacyLayerIndex;
        }
        else if (upperBodyLayerIndex < 0)
        {
            controller.AddLayer(FishingAnimatorLayerName);
            upperBodyLayerIndex = System.Array.FindIndex(controller.layers, layer => layer.name == FishingAnimatorLayerName);
        }
        else if (legacyLayerIndex >= 0)
        {
            controller.RemoveLayer(legacyLayerIndex);
            if (legacyLayerIndex < upperBodyLayerIndex) upperBodyLayerIndex--;
        }

        layers = controller.layers;
        var upperBodyLayer = layers[upperBodyLayerIndex];
        upperBodyLayer.avatarMask = fishingMask;
        upperBodyLayer.blendingMode = UnityEditor.Animations.AnimatorLayerBlendingMode.Override;
        upperBodyLayer.defaultWeight = 0f;
        upperBodyLayer.iKPass = false;
        layers[upperBodyLayerIndex] = upperBodyLayer;
        controller.layers = layers;

        var fishingSM = upperBodyLayer.stateMachine;
        var emptyState = GetOrCreateState(fishingSM, "Empty");
        var idleState = GetOrCreateState(fishingSM, "Fishing_Idle");
        var castState = GetOrCreateState(fishingSM, "Fishing_Cast");
        emptyState.motion = null;
        idleState.motion = idleClip;
        castState.motion = castClip;
        fishingSM.defaultState = emptyState;

        foreach (var transition in fishingSM.anyStateTransitions)
            fishingSM.RemoveAnyStateTransition(transition);
        RemoveStateTransitions(emptyState);
        RemoveStateTransitions(idleState);
        RemoveStateTransitions(castState);

        var emptyToIdle = emptyState.AddTransition(idleState);
        emptyToIdle.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "IsFishing");
        emptyToIdle.hasExitTime = false;
        emptyToIdle.duration = 0.15f;

        var idleToCast = idleState.AddTransition(castState);
        idleToCast.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "CastTrigger");
        idleToCast.hasExitTime = false;
        idleToCast.duration = 0.1f;

        var castToIdle = castState.AddTransition(idleState);
        castToIdle.hasExitTime = true;
        castToIdle.exitTime = 0.85f;
        castToIdle.duration = 0.15f;

        var idleToEmpty = idleState.AddTransition(emptyState);
        idleToEmpty.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "IsFishing");
        idleToEmpty.hasExitTime = false;
        idleToEmpty.duration = 0.15f;

        var castToEmpty = castState.AddTransition(emptyState);
        castToEmpty.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "IsFishing");
        castToEmpty.hasExitTime = false;
        castToEmpty.duration = 0.15f;

        // Preserve RifleAim ADS state & transitions on UpperBody so AimBehaviourBasic ADS animation never breaks
        AnimationClip rifleAimClip = null;
        foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath("Assets/3rdPerson+Fly/Animations/Idle/RifleAimIdle.fbx"))
        {
            if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
            {
                rifleAimClip = clip;
                break;
            }
        }
        if (rifleAimClip != null)
        {
            if (!System.Array.Exists(controller.parameters, p => p.name == "Aim"))
                controller.AddParameter("Aim", AnimatorControllerParameterType.Bool);
            var rifleAimState = GetOrCreateState(fishingSM, "RifleAim");
            rifleAimState.motion = rifleAimClip;
            RemoveStateTransitions(rifleAimState);

            var emptyToAim = emptyState.AddTransition(rifleAimState);
            emptyToAim.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "Aim");
            emptyToAim.hasExitTime = false;
            emptyToAim.duration = 0.12f;

            var aimToEmpty = rifleAimState.AddTransition(emptyState);
            aimToEmpty.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "Aim");
            aimToEmpty.hasExitTime = false;
            aimToEmpty.duration = 0.14f;
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[Deadweight] Wired Fishing_Idle, Fishing_Cast, and RifleAim to the UpperBody Animator layer.");
    }

    private static UnityEditor.Animations.AnimatorState GetOrCreateState(
        UnityEditor.Animations.AnimatorStateMachine stateMachine,
        string stateName)
    {
        var state = System.Array.Find(stateMachine.states, item => item.state.name == stateName).state;
        return state != null ? state : stateMachine.AddState(stateName);
    }

    private static AnimationClip GetOrExtractFishingClip(string fbxPath, string animPath, string clipName)
    {
        AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
        if (existing != null) return existing;

        AnimationClip source = AssetDatabase.LoadAssetAtPath<AnimationClip>(fbxPath);
        if (source == null) return null;

        AnimationClip copy = Object.Instantiate(source);
        copy.name = clipName;
        AssetDatabase.CreateAsset(copy, animPath);
        AssetDatabase.SaveAssets();
        return copy;
    }

    private static void RemoveStateTransitions(UnityEditor.Animations.AnimatorState state)
    {
        foreach (var transition in state.transitions)
            state.RemoveTransition(transition);
    }

    private static AvatarMask GetOrCreateFishingAvatarMask()
    {
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(FishingAvatarMaskPath);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, FishingAvatarMaskPath);
        }

        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static void RemoveBaseLayerFishingTransitions(UnityEditor.Animations.AnimatorStateMachine stateMachine)
    {
        foreach (var transition in stateMachine.anyStateTransitions)
        {
            if (transition.destinationState != null &&
                (transition.destinationState.name == "Fishing_Cast" || transition.destinationState.name == "Fishing_Idle"))
            {
                stateMachine.RemoveAnyStateTransition(transition);
            }
        }

        foreach (var childState in stateMachine.states)
        {
            foreach (var transition in childState.state.transitions)
            {
                if (transition.destinationState != null &&
                    (transition.destinationState.name == "Fishing_Cast" || transition.destinationState.name == "Fishing_Idle"))
                {
                    childState.state.RemoveTransition(transition);
                }
            }
        }
    }

    private static void ConfigureFishingFbxImporter(string assetPath, bool loop, Avatar sourceAvatar)
    {
        ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer == null) return;

        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            changed = true;
        }

        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            changed = true;
        }
        if (importer.sourceAvatar != null)
        {
            importer.sourceAvatar = null;
            changed = true;
        }

        var clips = importer.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            bool clipsChanged = false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].loopTime != loop ||
                    !clips[i].lockRootHeightY ||
                    !clips[i].keepOriginalPositionY)
                {
                    clips[i].loopTime = loop;
                    clips[i].lockRootHeightY = true;
                    clips[i].keepOriginalPositionY = true;
                    clipsChanged = true;
                }
            }
            if (clipsChanged)
            {
                importer.clipAnimations = clips;
                changed = true;
            }
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }
    }
}
#endif
