using UnityEngine;

[RequireComponent(typeof(Collider))]
public class FishmongerNPC : MonoBehaviour
{
    private bool playerInRange;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        if (!playerInRange || Time.timeScale == 0f) return;

        DeadweightHUD.Instance?.ShowPrompt("Fishmonger: Press [E] to Sell Fish & Buy Gear");
        if (Input.GetKeyDown(KeyCode.E))
        {
            DeadweightHUD.Instance?.HidePrompt();
            DeadweightInventoryUI.Instance?.Open();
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
