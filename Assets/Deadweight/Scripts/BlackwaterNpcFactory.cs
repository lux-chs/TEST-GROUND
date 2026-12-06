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

        // Stocky shopkeeper in dark navy coat, white apron, sailor cap, beard
        CreatePart("Torso_Coat", PrimitiveType.Capsule, root.transform, new Vector3(0f, 0.98f, 0f), new Vector3(0.86f, 0.96f, 0.78f), new Color(0.14f, 0.22f, 0.30f));
        CreatePart("Apron", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.88f, 0.36f), new Vector3(0.58f, 0.92f, 0.14f), new Color(0.80f, 0.78f, 0.72f));
        CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.98f, 0f), new Vector3(0.46f, 0.48f, 0.46f), new Color(0.84f, 0.69f, 0.58f));
        CreatePart("Beard", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.80f, 0.19f), new Vector3(0.32f, 0.24f, 0.18f), new Color(0.42f, 0.38f, 0.34f));
        CreatePart("SailorCap_Crown", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.22f, 0f), new Vector3(0.50f, 0.10f, 0.50f), new Color(0.10f, 0.14f, 0.20f));
        CreatePart("SailorCap_Brim", PrimitiveType.Cube, root.transform, new Vector3(0f, 2.15f, 0.22f), new Vector3(0.44f, 0.05f, 0.24f), new Color(0.08f, 0.10f, 0.14f));

        // Wooden shop stall + rusted tackle box + sanity pill jar
        CreatePart("ShopCounter", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.50f, 1.05f), new Vector3(2.1f, 1.0f, 0.78f), new Color(0.36f, 0.23f, 0.13f));
        CreatePart("AwningPost_L", PrimitiveType.Cylinder, root.transform, new Vector3(-0.98f, 1.45f, 1.32f), new Vector3(0.08f, 1.0f, 0.08f), new Color(0.28f, 0.18f, 0.10f));
        CreatePart("AwningPost_R", PrimitiveType.Cylinder, root.transform, new Vector3(0.98f, 1.45f, 1.32f), new Vector3(0.08f, 1.0f, 0.08f), new Color(0.28f, 0.18f, 0.10f));
        CreatePart("AwningRoof", PrimitiveType.Cube, root.transform, new Vector3(0f, 2.45f, 1.05f), new Vector3(2.3f, 0.12f, 1.05f), new Color(0.45f, 0.16f, 0.14f));
        CreatePart("RustedTackleBox", PrimitiveType.Cube, root.transform, new Vector3(-0.55f, 1.12f, 1.05f), new Vector3(0.44f, 0.24f, 0.28f), new Color(0.54f, 0.30f, 0.18f));
        CreatePart("SanityPillJar", PrimitiveType.Cylinder, root.transform, new Vector3(0.48f, 1.12f, 1.02f), new Vector3(0.16f, 0.14f, 0.16f), new Color(0.28f, 0.76f, 0.52f));

        ConfigureNpcComponents(root, HarborNPC.NPCRole.Barnaby_Shopkeeper, "BARNABY\n<size=65%>Shopkeeper — Fish, Pills & Perks</size>", new Vector3(0f, 1.1f, 0.6f), new Vector3(3.4f, 2.4f, 3.4f));
        root.AddComponent<FishmongerNPC>();
        return root;
    }

    private static GameObject BuildRustyPete()
    {
        GameObject root = new GameObject(RustyPetePrefabName);

        // Broad-shouldered gunsmith in dark charcoal shirt, brown leather work apron, welding goggles
        CreatePart("Torso_Shirt", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.02f, 0f), new Vector3(0.82f, 1.02f, 0.72f), new Color(0.22f, 0.20f, 0.18f));
        CreatePart("LeatherApron", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.90f, 0.32f), new Vector3(0.62f, 0.96f, 0.16f), new Color(0.44f, 0.25f, 0.12f));
        CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.04f, 0f), new Vector3(0.44f, 0.46f, 0.44f), new Color(0.76f, 0.60f, 0.48f));
        CreatePart("Goggles_Band", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.12f, 0f), new Vector3(0.47f, 0.06f, 0.47f), new Color(0.15f, 0.14f, 0.13f));
        CreatePart("Goggles_LensL", PrimitiveType.Cylinder, root.transform, new Vector3(-0.11f, 2.12f, 0.22f), new Vector3(0.13f, 0.06f, 0.13f), new Color(0.75f, 0.58f, 0.22f), Quaternion.Euler(90f, 0f, 0f));
        CreatePart("Goggles_LensR", PrimitiveType.Cylinder, root.transform, new Vector3(0.11f, 2.12f, 0.22f), new Vector3(0.13f, 0.06f, 0.13f), new Color(0.75f, 0.58f, 0.22f), Quaternion.Euler(90f, 0f, 0f));

        // Gunsmith workbench + existing weapon & bullet prop assets
        CreatePart("GunWorkbench", PrimitiveType.Cube, root.transform, new Vector3(0f, 0.48f, 1.0f), new Vector3(2.0f, 0.96f, 0.72f), new Color(0.28f, 0.22f, 0.18f));
        CreatePart("AmmoCrate", PrimitiveType.Cube, root.transform, new Vector3(-0.68f, 1.12f, 0.98f), new Vector3(0.42f, 0.28f, 0.34f), new Color(0.24f, 0.30f, 0.20f));

        AttachExistingProp(root.transform, "Assets/LowPolyWeapons_LITE/Prefabs/Weapon_02.prefab", "BenchRifleProp", new Vector3(0.18f, 1.05f, 0.98f), Quaternion.Euler(0f, 90f, 90f), Vector3.one * 0.9f);
        AttachExistingProp(root.transform, "Assets/LowPolyWeapons_LITE/Prefabs/BulletLite_01.prefab", "BenchAmmoProp", new Vector3(-0.26f, 1.02f, 1.04f), Quaternion.identity, Vector3.one * 2.5f);

        ConfigureNpcComponents(root, HarborNPC.NPCRole.RustyPete_Gunsmith, "RUSTY PETE\n<size=65%>Gunsmith — Day 3 Rifle & Upgrades</size>", new Vector3(0f, 1.1f, 0.6f), new Vector3(3.4f, 2.4f, 3.4f));
        return root;
    }

    private static GameObject BuildSisterMara()
    {
        GameObject root = new GameObject(SisterMaraPrefabName);

        // Tall robed lighthouse keeper with midnight cloak, pale shawl/hood, brass lantern with warm light
        CreatePart("Robe", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.88f, 0f), new Vector3(0.76f, 0.88f, 0.76f), new Color(0.12f, 0.14f, 0.22f));
        CreatePart("Shawl", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.45f, 0f), new Vector3(0.68f, 0.46f, 0.68f), new Color(0.78f, 0.80f, 0.84f));
        CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.02f, 0f), new Vector3(0.40f, 0.42f, 0.40f), new Color(0.86f, 0.76f, 0.68f));
        CreatePart("Hood", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.06f, -0.05f), new Vector3(0.48f, 0.48f, 0.48f), new Color(0.15f, 0.18f, 0.26f));

        // Lantern staff + glowing lantern orb + Point Light
        CreatePart("LanternStaff", PrimitiveType.Cylinder, root.transform, new Vector3(0.48f, 1.15f, 0.28f), new Vector3(0.06f, 1.15f, 0.06f), new Color(0.26f, 0.20f, 0.14f));
        CreatePart("BrassLantern", PrimitiveType.Sphere, root.transform, new Vector3(0.48f, 2.18f, 0.42f), new Vector3(0.24f, 0.30f, 0.24f), new Color(1.0f, 0.88f, 0.48f), null, new Color(1.0f, 0.82f, 0.35f) * 2.0f);

        GameObject lantern = root.transform.Find("BrassLantern").gameObject;

        GameObject lightObj = new GameObject("LanternLight");
        lightObj.transform.SetParent(lantern.transform, false);
        Light pointLight = lightObj.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = new Color(1.0f, 0.86f, 0.55f);
        pointLight.intensity = 2.4f;
        pointLight.range = 8.5f;

        ConfigureNpcComponents(root, HarborNPC.NPCRole.SisterMara_Lighthouse, "SISTER MARA\n<size=65%>Lighthouse — Spotlight & Blessing</size>", new Vector3(0f, 1.1f, 0.3f), new Vector3(3.2f, 2.4f, 3.2f));
        return root;
    }

    private static GameObject BuildBoyOnPier()
    {
        GameObject root = new GameObject(BoyOnPierPrefabName);

        // Smaller stature child in the iconic bright yellow raincoat and hood
        CreatePart("Raincoat_Body", PrimitiveType.Capsule, root.transform, new Vector3(0f, 0.68f, 0f), new Vector3(0.52f, 0.62f, 0.48f), new Color(0.92f, 0.76f, 0.10f));
        CreatePart("Boot_L", PrimitiveType.Cylinder, root.transform, new Vector3(-0.13f, 0.16f, 0f), new Vector3(0.16f, 0.16f, 0.18f), new Color(0.14f, 0.15f, 0.16f));
        CreatePart("Boot_R", PrimitiveType.Cylinder, root.transform, new Vector3(0.13f, 0.16f, 0f), new Vector3(0.16f, 0.16f, 0.18f), new Color(0.14f, 0.15f, 0.16f));
        CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.38f, 0.02f), new Vector3(0.34f, 0.36f, 0.34f), new Color(0.84f, 0.74f, 0.66f));
        CreatePart("YellowRainHood", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.42f, -0.04f), new Vector3(0.42f, 0.42f, 0.42f), new Color(0.95f, 0.78f, 0.08f));

        ConfigureNpcComponents(root, HarborNPC.NPCRole.BoyOnPier, "BOY ON THE PIER\n<size=65%>Watcher in the Yellow Raincoat</size>", new Vector3(0f, 0.85f, 0f), new Vector3(2.8f, 2.0f, 2.8f));
        return root;
    }

    private static GameObject BuildForemanVance()
    {
        GameObject root = new GameObject(ForemanVancePrefabName);

        // Stern dock supervisor in soaked dark-olive captain's coat, peaked cap, clipboard & rusted lantern
        CreatePart("CaptainsCoat", PrimitiveType.Capsule, root.transform, new Vector3(0f, 1.02f, 0f), new Vector3(0.84f, 1.04f, 0.76f), new Color(0.11f, 0.16f, 0.18f));
        CreatePart("CoatCollar", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.72f, 0f), new Vector3(0.56f, 0.14f, 0.54f), new Color(0.08f, 0.12f, 0.14f));
        CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.05f, 0f), new Vector3(0.44f, 0.46f, 0.44f), new Color(0.80f, 0.66f, 0.56f));
        CreatePart("Mustache", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.94f, 0.21f), new Vector3(0.24f, 0.06f, 0.08f), new Color(0.32f, 0.30f, 0.28f));
        CreatePart("CaptainCap_Crown", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.28f, 0f), new Vector3(0.52f, 0.09f, 0.52f), new Color(0.09f, 0.12f, 0.17f));
        CreatePart("CaptainCap_Band", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 2.21f, 0f), new Vector3(0.48f, 0.04f, 0.48f), new Color(0.76f, 0.62f, 0.24f));
        CreatePart("CaptainCap_Visor", PrimitiveType.Cube, root.transform, new Vector3(0f, 2.19f, 0.23f), new Vector3(0.42f, 0.04f, 0.24f), new Color(0.06f, 0.07f, 0.09f));

        // Clipboard held at left side
        CreatePart("Clipboard_Board", PrimitiveType.Cube, root.transform, new Vector3(-0.46f, 1.18f, 0.34f), new Vector3(0.28f, 0.38f, 0.04f), new Color(0.42f, 0.27f, 0.14f), Quaternion.Euler(22f, -20f, 8f));
        CreatePart("Clipboard_Paper", PrimitiveType.Cube, root.transform, new Vector3(-0.45f, 1.19f, 0.365f), new Vector3(0.22f, 0.30f, 0.015f), new Color(0.90f, 0.88f, 0.82f), Quaternion.Euler(22f, -20f, 8f));

        // Rusted lantern held on right side with warm amber glow
        CreatePart("LanternHandle", PrimitiveType.Cylinder, root.transform, new Vector3(0.48f, 1.24f, 0.28f), new Vector3(0.05f, 0.18f, 0.05f), new Color(0.32f, 0.20f, 0.12f));
        GameObject lantern = CreatePart("RustedLantern", PrimitiveType.Cylinder, root.transform, new Vector3(0.48f, 1.02f, 0.30f), new Vector3(0.20f, 0.22f, 0.20f), new Color(0.95f, 0.66f, 0.28f), null, new Color(1.0f, 0.62f, 0.20f) * 1.8f);

        GameObject lightObj = new GameObject("VanceLanternLight");
        lightObj.transform.SetParent(lantern.transform, false);
        Light pointLight = lightObj.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = new Color(1.0f, 0.74f, 0.38f);
        pointLight.intensity = 2.0f;
        pointLight.range = 7.5f;

        // Harbor tally barrel beside Vance
        CreatePart("TallyBarrel", PrimitiveType.Cylinder, root.transform, new Vector3(-0.92f, 0.48f, 0.25f), new Vector3(0.62f, 0.48f, 0.62f), new Color(0.34f, 0.22f, 0.12f));

        ConfigureNpcComponents(root, HarborNPC.NPCRole.ForemanVance_QuestGiver, "FOREMAN VANCE\n<size=65%>Harbor Master — Daily Quest</size>", new Vector3(0f, 1.1f, 0.4f), new Vector3(3.6f, 2.4f, 3.6f));
        return root;
    }

    private static void ConfigureNpcComponents(GameObject root, HarborNPC.NPCRole role, string labelText, Vector3 triggerCenter, Vector3 triggerSize)
    {
        BoxCollider trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = triggerCenter;
        trigger.size = triggerSize;

        HarborNPC npc = root.AddComponent<HarborNPC>();
        npc.role = role;

        // Subtle world-space nameplate above each NPC so players immediately recognize who is who
        GameObject nameObj = new GameObject("Nameplate");
        nameObj.transform.SetParent(root.transform, false);
        nameObj.transform.localPosition = new Vector3(0f, role == HarborNPC.NPCRole.BoyOnPier ? 2.0f : 2.75f, 0f);
        TextMeshPro tmp = nameObj.AddComponent<TextMeshPro>();
        tmp.text = labelText;
        tmp.fontSize = 2.4f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.94f, 0.91f, 0.84f, 0.92f);
        tmp.rectTransform.sizeDelta = new Vector2(4.2f, 1.1f);
        nameObj.AddComponent<NpcNameplateBillboard>();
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
            bool broken = false;
            foreach (Renderer r in npc.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is MeshRenderer == false) continue;
                if (r.GetComponent<TextMeshPro>() != null) continue;
                if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name == "Hidden/InternalErrorShader")
                {
                    broken = true;
                    break;
                }
            }

            if (broken)
            {
                Vector3 pos = npc.transform.position;
                Quaternion rot = npc.transform.rotation;
                HarborNPC.NPCRole role = npc.role;
                DeadweightUIBuilder.SafeDestroyGameObject(npc.gameObject);

                GameObject rebuilt = BuildNpcHierarchy(role);
                rebuilt.transform.SetPositionAndRotation(pos, rot);
            }
        }
    }

    /// <summary>
    /// Hides the legacy outdoor primitive stall/awning attached to Barnaby and Rusty Pete
    /// when they are stationed inside their real enterable stores, and extends their interaction
    /// trigger forward across the shop counter so the player can talk to them effortlessly indoors.
    /// </summary>
    public static void AdaptNpcForInteriorStore(HarborNPC npc)
    {
        if (npc == null) return;
        if (npc.role != HarborNPC.NPCRole.Barnaby_Shopkeeper && npc.role != HarborNPC.NPCRole.RustyPete_Gunsmith) return;

        string[] outdoorPropNames =
        {
            "ShopCounter", "AwningPost_L", "AwningPost_R", "AwningRoof",
            "RustedTackleBox", "SanityPillJar",
            "GunWorkbench", "AmmoCrate", "BenchRifleProp", "BenchAmmoProp"
        };

        foreach (string childName in outdoorPropNames)
        {
            Transform child = npc.transform.Find(childName);
            if (child != null && child.gameObject.activeSelf)
            {
                child.gameObject.SetActive(false);
            }
        }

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
