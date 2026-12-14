using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Shared cinematic camera cutscene for ALL 4 Mythic / Legendary fish catches
/// (Glowfin, Crystal Carp, Mistcat, and Leviathan) — PLUS the secret Leviathan Ambush Easter egg!
///
/// Because EVERY Mythic catch opens with the exact same cinematic letterbox camera cut,
/// churning water rings, deep rumble, and dramatic breach out of the waves, the player
/// never expects when a Mythic Leviathan suddenly twists mid-breach, locks glowing eyes
/// onto the camera, opens its jagged jaws, and devours them instead!
/// </summary>
public class LeviathanAmbushCutscene : MonoBehaviour
{
    public static LeviathanAmbushCutscene Instance { get; private set; }
    public bool IsPlaying { get; private set; }

    private GameObject canvasRoot;
    private RectTransform topBar;
    private RectTransform bottomBar;
    private Image screenFlashImage;
    private CanvasGroup captionGroup;
    private TextMeshProUGUI captionText;

    private AudioSource audioSource;
    private AudioClip rumbleClip;
    private AudioClip roarClip;
    private AudioClip chompClip;
    private AudioClip mythicChimeClip;

    private Coroutine activeRoutine;

    public static LeviathanAmbushCutscene GetOrCreate()
    {
        if (Instance != null) return Instance;
        LeviathanAmbushCutscene existing = FindAnyObjectByType<LeviathanAmbushCutscene>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("LeviathanAmbushCutsceneManager");
        Instance = go.AddComponent<LeviathanAmbushCutscene>();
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
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0f;
        audioSource.playOnAwake = false;
        BuildProceduralAudioClips();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (canvasRoot != null) Destroy(canvasRoot);
        if (rumbleClip != null) Destroy(rumbleClip);
        if (roarClip != null) Destroy(roarClip);
        if (chompClip != null) Destroy(chompClip);
        if (mythicChimeClip != null) Destroy(mythicChimeClip);
    }

    /// <summary>
    /// Plays the triumphant Mythic catch cutscene for Glowfin, Crystal Carp, Mistcat, or a survived Leviathan catch.
    /// Uses the EXACT same opening camera setup and breach as the secret Leviathan Ambush!
    /// </summary>
    public static void PlayMythicCatchCutscene(
        Transform playerTransform,
        Vector3 waterSpot,
        DeepLureFishCatalog.FishSpeciesDef species,
        float weightKg,
        Action onCompleted = null)
    {
        GetOrCreate().StartMythicRoutine(playerTransform, waterSpot, species, weightKg, isLeviathanAmbush: false, onCompleted);
    }

    /// <summary>
    /// Plays the secret Leviathan Easter egg ambush: opens identically to a normal Mythic catch cutscene,
    /// then twists mid-breach as the colossal Leviathan turns on the player, lunges into the camera, and kills them.
    /// </summary>
    public static void PlayAmbush(Transform playerTransform, Vector3 waterSpot, float weightKg)
    {
        DeepLureFishCatalog.FishSpeciesDef lev = DeepLureFishCatalog.GetLeviathan();
        GetOrCreate().StartMythicRoutine(playerTransform, waterSpot, lev, weightKg, isLeviathanAmbush: true, onCompleted: null);
    }

    private void StartMythicRoutine(
        Transform playerTransform,
        Vector3 waterSpot,
        DeepLureFishCatalog.FishSpeciesDef species,
        float weightKg,
        bool isLeviathanAmbush,
        Action onCompleted)
    {
        if (IsPlaying)
        {
            onCompleted?.Invoke();
            return;
        }
        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = StartCoroutine(MythicUnifiedCutsceneRoutine(playerTransform, waterSpot, species, weightKg, isLeviathanAmbush, onCompleted));
    }

    public void ForceStopForDevPreview()
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }
        IsPlaying = false;
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        if (canvasRoot != null) canvasRoot.SetActive(false);
    }

    private IEnumerator MythicUnifiedCutsceneRoutine(
        Transform playerTf,
        Vector3 rawWaterSpot,
        DeepLureFishCatalog.FishSpeciesDef species,
        float weightKg,
        bool isLeviathanAmbush,
        Action onCompleted)
    {
        IsPlaying = true;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        DeadweightUIBuilder.EnsureAudioListenerReady();
        EnsureOverlayUI();

        DeadweightHUD.Instance?.HidePrompt();
        DeadweightHUD.Instance?.HidePickupPrompt();
        DeadweightHUD.Instance?.HideFishingProgress();
        FishingIndicatorUI.Instance?.Hide();

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        BasicBehaviour player = playerTf != null ? playerTf.GetComponent<BasicBehaviour>() : FindAnyObjectByType<BasicBehaviour>();
        if (playerTf == null && player != null) playerTf = player.transform;

        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        if (orbitCam != null) orbitCam.enabled = false;
        LockPlayer(player, out bool savedBasic, out bool savedMove, out bool savedAim);

        Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 savedEuler = savedCamRot.eulerAngles;
        float savedPitch = savedEuler.x > 180f ? savedEuler.x - 360f : savedEuler.x;
        float savedFov = cam != null ? cam.fieldOfView : 60f;

        bool savedFog = RenderSettings.fog;
        Color savedFogColor = RenderSettings.fogColor;
        float savedFogDensity = RenderSettings.fogDensity;
        Color savedAmbient = RenderSettings.ambientLight;

        bool isLev = (species != null && species.IsLeviathan) || isLeviathanAmbush;
        if (species == null) species = DeepLureFishCatalog.GetLeviathan();

        // Compute open-water breach point directly in front of player (IDENTICAL framing for all Mythics!)
        Vector3 playerPos = playerTf != null ? playerTf.position : savedCamPos;
        Vector3 seaDir = rawWaterSpot - playerPos;
        seaDir.y = 0f;
        if (seaDir.sqrMagnitude < 1.5f)
        {
            seaDir = playerTf != null ? playerTf.forward : Vector3.forward;
            seaDir.y = 0f;
        }
        if (seaDir.sqrMagnitude < 0.01f) seaDir = Vector3.forward;
        seaDir.Normalize();

        bool onBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        // Identical open-water breach framing & atmosphere for ALL 4 Mythics + Leviathan ambush
        // Push breach out further when aboard the boat so the splash ring never clips into the hull/bow!
        float breachDist = onBoat ? 12.6f : 8.8f;
        Vector3 breachPos = playerPos + seaDir * breachDist;
        if (breachPos.z < BlackwaterWaterPhysics.ShorelineZ + 3.5f)
        {
            breachPos.z = BlackwaterWaterPhysics.ShorelineZ + 5.8f;
            seaDir = (new Vector3(breachPos.x, 0f, breachPos.z) - new Vector3(playerPos.x, 0f, playerPos.z)).normalized;
            if (seaDir.sqrMagnitude < 0.01f) seaDir = Vector3.forward;
        }
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(breachPos);
        breachPos.y = waveY;

        Vector3 sideAxis = Vector3.Cross(Vector3.up, seaDir).normalized;
        // Elevated over-the-bow framing clears the boat cabin roof cleanly when fishing from the boat
        Vector3 cinCamPos = playerPos - seaDir * (onBoat ? 1.65f : 2.15f) + sideAxis * (onBoat ? 2.15f : 1.35f) + Vector3.up * (onBoat ? 2.35f : 1.65f);
        Vector3 waterFocus = breachPos + Vector3.up * 0.55f;
        Quaternion cinCamRot = Quaternion.LookRotation((waterFocus - cinCamPos).normalized, Vector3.up);

        // Identical neutral deep-sea teal opening ring & fog so nothing spoils the reveal before the breach
        Color ringAccent = new Color(0.58f, 0.88f, 0.96f, 0.94f);
        Color targetFogColor = new Color(0.020f, 0.045f, 0.060f);

        canvasRoot.SetActive(true);
        SetLetterbox(0f);
        SetFlash(Color.clear);

        // IDENTICAL OPENING LINE for all 4 Mythics AND the Leviathan ambush so the player cannot tell which one is coming!
        SetCaption("<i>The water falls eerily still... Something massive is breaking the surface.</i>", 0f);

        if (audioSource != null && rumbleClip != null)
        {
            audioSource.PlayOneShot(rumbleClip, 0.85f);
        }

        List<GameObject> tempVisuals = new List<GameObject>();
        LineRenderer warningRing = CreateWaterSplashRing(breachPos, ringAccent);
        if (warningRing != null) tempVisuals.Add(warningRing.gameObject);

        // ── BEAT 1: IDENTICAL CINEMATIC CAMERA CUT & STILLNESS (0.0s -> 1.15s) ──
        const float beat1Dur = 1.15f;
        float t = 0f;
        while (t < beat1Dur)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / beat1Dur));

            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(savedCamPos, cinCamPos, s);
                cam.transform.rotation = Quaternion.Slerp(savedCamRot, cinCamRot, s);
                cam.fieldOfView = Mathf.Lerp(savedFov, 54f, s);
            }

            SetLetterbox(s);
            if (captionGroup != null) captionGroup.alpha = Mathf.InverseLerp(0.18f, 0.72f, s);

            RenderSettings.fog = true;
            RenderSettings.fogColor = Color.Lerp(savedFogColor, targetFogColor, s * 0.80f);
            RenderSettings.fogDensity = Mathf.Lerp(savedFogDensity, Mathf.Max(savedFogDensity, 0.028f), s);
            RenderSettings.ambientLight = Color.Lerp(savedAmbient, new Color(0.06f, 0.12f, 0.15f), s * 0.65f);

            UpdateSplashRing(warningRing, breachPos, Mathf.Lerp(0.6f, 3.5f, s), 1f - s * 0.35f);
            yield return null;
        }

        // ── BEAT 2: DRAMATIC BREACH OUT OF THE WAVES ────────────────────────
        float targetLen = DeepLureFishCatalog.ComputeTargetLengthMeters(species, weightKg);
        float showcaseLen = isLeviathanAmbush
            ? Mathf.Clamp(targetLen * 1.35f, 8.8f, 11.5f)
            : (isLev ? Mathf.Clamp(targetLen * 1.05f, 6.4f, 8.8f) : Mathf.Clamp(targetLen * 1.25f, 2.8f, 4.4f));

        GameObject fishObj = DeepLureFishCatalog.BuildFishVisual(
            species,
            weightKg,
            isHallucination: false,
            overrideTargetLengthMeters: showcaseLen,
            buildArticulatedLeviathanJaws: isLeviathanAmbush,
            addLiveWiggle: !isLeviathanAmbush);
        tempVisuals.Add(fishObj);

        DeepLureFishCatalog.LeviathanJawRig jawRig = fishObj.GetComponent<DeepLureFishCatalog.LeviathanJawRig>();
        Vector3 startUnderwater = breachPos + Vector3.down * (isLev ? 6.2f : 3.2f);
        Vector3 breachApex = breachPos + Vector3.up * (isLev ? 4.1f : 2.35f) - seaDir * (isLeviathanAmbush ? 0.55f : (isLev ? 1.35f : 0.75f));

        Vector3 toCamFromApex = (cinCamPos - breachApex).normalized;
        Quaternion broadsideRot = Quaternion.LookRotation(sideAxis, Vector3.up) * Quaternion.Euler(0f, 0f, -12f);
        Quaternion riseRot = isLeviathanAmbush
            ? Quaternion.LookRotation((toCamFromApex * 0.72f + sideAxis * 0.45f + Vector3.up * 0.58f).normalized, Vector3.up)
            : Quaternion.LookRotation((sideAxis + Vector3.up * 0.55f).normalized, Vector3.up);
        Quaternion stareRot = Quaternion.LookRotation(toCamFromApex, Vector3.up);

        fishObj.transform.SetPositionAndRotation(startUnderwater, riseRot);

        LineRenderer breachRing = CreateWaterSplashRing(breachPos, new Color(0.88f, 0.98f, 1.0f, 0.96f));
        if (breachRing != null) tempVisuals.Add(breachRing.gameObject);

        if (isLeviathanAmbush)
        {
            // ═══ BRANCH A: SECRET EASTER EGG TWIST — LEVIATHAN TURNS AND EATS YOU! ═══
            if (audioSource != null && roarClip != null) audioSource.PlayOneShot(roarClip, 0.95f);

            // Start with normal Mythic header for the first split-second, then reveal the horrifying twist!
            SetCaption($"<b><color=#FFB830>* MYTHIC LEVIATHAN ({weightKg:0.0} kg) *</color></b>", 1f);

            const float beat2Dur = 1.68f;
            bool twistShown = false;
            t = 0f;
            while (t < beat2Dur)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / beat2Dur);

                float riseCurve = 1f - Mathf.Pow(1f - Mathf.Clamp01(p / 0.62f), 3f);
                Vector3 posNow = Vector3.Lerp(startUnderwater, breachApex, riseCurve);
                if (p > 0.62f)
                {
                    float hoverT = (p - 0.62f) / 0.38f;
                    posNow += Vector3.up * Mathf.Sin(hoverT * Mathf.PI) * 0.35f;
                }

                Quaternion rotNow = Quaternion.Slerp(riseRot, stareRot, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.85f, p)));
                fishObj.transform.SetPositionAndRotation(posNow, rotNow);

                if (!twistShown && p >= 0.48f)
                {
                    twistShown = true;
                    SetCaption(
                        $"<b><color=#FFB830>* MYTHIC LEVIATHAN ({weightKg:0.0} kg) *</color></b>\n" +
                        "<color=#FF7A7A><i>Wait... it's not stopping. You didn't catch it — it reeled YOU in!</i></color>",
                        1f);
                }

                if (jawRig != null)
                {
                    float jawOpen = Mathf.SmoothStep(0.16f, 1.0f, Mathf.InverseLerp(0.38f, 0.92f, p));
                    jawRig.SetJawOpen(jawOpen);
                }

                if (cam != null)
                {
                    float shake = Mathf.Lerp(0.18f, 0.06f, p) + (p > 0.70f ? 0.10f : 0f);
                    Vector3 shakeVec = new Vector3(
                        Mathf.Sin(Time.unscaledTime * 54f) * shake,
                        Mathf.Cos(Time.unscaledTime * 47f) * shake * 0.7f,
                        0f);
                    cam.transform.position = cinCamPos + shakeVec;
                    Vector3 headFocus = posNow + fishObj.transform.forward * (showcaseLen * 0.24f) + Vector3.up * 0.12f;
                    cam.transform.rotation = Quaternion.LookRotation((headFocus - cam.transform.position).normalized, Vector3.up);
                    cam.fieldOfView = Mathf.Lerp(54f, 62f, riseCurve);
                }

                UpdateSplashRing(breachRing, breachPos, Mathf.Lerp(1.2f, 11.5f, p), 1f - p);
                UpdateSplashRing(warningRing, breachPos, Mathf.Lerp(5.2f, 9.5f, p), Mathf.Max(0f, 0.65f - p));
                yield return null;
            }

            // Blinding lunge & devour straight into the camera!
            DeadweightAudioManager.Instance?.PlayTerrifyingJumpscare(1.05f, includeHorrorSting: true);
            Vector3 lungeStartPos = fishObj.transform.position;
            Vector3 lungeTargetPos = (cam != null ? cam.transform.position : cinCamPos) +
                                     (cam != null ? cam.transform.forward * 0.55f : seaDir * 0.55f);

            bool chompPlayed = false;
            const float lungeDur = 0.58f;
            t = 0f;
            while (t < lungeDur)
            {
                t += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(t / lungeDur);
                float accel = p * p * p;

                Vector3 levPos = Vector3.Lerp(lungeStartPos, lungeTargetPos, accel);
                Vector3 toCam = ((cam != null ? cam.transform.position : cinCamPos) - levPos);
                if (toCam.sqrMagnitude > 0.001f)
                {
                    fishObj.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                }
                fishObj.transform.position = levPos;

                if (jawRig != null)
                {
                    float jawOpen = p < 0.78f ? 1.0f : Mathf.Lerp(1.0f, 0.02f, (p - 0.78f) / 0.22f);
                    jawRig.SetJawOpen(jawOpen);
                }

                if (p >= 0.75f && !chompPlayed)
                {
                    chompPlayed = true;
                    if (DeadweightAudioManager.Instance != null)
                    {
                        DeadweightAudioManager.Instance.PlaySfx2D(DeadweightAudioManager.SfxId.LeviathanJawCrunch, 1.0f, 0.02f, 0.02f);
                    }
                    else if (audioSource != null && chompClip != null)
                    {
                        audioSource.PlayOneShot(chompClip, 1.0f);
                    }
                }

                if (cam != null)
                {
                    float shake = Mathf.Lerp(0.08f, 0.48f, accel);
                    Vector3 shakeVec = new Vector3(
                        Mathf.Sin(Time.unscaledTime * 88f) * shake,
                        Mathf.Cos(Time.unscaledTime * 79f) * shake,
                        0f);
                    cam.transform.position = cinCamPos + shakeVec;
                    cam.fieldOfView = Mathf.Lerp(64f, 82f, accel);
                }

                if (p > 0.68f)
                {
                    float flashT = Mathf.InverseLerp(0.68f, 0.90f, p);
                    Color c = Color.Lerp(new Color(0.55f, 0.03f, 0.05f, 0f), new Color(0.45f, 0.01f, 0.02f, 0.95f), flashT);
                    if (p > 0.90f) c = Color.Lerp(c, Color.black, (p - 0.90f) / 0.10f);
                    SetFlash(c);
                }
                yield return null;
            }

            SetFlash(Color.black);
            SetCaption("<size=34><b><color=#FFB830>* SECRET EASTER EGG *</color></b></size>\n<color=#FF5454><b>DEVOURED BY THE LEVIATHAN</b></color>", 1f);
            yield return new WaitForSecondsRealtime(1.15f);

            CleanupVisualsAndAtmosphere(tempVisuals, savedFog, savedFogColor, savedFogDensity, savedAmbient);
            if (cam != null)
            {
                cam.fieldOfView = savedFov;
                cam.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            }
            if (orbitCam != null && orbitWasEnabled) orbitCam.enabled = true;

            canvasRoot.SetActive(false);
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            IsPlaying = false;
            activeRoutine = null;

            PlayerHealth hp = playerTf != null ? playerTf.GetComponent<PlayerHealth>() : FindAnyObjectByType<PlayerHealth>();
            if (hp != null) hp.KillByLeviathan(weightKg);
            else GameFlowManager.Instance?.TriggerLeviathanEasterEggDeath(weightKg);
            yield break;
        }
        else
        {
            // ═══ BRANCH B: TRIUMPHANT MYTHIC CATCH SHOWCASE (ALL 4 MYTHICS!) ═══
            if (audioSource != null)
            {
                if (roarClip != null) audioSource.PlayOneShot(roarClip, isLev ? 0.65f : 0.42f);
                if (mythicChimeClip != null) audioSource.PlayOneShot(mythicChimeClip, 0.85f);
            }

            int sellVal = DeepLureFishCatalog.CalculateSellValue(species, weightKg, false);
            string fishUpper = species != null ? species.displayName.ToUpperInvariant() : "MYTHIC FISH";
            SetCaption(
                $"<size=30><b><color=#FFB830>* LEGENDARY MYTHIC CAUGHT: {fishUpper} *</color></b></size>\n" +
                $"<color=#D8F4FF>{weightKg:0.0} kg  |  {targetLen:0.00} m  |  Value: </color><color=#8BE0A2><b>${sellVal}</b></color>",
                1f);

            // Heroic breach + dramatic showcase orbit (skippable with Space after 1.1s)
            const float showcaseDur = 2.65f;
            Vector3 orbitOffset = cinCamPos - breachApex;
            t = 0f;
            while (t < showcaseDur)
            {
                t += Time.unscaledDeltaTime;
                if (t > 1.1f && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)))
                {
                    break;
                }

                float p = Mathf.Clamp01(t / showcaseDur);
                float riseCurve = 1f - Mathf.Pow(1f - Mathf.Clamp01(p / 0.36f), 3f);
                Vector3 posNow = Vector3.Lerp(startUnderwater, breachApex, riseCurve);
                if (p > 0.36f)
                {
                    posNow += Vector3.up * Mathf.Sin((p - 0.36f) * Mathf.PI * 2.2f) * 0.24f;
                }

                Quaternion rotNow = Quaternion.Slerp(riseRot, broadsideRot, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.55f, p)));
                fishObj.transform.SetPositionAndRotation(posNow, rotNow);

                if (cam != null)
                {
                    float orbitDeg = Mathf.Sin(p * Mathf.PI) * 14f;
                    Vector3 camNow = breachApex + Quaternion.Euler(0f, orbitDeg, 0f) * orbitOffset;
                    float rumble = p < 0.35f ? Mathf.Lerp(0.14f, 0f, p / 0.35f) : 0f;
                    camNow += new Vector3(Mathf.Sin(Time.unscaledTime * 50f) * rumble, Mathf.Cos(Time.unscaledTime * 44f) * rumble * 0.6f, 0f);
                    cam.transform.position = camNow;
                    cam.transform.rotation = Quaternion.LookRotation((posNow - camNow).normalized, Vector3.up);
                    cam.fieldOfView = Mathf.Lerp(54f, isLev ? 62f : 52f, riseCurve);
                }

                UpdateSplashRing(breachRing, breachPos, Mathf.Lerp(1.0f, isLev ? 10.0f : 6.2f, Mathf.Clamp01(p * 1.4f)), Mathf.Max(0f, 1f - p * 1.3f));
                UpdateSplashRing(warningRing, breachPos, Mathf.Lerp(isLev ? 5.2f : 3.4f, isLev ? 8.5f : 5.5f, p), Mathf.Max(0f, 0.6f - p));
                yield return null;
            }

            // Smoothly return camera & atmosphere to normal gameplay
            Vector3 retStartPos = cam != null ? cam.transform.position : cinCamPos;
            Quaternion retStartRot = cam != null ? cam.transform.rotation : cinCamRot;
            float retStartFov = cam != null ? cam.fieldOfView : 54f;

            const float glideOut = 0.72f;
            t = 0f;
            while (t < glideOut)
            {
                t += Time.unscaledDeltaTime;
                float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / glideOut));

                if (cam != null)
                {
                    cam.transform.position = Vector3.Lerp(retStartPos, savedCamPos, s);
                    cam.transform.rotation = Quaternion.Slerp(retStartRot, savedCamRot, s);
                    cam.fieldOfView = Mathf.Lerp(retStartFov, savedFov, s);
                }

                SetLetterbox(1f - s);
                if (captionGroup != null) captionGroup.alpha = 1f - Mathf.Clamp01(s * 1.5f);

                RenderSettings.fogColor = Color.Lerp(targetFogColor, savedFogColor, s);
                RenderSettings.fogDensity = Mathf.Lerp(Mathf.Max(savedFogDensity, 0.028f), savedFogDensity, s);
                RenderSettings.ambientLight = Color.Lerp(new Color(0.06f, 0.12f, 0.15f), savedAmbient, s);
                yield return null;
            }

            CleanupVisualsAndAtmosphere(tempVisuals, savedFog, savedFogColor, savedFogDensity, savedAmbient);
            canvasRoot.SetActive(false);

            if (cam != null)
            {
                cam.fieldOfView = savedFov;
                cam.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            }
            if (orbitCam != null)
            {
                orbitCam.SetAngles(savedEuler.y, -savedPitch);
                orbitCam.enabled = orbitWasEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
            }

            RestorePlayer(player, savedBasic, savedMove, savedAim);
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            IsPlaying = false;
            activeRoutine = null;

            onCompleted?.Invoke();
        }
    }

    private static void CleanupVisualsAndAtmosphere(
        List<GameObject> tempVisuals,
        bool savedFog,
        Color savedFogColor,
        float savedFogDensity,
        Color savedAmbient)
    {
        foreach (GameObject go in tempVisuals)
        {
            if (go != null) Destroy(go);
        }
        RenderSettings.fog = savedFog;
        RenderSettings.fogColor = savedFogColor;
        RenderSettings.fogDensity = savedFogDensity;
        RenderSettings.ambientLight = savedAmbient;
    }

    private static void LockPlayer(BasicBehaviour player, out bool savedBasic, out bool savedMove, out bool savedAim)
    {
        savedBasic = false;
        savedMove = false;
        savedAim = false;
        if (player == null) return;

        MoveBehaviour mb = player.GetComponent<MoveBehaviour>();
        AimBehaviourBasic ab = player.GetComponent<AimBehaviourBasic>();
        savedBasic = player.enabled;
        savedMove = mb != null && mb.enabled;
        savedAim = ab != null && ab.enabled;

        player.enabled = false;
        if (mb != null) mb.enabled = false;
        if (ab != null) ab.enabled = false;

        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private static void RestorePlayer(BasicBehaviour player, bool savedBasic, bool savedMove, bool savedAim)
    {
        if (player == null) return;
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        MoveBehaviour mb = player.GetComponent<MoveBehaviour>();
        AimBehaviourBasic ab = player.GetComponent<AimBehaviourBasic>();

        if (!aboardBoat)
        {
            player.enabled = savedBasic;
            if (mb != null) mb.enabled = savedMove;
            if (ab != null) ab.enabled = savedAim;
        }
        else if (ab != null)
        {
            ab.enabled = true;
        }
    }

    private static LineRenderer CreateWaterSplashRing(Vector3 center, Color color)
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;

        GameObject obj = new GameObject("MythicSplashRing");
        LineRenderer lr = obj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 36;
        lr.startWidth = 0.22f;
        lr.endWidth = 0.22f;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = new Material(shader) { color = color };
        UpdateSplashRing(lr, center, 1.0f, 1.0f);
        return lr;
    }

    private static void UpdateSplashRing(LineRenderer lr, Vector3 center, float radius, float alpha01)
    {
        if (lr == null) return;
        int n = lr.positionCount;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius, center.y + 0.08f, center.z + Mathf.Sin(a) * radius));
        }
        Color c = lr.sharedMaterial != null ? lr.sharedMaterial.color : Color.white;
        c.a = Mathf.Clamp01(alpha01);
        lr.startColor = c;
        lr.endColor = c;
    }

    private void EnsureOverlayUI()
    {
        if (canvasRoot != null) return;

        canvasRoot = new GameObject("MythicCatchCutsceneCanvas");
        Canvas canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 105;
        CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject flashObj = new GameObject("AmbushFlash");
        flashObj.transform.SetParent(canvasRoot.transform, false);
        RectTransform flashRt = flashObj.AddComponent<RectTransform>();
        flashRt.anchorMin = Vector2.zero;
        flashRt.anchorMax = Vector2.one;
        flashRt.offsetMin = Vector2.zero;
        flashRt.offsetMax = Vector2.zero;
        screenFlashImage = flashObj.AddComponent<Image>();
        screenFlashImage.color = Color.clear;
        screenFlashImage.raycastTarget = false;

        GameObject topObj = new GameObject("TopLetterbox");
        topObj.transform.SetParent(canvasRoot.transform, false);
        topBar = topObj.AddComponent<RectTransform>();
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 1f);
        topBar.sizeDelta = Vector2.zero;
        Image topImg = topObj.AddComponent<Image>();
        topImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        topImg.raycastTarget = false;

        GameObject botObj = new GameObject("BottomLetterbox");
        botObj.transform.SetParent(canvasRoot.transform, false);
        bottomBar = botObj.AddComponent<RectTransform>();
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.sizeDelta = Vector2.zero;
        Image botImg = botObj.AddComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        botImg.raycastTarget = false;

        GameObject capObj = new GameObject("CaptionGroup");
        capObj.transform.SetParent(canvasRoot.transform, false);
        RectTransform capRt = capObj.AddComponent<RectTransform>();
        capRt.anchorMin = Vector2.zero;
        capRt.anchorMax = Vector2.one;
        capRt.offsetMin = Vector2.zero;
        capRt.offsetMax = Vector2.zero;
        captionGroup = capObj.AddComponent<CanvasGroup>();
        captionGroup.alpha = 0f;
        captionGroup.blocksRaycasts = false;

        captionText = DeadweightUIBuilder.CreateLabel(
            capObj.transform, "MythicCaption", "",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f),
            24f, TextAlignmentOptions.Center, 1380f, new Color(0.95f, 0.95f, 0.96f), 116f);
        captionText.textWrappingMode = TextWrappingModes.Normal;

        canvasRoot.SetActive(false);
    }

    private void SetLetterbox(float progress01)
    {
        float p = Mathf.Clamp01(progress01);
        if (topBar != null) topBar.sizeDelta = new Vector2(0f, 112f * p);
        if (bottomBar != null) bottomBar.sizeDelta = new Vector2(0f, 136f * p);
    }

    private void SetFlash(Color c)
    {
        if (screenFlashImage != null) screenFlashImage.color = c;
    }

    private void SetCaption(string text, float alpha)
    {
        if (captionText != null) captionText.text = text;
        if (captionGroup != null) captionGroup.alpha = Mathf.Clamp01(alpha);
    }

    // ── Procedural Audio Synthesis (Rumble, Breach Roar, Chomp, Mythic Chime) ─
    private void BuildProceduralAudioClips()
    {
        const int sr = 22050;
        rumbleClip = CreateRumbleClip(sr, 1.8f);
        roarClip = CreateRoarClip(sr, 1.9f);
        chompClip = CreateChompClip(sr, 0.65f);
        mythicChimeClip = CreateMythicChimeClip(sr, 2.2f);
    }

    private static AudioClip CreateRumbleClip(int sr, float dur)
    {
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
            float sub = Mathf.Sin(2f * Mathf.PI * (38f + t * 10f) * t) * 0.55f;
            float mid = Mathf.Sin(2f * Mathf.PI * 72f * t) * 0.25f;
            float noise = (Mathf.PerlinNoise(t * 28f, 0.3f) * 2f - 1f) * 0.20f;
            data[i] = Mathf.Clamp((sub + mid + noise) * env * 0.85f, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("MythicRumble", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateRoarClip(int sr, float dur)
    {
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        System.Random rng = new System.Random(1337);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float p = t / dur;
            float env = Mathf.Clamp01(p * 7f) * Mathf.Pow(1f - p, 1.15f);
            float freq = Mathf.Lerp(118f, 44f, p) + Mathf.Sin(t * 24f) * 14f;
            float growl = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.50f + Mathf.Sin(2f * Mathf.PI * freq * 1.52f * t) * 0.25f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.14f);
            data[i] = Mathf.Clamp((growl + lp * 0.95f) * env * 0.95f, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("MythicBreachRoar", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateChompClip(int sr, float dur)
    {
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        System.Random rng = new System.Random(9001);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float snapEnv = Mathf.Exp(-t * 16f);
            float thudEnv = Mathf.Exp(-t * 6.5f);
            float crunch = (float)(rng.NextDouble() * 2.0 - 1.0) * snapEnv * 0.85f;
            float impact = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 32f, Mathf.Clamp01(t * 4f)) * t) * thudEnv * 0.75f;
            data[i] = Mathf.Clamp(crunch + impact, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("LeviathanChomp", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateMythicChimeClip(int sr, float dur)
    {
        // Ethereal deep-sea legendary triad swell (D4 - A4 - F#5)
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Clamp01(t * 4.5f) * Mathf.Exp(-t * 1.45f);
            float c1 = Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.35f;
            float c2 = Mathf.Sin(2f * Mathf.PI * 440.00f * t) * 0.30f;
            float c3 = Mathf.Sin(2f * Mathf.PI * 587.33f * t) * 0.22f;
            float shimmer = Mathf.Sin(2f * Mathf.PI * 880.00f * t) * 0.12f * Mathf.Clamp01(t - 0.12f);
            data[i] = Mathf.Clamp((c1 + c2 + c3 + shimmer) * env * 0.85f, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("MythicTriumphChime", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
