using UnityEngine;

/// <summary>
/// Runtime & Editor ScriptableObject holding references to existing PSX Horror UI
/// and item icon sprites so they work in both Editor Play Mode and standalone builds.
/// </summary>
public class BlackwaterUIAssets : ScriptableObject
{
    [Header("PSX Fog Theme Sprites")]
    public Sprite panel;
    public Sprite window;
    public Sprite dialogue;
    public Sprite tooltip;
    public Sprite examine;
    public Sprite buttonNormal;
    public Sprite buttonHover;
    public Sprite buttonPressed;
    public Sprite buttonDisabled;
    public Sprite progressBg;
    public Sprite progressFill;
    public Sprite sliderTrack;
    public Sprite sliderFill;
    public Sprite grabber;
    public Sprite slot;
    public Sprite slotSelected;
    public Sprite slotEquipped;
    public Sprite menuBand;
    public Sprite menuHover;
    public Sprite divider;

    [Header("Status Bars")]
    public Sprite barSteady;
    public Sprite barHurt;
    public Sprite barCritical;
    public Sprite barPoison;
    public Sprite ecgSteady;
    public Sprite ecgHurt;
    public Sprite ecgCritical;

    [Header("Item Icons")]
    public Sprite iconSanityPill;   // salve_tin
    public Sprite iconPistol;       // pistol / Weapon_02_Icon
    public Sprite iconAmmo;         // ammo_handgun
    public Sprite iconSpotlight;    // flashlight
    public Sprite iconFirstAid;     // first_aid_kit
    public Sprite iconNote;         // note
    public Sprite iconKey;          // key_skeleton
}
