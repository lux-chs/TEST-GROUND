using UnityEngine;

[RequireComponent(typeof(Collider))]
public class SleepBedZone : MonoBehaviour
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

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null) return;

        if (mgr.IsLastDay)
        {
            DeadweightHUD.Instance?.ShowPrompt("Final Day — Finish your catches at the dock.");
            return;
        }

        if (mgr.IsQuotaMetToday)
        {
            DeadweightHUD.Instance?.ShowPrompt($"Press [E] to Sleep (Advance to Day {mgr.currentDay + 1})");
            if (Input.GetKeyDown(KeyCode.E))
            {
                mgr.SleepToNextDay();
                DeadweightHUD.Instance?.HidePrompt();
            }
        }
        else
        {
            int remaining = Mathf.Max(0, mgr.TargetCatchesToday - mgr.CatchesToday);
            DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed — Catch {remaining} more before sleeping ({mgr.CatchesToday}/{mgr.TargetCatchesToday})");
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
