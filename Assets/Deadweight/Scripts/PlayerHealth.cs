using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    [Header("Health Settings")]
    public float maxHealth = 100f;
    public float invulnerabilityWindow = 0.4f;
    public bool botInvincible = false;

    [Header("Audio (Optional)")]
    public AudioSource audioSource;
    public AudioClip hurtClip;

    private float currentHealth;
    private float lastHitTime = -10f;
    private bool isDead;

    public float CurrentHealth => currentHealth;
    public float NormalizedHealth => maxHealth > 0f ? currentHealth / maxHealth : 0f;
    public bool IsDead => isDead;

    void Awake()
    {
        currentHealth = maxHealth;
    }

    void Start()
    {
        DeadweightHUD.Instance?.UpdateHealth(currentHealth, maxHealth);
    }

    public void TakeDamage(float amount)
    {
        TakeDamage(amount, null, null, Day2ScreenJumpscare.JumpscareFace.Shadow);
    }

    public void TakeDamage(
        float amount,
        Transform attackerTransform,
        Animator attackerAnimator,
        Day2ScreenJumpscare.JumpscareFace killerFace)
    {
        if (isDead || botInvincible || amount <= 0f) return;
        if (Time.time - lastHitTime < invulnerabilityWindow) return;

        lastHitTime = Time.time;
        currentHealth = Mathf.Max(0f, currentHealth - amount);

        if (audioSource != null && hurtClip != null)
        {
            audioSource.PlayOneShot(hurtClip);
        }

        DeadweightHUD.Instance?.UpdateHealth(currentHealth, maxHealth);
        DeadweightHUD.Instance?.TriggerDamageFlash();

        if (currentHealth <= 0f)
        {
            isDead = true;
            string reason = killerFace == Day2ScreenJumpscare.JumpscareFace.Robber
                ? "Cut down by the night intruder."
                : killerFace == Day2ScreenJumpscare.JumpscareFace.Boss
                    ? "Dragged beneath the black water by the Manifestation."
                    : "Consumed by the shoreline shadows.";

            if (attackerTransform != null && !EnemyKillSequence.IsPlaying)
            {
                EnemyKillSequence.TryPlayKillSequence(
                    attackerTransform,
                    attackerAnimator,
                    killerFace,
                    () => TriggerDeathOutcome(reason));
            }
            else
            {
                TriggerDeathOutcome(reason);
            }
        }
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        DeadweightHUD.Instance?.UpdateHealth(currentHealth, maxHealth);
    }

    public void KillByDrowning(string reason)
    {
        if (isDead) return;
        currentHealth = 0f;
        isDead = true;
        DeadweightHUD.Instance?.UpdateHealth(0f, maxHealth);
        DeadweightHUD.Instance?.TriggerDamageFlash();
        TriggerDeathOutcome(string.IsNullOrEmpty(reason) ? "Drowned in the deep black water." : reason);
    }

    private void TriggerDeathOutcome(string normalDeathReason)
    {
        InsanityManager mgr = InsanityManager.Instance;
        // Ending 3 Condition: Dying during the Day 5 Boss fight triggers "Consumed by the Deep"
        if (mgr != null && mgr.IsLastDay && mgr.IsBossActive)
        {
            if (BlackwaterLoopManager.Instance != null)
            {
                BlackwaterLoopManager.Instance.TriggerEnding3_OneOfTheDeep();
            }
            else
            {
                GameFlowManager.Instance?.TriggerConsumedByTheDeepEnding("ENDING 3: CONSUMED BY THE DEEP", null);
            }
            return;
        }

        GameFlowManager.Instance?.TriggerGameOver(normalDeathReason);
    }

    public void KillByLeviathan(float leviathanWeightKg)
    {
        if (isDead) return;
        currentHealth = 0f;
        isDead = true;
        DeadweightHUD.Instance?.UpdateHealth(0f, maxHealth);
        DeadweightHUD.Instance?.TriggerDamageFlash();
        GameFlowManager.Instance?.TriggerLeviathanEasterEggDeath(leviathanWeightKg);
    }

    public void ReviveForDevPreview()
    {
        isDead = false;
        currentHealth = maxHealth;
        DeadweightHUD.Instance?.UpdateHealth(currentHealth, maxHealth);
    }
}
