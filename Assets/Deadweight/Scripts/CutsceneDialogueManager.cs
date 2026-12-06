using System;
using System.Collections.Generic;
using UnityEngine;

public class CutsceneDialogueManager : MonoBehaviour
{
    [Serializable]
    public class DialogueLine
    {
        public string speaker;
        [TextArea(2, 4)]
        public string line;
    }

    public static CutsceneDialogueManager Instance { get; private set; }

    [Header("Revelation Cutscene Lines")]
    public List<DialogueLine> truthDialogueLines = new List<DialogueLine>
    {
        new DialogueLine { speaker = "His Wife", line = "Stop shaking, my love... Look at me. It isn't a monster standing in front of you." },
        new DialogueLine { speaker = "Fisherman", line = "No... the blood in the water, the hands, the basement... I thought I had done something unforgivable." },
        new DialogueLine { speaker = "His Wife", line = "You didn't hurt us. Remember that night—when the robbers broke into our home while you were still on the road." },
        new DialogueLine { speaker = "His Wife", line = "I fought back to shield our children... I did everything I could, but they showed no mercy. They shot us." },
        new DialogueLine { speaker = "Fisherman", line = "I remember walking home... Seeing the house from afar and feeling something was wrong. Then I saw the front door standing open..." },
        new DialogueLine { speaker = "Fisherman", line = "I ran inside and froze. I was too late to save you... Too late to save our kids." },
        new DialogueLine { speaker = "His Wife", line = "Your mind couldn't bear the guilt of arriving too late. Every day you fished alone, that guilt twisted into nightmares." },
        new DialogueLine { speaker = "His Wife", line = "There is no body hidden under the basement. Only the things we left behind—our photos, the children's toys, my coat—everything you locked away to hold onto us." },
        new DialogueLine { speaker = "His Wife", line = "Let go of the blame, and come say goodbye properly. Go to the basement, and bring us flowers." }
    };

    private BossEnemy activeBoss;
    private int lineIndex;
    private bool isPlayingCutscene;
    private bool isRevealingLine;
    private float revealCharsFloat;
    private float postRevealPauseTimer;
    private string currentFullLine = "";

    [Header("Cutscene Pacing")]
    [Tooltip("Characters revealed per second during the ending revelation dialogue.")]
    public float charactersPerSecond = 26f;
    public float postRevealUnlockDelay = 0.25f;

    [Header("Cutscene Camera")]
    public float cameraTransitionSpeed = 4.5f;
    public float cutsceneFov = 46f;

    private Camera mainCam;
    private ThirdPersonOrbitCamBasic orbitCam;
    private Transform playerTransform;
    private Vector3 savedCamPos;
    private Quaternion savedCamRot;
    private float savedCamFov;
    private Vector3 targetCamPos;
    private Quaternion targetCamRot;
    private float cutsceneTimer;

    public bool IsPlayingCutscene => isPlayingCutscene;
    public bool IsPlaying => isPlayingCutscene;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Update()
    {
        if (!isPlayingCutscene) return;

        cutsceneTimer += Time.unscaledDeltaTime;
        UpdateCutsceneCamera();
        UpdateTypewriterReveal();

        // Only allow advancing once the current dialogue text block has completely finished displaying
        if (!isRevealingLine && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return)))
        {
            AdvanceLine();
        }
    }

    private void UpdateTypewriterReveal()
    {
        if (!isRevealingLine) return;

        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud == null || hud.dialogueBodyText == null)
        {
            isRevealingLine = false;
            hud?.SetDialogueContinueReady(true, lineIndex + 1, truthDialogueLines.Count);
            return;
        }

        int totalChars = hud.dialogueBodyText.textInfo.characterCount;
        if (totalChars <= 0) totalChars = currentFullLine.Length;

        if (hud.dialogueBodyText.maxVisibleCharacters < totalChars)
        {
            revealCharsFloat += Time.unscaledDeltaTime * Mathf.Max(8f, charactersPerSecond);
            hud.dialogueBodyText.maxVisibleCharacters = Mathf.Min(totalChars, Mathf.FloorToInt(revealCharsFloat));
        }
        else
        {
            hud.dialogueBodyText.maxVisibleCharacters = int.MaxValue;
            postRevealPauseTimer += Time.unscaledDeltaTime;
            if (postRevealPauseTimer >= postRevealUnlockDelay)
            {
                isRevealingLine = false;
                hud.SetDialogueContinueReady(true, lineIndex + 1, truthDialogueLines.Count);
            }
        }
    }

    public void StartTruthCutscene(BossEnemy boss)
    {
        if (isPlayingCutscene) return;
        activeBoss = boss;
        if (activeBoss != null)
        {
            activeBoss.ForceRevealPhase2WifeFace();
        }
        lineIndex = 0;
        cutsceneTimer = 0f;
        isPlayingCutscene = true;

        SetupCutsceneCamera();

        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        ShowCurrentLine();
    }

    public void AdvanceLine()
    {
        if (!isPlayingCutscene || isRevealingLine) return;
        lineIndex++;

        if (lineIndex >= truthDialogueLines.Count)
        {
            EndCutscene();
        }
        else
        {
            ShowCurrentLine();
        }
    }

    private void ShowCurrentLine()
    {
        if (lineIndex < 0 || lineIndex >= truthDialogueLines.Count) return;
        DialogueLine current = truthDialogueLines[lineIndex];
        ComputeCutsceneShot(current.speaker);

        currentFullLine = current.line ?? "";
        revealCharsFloat = 0f;
        postRevealPauseTimer = 0f;
        isRevealingLine = true;

        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud != null)
        {
            // Hide/disable Continue button until the full text block finishes displaying
            hud.ShowDialogue(current.speaker, currentFullLine, lineIndex + 1, truthDialogueLines.Count, continueReady: false);
            if (hud.dialogueBodyText != null)
            {
                hud.dialogueBodyText.ForceMeshUpdate();
                hud.dialogueBodyText.maxVisibleCharacters = 0;
            }
        }
    }

    private void EndCutscene()
    {
        isPlayingCutscene = false;
        DeadweightHUD.Instance?.HideDialogue();
        RestoreCutsceneCamera();

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.CompleteTruthCutscene(activeBoss);
        }
        else if (activeBoss != null)
        {
            activeBoss.VanishAfterCutscene();
        }

        activeBoss = null;
    }

    private void SetupCutsceneCamera()
    {
        mainCam = Camera.main;
        if (mainCam == null) return;

        savedCamPos = mainCam.transform.position;
        savedCamRot = mainCam.transform.rotation;
        savedCamFov = mainCam.fieldOfView;

        orbitCam = mainCam.GetComponent<ThirdPersonOrbitCamBasic>();
        if (orbitCam != null) orbitCam.enabled = false;

        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        playerTransform = playerObj != null ? playerObj.transform : null;
    }

    private void ComputeCutsceneShot(string speaker)
    {
        if (mainCam == null) return;

        Transform bossTr = activeBoss != null ? activeBoss.transform : null;
        if (bossTr == null && playerTransform == null)
        {
            targetCamPos = savedCamPos;
            targetCamRot = savedCamRot;
            return;
        }

        Vector3 bossPos = bossTr != null ? bossTr.position + Vector3.up * 1.45f : playerTransform.position + playerTransform.forward * 4f + Vector3.up * 1.45f;
        Vector3 playerPos = playerTransform != null ? playerTransform.position + Vector3.up * 1.45f : bossPos - Vector3.forward * 4f;
        Vector3 toBoss = (bossPos - playerPos);
        Vector3 dir = toBoss.sqrMagnitude > 0.01f ? toBoss.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;

        if (speaker != null && speaker.IndexOf("Wife", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // Medium close-up on His Wife from over the Fisherman's shoulder
            targetCamPos = bossPos - dir * 2.6f + right * 0.65f + Vector3.up * 0.15f;
            targetCamRot = Quaternion.LookRotation((bossPos - targetCamPos).normalized, Vector3.up);
        }
        else if (speaker != null && speaker.IndexOf("Fisherman", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // Reverse angle on the Fisherman
            targetCamPos = playerPos + dir * 2.4f - right * 0.65f + Vector3.up * 0.2f;
            targetCamRot = Quaternion.LookRotation((playerPos - targetCamPos).normalized, Vector3.up);
        }
        else
        {
            // Wide two-shot
            Vector3 mid = (bossPos + playerPos) * 0.5f;
            targetCamPos = mid + right * 3.8f + Vector3.up * 0.6f;
            targetCamRot = Quaternion.LookRotation((mid - targetCamPos).normalized, Vector3.up);
        }
    }

    private void UpdateCutsceneCamera()
    {
        if (mainCam == null) return;

        float dt = Time.unscaledDeltaTime;
        Vector3 subtleDrift = mainCam.transform.right * (Mathf.Sin(cutsceneTimer * 0.45f) * 0.08f);
        mainCam.transform.position = Vector3.Lerp(mainCam.transform.position, targetCamPos + subtleDrift, dt * cameraTransitionSpeed);
        mainCam.transform.rotation = Quaternion.Slerp(mainCam.transform.rotation, targetCamRot, dt * cameraTransitionSpeed);
        mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, cutsceneFov, dt * cameraTransitionSpeed);
    }

    private void RestoreCutsceneCamera()
    {
        if (mainCam != null)
        {
            mainCam.transform.position = savedCamPos;
            mainCam.transform.rotation = savedCamRot;
            mainCam.fieldOfView = savedCamFov;
        }
        if (orbitCam != null) orbitCam.enabled = true;
    }
}
