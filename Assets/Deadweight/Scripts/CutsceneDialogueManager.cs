using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full 3D cinematic post-boss backstory revelation cutscene:
/// - Act I (Lines 1-2): Present-day moonlight confrontation over the dark sea between Fisherman & His Wife.
/// - Act II (Lines 3-6): 3D Memory Flashback staged at Cabin_House with 3D family & intruder silhouettes
///   re-enacting the break-in, her defense of the children, the Fisherman walking home to the open door,
///   and arriving too late.
/// - Act III (Lines 7-9): Return to the calm sea, warm cutaway to the Basement Shed Door of keepsakes,
///   and final peaceful farewell.
/// Includes 2.39:1 animated letterbox bars, memory flash & sepia/moonlight overlays, haunting procedural
/// score + distant gunshot cue, typewriter dialogue (click/Space to finish reveal or advance), and cleanup.
/// </summary>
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
    public float charactersPerSecond = 28f;
    public float postRevealAutoAdvanceDelay = 2.6f;

    [Header("Cutscene Camera")]
    public float cameraTransitionSpeed = 3.2f;
    public float cutsceneFov = 44f;

    private Camera mainCam;
    private ThirdPersonOrbitCamBasic orbitCam;
    private bool savedOrbitEnabled;
    private Transform playerTransform;
    private Vector3 savedCamPos;
    private Quaternion savedCamRot;
    private float savedCamFov = 60f;

    // Live shot track (smooth cinematic dolly from shotStart -> shotEnd)
    private Vector3 shotStartPos;
    private Vector3 shotEndPos;
    private Vector3 shotStartLook;
    private Vector3 shotEndLook;
    private float shotStartFov = 46f;
    private float shotEndFov = 42f;
    private float shotDuration = 7.0f;
    private float shotElapsed;
    private float cameraShakeAmp;
    private float cutsceneTimer;
    private bool instantSnapNextShot;

    // 3D Backstory Memory Stage (spawned temporarily at Cabin_House during Act II)
    private GameObject memoryStageRoot;
    private GameObject memoryRobbersGroup;
    private GameObject memoryFamilyGroup;
    private GameObject memoryFishermanActor;
    private Light memoryDramaticLight;
    private Light memoryBasementGlowLight;
    private Vector3 cabinFrontAnchor;
    private Vector3 cabinFrontForward;
    private Vector3 cabinFrontRight;
    private Vector3 memoryFishermanStartPos;
    private Vector3 memoryFishermanEndPos;

    // Cinematic Overlay UI (letterbox bars, memory tint, flash, act caption)
    private GameObject cinemaOverlayRoot;
    private RectTransform topBarRt;
    private RectTransform bottomBarRt;
    private Image memoryTintOverlay;
    private Image flashOverlay;
    private TextMeshProUGUI actHeaderText;
    private CutsceneSkipWidget skipWidget;
    private const string BackstoryCutsceneId = "PostBossBackstory";
    private float targetMemoryTintAlpha;
    private Color targetMemoryTintColor = new Color(0.08f, 0.14f, 0.24f, 0f);
    private float flashAlpha;
    private Color flashColor = Color.white;
    private float letterboxLerp;

    // Procedural emotional score + gunshot audio cue
    private AudioSource scoreSource;
    private AudioSource sfxSource;
    private static AudioClip cachedScoreClip;
    private static AudioClip cachedGunshotClip;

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

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        CleanupCutsceneResourcesImmediate();
    }

    public void ForceStopForDevPreview()
    {
        if (!isPlayingCutscene && memoryStageRoot == null && cinemaOverlayRoot == null) return;
        StopAllCoroutines();
        isPlayingCutscene = false;
        skipWidget?.HideAndReset();
        DeadweightHUD.Instance?.HideDialogue();
        CleanupCutsceneResourcesImmediate();
        RestoreCutsceneCamera();
        Time.timeScale = 1f;
        activeBoss = null;
    }

    void Update()
    {
        if (!isPlayingCutscene) return;

        float dt = Time.unscaledDeltaTime;
        cutsceneTimer += dt;
        shotElapsed += dt;

        UpdateCutsceneCamera(dt);
        UpdateMemoryStageAnimation(dt);
        UpdateCinemaOverlays(dt);
        UpdateTypewriterReveal(dt);

        if (skipWidget != null && skipWidget.UpdateSkip())
        {
            EndCutscene();
            return;
        }
    }

    private void UpdateTypewriterReveal(float dt)
    {
        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud == null || hud.dialogueBodyText == null)
        {
            postRevealPauseTimer += dt;
            if (postRevealPauseTimer >= postRevealAutoAdvanceDelay)
            {
                AdvanceLine();
            }
            return;
        }

        int totalChars = hud.dialogueBodyText.textInfo.characterCount;
        if (totalChars <= 0) totalChars = currentFullLine.Length;

        if (isRevealingLine && hud.dialogueBodyText.maxVisibleCharacters < totalChars)
        {
            revealCharsFloat += dt * Mathf.Max(10f, charactersPerSecond);
            hud.dialogueBodyText.maxVisibleCharacters = Mathf.Min(totalChars, Mathf.FloorToInt(revealCharsFloat));
        }
        else
        {
            isRevealingLine = false;
            hud.dialogueBodyText.maxVisibleCharacters = int.MaxValue;
            postRevealPauseTimer += dt;
            if (postRevealPauseTimer >= postRevealAutoAdvanceDelay)
            {
                AdvanceLine();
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
        letterboxLerp = 0f;
        isPlayingCutscene = true;

        // Keep Time.timeScale = 1 so waves, lanterns, and 3D character Idle animations stay alive
        Time.timeScale = 1f;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        SetPlayerMovementFrozen(true);

        SetupCutsceneCamera();
        EnsureCinemaOverlayUI();
        if (cinemaOverlayRoot != null) cinemaOverlayRoot.SetActive(true);
        skipWidget?.BeginCutscene(BackstoryCutsceneId);
        StartEmotionalScore();

        // Trigger gentle opening moonlight flash as the mist parts
        TriggerFlash(new Color(0.88f, 0.92f, 1.0f, 1f), 0.72f);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        ShowCurrentLine();
    }

    public void AdvanceLine()
    {
        if (!isPlayingCutscene) return;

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

        StageAndFrameBeat(lineIndex, current.speaker);

        currentFullLine = current.line ?? "";
        revealCharsFloat = 0f;
        postRevealPauseTimer = 0f;
        isRevealingLine = true;

        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud != null)
        {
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
        skipWidget?.MarkCompleted();
        skipWidget?.HideAndReset();
        DeadweightHUD.Instance?.HideDialogue();
        CleanupCutsceneResourcesImmediate();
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

    // -------------------------------------------------------------------------
    // 3-ACT 3D CINEMATIC STAGING & BACKSTORY FLASHBACK DIRECTION
    // -------------------------------------------------------------------------
    private void StageAndFrameBeat(int beat, string speaker)
    {
        shotElapsed = 0f;
        cameraShakeAmp = 0f;
        instantSnapNextShot = false;

        Transform bossTr = activeBoss != null ? activeBoss.transform : null;
        Vector3 bossHead = bossTr != null
            ? bossTr.position + Vector3.up * 1.52f
            : (playerTransform != null ? playerTransform.position + playerTransform.forward * 4.5f + Vector3.up * 1.52f : new Vector3(0f, 1.52f, 14f));
        Vector3 playerHead = playerTransform != null
            ? playerTransform.position + Vector3.up * 1.52f
            : bossHead - Vector3.forward * 4.5f;

        Vector3 toBoss = bossHead - playerHead;
        toBoss.y = 0f;
        Vector3 seaDir = toBoss.sqrMagnitude > 0.01f ? toBoss.normalized : Vector3.forward;
        Vector3 seaRight = Vector3.Cross(Vector3.up, seaDir).normalized;

        // Ensure Fisherman and Wife face each other cleanly on the water
        if (playerTransform != null && bossTr != null)
        {
            bossTr.rotation = Quaternion.LookRotation(-seaDir, Vector3.up);
        }

        switch (beat)
        {
            // ACT I — PRESENT DAY: THE SHROUD FALLS ON THE WATER
            case 0:
                DestroyMemoryStage();
                SetActHeader("THE REVELATION");
                SetMemoryTint(new Color(0.06f, 0.10f, 0.16f), 0.14f);
                // Slow push-in onto His Wife's revealed face over the dark water
                SetShot(
                    bossHead - seaDir * 3.1f + seaRight * 0.75f + Vector3.up * 0.25f,
                    bossHead - seaDir * 2.15f + seaRight * 0.35f + Vector3.up * 0.12f,
                    bossHead,
                    bossHead + Vector3.up * 0.04f,
                    46f, 40f, 7.5f, snap: true);
                break;

            case 1:
                DestroyMemoryStage();
                SetActHeader("THE REVELATION");
                SetMemoryTint(new Color(0.06f, 0.10f, 0.16f), 0.14f);
                // Reverse angle on the Fisherman trembling
                SetShot(
                    playerHead + seaDir * 2.35f - seaRight * 0.70f + Vector3.up * 0.18f,
                    playerHead + seaDir * 1.85f - seaRight * 0.42f + Vector3.up * 0.14f,
                    playerHead,
                    playerHead,
                    44f, 40f, 7.0f, snap: false);
                break;

            // ACT II — 3D MEMORY FLASHBACK AT CABIN_HOUSE ("THAT NIGHT")
            case 2:
                BuildOrEnsureMemoryStage();
                SetActHeader("MEMORY  —  THAT NIGHT");
                SetMemoryTint(new Color(0.10f, 0.16f, 0.26f), 0.32f);
                TriggerFlash(new Color(0.92f, 0.95f, 1.0f), 0.92f);

                if (memoryRobbersGroup != null) memoryRobbersGroup.SetActive(true);
                if (memoryFamilyGroup != null) memoryFamilyGroup.SetActive(false);
                if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);

                // Tense low-angle exterior tracking past the two dark intruders approaching Cabin_House
                SetShot(
                    cabinFrontAnchor + cabinFrontForward * 8.2f - cabinFrontRight * 3.2f + Vector3.up * 1.55f,
                    cabinFrontAnchor + cabinFrontForward * 6.4f + cabinFrontRight * 1.2f + Vector3.up * 1.75f,
                    cabinFrontAnchor + cabinFrontForward * 1.8f + Vector3.up * 1.35f,
                    cabinFrontAnchor + Vector3.up * 1.55f,
                    48f, 43f, 7.5f, snap: true);
                break;

            case 3:
                BuildOrEnsureMemoryStage();
                SetActHeader("MEMORY  —  THE BREAK-IN");
                SetMemoryTint(new Color(0.24f, 0.08f, 0.10f), 0.34f);
                // Stark crimson-white gunshot flash + muffled distant bang + camera jolt!
                TriggerFlash(new Color(1.0f, 0.86f, 0.82f), 0.98f);
                PlayDistantGunshotCue();
                cameraShakeAmp = 0.09f;

                if (memoryRobbersGroup != null) memoryRobbersGroup.SetActive(true);
                if (memoryFamilyGroup != null) memoryFamilyGroup.SetActive(true);
                if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);

                // Dramatic confrontation tableau: Wife shielding the two children on the porch against the intruders
                SetShot(
                    cabinFrontAnchor + cabinFrontForward * 4.6f + cabinFrontRight * 2.8f + Vector3.up * 1.45f,
                    cabinFrontAnchor + cabinFrontForward * 3.4f + cabinFrontRight * 1.6f + Vector3.up * 1.42f,
                    cabinFrontAnchor + cabinFrontForward * 1.4f + Vector3.up * 1.25f,
                    cabinFrontAnchor + cabinFrontForward * 0.9f + Vector3.up * 1.35f,
                    44f, 38f, 7.5f, snap: true);
                break;

            case 4:
                BuildOrEnsureMemoryStage();
                SetActHeader("MEMORY  —  WALKING HOME");
                SetMemoryTint(new Color(0.08f, 0.13f, 0.22f), 0.30f);
                TriggerFlash(new Color(0.86f, 0.90f, 0.98f), 0.65f);

                if (memoryRobbersGroup != null) memoryRobbersGroup.SetActive(false);
                if (memoryFamilyGroup != null) memoryFamilyGroup.SetActive(false);
                if (memoryFishermanActor != null)
                {
                    memoryFishermanActor.SetActive(true);
                    memoryFishermanActor.transform.position = memoryFishermanStartPos;
                }

                // Long melancholic tracking shot behind the Fisherman walking toward the open cabin doorway
                SetShot(
                    memoryFishermanStartPos + cabinFrontForward * 3.2f - cabinFrontRight * 1.5f + Vector3.up * 1.95f,
                    memoryFishermanEndPos + cabinFrontForward * 3.0f - cabinFrontRight * 0.8f + Vector3.up * 1.68f,
                    cabinFrontAnchor + Vector3.up * 1.65f,
                    cabinFrontAnchor + Vector3.up * 1.45f,
                    48f, 44f, 8.0f, snap: true);
                break;

            case 5:
                BuildOrEnsureMemoryStage();
                SetActHeader("MEMORY  —  TOO LATE");
                SetMemoryTint(new Color(0.06f, 0.10f, 0.18f), 0.36f);

                if (memoryRobbersGroup != null) memoryRobbersGroup.SetActive(false);
                if (memoryFamilyGroup != null) memoryFamilyGroup.SetActive(true);
                if (memoryFishermanActor != null)
                {
                    memoryFishermanActor.SetActive(true);
                    memoryFishermanActor.transform.position = memoryFishermanEndPos;
                }

                // Slow tragic push-in framing the frozen Fisherman staring at the doorway bathed in cold moonlight
                SetShot(
                    memoryFishermanEndPos - cabinFrontForward * 1.9f + cabinFrontRight * 1.85f + Vector3.up * 1.60f,
                    memoryFishermanEndPos - cabinFrontForward * 1.2f + cabinFrontRight * 1.05f + Vector3.up * 1.48f,
                    memoryFishermanEndPos + Vector3.up * 1.45f,
                    cabinFrontAnchor + Vector3.up * 1.35f,
                    42f, 36f, 7.5f, snap: false);
                break;

            // ACT III — RETURN TO THE CALM SEA & ACCEPTANCE
            case 6:
                DestroyMemoryStage();
                SetActHeader("THE TRUTH");
                SetMemoryTint(new Color(0.14f, 0.16f, 0.22f), 0.12f);
                TriggerFlash(new Color(0.96f, 0.94f, 0.88f), 0.88f);

                // Wide poetic two-shot of Fisherman and His Wife facing each other over the calm water
                Vector3 mid = (bossHead + playerHead) * 0.5f;
                SetShot(
                    mid + seaRight * 4.4f + Vector3.up * 0.65f,
                    mid + seaRight * 3.6f - seaDir * 0.8f + Vector3.up * 0.45f,
                    mid,
                    mid + Vector3.up * 0.05f,
                    48f, 45f, 8.0f, snap: true);
                break;

            case 7:
                DestroyMemoryStage();
                SetActHeader("THE BASEMENT KEEPSAKES");
                SetMemoryTint(new Color(0.18f, 0.14f, 0.08f), 0.16f);
                TriggerFlash(new Color(1.0f, 0.94f, 0.80f), 0.58f);

                // Warm golden cutaway shot of the locked Basement Shed Door beside Cabin_House
                BasementDoor shedDoor = FindAnyObjectByType<BasementDoor>();
                if (shedDoor != null)
                {
                    Vector3 doorPos = shedDoor.transform.position + Vector3.up * 1.15f;
                    Vector3 doorOut = shedDoor.transform.forward;
                    doorOut.y = 0f;
                    if (doorOut.sqrMagnitude < 0.01f) doorOut = Vector3.forward;
                    doorOut.Normalize();
                    Vector3 doorRight = Vector3.Cross(Vector3.up, doorOut).normalized;

                    SpawnBasementMemoryGlow(doorPos + doorOut * 0.6f);
                    SetShot(
                        doorPos + doorOut * 5.2f + doorRight * 2.1f + Vector3.up * 1.05f,
                        doorPos + doorOut * 3.4f + doorRight * 0.6f + Vector3.up * 0.55f,
                        doorPos,
                        doorPos,
                        46f, 40f, 8.0f, snap: true);
                }
                else
                {
                    SetShot(
                        bossHead - seaDir * 2.8f + seaRight * 0.6f + Vector3.up * 0.25f,
                        bossHead - seaDir * 2.2f + seaRight * 0.25f + Vector3.up * 0.15f,
                        bossHead,
                        bossHead,
                        44f, 40f, 7.5f, snap: false);
                }
                break;

            default:
                DestroyMemoryStage();
                SetActHeader("SAY GOODBYE");
                SetMemoryTint(new Color(0.20f, 0.17f, 0.12f), 0.10f);
                TriggerFlash(new Color(1.0f, 0.97f, 0.90f), 0.60f);

                // Final serene golden-moonlight close-up on His Wife before she fades into peace
                SetShot(
                    bossHead - seaDir * 2.6f - seaRight * 0.45f + Vector3.up * 0.18f,
                    bossHead - seaDir * 1.95f + seaRight * 0.25f + Vector3.up * 0.22f,
                    bossHead,
                    bossHead + Vector3.up * 0.08f,
                    42f, 37f, 8.0f, snap: true);
                break;
        }
    }

    private void SetShot(Vector3 startPos, Vector3 endPos, Vector3 startLook, Vector3 endLook, float startFov, float endFov, float duration, bool snap)
    {
        shotStartPos = startPos;
        shotEndPos = endPos;
        shotStartLook = startLook;
        shotEndLook = endLook;
        shotStartFov = startFov;
        shotEndFov = endFov;
        shotDuration = Mathf.Max(2f, duration);
        instantSnapNextShot = snap;

        if (snap && mainCam != null)
        {
            Vector3 d = startLook - startPos;
            if (d.sqrMagnitude > 0.0001f)
            {
                mainCam.transform.SetPositionAndRotation(startPos, Quaternion.LookRotation(d.normalized, Vector3.up));
            }
            mainCam.fieldOfView = startFov;
        }
    }

    private void BuildOrEnsureMemoryStage()
    {
        if (memoryStageRoot != null) return;

        // Anchor the 3D memory tableau cleanly in front of Cabin_House's front porch
        GameObject cabinObj = GameObject.Find("Cabin_House");
        Vector3 cabinCenter = cabinObj != null ? cabinObj.transform.position : new Vector3(-14f, 0f, -18f);

        // Find the cabin's front entrance direction (defaulting toward +Z harbor side)
        cabinFrontForward = Vector3.forward;
        cabinFrontAnchor = cabinCenter + new Vector3(0f, 0.05f, 6.2f);

        FurnishedCabinDoor frontDoor = null;
        if (cabinObj != null)
        {
            float bestZ = float.MinValue;
            foreach (FurnishedCabinDoor d in cabinObj.GetComponentsInChildren<FurnishedCabinDoor>(true))
            {
                if (d == null) continue;
                if (d.transform.position.z > bestZ)
                {
                    bestZ = d.transform.position.z;
                    frontDoor = d;
                }
            }
        }
        if (frontDoor != null)
        {
            Vector3 p = frontDoor.transform.position;
            cabinFrontAnchor = new Vector3(p.x, Mathf.Max(0.04f, p.y - 0.9f), p.z + 0.85f);
            Vector3 fwd = p - cabinCenter;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.25f) cabinFrontForward = fwd.normalized;
        }
        cabinFrontRight = Vector3.Cross(Vector3.up, cabinFrontForward).normalized;

        memoryStageRoot = new GameObject("Deadweight_BackstoryMemoryStage");

        // Dramatic moonlight + warm porch memory backlight
        GameObject lightObj = new GameObject("MemoryMoonlight");
        lightObj.transform.SetParent(memoryStageRoot.transform, false);
        lightObj.transform.position = cabinFrontAnchor + cabinFrontForward * 3.5f + Vector3.up * 4.2f;
        memoryDramaticLight = lightObj.AddComponent<Light>();
        memoryDramaticLight.type = LightType.Point;
        memoryDramaticLight.color = new Color(0.68f, 0.82f, 1.0f);
        memoryDramaticLight.intensity = 4.5f;
        memoryDramaticLight.range = 18f;

        GameObject porchLightObj = new GameObject("MemoryPorchWarmLight");
        porchLightObj.transform.SetParent(memoryStageRoot.transform, false);
        porchLightObj.transform.position = cabinFrontAnchor - cabinFrontForward * 0.6f + Vector3.up * 2.4f;
        Light porchLight = porchLightObj.AddComponent<Light>();
        porchLight.type = LightType.Point;
        porchLight.color = new Color(1.0f, 0.72f, 0.42f);
        porchLight.intensity = 3.2f;
        porchLight.range = 11f;

        // 1. Two dark silhouetted intruders creeping up to the cabin
        memoryRobbersGroup = new GameObject("MemoryIntruders");
        memoryRobbersGroup.transform.SetParent(memoryStageRoot.transform, false);
        SpawnIntruderSilhouette(memoryRobbersGroup.transform, "Robber_A",
            cabinFrontAnchor + cabinFrontForward * 3.3f - cabinFrontRight * 0.95f,
            Quaternion.LookRotation(-cabinFrontForward + cabinFrontRight * 0.25f, Vector3.up));
        SpawnIntruderSilhouette(memoryRobbersGroup.transform, "Robber_B",
            cabinFrontAnchor + cabinFrontForward * 3.8f + cabinFrontRight * 0.85f,
            Quaternion.LookRotation(-cabinFrontForward - cabinFrontRight * 0.22f, Vector3.up));

        // 2. The Wife standing protectively in front of the two children (Child + Boy)
        memoryFamilyGroup = new GameObject("MemoryFamily");
        memoryFamilyGroup.transform.SetParent(memoryStageRoot.transform, false);
        SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_TheWife", "Memory_Wife",
            cabinFrontAnchor + cabinFrontForward * 1.15f,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: new Color(0.95f, 0.92f, 0.96f), fallbackHeight: 1.78f);
        SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_Child", "Memory_Daughter",
            cabinFrontAnchor + cabinFrontForward * 0.35f - cabinFrontRight * 0.55f,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: new Color(0.94f, 0.90f, 0.94f), fallbackHeight: 1.28f);
        SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_Boy", "Memory_Son",
            cabinFrontAnchor + cabinFrontForward * 0.40f + cabinFrontRight * 0.58f,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: new Color(0.90f, 0.92f, 0.96f), fallbackHeight: 1.32f);

        // 3. The Fisherman walking home toward the open cabin doorway
        memoryFishermanStartPos = cabinFrontAnchor + cabinFrontForward * 9.5f;
        memoryFishermanEndPos = cabinFrontAnchor + cabinFrontForward * 3.6f;
        memoryFishermanActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_Fisherman", "Memory_Fisherman",
            memoryFishermanStartPos,
            Quaternion.LookRotation(-cabinFrontForward, Vector3.up),
            spectralTint: new Color(0.88f, 0.90f, 0.94f), fallbackHeight: 1.74f);
        if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);
    }

    private static GameObject SpawnMemoryActor(Transform parent, string resourcePath, string objName, Vector3 worldPos, Quaternion worldRot, Color spectralTint, float fallbackHeight)
    {
        GameObject prefab = Resources.Load<GameObject>(resourcePath);
        GameObject actor;
        if (prefab != null)
        {
            actor = Instantiate(prefab, worldPos, worldRot, parent);
            actor.name = objName;
            foreach (Renderer r in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material m = r.material;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", spectralTint);
                if (m.HasProperty("_Color")) m.SetColor("_Color", spectralTint);
            }
        }
        else
        {
            actor = new GameObject(objName);
            actor.transform.SetParent(parent, false);
            actor.transform.SetPositionAndRotation(worldPos, worldRot);
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(actor.transform, false);
            body.transform.localPosition = new Vector3(0f, fallbackHeight * 0.48f, 0f);
            body.transform.localScale = new Vector3(0.45f, fallbackHeight * 0.42f, 0.40f);
            Renderer r = body.GetComponent<Renderer>();
            if (r != null) r.material.color = spectralTint;
        }
        return actor;
    }

    private static void SpawnIntruderSilhouette(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(pos, rot);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material darkCoat = new Material(lit);
        Color c = new Color(0.03f, 0.03f, 0.045f, 1f);
        if (darkCoat.HasProperty("_BaseColor")) darkCoat.SetColor("_BaseColor", c);
        if (darkCoat.HasProperty("_Color")) darkCoat.SetColor("_Color", c);
        if (darkCoat.HasProperty("_Smoothness")) darkCoat.SetFloat("_Smoothness", 0.1f);

        GameObject torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Destroy(torso.GetComponent<Collider>());
        torso.transform.SetParent(root.transform, false);
        torso.transform.localPosition = new Vector3(0f, 0.92f, 0f);
        torso.transform.localScale = new Vector3(0.56f, 0.88f, 0.44f);
        torso.GetComponent<Renderer>().sharedMaterial = darkCoat;

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(head.GetComponent<Collider>());
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 1.72f, 0f);
        head.transform.localScale = new Vector3(0.32f, 0.36f, 0.32f);
        head.GetComponent<Renderer>().sharedMaterial = darkCoat;

        // Subtle weapon barrel silhouette pointing forward
        GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(barrel.GetComponent<Collider>());
        barrel.transform.SetParent(root.transform, false);
        barrel.transform.localPosition = new Vector3(0.24f, 1.18f, 0.42f);
        barrel.transform.localScale = new Vector3(0.06f, 0.07f, 0.58f);
        barrel.GetComponent<Renderer>().sharedMaterial = darkCoat;
    }

    private void SpawnBasementMemoryGlow(Vector3 worldPos)
    {
        if (memoryBasementGlowLight != null)
        {
            Destroy(memoryBasementGlowLight.gameObject);
            memoryBasementGlowLight = null;
        }
        GameObject glowObj = new GameObject("CutsceneBasementGoldenGlow");
        glowObj.transform.position = worldPos;
        memoryBasementGlowLight = glowObj.AddComponent<Light>();
        memoryBasementGlowLight.type = LightType.Point;
        memoryBasementGlowLight.color = new Color(1.0f, 0.84f, 0.52f);
        memoryBasementGlowLight.intensity = 3.8f;
        memoryBasementGlowLight.range = 10f;
    }

    private void UpdateMemoryStageAnimation(float dt)
    {
        // Slowly walk the Fisherman memory figure toward the open cabin doorway during Line 4
        if (lineIndex == 4 && memoryFishermanActor != null && memoryFishermanActor.activeSelf)
        {
            float u = Mathf.Clamp01(shotElapsed / Mathf.Max(1f, shotDuration));
            Vector3 walked = Vector3.Lerp(memoryFishermanStartPos, memoryFishermanEndPos, Mathf.SmoothStep(0f, 1f, u));
            walked.y += Mathf.Abs(Mathf.Sin(shotElapsed * 4.5f)) * 0.045f; // gentle footsteps bob
            memoryFishermanActor.transform.position = walked;
        }
    }

    private void DestroyMemoryStage()
    {
        if (memoryStageRoot != null)
        {
            Destroy(memoryStageRoot);
            memoryStageRoot = null;
            memoryRobbersGroup = null;
            memoryFamilyGroup = null;
            memoryFishermanActor = null;
            memoryDramaticLight = null;
        }
        if (memoryBasementGlowLight != null)
        {
            Destroy(memoryBasementGlowLight.gameObject);
            memoryBasementGlowLight = null;
        }
    }

    // -------------------------------------------------------------------------
    // CAMERA & CINEMA UI OVERLAYS
    // -------------------------------------------------------------------------
    private void SetupCutsceneCamera()
    {
        mainCam = Camera.main;
        if (mainCam == null) return;

        savedCamPos = mainCam.transform.position;
        savedCamRot = mainCam.transform.rotation;
        savedCamFov = mainCam.fieldOfView;

        orbitCam = mainCam.GetComponent<ThirdPersonOrbitCamBasic>();
        if (orbitCam != null)
        {
            savedOrbitEnabled = orbitCam.enabled;
            orbitCam.enabled = false;
        }

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            playerTransform = player.transform;
        }
        else
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            playerTransform = playerObj != null ? playerObj.transform : null;
        }
    }

    private void UpdateCutsceneCamera(float dt)
    {
        if (mainCam == null) return;

        float u = Mathf.Clamp01(shotElapsed / Mathf.Max(0.5f, shotDuration));
        float smoothU = Mathf.SmoothStep(0f, 1f, u);

        Vector3 desiredPos = Vector3.Lerp(shotStartPos, shotEndPos, smoothU);
        Vector3 desiredLook = Vector3.Lerp(shotStartLook, shotEndLook, smoothU);
        float desiredFov = Mathf.Lerp(shotStartFov, shotEndFov, smoothU);

        Vector3 drift = mainCam.transform.right * (Mathf.Sin(cutsceneTimer * 0.42f) * 0.05f);
        Vector3 shake = Vector3.zero;
        if (cameraShakeAmp > 0.001f)
        {
            shake = UnityEngine.Random.insideUnitSphere * cameraShakeAmp;
            cameraShakeAmp = Mathf.MoveTowards(cameraShakeAmp, 0f, dt * 0.24f);
        }

        Vector3 finalTargetPos = desiredPos + drift + shake;
        Vector3 lookVec = desiredLook - finalTargetPos;
        Quaternion finalTargetRot = lookVec.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(lookVec.normalized, Vector3.up)
            : mainCam.transform.rotation;

        if (instantSnapNextShot)
        {
            mainCam.transform.SetPositionAndRotation(finalTargetPos, finalTargetRot);
            mainCam.fieldOfView = desiredFov;
            instantSnapNextShot = false;
        }
        else
        {
            float blend = 1f - Mathf.Exp(-cameraTransitionSpeed * dt);
            mainCam.transform.position = Vector3.Lerp(mainCam.transform.position, finalTargetPos, blend);
            mainCam.transform.rotation = Quaternion.Slerp(mainCam.transform.rotation, finalTargetRot, blend);
            mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, desiredFov, blend);
        }
    }

    private void RestoreCutsceneCamera()
    {
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        SetPlayerMovementFrozen(false);

        if (mainCam != null)
        {
            mainCam.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            mainCam.fieldOfView = savedCamFov;
        }
        if (orbitCam != null)
        {
            orbitCam.enabled = savedOrbitEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
        }
    }

    private static void SetPlayerMovementFrozen(bool frozen)
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player == null) return;

        MoveBehaviour move = player.GetComponent<MoveBehaviour>();
        if (move != null) move.enabled = !frozen;
        AimBehaviourBasic aim = player.GetComponent<AimBehaviourBasic>();
        if (aim != null) aim.enabled = !frozen;

        if (frozen)
        {
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
#else
                rb.velocity = Vector3.zero;
#endif
                rb.angularVelocity = Vector3.zero;
            }
        }
    }

    private void EnsureCinemaOverlayUI()
    {
        if (cinemaOverlayRoot != null) return;

        Canvas hostCanvas = null;
        DeadweightHUD hud = DeadweightHUD.Instance;
        if (hud != null && hud.dialogueRoot != null)
        {
            hostCanvas = hud.dialogueRoot.GetComponentInParent<Canvas>();
        }
        if (hostCanvas == null) hostCanvas = FindAnyObjectByType<Canvas>();
        if (hostCanvas == null) return;

        cinemaOverlayRoot = new GameObject("BackstoryCinemaOverlay", typeof(RectTransform));
        cinemaOverlayRoot.transform.SetParent(hostCanvas.transform, false);
        RectTransform rootRt = cinemaOverlayRoot.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        // Place directly behind DeadweightHUD's dialogueRoot so dialogue text & Continue button stay crisp & clickable on top!
        if (hud != null && hud.dialogueRoot != null && hud.dialogueRoot.transform.parent == hostCanvas.transform)
        {
            cinemaOverlayRoot.transform.SetSiblingIndex(Mathf.Max(0, hud.dialogueRoot.transform.GetSiblingIndex()));
        }

        // Subtle memory tint wash
        GameObject tintObj = new GameObject("MemoryTint", typeof(RectTransform), typeof(Image));
        tintObj.transform.SetParent(cinemaOverlayRoot.transform, false);
        RectTransform tintRt = tintObj.GetComponent<RectTransform>();
        tintRt.anchorMin = Vector2.zero;
        tintRt.anchorMax = Vector2.one;
        tintRt.offsetMin = Vector2.zero;
        tintRt.offsetMax = Vector2.zero;
        memoryTintOverlay = tintObj.GetComponent<Image>();
        memoryTintOverlay.color = new Color(0.08f, 0.14f, 0.24f, 0f);
        memoryTintOverlay.raycastTarget = false;

        // Top 2.39:1 Letterbox bar
        GameObject topBar = new GameObject("LetterboxTop", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(cinemaOverlayRoot.transform, false);
        topBarRt = topBar.GetComponent<RectTransform>();
        topBarRt.anchorMin = new Vector2(0f, 1f);
        topBarRt.anchorMax = new Vector2(1f, 1f);
        topBarRt.pivot = new Vector2(0.5f, 1f);
        topBarRt.sizeDelta = new Vector2(0f, 108f);
        topBarRt.anchoredPosition = new Vector2(0f, 108f);
        Image topImg = topBar.GetComponent<Image>();
        topImg.color = new Color(0.01f, 0.01f, 0.02f, 0.96f);
        topImg.raycastTarget = false;

        // Act header inside top bar
        GameObject hdrObj = new GameObject("ActHeader", typeof(RectTransform), typeof(TextMeshProUGUI));
        hdrObj.transform.SetParent(topBar.transform, false);
        RectTransform hdrRt = hdrObj.GetComponent<RectTransform>();
        hdrRt.anchorMin = new Vector2(0.5f, 0.5f);
        hdrRt.anchorMax = new Vector2(0.5f, 0.5f);
        hdrRt.sizeDelta = new Vector2(820f, 36f);
        actHeaderText = hdrObj.GetComponent<TextMeshProUGUI>();
        actHeaderText.text = "THE REVELATION";
        actHeaderText.fontSize = 16f;
        actHeaderText.fontStyle = FontStyles.Bold;
        actHeaderText.characterSpacing = 6f;
        actHeaderText.alignment = TextAlignmentOptions.Center;
        actHeaderText.color = new Color(0.86f, 0.88f, 0.92f, 0.88f);
        actHeaderText.raycastTarget = false;

        // Bottom letterbox backing bar (sits behind the dialogue box)
        GameObject botBar = new GameObject("LetterboxBottom", typeof(RectTransform), typeof(Image));
        botBar.transform.SetParent(cinemaOverlayRoot.transform, false);
        bottomBarRt = botBar.GetComponent<RectTransform>();
        bottomBarRt.anchorMin = new Vector2(0f, 0f);
        bottomBarRt.anchorMax = new Vector2(1f, 0f);
        bottomBarRt.pivot = new Vector2(0.5f, 0f);
        bottomBarRt.sizeDelta = new Vector2(0f, 118f);
        bottomBarRt.anchoredPosition = new Vector2(0f, -118f);
        Image botImg = botBar.GetComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.94f);
        botImg.raycastTarget = false;

        skipWidget = CutsceneSkipWidget.Create(botBar.transform, new Vector2(-34f, 0f));

        // Memory transition flash overlay (above letterbox tint, below dialogue)
        GameObject flObj = new GameObject("MemoryFlash", typeof(RectTransform), typeof(Image));
        flObj.transform.SetParent(cinemaOverlayRoot.transform, false);
        RectTransform flRt = flObj.GetComponent<RectTransform>();
        flRt.anchorMin = Vector2.zero;
        flRt.anchorMax = Vector2.one;
        flRt.offsetMin = Vector2.zero;
        flRt.offsetMax = Vector2.zero;
        flashOverlay = flObj.GetComponent<Image>();
        flashOverlay.color = new Color(1f, 1f, 1f, 0f);
        flashOverlay.raycastTarget = false;
    }

    private void SetActHeader(string label)
    {
        if (actHeaderText != null) actHeaderText.text = label ?? "";
    }

    private void SetMemoryTint(Color rgb, float alpha)
    {
        targetMemoryTintColor = rgb;
        targetMemoryTintAlpha = alpha;
    }

    private void TriggerFlash(Color color, float startAlpha)
    {
        flashColor = color;
        flashAlpha = Mathf.Clamp01(startAlpha);
        if (flashOverlay != null)
        {
            flashOverlay.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashAlpha);
        }
    }

    private void UpdateCinemaOverlays(float dt)
    {
        letterboxLerp = Mathf.MoveTowards(letterboxLerp, 1f, dt * 1.8f);
        float s = Mathf.SmoothStep(0f, 1f, letterboxLerp);
        if (topBarRt != null) topBarRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(108f, 0f, s));
        if (bottomBarRt != null) bottomBarRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-118f, 0f, s));

        if (memoryTintOverlay != null)
        {
            Color cur = memoryTintOverlay.color;
            Color target = new Color(targetMemoryTintColor.r, targetMemoryTintColor.g, targetMemoryTintColor.b, targetMemoryTintAlpha);
            memoryTintOverlay.color = Color.Lerp(cur, target, dt * 2.4f);
        }

        if (flashOverlay != null && flashAlpha > 0f)
        {
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 1.45f);
            flashOverlay.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashAlpha);
        }
    }

    private void CleanupCutsceneResourcesImmediate()
    {
        DestroyMemoryStage();
        StopEmotionalScore();
        if (cinemaOverlayRoot != null)
        {
            cinemaOverlayRoot.SetActive(false);
        }
    }

    // -------------------------------------------------------------------------
    // PROCEDURAL EMOTIONAL SCORE & DISTANT GUNSHOT CUE
    // -------------------------------------------------------------------------
    private void StartEmotionalScore()
    {
        if (scoreSource == null)
        {
            scoreSource = gameObject.AddComponent<AudioSource>();
            scoreSource.spatialBlend = 0f;
            scoreSource.loop = true;
            scoreSource.playOnAwake = false;
        }
        if (cachedScoreClip == null)
        {
            cachedScoreClip = BuildMelancholicScoreClip();
        }
        scoreSource.clip = cachedScoreClip;
        scoreSource.volume = 0.28f;
        scoreSource.Play();
    }

    private void StopEmotionalScore()
    {
        if (scoreSource != null && scoreSource.isPlaying)
        {
            scoreSource.Stop();
        }
    }

    private void PlayDistantGunshotCue()
    {
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.spatialBlend = 0f;
            sfxSource.playOnAwake = false;
        }
        if (cachedGunshotClip == null)
        {
            cachedGunshotClip = BuildMuffledGunshotClip();
        }
        sfxSource.PlayOneShot(cachedGunshotClip, 0.55f);
    }

    private static AudioClip BuildMelancholicScoreClip()
    {
        const int sr = 22050;
        const float dur = 8.0f;
        int count = Mathf.RoundToInt(sr * dur);
        float[] samples = new float[count];

        // Slow mournful D-minor piano notes (D4, F4, A4, G4, E4, C4, D4, A3) over warm low cello pad
        float[] melodyHz = { 293.66f, 349.23f, 440.00f, 392.00f, 329.63f, 261.63f, 293.66f, 220.00f };

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sr;
            int noteIdx = Mathf.Clamp(Mathf.FloorToInt(t), 0, melodyHz.Length - 1);
            float noteT = t - noteIdx;
            float noteEnv = Mathf.Clamp01(noteT / 0.04f) * Mathf.Exp(-noteT * 2.4f);

            float freq = melodyHz[noteIdx];
            float piano = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f
                         + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.18f) * noteEnv * 0.42f;

            float padEnv = 0.55f + 0.45f * Mathf.Sin(Mathf.PI * (t / dur));
            float pad = (Mathf.Sin(2f * Mathf.PI * 146.83f * t) * 0.24f
                       + Mathf.Sin(2f * Mathf.PI * 220.00f * t) * 0.16f
                       + Mathf.Sin(2f * Mathf.PI * 174.61f * t) * 0.10f) * padEnv;

            samples[i] = Mathf.Clamp(piano + pad, -0.9f, 0.9f);
        }

        AudioClip clip = AudioClip.Create("BackstoryMelancholicScore", count, 1, sr, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip BuildMuffledGunshotClip()
    {
        const int sr = 22050;
        const float dur = 1.4f;
        int count = Mathf.RoundToInt(sr * dur);
        float[] samples = new float[count];
        System.Random rng = new System.Random(1337);
        float lp = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sr;
            // Two distant muffled shots (~0.00s and ~0.34s) echoing in memory
            float burst = 0f;
            foreach (float start in new[] { 0.02f, 0.36f })
            {
                float dt = t - start;
                if (dt >= 0f)
                {
                    float env = Mathf.Exp(-dt * 7.5f);
                    float punch = Mathf.Sin(2f * Mathf.PI * (65f - 25f * Mathf.Min(1f, dt * 4f)) * dt) * env * 0.65f;
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp += (white - lp) * 0.16f;
                    burst += punch + lp * env * 0.85f;
                }
            }
            samples[i] = Mathf.Clamp(burst, -0.95f, 0.95f);
        }

        AudioClip clip = AudioClip.Create("BackstoryDistantGunshot", count, 1, sr, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
