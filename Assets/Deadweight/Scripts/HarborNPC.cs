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

    public NPCRole role = NPCRole.Barnaby_Shopkeeper;
    private bool playerInRange;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        if (!playerInRange || Time.timeScale == 0f) return;

        string prompt = role switch
        {
            NPCRole.Barnaby_Shopkeeper => "Barnaby (Shopkeeper): [E] Sell Fish & Buy Pills",
            NPCRole.RustyPete_Gunsmith => "Rusty Pete (Gunsmith): [E] Talk / Upgrade Gun",
            NPCRole.SisterMara_Lighthouse => "Sister Mara (Lighthouse): [E] Upgrade Spotlight / [F] Daily Blessing",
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
                    DeadweightHUD.Instance?.ShowNotification("Barnaby: \"Shortages everywhere, kid. Pill prices went up.\"", 3.0f);
                }
                DeadweightInventoryUI.Instance?.Open();
                break;

            case NPCRole.RustyPete_Gunsmith:
                if (day < 3)
                {
                    DeadweightHUD.Instance?.ShowNotification("Rusty Pete: \"Something woke up in the deep. Come back Day 3—I'll have your gun ready.\"", 3.5f);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("Rusty Pete: \"Keep that rifle loaded. Upgrade it in the shop if the dark gets thick.\"", 3.0f);
                    DeadweightInventoryUI.Instance?.Open();
                }
                break;

            case NPCRole.SisterMara_Lighthouse:
                loop?.UpgradeSpotlight();
                break;

            case NPCRole.BoyOnPier:
                if (loop != null && loop.JumpscaredToday)
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"Told you not to stay out when the water goes black...\"", 3.5f);
                }
                else if (day >= 6)
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"The lake remembers everyone who sinks. Tomorrow is the last night.\"", 3.5f);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("Boy on the Pier: \"Don't stay out when the water goes black, mister...\"", 3.0f);
                }
                break;
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null)
        {
            playerInRange = false;
            DeadweightHUD.Instance?.HidePrompt();
        }
    }
}
