using System.Collections;
using UnityEngine;
using UnityEngine.UI;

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
                    ? "Dragged beneath the black water by The Drowning Echo."
                    : "Consumed by the shoreline shadows.";

            InsanityManager mgr = InsanityManager.Instance;
            bool isDay5BossEnding3 = mgr != null && mgr.IsLastDay && mgr.IsBossActive;
            if (isDay5BossEnding3)
            {
                // Ending 3 ("Consumed by the Deep"): avoid a jarring static face pop-up;
                // surge crimson-black water over the boat deck and fade into deep underwater darkness with muffled audio.
                StartCoroutine(ConsumedInTheDeepDefeatTransitionRoutine(reason));
            }
            else if (attackerTransform != null && !EnemyKillSequence.IsPlaying)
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

    private IEnumerator ConsumedInTheDeepDefeatTransitionRoutine(string reason)
    {
        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        bool canDriveCam = cam != null && !BlackwaterInputGuard.IsDevFreeCamActive;
        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = true;
            if (orbitCam != null) orbitCam.enabled = false;
        }
        ObjectiveDirectionalIndicator.HideAllImmediate();

        // Immediately stop Boss Fight music & loud combat audio before the deep underwater plunge!
        DeadweightAudioManager.Instance?.SetMusicOverride(DeadweightAudioManager.MusicTrack.None, 0.35f, hardStopPrevious: true);

        // Play deep sub-bass plunge, deeply muffled underwater audio, and two fading heartbeat thumps
        GameObject audioObj = null;
        if (DeadweightAudioManager.Instance != null)
        {
            DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.Ending3UnderwaterPlunge, 0.92f, 0.01f, 0.01f);
        }
        else
        {
            audioObj = new GameObject("ConsumedUnderwaterAudio");
            AudioSource surgeSrc = audioObj.AddComponent<AudioSource>();
            surgeSrc.spatialBlend = 0f;
            surgeSrc.volume = 0.72f;
            AudioClip surgeClip = BuildMuffledUnderwaterSurgeClip(2.75f);
            surgeSrc.PlayOneShot(surgeClip);
        }

        // Spawn a rising crimson-black water surge plane sweeping over the boat deck & camera
        BoatController boat = BoatController.ActiveBoat ?? FindAnyObjectByType<BoatController>();
        Vector3 surgeOrigin = boat != null ? boat.transform.position : transform.position;
        GameObject surgePlane = GameObject.CreatePrimitive(PrimitiveType.Cube);
        surgePlane.name = "ConsumedCrimsonWaterSurge";
        Collider sc = surgePlane.GetComponent<Collider>();
        if (sc != null) Destroy(sc);
        surgePlane.transform.position = new Vector3(surgeOrigin.x, BlackwaterWaterPhysics.BaseWaterY - 0.55f, surgeOrigin.z);
        surgePlane.transform.localScale = new Vector3(26f, 0.35f, 26f);
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material surgeMat = new Material(litShader);
        if (surgeMat.HasProperty("_BaseColor")) surgeMat.SetColor("_BaseColor", new Color(0.18f, 0.02f, 0.03f, 0.92f));
        if (surgeMat.HasProperty("_Color")) surgeMat.SetColor("_Color", new Color(0.18f, 0.02f, 0.03f, 0.92f));
        if (surgeMat.HasProperty("_Smoothness")) surgeMat.SetFloat("_Smoothness", 0.85f);
        surgeMat.EnableKeyword("_EMISSION");
        if (surgeMat.HasProperty("_EmissionColor")) surgeMat.SetColor("_EmissionColor", new Color(0.16f, 0.01f, 0.015f));
        Renderer surgeRend = surgePlane.GetComponent<Renderer>();
        if (surgeRend != null) surgeRend.sharedMaterial = surgeMat;

        // Rising crimson-black spray particles surging across the boat deck
        GameObject sprayObj = new GameObject("ConsumedCrimsonSpray");
        sprayObj.transform.position = surgeOrigin + Vector3.up * 0.25f;
        ParticleSystem ps = sprayObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.85f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.26f, 0.02f, 0.03f, 0.85f),
            new Color(0.03f, 0.02f, 0.04f, 0.88f));
        main.gravityModifier = 0.25f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 180;
        var em = ps.emission;
        em.rateOverTime = 95f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = 4.2f;
        ps.Play();

        // Full-screen underwater submergence veil (crimson surge -> deep black underwater darkness)
        GameObject veilCanvasObj = new GameObject("ConsumedUnderwaterVeilCanvas");
        Canvas veilCanvas = veilCanvasObj.AddComponent<Canvas>();
        veilCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        veilCanvas.sortingOrder = 495;
        GameObject veilImgObj = new GameObject("UnderwaterVeil");
        veilImgObj.transform.SetParent(veilCanvasObj.transform, false);
        Image veilImg = veilImgObj.AddComponent<Image>();
        veilImg.raycastTarget = false;
        veilImg.color = new Color(0.18f, 0.02f, 0.03f, 0f);
        RectTransform rt = veilImgObj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Vector3 startCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion startCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        float startCamFov = cam != null ? cam.fieldOfView : 60f;
        float targetWaterTopY = cam != null ? cam.transform.position.y + 1.35f : surgeOrigin.y + 2.8f;

        const float surgeDur = 2.75f;
        float t = 0f;
        while (t < surgeDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / surgeDur);
            float ease = Mathf.SmoothStep(0f, 1f, u);

            // Surge crimson-black water upward over the boat deck & camera lens
            float surgeY = Mathf.Lerp(BlackwaterWaterPhysics.BaseWaterY - 0.55f, targetWaterTopY, ease);
            surgePlane.transform.position = new Vector3(
                surgeOrigin.x + Mathf.Sin(t * 5.2f) * 0.14f,
                surgeY,
                surgeOrigin.z + Mathf.Cos(t * 4.7f) * 0.14f);
            surgePlane.transform.rotation = Quaternion.Euler(Mathf.Sin(t * 3.4f) * 4.5f, 0f, Mathf.Cos(t * 2.9f) * 5.5f);

            if (canDriveCam)
            {
                // Gentle sinking + rolling motion as the dark water swallows the boat
                Vector3 sinkOffset = Vector3.down * (ease * 1.15f)
                    + new Vector3(Mathf.Sin(t * 7.5f) * 0.06f * (1f - ease), Mathf.Cos(t * 6.2f) * 0.05f * (1f - ease), 0f);
                cam.transform.position = startCamPos + sinkOffset;
                cam.transform.rotation = startCamRot * Quaternion.Euler(Mathf.Lerp(0f, 18f, ease), 0f, Mathf.Sin(t * 2.4f) * 8f * ease);
                cam.fieldOfView = Mathf.Lerp(startCamFov, startCamFov - 6f, ease);
            }

            // Transition smoothly from crimson-black water wash into deep abyssal darkness
            Color surgeTint = Color.Lerp(new Color(0.22f, 0.02f, 0.03f), new Color(0.01f, 0.015f, 0.025f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.85f, u)));
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.18f));
            veilImg.color = new Color(surgeTint.r, surgeTint.g, surgeTint.b, alpha);

            yield return null;
        }

        veilImg.color = new Color(0.01f, 0.015f, 0.025f, 1f);
        if (surgePlane != null) Destroy(surgePlane);
        if (sprayObj != null) Destroy(sprayObj);

        if (canDriveCam)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            if (orbitCam != null && orbitWasEnabled) orbitCam.enabled = true;
        }

        TriggerDeathOutcome(reason);

        // GraveEpilogueCutscene synchronously enables its own abyssal fade overlay inside TriggerDeathOutcome,
        // so destroy our transition veil immediately so it can never linger over the cutscene!
        if (veilCanvasObj != null) Destroy(veilCanvasObj);
        if (audioObj != null) Destroy(audioObj, 1.0f);
    }

    private static AudioClip BuildMuffledUnderwaterSurgeClip(float durationSec)
    {
        const int sampleRate = 22050;
        int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSec));
        float[] data = new float[sampleCount];
        float lp1 = 0f;
        float lp2 = 0f;
        System.Random rng = new System.Random(1337);

        for (int i = 0; i < sampleCount; i++)
        {
            float u = i / (float)sampleCount;
            float t = i / (float)sampleRate;
            // Swell up then muffle deeper as you sink beneath the surface
            float env = Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI * 0.5f) * (1f - Mathf.SmoothStep(0.72f, 1.0f, u));
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            // Dynamic low-pass cutoff drops lower and lower as camera submerges
            float cutoff = Mathf.Lerp(0.11f, 0.022f, u);
            lp1 += cutoff * (white - lp1);
            lp2 += cutoff * (lp1 - lp2);
            float subBass = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(64f, 34f, u) * t) * 0.42f;
            float bubble = Mathf.Sin(2f * Mathf.PI * (140f + 55f * Mathf.Sin(t * 9.5f)) * t) * Mathf.Max(0f, Mathf.Sin(t * 7.2f)) * 0.10f * (1f - u * 0.5f);
            data[i] = Mathf.Clamp((lp2 * 2.8f + subBass + bubble) * env, -0.95f, 0.95f);
        }

        AudioClip clip = AudioClip.Create("ConsumedUnderwaterSurge", sampleCount, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
