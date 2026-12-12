using UnityEngine;

/// <summary>
/// Runtime MonoBehaviour placed on caught-fish world objects so they can be
/// picked up into the hotbar and inspected using DeepLure3D fish visuals
/// scaled accurately to the fish's rolled weight.
/// </summary>
public class CaughtFishItem : MonoBehaviour
{
    public string fishName;
    public string flavorText;
    public float weightKg;
    public FishRarity rarity = FishRarity.Common;
    public bool isHallucination;
    public int sellValue;

    // ── Visual builder (DeepLure3D + weight-accurate sizing) ────────────────
    public static GameObject CreateFishPrefab(
        string name, float weightKg, bool isHallucination,
        Vector3 worldPos, Quaternion rot, Transform parent = null)
    {
        DeepLureFishCatalog.FishSpeciesDef def = DeepLureFishCatalog.FindSpecies(name);
        GameObject root = DeepLureFishCatalog.BuildFishVisual(def, weightKg, isHallucination, catchDisplayName: name);
        root.name = $"Fish_{name}";
        root.transform.SetPositionAndRotation(worldPos, rot);
        if (parent != null) root.transform.SetParent(parent, true);

        CaughtFishItem meta = root.AddComponent<CaughtFishItem>();
        meta.fishName = def != null ? def.displayName : name;
        meta.flavorText = def != null ? def.flavorText : string.Empty;
        meta.weightKg = weightKg;
        meta.rarity = isHallucination ? FishRarity.Anomaly : (def != null ? def.rarity : FishRarity.Common);
        meta.isHallucination = isHallucination;
        meta.sellValue = DeepLureFishCatalog.CalculateSellValue(def, weightKg, isHallucination);

        float lengthMeters = DeepLureFishCatalog.ComputeTargetLengthMeters(def, weightKg);
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = Vector3.zero;
        col.size = new Vector3(
            Mathf.Clamp(lengthMeters * 0.35f, 0.16f, 2.2f),
            Mathf.Clamp(lengthMeters * 0.42f, 0.16f, 2.4f),
            Mathf.Clamp(lengthMeters, 0.22f, 7.5f));

        return root;
    }
}
