using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dock/shoreline trigger zone that enables fishing when the player stands inside it.
/// </summary>
[RequireComponent(typeof(Collider))]
public class FishingZone : MonoBehaviour
{
    [SerializeField] private string playerTag = "Player";

    [Header("Lobby & Upgrade Compatibility")]
    public float maxBiteDelay = 4.5f;
    public int bossReelTapsRequired = 12;
    public float bossStruggleDecayRate = 1.0f;
    public bool hasReinforcedTacklePerk;

    public bool IsPlayerInZone => manualPlayerInZone || playerColliders.Count > 0;
    private bool manualPlayerInZone;
    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();

    public void SetManualPlayerInZone(bool inZone)
    {
        manualPlayerInZone = inZone;
    }

    public void ApplyDifficultyBaseline()
    {
        maxBiteDelay = 4.5f;
        bossReelTapsRequired = 12;
        bossStruggleDecayRate = 1.0f;
        if (hasReinforcedTacklePerk) ApplyReinforcedTacklePerk();
    }

    public void ApplyRodUpgrade(int tierIndex)
    {
        int clampedTier = Mathf.Max(0, tierIndex);
        maxBiteDelay = Mathf.Max(1.5f, 4.5f - clampedTier * 0.5f);
        bossReelTapsRequired = Mathf.Max(6, 12 - clampedTier * 2);
        bossStruggleDecayRate = Mathf.Max(0.35f, 1.0f - clampedTier * 0.15f);
        if (hasReinforcedTacklePerk) ApplyReinforcedTacklePerk();
    }

    public void ApplyReinforcedTacklePerk()
    {
        hasReinforcedTacklePerk = true;
        maxBiteDelay = Mathf.Min(maxBiteDelay, 2.75f);
        bossReelTapsRequired = Mathf.Max(6, bossReelTapsRequired - 3);
        bossStruggleDecayRate = Mathf.Min(bossStruggleDecayRate, 0.5f);
    }

    private void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        FishingController controller = other.GetComponentInParent<FishingController>();
        if (!other.CompareTag(playerTag) && controller == null) return;
        if (!playerColliders.Add(other)) return;

        if (controller != null)
        {
            controller.SetActiveZone(this);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        FishingController controller = other.GetComponentInParent<FishingController>();
        if (!other.CompareTag(playerTag) && controller == null) return;
        if (!playerColliders.Remove(other)) return;

        if (!IsPlayerInZone && controller != null)
        {
            controller.ClearActiveZone(this);
        }
    }

    private void OnDisable()
    {
        foreach (Collider playerCollider in playerColliders)
        {
            FishingController controller = playerCollider != null
                ? playerCollider.GetComponentInParent<FishingController>()
                : null;
            if (controller != null)
            {
                controller.ClearActiveZone(this);
            }
        }

        playerColliders.Clear();
        manualPlayerInZone = false;
    }
}
