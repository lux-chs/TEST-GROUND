using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class HarborNPC : MonoBehaviour
{
    public enum NPCRole
    {
        Barnaby_Shopkeeper,
        RustyPete_Gunsmith,
        SisterMara_Lighthouse,
        BoyOnPier
    }

    private static int nearbyShopNpcCount;
    public static bool IsPlayerNearShopNpc => nearbyShopNpcCount > 0;

    public NPCRole role = NPCRole.Barnaby_Shopkeeper;
    private readonly HashSet<Collider> playerColliders = new HashSet<Collider>();
    private bool PlayerInRange => playerColliders.Count > 0;
    private bool IsShopNpc => role == NPCRole.Barnaby_Shopkeeper || role == NPCRole.RustyPete_Gunsmith;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        if (!PlayerInRange || Time.timeScale == 0f) return;

        // Avoid conflicting prompts while steering/riding the boat
        if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard) return;

        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        int day = loop != null ? loop.currentDay : 1;

        string prompt = role switch
        {
            NPCRole.Barnaby_Shopkeeper => "Barnaby (Shopkeeper): [E] Sell Fish & Buy Sanity Pills",
            NPCRole.RustyPete_Gunsmith => day < 3
                ? "Rusty Pete (Gunsmith): [E] Talk"
                : "Rusty Pete (Gunsmith): [E] Upgrade Gun (Damage / Reload / Clip)",
            NPCRole.SisterMara_Lighthouse => "Sister Mara (Lighthouse): [E] Upgrade Boat Spotlight  |  [F] Daily Sanity Blessing",
            NPCRole.BoyOnPier => "Boy on the Pier: [E] Talk",
            _ => "Press [E] to Talk"
        };
        DeadweightHUD.Instance?.ShowPrompt(prompt);

        if (Input.GetKeyDown(KeyCode.E))
        {
            DeadweightHUD.Instance?.HidePrompt();
            InteractPrimary();
        }
        else if (role == NPCRole.SisterMara_Lighthouse && Input.GetKeyDown(KeyCode.F))
        {
            DeadweightHUD.Instance?.HidePrompt();
            BlackwaterLoopManager.Instance?.TrySisterMaraBlessing();
        }
    }

    private void InteractPrimary()
    {
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        int day = loop != null ? loop.currentDay : 1;

        switch (role)
        {
            case NPCRole.Barnaby_Shopkeeper:
                if (day >= 5)
                {
                    DeadweightHUD.Instance?.ShowNotification("Barnaby: \"Shortages everywhere, kid. Sanity Pill prices went up.\"", 3.0f);
                }
                else if (day == 1)
                {
                    DeadweightHUD.Instance?.ShowNotification("Barnaby: \"Waters are calm today—fill your hold with cod and mackerel while you can.\"", 3.2f);
                }
                DeadweightInventoryUI.Instance?.Open(startOnShopPage: false);
                break;

            case NPCRole.RustyPete_Gunsmith:
                if (day < 3)
                {
                    DeadweightHUD.Instance?.ShowNotification("Rusty Pete: \"Something woke up in the deep. Come back Day 3—I'll have your gun ready.\"", 3.5f);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("Rusty Pete: \"Keep that rifle loaded for the voyage back. Upgrade damage, reload, and clip here.\"", 3.2f);
                    DeadweightInventoryUI.Instance?.Open(startOnShopPage: true);
                }
                break;

            case NPCRole.SisterMara_Lighthouse:
                if (loop != null && loop.UpgradeSpotlight())
                {
                    if (BoatController.ActiveBoat != null)
                    {
                        BoatController.ActiveBoat.RefreshSpotlightVisuals();
                    }
                }
                break;

            case NPCRole.BoyOnPier:
                if (loop != null && loop.JumpscaredToday)
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"Told you not to stay out when the water goes black... It almost got you.\"", 3.8f);
                }
                else if (day >= 6)
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"The sea remembers everyone who sinks here. Tomorrow is the last night.\"", 3.8f);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"Don't stay out when the water goes black, mister...\"", 3.2f);
                }
                break;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other) && playerColliders.Add(other) && playerColliders.Count == 1 && IsShopNpc)
        {
            nearbyShopNpcCount++;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (playerColliders.Remove(other) && playerColliders.Count == 0)
        {
            if (IsShopNpc)
            {
                nearbyShopNpcCount = Mathf.Max(0, nearbyShopNpcCount - 1);
            }
            DeadweightHUD.Instance?.HidePrompt();
        }
    }

    void OnDisable()
    {
        if (playerColliders.Count > 0)
        {
            if (IsShopNpc)
            {
                nearbyShopNpcCount = Mathf.Max(0, nearbyShopNpcCount - 1);
            }
            playerColliders.Clear();
        }
    }

    private static bool IsPlayer(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
