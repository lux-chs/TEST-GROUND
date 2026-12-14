using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds the 4 distinct Blackwater Harbor NPCs so every NPC has its own unique
/// prefab silhouette, attire, props (reusing existing weapon/bullet assets), and role.
/// </summary>
public static class BlackwaterNpcFactory
{
    public const string BarnabyPrefabName = "NPC_Barnaby_Shopkeeper";
    public const string RustyPetePrefabName = "NPC_RustyPete_Gunsmith";
    public const string SisterMaraPrefabName = "NPC_SisterMara_Lighthouse";
    public const string BoyOnPierPrefabName = "NPC_BoyOnPier";
    public const string ForemanVancePrefabName = "NPC_ForemanVance_QuestGiver";

    private const string CharactersModelFolder = "Assets/Deadweight/Models/Characters";
    private const string CharactersMaterialFolder = "Assets/Deadweight/Materials/Characters";
    private const string NpcIdleControllerPath = "Assets/Deadweight/Animations/NPC_Idle.controller";

    public static string GetPrefabName(HarborNPC.NPCRole role)
    {
        return role switch
        {
            HarborNPC.NPCRole.Barnaby_Shopkeeper => BarnabyPrefabName,
            HarborNPC.NPCRole.RustyPete_Gunsmith => RustyPetePrefabName,
            HarborNPC.NPCRole.SisterMara_Lighthouse => SisterMaraPrefabName,
            HarborNPC.NPCRole.BoyOnPier => BoyOnPierPrefabName,
            HarborNPC.NPCRole.ForemanVance_QuestGiver => ForemanVancePrefabName,
            _ => BarnabyPrefabName
        };
    }

    public static string GetPrefabAssetPath(HarborNPC.NPCRole role)
    {
        return $"Assets/Deadweight/Prefabs/{GetPrefabName(role)}.prefab";
    }

    /// <summary>
    /// Instantiates the NPC's dedicated prefab if present, or builds its unique hierarchy cleanly.
    /// </summary>
    public static GameObject SpawnNpc(HarborNPC.NPCRole role, Vector3 position, Quaternion rotation)
    {
        GameObject spawned = null;

#if UNITY_EDITOR
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GetPrefabAssetPath(role));
        if (prefab != null)
        {
            spawned = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            spawned.transform.SetPositionAndRotation(position, rotation);
            return spawned;
        }
#endif
        GameObject resPrefab = Resources.Load<GameObject>($"NPCs/{GetPrefabName(role)}");
        if (resPrefab != null)
        {
            spawned = Object.Instantiate(resPrefab, position, rotation);
            spawned.name = GetPrefabName(role);
            return spawned;
        }

        spawned = BuildNpcHierarchy(role);
        spawned.transform.SetPositionAndRotation(position, rotation);
        return spawned;
    }

    /// <summary>
    /// Constructs a distinct visual & functional GameObject for each of the 4 NPCs.
    /// </summary>
    public static GameObject BuildNpcHierarchy(HarborNPC.NPCRole role)
    {
        return role switch
        {
            HarborNPC.NPCRole.Barnaby_Shopkeeper => BuildBarnaby(),
            HarborNPC.NPCRole.RustyPete_Gunsmith => BuildRustyPete(),
            HarborNPC.NPCRole.SisterMara_Lighthouse => BuildSisterMara(),
            HarborNPC.NPCRole.BoyOnPier => BuildBoyOnPier(),
            HarborNPC.NPCRole.ForemanVance_QuestGiver => BuildForemanVance(),
            _ => BuildBarnaby()
        };
    }

    private static GameObject BuildBarnaby()
    {
        GameObject root = new GameObject(BarnabyPrefabName);

        bool attachedModel = TryAttachCharacterModel(
            root.transform,
            $"{CharactersModelFolder}/Barnaby.fbx",
            $"{CharactersMaterialFolder}/Mat_Barnaby.mat",
            attachIdleAnimator: true);

        if (!attachedModel)
        {
            // Fallback primitive body if FBX model has not been imported yet
            CreatePart("Torso_Coat", PrimitiveType.Capsule, root.transform, new Vector3(0f, 0.98f, 0f), new Vector3(0.86f, 0.96f, 0.78f), new Color(0.14f, 0.22f, 0.30f));
            CreatePart("Apron", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.88f, 0.36f), new Vector3(0.58f, 0.92f, 0.14f), new Color(0.80f, 0.78f, 0.72f));
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.98f, 0f), new Vector3(0.46f, 0.48f, 0.46f), new Color(0.84f, 0.69f, 0.58f));
            CreatePart("Beard", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.80f, 0.19f), new Vector3(0.32f, 0.24f, 0.18f), new Color(0.42f, 0.38f, 0.34f));
            CreatePart("SailorCap_Crown", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.22f, 0f), new Vector3(0.50f, 0.10f, 0.50f), new Color(0.10f, 0.14f, 0.20f));
            CreatePart("SailorCap_Brim", PrimitiveType.Cube, root.transform, new Vector3(0f, 2.15f, 0.22f), new Vector3(0.44f, 0.05f, 0.24f), new Color(0.08f, 0.10f, 0.14f));
        }

        // Barnaby stands inside his own enterable store — do not attach a legacy outdoor stall to his body
        ConfigureNpcComponents(root, HarborNPC.NPCRole.Barnaby_Shopkeeper, "BARNABY\n<size=65%>Shopkeeper — Fish, Pills & Perks</size>", new Vector3(0f, 1.1f, 0.6f), new Vector3(3.4f, 2.4f, 3.4f), attachedModel ? 2.18f : 2.75f);
        root.AddComponent<FishmongerNPC>();
        return root;
    }

    private static GameObject BuildRustyPete()
    {
        GameObject root = new GameObject(RustyPetePrefabName);

        bool attachedModel = TryAttachCharacterModel(
            root.transform,
            $"{CharactersModelFolder}/RustyPete.fbx",
            $"{CharactersMaterialFolder}/Mat_RustyPete.mat",
            attachIdleAnimator: true);

        if (!attachedModel)
        {
            CreatePart("Torso_Shirt", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.02f, 0f), new Vector3(0.82f, 1.02f, 0.72f), new Color(0.22f, 0.20f, 0.18f));
            CreatePart("LeatherApron", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.90f, 0.32f), new Vector3(0.62f, 0.96f, 0.16f), new Color(0.44f, 0.25f, 0.12f));
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.04f, 0f), new Vector3(0.44f, 0.46f, 0.44f), new Color(0.76f, 0.60f, 0.48f));
            CreatePart("Goggles_Band", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.12f, 0f), new Vector3(0.47f, 0.06f, 0.47f), new Color(0.15f, 0.14f, 0.13f));
            CreatePart("Goggles_LensL", PrimitiveType.Cylinder, root.transform, new Vector3(-0.11f, 2.12f, 0.22f), new Vector3(0.13f, 0.06f, 0.13f), new Color(0.75f, 0.58f, 0.22f), Quaternion.Euler(90f, 0f, 0f));
            CreatePart("Goggles_LensR", PrimitiveType.Cylinder, root.transform, new Vector3(0.11f, 2.12f, 0.22f), new Vector3(0.13f, 0.06f, 0.13f), new Color(0.75f, 0.58f, 0.22f), Quaternion.Euler(90f, 0f, 0f));
        }

        // Rusty Pete stands inside his own enterable gunsmith shop — do not attach a legacy outdoor workbench to his body
        ConfigureNpcComponents(root, HarborNPC.NPCRole.RustyPete_Gunsmith, "RUSTY PETE\n<size=65%>Gunsmith — Day 3 Rifle & Upgrades</size>", new Vector3(0f, 1.1f, 0.6f), new Vector3(3.4f, 2.4f, 3.4f), attachedModel ? 2.18f : 2.75f);
        return root;
    }

    private static GameObject BuildSisterMara()
    {
        GameObject root = new GameObject(SisterMaraPrefabName);

        bool attachedModel = TryAttachCharacterModel(
            root.transform,
            $"{CharactersModelFolder}/SisterMara.fbx",
            $"{CharactersMaterialFolder}/Mat_SisterMara.mat",
            attachIdleAnimator: false);

        if (!attachedModel)
        {
            CreatePart("Robe", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.88f, 0f), new Vector3(0.76f, 0.88f, 0.76f), new Color(0.12f, 0.14f, 0.22f));
            CreatePart("Shawl", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(0.68f, 0.46f, 0.68f), new Color(0.78f, 0.80f, 0.84f));
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.02f, 0f), new Vector3(0.40f, 0.42f, 0.40f), new Color(0.86f, 0.76f, 0.68f));
            CreatePart("Hood", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.06f, -0.05f), new Vector3(0.48f, 0.48f, 0.48f), new Color(0.15f, 0.18f, 0.26f));
        }

        // Keep Sister Mara clean (no attached primitive staff/lantern prop on the NPC root)
        ConfigureNpcComponents(root, HarborNPC.NPCRole.SisterMara_Lighthouse, "SISTER MARA\n<size=65%>Lighthouse — Spotlight & Blessing</size>", new Vector3(0f, 1.1f, 0.3f), new Vector3(3.2f, 2.4f, 3.2f), attachedModel ? 2.25f : 2.75f);
        return root;
    }

    private static GameObject BuildBoyOnPier()
    {
        GameObject root = new GameObject(BoyOnPierPrefabName);

        bool attachedModel = TryAttachCharacterModel(
            root.transform,
            $"{CharactersModelFolder}/BoyOnPier.fbx",
            $"{CharactersMaterialFolder}/Mat_BoyOnPier.mat",
            attachIdleAnimator: true);

        if (!attachedModel)
        {
            CreatePart("Raincoat_Body", PrimitiveType.Capsule, root.transform, new Vector3(0f, 0.68f, 0f), new Vector3(0.52f, 0.62f, 0.48f), new Color(0.92f, 0.76f, 0.10f));
            CreatePart("Boot_L", PrimitiveType.Cylinder, root.transform, new Vector3(-0.13f, 0.16f, 0f), new Vector3(0.16f, 0.16f, 0.18f), new Color(0.14f, 0.15f, 0.16f));
            CreatePart("Boot_R", PrimitiveType.Cylinder, root.transform, new Vector3(0.13f, 0.16f, 0f), new Vector3(0.16f, 0.16f, 0.18f), new Color(0.14f, 0.15f, 0.16f));
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.38f, 0.02f), new Vector3(0.34f, 0.36f, 0.34f), new Color(0.84f, 0.74f, 0.66f));
            CreatePart("YellowRainHood", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.42f, -0.04f), new Vector3(0.42f, 0.42f, 0.42f), new Color(0.95f, 0.78f, 0.08f));
        }

        ConfigureNpcComponents(root, HarborNPC.NPCRole.BoyOnPier, "BOY ON THE PIER\n<size=65%>Watcher on the Dock</size>", new Vector3(0f, 0.85f, 0f), new Vector3(2.8f, 2.0f, 2.8f), attachedModel ? 1.80f : 2.0f);
        return root;
    }

    private static GameObject BuildForemanVance()
    {
        GameObject root = new GameObject(ForemanVancePrefabName);

        bool attachedModel = TryAttachCharacterModel(
            root.transform,
            $"{CharactersModelFolder}/ForemanVance.fbx",
            $"{CharactersMaterialFolder}/Mat_ForemanVance.mat",
            attachIdleAnimator: true);

        if (!attachedModel)
        {
            CreatePart("CaptainsCoat", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.02f, 0f), new Vector3(0.84f, 1.04f, 0.76f), new Color(0.11f, 0.16f, 0.18f));
            CreatePart("CoatCollar", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.72f, 0f), new Vector3(0.56f, 0.14f, 0.54f), new Color(0.08f, 0.12f, 0.14f));
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.05f, 0f), new Vector3(0.44f, 0.46f, 0.44f), new Color(0.80f, 0.66f, 0.56f));
            CreatePart("Mustache", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.94f, 0.21f), new Vector3(0.24f, 0.06f, 0.08f), new Color(0.32f, 0.30f, 0.28f));
            CreatePart("CaptainCap_Crown", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.28f, 0f), new Vector3(0.52f, 0.09f, 0.52f), new Color(0.09f, 0.12f, 0.17f));
            CreatePart("CaptainCap_Band", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.21f, 0f), new Vector3(0.48f, 0.04f, 0.48f), new Color(0.76f, 0.62f, 0.24f));
            CreatePart("CaptainCap_Visor", PrimitiveType.Cube, root.transform, new Vector3(0f, 2.19f, 0.23f), new Vector3(0.42f, 0.04f, 0.24f), new Color(0.06f, 0.07f, 0.09f));
            CreatePart("Clipboard_Board", PrimitiveType.Cube, root.transform, new Vector3(-0.46f, 1.18f, 0.34f), new Vector3(0.28f, 0.38f, 0.04f), new Color(0.42f, 0.27f, 0.14f), Quaternion.Euler(22f, -20f, 8f));
            CreatePart("Clipboard_Paper", PrimitiveType.Cube, root.transform, new Vector3(-0.45f, 1.19f, 0.365f), new Vector3(0.22f, 0.30f, 0.015f), new Color(0.90f, 0.88f, 0.82f), Quaternion.Euler(22f, -20f, 8f));
        }

        // Keep Foreman Vance clean (no attached primitive barrel/lantern prop on the NPC root)
        ConfigureNpcComponents(root, HarborNPC.NPCRole.ForemanVance_QuestGiver, "FOREMAN VANCE\n<size=65%>Harbor Master — Daily Quest</size>", new Vector3(0f, 1.1f, 0.4f), new Vector3(3.6f, 2.4f, 3.6f), attachedModel ? 2.22f : 2.75f);
        return root;
    }

    private static bool TryAttachCharacterModel(Transform parent, string fbxAssetPath, string materialAssetPath, bool attachIdleAnimator)
    {
#if UNITY_EDITOR
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxAssetPath);
        if (modelAsset == null) return false;

        GameObject modelInstance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, parent);
        if (modelInstance == null)
        {
            modelInstance = Object.Instantiate(modelAsset, parent);
        }

        modelInstance.name = "CharacterModel";
        modelInstance.transform.localPosition = Vector3.zero;
        // Preserve imported root rotation/scale on single-mesh FBX exports (e.g. SisterMara.fbx: -90 X, 100x cm->m scale)
        modelInstance.transform.localRotation = modelAsset.transform.localRotation;
        modelInstance.transform.localScale = modelAsset.transform.localScale;

        // Strip or disable any embedded colliders/rigidbodies/cameras/lights so NPC triggers stay clean
        foreach (Collider c in modelInstance.GetComponentsInChildren<Collider>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(c)) Object.DestroyImmediate(c);
            else c.enabled = false;
        }
        foreach (Rigidbody rb in modelInstance.GetComponentsInChildren<Rigidbody>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(rb)) Object.DestroyImmediate(rb);
        }
        foreach (Camera cam in modelInstance.GetComponentsInChildren<Camera>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(cam)) Object.DestroyImmediate(cam);
            else cam.enabled = false;
        }
        foreach (Light l in modelInstance.GetComponentsInChildren<Light>(true))
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(l)) Object.DestroyImmediate(l);
            else l.enabled = false;
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(materialAssetPath);
        if (mat != null)
        {
            foreach (Renderer r in modelInstance.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                Material[] mats = new Material[count];
                for (int i = 0; i < count; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }

        if (attachIdleAnimator)
        {
            Animator anim = modelInstance.GetComponent<Animator>();
            if (anim == null) anim = modelInstance.AddComponent<Animator>();
            RuntimeAnimatorController idleCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(NpcIdleControllerPath);
            if (idleCtrl != null) anim.runtimeAnimatorController = idleCtrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        return true;
#else
        return false;
#endif
    }

    private static void ConfigureNpcComponents(GameObject root, HarborNPC.NPCRole role, string labelText, Vector3 triggerCenter, Vector3 triggerSize, float nameplateHeight = 2.75f)
    {
        BoxCollider trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = triggerCenter;
        trigger.size = triggerSize;

        // Solid physical body collider on a child object so the player cannot walk through the NPC
        // while keeping the root BoxCollider strictly as the [E] interaction trigger.
        EnsureSolidBodyColliderOnNpc(root.transform, role);

        HarborNPC npc = root.AddComponent<HarborNPC>();
        npc.role = role;
    }

    /// <summary>
    /// Repairs single-mesh Blender FBX NPC models (such as SisterMara.fbx) whose imported root
    /// scale (100,100,100) and -90° X upright rotation were previously overwritten to (1,1,1) / identity
    /// in saved prefabs—shrinking them 100x (~1.8 cm) and laying them flat on the ground.
    /// </summary>
    public static void EnsureNpcModelScaleAndOrientation(Transform npcRoot, HarborNPC.NPCRole role)
    {
        if (npcRoot == null) return;
        Transform model = npcRoot.Find("CharacterModel");
        if (model == null) return;

        if (!model.gameObject.activeSelf)
        {
            model.gameObject.SetActive(true);
        }

        // Single-mesh / static Blender FBX (MeshFilter on CharacterModel or its child, no SkinnedMeshRenderer)
        SkinnedMeshRenderer smr = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        MeshFilter targetMf = model.GetComponent<MeshFilter>() ?? (smr == null ? model.GetComponentInChildren<MeshFilter>(true) : null);
        MeshRenderer targetMr = targetMf != null ? targetMf.GetComponent<MeshRenderer>() : null;
        if (targetMf != null && targetMf.sharedMesh != null)
        {
            Transform meshTf = targetMf.transform;
            if (targetMr != null && !targetMr.enabled) targetMr.enabled = true;

            Vector3 meshSize = targetMf.sharedMesh.bounds.size;
            float rawTallAxis = Mathf.Max(meshSize.y, meshSize.z);
            float desiredHeight = role == HarborNPC.NPCRole.BoyOnPier ? 1.28f : 1.78f;

            // Detect Z-up Blender mesh whose -90° X upright rotation was wiped to identity
            bool needsUprightFix = meshSize.z > meshSize.y * 1.6f
                                   && Quaternion.Angle(meshTf.localRotation, Quaternion.identity) < 25f;
            if (needsUprightFix)
            {
                meshTf.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            }

            // Detect 100x shrunk mesh (e.g., 0.0178m tall instead of 1.78m)
            float currentWorldHeight = targetMr != null ? targetMr.bounds.size.y : (rawTallAxis * meshTf.lossyScale.y);
            if (rawTallAxis > 0.0001f && (currentWorldHeight < desiredHeight * 0.35f || currentWorldHeight > desiredHeight * 3.0f))
            {
                float neededScale = desiredHeight / rawTallAxis;
                meshTf.localScale = Vector3.one * neededScale;
            }

            // Build a proper rigged skeleton & live clasped-hands idle animation on Sister Mara
            // (eliminating her frozen T-pose with lowered arms, softly clasped hands, gentle breathing & subtle head/torso sway)
            if (Application.isPlaying && role == HarborNPC.NPCRole.SisterMara_Lighthouse)
            {
                EnsureSisterMaraRiggedIdle(npcRoot, targetMf, targetMr);
            }

            model.localPosition = Vector3.zero;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(meshTf);
                if (PrefabUtility.IsPartOfPrefabInstance(meshTf))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(meshTf);
                }
            }
#endif
        }

        // Guarantee all character renderers are enabled
        Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null) continue;
            if (!(rends[i] is MeshRenderer) && !(rends[i] is SkinnedMeshRenderer)) continue;
            if (!rends[i].gameObject.activeSelf) rends[i].gameObject.SetActive(true);
            if (!rends[i].enabled) rends[i].enabled = true;
        }
    }

    private static void EnsureSisterMaraRiggedIdle(Transform npcRoot, MeshFilter mf, MeshRenderer mr)
    {
        if (npcRoot == null || mf == null || mr == null || mf.sharedMesh == null) return;
        Transform meshTf = mf.transform;
        if (meshTf.GetComponent<SisterMaraIdleAnimator>() != null) return;

        Mesh src = mf.sharedMesh;
        if (!src.isReadable)
        {
            // Fallback gentle root sway if mesh wasn't readable in a custom build
            SisterMaraIdleAnimator fallbackAnim = meshTf.gameObject.AddComponent<SisterMaraIdleAnimator>();
            fallbackAnim.InitializeFallback(meshTf);
            return;
        }

        Vector3[] verts = src.vertices;
        if (verts == null || verts.Length < 24) return;

        // Determine exact mesh-local Up, Forward, and Right axes from live npcRoot orientation
        // (automatically handles Z-up Blender FBX rotated -90 X AND Y-up FBX identically!)
        Vector3 localUp = meshTf.InverseTransformDirection(npcRoot.up).normalized;
        Vector3 localFwd = meshTf.InverseTransformDirection(npcRoot.forward).normalized;
        Vector3 localRight = Vector3.Cross(localUp, localFwd).normalized;
        if (localRight.sqrMagnitude < 0.01f) localRight = Vector3.right;
        localFwd = Vector3.Cross(localRight, localUp).normalized;

        // Project all vertices into (right, up, fwd) coordinates relative to mesh center
        Vector3 center = src.bounds.center;
        float minU = float.MaxValue, maxU = float.MinValue;
        float minR = float.MaxValue, maxR = float.MinValue;
        float[] projR = new float[verts.Length];
        float[] projU = new float[verts.Length];
        float[] projF = new float[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 d = verts[i] - center;
            float r = Vector3.Dot(d, localRight);
            float u = Vector3.Dot(d, localUp);
            float f = Vector3.Dot(d, localFwd);
            projR[i] = r;
            projU[i] = u;
            projF[i] = f;
            if (u < minU) minU = u;
            if (u > maxU) maxU = u;
            if (r < minR) minR = r;
            if (r > maxR) maxR = r;
        }

        float h = maxU - minU;
        if (h <= 0.0001f) return;

        // Compute average arm elevation & center-forward offset in the upper torso
        float armU = minU + 0.745f * h;
        float armF = 0f;
        int armSamples = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            float uf = (projU[i] - minU) / h;
            float absRf = Mathf.Abs(projR[i]) / h;
            if (absRf > 0.16f && uf > 0.62f && uf < 0.84f)
            {
                armU += projU[i];
                armF += projF[i];
                armSamples++;
            }
        }
        if (armSamples > 0)
        {
            armU = (armU - (minU + 0.745f * h)) / armSamples;
            armF /= armSamples;
        }

        // Convert (r, u, f) -> mesh-local 3D point
        Vector3 Pt(float r, float u, float f) => center + localRight * r + localUp * u + localFwd * f;
        Quaternion boneBasis = Quaternion.LookRotation(localFwd, localUp);

        // Build 9-bone articulated humanoid rig parented under meshTf:
        // 0:Hips, 1:Spine, 2:Chest, 3:Neck, 4:Head, 5:LeftUpperArm, 6:LeftForearm, 7:RightUpperArm, 8:RightForearm
        Transform CreateBone(string name, Transform parent, Vector3 localInMeshPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (parent == meshTf)
            {
                go.transform.localPosition = localInMeshPos;
                go.transform.localRotation = boneBasis;
            }
            else
            {
                go.transform.position = meshTf.TransformPoint(localInMeshPos);
                go.transform.rotation = meshTf.rotation * boneBasis;
            }
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        float shoulderR = 0.112f * h;
        float elbowR = 0.245f * h;

        Transform bHips = CreateBone("MaraRig_Hips", meshTf, Pt(0f, minU + 0.48f * h, 0f));
        Transform bSpine = CreateBone("MaraRig_Spine", bHips, Pt(0f, minU + 0.57f * h, 0f));
        Transform bChest = CreateBone("MaraRig_Chest", bSpine, Pt(0f, minU + 0.69f * h, 0f));
        Transform bNeck = CreateBone("MaraRig_Neck", bChest, Pt(0f, minU + 0.805f * h, 0f));
        Transform bHead = CreateBone("MaraRig_Head", bNeck, Pt(0f, minU + 0.855f * h, 0f));

        Transform bLeftUpper = CreateBone("MaraRig_LeftUpperArm", bChest, Pt(-shoulderR, armU, armF));
        Transform bLeftFore = CreateBone("MaraRig_LeftForearm", bLeftUpper, Pt(-elbowR, armU, armF));
        Transform bRightUpper = CreateBone("MaraRig_RightUpperArm", bChest, Pt(shoulderR, armU, armF));
        Transform bRightFore = CreateBone("MaraRig_RightForearm", bRightUpper, Pt(elbowR, armU, armF));

        Transform[] bones = { bHips, bSpine, bChest, bNeck, bHead, bLeftUpper, bLeftFore, bRightUpper, bRightFore };
        Matrix4x4[] bindPoses = new Matrix4x4[bones.Length];
        for (int b = 0; b < bones.Length; b++)
        {
            bindPoses[b] = bones[b].worldToLocalMatrix * meshTf.localToWorldMatrix;
        }

        // Smooth skinning weights per vertex (feet/skirt solidly anchored on Hips; smooth shoulder, elbow, torso & neck blends)
        BoneWeight[] weights = new BoneWeight[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            float uf = (projU[i] - minU) / h;
            float rf = projR[i] / h;
            float absRf = Mathf.Abs(rf);

            BoneWeight bw = new BoneWeight();

            // Check outstretched T-pose arms first (left or right of shoulders in upper-body band)
            if (absRf > 0.100f && uf >= 0.50f && uf <= 0.84f)
            {
                int upperIdx = rf < 0f ? 5 : 7;
                int foreIdx = rf < 0f ? 6 : 8;

                // Soft vertical falloff so robe skirts below arms stay smoothly anchored on torso
                float vertMask = Mathf.SmoothStep(0.50f, 0.60f, uf) * (1f - Mathf.SmoothStep(0.79f, 0.84f, uf));
                float armMask = Mathf.SmoothStep(0.100f, 0.148f, absRf) * vertMask;

                if (armMask <= 0.001f)
                {
                    // Treat as torso
                    float chestW = Mathf.SmoothStep(0.54f, 0.70f, uf);
                    bw.boneIndex0 = 2; bw.weight0 = chestW;
                    bw.boneIndex1 = 1; bw.weight1 = 1f - chestW;
                }
                else
                {
                    float foreFrac = Mathf.SmoothStep(0.215f, 0.275f, absRf);
                    float wFore = armMask * foreFrac;
                    float wUpper = armMask * (1f - foreFrac);
                    float wChest = 1f - armMask;

                    bw.boneIndex0 = foreIdx; bw.weight0 = wFore;
                    bw.boneIndex1 = upperIdx; bw.weight1 = wUpper;
                    bw.boneIndex2 = 2; bw.weight2 = wChest;
                }
            }
            else if (uf >= 0.79f)
            {
                // Neck & Head region
                float headW = Mathf.SmoothStep(0.81f, 0.865f, uf);
                float neckW = (1f - headW) * Mathf.SmoothStep(0.79f, 0.815f, uf);
                float chestW = Mathf.Max(0f, 1f - headW - neckW);
                bw.boneIndex0 = 4; bw.weight0 = headW;
                bw.boneIndex1 = 3; bw.weight1 = neckW;
                bw.boneIndex2 = 2; bw.weight2 = chestW;
            }
            else if (uf >= 0.50f)
            {
                // Upper torso: smooth Hips -> Spine -> Chest
                float spineT = Mathf.SmoothStep(0.50f, 0.62f, uf);
                float chestT = Mathf.SmoothStep(0.62f, 0.74f, uf);
                float wChest = chestT;
                float wSpine = spineT * (1f - chestT);
                float wHips = Mathf.Max(0f, 1f - wChest - wSpine);
                bw.boneIndex0 = 2; bw.weight0 = wChest;
                bw.boneIndex1 = 1; bw.weight1 = wSpine;
                bw.boneIndex2 = 0; bw.weight2 = wHips;
            }
            else
            {
                // Lower robe & feet solidly grounded on Hips (zero sliding!)
                bw.boneIndex0 = 0;
                bw.weight0 = 1f;
            }

            float sum = bw.weight0 + bw.weight1 + bw.weight2 + bw.weight3;
            if (sum > 0.0001f)
            {
                bw.weight0 /= sum;
                bw.weight1 /= sum;
                bw.weight2 /= sum;
                bw.weight3 /= sum;
            }
            else
            {
                bw.boneIndex0 = 0;
                bw.weight0 = 1f;
            }
            weights[i] = bw;
        }

        Mesh riggedMesh = Object.Instantiate(src);
        riggedMesh.name = src.name + "_RiggedIdle";
        riggedMesh.boneWeights = weights;
        riggedMesh.bindposes = bindPoses;

        Material[] mats = mr.sharedMaterials;
        mr.enabled = false;

        SkinnedMeshRenderer smr = meshTf.GetComponent<SkinnedMeshRenderer>();
        if (smr == null) smr = meshTf.gameObject.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = riggedMesh;
        smr.sharedMaterials = mats;
        smr.bones = bones;
        smr.rootBone = bHips;
        smr.updateWhenOffscreen = true;
        smr.localBounds = riggedMesh.bounds;

        SisterMaraIdleAnimator anim = meshTf.gameObject.AddComponent<SisterMaraIdleAnimator>();
        anim.InitializeRig(bSpine, bChest, bNeck, bHead, bLeftUpper, bLeftFore, bRightUpper, bRightFore);
    }

    public static void EnsureSolidBodyColliderOnNpc(Transform npcRoot, HarborNPC.NPCRole role)
    {
        if (npcRoot == null) return;
        Transform existing = npcRoot.Find("NpcBodyCollider");
        GameObject bodyColObj = existing != null ? existing.gameObject : new GameObject("NpcBodyCollider");
        if (existing == null)
        {
            bodyColObj.transform.SetParent(npcRoot, false);
            bodyColObj.transform.localPosition = Vector3.zero;
            bodyColObj.transform.localRotation = Quaternion.identity;
            bodyColObj.transform.localScale = Vector3.one;
        }

        CapsuleCollider cap = bodyColObj.GetComponent<CapsuleCollider>();
        if (cap == null) cap = bodyColObj.AddComponent<CapsuleCollider>();
        cap.isTrigger = false;
        bool isChild = role == HarborNPC.NPCRole.BoyOnPier;
        cap.radius = isChild ? 0.28f : 0.34f;
        cap.height = isChild ? 1.36f : 1.80f;
        cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
    }

    private static GameObject CreatePart(
        string name,
        PrimitiveType type,
        Transform parent,
        Vector3 localPos,
        Vector3 localScale,
        Color color,
        Quaternion? localRot = null,
        Color? emissionColor = null)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot ?? Quaternion.identity;
        go.transform.localScale = localScale;
        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null)
        {
            string matName = $"{parent.name}_{name}_Mat";
            renderer.sharedMaterial = GetOrCreateNpcMaterial(matName, color, emissionColor);
        }
        return go;
    }

    /// <summary>
    /// Creates or loads a persistent Material asset (in Editor) using the active render pipeline's
    /// Lit/Standard shader so saved NPC prefabs never lose their materials and turn pink.
    /// </summary>
    public static Material GetOrCreateNpcMaterial(string matName, Color color, Color? emissionColor = null)
    {
        Shader shader = GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");

#if UNITY_EDITOR
        const string folder = "Assets/Deadweight/Materials/NPCs";
        if (!AssetDatabase.IsValidFolder("Assets/Deadweight/Materials"))
            AssetDatabase.CreateFolder("Assets/Deadweight", "Materials");
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets/Deadweight/Materials", "NPCs");

        string matPath = $"{folder}/{matName}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (existing == null)
        {
            existing = new Material(shader) { name = matName };
            AssetDatabase.CreateAsset(existing, matPath);
        }
        else if (existing.shader != shader)
        {
            existing.shader = shader;
        }

        ApplyColorToMaterial(existing, color, emissionColor);
        EditorUtility.SetDirty(existing);
        return existing;
#else
        Material mat = new Material(shader) { name = matName };
        ApplyColorToMaterial(mat, color, emissionColor);
        return mat;
#endif
    }

    private static void ApplyColorToMaterial(Material mat, Color color, Color? emissionColor)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.25f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
        if (emissionColor.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emissionColor.Value);
        }
    }

    /// <summary>
    /// Checks if any HarborNPC in the scene has missing or broken (pink) materials and replaces
    /// it in-place with a freshly built NPC using valid persistent Standard/Lit materials.
    /// </summary>
    public static void RepairBrokenSceneNpcs()
    {
        HarborNPC[] npcs = Object.FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        foreach (HarborNPC npc in npcs)
        {
            if (npc == null) continue;
            bool needsRebuild = false;

            // Upgrade legacy primitive-only NPCs when real CharacterModel prefabs are available
            bool hasLegacyPrimitiveBody = npc.transform.Find("Torso_Coat") != null
                                          || npc.transform.Find("Torso_Shirt") != null
                                          || npc.transform.Find("Robe") != null
                                          || npc.transform.Find("Raincoat_Body") != null
                                          || npc.transform.Find("CaptainsCoat") != null;
            if (hasLegacyPrimitiveBody && npc.transform.Find("CharacterModel") == null)
            {
                needsRebuild = true;
            }

            if (!needsRebuild)
            {
                foreach (Renderer r in npc.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
                    if (r.GetComponent<TextMeshPro>() != null) continue;
                    if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name == "Hidden/InternalErrorShader")
                    {
                        needsRebuild = true;
                        break;
                    }
                }
            }

            if (needsRebuild)
            {
                Vector3 pos = npc.transform.position;
                Quaternion rot = npc.transform.rotation;
                HarborNPC.NPCRole role = npc.role;
                DeadweightUIBuilder.SafeDestroyGameObject(npc.gameObject);

                GameObject rebuilt = SpawnNpc(role, pos, rot);
                if (rebuilt != null)
                {
                    AdaptNpcForInteriorStore(rebuilt.GetComponent<HarborNPC>());
                }
            }
        }
    }

    /// <summary>
    /// Removes any legacy attached primitive props (barrels, lanterns, outdoor stalls, workbenches, world nameplates)
    /// from any HarborNPC so interaction is directly on the NPC character, and extends shopkeeper triggers indoors.
    /// </summary>
    public static void AdaptNpcForInteriorStore(HarborNPC npc)
    {
        if (npc == null) return;

        string[] legacyAttachedPropNames =
        {
            "ShopCounter", "AwningPost_L", "AwningPost_R", "AwningRoof",
            "RustedTackleBox", "SanityPillJar",
            "GunWorkbench", "AmmoCrate", "BenchRifleProp", "BenchAmmoProp",
            "TallyBarrel", "LanternHandle", "RustedLantern", "VanceLanternLight",
            "LanternStaff", "BrassLantern", "LanternLight",
            "Nameplate"
        };

        foreach (string childName in legacyAttachedPropNames)
        {
            Transform child = npc.transform.Find(childName);
            if (child != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(child.gameObject);
                }
                else if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
#if UNITY_EDITOR
                    EditorUtility.SetDirty(child.gameObject);
                    if (PrefabUtility.IsPartOfPrefabInstance(child.gameObject))
                    {
                        PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                    }
#endif
                }
            }
        }

        if (npc.role != HarborNPC.NPCRole.Barnaby_Shopkeeper && npc.role != HarborNPC.NPCRole.RustyPete_Gunsmith) return;

        BoxCollider trigger = npc.GetComponent<BoxCollider>();
        if (trigger != null && trigger.isTrigger)
        {
            trigger.center = new Vector3(0f, 1.15f, 1.35f);
            trigger.size = new Vector3(4.4f, 2.5f, 4.8f);
#if UNITY_EDITOR
            if (!Application.isPlaying) EditorUtility.SetDirty(trigger);
#endif
        }
    }

    /// <summary>
    /// Snaps an NPC's shoes/feet flush onto the solid walkway, dock, or floor surface underneath
    /// so NPCs never sink into the seawall, pier planks, or store floors.
    /// </summary>
    public static void GroundSnapNpcToSurface(Transform npcRoot)
    {
        if (npcRoot == null) return;

        Vector3 pos = npcRoot.position;
        Vector3 rayOrigin = new Vector3(pos.x, pos.y + 2.4f, pos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 6.5f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return;

        int waterLayer = LayerMask.NameToLayer("Water");
        float bestSurfaceY = float.MinValue;
        bool foundSurface = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(npcRoot)) continue;
            if (col.CompareTag("Player")) continue;
            if (col.GetComponentInParent<BasicBehaviour>() != null) continue;
            if (waterLayer >= 0 && col.gameObject.layer == waterLayer) continue;
            if (col.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (hits[i].normal.y < 0.55f) continue;

            // Pick the highest walkable surface near or slightly above/below the NPC's current base
            float hitY = hits[i].point.y;
            if (hitY <= pos.y + 1.35f && hitY > bestSurfaceY)
            {
                bestSurfaceY = hitY;
                foundSurface = true;
            }
        }

        if (!foundSurface) return;

        // Measure actual lowest foot/shoe point on CharacterModel so soles sit flush on surfaceY
        float soleOffsetFromRoot = 0f;
        Transform model = npcRoot.Find("CharacterModel");
        if (model != null)
        {
            Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
            float lowestY = float.MaxValue;
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || !r.enabled) continue;
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (r.bounds.min.y < lowestY) lowestY = r.bounds.min.y;
            }
            if (lowestY < float.MaxValue)
            {
                float delta = lowestY - pos.y;
                if (Mathf.Abs(delta) < 0.65f)
                {
                    soleOffsetFromRoot = delta;
                }
            }
        }

        float targetRootY = bestSurfaceY - soleOffsetFromRoot + 0.01f;
        if (Mathf.Abs(targetRootY - pos.y) > 0.004f)
        {
            npcRoot.position = new Vector3(pos.x, targetRootY, pos.z);
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(npcRoot);
                if (PrefabUtility.IsPartOfPrefabInstance(npcRoot))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(npcRoot);
                }
            }
#endif
        }
    }

    private static void AttachExistingProp(Transform parent, string assetPath, string instanceName, Vector3 localPos, Quaternion localRot, Vector3 localScale)
    {
#if UNITY_EDITOR
        GameObject propAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (propAsset == null) return;

        GameObject prop = Object.Instantiate(propAsset, parent);
        prop.name = instanceName;
        prop.transform.localPosition = localPos;
        prop.transform.localRotation = localRot;
        prop.transform.localScale = localScale;

        // Strip colliders/rigidbodies so display props don't interfere with NPC trigger
        foreach (Collider c in prop.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody rb in prop.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
#endif
    }
}

/// <summary>
/// Drives Sister Mara's rigged idle animation: lowered arms, softly clasped hands in front of her,
/// gentle calm breathing motion, and subtle serene head/torso sway (completely replacing her static T-pose).
/// </summary>
public class SisterMaraIdleAnimator : MonoBehaviour
{
    private Transform spine;
    private Transform chest;
    private Transform neck;
    private Transform head;
    private Transform leftUpperArm;
    private Transform leftForearm;
    private Transform rightUpperArm;
    private Transform rightForearm;
    private Transform fallbackRoot;
    private Quaternion fallbackBaseRot = Quaternion.identity;
    private Vector3 fallbackBaseScale = Vector3.one;

    private Quaternion spineBase = Quaternion.identity;
    private Quaternion chestBase = Quaternion.identity;
    private Quaternion neckBase = Quaternion.identity;
    private Quaternion headBase = Quaternion.identity;
    private Quaternion leftUpperBase = Quaternion.identity;
    private Quaternion leftForeBase = Quaternion.identity;
    private Quaternion rightUpperBase = Quaternion.identity;
    private Quaternion rightForeBase = Quaternion.identity;
    private Vector3 chestBaseScale = Vector3.one;

    private float phaseOffset;

    public void InitializeRig(
        Transform spineTf,
        Transform chestTf,
        Transform neckTf,
        Transform headTf,
        Transform leftUpperTf,
        Transform leftForeTf,
        Transform rightUpperTf,
        Transform rightForeTf)
    {
        spine = spineTf;
        chest = chestTf;
        neck = neckTf;
        head = headTf;
        leftUpperArm = leftUpperTf;
        leftForearm = leftForeTf;
        rightUpperArm = rightUpperTf;
        rightForearm = rightForeTf;

        if (spine != null) spineBase = spine.localRotation;
        if (chest != null) { chestBase = chest.localRotation; chestBaseScale = chest.localScale; }
        if (neck != null) neckBase = neck.localRotation;
        if (head != null) headBase = head.localRotation;
        if (leftUpperArm != null) leftUpperBase = leftUpperArm.localRotation;
        if (leftForearm != null) leftForeBase = leftForearm.localRotation;
        if (rightUpperArm != null) rightUpperBase = rightUpperArm.localRotation;
        if (rightForearm != null) rightForeBase = rightForearm.localRotation;

        phaseOffset = Random.Range(0f, Mathf.PI * 2f);
        ApplyPose(0f);
    }

    public void InitializeFallback(Transform root)
    {
        fallbackRoot = root;
        if (root != null)
        {
            fallbackBaseRot = root.localRotation;
            fallbackBaseScale = root.localScale;
        }
        phaseOffset = Random.Range(0f, Mathf.PI * 2f);
    }

    private void LateUpdate()
    {
        ApplyPose(Time.time + phaseOffset);
    }

    private void ApplyPose(float t)
    {
        float breath = Mathf.Sin(t * 1.45f);
        float sway = Mathf.Sin(t * 0.62f);
        float gazeYaw = Mathf.Sin(t * 0.42f) * 5.5f;
        float gazePitch = 2.0f + Mathf.Sin(t * 0.78f + 0.6f) * 2.2f;

        if (spine == null && fallbackRoot != null)
        {
            fallbackRoot.localRotation = fallbackBaseRot * Quaternion.Euler(breath * 0.8f, sway * 1.4f, 0f);
            fallbackRoot.localScale = new Vector3(
                fallbackBaseScale.x * (1f + breath * 0.006f),
                fallbackBaseScale.y * (1f + breath * 0.008f),
                fallbackBaseScale.z * (1f + breath * 0.006f));
            return;
        }

        // Subtle torso sway & gentle calm breathing
        if (spine != null)
        {
            spine.localRotation = spineBase * Quaternion.Euler(breath * 0.85f, sway * 1.6f, sway * 0.9f);
        }
        if (chest != null)
        {
            chest.localRotation = chestBase * Quaternion.Euler(-breath * 1.25f, sway * 1.2f, 0f);
            chest.localScale = new Vector3(
                chestBaseScale.x * (1f + breath * 0.012f),
                chestBaseScale.y * (1f + breath * 0.010f),
                chestBaseScale.z * (1f + breath * 0.015f));
        }
        if (neck != null)
        {
            neck.localRotation = neckBase * Quaternion.Euler(gazePitch * 0.4f, gazeYaw * 0.45f, -sway * 1.1f);
        }
        if (head != null)
        {
            head.localRotation = headBase * Quaternion.Euler(gazePitch * 0.6f, gazeYaw * 0.55f, Mathf.Sin(t * 0.52f) * 1.8f);
        }

        // Lowered arms & softly clasped hands resting peacefully in front of her waist/chest
        // (computed via exact FromToRotation in bone-aligned Chest space -> guaranteed zero T-pose!)
        float armBreath = breath * 0.025f;
        if (leftUpperArm != null)
        {
            Vector3 desiredLeftUpper = new Vector3(-0.32f, -0.89f + armBreath, 0.28f).normalized;
            Quaternion qLeftUpper = Quaternion.FromToRotation(Vector3.left, desiredLeftUpper);
            leftUpperArm.localRotation = leftUpperBase * qLeftUpper;

            if (leftForearm != null)
            {
                Vector3 currentLeftForeDir = qLeftUpper * Vector3.left;
                Vector3 desiredLeftFore = new Vector3(0.68f, -0.34f + armBreath * 1.5f, 0.62f).normalized;
                Quaternion qLeftForeWorldInChest = Quaternion.FromToRotation(currentLeftForeDir, desiredLeftFore);
                leftForearm.localRotation = leftForeBase * (Quaternion.Inverse(qLeftUpper) * qLeftForeWorldInChest * qLeftUpper);
            }
        }

        if (rightUpperArm != null)
        {
            Vector3 desiredRightUpper = new Vector3(0.32f, -0.89f + armBreath, 0.28f).normalized;
            Quaternion qRightUpper = Quaternion.FromToRotation(Vector3.right, desiredRightUpper);
            rightUpperArm.localRotation = rightUpperBase * qRightUpper;

            if (rightForearm != null)
            {
                Vector3 currentRightForeDir = qRightUpper * Vector3.right;
                Vector3 desiredRightFore = new Vector3(-0.68f, -0.34f + armBreath * 1.5f, 0.62f).normalized;
                Quaternion qRightForeWorldInChest = Quaternion.FromToRotation(currentRightForeDir, desiredRightFore);
                rightForearm.localRotation = rightForeBase * (Quaternion.Inverse(qRightUpper) * qRightForeWorldInChest * qRightUpper);
            }
        }
    }
}
