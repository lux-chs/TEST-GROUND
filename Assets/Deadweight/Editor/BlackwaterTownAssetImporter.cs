#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Exports runtime-loadable building, church, lighthouse, prop, and dense horror tree prefabs
/// from Cemetery Kit V1.25 and SyntyStudios (PolygonAdventure, PolygonKnights, PolygonStarter)
/// into Assets/Resources/Deadweight/Town/ so BlackwaterTownBuilder can instantiate them reliably
/// in both Edit Mode and Play Mode / standalone builds.
/// </summary>
[InitializeOnLoad]
public static class BlackwaterTownAssetImporter
{
    public const string ResourcesRoot = "Assets/Resources/Deadweight/Town";

    private const string AdventureDarkMatPath = "Assets/SyntyStudios/PolygonAdventure/Materials/PolyAdventureMaterial_Dark_01.mat";
    private const string KnightsDarkMatPath = "Assets/SyntyStudios/PolygonKnights/Materials/PolyKnights_Mat_01_Dark.mat";

    public enum MaterialTheme
    {
        KeepOriginal,
        AdventureDark,
        KnightsDark
    }

    public static readonly (string resourceName, string sourcePath, MaterialTheme theme)[] PrefabManifest =
    {
        // Church & Cemetery Kit landmarks (Open Church for walkable nave + interior supplies)
        ("Church_Main",       "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 1 Closed.prefab",    MaterialTheme.KeepOriginal),
        ("Church_Open",       "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 1 Open.prefab",      MaterialTheme.KeepOriginal),
        ("Church_Open_2",     "Assets/Cemetery Kit V1.25/Prefabs/Buildings/Church 2 Open.prefab",      MaterialTheme.KeepOriginal),
        ("Church_CrossArch",  "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Cross Arch.prefab",   MaterialTheme.KeepOriginal),
        ("Church_Cross",      "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Cross.prefab",        MaterialTheme.KeepOriginal),
        ("Church_Bench",      "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Bench 1.prefab",      MaterialTheme.KeepOriginal),
        ("Church_Podium",     "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Podium.prefab",       MaterialTheme.KeepOriginal),
        ("Church_Stage",      "Assets/Cemetery Kit V1.25/Prefabs/Church Supplies/Stage.prefab",        MaterialTheme.KeepOriginal),

        // Store Interior Furniture & Awnings (PolygonCity, PolygonAdventure, PolygonKnights, FurnishedCabin, LowPolyWeapons_LITE)
        ("Shop_Desk_01",      "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Desk_01.prefab",    MaterialTheme.KeepOriginal),
        ("Shop_Desk_02",      "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Desk_02.prefab",    MaterialTheme.KeepOriginal),
        ("Shop_Display_01",   "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Display_01.prefab", MaterialTheme.KeepOriginal),
        ("Shop_Display_02",   "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Display_02.prefab", MaterialTheme.KeepOriginal),
        ("Shop_Shelf_01",     "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_01.prefab",   MaterialTheme.KeepOriginal),
        ("Shop_Shelf_02",     "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_02.prefab",   MaterialTheme.KeepOriginal),
        ("Shop_Shelf_03",     "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Shelf_03.prefab",   MaterialTheme.KeepOriginal),
        ("Shop_Chair_01",     "Assets/SyntyStudios/PolygonCity/Prefabs/Props/SM_Prop_ShopInterior_Chair_01.prefab",   MaterialTheme.KeepOriginal),
        ("Shop_Cover_01",     "Assets/SyntyStudios/PolygonCity/Prefabs/Buildings/SM_Bld_Shop_Cover_01.prefab",        MaterialTheme.KeepOriginal),
        ("Shop_Cover_02",     "Assets/SyntyStudios/PolygonCity/Prefabs/Buildings/SM_Bld_Shop_Cover_02.prefab",        MaterialTheme.KeepOriginal),
        ("Prop_Brazier",      "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Brazier_01.prefab",           MaterialTheme.KnightsDark),
        ("Prop_Rowboat",      "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Rowboat_01.prefab",           MaterialTheme.KnightsDark),
        ("Prop_Book",         "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Book_01.prefab",            MaterialTheme.AdventureDark),
        ("Prop_Scroll",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Scroll_01.prefab",          MaterialTheme.AdventureDark),
        ("Prop_Chest",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Chest_01.prefab",           MaterialTheme.AdventureDark),
        ("Prop_Basket",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Basket_01.prefab",          MaterialTheme.AdventureDark),
        ("Prop_Cheese",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Cheese_01.prefab",          MaterialTheme.AdventureDark),
        ("Prop_Pot",          "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Pot_01.prefab",             MaterialTheme.AdventureDark),
        ("Cabin_Table",       "Assets/FurnishedCabin/Prefabs/PFB_DiningTable.prefab",                                 MaterialTheme.KeepOriginal),
        ("Cabin_Chair",       "Assets/FurnishedCabin/Prefabs/PFB_DiningChair.prefab",                                 MaterialTheme.KeepOriginal),
        ("Cabin_Drawers",     "Assets/FurnishedCabin/Prefabs/PFB_ChestOfDraws.prefab",                                MaterialTheme.KeepOriginal),
        ("Cabin_Carpet",      "Assets/FurnishedCabin/Prefabs/PFB_Carpet.prefab",                                      MaterialTheme.KeepOriginal),
        ("Cabin_Lamp",        "Assets/FurnishedCabin/Prefabs/PFB_Lamp.prefab",                                        MaterialTheme.KeepOriginal),
        ("Gun_Rifle_01",      "Assets/LowPolyWeapons_LITE/Prefabs/Weapon_01.prefab",                                  MaterialTheme.KeepOriginal),
        ("Gun_Rifle_02",      "Assets/LowPolyWeapons_LITE/Prefabs/Weapon_02.prefab",                                  MaterialTheme.KeepOriginal),
        ("Gun_Knife_01",      "Assets/LowPolyWeapons_LITE/Prefabs/Knife_01.prefab",                                   MaterialTheme.KeepOriginal),
        ("Gun_Ammo_01",       "Assets/LowPolyWeapons_LITE/Prefabs/BulletLite_01.prefab",                              MaterialTheme.KeepOriginal),
        ("Gun_Ammo_02",       "Assets/LowPolyWeapons_LITE/Prefabs/BulletLite_02.prefab",                              MaterialTheme.KeepOriginal),

        // Village Buildings (NPC Houses, Stores & Prop Houses)
        ("Village_01",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_01.prefab", MaterialTheme.AdventureDark),
        ("Village_02",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_02.prefab", MaterialTheme.AdventureDark),
        ("Village_03",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_03.prefab", MaterialTheme.AdventureDark),
        ("Village_04",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_04.prefab", MaterialTheme.AdventureDark),
        ("Village_05",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_05.prefab", MaterialTheme.AdventureDark),
        ("Village_06",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_06.prefab", MaterialTheme.AdventureDark),
        ("Village_07",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Village_07.prefab", MaterialTheme.AdventureDark),
        ("House_Apocalypse",  "Assets/SyntyStudios/PolygonStarter/Prefabs/SM_PolygonApocalypse_Bld_House_01.prefab", MaterialTheme.KeepOriginal),
        ("Village_Hut",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Hut_01.prefab",     MaterialTheme.AdventureDark),
        ("Market_Stall_01",   "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Stall_01.prefab",   MaterialTheme.AdventureDark),
        ("Market_Stall_02",   "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Stall_02.prefab",   MaterialTheme.AdventureDark),
        ("Village_Fence",     "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Fence_01.prefab",   MaterialTheme.AdventureDark),
        ("Village_Well",      "Assets/SyntyStudios/PolygonAdventure/Prefabs/Buildings/SM_Bld_Well_01.prefab",    MaterialTheme.AdventureDark),

        // Lighthouse Tower pieces (PolygonKnights round stone towers)
        ("Tower_Round_01",    "Assets/SyntyStudios/PolygonKnights/Prefabs/Buildings/SM_Bld_Castle_Tower_Round_01.prefab",     MaterialTheme.KnightsDark),
        ("Tower_Round_02",    "Assets/SyntyStudios/PolygonKnights/Prefabs/Buildings/SM_Bld_Castle_Tower_Round_02.prefab",     MaterialTheme.KnightsDark),
        ("Tower_Round_Top",   "Assets/SyntyStudios/PolygonKnights/Prefabs/Buildings/SM_Bld_Castle_Tower_Round_Top_01.prefab", MaterialTheme.KnightsDark),

        // Town Props
        ("Prop_Crate",        "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Crate_01.prefab",       MaterialTheme.AdventureDark),
        ("Prop_Barrel",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Barrel_01.prefab",      MaterialTheme.AdventureDark),
        ("Prop_Cart",         "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Cart_01.prefab",        MaterialTheme.AdventureDark),
        ("Prop_Logpile",      "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Logpile_01.prefab",     MaterialTheme.AdventureDark),
        ("Prop_Sack",         "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Sack_01.prefab",        MaterialTheme.AdventureDark),
        ("Prop_Washingline",  "Assets/SyntyStudios/PolygonAdventure/Prefabs/Props/SM_Prop_Washingline_01.prefab", MaterialTheme.AdventureDark),
        ("Prop_Lampost",      "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_Lampost_01.prefab",       MaterialTheme.KnightsDark),
        ("Prop_ShopSign",     "Assets/SyntyStudios/PolygonKnights/Prefabs/Props/SM_Prop_ShopSign_01.prefab",      MaterialTheme.KnightsDark),

        // Dense Horror Forest Trees & Bushes (for Church woods & perimeter forest)
        ("Adv_Pine_01",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_01.prefab",  MaterialTheme.AdventureDark),
        ("Adv_Pine_02",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_02.prefab",  MaterialTheme.AdventureDark),
        ("Adv_Pine_03",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_03.prefab",  MaterialTheme.AdventureDark),
        ("Adv_Pine_04",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreePine_04.prefab",  MaterialTheme.AdventureDark),
        ("Adv_TreeDead_01",   "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_01.prefab",  MaterialTheme.AdventureDark),
        ("Adv_TreeDead_02",   "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_TreeDead_02.prefab",  MaterialTheme.AdventureDark),
        ("Adv_Bush_01",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_Bush_01.prefab",      MaterialTheme.AdventureDark),
        ("Adv_Bush_02",       "Assets/SyntyStudios/PolygonAdventure/Prefabs/Environments/SM_Env_Bush_02.prefab",      MaterialTheme.AdventureDark),
        ("Knights_Twisted_01","Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_01.prefab",MaterialTheme.KnightsDark),
        ("Knights_Twisted_02","Assets/SyntyStudios/PolygonKnights/Prefabs/Environments/SM_Env_Tree_Twisted_02.prefab",MaterialTheme.KnightsDark),
    };

    static BlackwaterTownAssetImporter()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists($"{ResourcesRoot}/Church_Open.prefab") ||
                !File.Exists($"{ResourcesRoot}/Shop_Desk_01.prefab") ||
                !File.Exists($"{ResourcesRoot}/Gun_Rifle_02.prefab") ||
                !File.Exists($"{ResourcesRoot}/Village_01.prefab") ||
                !File.Exists($"{ResourcesRoot}/Tower_Round_01.prefab") ||
                !File.Exists($"{ResourcesRoot}/Adv_Pine_01.prefab"))
            {
                EnsureAssetsPrepared(forceRebuild: false);
            }
        };
    }

    [MenuItem("Tools/Deadweight/15. Prepare Blackwater Town Assets")]
    public static void PrepareAssetsMenu()
    {
        EnsureAssetsPrepared(forceRebuild: true);
    }

    public static void EnsureAssetsPrepared(bool forceRebuild = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "Town");

        Material adventureDark = AssetDatabase.LoadAssetAtPath<Material>(AdventureDarkMatPath);
        Material knightsDark = AssetDatabase.LoadAssetAtPath<Material>(KnightsDarkMatPath);
        Shader fallbackShader = GraphicsSettings.currentRenderPipeline != null
            ? (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
            : Shader.Find("Standard");

        int exported = 0;
        foreach (var entry in PrefabManifest)
        {
            string targetPath = $"{ResourcesRoot}/{entry.resourceName}.prefab";
            if (!forceRebuild && File.Exists(targetPath))
            {
                continue;
            }

            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(entry.sourcePath);
            if (source == null)
            {
                Debug.LogWarning($"[BlackwaterTownAssetImporter] Missing source prefab: {entry.sourcePath}");
                continue;
            }

            // Wrap in a clean identity root so native FBX/prefab rotations are preserved intact
            GameObject wrapper = new GameObject(entry.resourceName);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            if (instance == null)
            {
                Object.DestroyImmediate(wrapper);
                continue;
            }

            try
            {
                instance.transform.SetParent(wrapper.transform, true);

                // Strip empty/broken MeshColliders so prefabs never log PhysX errors
                foreach (MeshCollider mc in wrapper.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mc != null && mc.sharedMesh == null)
                    {
                        Object.DestroyImmediate(mc);
                    }
                }

                // Apply dark coastal-horror material variants for Synty packs, and ensure valid shaders
                Material overrideMat = entry.theme switch
                {
                    MaterialTheme.AdventureDark => adventureDark,
                    MaterialTheme.KnightsDark => knightsDark,
                    _ => null
                };

                foreach (Renderer r in wrapper.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0) continue;

                    bool dirty = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (overrideMat != null)
                        {
                            mats[i] = overrideMat;
                            dirty = true;
                        }
                        else if (mats[i] != null && (mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader") && fallbackShader != null)
                        {
                            mats[i].shader = fallbackShader;
                            EditorUtility.SetDirty(mats[i]);
                        }
                    }

                    if (dirty)
                    {
                        r.sharedMaterials = mats;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(wrapper, targetPath);
                exported++;
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        if (exported > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[BlackwaterTownAssetImporter] Exported {exported} Blackwater town prefab(s) to {ResourcesRoot}.");
        }
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string full = $"{parent}/{folderName}";
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
#endif
