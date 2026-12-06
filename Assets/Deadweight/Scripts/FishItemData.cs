using UnityEngine;

/// <summary>
/// ScriptableObject that wraps a caught fish so it can sit in the hotbar,
/// be inspected, and sold from the inventory UI.
/// Created at runtime by InsanityManager.RegisterCatch.
/// </summary>
[CreateAssetMenu(fileName = "FishItem", menuName = "Deadweight/Fish Item")]
public class FishItemData : ItemData
{
    [Header("Catch Details")]
    public string fishName;
    public string flavorText;
    public float weightKg;
    public FishRarity rarity = FishRarity.Common;
    public bool isHallucination;
    public int sellValue;
    public int caughtOnDay;
}
