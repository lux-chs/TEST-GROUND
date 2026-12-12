using UnityEngine;

[RequireComponent(typeof(Collider))]
public class SleepBedZone : MonoBehaviour
{
    private bool playerInRange;
    private Outline interactOutline;

    void Awake()
    {
        GameObject targetObj = transform.parent != null && GetComponentInChildren<Renderer>() == null
            ? transform.parent.gameObject
            : gameObject;
        interactOutline = targetObj.GetComponent<Outline>();
        if (interactOutline == null) interactOutline = targetObj.AddComponent<Outline>();
        interactOutline.OutlineColor = new Color(1.0f, 0.90f, 0.42f, 0.34f);
        interactOutline.ShowOutline(false);
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Update()
    {
        bool canHighlight = playerInRange
                            && !BlackwaterInputGuard.IsUiBlockingGameplay
                            && (InsanityManager.Instance == null || !InsanityManager.Instance.IsBedSequenceActive);
        if (interactOutline != null && interactOutline.enabled != canHighlight)
        {
            interactOutline.ShowOutline(canHighlight);
        }

        if (!playerInRange || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr == null || mgr.IsBedSequenceActive) return;

        bool monstersNearby = ShadowEnemy.ActiveEnemies.Count > 0 || BossEnemy.ActiveBosses.Count > 0;

        if (mgr.IsPeaceRestored || mgr.IsBossDefeated)
        {
            DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — The fog has lifted. Go to your cabin basement.");
        }
        else if (monstersNearby)
        {
            DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — [E] Rest (Danger Nearby!)");
        }
        else if (mgr.IsLastDay)
        {
            DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — [E] Rest (Final Day)");
        }
        else
        {
            switch (mgr.CurrentPhase)
            {
                case InsanityManager.DailyPhase.Morning_FreeRoam:
                    DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed — [E] Rest (Talk to Foreman Vance to start Day {mgr.currentDay})");
                    break;

                case InsanityManager.DailyPhase.Sunset_QuestActive:
                    int remaining = Mathf.Max(0, mgr.TargetCatchesToday - mgr.CatchesToday);
                    if (remaining > 0)
                    {
                        DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed — [E] Rest (Quota: {mgr.CatchesToday}/{mgr.TargetCatchesToday} fish)");
                    }
                    else
                    {
                        DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — [E] Rest (Report to Foreman Vance first)");
                    }
                    break;

                case InsanityManager.DailyPhase.Night_TurnInRequired:
                    DeadweightHUD.Instance?.ShowPrompt("Cabin Bed — [E] Rest (Report to Foreman Vance first)");
                    break;

                case InsanityManager.DailyPhase.Night_ReadyToSleep:
                    DeadweightHUD.Instance?.ShowPrompt($"Cabin Bed  —  [E] Sleep to Day {mgr.currentDay + 1} (+20 HP)");
                    break;
            }
        }

        if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
        {
            if (mgr.IsPeaceRestored || mgr.IsBossDefeated)
            {
                DeadweightHUD.Instance?.ShowActionError("The fog has lifted — go down to your cabin basement to face what you locked away.", 3.6f);
                return;
            }

            if (monstersNearby)
            {
                DeadweightHUD.Instance?.ShowActionError("You may not rest now, there are monsters nearby", 3.6f);
                return;
            }

            if (mgr.IsLastDay)
            {
                DeadweightHUD.Instance?.ShowActionError("You cannot rest on the final day — face what waits in the deep.", 3.4f);
                return;
            }

            if (mgr.IsReadyToSleep)
            {
                mgr.SleepToNextDay();
                DeadweightHUD.Instance?.HidePrompt();
                return;
            }

            if (mgr.CurrentPhase == InsanityManager.DailyPhase.Night_TurnInRequired || mgr.CanTurnInQuest)
            {
                DeadweightHUD.Instance?.ShowActionError("Report to Foreman Vance before resting", 3.6f);
                return;
            }

            if (mgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam)
            {
                DeadweightHUD.Instance?.ShowActionError($"It's still morning — report to Foreman Vance to start Day {mgr.currentDay} before resting.", 3.6f);
                return;
            }

            int left = Mathf.Max(0, mgr.TargetCatchesToday - mgr.CatchesToday);
            DeadweightHUD.Instance?.ShowActionError($"Finish your shift ({left} fish left) and report to Foreman Vance before resting.", 3.6f);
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
