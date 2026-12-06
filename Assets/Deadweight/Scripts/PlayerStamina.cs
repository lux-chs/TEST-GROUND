using UnityEngine;

/// <summary>
/// Running / sprinting stamina system for the player.
/// - Drains smoothly while sprinting on foot.
/// - Regenerates automatically when walking or standing idle (faster while idle).
/// - Briefly locks sprinting when depleted until a minimum recovery threshold is reached.
/// - Syncs live values to the HUD Stamina Bar.
/// </summary>
public class PlayerStamina : MonoBehaviour
{
    public static PlayerStamina Instance { get; private set; }

    [Header("Stamina Settings")]
    public float maxStamina = 100f;
    public float sprintDrainPerSecond = 24f;
    public float walkRegenPerSecond = 14f;
    public float idleRegenPerSecond = 26f;
    public float regenDelayAfterSprint = 0.65f;
    public float exhaustedRecoveryThreshold = 20f;

    private float currentStamina;
    private float regenDelayTimer;
    private bool isExhausted;
    private BasicBehaviour basicBehaviour;

    public float CurrentStamina => currentStamina;
    public float MaxStamina => maxStamina;
    public float NormalizedStamina => maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;
    public bool IsExhausted => isExhausted;
    public bool CanSprintNow => !isExhausted && currentStamina > 0.5f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        currentStamina = maxStamina;
        basicBehaviour = GetComponent<BasicBehaviour>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        PushHudUpdate();
    }

    void Update()
    {
        if (basicBehaviour == null) basicBehaviour = GetComponent<BasicBehaviour>();

        bool gameplayPaused = BlackwaterInputGuard.IsUiBlockingGameplay
            || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive);
        if (gameplayPaused)
        {
            PushHudUpdate();
            return;
        }

        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool isSprintingNow = !aboardBoat && basicBehaviour != null && basicBehaviour.enabled && basicBehaviour.IsSprinting();
        bool isMoving = !aboardBoat && basicBehaviour != null && basicBehaviour.enabled && basicBehaviour.IsMoving();

        if (isSprintingNow)
        {
            currentStamina = Mathf.Max(0f, currentStamina - sprintDrainPerSecond * Time.deltaTime);
            regenDelayTimer = regenDelayAfterSprint;
            if (currentStamina <= 0.01f)
            {
                currentStamina = 0f;
                isExhausted = true;
            }
        }
        else
        {
            if (regenDelayTimer > 0f)
            {
                regenDelayTimer = Mathf.Max(0f, regenDelayTimer - Time.deltaTime);
            }
            else if (currentStamina < maxStamina)
            {
                float rate = isMoving ? walkRegenPerSecond : idleRegenPerSecond;
                currentStamina = Mathf.Min(maxStamina, currentStamina + rate * Time.deltaTime);
                if (isExhausted && currentStamina >= exhaustedRecoveryThreshold)
                {
                    isExhausted = false;
                }
            }
        }

        PushHudUpdate();
    }

    public void RestoreFull()
    {
        currentStamina = maxStamina;
        isExhausted = false;
        regenDelayTimer = 0f;
        PushHudUpdate();
    }

    private void PushHudUpdate()
    {
        DeadweightHUD.Instance?.UpdateStamina(currentStamina, maxStamina, isExhausted);
    }
}
