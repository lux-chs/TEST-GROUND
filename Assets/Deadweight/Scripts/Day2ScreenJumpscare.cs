using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sudden, fast on-screen horror jumpscare for Day 2 (zero HP damage, no swimming monster chase).
/// Flashes a full-screen horror apparition overlay for 0.4–0.8 seconds with a rapid scale/zoom-in punch,
/// strobe jitter, brief camera shake, and a loud audio stinger, then clears immediately.
/// Optional custom Sprite and AudioClip can be assigned in the Inspector; procedural PSX-horror
/// visuals and audio are auto-generated if left unassigned.
/// </summary>
[DefaultExecutionOrder(300)]
public class Day2ScreenJumpscare : MonoBehaviour
{
    public static Day2ScreenJumpscare Instance { get; private set; }
    public static bool IsPlaying => Instance != null && Instance.isPlaying;

    [Header("Optional Custom Overrides")]
    [Tooltip("Optional full-screen horror sprite. If null, a procedural drowned-shadow apparition texture is generated.")]
    public Sprite customJumpscareSprite;
    [Tooltip("Optional loud stinger AudioClip. If null, a layered horror shriek + sub-impact stinger is synthesized.")]
    public AudioClip customStingerClip;

    [Header("Timing & Punch (0.4s - 0.8s)")]
    [Range(0.4f, 0.8f)]
    public float defaultDuration = 0.56f;
    public float startScale = 0.72f;
    public float punchScale = 1.44f;
    public float endScale = 1.62f;
    public float shakePositionAmplitude = 0.14f;
    public float shakeRotationDegrees = 4.2f;
    [Range(0.2f, 1.0f)]
    public float stingerVolume = 0.95f;

    private Canvas overlayCanvas;
    private CanvasGroup overlayGroup;
    private GameObject overlayRoot;
    private Image backdropImage;
    private Image strobeImage;
    private RawImage proceduralFaceImage;
    private Image customFaceImage;
    private RectTransform faceRect;
    private AudioSource audioSource;

    private Texture2D proceduralTexture;
    private AudioClip proceduralStinger;
    private Coroutine activeRoutine;
    private bool isPlaying;

    // Camera shake state (applied after orbit/boat camera in LateUpdate and cleanly undone next frame)
    private float shakeRemaining;
    private float shakeTotalDuration;
    private float shakePosAmp;
    private float shakeRotAmp;
    private Camera shakenCamera;
    private Vector3 appliedPosOffset;
    private Quaternion appliedRotOffset = Quaternion.identity;
    private bool hasAppliedShake;

    private static readonly string[] Day2Whispers =
    {
        "Something flashed right in front of your eyes—then vanished into the black mist.",
        "Hollow pale eyes stared straight through you... and then nothing was there.",
        "A drowned silhouette lunged out of the dark—no wound, only cold terror."
    };

    public static Day2ScreenJumpscare GetOrCreate()
    {
        if (Instance != null) return Instance;

        Day2ScreenJumpscare existing = FindAnyObjectByType<Day2ScreenJumpscare>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject go = new GameObject("Day2ScreenJumpscare");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<Day2ScreenJumpscare>();
        return Instance;
    }

    /// <summary>
    /// Instantly flashes the Day 2 on-screen jumpscare for 0.4–0.8 seconds with scale punch,
    /// camera shake, and a loud audio stinger — never spawns a swimming enemy or starts combat.
    /// </summary>
    public static void Trigger(float duration = 0.56f, string customWhisper = null, float intensity = 1.0f)
    {
        Day2ScreenJumpscare controller = GetOrCreate();
        if (controller == null) return;
        controller.Play(duration, customWhisper, intensity);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureAudioSource();
        BuildOverlayUI();
    }

    void OnDestroy()
    {
        RevertCameraShake();
        if (Instance == this) Instance = null;
        if (proceduralTexture != null) Destroy(proceduralTexture);
        if (proceduralStinger != null) Destroy(proceduralStinger);
    }

    void Update()
    {
        // Undo last frame's additive shake before camera scripts compute this frame's transform
        RevertCameraShake();
    }

    void LateUpdate()
    {
        if (shakeRemaining <= 0f) return;

        shakeRemaining -= Time.unscaledDeltaTime;
        if (shakeRemaining <= 0f)
        {
            shakeRemaining = 0f;
            return;
        }

        Camera cam = Camera.main;
        if (cam == null) return;

        float norm = Mathf.Clamp01(shakeRemaining / Mathf.Max(0.05f, shakeTotalDuration));
        float decay = norm * norm;
        float t = Time.unscaledTime;

        Vector3 localJolt = new Vector3(
            Mathf.Sin(t * 97f) * 0.65f + (Random.value * 2f - 1f) * 0.35f,
            Mathf.Cos(t * 113f) * 0.65f + (Random.value * 2f - 1f) * 0.35f,
            0f) * (shakePosAmp * decay);

        Vector3 worldOffset = cam.transform.TransformDirection(localJolt);
        Quaternion rotOffset = Quaternion.Euler(
            (Random.value * 2f - 1f) * shakeRotAmp * decay,
            (Random.value * 2f - 1f) * shakeRotAmp * decay,
            Mathf.Sin(t * 89f) * (shakeRotAmp * 1.35f) * decay);

        cam.transform.position += worldOffset;
        cam.transform.rotation *= rotOffset;

        shakenCamera = cam;
        appliedPosOffset = worldOffset;
        appliedRotOffset = rotOffset;
        hasAppliedShake = true;
    }

    public void Play(float duration = -1f, string customWhisper = null, float intensity = 1.0f)
    {
        if (overlayRoot == null) BuildOverlayUI();
        EnsureAudioSource();

        float clampedDuration = Mathf.Clamp(duration > 0f ? duration : defaultDuration, 0.40f, 0.80f);
        float clampedIntensity = Mathf.Clamp(intensity, 0.5f, 1.35f);

        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            ClearOverlayImmediately();
        }

        activeRoutine = StartCoroutine(JumpscareRoutine(clampedDuration, customWhisper, clampedIntensity));
    }

    public void ClearOverlayImmediately()
    {
        isPlaying = false;
        shakeRemaining = 0f;
        RevertCameraShake();

        if (overlayGroup != null) overlayGroup.alpha = 0f;
        if (faceRect != null)
        {
            faceRect.localScale = Vector3.one;
            faceRect.anchoredPosition = Vector2.zero;
            faceRect.localRotation = Quaternion.identity;
        }
        if (overlayRoot != null) overlayRoot.SetActive(false);
    }

    private IEnumerator JumpscareRoutine(float duration, string customWhisper, float intensity)
    {
        isPlaying = true;

        // Pick custom sprite if wired in Inspector; otherwise use procedural horror face texture
        bool useCustom = customJumpscareSprite != null && customFaceImage != null;
        if (customFaceImage != null)
        {
            customFaceImage.sprite = customJumpscareSprite;
            customFaceImage.gameObject.SetActive(useCustom);
        }
        if (proceduralFaceImage != null)
        {
            proceduralFaceImage.gameObject.SetActive(!useCustom);
        }

        // Play loud stinger immediately on frame 0
        PlayStinger(intensity);

        // Kick off camera shake for the duration of the flash (+ a crisp 0.08s settle)
        shakeTotalDuration = duration + 0.08f;
        shakeRemaining = shakeTotalDuration;
        shakePosAmp = shakePositionAmplitude * intensity;
        shakeRotAmp = shakeRotationDegrees * intensity;

        // Also pulse HUD vignette slightly so there's a haunting residual rim after the overlay vanishes
        DeadweightHUD.Instance?.TriggerJumpscareFlash(0.82f);

        overlayRoot.SetActive(true);
        overlayGroup.alpha = 1f;

        float elapsed = 0f;
        float punchEnd = Mathf.Min(0.10f, duration * 0.20f);
        float cutOutStart = duration - 0.06f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(elapsed / duration);

            // Rapid explosive zoom-in punch on entry, then aggressive creeping zoom + micro-jitter
            float scale;
            if (elapsed <= punchEnd)
            {
                float p = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, punchEnd));
                // Snap ease-out cubic punch into the camera
                float ease = 1f - (1f - p) * (1f - p) * (1f - p);
                scale = Mathf.Lerp(startScale, punchScale, ease);
            }
            else
            {
                float holdU = Mathf.Clamp01((elapsed - punchEnd) / Mathf.Max(0.01f, duration - punchEnd));
                scale = Mathf.Lerp(punchScale, endScale, holdU) + Mathf.Sin(elapsed * 78f) * 0.045f;
            }

            if (faceRect != null)
            {
                faceRect.localScale = new Vector3(scale, scale, 1f);

                float jitterAmp = Mathf.Lerp(32f, 16f, u) * intensity;
                faceRect.anchoredPosition = new Vector2(
                    (Random.value * 2f - 1f) * jitterAmp,
                    (Random.value * 2f - 1f) * jitterAmp * 0.75f);

                float tiltDeg = (Random.value * 2f - 1f) * 5.2f * intensity;
                faceRect.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
            }

            // Sharp crimson/white strobe bursts on the very first frames & mid-scream
            if (strobeImage != null)
            {
                bool initialWhiteFlash = elapsed < 0.045f;
                bool midCrimsonStrobe = (elapsed > 0.14f && elapsed < 0.185f) || (elapsed > 0.30f && elapsed < 0.335f);
                if (initialWhiteFlash)
                {
                    strobeImage.color = new Color(0.92f, 0.94f, 0.98f, 0.38f);
                }
                else if (midCrimsonStrobe)
                {
                    strobeImage.color = new Color(0.55f, 0.02f, 0.03f, 0.34f);
                }
                else
                {
                    strobeImage.color = new Color(0f, 0f, 0f, 0f);
                }
            }

            if (backdropImage != null)
            {
                backdropImage.color = new Color(0.01f, 0.01f, 0.02f, Mathf.Lerp(0.92f, 0.78f, u));
            }

            // Crisp fast cut-out on the last 60ms so it vanishes like a sudden hallucination
            if (elapsed >= cutOutStart)
            {
                float fadeOut = 1f - Mathf.Clamp01((elapsed - cutOutStart) / Mathf.Max(0.01f, duration - cutOutStart));
                overlayGroup.alpha = fadeOut;
            }
            else
            {
                overlayGroup.alpha = 1f;
            }

            yield return null;
        }

        // Immediately clear overlay — no lingering image, no swimming monster, no combat
        ClearOverlayImmediately();
        activeRoutine = null;

        string whisper = !string.IsNullOrEmpty(customWhisper)
            ? customWhisper
            : Day2Whispers[Random.Range(0, Day2Whispers.Length)];
        DeadweightHUD.Instance?.ShowNotification(whisper, 2.8f);
    }

    private void RevertCameraShake()
    {
        if (!hasAppliedShake) return;
        if (shakenCamera != null)
        {
            shakenCamera.transform.position -= appliedPosOffset;
            shakenCamera.transform.rotation *= Quaternion.Inverse(appliedRotOffset);
        }
        appliedPosOffset = Vector3.zero;
        appliedRotOffset = Quaternion.identity;
        hasAppliedShake = false;
    }

    private void EnsureAudioSource()
    {
        if (audioSource != null) return;
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f; // Pure 2D full-volume stinger
        audioSource.ignoreListenerPause = true;
    }

    private void PlayStinger(float intensity)
    {
        EnsureAudioSource();
        AudioClip clip = customStingerClip != null ? customStingerClip : GetOrCreateProceduralStinger();
        if (clip == null || audioSource == null) return;

        audioSource.pitch = Random.Range(0.94f, 1.06f);
        audioSource.PlayOneShot(clip, Mathf.Clamp01(stingerVolume * intensity));
    }

    private void BuildOverlayUI()
    {
        if (overlayRoot != null) return;

        GameObject canvasObj = new GameObject("Day2JumpscareCanvas");
        canvasObj.transform.SetParent(transform, false);

        overlayCanvas = canvasObj.AddComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 950;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        overlayRoot = new GameObject("JumpscareOverlayRoot");
        overlayRoot.transform.SetParent(canvasObj.transform, false);
        RectTransform rootRect = overlayRoot.AddComponent<RectTransform>();
        StretchFull(rootRect);

        overlayGroup = overlayRoot.AddComponent<CanvasGroup>();
        overlayGroup.alpha = 0f;
        overlayGroup.blocksRaycasts = false;
        overlayGroup.interactable = false;

        // 1. Pitch-black full-screen backdrop
        GameObject bgObj = new GameObject("Backdrop");
        bgObj.transform.SetParent(overlayRoot.transform, false);
        backdropImage = bgObj.AddComponent<Image>();
        backdropImage.color = new Color(0.01f, 0.01f, 0.02f, 0.90f);
        backdropImage.raycastTarget = false;
        StretchFull(bgObj.GetComponent<RectTransform>());

        // 2. Centered horror apparition container (animated with scale punch + jitter)
        GameObject faceHolder = new GameObject("HorrorFaceHolder");
        faceHolder.transform.SetParent(overlayRoot.transform, false);
        faceRect = faceHolder.AddComponent<RectTransform>();
        faceRect.anchorMin = new Vector2(0.5f, 0.5f);
        faceRect.anchorMax = new Vector2(0.5f, 0.5f);
        faceRect.pivot = new Vector2(0.5f, 0.5f);
        faceRect.sizeDelta = new Vector2(1180f, 1180f);
        faceRect.anchoredPosition = Vector2.zero;

        // Procedural drowned shadow face
        GameObject procObj = new GameObject("ProceduralHorrorFace");
        procObj.transform.SetParent(faceHolder.transform, false);
        proceduralFaceImage = procObj.AddComponent<RawImage>();
        proceduralFaceImage.texture = GetOrCreateProceduralHorrorTexture();
        proceduralFaceImage.color = Color.white;
        proceduralFaceImage.raycastTarget = false;
        StretchFull(procObj.GetComponent<RectTransform>());

        // Optional custom Inspector sprite slot
        GameObject customObj = new GameObject("CustomHorrorFace");
        customObj.transform.SetParent(faceHolder.transform, false);
        customFaceImage = customObj.AddComponent<Image>();
        customFaceImage.preserveAspect = false;
        customFaceImage.color = Color.white;
        customFaceImage.raycastTarget = false;
        StretchFull(customObj.GetComponent<RectTransform>());
        customObj.SetActive(false);

        // 3. Top strobe flash layer
        GameObject strobeObj = new GameObject("StrobeFlash");
        strobeObj.transform.SetParent(overlayRoot.transform, false);
        strobeImage = strobeObj.AddComponent<Image>();
        strobeImage.color = Color.clear;
        strobeImage.raycastTarget = false;
        StretchFull(strobeObj.GetComponent<RectTransform>());

        overlayRoot.SetActive(false);
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// Generates a high-contrast 512x512 PSX/analog-horror drowned apparition face:
    /// hollow pitch-black sockets with piercing blood-pale pupils, gaunt sunken skull contours,
    /// gaping jagged maw, dripping abyssal veins, and CRT static scanlines.
    /// </summary>
    private Texture2D GetOrCreateProceduralHorrorTexture()
    {
        if (proceduralTexture != null) return proceduralTexture;

        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = (y / (float)(size - 1)) * 2f - 1f; // -1 (bottom) .. +1 (top)
            float scanline = (y % 4 == 0) ? 0.86f : 1.0f;

            for (int x = 0; x < size; x++)
            {
                float nx = (x / (float)(size - 1)) * 2f - 1f;

                // Deterministic high-frequency analog film grain
                float grain = Mathf.Sin(nx * 193.7f + ny * 317.3f) * Mathf.Cos(nx * 421.1f - ny * 149.9f);
                float drip = Mathf.Sin(nx * 14.0f) * 0.045f + Mathf.Cos(nx * 29.0f + ny * 3.0f) * 0.02f;

                // Gaunt elongated drowned head silhouette
                float headX = nx / (0.48f - Mathf.Clamp01(-ny) * 0.14f);
                float headY = (ny - 0.04f) / 0.72f;
                float headDist = Mathf.Sqrt(headX * headX + headY * headY);
                float headMask = 1f - SmoothStep(0.76f + drip, 1.06f + drip, headDist);

                // Cheekbone & brow pale skeletal highlights
                float browHighlight = Mathf.Exp(-((ny - 0.34f) * (ny - 0.34f)) * 28f) * Mathf.Exp(-(nx * nx) * 4.5f);
                float leftCheek = Mathf.Exp(-((nx + 0.25f) * (nx + 0.25f) * 26f + (ny + 0.03f) * (ny + 0.03f) * 28f));
                float rightCheek = Mathf.Exp(-((nx - 0.25f) * (nx - 0.25f) * 26f + (ny + 0.03f) * (ny + 0.03f) * 28f));
                float noseBridge = Mathf.Exp(-((nx * nx) * 180f + (ny - 0.02f) * (ny - 0.02f) * 14f));
                float chinHighlight = Mathf.Exp(-((nx * nx) * 22f + (ny + 0.62f) * (ny + 0.62f) * 45f));

                float fleshShade = headMask * (0.14f + browHighlight * 0.38f + (leftCheek + rightCheek) * 0.44f + noseBridge * 0.32f + chinHighlight * 0.26f);

                // Hollow sunken eye sockets
                float leftEyeDist = EllipseDist(nx, ny, -0.21f, 0.16f, 0.135f, 0.115f);
                float rightEyeDist = EllipseDist(nx, ny, 0.21f, 0.16f, 0.135f, 0.115f);
                float socketMask = Mathf.Max(
                    1f - SmoothStep(0.72f, 1.12f, leftEyeDist),
                    1f - SmoothStep(0.72f, 1.12f, rightEyeDist));

                // Piercing dilated pale/blood-red pinhole irises inside black sockets
                float leftIris = EllipseDist(nx, ny, -0.205f, 0.165f, 0.038f, 0.038f);
                float rightIris = EllipseDist(nx, ny, 0.205f, 0.165f, 0.038f, 0.038f);
                float irisGlow = Mathf.Max(
                    1f - SmoothStep(0.45f, 1.15f, leftIris),
                    1f - SmoothStep(0.45f, 1.15f, rightIris));
                float pinhole = Mathf.Max(
                    1f - SmoothStep(0.18f, 0.36f, leftIris),
                    1f - SmoothStep(0.18f, 0.36f, rightIris));

                // Hollow nasal cavity
                float noseHole = 1f - SmoothStep(0.65f, 1.05f, EllipseDist(nx, ny, 0f, -0.05f, 0.055f, 0.075f));

                // Unnaturally wide screaming gaping maw
                float mouthDist = EllipseDist(nx, ny, 0f, -0.34f, 0.25f, 0.24f);
                float mouthCavity = 1f - SmoothStep(0.76f, 1.06f, mouthDist);
                float mouthRim = SmoothStep(0.78f, 0.96f, mouthDist) * (1f - SmoothStep(0.96f, 1.18f, mouthDist));

                // Jagged teeth along upper & lower jaw edges
                float teethWave = Mathf.Abs(Mathf.Sin(nx * 46f));
                float upperTooth = (ny > -0.17f - teethWave * 0.065f && ny < -0.10f && Mathf.Abs(nx) < 0.21f) ? 1f : 0f;
                float lowerTooth = (ny < -0.49f + teethWave * 0.055f && ny > -0.56f && Mathf.Abs(nx) < 0.19f) ? 1f : 0f;
                float teethMask = Mathf.Max(upperTooth, lowerTooth) * mouthCavity * (0.65f + 0.35f * teethWave);

                // Combine pale drowned-corpse tones with deep sockets & gaping dark mouth
                float baseVal = fleshShade * (1f - socketMask * 0.96f) * (1f - mouthCavity * 0.97f) * (1f - noseHole * 0.85f);
                baseVal += mouthRim * 0.16f * headMask;
                baseVal += teethMask * 0.72f;

                // Sickly cold dead-flesh tint + blood-crimson ring around eyes/mouth
                float r = baseVal * 0.92f + mouthRim * 0.18f + irisGlow * 1.15f;
                float g = baseVal * 0.96f + irisGlow * 0.32f;
                float b = baseVal * 1.04f + irisGlow * 0.28f;

                // Pure white-hot terrifying pinhole center in each eye
                r = Mathf.Lerp(r, 1.0f, pinhole * 0.92f);
                g = Mathf.Lerp(g, 0.92f, pinhole * 0.85f);
                b = Mathf.Lerp(b, 0.88f, pinhole * 0.82f);

                // Apply CRT scanlines, analog grain, and radial darkness vignette
                float radial = Mathf.Sqrt(nx * nx + ny * ny);
                float vignette = 1f - SmoothStep(0.42f, 1.25f, radial);
                float noiseTerm = grain * 0.07f;

                r = Mathf.Clamp01((r + noiseTerm) * scanline * (0.35f + 0.65f * vignette));
                g = Mathf.Clamp01((g + noiseTerm * 0.85f) * scanline * (0.32f + 0.68f * vignette));
                b = Mathf.Clamp01((b + noiseTerm * 0.95f) * scanline * (0.36f + 0.64f * vignette));

                float alpha = Mathf.Clamp01(headMask * 0.96f + irisGlow + (1f - vignette) * 0.75f);

                pixels[y * size + x] = new Color32(
                    (byte)(r * 255f),
                    (byte)(g * 255f),
                    (byte)(b * 255f),
                    (byte)(alpha * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        proceduralTexture = tex;
        return proceduralTexture;
    }

    /// <summary>
    /// Synthesizes a loud, punchy 0.65s horror jumpscare stinger:
    /// sub-bass slam + dissonant metallic shriek + distorted static burst.
    /// </summary>
    private AudioClip GetOrCreateProceduralStinger()
    {
        if (proceduralStinger != null) return proceduralStinger;

        const int sampleRate = 22050;
        const float duration = 0.65f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        // Deterministic PRNG so the stinger sounds consistently terrifying
        uint rng = 0x5EED1337u;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float attack = Mathf.Clamp01(t / 0.008f);
            float decay = Mathf.Exp(-t * 3.8f);
            float env = attack * decay;

            // 1. Heavy sub-bass chest impact dropping from 115Hz to 34Hz
            float subFreq = 34f + 81f * Mathf.Exp(-t * 14f);
            float sub = Mathf.Sin(2f * Mathf.PI * subFreq * t) * 0.95f;

            // 2. Piercing dissonant tritone / minor-2nd horror brass-shriek cluster
            float tremolo = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 36f * t);
            float shriek = (
                Mathf.Sin(2f * Mathf.PI * 587f * t) * 0.36f +
                Mathf.Sin(2f * Mathf.PI * 622f * t) * 0.36f +
                Mathf.Sin(2f * Mathf.PI * 831f * t) * 0.28f +
                Mathf.Sin(2f * Mathf.PI * 1245f * t) * 0.22f
            ) * tremolo;

            // 3. Harsh static burst crackle
            rng = rng * 1664525u + 1013904223u;
            float white = ((rng >> 9) / 4194303.5f) - 1f;
            float noiseBurst = white * 0.42f * Mathf.Exp(-t * 6.2f);

            // Soft-clip saturation (tanh) for loud, punchy horror presence without wrap artifacts
            float mixed = (sub + shriek + noiseBurst) * env * 1.65f;
            samples[i] = (float)System.Math.Tanh(mixed);
        }

        proceduralStinger = AudioClip.Create("Day2OnScreenJumpscareStinger", sampleCount, 1, sampleRate, false);
        proceduralStinger.SetData(samples, 0);
        return proceduralStinger;
    }

    private static float EllipseDist(float x, float y, float cx, float cy, float rx, float ry)
    {
        float dx = (x - cx) / rx;
        float dy = (y - cy) / ry;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
