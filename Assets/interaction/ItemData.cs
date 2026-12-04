using UnityEngine;

public enum ItemType
{
    None,
    FishingRod,
    Rifle,
    Fish,
    Consumable,
    KeyItem,
    FishCooler
}

[CreateAssetMenu(fileName = "NewItemData", menuName = "Inventory/Item Data")]
public class ItemData : ScriptableObject
{
    [Header("Identity")]
    public string itemName;
    public ItemType itemType = ItemType.None;
    public Sprite icon;

    [Header("Prefabs")]
    public GameObject worldPrefab;    // Prefab spawned when dropped (with collider & InteractableItem)
    public GameObject equippedPrefab; // Prefab spawned in hand (no physics, positioned for grip)

    [Header("Hand Socket Offset (Optional)")]
    public Vector3 equippedLocalPosition = Vector3.zero;
    public Vector3 equippedLocalEulerAngles = Vector3.zero;
}
