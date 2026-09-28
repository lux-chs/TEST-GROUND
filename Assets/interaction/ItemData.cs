using UnityEngine;

[CreateAssetMenu(fileName = "NewItemData", menuName = "Inventory/Item Data")]
public class ItemData : ScriptableObject
{
    public string itemName;
    public Sprite icon;
    public GameObject worldPrefab;   // Prefab spawned when dropped (with collider & InteractableItem)
    public GameObject equippedPrefab;// Prefab spawned in hand (no physics, positioned for grip)
}