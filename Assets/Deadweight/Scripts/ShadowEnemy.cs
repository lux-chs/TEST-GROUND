using UnityEngine;

public class ShadowEnemy : MonoBehaviour, IDamageable
{
    [Header("Stats")]
    public float maxHealth = 70f;
    public float moveSpeed = 3.2f;
    public float rotationSpeed = 8f;
    public float attackRange = 1.85f;
    public float attackDamage = 20f;
    public float attackCooldown = 1.4f;
    public float groundSnapOffset = 0.05f;
    public LayerMask groundMask = ~0;

    [Header("Optional References")]
    public Animator animator;
    public AudioSource audioSource;
    public AudioClip hitClip;
    public AudioClip attackClip;
    public AudioClip deathClip;

    private float currentHealth;
    private Transform targetPlayer;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private bool isDead;
    private float staggerUntil;
    private Renderer[] cachedRenderers;
    private Color[] baseColors;

    public event System.Action<ShadowEnemy> OnDied;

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
    }

    void Update()
    {
        if (isDead || targetPlayer == null || Time.timeScale == 0f) return;

        if (Time.time < staggerUntil) return;

        Vector3 toPlayer = targetPlayer.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        if (distance > 0.05f)
        {
            Quaternion lookRot = Quaternion.LookRotation(toPlayer.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, Time.deltaTime * rotationSpeed);
        }

        if (distance > attackRange)
        {
            Vector3 nextPos = transform.position + toPlayer.normalized * (moveSpeed * Time.deltaTime);
            nextPos = SnapToGround(nextPos);
            transform.position = nextPos;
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
        if (isDead) return;

        currentHealth -= amount;
        staggerUntil = Time.time + 0.14f;

        if (audioSource != null && hitClip != null)
        {
            audioSource.PlayOneShot(hitClip);
        }

        StartCoroutine(HitFlashRoutine());

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    private System.Collections.IEnumerator HitFlashRoutine()
    {
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
            {
                cachedRenderers[i].material.color = new Color(0.85f, 0.12f, 0.12f);
            }
        }

        yield return new WaitForSeconds(0.1f);

        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].material.HasProperty("_Color"))
            {
                cachedRenderers[i].material.color = baseColors[i];
            }
        }
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;

        SetAnimatorTrigger("Die");
        if (audioSource != null && deathClip != null)
        {
            audioSource.PlayOneShot(deathClip);
        }

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        OnDied?.Invoke(this);
        StartCoroutine(DissolveAndDestroy());
    }

    private System.Collections.IEnumerator DissolveAndDestroy()
    {
        Vector3 startScale = transform.localScale;
        float duration = 0.45f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / duration);
            yield return null;
        }
        Destroy(gameObject);
    }

    private Vector3 SnapToGround(Vector3 position)
    {
        Ray ray = new Ray(position + Vector3.up * 3f, Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(ray, 10f, groundMask, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BasicBehaviour>() != null) continue;
            position.y = hit.point.y + groundSnapOffset;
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
