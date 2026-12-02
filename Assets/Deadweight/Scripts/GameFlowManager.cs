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
    public Button pauseSettingsButton;
    public Button pauseLobbyButton;
    public Button pauseQuitButton;

    [Header("Epilogue Scene Root")]
    [Tooltip("Optional Graveyard / Flowers scene root activated during the ending.")]
    public GameObject graveEpilogueRoot;

    private GameState currentState = GameState.Playing;
    public GameState CurrentState => currentState;
    public bool IsGameplayActive => currentState == GameState.Playing;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Time.timeScale = 1f;

        if (graveEpilogueRoot != null)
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
        BindPauseBtn(resumeButton, ResumeFromPause);
        BindPauseBtn(pauseSettingsButton, () => DeadweightMenuLobby.Instance?.OpenSettingsFromPause());
        BindPauseBtn(pauseLobbyButton, RestartCurrentScene);
        BindPauseBtn(pauseQuitButton, () => DeadweightMenuLobby.Instance?.QuitGame());
    }

    private static void BindPauseBtn(Button btn, UnityEngine.Events.UnityAction action)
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

    void Update()
    {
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

        if (currentState == GameState.MainMenu || currentState == GameState.Lobby)
        {
            return;
        }

        if (currentState == GameState.Ended)
        {
            UnlockCursor();
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                RestartCurrentScene();
            }
            return;
        }

        if (currentState == GameState.Paused)
        {
            UnlockCursor();
        }

        if (Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Escape))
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
                    "Barnaby: \"New boat, new debt. Hope you've got a strong stomach, kid.\"\n" +
                    "\"If the edges of your vision start going black... stop fishing and come home [V].\"",
                    5.5f);
                if (mgr != null) mgr.TriggerWakeUpForDay(mgr.currentDay);
            });
        }
        else if (mgr != null)
        {
            mgr.TriggerWakeUpForDay(mgr.currentDay);
        }
    }

    public void TogglePause()
    {
        if (currentState == GameState.Ended || currentState == GameState.MainMenu || currentState == GameState.Lobby) return;

        if (currentState == GameState.Playing)
        {
            currentState = GameState.Paused;
            Time.timeScale = 0f;
            if (pausePanel != null) pausePanel.SetActive(true);
            UnlockCursor();
        }
        else if (currentState == GameState.Paused)
        {
            ResumeFromPause();
        }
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

        if (graveEpilogueRoot != null)
        {
            graveEpilogueRoot.SetActive(true);
        }

        if (graveCameraPoint != null && Camera.main != null)
        {
            ThirdPersonOrbitCamBasic orbitCam = Camera.main.GetComponent<ThirdPersonOrbitCamBasic>();
            if (orbitCam != null) orbitCam.enabled = false;
            Camera.main.transform.SetPositionAndRotation(graveCameraPoint.position, graveCameraPoint.rotation);
        }

        TriggerEnding(title, summary);
    }

    public void TriggerEnding(string title, string summary)
    {
        if (currentState == GameState.Ended) return;
        currentState = GameState.Ended;
        Time.timeScale = 0f;
        UnlockCursor();
        DeadweightHUD.Instance?.ShowEndScreen(title, $"{summary}\n\n[Click Return to Menu or press Enter]");
    }

    public void TriggerGameOver(string reason)
    {
        if (currentState == GameState.Ended) return;
        currentState = GameState.Ended;
        Time.timeScale = 0f;
        UnlockCursor();
        DeadweightHUD.Instance?.ShowEndScreen("YOU DID NOT SURVIVE", $"{reason}\n\n[Click Return to Menu or press Enter]");
    }

    public void RestartCurrentScene()
    {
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
