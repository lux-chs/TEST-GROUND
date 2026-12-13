#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Imports and unifies ALL fish 3D packs into runtime-loadable URP-ready prefabs under
/// Assets/Resources/Deadweight/Fish/:
///   1. DeepLure3D Free Sample (Bass) -> DL3D_Fish_Bass.prefab
///   2. CursedLake PSX Fish Pack (Barracuda, Carp, Catfish, Clownfish, Perch, Rainbow_Trout, Salmon, Tuna) -> PSX_<Name>.prefab
///   3. Quaternius Animated Fish (Shark, Whale, MantaRay, Dolphin, Fish1, Fish2, Fish3) -> Q_<Name>.prefab
///   4. Pixit3D Undersea Collection (Cuttlefish, Octopus, Puffer, Seahorse) -> Pixit_<Name>.prefab
/// Also upgrades any Standard/Built-In materials to URP Lit automatically so NO fish renders pink!
/// </summary>
[InitializeOnLoad]
public static class DeepLureFishAssetImporter
{
    public const string ModelsFishRoot = "Assets/Deadweight/Models/Fish";
    public const string PsxPackFolder = "Assets/Deadweight/Models/Fish/PSXPack";
    public const string QuaterniusFolder = "Assets/Deadweight/Models/Fish/Quaternius";
    public const string PixitPrefabsFolder = "Assets/PixitGames/Pixit3D/PixitUnderseaCollection/LowPolyFishFree/Prefabs";
    public const string ResourcesFishRoot = "Assets/Resources/Deadweight/Fish";
    public const string ResourcesFishMatsRoot = "Assets/Resources/Deadweight/Fish/Materials";

    private const string BassPrefabPath = "Assets/Resources/Deadweight/Fish/DL3D_Fish_Bass.prefab";
    private const string BaseMaterialPath = "Assets/Resources/Deadweight/Fish/DL3D_Fish_BaseMat.mat";
    private const string SharkMarkerPath = "Assets/Resources/Deadweight/Fish/Q_Shark.prefab";
    private const string PsxTunaMarkerPath = "Assets/Resources/Deadweight/Fish/PSX_Tuna.prefab";
    private const string SessionKey = "Deadweight_DeepLureFish_Import_V2";

    public const string FishShowcaseName = "Deadweight_FishShowcase_EditMode";
    public const string BodyPartsShowcaseName = "Deadweight_BodyPartsShowcase_EditMode";

    public static bool IsEditModeAnimationPlaying { get; set; } = true;
    public static float EditModeAnimationSpeed { get; set; } = 1f;

    private static GameObject cachedFishShowcase;
    private static GameObject cachedBodyPartsShowcase;
    private static DeepLureFishCatalog.FishAliveWiggle[] cachedWiggles;
    private static LeviathanVisualBuilder.LeviathanSerpentMotion[] cachedSerpents;
    private static DeepLureFishCatalog.LeviathanJawRig[] cachedJawRigs;
    private static GrotesqueBodyPartAnimator[] cachedBodyPartAnims;
    private static double lastEditorTickTime;
    private static float editorAnimClock;
    private static double lastSceneRepaintTime;

    public static bool HasActiveEditModeShowcase =>
        cachedFishShowcase != null || cachedBodyPartsShowcase != null;

    static DeepLureFishAssetImporter()
    {
        EditorApplication.update -= TickEditModeShowcaseAnimations;
        EditorApplication.update += TickEditModeShowcaseAnimations;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool missing = !File.Exists(BassPrefabPath)
                           || !File.Exists(BaseMaterialPath)
                           || !File.Exists(SharkMarkerPath)
                           || !File.Exists(PsxTunaMarkerPath);
            bool needsSessionCheck = !SessionState.GetBool(SessionKey, false);
            if (missing || needsSessionCheck)
            {
                SessionState.SetBool(SessionKey, true);
                EnsureFishAssetsPrepared(forceRebuild: missing);
            }

            // If an Edit Mode showcase is already open in the scene, auto-refresh it after script reload
            // so the user never sees stale prefabs or stalled animations!
            if (GameObject.Find(FishShowcaseName) != null)
            {
                SpawnAllFishShowcaseInEditMode();
            }
            else if (GameObject.Find(BodyPartsShowcaseName) != null)
            {
                SpawnBodyPartsShowcaseInEditMode();
            }
        };
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            ClearFishShowcaseInEditMode();
        }
    }

    [MenuItem("Tools/Deadweight/9. Prepare All 3D Fish Pack Assets")]
    public static void PrepareFishAssetsMenu()
    {
        EnsureFishAssetsPrepared(forceRebuild: true);
    }

    [MenuItem("Tools/Deadweight/10. Inspect All 30 Fish & Body Parts (Animated Edit Mode)")]
    public static void SpawnAllFishShowcaseInEditMode()
    {
        ClearFishShowcaseInEditMode();
        EnsureBodyPartsPrefabsReady();

        GameObject showcase = new GameObject(FishShowcaseName);
        showcase.hideFlags = HideFlags.DontSaveInEditor;
        showcase.transform.position = new Vector3(0f, 2.0f, 12.0f);

        // Front row (z = +4.2): All 4 animated grotesque hallucination body parts
        GameObject bodyPartsRow = new GameObject("00_Grotesque_BodyParts_Row");
        bodyPartsRow.transform.SetParent(showcase.transform, false);
        bodyPartsRow.transform.localPosition = new Vector3(0f, 0.35f, 4.2f);
        PopulateBodyPartsLineup(bodyPartsRow.transform, spacingX: 2.8f, displayScale: 2.2f);

        var allSpecies = DeepLureFishCatalog.AllSpecies;
        const int cols = 6;
        const float spacingX = 4.6f;
        const float spacingZ = 4.2f;

        for (int i = 0; i < allSpecies.Count; i++)
        {
            var spec = allSpecies[i];
            int col = i % cols;
            int row = i / cols;

            float previewLen = Mathf.Clamp(spec.baseLengthMeters, 0.55f, spec.IsLeviathan ? 4.2f : 2.1f);
            GameObject fish = DeepLureFishCatalog.BuildFishVisual(
                spec,
                (spec.minWeightKg + spec.maxWeightKg) * 0.5f,
                isHallucination: false,
                overrideTargetLengthMeters: previewLen,
                buildArticulatedLeviathanJaws: spec.IsLeviathan,
                addLiveWiggle: true);

            fish.name = $"{i + 1:00}_{spec.displayName} ({spec.rarity})";
            fish.transform.SetParent(showcase.transform, false);
            fish.transform.localPosition = new Vector3((col - (cols - 1) * 0.5f) * spacingX, 0f, -row * spacingZ);
            fish.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        cachedFishShowcase = showcase;
        IsEditModeAnimationPlaying = true;
        RebuildShowcaseAnimationCache();

        Selection.activeGameObject = showcase;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.FrameSelected();
        }
        Debug.Log($"[Deadweight] Spawned all {allSpecies.Count} animated fish + 4 grotesque body parts in Edit Mode under '{showcase.name}'. Animations play live in Scene View! Use Tools/Deadweight/11. Clear Edit Mode Fish & Body Parts Showcase to remove.");
    }

    [MenuItem("Tools/Deadweight/10b. Inspect 4 Body Parts Animation Only (Edit Mode)")]
    public static void SpawnBodyPartsShowcaseInEditMode()
    {
        ClearFishShowcaseInEditMode();
        EnsureBodyPartsPrefabsReady();

        GameObject showcase = new GameObject(BodyPartsShowcaseName);
        showcase.hideFlags = HideFlags.DontSaveInEditor;
        showcase.transform.position = new Vector3(0f, 2.2f, 8.0f);

        PopulateBodyPartsLineup(showcase.transform, spacingX: 1.45f, displayScale: 1.85f);

        cachedBodyPartsShowcase = showcase;
        IsEditModeAnimationPlaying = true;
        RebuildShowcaseAnimationCache();

        Selection.activeGameObject = showcase;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.FrameSelected();
        }
        Debug.Log($"[Deadweight] Spawned all 4 animated grotesque body parts in Edit Mode under '{showcase.name}'. Orbit the Scene View to watch the Heart beat, Hand twitch, Brain throb, and Eyeball track your camera!");
    }

    [MenuItem("Tools/Deadweight/11. Clear Edit Mode Fish & Body Parts Showcase")]
    public static void ClearFishShowcaseInEditMode()
    {
        DestroyShowcaseIfPresent(ref cachedFishShowcase, FishShowcaseName);
        DestroyShowcaseIfPresent(ref cachedBodyPartsShowcase, BodyPartsShowcaseName);
        cachedWiggles = null;
        cachedSerpents = null;
        cachedJawRigs = null;
        cachedBodyPartAnims = null;
    }

    [MenuItem("Tools/Deadweight/11b. Pause or Resume Edit Mode Preview Animation")]
    public static void ToggleEditModePreviewAnimation()
    {
        IsEditModeAnimationPlaying = !IsEditModeAnimationPlaying;
        Debug.Log($"[Deadweight] Edit Mode animation preview {(IsEditModeAnimationPlaying ? "RESUMED" : "PAUSED")}.");
    }

    private static void DestroyShowcaseIfPresent(ref GameObject cached, string objName)
    {
        if (cached != null)
        {
            UnityEngine.Object.DestroyImmediate(cached);
            cached = null;
        }
        GameObject existing = GameObject.Find(objName);
        if (existing != null)
        {
            UnityEngine.Object.DestroyImmediate(existing);
        }
    }

    private static void EnsureBodyPartsPrefabsReady()
    {
        if (Resources.Load<GameObject>("Deadweight/BodyParts/BodyPart_SeveredHand") == null)
        {
            DeadweightBodyPartAssetImporter.ImportAndBuildAllBodyParts();
        }
    }

    private static void PopulateBodyPartsLineup(Transform parent, float spacingX, float displayScale)
    {
        var specs = new (string label, string catchName, float weight)[]
        {
            ("01_Severed_Hand (Twitching)",   "Severed Hand",        4.5f),
            ("02_Beating_Heart (Heartbeat)",  "Still-Beating Heart", 4.0f),
            ("03_Waterlogged_Brain (Throb)",  "Waterlogged Brain",   5.0f),
            ("04_Staring_Eyeball (Saccades)", "Staring Eyeball",     3.5f)
        };

        for (int i = 0; i < specs.Length; i++)
        {
            GameObject part = DeepLureFishCatalog.BuildFishVisual(
                null,
                specs[i].weight,
                isHallucination: true,
                addLiveWiggle: false,
                catchDisplayName: specs[i].catchName);

            part.name = specs[i].label;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = new Vector3((i - (specs.Length - 1) * 0.5f) * spacingX, 0f, 0f);
            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = Vector3.one * displayScale;
        }
    }

    private static void RebuildShowcaseAnimationCache()
    {
        var wiggles = new System.Collections.Generic.List<DeepLureFishCatalog.FishAliveWiggle>();
        var serpents = new System.Collections.Generic.List<LeviathanVisualBuilder.LeviathanSerpentMotion>();
        var jaws = new System.Collections.Generic.List<DeepLureFishCatalog.LeviathanJawRig>();
        var bodyParts = new System.Collections.Generic.List<GrotesqueBodyPartAnimator>();

        CollectShowcaseAnimators(cachedFishShowcase, wiggles, serpents, jaws, bodyParts);
        CollectShowcaseAnimators(cachedBodyPartsShowcase, wiggles, serpents, jaws, bodyParts);

        cachedWiggles = wiggles.ToArray();
        cachedSerpents = serpents.ToArray();
        cachedJawRigs = jaws.ToArray();
        cachedBodyPartAnims = bodyParts.ToArray();
        lastEditorTickTime = EditorApplication.timeSinceStartup;
    }

    private static void CollectShowcaseAnimators(
        GameObject root,
        System.Collections.Generic.List<DeepLureFishCatalog.FishAliveWiggle> wiggles,
        System.Collections.Generic.List<LeviathanVisualBuilder.LeviathanSerpentMotion> serpents,
        System.Collections.Generic.List<DeepLureFishCatalog.LeviathanJawRig> jaws,
        System.Collections.Generic.List<GrotesqueBodyPartAnimator> bodyParts)
    {
        if (root == null) return;

        foreach (var w in root.GetComponentsInChildren<DeepLureFishCatalog.FishAliveWiggle>(true))
        {
            w.CaptureBaseTransform();
            wiggles.Add(w);
        }
        foreach (var s in root.GetComponentsInChildren<LeviathanVisualBuilder.LeviathanSerpentMotion>(true))
        {
            s.CacheBaseRotations();
            serpents.Add(s);
        }
        foreach (var j in root.GetComponentsInChildren<DeepLureFishCatalog.LeviathanJawRig>(true))
        {
            jaws.Add(j);
        }
        foreach (var bp in root.GetComponentsInChildren<GrotesqueBodyPartAnimator>(true))
        {
            bp.CaptureBaseTransform();
            bodyParts.Add(bp);
        }
    }

    private static void TickEditModeShowcaseAnimations()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (cachedFishShowcase == null && cachedBodyPartsShowcase == null) return;

        double now = EditorApplication.timeSinceStartup;
        if (lastEditorTickTime <= 0.0) lastEditorTickTime = now;
        float rawDt = Mathf.Clamp((float)(now - lastEditorTickTime), 0.0001f, 0.05f);
        lastEditorTickTime = now;

        if (!IsEditModeAnimationPlaying || EditModeAnimationSpeed <= 0.0001f) return;

        float dt = rawDt * EditModeAnimationSpeed;
        editorAnimClock += dt;

        Transform sceneCam = null;
        if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
        {
            sceneCam = SceneView.lastActiveSceneView.camera.transform;
        }

        if (cachedWiggles != null)
        {
            for (int i = 0; i < cachedWiggles.Length; i++)
            {
                if (cachedWiggles[i] != null) cachedWiggles[i].TickAnimation(editorAnimClock);
            }
        }

        if (cachedSerpents != null)
        {
            for (int i = 0; i < cachedSerpents.Length; i++)
            {
                if (cachedSerpents[i] != null) cachedSerpents[i].TickAnimation(editorAnimClock);
            }
        }

        if (cachedJawRigs != null)
        {
            float jawOpen = 0.5f + 0.5f * Mathf.Sin(editorAnimClock * 1.45f);
            for (int i = 0; i < cachedJawRigs.Length; i++)
            {
                if (cachedJawRigs[i] != null) cachedJawRigs[i].SetJawOpen(jawOpen);
            }
        }

        if (cachedBodyPartAnims != null)
        {
            for (int i = 0; i < cachedBodyPartAnims.Length; i++)
            {
                if (cachedBodyPartAnims[i] != null)
                {
                    cachedBodyPartAnims[i].TickAnimation(editorAnimClock, dt, sceneCam);
                }
            }
        }

        // Repaint Scene View smoothly at ~60 Hz so animations visibly play without moving the mouse
        if (now - lastSceneRepaintTime >= 1.0 / 60.0)
        {
            lastSceneRepaintTime = now;
            SceneView.RepaintAll();
        }
    }

    public static void EnsureFishAssetsPrepared(bool forceRebuild = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Fish");
        EnsureFolder("Assets/Resources/Deadweight/Fish", "Materials");

        int builtCount = 0;

        // 1. DeepLure3D models + any custom future species placed directly under Assets/Deadweight/Models/Fish/
        if (AssetDatabase.IsValidFolder(ModelsFishRoot))
        {
            string[] fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { ModelsFishRoot });
            foreach (string guid in fbxGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    !path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (path.StartsWith(PsxPackFolder + "/", StringComparison.OrdinalIgnoreCase))
                {
                    if (ProcessPsxPackFish(path, forceRebuild)) builtCount++;
                }
                else if (path.StartsWith(QuaterniusFolder + "/", StringComparison.OrdinalIgnoreCase))
                {
                    if (ProcessQuaterniusFish(path, forceRebuild)) builtCount++;
                }
                else
                {
                    if (ProcessDeepLureFish(path, forceRebuild)) builtCount++;
                }
            }
        }

        // 2. Pixit3D Undersea Collection prefabs (Cuttlefish/Squid, Octopus, Puffer/Angler, Seahorse)
        builtCount += ProcessPixitUnderseaPrefabs(forceRebuild);

        if (builtCount > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Deadweight] Prepared {builtCount} unified 3D fish archetype prefab(s) in {ResourcesFishRoot}.");
        }
    }

    // ── 1. DeepLure3D Fish (Bass + any future DeepLure FBX) ──────────────────
    private static bool ProcessDeepLureFish(string modelPath, bool forceRebuild)
    {
        string folder = Path.GetDirectoryName(modelPath)?.Replace('\\', '/') ?? ModelsFishRoot;
        string fileStem = Path.GetFileNameWithoutExtension(modelPath);
        string speciesKey = ExtractSpeciesKey(fileStem, folder);
        string prefabName = $"DL3D_Fish_{speciesKey}";
        string prefabPath = $"{ResourcesFishRoot}/{prefabName}.prefab";
        string matPath = $"{ResourcesFishMatsRoot}/{prefabName}_Mat.mat";
        bool isBass = speciesKey.Equals("Bass", StringComparison.OrdinalIgnoreCase);

        if (!forceRebuild && AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null &&
            (!isBass || AssetDatabase.LoadAssetAtPath<Material>(BaseMaterialPath) != null))
        {
            return false;
        }

        ConfigureModelImporter(modelPath);
        Texture2D baseColorTex = FindBestTexture(folder, "BaseColor") ?? FindBestTexture(folder, "Albedo") ?? FindBestTexture(folder, "");
        ConfigureTexture(baseColorTex);

        Material fishMat = CreateOrUpdateTexturedMaterial(matPath, prefabName + "_Mat", baseColorTex, smoothness: 0.54f, metallic: 0.08f);
        if (isBass)
        {
            CreateOrUpdateTexturedMaterial(BaseMaterialPath, "DL3D_Fish_BaseMat", baseColorTex, smoothness: 0.54f, metallic: 0.08f);
        }

        return ExportNormalizedPrefab(modelPath, prefabName, prefabPath, overrideMaterial: fishMat, upgradeEmbeddedMaterials: false);
    }

    // ── 2. CursedLake PSX Low-Poly Fish Pack ─────────────────────────────────
    private static bool ProcessPsxPackFish(string modelPath, bool forceRebuild)
    {
        string fileStem = Path.GetFileNameWithoutExtension(modelPath);
        string cleanKey = CleanAssetKey(fileStem); // Barracuda, Carp, Catfish, Clownfish, Perch, Rainbow_Trout, Salmon, Tuna
        string prefabName = $"PSX_{cleanKey}";
        string prefabPath = $"{ResourcesFishRoot}/{prefabName}.prefab";
        string matPath = $"{ResourcesFishMatsRoot}/{prefabName}_Mat.mat";

        if (!forceRebuild && AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
        {
            return false;
        }

        ConfigureModelImporter(modelPath);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PsxPackFolder}/textures/{fileStem}.png")
                        ?? FindBestTexture(PsxPackFolder, fileStem);
        ConfigureTexture(tex);

        Material mat = CreateOrUpdateTexturedMaterial(matPath, prefabName + "_Mat", tex, smoothness: 0.52f, metallic: 0.12f);
        return ExportNormalizedPrefab(modelPath, prefabName, prefabPath, overrideMaterial: mat, upgradeEmbeddedMaterials: false);
    }

    // ── 3. Quaternius Animated Fish Pack (multi-material rigged meshes) ──────
    private static bool ProcessQuaterniusFish(string modelPath, bool forceRebuild)
    {
        string fileStem = Path.GetFileNameWithoutExtension(modelPath);
        string cleanKey = CleanAssetKey(fileStem); // Shark, Whale, MantaRay, Dolphin, Fish1, Fish2, Fish3
        string prefabName = $"Q_{cleanKey}";
        string prefabPath = $"{ResourcesFishRoot}/{prefabName}.prefab";

        if (!forceRebuild && AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
        {
            return false;
        }

        ConfigureModelImporter(modelPath);
        return ExportNormalizedPrefab(modelPath, prefabName, prefabPath, overrideMaterial: null, upgradeEmbeddedMaterials: true);
    }

    // ── 4. Pixit3D Undersea Collection Prefabs ───────────────────────────────
    private static int ProcessPixitUnderseaPrefabs(bool forceRebuild)
    {
        if (!AssetDatabase.IsValidFolder(PixitPrefabsFolder)) return 0;

        (string sourceFile, string outKey)[] targets =
        {
            ("Cuttlefish_Rigged_Unity.prefab", "Pixit_Cuttlefish"),
            ("Octopus_Rigged_Unity.prefab", "Pixit_Octopus"),
            ("BabyPutterfish_Rigged_Unity.prefab", "Pixit_Puffer"),
            ("Seahorse_Rigged_Unity.prefab", "Pixit_Seahorse")
        };

        int count = 0;
        foreach (var item in targets)
        {
            string srcPath = $"{PixitPrefabsFolder}/{item.sourceFile}";
            string outPath = $"{ResourcesFishRoot}/{item.outKey}.prefab";
            if (!forceRebuild && AssetDatabase.LoadAssetAtPath<GameObject>(outPath) != null) continue;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(srcPath) == null) continue;

            if (ExportNormalizedPrefab(srcPath, item.outKey, outPath, overrideMaterial: null, upgradeEmbeddedMaterials: true))
            {
                count++;
            }
        }
        return count;
    }

    private static bool ExportNormalizedPrefab(
        string sourceAssetPath,
        string prefabName,
        string outPrefabPath,
        Material overrideMaterial,
        bool upgradeEmbeddedMaterials)
    {
        GameObject sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(sourceAssetPath);
        if (sourceAsset == null) return false;

        GameObject root = new GameObject(prefabName);
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(sourceAsset);
        if (inst == null)
        {
            UnityEngine.Object.DestroyImmediate(root);
            return false;
        }

        inst.transform.SetParent(root.transform, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        // Hide LOD1 if LOD0 exists so meshes never z-fight
        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
        bool hasLod0 = false;
        foreach (Renderer r in renderers)
        {
            if (r != null && r.name.IndexOf("LOD0", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasLod0 = true;
                break;
            }
        }

        int matSlotCounter = 0;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (hasLod0 && r.name.IndexOf("LOD1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.gameObject.SetActive(false);
                continue;
            }

            if (r is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
            }

            if (overrideMaterial != null)
            {
                int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                Material[] mats = new Material[count];
                for (int i = 0; i < count; i++) mats[i] = overrideMaterial;
                r.sharedMaterials = mats;
            }
            else if (upgradeEmbeddedMaterials)
            {
                Material[] srcMats = r.sharedMaterials;
                if (srcMats != null && srcMats.Length > 0)
                {
                    Material[] upgraded = new Material[srcMats.Length];
                    for (int i = 0; i < srcMats.Length; i++)
                    {
                        upgraded[i] = CloneOrUpgradeToUrpLitAsset(srcMats[i], $"{prefabName}_M{matSlotCounter++}");
                    }
                    r.sharedMaterials = upgraded;
                }
            }
        }

        // Strip any stray colliders, cameras, lights, or audio listeners from imported packs
        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        foreach (Camera cam in inst.GetComponentsInChildren<Camera>(true)) UnityEngine.Object.DestroyImmediate(cam);
        foreach (Light l in inst.GetComponentsInChildren<Light>(true)) UnityEngine.Object.DestroyImmediate(l);
        foreach (AudioListener al in inst.GetComponentsInChildren<AudioListener>(true)) UnityEngine.Object.DestroyImmediate(al);

        PrefabUtility.SaveAsPrefabAsset(root, outPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return true;
    }

    private static Material CloneOrUpgradeToUrpLitAsset(Material src, string assetStem)
    {
        Shader litShader = GetDefaultLitShader();
        string matPath = $"{ResourcesFishMatsRoot}/{assetStem}.mat";

        // Keep already-URP valid project materials as-is if they already have textures and correct shader
        if (src != null && src.shader != null && litShader != null && src.shader == litShader)
        {
            return src;
        }

        Material dst = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool created = false;
        if (dst == null)
        {
            dst = new Material(litShader) { name = assetStem };
            created = true;
        }
        else if (dst.shader != litShader)
        {
            dst.shader = litShader;
        }

        Color col = Color.white;
        Texture mainTex = null;
        if (src != null)
        {
            if (src.HasProperty("_BaseColor")) col = src.GetColor("_BaseColor");
            else if (src.HasProperty("_Color")) col = src.GetColor("_Color");

            if (src.HasProperty("_BaseMap")) mainTex = src.GetTexture("_BaseMap");
            if (mainTex == null && src.HasProperty("_MainTex")) mainTex = src.GetTexture("_MainTex");
            if (mainTex == null) mainTex = src.mainTexture;
        }

        // Slightly unify brightness so bright low-poly colors fit Blackwater's moody lighting
        col.a = 1f;
        if (dst.HasProperty("_BaseColor")) dst.SetColor("_BaseColor", col);
        if (dst.HasProperty("_Color")) dst.SetColor("_Color", col);
        if (mainTex != null)
        {
            dst.mainTexture = mainTex;
            if (dst.HasProperty("_BaseMap")) dst.SetTexture("_BaseMap", mainTex);
        }
        if (dst.HasProperty("_Metallic")) dst.SetFloat("_Metallic", 0.10f);
        if (dst.HasProperty("_Smoothness")) dst.SetFloat("_Smoothness", 0.56f);
        if (dst.HasProperty("_Glossiness")) dst.SetFloat("_Glossiness", 0.56f);

        if (created) AssetDatabase.CreateAsset(dst, matPath);
        else EditorUtility.SetDirty(dst);
        return dst;
    }

    private static void ConfigureModelImporter(string modelPath)
    {
        ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null) return;

        bool dirty = false;
        if (!importer.isReadable)
        {
            importer.isReadable = true;
            dirty = true;
        }
        if (importer.addCollider)
        {
            importer.addCollider = false;
            dirty = true;
        }
        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            dirty = true;
        }
        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    private static void ConfigureTexture(Texture2D tex)
    {
        if (tex == null) return;
        string texPath = AssetDatabase.GetAssetPath(tex);
        TextureImporter texImp = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (texImp == null) return;

        bool dirty = false;
        if (!texImp.sRGBTexture)
        {
            texImp.sRGBTexture = true;
            dirty = true;
        }
        if (texImp.wrapMode != TextureWrapMode.Clamp)
        {
            texImp.wrapMode = TextureWrapMode.Clamp;
            dirty = true;
        }
        if (dirty) texImp.SaveAndReimport();
    }

    private static Material CreateOrUpdateTexturedMaterial(
        string assetPath,
        string matName,
        Texture2D baseColorTex,
        float smoothness,
        float metallic)
    {
        Shader litShader = GetDefaultLitShader();
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        bool created = false;
        if (mat == null)
        {
            mat = new Material(litShader) { name = matName };
            created = true;
        }
        else if (mat.shader != litShader)
        {
            mat.shader = litShader;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (baseColorTex != null)
        {
            mat.mainTexture = baseColorTex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseColorTex);
        }
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);

        if (created) AssetDatabase.CreateAsset(mat, assetPath);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Texture2D FindBestTexture(string modelFolder, string nameHint)
    {
        string[] searchFolders = AssetDatabase.IsValidFolder(modelFolder + "/textures")
            ? new[] { modelFolder + "/textures", modelFolder }
            : new[] { modelFolder };

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", searchFolders);
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileName = Path.GetFileNameWithoutExtension(path);
            if (fileName.IndexOf("ORM", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (fileName.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (string.IsNullOrEmpty(nameHint) || fileName.IndexOf(nameHint, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null) return tex;
            }
        }
        return null;
    }

    private static string ExtractSpeciesKey(string fileStem, string folder)
    {
        if (fileStem.StartsWith("DL3D_Fish_", StringComparison.OrdinalIgnoreCase))
            return CleanAssetKey(fileStem.Substring("DL3D_Fish_".Length));
        if (fileStem.StartsWith("DL3D_Mythic_", StringComparison.OrdinalIgnoreCase))
            return CleanAssetKey(fileStem.Substring("DL3D_Mythic_".Length));

        string dirName = Path.GetFileName(folder.TrimEnd('/'));
        return CleanAssetKey(string.IsNullOrEmpty(dirName) ? fileStem : dirName);
    }

    private static string CleanAssetKey(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Fish";
        return raw.Replace(" ", "").Replace("-", "_").Trim();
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
}
#endif
