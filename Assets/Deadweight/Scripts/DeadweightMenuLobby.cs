using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

public class DeadweightMenuLobby : MonoBehaviour
{
    public enum ScreenMode
    {
        Hidden,
        MainMenu,
        Lobby,
        SettingsFromMenu,
        SettingsFromLobby,
        SettingsFromPause
    }

    public enum SupplyPerk
    {
        ReinforcedTackle = 0,
        HollowPointShells = 1,
        HeavyRaincoat = 2
    }

    public enum DifficultyTier
    {
        Story = 0,
        Standard = 1,
        Nightmare = 2
    }

    public static DeadweightMenuLobby Instance { get; private set; }
    public static DifficultyTier ActiveDifficulty { get; private set; } = DifficultyTier.Standard;

    [Header("Startup")]
    public bool showMenuOnStart = true;

    [Header("Camera Anchors (Optional — Auto-calculated if empty)")]
    public Transform menuCameraPoint;
    public Transform lobbyCameraPoint;
    public float cameraTransitionSpeed = 3.5f;

    [Header("UI Panels")]
    public GameObject menuCanvasRoot;
    public GameObject mainMenuPanel;
    public GameObject lobbyPanel;
    public GameObject settingsPanel;

    [Header("Main Menu Buttons")]
    public Button continueRunButton;
    public Button enterLobbyButton;
    public Button menuAchievementsButton;
    public Button menuSettingsButton;
    public Button menuQuitButton;

    [Header("Lobby Controls & Readouts")]
    public Button previewRodButton;
    public Button previewRifleButton;
    public TextMeshProUGUI loadoutInfoText;
    public Button perkCycleButton;
    public TextMeshProUGUI perkLabelText;
    public Button difficultyCycleButton;
    public TextMeshProUGUI difficultyLabelText;
    public Button storyDifficultyButton;
    public Button standardDifficultyButton;
    public Button nightmareDifficultyButton;
    public Button startRunButton;
    public Button backToMenuButton;

    [Header("Settings Controls")]
    public Slider volumeSlider;
    public TextMeshProUGUI volumeValueText;
    public Slider musicVolumeSlider;
    public TextMeshProUGUI musicVolumeValueText;
    public Slider sfxVolumeSlider;
    public TextMeshProUGUI sfxVolumeValueText;
    public Slider uiVolumeSlider;
    public TextMeshProUGUI uiVolumeValueText;
    public Slider sensitivitySlider;
    public TextMeshProUGUI sensitivityValueText;
    public Button fullscreenToggleButton;
    public TextMeshProUGUI fullscreenValueText;
    public Button closeSettingsButton;

    [Header("Optional Gameplay Canvases Hidden in Menu")]
    public GameObject[] extraGameplayUIRoots;

    private ScreenMode currentMode = ScreenMode.Hidden;
    private DifficultyTier selectedDifficulty = DifficultyTier.Standard;

    public DifficultyTier SelectedDifficulty => selectedDifficulty;

    private Camera mainCam;
    private ThirdPersonOrbitCamBasic orbitCam;
    private Transform playerTransform;
    private HotbarManager hotbar;

    private float baseRifleDamage = -1f;
    private float baseMaxHealth = -1f;
    private int baseBossTaps = -1;

    // Developer Panel access (Settings > DEVELOPER PANEL -> password prompt)
    private Button devPanelAccessButton;
    private GameObject devPasswordOverlay;
    private TMP_InputField devPasswordField;
    private TextMeshProUGUI devPasswordErrorText;

    // WebGL Quit overlay (browsers block window.close() on normal tabs)
    private GameObject webQuitOverlay;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void DeadweightWebQuit_TryQuit();
#endif

    public bool IsMenuOrLobbyOpen => currentMode == ScreenMode.MainMenu
                                     || currentMode == ScreenMode.Lobby
                                     || currentMode == ScreenMode.SettingsFromMenu
                                     || currentMode == ScreenMode.SettingsFromLobby;

    public bool IsAnyPanelOpen => currentMode != ScreenMode.Hidden || IsDevPasswordPromptOpen;
    public bool IsDevPasswordPromptOpen => devPasswordOverlay != null && devPasswordOverlay.activeInHierarchy;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        DeadweightUIBuilder.EnsureEventSystemReady();

        if (menuCanvasRoot == null || enterLobbyButton == null || startRunButton == null
            || storyDifficultyButton == null || standardDifficultyButton == null || nightmareDifficultyButton == null)
        {
            DeadweightUIBuilder.BuildMenuAndLobbyCanvas(this);
        }

        if (lobbyPanel != null)
        {
            Transform legacyReady = lobbyPanel.transform.Find("ReadyToggleBtn");
            if (legacyReady != null) legacyReady.gameObject.SetActive(false);

            Transform legacyPerk = lobbyPanel.transform.Find("PerkCycleBtn");
            if (legacyPerk != null) legacyPerk.gameObject.SetActive(false);
        }
        if (perkCycleButton != null) perkCycleButton.gameObject.SetActive(false);
        if (previewRodButton != null) previewRodButton.gameObject.SetActive(false);
        if (previewRifleButton != null) previewRifleButton.gameObject.SetActive(false);
        if (loadoutInfoText != null) loadoutInfoText.gameObject.SetActive(false);

        mainCam = Camera.main;
        if (mainCam != null) orbitCam = mainCam.GetComponent<ThirdPersonOrbitCamBasic>();

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null) playerTransform = player.transform;
        hotbar = FindAnyObjectByType<HotbarManager>();

        CacheBaselineStats();
        WireButtons();
        InitializeSettingsValues();

        if (DeadweightCheckpoint.PendingCheckpointRestore)
        {
            selectedDifficulty = DeadweightCheckpoint.SavedDifficulty;
            ActiveDifficulty = selectedDifficulty;
            ResumeFromCheckpointImmediate();
        }
        else if (DeadweightAutoSave.PendingAutoSaveRestore && DeadweightAutoSave.HasSavedRun)
        {
            DeadweightAutoSave.AutoSaveData peek = DeadweightAutoSave.PeekSavedData();
            if (peek != null)
            {
                selectedDifficulty = (DifficultyTier)Mathf.Clamp(peek.difficulty, 0, 2);
                ActiveDifficulty = selectedDifficulty;
            }
            ResumeFromAutoSaveImmediate();
        }
        else if (showMenuOnStart)
        {
            OpenMainMenu();
        }
        else
        {
            StartGameplayRun();
        }
    }

    void Update()
    {
        if (!IsAnyPanelOpen) return;

        // Guarantee cursor stays unlocked and visible while any Menu/Lobby/Settings screen is open
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (DeadweightAchievementUI.Instance != null && DeadweightAchievementUI.Instance.IsOpen)
        {
            return;
        }

        if (webQuitOverlay != null && webQuitOverlay.activeSelf)
        {
            return;
        }

        // Keyboard shortcuts for convenience alongside mouse clicking
        if (currentMode == ScreenMode.MainMenu && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            OpenLobby();
            return;
        }

        if (currentMode == ScreenMode.Lobby)
        {
            if (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
            {
                OpenMainMenu();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                StartGameplayRun();
                return;
            }
        }

        if (devPasswordOverlay != null && devPasswordOverlay.activeSelf
            && Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
        {
            HideDevPasswordPrompt();
            return;
        }

        if ((currentMode == ScreenMode.SettingsFromMenu || currentMode == ScreenMode.SettingsFromLobby || currentMode == ScreenMode.SettingsFromPause)
            && Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())
        {
            CloseSettings();
            return;
        }

        if (IsMenuOrLobbyOpen && mainCam != null)
        {
            UpdateShowcaseCamera();
        }
    }

    void LateUpdate()
    {
        if (IsMenuOrLobbyOpen && hotbar != null)
        {
            hotbar.RefreshEquippedPoseForPreview();
        }
    }

    private void CacheBaselineStats()
    {
        RifleShooter shooter = FindAnyObjectByType<RifleShooter>();
        if (shooter != null) baseRifleDamage = shooter.damage;

        PlayerHealth hp = FindAnyObjectByType<PlayerHealth>();
        if (hp != null) baseMaxHealth = hp.maxHealth;

        FishingZone zone = FindAnyObjectByType<FishingZone>();
        if (zone != null) baseBossTaps = zone.bossReelTapsRequired;
    }

    public void WireButtons()
    {
        EnsureMainMenuContinueAndAchievementsButtons();
        BindButton(continueRunButton, ContinueFromAutoSave);
        BindButton(enterLobbyButton, OpenLobby);
        BindButton(menuAchievementsButton, OpenAchievementsFromMenu);
        BindButton(menuSettingsButton, () => OpenSettings(ScreenMode.SettingsFromMenu));
        BindButton(menuQuitButton, QuitGame);

        BindButton(previewRodButton, () => PreviewHotbarSlot(1));
        BindButton(previewRifleButton, () => PreviewHotbarSlot(2));
        BindButton(difficultyCycleButton, CycleDifficulty);
        BindButton(storyDifficultyButton, () => SelectDifficulty(DifficultyTier.Story));
        BindButton(standardDifficultyButton, () => SelectDifficulty(DifficultyTier.Standard));
        BindButton(nightmareDifficultyButton, () => SelectDifficulty(DifficultyTier.Nightmare));
        BindButton(startRunButton, StartGameplayRun);
        BindButton(backToMenuButton, OpenMainMenu);

        EnsureAudioBusSlidersInSettings();

        if (volumeSlider != null)
        {
            if (volumeSlider.GetComponent<UISliderDirectControl>() == null)
                volumeSlider.gameObject.AddComponent<UISliderDirectControl>();
            volumeSlider.onValueChanged.RemoveAllListeners();
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        }
        if (musicVolumeSlider != null)
        {
            if (musicVolumeSlider.GetComponent<UISliderDirectControl>() == null)
                musicVolumeSlider.gameObject.AddComponent<UISliderDirectControl>();
            musicVolumeSlider.onValueChanged.RemoveAllListeners();
            musicVolumeSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
        }
        if (sfxVolumeSlider != null)
        {
            if (sfxVolumeSlider.GetComponent<UISliderDirectControl>() == null)
                sfxVolumeSlider.gameObject.AddComponent<UISliderDirectControl>();
            sfxVolumeSlider.onValueChanged.RemoveAllListeners();
            sfxVolumeSlider.onValueChanged.AddListener(OnSfxVolumeChanged);
        }
        if (uiVolumeSlider != null)
        {
            if (uiVolumeSlider.GetComponent<UISliderDirectControl>() == null)
                uiVolumeSlider.gameObject.AddComponent<UISliderDirectControl>();
            uiVolumeSlider.onValueChanged.RemoveAllListeners();
            uiVolumeSlider.onValueChanged.AddListener(OnUiVolumeChanged);
        }
        if (sensitivitySlider != null)
        {
            if (sensitivitySlider.GetComponent<UISliderDirectControl>() == null)
                sensitivitySlider.gameObject.AddComponent<UISliderDirectControl>();
            sensitivitySlider.onValueChanged.RemoveAllListeners();
            sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
        }

        BindButton(fullscreenToggleButton, ToggleFullscreen);
        BindButton(closeSettingsButton, CloseSettings);
    }

    private static void BindButton(Button btn, UnityEngine.Events.UnityAction action)
    {
        if (btn == null) return;
        if (btn.GetComponent<UIButtonHoverFX>() == null)
        {
            UIButtonHoverFX fx = btn.gameObject.AddComponent<UIButtonHoverFX>();
            Image img = btn.GetComponent<Image>();
            if (img != null) fx.baseColor = img.color;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
    }

    private void InitializeSettingsValues()
    {
        DeadweightAudioManager audio = DeadweightAudioManager.GetOrCreate();

        float masterVol = audio != null ? audio.masterVolume : AudioListener.volume;
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(masterVol);
        UpdateVolumeLabel(masterVol);

        float musVol = audio != null ? audio.musicVolume : 0.65f;
        if (musicVolumeSlider != null) musicVolumeSlider.SetValueWithoutNotify(musVol);
        if (musicVolumeValueText != null) musicVolumeValueText.text = $"{Mathf.RoundToInt(musVol * 100f)}%";

        float sfxVol = audio != null ? audio.sfxVolume : 0.85f;
        if (sfxVolumeSlider != null) sfxVolumeSlider.SetValueWithoutNotify(sfxVol);
        if (sfxVolumeValueText != null) sfxVolumeValueText.text = $"{Mathf.RoundToInt(sfxVol * 100f)}%";

        float uiVol = audio != null ? audio.uiVolume : 0.78f;
        if (uiVolumeSlider != null) uiVolumeSlider.SetValueWithoutNotify(uiVol);
        if (uiVolumeValueText != null) uiVolumeValueText.text = $"{Mathf.RoundToInt(uiVol * 100f)}%";

        float sens = orbitCam != null ? orbitCam.horizontalAimingSpeed : 6f;
        if (sensitivitySlider != null)
        {
            sensitivitySlider.minValue = 1f;
            sensitivitySlider.maxValue = 15f;
            sensitivitySlider.SetValueWithoutNotify(sens);
        }
        UpdateSensitivityLabel(sens);
        UpdateFullscreenLabel();
    }

    private void EnsureAudioBusSlidersInSettings()
    {
        if (settingsPanel == null || volumeSlider == null) return;
        Transform root = settingsPanel.transform;

        // Reposition legacy pre-saved scene rows cleanly to fit all 4 volume bus sliders without overlap
        SetAnchoredRowY(root.Find("VolLabel"), 0.82f);
        SetAnchoredRowY(volumeSlider.transform, 0.82f);
        SetAnchoredRowY(volumeValueText != null ? volumeValueText.transform : null, 0.82f);

        if (musicVolumeSlider == null)
        {
            CreateClonedAudioBusRow(root, "Music", "MUSIC VOLUME", 0.75f, out musicVolumeSlider, out musicVolumeValueText);
        }
        if (sfxVolumeSlider == null)
        {
            CreateClonedAudioBusRow(root, "Sfx", "SFX VOLUME", 0.68f, out sfxVolumeSlider, out sfxVolumeValueText);
        }
        if (uiVolumeSlider == null)
        {
            CreateClonedAudioBusRow(root, "Ui", "UI VOLUME", 0.61f, out uiVolumeSlider, out uiVolumeValueText);
        }

        SetAnchoredRowY(root.Find("SensLabel"), 0.54f);
        SetAnchoredRowY(sensitivitySlider != null ? sensitivitySlider.transform : null, 0.54f);
        SetAnchoredRowY(sensitivityValueText != null ? sensitivityValueText.transform : null, 0.54f);
        SetAnchoredRowY(fullscreenToggleButton != null ? fullscreenToggleButton.transform : null, 0.45f);
        SetAnchoredRowY(root.Find("ControlsReference"), 0.26f);
        SetAnchoredRowY(closeSettingsButton != null ? closeSettingsButton.transform : null, 0.09f);
    }

    private void CreateClonedAudioBusRow(Transform parent, string key, string labelTitle, float anchorY, out Slider outSlider, out TextMeshProUGUI outVal)
    {
        outSlider = null;
        outVal = null;

        Transform existingSlider = parent.Find($"{key}VolumeSlider");
        if (existingSlider != null)
        {
            outSlider = existingSlider.GetComponent<Slider>();
            Transform existingVal = parent.Find($"{key}VolumeValue");
            if (existingVal != null) outVal = existingVal.GetComponent<TextMeshProUGUI>();
            return;
        }

        Transform srcLabel = parent.Find("VolLabel");
        if (srcLabel != null)
        {
            GameObject lblCopy = Instantiate(srcLabel.gameObject, parent);
            lblCopy.name = $"{key}VolLabel";
            TextMeshProUGUI tmp = lblCopy.GetComponent<TextMeshProUGUI>();
            if (tmp != null) { tmp.text = labelTitle; tmp.fontSize = 19; }
            SetAnchoredRowY(lblCopy.transform, anchorY);
        }

        GameObject sliderCopy = Instantiate(volumeSlider.gameObject, parent);
        sliderCopy.name = $"{key}VolumeSlider";
        outSlider = sliderCopy.GetComponent<Slider>();
        if (outSlider != null)
        {
            outSlider.minValue = 0f;
            outSlider.maxValue = 1f;
        }
        SetAnchoredRowY(sliderCopy.transform, anchorY);

        if (volumeValueText != null)
        {
            GameObject valCopy = Instantiate(volumeValueText.gameObject, parent);
            valCopy.name = $"{key}VolumeValue";
            outVal = valCopy.GetComponent<TextMeshProUGUI>();
            if (outVal != null) { outVal.text = "80%"; outVal.fontSize = 19; }
            SetAnchoredRowY(valCopy.transform, anchorY);
        }
    }

    private static void SetAnchoredRowY(Transform t, float anchorY)
    {
        if (t == null) return;
        RectTransform rt = t as RectTransform;
        if (rt == null) return;
        rt.anchorMin = new Vector2(rt.anchorMin.x, anchorY);
        rt.anchorMax = new Vector2(rt.anchorMax.x, anchorY);
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 0f);
    }

    public void OpenMainMenu()
    {
        currentMode = ScreenMode.MainMenu;

        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (webQuitOverlay != null) webQuitOverlay.SetActive(false);
        AudioListener.pause = false;

        RefreshContinueButtonState();
        RefreshAchievementsButtonLabel();
        SetGameplayWorldState(activeGameplay: false);
        GameFlowManager.Instance?.SetMenuOrLobbyState(inLobby: false);
    }

    private void EnsureMainMenuContinueAndAchievementsButtons()
    {
        if (mainMenuPanel == null) return;

        if (continueRunButton == null)
        {
            Transform existingCont = mainMenuPanel.transform.Find("MenuContinueBtn");
            if (existingCont != null)
            {
                continueRunButton = existingCont.GetComponent<Button>();
            }
            else
            {
                continueRunButton = DeadweightUIBuilder.CreateButton(
                    mainMenuPanel.transform, "MenuContinueBtn", "CONTINUE GAME",
                    new Vector2(0.5f, 0.65f), new Vector2(460f, 60f), new Color(0.18f, 0.44f, 0.32f, 1f), 22);
            }
        }

        if (menuAchievementsButton == null)
        {
            Transform existing = mainMenuPanel.transform.Find("MenuAchievementsBtn");
            if (existing != null)
            {
                menuAchievementsButton = existing.GetComponent<Button>();
            }
            else
            {
                menuAchievementsButton = DeadweightUIBuilder.CreateButton(
                    mainMenuPanel.transform, "MenuAchievementsBtn", "ACHIEVEMENTS",
                    new Vector2(0.5f, 0.45f), new Vector2(460f, 56f), new Color(0.32f, 0.25f, 0.14f, 1f), 21);
            }
        }

        RefreshContinueButtonState();
        RefreshAchievementsButtonLabel();
    }

    private void RefreshContinueButtonState()
    {
        bool hasSave = DeadweightAutoSave.HasSavedRun;
        if (continueRunButton != null)
        {
            continueRunButton.gameObject.SetActive(hasSave);
            if (hasSave)
            {
                DeadweightAutoSave.AutoSaveData peek = DeadweightAutoSave.PeekSavedData();
                TextMeshProUGUI lbl = continueRunButton.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                {
                    int day = peek != null ? Mathf.Clamp(peek.currentDay, 1, 5) : 1;
                    lbl.text = $"CONTINUE  (DAY {day})";
                }
            }
        }

        TextMeshProUGUI playLbl = enterLobbyButton != null ? enterLobbyButton.GetComponentInChildren<TextMeshProUGUI>() : null;
        if (playLbl != null)
        {
            playLbl.text = hasSave ? "NEW GAME — ENTER LOBBY" : "PLAY — ENTER LOBBY";
        }

        if (hasSave)
        {
            SetMenuButtonAnchorY(continueRunButton, 0.65f);
            SetMenuButtonAnchorY(enterLobbyButton, 0.53f);
            SetMenuButtonAnchorY(menuAchievementsButton, 0.415f);
            SetMenuButtonAnchorY(menuSettingsButton, 0.305f);
            SetMenuButtonAnchorY(menuQuitButton, 0.195f);
        }
        else
        {
            SetMenuButtonAnchorY(enterLobbyButton, 0.58f);
            SetMenuButtonAnchorY(menuAchievementsButton, 0.45f);
            SetMenuButtonAnchorY(menuSettingsButton, 0.33f);
            SetMenuButtonAnchorY(menuQuitButton, 0.21f);
        }
    }

    public void ContinueFromAutoSave()
    {
        if (!DeadweightAutoSave.HasSavedRun)
        {
            OpenLobby();
            return;
        }
        DeadweightAutoSave.AutoSaveData peek = DeadweightAutoSave.PeekSavedData();
        if (peek != null)
        {
            selectedDifficulty = (DifficultyTier)Mathf.Clamp(peek.difficulty, 0, 2);
            ActiveDifficulty = selectedDifficulty;
        }
        ResumeFromAutoSaveImmediate();
    }

    private void ResumeFromAutoSaveImmediate()
    {
        ApplyLobbyModifiers();

        currentMode = ScreenMode.Hidden;
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(false);

        if (hotbar != null) hotbar.SelectSlot(0);

        SetGameplayWorldState(activeGameplay: true);
        GameFlowManager.Instance?.BeginFromAutoSave();
    }

    private static void SetMenuButtonAnchorY(Button btn, float anchorY)
    {
        if (btn == null) return;
        RectTransform rt = btn.GetComponent<RectTransform>();
        if (rt == null) return;
        rt.anchorMin = new Vector2(rt.anchorMin.x, anchorY);
        rt.anchorMax = new Vector2(rt.anchorMax.x, anchorY);
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 0f);
    }

    private void RefreshAchievementsButtonLabel()
    {
        if (menuAchievementsButton == null) return;
        DeadweightAchievementManager mgr = DeadweightAchievementManager.GetOrCreate();
        TextMeshProUGUI lbl = menuAchievementsButton.GetComponentInChildren<TextMeshProUGUI>();
        if (lbl != null && mgr != null)
        {
            lbl.text = $"ACHIEVEMENTS ({mgr.UnlockedCount}/{mgr.TotalCount})";
        }
    }

    private void OpenAchievementsFromMenu()
    {
        DeadweightAchievementUI.GetOrCreate()?.OpenFromMenuPanel(mainMenuPanel);
    }

    public void OpenLobby()
    {
        currentMode = ScreenMode.Lobby;

        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SetGameplayWorldState(activeGameplay: false);
        GameFlowManager.Instance?.SetMenuOrLobbyState(inLobby: true);

        PreviewHotbarSlot(1);
        RefreshLobbyLabels();
    }

    public void OpenSettingsFromPause()
    {
        if (GameFlowManager.Instance != null && GameFlowManager.Instance.pausePanel != null)
        {
            GameFlowManager.Instance.pausePanel.SetActive(false);
        }
        OpenSettings(ScreenMode.SettingsFromPause);
    }

    private void OpenSettings(ScreenMode mode)
    {
        currentMode = mode;
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);
        EnsureDevPanelAccessUI();
        HideDevPasswordPrompt();
        UpdateFullscreenLabel();
    }

    // ------------------------------------------------------------------
    // Developer Panel access (password protected, Settings only)
    // ------------------------------------------------------------------

    private void EnsureDevPanelAccessUI()
    {
        if (settingsPanel == null || devPanelAccessButton != null) return;

        Transform panel = settingsPanel.transform;

        // Small, low-key button in the bottom-right corner of Settings
        devPanelAccessButton = DeadweightUIBuilder.CreateButton(panel, "DevPanelAccessBtn", "DEVELOPER PANEL",
            new Vector2(0.86f, 0.10f), new Vector2(210f, 44f), new Color(0.16f, 0.12f, 0.24f, 1f), 16);
        BindButton(devPanelAccessButton, ShowDevPasswordPrompt);

        // Password overlay (covers the whole Settings panel so nothing behind it can be clicked)
        devPasswordOverlay = DeadweightUIBuilder.CreatePanel(panel, "DevPasswordOverlay", Vector2.zero, Vector2.one, new Color(0f, 0f, 0f, 0.995f));
        Transform overlay = devPasswordOverlay.transform;

        DeadweightUIBuilder.CreateLabel(overlay, "DevPwHeader", "DEVELOPER ACCESS", new Vector2(0.5f, 0.66f), new Vector2(0.5f, 0.66f), Vector2.zero, 32, TextAlignmentOptions.Center, 700f, Color.white);
        DeadweightUIBuilder.CreateLabel(overlay, "DevPwHint", "Enter password", new Vector2(0.5f, 0.58f), new Vector2(0.5f, 0.58f), Vector2.zero, 19, TextAlignmentOptions.Center, 600f, new Color(0.80f, 0.84f, 0.90f));

        devPasswordField = CreatePasswordField(overlay, new Vector2(0.5f, 0.49f), new Vector2(380f, 54f));
        devPasswordField.onSubmit.AddListener(_ => SubmitDevPassword());

        devPasswordErrorText = DeadweightUIBuilder.CreateLabel(overlay, "DevPwError", "", new Vector2(0.5f, 0.41f), new Vector2(0.5f, 0.41f), Vector2.zero, 18, TextAlignmentOptions.Center, 600f, new Color(1f, 0.42f, 0.42f));

        Button unlockBtn = DeadweightUIBuilder.CreateButton(overlay, "DevPwUnlockBtn", "UNLOCK", new Vector2(0.40f, 0.31f), new Vector2(200f, 52f), new Color(0.18f, 0.32f, 0.22f, 1f), 20);
        BindButton(unlockBtn, SubmitDevPassword);

        Button cancelBtn = DeadweightUIBuilder.CreateButton(overlay, "DevPwCancelBtn", "CANCEL", new Vector2(0.60f, 0.31f), new Vector2(200f, 52f), new Color(0.55f, 0.15f, 0.18f, 1f), 20);
        BindButton(cancelBtn, HideDevPasswordPrompt);

        devPasswordOverlay.SetActive(false);
    }

    private static TMP_InputField CreatePasswordField(Transform parent, Vector2 anchorCenter, Vector2 size)
    {
        GameObject fieldObj = new GameObject("DevPasswordField");
        fieldObj.transform.SetParent(parent, false);
        RectTransform rt = fieldObj.AddComponent<RectTransform>();
        rt.anchorMin = anchorCenter;
        rt.anchorMax = anchorCenter;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        Image bg = fieldObj.AddComponent<Image>();
        bg.color = new Color(0.10f, 0.11f, 0.14f, 1f);
        bg.raycastTarget = true;

        GameObject area = new GameObject("Text Area");
        area.transform.SetParent(fieldObj.transform, false);
        RectTransform areaRt = area.AddComponent<RectTransform>();
        areaRt.anchorMin = Vector2.zero;
        areaRt.anchorMax = Vector2.one;
        areaRt.offsetMin = new Vector2(14f, 6f);
        areaRt.offsetMax = new Vector2(-14f, -6f);
        area.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = DeadweightUIBuilder.CreateLabel(area.transform, "Placeholder", "Password...", Vector2.zero, Vector2.one, Vector2.zero, 22, TextAlignmentOptions.MidlineLeft, 0f, new Color(0.6f, 0.62f, 0.66f, 0.7f), 0f);
        placeholder.fontStyle = FontStyles.Italic;
        TextMeshProUGUI text = DeadweightUIBuilder.CreateLabel(area.transform, "Text", "", Vector2.zero, Vector2.one, Vector2.zero, 22, TextAlignmentOptions.MidlineLeft, 0f, Color.white, 0f);

        // Keep inactive while adding & wiring TMP_InputField so OnEnable sees textComponent/textViewport ready
        fieldObj.SetActive(false);
        TMP_InputField input = fieldObj.AddComponent<TMP_InputField>();
        input.targetGraphic = bg;
        input.textViewport = areaRt;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.contentType = TMP_InputField.ContentType.Password;
        input.asteriskChar = '*';
        input.characterLimit = 24;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.restoreOriginalTextOnEscape = false;
        fieldObj.SetActive(true);
        return input;
    }

    private void ShowDevPasswordPrompt()
    {
        if (devPasswordOverlay == null) return;

        devPasswordOverlay.SetActive(true);
        devPasswordOverlay.transform.SetAsLastSibling();
        if (devPasswordErrorText != null) devPasswordErrorText.text = "";
        if (devPasswordField != null)
        {
            devPasswordField.text = "";
            devPasswordField.Select();
            devPasswordField.ActivateInputField();
        }
    }

    private void HideDevPasswordPrompt()
    {
        if (devPasswordField != null) devPasswordField.text = "";
        if (devPasswordOverlay != null) devPasswordOverlay.SetActive(false);
    }

    private void SubmitDevPassword()
    {
        string entered = devPasswordField != null ? devPasswordField.text : "";
        if (!DeadweightDevPreviewPanel.TryUnlock(entered))
        {
            if (devPasswordErrorText != null) devPasswordErrorText.text = "Incorrect password";
            if (devPasswordField != null)
            {
                devPasswordField.text = "";
                devPasswordField.ActivateInputField();
            }
            return;
        }

        HideDevPasswordPrompt();
        CloseSettings();
        DeadweightDevPreviewPanel.OpenUnlockedPanel();
    }

    private void CloseSettings()
    {
        if (currentMode == ScreenMode.SettingsFromLobby)
        {
            OpenLobby();
        }
        else if (currentMode == ScreenMode.SettingsFromPause)
        {
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (menuCanvasRoot != null) menuCanvasRoot.SetActive(false);
            if (GameFlowManager.Instance != null && GameFlowManager.Instance.pausePanel != null)
            {
                GameFlowManager.Instance.pausePanel.SetActive(true);
            }
            currentMode = ScreenMode.Hidden;
        }
        else
        {
            OpenMainMenu();
        }
    }

    private void PreviewHotbarSlot(int slotIndex)
    {
        if (slotIndex == 2 && (BlackwaterLoopManager.Instance == null || !BlackwaterLoopManager.Instance.gunUnlocked))
        {
            return;
        }
        if (hotbar != null)
        {
            hotbar.SelectSlot(slotIndex);
        }

        if (loadoutInfoText != null)
        {
            loadoutInfoText.text = slotIndex == 1
                ? "<b>EQUIPPED PREVIEW: WOODEN FISHING ROD [Slot 2]</b>\nAim over water and hold [Left Click] to cast & reel catches ([Right Click] cancels)."
                : "<b>EQUIPPED PREVIEW: OLD HUNTING RIFLE [Slot 3]</b>\nHold [Right Click] to aim, then press [Left Click] to fire (10-round mag, [R] reload).";
        }
    }

    private void SelectDifficulty(DifficultyTier tier)
    {
        selectedDifficulty = tier;
        ActiveDifficulty = selectedDifficulty;
        RefreshLobbyLabels();
    }

    private void CycleDifficulty()
    {
        selectedDifficulty = (DifficultyTier)(((int)selectedDifficulty + 1) % 3);
        ActiveDifficulty = selectedDifficulty;
        RefreshLobbyLabels();
    }

    private void RefreshLobbyLabels()
    {
        if (perkCycleButton != null) perkCycleButton.gameObject.SetActive(false);
        if (previewRodButton != null) previewRodButton.gameObject.SetActive(false);
        if (previewRifleButton != null) previewRifleButton.gameObject.SetActive(false);
        if (loadoutInfoText != null) loadoutInfoText.gameObject.SetActive(false);

        UpdateDifficultyOptionVisual(
            storyDifficultyButton,
            DifficultyTier.Story,
            "STORY",
            "#9AE6B4",
            "Lighter shadows (max 1 active), forgiving sanity pace & 2-act boss encounter.",
            new Color(0.62f, 0.80f, 0.70f, 1f),
            new Color(0.56f, 0.58f, 0.62f, 0.92f));

        UpdateDifficultyOptionVisual(
            standardDifficultyButton,
            DifficultyTier.Standard,
            "STANDARD  (Recommended)",
            "#A8D4FF",
            "Thrilling shadow chases, full 5-day tension & intense 3-act boss fight.",
            new Color(0.62f, 0.74f, 0.88f, 1f),
            new Color(0.56f, 0.58f, 0.62f, 0.92f));

        UpdateDifficultyOptionVisual(
            nightmareDifficultyButton,
            DifficultyTier.Nightmare,
            "NIGHTMARE",
            "#FF9A92",
            "Relentless shadows (up to 3–4 at peak), faster dread & brutal 3-act boss.",
            new Color(0.90f, 0.56f, 0.58f, 1f),
            new Color(0.56f, 0.58f, 0.62f, 0.92f));

        if (difficultyLabelText != null)
        {
            switch (selectedDifficulty)
            {
                case DifficultyTier.Story:
                    difficultyLabelText.text = "DIFFICULTY: Story (Lighter Shadows)  [Click to Change]";
                    break;
                case DifficultyTier.Standard:
                    difficultyLabelText.text = "DIFFICULTY: Standard (Balanced Horror)  [Click to Change]";
                    break;
                case DifficultyTier.Nightmare:
                    difficultyLabelText.text = "DIFFICULTY: Nightmare (Relentless Shadows)  [Click to Change]";
                    break;
            }
        }

        // Keep Start Day 1 always clickable so the player can launch immediately
        if (startRunButton != null)
        {
            startRunButton.interactable = true;
        }
    }

    private void UpdateDifficultyOptionVisual(
        Button btn,
        DifficultyTier tier,
        string title,
        string titleHex,
        string description,
        Color selectedTint,
        Color unselectedTint)
    {
        if (btn == null) return;

        bool isSelected = selectedDifficulty == tier;
        Image img = btn.GetComponent<Image>();
        Color targetTint = isSelected ? selectedTint : unselectedTint;
        if (img != null)
        {
            Sprite targetSprite = isSelected
                ? (BlackwaterUITheme.ButtonHover ?? BlackwaterUITheme.ButtonNormal)
                : BlackwaterUITheme.ButtonNormal;
            if (targetSprite != null)
            {
                BlackwaterUITheme.ApplySlicedSprite(img, targetSprite, targetTint);
            }
            else
            {
                img.color = targetTint;
            }
        }

        UIButtonHoverFX fx = btn.GetComponent<UIButtonHoverFX>();
        if (fx != null)
        {
            fx.baseColor = targetTint;
        }

        TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
        if (lbl != null)
        {
            string badge = isSelected ? $"   <color={titleHex}><b>[SELECTED]</b></color>" : "";
            string titleColor = isSelected ? titleHex : "#DCD8CE";
            string descColor = isSelected ? "#F2EFE6" : "#A2AAB4";
            lbl.text = $"<b><size=20><color={titleColor}>{title}</color></size></b>{badge}\n<size=16><color={descColor}>{description}</color></size>";
        }
    }

    private void ResumeFromCheckpointImmediate()
    {
        ApplyLobbyModifiers();

        currentMode = ScreenMode.Hidden;
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(false);

        if (hotbar != null) hotbar.SelectSlot(0);

        SetGameplayWorldState(activeGameplay: true);
        GameFlowManager.Instance?.BeginFromDay3Checkpoint();
    }

    public void StartGameplayRun()
    {
        ApplyLobbyModifiers();

        currentMode = ScreenMode.Hidden;
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(false);

        if (hotbar != null) hotbar.SelectSlot(0);

        SetGameplayWorldState(activeGameplay: true);
        GameFlowManager.Instance?.BeginGameplayFromLobby();
    }

    public void ForceDismissMenuForDevPreview()
    {
        currentMode = ScreenMode.Hidden;
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(false);
        SetGameplayWorldState(activeGameplay: true);
        GameFlowManager.Instance?.ForceEnterGameplayImmediate();
    }

    private void ApplyLobbyModifiers()
    {
        ActiveDifficulty = selectedDifficulty;
        InsanityManager insanity = InsanityManager.Instance;
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
        FishingZone[] zones = FindObjectsByType<FishingZone>(FindObjectsInactive.Include);
        RifleShooter shooter = FindAnyObjectByType<RifleShooter>();
        PlayerHealth health = FindAnyObjectByType<PlayerHealth>();

        if (insanity != null)
        {
            switch (selectedDifficulty)
            {
                case DifficultyTier.Story:
                    insanity.insanityPerCatch = 34f;
                    break;
                case DifficultyTier.Standard:
                    insanity.insanityPerCatch = 25f;
                    break;
                case DifficultyTier.Nightmare:
                    insanity.insanityPerCatch = 20f;
                    break;
            }
        }

        if (spawner != null)
        {
            spawner.maxActiveAtPeak = selectedDifficulty == DifficultyTier.Story ? 1
                                    : selectedDifficulty == DifficultyTier.Nightmare ? 3 : 2;
        }

        if (shooter != null && baseRifleDamage > 0f)
        {
            shooter.damage = baseRifleDamage;
            shooter.perkDamageMultiplier = 1f;
        }

        if (health != null && baseMaxHealth > 0f)
        {
            health.maxHealth = baseMaxHealth;
            health.Heal(health.maxHealth);
        }

        foreach (FishingZone zone in zones)
        {
            if (zone == null) continue;
            zone.hasReinforcedTacklePerk = false;
            zone.ApplyDifficultyBaseline();
            int harderBossTaps = Mathf.Max(12, Mathf.Max(baseBossTaps, zone.bossReelTapsRequired));
            zone.bossReelTapsRequired = selectedDifficulty == DifficultyTier.Nightmare ? harderBossTaps + 3 : harderBossTaps;
            zone.bossStruggleDecayRate = Mathf.Max(zone.bossStruggleDecayRate, 1.0f);
            zone.maxBiteDelay = Mathf.Max(zone.maxBiteDelay, 4.5f);
        }
    }

    private void SetGameplayWorldState(bool activeGameplay)
    {
        if (orbitCam != null) orbitCam.enabled = activeGameplay;

        if (playerTransform != null)
        {
            BasicBehaviour bb = playerTransform.GetComponent<BasicBehaviour>();
            if (bb != null) bb.enabled = activeGameplay;

            MoveBehaviour mb = playerTransform.GetComponent<MoveBehaviour>();
            if (mb != null) mb.enabled = activeGameplay;

            AimBehaviourBasic ab = playerTransform.GetComponent<AimBehaviourBasic>();
            if (ab != null) ab.enabled = activeGameplay;

            PlayerInteraction pi = playerTransform.GetComponent<PlayerInteraction>();
            if (pi != null)
            {
                if (!activeGameplay && pi.promptRoot != null) pi.promptRoot.SetActive(false);
                pi.enabled = activeGameplay;
            }

            RifleShooter rs = playerTransform.GetComponent<RifleShooter>();
            if (rs != null) rs.enabled = activeGameplay;
        }

        if (hotbar != null)
        {
            hotbar.enabled = activeGameplay;
            if (hotbar.slotRects != null)
            {
                foreach (RectTransform rt in hotbar.slotRects)
                {
                    if (rt != null) rt.gameObject.SetActive(activeGameplay);
                }
            }
            if (hotbar.selectionIndicator != null)
            {
                hotbar.selectionIndicator.gameObject.SetActive(activeGameplay);
            }
        }

        if (DeadweightHUD.Instance != null)
        {
            DeadweightHUD.Instance.gameObject.SetActive(activeGameplay);
        }

        if (extraGameplayUIRoots != null)
        {
            foreach (GameObject go in extraGameplayUIRoots)
            {
                if (go != null) go.SetActive(activeGameplay);
            }
        }

        Time.timeScale = 1f;
        if (activeGameplay)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void UpdateShowcaseCamera()
    {
        Vector3 targetPos;
        Quaternion targetRot;

        bool lobbyFraming = currentMode == ScreenMode.Lobby || currentMode == ScreenMode.SettingsFromLobby;

        if (lobbyFraming)
        {
            if (lobbyCameraPoint != null)
            {
                targetPos = lobbyCameraPoint.position;
                targetRot = lobbyCameraPoint.rotation;
            }
            else if (playerTransform != null)
            {
                float sway = Mathf.Sin(Time.unscaledTime * 0.9f) * 0.06f;
                // LobbyPanel covers x=[0.43, 0.95], so offset camera to -playerTransform.right
                // (camera's right) to frame the character in the open left area (~22-25% screen width).
                targetPos = playerTransform.position + playerTransform.forward * 2.75f - playerTransform.right * (1.25f - sway) + Vector3.up * 1.38f;
                Vector3 lookTarget = playerTransform.position + Vector3.up * 1.18f - playerTransform.right * 1.45f;
                targetRot = Quaternion.LookRotation((lookTarget - targetPos).normalized);
            }
            else
            {
                return;
            }
        }
        else
        {
            if (menuCameraPoint != null)
            {
                float drift = Mathf.Sin(Time.unscaledTime * 0.45f) * 0.35f;
                targetPos = menuCameraPoint.position + menuCameraPoint.right * drift;
                targetRot = menuCameraPoint.rotation;
            }
            else if (playerTransform != null)
            {
                float angle = Time.unscaledTime * 4.5f;
                Vector3 orbitOffset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 4.5f, -8.5f);
                targetPos = playerTransform.position + orbitOffset;
                targetRot = Quaternion.LookRotation(((playerTransform.position + Vector3.up * 1.4f) - targetPos).normalized);
            }
            else
            {
                return;
            }
        }

        mainCam.transform.position = Vector3.Lerp(mainCam.transform.position, targetPos, Time.unscaledDeltaTime * cameraTransitionSpeed);
        mainCam.transform.rotation = Quaternion.Slerp(mainCam.transform.rotation, targetRot, Time.unscaledDeltaTime * cameraTransitionSpeed);
    }

    private void OnVolumeChanged(float val)
    {
        DeadweightAudioManager.GetOrCreate()?.SetMasterVolume(Mathf.Clamp01(val));
        UpdateVolumeLabel(val);
    }

    private void OnMusicVolumeChanged(float val)
    {
        DeadweightAudioManager.GetOrCreate()?.SetMusicVolume(Mathf.Clamp01(val));
        if (musicVolumeValueText != null) musicVolumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
    }

    private void OnSfxVolumeChanged(float val)
    {
        DeadweightAudioManager.GetOrCreate()?.SetSfxVolume(Mathf.Clamp01(val));
        if (sfxVolumeValueText != null) sfxVolumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
    }

    private void OnUiVolumeChanged(float val)
    {
        DeadweightAudioManager.GetOrCreate()?.SetUiVolume(Mathf.Clamp01(val));
        if (uiVolumeValueText != null) uiVolumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
    }

    private void UpdateVolumeLabel(float val)
    {
        if (volumeValueText != null) volumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
    }

    private void OnSensitivityChanged(float val)
    {
        if (orbitCam != null)
        {
            orbitCam.horizontalAimingSpeed = val;
            orbitCam.verticalAimingSpeed = val;
        }
        UpdateSensitivityLabel(val);
    }

    private void UpdateSensitivityLabel(float val)
    {
        if (sensitivityValueText != null) sensitivityValueText.text = $"{val:0.0}";
    }

    private void ToggleFullscreen()
    {
        Screen.fullScreen = !Screen.fullScreen;
        UpdateFullscreenLabel();
    }

    private void UpdateFullscreenLabel()
    {
        if (fullscreenValueText != null)
        {
            fullscreenValueText.text = Screen.fullScreen ? "FULLSCREEN: ON" : "FULLSCREEN: WINDOWED";
        }
    }

    public void QuitGame()
    {
        DeadweightAutoSave.SaveCurrentRunIfSafe(forceImmediate: true);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_WEBGL
        TryWebGLQuit();
#else
        Application.Quit();
#endif
    }

    private void TryWebGLQuit()
    {
        Screen.fullScreen = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        AudioListener.pause = true;
        Time.timeScale = 0f;

#if UNITY_WEBGL && !UNITY_EDITOR
        try
        {
            DeadweightWebQuit_TryQuit();
        }
        catch { }
#endif

        ShowWebQuitOverlay();
    }

    private void ShowWebQuitOverlay()
    {
        if (GameFlowManager.Instance != null && GameFlowManager.Instance.pausePanel != null)
        {
            GameFlowManager.Instance.pausePanel.SetActive(false);
        }
        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        if (webQuitOverlay == null && menuCanvasRoot != null)
        {
            webQuitOverlay = DeadweightUIBuilder.CreatePanel(
                menuCanvasRoot.transform, "WebQuitOverlay", Vector2.zero, Vector2.one, new Color(0.02f, 0.03f, 0.04f, 0.98f));

            DeadweightUIBuilder.CreateLabel(webQuitOverlay.transform, "QuitTitle", "THANKS FOR PLAYING",
                new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), Vector2.zero, 44, TextAlignmentOptions.Center, 900f, new Color(0.95f, 0.91f, 0.88f));

            DeadweightUIBuilder.CreateLabel(webQuitOverlay.transform, "QuitSubtitle", "DEADWEIGHT",
                new Vector2(0.5f, 0.54f), new Vector2(0.5f, 0.54f), Vector2.zero, 24, TextAlignmentOptions.Center, 700f, new Color(0.82f, 0.38f, 0.38f));

            DeadweightUIBuilder.CreateLabel(webQuitOverlay.transform, "QuitHint",
                "Your progress and achievements have been saved.\nYou can now safely close this browser tab.",
                new Vector2(0.5f, 0.43f), new Vector2(0.5f, 0.43f), Vector2.zero, 20, TextAlignmentOptions.Center, 900f, new Color(0.76f, 0.80f, 0.85f), 80f);

            Button returnBtn = DeadweightUIBuilder.CreateButton(webQuitOverlay.transform, "WebQuitReturnBtn",
                "RETURN TO MAIN MENU", new Vector2(0.5f, 0.28f), new Vector2(360f, 58f), new Color(0.22f, 0.28f, 0.36f, 1f), 20);
            BindButton(returnBtn, () =>
            {
                AudioListener.pause = false;
                Time.timeScale = 1f;
                if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentState != GameFlowManager.GameState.MainMenu)
                {
                    GameFlowManager.Instance.RestartCurrentScene();
                }
                else
                {
                    OpenMainMenu();
                }
            });
        }

        if (webQuitOverlay != null)
        {
            webQuitOverlay.SetActive(true);
            webQuitOverlay.transform.SetAsLastSibling();
        }
    }
}
