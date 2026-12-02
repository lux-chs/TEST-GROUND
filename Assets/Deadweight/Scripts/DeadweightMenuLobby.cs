using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
    public Button enterLobbyButton;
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
    public Button startRunButton;
    public Button backToMenuButton;

    [Header("Settings Controls")]
    public Slider volumeSlider;
    public TextMeshProUGUI volumeValueText;
    public Slider sensitivitySlider;
    public TextMeshProUGUI sensitivityValueText;
    public Button fullscreenToggleButton;
    public TextMeshProUGUI fullscreenValueText;
    public Button closeSettingsButton;

    [Header("Optional Gameplay Canvases Hidden in Menu")]
    public GameObject[] extraGameplayUIRoots;

    private ScreenMode currentMode = ScreenMode.Hidden;
    private SupplyPerk selectedPerk = SupplyPerk.ReinforcedTackle;
    private DifficultyTier selectedDifficulty = DifficultyTier.Standard;

    private Camera mainCam;
    private ThirdPersonOrbitCamBasic orbitCam;
    private Transform playerTransform;
    private HotbarManager hotbar;

    private float baseRifleDamage = -1f;
    private float baseMaxHealth = -1f;
    private int baseBossTaps = -1;

    public bool IsMenuOrLobbyOpen => currentMode == ScreenMode.MainMenu
                                     || currentMode == ScreenMode.Lobby
                                     || currentMode == ScreenMode.SettingsFromMenu
                                     || currentMode == ScreenMode.SettingsFromLobby;

    public bool IsAnyPanelOpen => currentMode != ScreenMode.Hidden;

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

        if (menuCanvasRoot == null || enterLobbyButton == null || startRunButton == null)
        {
            DeadweightUIBuilder.BuildMenuAndLobbyCanvas(this);
        }

        if (lobbyPanel != null)
        {
            Transform legacyReady = lobbyPanel.transform.Find("ReadyToggleBtn");
            if (legacyReady != null) legacyReady.gameObject.SetActive(false);
        }

        mainCam = Camera.main;
        if (mainCam != null) orbitCam = mainCam.GetComponent<ThirdPersonOrbitCamBasic>();

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null) playerTransform = player.transform;
        hotbar = FindAnyObjectByType<HotbarManager>();

        CacheBaselineStats();
        WireButtons();
        InitializeSettingsValues();

        if (showMenuOnStart)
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

        // Keyboard shortcuts for convenience alongside mouse clicking
        if (currentMode == ScreenMode.MainMenu && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            OpenLobby();
            return;
        }

        if (currentMode == ScreenMode.Lobby)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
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

        if ((currentMode == ScreenMode.SettingsFromMenu || currentMode == ScreenMode.SettingsFromLobby || currentMode == ScreenMode.SettingsFromPause)
            && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseSettings();
            return;
        }

        if (IsMenuOrLobbyOpen && mainCam != null)
        {
            UpdateShowcaseCamera();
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
        BindButton(enterLobbyButton, OpenLobby);
        BindButton(menuSettingsButton, () => OpenSettings(ScreenMode.SettingsFromMenu));
        BindButton(menuQuitButton, QuitGame);

        BindButton(previewRodButton, () => PreviewHotbarSlot(0));
        BindButton(previewRifleButton, () => PreviewHotbarSlot(1));
        BindButton(perkCycleButton, CyclePerk);
        BindButton(difficultyCycleButton, CycleDifficulty);
        BindButton(startRunButton, StartGameplayRun);
        BindButton(backToMenuButton, OpenMainMenu);

        if (volumeSlider != null)
        {
            if (volumeSlider.GetComponent<UISliderDirectControl>() == null)
                volumeSlider.gameObject.AddComponent<UISliderDirectControl>();
            volumeSlider.onValueChanged.RemoveAllListeners();
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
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
        float vol = AudioListener.volume;
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(vol);
        UpdateVolumeLabel(vol);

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

    public void OpenMainMenu()
    {
        currentMode = ScreenMode.MainMenu;

        if (menuCanvasRoot != null) menuCanvasRoot.SetActive(true);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SetGameplayWorldState(activeGameplay: false);
        GameFlowManager.Instance?.SetMenuOrLobbyState(inLobby: false);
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

        PreviewHotbarSlot(0);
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
        UpdateFullscreenLabel();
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
        if (hotbar != null)
        {
            hotbar.SelectSlot(slotIndex);
        }

        if (loadoutInfoText != null)
        {
            loadoutInfoText.text = slotIndex == 0
                ? "<b>EQUIPPED PREVIEW: OLD FISHING ROD [Slot 1]</b>\nCast from the wooden dock with [E] or [Left Click] to reel in catches."
                : "<b>EQUIPPED PREVIEW: HUNTING RIFLE [Slot 2]</b>\nHold [Right Click] to aim, then press [Left Click] to fire (12-round mag, [R] reload).";
        }
    }

    private void CyclePerk()
    {
        selectedPerk = (SupplyPerk)(((int)selectedPerk + 1) % 3);
        RefreshLobbyLabels();
    }

    private void CycleDifficulty()
    {
        selectedDifficulty = (DifficultyTier)(((int)selectedDifficulty + 1) % 3);
        RefreshLobbyLabels();
    }

    private void RefreshLobbyLabels()
    {
        if (perkLabelText != null)
        {
            switch (selectedPerk)
            {
                case SupplyPerk.ReinforcedTackle:
                    perkLabelText.text = "SUPPLY PERK: Reinforced Tackle (Faster Bite & Easier Boss Reel)  [Click to Change]";
                    break;
                case SupplyPerk.HollowPointShells:
                    perkLabelText.text = "SUPPLY PERK: Hollow-Point Shells (+30% Rifle Damage)  [Click to Change]";
                    break;
                case SupplyPerk.HeavyRaincoat:
                    perkLabelText.text = "SUPPLY PERK: Heavy Raincoat (140 Max HP)  [Click to Change]";
                    break;
            }
        }

        if (difficultyLabelText != null)
        {
            switch (selectedDifficulty)
            {
                case DifficultyTier.Story:
                    difficultyLabelText.text = "DIFFICULTY: Story (3 Catches to Peak, Lighter Shadows)  [Click to Change]";
                    break;
                case DifficultyTier.Standard:
                    difficultyLabelText.text = "DIFFICULTY: Standard (4 Days to Peak, Balanced Horror)  [Click to Change]";
                    break;
                case DifficultyTier.Nightmare:
                    difficultyLabelText.text = "DIFFICULTY: Nightmare (5 Days to Peak, Relentless Shadows)  [Click to Change]";
                    break;
            }
        }

        // Keep Start Day 1 always clickable so the player can launch immediately
        if (startRunButton != null)
        {
            startRunButton.interactable = true;
        }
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

    private void ApplyLobbyModifiers()
    {
        InsanityManager insanity = InsanityManager.Instance;
        EnemySpawner spawner = FindAnyObjectByType<EnemySpawner>();
        FishingZone zone = FindAnyObjectByType<FishingZone>();
        RifleShooter shooter = FindAnyObjectByType<RifleShooter>();
        PlayerHealth health = FindAnyObjectByType<PlayerHealth>();

        if (zone != null) zone.ApplyDifficultyBaseline();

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
            spawner.maxActiveAtPeak = selectedDifficulty == DifficultyTier.Story ? 2
                                    : selectedDifficulty == DifficultyTier.Nightmare ? 6 : 4;
        }

        if (shooter != null && baseRifleDamage > 0f) shooter.damage = baseRifleDamage;
        if (health != null && baseMaxHealth > 0f)
        {
            health.maxHealth = baseMaxHealth;
            health.Heal(health.maxHealth);
        }
        if (zone != null)
        {
            int harderBossTaps = Mathf.Max(12, Mathf.Max(baseBossTaps, zone.bossReelTapsRequired));
            zone.bossReelTapsRequired = selectedDifficulty == DifficultyTier.Nightmare ? harderBossTaps + 3 : harderBossTaps;
            zone.bossStruggleDecayRate = Mathf.Max(zone.bossStruggleDecayRate, 1.0f);
            zone.maxBiteDelay = Mathf.Max(zone.maxBiteDelay, 4.5f);
        }

        switch (selectedPerk)
        {
            case SupplyPerk.ReinforcedTackle:
                if (zone != null)
                {
                    zone.maxBiteDelay = 2.75f;
                    zone.bossReelTapsRequired = Mathf.Max(6, zone.bossReelTapsRequired - 3);
                    zone.bossStruggleDecayRate = 0.5f;
                }
                break;

            case SupplyPerk.HollowPointShells:
                if (shooter != null && baseRifleDamage > 0f)
                {
                    shooter.damage = baseRifleDamage * 1.3f;
                }
                break;

            case SupplyPerk.HeavyRaincoat:
                if (health != null)
                {
                    health.maxHealth = 140f;
                    health.Heal(140f);
                }
                break;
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
        AudioListener.volume = Mathf.Clamp01(val);
        UpdateVolumeLabel(val);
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
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
