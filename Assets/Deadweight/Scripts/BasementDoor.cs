using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class BasementDoor : MonoBehaviour
{
    [Header("Door Pivot & Visuals")]
    [Tooltip("Transform that rotates open when unlocked. Defaults to this transform if empty.")]
    public Transform doorPivot;
    public Vector3 openLocalEulerAngles = new Vector3(0f, 95f, 0f);
    public float openSpeed = 3f;
    public Light basementRevealLight;

    [Header("Family Keepsakes & Grave Epilogue (Optional)")]
    [Tooltip("Optional root object inside the basement showing family keepsakes (photos, toys, coat).")]
    public GameObject keepsakeDisplayRoot;
    [Tooltip("Optional Transform where a peaceful grave-with-flowers vignette exists for the final epilogue.")]
    public Transform graveCameraViewPoint;

    [Header("Audio (Optional)")]
    public AudioSource audioSource;
    public AudioClip lockedRattleClip;
    public AudioClip unlockCreakClip;

    [Header("Ending Settings")]
    public string endingTitle = "AT PEACE — FLOWERS AT THEIR GRAVE";
    [TextArea(3, 6)]
    public string endingSummary = "Inside the basement were never bodies—only your wife's coat, your children's toys, and framed memories you couldn't bear to lose.\n\nStanding at their grave with fresh flowers in hand, you finally forgive yourself and smile at them.";

    private bool isUnlocked;
    private bool isOpen;
    private bool playerInRange;
    private bool endingTriggered;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Start()
    {
        if (doorPivot == null) doorPivot = transform;
        closedRotation = doorPivot.localRotation;
        openRotation = closedRotation * Quaternion.Euler(openLocalEulerAngles);

        if (basementRevealLight != null)
        {
            basementRevealLight.enabled = false;
        }

        if (keepsakeDisplayRoot != null)
        {
            keepsakeDisplayRoot.SetActive(false);
        }

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.OnTruthRevealed += UnlockDoor;
            if (InsanityManager.Instance.IsBossDefeated)
            {
                UnlockDoor();
            }
        }
    }

    void OnDestroy()
    {
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.OnTruthRevealed -= UnlockDoor;
        }
    }

    void Update()
    {
        if (isOpen && doorPivot != null)
        {
            doorPivot.localRotation = Quaternion.Slerp(doorPivot.localRotation, openRotation, Time.deltaTime * openSpeed);
        }

        if (!playerInRange || endingTriggered || Time.timeScale == 0f) return;

        if (!isUnlocked)
        {
            InsanityManager mgr = InsanityManager.Instance;
            float current = mgr != null ? mgr.insanity : 0f;
            bool bossReadyOrActive = mgr != null && (mgr.IsBossCatchReady || mgr.IsBossActive);

            string lockedPrompt = bossReadyOrActive
                ? "Basement Door (Locked) — Face what waits at the dock first"
                : $"Basement Door (Locked) — Something pulls at your memory ({Mathf.RoundToInt(current)}/100 Guilt)";

            DeadweightHUD.Instance?.ShowPrompt(lockedPrompt);
            if (Input.GetKeyDown(KeyCode.E))
            {
                if (audioSource != null && lockedRattleClip != null)
                {
                    audioSource.PlayOneShot(lockedRattleClip);
                }
                DeadweightHUD.Instance?.ShowNotification(
                    bossReadyOrActive ? "Go to the dock and face the water." : "Padlocked shut. Keep fishing... you have to remember.",
                    2.5f);
            }
        }
        else if (!isOpen)
        {
            DeadweightHUD.Instance?.ShowPrompt("Press [E] to open the Basement & remember");
            if (Input.GetKeyDown(KeyCode.E))
            {
                StartCoroutine(OpenBasementAndTransitionRoutine());
            }
        }
    }

    public void UnlockDoor()
    {
        if (isUnlocked) return;
        isUnlocked = true;

        if (basementRevealLight != null)
        {
            basementRevealLight.color = new Color(1f, 0.85f, 0.55f);
            basementRevealLight.enabled = true;
        }

        if (keepsakeDisplayRoot != null)
        {
            keepsakeDisplayRoot.SetActive(true);
        }

        if (audioSource != null && unlockCreakClip != null)
        {
            audioSource.PlayOneShot(unlockCreakClip);
        }
    }

    private IEnumerator OpenBasementAndTransitionRoutine()
    {
        isOpen = true;
        endingTriggered = true;
        DeadweightHUD.Instance?.HidePrompt();

        if (audioSource != null && unlockCreakClip != null)
        {
            audioSource.PlayOneShot(unlockCreakClip);
        }

        DeadweightHUD.Instance?.ShowNotification("Inside are your family's belongings—photos, toys, and her coat...", 3.0f);
        yield return new WaitForSeconds(2.6f);

        if (GameFlowManager.Instance != null)
        {
            GameFlowManager.Instance.TriggerGraveEnding(endingTitle, endingSummary, graveCameraViewPoint);
        }
        else
        {
            DeadweightHUD.Instance?.ShowEndScreen(endingTitle, endingSummary);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        playerInRange = true;
    }

    void OnTriggerExit(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        playerInRange = false;
        DeadweightHUD.Instance?.HidePrompt();
    }

    private bool IsPlayerCollider(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
