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
    public string endingSummary = "Inside the basement were never bodies—only your wife's coat, your children's toys, and framed memories you couldn't bear to lose.\n\nStanding at their grave with fresh flowers in hand, you finally forgive yourself and smile at them.";

    private readonly List<Collider> leafColliders = new List<Collider>();
    private bool isUnlocked;
    private bool isOpen;
    private bool playerInRange;
    private bool endingTriggered;
    private Coroutine activeCutsceneRoutine;
    private Quaternion closedRotation;
    private Quaternion openRotation;

    public bool IsUnlocked => isUnlocked;
    public bool IsCutscenePlaying => activeCutsceneRoutine != null;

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
    /// Stops any active basement cutscene and resets the door state for developer preview replay.
    /// </summary>
    public void ResetForDevPreview(bool unlocked)
    {
        if (activeCutsceneRoutine != null)
        {
            StopCoroutine(activeCutsceneRoutine);
            activeCutsceneRoutine = null;
        }

        isOpen = false;
        endingTriggered = false;
        isUnlocked = unlocked;

        if (doorPivot != null)
        {
            doorPivot.localRotation = closedRotation;
        }
        SetLeafCollidersEnabled(true);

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

        // Native Basement.fbx coordinates matching BasementAnnexBuilder's layout
        Vector3 liveTopOfStairs  = basementRoot.TransformPoint(new Vector3(-16.64f, 7.80f, -3.39f));
        Vector3 liveMidLanding   = basementRoot.TransformPoint(new Vector3(-16.64f, 3.91f,  2.01f));
        Vector3 liveLowerStart   = basementRoot.TransformPoint(new Vector3(-18.45f, 3.91f,  2.01f));
        Vector3 liveBottomStairs = basementRoot.TransformPoint(new Vector3(-14.40f, 0.00f,  2.01f));
        Vector3 liveHallStand    = basementRoot.TransformPoint(new Vector3(-10.50f, 0.00f,  0.20f));
        Vector3 liveKeepsakePos  = basementRoot.TransformPoint(new Vector3( -6.20f, 0.00f,  0.00f));

        // Top landing outward direction (from mid-landing back through top-of-stairs out the shed doorway)
        Vector3 stairOutDir = liveTopOfStairs - liveMidLanding;
        stairOutDir.y = 0f;
        if (stairOutDir.sqrMagnitude < 0.001f) stairOutDir = -basementRoot.forward;
        stairOutDir.y = 0f;
        if (stairOutDir.sqrMagnitude < 0.001f) stairOutDir = Vector3.forward;
        stairOutDir.Normalize();

        float baseScale = Mathf.Clamp(basementRoot.lossyScale.y, 0.25f, 2.0f);
        Vector3 liveDoorThreshold = liveTopOfStairs + stairOutDir * (2.69f * baseScale + 0.55f);
        liveDoorThreshold.y = liveTopOfStairs.y;

        // If this BasementDoor itself is close to the top landing, snap threshold to the real door X/Z
        Vector3 doorPos = transform.position;
        Vector3 doorFlatDelta = new Vector3(doorPos.x - liveDoorThreshold.x, 0f, doorPos.z - liveDoorThreshold.z);
        if (doorFlatDelta.magnitude < 3.5f)
        {
            liveDoorThreshold = new Vector3(doorPos.x, liveTopOfStairs.y, doorPos.z) + stairOutDir * 0.55f;
        }

        // Check if descent waypoints are missing or have drifted away from the moved Basement3D_Root
        bool waypointsMissing = descentWaypoints == null || descentWaypoints.Length < 6;
        bool waypointsDrifted = !waypointsMissing && (
            descentWaypoints[0] == null || descentWaypoints[4] == null || descentWaypoints[5] == null ||
            Vector3.Distance(descentWaypoints[4].position, liveBottomStairs) > 0.55f ||
            Vector3.Distance(descentWaypoints[0].position, liveDoorThreshold) > 0.85f);

        if (waypointsMissing || waypointsDrifted)
        {
            if (waypointsMissing)
            {
                GameObject wpRoot = new GameObject("Basement_CutsceneWaypoints_Live");
                wpRoot.transform.SetParent(basementRoot.parent != null ? basementRoot.parent : transform.root, true);
                descentWaypoints = new Transform[6];
                string[] wpNames =
                {
                    "WP_0_DoorThreshold", "WP_1_TopOfStairs", "WP_2_MidLanding",
                    "WP_3_LowerStepsStart", "WP_4_BasementEntry", "WP_5_MemorialLook"
                };
                for (int i = 0; i < 6; i++)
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
                liveMidLanding,
                liveLowerStart,
                liveBottomStairs,
                liveHallStand
            };
            for (int i = 0; i < 6; i++)
            {
                if (descentWaypoints[i] != null)
                {
                    descentWaypoints[i].position = liveTargets[i];
                }
            }
        }

        // If the family keepsake memorial (and its focus/camera markers) drifted away from Basement3D_Root, re-anchor it
        if (keepsakeDisplayRoot != null)
        {
            float keepsakeDrift = Vector3.Distance(keepsakeDisplayRoot.transform.position, liveKeepsakePos);
            if (keepsakeDrift > 0.55f)
            {
                // Original build placed Basement3D_Root at yaw 180 deg and keepsakes at yaw 0 deg
                float deltaYaw = Mathf.DeltaAngle(180f, basementRoot.eulerAngles.y);
                keepsakeDisplayRoot.transform.SetPositionAndRotation(liveKeepsakePos, Quaternion.Euler(0f, deltaYaw, 0f));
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
    }

    private IEnumerator OpenBasementCutsceneRoutine()
    {
        isOpen = true;
        endingTriggered = true;
        DeadweightHUD.Instance?.HidePrompt();

        if (padlockVisual != null) padlockVisual.SetActive(false);
        if (keepsakeDisplayRoot != null) keepsakeDisplayRoot.SetActive(true);
        if (basementRevealLight != null)
        {
            basementRevealLight.color = new Color(1f, 0.84f, 0.54f);
            basementRevealLight.enabled = true;
        }

        SetLeafCollidersEnabled(false);

        if (audioSource != null && unlockCreakClip != null)
        {
            audioSource.PlayOneShot(unlockCreakClip);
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

        // Ensure exterior ground collision is ignored before walking down the stairs
        BasementVolume baseVol = FindAnyObjectByType<BasementVolume>();
        if (baseVol != null && playerTf != null)
        {
            baseVol.ForceIgnoreGroundForPlayer(playerTf);
        }

        // Disable player movement & orbit camera during the scripted cutscene
        if (moveBehav != null) moveBehav.enabled = false;
        if (playerBehav != null) playerBehav.enabled = false;
        if (orbitCam != null) orbitCam.enabled = false;

        bool prevRootMotion = false;
        if (playerAnim != null)
        {
            prevRootMotion = playerAnim.applyRootMotion;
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
            Vector3 doorCamTargetPos = wp0.position - (targetStartRot * Vector3.forward) * 2.2f + Vector3.up * 1.95f + (targetStartRot * Vector3.right) * 0.45f;
            Quaternion doorCamTargetRot = Quaternion.LookRotation((wp1.position + Vector3.up * 0.9f) - doorCamTargetPos);

            float openDur = 1.4f;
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

            // ── Phase 2: Player walks slowly step-by-step down the concrete stairs ──
            for (int i = 0; i < descentWaypoints.Length - 1; i++)
            {
                if (descentWaypoints[i] == null || descentWaypoints[i + 1] == null) continue;

                Vector3 a = descentWaypoints[i].position;
                Vector3 b = descentWaypoints[i + 1].position;
                float dist = Vector3.Distance(a, b);
                float segDur = Mathf.Max(0.6f, dist / Mathf.Max(0.45f, slowWalkSpeed));

                if (i == 1)
                {
                    DeadweightHUD.Instance?.ShowNotification("Step by step, the fog in your memory lifts...", 3.0f);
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

                    playerTf.position = Vector3.Lerp(a, b, u);
                    playerTf.rotation = Quaternion.Slerp(playerTf.rotation, walkRot, Time.deltaTime * 4.5f);

                    if (playerAnim != null)
                    {
                        playerAnim.SetFloat("Speed", 0.28f);
                        playerAnim.SetBool("Grounded", true);
                    }

                    if (mainCam != null)
                    {
                        // Smooth over-the-shoulder stairwell tracking camera that stays cleanly inside the stairwell walls
                        Vector3 behind = -(walkRot * Vector3.forward);
                        Vector3 side = walkRot * Vector3.right;
                        Vector3 desiredCamPos = playerTf.position + behind * 1.45f + Vector3.up * 1.65f + side * 0.22f;
                        Vector3 lookPoint = playerTf.position + (walkRot * Vector3.forward) * 1.8f + Vector3.up * 1.05f;

                        // On the final step into the basement hall, swing focus toward the family keepsakes
                        if (i >= descentWaypoints.Length - 2 && keepsakeFocusPoints != null && keepsakeFocusPoints.Length > 0 && keepsakeFocusPoints[0] != null)
                        {
                            lookPoint = Vector3.Lerp(lookPoint, keepsakeFocusPoints[0].position, u);
                        }

                        mainCam.transform.position = Vector3.Lerp(mainCam.transform.position, desiredCamPos, Time.deltaTime * 3.5f);
                        Quaternion targetLook = Quaternion.LookRotation((lookPoint - mainCam.transform.position).normalized);
                        mainCam.transform.rotation = Quaternion.Slerp(mainCam.transform.rotation, targetLook, Time.deltaTime * 3.8f);
                    }

                    yield return null;
                }
            }

            // Player arrives inside the basement hall and stops to look at their family's belongings
            if (playerAnim != null)
            {
                playerAnim.SetFloat("Speed", 0f);
            }

            // ── Phase 3: Emotional camera pan across the late wife & children's belongings ──
            string[] revealLines =
            {
                "Her coat, still hanging where she left it... the framed photos you couldn't bear to look at...",
                "Your children's painted wooden boat, their blocks, their drawings—kept safe down here in the dark...",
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
                        ? keepsakeDisplayRoot.transform.TransformDirection(new Vector3(1.6f, 0.85f, 0.8f))
                        : new Vector3(1.6f, 0.85f, 0.8f);
                    Vector3 toPos = (keepsakeCameraPoints != null && k < keepsakeCameraPoints.Length && keepsakeCameraPoints[k] != null)
                        ? keepsakeCameraPoints[k].position
                        : focus.position + fallbackOffset;
                    Quaternion toRot = Quaternion.LookRotation((focus.position - toPos).normalized);

                    float panDur = 3.1f;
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

        // Restore root motion flag cleanly in case scene continues
        if (playerAnim != null) playerAnim.applyRootMotion = prevRootMotion;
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

    private void CacheLeafColliders()
    {
        leafColliders.Clear();
        if (doorPivot == null) return;
        foreach (Collider c in doorPivot.GetComponentsInChildren<Collider>(true))
        {
            if (c == null || c.isTrigger || c.gameObject == gameObject) continue;
            leafColliders.Add(c);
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
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
