using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class FishmongerNPC : MonoBehaviour
{
    private static int nearbySellerCount;
    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();

    public static bool IsPlayerNearSeller => nearbySellerCount > 0;
    private bool PlayerInRange => playerColliders.Count > 0;

    private HarborNPC companionHarborNpc;

    void Awake()
    {
        companionHarborNpc = GetComponent<HarborNPC>();
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        if (companionHarborNpc != null) return;
        if (!PlayerInRange || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        DeadweightHUD.Instance?.ShowPrompt("Barnaby (Shopkeeper)  —  [E] Sell Fish, Pills & Perks");
        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            DeadweightHUD.Instance?.HidePrompt();
            DeadweightInventoryUI.Instance?.Open();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other) && playerColliders.Add(other) && playerColliders.Count == 1)
        {
            nearbySellerCount++;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (playerColliders.Remove(other) && playerColliders.Count == 0)
        {
            nearbySellerCount = Mathf.Max(0, nearbySellerCount - 1);
            DeadweightHUD.Instance?.HidePrompt();
            if (!IsPlayerNearSeller && DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
            {
                DeadweightInventoryUI.Instance.Close();
            }
        }
    }

    void OnDisable()
    {
        if (playerColliders.Count > 0)
        {
            nearbySellerCount = Mathf.Max(0, nearbySellerCount - 1);
            playerColliders.Clear();
            if (!IsPlayerNearSeller && DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
            {
                DeadweightInventoryUI.Instance.Close();
            }
        }
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
