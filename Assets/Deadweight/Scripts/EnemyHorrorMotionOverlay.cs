using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Layered horror secondary motion & procedural particle VFX for Enemies and the Boss:
/// - Creepy erratic horror head twitches & predatory player-gaze locking in LateUpdate
/// - Dark abyssal mist bursts on Spawn, Death dissolution, Phase transitions, and bullet impacts
/// - Thrilling proximity chase heartbeat & horror tension audio when an enemy/boss is actively hunting
/// </summary>
public class EnemyHorrorMotionOverlay : MonoBehaviour
{
    [Header("Secondary Horror Motion")]
    public bool isBossEntity = false;
    public float twitchIntervalMin = 1.6f;
    public float twitchIntervalMax = 4.2f;
    public float maxTwitchAngleDeg = 22f;

    private Animator animator;
    private Transform headBone;
    private Transform spineBone;
    private Transform targetPlayer;

    private float nextTwitchTime;
    private float twitchRemaining;
    private Vector3 twitchEuler;
    private float hitRecoilWeight;
    private Vector3 hitRecoilEuler;
    private bool suppressProceduralMotion;

    private static Material cachedMistMat;
    private static Material cachedBloodMat;

    // Shared thrilling chase heartbeat AudioSource (single active instance across all enemies)
    private static AudioSource sharedChaseHeartbeatSource;
    private static AudioClip sharedHeartbeatClip;
    private static int lastChasePulseFrame = -1;

    public void SetSuppressMotion(bool suppress)
    {
        suppressProceduralMotion = suppress;
    }

    void Awake()
    {
        animator = GetComponentInChildren<Animator>(true);
        CacheHumanoidBones();
        nextTwitchTime = Time.time + Random.Range(0.8f, 2.6f);
    }

    void Start()
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null) targetPlayer = player.transform;
    }

    private void CacheHumanoidBones()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        if (animator != null && animator.isHuman)
        {
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            spineBone = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                     ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                     ?? animator.GetBoneTransform(HumanBodyBones.Spine);
        }
    }

    void Update()
    {
        UpdateSharedChaseHeartbeat();
    }

    void LateUpdate()
    {
        if (suppressProceduralMotion || Time.timeScale == 0f) return;
        if (headBone == null) CacheHumanoidBones();

        // 1. Unsettling horror head-twitch impulses
        if (Time.time >= nextTwitchTime)
        {
            nextTwitchTime = Time.time + Random.Range(twitchIntervalMin, twitchIntervalMax) * (isBossEntity ? 0.78f : 1.0f);
            twitchRemaining = Random.Range(0.08f, 0.22f);
            twitchEuler = new Vector3(
                Random.Range(-10f, 12f),
                Random.Range(-16f, 16f),
                Random.Range(-maxTwitchAngleDeg, maxTwitchAngleDeg));
        }

        if (headBone != null)
        {
            Quaternion additiveHead = Quaternion.identity;

            if (twitchRemaining > 0f)
            {
                twitchRemaining -= Time.deltaTime;
                float snap = Mathf.Clamp01(twitchRemaining / 0.14f);
                additiveHead *= Quaternion.Euler(twitchEuler * snap);
            }

            // Subtle predatory lock-on tilt toward the player when close
            if (targetPlayer != null)
            {
                Vector3 toP = targetPlayer.position + Vector3.up * 1.45f - headBone.position;
                float dist = toP.magnitude;
                if (dist > 0.4f && dist < 16f)
                {
                    float pitchBias = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(toP.y / dist, -0.6f, 0.6f)) * Mathf.Rad2Deg * 0.35f, -18f, 18f);
                    additiveHead *= Quaternion.Euler(pitchBias, 0f, 0f);
                }
            }

            headBone.localRotation *= additiveHead;
        }

        // 2. Crisp additive bullet impact recoil on upper torso
        if (hitRecoilWeight > 0.001f && spineBone != null)
        {
            hitRecoilWeight = Mathf.MoveTowards(hitRecoilWeight, 0f, Time.deltaTime * 5.5f);
            spineBone.localRotation *= Quaternion.Euler(hitRecoilEuler * hitRecoilWeight);
        }
    }

    public void TriggerHitImpact(Vector3 hitPoint, Vector3 hitDirection)
    {
        hitRecoilWeight = 1f;
        hitRecoilEuler = new Vector3(
            Random.Range(10f, 18f),
            Random.Range(-14f, 14f),
            Random.Range(-8f, 8f));

        SpawnBurst(
            hitPoint,
            count: isBossEntity ? 10 : 7,
            color: new Color(0.55f, 0.04f, 0.06f, 0.92f),
            speed: 3.4f,
            upward: 1.4f,
            sizeRange: new Vector2(0.05f, 0.12f),
            duration: 0.45f,
            useBloodMat: true);
    }

    public void PlaySpawnMistVfx(Vector3 origin, bool isCrimson = false)
    {
        Color c = isCrimson
            ? new Color(0.28f, 0.04f, 0.06f, 0.85f)
            : new Color(0.04f, 0.06f, 0.09f, 0.88f);
        SpawnBurst(
            origin + Vector3.up * 0.25f,
            count: isBossEntity ? 20 : 14,
            color: c,
            speed: isBossEntity ? 3.8f : 2.4f,
            upward: isBossEntity ? 3.2f : 2.1f,
            sizeRange: new Vector2(0.18f, 0.44f),
            duration: 0.95f,
            useBloodMat: false);
    }

    public void PlayDeathDissolveVfx(Vector3 origin, bool isCrimson = false)
    {
        Color c = isCrimson
            ? new Color(0.45f, 0.05f, 0.08f, 0.90f)
            : new Color(0.05f, 0.05f, 0.08f, 0.92f);
        SpawnBurst(
            origin + Vector3.up * 0.45f,
            count: isBossEntity ? 26 : 16,
            color: c,
            speed: 2.2f,
            upward: 2.8f,
            sizeRange: new Vector2(0.14f, 0.36f),
            duration: 1.25f,
            useBloodMat: false);
    }

    public static void ClearAllActiveBursts()
    {
        EnemyTransientVfxRunner.ClearAllActiveVfx();
    }

    public void SpawnBurst(
        Vector3 origin,
        int count,
        Color color,
        float speed,
        float upward,
        Vector2 sizeRange,
        float duration,
        bool useBloodMat)
    {
        Material mat = GetOrCreateBurstMaterial(color, useBloodMat);
        EnemyTransientVfxRunner runner = EnemyTransientVfxRunner.Create("HorrorMistBurst", duration + 0.45f);
        runner.RunRoutine(BurstRoutine(runner.transform, origin, count, mat, speed, upward, sizeRange, duration, useBloodMat));
    }

    private static IEnumerator BurstRoutine(
        Transform burstRoot,
        Vector3 origin,
        int count,
        Material mat,
        float speed,
        float upward,
        Vector2 sizeRange,
        float duration,
        bool useBloodMat)
    {
        Transform[] puffs = new Transform[count];
        Vector3[] vel = new Vector3[count];
        Vector3[] initScale = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            p.name = "HorrorMistPuff";
            p.transform.SetParent(burstRoot, false);
            Destroy(p.GetComponent<Collider>());
            Renderer r = p.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (mat != null) r.sharedMaterial = mat;
            }

            float ang = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f + Random.Range(-0.4f, 0.4f);
            float rad = Random.Range(0.15f, 0.55f);
            p.transform.position = origin + new Vector3(Mathf.Cos(ang) * rad, Random.Range(0f, 0.35f), Mathf.Sin(ang) * rad);
            float sz = Random.Range(sizeRange.x, sizeRange.y);
            p.transform.localScale = Vector3.one * sz;

            puffs[i] = p.transform;
            initScale[i] = Vector3.one * sz;
            vel[i] = new Vector3(
                Mathf.Cos(ang) * Random.Range(speed * 0.4f, speed),
                Random.Range(upward * 0.45f, upward * 1.15f),
                Mathf.Sin(ang) * Random.Range(speed * 0.4f, speed));
        }

        float t = 0f;
        while (t < duration)
        {
            float dt = Time.deltaTime;
            t += dt;
            float u = Mathf.Clamp01(t / Mathf.Max(0.1f, duration));
            float gravity = useBloodMat ? 9.8f : -0.6f; // Blood drops; shadow mist floats eerily upward
            for (int i = 0; i < count; i++)
            {
                if (puffs[i] == null) continue;
                vel[i].y -= gravity * dt;
                vel[i] *= (1f - dt * 1.6f);
                puffs[i].position += vel[i] * dt;
                float scaleMult = useBloodMat ? (1f - u) : (1f + u * 0.7f) * (1f - u * u);
                puffs[i].localScale = initScale[i] * Mathf.Max(0f, scaleMult);
            }
            yield return null;
        }

        if (burstRoot != null)
        {
            Destroy(burstRoot.gameObject);
        }
    }

    private static Material GetOrCreateBurstMaterial(Color color, bool isBlood)
    {
        if (isBlood)
        {
            if (cachedBloodMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                cachedBloodMat = new Material(s) { color = color };
            }
            return cachedBloodMat;
        }
        if (cachedMistMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            cachedMistMat = new Material(s) { color = color };
        }
        return cachedMistMat;
    }

    // -------------------------------------------------------------------------
    // THRILLING PROXIMITY CHASE HEARTBEAT (Shared across all active enemies/boss)
    // -------------------------------------------------------------------------
    private static void UpdateSharedChaseHeartbeat()
    {
        if (lastChasePulseFrame == Time.frameCount) return;
        lastChasePulseFrame = Time.frameCount;

        if (Time.timeScale == 0f || BlackwaterInputGuard.IsUiBlockingGameplay || EnemyKillSequence.IsPlaying)
        {
            if (sharedChaseHeartbeatSource != null && sharedChaseHeartbeatSource.isPlaying)
            {
                sharedChaseHeartbeatSource.volume = Mathf.MoveTowards(sharedChaseHeartbeatSource.volume, 0f, Time.unscaledDeltaTime * 3f);
            }
            return;
        }

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player == null) return;
        Vector3 playerPos = player.transform.position;

        float closestDist = float.MaxValue;
        bool bossChasing = false;

        for (int i = 0; i < BossEnemy.ActiveBosses.Count; i++)
        {
            BossEnemy b = BossEnemy.ActiveBosses[i];
            if (b == null || b.IsDefeated) continue;
            float d = Vector3.Distance(playerPos, b.transform.position);
            if (d < closestDist) closestDist = d;
            bossChasing = true;
        }

        for (int i = 0; i < ShadowEnemy.ActiveEnemies.Count; i++)
        {
            ShadowEnemy e = ShadowEnemy.ActiveEnemies[i];
            if (e == null || e.IsDead || e.IsJumpscareApparition) continue;
            float d = Vector3.Distance(playerPos, e.transform.position);
            if (d < closestDist) closestDist = d;
        }

        float threatRange = bossChasing ? 28f : 20f;
        float tension = closestDist < threatRange ? Mathf.Clamp01(1f - (closestDist - 2.5f) / (threatRange - 2.5f)) : 0f;

        if (tension <= 0.02f)
        {
            if (sharedChaseHeartbeatSource != null && sharedChaseHeartbeatSource.volume > 0.001f)
            {
                sharedChaseHeartbeatSource.volume = Mathf.MoveTowards(sharedChaseHeartbeatSource.volume, 0f, Time.deltaTime * 1.4f);
            }
            return;
        }

        EnsureSharedChaseHeartbeatSource();
        if (sharedChaseHeartbeatSource == null) return;

        if (!sharedChaseHeartbeatSource.isPlaying)
        {
            sharedChaseHeartbeatSource.Play();
        }

        float sfxBus = DeadweightAudioManager.Instance != null ? DeadweightAudioManager.Instance.EffectiveSfxBus : 1f;
        sharedChaseHeartbeatSource.volume = Mathf.Lerp(sharedChaseHeartbeatSource.volume, Mathf.Lerp(0.06f, bossChasing ? 0.40f : 0.32f, tension) * sfxBus, Time.deltaTime * 4f);
        sharedChaseHeartbeatSource.pitch = Mathf.Lerp(0.88f, bossChasing ? 1.52f : 1.38f, tension);
    }

    private static void EnsureSharedChaseHeartbeatSource()
    {
        if (sharedChaseHeartbeatSource != null) return;

        GameObject go = new GameObject("Deadweight_ChaseHeartbeatAudio");
        DontDestroyOnLoad(go);
        sharedChaseHeartbeatSource = go.AddComponent<AudioSource>();
        sharedChaseHeartbeatSource.loop = true;
        sharedChaseHeartbeatSource.spatialBlend = 0f;
        sharedChaseHeartbeatSource.playOnAwake = false;
        sharedChaseHeartbeatSource.volume = 0f;

        if (sharedHeartbeatClip == null)
        {
            // Synthesize tense low lub-dub horror heartbeat + subtle sub-drone
            const int sr = 22050;
            const float dur = 0.92f;
            int count = Mathf.RoundToInt(sr * dur);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sr;
                // First beat ("LUB") at 0.05s
                float b1 = t >= 0.05f ? Mathf.Exp(-(t - 0.05f) * 26f) * Mathf.Sin(2f * Mathf.PI * 52f * (t - 0.05f)) : 0f;
                // Second beat ("DUB") at 0.25s
                float b2 = t >= 0.25f ? Mathf.Exp(-(t - 0.25f) * 32f) * Mathf.Sin(2f * Mathf.PI * 64f * (t - 0.25f)) * 0.78f : 0f;
                // Subtle dread low-end drone
                float drone = Mathf.Sin(2f * Mathf.PI * 38f * t) * 0.12f;
                data[i] = Mathf.Clamp((b1 + b2) * 1.15f + drone, -1f, 1f);
            }
            sharedHeartbeatClip = AudioClip.Create("ChaseTensionHeartbeat", count, 1, sr, false);
            sharedHeartbeatClip.SetData(data, 0);
        }

        sharedChaseHeartbeatSource.clip = sharedHeartbeatClip;
    }
}

/// <summary>
/// Standalone transient VFX host so enemy death/mist/spray bursts finish animating and self-destruct
/// cleanly even after the owning ShadowEnemy or BossEnemy GameObject has been destroyed.
/// </summary>
public sealed class EnemyTransientVfxRunner : MonoBehaviour
{
    private static readonly List<GameObject> ActiveRoots = new List<GameObject>();
    private readonly List<Material> ownedMaterials = new List<Material>();

    public static EnemyTransientVfxRunner Create(string name, float maxLifetimeSeconds)
    {
        GameObject root = new GameObject(name);
        EnemyTransientVfxRunner runner = root.AddComponent<EnemyTransientVfxRunner>();
        ActiveRoots.Add(root);
        Destroy(root, Mathf.Max(0.5f, maxLifetimeSeconds));
        return runner;
    }

    public void TrackMaterial(Material mat)
    {
        if (mat != null) ownedMaterials.Add(mat);
    }

    public void RunRoutine(IEnumerator routine)
    {
        if (routine != null) StartCoroutine(routine);
    }

    public static void ClearAllActiveVfx()
    {
        for (int i = ActiveRoots.Count - 1; i >= 0; i--)
        {
            GameObject go = ActiveRoots[i];
            if (go != null) Destroy(go);
        }
        ActiveRoots.Clear();
    }

    private void OnDestroy()
    {
        ActiveRoots.Remove(gameObject);
        for (int i = 0; i < ownedMaterials.Count; i++)
        {
            if (ownedMaterials[i] != null) Destroy(ownedMaterials[i]);
        }
        ownedMaterials.Clear();
    }
}
