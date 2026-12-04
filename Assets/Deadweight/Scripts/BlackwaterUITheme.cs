using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Central helper that loads existing PSX Horror UI sprites and item icons,
/// applying 9-slice borders from themes/slices.json and crisp point filtering.
/// </summary>
public static class BlackwaterUITheme
{
    public const string ResourcesAssetName = "BlackwaterUIAssets";
    public const string PsxRoot = "Assets/psx-horror-ui-free-assets/psx-horror-ui-free/addons/psx_horror_ui";
    public const string FogThemeRoot = PsxRoot + "/themes/fog";
    public const string IconsLargeRoot = PsxRoot + "/icons/large";
    public const string StatusRoot = PsxRoot + "/status";
    public const string WeaponIconPath = "Assets/interaction/Weapon_02_Icon.png";

    private static BlackwaterUIAssets cachedAssets;
    private static readonly Dictionary<string, Sprite> runtimeSpriteCache = new Dictionary<string, Sprite>();
    private static Sprite cachedCoolerIcon;

    public static BlackwaterUIAssets Assets
    {
        get
        {
            if (cachedAssets == null)
            {
                cachedAssets = Resources.Load<BlackwaterUIAssets>(ResourcesAssetName);
            }
            return cachedAssets;
        }
    }

    public static Sprite Panel => GetSprite(Assets != null ? Assets.panel : null, FogThemeRoot + "/panel.png", new Vector4(5, 5, 5, 5));
    public static Sprite Window => GetSprite(Assets != null ? Assets.window : null, FogThemeRoot + "/window.png", new Vector4(5, 5, 5, 18));
    public static Sprite Dialogue => GetSprite(Assets != null ? Assets.dialogue : null, FogThemeRoot + "/dialogue.png", new Vector4(6, 6, 6, 6));
    public static Sprite Tooltip => GetSprite(Assets != null ? Assets.tooltip : null, FogThemeRoot + "/tooltip.png", new Vector4(4, 4, 4, 4));
    public static Sprite Examine => GetSprite(Assets != null ? Assets.examine : null, FogThemeRoot + "/examine.png", new Vector4(12, 12, 12, 12));
    public static Sprite ButtonNormal => GetSprite(Assets != null ? Assets.buttonNormal : null, FogThemeRoot + "/button_normal.png", new Vector4(4, 8, 4, 7));
    public static Sprite ButtonHover => GetSprite(Assets != null ? Assets.buttonHover : null, FogThemeRoot + "/button_hover.png", new Vector4(4, 8, 4, 7));
    public static Sprite ButtonPressed => GetSprite(Assets != null ? Assets.buttonPressed : null, FogThemeRoot + "/button_pressed.png", new Vector4(4, 8, 4, 7));
    public static Sprite ButtonDisabled => GetSprite(Assets != null ? Assets.buttonDisabled : null, FogThemeRoot + "/button_disabled.png", new Vector4(4, 8, 4, 7));
    public static Sprite ProgressBg => GetSprite(Assets != null ? Assets.progressBg : null, FogThemeRoot + "/progress_bg.png", new Vector4(4, 4, 4, 4));
    public static Sprite ProgressFill => GetSprite(Assets != null ? Assets.progressFill : null, FogThemeRoot + "/progress_fill.png", new Vector4(2, 2, 2, 2));
    public static Sprite SliderTrack => GetSprite(Assets != null ? Assets.sliderTrack : null, FogThemeRoot + "/slider.png", new Vector4(4, 4, 4, 4));
    public static Sprite SliderFill => GetSprite(Assets != null ? Assets.sliderFill : null, FogThemeRoot + "/slider_fill.png", new Vector4(2, 2, 2, 2));
    public static Sprite Grabber => GetSprite(Assets != null ? Assets.grabber : null, FogThemeRoot + "/grabber.png", Vector4.zero);
    public static Sprite Slot => GetSprite(Assets != null ? Assets.slot : null, FogThemeRoot + "/slot.png", new Vector4(5, 19, 5, 18));
    public static Sprite SlotSelected => GetSprite(Assets != null ? Assets.slotSelected : null, FogThemeRoot + "/slot_selected.png", new Vector4(5, 19, 5, 18));
    public static Sprite SlotEquipped => GetSprite(Assets != null ? Assets.slotEquipped : null, FogThemeRoot + "/slot_equipped.png", new Vector4(5, 19, 5, 18));
    public static Sprite MenuBand => GetSprite(Assets != null ? Assets.menuBand : null, FogThemeRoot + "/menu_band.png", new Vector4(4, 7, 16, 6));
    public static Sprite MenuHover => GetSprite(Assets != null ? Assets.menuHover : null, FogThemeRoot + "/menu_hover.png", new Vector4(4, 7, 16, 6));
    public static Sprite Divider => GetSprite(Assets != null ? Assets.divider : null, FogThemeRoot + "/divider.png", Vector4.zero);

    public static Sprite BarSteady => GetSprite(Assets != null ? Assets.barSteady : null, StatusRoot + "/bar_steady.png", Vector4.zero);
    public static Sprite BarHurt => GetSprite(Assets != null ? Assets.barHurt : null, StatusRoot + "/bar_hurt.png", Vector4.zero);
    public static Sprite BarCritical => GetSprite(Assets != null ? Assets.barCritical : null, StatusRoot + "/bar_critical.png", Vector4.zero);
    public static Sprite BarPoison => GetSprite(Assets != null ? Assets.barPoison : null, StatusRoot + "/bar_poison.png", Vector4.zero);
    public static Sprite EcgSteady => GetSprite(Assets != null ? Assets.ecgSteady : null, StatusRoot + "/ecg_steady.png", Vector4.zero);
    public static Sprite EcgHurt => GetSprite(Assets != null ? Assets.ecgHurt : null, StatusRoot + "/ecg_hurt.png", Vector4.zero);
    public static Sprite EcgCritical => GetSprite(Assets != null ? Assets.ecgCritical : null, StatusRoot + "/ecg_critical.png", Vector4.zero);

    public static Sprite IconSanityPill => GetSprite(Assets != null ? Assets.iconSanityPill : null, IconsLargeRoot + "/salve_tin.png", Vector4.zero);
    public static Sprite IconPistol => GetSprite(Assets != null ? Assets.iconPistol : null, WeaponIconPath, Vector4.zero)
                                       ?? GetSprite(null, IconsLargeRoot + "/pistol.png", Vector4.zero);
    public static Sprite IconAmmo => GetSprite(Assets != null ? Assets.iconAmmo : null, IconsLargeRoot + "/ammo_handgun.png", Vector4.zero);
    public static Sprite IconSpotlight => GetSprite(Assets != null ? Assets.iconSpotlight : null, IconsLargeRoot + "/flashlight.png", Vector4.zero);
    public static Sprite IconFirstAid => GetSprite(Assets != null ? Assets.iconFirstAid : null, IconsLargeRoot + "/first_aid_kit.png", Vector4.zero);
    public static Sprite IconNote => GetSprite(Assets != null ? Assets.iconNote : null, IconsLargeRoot + "/note.png", Vector4.zero);
    public static Sprite IconKey => GetSprite(Assets != null ? Assets.iconKey : null, IconsLargeRoot + "/key_skeleton.png", Vector4.zero);
    public static Sprite IconCooler => GetOrCreateCoolerIcon();

    private static Sprite GetOrCreateCoolerIcon()
    {
        if (cachedCoolerIcon != null) return cachedCoolerIcon;

        const int w = 32;
        const int h = 32;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "Icon_FishCooler_Procedural",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color clear = new Color(0f, 0f, 0f, 0f);
        Color outline = new Color(0.08f, 0.11f, 0.14f, 1f);
        Color bodyDark = new Color(0.14f, 0.36f, 0.50f, 1f);
        Color bodyMid = new Color(0.20f, 0.50f, 0.68f, 1f);
        Color bodyLight = new Color(0.30f, 0.64f, 0.80f, 1f);
        Color lidWhite = new Color(0.92f, 0.94f, 0.96f, 1f);
        Color lidShade = new Color(0.74f, 0.79f, 0.84f, 1f);
        Color latchCol = new Color(0.24f, 0.27f, 0.30f, 1f);
        Color handleCol = new Color(0.84f, 0.88f, 0.91f, 1f);
        Color baseTrim = new Color(0.18f, 0.21f, 0.24f, 1f);

        Color[] px = new Color[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = clear;

        void FillRect(int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(h - 1, y1); y++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(w - 1, x1); x++)
                px[y * w + x] = c;
        }

        // Side carry handles
        FillRect(2, 13, 4, 18, outline);
        FillRect(3, 14, 4, 17, handleCol);
        FillRect(27, 13, 29, 18, outline);
        FillRect(27, 14, 28, 17, handleCol);

        // Main cooler outline
        FillRect(4, 6, 27, 24, outline);
        // Bottom skid trim
        FillRect(5, 7, 26, 8, baseTrim);
        // Marine blue insulated body
        FillRect(5, 9, 26, 18, bodyMid);
        FillRect(5, 9, 26, 10, bodyDark);
        FillRect(6, 16, 25, 17, bodyLight);
        // Vertical cooler ribs
        FillRect(9, 10, 10, 17, bodyDark);
        FillRect(15, 10, 16, 17, bodyDark);
        FillRect(21, 10, 22, 17, bodyDark);
        // White insulated overhanging lid
        FillRect(3, 19, 28, 25, outline);
        FillRect(4, 20, 27, 24, lidWhite);
        FillRect(4, 20, 27, 20, lidShade);
        // Lid top recessed ridge
        FillRect(7, 23, 24, 23, lidShade);
        // Two front draw latches spanning lid seam
        FillRect(9, 16, 11, 21, outline);
        FillRect(10, 17, 10, 20, latchCol);
        FillRect(20, 16, 22, 21, outline);
        FillRect(21, 17, 21, 20, latchCol);

        tex.SetPixels(px);
        tex.Apply();

        cachedCoolerIcon = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
        cachedCoolerIcon.name = "Icon_FishCooler_Sprite";
        return cachedCoolerIcon;
    }

    public static void ApplySlicedSprite(Image image, Sprite sprite, Color tint)
    {
        if (image == null) return;
        if (sprite != null)
        {
            image.sprite = sprite;
            image.type = sprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 0.5f;
            image.color = tint;
        }
        else
        {
            image.color = tint;
        }
    }

    public static void ApplyButtonSprites(Button button, Image image, Color tint)
    {
        if (image == null) return;
        Sprite normal = ButtonNormal;
        if (normal != null)
        {
            image.sprite = normal;
            image.type = normal.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 0.5f;
            image.color = tint;
        }
        else
        {
            image.color = tint;
        }

        if (button != null && normal != null)
        {
            SpriteState state = button.spriteState;
            if (ButtonHover != null) state.highlightedSprite = ButtonHover;
            if (ButtonPressed != null) state.pressedSprite = ButtonPressed;
            if (ButtonDisabled != null) state.disabledSprite = ButtonDisabled;
            button.spriteState = state;
        }
    }

    private static Sprite GetSprite(Sprite serialized, string editorPath, Vector4 border)
    {
        if (serialized != null) return serialized;
        if (runtimeSpriteCache.TryGetValue(editorPath, out Sprite cached) && cached != null)
        {
            return cached;
        }

#if UNITY_EDITOR
        Sprite direct = AssetDatabase.LoadAssetAtPath<Sprite>(editorPath);
        if (direct != null)
        {
            runtimeSpriteCache[editorPath] = direct;
            return direct;
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(editorPath);
        if (tex != null)
        {
            tex.filterMode = FilterMode.Point;
            Sprite created = Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                border);
            created.name = tex.name + "_RuntimeSprite";
            runtimeSpriteCache[editorPath] = created;
            return created;
        }
#endif
        return null;
    }

#if UNITY_EDITOR
    public static BlackwaterUIAssets BuildOrRefreshEditorAsset()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        string assetPath = $"Assets/Resources/{ResourcesAssetName}.asset";
        BlackwaterUIAssets asset = AssetDatabase.LoadAssetAtPath<BlackwaterUIAssets>(assetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<BlackwaterUIAssets>();
            AssetDatabase.CreateAsset(asset, assetPath);
        }

        // Import key PSX textures as crisp point-filtered Sprites with 9-slice borders from slices.json
        asset.panel = ImportAsSprite(FogThemeRoot + "/panel.png", new Vector4(5, 5, 5, 5));
        asset.window = ImportAsSprite(FogThemeRoot + "/window.png", new Vector4(5, 5, 5, 18));
        asset.dialogue = ImportAsSprite(FogThemeRoot + "/dialogue.png", new Vector4(6, 6, 6, 6));
        asset.tooltip = ImportAsSprite(FogThemeRoot + "/tooltip.png", new Vector4(4, 4, 4, 4));
        asset.examine = ImportAsSprite(FogThemeRoot + "/examine.png", new Vector4(12, 12, 12, 12));
        asset.buttonNormal = ImportAsSprite(FogThemeRoot + "/button_normal.png", new Vector4(4, 8, 4, 7));
        asset.buttonHover = ImportAsSprite(FogThemeRoot + "/button_hover.png", new Vector4(4, 8, 4, 7));
        asset.buttonPressed = ImportAsSprite(FogThemeRoot + "/button_pressed.png", new Vector4(4, 8, 4, 7));
        asset.buttonDisabled = ImportAsSprite(FogThemeRoot + "/button_disabled.png", new Vector4(4, 8, 4, 7));
        asset.progressBg = ImportAsSprite(FogThemeRoot + "/progress_bg.png", new Vector4(4, 4, 4, 4));
        asset.progressFill = ImportAsSprite(FogThemeRoot + "/progress_fill.png", new Vector4(2, 2, 2, 2));
        asset.sliderTrack = ImportAsSprite(FogThemeRoot + "/slider.png", new Vector4(4, 4, 4, 4));
        asset.sliderFill = ImportAsSprite(FogThemeRoot + "/slider_fill.png", new Vector4(2, 2, 2, 2));
        asset.grabber = ImportAsSprite(FogThemeRoot + "/grabber.png", Vector4.zero);
        asset.slot = ImportAsSprite(FogThemeRoot + "/slot.png", new Vector4(5, 19, 5, 18));
        asset.slotSelected = ImportAsSprite(FogThemeRoot + "/slot_selected.png", new Vector4(5, 19, 5, 18));
        asset.slotEquipped = ImportAsSprite(FogThemeRoot + "/slot_equipped.png", new Vector4(5, 19, 5, 18));
        asset.menuBand = ImportAsSprite(FogThemeRoot + "/menu_band.png", new Vector4(4, 7, 16, 6));
        asset.menuHover = ImportAsSprite(FogThemeRoot + "/menu_hover.png", new Vector4(4, 7, 16, 6));
        asset.divider = ImportAsSprite(FogThemeRoot + "/divider.png", Vector4.zero);

        asset.barSteady = ImportAsSprite(StatusRoot + "/bar_steady.png", Vector4.zero);
        asset.barHurt = ImportAsSprite(StatusRoot + "/bar_hurt.png", Vector4.zero);
        asset.barCritical = ImportAsSprite(StatusRoot + "/bar_critical.png", Vector4.zero);
        asset.barPoison = ImportAsSprite(StatusRoot + "/bar_poison.png", Vector4.zero);
        asset.ecgSteady = ImportAsSprite(StatusRoot + "/ecg_steady.png", Vector4.zero);
        asset.ecgHurt = ImportAsSprite(StatusRoot + "/ecg_hurt.png", Vector4.zero);
        asset.ecgCritical = ImportAsSprite(StatusRoot + "/ecg_critical.png", Vector4.zero);

        asset.iconSanityPill = ImportAsSprite(IconsLargeRoot + "/salve_tin.png", Vector4.zero);
        asset.iconPistol = ImportAsSprite(WeaponIconPath, Vector4.zero) ?? ImportAsSprite(IconsLargeRoot + "/pistol.png", Vector4.zero);
        asset.iconAmmo = ImportAsSprite(IconsLargeRoot + "/ammo_handgun.png", Vector4.zero);
        asset.iconSpotlight = ImportAsSprite(IconsLargeRoot + "/flashlight.png", Vector4.zero);
        asset.iconFirstAid = ImportAsSprite(IconsLargeRoot + "/first_aid_kit.png", Vector4.zero);
        asset.iconNote = ImportAsSprite(IconsLargeRoot + "/note.png", Vector4.zero);
        asset.iconKey = ImportAsSprite(IconsLargeRoot + "/key_skeleton.png", Vector4.zero);

        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        cachedAssets = asset;
        runtimeSpriteCache.Clear();
        return asset;
    }

    private static Sprite ImportAsSprite(string assetPath, Vector4 border)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);

        bool changed = false;
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            changed = true;
        }
        if (importer.spriteImportMode != SpriteImportMode.Single)
        {
            importer.spriteImportMode = SpriteImportMode.Single;
            changed = true;
        }
        if (!importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency = true;
            changed = true;
        }
        if (importer.filterMode != FilterMode.Point)
        {
            importer.filterMode = FilterMode.Point;
            changed = true;
        }
        if (importer.spriteBorder != border)
        {
            importer.spriteBorder = border;
            changed = true;
        }
        if (importer.mipmapEnabled)
        {
            importer.mipmapEnabled = false;
            changed = true;
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }
#endif
}
