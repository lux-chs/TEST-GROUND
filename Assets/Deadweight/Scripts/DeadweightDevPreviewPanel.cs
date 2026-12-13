using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Developer-only runtime Animation & Scene Preview Panel + 360° Free Cam.
/// Compiled ONLY in Unity Editor and Development Builds (stripped from Release builds).
///
/// Hotkeys:
///   [F9]  Toggle Developer Preview Panel
///   [F10] Toggle Developer Free Cam (360° fly around to inspect animations)
///   [F11] Park Free Cam at current angle & return WASD control to the player
/// </summary>
public class DeadweightDevPreviewPanel : MonoBehaviour
{
    public static DeadweightDevPreviewPanel Instance { get; private set; }

    public enum PreviewScenario
    {
        WakeUpInBed,
        SleepThenWakeUp,
        PierFishing,
        BoatSailingAndDock,
        DeepWaterBoatFishing,
        SwimmingNearPier,
        DrowningPastBuoy,
        RifleAndTestEnemy,
        RifleAndTestRobber,
        HarborNpcs,
        CabinBasement,
        ResetToPierHealthy,
        CutsceneOpeningIntro,
        CutsceneBossTruth,
        CutsceneBasementDoorUnlocked,
        CutsceneBasementDescent,
        CutsceneGraveEpilogue,
        CutsceneEnding2PillsLie,
        CutsceneEnding3ConsumedByDeep,
        CutsceneUnlockRifle,
        CutsceneUnlockSanityPills,
        CutsceneUnlockBoatSpotlight,
        CutsceneUnlockGearUpgrade,
        CutsceneMythicCatchShowcase,
        CutsceneLeviathanAmbush,
        CutsceneJumpscareDay2,
        CutsceneJumpscareKillShadow,
        CutsceneJumpscareKillRobber,
        CutsceneJumpscareKillBoss
    }

    [Header("Free Cam Settings")]
    public float freeCamBaseSpeed = 6.5f;
    public float freeCamLookSensitivity = 2.6f;

    private GameObject canvasRoot;
    private GameObject panelRoot;
    private CanvasGroup panelCanvasGroup;
    private GameObject miniBadgeRoot;
    private TextMeshProUGUI statusLabel;
    private TextMeshProUGUI freeCamButtonLabel;
    private TextMeshProUGUI parkCamButtonLabel;
    private TextMeshProUGUI timeScaleLabel;
    private GameObject cutscenesListRoot;
    private GameObject animationsListRoot;
    private GameObject botCheatListRoot;
    private Image cutscenesTabBg;
    private Image animationsTabBg;
    private Image botCheatTabBg;
    private ScrollRect scenarioScrollRect;

    // Bot / Cheat tab live controls
    private TextMeshProUGUI botStatusLabel;
    private TextMeshProUGUI botFullGameBtnLabel;
    private Image botFullGameBtnImg;
    private TextMeshProUGUI botAutoFireBtnLabel;
    private Image botAutoFireBtnImg;
    private TextMeshProUGUI botAutoMoveBtnLabel;
    private Image botAutoMoveBtnImg;
    private TextMeshProUGUI botGodModeBtnLabel;
    private Image botGodModeBtnImg;
    private TextMeshProUGUI botHouseHideBtnLabel;
    private Image botHouseHideBtnImg;
    private TextMeshProUGUI botEnding1Label;
    private Image botEnding1Img;
    private TextMeshProUGUI botEnding2Label;
    private Image botEnding2Img;
    private TextMeshProUGUI botEnding3Label;
    private Image botEnding3Img;

    private enum CategoryTab
    {
        Cutscenes,
        Animations,
        BotCheat
    }

    private bool isPanelOpen;
    private bool hiddenDuringCutscene;
    private bool isFreeCamActive;
    private bool isFreeCamParked; // True = camera stays frozen at angle while player moves
    private bool hasManualFreeCamPlacement;
    private float devTimeScale = 1f;
    private Vector3 freeCamWorldPos;
    private Quaternion freeCamWorldRot = Quaternion.identity;
    private float camYaw;
    private float camPitch;
    private int mythicPreviewCycleIndex;
    private PreviewScenario lastScenario = PreviewScenario.WakeUpInBed;

    private BasicBehaviour cachedPlayerBehaviour;
    private MoveBehaviour cachedMoveBehaviour;
    private AimBehaviourBasic cachedAimBehaviour;
    private ThirdPersonOrbitCamBasic cachedOrbitCam;
    private bool savedPlayerBehaviourEnabled;
    private bool savedMoveBehaviourEnabled;
    private bool savedAimBehaviourEnabled;
    private bool playerInputSuppressedForFly;

    public bool IsPanelOpen => isPanelOpen;
    public bool IsFreeCamActive => isFreeCamActive;
    public bool IsFreeCamParked => isFreeCamParked;
    public float DevTimeScale => devTimeScale;
    public PreviewScenario LastScenario => lastScenario;

    // ---- Password-gated access (Settings > DEVELOPER PANEL) ----
    private const string DevPassword = "YURI";
    private bool openOnStart;
    private bool hasStarted;

    /// <summary>True once the correct password has been entered this session.</summary>
    public static bool IsUnlocked { get; private set; }

    /// <summary>Checks the developer password and unlocks the panel for this session if correct.</summary>
    public static bool TryUnlock(string password)
    {
        if (password != null && password.Trim() == DevPassword)
        {
            IsUnlocked = true;
        }
        return IsUnlocked;
    }

    /// <summary>Opens the Developer Panel (only after a successful TryUnlock). Creates it if missing.</summary>
    public static void OpenUnlockedPanel()
    {
        if (!IsUnlocked) return;

        DeadweightDevPreviewPanel dev = Instance != null ? Instance : FindAnyObjectByType<DeadweightDevPreviewPanel>();
        if (dev == null)
        {
            dev = new GameObject("DeadweightDevPreviewPanel").AddComponent<DeadweightDevPreviewPanel>();
        }

        if (dev.hasStarted) dev.SetPanelOpen(true);
        else dev.openOnStart = true;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        BuildDevOverlayUI();
        hasStarted = true;
        SetPanelOpen(openOnStart && IsUnlocked);
        openOnStart = false;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        BlackwaterInputGuard.IsDevFreeCamActive = false;
        BlackwaterInputGuard.IsDevFreeCamFlying = false;
        if (canvasRoot != null) Destroy(canvasRoot);
    }

    private void Update()
    {
        // Temporarily hide the Dev Panel while a cinematic cutscene plays, then automatically show it again afterward.
        // The panel ONLY actually closes when the user explicitly clicks the CLOSE button.
        bool cutscenePlaying = IsCinematicCutscenePlaying();
        if (isPanelOpen && cutscenePlaying)
        {
            if (!hiddenDuringCutscene)
            {
                hiddenDuringCutscene = true;
                ApplyPanelVisibility(visible: false);
            }
            return;
        }
        else if (hiddenDuringCutscene)
        {
            hiddenDuringCutscene = false;
            if (isPanelOpen)
            {
                ApplyPanelVisibility(visible: true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                UpdateLiveStatusReadout();
            }
        }

        // Free Cam hotkeys ONLY work while the Developer Panel is open & visible
        if (isPanelOpen)
        {
            if (Input.GetKeyDown(KeyCode.F10))
            {
                ToggleFreeCam();
            }

            if (isFreeCamActive && Input.GetKeyDown(KeyCode.F11))
            {
                ToggleParkFreeCam();
            }
        }
        else if (isFreeCamActive)
        {
            // Safety: Free Cam is strictly revoked whenever the Dev Panel is closed
            SetFreeCamActive(false);
        }

        if (isPanelOpen && isFreeCamActive)
        {
            UpdateFreeCamera();
        }

        if (isPanelOpen)
        {
            UpdateLiveStatusReadout();
        }
    }

    private bool IsCinematicCutscenePlaying()
    {
        if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying) return true;
        if (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlayingCutscene) return true;
        if (GraveEpilogueCutscene.Instance != null
            && GraveEpilogueCutscene.Instance.IsPlaying
            && !GraveEpilogueCutscene.Instance.IsEndingCardVisible) return true;
        if (LeviathanAmbushCutscene.Instance != null && LeviathanAmbushCutscene.Instance.IsPlaying) return true;
        if (ItemUnlockCutscene.Instance != null && ItemUnlockCutscene.Instance.IsPlaying) return true;
        if (BasementDoor.IsAnyCutscenePlaying) return true;
        if (EnemyKillSequence.IsPlaying || Day2ScreenJumpscare.IsPlaying) return true;
        if (BlackwaterInputGuard.IsCameraTransitionActive) return true;
        return false;
    }

    private void ApplyPanelVisibility(bool visible)
    {
        if (panelRoot == null) return;
        if (panelCanvasGroup == null)
        {
            panelCanvasGroup = panelRoot.GetComponent<CanvasGroup>();
            if (panelCanvasGroup == null) panelCanvasGroup = panelRoot.AddComponent<CanvasGroup>();
        }
        panelCanvasGroup.alpha = visible ? 1f : 0f;
        panelCanvasGroup.blocksRaycasts = visible;
        panelCanvasGroup.interactable = visible;
    }

    private void LateUpdate()
    {
        // Strictly lock Main Camera at the developer's placed Free Cam transform (never follows player)
        if (isPanelOpen && !hiddenDuringCutscene && isFreeCamActive)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                if (cachedOrbitCam == null) cachedOrbitCam = cam.GetComponent<ThirdPersonOrbitCamBasic>();
                if (cachedOrbitCam != null && cachedOrbitCam.enabled) cachedOrbitCam.enabled = false;
                cam.transform.SetPositionAndRotation(freeCamWorldPos, freeCamWorldRot);
            }
        }
    }

    public void SetPanelOpen(bool open)
    {
        isPanelOpen = open;
        hiddenDuringCutscene = open && IsCinematicCutscenePlaying();
        if (panelRoot != null)
        {
            panelRoot.SetActive(open);
            ApplyPanelVisibility(open && !hiddenDuringCutscene);
        }
        if (miniBadgeRoot != null) miniBadgeRoot.SetActive(false); // On-screen dev button is hidden; access via Settings only

        if (open)
        {
            if (!hiddenDuringCutscene)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                UpdateLiveStatusReadout();
            }
        }
        else
        {
            // Closing the Developer Panel immediately revokes Free Cam & slow-mo and returns to normal gameplay
            if (isFreeCamActive)
            {
                SetFreeCamActive(false);
            }
            if (!Mathf.Approximately(devTimeScale, 1f))
            {
                SetDevTimeScale(1f);
            }
            hasManualFreeCamPlacement = false;

            if (!BlackwaterInputGuard.IsUiBlockingGameplay)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    public void ToggleFreeCam()
    {
        if (!isPanelOpen)
        {
            SetPanelOpen(true);
        }
        SetFreeCamActive(!isFreeCamActive);
    }

    public void SetFreeCamActive(bool active)
    {
        if (active && !isPanelOpen)
        {
            // Free Cam is strictly tied to the open Developer Panel
            SetPanelOpen(true);
        }

        if (isFreeCamActive == active) return;
        isFreeCamActive = active;
        isFreeCamParked = false;
        BlackwaterInputGuard.IsDevFreeCamActive = active;

        Camera cam = Camera.main;
        if (cam != null)
        {
            cachedOrbitCam = cam.GetComponent<ThirdPersonOrbitCamBasic>();
            if (active)
            {
                if (cachedOrbitCam != null) cachedOrbitCam.enabled = false;
                freeCamWorldPos = cam.transform.position;
                freeCamWorldRot = cam.transform.rotation;
                Vector3 e = freeCamWorldRot.eulerAngles;
                camYaw = e.y;
                camPitch = e.x > 180f ? e.x - 360f : e.x;
                SetPlayerFlySuppression(true);
            }
            else
            {
                hasManualFreeCamPlacement = false;
                SetPlayerFlySuppression(false);
                bool aboardDriving = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsDrivingBoat;
                if (cachedOrbitCam != null && !aboardDriving)
                {
                    cachedOrbitCam.enabled = true;
                }
                if (!isPanelOpen && !BlackwaterInputGuard.IsUiBlockingGameplay)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }
        else
        {
            SetPlayerFlySuppression(active);
        }

        RefreshFreeCamButtonLabels();
    }

    public void ToggleParkFreeCam()
    {
        if (!isPanelOpen) return;
        if (!isFreeCamActive)
        {
            SetFreeCamActive(true);
            return;
        }

        isFreeCamParked = !isFreeCamParked;
        SetPlayerFlySuppression(!isFreeCamParked);
        RefreshFreeCamButtonLabels();
    }

    public void FocusFreeCamOnPlayer(Vector3? customOffset = null)
    {
        if (!isPanelOpen) SetPanelOpen(true);
        if (!isFreeCamActive)
        {
            SetFreeCamActive(true);
        }

        Camera cam = Camera.main;
        Transform player = FindPlayerTransform();
        if (cam == null || player == null) return;

        Vector3 targetPoint = player.position + Vector3.up * 1.15f;
        Vector3 offset = customOffset ?? (player.forward * 2.5f + player.right * 1.15f + Vector3.up * 0.65f);
        Vector3 desiredPos = targetPoint + offset;
        Vector3 toCam = desiredPos - targetPoint;
        float dist = toCam.magnitude;
        if (dist > 0.35f)
        {
            RaycastHit[] hits = Physics.RaycastAll(targetPoint, toCam / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            float nearest = dist;
            foreach (RaycastHit h in hits)
            {
                if (h.collider == null || h.collider.transform.IsChildOf(player)) continue;
                if (h.distance < nearest) nearest = h.distance;
            }
            if (nearest < dist)
            {
                desiredPos = targetPoint + (toCam / dist) * Mathf.Max(0.85f, nearest - 0.25f);
            }
        }
        freeCamWorldPos = desiredPos;
        freeCamWorldRot = Quaternion.LookRotation((targetPoint - freeCamWorldPos).normalized, Vector3.up);
        cam.transform.SetPositionAndRotation(freeCamWorldPos, freeCamWorldRot);

        Vector3 e = freeCamWorldRot.eulerAngles;
        camYaw = e.y;
        camPitch = e.x > 180f ? e.x - 360f : e.x;
        hasManualFreeCamPlacement = false;
    }

    public void SetDevTimeScale(float scale)
    {
        devTimeScale = Mathf.Clamp(scale, 0f, 2f);
        Time.timeScale = devTimeScale;
        if (timeScaleLabel != null)
        {
            timeScaleLabel.text = devTimeScale <= 0.001f ? "SPEED: PAUSED (0x)" : $"SPEED: {devTimeScale:0.00}x";
        }
    }

    public void ReplayLastScenario()
    {
        JumpToScenario(lastScenario);
    }

    public void JumpToScenario(PreviewScenario scenario)
    {
        lastScenario = scenario;
        PrepareWorldForDevJump();

        Transform player = FindPlayerTransform();
        if (player == null) return;

        HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        InsanityManager insanity = InsanityManager.Instance != null ? InsanityManager.Instance : FindAnyObjectByType<InsanityManager>();
        PlayerWaterSwimming swim = player.GetComponent<PlayerWaterSwimming>();

        // Ensure boat is disembarked before teleporting on-foot scenarios
        bool wantsBoat = scenario == PreviewScenario.BoatSailingAndDock || scenario == PreviewScenario.DeepWaterBoatFishing;
        if (!wantsBoat && boat != null && boat.IsPlayerAboard)
        {
            boat.DisembarkBoat();
        }

        switch (scenario)
        {
            case PreviewScenario.WakeUpInBed:
                if (insanity != null)
                {
                    insanity.TriggerWakeUpForDay(insanity.currentDay);
                }
                InsanityManager.ComputeBedAnchor(out _, out _, out Vector3 wakeOutDir, out _, out _);
                Vector3 wakeCamRight = Vector3.Cross(Vector3.up, wakeOutDir).normalized;
                EnableDevFreeCamAroundPlayer(wakeOutDir * 2.15f + wakeCamRight * 1.05f + Vector3.up * 0.85f, parkCam: false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Playing: Wake Up in Bed (LayDown -> StandUp). Hold [RMB]+WASD to orbit!", 3.2f);
                break;

            case PreviewScenario.SleepThenWakeUp:
                if (insanity != null)
                {
                    insanity.PreviewSleepAndWakeSequence();
                }
                InsanityManager.ComputeBedAnchor(out _, out _, out Vector3 sleepOutDir, out _, out _);
                Vector3 sleepCamRight = Vector3.Cross(Vector3.up, sleepOutDir).normalized;
                EnableDevFreeCamAroundPlayer(sleepOutDir * 2.25f + sleepCamRight * 1.15f + Vector3.up * 0.90f, parkCam: false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Playing: Sleep -> Wake Up (LayDown -> StandUp).", 3.5f);
                break;

            case PreviewScenario.PierFishing:
                TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 13.4f), Vector3.forward);
                if (hotbar != null) hotbar.SelectSlot(1);
                EnableDevFreeCamAroundPlayer(new Vector3(1.85f, 0.85f, 1.65f), parkCam: true);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Pier Fishing ready! Cam parked — Hold [LMB] to test cast/reel, or [F11] to fly cam.", 3.5f);
                break;

            case PreviewScenario.BoatSailingAndDock:
                if (boat != null)
                {
                    boat.TeleportBoat(new Vector3(4.4f, -0.10f, 12.8f), 90f);
                    if (!boat.IsPlayerAboard) boat.BoardBoat();
                }
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Boat Sailing & Dock Collision ready! Use [WASD] to test rudder & pier collision.", 3.2f);
                break;

            case PreviewScenario.DeepWaterBoatFishing:
                if (boat != null)
                {
                    float buoyZ = BlackwaterWaterPhysics.GetDeepWaterBuoyZ();
                    boat.TeleportBoat(new Vector3(3.5f, -0.10f, buoyZ - 4.0f), 90f);
                    if (!boat.IsPlayerAboard) boat.BoardBoat();
                    if (hotbar != null) hotbar.SelectSlot(1);
                }
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Deep Water Boat Fishing! Hold [LMB] to cast near the red buoy.", 3.2f);
                break;

            case PreviewScenario.SwimmingNearPier:
                TeleportPlayerSafely(player, new Vector3(-3.6f, -0.65f, 15.0f), Vector3.forward, skipGroundSnap: true);
                if (swim != null && !swim.enabled) swim.enabled = true;
                EnableDevFreeCamAroundPlayer(new Vector3(2.8f, 1.45f, -1.8f), parkCam: true);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Swimming Preview! Cam parked — [WASD] Swim / Tread Water, [Space] near pier to climb out, [F11] fly cam.", 3.8f);
                break;

            case PreviewScenario.DrowningPastBuoy:
                float drownZ = BlackwaterWaterPhysics.GetDeepWaterBuoyZ() + 2.5f;
                TeleportPlayerSafely(player, new Vector3(0f, -0.75f, drownZ), Vector3.forward, skipGroundSnap: true);
                EnableDevFreeCamAroundPlayer(new Vector3(3.0f, 1.65f, -2.4f), parkCam: false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Past the Red Buoy! Observing deep-water undertow & drowning sequence.", 3.5f);
                break;

            case PreviewScenario.RifleAndTestEnemy:
                TeleportPlayerSafely(player, new Vector3(0f, 0.08f, -1.5f), Vector3.forward);
                BlackwaterLoopManager.Instance?.UnlockGunFromStory(playCutscene: false);
                if (hotbar != null) hotbar.SelectSlot(2);
                {
                    EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
                    if (spawner != null) spawner.SpawnShadowEnemy(new Vector3(0f, 0.08f, 6.2f));
                }
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Rifle equipped + Drowned Shadow spawned! Hold [RMB] to ADS, [LMB] to fire, [R] reload.", 3.4f);
                break;

            case PreviewScenario.RifleAndTestRobber:
                TeleportPlayerSafely(player, new Vector3(0f, 0.08f, -1.5f), Vector3.forward);
                BlackwaterLoopManager.Instance?.UnlockGunFromStory(playCutscene: false);
                if (hotbar != null) hotbar.SelectSlot(2);
                {
                    EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
                    if (spawner != null) spawner.SpawnRobberEnemy(new Vector3(0f, 0.08f, 6.2f));
                }
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Rifle equipped + Cabin Intruder (Robber) spawned! Hold [RMB] to ADS, [LMB] to fire.", 3.4f);
                break;

            case PreviewScenario.HarborNpcs:
                TeleportPlayerSafely(player, new Vector3(0f, 0.08f, 3.0f), Vector3.right);
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Harbor Plaza — Barnaby, Rusty Pete & Sister Mara nearby.", 2.6f);
                break;

            case PreviewScenario.CabinBasement:
                Vector3 basementDest = new Vector3(-14f, -4.3f, -18f);
                Vector3 basementForward = Vector3.left;
                BasementDoor devBasementDoor = FindAnyObjectByType<BasementDoor>();
                if (devBasementDoor != null)
                {
                    devBasementDoor.RefreshCutsceneAnchorsForCurrentTransform();
                }
                GameObject spawnMarker = GameObject.Find("Basement_SpawnPoint");
                if (spawnMarker != null)
                {
                    basementDest = spawnMarker.transform.position;
                    basementForward = spawnMarker.transform.forward;
                }
                else
                {
                    BasementPortal[] portals = FindObjectsByType<BasementPortal>();
                    foreach (BasementPortal p in portals)
                    {
                        if (p != null && p.destinationPoint != null && p.destinationPoint.position.y < -1.0f)
                        {
                            basementDest = p.destinationPoint.position;
                            break;
                        }
                    }
                }
                BasementVolume baseVol = FindAnyObjectByType<BasementVolume>();
                if (baseVol != null && player != null)
                {
                    baseVol.ForceIgnoreGroundForPlayer(player.transform);
                }
                TeleportPlayerSafely(player, basementDest, basementForward);
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Teleported to 3D Cabin Basement.", 2.6f);
                break;

            case PreviewScenario.ResetToPierHealthy:
                TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 10.5f), Vector3.forward);
                SetFreeCamActive(false);
                DeadweightHUD.Instance?.ShowNotification("[DEV] Reset player (100% HP & Sanity) on Wooden Pier.", 2.4f);
                break;

            case PreviewScenario.CutsceneOpeningIntro:
                SetFreeCamActive(false);
                if (BlackwaterIntroUI.Instance != null)
                {
                    BlackwaterIntroUI.Instance.PlayIntroSequence(() =>
                    {
                        DeadweightHUD.Instance?.ShowNotification("[DEV] Opening Intro Cutscene finished.", 2.5f);
                    });
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("[DEV] BlackwaterIntroUI not found in scene.", 2.5f);
                }
                break;

            case PreviewScenario.CutsceneBossTruth:
                TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 10.5f), Vector3.forward);
                SetFreeCamActive(false);
                BossEnemy boss = FindAnyObjectByType<BossEnemy>();
                if (boss == null)
                {
                    GameObject bossPrefab = InsanityManager.Instance != null && InsanityManager.Instance.bossPrefab != null
                        ? InsanityManager.Instance.bossPrefab
                        : Resources.Load<GameObject>("Deadweight/Wife_Boss");
                    GameObject bossObj;
                    if (bossPrefab != null)
                    {
                        bossObj = Instantiate(bossPrefab, new Vector3(0f, 0.56f, 15.0f), Quaternion.Euler(0f, 180f, 0f));
                        bossObj.name = "DevPreview_WifeBoss";
                    }
                    else
                    {
                        bossObj = new GameObject("DevPreview_WifeBoss");
                        bossObj.transform.position = new Vector3(0f, 0.56f, 15.0f);
                        bossObj.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                        visual.name = "BossVisual";
                        visual.transform.SetParent(bossObj.transform, false);
                        visual.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                        Destroy(visual.GetComponent<Collider>());
                    }
                    boss = bossObj.GetComponent<BossEnemy>();
                    if (boss == null) boss = bossObj.AddComponent<BossEnemy>();
                }
                if (CutsceneDialogueManager.Instance != null)
                {
                    CutsceneDialogueManager.Instance.StartTruthCutscene(boss);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("[DEV] CutsceneDialogueManager not found in scene.", 2.5f);
                }
                break;

            case PreviewScenario.CutsceneBasementDoorUnlocked:
                BasementDoor shedDoor = FindAnyObjectByType<BasementDoor>();
                SetFreeCamActive(false);
                if (shedDoor != null)
                {
                    shedDoor.ResetForDevPreview(unlocked: true);
                    shedDoor.GetApproachPointAndFacing(out Vector3 approachPos, out Vector3 approachLook);
                    TeleportPlayerSafely(player, approachPos, approachLook);
                    DeadweightHUD.Instance?.ShowNotification("[DEV] Basement Shed Door UNLOCKED — walk up and press [E] to watch the descent cutscene!", 3.8f);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("[DEV] BasementDoor not found in scene.", 2.5f);
                }
                break;

            case PreviewScenario.CutsceneBasementDescent:
                BasementDoor descentDoor = FindAnyObjectByType<BasementDoor>();
                SetFreeCamActive(false);
                if (descentDoor != null)
                {
                    descentDoor.PlayCutsceneFromDevPreview();
                }
                else
                {
                    DeadweightHUD.Instance?.ShowNotification("[DEV] BasementDoor not found in scene.", 2.5f);
                }
                break;

            case PreviewScenario.CutsceneGraveEpilogue:
                BasementDoor epilogueDoor = FindAnyObjectByType<BasementDoor>();
                SetFreeCamActive(false);
                Transform graveCam = epilogueDoor != null ? epilogueDoor.graveCameraViewPoint : null;
                if (graveCam == null)
                {
                    GameObject graveRoot = GameObject.Find("Grave_Epilogue_Placeholder");
                    if (graveRoot != null) graveCam = graveRoot.transform.Find("GraveCameraView");
                }
                string endTitle = epilogueDoor != null ? epilogueDoor.endingTitle : "ENDING 1: CLEAR WATERS — FLOWERS AT THEIR GRAVE";
                string endSummary = epilogueDoor != null ? epilogueDoor.endingSummary : "Standing at their grave with fresh flowers in hand, you finally forgive yourself and smile at them.";
                if (GameFlowManager.Instance != null)
                {
                    GameFlowManager.Instance.TriggerGraveEnding(endTitle, endSummary, graveCam);
                }
                else
                {
                    DeadweightHUD.Instance?.ShowEndScreen(endTitle, endSummary);
                }
                break;

            case PreviewScenario.CutsceneEnding2PillsLie:
                SetFreeCamActive(false);
                if (BlackwaterLoopManager.Instance != null)
                {
                    BlackwaterLoopManager.Instance.TriggerEnding2_ThePillsLie();
                }
                else
                {
                    GameFlowManager.Instance?.TriggerPillsLieEnding("ENDING 2: THE PILL'S LIE", null);
                }
                break;

            case PreviewScenario.CutsceneEnding3ConsumedByDeep:
                SetFreeCamActive(false);
                if (BlackwaterLoopManager.Instance != null)
                {
                    BlackwaterLoopManager.Instance.TriggerEnding3_OneOfTheDeep();
                }
                else
                {
                    GameFlowManager.Instance?.TriggerConsumedByTheDeepEnding("ENDING 3: CONSUMED BY THE DEEP", null);
                }
                break;

            case PreviewScenario.CutsceneUnlockRifle:
                {
                    Transform pete = FindHarborNpcTransform(HarborNPC.NPCRole.RustyPete_Gunsmith);
                    TeleportNearNpc(player, pete, new Vector3(-34.0f, 0.08f, 1.5f));
                    SetFreeCamActive(false);
                    BlackwaterLoopManager.Instance?.UnlockGunFromStory(pete, playCutscene: false);
                    ItemUnlockCutscene.PlayRifleUnlock(pete);
                }
                break;

            case PreviewScenario.CutsceneUnlockSanityPills:
                {
                    Transform barnaby = FindHarborNpcTransform(HarborNPC.NPCRole.Barnaby_Shopkeeper);
                    TeleportNearNpc(player, barnaby, new Vector3(22.0f, 0.08f, -2.5f));
                    SetFreeCamActive(false);
                    BlackwaterLoopManager.Instance?.UnlockPillsFromStory(barnaby, playCutscene: false);
                    ItemUnlockCutscene.PlaySanityPillsUnlock(barnaby);
                }
                break;

            case PreviewScenario.CutsceneUnlockBoatSpotlight:
                {
                    Transform mara = FindHarborNpcTransform(HarborNPC.NPCRole.SisterMara_Lighthouse);
                    TeleportNearNpc(player, mara, new Vector3(44.0f, 0.08f, 2.0f));
                    SetFreeCamActive(false);
                    BlackwaterLoopManager.Instance?.UnlockSpotlightFromStory(mara, playCutscene: false);
                    ItemUnlockCutscene.PlaySpotlightUnlock(mara, onMidIgnite: () =>
                    {
                        BoatController.ActiveBoat?.RefreshSpotlightVisuals();
                    });
                }
                break;

            case PreviewScenario.CutsceneUnlockGearUpgrade:
                TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 10.5f), Vector3.forward);
                SetFreeCamActive(false);
                ItemUnlockCutscene.PlayGearUpgradeUnlock(
                    "Fiberglass Rod",
                    "Faster bites, +18% reel power & 12% less line tension.",
                    ItemUnlockCutscene.ShowcasePropKind.FishingRod);
                break;

            case PreviewScenario.CutsceneMythicCatchShowcase:
                {
                    TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 13.4f), Vector3.forward);
                    SetFreeCamActive(false);
                    string[] mythicIds = { "Glowfin", "CrystalCarp", "Mistcat", "Leviathan" };
                    string pickId = mythicIds[mythicPreviewCycleIndex % mythicIds.Length];
                    mythicPreviewCycleIndex++;
                    DeepLureFishCatalog.FishSpeciesDef spec = DeepLureFishCatalog.FindSpecies(pickId);
                    float previewWeight = spec != null ? spec.MidWeightKg * 1.15f : 120f;
                    LeviathanAmbushCutscene.PlayMythicCatchCutscene(player, new Vector3(0f, -0.15f, 21.5f), spec, previewWeight);
                }
                break;

            case PreviewScenario.CutsceneLeviathanAmbush:
                TeleportPlayerSafely(player, new Vector3(0f, 0.56f, 13.4f), Vector3.forward);
                SetFreeCamActive(false);
                LeviathanAmbushCutscene.PlayAmbush(player, new Vector3(0f, -0.15f, 23.0f), 840.0f);
                break;

            case PreviewScenario.CutsceneJumpscareDay2:
                SetFreeCamActive(false);
                Day2ScreenJumpscare.Trigger(0.62f, "[DEV] Day 2 Jumpscare Flash preview.", 1.25f);
                break;

            case PreviewScenario.CutsceneJumpscareKillShadow:
                PreviewKillJumpscare(player, "Deadweight/Shadow_Enemy", Day2ScreenJumpscare.JumpscareFace.Shadow, "Drowned Shadow");
                break;

            case PreviewScenario.CutsceneJumpscareKillRobber:
                PreviewKillJumpscare(player, "Deadweight/Robber_Enemy", Day2ScreenJumpscare.JumpscareFace.Robber, "Cabin Robber");
                break;

            case PreviewScenario.CutsceneJumpscareKillBoss:
                PreviewKillJumpscare(player, "Deadweight/Wife_Boss", Day2ScreenJumpscare.JumpscareFace.Boss, "The Drowning Echo (Boss)");
                break;
        }
    }

    private void PreviewKillJumpscare(Transform player, string resourcePath, Day2ScreenJumpscare.JumpscareFace faceType, string label)
    {
        TeleportPlayerSafely(player, new Vector3(0f, 0.08f, -1.5f), Vector3.forward);
        SetFreeCamActive(false);

        Vector3 spawnPos = player != null
            ? player.position + player.forward * 2.1f
            : new Vector3(0f, 0.08f, 0.6f);
        Quaternion spawnRot = player != null
            ? Quaternion.LookRotation((player.position - spawnPos).normalized, Vector3.up)
            : Quaternion.Euler(0f, 180f, 0f);

        GameObject prefab = Resources.Load<GameObject>(resourcePath);
        if (prefab == null)
        {
            Day2ScreenJumpscare.TriggerFace(faceType, 0.65f, $"[DEV] {label} Jumpscare preview.", 1.30f, true);
            return;
        }

        GameObject tempAttacker = Instantiate(prefab, spawnPos, spawnRot);
        // Disable combat AI on temporary preview attacker so it never damages the player during preview
        foreach (ShadowEnemy se in tempAttacker.GetComponentsInChildren<ShadowEnemy>(true)) se.enabled = false;
        foreach (BossEnemy be in tempAttacker.GetComponentsInChildren<BossEnemy>(true)) be.enabled = false;
        Animator killerAnim = tempAttacker.GetComponentInChildren<Animator>(true);

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbit = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        float savedFov = cam != null ? cam.fieldOfView : 60f;

        EnemyKillSequence.TryPlayKillSequence(
            tempAttacker.transform,
            killerAnim,
            faceType,
            () =>
            {
                if (tempAttacker != null) Destroy(tempAttacker);
                if (cam != null) cam.fieldOfView = savedFov;
                if (orbit != null && !IsFreeCamActive) orbit.enabled = true;
                DeadweightHUD.Instance?.HideBossBar();
                DeadweightHUD.Instance?.ShowNotification($"[DEV] {label} Kill Jumpscare preview complete.", 2.6f);
            });
    }

    private static Transform FindHarborNpcTransform(HarborNPC.NPCRole role)
    {
        HarborNPC[] npcs = FindObjectsByType<HarborNPC>(FindObjectsInactive.Include);
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] != null && npcs[i].role == role) return npcs[i].transform;
        }
        return null;
    }

    private void TeleportNearNpc(Transform player, Transform npc, Vector3 fallbackPos)
    {
        if (npc != null)
        {
            Vector3 fwd = npc.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 standPos = npc.position + fwd * 2.4f;
            standPos.y = npc.position.y + 0.08f;
            TeleportPlayerSafely(player, standPos, -fwd);
        }
        else
        {
            TeleportPlayerSafely(player, fallbackPos, Vector3.forward);
        }
    }

    private void PrepareWorldForDevJump()
    {
        SetDevTimeScale(1f);

        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen)
        {
            DeadweightMenuLobby.Instance.ForceDismissMenuForDevPreview();
        }
        else
        {
            GameFlowManager.Instance?.ForceEnterGameplayImmediate();
        }

        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
        {
            DeadweightInventoryUI.Instance.Close();
        }
        if (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen)
        {
            PlayerInventoryUI.Instance.Close();
        }

        // Cleanly stop any in-progress BasementDoor or Grave Epilogue cutscene and restore player physics/camera before jumping
        if (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying)
        {
            GraveEpilogueCutscene.Instance.ForceStopForDevPreview();
        }
        BasementDoor activeDoor = FindAnyObjectByType<BasementDoor>();
        if (activeDoor != null && activeDoor.IsCutscenePlaying)
        {
            activeDoor.ResetForDevPreview(unlocked: activeDoor.IsUnlocked);
        }

        Transform pTf = FindPlayerTransform();
        if (pTf != null)
        {
            Rigidbody pRb = pTf.GetComponent<Rigidbody>();
            if (pRb != null)
            {
                pRb.isKinematic = false;
                pRb.useGravity = true;
            }
            Animator pAnim = pTf.GetComponent<Animator>();
            if (pAnim == null) pAnim = pTf.GetComponentInChildren<Animator>();
            if (pAnim != null) pAnim.applyRootMotion = true;
            BasicBehaviour pBb = pTf.GetComponent<BasicBehaviour>();
            if (pBb != null) pBb.enabled = true;
            MoveBehaviour pMb = pTf.GetComponent<MoveBehaviour>();
            if (pMb != null) pMb.enabled = true;
        }
        if (Camera.main != null)
        {
            ThirdPersonOrbitCamBasic orbit = Camera.main.GetComponent<ThirdPersonOrbitCamBasic>();
            if (orbit != null && !isFreeCamActive) orbit.enabled = true;
        }

        Transform player = FindPlayerTransform();
        if (player != null)
        {
            PlayerHealth hp = player.GetComponent<PlayerHealth>();
            if (hp != null) hp.ReviveForDevPreview();
        }

        if (BlackwaterLoopManager.Instance != null)
        {
            BlackwaterLoopManager.Instance.RestoreSanity(100f);
        }
    }

    private void EnableDevFreeCamAroundPlayer(Vector3 worldOffset, bool parkCam)
    {
        if (!isPanelOpen) SetPanelOpen(true);

        Transform player = FindPlayerTransform();
        bool keepExistingPlacement = isFreeCamActive
                                     && hasManualFreeCamPlacement
                                     && player != null
                                     && Vector3.Distance(freeCamWorldPos, player.position) < 14f;

        if (!isFreeCamActive)
        {
            SetFreeCamActive(true);
        }

        if (!keepExistingPlacement)
        {
            FocusFreeCamOnPlayer(worldOffset);
        }

        isFreeCamParked = parkCam;
        SetPlayerFlySuppression(!parkCam);
        RefreshFreeCamButtonLabels();
    }

    private void TeleportPlayerSafely(Transform player, Vector3 targetPos, Vector3 faceDir, bool skipGroundSnap = false)
    {
        if (player == null) return;

        if (!skipGroundSnap && Physics.Raycast(targetPos + Vector3.up * 2.0f, Vector3.down, out RaycastHit hit, 5.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            targetPos.y = hit.point.y + 0.05f;
        }

        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = !skipGroundSnap;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = targetPos;
        }

        player.position = targetPos;
        if (faceDir.sqrMagnitude > 0.001f)
        {
            player.rotation = Quaternion.LookRotation(faceDir.normalized, Vector3.up);
            BasicBehaviour bb = player.GetComponent<BasicBehaviour>();
            if (bb != null) bb.SetLastDirection(faceDir.normalized);
        }
        Physics.SyncTransforms();
    }

    private void UpdateFreeCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        float dt = Time.unscaledDeltaTime;

        // Scroll wheel tunes Free Cam speed when flying (and not hovering panel)
        if (!isFreeCamParked && Input.GetMouseButton(1))
        {
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                freeCamBaseSpeed = Mathf.Clamp(freeCamBaseSpeed + scroll * 1.2f, 1.0f, 35f);
            }
        }

        // Hold RMB to rotate Free Cam 360 degrees (works in both Flying and Parked mode!)
        if (Input.GetMouseButton(1))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            float mx = Input.GetAxisRaw("Mouse X");
            float my = Input.GetAxisRaw("Mouse Y");
            if (Mathf.Abs(mx) > 0.0001f || Mathf.Abs(my) > 0.0001f)
            {
                camYaw += mx * freeCamLookSensitivity;
                camPitch -= my * freeCamLookSensitivity;
                camPitch = Mathf.Clamp(camPitch, -88f, 88f);
                freeCamWorldRot = Quaternion.Euler(camPitch, camYaw, 0f);
                hasManualFreeCamPlacement = true;
            }
        }
        else if (isPanelOpen || !isFreeCamParked)
        {
            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        if (!isFreeCamParked)
        {
            // WASD + E/Q (or Space/Ctrl) free 3D flight
            Vector3 move = Vector3.zero;
            Vector3 camFwd = freeCamWorldRot * Vector3.forward;
            Vector3 camRight = freeCamWorldRot * Vector3.right;
            if (Input.GetKey(KeyCode.W)) move += camFwd;
            if (Input.GetKey(KeyCode.S)) move -= camFwd;
            if (Input.GetKey(KeyCode.D)) move += camRight;
            if (Input.GetKey(KeyCode.A)) move -= camRight;
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space)) move += Vector3.up;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl)) move -= Vector3.up;

            if (move.sqrMagnitude > 0.0001f)
            {
                float speedMult = Input.GetKey(KeyCode.LeftShift) ? 2.8f
                                : Input.GetKey(KeyCode.LeftAlt) ? 0.35f
                                : 1.0f;
                freeCamWorldPos += move.normalized * (freeCamBaseSpeed * speedMult * dt);
                hasManualFreeCamPlacement = true;
            }
        }

        cam.transform.SetPositionAndRotation(freeCamWorldPos, freeCamWorldRot);
    }

    private void SetPlayerFlySuppression(bool suppress)
    {
        BlackwaterInputGuard.IsDevFreeCamFlying = suppress;
        if (playerInputSuppressedForFly == suppress) return;
        playerInputSuppressedForFly = suppress;

        Transform player = FindPlayerTransform();
        if (player == null) return;

        if (cachedPlayerBehaviour == null) cachedPlayerBehaviour = player.GetComponent<BasicBehaviour>();
        if (cachedMoveBehaviour == null) cachedMoveBehaviour = player.GetComponent<MoveBehaviour>();
        if (cachedAimBehaviour == null) cachedAimBehaviour = player.GetComponent<AimBehaviourBasic>();

        if (suppress)
        {
            savedPlayerBehaviourEnabled = cachedPlayerBehaviour != null && cachedPlayerBehaviour.enabled;
            savedMoveBehaviourEnabled = cachedMoveBehaviour != null && cachedMoveBehaviour.enabled;
            savedAimBehaviourEnabled = cachedAimBehaviour != null && cachedAimBehaviour.enabled;

            if (cachedPlayerBehaviour != null) cachedPlayerBehaviour.enabled = false;
            if (cachedMoveBehaviour != null) cachedMoveBehaviour.enabled = false;
            if (cachedAimBehaviour != null) cachedAimBehaviour.enabled = false;
        }
        else
        {
            bool aboard = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
            bool inBed = InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive;
            bool swimming = PlayerWaterSwimming.IsPlayerSwimming;
            if (!aboard && !inBed && !swimming)
            {
                if (cachedPlayerBehaviour != null) cachedPlayerBehaviour.enabled = savedPlayerBehaviourEnabled || true;
                if (cachedMoveBehaviour != null) cachedMoveBehaviour.enabled = savedMoveBehaviourEnabled || true;
                if (cachedAimBehaviour != null) cachedAimBehaviour.enabled = savedAimBehaviourEnabled || true;
            }
        }
    }

    private static Transform FindPlayerTransform()
    {
        BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>(FindObjectsInactive.Include);
        if (bb != null) return bb.transform;
        FishingController fc = FindAnyObjectByType<FishingController>(FindObjectsInactive.Include);
        return fc != null ? fc.transform : null;
    }

    private void UpdateLiveStatusReadout()
    {
        if (statusLabel == null) return;

        Transform player = FindPlayerTransform();
        Animator anim = player != null ? player.GetComponentInChildren<Animator>() : null;
        string stateInfo = "Animator: N/A";
        if (anim != null && anim.isInitialized && anim.layerCount > 0)
        {
            AnimatorStateInfo st = anim.GetCurrentAnimatorStateInfo(0);
            AnimatorClipInfo[] clips = anim.GetCurrentAnimatorClipInfo(0);
            string clipName = clips != null && clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : st.shortNameHash.ToString();
            stateInfo = $"Clip: <b>{clipName}</b> ({(st.normalizedTime % 1f):0.00})";
        }

        string camState = !isFreeCamActive
            ? "Gameplay Cam"
            : (isFreeCamParked ? "<color=#7EE8A8>FREE CAM PARKED (Drive Player)</color>" : "<color=#7AD7F0>FREE CAM FLYING ([RMB]+WASD+EQ)</color>");

        DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.Instance;
        if (bot != null && bot.IsAnyBotModeActive)
        {
            statusLabel.text = $"{stateInfo}\n<color=#7EE8A8>BOT: {bot.CurrentActionStatus}</color>";
        }
        else
        {
            statusLabel.text = $"{stateInfo}\nCam: {camState}";
        }

        RefreshBotCheatUI();
    }

    private void RefreshFreeCamButtonLabels()
    {
        if (freeCamButtonLabel != null)
        {
            freeCamButtonLabel.text = isFreeCamActive ? "EXIT FREE CAM  [F10]" : "ENABLE FREE CAM  [F10]";
        }
        if (parkCamButtonLabel != null)
        {
            parkCamButtonLabel.text = isFreeCamParked ? "FLY CAM  [F11]" : "PARK CAM  [F11]";
        }
    }

    private void BuildDevOverlayUI()
    {
        canvasRoot = new GameObject("Deadweight_DevPreview_Canvas");
        Canvas canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120; // Always above Gameplay HUD & Menus for Dev inspection
        CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRoot.AddComponent<GraphicRaycaster>();

        // Subtle DEV badge in bottom-right above Ammo (only visible in Editor / Dev Builds)
        miniBadgeRoot = new GameObject("DevMiniBadge");
        miniBadgeRoot.transform.SetParent(canvasRoot.transform, false);
        RectTransform badgeRt = miniBadgeRoot.AddComponent<RectTransform>();
        badgeRt.anchorMin = new Vector2(1f, 0f);
        badgeRt.anchorMax = new Vector2(1f, 0f);
        badgeRt.pivot = new Vector2(1f, 0f);
        badgeRt.anchoredPosition = new Vector2(-20f, 80f);
        badgeRt.sizeDelta = new Vector2(248f, 30f);
        Image badgeBg = miniBadgeRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(badgeBg, BlackwaterUITheme.Tooltip ?? BlackwaterUITheme.Panel, new Color(0.45f, 0.34f, 0.56f, 0.85f));
        Button badgeBtn = miniBadgeRoot.AddComponent<Button>();
        badgeBtn.onClick.AddListener(() => SetPanelOpen(true));
        CreateText(miniBadgeRoot.transform, "BadgeTxt", "[DEV] Preview Panel [F9]", 13f, TextAlignmentOptions.Center, new Color(0.92f, 0.86f, 1f));

        // Right-side docked Developer Preview Window (leaves center screen 100% open to watch animations!)
        panelRoot = new GameObject("DevPreviewPanel");
        panelRoot.transform.SetParent(canvasRoot.transform, false);
        RectTransform prt = panelRoot.AddComponent<RectTransform>();
        prt.anchorMin = new Vector2(1f, 0.03f);
        prt.anchorMax = new Vector2(1f, 0.97f);
        prt.pivot = new Vector2(1f, 0.5f);
        prt.anchoredPosition = new Vector2(-14f, 0f);
        prt.sizeDelta = new Vector2(372f, 0f);

        Image bg = panelRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bg, BlackwaterUITheme.Window ?? BlackwaterUITheme.Panel, new Color(0.32f, 0.36f, 0.44f, 0.95f));
        panelCanvasGroup = panelRoot.AddComponent<CanvasGroup>();

        VerticalLayoutGroup rootVlg = panelRoot.AddComponent<VerticalLayoutGroup>();
        rootVlg.padding = new RectOffset(12, 12, 12, 12);
        rootVlg.spacing = 6f;
        rootVlg.childControlWidth = true;
        rootVlg.childControlHeight = true;
        rootVlg.childForceExpandWidth = true;
        rootVlg.childForceExpandHeight = false;

        // Header + Explicit Close button (the ONLY way to close the panel)
        GameObject headerRow = CreateRow(panelRoot.transform, "HeaderRow", 32f, 6f);
        TextMeshProUGUI title = CreateLayoutText(headerRow.transform, "Title", "DEVELOPER PREVIEW", 17f, FontStyles.Bold, new Color(0.96f, 0.88f, 0.64f), 220f, 32f);
        title.alignment = TextAlignmentOptions.Left;
        CreateActionButton(headerRow.transform, "CLOSE", new Color(0.58f, 0.18f, 0.20f, 1f), 96f, 32f, () => SetPanelOpen(false));

        // Live Animator & Camera status readout
        GameObject statusBox = new GameObject("StatusBox");
        statusBox.transform.SetParent(panelRoot.transform, false);
        LayoutElement statusLe = statusBox.AddComponent<LayoutElement>();
        statusLe.preferredHeight = 42f;
        statusLe.minHeight = 42f;
        Image statusBg = statusBox.AddComponent<Image>();
        statusBg.color = new Color(0.05f, 0.07f, 0.10f, 0.90f);
        statusLabel = CreateText(statusBox.transform, "StatusText", "Ready", 13f, TextAlignmentOptions.Left, new Color(0.86f, 0.92f, 0.96f));
        statusLabel.rectTransform.offsetMin = new Vector2(8f, 3f);
        statusLabel.rectTransform.offsetMax = new Vector2(-8f, -3f);

        // FREE CAM SECTION (compact so full scene list fits cleanly below!)
        CreateSectionHeader(panelRoot.transform, "FREE CAMERA  (CLOSING PANEL REVOKES)");
        freeCamButtonLabel = CreateFullButton(panelRoot.transform, "ENABLE FREE CAM  [F10]", new Color(0.18f, 0.42f, 0.56f, 1f), 32f, ToggleFreeCam);

        GameObject camBtnRow = CreateRow(panelRoot.transform, "CamBtnRow", 30f, 6f);
        parkCamButtonLabel = CreateActionButton(camBtnRow.transform, "PARK CAM  [F11]", new Color(0.22f, 0.34f, 0.44f, 1f), 0f, 30f, ToggleParkFreeCam, flex: 1f);
        CreateActionButton(camBtnRow.transform, "FOCUS PLAYER", new Color(0.24f, 0.36f, 0.28f, 1f), 0f, 30f, () => FocusFreeCamOnPlayer(), flex: 1f);

        TextMeshProUGUI camHelp = CreateLayoutText(panelRoot.transform, "CamHelp", "Hold [RMB]+Mouse: Look  |  [WASD]+[E/Q]: Fly  |  [Shift/Alt]: Speed", 11.5f, FontStyles.Normal, new Color(0.72f, 0.80f, 0.86f), 0f, 18f);
        camHelp.alignment = TextAlignmentOptions.Center;

        // PLAYBACK SPEED SECTION
        CreateSectionHeader(panelRoot.transform, "ANIMATION PLAYBACK");
        timeScaleLabel = CreateLayoutText(panelRoot.transform, "SpeedLbl", "SPEED: 1.00x", 12.5f, FontStyles.Bold, new Color(0.90f, 0.92f, 0.95f), 0f, 18f);
        timeScaleLabel.alignment = TextAlignmentOptions.Center;

        GameObject speedRow = CreateRow(panelRoot.transform, "SpeedRow", 28f, 5f);
        CreateActionButton(speedRow.transform, "0x", new Color(0.45f, 0.22f, 0.24f, 1f), 0f, 28f, () => SetDevTimeScale(0f), flex: 1f);
        CreateActionButton(speedRow.transform, "0.25x", new Color(0.22f, 0.30f, 0.40f, 1f), 0f, 28f, () => SetDevTimeScale(0.25f), flex: 1f);
        CreateActionButton(speedRow.transform, "0.5x", new Color(0.22f, 0.30f, 0.40f, 1f), 0f, 28f, () => SetDevTimeScale(0.5f), flex: 1f);
        CreateActionButton(speedRow.transform, "1.0x", new Color(0.20f, 0.42f, 0.30f, 1f), 0f, 28f, () => SetDevTimeScale(1f), flex: 1f);
        CreateFullButton(panelRoot.transform, "REPLAY CURRENT SCENARIO", new Color(0.42f, 0.32f, 0.16f, 1f), 30f, ReplayLastScenario);

        // SEPARATED TABS: [CUTSCENES] vs [ANIMATIONS] vs [BOT / CHEAT]
        GameObject tabRow = CreateRow(panelRoot.transform, "CategoryTabsRow", 34f, 5f);
        cutscenesTabBg = CreateTabButton(tabRow.transform, "CUTSCENES", () => SelectCategoryTab(CategoryTab.Cutscenes));
        animationsTabBg = CreateTabButton(tabRow.transform, "ANIMATIONS", () => SelectCategoryTab(CategoryTab.Animations));
        botCheatTabBg = CreateTabButton(tabRow.transform, "BOT / CHEAT", () => SelectCategoryTab(CategoryTab.BotCheat));

        GameObject scrollObj = new GameObject("ScenarioScroll");
        scrollObj.transform.SetParent(panelRoot.transform, false);
        LayoutElement scrollLe = scrollObj.AddComponent<LayoutElement>();
        scrollLe.flexibleHeight = 1f;
        scrollLe.minHeight = 260f;
        Image scrollBg = scrollObj.AddComponent<Image>();
        scrollBg.color = new Color(0.05f, 0.07f, 0.10f, 0.78f);
        scrollObj.AddComponent<RectMask2D>();
        scenarioScrollRect = scrollObj.AddComponent<ScrollRect>();
        scenarioScrollRect.horizontal = false;
        scenarioScrollRect.vertical = true;
        scenarioScrollRect.scrollSensitivity = 28f;

        GameObject content = new GameObject("Content");
        content.transform.SetParent(scrollObj.transform, false);
        RectTransform crt = content.AddComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;
        VerticalLayoutGroup cvlg = content.AddComponent<VerticalLayoutGroup>();
        cvlg.padding = new RectOffset(6, 6, 6, 6);
        cvlg.spacing = 5f;
        cvlg.childControlWidth = true;
        cvlg.childControlHeight = true;
        cvlg.childForceExpandWidth = true;
        cvlg.childForceExpandHeight = false;
        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scenarioScrollRect.content = crt;

        // Container 1: CUTSCENES TAB
        cutscenesListRoot = CreateTabListContainer(content.transform, "CutscenesList");
        CreateSectionHeader(cutscenesListRoot.transform, "STORY CUTSCENES");
        AddScenarioButtons(cutscenesListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Opening Intro Cinematic (3D)", PreviewScenario.CutsceneOpeningIntro, new Color(0.28f, 0.26f, 0.52f, 1f)),
            ("Post-Boss Backstory Flashback", PreviewScenario.CutsceneBossTruth, new Color(0.48f, 0.20f, 0.38f, 1f)),
            ("Basement Descent & Keepsakes", PreviewScenario.CutsceneBasementDescent, new Color(0.56f, 0.34f, 0.16f, 1f)),
            ("Shed Door Unlocked ([E] to Open)", PreviewScenario.CutsceneBasementDoorUnlocked, new Color(0.48f, 0.30f, 0.18f, 1f)),
        });

        CreateSectionHeader(cutscenesListRoot.transform, "DAY 3 UNLOCK CUTSCENES");
        AddScenarioButtons(cutscenesListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Day 3 Rifle Unlock (Rusty Pete)", PreviewScenario.CutsceneUnlockRifle, new Color(0.54f, 0.24f, 0.20f, 1f)),
            ("Day 3 Sanity Pills (Barnaby)", PreviewScenario.CutsceneUnlockSanityPills, new Color(0.18f, 0.44f, 0.34f, 1f)),
            ("Day 3 Boat Spotlight (Mara)", PreviewScenario.CutsceneUnlockBoatSpotlight, new Color(0.46f, 0.38f, 0.16f, 1f)),
            ("Gear Upgrade Showcase", PreviewScenario.CutsceneUnlockGearUpgrade, new Color(0.24f, 0.38f, 0.52f, 1f)),
        });

        CreateSectionHeader(cutscenesListRoot.transform, "ENDINGS & SPECIAL CUTSCENES");
        AddScenarioButtons(cutscenesListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Ending 1 — Clear Waters (Grave)", PreviewScenario.CutsceneGraveEpilogue, new Color(0.26f, 0.42f, 0.34f, 1f)),
            ("Ending 2 — The Pill's Lie", PreviewScenario.CutsceneEnding2PillsLie, new Color(0.52f, 0.40f, 0.18f, 1f)),
            ("Ending 3 — Consumed by the Deep", PreviewScenario.CutsceneEnding3ConsumedByDeep, new Color(0.46f, 0.16f, 0.20f, 1f)),
            ("Mythic Catch Showcase (Cycles 4)", PreviewScenario.CutsceneMythicCatchShowcase, new Color(0.56f, 0.42f, 0.14f, 1f)),
            ("Easter Egg: Leviathan Ambush", PreviewScenario.CutsceneLeviathanAmbush, new Color(0.62f, 0.22f, 0.12f, 1f)),
        });

        CreateSectionHeader(cutscenesListRoot.transform, "JUMPSCARES & KILL SCENES");
        AddScenarioButtons(cutscenesListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Jumpscare: Day 2 Screen Flash", PreviewScenario.CutsceneJumpscareDay2, new Color(0.54f, 0.16f, 0.22f, 1f)),
            ("Kill Jumpscare: Shadow Enemy", PreviewScenario.CutsceneJumpscareKillShadow, new Color(0.46f, 0.14f, 0.18f, 1f)),
            ("Kill Jumpscare: Cabin Robber", PreviewScenario.CutsceneJumpscareKillRobber, new Color(0.52f, 0.22f, 0.16f, 1f)),
            ("Kill Jumpscare: Boss (Drowning Echo)", PreviewScenario.CutsceneJumpscareKillBoss, new Color(0.62f, 0.12f, 0.18f, 1f)),
        });

        // Container 2: ANIMATIONS & GAMEPLAY SCENES TAB
        animationsListRoot = CreateTabListContainer(content.transform, "AnimationsList");
        CreateSectionHeader(animationsListRoot.transform, "PLAYER ANIMATIONS");
        AddScenarioButtons(animationsListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Wake Up in Bed  (LayDown -> StandUp)", PreviewScenario.WakeUpInBed, new Color(0.24f, 0.40f, 0.50f, 1f)),
            ("Sleep -> Wake Up  (LieDown + StandUp)", PreviewScenario.SleepThenWakeUp, new Color(0.28f, 0.34f, 0.50f, 1f)),
            ("Pier Fishing  (Rod Grip / Cast / Reel)", PreviewScenario.PierFishing, new Color(0.18f, 0.42f, 0.44f, 1f)),
            ("Swimming Near Pier  (Tread / Swim)", PreviewScenario.SwimmingNearPier, new Color(0.16f, 0.44f, 0.54f, 1f)),
            ("Drowning Past Red Buoy  (Undertow)", PreviewScenario.DrowningPastBuoy, new Color(0.54f, 0.20f, 0.22f, 1f)),
        });

        CreateSectionHeader(animationsListRoot.transform, "GAMEPLAY & LOCATION PREVIEWS");
        AddScenarioButtons(animationsListRoot.transform, new List<(string label, PreviewScenario id, Color col)>
        {
            ("Boat Sailing & Dock Collisions", PreviewScenario.BoatSailingAndDock, new Color(0.22f, 0.38f, 0.46f, 1f)),
            ("Deep Water Boat Fishing (Buoy)", PreviewScenario.DeepWaterBoatFishing, new Color(0.20f, 0.34f, 0.46f, 1f)),
            ("Rifle Aim + Spawn Test Shadow", PreviewScenario.RifleAndTestEnemy, new Color(0.46f, 0.24f, 0.22f, 1f)),
            ("Rifle Aim + Spawn Cabin Robber", PreviewScenario.RifleAndTestRobber, new Color(0.54f, 0.28f, 0.18f, 1f)),
            ("Harbor NPCs  (Barnaby / Pete / Mara)", PreviewScenario.HarborNpcs, new Color(0.32f, 0.34f, 0.24f, 1f)),
            ("Cabin Basement  (3D Underground)", PreviewScenario.CabinBasement, new Color(0.30f, 0.24f, 0.36f, 1f)),
            ("Reset & Heal Player on Pier", PreviewScenario.ResetToPierHealthy, new Color(0.22f, 0.40f, 0.26f, 1f)),
        });

        // Container 3: AUTO-PLAY BOT / CHEATS TAB
        botCheatListRoot = CreateTabListContainer(content.transform, "BotCheatList");
        BuildBotCheatTabUI(botCheatListRoot.transform);

        SelectCategoryTab(CategoryTab.Cutscenes);
        RefreshFreeCamButtonLabels();
        RefreshBotCheatUI();
    }

    private void BuildBotCheatTabUI(Transform parent)
    {
        CreateSectionHeader(parent, "AUTO-PLAY BOT STATUS");
        GameObject botStatusBox = new GameObject("BotStatusBox");
        botStatusBox.transform.SetParent(parent, false);
        LayoutElement bsLe = botStatusBox.AddComponent<LayoutElement>();
        bsLe.preferredHeight = 46f;
        bsLe.minHeight = 46f;
        Image bsBg = botStatusBox.AddComponent<Image>();
        bsBg.color = new Color(0.05f, 0.08f, 0.11f, 0.92f);
        botStatusLabel = CreateText(botStatusBox.transform, "BotStatusTxt", "Bot: IDLE", 12.5f, TextAlignmentOptions.Left, new Color(0.86f, 0.94f, 0.96f));
        botStatusLabel.rectTransform.offsetMin = new Vector2(8f, 3f);
        botStatusLabel.rectTransform.offsetMax = new Vector2(-8f, -3f);

        CreateSectionHeader(parent, "BOT COMBAT & AUTOMATION TOGGLES");
        botFullGameBtnLabel = CreateFullButton(parent, "AUTO-PLAY FULL GAME: OFF", new Color(0.18f, 0.44f, 0.30f, 1f), 36f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetAutoFinishGame(!bot.AutoFinishGameEnabled);
            RefreshBotCheatUI();
        });
        botFullGameBtnImg = botFullGameBtnLabel.transform.parent.GetComponent<Image>();

        GameObject combatToggleRow = CreateRow(parent, "CombatTogglesRow", 34f, 6f);
        botAutoFireBtnLabel = CreateActionButton(combatToggleRow.transform, "AUTO FIRE: OFF", new Color(0.46f, 0.22f, 0.20f, 1f), 0f, 34f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetAutoFire(!bot.AutoFireEnabled);
            RefreshBotCheatUI();
        }, flex: 1f);
        botAutoFireBtnImg = botAutoFireBtnLabel.transform.parent.GetComponent<Image>();

        botAutoMoveBtnLabel = CreateActionButton(combatToggleRow.transform, "AUTO MOVE: OFF", new Color(0.20f, 0.34f, 0.48f, 1f), 0f, 34f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetAutoMove(!bot.AutoMoveEnabled);
            RefreshBotCheatUI();
        }, flex: 1f);
        botAutoMoveBtnImg = botAutoMoveBtnLabel.transform.parent.GetComponent<Image>();

        botGodModeBtnLabel = CreateFullButton(parent, "GOD MODE + INF AMMO: OFF", new Color(0.26f, 0.26f, 0.30f, 1f), 31f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetBotGodModeAndInfAmmo(!bot.BotGodModeAndInfAmmo);
            RefreshBotCheatUI();
        });
        botGodModeBtnImg = botGodModeBtnLabel.transform.parent.GetComponent<Image>();

        botHouseHideBtnLabel = CreateFullButton(parent, "HOUSE-HIDE BOSS SIM: OFF", new Color(0.28f, 0.24f, 0.32f, 1f), 31f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetSimulateHouseHideBossFight(!bot.SimulateHouseHideBossFight);
            RefreshBotCheatUI();
        });
        botHouseHideBtnImg = botHouseHideBtnLabel.transform.parent.GetComponent<Image>();

        CreateSectionHeader(parent, "CHOOSE TARGET ENDING FOR BOT");
        botEnding1Label = CreateFullButton(parent, "ENDING 1: CLEAR WATERS  [SELECTED]", new Color(0.22f, 0.46f, 0.34f, 1f), 34f, () =>
        {
            DeadweightAutoPlayBot.GetOrCreate().SetTargetEnding(DeadweightAutoPlayBot.TargetEnding.Ending1_ClearWaters);
            RefreshBotCheatUI();
        });
        botEnding1Img = botEnding1Label.transform.parent.GetComponent<Image>();

        botEnding2Label = CreateFullButton(parent, "ENDING 2: THE PILL'S LIE  (Sanity < 50%)", new Color(0.48f, 0.36f, 0.16f, 1f), 34f, () =>
        {
            DeadweightAutoPlayBot.GetOrCreate().SetTargetEnding(DeadweightAutoPlayBot.TargetEnding.Ending2_ThePillsLie);
            RefreshBotCheatUI();
        });
        botEnding2Img = botEnding2Label.transform.parent.GetComponent<Image>();

        botEnding3Label = CreateFullButton(parent, "ENDING 3: CONSUMED BY DEEP  (0% Sanity)", new Color(0.48f, 0.16f, 0.20f, 1f), 34f, () =>
        {
            DeadweightAutoPlayBot.GetOrCreate().SetTargetEnding(DeadweightAutoPlayBot.TargetEnding.Ending3_ConsumedByTheDeep);
            RefreshBotCheatUI();
        });
        botEnding3Img = botEnding3Label.transform.parent.GetComponent<Image>();

        CreateSectionHeader(parent, "QUICK BOT LAUNCH");
        CreateFullButton(parent, "SKIP TO DAY 5 BOSS & RUN BOT", new Color(0.46f, 0.20f, 0.38f, 1f), 35f, () =>
        {
            DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.GetOrCreate();
            bot.SetSimulateHouseHideBossFight(false);
            bot.StartDay5BossRunWithBot();
            RefreshBotCheatUI();
        });
        CreateFullButton(parent, "SIMULATE BOSS FIGHT (HIDE IN CABIN)", new Color(0.56f, 0.24f, 0.20f, 1f), 35f, () =>
        {
            DeadweightAutoPlayBot.GetOrCreate().StartDay5HouseHideBossSimWithBot();
            RefreshBotCheatUI();
        });

        TextMeshProUGUI botHint = CreateLayoutText(
            parent,
            "BotHint",
            "Auto Fire & Auto Move can be toggled separately or together.\nClosing Dev Panel keeps the Bot running — press [F8] anytime to stop/resume.",
            11.5f,
            FontStyles.Normal,
            new Color(0.74f, 0.82f, 0.88f),
            0f,
            34f);
        botHint.alignment = TextAlignmentOptions.Center;
        botHint.textWrappingMode = TextWrappingModes.Normal;
    }

    private void RefreshBotCheatUI()
    {
        if (botStatusLabel == null) return;

        DeadweightAutoPlayBot bot = DeadweightAutoPlayBot.Instance;
        bool fullOn = bot != null && bot.AutoFinishGameEnabled;
        bool fireOn = bot != null && bot.AutoFireEnabled;
        bool moveOn = bot != null && bot.AutoMoveEnabled;
        bool godOn = bot == null || bot.BotGodModeAndInfAmmo;
        DeadweightAutoPlayBot.TargetEnding end = bot != null
            ? bot.SelectedEnding
            : DeadweightAutoPlayBot.TargetEnding.Ending1_ClearWaters;

        InsanityManager mgr = InsanityManager.Instance;
        string dayStr = mgr != null ? $"Day {mgr.currentDay}/{mgr.totalDays} | Sanity {Mathf.RoundToInt(mgr.SanityPercent)}%" : "Day N/A";
        string stateStr = bot != null ? bot.CurrentActionStatus : "IDLE";
        botStatusLabel.text = $"<b>State:</b> {stateStr}\n<b>Run:</b> {dayStr} | Enemies: {ShadowEnemy.ActiveEnemies.Count} | Boss: {BossEnemy.ActiveBosses.Count}";

        UpdateToggleButtonVisual(botFullGameBtnLabel, botFullGameBtnImg,
            fullOn ? "AUTO-PLAY FULL GAME: ON  [F8]" : "AUTO-PLAY FULL GAME: OFF",
            fullOn ? new Color(0.24f, 0.68f, 0.42f, 1f) : new Color(0.26f, 0.34f, 0.38f, 1f));

        UpdateToggleButtonVisual(botAutoFireBtnLabel, botAutoFireBtnImg,
            fireOn ? "AUTO FIRE: ON" : "AUTO FIRE: OFF",
            fireOn ? new Color(0.76f, 0.28f, 0.24f, 1f) : new Color(0.30f, 0.24f, 0.26f, 1f));

        UpdateToggleButtonVisual(botAutoMoveBtnLabel, botAutoMoveBtnImg,
            moveOn ? "AUTO MOVE: ON" : "AUTO MOVE: OFF",
            moveOn ? new Color(0.24f, 0.56f, 0.78f, 1f) : new Color(0.24f, 0.28f, 0.34f, 1f));

        UpdateToggleButtonVisual(botGodModeBtnLabel, botGodModeBtnImg,
            godOn ? "GOD MODE + INF AMMO: ON" : "GOD MODE + INF AMMO: OFF",
            godOn ? new Color(0.58f, 0.48f, 0.20f, 1f) : new Color(0.26f, 0.26f, 0.30f, 1f));

        bool hideSimOn = bot != null && bot.SimulateHouseHideBossFight;
        UpdateToggleButtonVisual(botHouseHideBtnLabel, botHouseHideBtnImg,
            hideSimOn ? "HOUSE-HIDE BOSS SIM: ON" : "HOUSE-HIDE BOSS SIM: OFF",
            hideSimOn ? new Color(0.66f, 0.28f, 0.22f, 1f) : new Color(0.26f, 0.24f, 0.30f, 1f));

        bool e1 = end == DeadweightAutoPlayBot.TargetEnding.Ending1_ClearWaters;
        bool e2 = end == DeadweightAutoPlayBot.TargetEnding.Ending2_ThePillsLie;
        bool e3 = end == DeadweightAutoPlayBot.TargetEnding.Ending3_ConsumedByTheDeep;

        UpdateToggleButtonVisual(botEnding1Label, botEnding1Img,
            e1 ? ">> ENDING 1: CLEAR WATERS  [SELECTED]" : "ENDING 1: CLEAR WATERS  (Sanity >= 50%)",
            e1 ? new Color(0.24f, 0.66f, 0.44f, 1f) : new Color(0.22f, 0.30f, 0.28f, 1f));

        UpdateToggleButtonVisual(botEnding2Label, botEnding2Img,
            e2 ? ">> ENDING 2: THE PILL'S LIE  [SELECTED]" : "ENDING 2: THE PILL'S LIE  (Sanity < 50%)",
            e2 ? new Color(0.72f, 0.54f, 0.20f, 1f) : new Color(0.32f, 0.28f, 0.22f, 1f));

        UpdateToggleButtonVisual(botEnding3Label, botEnding3Img,
            e3 ? ">> ENDING 3: CONSUMED BY DEEP  [SELECTED]" : "ENDING 3: CONSUMED BY DEEP  (0% Sanity)",
            e3 ? new Color(0.72f, 0.22f, 0.26f, 1f) : new Color(0.34f, 0.20f, 0.24f, 1f));
    }

    private static void UpdateToggleButtonVisual(TextMeshProUGUI label, Image img, string text, Color color)
    {
        if (label != null) label.text = text;
        if (img != null)
        {
            Color effective = BlackwaterUITheme.ButtonNormal != null
                ? new Color(Mathf.Clamp01(color.r + 0.25f), Mathf.Clamp01(color.g + 0.25f), Mathf.Clamp01(color.b + 0.25f), 1f)
                : color;
            img.color = effective;
            UIButtonHoverFX fx = img.GetComponent<UIButtonHoverFX>();
            if (fx != null) fx.baseColor = effective;
        }
    }

    private void SelectCategoryTab(CategoryTab tab)
    {
        if (cutscenesListRoot != null) cutscenesListRoot.SetActive(tab == CategoryTab.Cutscenes);
        if (animationsListRoot != null) animationsListRoot.SetActive(tab == CategoryTab.Animations);
        if (botCheatListRoot != null) botCheatListRoot.SetActive(tab == CategoryTab.BotCheat);

        Color activeCol = new Color(0.32f, 0.54f, 0.72f, 1f);
        Color inactiveCol = new Color(0.18f, 0.22f, 0.28f, 0.92f);
        if (cutscenesTabBg != null) cutscenesTabBg.color = tab == CategoryTab.Cutscenes ? activeCol : inactiveCol;
        if (animationsTabBg != null) animationsTabBg.color = tab == CategoryTab.Animations ? activeCol : inactiveCol;
        if (botCheatTabBg != null) botCheatTabBg.color = tab == CategoryTab.BotCheat ? new Color(0.24f, 0.58f, 0.38f, 1f) : inactiveCol;

        if (scenarioScrollRect != null)
        {
            scenarioScrollRect.verticalNormalizedPosition = 1f;
        }

        if (tab == CategoryTab.BotCheat)
        {
            RefreshBotCheatUI();
        }
    }

    private static GameObject CreateTabListContainer(Transform parent, string name)
    {
        GameObject container = new GameObject(name);
        container.transform.SetParent(parent, false);
        VerticalLayoutGroup vlg = container.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 5f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        ContentSizeFitter csf = container.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return container;
    }

    private void AddScenarioButtons(Transform parent, List<(string label, PreviewScenario id, Color col)> list)
    {
        foreach (var item in list)
        {
            PreviewScenario captured = item.id;
            CreateFullButton(parent, item.label, item.col, 33f, () => JumpToScenario(captured));
        }
    }

    private static Image CreateTabButton(Transform parent, string label, Action onClick)
    {
        GameObject obj = new GameObject("Tab_" + label);
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = 34f;
        le.flexibleWidth = 1f;

        Image img = obj.AddComponent<Image>();
        img.color = new Color(0.24f, 0.30f, 0.38f, 1f);
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());

        TextMeshProUGUI tmp = CreateText(obj.transform, "Label", label, 14f, TextAlignmentOptions.Center, Color.white);
        tmp.fontStyle = FontStyles.Bold;
        return img;
    }

    private static GameObject CreateRow(Transform parent, string name, float height, float spacing)
    {
        GameObject row = new GameObject(name);
        row.transform.SetParent(parent, false);
        LayoutElement le = row.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = spacing;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;
        return row;
    }

    private static void CreateSectionHeader(Transform parent, string text)
    {
        TextMeshProUGUI lbl = CreateLayoutText(parent, "Sec_" + text, text, 13f, FontStyles.Bold, new Color(0.68f, 0.80f, 0.88f), 0f, 20f);
        lbl.alignment = TextAlignmentOptions.Left;
    }

    private static TextMeshProUGUI CreateFullButton(Transform parent, string label, Color color, float height, Action onClick)
    {
        return CreateActionButton(parent, label, color, 0f, height, onClick, flex: 0f);
    }

    private static TextMeshProUGUI CreateActionButton(Transform parent, string label, Color color, float preferredWidth, float height, Action onClick, float flex = 0f)
    {
        GameObject obj = new GameObject("Btn_" + label);
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        if (preferredWidth > 0f) le.preferredWidth = preferredWidth;
        if (flex > 0f) le.flexibleWidth = flex;

        Image img = obj.AddComponent<Image>();
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None;

        Color effective = BlackwaterUITheme.ButtonNormal != null
            ? new Color(Mathf.Clamp01(color.r + 0.35f), Mathf.Clamp01(color.g + 0.35f), Mathf.Clamp01(color.b + 0.35f), 1f)
            : color;
        BlackwaterUITheme.ApplyButtonSprites(btn, img, effective);

        UIButtonHoverFX fx = obj.AddComponent<UIButtonHoverFX>();
        fx.targetImage = img;
        fx.baseColor = effective;
        btn.onClick.AddListener(() => onClick?.Invoke());

        TextMeshProUGUI tmp = CreateText(obj.transform, "Label", label, 13.5f, TextAlignmentOptions.Center, Color.white);
        tmp.fontStyle = FontStyles.Bold;
        return tmp;
    }

    private static TextMeshProUGUI CreateLayoutText(Transform parent, string name, string text, float size, FontStyles style, Color color, float prefW, float prefH = 26f)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.AddComponent<LayoutElement>();
        le.preferredHeight = prefH;
        if (prefW > 0f) le.preferredWidth = prefW;
        else le.flexibleWidth = 1f;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.outlineWidth = 0.16f;
        tmp.outlineColor = new Color32(8, 10, 14, 210);
        tmp.raycastTarget = false;
        return tmp;
    }

    private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float size, TextAlignmentOptions align, Color color)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(6f, 2f);
        rt.offsetMax = new Vector2(-6f, -2f);

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = align;
        tmp.color = color;
        tmp.outlineWidth = 0.16f;
        tmp.outlineColor = new Color32(8, 10, 14, 210);
        tmp.raycastTarget = false;
        return tmp;
    }
}
