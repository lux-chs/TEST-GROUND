using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attached directly to the Basement Shed Entrance Door.
/// Locked with a visible padlock until the harbor boss is defeated (InsanityManager.OnTruthRevealed).
/// Upon interacting with [E] once unlocked, opens the door and plays a cinematic camera cutscene
/// where the player walks slowly down the basement stairs and sees the belongings of their
/// late wife and children before transitioning to the peaceful grave epilogue.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BasementDoor : MonoBehaviour
{
    [Header("Door Pivot & Visuals")]
    [Tooltip("Transform that rotates open when unlocked. Defaults to this transform if empty.")]
    public Transform doorPivot;
    public Vector3 openLocalEulerAngles = new Vector3(0f, 108f, 0f);
    public float openSpeed = 3.2f;
    public Light basementRevealLight;
    [Tooltip("Optional padlock object hidden once the door is unlocked.")]
    public GameObject padlockVisual;

    [Header("Cutscene Waypoints & Camera")]
    [Tooltip("Ordered world waypoints leading from doorway -> upper stairs -> mid-landing -> lower stairs -> basement floor.")]
    public Transform[] descentWaypoints;
    [Tooltip("Focal points inside the basement showing the wife & children's belongings for the camera reveal pan.")]
    public Transform[] keepsakeFocusPoints;
    [Tooltip("Optional camera positions corresponding to the keepsake showcase reveal.")]
    public Transform[] keepsakeCameraPoints;
    public float slowWalkSpeed = 1.25f;

    [Header("Family Keepsakes & Grave Epilogue")]
    [Tooltip("Root object inside the basement showing family keepsakes (wife's coat, framed photos, children's toys).")]
    public GameObject keepsakeDisplayRoot;
    [Tooltip("Transform where the peaceful grave-with-flowers vignette exists for the final epilogue.")]
    public Transform graveCameraViewPoint;

    [Header("Audio (Optional)")]
    public AudioSource audioSource;
    public AudioClip lockedRattleClip;
    public AudioClip unlockCreakClip;

    [Header("Ending Settings")]
    public string endingTitle = "AT PEACE — FLOWERS AT THEIR GRAVE";
    [TextArea(3, 6)]
    public string endingSummary = "Inside the basement were never bodies—only your wife's coat, your child's toys, and framed memories you couldn't bear to lose.\n\nStanding at their grave with fresh flowers in hand, you finally forgive yourself and smile at them.";

    private readonly List<Collider> leafColliders = new List<Collider>();
    private BoxCollider closedSealCollider;
    private GameObject exteriorGroundCutoutPatch;
    private bool isUnlocked;
    private bool isOpen;
    private bool playerInRange;
    private Outline interactOutline;
    private bool endingTriggered;
    private Coroutine activeCutsceneRoutine;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    // Saved gameplay/HUD state so Dev Preview reset or interruption restores everything cleanly
    private bool hasSavedCutsceneState;
    private readonly List<(GameObject go, bool wasActive)> hiddenHudPanels = new List<(GameObject, bool)>();
    private HotbarManager cachedHotbar;
    private bool savedHotbarEnabled;
    private GameObject savedEquippedInstance;
    private bool savedEquippedActive;
    private BasicBehaviour cachedPlayerBehav;
    private MoveBehaviour cachedMoveBehav;
    private ThirdPersonOrbitCamBasic cachedOrbitCam;
    private Rigidbody cachedPlayerRb;
    private Animator cachedPlayerAnim;
    private bool savedPlayerAnimRootMotion;

    public static BasementDoor Instance { get; private set; }
    public static bool IsAnyCutscenePlaying => Instance != null && Instance.IsCutscenePlaying;

    public bool IsUnlocked => isUnlocked;
    public bool IsOpen => isOpen;
    public bool IsCutscenePlaying => activeCutsceneRoutine != null;

    void Awake()
    {
        Instance = this;
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Start()
    {
        if (doorPivot == null) doorPivot = transform;
        RepairDetachedDoorHierarchyIfNeeded();

        closedRotation = doorPivot.localRotation;
        openRotation = closedRotation * Quaternion.Euler(openLocalEulerAngles);

        EnsureDoorframeAndPerimeterSealed();
        EnsureExteriorGroundCutoutPatched();
        CacheLeafColliders();
        SetLeafCollidersEnabled(true);

        if (basementRevealLight != null)
        {
            basementRevealLight.enabled = false;
        }

        // Keep keepsakes visible inside the basement once unlocked (or if someone enters in dev preview)
        if (keepsakeDisplayRoot != null)
        {
            keepsakeDisplayRoot.SetActive(true);
        }

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.OnTruthRevealed += UnlockDoor;
            if (InsanityManager.Instance.IsBossDefeated)
            {
                UnlockDoor();
            }
        }

        // Sync cutscene waypoints, keepsake markers, and spawn point to live house/basement placement on scene start
        RefreshCutsceneAnchorsForCurrentTransform();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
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

        bool canHighlight = playerInRange && !endingTriggered && !isOpen && !BlackwaterInputGuard.IsUiBlockingGameplay;
        if (interactOutline == null)
        {
            Transform targetTf = doorPivot != null ? doorPivot : transform;
            interactOutline = targetTf.GetComponent<Outline>();
            if (interactOutline == null) interactOutline = targetTf.gameObject.AddComponent<Outline>();
            interactOutline.OutlineColor = new Color(1.0f, 0.90f, 0.42f, 0.36f);
            interactOutline.ShowOutline(false);
        }
        if (interactOutline != null && interactOutline.enabled != canHighlight)
        {
            interactOutline.ShowOutline(canHighlight);
        }

        if (!playerInRange || endingTriggered || BlackwaterInputGuard.IsUiBlockingGameplay) return;

        if (!isUnlocked)
        {
            InsanityManager mgr = InsanityManager.Instance;
            float current = mgr != null ? mgr.insanity : 0f;
            bool bossReadyOrActive = mgr != null && (mgr.IsBossCatchReady || mgr.IsBossActive);

            string lockedPrompt = bossReadyOrActive
                ? "Basement Door (Locked) — Face what waits at the dock first"
                : $"Basement Door (Locked) — Something pulls at your memory ({Mathf.RoundToInt(current)}/100 Guilt)";

            DeadweightHUD.Instance?.ShowPrompt(lockedPrompt);
            if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
            {
                if (audioSource != null && lockedRattleClip != null)
                {
                    audioSource.PlayOneShot(lockedRattleClip);
                }
                else
                {
                    DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.PadlockClank, transform.position, 0.85f);
                }
                DeadweightHUD.Instance?.ShowNotification(
                    bossReadyOrActive ? "Go to the dock and face the water." : "Padlocked shut. Keep fishing... you have to remember.",
                    2.5f);
            }
        }
        else if (!isOpen)
        {
            DeadweightHUD.Instance?.ShowPrompt("[E] Unlock & Enter the Basement");
            if (Input.GetKeyDown(KeyCode.E) && BlackwaterInputGuard.TryConsumeInteract())
            {
                activeCutsceneRoutine = StartCoroutine(OpenBasementCutsceneRoutine());
            }
        }
    }

    /// <summary>
    /// Developer Auto-Play bot hook: opens the unlocked basement door and plays the Ending 1 descent & grave cutscene.
    /// </summary>
    public bool TriggerOpenBasementForBot()
    {
        if (!isUnlocked || isOpen || endingTriggered || activeCutsceneRoutine != null) return false;
        activeCutsceneRoutine = StartCoroutine(OpenBasementCutsceneRoutine());
        return true;
    }

    /// <summary>
    /// Stops any active basement cutscene and resets the door state for developer preview replay.
    /// </summary>
    public void ResetForDevPreview(bool unlocked)
    {
        if (activeCutsceneRoutine != null)
        {
            StopCoroutine(activeCutsceneRoutine);
            activeCutsceneRoutine = null;
        }

        RestoreCutsceneStateIfSaved(restoreControlAndCamera: true);

        isOpen = false;
        endingTriggered = false;
        isUnlocked = unlocked;

        if (doorPivot != null)
        {
            doorPivot.localRotation = closedRotation;
        }
        SetLeafCollidersEnabled(true);
        if (exteriorGroundCutoutPatch != null) exteriorGroundCutoutPatch.SetActive(true);
        FindAnyObjectByType<BasementVolume>()?.RefreshVisibilityForDoorState();

        if (padlockVisual != null)
        {
            padlockVisual.SetActive(!unlocked);
        }
        if (basementRevealLight != null)
        {
            basementRevealLight.color = new Color(1f, 0.84f, 0.54f);
            basementRevealLight.enabled = unlocked;
        }
        if (keepsakeDisplayRoot != null)
        {
            keepsakeDisplayRoot.SetActive(true);
        }
    }

    /// <summary>
    /// Computes an exterior approach point and look direction in front of this basement door,
    /// respecting any Scene-View move or rotation of the house/basement.
    /// </summary>
    public void GetApproachPointAndFacing(out Vector3 approachPos, out Vector3 lookDir)
    {
        RefreshCutsceneAnchorsForCurrentTransform();

        if (descentWaypoints != null && descentWaypoints.Length >= 2 && descentWaypoints[0] != null && descentWaypoints[1] != null)
        {
            Vector3 intoStairs = descentWaypoints[1].position - descentWaypoints[0].position;
            intoStairs.y = 0f;
            if (intoStairs.sqrMagnitude > 0.0025f)
            {
                lookDir = intoStairs.normalized;
                approachPos = descentWaypoints[0].position - lookDir * 1.55f;
                approachPos.y = descentWaypoints[0].position.y + 0.06f;
                return;
            }
        }

        Vector3 doorOut = transform.forward;
        doorOut.y = 0f;
        if (doorOut.sqrMagnitude < 0.001f) doorOut = Vector3.forward;
        doorOut.Normalize();
        approachPos = transform.position + doorOut * 2.1f;
        approachPos.y = transform.position.y + 0.06f;
        lookDir = -doorOut;
    }

    /// <summary>
    /// Ensures cutscene descent waypoints, keepsake memorial markers, and basement spawn anchors
    /// always match the LIVE world position & rotation of Basement3D_Root and this BasementDoor
    /// (even if the house, shed, or basement were moved/rotated separately in the Unity Editor).
    /// </summary>
    public void RefreshCutsceneAnchorsForCurrentTransform()
    {
        Transform basementRoot = FindLiveBasementRoot();
        if (basementRoot == null) return;

        // Native Basement.fbx coordinates matching BasementAnnexBuilder's layout.
        // With Basement3D_Root rotated 180 deg around Y:
        //   native X = -18.64 is interiorMinX (West shed wall)
        //   native X = -22.64 is interiorMaxX (East shed wall)
        //   native X = -20.64 is exact stairwell centerline
        //   native X = -19.925 is exact doorway opening centerline ([-18.92, -20.93])
        Vector3 liveDoorOpening  = basementRoot.TransformPoint(new Vector3(-19.925f, 7.80f, -6.08f));
        Vector3 liveTopOfStairs  = basementRoot.TransformPoint(new Vector3(-20.20f,  7.80f, -3.39f));
        Vector3 liveUpperBot     = basementRoot.TransformPoint(new Vector3(-20.64f,  3.91f,  0.25f));
        Vector3 liveMidLanding   = basementRoot.TransformPoint(new Vector3(-20.64f,  3.91f,  2.01f));
        Vector3 liveLowerStart   = basementRoot.TransformPoint(new Vector3(-18.70f,  3.91f,  2.01f));
        Vector3 liveBottomStairs = basementRoot.TransformPoint(new Vector3(-14.70f,  0.00f,  2.01f));
        Vector3 liveHallStand    = basementRoot.TransformPoint(new Vector3(-12.00f,  0.00f,  0.65f));
        Vector3 liveKeepsakePos  = basementRoot.TransformPoint(new Vector3( -6.20f,  0.00f,  0.00f));

        // Top landing outward direction (from mid-landing back through top-of-stairs out the shed doorway)
        Vector3 stairOutDir = liveDoorOpening - liveMidLanding;
        stairOutDir.y = 0f;
        if (stairOutDir.sqrMagnitude < 0.001f) stairOutDir = -basementRoot.forward;
        stairOutDir.y = 0f;
        if (stairOutDir.sqrMagnitude < 0.001f) stairOutDir = Vector3.forward;
        stairOutDir.Normalize();

        Vector3 liveDoorThreshold = liveDoorOpening + stairOutDir * 0.85f;
        liveDoorThreshold.y = liveTopOfStairs.y;

        // Check if descent waypoints are missing or have drifted away from the live Basement3D_Root
        bool waypointsMissing = descentWaypoints == null || descentWaypoints.Length < 7;
        bool waypointsDrifted = !waypointsMissing && (
            descentWaypoints[0] == null || descentWaypoints[1] == null || descentWaypoints[2] == null ||
            descentWaypoints[3] == null || descentWaypoints[5] == null || descentWaypoints[6] == null ||
            Vector3.Distance(descentWaypoints[0].position, liveDoorThreshold) > 0.65f ||
            Vector3.Distance(descentWaypoints[1].position, liveTopOfStairs) > 0.55f ||
            Vector3.Distance(descentWaypoints[3].position, liveMidLanding) > 0.55f ||
            Vector3.Distance(descentWaypoints[5].position, liveBottomStairs) > 0.55f);

        if (waypointsMissing || waypointsDrifted)
        {
            if (waypointsMissing)
            {
                GameObject wpRoot = new GameObject("Basement_CutsceneWaypoints_Live");
                wpRoot.transform.SetParent(basementRoot.parent != null ? basementRoot.parent : transform.root, true);
                descentWaypoints = new Transform[7];
                string[] wpNames =
                {
                    "WP_0_DoorThreshold", "WP_1_TopOfStairs", "WP_1b_UpperStairsBottom", "WP_2_MidLanding",
                    "WP_3_LowerStepsStart", "WP_4_BasementEntry", "WP_5_MemorialLook"
                };
                for (int i = 0; i < 7; i++)
                {
                    GameObject wp = new GameObject(wpNames[i]);
                    wp.transform.SetParent(wpRoot.transform, false);
                    descentWaypoints[i] = wp.transform;
                }
            }

            Vector3[] liveTargets =
            {
                liveDoorThreshold,
                liveTopOfStairs,
                liveUpperBot,
                liveMidLanding,
                liveLowerStart,
                liveBottomStairs,
                liveHallStand
            };
            for (int i = 0; i < 7; i++)
            {
                if (descentWaypoints[i] != null)
                {
                    descentWaypoints[i].position = liveTargets[i];
                }
            }
        }

        // If the family keepsake memorial (and its focus/camera markers) drifted away from Basement3D_Root, re-anchor it.
        // Preserve visual prop alignment if children had a stale local Z offset relative to keepsakeDisplayRoot.
        if (keepsakeDisplayRoot != null)
        {
            float keepsakeDrift = Vector3.Distance(keepsakeDisplayRoot.transform.position, liveKeepsakePos);
            if (keepsakeDrift > 0.55f)
            {
                Transform tableTop = keepsakeDisplayRoot.transform.Find("Keepsake_TableTop");
                Vector3 expectedTableLocal = new Vector3(-0.6f, 0.78f, 0.45f);
                Vector3 childVisualOffset = Vector3.zero;
                bool hasStaleChildOffset = tableTop != null && Vector3.Distance(tableTop.localPosition, expectedTableLocal) > 0.35f;
                if (hasStaleChildOffset)
                {
                    childVisualOffset = expectedTableLocal - tableTop.localPosition;
                }

                // Original build placed Basement3D_Root at yaw 180 deg and keepsakes at yaw 0 deg
                float deltaYaw = Mathf.DeltaAngle(180f, basementRoot.eulerAngles.y);
                keepsakeDisplayRoot.transform.SetPositionAndRotation(liveKeepsakePos, Quaternion.Euler(0f, deltaYaw, 0f));

                if (hasStaleChildOffset)
                {
                    foreach (Transform child in keepsakeDisplayRoot.transform)
                    {
                        if (child != null && child.name.StartsWith("Keepsake_"))
                        {
                            child.localPosition += childVisualOffset;
                        }
                    }
                }
            }
        }

        // Keep Basement_SpawnPoint synced with the moved basement floor
        GameObject spawnMarker = GameObject.Find("Basement_SpawnPoint");
        if (spawnMarker != null)
        {
            Vector3 liveSpawn = basementRoot.TransformPoint(new Vector3(-13.0f, 0.15f, 1.8f));
            if (Vector3.Distance(spawnMarker.transform.position, liveSpawn) > 0.55f)
            {
                spawnMarker.transform.position = liveSpawn;
            }
        }
    }

    private Transform FindLiveBasementRoot()
    {
        Transform root = transform.root;
        if (root != null)
        {
            Transform sibling = root.Find(CabinHouseBuilder.BasementMarkerName);
            if (sibling != null) return sibling;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == CabinHouseBuilder.BasementMarkerName) return t;
            }
        }
        GameObject found = GameObject.Find(CabinHouseBuilder.BasementMarkerName);
        return found != null ? found.transform : null;
    }

    /// <summary>
    /// Unlocks and immediately plays the full slow-walk basement descent & keepsake reveal cutscene.
    /// </summary>
    public void PlayCutsceneFromDevPreview()
    {
        ResetForDevPreview(unlocked: true);
        activeCutsceneRoutine = StartCoroutine(OpenBasementCutsceneRoutine());
    }

    public void UnlockDoor()
    {
        if (isUnlocked) return;
        isUnlocked = true;

        if (padlockVisual != null)
        {
            padlockVisual.SetActive(false);
        }

        if (basementRevealLight != null)
        {
            basementRevealLight.color = new Color(1f, 0.84f, 0.54f);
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
        else
        {
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.PadlockUnlock, transform.position, 0.72f);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CabinDoorCreak, 0.42f, 0.04f, 0.04f);
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CabinDoorCreak, transform.position, 0.62f, 0.04f, 0.04f, 24f);
        }
    }

    private IEnumerator OpenBasementCutsceneRoutine()
    {
        isOpen = true;
        endingTriggered = true;
        // Smoothly layer warm fingerpicked acoustic guitar & soft ambient strings onto the Ending 1 piano motif!
        DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.Ending1_BasementKeepsakes, 2.0f);
        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HidePickupPrompt();
        ObjectiveDirectionalIndicator.HideAllImmediate();
        // Keep Fish Cooler stowed & hidden so the Fisherman enters the basement completely empty-handed
        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.StowAndHideForEnding();
        BasicBehaviour coolerCarrier = FindAnyObjectByType<BasicBehaviour>();
        if (coolerCarrier != null) PlayerCarryPickupAnimator.GetOrAdd(coolerCarrier.transform)?.SetCarrying(false);
        DeadweightHUD.Instance?.HideBossBar();

        if (padlockVisual != null) padlockVisual.SetActive(false);
        if (keepsakeDisplayRoot != null)
        {
            keepsakeDisplayRoot.SetActive(true);
            PolishBasementStairAndKeepsakesVisuals();
        }
        if (basementRevealLight != null)
        {
            basementRevealLight.color = new Color(1f, 0.84f, 0.54f);
            basementRevealLight.enabled = true;
        }

        SetLeafCollidersEnabled(false);
        if (exteriorGroundCutoutPatch != null) exteriorGroundCutoutPatch.SetActive(false);

        if (audioSource != null && unlockCreakClip != null)
        {
            audioSource.PlayOneShot(unlockCreakClip);
        }
        else
        {
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.PadlockUnlock, transform.position, 0.72f);
            DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.CabinDoorCreak, 0.42f, 0.04f, 0.04f);
            DeadweightAudioManager.Instance?.PlaySfx3D(DeadweightAudioManager.SfxId.CabinDoorCreak, transform.position, 0.62f, 0.04f, 0.04f, 24f);
        }

        // Re-sync cutscene waypoints & keepsakes to the live house/basement transform before moving the camera
        RefreshCutsceneAnchorsForCurrentTransform();

        // Locate player & camera for cinematic takeover
        BasicBehaviour playerBehav = FindAnyObjectByType<BasicBehaviour>();
        Transform playerTf = playerBehav != null ? playerBehav.transform : null;
        MoveBehaviour moveBehav = playerTf != null ? playerTf.GetComponent<MoveBehaviour>() : null;
        Rigidbody playerRb = playerTf != null ? playerTf.GetComponent<Rigidbody>() : null;
        Animator playerAnim = playerTf != null ? (playerTf.GetComponent<Animator>() ?? playerTf.GetComponentInChildren<Animator>()) : null;

        Camera mainCam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = mainCam != null ? mainCam.GetComponent<ThirdPersonOrbitCamBasic>() : null;

        // Ensure exterior ground collision is ignored & underground basement visuals are revealed before door opens
        BasementVolume baseVol = FindAnyObjectByType<BasementVolume>();
        if (baseVol != null)
        {
            if (playerTf != null)
            {
                baseVol.ForceIgnoreGroundForPlayer(playerTf);
            }
            else
            {
                baseVol.RefreshVisibilityForDoorState();
            }
        }

        CaptureAndHideGameplayUiForCutscene(playerBehav, moveBehav, orbitCam, playerRb, playerAnim);

        // Disable player movement & orbit camera during the scripted cutscene
        if (moveBehav != null) moveBehav.enabled = false;
        if (playerBehav != null) playerBehav.enabled = false;
        if (orbitCam != null) orbitCam.enabled = false;

        if (playerAnim != null)
        {
            playerAnim.applyRootMotion = false;
            playerAnim.SetBool("Grounded", true);
            playerAnim.SetBool("Jump", false);
        }

        if (playerRb != null)
        {
#if UNITY_6000_0_OR_NEWER
            playerRb.linearVelocity = Vector3.zero;
#else
            playerRb.velocity = Vector3.zero;
#endif
            playerRb.angularVelocity = Vector3.zero;
            playerRb.useGravity = false;
            playerRb.isKinematic = true;
        }

        DeadweightHUD.Instance?.ShowNotification("The padlock falls away... The stairs lead down into the quiet.", 3.0f);

        // ── Phase 1: Door swings open while camera frames the open shed doorway ──
        if (playerTf != null && descentWaypoints != null && descentWaypoints.Length >= 2)
        {
            Transform wp0 = descentWaypoints[0];
            Transform wp1 = descentWaypoints[1];
            Vector3 startPos = playerTf.position;
            Quaternion startRot = playerTf.rotation;
            Vector3 lookIntoStairs = wp1.position - wp0.position;
            lookIntoStairs.y = 0f;
            Quaternion targetStartRot = lookIntoStairs.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookIntoStairs.normalized)
                : wp0.rotation;

            Vector3 camStartPos = mainCam != null ? mainCam.transform.position : Vector3.zero;
            Quaternion camStartRot = mainCam != null ? mainCam.transform.rotation : Quaternion.identity;
            Vector3 doorCamTargetPos = wp0.position - (targetStartRot * Vector3.forward) * 2.25f + Vector3.up * 1.92f + (targetStartRot * Vector3.right) * 0.45f;
            Quaternion doorCamTargetRot = Quaternion.LookRotation((wp1.position + Vector3.up * 0.85f) - doorCamTargetPos);

            float openDur = 1.45f;
            float t = 0f;
            while (t < openDur)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0f, 1f, t / openDur);
                playerTf.position = Vector3.Lerp(startPos, wp0.position, u);
                playerTf.rotation = Quaternion.Slerp(startRot, targetStartRot, u);
                if (playerAnim != null) playerAnim.SetFloat("Speed", u < 0.85f ? 0.16f : 0f);
                if (mainCam != null)
                {
                    mainCam.transform.position = Vector3.Lerp(camStartPos, doorCamTargetPos, u);
                    mainCam.transform.rotation = Quaternion.Slerp(camStartRot, doorCamTargetRot, u);
                }
                yield return null;
            }

            // ── Phase 2: Player walks slowly step-by-step down the concrete stairs (with soft concrete stair footsteps) ──
            float stairStepAccum = 0.75f;
            Vector3 prevStepPos = playerTf.position;
            for (int i = 0; i < descentWaypoints.Length - 1; i++)
            {
                if (descentWaypoints[i] == null || descentWaypoints[i + 1] == null) continue;

                Vector3 a = descentWaypoints[i].position;
                Vector3 b = descentWaypoints[i + 1].position;
                float dist = Vector3.Distance(a, b);
                float segDur = Mathf.Max(0.55f, dist / Mathf.Max(0.45f, slowWalkSpeed));

                if (i == 1)
                {
                    DeadweightHUD.Instance?.ShowNotification("Step by step, the fog in your memory lifts...", 3.2f);
                }
                else if (i == descentWaypoints.Length - 2)
                {
                    DeadweightHUD.Instance?.ShowNotification("There were never bodies down here...", 3.2f);
                }

                Vector3 flatDir = new Vector3(b.x - a.x, 0f, b.z - a.z);
                Quaternion walkRot = flatDir.sqrMagnitude > 0.005f
                    ? Quaternion.LookRotation(flatDir.normalized)
                    : playerTf.rotation;

                float elapsed = 0f;
                while (elapsed < segDur)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / segDur);

                    Vector3 nextPos = Vector3.Lerp(a, b, u);
                    float moved = Vector3.Distance(prevStepPos, nextPos);
                    prevStepPos = nextPos;
                    stairStepAccum += moved;
                    if (stairStepAccum >= 1.05f)
                    {
                        stairStepAccum = 0f;
                        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.FootstepConcrete, 0.22f, 0.07f, 0.06f);
                    }

                    playerTf.position = nextPos;
                    playerTf.rotation = Quaternion.Slerp(playerTf.rotation, walkRot, Time.deltaTime * 5.0f);

                    if (playerAnim != null)
                    {
                        playerAnim.SetFloat("Speed", 0.28f);
                        playerAnim.SetBool("Grounded", true);
                    }

                    if (mainCam != null)
                    {
                        // Smooth over-the-shoulder stairwell tracking camera shifted cleanly right so it never clips through the player's head
                        Vector3 behind = -(walkRot * Vector3.forward);
                        Vector3 side = walkRot * Vector3.right;
                        Vector3 pivotOrigin = playerTf.position + Vector3.up * 1.45f;
                        Vector3 desiredCamPos = playerTf.position + behind * 1.28f + Vector3.up * 1.62f + side * 0.42f;
                        desiredCamPos = ClampCameraInsideWalls(pivotOrigin, desiredCamPos, playerTf);

                        Vector3 lookPoint = playerTf.position + (walkRot * Vector3.forward) * 1.85f + Vector3.up * 1.05f;

                        // On the final step into the basement hall, swing focus toward the family keepsakes
                        if (i >= descentWaypoints.Length - 2 && keepsakeFocusPoints != null && keepsakeFocusPoints.Length > 0 && keepsakeFocusPoints[0] != null)
                        {
                            lookPoint = Vector3.Lerp(lookPoint, keepsakeFocusPoints[0].position, u);
                        }

                        mainCam.transform.position = Vector3.Lerp(mainCam.transform.position, desiredCamPos, Time.deltaTime * 4.2f);
                        Quaternion targetLook = Quaternion.LookRotation((lookPoint - mainCam.transform.position).normalized);
                        mainCam.transform.rotation = Quaternion.Slerp(mainCam.transform.rotation, targetLook, Time.deltaTime * 4.2f);
                    }

                    yield return null;
                }
            }

            // Player arrives inside the basement hall, stops, and faces the family memorial
            if (playerAnim != null)
            {
                playerAnim.SetFloat("Speed", 0f);
            }
            if (keepsakeDisplayRoot != null)
            {
                Vector3 toMemorial = keepsakeDisplayRoot.transform.position - playerTf.position;
                toMemorial.y = 0f;
                if (toMemorial.sqrMagnitude > 0.01f)
                {
                    playerTf.rotation = Quaternion.LookRotation(toMemorial.normalized);
                }
            }

            // ── Phase 3: Emotional camera pan across the late wife & children's belongings ──
            string[] revealLines =
            {
                "Her coat and scarf, still hanging where she left them... the framed photos you couldn't bear to look at...",
                "Your child's painted wooden boat, their blocks, their teddy bear—kept safe down here in the dark...",
                "You locked the door because remembering hurt too much. Now you finally remember them with love."
            };

            if (mainCam != null && keepsakeFocusPoints != null && keepsakeFocusPoints.Length > 0)
            {
                int count = keepsakeFocusPoints.Length;
                for (int k = 0; k < count; k++)
                {
                    Transform focus = keepsakeFocusPoints[k];
                    if (focus == null) continue;

                    string caption = revealLines[Mathf.Min(k, revealLines.Length - 1)];
                    DeadweightHUD.Instance?.ShowNotification(caption, 3.4f);

                    Vector3 fromPos = mainCam.transform.position;
                    Quaternion fromRot = mainCam.transform.rotation;

                    Vector3 fallbackOffset = keepsakeDisplayRoot != null
                        ? keepsakeDisplayRoot.transform.TransformDirection(new Vector3(1.85f, 1.15f, 0.35f))
                        : new Vector3(1.85f, 1.15f, 0.35f);
                    Vector3 toPos = (keepsakeCameraPoints != null && k < keepsakeCameraPoints.Length && keepsakeCameraPoints[k] != null)
                        ? keepsakeCameraPoints[k].position
                        : focus.position + fallbackOffset;
                    Quaternion toRot = Quaternion.LookRotation((focus.position - toPos).normalized);

                    float panDur = 3.2f;
                    float pt = 0f;
                    while (pt < panDur)
                    {
                        pt += Time.deltaTime;
                        float u = Mathf.SmoothStep(0f, 1f, pt / panDur);
                        mainCam.transform.position = Vector3.Lerp(fromPos, toPos, u);
                        mainCam.transform.rotation = Quaternion.Slerp(fromRot, toRot, u);
                        yield return null;
                    }
                }
            }
            else
            {
                DeadweightHUD.Instance?.ShowNotification("Inside are your family's belongings—photos, toys, and her coat...", 3.4f);
                yield return new WaitForSeconds(3.2f);
            }
        }
        else
        {
            DeadweightHUD.Instance?.ShowNotification("Inside are your family's belongings—photos, toys, and her coat...", 3.0f);
            yield return new WaitForSeconds(2.6f);
        }

        // Restore HUD/root motion flags cleanly before handing off to the ending epilogue
        RestoreCutsceneStateIfSaved(restoreControlAndCamera: false);
        activeCutsceneRoutine = null;

        // ── Phase 4: Transition smoothly to the appropriate Ending ──────
        InsanityManager mgr = InsanityManager.Instance;
        bool shouldPlayPillsLie = mgr != null && mgr.IsBossDefeated && mgr.FinalEndingSanityPercent < 50f;
        if (shouldPlayPillsLie)
        {
            if (BlackwaterLoopManager.Instance != null)
            {
                BlackwaterLoopManager.Instance.TriggerEnding2_ThePillsLie();
            }
            else if (GameFlowManager.Instance != null)
            {
                GameFlowManager.Instance.TriggerPillsLieEnding("ENDING 2: THE PILL'S LIE", null);
            }
        }
        else if (GameFlowManager.Instance != null)
        {
            GameFlowManager.Instance.TriggerGraveEnding(endingTitle, endingSummary, graveCameraViewPoint);
        }
        else
        {
            DeadweightHUD.Instance?.ShowEndScreen(endingTitle, endingSummary);
        }
    }

    /// <summary>
    /// Self-heals any scene-edit offset where Basement_EntranceDoor or ShedDoor_Pivot drifted away
    /// from the visual doorframe / door leaf (preventing an invisible seal wall in front of the shed
    /// and preventing the wooden door leaf from swinging on a giant detached arc when opened).
    /// </summary>
    private void RepairDetachedDoorHierarchyIfNeeded()
    {
        // 1. Align Basement_EntranceDoor root onto the actual doorframe midpoint if frames were shifted
        Transform leftFrame = transform.Find("ShedDoor_FrameLeft");
        Transform rightFrame = transform.Find("ShedDoor_FrameRight");
        if (leftFrame != null && rightFrame != null)
        {
            Vector3 frameMidLocal = (leftFrame.localPosition + rightFrame.localPosition) * 0.5f;
            if (Mathf.Abs(frameMidLocal.z) > 0.15f || Mathf.Abs(frameMidLocal.x) > 0.15f)
            {
                Vector3 localShift = new Vector3(frameMidLocal.x, 0f, frameMidLocal.z);
                Vector3 worldShift = transform.TransformVector(localShift);
                transform.position += worldShift;
                foreach (Transform child in transform)
                {
                    if (child != null)
                    {
                        child.position -= worldShift;
                    }
                }
            }
        }

        // 2. Align ShedDoor_Pivot onto ShedDoor_LeafMain's Z plane so the hinge stays attached to the jamb
        if (doorPivot != null && doorPivot != transform)
        {
            Transform leaf = doorPivot.Find("ShedDoor_LeafMain");
            if (leaf != null && Mathf.Abs(leaf.localPosition.z) > 0.15f)
            {
                Vector3 pivotWorldShift = doorPivot.TransformVector(new Vector3(0f, 0f, leaf.localPosition.z));
                doorPivot.position += pivotWorldShift;
                foreach (Transform child in doorPivot)
                {
                    if (child != null)
                    {
                        child.position -= pivotWorldShift;
                    }
                }
            }
        }
    }

    private Vector3 ClampCameraInsideWalls(Vector3 origin, Vector3 desiredPos, Transform playerTf)
    {
        Vector3 delta = desiredPos - origin;
        float dist = delta.magnitude;
        if (dist < 0.05f) return desiredPos;

        RaycastHit[] hits = Physics.SphereCastAll(origin, 0.16f, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = dist;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger) continue;
            if (playerTf != null && c.transform.IsChildOf(playerTf)) continue;
            if (doorPivot != null && c.transform.IsChildOf(doorPivot)) continue;
            if (hits[i].distance > 0.05f && hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
            }
        }

        if (bestDist < dist)
        {
            return origin + (delta / dist) * Mathf.Max(0.45f, bestDist - 0.08f);
        }
        return desiredPos;
    }

    private void CaptureAndHideGameplayUiForCutscene(
        BasicBehaviour playerBehav,
        MoveBehaviour moveBehav,
        ThirdPersonOrbitCamBasic orbitCam,
        Rigidbody playerRb,
        Animator playerAnim)
    {
        hiddenHudPanels.Clear();
        cachedPlayerBehav = playerBehav;
        cachedMoveBehav = moveBehav;
        cachedOrbitCam = orbitCam;
        cachedPlayerRb = playerRb;
        cachedPlayerAnim = playerAnim;
        savedPlayerAnimRootMotion = playerAnim != null && playerAnim.applyRootMotion;
        hasSavedCutsceneState = true;

        if (DeadweightHUD.Instance != null)
        {
            Transform hudTf = DeadweightHUD.Instance.transform;
            string[] panelNames = { "StatusPanel", "ObjectivePanel", "BagPanel" };
            for (int i = 0; i < panelNames.Length; i++)
            {
                Transform p = hudTf.Find(panelNames[i]);
                if (p != null)
                {
                    hiddenHudPanels.Add((p.gameObject, p.gameObject.activeSelf));
                    p.gameObject.SetActive(false);
                }
            }
            if (DeadweightHUD.Instance.activeItemRoot != null)
            {
                hiddenHudPanels.Add((DeadweightHUD.Instance.activeItemRoot, DeadweightHUD.Instance.activeItemRoot.activeSelf));
                DeadweightHUD.Instance.activeItemRoot.SetActive(false);
            }
            if (DeadweightHUD.Instance.ammoPanelRoot != null)
            {
                hiddenHudPanels.Add((DeadweightHUD.Instance.ammoPanelRoot, DeadweightHUD.Instance.ammoPanelRoot.activeSelf));
                DeadweightHUD.Instance.ammoPanelRoot.SetActive(false);
            }
            if (DeadweightHUD.Instance.controlsQuickStripRoot != null)
            {
                hiddenHudPanels.Add((DeadweightHUD.Instance.controlsQuickStripRoot, DeadweightHUD.Instance.controlsQuickStripRoot.activeSelf));
                DeadweightHUD.Instance.controlsQuickStripRoot.SetActive(false);
            }
        }

        cachedHotbar = FindAnyObjectByType<HotbarManager>();
        if (cachedHotbar != null)
        {
            savedHotbarEnabled = cachedHotbar.enabled;
            cachedHotbar.enabled = false;
            SetHotbarUiVisible(cachedHotbar, false);

            savedEquippedInstance = cachedHotbar.CurrentEquippedInstance;
            if (savedEquippedInstance != null)
            {
                savedEquippedActive = savedEquippedInstance.activeSelf;
                savedEquippedInstance.SetActive(false);
            }
        }
    }

    private void RestoreCutsceneStateIfSaved(bool restoreControlAndCamera)
    {
        if (!hasSavedCutsceneState) return;
        hasSavedCutsceneState = false;

        for (int i = 0; i < hiddenHudPanels.Count; i++)
        {
            var entry = hiddenHudPanels[i];
            if (entry.go != null)
            {
                entry.go.SetActive(entry.wasActive);
            }
        }
        hiddenHudPanels.Clear();

        if (cachedHotbar != null)
        {
            cachedHotbar.enabled = savedHotbarEnabled;
            SetHotbarUiVisible(cachedHotbar, true);
            if (savedEquippedInstance != null)
            {
                savedEquippedInstance.SetActive(savedEquippedActive);
            }
            cachedHotbar = null;
            savedEquippedInstance = null;
        }

        if (cachedPlayerAnim != null)
        {
            cachedPlayerAnim.applyRootMotion = savedPlayerAnimRootMotion;
        }

        if (restoreControlAndCamera)
        {
            if (cachedPlayerRb != null)
            {
                cachedPlayerRb.isKinematic = false;
                cachedPlayerRb.useGravity = true;
            }
            if (cachedMoveBehav != null) cachedMoveBehav.enabled = true;
            if (cachedPlayerBehav != null) cachedPlayerBehav.enabled = true;
            if (cachedOrbitCam != null) cachedOrbitCam.enabled = true;
        }
    }

    private static void SetHotbarUiVisible(HotbarManager hotbar, bool visible)
    {
        if (hotbar == null) return;
        if (hotbar.slotRects != null)
        {
            foreach (RectTransform rt in hotbar.slotRects)
            {
                if (rt != null) rt.gameObject.SetActive(visible);
            }
        }
        if (hotbar.selectionIndicator != null)
        {
            hotbar.selectionIndicator.gameObject.SetActive(visible);
        }
    }

    /// <summary>
    /// Seals the basement doorframe, threshold/entry floor, and surrounding shed walls at runtime
    /// with solid non-trigger BoxColliders so the player can never clip through seams or fall under the terrain.
    /// </summary>
    private void EnsureDoorframeAndPerimeterSealed()
    {
        // 1. Seal doorframe jambs & lintel on this door root
        Transform leftFrame = transform.Find("ShedDoor_FrameLeft");
        Transform rightFrame = transform.Find("ShedDoor_FrameRight");
        Transform topFrame = transform.Find("ShedDoor_FrameTop");
        EnsureSolidBoxCollider(leftFrame);
        EnsureSolidBoxCollider(rightFrame);
        EnsureSolidBoxCollider(topFrame);

        // 2. Seal surrounding shed walls, foundation plinths, threshold, and entry pad on parent shed
        if (transform.parent != null)
        {
            Transform shed = transform.parent;
            EnsureSolidBoxCollider(shed.Find("Shed_DoorThreshold"), zeroFriction: false);
            EnsureSolidBoxCollider(shed.Find("Shed_EntrySlatePad"), zeroFriction: false);
            foreach (Transform child in shed)
            {
                if (child == null) continue;
                string n = child.name;
                if (n.StartsWith("Shed_Wall_"))
                {
                    // Zero-friction vertical shed walls extended flush to ground so player slides smoothly and never snags
                    EnsureSolidBoxCollider(child, zeroFriction: true);
                    BoxCollider wallBc = child.GetComponent<BoxCollider>();
                    if (wallBc != null && !n.Contains("Header") && wallBc.center.y > -0.05f)
                    {
                        wallBc.center = new Vector3(wallBc.center.x, wallBc.center.y - 0.14f, wallBc.center.z);
                        wallBc.size = new Vector3(wallBc.size.x, wallBc.size.y + 0.28f, wallBc.size.z);
                    }
                }
                else if (n.StartsWith("Shed_Plinth_"))
                {
                    // Keep ankle-level protruding plinths non-snagging (the flush vertical walls above handle blocking)
                    Collider plinthCol = child.GetComponent<Collider>();
                    if (plinthCol != null) plinthCol.enabled = false;
                }
            }
        }

        // Measure actual doorframe opening midpoint, width, and height so the closed seal is always flush with the doorway
        float sealWidth = 1.45f;
        float sealHeight = 2.50f;
        Vector3 frameMidLocal = Vector3.zero;
        if (leftFrame != null && rightFrame != null)
        {
            frameMidLocal = (leftFrame.localPosition + rightFrame.localPosition) * 0.5f;
            sealWidth = Mathf.Max(1.25f, Vector3.Distance(leftFrame.localPosition, rightFrame.localPosition) + 0.18f);
        }
        if (topFrame != null)
        {
            sealHeight = Mathf.Max(2.30f, topFrame.localPosition.y + 0.15f);
        }

        // 3. Create a snug, solid doorway blocker flush inside the doorframe while closed (never protruding into the yard)
        Transform existingSeal = transform.Find("Doorway_ClosedSealCollider");
        if (existingSeal != null)
        {
            closedSealCollider = existingSeal.GetComponent<BoxCollider>();
        }
        if (closedSealCollider == null)
        {
            GameObject sealGo = new GameObject("Doorway_ClosedSealCollider");
            sealGo.transform.SetParent(transform, false);
            sealGo.transform.localPosition = Vector3.zero;
            sealGo.transform.localRotation = Quaternion.identity;
            sealGo.transform.localScale = Vector3.one;

            closedSealCollider = sealGo.AddComponent<BoxCollider>();
            closedSealCollider.isTrigger = false;
        }
        closedSealCollider.center = new Vector3(frameMidLocal.x, sealHeight * 0.5f - 0.12f, frameMidLocal.z);
        closedSealCollider.size = new Vector3(sealWidth, sealHeight + 0.24f, 0.26f);

        // 4. Create a solid floor seal right beneath the doorway threshold so no terrain cutout gap exists
        Transform existingFloorSeal = transform.Find("Doorway_FloorSealCollider");
        BoxCollider floorBc = existingFloorSeal != null ? existingFloorSeal.GetComponent<BoxCollider>() : null;
        if (floorBc == null)
        {
            GameObject floorSeal = new GameObject("Doorway_FloorSealCollider");
            floorSeal.transform.SetParent(transform, false);
            floorSeal.transform.localPosition = Vector3.zero;
            floorSeal.transform.localRotation = Quaternion.identity;
            floorSeal.transform.localScale = Vector3.one;

            floorBc = floorSeal.AddComponent<BoxCollider>();
            floorBc.isTrigger = false;
        }
        floorBc.center = new Vector3(frameMidLocal.x, -0.14f, frameMidLocal.z + 0.35f);
        floorBc.size = new Vector3(2.6f, 0.28f, 2.4f);
    }

    /// <summary>
    /// Places a solid, ground-matched patch over any carved ground stairwell opening while the
    /// basement door is closed so the ground beside the shed is never see-through or open to the void.
    /// Hidden automatically when the door opens for the ending descent cutscene.
    /// </summary>
    private void EnsureExteriorGroundCutoutPatched()
    {
        if (exteriorGroundCutoutPatch != null)
        {
            exteriorGroundCutoutPatch.SetActive(!isOpen);
            return;
        }

        BasementStairwellCutoutData cutout = transform.root.GetComponent<BasementStairwellCutoutData>()
                                             ?? FindAnyObjectByType<BasementStairwellCutoutData>();

        // Find the carved ground mesh renderer so our patch matches the exact ground material & height
        Material groundMat = null;
        float groundTopY = cutout != null ? cutout.groundY : transform.position.y - 0.01f;
        foreach (MeshFilter mf in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            string meshName = mf.sharedMesh.name;
            if (!string.IsNullOrEmpty(meshName) && meshName.StartsWith("Carved_"))
            {
                Renderer r = mf.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null)
                {
                    groundMat = r.sharedMaterial;
                    groundTopY = r.bounds.max.y;
                    break;
                }
            }
        }

        // Compute world bounds to patch strictly over the interior stairwell opening from live Basement3D_Root
        float minX, maxX, minZ, maxZ;
        Transform liveBasement = FindLiveBasementRoot();
        if (liveBasement != null)
        {
            Vector3 c0 = liveBasement.TransformPoint(new Vector3(-18.64f, 7.80f, 4.01f));
            Vector3 c1 = liveBasement.TransformPoint(new Vector3(-22.64f, 7.80f, 4.01f));
            Vector3 c2 = liveBasement.TransformPoint(new Vector3(-18.64f, 7.80f, -3.64f));
            Vector3 c3 = liveBasement.TransformPoint(new Vector3(-22.64f, 7.80f, -3.64f));

            minX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x)) - 0.06f;
            maxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x)) + 0.06f;
            minZ = Mathf.Min(Mathf.Min(c0.z, c1.z), Mathf.Min(c2.z, c3.z)) - 0.06f;
            maxZ = Mathf.Max(Mathf.Max(c0.z, c1.z), Mathf.Max(c2.z, c3.z)) + 0.06f;
        }
        else if (cutout != null && (cutout.holeMaxX - cutout.holeMinX) > 0.2f && (cutout.holeMaxZ - cutout.holeMinZ) > 0.2f)
        {
            minX = cutout.holeMinX - 0.06f;
            maxX = cutout.holeMaxX + 0.06f;
            minZ = cutout.holeMinZ - 0.06f;
            maxZ = cutout.holeMaxZ + 0.06f;
        }
        else
        {
            // Fallback inside the shed footprint behind the door if no cutout data component exists
            Vector3 p = transform.position;
            minX = p.x - 1.2f;
            maxX = p.x + 1.2f;
            minZ = p.z - 5.8f;
            maxZ = p.z - 1.2f;
        }

        float sizeX = Mathf.Max(1.0f, maxX - minX);
        float sizeZ = Mathf.Max(1.0f, maxZ - minZ);
        const float thickness = 0.24f;

        GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
        patch.name = "Basement_CutoutGroundPatch";
        patch.transform.position = new Vector3((minX + maxX) * 0.5f, groundTopY - thickness * 0.5f + 0.006f, (minZ + maxZ) * 0.5f);
        patch.transform.rotation = Quaternion.identity;
        patch.transform.localScale = new Vector3(sizeX, thickness, sizeZ);

        Renderer patchRenderer = patch.GetComponent<Renderer>();
        if (patchRenderer != null)
        {
            if (groundMat != null)
            {
                patchRenderer.sharedMaterial = groundMat;
            }
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material fallback = new Material(sh);
                fallback.color = new Color(0.14f, 0.15f, 0.16f, 1f);
                patchRenderer.sharedMaterial = fallback;
            }
            patchRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        Collider col = patch.GetComponent<Collider>();
        if (col != null) col.isTrigger = false;

        exteriorGroundCutoutPatch = patch;
        exteriorGroundCutoutPatch.SetActive(!isOpen);
    }

#if UNITY_6000_0_OR_NEWER
    private static PhysicsMaterial cachedSmoothWallMat;
#else
    private static PhysicMaterial cachedSmoothWallMat;
#endif

    private static void EnsureSolidBoxCollider(Transform target, bool zeroFriction = false)
    {
        if (target == null) return;
        Collider col = target.GetComponent<Collider>();
        if (col == null)
        {
            col = target.gameObject.AddComponent<BoxCollider>();
        }
        col.isTrigger = false;
        col.enabled = true;

        if (zeroFriction)
        {
            if (cachedSmoothWallMat == null)
            {
#if UNITY_6000_0_OR_NEWER
                cachedSmoothWallMat = new PhysicsMaterial("ShedSmoothWall_ZeroFriction")
                {
                    staticFriction = 0f,
                    dynamicFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
#else
                cachedSmoothWallMat = new PhysicMaterial("ShedSmoothWall_ZeroFriction")
                {
                    staticFriction = 0f,
                    dynamicFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicMaterialCombine.Minimum,
                    bounceCombine = PhysicMaterialCombine.Minimum
                };
#endif
            }
            col.sharedMaterial = cachedSmoothWallMat;
        }
    }

    private void CacheLeafColliders()
    {
        leafColliders.Clear();
        if (doorPivot != null)
        {
            foreach (Collider c in doorPivot.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.isTrigger || c.gameObject == gameObject) continue;
                leafColliders.Add(c);
            }
        }
        if (closedSealCollider != null && !leafColliders.Contains(closedSealCollider))
        {
            leafColliders.Add(closedSealCollider);
        }
    }

    private void SetLeafCollidersEnabled(bool enabled)
    {
        for (int i = 0; i < leafColliders.Count; i++)
        {
            if (leafColliders[i] != null)
            {
                leafColliders[i].enabled = enabled;
            }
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
        if (other == null || other.isTrigger) return false;
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }

    private bool basementVisualsPolished;

    /// <summary>
    /// Runtime polish for existing baked scenes:
    /// 1. Eliminates Z-fighting on the basement lower-stairwell ceiling cap.
    /// 2. Upgrades the blank basement keepsake photo frames with painted sepia family portraits
    ///    and refines the wool coat & teddy bear so the keepsake reveal feels warm and authentic.
    /// </summary>
    private void PolishBasementStairAndKeepsakesVisuals()
    {
        if (basementVisualsPolished) return;
        basementVisualsPolished = true;

        // 1. Hide/lift coplanar Shed_LowerStairCeilingCap that Z-fights with the pink brick ceiling slab
        Transform annexRoot = transform.parent;
        if (annexRoot != null)
        {
            Transform cap = annexRoot.Find("Shed_LowerStairCeilingCap");
            if (cap != null)
            {
                cap.gameObject.SetActive(false);
            }
        }

        if (keepsakeDisplayRoot == null) return;

        // 2. Paint warm sepia family portraits onto Keepsake_PhotoArt1 & Keepsake_PhotoArt2
        Texture2D familyPortraitTex = GenerateSepiaFamilyPortraitTexture(128, 128, harborScene: false);
        Texture2D harborPortraitTex = GenerateSepiaFamilyPortraitTexture(128, 128, harborScene: true);
        Texture2D woolFabricTex = GenerateWoolCoatTexture(64, 64);

        foreach (Transform child in keepsakeDisplayRoot.GetComponentsInChildren<Transform>(true))
        {
            if (child == null) continue;
            Renderer r = child.GetComponent<Renderer>();
            if (r == null) continue;

            if (child.name == "Keepsake_PhotoArt1" || child.name == "Keepsake_PhotoArt2")
            {
                Material m = r.material;
                Texture2D tex = child.name == "Keepsake_PhotoArt1" ? familyPortraitTex : harborPortraitTex;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
            }
            else if (child.name.StartsWith("Keepsake_WifeCoat"))
            {
                Material m = r.material;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", woolFabricTex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", woolFabricTex);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.52f, 0.14f, 0.17f, 1f));
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            }
            else if (child.name == "Keepsake_TeddyHead")
            {
                // Add tiny button eyes & ears to the teddy bear so it clearly reads as a child's plush toy
                if (child.Find("TeddyEarL") == null)
                {
                    AddTeddyDetail(child, "TeddyEarL", new Vector3(-0.36f, 0.44f, 0f), new Vector3(0.32f, 0.32f, 0.25f), new Color(0.48f, 0.30f, 0.18f));
                    AddTeddyDetail(child, "TeddyEarR", new Vector3( 0.36f, 0.44f, 0f), new Vector3(0.32f, 0.32f, 0.25f), new Color(0.48f, 0.30f, 0.18f));
                    AddTeddyDetail(child, "TeddyEyeL", new Vector3(-0.22f, 0.12f, 0.48f), new Vector3(0.14f, 0.14f, 0.10f), new Color(0.06f, 0.05f, 0.05f));
                    AddTeddyDetail(child, "TeddyEyeR", new Vector3( 0.22f, 0.12f, 0.48f), new Vector3(0.14f, 0.14f, 0.10f), new Color(0.06f, 0.05f, 0.05f));
                    AddTeddyDetail(child, "TeddySnout", new Vector3(0f, -0.08f, 0.50f), new Vector3(0.36f, 0.26f, 0.22f), new Color(0.68f, 0.52f, 0.36f));
                }
            }
        }
    }

    private static void AddTeddyDetail(Transform parent, string name, Vector3 localPos, Vector3 localScale, Color col)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        part.name = name;
        Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;
        Renderer pr = part.GetComponent<Renderer>();
        if (pr != null)
        {
            Material m = pr.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        }
    }

    private static Texture2D GenerateSepiaFamilyPortraitTexture(int w, int h, bool harborScene)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color paper = new Color(0.84f, 0.75f, 0.60f, 1f);
        Color darkInk = new Color(0.24f, 0.17f, 0.12f, 1f);
        Color midInk = new Color(0.48f, 0.36f, 0.25f, 1f);
        Color skySepia = new Color(0.76f, 0.67f, 0.52f, 1f);

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / (w - 1);
                // Warm sepia vignette + mat border
                bool border = nx < 0.07f || nx > 0.93f || ny < 0.07f || ny > 0.93f;
                if (border)
                {
                    tex.SetPixel(x, y, new Color(0.92f, 0.88f, 0.80f, 1f));
                    continue;
                }

                float vig = 1f - Mathf.Clamp01(Vector2.Distance(new Vector2(nx, ny), new Vector2(0.5f, 0.5f)) * 0.85f);
                Color c = Color.Lerp(midInk, ny > 0.45f ? skySepia : paper, 0.55f + vig * 0.45f);

                if (harborScene)
                {
                    // Calm horizon + sunlit harbor water + family walking together
                    if (ny < 0.42f) c = Color.Lerp(c, midInk, 0.32f);
                    if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.72f, 0.72f)) < 0.08f) c = new Color(0.96f, 0.88f, 0.70f, 1f);
                }

                // Warm family silhouettes (Father, Mother, & One Child standing side by side)
                bool inFigure =
                    InPersonSilhouette(nx, ny, 0.34f, 0.18f, 0.11f, 0.50f) ||
                    InPersonSilhouette(nx, ny, 0.54f, 0.18f, 0.10f, 0.46f) ||
                    InPersonSilhouette(nx, ny, 0.70f, 0.18f, 0.08f, 0.31f);

                if (inFigure) c = Color.Lerp(darkInk, c, 0.18f);
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply(false, false);
        return tex;
    }

    private static bool InPersonSilhouette(float nx, float ny, float cx, float baseY, float halfW, float height)
    {
        float headY = baseY + height * 0.84f;
        float headR = halfW * 0.56f;
        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(cx, headY)) <= headR) return true;
        if (ny >= baseY && ny <= baseY + height * 0.74f && Mathf.Abs(nx - cx) <= halfW * (0.72f + (1f - (ny - baseY) / height) * 0.28f)) return true;
        return false;
    }

    private static Texture2D GenerateWoolCoatTexture(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float weave = ((x + y) % 4 == 0 ? 0.08f : 0f) + (Mathf.PerlinNoise(x * 0.25f, y * 0.25f) - 0.5f) * 0.12f;
                Color c = new Color(
                    Mathf.Clamp01(0.86f + weave),
                    Mathf.Clamp01(0.82f + weave),
                    Mathf.Clamp01(0.82f + weave),
                    1f);
                tex.SetPixel(x, y, c);
            }
        }
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.Apply(false, false);
        return tex;
    }
}
