using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BossEnemy : MonoBehaviour, IDamageable
{
    public static readonly List<BossEnemy> ActiveBosses = new List<BossEnemy>();
    [Header("Boss Identity & Stats")]
    public string bossDisplayName = "THE DROWNING ECHO";
    public float maxHealth = 350f;
    public float moveSpeed = 3.6f;
    public float phase2SpeedMultiplier = 1.35f;
    public float rotationSpeed = 7f;
    public float attackRange = 2.2f;
    public float attackDamage = 24f;
    public float attackCooldown = 1.5f;
    public float lungeInterval = 5.5f;
    public float lungeSpeed = 10f;
    public float lungeDuration = 0.45f;
    public LayerMask groundMask = ~0;

    [Header("Optional References")]
    public Animator animator;
    public AudioSource audioSource;
    public AudioClip hitClip;
    public AudioClip attackClip;
    public AudioClip phase2RoarClip;

    private float currentHealth;
    private Transform targetPlayer;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private float nextLungeTime;
    private bool isPhase2;
    private bool isDefeated;
    private bool isLunging;
    private Renderer[] cachedRenderers;
    private Color[] baseColors;

    public bool IsDefeated => isDefeated;

    void OnEnable()
    {
        if (!ActiveBosses.Contains(this)) ActiveBosses.Add(this);
    }

    void OnDisable()
    {
        ActiveBosses.Remove(this);
    }

    void Awake()
    {
        currentHealth = maxHealth;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        cachedRenderers = GetComponentsInChildren<Renderer>();
        baseColors = new Color[cachedRenderers.Length];
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
            {
                baseColors[i] = cachedRenderers[i].material.color;
            }
        }
    }

    void Start()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            targetPlayer = player.transform;
            playerHealth = player.GetComponent<PlayerHealth>();
        }

        nextLungeTime = Time.time + lungeInterval;
        DeadweightHUD.Instance?.ShowBossBar(bossDisplayName, currentHealth, maxHealth);
    }

    void Update()
    {
        if (isDefeated || targetPlayer == null || Time.timeScale == 0f) return;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        if (distance > 0.05f)
        {
            Quaternion lookRot = Quaternion.LookRotation(toPlayer.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * rotationSpeed);
        }

        if (isPhase2 && !isLunging && Time.time >= nextLungeTime && distance > attackRange + 1.5f)
        {
            StartCoroutine(LungeRoutine(toPlayer.normalized));
            return;
        }

        if (isLunging) return;

        if (distance > attackRange)
        {
            float spd = moveSpeed * (isPhase2 ? phase2SpeedMultiplier : 1f);
            Vector3 nextPos = transform.position + toPlayer.normalized * (spd * Time.deltaTime);
            transform.position = SnapToGround(nextPos);
            SetAnimatorFloat("Speed", 1f);
        }
        else
        {
            SetAnimatorFloat("Speed", 0f);
            if (Time.time >= nextAttackTime)
            {
                PerformAttack();
            }
        }
    }

    private IEnumerator LungeRoutine(Vector3 direction)
    {
        isLunging = true;
        nextLungeTime = Time.time + lungeInterval;
        float timer = 0f;

        while (timer < lungeDuration && !isDefeated)
        {
            timer += Time.deltaTime;
            Vector3 nextPos = transform.position + direction * (lungeSpeed * Time.deltaTime);
            transform.position = SnapToGround(nextPos);
            if (targetPlayer != null && Vector3.Distance(transform.position, targetPlayer.position) <= attackRange)
            {
                PerformAttack();
                break;
            }
            yield return null;
        }

        isLunging = false;
    }

    private void PerformAttack()
    {
        nextAttackTime = Time.time + attackCooldown;
        SetAnimatorTrigger("Attack");

        if (audioSource != null && attackClip != null)
        {
            audioSource.PlayOneShot(attackClip);
        }

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(attackDamage);
        }
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isDefeated) return;

        currentHealth = Mathf.Max(0f, currentHealth - amount);
        DeadweightHUD.Instance?.UpdateBossBar(currentHealth, maxHealth);

        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }

        StartCoroutine(HitFlashRoutine());

        if (!isPhase2 && currentHealth <= maxHealth * 0.6f)
        {
            isPhase2 = true;
            if (audioSource != null && phase2RoarClip != null)
            {
                audioSource.PlayOneShot(phase2RoarClip);
            }
            DeadweightHUD.Instance?.ShowNotification("Her cries echo across the lake...", 2.5f);
        }

        if (currentHealth <= 0f)
        {
            OnDefeated();
        }
    }

    private void OnDefeated()
    {
        isDefeated = true;
        isLunging = false;
        ActiveBosses.Remove(this);
        SetAnimatorFloat("Speed", 0f);
        DeadweightHUD.Instance?.HideBossBar();

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        // Calm visual tint before dialogue
        foreach (Renderer r in cachedRenderers)
        {
            if (r != null && r.material.HasProperty("_Color"))
            {
                r.material.color = new Color(0.82f, 0.85f, 0.9f);
            }
        }

        if (InsanityManager.Instance != null)
        {
            InsanityManager.Instance.NotifyBossDefeated(this);
        }
        else
        {
            VanishAfterCutscene();
        }
    }

    public void VanishAfterCutscene()
    {
        StartCoroutine(FadeOutAndDestroy());
    }

    private IEnumerator FadeOutAndDestroy()
    {
        Vector3 startScale = transform.localScale;
        float duration = 1.2f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / duration);
            yield return null;
        }
        Destroy(gameObject);
    }

    private IEnumerator HitFlashRoutine()
    {
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
            {
                cachedRenderers[i].material.color = new Color(0.9f, 0.25f, 0.25f);
            }
        }

        yield return new WaitForSeconds(0.08f);

        if (!isDefeated)
        {
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
                {
                    cachedRenderers[i].material.color = baseColors[i];
                }
            }
        }
    }

    private Vector3 SnapToGround(Vector3 position)
    {
        Ray ray = new Ray(position + Vector3.up * 3f, Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 10f, groundMask, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BasicBehaviour>() != null) continue;
            position.y = hit.point.y + 0.05f;
            break;
        }
        return position;
    }

    private void SetAnimatorFloat(string param, float value)
    {
        if (animator == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Float)
            {
                animator.SetFloat(param, value);
                return;
            }
        }
    }

    private void SetAnimatorTrigger(string param)
    {
        if (animator == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Trigger)
            {
                animator.SetTrigger(param);
                return;
            }
        }
    }
}
