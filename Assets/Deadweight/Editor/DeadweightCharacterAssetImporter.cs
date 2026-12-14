#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Imports and configures the ORIG CHAR character models (Fisherman, Barnaby, Rusty Pete,
/// Foreman Vance, Boy on the Pier, Sister Mara, The Wife Boss, and Child), builds persistent
/// URP Lit materials and Humanoid idle controllers, rebuilds all NPC & Boss prefabs, and
/// replaces placeholder characters (Player + NPCs + Boss) in the active gameplay scene.
/// </summary>
[InitializeOnLoad]
public static class DeadweightCharacterAssetImporter
{
    private const string AutoRunSessionKey = "Deadweight_OrigCharAutoReplace_V6_BossShadowRobberAnimated";
    private const string TriangulatedRefreshPrefKey = "Deadweight_OrigCharTriangulatedApplied_V6";
    public const string ModelsRoot = "Assets/Deadweight/Models/Characters";
    public const string TexturesRoot = "Assets/Deadweight/Models/Characters/Textures";
    public const string MaterialsRoot = "Assets/Deadweight/Materials/Characters";
    public const string ResourcesActorsRoot = "Assets/Resources/Deadweight/Characters";
    public const string AnimationsRoot = "Assets/Deadweight/Animations";
    public const string NpcIdleControllerPath = AnimationsRoot + "/NPC_Idle.controller";
    public const string WifeBossIdleControllerPath = AnimationsRoot + "/WifeBoss_Idle.controller";
    public const string MainScenePath = "Assets/just.unity";

    private readonly struct CharacterSpec
    {
        public readonly string Key;
        public readonly float GlobalScale;
        public readonly bool IsHumanoid;

        public CharacterSpec(string key, float globalScale, bool isHumanoid)
        {
            Key = key;
            GlobalScale = globalScale;
            IsHumanoid = isHumanoid;
        }
    }

    private static readonly CharacterSpec[] Manifest =
    {
        new CharacterSpec("Fisherman",    1.00f, true),
        new CharacterSpec("Barnaby",      1.02f, true),
        new CharacterSpec("RustyPete",    1.02f, true),
        new CharacterSpec("ForemanVance", 1.02f, true),
        new CharacterSpec("BoyOnPier",    0.29f, true),
        new CharacterSpec("TheWife",      0.42f, true),
        new CharacterSpec("Child",        0.30f, true),
        new CharacterSpec("SisterMara",   0.94f, false),
        new CharacterSpec("BossMonster",  0.45f, true),
        new CharacterSpec("ShadowEnemy",  0.36f, true),
        new CharacterSpec("Robber",       0.37f, true),
    };

    static DeadweightCharacterAssetImporter()
    {
        EditorApplication.delayCall += AutoImportAndReplaceOnce;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += AutoImportAndReplaceOnce;
        }
    }

    private static void AutoImportAndReplaceOnce()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (UnityEngine.Object.FindAnyObjectByType<BasicBehaviour>() == null) return;

        bool needsImport = !File.Exists($"{MaterialsRoot}/Mat_Fisherman.mat")
                        || !File.Exists($"{MaterialsRoot}/Mat_BossMonster.mat")
                        || !File.Exists($"{MaterialsRoot}/Mat_ShadowEnemy.mat")
                        || !File.Exists($"{MaterialsRoot}/Mat_Robber.mat")
                        || !File.Exists(NpcIdleControllerPath)
                        || !File.Exists(DeadweightEnemyAnimationBuilder.EnemyControllerPath)
                        || !File.Exists(DeadweightEnemyAnimationBuilder.BossControllerPath)
                        || !File.Exists("Assets/Resources/Deadweight/Wife_Boss.prefab")
                        || !File.Exists("Assets/Resources/Deadweight/Shadow_Enemy.prefab")
                        || !File.Exists("Assets/Resources/Deadweight/Robber_Enemy.prefab")
                        || !File.Exists($"{ResourcesActorsRoot}/Actor_Fisherman.prefab")
                        || !File.Exists($"{ResourcesActorsRoot}/Actor_TheWife.prefab")
                        || !File.Exists($"{ResourcesActorsRoot}/Actor_Child.prefab")
                        || !File.Exists($"{ResourcesActorsRoot}/Actor_Robber.prefab");

        bool needsSceneUpgrade = DoesSceneStillHavePlaceholderCharacters();
        bool needsTriangulatedRefresh = !EditorPrefs.GetBool(TriangulatedRefreshPrefKey, false);

        if (!needsImport && !needsSceneUpgrade && !needsTriangulatedRefresh)
        {
            StripLegacyNpcStallsIfNeeded();
            SessionState.SetBool(AutoRunSessionKey, true);
            return;
        }

        if (SessionState.GetBool(AutoRunSessionKey, false) && !needsSceneUpgrade && !needsImport)
        {
            return;
        }

        SessionState.SetBool(AutoRunSessionKey, true);
        ImportAndReplaceAll(openMainSceneIfNeeded: false, saveScene: false);
        EditorPrefs.SetBool(TriangulatedRefreshPrefKey, true);
        Debug.Log("[Deadweight] Auto-imported triangulated ORIG CHAR models, restored Fisherman rig, and added solid NPC colliders. Press Ctrl+S to save!");
    }

    private static bool DoesSceneStillHavePlaceholderCharacters()
    {
        BasicBehaviour player = UnityEngine.Object.FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            Animator anim = player.GetComponentInChildren<Animator>(true);
            SkinnedMeshRenderer smr = player.GetComponentInChildren<SkinnedMeshRenderer>(true);
            bool hasFishermanMesh = FindChildByNameRecursive(player.transform, "Character_Male_43") != null;
            bool validAvatar = anim != null && anim.avatar != null && anim.avatar.isHuman && anim.avatar.isValid
                            && anim.avatar.name.IndexOf("Fisherman", StringComparison.OrdinalIgnoreCase) >= 0;
            bool validHips = validAvatar && anim.GetBoneTransform(HumanBodyBones.Hips) != null;
            bool validSkinned = smr != null && smr.enabled && smr.sharedMesh != null && smr.rootBone != null;

            if (!hasFishermanMesh || !validAvatar || !validHips || !validSkinned)
            {
                return true;
            }
        }

        foreach (HarborNPC npc in UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include))
        {
            if (npc == null) continue;
            if (npc.transform.Find("CharacterModel") == null || npc.transform.Find("NpcBodyCollider") == null)
            {
                return true;
            }
        }

        InsanityManager mgr = UnityEngine.Object.FindAnyObjectByType<InsanityManager>();
        if (mgr != null && mgr.bossPrefab == null)
        {
            return true;
        }

        return false;
    }

    private static void StripLegacyNpcStallsIfNeeded()
    {
        bool anyStallFound = false;
        string[] legacyStallNames =
        {
            "ShopCounter", "AwningPost_L", "AwningPost_R", "AwningRoof",
            "RustedTackleBox", "SanityPillJar",
            "GunWorkbench", "AmmoCrate", "BenchRifleProp", "BenchAmmoProp",
            "TallyBarrel", "LanternHandle", "RustedLantern", "LanternStaff", "BrassLantern"
        };

        // Check ALL 5 NPC prefab assets so prefab instances inherit the clean prop-free hierarchy
        string[] shopPrefabPaths =
        {
            BlackwaterNpcFactory.GetPrefabAssetPath(HarborNPC.NPCRole.Barnaby_Shopkeeper),
            BlackwaterNpcFactory.GetPrefabAssetPath(HarborNPC.NPCRole.RustyPete_Gunsmith),
            BlackwaterNpcFactory.GetPrefabAssetPath(HarborNPC.NPCRole.ForemanVance_QuestGiver),
            BlackwaterNpcFactory.GetPrefabAssetPath(HarborNPC.NPCRole.SisterMara_Lighthouse),
            BlackwaterNpcFactory.GetPrefabAssetPath(HarborNPC.NPCRole.BoyOnPier)
        };
        for (int p = 0; p < shopPrefabPaths.Length; p++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(shopPrefabPaths[p]);
            if (prefab == null) continue;
            for (int n = 0; n < legacyStallNames.Length; n++)
            {
                if (prefab.transform.Find(legacyStallNames[n]) != null)
                {
                    anyStallFound = true;
                    break;
                }
            }
            if (anyStallFound) break;
        }

        if (anyStallFound)
        {
            DeadweightPlaceholderPrefabs.CreateDistinctNpcPrefabs();
            AssetDatabase.SaveAssets();
        }

        // Detect duplicate NPCs, stray unpacked stalls, or Barnaby/Pete standing outside their store
        bool needsSceneNpcCleanup = false;
        int barnabyCount = 0;
        int peteCount = 0;
        BlackwaterTownBuilder.GetLiveBarnabyNpcPose(out Vector3 liveBarnabyPos, out _);
        BlackwaterTownBuilder.GetLiveRustyPeteNpcPose(out Vector3 livePetePos, out _);

        foreach (HarborNPC npc in UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include))
        {
            if (npc == null) continue;
            if (npc.role == HarborNPC.NPCRole.Barnaby_Shopkeeper)
            {
                barnabyCount++;
                if (Vector3.Distance(npc.transform.position, liveBarnabyPos) > 1.25f) needsSceneNpcCleanup = true;
            }
            else if (npc.role == HarborNPC.NPCRole.RustyPete_Gunsmith)
            {
                peteCount++;
                if (Vector3.Distance(npc.transform.position, livePetePos) > 1.25f) needsSceneNpcCleanup = true;
            }
            for (int n = 0; n < legacyStallNames.Length; n++)
            {
                if (npc.transform.Find(legacyStallNames[n]) != null)
                {
                    needsSceneNpcCleanup = true;
                    break;
                }
            }
        }

        if (barnabyCount > 1 || peteCount > 1) needsSceneNpcCleanup = true;

        if (!needsSceneNpcCleanup)
        {
            foreach (Transform tf in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (tf == null) continue;
                if (tf.name == "ShopCounter" || tf.name == "AwningRoof"
                    || ((tf.name == BlackwaterNpcFactory.BarnabyPrefabName || tf.name.StartsWith(BlackwaterNpcFactory.BarnabyPrefabName + " ("))
                        && tf.GetComponent<HarborNPC>() == null))
                {
                    needsSceneNpcCleanup = true;
                    break;
                }
            }
        }

        if (needsSceneNpcCleanup)
        {
            // Destroy unpacked/duplicate Barnaby & Pete objects first so EnsureBlackwaterNpcs leaves exactly one clean prefab inside each store
            foreach (HarborNPC npc in UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include))
            {
                if (npc == null) continue;
                if (npc.role != HarborNPC.NPCRole.Barnaby_Shopkeeper && npc.role != HarborNPC.NPCRole.RustyPete_Gunsmith) continue;
                bool hasLegacyChild = false;
                for (int n = 0; n < legacyStallNames.Length; n++)
                {
                    if (npc.transform.Find(legacyStallNames[n]) != null)
                    {
                        hasLegacyChild = true;
                        break;
                    }
                }
                if (hasLegacyChild)
                {
                    UnityEngine.Object.DestroyImmediate(npc.gameObject);
                }
            }

            DeadweightUIBuilder.EnsureBlackwaterNpcs();
            foreach (HarborNPC npc in UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include))
            {
                if (npc == null) continue;
                BlackwaterNpcFactory.AdaptNpcForInteriorStore(npc);
                BlackwaterNpcFactory.GroundSnapNpcToSurface(npc.transform);
            }
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
            }
            Debug.Log("[Deadweight] Cleaned duplicate/stall Barnaby & Rusty Pete instances and placed them inside their stores. Press Ctrl+S to save!");
        }
    }

    [MenuItem("Tools/Deadweight/18. Import & Replace All Characters (ORIG CHAR)")]
    public static void ImportAndReplaceAllMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Deadweight] Exit Play Mode before replacing characters.");
            return;
        }

        ImportAndReplaceAll(openMainSceneIfNeeded: false, saveScene: true);
    }

    /// <summary>
    /// Batchmode entrypoint for Unity CLI:
    /// -executeMethod DeadweightCharacterAssetImporter.BatchImportAndReplaceAll
    /// </summary>
    public static void BatchImportAndReplaceAll()
    {
        try
        {
            ImportAndReplaceAll(openMainSceneIfNeeded: true, saveScene: true);
            Debug.Log("[Deadweight] BatchImportAndReplaceAll completed successfully.");
        }
        catch (Exception ex)
        {
            Debug.LogError("[Deadweight] BatchImportAndReplaceAll failed: " + ex);
            EditorApplication.Exit(1);
        }
    }

    public static void EnsureCharacterAssetsPrepared(bool forceReimport = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        EnsureFolder("Assets/Deadweight", "Materials");
        EnsureFolder("Assets/Deadweight/Materials", "Characters");
        EnsureFolder("Assets/Deadweight", "Animations");

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // 1. Configure textures & create persistent URP Lit materials
        var materialsByKey = new Dictionary<string, Material>();
        foreach (CharacterSpec spec in Manifest)
        {
            string texPath = $"{TexturesRoot}/{spec.Key}.png";
            ConfigureCharacterTexture(texPath);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Material mat = CreateOrUpdateCharacterMaterial(spec.Key, tex);
            materialsByKey[spec.Key] = mat;
        }

        AssetDatabase.SaveAssets();

        // 2. Configure FBX importers (scale, Humanoid Avatar, material remap)
        foreach (CharacterSpec spec in Manifest)
        {
            string fbxPath = $"{ModelsRoot}/{spec.Key}.fbx";
            if (!File.Exists(fbxPath))
            {
                Debug.LogWarning($"[Deadweight] Character FBX missing at {fbxPath}");
                continue;
            }
            ConfigureCharacterFbx(fbxPath, spec, materialsByKey[spec.Key], forceReimport);
        }

        // 3. Create reusable Humanoid Idle AnimatorControllers for NPCs + Full Animated Enemy/Boss Controllers
        CreateOrUpdateIdleController(
            NpcIdleControllerPath,
            "Idle",
            "Assets/3rdPerson+Fly/Animations/Idle/Idle.anim",
            fallbackClipPath: null);

        CreateOrUpdateIdleController(
            WifeBossIdleControllerPath,
            "FloatIdle",
            "Assets/3rdPerson+Fly/Animations/Fly/fly_idle.anim",
            fallbackClipPath: "Assets/3rdPerson+Fly/Animations/Idle/Idle.anim");

        ConfigureJumpscareFaceTextures();
        DeadweightEnemyAnimationBuilder.BuildAllEnemyAndBossAnimations();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    private static void ConfigureJumpscareFaceTextures()
    {
        string[] paths =
        {
            "Assets/Resources/Deadweight/Jumpscares/Jumpscare_BossFace.png",
            "Assets/Resources/Deadweight/Jumpscares/Jumpscare_ShadowFace.png",
            "Assets/Resources/Deadweight/Jumpscares/Jumpscare_RobberFace.png",
        };
        foreach (string p in paths)
        {
            TextureImporter imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp == null) continue;
            bool changed = false;
            if (imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; changed = true; }
            if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; changed = true; }
            if (!imp.sRGBTexture) { imp.sRGBTexture = true; changed = true; }
            if (imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (imp.maxTextureSize < 1024) { imp.maxTextureSize = 1024; changed = true; }
            if (changed) imp.SaveAndReimport();
        }
    }

    public static void ImportAndReplaceAll(bool openMainSceneIfNeeded, bool saveScene)
    {
        EnsureCharacterAssetsPrepared(forceReimport: false);

        if (openMainSceneIfNeeded)
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || active.path != MainScenePath)
            {
                if (File.Exists(MainScenePath))
                {
                    EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                }
            }
        }

        // 4. Rebuild all 5 NPC prefabs + BossMonster prefab + Shadow & Robber Enemy prefabs + Cutscene Actor prefabs
        DeadweightPlaceholderPrefabs.CreateDistinctNpcPrefabs();
        DeadweightPlaceholderPrefabs.CreateWifeBossPrefab();
        DeadweightPlaceholderPrefabs.CreateShadowAndRobberEnemyPrefabs();
        ExportRuntimeCutsceneActorPrefabs();
        AssetDatabase.SaveAssets();

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogWarning("[Deadweight] No valid loaded scene to update characters in.");
            return;
        }

        // 5. Replace all scene NPCs with the newly built character prefabs (preserving poses)
        ReplaceSceneNpcs();

        // 6. Wire InsanityManager.bossPrefab & EnemySpawner enemy prefabs in scene
        WireBossPrefabInScene();
        WireEnemyPrefabsInScene();

        // 7. Replace Player placeholder (ERICA / shadow) with Fisherman.fbx
        ReplacePlayerWithFisherman();

        // 8. Re-verify player animation clips/layers so Fisherman Avatar works seamlessly
        DeadweightAnimationAutoSetup.SetupAllAnimationsMenu();
        DeadweightSceneSetup.WireFishingAnimations();

        // Clean selection before saving
        Selection.objects = Array.Empty<UnityEngine.Object>();
        Selection.activeObject = null;

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (saveScene)
        {
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Deadweight] Saved scene '{scene.path}' with updated ORIG CHAR characters (Player Fisherman, 5 Harbor NPCs, and Wife Boss).");
        }
    }

    private static void ConfigureCharacterTexture(string texPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer == null) return;

        bool changed = false;
        if (importer.textureType != TextureImporterType.Default)
        {
            importer.textureType = TextureImporterType.Default;
            changed = true;
        }
        if (!importer.sRGBTexture)
        {
            importer.sRGBTexture = true;
            changed = true;
        }
        if (importer.filterMode != FilterMode.Bilinear)
        {
            importer.filterMode = FilterMode.Bilinear;
            changed = true;
        }
        if (importer.wrapMode != TextureWrapMode.Clamp)
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            changed = true;
        }
        if (importer.maxTextureSize < 2048)
        {
            importer.maxTextureSize = 2048;
            changed = true;
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }
    }

    private static Material CreateOrUpdateCharacterMaterial(string key, Texture2D tex)
    {
        Shader shader = GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");

        string matPath = $"{MaterialsRoot}/Mat_{key}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = $"Mat_{key}" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != shader)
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
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.14f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.14f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureCharacterFbx(string fbxPath, CharacterSpec spec, Material mat, bool forceReimport)
    {
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogWarning($"[Deadweight] Could not get ModelImporter for {fbxPath}");
            return;
        }

        bool changed = forceReimport;

        if (!Mathf.Approximately(importer.globalScale, spec.GlobalScale))
        {
            importer.globalScale = spec.GlobalScale;
            changed = true;
        }
        if (importer.importCameras)
        {
            importer.importCameras = false;
            changed = true;
        }
        if (importer.importLights)
        {
            importer.importLights = false;
            changed = true;
        }
        if (importer.importAnimation)
        {
            importer.importAnimation = false;
            changed = true;
        }

        ModelImporterAnimationType desiredAnimType = spec.IsHumanoid
            ? ModelImporterAnimationType.Human
            : ModelImporterAnimationType.None;
        if (importer.animationType != desiredAnimType)
        {
            importer.animationType = desiredAnimType;
            changed = true;
        }

        if (!spec.IsHumanoid && !importer.isReadable)
        {
            importer.isReadable = true;
            changed = true;
        }

        if (spec.IsHumanoid)
        {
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
        }

        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            changed = true;
        }

        // Remap every embedded material in the FBX to our persistent URP Lit material
        if (mat != null)
        {
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            var existingMap = importer.GetExternalObjectMap();
            foreach (UnityEngine.Object sub in subAssets)
            {
                if (sub is Material subMat)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                    if (!existingMap.TryGetValue(id, out UnityEngine.Object current) || current != mat)
                    {
                        importer.AddRemap(id, mat);
                        changed = true;
                    }
                }
            }
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }

        if (!spec.IsHumanoid && !importer.isReadable)
        {
            importer.isReadable = true;
            changed = true;
        }

        if (spec.IsHumanoid)
        {
            Avatar avatar = LoadAvatarFromModel(fbxPath);
            Debug.Log($"[Deadweight] Imported '{spec.Key}' (scale={spec.GlobalScale}, avatar={(avatar != null ? avatar.name : "NULL")}, isHuman={(avatar != null && avatar.isHuman)}, isValid={(avatar != null && avatar.isValid)})");
        }
        else
        {
            Debug.Log($"[Deadweight] Imported static character '{spec.Key}' (scale={spec.GlobalScale}).");
        }
    }

    private static Avatar LoadAvatarFromModel(string fbxPath)
    {
        foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            if (obj is Avatar av) return av;
        }
        return null;
    }

    private static void CreateOrUpdateIdleController(string controllerPath, string stateName, string primaryClipPath, string fallbackClipPath)
    {
        AnimationClip clip = LoadFirstAnimationClip(primaryClipPath);
        if (clip == null && !string.IsNullOrEmpty(fallbackClipPath))
        {
            clip = LoadFirstAnimationClip(fallbackClipPath);
        }

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        var sm = controller.layers[0].stateMachine;
        AnimatorState targetState = null;
        foreach (ChildAnimatorState child in sm.states)
        {
            if (child.state != null && child.state.name == stateName)
            {
                targetState = child.state;
                break;
            }
        }
        if (targetState == null)
        {
            targetState = sm.AddState(stateName);
        }

        targetState.motion = clip;
        sm.defaultState = targetState;
        EditorUtility.SetDirty(controller);
    }

    private static AnimationClip LoadFirstAnimationClip(string assetPath)
    {
        AnimationClip direct = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        if (direct != null && !direct.name.StartsWith("__preview__")) return direct;

        foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (obj is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
        }
        return null;
    }

    private static void ExportRuntimeCutsceneActorPrefabs()
    {
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Characters");

        RuntimeAnimatorController idleCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(NpcIdleControllerPath);
        (string actorName, string key)[] actors =
        {
            ("Actor_Fisherman", "Fisherman"),
            ("Actor_TheWife",   "TheWife"),
            ("Actor_Child",     "Child"),
            ("Actor_Boy",       "BoyOnPier"),
            ("Actor_Robber",    "Robber"),
        };

        foreach (var entry in actors)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/{entry.key}.fbx");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsRoot}/Mat_{entry.key}.mat");
            if (fbx == null) continue;

            GameObject root = new GameObject(entry.actorName);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            if (inst == null) inst = UnityEngine.Object.Instantiate(fbx, root.transform);
            inst.name = "CharacterModel";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            ApplyMaterialToHierarchy(inst, mat);
            StripUnwantedComponents(inst);

            Animator anim = inst.GetComponent<Animator>();
            if (anim == null) anim = inst.AddComponent<Animator>();
            if (idleCtrl != null) anim.runtimeAnimatorController = idleCtrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            string prefabPath = $"{ResourcesActorsRoot}/{entry.actorName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void ReplaceSceneNpcs()
    {
        HarborNPC[] existing = UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        var preservedPoses = new Dictionary<HarborNPC.NPCRole, (Vector3 pos, Quaternion rot)>();

        foreach (HarborNPC npc in existing)
        {
            if (npc == null) continue;
            if (!preservedPoses.ContainsKey(npc.role))
            {
                preservedPoses[npc.role] = (npc.transform.position, npc.transform.rotation);
            }
            UnityEngine.Object.DestroyImmediate(npc.gameObject);
        }

        // Remove any stray legacy generic placeholders
        foreach (string legacyName in new[] { "Fishmonger_NPC_Placeholder", "Harbor_NPC_Placeholder" })
        {
            GameObject legacy = GameObject.Find(legacyName);
            if (legacy != null) UnityEngine.Object.DestroyImmediate(legacy);
        }

        // Re-spawn all 5 NPCs from the freshly built character prefabs, keeping Foreman/Boy custom placements
        foreach (var kvp in preservedPoses)
        {
            GameObject spawned = BlackwaterNpcFactory.SpawnNpc(kvp.Key, kvp.Value.pos, kvp.Value.rot);
            if (spawned != null)
            {
                BlackwaterNpcFactory.AdaptNpcForInteriorStore(spawned.GetComponent<HarborNPC>());
            }
        }

        // Ensure all 5 roles exist and indoor shopkeepers sit behind their live counters
        DeadweightUIBuilder.EnsureBlackwaterNpcs();

        HarborNPC[] finalNpcs = UnityEngine.Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        Debug.Log($"[Deadweight] Replaced scene NPCs: {finalNpcs.Length} active HarborNPC(s).");
    }

    private static void WireBossPrefabInScene()
    {
        GameObject wifeBossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Prefabs/Wife_Boss_Placeholder.prefab");
        if (wifeBossPrefab == null)
        {
            Debug.LogWarning("[Deadweight] Wife_Boss_Placeholder.prefab not found when wiring InsanityManager.");
            return;
        }

        InsanityManager[] managers = UnityEngine.Object.FindObjectsByType<InsanityManager>(FindObjectsInactive.Include);
        foreach (InsanityManager mgr in managers)
        {
            if (mgr == null) continue;
            mgr.bossPrefab = wifeBossPrefab;
            EditorUtility.SetDirty(mgr);
        }
        Debug.Log($"[Deadweight] Wired Wife_Boss_Placeholder.prefab (BossMonster 3D model) onto {managers.Length} InsanityManager(s).");
    }

    private static void WireEnemyPrefabsInScene()
    {
        GameObject shadowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Prefabs/Shadow_Enemy.prefab");
        GameObject robberPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Deadweight/Prefabs/Robber_Enemy.prefab");
        EnemySpawner[] spawners = UnityEngine.Object.FindObjectsByType<EnemySpawner>(FindObjectsInactive.Include);
        foreach (EnemySpawner sp in spawners)
        {
            if (sp == null) continue;
            if (shadowPrefab != null) sp.enemyPrefab = shadowPrefab;
            if (robberPrefab != null) sp.robberEnemyPrefab = robberPrefab;
            EditorUtility.SetDirty(sp);
        }
        Debug.Log($"[Deadweight] Wired Shadow_Enemy & Robber_Enemy prefabs onto {spawners.Length} EnemySpawner(s).");
    }

    private static void ReplacePlayerWithFisherman()
    {
        BasicBehaviour playerBehaviour = UnityEngine.Object.FindAnyObjectByType<BasicBehaviour>();
        if (playerBehaviour == null)
        {
            Debug.LogWarning("[Deadweight] Could not find BasicBehaviour Player in scene to replace with Fisherman.");
            return;
        }

        GameObject playerRoot = playerBehaviour.gameObject;
        GameObject fishermanFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/Fisherman.fbx");
        Avatar fishermanAvatar = LoadAvatarFromModel($"{ModelsRoot}/Fisherman.fbx");
        Material fishermanMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsRoot}/Mat_Fisherman.mat");

        if (fishermanFbx == null || fishermanAvatar == null || !fishermanAvatar.isHuman)
        {
            Debug.LogError("[Deadweight] Fisherman.fbx or its Humanoid Avatar is missing/invalid; aborting Player swap.");
            return;
        }

        LogHierarchySummary("Player BEFORE swap", playerRoot.transform);

        // If Player root is still a PrefabInstance (e.g., ERICA.fbx dragged into scene), unpack it first
        if (PrefabUtility.IsPartOfPrefabInstance(playerRoot))
        {
            GameObject outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(playerRoot);
            if (outermost != null)
            {
                PrefabUtility.UnpackPrefabInstance(outermost, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
        }

        Animator existingAnim = playerRoot.GetComponent<Animator>();
        Animator childAnim = null;
        if (existingAnim == null)
        {
            childAnim = playerRoot.GetComponentInChildren<Animator>(true);
        }

        HotbarManager hotbar = UnityEngine.Object.FindAnyObjectByType<HotbarManager>();
        Transform rescuedHandTransform = null;
        Vector3 savedHandSocketLocalPos = Vector3.zero;
        Quaternion savedHandSocketLocalRot = Quaternion.identity;
        bool hasSavedHandSocketPose = false;
        Transform rescuedRodGripSocket = null;

        if (hotbar != null)
        {
            if (hotbar.handTransform != null && hotbar.handTransform.IsChildOf(playerRoot.transform))
            {
                rescuedHandTransform = hotbar.handTransform;
                savedHandSocketLocalPos = rescuedHandTransform.localPosition;
                savedHandSocketLocalRot = rescuedHandTransform.localRotation;
                hasSavedHandSocketPose = savedHandSocketLocalPos.sqrMagnitude > 0.00001f
                    || Quaternion.Angle(savedHandSocketLocalRot, Quaternion.identity) > 0.1f;
                rescuedHandTransform.SetParent(playerRoot.transform, true);
            }
            if (hotbar.RodGripSocket != null && hotbar.RodGripSocket.IsChildOf(playerRoot.transform))
            {
                rescuedRodGripSocket = hotbar.RodGripSocket;
                rescuedRodGripSocket.SetParent(playerRoot.transform, true);
            }
        }

        // Also rescue any named WeaponSocket / RodGripSocket / DropPoint if nested under old skeleton
        Transform namedSocket = FindChildByNameRecursive(playerRoot.transform, "WeaponSocket");
        if (namedSocket != null && namedSocket.parent != playerRoot.transform)
        {
            if (rescuedHandTransform == null)
            {
                rescuedHandTransform = namedSocket;
                savedHandSocketLocalPos = rescuedHandTransform.localPosition;
                savedHandSocketLocalRot = rescuedHandTransform.localRotation;
                hasSavedHandSocketPose = savedHandSocketLocalPos.sqrMagnitude > 0.00001f
                    || Quaternion.Angle(savedHandSocketLocalRot, Quaternion.identity) > 0.1f;
            }
            namedSocket.SetParent(playerRoot.transform, true);
        }

        Animator targetAnimator;

        if (existingAnim != null)
        {
            // Case A: Animator lives directly on Player root (standard 3rdPerson+Fly setup)
            RuntimeAnimatorController savedCtrl = existingAnim.runtimeAnimatorController;
            bool savedRootMotion = existingAnim.applyRootMotion;
            AnimatorUpdateMode savedUpdateMode = existingAnim.updateMode;
            AnimatorCullingMode savedCullingMode = existingAnim.cullingMode;

            // Remove old character rig & mesh children while preserving utility children (DropPoint, sockets, camera targets, scripts)
            var childrenToRemove = new List<GameObject>();
            for (int i = 0; i < playerRoot.transform.childCount; i++)
            {
                Transform child = playerRoot.transform.GetChild(i);
                if (child == rescuedHandTransform || child == rescuedRodGripSocket) continue;
                if (IsOldPlayerVisualOrSkeletonChild(child))
                {
                    childrenToRemove.Add(child.gameObject);
                }
            }
            foreach (GameObject oldChild in childrenToRemove)
            {
                UnityEngine.Object.DestroyImmediate(oldChild);
            }

            // Instantiate Fisherman, unpack, apply material, and graft its Armature + SkinnedMeshRenderer under Player root
            GameObject tempFisherman = (GameObject)PrefabUtility.InstantiatePrefab(fishermanFbx);
            PrefabUtility.UnpackPrefabInstance(tempFisherman, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            ApplyMaterialToHierarchy(tempFisherman, fishermanMat);
            StripUnwantedComponents(tempFisherman);

            var graftChildren = new List<Transform>();
            for (int i = 0; i < tempFisherman.transform.childCount; i++)
            {
                graftChildren.Add(tempFisherman.transform.GetChild(i));
            }
            foreach (Transform t in graftChildren)
            {
                t.SetParent(playerRoot.transform, false);
            }
            UnityEngine.Object.DestroyImmediate(tempFisherman);

            existingAnim.avatar = fishermanAvatar;
            existingAnim.runtimeAnimatorController = savedCtrl;
            existingAnim.applyRootMotion = savedRootMotion;
            existingAnim.updateMode = savedUpdateMode;
            existingAnim.cullingMode = savedCullingMode;
            existingAnim.Rebind();
            targetAnimator = existingAnim;
        }
        else if (childAnim != null)
        {
            // Case B: Animator lives on a child visual model (e.g., Player/ERICA)
            GameObject oldVisual = childAnim.gameObject;
            RuntimeAnimatorController savedCtrl = childAnim.runtimeAnimatorController;
            bool savedRootMotion = childAnim.applyRootMotion;
            AnimatorUpdateMode savedUpdateMode = childAnim.updateMode;
            AnimatorCullingMode savedCullingMode = childAnim.cullingMode;
            bool hadFishingArmIk = oldVisual.GetComponent<FishingArmIK>() != null;

            GameObject newVisual = (GameObject)PrefabUtility.InstantiatePrefab(fishermanFbx, playerRoot.transform);
            newVisual.name = "Fisherman_Model";
            newVisual.transform.localPosition = oldVisual.transform.localPosition;
            newVisual.transform.localRotation = oldVisual.transform.localRotation;
            newVisual.transform.localScale = Vector3.one;

            ApplyMaterialToHierarchy(newVisual, fishermanMat);
            StripUnwantedComponents(newVisual);

            Animator newAnim = newVisual.GetComponent<Animator>();
            if (newAnim == null) newAnim = newVisual.AddComponent<Animator>();
            newAnim.avatar = fishermanAvatar;
            newAnim.runtimeAnimatorController = savedCtrl;
            newAnim.applyRootMotion = savedRootMotion;
            newAnim.updateMode = savedUpdateMode;
            newAnim.cullingMode = savedCullingMode;
            newAnim.Rebind();

            if (hadFishingArmIk && newVisual.GetComponent<FishingArmIK>() == null)
            {
                newVisual.AddComponent<FishingArmIK>();
            }

            UnityEngine.Object.DestroyImmediate(oldVisual);
            targetAnimator = newAnim;
        }
        else
        {
            Debug.LogWarning("[Deadweight] Player has no Animator; attaching Fisherman model as child.");
            GameObject newVisual = (GameObject)PrefabUtility.InstantiatePrefab(fishermanFbx, playerRoot.transform);
            newVisual.name = "Fisherman_Model";
            newVisual.transform.localPosition = Vector3.zero;
            newVisual.transform.localRotation = Quaternion.identity;
            newVisual.transform.localScale = Vector3.one;
            ApplyMaterialToHierarchy(newVisual, fishermanMat);
            StripUnwantedComponents(newVisual);
            targetAnimator = newVisual.GetComponent<Animator>();
            if (targetAnimator == null) targetAnimator = newVisual.AddComponent<Animator>();
            targetAnimator.avatar = fishermanAvatar;
        }

        // Re-attach WeaponSocket / RodGripSocket to the new Fisherman's RightHand bone
        Transform rightHandBone = targetAnimator != null && targetAnimator.isHuman
            ? targetAnimator.GetBoneTransform(HumanBodyBones.RightHand)
            : null;
        if (rightHandBone == null)
        {
            rightHandBone = FindChildByNameRecursive(playerRoot.transform, "mixamorig:RightHand");
        }

        if (rightHandBone != null)
        {
            if (rescuedHandTransform != null)
            {
                rescuedHandTransform.SetParent(rightHandBone, false);
                rescuedHandTransform.localPosition = hasSavedHandSocketPose ? savedHandSocketLocalPos : new Vector3(0.04479f, 0.15168f, -0.07457f);
                rescuedHandTransform.localRotation = hasSavedHandSocketPose ? savedHandSocketLocalRot : Quaternion.Euler(63.077f, -3.539f, -23.375f);
                rescuedHandTransform.localScale = Vector3.one;
            }
            if (rescuedRodGripSocket != null && rescuedRodGripSocket != rescuedHandTransform)
            {
                rescuedRodGripSocket.SetParent(rightHandBone, false);
                rescuedRodGripSocket.localPosition = Vector3.zero;
                rescuedRodGripSocket.localRotation = Quaternion.identity;
                rescuedRodGripSocket.localScale = Vector3.one;
            }
        }

        // Re-wire AimBehaviourBasic.spineBone to the Fisherman's chest/spine bone
        AimBehaviourBasic aimBehaviour = playerRoot.GetComponent<AimBehaviourBasic>();
        if (aimBehaviour == null) aimBehaviour = playerRoot.GetComponentInChildren<AimBehaviourBasic>(true);
        if (aimBehaviour != null && targetAnimator != null && targetAnimator.isHuman)
        {
            Transform newSpine = targetAnimator.GetBoneTransform(HumanBodyBones.UpperChest);
            if (newSpine == null) newSpine = targetAnimator.GetBoneTransform(HumanBodyBones.Chest);
            if (newSpine == null) newSpine = targetAnimator.GetBoneTransform(HumanBodyBones.Spine);
            if (newSpine == null) newSpine = FindChildByNameRecursive(playerRoot.transform, "mixamorig:Spine2");
            if (newSpine == null) newSpine = FindChildByNameRecursive(playerRoot.transform, "mixamorig:Spine1");
            if (newSpine != null)
            {
                aimBehaviour.spineBone = newSpine;
                EditorUtility.SetDirty(aimBehaviour);
            }
        }

        // Ensure Player root scale is (1,1,1) so Fisherman stands at true 1.74m height
        if (playerRoot.transform.localScale != Vector3.one)
        {
            Debug.Log($"[Deadweight] Normalizing Player root scale from {playerRoot.transform.localScale} to (1,1,1).");
            playerRoot.transform.localScale = Vector3.one;
        }

        // Ensure Player capsule matches Fisherman (~1.74m tall) cleanly
        CapsuleCollider cap = playerRoot.GetComponent<CapsuleCollider>();
        if (cap != null)
        {
            cap.height = 1.74f;
            cap.center = new Vector3(0f, 0.87f, 0f);
            cap.radius = Mathf.Clamp(cap.radius, 0.22f, 0.24f);
            EditorUtility.SetDirty(cap);
        }

        // Guarantee all SkinnedMeshRenderers on Player are visible & never frustum-culled
        foreach (SkinnedMeshRenderer smr in playerRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null) continue;
            smr.enabled = true;
            smr.updateWhenOffscreen = true;
            EditorUtility.SetDirty(smr);
        }

        // Rename root from legacy ERICA name if needed (keep "Player" if already named Player)
        if (playerRoot.name.IndexOf("ERICA", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            playerRoot.name = "Player_Fisherman";
        }

        EditorUtility.SetDirty(playerRoot);
        if (hotbar != null) EditorUtility.SetDirty(hotbar);

        Transform checkHips = targetAnimator != null && targetAnimator.isHuman ? targetAnimator.GetBoneTransform(HumanBodyBones.Hips) : null;
        SkinnedMeshRenderer checkSmr = playerRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Debug.Log($"[Deadweight] Fisherman rig check: hips={(checkHips != null ? checkHips.name : "NULL")}, smr={(checkSmr != null ? checkSmr.name : "NULL")}, rootBone={(checkSmr != null && checkSmr.rootBone != null ? checkSmr.rootBone.name : "NULL")}, mesh={(checkSmr != null && checkSmr.sharedMesh != null ? checkSmr.sharedMesh.name : "NULL")}");

        LogHierarchySummary("Player AFTER swap", playerRoot.transform);
    }

    private static bool IsOldPlayerVisualOrSkeletonChild(Transform child)
    {
        if (child == null) return false;
        string n = child.name;

        // Never delete utility/gameplay children
        if (n.IndexOf("Socket", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Drop", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Pivot", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Audio", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Line", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        // Never delete a subtree that carries custom gameplay MonoBehaviours
        foreach (MonoBehaviour mb in child.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb != null) return false;
        }

        // Remove old rig roots & character meshes
        if (n.IndexOf("mixamorig", StringComparison.OrdinalIgnoreCase) >= 0
            || n.Equals("Armature", StringComparison.OrdinalIgnoreCase)
            || n.IndexOf("Erica", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Archer", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Character_", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Skeleton", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Hips", StringComparison.OrdinalIgnoreCase) >= 0
            || child.GetComponent<SkinnedMeshRenderer>() != null
            || child.GetComponent<MeshRenderer>() != null)
        {
            return true;
        }

        return false;
    }

    private static void ApplyMaterialToHierarchy(GameObject root, Material mat)
    {
        if (root == null || mat == null) return;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
            Material[] mats = new Material[count];
            for (int i = 0; i < count; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
        }
    }

    private static void StripUnwantedComponents(GameObject root)
    {
        if (root == null) return;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(c)) UnityEngine.Object.DestroyImmediate(c);
            else c.enabled = false;
        }
        foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(rb)) UnityEngine.Object.DestroyImmediate(rb);
        }
        foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(cam)) UnityEngine.Object.DestroyImmediate(cam);
            else cam.enabled = false;
        }
        foreach (Light l in root.GetComponentsInChildren<Light>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(l)) UnityEngine.Object.DestroyImmediate(l);
            else l.enabled = false;
        }
    }

    private static Transform FindChildByNameRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name.Equals(targetName, StringComparison.OrdinalIgnoreCase)) return child;
            Transform nested = FindChildByNameRecursive(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void LogHierarchySummary(string tag, Transform root)
    {
        var comps = new List<string>();
        foreach (Component c in root.GetComponents<Component>())
        {
            comps.Add(c != null ? c.GetType().Name : "MISSING");
        }
        var children = new List<string>();
        for (int i = 0; i < root.childCount; i++)
        {
            Transform ch = root.GetChild(i);
            children.Add($"{ch.name}(kids={ch.childCount})");
        }
        Animator anim = root.GetComponentInChildren<Animator>(true);
        string animInfo = anim != null
            ? $"animOn={anim.gameObject.name}, avatar={(anim.avatar != null ? anim.avatar.name : "null")}, ctrl={(anim.runtimeAnimatorController != null ? anim.runtimeAnimatorController.name : "null")}"
            : "NO ANIMATOR";
        Debug.Log($"[Deadweight] {tag}: name='{root.name}', scale={root.localScale}, comps=[{string.Join(", ", comps)}], children=[{string.Join(", ", children)}], {animInfo}");
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = parent + "/" + folderName;
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
#endif
