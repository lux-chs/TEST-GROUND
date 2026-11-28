using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    [Header("Health Settings")]
    public float maxHealth = 100f;
    public float invulnerabilityWindow = 0.4f;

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
        if (isDead || amount <= 0f) return;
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
            GameFlowManager.Instance?.TriggerGameOver("Consumed by the shoreline shadows.");
        }
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f) return;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        DeadweightHUD.Instance?.UpdateHealth(currentHealth, maxHealth);
    }
}
