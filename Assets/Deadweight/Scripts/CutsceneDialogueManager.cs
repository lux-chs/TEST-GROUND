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
    private Transform memoryRobberA;
    private Transform memoryRobberB;
    private Transform memoryWifeActor;
    private Transform memoryChildA;
    private Transform memoryChildB;
    private Vector3 robberAStartPos, robberAEndPos;
    private Vector3 robberBStartPos, robberBEndPos;
    private Vector3 wifeBasePos;
    private Light memoryDramaticLight;
    private Light memoryBasementGlowLight;
    private Light memoryMuzzleFlashLight;
    private FurnishedCabinDoor flashbackFrontDoor;
    private bool flashbackDoorWasOpen;
    private Vector3 cabinFrontAnchor;
    private Vector3 cabinFrontForward;
    private Vector3 cabinFrontRight;
    private Vector3 memoryFishermanStartPos;
    private Vector3 memoryFishermanEndPos;
    private GameObject hiddenEquippedProp;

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
        RestoreHiddenEquippedProp();
        RestoreCutsceneCamera();
        Time.timeScale = 1f;
        activeBoss = null;
    }

    private void RestoreHiddenEquippedProp()
    {
        if (hiddenEquippedProp != null)
        {
            hiddenEquippedProp.SetActive(true);
            hiddenEquippedProp = null;
        }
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

        // Stow Fish Cooler & hide equipped fishing rod/rifle during the emotional Revelation cutscene
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (cooler != null && cooler.IsCarriedByPlayer) cooler.PlaceOnDefaultTable();
        if (playerTransform != null) PlayerCarryPickupAnimator.GetOrAdd(playerTransform)?.SetCarrying(false);
        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null && hotbar.CurrentEquippedInstance != null && hotbar.CurrentEquippedInstance.activeSelf)
        {
            hiddenEquippedProp = hotbar.CurrentEquippedInstance;
            hiddenEquippedProp.SetActive(false);
        }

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
        RestoreHiddenEquippedProp();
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
        BoatController boat = BoatController.ActiveBoat;

        // Place His Wife cleanly over open water well clear of the boat bow so camera & model NEVER clip railings!
        if (bossTr != null && playerTransform != null && (beat == 0 || beat == 1 || beat == 6 || beat >= 8))
        {
            Vector3 flatFwd = (bossTr.position - playerTransform.position);
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.25f)
            {
                flatFwd = boat != null ? boat.VisualBowForward : playerTransform.forward;
                flatFwd.y = 0f;
            }
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 idealWifePos = playerTransform.position + flatFwd * 7.6f;
            if (boat != null && boat.IsPlayerAboard)
            {
                idealWifePos = KeepPointClearOfBoat(idealWifePos, boat, extraPad: 3.4f, liftIfInside: false);
            }
            float waveY = BlackwaterWaterPhysics.SampleWaveHeight(idealWifePos);
            bossTr.position = new Vector3(idealWifePos.x, waveY - 0.12f, idealWifePos.z);
        }

        Vector3 bossHead = bossTr != null
            ? bossTr.position + Vector3.up * 1.54f
            : (playerTransform != null ? playerTransform.position + playerTransform.forward * 7.2f + Vector3.up * 1.54f : new Vector3(0f, 1.54f, 14f));
        Vector3 playerHead = playerTransform != null
            ? playerTransform.position + Vector3.up * 1.52f
            : bossHead - Vector3.forward * 7.2f;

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
                SetMemoryTint(new Color(0.06f, 0.10f, 0.16f), 0.12f);
                // Clean unobstructed side-three-quarter push-in onto His Wife over open water (100% clear of boat bow!)
                SetShot(
                    KeepPointClearOfBoat(bossHead - seaDir * 2.55f + seaRight * 1.35f + Vector3.up * 0.36f, boat, 1.35f),
                    KeepPointClearOfBoat(bossHead - seaDir * 1.95f + seaRight * 0.72f + Vector3.up * 0.18f, boat, 1.35f),
                    bossHead - Vector3.up * 0.08f,
                    bossHead,
                    44f, 38f, 7.5f, snap: true);
                break;

            case 1:
                DestroyMemoryStage();
                SetActHeader("THE REVELATION");
                SetMemoryTint(new Color(0.06f, 0.10f, 0.16f), 0.12f);
                // Reverse angle on the Fisherman above the gunwale (clear of boat console/railing)
                SetShot(
                    playerHead + seaDir * 2.15f - seaRight * 1.15f + Vector3.up * 0.34f,
                    playerHead + seaDir * 1.72f - seaRight * 0.72f + Vector3.up * 0.22f,
                    playerHead - Vector3.up * 0.06f,
                    playerHead - Vector3.up * 0.04f,
                    44f, 39f, 7.0f, snap: false);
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
                TriggerFlash(new Color(1.0f, 0.97f, 0.90f), 0.55f);

                // Final serene golden-moonlight close-up on His Wife completely clear of the boat bow & railing!
                SetShot(
                    KeepPointClearOfBoat(bossHead - seaDir * 2.35f - seaRight * 1.25f + Vector3.up * 0.34f, boat, 1.35f),
                    KeepPointClearOfBoat(bossHead - seaDir * 1.85f - seaRight * 0.55f + Vector3.up * 0.22f, boat, 1.35f),
                    bossHead - Vector3.up * 0.06f,
                    bossHead + Vector3.up * 0.02f,
                    42f, 36f, 8.0f, snap: true);
                break;
        }
    }

    private static Vector3 KeepPointClearOfBoat(Vector3 worldPos, BoatController boat, float extraPad = 1.25f, bool liftIfInside = true)
    {
        if (boat == null) return worldPos;
        Vector3 local = boat.transform.InverseTransformPoint(worldPos);
        Vector3 ext = boat.HullHalfExtents;
        Vector3 center = boat.HullLocalCenter;
        float padX = ext.x + extraPad;
        float padZ = ext.z + extraPad;

        float dx = local.x - center.x;
        float dz = local.z - center.z;
        if (Mathf.Abs(dx) < padX && Mathf.Abs(dz) < padZ)
        {
            float pushX = padX - Mathf.Abs(dx);
            float pushZ = padZ - Mathf.Abs(dz);
            if (pushX < pushZ) local.x = center.x + (dx >= 0f ? padX : -padX);
            else local.z = center.z + (dz >= 0f ? padZ : -padZ);
            if (liftIfInside) local.y = Mathf.Max(local.y, boat.DeckFloorY + 1.85f);
            Vector3 pushed = boat.transform.TransformPoint(local);
            worldPos.x = pushed.x;
            worldPos.z = pushed.z;
            if (liftIfInside) worldPos.y = Mathf.Max(worldPos.y, pushed.y);
        }
        return worldPos;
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
            flashbackFrontDoor = frontDoor;
            flashbackDoorWasOpen = frontDoor.IsOpen;
            if (!frontDoor.IsOpen)
            {
                frontDoor.OpenByEnemy();
            }
            Vector3 p = frontDoor.transform.position;
            cabinFrontAnchor = new Vector3(p.x, Mathf.Max(0.04f, p.y - 0.9f), p.z + 0.85f);
            Vector3 fwd = p - cabinCenter;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.25f) cabinFrontForward = fwd.normalized;
        }
        cabinFrontRight = Vector3.Cross(Vector3.up, cabinFrontForward).normalized;

        memoryStageRoot = new GameObject("Deadweight_BackstoryMemoryStage");

        // Balanced moonlight + warm porch memory backlight (no blown-out white faces!)
        GameObject lightObj = new GameObject("MemoryMoonlight");
        lightObj.transform.SetParent(memoryStageRoot.transform, false);
        lightObj.transform.position = cabinFrontAnchor + cabinFrontForward * 4.2f + Vector3.up * 4.4f;
        memoryDramaticLight = lightObj.AddComponent<Light>();
        memoryDramaticLight.type = LightType.Point;
        memoryDramaticLight.color = new Color(0.68f, 0.82f, 1.0f);
        memoryDramaticLight.intensity = 1.85f;
        memoryDramaticLight.range = 16f;

        GameObject porchLightObj = new GameObject("MemoryPorchWarmLight");
        porchLightObj.transform.SetParent(memoryStageRoot.transform, false);
        porchLightObj.transform.position = cabinFrontAnchor - cabinFrontForward * 0.6f + Vector3.up * 2.5f;
        Light porchLight = porchLightObj.AddComponent<Light>();
        porchLight.type = LightType.Point;
        porchLight.color = new Color(1.0f, 0.72f, 0.42f);
        porchLight.intensity = 1.65f;
        porchLight.range = 10f;

        // 1. Two armed intruders using the real textured Robber.fbx character (stalking toward the doorway!)
        memoryRobbersGroup = new GameObject("MemoryIntruders");
        memoryRobbersGroup.transform.SetParent(memoryStageRoot.transform, false);
        robberAStartPos = cabinFrontAnchor + cabinFrontForward * 4.9f - cabinFrontRight * 1.15f;
        robberAEndPos   = cabinFrontAnchor + cabinFrontForward * 2.75f - cabinFrontRight * 0.85f;
        robberBStartPos = cabinFrontAnchor + cabinFrontForward * 5.4f + cabinFrontRight * 1.05f;
        robberBEndPos   = cabinFrontAnchor + cabinFrontForward * 3.05f + cabinFrontRight * 0.78f;

        GameObject rA = SpawnIntruderSilhouette(memoryRobbersGroup.transform, "Robber_A",
            robberAStartPos,
            Quaternion.LookRotation(-cabinFrontForward + cabinFrontRight * 0.25f, Vector3.up));
        GameObject rB = SpawnIntruderSilhouette(memoryRobbersGroup.transform, "Robber_B",
            robberBStartPos,
            Quaternion.LookRotation(-cabinFrontForward - cabinFrontRight * 0.22f, Vector3.up));
        memoryRobberA = rA != null ? rA.transform : null;
        memoryRobberB = rB != null ? rB.transform : null;

        // Brief warm muzzle-flash point light for the Break-In gunshot beat
        GameObject flashObj = new GameObject("MemoryGunshotFlash");
        flashObj.transform.SetParent(memoryRobbersGroup.transform, false);
        flashObj.transform.position = robberAEndPos + Vector3.up * 1.25f - cabinFrontForward * 0.6f;
        memoryMuzzleFlashLight = flashObj.AddComponent<Light>();
        memoryMuzzleFlashLight.type = LightType.Point;
        memoryMuzzleFlashLight.color = new Color(1.0f, 0.68f, 0.28f);
        memoryMuzzleFlashLight.intensity = 0f;
        memoryMuzzleFlashLight.range = 12f;

        // 2. The Wife standing protectively in front of their children
        //    IMPORTANT: Uses Actor_Child ONLY (NEVER Actor_Boy — the Boy on the Pier is a completely different character!)
        memoryFamilyGroup = new GameObject("MemoryFamily");
        memoryFamilyGroup.transform.SetParent(memoryStageRoot.transform, false);
        wifeBasePos = cabinFrontAnchor + cabinFrontForward * 1.25f;
        GameObject wifeGo = SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_TheWife", "Memory_Wife",
            wifeBasePos,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: Color.white, fallbackHeight: 1.76f);
        memoryWifeActor = wifeGo != null ? wifeGo.transform : null;

        GameObject c1 = SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_Child", "Memory_Child_Older",
            cabinFrontAnchor + cabinFrontForward * 0.42f - cabinFrontRight * 0.52f,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: Color.white, fallbackHeight: 1.28f);
        memoryChildA = c1 != null ? c1.transform : null;

        GameObject c2 = SpawnMemoryActor(memoryFamilyGroup.transform, "Deadweight/Characters/Actor_Child", "Memory_Child_Younger",
            cabinFrontAnchor + cabinFrontForward * 0.34f + cabinFrontRight * 0.50f,
            Quaternion.LookRotation(cabinFrontForward, Vector3.up),
            spectralTint: new Color(0.92f, 0.96f, 1.0f), fallbackHeight: 1.12f);
        if (c2 != null)
        {
            c2.transform.localScale *= 0.86f; // Younger sibling silhouette, distinct from Boy on the Pier
            memoryChildB = c2.transform;
        }

        // 3. The Fisherman walking home toward the open cabin doorway
        memoryFishermanStartPos = cabinFrontAnchor + cabinFrontForward * 9.5f;
        memoryFishermanEndPos = cabinFrontAnchor + cabinFrontForward * 3.6f;
        memoryFishermanActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_Fisherman", "Memory_Fisherman",
            memoryFishermanStartPos,
            Quaternion.LookRotation(-cabinFrontForward, Vector3.up),
            spectralTint: Color.white, fallbackHeight: 1.74f);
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
            // Preserve the character's real painted texture instead of washing it out to flat grey!
            if (spectralTint != Color.white)
            {
                foreach (Renderer r in actor.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    Material m = r.material;
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", spectralTint);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", spectralTint);
                }
            }
            Animator anim = actor.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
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

    private static GameObject SpawnIntruderSilhouette(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        GameObject robberPrefab = Resources.Load<GameObject>("Deadweight/Characters/Actor_Robber");
        if (robberPrefab != null)
        {
            GameObject actor = Instantiate(robberPrefab, pos, rot, parent);
            actor.name = name;
            // Keep the real textured Robber.png look (red plaid flannel, denim overalls & white mask — NEVER darkened into a shadow!)
            foreach (Renderer r in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material m = r.material;
                Color natural = Color.white;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", natural);
                if (m.HasProperty("_Color")) m.SetColor("_Color", natural);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.22f);
            }
            Animator anim = actor.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            // Attach a dark weapon prop to the right hand so the break-in reads clearly
            Transform rHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
            GameObject gun = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(gun.GetComponent<Collider>());
            gun.name = "IntruderWeapon";
            gun.transform.SetParent(rHand != null ? rHand : actor.transform, false);
            gun.transform.localPosition = rHand != null ? new Vector3(0f, 0.04f, 0.16f) : new Vector3(0.24f, 1.18f, 0.42f);
            gun.transform.localScale = new Vector3(0.05f, 0.06f, 0.44f);
            Renderer gr = gun.GetComponent<Renderer>();
            if (gr != null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material gunMat = new Material(lit);
                Color gunCol = new Color(0.08f, 0.08f, 0.10f, 1f);
                if (gunMat.HasProperty("_BaseColor")) gunMat.SetColor("_BaseColor", gunCol);
                if (gunMat.HasProperty("_Color")) gunMat.SetColor("_Color", gunCol);
                gr.sharedMaterial = gunMat;
            }
            return actor;
        }

        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(pos, rot);

        Shader litFallback = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material darkCoat = new Material(litFallback);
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
        return root;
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
        float u = Mathf.Clamp01(shotElapsed / Mathf.Max(1f, shotDuration));
        float smoothU = Mathf.SmoothStep(0f, 1f, u);

        // Beat 2 ("That Night"): Both armed robbers actively stalk forward toward Cabin_House!
        if (lineIndex == 2 && memoryRobbersGroup != null && memoryRobbersGroup.activeSelf)
        {
            if (memoryRobberA != null)
            {
                Vector3 p = Vector3.Lerp(robberAStartPos, robberAEndPos, smoothU);
                p.y += Mathf.Abs(Mathf.Sin(shotElapsed * 5.2f)) * 0.05f;
                memoryRobberA.position = p;
            }
            if (memoryRobberB != null)
            {
                Vector3 p = Vector3.Lerp(robberBStartPos, robberBEndPos, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 0.92f)));
                p.y += Mathf.Abs(Mathf.Sin(shotElapsed * 5.2f + 1.4f)) * 0.05f;
                memoryRobberB.position = p;
            }
        }
        // Beat 3 ("The Break-In"): Robbers lunge forward with muzzle flash while Wife steps ahead shielding the children!
        else if (lineIndex == 3)
        {
            float lunge = Mathf.Sin(Mathf.Clamp01(shotElapsed / 1.4f) * Mathf.PI) * 0.55f;
            if (memoryRobberA != null) memoryRobberA.position = robberAEndPos - cabinFrontForward * lunge;
            if (memoryRobberB != null) memoryRobberB.position = robberBEndPos - cabinFrontForward * (lunge * 0.8f);

            if (memoryWifeActor != null)
            {
                // Steps defiantly forward to shield the children, then staggers back slightly after the shot
                float shieldStep = shotElapsed < 0.7f
                    ? Mathf.SmoothStep(0f, 0.42f, shotElapsed / 0.7f)
                    : Mathf.Lerp(0.42f, -0.25f, Mathf.Clamp01((shotElapsed - 0.7f) / 1.6f));
                memoryWifeActor.position = wifeBasePos + cabinFrontForward * shieldStep;
            }
            if (memoryMuzzleFlashLight != null)
            {
                float flashPulse = (shotElapsed < 0.28f || (shotElapsed > 0.52f && shotElapsed < 0.72f)) ? 9.5f : 0f;
                memoryMuzzleFlashLight.intensity = flashPulse;
            }
        }
        else if (memoryMuzzleFlashLight != null)
        {
            memoryMuzzleFlashLight.intensity = 0f;
        }

        // Beat 4 ("Walking Home"): Fisherman walks steadily toward the open cabin doorway
        if (lineIndex == 4 && memoryFishermanActor != null && memoryFishermanActor.activeSelf)
        {
            Vector3 walked = Vector3.Lerp(memoryFishermanStartPos, memoryFishermanEndPos, smoothU);
            walked.y += Mathf.Abs(Mathf.Sin(shotElapsed * 5.0f)) * 0.055f;
            memoryFishermanActor.transform.position = walked;
        }
    }

    void LateUpdate()
    {
        if (!isPlayingCutscene || memoryStageRoot == null) return;
        ApplyProceduralFlashbackPoses();
    }

    /// <summary>
    /// Drives real Humanoid bone poses on the flashback actors in LateUpdate so nobody ever stands
    /// frozen like a statue during the break-in, protective shielding, or walking-home beats!
    /// </summary>
    private void ApplyProceduralFlashbackPoses()
    {
        float t = shotElapsed;
        if (lineIndex == 2)
        {
            ApplyWalkAndAimPose(memoryRobberA, t * 5.2f, aimWeapon: true);
            ApplyWalkAndAimPose(memoryRobberB, t * 5.2f + 1.4f, aimWeapon: true);
        }
        else if (lineIndex == 3)
        {
            ApplyWalkAndAimPose(memoryRobberA, 0.4f, aimWeapon: true, recoil: t < 0.85f ? Mathf.Sin(t * 14f) * 14f : 0f);
            ApplyWalkAndAimPose(memoryRobberB, 1.2f, aimWeapon: true, recoil: t < 0.85f ? Mathf.Sin(t * 12f) * 10f : 0f);
            ApplyProtectiveShieldPose(memoryWifeActor, t);
            ApplyHuddledChildPose(memoryChildA, t, sideSign: -1f);
            ApplyHuddledChildPose(memoryChildB, t, sideSign: 1f);
        }
        else if (lineIndex == 4 && memoryFishermanActor != null && memoryFishermanActor.activeSelf)
        {
            ApplyWalkAndAimPose(memoryFishermanActor.transform, t * 5.0f, aimWeapon: false);
        }
        else if (lineIndex == 5)
        {
            ApplyGriefFreezePose(memoryFishermanActor != null ? memoryFishermanActor.transform : null, t);
            ApplyHuddledChildPose(memoryChildA, t, sideSign: -1f);
            ApplyHuddledChildPose(memoryChildB, t, sideSign: 1f);
        }
    }

    private static readonly Dictionary<Transform, Quaternion> cachedFlashbackBindRotations = new Dictionary<Transform, Quaternion>();

    private static void ResetBoneToBind(Transform bone)
    {
        if (bone == null) return;
        if (!cachedFlashbackBindRotations.TryGetValue(bone, out Quaternion bindRot))
        {
            bindRot = bone.localRotation;
            cachedFlashbackBindRotations[bone] = bindRot;
        }
        bone.localRotation = bindRot;
    }

    private static void AlignLimbWorldDirection(Transform upperBone, Transform childBone, Vector3 desiredWorldDir, float weight = 1f)
    {
        if (upperBone == null || childBone == null) return;
        Vector3 currentDir = childBone.position - upperBone.position;
        if (currentDir.sqrMagnitude < 0.0001f || desiredWorldDir.sqrMagnitude < 0.0001f) return;
        Quaternion delta = Quaternion.FromToRotation(currentDir.normalized, desiredWorldDir.normalized);
        upperBone.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) * upperBone.rotation;
    }

    private static void ApplyWalkAndAimPose(Transform actor, float phase, bool aimWeapon, float recoil = 0f)
    {
        if (actor == null) return;
        Animator anim = actor.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;

        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

        ResetBoneToBind(lLeg); ResetBoneToBind(rLeg);
        ResetBoneToBind(lKnee); ResetBoneToBind(rKnee);
        ResetBoneToBind(spine);
        ResetBoneToBind(lArm); ResetBoneToBind(lFore);
        ResetBoneToBind(rArm); ResetBoneToBind(rFore);

        float stride = Mathf.Sin(phase);
        Vector3 fwd = actor.forward;
        Vector3 right = actor.right;
        Vector3 up = actor.up;

        // World-space axis-agnostic leg stride (works on ANY Mixamo/Humanoid FBX without flipping or T-posing!)
        AlignLimbWorldDirection(lLeg, lKnee, (-up + fwd * (stride * 0.36f)).normalized);
        AlignLimbWorldDirection(rLeg, rKnee, (-up - fwd * (stride * 0.36f)).normalized);

        if (aimWeapon)
        {
            float recoilLift = Mathf.Sin(recoil * Mathf.Deg2Rad) * 0.35f;
            // Right arm aims weapon forward; left arm supports forward/inward (NO T-pose!)
            AlignLimbWorldDirection(rArm, rFore, (fwd * 0.92f + up * (0.08f + recoilLift) - right * 0.14f).normalized);
            AlignLimbWorldDirection(rFore, rHand, (fwd * 0.96f + up * (0.10f + recoilLift)).normalized);
            AlignLimbWorldDirection(lArm, lFore, (fwd * 0.78f - up * 0.32f + right * 0.35f).normalized);
            AlignLimbWorldDirection(lFore, lHand, (fwd * 0.90f + right * 0.42f + up * 0.06f).normalized);
        }
        else
        {
            // Natural relaxed walking arms hanging down at sides with gentle counter-swing
            AlignLimbWorldDirection(lArm, lFore, (-up * 0.94f - right * 0.10f - fwd * (stride * 0.28f)).normalized);
            AlignLimbWorldDirection(lFore, lHand, (-up * 0.92f + fwd * (0.16f - stride * 0.22f)).normalized);
            AlignLimbWorldDirection(rArm, rFore, (-up * 0.94f + right * 0.10f + fwd * (stride * 0.28f)).normalized);
            AlignLimbWorldDirection(rFore, rHand, (-up * 0.92f + fwd * (0.16f + stride * 0.22f)).normalized);
        }
    }

    private static void ApplyProtectiveShieldPose(Transform actor, float t)
    {
        if (actor == null) return;
        Animator anim = actor.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);

        ResetBoneToBind(spine); ResetBoneToBind(head);
        ResetBoneToBind(lArm); ResetBoneToBind(lFore);
        ResetBoneToBind(rArm); ResetBoneToBind(rFore);

        Vector3 fwd = actor.forward;
        Vector3 right = actor.right;
        Vector3 up = actor.up;

        // Defensive bent-arm shielding stance (hands raised slightly forward & down—NEVER flat horizontal T-pose!)
        AlignLimbWorldDirection(lArm, lFore, (-up * 0.62f + fwd * 0.65f - right * 0.38f).normalized);
        AlignLimbWorldDirection(lFore, lHand, (fwd * 0.85f + up * 0.35f + right * 0.22f).normalized);
        AlignLimbWorldDirection(rArm, rFore, (-up * 0.62f + fwd * 0.65f + right * 0.38f).normalized);
        AlignLimbWorldDirection(rFore, rHand, (fwd * 0.85f + up * 0.35f - right * 0.22f).normalized);
    }

    private static void ApplyHuddledChildPose(Transform actor, float t, float sideSign)
    {
        if (actor == null) return;
        Animator anim = actor.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

        ResetBoneToBind(spine); ResetBoneToBind(head);
        ResetBoneToBind(lArm); ResetBoneToBind(lFore);
        ResetBoneToBind(rArm); ResetBoneToBind(rFore);

        Vector3 fwd = actor.forward;
        Vector3 right = actor.right;
        Vector3 up = actor.up;

        // Arms tucked tightly inward across chest (frightened huddle, zero T-pose!)
        AlignLimbWorldDirection(lArm, lFore, (-up * 0.88f + fwd * 0.38f + right * 0.16f).normalized);
        AlignLimbWorldDirection(lFore, lHand, (up * 0.35f + fwd * 0.65f + right * 0.55f).normalized);
        AlignLimbWorldDirection(rArm, rFore, (-up * 0.88f + fwd * 0.38f - right * 0.16f).normalized);
        AlignLimbWorldDirection(rFore, rHand, (up * 0.35f + fwd * 0.65f - right * 0.55f).normalized);
    }

    private static void ApplyGriefFreezePose(Transform actor, float t)
    {
        if (actor == null) return;
        Animator anim = actor.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;

        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);

        ResetBoneToBind(lArm); ResetBoneToBind(lFore);
        ResetBoneToBind(rArm); ResetBoneToBind(rFore);

        Vector3 up = actor.up;
        Vector3 right = actor.right;
        Vector3 fwd = actor.forward;
        AlignLimbWorldDirection(lArm, lFore, (-up * 0.96f - right * 0.08f + fwd * 0.08f).normalized);
        AlignLimbWorldDirection(lFore, lHand, (-up * 0.96f + fwd * 0.12f).normalized);
        AlignLimbWorldDirection(rArm, rFore, (-up * 0.96f + right * 0.08f + fwd * 0.08f).normalized);
        AlignLimbWorldDirection(rFore, rHand, (-up * 0.96f + fwd * 0.12f).normalized);
    }

    private void DestroyMemoryStage()
    {
        cachedFlashbackBindRotations.Clear();
        if (flashbackFrontDoor != null)
        {
            if (!flashbackDoorWasOpen && flashbackFrontDoor.IsOpen)
            {
                flashbackFrontDoor.ToggleDoor();
            }
            flashbackFrontDoor = null;
        }
        if (memoryStageRoot != null)
        {
            Destroy(memoryStageRoot);
            memoryStageRoot = null;
            memoryRobbersGroup = null;
            memoryFamilyGroup = null;
            memoryFishermanActor = null;
            memoryRobberA = null;
            memoryRobberB = null;
            memoryWifeActor = null;
            memoryChildA = null;
            memoryChildB = null;
            memoryDramaticLight = null;
            memoryMuzzleFlashLight = null;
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

        // Bottom letterbox backing bar (holds sleek integrated cutscene subtitles directly inside the black strip)
        GameObject botBar = new GameObject("LetterboxBottom", typeof(RectTransform), typeof(Image));
        botBar.transform.SetParent(cinemaOverlayRoot.transform, false);
        bottomBarRt = botBar.GetComponent<RectTransform>();
        bottomBarRt.anchorMin = new Vector2(0f, 0f);
        bottomBarRt.anchorMax = new Vector2(1f, 0f);
        bottomBarRt.pivot = new Vector2(0.5f, 0f);
        bottomBarRt.sizeDelta = new Vector2(0f, 146f);
        bottomBarRt.anchoredPosition = new Vector2(0f, -146f);
        Image botImg = botBar.GetComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.96f);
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
        if (bottomBarRt != null) bottomBarRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-146f, 0f, s));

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
