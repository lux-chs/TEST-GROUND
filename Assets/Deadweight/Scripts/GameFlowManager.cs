using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameFlowManager : MonoBehaviour
{
    public enum GameState
    {
        MainMenu,
        Lobby,
        Playing,
        Paused,
        Ended
    }

    public static GameFlowManager Instance { get; private set; }

    [Header("Pause UI References")]
    public GameObject pausePanel;
    public Button resumeButton;
    public Button pauseRespawnButton;
    public Button pauseAchievementsButton;
    public Button pauseSettingsButton;
    public Button pauseLobbyButton;
    public Button pauseQuitButton;

    [Header("Epilogue Scene Root")]
    [Tooltip("Optional Graveyard / Flowers scene root activated during the ending.")]
    public GameObject graveEpilogueRoot;

    private GameState currentState = GameState.Playing;
    private bool canLoadCheckpointOnEnd;
    public GameState CurrentState => currentState;
    public bool IsGameplayActive => currentState == GameState.Playing;
    public static bool IsDevPanelOpen => DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.IsPanelOpen;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Time.timeScale = 1f;

        if (graveEpilogueRoot != null && graveEpilogueRoot.transform.Find(PSXGraveyardBuilder.VersionMarkerName) == null)
        {
            graveEpilogueRoot.SetActive(false);
        }

        if (pausePanel != null)
        {
            pausePanel.SetActive(false);
        }
    }

    void Start()
    {
        WirePauseButtons();
    }

    public void WirePauseButtons()
    {
        ResolvePausePanelAndButtons();
        EnsurePauseRespawnButton();
        EnsurePauseAchievementsButton();
        LayoutPauseButtonsEvenly();
        EnsurePauseCanvasAndRaycaster();

        BindPauseBtn(resumeButton, ResumeFromPause);
        BindPauseBtn(pauseRespawnButton, RespawnPlayerAtCabinFront);
        BindPauseBtn(pauseAchievementsButton, () => DeadweightAchievementUI.GetOrCreate()?.OpenFromMenuPanel(pausePanel));
        BindPauseBtn(pauseSettingsButton, () => DeadweightMenuLobby.Instance?.OpenSettingsFromPause());
        BindPauseBtn(pauseLobbyButton, () =>
        {
            DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
            RestartCurrentScene();
        });
        BindPauseBtn(pauseQuitButton, () => DeadweightMenuLobby.Instance?.QuitGame());
    }

    private void ResolvePausePanelAndButtons()
    {
        if (pausePanel == null)
        {
            DeadweightHUD hud = DeadweightHUD.Instance ?? FindAnyObjectByType<DeadweightHUD>();
            if (hud != null)
            {
                Transform found = hud.transform.Find("PausePanel");
                if (found != null) pausePanel = found.gameObject;
            }
        }
        if (pausePanel == null) return;

        Transform p = pausePanel.transform;
        if (resumeButton == null) resumeButton = FindChildButton(p, "ResumeBtn");
        if (pauseRespawnButton == null) pauseRespawnButton = FindChildButton(p, "PauseRespawnBtn");
        if (pauseAchievementsButton == null) pauseAchievementsButton = FindChildButton(p, "PauseAchievementsBtn");
        if (pauseSettingsButton == null) pauseSettingsButton = FindChildButton(p, "PauseSettingsBtn");
        if (pauseLobbyButton == null) pauseLobbyButton = FindChildButton(p, "PauseLobbyBtn");
        if (pauseQuitButton == null) pauseQuitButton = FindChildButton(p, "PauseQuitBtn");
    }

    private static Button FindChildButton(Transform parent, string childName)
    {
        if (parent == null) return null;
        Transform t = parent.Find(childName);
        return t != null ? t.GetComponent<Button>() : null;
    }

    private void EnsurePauseRespawnButton()
    {
        if (pausePanel == null || pauseRespawnButton != null) return;
        pauseRespawnButton = DeadweightUIBuilder.CreateButton(
            pausePanel.transform, "PauseRespawnBtn", "RESPAWN AT CABIN FRONT",
            new Vector2(0.5f, 0.655f), new Vector2(420f, 44f), new Color(0.16f, 0.36f, 0.42f, 1f), 19);
    }

    private void EnsurePauseAchievementsButton()
    {
        if (pausePanel == null || pauseAchievementsButton != null) return;
        pauseAchievementsButton = DeadweightUIBuilder.CreateButton(
            pausePanel.transform, "PauseAchievementsBtn", "ACHIEVEMENTS",
            new Vector2(0.5f, 0.53f), new Vector2(420f, 44f), new Color(0.32f, 0.25f, 0.14f, 1f), 19);
    }

    private void LayoutPauseButtonsEvenly()
    {
        SetButtonLayout(resumeButton, 0.78f, 44f);
        SetButtonLayout(pauseRespawnButton, 0.655f, 44f);
        SetButtonLayout(pauseAchievementsButton, 0.53f, 44f);
        SetButtonLayout(pauseSettingsButton, 0.405f, 44f);
        SetButtonLayout(pauseLobbyButton, 0.28f, 44f);
        SetButtonLayout(pauseQuitButton, 0.155f, 44f);
    }

    private static void SetButtonLayout(Button btn, float anchorY, float height)
    {
        if (btn == null) return;
        RectTransform rt = btn.GetComponent<RectTransform>();
        if (rt == null) return;
        rt.anchorMin = new Vector2(0.5f, anchorY);
        rt.anchorMax = new Vector2(0.5f, anchorY);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(rt.sizeDelta.x > 10f ? rt.sizeDelta.x : 420f, height);
    }

    private void EnsurePauseCanvasAndRaycaster()
    {
        if (pausePanel == null) return;

        // Give PausePanel its own sorting override + GraphicRaycaster above HUD (10) & Lobby (50), below Achievements (95)
        Canvas pauseCanvas = pausePanel.GetComponent<Canvas>();
        if (pauseCanvas == null) pauseCanvas = pausePanel.AddComponent<Canvas>();
        pauseCanvas.overrideSorting = true;
        pauseCanvas.sortingOrder = 80;

        GraphicRaycaster raycaster = pausePanel.GetComponent<GraphicRaycaster>();
        if (raycaster == null) raycaster = pausePanel.AddComponent<GraphicRaycaster>();
        raycaster.enabled = true;

        // Ensure no CanvasGroup on PausePanel or its parents blocks interaction
        CanvasGroup cg = pausePanel.GetComponent<CanvasGroup>();
        if (cg != null)
        {
            cg.interactable = true;
            cg.blocksRaycasts = true;
        }

        // Guarantee non-interactive full-screen HUD overlays never swallow raycasts
        if (DeadweightHUD.Instance != null && DeadweightHUD.Instance.vignetteOverlay != null)
        {
            DeadweightHUD.Instance.vignetteOverlay.raycastTarget = false;
        }

        pausePanel.transform.SetAsLastSibling();
    }

    private static void BindPauseBtn(Button btn, UnityEngine.Events.UnityAction action)
    {
        if (btn == null) return;
        btn.interactable = true;
        Image img = btn.GetComponent<Image>();
        if (img != null) img.raycastTarget = true;

        // Keep button label text from intercepting raycasts unnecessarily
        foreach (Graphic g in btn.GetComponentsInChildren<Graphic>(true))
        {
            if (g != null && g.gameObject != btn.gameObject)
            {
                g.raycastTarget = false;
            }
        }

        UIButtonHoverFX fx = btn.GetComponent<UIButtonHoverFX>();
        if (fx == null)
        {
            fx = btn.gameObject.AddComponent<UIButtonHoverFX>();
            if (img != null) fx.baseColor = img.color;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
    }

    void Update()
    {
        if (BlackwaterIntroUI.Instance != null && BlackwaterIntroUI.Instance.IsPlaying)
        {
            return;
        }

        if (ItemUnlockCutscene.Instance != null && ItemUnlockCutscene.Instance.IsPlaying)
        {
            return;
        }

        if (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying)
        {
            return;
        }

        if (LeviathanAmbushCutscene.Instance != null && LeviathanAmbushCutscene.Instance.IsPlaying)
        {
            return;
        }

        if (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlayingCutscene)
        {
            return;
        }

        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsAnyPanelOpen)
        {
            return;
        }

        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
        {
            return;
        }

        if (PlayerInventoryUI.Instance != null && PlayerInventoryUI.Instance.IsOpen)
        {
            return;
        }

        if (FishBoxUI.Instance != null && FishBoxUI.Instance.IsOpen)
        {
            return;
        }

        if (DeadweightAchievementUI.Instance != null && DeadweightAchievementUI.Instance.IsOpen)
        {
            return;
        }

        if (currentState == GameState.MainMenu || currentState == GameState.Lobby)
        {
            return;
        }

        if (currentState == GameState.Ended)
        {
            UnlockCursor();
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                if (IsDevPanelOpen)
                {
                    HandleDevEndScreenContinue();
                }
                else if (canLoadCheckpointOnEnd)
                {
                    LoadDay3Checkpoint();
                }
                else
                {
                    RestartCurrentScene();
                }
            }
            return;
        }

        if (currentState == GameState.Paused)
        {
            UnlockCursor();
        }

        if (Input.GetKeyDown(KeyCode.P) || (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape()))
        {
            TogglePause();
        }
    }

    public void SetMenuOrLobbyState(bool inLobby)
    {
        currentState = inLobby ? GameState.Lobby : GameState.MainMenu;
        if (pausePanel != null) pausePanel.SetActive(false);
    }

    public void BeginGameplayFromLobby()
    {
        DeadweightCheckpoint.ClearCheckpoint();
        DeadweightAutoSave.ClearSavedRun();
        DeadweightAutoSave.GetOrCreate();
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Playing;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        LockCursor();
        InsanityManager mgr = InsanityManager.Instance;
        if (BlackwaterIntroUI.Instance != null)
        {
            BlackwaterIntroUI.Instance.PlayIntroSequence(() =>
            {
                DeadweightHUD.Instance?.ShowNotification(
                    "Day 1 Morning Free Roam: Explore the harbor, visit Barnaby or the Port Fish Box, and talk to Foreman Vance by the pier to begin your shift.",
                    5.5f);
                if (mgr != null) mgr.TriggerWakeUpForDay(mgr.currentDay);
            });
        }
        else if (mgr != null)
        {
            mgr.TriggerWakeUpForDay(mgr.currentDay);
        }
    }

    public void BeginFromAutoSave()
    {
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Playing;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        LockCursor();

        if (DeadweightAutoSave.ApplySavedRunToScene())
        {
            int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
            DeadweightHUD.Instance?.ShowDayBanner(day, 1.8f);
            DeadweightHUD.Instance?.ShowNotification($"Resumed Day {day} right where you left off.", 3.6f);
        }
        else
        {
            BeginGameplayFromLobby();
        }
    }

    public void BeginFromDay3Checkpoint()
    {
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Playing;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        LockCursor();

        DeadweightCheckpoint.ApplyCheckpointToScene();
        DeadweightHUD.Instance?.ShowDayBanner(3, 2.0f);
        DeadweightHUD.Instance?.ShowNotification("DAY 3 CHECKPOINT RESTORED — Prepare at the harbor and speak to Foreman Vance when ready.", 4.5f);
        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.TriggerWakeUpForDay(3);
        }
    }

    public void ForceEnterGameplayImmediate()
    {
        currentState = GameState.Playing;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        if (DeadweightHUD.Instance != null && DeadweightHUD.Instance.endScreenRoot != null)
        {
            DeadweightHUD.Instance.endScreenRoot.SetActive(false);
        }
        if (BlackwaterIntroUI.Instance != null)
        {
            BlackwaterIntroUI.Instance.ForceStopForDevPreview();
        }
        if (GraveEpilogueCutscene.Instance != null)
        {
            GraveEpilogueCutscene.Instance.ForceStopForDevPreview();
        }
        if (LeviathanAmbushCutscene.Instance != null)
        {
            LeviathanAmbushCutscene.Instance.ForceStopForDevPreview();
        }
        if (CutsceneDialogueManager.Instance != null)
        {
            CutsceneDialogueManager.Instance.ForceStopForDevPreview();
        }
    }

    public void TogglePause()
    {
        if (currentState == GameState.Ended || currentState == GameState.MainMenu || currentState == GameState.Lobby) return;

        if (currentState == GameState.Playing)
        {
            DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
            DeadweightUIBuilder.EnsureEventSystemReady();
            currentState = GameState.Paused;
            Time.timeScale = 0f;
            ResolvePausePanelAndButtons();
            if (pausePanel != null)
            {
                pausePanel.SetActive(true);
            }
            WirePauseButtons();
            UnlockCursor();
        }
        else if (currentState == GameState.Paused)
        {
            ResumeFromPause();
        }
    }

    /// <summary>
    /// Unsticks and safely respawns the player directly outside the front door of the Cabin,
    /// cleanly resetting boat/swimming/fishing/basement states and physics.
    /// </summary>
    public void RespawnPlayerAtCabinFront()
    {
        if (currentState == GameState.Paused)
        {
            ResumeFromPause();
        }
        else
        {
            if (pausePanel != null) pausePanel.SetActive(false);
            Time.timeScale = 1f;
        }

        // 1. Cleanly exit boat if aboard
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null && boat.IsPlayerAboard)
        {
            boat.DisembarkBoat();
        }

        // 2. Locate player & clear swimming, fishing, and basement ground-ignore overrides
        BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>(FindObjectsInactive.Include);
        Transform playerTf = bb != null ? bb.transform : null;
        if (playerTf == null)
        {
            FishingController fc = FindAnyObjectByType<FishingController>(FindObjectsInactive.Include);
            if (fc != null) playerTf = fc.transform;
        }
        if (playerTf == null) return;

        PlayerWaterSwimming swim = playerTf.GetComponent<PlayerWaterSwimming>();
        if (swim != null) swim.ForceExitSwimmingForRespawn();

        FishingController fishing = playerTf.GetComponent<FishingController>();
        if (fishing != null) fishing.SetActiveZone(null);

        BasementVolume baseVol = FindAnyObjectByType<BasementVolume>();
        if (baseVol != null) baseVol.ClearGroundIgnoreForPlayer();

        // 3. Compute exact safe front-of-house respawn point & outward facing
        Vector3 spawnPos;
        Vector3 faceDir = Vector3.forward;
        if (CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.HasMainDoor)
        {
            spawnPos = CabinNavigationGrid.MainDoorOutsideApproachWorld;
            faceDir = CabinNavigationGrid.MainDoorOutwardWorld;
        }
        else
        {
            GameObject house = GameObject.Find("Cabin_House");
            if (house != null)
            {
                spawnPos = house.transform.position + Vector3.forward * 7.5f;
            }
            else
            {
                spawnPos = new Vector3(-14f, 0.2f, -6.5f);
            }
        }

        if (Physics.Raycast(spawnPos + Vector3.up * 3.0f, Vector3.down, out RaycastHit hit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            spawnPos.y = hit.point.y + 0.08f;
        }
        else
        {
            spawnPos.y = Mathf.Max(0.08f, CabinNavigationGrid.HasValidGrid ? CabinNavigationGrid.CabinFloorY + 0.08f : 0.08f);
        }

        // 4. Restore full on-foot physics & locomotion
        Rigidbody rb = playerTf.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = spawnPos;
        }

        Quaternion rot = faceDir.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(new Vector3(faceDir.x, 0f, faceDir.z).normalized, Vector3.up)
            : Quaternion.identity;
        playerTf.SetPositionAndRotation(spawnPos, rot);

        if (bb != null)
        {
            bb.enabled = true;
            bb.SetLastDirection(rot * Vector3.forward);
        }
        MoveBehaviour mb = playerTf.GetComponent<MoveBehaviour>();
        if (mb != null) mb.enabled = true;
        AimBehaviourBasic ab = playerTf.GetComponent<AimBehaviourBasic>();
        if (ab != null) ab.enabled = true;

        Physics.SyncTransforms();

        if (Camera.main != null)
        {
            ThirdPersonOrbitCamBasic orbit = Camera.main.GetComponent<ThirdPersonOrbitCamBasic>();
            if (orbit != null && (DeadweightDevPreviewPanel.Instance == null || !DeadweightDevPreviewPanel.Instance.IsFreeCamActive))
            {
                orbit.enabled = true;
                orbit.SetAngles(rot.eulerAngles.y, -8f);
            }
        }

        if (!IsDevPanelOpen)
        {
            LockCursor();
        }
        DeadweightHUD.Instance?.ShowNotification("Respawned at the front of the Cabin.", 2.6f);
        DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
    }

    public static bool ShouldContinueOnDay5ForDev =>
        IsDevPanelOpen && InsanityManager.Instance != null && InsanityManager.Instance.IsLastDay;

    public static string GetEndScreenPrimaryButtonLabel()
    {
        if (!IsDevPanelOpen) return "RETURN TO MAIN MENU";
        if (ShouldContinueOnDay5ForDev) return "CONTINUE ON DAY 5 (DEV)";
        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
        return $"REVIVE ON DAY {day} (DEV)";
    }

    /// <summary>
    /// Handles the End/Game-Over screen action while the Developer Panel is open:
    /// stays on Day 5 when already on Day 5, or revives cleanly on the current day (Days 1-4)
    /// without skipping ahead to Day 5.
    /// </summary>
    public void HandleDevEndScreenContinue()
    {
        if (ShouldContinueOnDay5ForDev)
        {
            ReturnToDay5ForDevTesting();
        }
        else
        {
            ReviveOnCurrentDayForDevTesting();
        }
    }

    /// <summary>
    /// Revives the player cleanly on their current day (Days 1-4) while keeping all progress, gear,
    /// and the current day intact instead of skipping straight to Day 5.
    /// </summary>
    public void ReviveOnCurrentDayForDevTesting()
    {
        int currentDay = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Playing;
        Time.timeScale = 1f;

        if (pausePanel != null) pausePanel.SetActive(false);
        if (DeadweightHUD.Instance != null && DeadweightHUD.Instance.endScreenRoot != null)
        {
            DeadweightHUD.Instance.endScreenRoot.SetActive(false);
        }
        if (GraveEpilogueCutscene.Instance != null)
        {
            GraveEpilogueCutscene.Instance.ForceStopForDevPreview();
        }
        if (CutsceneDialogueManager.Instance != null)
        {
            CutsceneDialogueManager.Instance.ForceStopForDevPreview();
        }
        if (LeviathanAmbushCutscene.Instance != null)
        {
            LeviathanAmbushCutscene.Instance.ForceStopForDevPreview();
        }
        {
            DeadweightAutoPlayBot.Instance.SetAutoFinishGame(false);
        }

        FindAnyObjectByType<EnemySpawner>()?.ClearAllEnemies();
        DeadweightHUD.Instance?.HideBossBar();
        DeadweightHUD.Instance?.HidePrompt();

        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null)
        {
            if (boat.IsPlayerAboard) boat.DisembarkBoat();
            boat.TeleportBoat(new Vector3(4.2f, -0.42f, 12.6f), 90f);
        }

        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null) hp.ReviveForDevPreview();

        RespawnPlayerAtCabinFront();

        if (DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.IsPanelOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        DeadweightHUD.Instance?.ShowNotification(
            $"[DEV] Revived on Day {currentDay} at the Cabin Front.",
            3.5f);
    }

    /// <summary>
    /// When an ending completes while the Developer Panel is still open, keeps the session cleanly
    /// on Day 5 (instead of reloading to Main Menu) so the remaining endings can be tested back-to-back.
    /// </summary>
    public void ReturnToDay5ForDevTesting()
    {
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Playing;
        Time.timeScale = 1f;

        if (pausePanel != null) pausePanel.SetActive(false);
        if (DeadweightHUD.Instance != null && DeadweightHUD.Instance.endScreenRoot != null)
        {
            DeadweightHUD.Instance.endScreenRoot.SetActive(false);
        }
        if (GraveEpilogueCutscene.Instance != null)
        {
            GraveEpilogueCutscene.Instance.ForceStopForDevPreview();
        }
        if (CutsceneDialogueManager.Instance != null)
        {
            CutsceneDialogueManager.Instance.ForceStopForDevPreview();
        }
        if (LeviathanAmbushCutscene.Instance != null)
        {
            LeviathanAmbushCutscene.Instance.ForceStopForDevPreview();
        }
        if (graveEpilogueRoot != null && graveEpilogueRoot.transform.Find(PSXGraveyardBuilder.VersionMarkerName) == null)
        {
            graveEpilogueRoot.SetActive(false);
        }

        // Stop active auto-play loop so the developer can choose the next ending cleanly
        if (DeadweightAutoPlayBot.Instance != null && DeadweightAutoPlayBot.Instance.IsAnyBotModeActive)
        {
            DeadweightAutoPlayBot.Instance.SetAutoFinishGame(false);
        }

        // Clear all active enemies + Boss + stale HUD bars/prompts before resetting Day 5!
        FindAnyObjectByType<EnemySpawner>()?.ClearAllEnemies();
        DeadweightHUD.Instance?.HideBossBar();
        DeadweightHUD.Instance?.HidePrompt();

        // Dock boat back cleanly at Blackwater Pier
        BoatController boat = BoatController.ActiveBoat != null ? BoatController.ActiveBoat : FindAnyObjectByType<BoatController>();
        if (boat != null)
        {
            if (boat.IsPlayerAboard) boat.DisembarkBoat();
            boat.TeleportBoat(new Vector3(4.2f, -0.42f, 12.6f), 90f);
        }

        // Reset Day 5 state cleanly while preserving gear & unlocks
        InsanityManager.Instance?.PrepareDay5MorningForDevTesting();

        BasementDoor basementDoor = FindAnyObjectByType<BasementDoor>();
        if (basementDoor != null)
        {
            basementDoor.ResetForDevPreview(unlocked: false);
        }

        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null) hp.ReviveForDevPreview();

        (FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>())?.PlaceOnDefaultTable();

        // Respawn cleanly outside the Cabin Front Door so Day 5 is immediately playable
        RespawnPlayerAtCabinFront();

        if (DeadweightDevPreviewPanel.Instance != null && DeadweightDevPreviewPanel.Instance.IsPanelOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        DeadweightHUD.Instance?.ShowNotification(
            "[DEV] Stayed on Day 5 — choose another ending in the Developer Panel to continue!",
            4.2f);
    }

    public void ResumeFromPause()
    {
        if (currentState != GameState.Paused) return;
        currentState = GameState.Playing;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        LockCursor();
    }

    public void TriggerGraveEnding(string title, string summary, Transform graveCameraPoint = null)
    {
        if (currentState == GameState.Ended) return;
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Ended;
        Time.timeScale = 1f;
        DeadweightAchievementManager.GetOrCreate()?.RecordEndingCompleted("clear_waters");
        if (!IsDevPanelOpen) DeadweightAutoSave.ClearSavedRun();

        if (graveEpilogueRoot == null)
        {
            graveEpilogueRoot = GameObject.Find(PSXGraveyardBuilder.GraveRootName);
        }

        if (graveEpilogueRoot != null)
        {
            graveEpilogueRoot.SetActive(true);
        }

        GraveEpilogueCutscene.GetOrCreate().PlayEnding(
            GraveEpilogueCutscene.EndingCutsceneKind.ClearWatersGrave,
            title,
            summary,
            graveEpilogueRoot,
            graveCameraPoint,
            showCheckpointButton: false);
    }

    public void TriggerPillsLieEnding(string title, string summary)
    {
        if (currentState == GameState.Ended) return;
        canLoadCheckpointOnEnd = false;
        currentState = GameState.Ended;
        Time.timeScale = 1f;
        DeadweightAchievementManager.GetOrCreate()?.RecordEndingCompleted("pills_lie");
        if (!IsDevPanelOpen) DeadweightAutoSave.ClearSavedRun();

        GraveEpilogueCutscene.GetOrCreate().PlayEnding(
            GraveEpilogueCutscene.EndingCutsceneKind.ThePillsLie,
            title,
            summary,
            showCheckpointButton: false);
    }

    public void TriggerConsumedByTheDeepEnding(string title, string summary)
    {
        if (currentState == GameState.Ended) return;
        currentState = GameState.Ended;
        Time.timeScale = 1f;
        DeadweightAchievementManager.GetOrCreate()?.RecordEndingCompleted("consumed_deep");
        if (!IsDevPanelOpen) DeadweightAutoSave.ClearSavedRun();

        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
        bool eligibleForDay3Checkpoint = day >= 3;
        if (eligibleForDay3Checkpoint && !DeadweightCheckpoint.HasDay3Checkpoint)
        {
            DeadweightCheckpoint.SaveDay3Checkpoint();
        }
        canLoadCheckpointOnEnd = eligibleForDay3Checkpoint && DeadweightCheckpoint.HasDay3Checkpoint;

        GraveEpilogueCutscene.GetOrCreate().PlayEnding(
            GraveEpilogueCutscene.EndingCutsceneKind.ConsumedByTheDeep,
            title,
            summary,
            showCheckpointButton: canLoadCheckpointOnEnd);
    }

    public void TriggerEnding(string title, string summary)
    {
        if (currentState == GameState.Ended) return;

        string upper = string.IsNullOrEmpty(title) ? string.Empty : title.ToUpperInvariant();
        if (upper.Contains("PILL"))
        {
            TriggerPillsLieEnding(title, summary);
            return;
        }
        if (upper.Contains("CONSUMED") || upper.Contains("DEEP"))
        {
            TriggerConsumedByTheDeepEnding(title, summary);
            return;
        }

        BasementDoor door = FindAnyObjectByType<BasementDoor>();
        TriggerGraveEnding(title, summary, door != null ? door.graveCameraViewPoint : null);
    }

    public void TriggerGameOver(string reason)
    {
        if (currentState == GameState.Ended) return;
        currentState = GameState.Ended;
        Time.timeScale = 0f;
        UnlockCursor();

        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
        bool eligibleForDay3Checkpoint = day >= 3;
        if (eligibleForDay3Checkpoint && !DeadweightCheckpoint.HasDay3Checkpoint)
        {
            DeadweightCheckpoint.SaveDay3Checkpoint();
        }
        canLoadCheckpointOnEnd = eligibleForDay3Checkpoint && DeadweightCheckpoint.HasDay3Checkpoint;

        DeadweightHUD.Instance?.ShowEndScreen("YOU DID NOT SURVIVE", reason, showCheckpointButton: canLoadCheckpointOnEnd);
    }

    public void TriggerLeviathanEasterEggDeath(float leviathanWeightKg)
    {
        if (currentState == GameState.Ended) return;
        currentState = GameState.Ended;
        Time.timeScale = 0f;
        UnlockCursor();
        DeadweightAchievementManager.GetOrCreate()?.RecordLeviathanSecretDeath();

        int day = InsanityManager.Instance != null ? InsanityManager.Instance.currentDay : 1;
        bool eligibleForDay3Checkpoint = day >= 3;
        if (eligibleForDay3Checkpoint && !DeadweightCheckpoint.HasDay3Checkpoint)
        {
            DeadweightCheckpoint.SaveDay3Checkpoint();
        }
        canLoadCheckpointOnEnd = eligibleForDay3Checkpoint && DeadweightCheckpoint.HasDay3Checkpoint;

        string title = "<color=#FFB830>* SECRET DEATH: DEVOURED BY THE LEVIATHAN *</color>";
        string body =
            $"A colossal {leviathanWeightKg:0.0} kg <color=#FFB830><b>Mythic Leviathan</b></color> rose from the abyss and swallowed you whole.\n" +
            $"<i>You thought you were reeling it in — it was reeling in you.</i>\n\n" +
            $"<color=#8BE0D8>Secret Easter Egg Discovered</color>";

        DeadweightHUD.Instance?.ShowEndScreen(title, body, showCheckpointButton: canLoadCheckpointOnEnd);
    }

    public void LoadDay3Checkpoint()
    {
        if (!DeadweightCheckpoint.HasDay3Checkpoint)
        {
            RestartCurrentScene();
            return;
        }
        DeadweightCheckpoint.PendingCheckpointRestore = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void RestartCurrentScene()
    {
        DeadweightCheckpoint.ClearCheckpoint();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
