using System.Collections;
using UnityEngine;

/// <summary>
/// Unified lightweight procedural VFX & screen-effect driver paired with DeadweightAudioManager:
/// - Boat V-shaped foam wake trail + concentric hull & pier piling water ripples
/// - Bobber nibble rings & 3D water droplet splashes
/// - Body part catch crimson-black blood-ink water swirl + synced 1.2s psychological horror screen pulse
///   (red/black vignette, RGB chromatic aberration, brief camera FOV squeeze)
/// - Sanity Pill warm golden-white relief bloom dissolving horror distortion
/// - Rifle star muzzle flash, smoke puff, spinning brass shell ejection, and surface-aware bullet impacts
/// - Boss continuous dark waterline mist, cabin portal wisps, Ending 2 glitch snap, and Ending 3 rolling dawn mist
/// </summary>
[DefaultExecutionOrder(-40)]
public class DeadweightVfxManager : MonoBehaviour
{
    public enum ImpactKind
    {
        Water,
        HardSurface,
        Enemy
    }

    public static DeadweightVfxManager Instance { get; private set; }

    private Material sharedParticleMat;
    private Material sharedLineMat;
    private Material sharedBrassMat;

    // Continuous boat wake emitters
    private ParticleSystem boatWakePort;
    private ParticleSystem boatWakeStarboard;
    private BoatController boundBoat;
    private float nextIdleHullRippleTime;
    private float nextPierRippleTime;
    private float nextBossWaterMistTime;

    // Ending 3 rolling dawn mist
    private GameObject ending3MistObj;

    // Screen post-processing FX state (driven onto BlackwaterAtmosphereFX)
    private float psychPulseTimeRemaining;
    private float psychPulseDuration = 1.25f;
    private float pillReliefRemaining;
    private float pillReliefDuration = 1.55f;
    private float ending2GlitchRemaining;
    private float ending2GlitchDuration = 0.72f;
    private float currentFovSqueezeOffset;
    private Camera lastFovCam;
    private float savedBaseFov = 60f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        GetOrCreate();
    }

    public static DeadweightVfxManager GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightVfxManager existing = FindAnyObjectByType<DeadweightVfxManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("DeadweightVfxManager");
        Instance = go.AddComponent<DeadweightVfxManager>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureSharedMaterials();
    }

    private void EnsureSharedMaterials()
    {
        if (sharedParticleMat == null)
        {
            Shader s = Shader.Find("Sprites/Default")
                    ?? Shader.Find("Particles/Standard Unlit")
                    ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (s != null) sharedParticleMat = new Material(s);
        }
        if (sharedLineMat == null)
        {
            Shader s = Shader.Find("Sprites/Default");
            if (s != null) sharedLineMat = new Material(s);
        }
        if (sharedBrassMat == null)
        {
            Shader s = Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            if (s != null)
            {
                sharedBrassMat = new Material(s);
                sharedBrassMat.color = new Color(0.92f, 0.74f, 0.28f, 1f);
                if (sharedBrassMat.HasProperty("_Metallic")) sharedBrassMat.SetFloat("_Metallic", 0.85f);
                if (sharedBrassMat.HasProperty("_Glossiness")) sharedBrassMat.SetFloat("_Glossiness", 0.75f);
            }
        }
    }

    private void Update()
    {
        UpdateBoatWakeAndRipples();
        UpdateBossWaterlineMist();
        UpdatePostProcessEffects();
    }

    // =========================================================================
    // 1. BOAT V-WAKE, IDLE HULL RIPPLES & PIER PILING RIPPLES
    // =========================================================================

    private void UpdateBoatWakeAndRipples()
    {
        BoatController boat = BoatController.ActiveBoat;
        if (boat != null && boat.gameObject.activeInHierarchy)
        {
            if (boundBoat != boat)
            {
                boundBoat = boat;
                BuildBoatWakeSystems(boat);
            }

            float speed = Mathf.Abs(boat.CurrentSpeed);
            float speedRatio = Mathf.Clamp01(speed / 10.5f);

            if (boatWakePort != null && boatWakeStarboard != null)
            {
                var emP = boatWakePort.emission;
                var emS = boatWakeStarboard.emission;
                float rate = speed > 0.65f ? Mathf.Lerp(8f, 44f, speedRatio) : 0f;
                emP.rateOverTime = rate;
                emS.rateOverTime = rate;
            }

            // Gentle concentric hull ripples while idling on water
            if (speed < 1.2f && Time.time >= nextIdleHullRippleTime)
            {
                nextIdleHullRippleTime = Time.time + 1.85f;
                Vector3 p = boat.transform.position;
                p.y = BlackwaterWaterPhysics.SampleWaveHeight(p) + 0.04f;
                SpawnWaterRippleRing(p, 2.2f, 4.4f, 1.8f, new Color(0.86f, 0.93f, 0.98f, 0.34f), 0.07f);
            }
        }

        // Subtle pier piling ripples near Blackwater Pier
        if (Time.time >= nextPierRippleTime)
        {
            nextPierRippleTime = Time.time + 2.35f;
            float side = Random.value < 0.5f ? -1.85f : 1.85f;
            float z = Random.Range(9.0f, 14.8f);
            Vector3 pilingPos = new Vector3(side, BlackwaterWaterPhysics.SampleWaveHeight(new Vector3(side, 0f, z)) + 0.04f, z);
            SpawnWaterRippleRing(pilingPos, 0.28f, 1.45f, 1.65f, new Color(0.84f, 0.91f, 0.96f, 0.28f), 0.05f);
        }
    }

    private void BuildBoatWakeSystems(BoatController boat)
    {
        if (boatWakePort != null) Destroy(boatWakePort.gameObject);
        if (boatWakeStarboard != null) Destroy(boatWakeStarboard.gameObject);

        Vector3 sternLocal = -boat.transform.InverseTransformDirection(boat.VisualBowForward).normalized * 2.5f;
        Vector3 rightLocal = Vector3.Cross(Vector3.up, -sternLocal.normalized).normalized;

        boatWakePort = CreateWakeEmitter(boat.transform, "BoatWakeFoam_Port", sternLocal - rightLocal * 0.95f + Vector3.up * 0.08f, (-sternLocal.normalized - rightLocal * 0.55f).normalized);
        boatWakeStarboard = CreateWakeEmitter(boat.transform, "BoatWakeFoam_Starboard", sternLocal + rightLocal * 0.95f + Vector3.up * 0.08f, (-sternLocal.normalized + rightLocal * 0.55f).normalized);
    }

    private ParticleSystem CreateWakeEmitter(Transform parent, string objName, Vector3 localPos, Vector3 localEmitDir)
    {
        EnsureSharedMaterials();
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = Quaternion.LookRotation(localEmitDir, Vector3.up);

        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.92f, 0.96f, 1.0f, 0.52f),
            new Color(0.82f, 0.91f, 0.98f, 0.34f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 140;

        var em = ps.emission;
        em.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 16f;
        shape.radius = 0.25f;

        var sizeOver = ps.sizeOverLifetime;
        sizeOver.enabled = true;
        sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 1.85f));

        var colOver = ps.colorOverLifetime;
        colOver.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.92f, 0.98f), 1f) },
            new[] { new GradientAlphaKey(0.48f, 0f), new GradientAlphaKey(0.28f, 0.45f), new GradientAlphaKey(0f, 1f) });
        colOver.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer pr = obj.GetComponent<ParticleSystemRenderer>();
        if (pr != null && sharedParticleMat != null) pr.sharedMaterial = sharedParticleMat;

        ps.Play();
        return ps;
    }

    // =========================================================================
    // 2. FISHING SPLASHES, NIBBLE RINGS & BODY PART BLOOD-INK SWIRL
    // =========================================================================

    public void SpawnBobberNibbleRing(Vector3 worldPos)
    {
        float y = BlackwaterWaterPhysics.SampleWaveHeight(worldPos) + 0.04f;
        SpawnWaterRippleRing(new Vector3(worldPos.x, y, worldPos.z), 0.14f, 1.25f, 0.95f, new Color(0.90f, 0.96f, 1.0f, 0.72f), 0.055f);
    }

    public void SpawnBobberSplash(Vector3 worldPos, bool heavy = false)
    {
        float y = BlackwaterWaterPhysics.SampleWaveHeight(worldPos) + 0.04f;
        Vector3 p = new Vector3(worldPos.x, y, worldPos.z);
        SpawnWaterRippleRing(p, 0.20f, heavy ? 2.4f : 1.4f, heavy ? 1.15f : 0.85f, new Color(0.92f, 0.97f, 1.0f, 0.84f), heavy ? 0.09f : 0.06f);
        SpawnBurstParticles(
            p + Vector3.up * 0.06f,
            count: heavy ? 22 : 12,
            startColor: new Color(0.90f, 0.96f, 1.0f, 0.85f),
            endColor: new Color(0.80f, 0.90f, 0.98f, 0f),
            speedMin: heavy ? 2.4f : 1.4f,
            speedMax: heavy ? 5.2f : 3.2f,
            sizeMin: 0.06f,
            sizeMax: heavy ? 0.16f : 0.11f,
            lifetime: heavy ? 0.75f : 0.55f,
            gravity: 1.15f,
            coneAngle: 32f);
    }

    /// <summary>Dark crimson-black blood-ink cloud & swirling blood ripples when hooking/catching a human body part.</summary>
    public void SpawnBloodInkWaterSwirl(Vector3 worldPos)
    {
        float y = BlackwaterWaterPhysics.SampleWaveHeight(worldPos) + 0.05f;
        Vector3 p = new Vector3(worldPos.x, y, worldPos.z);

        // Two staggered crimson-black swirling rings
        SpawnWaterRippleRing(p, 0.25f, 3.1f, 1.85f, new Color(0.58f, 0.04f, 0.06f, 0.88f), 0.15f);
        SpawnWaterRippleRing(p + Vector3.up * 0.02f, 0.45f, 2.2f, 1.45f, new Color(0.14f, 0.01f, 0.02f, 0.82f), 0.18f);

        // Rising dark crimson-black ink cloud
        SpawnBurstParticles(
            p + Vector3.up * 0.05f,
            count: 26,
            startColor: new Color(0.36f, 0.02f, 0.03f, 0.85f),
            endColor: new Color(0.06f, 0.01f, 0.01f, 0f),
            speedMin: 0.6f,
            speedMax: 2.1f,
            sizeMin: 0.35f,
            sizeMax: 0.95f,
            lifetime: 1.65f,
            gravity: -0.08f,
            coneAngle: 68f);
    }

    // =========================================================================
    // 3. SCREEN POST-FX: PSYCHOLOGICAL PULSE, PILL RELIEF, ENDING 2 GLITCH
    // =========================================================================

    public void TriggerPsychologicalPulse(float duration = 1.25f)
    {
        psychPulseDuration = Mathf.Max(0.4f, duration);
        psychPulseTimeRemaining = psychPulseDuration;
        pillReliefRemaining = 0f;
    }

    public void TriggerSanityPillRelief(float duration = 1.55f)
    {
        psychPulseTimeRemaining = 0f;
        pillReliefDuration = Mathf.Max(0.5f, duration);
        pillReliefRemaining = pillReliefDuration;
    }

    public void TriggerEnding2GlitchSnap(float duration = 0.74f)
    {
        ending2GlitchDuration = Mathf.Max(0.14f, duration);
        ending2GlitchRemaining = ending2GlitchDuration;
        // Apply immediately on frame 0 so visual horizontal tear & RGB split lock to the exact audio glitch frame!
        BlackwaterAtmosphereFX fx = BlackwaterAtmosphereFX.ActiveInstance ?? BlackwaterAtmosphereFX.EnsureOnMainCamera();
        if (fx != null)
        {
            fx.glitchSnapStrength = 1.0f;
            fx.chromaticAberrationStrength = Mathf.Max(fx.chromaticAberrationStrength, 0.028f);
            fx.horrorVignettePulse = Mathf.Max(fx.horrorVignettePulse, 0.72f);
        }
    }

    public void ClearEnding2GlitchSnap()
    {
        ending2GlitchRemaining = 0f;
        BlackwaterAtmosphereFX fx = BlackwaterAtmosphereFX.ActiveInstance;
        if (fx != null)
        {
            fx.glitchSnapStrength = 0f;
        }
    }

    private void UpdatePostProcessEffects()
    {
        BlackwaterAtmosphereFX fx = BlackwaterAtmosphereFX.ActiveInstance ?? BlackwaterAtmosphereFX.EnsureOnMainCamera();
        float udt = Time.unscaledDeltaTime;

        float horrorVig = 0f;
        float chroma = 0f;
        float warmBloom = 0f;
        float glitch = 0f;
        float desiredFovOffset = 0f;

        if (psychPulseTimeRemaining > 0f)
        {
            psychPulseTimeRemaining = Mathf.Max(0f, psychPulseTimeRemaining - udt);
            float u = 1f - (psychPulseTimeRemaining / Mathf.Max(0.1f, psychPulseDuration));
            float env = Mathf.Sin(u * Mathf.PI);
            float heartbeatPulse = 0.65f + 0.35f * Mathf.Sin(u * Mathf.PI * 4f);
            horrorVig = env * heartbeatPulse * 0.92f;
            chroma = env * 0.018f;
            desiredFovOffset = -4.2f * env * heartbeatPulse;
        }
        else
        {
            // Subtle continuous edge dread when Sanity < 35%
            InsanityManager ins = InsanityManager.Instance;
            if (ins != null && ins.SanityPercent < 35f && !ins.IsPeaceRestored)
            {
                float low = Mathf.Clamp01((35f - ins.SanityPercent) / 35f);
                float throb = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(4.2f, 7.2f, low));
                horrorVig = low * 0.38f * throb;
                chroma = low * 0.0055f;
            }
        }

        if (pillReliefRemaining > 0f)
        {
            pillReliefRemaining = Mathf.Max(0f, pillReliefRemaining - udt);
            float u = 1f - (pillReliefRemaining / Mathf.Max(0.1f, pillReliefDuration));
            warmBloom = Mathf.Sin(u * Mathf.PI) * 0.85f;
            horrorVig *= (1f - Mathf.Clamp01(u * 2f));
            chroma *= (1f - Mathf.Clamp01(u * 2f));
        }

        if (ending2GlitchRemaining > 0f)
        {
            ending2GlitchRemaining = Mathf.Max(0f, ending2GlitchRemaining - udt);
            float u = 1f - (ending2GlitchRemaining / Mathf.Max(0.1f, ending2GlitchDuration));
            // Sharp instant-on step pulse so frame 0 tears immediately and snaps cleanly off at the end
            glitch = u < 0.88f ? 1.0f : Mathf.Lerp(1.0f, 0f, (u - 0.88f) / 0.12f);
            chroma = Mathf.Max(chroma, glitch * 0.028f);
            horrorVig = Mathf.Max(horrorVig, glitch * 0.72f);
        }

        if (fx != null)
        {
            fx.horrorVignettePulse = horrorVig;
            fx.chromaticAberrationStrength = chroma;
            fx.pillReliefWarmBloom = warmBloom;
            fx.glitchSnapStrength = glitch;
        }

        // Apply subtle camera FOV squeeze only when no cutscene is explicitly controlling camera FOV
        Camera cam = Camera.main;
        if (cam != null && !BlackwaterInputGuard.IsCameraTransitionActive)
        {
            if (Mathf.Abs(desiredFovOffset) > 0.01f || Mathf.Abs(currentFovSqueezeOffset) > 0.01f)
            {
                if (lastFovCam != cam || Mathf.Abs(currentFovSqueezeOffset) < 0.01f)
                {
                    lastFovCam = cam;
                    savedBaseFov = cam.fieldOfView - currentFovSqueezeOffset;
                }
                currentFovSqueezeOffset = Mathf.Lerp(currentFovSqueezeOffset, desiredFovOffset, udt * 12f);
                if (Mathf.Abs(desiredFovOffset) < 0.01f && Mathf.Abs(currentFovSqueezeOffset) < 0.05f)
                {
                    currentFovSqueezeOffset = 0f;
                }
                cam.fieldOfView = Mathf.Clamp(savedBaseFov + currentFovSqueezeOffset, 38f, 80f);
            }
        }
        else
        {
            currentFovSqueezeOffset = 0f;
        }
    }

    // =========================================================================
    // 4. COMBAT & RIFLE VFX (MUZZLE FLASH, SMOKE, BRASS SHELL, IMPACTS)
    // =========================================================================

    public void SpawnRifleMuzzleAndShell(Vector3 muzzlePos, Vector3 forward, Vector3 right)
    {
        StartCoroutine(MuzzleFlashRoutine(muzzlePos, forward));

        // Brief gunsmoke puff
        SpawnBurstParticles(
            muzzlePos + forward * 0.08f,
            count: 7,
            startColor: new Color(0.86f, 0.84f, 0.80f, 0.45f),
            endColor: new Color(0.65f, 0.65f, 0.68f, 0f),
            speedMin: 0.4f,
            speedMax: 1.6f,
            sizeMin: 0.08f,
            sizeMax: 0.24f,
            lifetime: 0.48f,
            gravity: -0.15f,
            coneAngle: 28f);

        // Eject spinning brass shell casing to the right
        StartCoroutine(EjectBrassShellRoutine(muzzlePos - forward * 0.26f + right * 0.06f, right, forward));
    }

    private IEnumerator MuzzleFlashRoutine(Vector3 pos, Vector3 forward)
    {
        EnsureSharedMaterials();
        GameObject flashRoot = new GameObject("RifleMuzzleFlash_Runtime");
        flashRoot.transform.position = pos;
        flashRoot.transform.rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward : Vector3.forward, Vector3.up);

        Light l = flashRoot.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1.0f, 0.82f, 0.42f);
        l.intensity = 7.5f;
        l.range = 7.0f;

        // Star-shaped muzzle flash cross quads
        for (int k = 0; k < 2; k++)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(flashRoot.transform, false);
            q.transform.localScale = new Vector3(0.32f, 0.14f, 1f);
            q.transform.localRotation = Quaternion.Euler(0f, 0f, k * 90f + Random.Range(-15f, 15f));
            Renderer r = q.GetComponent<Renderer>();
            if (r != null && sharedParticleMat != null)
            {
                r.material = new Material(sharedParticleMat) { color = new Color(1.0f, 0.92f, 0.58f, 0.95f) };
            }
        }

        yield return new WaitForSeconds(0.055f);
        if (flashRoot != null) Destroy(flashRoot);
    }

    private IEnumerator EjectBrassShellRoutine(Vector3 startPos, Vector3 right, Vector3 forward)
    {
        EnsureSharedMaterials();
        GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shell.name = "BrassShell_Runtime";
        Destroy(shell.GetComponent<Collider>());
        shell.transform.position = startPos;
        shell.transform.localScale = new Vector3(0.014f, 0.032f, 0.014f);
        Renderer r = shell.GetComponent<Renderer>();
        if (r != null && sharedBrassMat != null) r.sharedMaterial = sharedBrassMat;

        Vector3 vel = right * Random.Range(1.6f, 2.5f) + Vector3.up * Random.Range(1.2f, 1.9f) - forward * Random.Range(0.2f, 0.6f);
        Vector3 spin = new Vector3(Random.Range(420f, 760f), Random.Range(320f, 640f), Random.Range(280f, 520f));
        float t = 0f;
        while (t < 0.72f && shell != null)
        {
            float dt = Time.deltaTime;
            t += dt;
            vel.y -= 9.8f * dt;
            shell.transform.position += vel * dt;
            shell.transform.Rotate(spin * dt, Space.Self);
            yield return null;
        }
        if (shell != null) Destroy(shell);
    }

    public void SpawnBulletImpact(Vector3 point, Vector3 normal, ImpactKind kind)
    {
        Vector3 n = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
        switch (kind)
        {
            case ImpactKind.Water:
                SpawnWaterRippleRing(new Vector3(point.x, BlackwaterWaterPhysics.SampleWaveHeight(point) + 0.04f, point.z), 0.15f, 2.2f, 0.95f, new Color(0.92f, 0.97f, 1f, 0.85f), 0.08f);
                SpawnBurstParticles(point, 18, new Color(0.92f, 0.97f, 1f, 0.88f), new Color(0.80f, 0.90f, 0.98f, 0f), 2.8f, 6.2f, 0.07f, 0.16f, 0.72f, 1.35f, 22f);
                break;

            case ImpactKind.HardSurface:
                // Ricochet sparks + wood/concrete dust puff
                SpawnBurstParticles(point + n * 0.04f, 12, new Color(1.0f, 0.86f, 0.42f, 0.95f), new Color(1.0f, 0.35f, 0.08f, 0f), 2.5f, 5.8f, 0.03f, 0.07f, 0.32f, 1.0f, 48f);
                SpawnBurstParticles(point + n * 0.06f, 6, new Color(0.75f, 0.72f, 0.68f, 0.45f), new Color(0.55f, 0.55f, 0.58f, 0f), 0.4f, 1.4f, 0.10f, 0.24f, 0.45f, -0.05f, 55f);
                break;

            case ImpactKind.Enemy:
                // Dark crimson-black spectral mist impact burst
                SpawnBurstParticles(point, 16, new Color(0.45f, 0.04f, 0.06f, 0.88f), new Color(0.05f, 0.02f, 0.04f, 0f), 1.4f, 3.8f, 0.12f, 0.34f, 0.62f, 0.15f, 62f);
                break;
        }
    }

    // =========================================================================
    // 5. BOSS WATERLINE MIST, CABIN PORTAL WISPS & ENDING 3 DAWN MIST
    // =========================================================================

    private void UpdateBossWaterlineMist()
    {
        if (BossEnemy.ActiveBosses == null || BossEnemy.ActiveBosses.Count == 0) return;
        if (Time.time < nextBossWaterMistTime) return;
        nextBossWaterMistTime = Time.time + 0.34f;

        BossEnemy boss = BossEnemy.ActiveBosses[0];
        if (boss == null || boss.IsDefeated || !boss.gameObject.activeInHierarchy) return;

        Vector3 p = boss.transform.position;
        Color mistCol = boss.CurrentAct >= 3
            ? new Color(0.28f, 0.04f, 0.06f, 0.42f)
            : new Color(0.12f, 0.14f, 0.18f, 0.38f);
        SpawnBurstParticles(
            p + Vector3.up * 0.16f,
            count: 5,
            startColor: mistCol,
            endColor: new Color(0.05f, 0.06f, 0.08f, 0f),
            speedMin: 0.3f,
            speedMax: 1.1f,
            sizeMin: 0.55f,
            sizeMax: 1.35f,
            lifetime: 1.35f,
            gravity: -0.06f,
            coneAngle: 75f);
    }

    public void SpawnCabinPortalWisps(Vector3 doorwayPos)
    {
        SpawnBurstParticles(
            doorwayPos + Vector3.up * 0.85f,
            count: 24,
            startColor: new Color(0.16f, 0.04f, 0.22f, 0.85f),
            endColor: new Color(0.04f, 0.01f, 0.06f, 0f),
            speedMin: 0.6f,
            speedMax: 2.2f,
            sizeMin: 0.32f,
            sizeMax: 0.85f,
            lifetime: 1.45f,
            gravity: -0.18f,
            coneAngle: 55f);
    }

    public void SetEnding3RollingDawnMist(bool active, Vector3 pierCenter)
    {
        if (!active)
        {
            if (ending3MistObj != null)
            {
                Destroy(ending3MistObj);
                ending3MistObj = null;
            }
            return;
        }

        if (ending3MistObj != null) return;
        EnsureSharedMaterials();

        ending3MistObj = new GameObject("Ending3_RollingDawnMist");
        ending3MistObj.transform.position = new Vector3(pierCenter.x, 0.85f, pierCenter.z);

        ParticleSystem ps = ending3MistObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(3.2f, 6.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.70f, 0.78f, 0.86f, 0.20f),
            new Color(0.84f, 0.88f, 0.92f, 0.14f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 90;

        var em = ps.emission;
        em.rateOverTime = 16f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(14f, 1.2f, 14f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.76f, 0.84f, 0.90f), 0f), new GradientColorKey(new Color(0.82f, 0.88f, 0.92f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.22f, 0.30f), new GradientAlphaKey(0.18f, 0.72f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer pr = ending3MistObj.GetComponent<ParticleSystemRenderer>();
        if (pr != null && sharedParticleMat != null) pr.sharedMaterial = sharedParticleMat;
        ps.Play();
    }

    // =========================================================================
    // SHARED HELPERS: EXPANDING WATER RINGS & ONE-SHOT PARTICLE BURSTS
    // =========================================================================

    public void SpawnWaterRippleRing(Vector3 center, float startRadius, float endRadius, float duration, Color color, float lineWidth)
    {
        StartCoroutine(WaterRippleRingRoutine(center, startRadius, endRadius, duration, color, lineWidth));
    }

    private IEnumerator WaterRippleRingRoutine(Vector3 center, float startRadius, float endRadius, float duration, Color color, float lineWidth)
    {
        EnsureSharedMaterials();
        GameObject ringObj = new GameObject("WaterRippleRing_Vfx");
        ringObj.transform.position = center;
        LineRenderer lr = ringObj.AddComponent<LineRenderer>();
        const int segs = 28;
        lr.positionCount = segs;
        lr.loop = true;
        lr.useWorldSpace = true;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        if (sharedLineMat != null) lr.sharedMaterial = sharedLineMat;

        float t = 0f;
        while (t < duration && ringObj != null)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
            float r = Mathf.Lerp(startRadius, endRadius, 1f - (1f - u) * (1f - u));
            float alpha = color.a * (1f - u);
            Color c = new Color(color.r, color.g, color.b, alpha);
            lr.startColor = c;
            lr.endColor = c;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * r, center.y, center.z + Mathf.Sin(a) * r));
            }
            yield return null;
        }
        if (ringObj != null) Destroy(ringObj);
    }

    private void SpawnBurstParticles(
        Vector3 position,
        int count,
        Color startColor,
        Color endColor,
        float speedMin,
        float speedMax,
        float sizeMin,
        float sizeMax,
        float lifetime,
        float gravity,
        float coneAngle)
    {
        EnsureSharedMaterials();
        GameObject obj = new GameObject("VfxBurst_Runtime");
        obj.transform.position = position;
        obj.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = false;
        main.duration = lifetime;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = startColor;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = Mathf.Max(count + 4, 32);

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = coneAngle;
        shape.radius = 0.14f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
            new[] { new GradientAlphaKey(startColor.a, 0f), new GradientAlphaKey(endColor.a, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer pr = obj.GetComponent<ParticleSystemRenderer>();
        if (pr != null && sharedParticleMat != null) pr.sharedMaterial = sharedParticleMat;

        ps.Play();
        Destroy(obj, lifetime + 0.35f);
    }
}
