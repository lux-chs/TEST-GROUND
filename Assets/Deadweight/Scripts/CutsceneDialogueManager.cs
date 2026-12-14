using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Full 3D cinematic Ending 1 ("CLEAR WATERS") post-boss revelation & backstory flashback sequence:
/// - Phase 0 (Continuous Boss-to-Wife Transformation, no cut to black):
///   As the defeated boss floats on the dark water, her crimson aura & dark mist dissolve into
///   warm golden sunset particles while the stormy sea calms into a mirror-like golden sea and
///   her body rises & transforms smoothly into His Wife in natural human clothes with idle breathing
///   and subtle water ripples beneath her feet. Camera smoothly orbits from behind the trembling
///   Fisherman on the boat into a warm over-the-shoulder two-shot framing both facing each other.
/// - Beats 0-1 ("THE REVELATION"): Warm face-to-face over-the-shoulder conversation on the golden water.
/// - Beats 2-6 (3D Cabin Memory Flashback — STRICTLY 1 Robber, 1 Child, ZERO T-poses, desaturated grainy vignette):
///   * Shot 1 ("MEMORY — THAT NIGHT"): 1 armed robber forces open cabin door & threatens mother + single child inside.
///   * Shot 2 ("MEMORY — THE BREAK-IN"): Dynamic low-angle shot as mother fights back with household skillet, knocking robber off balance.
///   * Shot 3 ("MEMORY — THE BREAK-IN"): Robber recovers, fires twice (muzzle flashes + slow-mo beat), mother & child collapse into spreading blood pool, robber panics & sprints out leaving door ajar.
///   * Shot 4A ("MEMORY — WALKING HOME"): Exhausted Fisherman walks home carrying fishing gear, spots ajar door with warm light spilling out.
///   * Shot 4B ("MEMORY — TOO LATE"): Follows him pushing open door, stopping dead, dropping gear & falling to knees as camera pans to reveal wife & child dead together in blood pool.
/// - Beats 7-9 ("THE TRUTH", "THE BASEMENT KEEPSAKES", "SAY GOODBYE"):
///   Returns cleanly to Wife & Fisherman face-to-face on the golden water (never empty buoys),
///   cuts to warm glowing Basement Shed Door, and concludes with peaceful farewell before unlocking basement padlock.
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
    public List<DialogueLine> truthDialogueLines = new List<DialogueLine>();

    private static List<DialogueLine> BuildCanonicalDialogueLines()
    {
        return new List<DialogueLine>
        {
            new DialogueLine { speaker = "His Wife",  line = "Stop shaking, my love... Look at me. It isn't a monster standing in front of you." },
            new DialogueLine { speaker = "Fisherman", line = "No... the blood in the water, the hands, the basement... I thought I had done something unforgivable." },
            new DialogueLine { speaker = "His Wife",  line = "You didn't hurt us. Remember that night—when the robber broke into our home while you were still on the road." },
            new DialogueLine { speaker = "His Wife",  line = "I fought back to shield our child... I swung at him with everything I had to drive him back." },
            new DialogueLine { speaker = "His Wife",  line = "He showed no mercy... He raised his gun, shot us both, and fled into the dark." },
            new DialogueLine { speaker = "Fisherman", line = "I remember walking home late with my fishing gear... Seeing the cabin from afar, and spotting the front door standing open..." },
            new DialogueLine { speaker = "Fisherman", line = "I pushed the door open and froze... I was too late to save you. Too late to save our child." },
            new DialogueLine { speaker = "His Wife",  line = "Your mind couldn't bear the guilt of arriving too late. Every day you fished alone, that guilt twisted into nightmares." },
            new DialogueLine { speaker = "His Wife",  line = "There is no body hidden under the basement. Only the things we left behind—our photos, our child's toys, my coat—everything you locked away to hold onto us." },
            new DialogueLine { speaker = "His Wife",  line = "Let go of the blame, and come say goodbye properly. Go to the basement, and bring us flowers." }
        };
    }

    private BossEnemy activeBoss;
    private int lineIndex;
    private bool isPlayingCutscene;
    private bool isInTransformationPhase;
    private bool isRevealingLine;
    private float revealCharsFloat;
    private float postRevealPauseTimer;
    private string currentFullLine = "";
    private Coroutine activeSequenceCoroutine;
    private Coroutine shotSlowMoCoroutine;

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
    private Quaternion savedPlayerRot;
    private bool hasSavedPlayerRot;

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

    // Secondary cut inside multi-beat shots (Shot 4B reverse interior reveal)
    private bool beat2DoorForcedOpen;
    private bool beat6ReversedToInterior;
    private bool beat4Shot1Fired;
    private bool beat4Shot2Fired;
    private bool beat4DoorAjarApplied;
    private bool beat6GearDropped;

    // Continuous subtle water ripples beneath the transformed Wife's feet
    private LineRenderer wifeFootRippleA;
    private LineRenderer wifeFootRippleB;
    private Material wifeFootRippleMat;
    private float wifeRipplePhase;
    private float fishermanTrembleWeight;

    // 3D Backstory Memory Stage (spawned temporarily inside & outside Cabin_House during Beats 2-6)
    // STRICTLY 1 Robber, 1 Child, 1 Wife/Mother, 1 Fisherman!
    private GameObject memoryStageRoot;
    private GameObject memoryRobberActor;
    private GameObject memoryWifeActor;
    private GameObject memoryChildActor;
    private GameObject memoryFishermanActor;

    private GameObject robberGunObj;
    private GameObject robberMuzzleFlashMesh;
    private Light memoryMuzzleFlashLight;
    private GameObject motherSkilletProp;
    private GameObject memoryBloodPoolObj;
    private GameObject fishermanRodProp;
    private GameObject fishermanTackleProp;

    private Light memoryInteriorWarmLight;
    private Light memoryInteriorFillLight;
    private Light memoryPorchSpillLight;
    private Light memoryNightMoonLight;
    private Light memoryBasementGlowLight;
    private Light wifeFaceKeyLight;
    private Light wifeFaceFillLight;

    private FurnishedCabinDoor flashbackFrontDoor;
    private bool flashbackDoorWasOpen;

    // Computed real cabin spatial anchors (interior living/kitchen + doorway + exterior walking path)
    private Vector3 doorCenterWorld;
    private Vector3 doorOutwardDir;   // Points outside toward porch & walking path
    private Vector3 doorInwardDir;    // Points inside into living/kitchen area
    private Vector3 doorRightDir;
    private float cabinFloorY;

    private Vector3 robberEntryOutsidePos;
    private Vector3 robberThreatInsidePos;
    private Vector3 robberLungePos;
    private Vector3 robberKnockedBackPos;
    private Vector3 robberFleeOutsidePos;

    private Vector3 motherStandPos;
    private Vector3 motherFightPos;
    private Vector3 motherCollapsePos;
    private Vector3 childCowerPos;
    private Vector3 childCollapsePos;

    private Vector3 fishermanPathStartPos;
    private Vector3 fishermanPorchPos;
    private Vector3 fishermanDoorwayStopPos;
    private Vector3 droppedRodPos;
    private Vector3 droppedTacklePos;

    private GameObject hiddenEquippedProp;

    // Cinematic Overlay UI (exact 2.39:1 letterbox bars, subtle memory wash, flash, act caption)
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

    // Procedural emotional score + crisp gunshot audio cue
    private AudioSource scoreSource;
    private AudioSource sfxSource;
    private static AudioClip cachedScoreClip;
    private static AudioClip cachedSingleGunshotClip;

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
        EnsureCanonicalDialogueLines();
    }

    private void EnsureCanonicalDialogueLines()
    {
        // Always enforce our exact singular 1-robber, 1-child, 10-beat Ending 1 script
        // so stale Inspector-serialized plural lines in scene assets never override it.
        truthDialogueLines = BuildCanonicalDialogueLines();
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
        activeSequenceCoroutine = null;
        shotSlowMoCoroutine = null;
        isPlayingCutscene = false;
        isInTransformationPhase = false;
        skipWidget?.HideAndReset();
        DeadweightHUD.Instance?.HideDialogue();
        CleanupCutsceneResourcesImmediate();
        DeadweightAudioManager.Instance?.ClearMusicOverride(0.55f);
        RestoreHiddenEquippedProp();
        RestoreCutsceneCamera();
        InsanityManager.Instance?.ClearCinematicAtmosphereOverride();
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

        UpdateCinemaOverlays(dt);
        UpdateWifeFootRipples(dt);

        if (skipWidget != null && skipWidget.UpdateSkip())
        {
            EndCutscene();
            return;
        }

        // During Phase 0 (Continuous Boss-to-Wife Transformation), the coroutine drives camera & particles directly
        if (isInTransformationPhase) return;

        shotElapsed += dt;
        UpdateCutsceneCamera(dt);
        UpdateMemoryStageAnimation(dt);
        UpdateTypewriterReveal(dt);
    }

    void LateUpdate()
    {
        if (!isPlayingCutscene) return;

        // Subtle emotional trembling on Fisherman during the transformation & opening revelation
        if (fishermanTrembleWeight > 0.001f && playerTransform != null)
        {
            ApplyFishermanTrembleOverlay(playerTransform, fishermanTrembleWeight, cutsceneTimer);
        }

        // Gentle breathing idle overlay on the transformed Wife over the golden water (zero T-pose!)
        if (activeBoss != null && activeBoss.CutsceneWifeModel != null && activeBoss.CutsceneWifeModel.activeInHierarchy)
        {
            ApplyGentleWifeSeaBreathing(activeBoss.CutsceneWifeModel.transform, cutsceneTimer);
        }

        // Full-body procedural bone poses on ALL flashback characters every single frame (ZERO T-poses!)
        if (!isInTransformationPhase && memoryStageRoot != null)
        {
            ApplyProceduralFlashbackPoses();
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
            int prevChars = hud.dialogueBodyText.maxVisibleCharacters;
            revealCharsFloat += dt * Mathf.Max(10f, charactersPerSecond);
            int nextChars = Mathf.Min(totalChars, Mathf.FloorToInt(revealCharsFloat));
            hud.dialogueBodyText.maxVisibleCharacters = nextChars;
            if (nextChars > prevChars && (nextChars % 5 == 0))
            {
                char ch = (nextChars - 1 >= 0 && nextChars - 1 < currentFullLine.Length) ? currentFullLine[nextChars - 1] : 'a';
                if (!char.IsWhiteSpace(ch) && !char.IsPunctuation(ch))
                {
                    string activeSpeaker = (lineIndex >= 0 && lineIndex < truthDialogueLines.Count)
                        ? truthDialogueLines[lineIndex].speaker
                        : "";
                    DeadweightAudioManager.Instance?.PlayNpcVoiceBlip(activeSpeaker, 0.45f, subtleCutsceneMode: true);
                }
            }
        }
        else
        {
            isRevealingLine = false;
            hud.dialogueBodyText.maxVisibleCharacters = int.MaxValue;
            postRevealPauseTimer += dt;
            float beatDelay = (lineIndex == 4 || lineIndex == 6)
                ? Mathf.Max(postRevealAutoAdvanceDelay, 3.35f)
                : postRevealAutoAdvanceDelay;
            if (postRevealPauseTimer >= beatDelay)
            {
                AdvanceLine();
            }
        }
    }

    public void StartTruthCutscene(BossEnemy boss)
    {
        if (isPlayingCutscene) return;
        EnsureCanonicalDialogueLines();

        activeBoss = boss;
        bool seamlessFromDefeat = activeBoss != null && activeBoss.HasSeamlessEndingHandoff;

        lineIndex = 0;
        cutsceneTimer = 0f;
        letterboxLerp = seamlessFromDefeat ? 1f : 0f;
        isPlayingCutscene = true;
        isInTransformationPhase = true;
        fishermanTrembleWeight = 1f;

        Time.timeScale = 1f;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
        ObjectiveDirectionalIndicator.HideAllImmediate();
        SetPlayerMovementFrozen(true);

        // Automatically stow & hide the Fish Cooler so the Fisherman is empty-handed through Ending 1
        FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        if (cooler != null) cooler.StowAndHideForEnding();
        SetupCutsceneCamera();
        if (playerTransform != null)
        {
            savedPlayerRot = playerTransform.rotation;
            hasSavedPlayerRot = true;
            PlayerCarryPickupAnimator.GetOrAdd(playerTransform)?.SetCarrying(false);
        }

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        if (hotbar != null && hotbar.CurrentEquippedInstance != null && hotbar.CurrentEquippedInstance.activeSelf)
        {
            hiddenEquippedProp = hotbar.CurrentEquippedInstance;
            hiddenEquippedProp.SetActive(false);
        }

        EnsureCinemaOverlayUI();
        if (cinemaOverlayRoot != null) cinemaOverlayRoot.SetActive(true);
        if (seamlessFromDefeat)
        {
            // Seamless handoff: snap our bars directly to full 2.39:1 and hide boss's duplicate bars on the exact same frame
            UpdateCinemaOverlays(0f);
            activeBoss.ReleaseHandoffLetterboxToCutscene();
        }

        SetActHeader("THE REVELATION");
        skipWidget?.BeginCutscene(BackstoryCutsceneId);
        // Immediately cut Act III combat drums under a dramatic resonant swell and smoothly crossfade
        // into the emotional solo felt-piano theme as golden particles surround her!
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.Instance.TransitionBossToEnding1Revelation(1.65f);
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Run continuous Boss-to-Wife Transformation BEFORE Beat 0 (zero cut to black!)
        if (activeSequenceCoroutine != null) StopCoroutine(activeSequenceCoroutine);
        activeSequenceCoroutine = StartCoroutine(BossToWifeTransformationRoutine(seamlessFromDefeat));
    }

    // -------------------------------------------------------------------------
    // ENDING 1 PHASE 0: CONTINUOUS BOSS-TO-WIFE TRANSFORMATION ("THE REVELATION")
    // -------------------------------------------------------------------------
    private IEnumerator BossToWifeTransformationRoutine(bool seamlessFromDefeat)
    {
        isInTransformationPhase = true;
        DeadweightHUD.Instance?.HideDialogue();

        Transform bossTr = activeBoss != null ? activeBoss.transform : null;
        BoatController boat = BoatController.ActiveBoat;

        // 1. POSTURE RELAXATION FIRST: immediately lower arms naturally to sides & straighten upright (ZERO raised arm!)
        if (activeBoss != null)
        {
            activeBoss.BeginRevelationRelaxation();
        }
        float startBossScale = activeBoss != null ? Mathf.Max(1.0f, activeBoss.CurrentScale) : 1.0f;

        // Prepare natural human Wife model hidden initially so we can smoothly morph from giant monster -> 1.0x human Wife!
        GameObject wifeModel = activeBoss != null ? activeBoss.EnsureCutsceneWifeModelPrepared(initiallyVisible: false) : null;
        GameObject monsterModel = activeBoss != null ? activeBoss.BossMonsterModel : null;
        if (monsterModel != null) monsterModel.SetActive(true);

        // Compute clean open-water framing positions for Wife & Fisherman facing each other
        ComputeGoldenSeaFramingPositions(bossTr, boat, out Vector3 wifeTargetPos, out Vector3 seaDir, out Vector3 seaRight);
        Vector3 bossStartPos = bossTr != null ? bossTr.position : wifeTargetPos;
        Quaternion bossStartRot = bossTr != null ? bossTr.rotation : Quaternion.LookRotation(-seaDir, Vector3.up);
        Quaternion wifeFaceFishermanRot = Quaternion.LookRotation(-seaDir, Vector3.up);
        Quaternion fishermanFaceWifeRot = Quaternion.LookRotation(seaDir, Vector3.up);

        Vector3 playerHead = playerTransform != null
            ? playerTransform.position + Vector3.up * 1.54f
            : wifeTargetPos - seaDir * 5.2f + Vector3.up * 1.54f;

        // Build calm mirror-like golden sunset atmosphere target
        BlackwaterAtmospherePresets.AtmosphereState goldenSeaAtmo = CreateCalmGoldenMirrorAtmosphere();
        InsanityManager insanityMgr = InsanityManager.Instance;

        // Camera starts seamlessly from live combat pose (or behind trembling Fisherman scaled to view giant silhouette)
        Vector3 behindFishermanPos = playerHead - seaDir * (2.8f + startBossScale * 0.55f) + seaRight * 0.85f + Vector3.up * 0.65f;
        behindFishermanPos = KeepPointClearOfBoat(behindFishermanPos, boat, extraPad: 0.35f, liftIfInside: true);
        Vector3 startCamPos = (seamlessFromDefeat && mainCam != null) ? mainCam.transform.position : behindFishermanPos;
        Quaternion startCamRot = (seamlessFromDefeat && mainCam != null)
            ? mainCam.transform.rotation
            : Quaternion.LookRotation(((bossStartPos + Vector3.up * (1.25f * startBossScale)) - startCamPos).normalized, Vector3.up);
        float startFov = (seamlessFromDefeat && mainCam != null) ? mainCam.fieldOfView : 52f;

        // Target warm over-the-shoulder two-shot framing BOTH Fisherman and 1.0x Wife facing each other on golden water!
        Vector3 wifeHeadFinal = wifeTargetPos + Vector3.up * 1.50f;
        Vector3 otsEndPos = ComputeOverTheShoulderTwoShotPos(playerHead, wifeHeadFinal, seaDir, seaRight, boat);
        Vector3 otsLookTarget = Vector3.Lerp(playerHead, wifeHeadFinal, 0.72f) - Vector3.up * 0.06f;

        // Mid-orbit waypoint curving gracefully around the Fisherman's right shoulder
        Vector3 orbitMidPos = playerHead - seaDir * 2.15f + seaRight * 3.10f + Vector3.up * 0.85f;
        orbitMidPos = KeepPointClearOfBoat(orbitMidPos, boat, extraPad: 0.45f, liftIfInside: true);

        CreateWifeFootRipples();

        Color paleStartTint = Color.white;
        Color paleStartEmis = new Color(0.035f, 0.045f, 0.06f);
        Color paleStartLight = new Color(0.78f, 0.86f, 0.94f);

        Color goldTint = new Color(1.0f, 0.96f, 0.86f, 1f);
        Color goldEmis = new Color(0.55f, 0.38f, 0.14f);
        Color goldLight = new Color(1.0f, 0.86f, 0.56f);

        // Soft glowing transformation aura sphere scaled smoothly with the boss as she shrinks 2.5x -> 1.0x
        GameObject morphHalo = CreateGoldenMorphHalo(wifeTargetPos + Vector3.up * (0.95f * startBossScale));

        const float totalDur = 4.85f;
        float t = 0f;
        float nextGoldenBurst = 0.05f;
        bool swappedToHumanWife = false;
        Vector3 monsterOrigScale = monsterModel != null ? monsterModel.transform.localScale : Vector3.one;
        Vector3 wifeOrigScale = wifeModel != null ? wifeModel.transform.localScale : Vector3.one;

        while (t < totalDur && isPlayingCutscene)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / totalDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);

            // Calm the storm-darkened water into a mirror-like golden sea smoothly across 0.0 -> 3.4s
            float calmU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 3.40f));
            insanityMgr?.SetCinematicAtmosphereOverride(goldenSeaAtmo, calmU, filmGrain: 0f, waveCalm: calmU * 0.88f);
            SetMemoryTint(new Color(0.24f, 0.17f, 0.08f), Mathf.Lerp(0.08f, 0.12f, calmU));

            // Turn Fisherman gently to face her while trembling gradually subsides
            if (playerTransform != null)
            {
                playerTransform.rotation = Quaternion.Slerp(playerTransform.rotation, fishermanFaceWifeRot, 1f - Mathf.Exp(-3.5f * dt));
            }
            fishermanTrembleWeight = Mathf.Lerp(1.0f, 0.35f, ease);

            // 2. SMOOTH SCALE LERP (2.5x -> 1.0x over 2.80 seconds inside golden aura!)
            float shrinkU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.30f) / 2.80f));
            float liveScale = Mathf.Lerp(startBossScale, 1.0f, shrinkU);
            if (activeBoss != null)
            {
                activeBoss.SetScaleForCutscene(liveScale);
            }

            // 3. SURFACE-LOCKED TRANSITION: keep her feet planted right on y = waterSurfaceY throughout the entire shrink!
            if (bossTr != null)
            {
                Vector3 driftXZ = Vector3.Lerp(bossStartPos, wifeTargetPos, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 3.10f)));
                float waveY = BlackwaterWaterPhysics.SampleWaveHeight(driftXZ);
                bossTr.position = new Vector3(driftXZ.x, waveY, driftXZ.z);
                bossTr.rotation = Quaternion.Slerp(bossStartRot, wifeFaceFishermanRot, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.80f)));
            }

            // Dissolve pale spectral aura into warm golden sunset glow while monster fades, then keep light gentle for Wife's face!
            float auraT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 2.60f));
            if (activeBoss != null && !swappedToHumanWife)
            {
                float lightInt = Mathf.Lerp(1.25f, 1.85f, auraT);
                activeBoss.SetBossVisualGlow(
                    Color.Lerp(paleStartTint, goldTint, auraT),
                    Color.Lerp(paleStartEmis, goldEmis * 0.45f, auraT),
                    Color.Lerp(paleStartLight, goldLight, auraT),
                    lightInt);
            }
            else if (activeBoss != null && activeBoss.BossFaceLight != null)
            {
                // Balanced warm golden-hour face lighting (never overexposing or leaving her face in shadow)
                activeBoss.BossFaceLight.transform.localPosition = new Vector3(0.48f, 1.64f, 1.24f);
                activeBoss.BossFaceLight.color = new Color(1.0f, 0.86f, 0.66f);
                activeBoss.BossFaceLight.intensity = Mathf.Lerp(activeBoss.BossFaceLight.intensity, 0.65f, dt * 6f);
                activeBoss.BossFaceLight.range = 4.6f;
                if (bossTr != null)
                {
                    UpdateWifeFacePortraitLights(bossTr.position, seaDir, seaRight, enabled: true);
                }
            }

            // Spawn rising warm golden sunset particles proportional to her live shrinking scale
            if (t >= nextGoldenBurst && bossTr != null)
            {
                nextGoldenBurst += (t < 3.3f) ? 0.22f : 0.42f;
                SpawnGoldenSunsetParticles(
                    bossTr.position + Vector3.up * (0.25f * liveScale),
                    count: t < 3.2f ? 18 : 8,
                    duration: 1.95f,
                    radiusScale: Mathf.Lerp(1.0f, 1.95f, Mathf.InverseLerp(1.0f, Mathf.Max(1.5f, startBossScale), liveScale)));
            }

            // Continuous golden morph envelope wrapping her shrinking body -> fades cleanly to 0 before 2.95s so Wife's face is crystal clear!
            float haloU = Mathf.Clamp01((t - 0.70f) / 2.22f);
            float haloPeak = (t >= 0.70f && t <= 2.92f) ? Mathf.Sin(haloU * Mathf.PI) : 0f;
            if (morphHalo != null && bossTr != null)
            {
                if (t > 2.95f)
                {
                    Destroy(morphHalo);
                    morphHalo = null;
                }
                else
                {
                    morphHalo.transform.position = bossTr.position + Vector3.up * (0.95f * liveScale);
                    float haloSize = Mathf.Lerp(0.18f, 1.85f, haloPeak) * liveScale;
                    morphHalo.transform.localScale = new Vector3(haloSize * 0.62f, haloSize * 1.06f, haloSize * 0.62f);
                    Renderer hr = morphHalo.GetComponent<Renderer>();
                    if (hr != null && hr.sharedMaterial != null)
                    {
                        hr.sharedMaterial.color = new Color(1.0f, 0.86f, 0.52f, haloPeak * 0.42f);
                    }
                }
            }

            if (t < 2.72f)
            {
                if (monsterModel != null)
                {
                    monsterModel.transform.localScale = monsterOrigScale;
                }
            }
            else
            {
                if (!swappedToHumanWife)
                {
                    swappedToHumanWife = true;
                    if (activeBoss != null)
                    {
                        activeBoss.SetBossMonsterVisible(false);
                        activeBoss.SetCutsceneWifeVisible(true);
                    }
                    if (bossTr != null)
                    {
                        SpawnGoldenSunsetParticles(bossTr.position + Vector3.up * 0.85f, count: 24, duration: 2.0f);
                        UpdateWifeFacePortraitLights(bossTr.position, seaDir, seaRight, enabled: true);
                    }
                    // Ensure Ending1_ClearWaters solo piano is actively playing (seamless from StartTruthCutscene crossfade)
                    StartEmotionalScore();
                }
                if (wifeModel != null)
                {
                    wifeModel.transform.localScale = wifeOrigScale;
                }
            }

            // Smooth quadratic Bezier camera orbit with strict boat, water & actor clearance (zero clipping!)
            if (mainCam != null)
            {
                float inv = 1f - ease;
                Vector3 camPos = inv * inv * startCamPos + 2f * inv * ease * orbitMidPos + ease * ease * otsEndPos;
                camPos = KeepPointClearOfBoat(camPos, boat, extraPad: 0.62f, liftIfInside: true);
                float minWaterCamY = BlackwaterWaterPhysics.SampleWaveHeight(camPos) + 1.05f;
                if (camPos.y < minWaterCamY) camPos.y = minWaterCamY;
                // Keep camera clear of Fisherman's head/shoulders and the transforming Wife/Boss
                Vector3 fromPlayer = camPos - playerHead;
                if (fromPlayer.sqrMagnitude < 1.25f * 1.25f && fromPlayer.sqrMagnitude > 0.0001f)
                {
                    camPos = playerHead + fromPlayer.normalized * 1.25f;
                }
                if (bossTr != null)
                {
                    Vector3 bossMid = bossTr.position + Vector3.up * (1.15f * liveScale);
                    Vector3 fromBoss = camPos - bossMid;
                    float minBossDist = 1.65f + 0.55f * liveScale;
                    if (fromBoss.sqrMagnitude < minBossDist * minBossDist && fromBoss.sqrMagnitude > 0.0001f)
                    {
                        camPos = bossMid + fromBoss.normalized * minBossDist;
                    }
                }
                Vector3 liveWifeHead = bossTr != null ? bossTr.position + Vector3.up * (1.36f * liveScale) : wifeHeadFinal;
                Vector3 lookTarget = Vector3.Lerp(liveWifeHead, otsLookTarget, ease);
                Quaternion desiredRot = Quaternion.LookRotation((lookTarget - camPos).normalized, Vector3.up);
                mainCam.transform.position = camPos;
                mainCam.transform.rotation = Quaternion.Slerp(startCamRot, desiredRot, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.45f)));
                mainCam.fieldOfView = Mathf.Lerp(startFov, 39f, ease);
            }

            yield return null;
        }

        if (morphHalo != null) Destroy(morphHalo);

        // Guarantee Wife is locked at exact 1.0x normal human scale with feet planted on waterSurfaceY!
        if (activeBoss != null)
        {
            activeBoss.SetScaleForCutscene(1.0f);
            activeBoss.SetBossMonsterVisible(false);
            activeBoss.SetCutsceneWifeVisible(true);
            if (wifeModel != null) wifeModel.transform.localScale = wifeOrigScale;
            if (bossTr != null)
            {
                float wy = BlackwaterWaterPhysics.SampleWaveHeight(wifeTargetPos);
                bossTr.position = new Vector3(wifeTargetPos.x, wy, wifeTargetPos.z);
                UpdateWifeFacePortraitLights(bossTr.position, seaDir, seaRight, enabled: true);
            }
            if (activeBoss.BossFaceLight != null)
            {
                activeBoss.BossFaceLight.transform.localPosition = new Vector3(0.48f, 1.64f, 1.24f);
                activeBoss.BossFaceLight.color = new Color(1.0f, 0.86f, 0.66f);
                activeBoss.BossFaceLight.intensity = 0.65f;
                activeBoss.BossFaceLight.range = 4.6f;
            }
        }

        isInTransformationPhase = false;
        activeSequenceCoroutine = null;

        if (isPlayingCutscene)
        {
            ShowCurrentLine();
        }
    }

    public void AdvanceLine()
    {
        if (!isPlayingCutscene || isInTransformationPhase) return;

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
        if (activeSequenceCoroutine != null)
        {
            StopCoroutine(activeSequenceCoroutine);
            activeSequenceCoroutine = null;
        }
        if (shotSlowMoCoroutine != null)
        {
            StopCoroutine(shotSlowMoCoroutine);
            shotSlowMoCoroutine = null;
        }

        isPlayingCutscene = false;
        isInTransformationPhase = false;
        fishermanTrembleWeight = 0f;
        skipWidget?.MarkCompleted();
        skipWidget?.HideAndReset();
        DeadweightHUD.Instance?.HideDialogue();
        CleanupCutsceneResourcesImmediate();
        RestoreHiddenEquippedProp();
        RestoreCutsceneCamera();
        InsanityManager.Instance?.ClearCinematicAtmosphereOverride();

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
    // 10-BEAT CINEMATIC STAGING: REVELATION -> 4-SHOT FLASHBACK -> THE TRUTH
    // -------------------------------------------------------------------------
    private void StageAndFrameBeat(int beat, string speaker)
    {
        shotElapsed = 0f;
        cameraShakeAmp = 0f;
        instantSnapNextShot = false;
        beat2DoorForcedOpen = false;
        beat6ReversedToInterior = false;
        beat4Shot1Fired = false;
        beat4Shot2Fired = false;
        beat4DoorAjarApplied = false;
        beat6GearDropped = false;

        if (shotSlowMoCoroutine != null)
        {
            StopCoroutine(shotSlowMoCoroutine);
            shotSlowMoCoroutine = null;
            Time.timeScale = 1f;
        }

        Transform bossTr = activeBoss != null ? activeBoss.transform : null;
        BoatController boat = BoatController.ActiveBoat;

        bool isSeaBeat = (beat == 0 || beat == 1 || beat == 7 || beat >= 9);
        Vector3 wifePos = Vector3.zero;
        Vector3 seaDir = Vector3.forward;
        Vector3 seaRight = Vector3.right;

        if (isSeaBeat)
        {
            ComputeGoldenSeaFramingPositions(bossTr, boat, out wifePos, out seaDir, out seaRight);
            if (bossTr != null)
            {
                float waveY = BlackwaterWaterPhysics.SampleWaveHeight(wifePos);
                bossTr.position = new Vector3(wifePos.x, waveY, wifePos.z);
                bossTr.rotation = Quaternion.LookRotation(-seaDir, Vector3.up);
            }
            if (playerTransform != null)
            {
                playerTransform.rotation = Quaternion.LookRotation(seaDir, Vector3.up);
            }
            if (activeBoss != null)
            {
                activeBoss.SetScaleForCutscene(1.0f);
                activeBoss.SetBossMonsterVisible(false);
                activeBoss.SetCutsceneWifeVisible(true);
            }
            // Keep the calm mirror-like golden sunset sea active for every sea beat!
            InsanityManager.Instance?.SetCinematicAtmosphereOverride(
                CreateCalmGoldenMirrorAtmosphere(), 1f, filmGrain: 0f, waveCalm: 0.88f);
            UpdateWifeFacePortraitLights(bossTr != null ? bossTr.position : wifePos, seaDir, seaRight, enabled: true);
        }
        else
        {
            UpdateWifeFacePortraitLights(Vector3.zero, Vector3.forward, Vector3.right, enabled: false);
        }

        Vector3 bossHead = bossTr != null
            ? bossTr.position + Vector3.up * 1.50f
            : (playerTransform != null ? playerTransform.position + seaDir * 4.8f + Vector3.up * 1.50f : new Vector3(0f, 1.50f, 14f));
        Vector3 playerHead = playerTransform != null
            ? playerTransform.position + Vector3.up * 1.54f
            : bossHead - seaDir * 4.8f;

        switch (beat)
        {
            // ── BEAT 0: THE REVELATION (Over-the-shoulder two-shot continuing seamlessly from Transformation!) ──
            case 0:
            {
                DestroyMemoryStage();
                SetActHeader("THE REVELATION");
                SetMemoryTint(new Color(0.24f, 0.17f, 0.08f), 0.10f);
                fishermanTrembleWeight = 0.25f;

                Vector3 otsPos = ComputeOverTheShoulderTwoShotPos(playerHead, bossHead, seaDir, seaRight, boat);
                Vector3 otsDriftEnd = otsPos + seaDir * 0.42f - seaRight * 0.22f;
                otsDriftEnd = KeepPointClearOfBoat(otsDriftEnd, boat, extraPad: 0.45f, liftIfInside: true);
                Vector3 lookFocus = Vector3.Lerp(playerHead, bossHead, 0.78f) - Vector3.up * 0.04f;
                SetShot(otsPos, otsDriftEnd, lookFocus, bossHead - Vector3.up * 0.03f, 39f, 35f, 7.5f, snap: false);
                break;
            }

            // ── BEAT 1: THE REVELATION (Reverse warm over-the-shoulder framing the Fisherman) ──
            case 1:
            {
                DestroyMemoryStage();
                SetActHeader("THE REVELATION");
                SetMemoryTint(new Color(0.22f, 0.16f, 0.09f), 0.10f);
                fishermanTrembleWeight = 0.08f;

                Vector3 revStart = KeepPointClearOfBoat(bossHead - seaDir * 1.35f - seaRight * 1.65f + Vector3.up * 0.22f, boat, 0.65f, true);
                Vector3 revEnd = KeepPointClearOfBoat(bossHead - seaDir * 1.85f - seaRight * 1.25f + Vector3.up * 0.18f, boat, 0.65f, true);
                Vector3 lookFocus = Vector3.Lerp(bossHead, playerHead, 0.78f) - Vector3.up * 0.05f;
                SetShot(revStart, revEnd, lookFocus, playerHead - Vector3.up * 0.04f, 43f, 39f, 7.5f, snap: false);
                break;
            }

            // ── BEAT 2 (SHOT 1): MEMORY — THAT NIGHT (1 Robber breaks into cabin, aims gun at Mother & 1 Child) ──
            case 2:
            {
                fishermanTrembleWeight = 0f;
                BuildOrEnsureMemoryStage();
                ApplyDesaturatedMemoryFilter();
                DeadweightAudioManager.Instance?.SetFlashbackRainActive(true);
                DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.BackstoryTragedy, 0.55f, hardStopPrevious: true);
                SetActHeader("MEMORY  —  THAT NIGHT");
                SetMemoryTint(new Color(0.10f, 0.11f, 0.13f), 0.24f);
                TriggerFlash(new Color(0.88f, 0.90f, 0.95f), 0.62f);

                SetDoorState(open: false);
                ActivateActorWithPose(memoryRobberActor, robberEntryOutsidePos,
                    Quaternion.LookRotation(FlatDir(robberEntryOutsidePos, motherStandPos), Vector3.up));
                ActivateActorWithPose(memoryWifeActor, motherStandPos,
                    Quaternion.LookRotation(FlatDir(motherStandPos, robberThreatInsidePos), Vector3.up));
                ActivateActorWithPose(memoryChildActor, childCowerPos,
                    Quaternion.LookRotation(FlatDir(childCowerPos, robberThreatInsidePos), Vector3.up));
                if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);
                if (robberGunObj != null) robberGunObj.SetActive(true);
                if (motherSkilletProp != null) motherSkilletProp.SetActive(false);
                if (memoryBloodPoolObj != null) memoryBloodPoolObj.SetActive(false);

                // Interior living/kitchen framing showing warm cabin interior vs dark open door as Robber bursts in aiming at Mother & Child
                Vector3 midAction = (robberThreatInsidePos + motherStandPos) * 0.5f + Vector3.up * 1.22f;
                Vector3 camStart = ResolveSafeCabinCameraPos(
                    motherStandPos + doorInwardDir * 1.35f + doorRightDir * 2.15f + Vector3.up * 1.48f, midAction);
                Vector3 camEnd = ResolveSafeCabinCameraPos(
                    motherStandPos + doorInwardDir * 0.95f + doorRightDir * 1.65f + Vector3.up * 1.38f, midAction);
                SetShot(camStart, camEnd, doorCenterWorld + Vector3.up * 1.25f, midAction, 48f, 42f, 7.5f, snap: true);
                break;
            }

            // ── BEAT 3 (SHOT 2): MEMORY — THE BREAK-IN (Dynamic low-angle: Mother fights back, knocks Robber off balance!) ──
            case 3:
            {
                BuildOrEnsureMemoryStage();
                ApplyDesaturatedMemoryFilter();
                SetActHeader("MEMORY  —  THE BREAK-IN");
                SetMemoryTint(new Color(0.16f, 0.10f, 0.10f), 0.26f);

                SetDoorState(open: true);
                ActivateActorWithPose(memoryRobberActor, robberThreatInsidePos,
                    Quaternion.LookRotation(FlatDir(robberThreatInsidePos, motherStandPos), Vector3.up));
                ActivateActorWithPose(memoryWifeActor, motherStandPos,
                    Quaternion.LookRotation(FlatDir(motherStandPos, robberThreatInsidePos), Vector3.up));
                ActivateActorWithPose(memoryChildActor, childCowerPos,
                    Quaternion.LookRotation(FlatDir(childCowerPos, robberThreatInsidePos), Vector3.up));
                if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);
                if (robberGunObj != null) robberGunObj.SetActive(true);
                if (motherSkilletProp != null) motherSkilletProp.SetActive(true);
                if (memoryBloodPoolObj != null) memoryBloodPoolObj.SetActive(false);

                // Dynamic low-angle shot inside cabin looking slightly up at the Mother swinging & shoving the lunging Robber!
                Vector3 clashCenter = (robberLungePos + motherFightPos) * 0.5f + Vector3.up * 1.28f;
                Vector3 lowStart = ResolveSafeCabinCameraPos(
                    clashCenter - doorRightDir * 2.25f + doorInwardDir * 0.65f + Vector3.down * 0.62f, clashCenter);
                Vector3 lowEnd = ResolveSafeCabinCameraPos(
                    clashCenter - doorRightDir * 1.75f - doorInwardDir * 0.35f + Vector3.down * 0.48f, clashCenter);
                SetShot(lowStart, lowEnd, clashCenter, clashCenter + Vector3.up * 0.06f, 46f, 40f, 6.8f, snap: true);
                break;
            }

            // ── BEAT 4 (SHOT 3): MEMORY — THE BREAK-IN (Merciless double shot, collapse into blood pool, panicked escape!) ──
            case 4:
            {
                BuildOrEnsureMemoryStage();
                ApplyDesaturatedMemoryFilter();
                SetActHeader("MEMORY  —  THE BREAK-IN");
                SetMemoryTint(new Color(0.22f, 0.08f, 0.09f), 0.30f);

                SetDoorState(open: true);
                ActivateActorWithPose(memoryRobberActor, robberKnockedBackPos,
                    Quaternion.LookRotation(FlatDir(robberKnockedBackPos, motherStandPos), Vector3.up));
                ActivateActorWithPose(memoryWifeActor, motherStandPos,
                    Quaternion.LookRotation(FlatDir(motherStandPos, robberKnockedBackPos), Vector3.up));
                ActivateActorWithPose(memoryChildActor, childCowerPos,
                    Quaternion.LookRotation(FlatDir(childCowerPos, robberKnockedBackPos), Vector3.up));
                if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);
                if (robberGunObj != null) robberGunObj.SetActive(true);
                if (motherSkilletProp != null) motherSkilletProp.SetActive(false);
                if (memoryBloodPoolObj != null)
                {
                    memoryBloodPoolObj.SetActive(true);
                    memoryBloodPoolObj.transform.localScale = new Vector3(0.02f, 0.01f, 0.02f);
                }

                // Dramatic cabin side-angle capturing Robber firing twice, Mother & Child collapsing, then Robber sprinting out the door!
                Vector3 fallCenter = (motherCollapsePos + childCollapsePos) * 0.5f;
                Vector3 camStart = ResolveSafeCabinCameraPos(
                    fallCenter + doorRightDir * 2.45f + doorOutwardDir * 0.75f + Vector3.up * 1.52f,
                    (robberThreatInsidePos + motherStandPos) * 0.5f + Vector3.up * 1.15f);
                Vector3 camEnd = ResolveSafeCabinCameraPos(
                    fallCenter + doorRightDir * 2.15f + doorInwardDir * 0.95f + Vector3.up * 1.62f,
                    (fallCenter + doorCenterWorld) * 0.5f + Vector3.up * 0.72f);
                SetShot(camStart, camEnd,
                    (robberThreatInsidePos + motherStandPos) * 0.5f + Vector3.up * 1.15f,
                    fallCenter + Vector3.up * 0.42f,
                    48f, 44f, 7.6f, snap: true);
                break;
            }

            // ── BEAT 5 (SHOT 4A): MEMORY — WALKING HOME (Exhausted Fisherman walking late w/ gear, sees ajar door!) ──
            case 5:
            {
                BuildOrEnsureMemoryStage();
                ApplyDesaturatedMemoryFilter();
                DeadweightAudioManager.Instance?.SetFlashbackRainActive(true);
                DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.BackstoryLament, 1.35f);
                SetActHeader("MEMORY  —  WALKING HOME");
                SetMemoryTint(new Color(0.08f, 0.11f, 0.16f), 0.28f);
                TriggerFlash(new Color(0.84f, 0.88f, 0.94f), 0.42f);

                // Door stands slightly ajar with warm interior light spilling out onto the dark porch
                SetDoorState(open: true);
                if (memoryRobberActor != null) memoryRobberActor.SetActive(false);
                // Keep Mother & Child collapsed on floor inside with blood pool ready for doorway discovery!
                ActivateActorWithPose(memoryWifeActor, motherCollapsePos,
                    Quaternion.LookRotation(doorRightDir, Vector3.up));
                ActivateActorWithPose(memoryChildActor, childCollapsePos,
                    Quaternion.LookRotation(-doorRightDir, Vector3.up));
                if (memoryBloodPoolObj != null)
                {
                    memoryBloodPoolObj.SetActive(true);
                    memoryBloodPoolObj.transform.localScale = new Vector3(1.85f, 0.012f, 1.55f);
                }

                ActivateActorWithPose(memoryFishermanActor, fishermanPathStartPos,
                    Quaternion.LookRotation(FlatDir(fishermanPathStartPos, doorCenterWorld), Vector3.up));
                AttachFishingGearToFisherman(attached: true);

                // Melancholic exterior tracking shot beside/behind exhausted Fisherman walking along path toward glowing ajar door
                Vector3 camStart = fishermanPathStartPos + doorOutwardDir * 2.85f - doorRightDir * 1.85f + Vector3.up * 1.72f;
                Vector3 camEnd = fishermanPorchPos + doorOutwardDir * 3.10f - doorRightDir * 1.15f + Vector3.up * 1.65f;
                SetShot(camStart, camEnd,
                    fishermanPathStartPos + Vector3.up * 1.35f,
                    doorCenterWorld + Vector3.up * 1.35f,
                    46f, 42f, 7.6f, snap: true);
                break;
            }

            // ── BEAT 6 (SHOT 4B): MEMORY — TOO LATE (Pushes door -> freezes -> reverse interior drop to knees + reveal!) ──
            case 6:
            {
                BuildOrEnsureMemoryStage();
                ApplyDesaturatedMemoryFilter();
                SetActHeader("MEMORY  —  TOO LATE");
                SetMemoryTint(new Color(0.08f, 0.09f, 0.14f), 0.32f);

                SetDoorState(open: true);
                if (memoryRobberActor != null) memoryRobberActor.SetActive(false);
                ActivateActorWithPose(memoryWifeActor, motherCollapsePos,
                    Quaternion.LookRotation(doorRightDir, Vector3.up));
                ActivateActorWithPose(memoryChildActor, childCollapsePos,
                    Quaternion.LookRotation(-doorRightDir, Vector3.up));
                if (memoryBloodPoolObj != null)
                {
                    memoryBloodPoolObj.SetActive(true);
                    memoryBloodPoolObj.transform.localScale = new Vector3(1.85f, 0.012f, 1.55f);
                }

                ActivateActorWithPose(memoryFishermanActor, fishermanPorchPos,
                    Quaternion.LookRotation(FlatDir(fishermanPorchPos, motherCollapsePos), Vector3.up));
                AttachFishingGearToFisherman(attached: true);

                // Part 1 (0.0 -> 1.85s): Follow closely behind Fisherman approaching & stopping dead in the doorway!
                Vector3 behindStart = fishermanPorchPos + doorOutwardDir * 2.25f + doorRightDir * 0.55f + Vector3.up * 1.68f;
                Vector3 behindEnd = fishermanDoorwayStopPos + doorOutwardDir * 1.85f + doorRightDir * 0.35f + Vector3.up * 1.60f;
                SetShot(behindStart, behindEnd,
                    doorCenterWorld + Vector3.up * 1.25f,
                    (motherCollapsePos + childCollapsePos) * 0.5f + Vector3.up * 0.45f,
                    44f, 40f, 2.2f, snap: true);
                break;
            }

            // ── BEAT 7: THE TRUTH (FIXED FRAMING! Wife & Fisherman face-to-face on golden water — NEVER empty buoys!) ──
            case 7:
            {
                DestroyMemoryStage();
                DeadweightAudioManager.Instance?.SetFlashbackRainActive(false);
                DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_ClearWaters, 1.4f);
                SetActHeader("THE TRUTH");
                SetMemoryTint(new Color(0.24f, 0.18f, 0.09f), 0.10f);
                TriggerFlash(new Color(1.0f, 0.94f, 0.82f), 0.55f);

                // Warm intimate over-the-shoulder two-shot framing BOTH Wife and Fisherman face-to-face with clearly lit face!
                Vector3 twoShotStart = ComputeOverTheShoulderTwoShotPos(playerHead, bossHead, seaDir, seaRight, boat);
                Vector3 twoShotEnd = KeepPointClearOfBoat(twoShotStart + seaDir * 0.55f + seaRight * 0.22f, boat, 0.55f, true);
                Vector3 faceMid = Vector3.Lerp(playerHead, bossHead, 0.74f) - Vector3.up * 0.04f;
                SetShot(twoShotStart, twoShotEnd, faceMid, bossHead - Vector3.up * 0.02f, 39f, 34f, 8.0f, snap: true);
                break;
            }

            // ── BEAT 8: THE BASEMENT KEEPSAKES (Warm golden cutaway to Basement Shed Door + acoustic/strings piano layer!) ──
            case 8:
            {
                DestroyMemoryStage();
                DeadweightAudioManager.Instance?.SetFlashbackRainActive(false);
                DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_BasementKeepsakes, 1.8f);
                SetActHeader("THE BASEMENT KEEPSAKES");
                SetMemoryTint(new Color(0.20f, 0.15f, 0.08f), 0.14f);
                TriggerFlash(new Color(1.0f, 0.94f, 0.80f), 0.48f);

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
                        doorPos + doorOut * 5.0f + doorRight * 2.0f + Vector3.up * 1.05f,
                        doorPos + doorOut * 3.3f + doorRight * 0.55f + Vector3.up * 0.55f,
                        doorPos,
                        doorPos,
                        46f, 40f, 8.0f, snap: true);
                }
                else
                {
                    Vector3 fallbackPos = ComputeOverTheShoulderTwoShotPos(playerHead, bossHead, seaDir, seaRight, boat);
                    SetShot(fallbackPos, fallbackPos + seaDir * 0.4f, bossHead, bossHead, 39f, 35f, 7.5f, snap: false);
                }
                break;
            }

            // ── BEAT 9: SAY GOODBYE (Warm golden-sunset medium close-up on Wife's clearly lit face + reflective solo piano carrying into the walk!) ──
            default:
            {
                DestroyMemoryStage();
                DeadweightAudioManager.Instance?.SetFlashbackRainActive(false);
                DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_ClearWaters, 1.8f);
                SetActHeader("SAY GOODBYE");
                SetMemoryTint(new Color(0.24f, 0.19f, 0.10f), 0.10f);
                TriggerFlash(new Color(1.0f, 0.97f, 0.88f), 0.45f);

                Vector3 closeStart = KeepPointClearOfBoat(bossHead - seaDir * 1.92f - seaRight * 0.72f + Vector3.up * 0.16f, boat, 0.95f, true);
                Vector3 closeEnd = KeepPointClearOfBoat(bossHead - seaDir * 1.48f - seaRight * 0.34f + Vector3.up * 0.10f, boat, 0.95f, true);
                SetShot(closeStart, closeEnd, bossHead - Vector3.up * 0.03f, bossHead + Vector3.up * 0.01f, 38f, 32f, 8.0f, snap: true);
                break;
            }
        }
    }

    private void ComputeGoldenSeaFramingPositions(Transform bossTr, BoatController boat, out Vector3 wifePos, out Vector3 seaDir, out Vector3 seaRight)
    {
        Vector3 anchorOrigin = playerTransform != null ? playerTransform.position : Vector3.zero;
        Vector3 flatFwd = Vector3.forward;

        if (boat != null && boat.IsPlayerAboard)
        {
            flatFwd = boat.VisualBowForward;
            flatFwd.y = 0f;
        }
        else if (bossTr != null)
        {
            flatFwd = bossTr.position - anchorOrigin;
            flatFwd.y = 0f;
        }
        if (flatFwd.sqrMagnitude < 0.05f)
        {
            flatFwd = playerTransform != null ? playerTransform.forward : Vector3.forward;
            flatFwd.y = 0f;
        }
        if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
        flatFwd.Normalize();

        // Keep Wife cleanly over open water facing the Fisherman (closer for clear facial visibility & intimate two-shot!)
        Vector3 candidate = anchorOrigin + flatFwd * 4.15f;
        if (boat != null && boat.IsPlayerAboard)
        {
            candidate = KeepPointClearOfBoat(candidate, boat, extraPad: 1.95f, liftIfInside: false);
        }
        if (candidate.z < BlackwaterWaterPhysics.ShorelineZ + 1.5f)
        {
            candidate.z = BlackwaterWaterPhysics.ShorelineZ + 2.2f;
        }
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(candidate);
        wifePos = new Vector3(candidate.x, waveY - 0.03f, candidate.z);

        Vector3 toWife = wifePos - anchorOrigin;
        toWife.y = 0f;
        seaDir = toWife.sqrMagnitude > 0.01f ? toWife.normalized : Vector3.forward;
        seaRight = Vector3.Cross(Vector3.up, seaDir).normalized;
    }

    private static Vector3 ComputeOverTheShoulderTwoShotPos(Vector3 playerHead, Vector3 wifeHead, Vector3 seaDir, Vector3 seaRight, BoatController boat)
    {
        // Closer, intimate over-the-shoulder two-shot framing BOTH Fisherman & Wife with her face clearly visible and sharp!
        Vector3 pos = playerHead - seaDir * 1.42f + seaRight * 1.08f + Vector3.up * 0.18f;
        pos = KeepPointClearOfBoat(pos, boat, extraPad: 0.45f, liftIfInside: true);
        float minY = BlackwaterWaterPhysics.SampleWaveHeight(pos) + 1.15f;
        if (pos.y < minY) pos.y = minY;
        return pos;
    }

    /// <summary>
    /// Dedicated warm golden-hour Key Light + soft Fill Light aimed directly at the Fisherman's Wife's face
    /// so sunset backlighting over the ocean NEVER leaves her face in dark shadow during Ending 1.
    /// </summary>
    private void UpdateWifeFacePortraitLights(Vector3 wifeFeetPos, Vector3 seaDir, Vector3 seaRight, bool enabled)
    {
        if (!enabled)
        {
            if (wifeFaceKeyLight != null) wifeFaceKeyLight.enabled = false;
            if (wifeFaceFillLight != null) wifeFaceFillLight.enabled = false;
            return;
        }

        if (wifeFaceKeyLight == null)
        {
            GameObject keyObj = new GameObject("Ending1_WifeFaceKeyLight");
            wifeFaceKeyLight = keyObj.AddComponent<Light>();
            wifeFaceKeyLight.type = LightType.Spot;
            wifeFaceKeyLight.spotAngle = 58f;
            wifeFaceKeyLight.innerSpotAngle = 32f;
            wifeFaceKeyLight.range = 7.0f;
            wifeFaceKeyLight.intensity = 3.2f;
            wifeFaceKeyLight.color = new Color(1.0f, 0.84f, 0.62f);
            wifeFaceKeyLight.shadows = LightShadows.None;
        }

        if (wifeFaceFillLight == null)
        {
            GameObject fillObj = new GameObject("Ending1_WifeFaceFillLight");
            wifeFaceFillLight = fillObj.AddComponent<Light>();
            fillObj.transform.rotation = Quaternion.identity;
            wifeFaceFillLight.type = LightType.Point;
            wifeFaceFillLight.range = 5.4f;
            wifeFaceFillLight.intensity = 1.15f;
            wifeFaceFillLight.color = new Color(1.0f, 0.90f, 0.78f);
            wifeFaceFillLight.shadows = LightShadows.None;
        }

        Vector3 facePos = wifeFeetPos + Vector3.up * 1.52f;
        Vector3 towardPlayer = -seaDir;
        if (towardPlayer.sqrMagnitude < 0.01f) towardPlayer = Vector3.back;
        towardPlayer.Normalize();

        Vector3 keyPos = facePos + towardPlayer * 1.38f + seaRight * 0.58f + Vector3.up * 0.34f;
        wifeFaceKeyLight.transform.position = keyPos;
        wifeFaceKeyLight.transform.rotation = Quaternion.LookRotation((facePos - keyPos).normalized, Vector3.up);
        wifeFaceKeyLight.enabled = true;

        Vector3 fillPos = facePos + towardPlayer * 1.48f - seaRight * 0.72f + Vector3.up * 0.06f;
        wifeFaceFillLight.transform.position = fillPos;
        wifeFaceFillLight.enabled = true;
    }

    private static BlackwaterAtmospherePresets.AtmosphereState CreateCalmGoldenMirrorAtmosphere()
    {
        BlackwaterAtmospherePresets.AtmosphereState s = BlackwaterAtmospherePresets.CreateHeroSunset();
        s.fogDensity = 0.0044f;
        s.hazeStrength = 0.56f;
        s.fogColor = new Color(0.76f, 0.50f, 0.30f, 1f);
        s.fogSunColor = new Color(1.00f, 0.84f, 0.52f, 1f);
        s.sunLightColor = new Color(1.00f, 0.82f, 0.58f, 1f);
        s.sunLightIntensity = 1.05f;
        s.waterDeep = new Color(0.18f, 0.11f, 0.08f, 1f);
        s.waterShallow = new Color(0.32f, 0.20f, 0.12f, 1f);
        s.waterSpecularMult = 1.45f;
        s.bloomIntensity = 0.14f;
        s.bloomTint = new Color(1.0f, 0.88f, 0.62f, 1f);
        s.postExposure = 0.90f;
        s.saturation = 1.10f;
        s.vignetteStrength = 0.26f;
        return s;
    }

    private void ApplyDesaturatedMemoryFilter()
    {
        // Desaturated, subtly grainy vignette memory filter contrasting warm cabin interior against dark night outside
        BlackwaterAtmospherePresets.AtmosphereState nightMem = BlackwaterAtmospherePresets.CreateMoonlitNight();
        nightMem.sunLightIntensity = 0.34f;
        nightMem.ambientSky = new Color(0.19f, 0.23f, 0.32f, 1f);
        nightMem.ambientEquator = new Color(0.22f, 0.25f, 0.34f, 1f);
        nightMem.ambientGround = new Color(0.12f, 0.14f, 0.18f, 1f);
        nightMem.fogDensity = 0.011f;
        nightMem.fogColor = new Color(0.08f, 0.10f, 0.15f, 1f);
        nightMem.hazeStrength = 0.35f;
        nightMem.bloomIntensity = 0.28f;
        nightMem.postExposure = 1.08f;
        nightMem.contrast = 1.12f;
        nightMem.saturation = 0.36f;       // Desaturated memory palette
        nightMem.vignetteStrength = 0.62f; // Soft cinematic memory vignette
        nightMem.shadowTint = new Color(0.86f, 0.90f, 0.98f, 1f);
        nightMem.highlightTint = new Color(1.04f, 0.96f, 0.84f, 1f);

        InsanityManager.Instance?.SetCinematicAtmosphereOverride(nightMem, 1f, filmGrain: 0.028f, waveCalm: 0f);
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
        shotDuration = Mathf.Max(1.2f, duration);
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

    // -------------------------------------------------------------------------
    // 3D CABIN MEMORY STAGE (STRICTLY 1 ROBBER, 1 CHILD, 1 MOTHER, 1 FISHERMAN)
    // -------------------------------------------------------------------------
    private void BuildOrEnsureMemoryStage()
    {
        if (memoryStageRoot != null) return;

        GameObject cabinObj = GameObject.Find("Cabin_House");
        Vector3 cabinCenter = cabinObj != null ? cabinObj.transform.position : new Vector3(-14f, 0f, -18f);

        // Locate real FurnishedCabin main front door & interior floor
        doorOutwardDir = Vector3.forward;
        doorCenterWorld = cabinCenter + new Vector3(0f, 0.05f, 5.2f);
        cabinFloorY = 0.02f;

        FurnishedCabinDoor frontDoor = null;
        if (cabinObj != null)
        {
            foreach (FurnishedCabinDoor d in cabinObj.GetComponentsInChildren<FurnishedCabinDoor>(true))
            {
                if (d == null) continue;
                if (d.IsMainFrontDoor)
                {
                    frontDoor = d;
                    break;
                }
            }
            if (frontDoor == null)
            {
                float bestZ = float.MinValue;
                foreach (FurnishedCabinDoor d in cabinObj.GetComponentsInChildren<FurnishedCabinDoor>(true))
                {
                    if (d != null && d.transform.position.z > bestZ)
                    {
                        bestZ = d.transform.position.z;
                        frontDoor = d;
                    }
                }
            }
        }

        if (CabinNavigationGrid.HasMainDoor)
        {
            doorCenterWorld = CabinNavigationGrid.MainDoorCenterWorld;
            doorOutwardDir = CabinNavigationGrid.MainDoorOutwardWorld;
            doorOutwardDir.y = 0f;
            if (doorOutwardDir.sqrMagnitude < 0.01f) doorOutwardDir = Vector3.forward;
            doorOutwardDir.Normalize();
            cabinFloorY = CabinNavigationGrid.CabinFloorY;
        }
        else if (frontDoor != null)
        {
            Vector3 p = frontDoor.GetDoorWorldCenter();
            doorCenterWorld = p;
            Vector3 fwd = p - cabinCenter;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 0.25f) doorOutwardDir = fwd.normalized;
            cabinFloorY = Mathf.Max(0.01f, p.y - 1.05f);
        }

        if (frontDoor != null)
        {
            flashbackFrontDoor = frontDoor;
            flashbackDoorWasOpen = frontDoor.IsOpen;
        }

        doorInwardDir = -doorOutwardDir;
        doorRightDir = Vector3.Cross(Vector3.up, doorOutwardDir).normalized;

        Vector3 floorAnchor = new Vector3(doorCenterWorld.x, cabinFloorY, doorCenterWorld.z);

        // Compute furniture-clear interior living/kitchen choreography anchors!
        robberEntryOutsidePos = floorAnchor + doorOutwardDir * 1.45f - doorRightDir * 0.25f;
        robberThreatInsidePos = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 1.15f - doorRightDir * 0.15f);
        robberLungePos        = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 1.85f - doorRightDir * 0.08f);
        robberKnockedBackPos  = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 0.92f - doorRightDir * 0.35f);
        robberFleeOutsidePos  = floorAnchor + doorOutwardDir * 7.80f - doorRightDir * 1.85f;

        motherStandPos        = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 2.55f + doorRightDir * 0.12f);
        motherFightPos        = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 2.15f + doorRightDir * 0.05f);
        motherCollapsePos     = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 2.75f + doorRightDir * 0.24f);
        childCowerPos         = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 3.12f - doorRightDir * 0.36f);
        childCollapsePos      = FindOpenCabinFloorSpot(floorAnchor + doorInwardDir * 2.96f - doorRightDir * 0.32f);

        fishermanPathStartPos   = floorAnchor + doorOutwardDir * 9.8f + doorRightDir * 0.45f;
        fishermanPorchPos       = floorAnchor + doorOutwardDir * 1.85f;
        fishermanDoorwayStopPos = floorAnchor + doorInwardDir * 0.42f;
        droppedRodPos           = fishermanDoorwayStopPos + doorRightDir * 0.58f + doorInwardDir * 0.18f;
        droppedTacklePos        = fishermanDoorwayStopPos - doorRightDir * 0.52f + doorInwardDir * 0.22f;

        memoryStageRoot = new GameObject("Deadweight_BackstoryMemoryStage");

        // Warm interior cabin lighting contrasting dramatically against the dark night outside!
        memoryInteriorWarmLight = CreateStagePointLight(memoryStageRoot.transform, "MemoryCabinInteriorWarm",
            motherStandPos + Vector3.up * 2.35f, new Color(1.00f, 0.74f, 0.42f), 2.65f, 11.5f);
        memoryInteriorFillLight = CreateStagePointLight(memoryStageRoot.transform, "MemoryCabinInteriorFill",
            robberThreatInsidePos + doorRightDir * 1.4f + Vector3.up * 2.10f, new Color(1.00f, 0.68f, 0.36f), 1.45f, 9.0f);
        memoryPorchSpillLight = CreateStagePointLight(memoryStageRoot.transform, "MemoryPorchWarmSpill",
            floorAnchor + doorOutwardDir * 0.65f + Vector3.up * 1.85f, new Color(1.00f, 0.72f, 0.38f), 1.90f, 8.5f);
        memoryNightMoonLight = CreateStagePointLight(memoryStageRoot.transform, "MemoryColdNightMoon",
            floorAnchor + doorOutwardDir * 7.5f + Vector3.up * 5.2f, new Color(0.56f, 0.72f, 0.96f), 2.45f, 24.0f);

        // 1. STRICTLY ONE armed robber (Actor_Robber) with handgun + muzzle flash
        memoryRobberActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_Robber", "Memory_SingleRobber",
            robberEntryOutsidePos,
            Quaternion.LookRotation(doorInwardDir, Vector3.up),
            fallbackHeight: 1.76f);
        BuildRobberHandgunAndFlash(memoryRobberActor);

        // 2. The Mother (Wife) with detachable household skillet for fighting back
        memoryWifeActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_TheWife", "Memory_Mother",
            motherStandPos,
            Quaternion.LookRotation(doorOutwardDir, Vector3.up),
            fallbackHeight: 1.72f);
        BuildMotherHouseholdSkillet(memoryWifeActor);

        // 3. STRICTLY ONE young child (Actor_Child — NEVER Actor_Boy, NEVER a second child!)
        memoryChildActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_Child", "Memory_SingleChild",
            childCowerPos,
            Quaternion.LookRotation(doorOutwardDir, Vector3.up),
            fallbackHeight: 1.18f);

        // 4. The Fisherman (husband) walking home late carrying fishing rod & tackle box
        memoryFishermanActor = SpawnMemoryActor(memoryStageRoot.transform, "Deadweight/Characters/Actor_Fisherman", "Memory_Fisherman",
            fishermanPathStartPos,
            Quaternion.LookRotation(doorInwardDir, Vector3.up),
            fallbackHeight: 1.74f);
        BuildFishermanCarryGear(memoryFishermanActor);
        if (memoryFishermanActor != null) memoryFishermanActor.SetActive(false);

        // 5. Dark red spreading blood pool beneath collapsed Mother & Child
        memoryBloodPoolObj = CreateFloorBloodPool(memoryStageRoot.transform,
            (motherCollapsePos + childCollapsePos) * 0.5f + Vector3.up * 0.015f);
        memoryBloodPoolObj.SetActive(false);
    }

    private Vector3 FindOpenCabinFloorSpot(Vector3 desired)
    {
        desired.y = cabinFloorY;
        if (!CabinNavigationGrid.HasValidGrid || !CabinNavigationGrid.IsBlockedByCabinFurniture(desired, 0.28f))
        {
            return desired;
        }
        // Small spiral search so actors never spawn inside a couch or kitchen table
        for (float r = 0.28f; r <= 1.25f; r += 0.28f)
        {
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 0.25f;
                Vector3 candidate = desired + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                candidate.y = cabinFloorY;
                if (!CabinNavigationGrid.IsBlockedByCabinFurniture(candidate, 0.26f))
                {
                    return candidate;
                }
            }
        }
        return desired;
    }

    private Vector3 ResolveSafeCabinCameraPos(Vector3 desiredCam, Vector3 lookTarget)
    {
        // Keep interior camera cleanly unobstructed by cabin walls/furniture
        Vector3 dir = desiredCam - lookTarget;
        float dist = dir.magnitude;
        if (dist < 0.35f) return desiredCam;

        RaycastHit[] hits = Physics.RaycastAll(lookTarget, dir.normalized, dist, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = dist;
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (memoryStageRoot != null && h.collider.transform.IsChildOf(memoryStageRoot.transform)) continue;
            if (CabinNavigationGrid.IsDoorLeafCollider(h.collider)) continue;
            if (h.distance < bestDist && h.distance > 0.65f)
            {
                bestDist = h.distance - 0.28f;
            }
        }
        Vector3 resolved = lookTarget + dir.normalized * Mathf.Max(0.85f, bestDist);
        resolved.y = Mathf.Clamp(resolved.y, cabinFloorY + 0.45f, cabinFloorY + 2.45f);
        return resolved;
    }

    private void SetDoorState(bool open)
    {
        if (flashbackFrontDoor == null) return;
        flashbackFrontDoor.SetOpen(open);
    }

    private static Light CreateStagePointLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        return l;
    }

    private static GameObject SpawnMemoryActor(Transform parent, string resourcePath, string objName, Vector3 worldPos, Quaternion worldRot, float fallbackHeight)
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
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.20f);
            }
            Animator anim = actor.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();
                anim.Update(0.05f);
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
            body.transform.localScale = new Vector3(0.42f, fallbackHeight * 0.42f, 0.36f);
        }
        return actor;
    }

    private void ActivateActorWithPose(GameObject actor, Vector3 pos, Quaternion rot)
    {
        if (actor == null) return;
        actor.SetActive(true);
        actor.transform.SetPositionAndRotation(pos, rot);
        Animator anim = actor.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.Update(0.016f);
        }
    }

    /// <summary>
    /// Parents a 1-meter-authored prop cleanly onto a Humanoid hand bone while canceling out any
    /// FBX Armature scale (e.g. Mixamo/Blender 100x cm-to-m bone hierarchy scale) so props ALWAYS
    /// render at their exact intended real-world metric dimensions.
    /// </summary>
    private static void AttachPropNormalized(
        Transform prop,
        Transform handBone,
        Transform actorFallback,
        Vector3 worldOffsetFromHand,
        Quaternion localRot,
        Vector3 fallbackLocalPos)
    {
        if (prop == null) return;
        if (handBone != null)
        {
            prop.SetParent(handBone, false);
            Vector3 ps = handBone.lossyScale;
            float invX = Mathf.Abs(ps.x) > 0.0001f ? 1f / ps.x : 1f;
            float invY = Mathf.Abs(ps.y) > 0.0001f ? 1f / ps.y : 1f;
            float invZ = Mathf.Abs(ps.z) > 0.0001f ? 1f / ps.z : 1f;
            prop.localScale = new Vector3(invX, invY, invZ);
            prop.localPosition = new Vector3(
                worldOffsetFromHand.x * invX,
                worldOffsetFromHand.y * invY,
                worldOffsetFromHand.z * invZ);
            prop.localRotation = localRot;
        }
        else if (actorFallback != null)
        {
            prop.SetParent(actorFallback, false);
            prop.localScale = Vector3.one;
            prop.localPosition = fallbackLocalPos;
            prop.localRotation = localRot;
        }
    }

    private void BuildRobberHandgunAndFlash(GameObject robber)
    {
        if (robber == null) return;
        Animator anim = robber.GetComponentInChildren<Animator>(true);
        Transform rHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;

        robberGunObj = new GameObject("IntruderHandgun");
        AttachPropNormalized(
            robberGunObj.transform,
            rHand,
            robber.transform,
            new Vector3(0.01f, 0.04f, 0.09f),
            Quaternion.identity,
            new Vector3(0.22f, 1.24f, 0.42f));

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material gunMat = new Material(lit);
        Color darkSteel = new Color(0.07f, 0.07f, 0.09f, 1f);
        if (gunMat.HasProperty("_BaseColor")) gunMat.SetColor("_BaseColor", darkSteel);
        if (gunMat.HasProperty("_Color")) gunMat.SetColor("_Color", darkSteel);

        GameObject slide = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(slide.GetComponent<Collider>());
        slide.transform.SetParent(robberGunObj.transform, false);
        slide.transform.localPosition = new Vector3(0f, 0.02f, 0.09f);
        slide.transform.localScale = new Vector3(0.036f, 0.048f, 0.26f);
        slide.GetComponent<Renderer>().sharedMaterial = gunMat;

        GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(grip.GetComponent<Collider>());
        grip.transform.SetParent(robberGunObj.transform, false);
        grip.transform.localPosition = new Vector3(0f, -0.045f, -0.01f);
        grip.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
        grip.transform.localScale = new Vector3(0.032f, 0.11f, 0.055f);
        grip.GetComponent<Renderer>().sharedMaterial = gunMat;

        // Sharp muzzle flash star + point light right at the barrel tip
        robberMuzzleFlashMesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(robberMuzzleFlashMesh.GetComponent<Collider>());
        robberMuzzleFlashMesh.name = "RobberMuzzleFlash";
        robberMuzzleFlashMesh.transform.SetParent(robberGunObj.transform, false);
        robberMuzzleFlashMesh.transform.localPosition = new Vector3(0f, 0.025f, 0.25f);
        robberMuzzleFlashMesh.transform.localScale = new Vector3(0.18f, 0.18f, 0.28f);
        Renderer fr = robberMuzzleFlashMesh.GetComponent<Renderer>();
        if (fr != null)
        {
            Shader unlit = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            fr.sharedMaterial = new Material(unlit) { color = new Color(1.0f, 0.86f, 0.36f, 1f) };
            fr.shadowCastingMode = ShadowCastingMode.Off;
        }
        robberMuzzleFlashMesh.SetActive(false);

        GameObject flashLightObj = new GameObject("MemoryGunshotFlashLight");
        flashLightObj.transform.SetParent(robberGunObj.transform, false);
        flashLightObj.transform.localPosition = new Vector3(0f, 0.03f, 0.28f);
        memoryMuzzleFlashLight = flashLightObj.AddComponent<Light>();
        memoryMuzzleFlashLight.type = LightType.Point;
        memoryMuzzleFlashLight.color = new Color(1.0f, 0.76f, 0.34f);
        memoryMuzzleFlashLight.intensity = 0f;
        memoryMuzzleFlashLight.range = 10f;
    }

    private void BuildMotherHouseholdSkillet(GameObject mother)
    {
        if (mother == null) return;
        Animator anim = mother.GetComponentInChildren<Animator>(true);
        Transform rHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;

        motherSkilletProp = new GameObject("MotherHouseholdSkillet");
        AttachPropNormalized(
            motherSkilletProp.transform,
            rHand,
            mother.transform,
            new Vector3(0f, 0.05f, 0.06f),
            Quaternion.identity,
            new Vector3(0.28f, 1.15f, 0.35f));

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material ironMat = new Material(lit);
        Color iron = new Color(0.10f, 0.10f, 0.11f, 1f);
        if (ironMat.HasProperty("_BaseColor")) ironMat.SetColor("_BaseColor", iron);
        if (ironMat.HasProperty("_Color")) ironMat.SetColor("_Color", iron);

        GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(handle.GetComponent<Collider>());
        handle.transform.SetParent(motherSkilletProp.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0f, 0.12f);
        handle.transform.localScale = new Vector3(0.032f, 0.025f, 0.26f);
        handle.GetComponent<Renderer>().sharedMaterial = ironMat;

        GameObject pan = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(pan.GetComponent<Collider>());
        pan.transform.SetParent(motherSkilletProp.transform, false);
        pan.transform.localPosition = new Vector3(0f, 0f, 0.36f);
        pan.transform.localScale = new Vector3(0.28f, 0.032f, 0.28f);
        pan.GetComponent<Renderer>().sharedMaterial = ironMat;

        motherSkilletProp.SetActive(false);
    }

    private void BuildFishermanCarryGear(GameObject fisherman)
    {
        if (fisherman == null) return;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        // Fishing rod (realistic 1.4m rod with thin shaft + grip)
        fishermanRodProp = new GameObject("MemoryFishermanRod");
        Material woodMat = new Material(lit);
        Color wood = new Color(0.32f, 0.21f, 0.12f, 1f);
        if (woodMat.HasProperty("_BaseColor")) woodMat.SetColor("_BaseColor", wood);
        if (woodMat.HasProperty("_Color")) woodMat.SetColor("_Color", wood);

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(shaft.GetComponent<Collider>());
        shaft.transform.SetParent(fishermanRodProp.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0.58f, 0f);
        shaft.transform.localScale = new Vector3(0.022f, 0.72f, 0.022f);
        shaft.GetComponent<Renderer>().sharedMaterial = woodMat;

        // Tackle box (realistic compact hand-carried fishing tackle box)
        fishermanTackleProp = new GameObject("MemoryFishermanTackleBox");
        Material boxMat = new Material(lit);
        Color rustBox = new Color(0.38f, 0.16f, 0.14f, 1f);
        if (boxMat.HasProperty("_BaseColor")) boxMat.SetColor("_BaseColor", rustBox);
        if (boxMat.HasProperty("_Color")) boxMat.SetColor("_Color", rustBox);

        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(fishermanTackleProp.transform, false);
        box.transform.localPosition = new Vector3(0f, -0.14f, 0f);
        box.transform.localScale = new Vector3(0.18f, 0.16f, 0.30f);
        box.GetComponent<Renderer>().sharedMaterial = boxMat;

        AttachFishingGearToFisherman(attached: true);
    }

    private void AttachFishingGearToFisherman(bool attached)
    {
        if (memoryFishermanActor == null) return;
        Animator anim = memoryFishermanActor.GetComponentInChildren<Animator>(true);
        Transform rHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        Transform lHand = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftHand) : null;

        if (fishermanRodProp != null)
        {
            if (attached)
            {
                AttachPropNormalized(
                    fishermanRodProp.transform,
                    rHand,
                    memoryFishermanActor.transform,
                    new Vector3(0.02f, 0.02f, 0.03f),
                    Quaternion.Euler(48f, 0f, -12f),
                    new Vector3(0.32f, 1.05f, 0.12f));
            }
            else
            {
                fishermanRodProp.transform.SetParent(memoryStageRoot.transform, false);
                fishermanRodProp.transform.localScale = Vector3.one;
                fishermanRodProp.transform.position = new Vector3(droppedRodPos.x, cabinFloorY + 0.03f, droppedRodPos.z);
                fishermanRodProp.transform.rotation = Quaternion.Euler(90f, 34f, 0f);
            }
        }
        if (fishermanTackleProp != null)
        {
            if (attached)
            {
                AttachPropNormalized(
                    fishermanTackleProp.transform,
                    lHand,
                    memoryFishermanActor.transform,
                    new Vector3(0f, -0.04f, 0f),
                    Quaternion.identity,
                    new Vector3(-0.34f, 0.72f, 0.08f));
            }
            else
            {
                fishermanTackleProp.transform.SetParent(memoryStageRoot.transform, false);
                fishermanTackleProp.transform.localScale = Vector3.one;
                fishermanTackleProp.transform.position = new Vector3(droppedTacklePos.x, cabinFloorY + 0.08f, droppedTacklePos.z);
                fishermanTackleProp.transform.rotation = Quaternion.Euler(0f, -24f, 12f);
            }
        }
    }

    private static GameObject CreateFloorBloodPool(Transform parent, Vector3 pos)
    {
        GameObject root = new GameObject("MemoryBloodPool");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material bloodMat = new Material(lit);
        Color darkCrimson = new Color(0.24f, 0.012f, 0.016f, 1f);
        if (bloodMat.HasProperty("_BaseColor")) bloodMat.SetColor("_BaseColor", darkCrimson);
        if (bloodMat.HasProperty("_Color")) bloodMat.SetColor("_Color", darkCrimson);
        if (bloodMat.HasProperty("_Smoothness")) bloodMat.SetFloat("_Smoothness", 0.82f);
        if (bloodMat.HasProperty("_Glossiness")) bloodMat.SetFloat("_Glossiness", 0.82f);

        GameObject mainPuddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(mainPuddle.GetComponent<Collider>());
        mainPuddle.transform.SetParent(root.transform, false);
        mainPuddle.transform.localPosition = Vector3.zero;
        mainPuddle.transform.localScale = new Vector3(1.0f, 0.5f, 0.85f);
        Renderer r1 = mainPuddle.GetComponent<Renderer>();
        r1.sharedMaterial = bloodMat;
        r1.shadowCastingMode = ShadowCastingMode.Off;

        GameObject lobe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(lobe.GetComponent<Collider>());
        lobe.transform.SetParent(root.transform, false);
        lobe.transform.localPosition = new Vector3(-0.32f, 0f, 0.22f);
        lobe.transform.localScale = new Vector3(0.68f, 0.5f, 0.62f);
        Renderer r2 = lobe.GetComponent<Renderer>();
        r2.sharedMaterial = bloodMat;
        r2.shadowCastingMode = ShadowCastingMode.Off;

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

    // -------------------------------------------------------------------------
    // SHOT-BY-SHOT FLASHBACK POSITION & EVENT CHOREOGRAPHY
    // -------------------------------------------------------------------------
    private void UpdateMemoryStageAnimation(float dt)
    {
        if (memoryStageRoot == null) return;
        float t = shotElapsed;

        // ── BEAT 2 (SHOT 1 — "MEMORY — THAT NIGHT"): 1 Robber bursts in through doorway aiming gun at Mother & 1 Child ──
        if (lineIndex == 2)
        {
            if (!beat2DoorForcedOpen && t >= 0.22f)
            {
                beat2DoorForcedOpen = true;
                DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FlashbackDoorBreach, 0.96f, 0.03f, 0.04f);
                SetDoorState(open: true);
                cameraShakeAmp = Mathf.Max(cameraShakeAmp, 0.045f);
            }
            if (memoryRobberActor != null)
            {
                float enterU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 2.6f));
                Vector3 p = Vector3.Lerp(robberEntryOutsidePos, robberThreatInsidePos, enterU);
                if (enterU < 0.99f) p.y += Mathf.Abs(Mathf.Sin(t * 6.0f)) * 0.045f;
                memoryRobberActor.transform.position = p;
                memoryRobberActor.transform.rotation = Quaternion.LookRotation(FlatDir(p, motherStandPos), Vector3.up);
            }
            if (memoryWifeActor != null)
            {
                // Steps slightly forward in front of the cowering child to shield them
                float stepU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.5f) / 1.4f));
                Vector3 p = Vector3.Lerp(motherStandPos + doorInwardDir * 0.28f, motherStandPos, stepU);
                memoryWifeActor.transform.position = p;
                memoryWifeActor.transform.rotation = Quaternion.LookRotation(FlatDir(p, robberThreatInsidePos), Vector3.up);
            }
            if (memoryChildActor != null)
            {
                // Single child cowers behind mother with subtle trembling
                Vector3 tremble = doorRightDir * (Mathf.Sin(t * 22f) * 0.015f);
                memoryChildActor.transform.position = childCowerPos + Vector3.down * 0.24f + tremble;
                memoryChildActor.transform.rotation = Quaternion.LookRotation(FlatDir(childCowerPos, robberThreatInsidePos), Vector3.up);
            }
        }
        // ── BEAT 3 (SHOT 2 — "MEMORY — THE BREAK-IN"): Robber lunges -> Mother swings household skillet & knocks him back! ──
        else if (lineIndex == 3)
        {
            if (memoryRobberActor != null)
            {
                Vector3 rPos;
                Quaternion rRot = Quaternion.LookRotation(FlatDir(robberThreatInsidePos, motherStandPos), Vector3.up);
                if (t < 1.35f)
                {
                    float lu = Mathf.SmoothStep(0f, 1f, t / 1.35f);
                    rPos = Vector3.Lerp(robberThreatInsidePos, robberLungePos, lu);
                }
                else
                {
                    // Knocked backward & off balance by Mother's brave strike!
                    float ku = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.35f) / 0.85f));
                    rPos = Vector3.Lerp(robberLungePos, robberKnockedBackPos, ku);
                    float staggerTilt = Mathf.Sin(Mathf.Clamp01((t - 1.35f) / 1.4f) * Mathf.PI) * -18f;
                    rRot = rRot * Quaternion.Euler(staggerTilt, 16f * ku, -10f * ku);
                }
                memoryRobberActor.transform.position = rPos;
                memoryRobberActor.transform.rotation = rRot;
            }
            if (memoryWifeActor != null)
            {
                float strikeU = t < 1.45f
                    ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.55f) / 0.90f))
                    : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.75f) / 1.15f)) * 0.45f;
                Vector3 mPos = Vector3.Lerp(motherStandPos, motherFightPos, strikeU);
                memoryWifeActor.transform.position = mPos;
                memoryWifeActor.transform.rotation = Quaternion.LookRotation(FlatDir(mPos, robberLungePos), Vector3.up);
                if (t >= 1.32f && t <= 1.42f) cameraShakeAmp = Mathf.Max(cameraShakeAmp, 0.06f);
            }
            if (memoryChildActor != null)
            {
                Vector3 tremble = doorRightDir * (Mathf.Sin(t * 26f) * 0.018f);
                memoryChildActor.transform.position = childCowerPos + doorInwardDir * 0.16f + Vector3.down * 0.26f + tremble;
                memoryChildActor.transform.rotation = Quaternion.LookRotation(FlatDir(childCowerPos, robberLungePos), Vector3.up);
            }
        }
        // ── BEAT 4 (SHOT 3 — MERCILESS SHOOTING, COLLAPSE INTO BLOOD POOL & PANICKED ESCAPE) ──
        else if (lineIndex == 4)
        {
            // Shot 1 at 1.10s (Mother hit), Shot 2 at 1.58s (Child hit) — sharp muzzle flashes + slow-mo impact beat!
            if (!beat4Shot1Fired && t >= 1.10f)
            {
                beat4Shot1Fired = true;
                PlaySingleGunshotCue(0.90f);
                TriggerFlash(new Color(1.0f, 0.90f, 0.72f), 0.78f);
                cameraShakeAmp = 0.11f;
                if (shotSlowMoCoroutine != null) StopCoroutine(shotSlowMoCoroutine);
                shotSlowMoCoroutine = StartCoroutine(BriefGunshotSlowMoRoutine());
            }
            if (!beat4Shot2Fired && t >= 1.58f)
            {
                beat4Shot2Fired = true;
                PlaySingleGunshotCue(0.96f);
                DeadweightAudioManager.Instance?.TriggerMusicDuck(0.18f, 1.35f);
                TriggerFlash(new Color(1.0f, 0.84f, 0.70f), 0.86f);
                cameraShakeAmp = 0.12f;
            }

            bool flashActive = (t >= 1.10f && t <= 1.24f) || (t >= 1.58f && t <= 1.72f);
            if (robberMuzzleFlashMesh != null) robberMuzzleFlashMesh.SetActive(flashActive);
            if (memoryMuzzleFlashLight != null) memoryMuzzleFlashLight.intensity = flashActive ? 12.0f : 0f;

            // Robber: recovers -> fires twice -> looks down in panic -> sprints out the front door into dark night!
            if (memoryRobberActor != null)
            {
                if (t < 1.05f)
                {
                    float recU = Mathf.SmoothStep(0f, 1f, t / 1.05f);
                    Vector3 p = Vector3.Lerp(robberKnockedBackPos, robberThreatInsidePos, recU);
                    memoryRobberActor.transform.position = p;
                    memoryRobberActor.transform.rotation = Quaternion.LookRotation(FlatDir(p, motherStandPos), Vector3.up);
                }
                else if (t < 3.75f)
                {
                    memoryRobberActor.transform.position = robberThreatInsidePos;
                    Vector3 targetBody = t > 2.65f ? (motherCollapsePos + childCollapsePos) * 0.5f : motherStandPos;
                    memoryRobberActor.transform.rotation = Quaternion.LookRotation(FlatDir(robberThreatInsidePos, targetBody), Vector3.up);
                }
                else
                {
                    // Panics and sprints out the front door into the dark night!
                    float fleeU = Mathf.Clamp01((t - 3.75f) / 2.25f);
                    Vector3 p = Vector3.Lerp(robberThreatInsidePos, robberFleeOutsidePos, fleeU * fleeU * 0.45f + fleeU * 0.55f);
                    p.y = cabinFloorY + Mathf.Abs(Mathf.Sin((t - 3.75f) * 11.5f)) * 0.07f;
                    memoryRobberActor.transform.position = p;
                    memoryRobberActor.transform.rotation = Quaternion.LookRotation(FlatDir(robberThreatInsidePos, robberFleeOutsidePos), Vector3.up);

                    if (!beat4DoorAjarApplied && fleeU > 0.55f)
                    {
                        beat4DoorAjarApplied = true;
                        // Keep front door open/ajar with warm cabin light spilling onto the dark porch
                        SetDoorState(open: true);
                    }
                }
            }

            // Mother collapses smoothly onto the cabin floor after Shot 1 (1.15s -> 2.35s)
            if (memoryWifeActor != null)
            {
                float fallU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.15f) / 1.20f));
                Vector3 p = Vector3.Lerp(motherStandPos, motherCollapsePos + Vector3.up * 0.14f, fallU);
                memoryWifeActor.transform.position = p;
                Quaternion standRot = Quaternion.LookRotation(FlatDir(motherStandPos, robberThreatInsidePos), Vector3.up);
                Quaternion fallenRot = Quaternion.LookRotation(doorRightDir, Vector3.up) * Quaternion.Euler(86f, 0f, 14f);
                memoryWifeActor.transform.rotation = Quaternion.Slerp(standRot, fallenRot, fallU);
            }

            // Single Child collapses beside Mother after Shot 2 (1.62s -> 2.75s)
            if (memoryChildActor != null)
            {
                float fallU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.62f) / 1.12f));
                Vector3 p = Vector3.Lerp(childCowerPos + Vector3.down * 0.24f, childCollapsePos + Vector3.up * 0.10f, fallU);
                memoryChildActor.transform.position = p;
                Quaternion cowerRot = Quaternion.LookRotation(FlatDir(childCowerPos, robberThreatInsidePos), Vector3.up);
                Quaternion fallenRot = Quaternion.LookRotation(-doorRightDir, Vector3.up) * Quaternion.Euler(84f, 0f, -18f);
                memoryChildActor.transform.rotation = Quaternion.Slerp(cowerRot, fallenRot, fallU);
            }

            // Dark red blood pool expands slowly beneath both collapsed bodies
            if (memoryBloodPoolObj != null && t >= 1.85f)
            {
                float poolU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 1.85f) / 2.60f));
                memoryBloodPoolObj.transform.localScale = new Vector3(
                    Mathf.Lerp(0.05f, 1.85f, poolU),
                    0.012f,
                    Mathf.Lerp(0.05f, 1.55f, poolU));
            }
        }
        // ── BEAT 5 (SHOT 4A — "MEMORY — WALKING HOME"): Exhausted Fisherman walks late with gear toward ajar door ──
        else if (lineIndex == 5)
        {
            if (robberMuzzleFlashMesh != null) robberMuzzleFlashMesh.SetActive(false);
            if (memoryMuzzleFlashLight != null) memoryMuzzleFlashLight.intensity = 0f;

            // Keep Mother & Child collapsed on floor inside
            PlaceCollapsedMotherAndChild();

            if (memoryFishermanActor != null && memoryFishermanActor.activeSelf)
            {
                float walkU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 6.2f));
                Vector3 p = Vector3.Lerp(fishermanPathStartPos, fishermanPorchPos, walkU);
                p.y = cabinFloorY + Mathf.Abs(Mathf.Sin(t * 4.4f)) * 0.045f;
                memoryFishermanActor.transform.position = p;
                memoryFishermanActor.transform.rotation = Quaternion.LookRotation(FlatDir(p, doorCenterWorld), Vector3.up);
            }
        }
        // ── BEAT 6 (SHOT 4B — "MEMORY — TOO LATE"): Enters doorway, drops gear, falls to knees, camera pans to bodies! ──
        else if (lineIndex == 6)
        {
            if (robberMuzzleFlashMesh != null) robberMuzzleFlashMesh.SetActive(false);
            if (memoryMuzzleFlashLight != null) memoryMuzzleFlashLight.intensity = 0f;

            PlaceCollapsedMotherAndChild();

            if (memoryFishermanActor != null && memoryFishermanActor.activeSelf)
            {
                if (t < 1.75f)
                {
                    // Approaches doorway, pushes door open, and stops dead!
                    float approachU = Mathf.SmoothStep(0f, 1f, t / 1.75f);
                    Vector3 p = Vector3.Lerp(fishermanPorchPos, fishermanDoorwayStopPos, approachU);
                    if (approachU < 0.92f) p.y = cabinFloorY + Mathf.Abs(Mathf.Sin(t * 5.2f)) * 0.04f;
                    else p.y = cabinFloorY;
                    memoryFishermanActor.transform.position = p;
                    memoryFishermanActor.transform.rotation = Quaternion.LookRotation(FlatDir(p, motherCollapsePos), Vector3.up);
                }
                else
                {
                    // Cut to dramatic reverse/interior angle: drops fishing gear & falls to his knees in devastation!
                    if (!beat6ReversedToInterior)
                    {
                        beat6ReversedToInterior = true;
                        Vector3 bodiesMid = (motherCollapsePos + childCollapsePos) * 0.5f;
                        Vector3 interiorCamStart = ResolveSafeCabinCameraPos(
                            bodiesMid + doorInwardDir * 1.15f + doorRightDir * 1.35f + Vector3.up * 1.25f,
                            fishermanDoorwayStopPos + Vector3.up * 1.28f);
                        Vector3 interiorCamEnd = ResolveSafeCabinCameraPos(
                            bodiesMid + doorRightDir * 2.15f + doorOutwardDir * 0.45f + Vector3.up * 1.62f,
                            bodiesMid + Vector3.up * 0.18f);

                        shotElapsed = 1.75f; // Preserve timeline continuity
                        shotStartPos = interiorCamStart;
                        shotEndPos = interiorCamEnd;
                        shotStartLook = fishermanDoorwayStopPos + Vector3.up * 1.28f;
                        shotEndLook = bodiesMid + Vector3.up * 0.16f;
                        shotStartFov = 42f;
                        shotEndFov = 46f;
                        shotDuration = 6.2f;
                        instantSnapNextShot = true;
                    }

                    if (!beat6GearDropped && t >= 2.15f)
                    {
                        beat6GearDropped = true;
                        AttachFishingGearToFisherman(attached: false);
                    }

                    // Smoothly sink Fisherman onto his knees in grief (2.35s -> 3.65s)
                    float kneelU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 2.35f) / 1.30f));
                    Vector3 p = fishermanDoorwayStopPos;
                    p.y = cabinFloorY - kneelU * 0.48f;
                    memoryFishermanActor.transform.position = p;
                    memoryFishermanActor.transform.rotation = Quaternion.LookRotation(FlatDir(fishermanDoorwayStopPos, motherCollapsePos), Vector3.up);
                }
            }
        }
        else
        {
            if (robberMuzzleFlashMesh != null) robberMuzzleFlashMesh.SetActive(false);
            if (memoryMuzzleFlashLight != null) memoryMuzzleFlashLight.intensity = 0f;
        }
    }

    private void PlaceCollapsedMotherAndChild()
    {
        if (memoryWifeActor != null)
        {
            memoryWifeActor.transform.position = motherCollapsePos + Vector3.up * 0.14f;
            memoryWifeActor.transform.rotation = Quaternion.LookRotation(doorRightDir, Vector3.up) * Quaternion.Euler(86f, 0f, 14f);
        }
        if (memoryChildActor != null)
        {
            memoryChildActor.transform.position = childCollapsePos + Vector3.up * 0.10f;
            memoryChildActor.transform.rotation = Quaternion.LookRotation(-doorRightDir, Vector3.up) * Quaternion.Euler(84f, 0f, -18f);
        }
    }

    private IEnumerator BriefGunshotSlowMoRoutine()
    {
        Time.timeScale = 0.28f;
        yield return new WaitForSecondsRealtime(0.42f);
        float t = 0f;
        while (t < 0.28f)
        {
            t += Time.unscaledDeltaTime;
            Time.timeScale = Mathf.Lerp(0.28f, 1f, Mathf.Clamp01(t / 0.28f));
            yield return null;
        }
        Time.timeScale = 1f;
        shotSlowMoCoroutine = null;
    }

    // -------------------------------------------------------------------------
    // FULL-BODY HIERARCHICAL POSE SOLVER (100% ZERO T-POSES ON EVERY FRAME!)
    // -------------------------------------------------------------------------
    private void ApplyProceduralFlashbackPoses()
    {
        float t = shotElapsed;

        if (lineIndex == 2)
        {
            // Shot 1: Robber storms in aiming handgun; Mother shields with raised hands; Child cowers behind her
            float walkPhase = t < 2.6f ? t * 6.0f : 0f;
            ApplyRobberAimPose(memoryRobberActor, walkPhase, recoil: 0f, panicGlance: 0f);
            ApplyMotherProtectiveHandsUpPose(memoryWifeActor, t);
            ApplyChildCowerPose(memoryChildActor, t);
        }
        else if (lineIndex == 3)
        {
            // Shot 2: Robber lunges -> knocked back off balance; Mother swings household skillet; Child cowers
            if (t < 1.35f)
            {
                ApplyRobberAimPose(memoryRobberActor, t * 7.5f, recoil: 0f, panicGlance: 0f);
            }
            else
            {
                ApplyRobberKnockedOffBalancePose(memoryRobberActor, Mathf.Clamp01((t - 1.35f) / 1.2f));
            }
            ApplyMotherFightSwingPose(memoryWifeActor, t);
            ApplyChildCowerPose(memoryChildActor, t);
        }
        else if (lineIndex == 4)
        {
            // Shot 3: Robber fires twice -> panic glance -> sprints out door; Mother & Child collapse together
            if (t < 3.75f)
            {
                float rec = 0f;
                if (t >= 1.10f && t <= 1.45f) rec = Mathf.Sin((t - 1.10f) / 0.35f * Mathf.PI) * 1.0f;
                else if (t >= 1.58f && t <= 1.93f) rec = Mathf.Sin((t - 1.58f) / 0.35f * Mathf.PI) * 1.0f;
                float panic = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 2.65f) / 0.85f));
                ApplyRobberAimPose(memoryRobberActor, t < 1.05f ? t * 5.0f : 0f, recoil: rec, panicGlance: panic);
            }
            else
            {
                ApplyRobberSprintEscapePose(memoryRobberActor, (t - 3.75f) * 11.5f);
            }

            float wifeFall = Mathf.Clamp01((t - 1.15f) / 1.20f);
            if (wifeFall < 0.01f) ApplyMotherProtectiveHandsUpPose(memoryWifeActor, t);
            else ApplyCollapsedBodyPose(memoryWifeActor, wifeFall, isChild: false);

            float childFall = Mathf.Clamp01((t - 1.62f) / 1.12f);
            if (childFall < 0.01f) ApplyChildCowerPose(memoryChildActor, t);
            else ApplyCollapsedBodyPose(memoryChildActor, childFall, isChild: true);
        }
        else if (lineIndex == 5)
        {
            // Shot 4A: Exhausted Fisherman walking home carrying fishing gear; Mother & Child remain collapsed inside
            ApplyFishermanCarryWalkPose(memoryFishermanActor, t * 4.4f);
            ApplyCollapsedBodyPose(memoryWifeActor, 1f, isChild: false);
            ApplyCollapsedBodyPose(memoryChildActor, 1f, isChild: true);
        }
        else if (lineIndex == 6)
        {
            // Shot 4B: Fisherman approaches doorway -> stops dead -> drops gear -> falls to knees in devastation!
            if (t < 1.75f)
            {
                float pace = t < 1.50f ? t * 5.2f : 0f;
                ApplyFishermanCarryWalkPose(memoryFishermanActor, pace);
            }
            else
            {
                float kneelU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 2.35f) / 1.30f));
                ApplyFishermanDevastatedKneelPose(memoryFishermanActor, kneelU, t);
            }
            ApplyCollapsedBodyPose(memoryWifeActor, 1f, isChild: false);
            ApplyCollapsedBodyPose(memoryChildActor, 1f, isChild: true);
        }
    }

    private static void AlignBoneWorld(Transform bone, Transform childBone, Vector3 desiredWorldDir, float weight = 1f)
    {
        if (bone == null || childBone == null) return;
        Vector3 cur = childBone.position - bone.position;
        if (cur.sqrMagnitude < 0.00005f || desiredWorldDir.sqrMagnitude < 0.00005f) return;
        Quaternion delta = Quaternion.FromToRotation(cur.normalized, desiredWorldDir.normalized);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(weight)) * bone.rotation;
    }

    private static bool TryGetHumanoidRig(GameObject actor, out Animator anim)
    {
        anim = actor != null ? actor.GetComponentInChildren<Animator>(true) : null;
        return anim != null && anim.isHuman;
    }

    private static void ApplyRobberAimPose(GameObject actor, float walkPhase, float recoil, float panicGlance)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform t = actor.transform;
        Vector3 fwd = t.forward, right = t.right, up = t.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.UpperChest);
        Transform neck = anim.GetBoneTransform(HumanBodyBones.Neck);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        // Aggressive forward lean into pistol aim (or hunched down during panic glance)
        Vector3 torsoUp = (up + fwd * Mathf.Lerp(0.16f, 0.34f, panicGlance)).normalized;
        AlignBoneWorld(spine, chest ?? head, torsoUp, 0.85f);
        AlignBoneWorld(chest, neck ?? head, torsoUp, 0.75f);

        // Two-handed handgun stance (right aims straight forward, left supports grip)
        float aimDown = Mathf.Lerp(0.06f, -0.52f, panicGlance);
        float lift = aimDown + recoil * 0.32f;
        AlignBoneWorld(rArm, rFore, (fwd * 0.92f + up * (lift - 0.05f) - right * 0.14f).normalized);
        AlignBoneWorld(rFore, rHand, (fwd * 0.96f + up * (lift + 0.08f) - right * 0.06f).normalized);
        AlignBoneWorld(lArm, lFore, (fwd * 0.82f + up * (lift - 0.24f) + right * 0.36f).normalized);
        AlignBoneWorld(lFore, lHand, (fwd * 0.88f + up * (lift + 0.04f) + right * 0.44f).normalized);

        // Natural stride or planted shooting stance
        float stride = walkPhase > 0.001f ? Mathf.Sin(walkPhase) * 0.38f : 0.18f;
        AlignBoneWorld(lLeg, lKnee, (-up + fwd * stride - right * 0.06f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up - fwd * Mathf.Max(0f, -stride * 0.55f)).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up - fwd * stride + right * 0.06f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up - fwd * Mathf.Max(0f, stride * 0.55f)).normalized);
    }

    private static void ApplyRobberKnockedOffBalancePose(GameObject actor, float staggerU)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform t = actor.transform;
        Vector3 fwd = t.forward, right = t.right, up = t.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        float recoilArc = Mathf.Sin(staggerU * Mathf.PI);
        AlignBoneWorld(spine, chest ?? head, (up - fwd * (0.28f * recoilArc) - right * (0.14f * recoilArc)).normalized, 0.9f);

        // Arms flailing upward/defensively off balance (NEVER horizontal T-pose!)
        AlignBoneWorld(rArm, rFore, (up * 0.48f + fwd * 0.42f + right * 0.52f).normalized);
        AlignBoneWorld(rFore, rHand, (up * 0.72f + fwd * 0.48f - right * 0.12f).normalized);
        AlignBoneWorld(lArm, lFore, (up * 0.25f + fwd * 0.62f - right * 0.48f).normalized);
        AlignBoneWorld(lFore, lHand, (up * 0.55f + fwd * 0.72f + right * 0.18f).normalized);

        // Front leg stumbling backward
        AlignBoneWorld(lLeg, lKnee, (-up + fwd * 0.34f - right * 0.10f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up - fwd * 0.28f).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up - fwd * 0.24f + right * 0.12f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up - fwd * 0.18f).normalized);
    }

    private static void ApplyRobberSprintEscapePose(GameObject actor, float runPhase)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform t = actor.transform;
        Vector3 fwd = t.forward, right = t.right, up = t.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        float s = Mathf.Sin(runPhase);
        AlignBoneWorld(spine, chest ?? head, (up + fwd * 0.34f).normalized, 0.9f);

        // Dynamic sprinting arm pump (bent elbows swinging forward/back)
        AlignBoneWorld(lArm, lFore, (-up * 0.72f - fwd * (s * 0.58f) - right * 0.12f).normalized);
        AlignBoneWorld(lFore, lHand, (fwd * 0.85f + up * (0.28f - s * 0.30f)).normalized);
        AlignBoneWorld(rArm, rFore, (-up * 0.72f + fwd * (s * 0.58f) + right * 0.12f).normalized);
        AlignBoneWorld(rFore, rHand, (fwd * 0.85f + up * (0.28f + s * 0.30f)).normalized);

        // High-energy sprint stride
        AlignBoneWorld(lLeg, lKnee, (-up * 0.76f + fwd * (s * 0.65f)).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up * 0.72f - fwd * (0.35f + Mathf.Max(0f, -s) * 0.45f)).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up * 0.76f - fwd * (s * 0.65f)).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up * 0.72f - fwd * (0.35f + Mathf.Max(0f, s) * 0.45f)).normalized);
    }

    private static void ApplyMotherProtectiveHandsUpPose(GameObject actor, float t)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        float breath = Mathf.Sin(t * 4.5f) * 0.04f;
        AlignBoneWorld(spine, chest ?? head, (up + fwd * 0.08f).normalized, 0.8f);

        // Hands raised defensively in front of chest ("Don't hurt my child!" — bent elbows, palms forward, NEVER T-pose)
        AlignBoneWorld(lArm, lFore, (-up * 0.48f + fwd * 0.74f - right * 0.34f).normalized);
        AlignBoneWorld(lFore, lHand, (up * (0.64f + breath) + fwd * 0.68f + right * 0.14f).normalized);
        AlignBoneWorld(rArm, rFore, (-up * 0.48f + fwd * 0.74f + right * 0.34f).normalized);
        AlignBoneWorld(rFore, rHand, (up * (0.64f + breath) + fwd * 0.68f - right * 0.14f).normalized);

        // Braced protective wide stance
        AlignBoneWorld(lLeg, lKnee, (-up * 0.94f + fwd * 0.16f - right * 0.12f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up * 0.96f - fwd * 0.12f).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up * 0.94f - fwd * 0.16f + right * 0.12f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up * 0.96f - fwd * 0.08f).normalized);
    }

    private static void ApplyMotherFightSwingPose(GameObject actor, float t)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        // 0.0 - 0.85s: wind up skillet high right; 0.85 - 1.55s: fierce cross-body swing striking robber; 1.55s+: defensive follow-through
        float swingU = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.80f) / 0.65f));
        Vector3 rUpperWind = (up * 0.55f + right * 0.68f - fwd * 0.25f).normalized;
        Vector3 rUpperHit  = (fwd * 0.84f - right * 0.42f + up * 0.14f).normalized;
        Vector3 rForeWind  = (up * 0.86f + right * 0.20f + fwd * 0.18f).normalized;
        Vector3 rForeHit   = (fwd * 0.86f - right * 0.52f - up * 0.08f).normalized;

        AlignBoneWorld(spine, chest ?? head, (up + fwd * Mathf.Lerp(-0.08f, 0.24f, swingU)).normalized, 0.9f);
        AlignBoneWorld(rArm, rFore, Vector3.Slerp(rUpperWind, rUpperHit, swingU));
        AlignBoneWorld(rFore, rHand, Vector3.Slerp(rForeWind, rForeHit, swingU));

        // Left arm lunges forward shoving robber's weapon arm away
        AlignBoneWorld(lArm, lFore, (fwd * 0.85f + up * 0.12f - right * 0.22f).normalized);
        AlignBoneWorld(lFore, lHand, (fwd * 0.94f + up * 0.22f + right * 0.10f).normalized);

        AlignBoneWorld(lLeg, lKnee, (-up * 0.88f + fwd * 0.34f - right * 0.10f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up * 0.92f - fwd * 0.24f).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up * 0.90f - fwd * 0.28f + right * 0.10f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up * 0.94f - fwd * 0.18f).normalized);
    }

    private static void ApplyChildCowerPose(GameObject actor, float t)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        // Deep fearful crouch huddled behind Mother (arms wrapped tightly over chest/face, knees deeply bent)
        AlignBoneWorld(spine, chest ?? head, (up * 0.78f + fwd * 0.56f).normalized, 0.92f);

        AlignBoneWorld(lArm, lFore, (-up * 0.68f + fwd * 0.62f + right * 0.22f).normalized);
        AlignBoneWorld(lFore, lHand, (up * 0.68f + fwd * 0.42f + right * 0.52f).normalized);
        AlignBoneWorld(rArm, rFore, (-up * 0.68f + fwd * 0.62f - right * 0.22f).normalized);
        AlignBoneWorld(rFore, rHand, (up * 0.68f + fwd * 0.42f - right * 0.52f).normalized);

        AlignBoneWorld(lLeg, lKnee, (-up * 0.48f + fwd * 0.82f - right * 0.14f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up * 0.82f - fwd * 0.52f).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up * 0.48f + fwd * 0.82f + right * 0.14f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up * 0.82f - fwd * 0.52f).normalized);
    }

    private static void ApplyCollapsedBodyPose(GameObject actor, float collapseU, bool isChild)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        // Natural limp collapsed limb posture on floor (one arm bent inward, one reaching softly toward the other, knees softly bent)
        AlignBoneWorld(spine, chest ?? head, (up + (isChild ? fwd * 0.22f : -fwd * 0.08f)).normalized, 0.85f);

        AlignBoneWorld(lArm, lFore, (-up * 0.65f + fwd * 0.52f - right * 0.38f).normalized);
        AlignBoneWorld(lFore, lHand, (-up * 0.35f + fwd * 0.72f + right * 0.42f).normalized);
        AlignBoneWorld(rArm, rFore, (-up * 0.72f + fwd * 0.36f + right * 0.48f).normalized);
        AlignBoneWorld(rFore, rHand, (-up * 0.58f + fwd * 0.62f + right * 0.28f).normalized);

        float kneeCurl = isChild ? 0.62f : 0.42f;
        AlignBoneWorld(lLeg, lKnee, (-up * 0.82f + fwd * kneeCurl - right * 0.14f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up * 0.78f - fwd * (kneeCurl * 0.85f)).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up * 0.90f + fwd * (kneeCurl * 0.55f) + right * 0.12f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up * 0.88f - fwd * (kneeCurl * 0.45f)).normalized);
    }

    private static void ApplyFishermanCarryWalkPose(GameObject actor, float walkPhase)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        float stride = walkPhase > 0.001f ? Mathf.Sin(walkPhase) * 0.34f : 0f;

        // Slightly slouched exhausted posture walking home late
        AlignBoneWorld(spine, chest ?? head, (up + fwd * 0.16f).normalized, 0.85f);

        // Right arm raised bent gripping fishing rod over shoulder; left arm hangs down carrying heavy tackle box
        AlignBoneWorld(rArm, rFore, (-up * 0.42f + fwd * 0.72f + right * 0.24f).normalized);
        AlignBoneWorld(rFore, rHand, (up * 0.72f + fwd * 0.56f - right * 0.16f).normalized);
        AlignBoneWorld(lArm, lFore, (-up * 0.94f - right * 0.12f - fwd * (stride * 0.25f)).normalized);
        AlignBoneWorld(lFore, lHand, (-up * 0.96f + fwd * 0.10f).normalized);

        AlignBoneWorld(lLeg, lKnee, (-up + fwd * stride - right * 0.05f).normalized);
        AlignBoneWorld(lKnee, lFoot, (-up - fwd * Mathf.Max(0f, -stride * 0.45f)).normalized);
        AlignBoneWorld(rLeg, rKnee, (-up - fwd * stride + right * 0.05f).normalized);
        AlignBoneWorld(rKnee, rFoot, (-up - fwd * Mathf.Max(0f, stride * 0.45f)).normalized);
    }

    private static void ApplyFishermanDevastatedKneelPose(GameObject actor, float kneelU, float t)
    {
        if (!TryGetHumanoidRig(actor, out Animator anim)) return;
        Transform tr = actor.transform;
        Vector3 fwd = tr.forward, right = tr.right, up = tr.up;

        Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Transform lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);

        float sob = Mathf.Sin(t * 7.5f) * 0.03f * kneelU;

        // Hunched forward in unbearable grief on his knees, hands rising to clutch his face/head!
        AlignBoneWorld(spine, chest ?? head, (up * Mathf.Lerp(0.95f, 0.72f, kneelU) + fwd * (Mathf.Lerp(0.10f, 0.62f, kneelU) + sob)).normalized, 0.92f);

        Vector3 lArmShock = (-up * 0.90f - right * 0.14f + fwd * 0.22f).normalized;
        Vector3 lArmGrief = (-up * 0.35f + fwd * 0.82f + right * 0.18f).normalized;
        Vector3 lForeShock = (-up * 0.88f + fwd * 0.32f).normalized;
        Vector3 lForeGrief = (up * 0.82f - fwd * 0.25f + right * 0.45f).normalized;

        Vector3 rArmShock = (-up * 0.90f + right * 0.14f + fwd * 0.22f).normalized;
        Vector3 rArmGrief = (-up * 0.35f + fwd * 0.82f - right * 0.18f).normalized;
        Vector3 rForeShock = (-up * 0.88f + fwd * 0.32f).normalized;
        Vector3 rForeGrief = (up * 0.82f - fwd * 0.25f - right * 0.45f).normalized;

        AlignBoneWorld(lArm, lFore, Vector3.Slerp(lArmShock, lArmGrief, kneelU));
        AlignBoneWorld(lFore, lHand, Vector3.Slerp(lForeShock, lForeGrief, kneelU));
        AlignBoneWorld(rArm, rFore, Vector3.Slerp(rArmShock, rArmGrief, kneelU));
        AlignBoneWorld(rFore, rHand, Vector3.Slerp(rForeShock, rForeGrief, kneelU));

        // Kneeling on both knees cleanly (thighs slightly forward, shins folded back along floor!)
        AlignBoneWorld(lLeg, lKnee, Vector3.Slerp((-up - right * 0.06f).normalized, (-up * 0.72f + fwd * 0.62f - right * 0.14f).normalized, kneelU));
        AlignBoneWorld(lKnee, lFoot, Vector3.Slerp(-up, (-fwd * 0.92f - up * 0.28f).normalized, kneelU));
        AlignBoneWorld(rLeg, rKnee, Vector3.Slerp((-up + right * 0.06f).normalized, (-up * 0.72f + fwd * 0.62f + right * 0.14f).normalized, kneelU));
        AlignBoneWorld(rKnee, rFoot, Vector3.Slerp(-up, (-fwd * 0.92f - up * 0.28f).normalized, kneelU));
    }

    private static void ApplyFishermanTrembleOverlay(Transform fisherman, float weight, float time)
    {
        Animator anim = fisherman.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;
        Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        float shiver = Mathf.Sin(time * 24f) * 1.15f * weight;
        float breath = Mathf.Sin(time * 3.4f) * 1.4f * weight;
        if (chest != null) chest.localRotation *= Quaternion.Euler(breath, shiver * 0.6f, shiver);
        if (head != null) head.localRotation *= Quaternion.Euler(-breath * 0.5f, shiver * 0.8f, 0f);
    }

    private static void ApplyGentleWifeSeaBreathing(Transform wifeModel, float time)
    {
        Animator anim = wifeModel.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman) return;
        Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        float breath = Mathf.Sin(time * 2.1f) * 1.8f;
        float sway = Mathf.Sin(time * 1.15f) * 1.4f;
        if (chest != null) chest.localRotation *= Quaternion.Euler(breath, 0f, sway * 0.5f);
        if (head != null) head.localRotation *= Quaternion.Euler(-breath * 0.45f, sway, 0f);

        // Zero-T-pose guard: if arms are ever raised out sideways near bind T-pose, relax them softly at her sides
        Transform lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        Vector3 up = wifeModel.up, right = wifeModel.right, fwd = wifeModel.forward;
        if (lArm != null && lFore != null && Vector3.Dot((lFore.position - lArm.position).normalized, -up) < 0.55f)
        {
            AlignBoneWorld(lArm, lFore, (-up * 0.94f - right * 0.14f + fwd * 0.08f).normalized);
            AlignBoneWorld(lFore, lHand, (-up * 0.90f + fwd * 0.24f + right * 0.08f).normalized);
        }
        if (rArm != null && rFore != null && Vector3.Dot((rFore.position - rArm.position).normalized, -up) < 0.55f)
        {
            AlignBoneWorld(rArm, rFore, (-up * 0.94f + right * 0.14f + fwd * 0.08f).normalized);
            AlignBoneWorld(rFore, rHand, (-up * 0.90f + fwd * 0.24f - right * 0.08f).normalized);
        }
    }

    // -------------------------------------------------------------------------
    // GOLDEN TRANSFORMATION PARTICLES & SUBTLE WATER RIPPLES BENEATH WIFE'S FEET
    // -------------------------------------------------------------------------
    private void CreateWifeFootRipples()
    {
        if (wifeFootRippleA != null) return;
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        wifeFootRippleMat = new Material(shader) { color = Color.white };
        wifeFootRippleA = CreateRippleRingObj("WifeGoldenFootRippleA", wifeFootRippleMat);
        wifeFootRippleB = CreateRippleRingObj("WifeGoldenFootRippleB", wifeFootRippleMat);
        wifeRipplePhase = 0f;
    }

    private static LineRenderer CreateRippleRingObj(string name, Material mat)
    {
        GameObject go = new GameObject(name);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 36;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = mat;
        lr.enabled = false;
        return lr;
    }

    private void UpdateWifeFootRipples(float dt)
    {
        bool show = activeBoss != null && (isInTransformationPhase || lineIndex == 0 || lineIndex == 1 || lineIndex == 7 || lineIndex >= 9);
        if (!show || wifeFootRippleA == null || wifeFootRippleB == null)
        {
            if (wifeFootRippleA != null) wifeFootRippleA.enabled = false;
            if (wifeFootRippleB != null) wifeFootRippleB.enabled = false;
            return;
        }

        wifeRipplePhase += dt * 0.48f;
        Vector3 pos = activeBoss.transform.position;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(pos) + 0.03f;
        Vector3 center = new Vector3(pos.x, waveY, pos.z);

        UpdateSingleGoldenRipple(wifeFootRippleA, center, wifeRipplePhase % 1f);
        UpdateSingleGoldenRipple(wifeFootRippleB, center, (wifeRipplePhase + 0.5f) % 1f);
    }

    private static void UpdateSingleGoldenRipple(LineRenderer lr, Vector3 center, float u)
    {
        lr.enabled = true;
        float radius = Mathf.Lerp(0.35f, 2.35f, u);
        float alpha = Mathf.Sin(u * Mathf.PI) * 0.44f;
        Color c = new Color(1.0f, 0.90f, 0.64f, alpha);
        lr.startColor = c;
        lr.endColor = c;
        lr.startWidth = Mathf.Lerp(0.055f, 0.015f, u);
        lr.endWidth = lr.startWidth;

        int n = lr.positionCount;
        for (int i = 0; i < n; i++)
        {
            float ang = i * Mathf.PI * 2f / n;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius));
        }
    }

    private static GameObject CreateGoldenMorphHalo(Vector3 pos)
    {
        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        halo.name = "WifeTransformationGoldenHalo";
        Destroy(halo.GetComponent<Collider>());
        halo.transform.position = pos;
        halo.transform.localScale = Vector3.one * 0.15f;
        Renderer r = halo.GetComponent<Renderer>();
        if (r != null)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (s != null) r.sharedMaterial = new Material(s) { color = new Color(1.0f, 0.86f, 0.52f, 0f) };
        }
        return halo;
    }

    private static void SpawnGoldenSunsetParticles(Vector3 origin, int count, float duration, float radiusScale = 1.0f)
    {
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("Ending1GoldenParticles", duration + 0.4f);
        runner.RunRoutine(GoldenSunsetParticlesRoutine(runner, origin, count, duration, radiusScale));
    }

    private static IEnumerator GoldenSunsetParticlesRoutine(EnemyTransientVfxRunner runner, Vector3 origin, int count, float duration, float radiusScale)
    {
        if (runner == null) yield break;
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = shader != null ? new Material(shader) { color = new Color(1.0f, 0.86f, 0.48f, 0.92f) } : null;
        runner.TrackMaterial(mat);

        Transform[] motes = new Transform[count];
        float[] angles = new float[count];
        float[] radii = new float[count];
        float[] riseSpeeds = new float[count];
        Vector3[] baseScales = new Vector3[count];

        float rScale = Mathf.Max(0.5f, radiusScale);
        for (int i = 0; i < count; i++)
        {
            GameObject m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m.name = "GoldenSunsetMote";
            m.transform.SetParent(runner.transform, false);
            Destroy(m.GetComponent<Collider>());
            Renderer r = m.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (mat != null) r.sharedMaterial = mat;
            }
            angles[i] = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            radii[i] = UnityEngine.Random.Range(0.28f, 1.85f) * rScale;
            riseSpeeds[i] = UnityEngine.Random.Range(0.75f, 1.95f) * Mathf.Sqrt(rScale);
            float sz = UnityEngine.Random.Range(0.04f, 0.11f) * Mathf.Lerp(1f, 1.8f, Mathf.InverseLerp(1f, 2.4f, rScale));
            baseScales[i] = Vector3.one * sz;
            m.transform.localScale = baseScales[i];
            m.transform.position = origin + new Vector3(Mathf.Cos(angles[i]) * radii[i], UnityEngine.Random.Range(0f, 1.2f * rScale), Mathf.Sin(angles[i]) * radii[i]);
            motes[i] = m.transform;
        }

        float t = 0f;
        while (t < duration)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            if (mat != null) mat.color = new Color(1.0f, 0.86f, 0.48f, 0.92f * (1f - u));
            for (int i = 0; i < count; i++)
            {
                if (motes[i] == null) continue;
                angles[i] += dt * 1.15f;
                float rCur = radii[i] * Mathf.Lerp(1f, 0.72f, u);
                Vector3 p = motes[i].position;
                p.x = origin.x + Mathf.Cos(angles[i]) * rCur;
                p.z = origin.z + Mathf.Sin(angles[i]) * rCur;
                p.y += riseSpeeds[i] * dt;
                motes[i].position = p;
                motes[i].localScale = baseScales[i] * Mathf.Sin(u * Mathf.PI);
            }
            yield return null;
        }
        if (runner != null) Destroy(runner.gameObject);
    }

    private static Vector3 FlatDir(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        d.y = 0f;
        return d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
    }

    private void DestroyMemoryStage()
    {
        if (flashbackFrontDoor != null)
        {
            flashbackFrontDoor.SetOpen(flashbackDoorWasOpen);
            flashbackFrontDoor = null;
        }
        if (memoryStageRoot != null)
        {
            Destroy(memoryStageRoot);
            memoryStageRoot = null;
            memoryRobberActor = null;
            memoryWifeActor = null;
            memoryChildActor = null;
            memoryFishermanActor = null;
            robberGunObj = null;
            robberMuzzleFlashMesh = null;
            memoryMuzzleFlashLight = null;
            motherSkilletProp = null;
            memoryBloodPoolObj = null;
            fishermanRodProp = null;
            fishermanTackleProp = null;
            memoryInteriorWarmLight = null;
            memoryInteriorFillLight = null;
            memoryPorchSpillLight = null;
            memoryNightMoonLight = null;
        }
        if (memoryBasementGlowLight != null)
        {
            Destroy(memoryBasementGlowLight.gameObject);
            memoryBasementGlowLight = null;
        }
    }

    // -------------------------------------------------------------------------
    // CAMERA & 2.39:1 CINEMA UI OVERLAYS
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

        float effectiveElapsed = (lineIndex == 6 && beat6ReversedToInterior) ? Mathf.Max(0f, shotElapsed - 1.75f) : shotElapsed;
        float u = Mathf.Clamp01(effectiveElapsed / Mathf.Max(0.5f, shotDuration));
        float smoothU = Mathf.SmoothStep(0f, 1f, u);

        Vector3 desiredPos = Vector3.Lerp(shotStartPos, shotEndPos, smoothU);
        Vector3 desiredLook = Vector3.Lerp(shotStartLook, shotEndLook, smoothU);
        float desiredFov = Mathf.Lerp(shotStartFov, shotEndFov, smoothU);

        Vector3 drift = mainCam.transform.right * (Mathf.Sin(cutsceneTimer * 0.42f) * 0.04f);
        Vector3 shake = Vector3.zero;
        if (cameraShakeAmp > 0.001f)
        {
            shake = UnityEngine.Random.insideUnitSphere * cameraShakeAmp;
            cameraShakeAmp = Mathf.MoveTowards(cameraShakeAmp, 0f, dt * 0.34f);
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
        BlackwaterInputGuard.KeepBossBarVisibleDuringTransition = false;
        SetPlayerMovementFrozen(false);

        if (hasSavedPlayerRot && playerTransform != null)
        {
            playerTransform.rotation = savedPlayerRot;
            hasSavedPlayerRot = false;
        }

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
        topBarRt.anchorMax = new Vector2(1f, 1.125f);
        topBarRt.offsetMin = Vector2.zero;
        topBarRt.offsetMax = Vector2.zero;
        Image topImg = topBar.GetComponent<Image>();
        topImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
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
        actHeaderText.color = new Color(0.88f, 0.88f, 0.92f, 0.90f);
        actHeaderText.raycastTarget = false;

        // Bottom 2.39:1 Letterbox backing bar (hosts integrated subtitles & skip widget)
        GameObject botBar = new GameObject("LetterboxBottom", typeof(RectTransform), typeof(Image));
        botBar.transform.SetParent(cinemaOverlayRoot.transform, false);
        bottomBarRt = botBar.GetComponent<RectTransform>();
        bottomBarRt.anchorMin = new Vector2(0f, -0.135f);
        bottomBarRt.anchorMax = new Vector2(1f, 0f);
        bottomBarRt.offsetMin = Vector2.zero;
        bottomBarRt.offsetMax = Vector2.zero;
        Image botImg = botBar.GetComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        botImg.raycastTarget = false;

        skipWidget = CutsceneSkipWidget.Create(botBar.transform, new Vector2(-34f, 0f));

        // Memory transition flash overlay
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
        const float topH = 0.125f;
        const float botH = 0.135f;
        if (topBarRt != null)
        {
            float minY = Mathf.Lerp(1f, 1f - topH, s);
            topBarRt.anchorMin = new Vector2(0f, minY);
            topBarRt.anchorMax = new Vector2(1f, minY + topH);
            topBarRt.offsetMin = Vector2.zero;
            topBarRt.offsetMax = Vector2.zero;
        }
        if (bottomBarRt != null)
        {
            float maxY = Mathf.Lerp(0f, botH, s);
            bottomBarRt.anchorMin = new Vector2(0f, maxY - botH);
            bottomBarRt.anchorMax = new Vector2(1f, maxY);
            bottomBarRt.offsetMin = Vector2.zero;
            bottomBarRt.offsetMax = Vector2.zero;
        }

        if (memoryTintOverlay != null)
        {
            Color cur = memoryTintOverlay.color;
            Color target = new Color(targetMemoryTintColor.r, targetMemoryTintColor.g, targetMemoryTintColor.b, targetMemoryTintAlpha);
            memoryTintOverlay.color = Color.Lerp(cur, target, dt * 2.4f);
        }

        if (flashOverlay != null && flashAlpha > 0f)
        {
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 1.95f);
            flashOverlay.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashAlpha);
        }
    }

    private void CleanupCutsceneResourcesImmediate()
    {
        DestroyMemoryStage();
        StopEmotionalScore(clearOverride: !isPlayingCutscene && (InsanityManager.Instance == null || !InsanityManager.Instance.IsBossDefeated));
        if (wifeFaceKeyLight != null) { Destroy(wifeFaceKeyLight.gameObject); wifeFaceKeyLight = null; }
        if (wifeFaceFillLight != null) { Destroy(wifeFaceFillLight.gameObject); wifeFaceFillLight = null; }
        if (wifeFootRippleA != null) { Destroy(wifeFootRippleA.gameObject); wifeFootRippleA = null; }
        if (wifeFootRippleB != null) { Destroy(wifeFootRippleB.gameObject); wifeFootRippleB = null; }
        if (wifeFootRippleMat != null) { Destroy(wifeFootRippleMat); wifeFootRippleMat = null; }
        if (cinemaOverlayRoot != null)
        {
            cinemaOverlayRoot.SetActive(false);
        }
    }

    // -------------------------------------------------------------------------
    // PROCEDURAL EMOTIONAL SCORE & SHARP GUNSHOT AUDIO CUE
    // -------------------------------------------------------------------------
    private void StartEmotionalScore()
    {
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.Instance.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_ClearWaters, 1.8f);
            return;
        }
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

    private void StopEmotionalScore(bool clearOverride = true)
    {
        DeadweightAudioManager.Instance?.SetFlashbackRainActive(false);
        if (clearOverride)
        {
            DeadweightAudioManager.Instance?.ClearMusicOverride(1.6f);
        }
        if (scoreSource != null && scoreSource.isPlaying)
        {
            scoreSource.Stop();
        }
    }

    private void PlaySingleGunshotCue(float volume = 0.72f)
    {
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.FlashbackGunshot, volume, 0.04f, 0.05f);
            return;
        }
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.spatialBlend = 0f;
            sfxSource.playOnAwake = false;
        }
        if (cachedSingleGunshotClip == null)
        {
            cachedSingleGunshotClip = BuildSharpGunshotClip();
        }
        sfxSource.PlayOneShot(cachedSingleGunshotClip, volume);
    }

    private static AudioClip BuildMelancholicScoreClip()
    {
        const int sr = 22050;
        const float dur = 8.0f;
        int count = Mathf.RoundToInt(sr * dur);
        float[] samples = new float[count];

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

    private static AudioClip BuildSharpGunshotClip()
    {
        const int sr = 22050;
        const float dur = 0.72f;
        int count = Mathf.RoundToInt(sr * dur);
        float[] samples = new float[count];
        System.Random rng = new System.Random(2026);
        float lp = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sr;
            float crackEnv = Mathf.Exp(-t * 26f);
            float tailEnv = Mathf.Exp(-t * 5.8f);
            float punch = Mathf.Sin(2f * Mathf.PI * (110f * Mathf.Exp(-t * 14f) + 42f) * t) * Mathf.Exp(-t * 10f) * 0.78f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (white - lp) * 0.22f;
            float crack = white * crackEnv * 0.95f + lp * tailEnv * 0.65f;
            samples[i] = Mathf.Clamp(punch + crack, -0.98f, 0.98f);
        }

        AudioClip clip = AudioClip.Create("BackstorySharpGunshot", count, 1, sr, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
