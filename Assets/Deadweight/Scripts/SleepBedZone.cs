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
        if (!playerInRange || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null || mgr.IsBedSequenceActive) return;

        if (mgr.IsLastDay)
        {
            DeadweightHUD.Instance?.ShowPrompt("Final Day — Speak to Foreman Vance and face what waits in the deep.");
            return;
        }

        switch (mgr.CurrentPhase)
        {
            case InsanityManager.DailyPhase.Morning_FreeRoam:
                DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed — It's still morning. Talk to Foreman Vance by the pier to start Day {mgr.currentDay}.");
                break;

            case InsanityManager.DailyPhase.Sunset_QuestActive:
                int remaining = Mathf.Max(0, mgr.TargetCatchesToday - mgr.CatchesToday);
                if (remaining > 0)
                {
                    DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed — Catch {remaining} more fish ({mgr.CatchesToday}/{mgr.TargetCatchesToday}), then report to Foreman Vance.");
                }
                else
                {
                    DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — Report to Foreman Vance by the pier to turn in your job before sleeping.");
                }
                break;

            case InsanityManager.DailyPhase.Night_TurnInRequired:
                DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — Talk to Foreman Vance by the pier to turn in today's job first.");
                break;

            case InsanityManager.DailyPhase.Night_ReadyToSleep:
                DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed  —  [E] Sleep to Day {mgr.currentDay + 1} (+20 HP)");
                if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
                {
                    mgr.SleepToNextDay();
                    DeadweightHUD.Instance?.HidePrompt();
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
