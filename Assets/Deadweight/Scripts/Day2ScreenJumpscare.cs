using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sudden, ultra-fast, terrifying full-screen horror jumpscare using the actual 3D ORIG CHAR
/// enemy faces (Shadow, Boss, Robber) rendered with dramatic horror lighting, layered with
/// RGB ghost-echo jitter, harsh white/crimson strobe bursts, intense camera shake, and a
/// visceral sub-bass + shriek audio stinger.
/// </summary>
[DefaultExecutionOrder(300)]
public class Day2ScreenJumpscare : MonoBehaviour
{
    public enum JumpscareFace
    {
        RandomEnemy = 0,
        Shadow = 1,
        Boss = 2,
        Robber = 3
    }

    public static Day2ScreenJumpscare Instance { get; private set; }
    public static bool IsPlaying => Instance != null && Instance.isPlaying;

    [Header("Optional Custom Overrides")]
    public Sprite customJumpscareSprite;
    public AudioClip customStingerClip;

    [Header("Timing & Ultra-Fast Pop-In")]
    [Range(0.32f, 0.85f)]
    public float defaultDuration = 0.52f;
    public float startScale = 0.58f;
    public float punchScale = 1.72f;
    public float endScale = 1.96f;
    public float shakePositionAmplitude = 0.22f;
    public float shakeRotationDegrees = 6.5f;
    [Range(0.2f, 1.0f)]
    public float stingerVolume = 1.0f;

    private Canvas overlayCanvas;
    private CanvasGroup overlayGroup;
    private GameObject overlayRoot;
    private Image backdropImage;
    private Image strobeImage;
    private RawImage primaryFaceImage;
    private RawImage ghostEchoRedImage;
    private RawImage ghostEchoCyanImage;
    private Image customFaceImage;
    private RectTransform faceRect;
    private RectTransform echoRedRect;
    private RectTransform echoCyanRect;
    private AudioSource audioSource;

    private Texture2D shadowFaceTex;
    private Texture2D bossFaceTex;
    private Texture2D robberFaceTex;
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
        "Something flashed inches from your face—then vanished into the black mist.",
        "Hollow black eyes screamed right in front of you... and then nothing was there.",
        "A drowned face lunged straight out of the dark—no wound, only freezing terror."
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

    public static void Trigger(float duration = 0.52f, string customWhisper = null, float intensity = 1.08f)
    {
        TriggerFace(JumpscareFace.RandomEnemy, duration, customWhisper, intensity, showWhisperNotification: true);
    }

    public static void TriggerFace(
        JumpscareFace face,
        float duration = 0.48f,
        string customWhisper = null,
        float intensity = 1.15f,
        bool showWhisperNotification = false)
    {
        Day2ScreenJumpscare controller = GetOrCreate();
        if (controller == null) return;
        controller.PlayFace(face, duration, customWhisper, intensity, showWhisperNotification);
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadEnemyFaceTextures();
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
            Mathf.Sin(t * 118f) * 0.65f + (Random.value * 2f - 1f) * 0.35f,
            Mathf.Cos(t * 137f) * 0.65f + (Random.value * 2f - 1f) * 0.35f,
            0f) * (shakePosAmp * decay);

        Vector3 worldOffset = cam.transform.TransformDirection(localJolt);
        Quaternion rotOffset = Quaternion.Euler(
            (Random.value * 2f - 1f) * shakeRotAmp * decay,
            (Random.value * 2f - 1f) * shakeRotAmp * decay,
            Mathf.Sin(t * 107f) * (shakeRotAmp * 1.45f) * decay);

        cam.transform.position += worldOffset;
        cam.transform.rotation *= rotOffset;

        shakenCamera = cam;
        appliedPosOffset = worldOffset;
        appliedRotOffset = rotOffset;
        hasAppliedShake = true;
    }

    public void Play(float duration = -1f, string customWhisper = null, float intensity = 1.08f)
    {
        PlayFace(JumpscareFace.RandomEnemy, duration, customWhisper, intensity, showWhisperNotification: true);
    }

    public void PlayFace(
        JumpscareFace face,
        float duration = -1f,
        string customWhisper = null,
        float intensity = 1.15f,
        bool showWhisperNotification = false)
    {
        LoadEnemyFaceTextures();
        if (overlayRoot == null) BuildOverlayUI();
        EnsureAudioSource();

        float clampedDuration = Mathf.Clamp(duration > 0f ? duration : defaultDuration, 0.32f, 0.85f);
        float clampedIntensity = Mathf.Clamp(intensity, 0.6f, 1.5f);

        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            ClearOverlayImmediately();
        }

        activeRoutine = StartCoroutine(JumpscareRoutine(face, clampedDuration, customWhisper, clampedIntensity, showWhisperNotification));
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

    private void LoadEnemyFaceTextures()
    {
        if (shadowFaceTex == null) shadowFaceTex = Resources.Load<Texture2D>("Deadweight/Jumpscares/Jumpscare_ShadowFace");
        if (bossFaceTex == null) bossFaceTex = Resources.Load<Texture2D>("Deadweight/Jumpscares/Jumpscare_BossFace");
        if (robberFaceTex == null) robberFaceTex = Resources.Load<Texture2D>("Deadweight/Jumpscares/Jumpscare_RobberFace");
    }

    private Texture2D ResolveFaceTexture(JumpscareFace face)
    {
        switch (face)
        {
            case JumpscareFace.Boss:
                return bossFaceTex ?? shadowFaceTex ?? GetOrCreateProceduralHorrorTexture();
            case JumpscareFace.Robber:
                return robberFaceTex ?? shadowFaceTex ?? GetOrCreateProceduralHorrorTexture();
            case JumpscareFace.Shadow:
                return shadowFaceTex ?? bossFaceTex ?? GetOrCreateProceduralHorrorTexture();
            default:
                float roll = Random.value;
                if (roll < 0.45f && shadowFaceTex != null) return shadowFaceTex;
                if (roll < 0.80f && bossFaceTex != null) return bossFaceTex;
                if (robberFaceTex != null) return robberFaceTex;
                return shadowFaceTex ?? bossFaceTex ?? GetOrCreateProceduralHorrorTexture();
        }
    }

    private IEnumerator JumpscareRoutine(
        JumpscareFace face,
        float duration,
        string customWhisper,
        float intensity,
        bool showWhisperNotification)
    {
        isPlaying = true;

        bool useCustom = customJumpscareSprite != null && customFaceImage != null;
        Texture2D chosenTex = ResolveFaceTexture(face);

        if (customFaceImage != null)
        {
            customFaceImage.sprite = customJumpscareSprite;
            customFaceImage.gameObject.SetActive(useCustom);
        }
        if (primaryFaceImage != null)
        {
            primaryFaceImage.texture = chosenTex;
            primaryFaceImage.gameObject.SetActive(!useCustom);
        }
        if (ghostEchoRedImage != null)
        {
            ghostEchoRedImage.texture = chosenTex;
            ghostEchoRedImage.gameObject.SetActive(!useCustom);
        }
        if (ghostEchoCyanImage != null)
        {
            ghostEchoCyanImage.texture = chosenTex;
            ghostEchoCyanImage.gameObject.SetActive(!useCustom);
        }

        // Play deafening shriek + sub-impact immediately on frame 0
        PlayStinger(intensity);

        // Kick off intense camera shake
        shakeTotalDuration = duration + 0.12f;
        shakeRemaining = shakeTotalDuration;
        shakePosAmp = shakePositionAmplitude * intensity;
        shakeRotAmp = shakeRotationDegrees * intensity;

        DeadweightHUD.Instance?.TriggerJumpscareFlash(0.95f);

        overlayRoot.SetActive(true);
        overlayGroup.alpha = 1f;

        // Ultra-fast 45ms explosive slam into the screen!
        float elapsed = 0f;
        float punchEnd = Mathf.Min(0.055f, duration * 0.12f);
        float cutOutStart = duration - 0.045f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(elapsed / duration);

            float scale;
            if (elapsed <= punchEnd)
            {
                float p = Mathf.Clamp01(elapsed / Mathf.Max(0.008f, punchEnd));
                // Snap quartic slam right into the camera!
                float ease = 1f - Mathf.Pow(1f - p, 4f);
                scale = Mathf.Lerp(startScale, punchScale, ease);
            }
            else
            {
                float holdU = Mathf.Clamp01((elapsed - punchEnd) / Mathf.Max(0.01f, duration - punchEnd));
                scale = Mathf.Lerp(punchScale, endScale, holdU) + Mathf.Sin(elapsed * 110f) * 0.075f;
            }

            if (faceRect != null)
            {
                faceRect.localScale = new Vector3(scale, scale, 1f);

                float jitterAmp = Mathf.Lerp(54f, 24f, u) * intensity;
                faceRect.anchoredPosition = new Vector2(
                    (Random.value * 2f - 1f) * jitterAmp,
                    (Random.value * 2f - 1f) * jitterAmp * 0.85f);

                float tiltDeg = (Random.value * 2f - 1f) * 9.5f * intensity;
                faceRect.localRotation = Quaternion.Euler(0f, 0f, tiltDeg);
            }

            // Violent RGB ghost-echo split for terrifying analog horror distortion
            if (echoRedRect != null && ghostEchoRedImage != null)
            {
                float split = Mathf.Lerp(34f, 14f, u) * intensity;
                echoRedRect.anchoredPosition = new Vector2(
                    Mathf.Sin(elapsed * 145f) * split,
                    Mathf.Cos(elapsed * 120f) * split * 0.5f);
                echoRedRect.localScale = Vector3.one * (1.05f + Mathf.Abs(Mathf.Sin(elapsed * 90f)) * 0.08f);
                ghostEchoRedImage.color = new Color(1.0f, 0.08f, 0.06f, 0.55f);
            }
            if (echoCyanRect != null && ghostEchoCyanImage != null)
            {
                float split = Mathf.Lerp(28f, 10f, u) * intensity;
                echoCyanRect.anchoredPosition = new Vector2(
                    -Mathf.Sin(elapsed * 132f) * split,
                    -Mathf.Cos(elapsed * 115f) * split * 0.5f);
                echoCyanRect.localScale = Vector3.one * (1.03f + Mathf.Abs(Mathf.Cos(elapsed * 85f)) * 0.06f);
                ghostEchoCyanImage.color = new Color(0.62f, 0.90f, 1.0f, 0.36f);
            }

            // Blinding initial flash + rapid crimson/negative strobe bursts
            if (strobeImage != null)
            {
                bool initialShockFlash = elapsed < 0.042f;
                bool crimsonStrobe = (elapsed > 0.095f && elapsed < 0.135f)
                                  || (elapsed > 0.21f && elapsed < 0.245f)
                                  || (elapsed > 0.33f && elapsed < 0.36f);
                bool blackBlink = (elapsed > 0.165f && elapsed < 0.185f);
                if (initialShockFlash)
                {
                    strobeImage.color = new Color(1.0f, 0.96f, 0.94f, 0.52f);
                }
                else if (crimsonStrobe)
                {
                    strobeImage.color = new Color(0.68f, 0.02f, 0.03f, 0.44f);
                }
                else if (blackBlink)
                {
                    strobeImage.color = new Color(0f, 0f, 0f, 0.65f);
                }
                else
                {
                    strobeImage.color = Color.clear;
                }
            }

            if (primaryFaceImage != null)
            {
                // Occasional stark high-contrast brightness surge for horror punch
                bool flashFace = (elapsed < 0.05f) || (elapsed > 0.19f && elapsed < 0.23f);
                primaryFaceImage.color = flashFace
                    ? new Color(1.0f, 0.86f, 0.84f, 1f)
                    : Color.white;
            }

            if (backdropImage != null)
            {
                backdropImage.color = new Color(0.01f, 0.005f, 0.012f, Mathf.Lerp(0.96f, 0.84f, u));
            }

            if (elapsed >= cutOutStart)
            {
                float fadeOut = 1f - Mathf.Clamp01((elapsed - cutOutStart) / Mathf.Max(0.008f, duration - cutOutStart));
                overlayGroup.alpha = fadeOut;
            }
            else
            {
                overlayGroup.alpha = 1f;
            }

            yield return null;
        }

        ClearOverlayImmediately();
        activeRoutine = null;

        if (showWhisperNotification)
        {
            string whisper = !string.IsNullOrEmpty(customWhisper)
                ? customWhisper
                : Day2Whispers[Random.Range(0, Day2Whispers.Length)];
            DeadweightHUD.Instance?.ShowNotification(whisper, 2.8f);
        }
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
        audioSource.spatialBlend = 0f;
        audioSource.ignoreListenerPause = true;
    }

    private void PlayStinger(float intensity)
    {
        // Terrifying layered jumpscare: studio horror scream + bowed-metal/sub-bass horror slam on SFX bus!
        if (customStingerClip == null && DeadweightAudioManager.Instance != null)
        {
            float vol = Mathf.Clamp01(stingerVolume * intensity);
            DeadweightAudioManager.Instance.PlaySfx2D(
                DeadweightAudioManager.SfxId.JumpscareScream,
                Mathf.Clamp01(vol * 1.15f), 0.05f, 0.03f);
            DeadweightAudioManager.Instance.PlaySfx2D(
                DeadweightAudioManager.SfxId.ShadowSpawnHorrorSting,
                Mathf.Clamp01(vol * 0.92f), 0.04f, 0.04f);
            return;
        }
        EnsureAudioSource();
        AudioClip clip = customStingerClip != null ? customStingerClip : GetOrCreateProceduralStinger();
        if (clip == null || audioSource == null) return;

        float sfxBus = DeadweightAudioManager.Instance != null ? DeadweightAudioManager.Instance.EffectiveSfxBus : 1f;
        audioSource.pitch = Random.Range(0.93f, 1.08f);
        audioSource.PlayOneShot(clip, Mathf.Clamp01(stingerVolume * intensity) * sfxBus);
    }

    private void BuildOverlayUI()
    {
        if (overlayRoot != null) return;

        GameObject canvasObj = new GameObject("Day2JumpscareCanvas");
        canvasObj.transform.SetParent(transform, false);

        overlayCanvas = canvasObj.AddComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 980;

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

        // 1. Pitch-black full-screen abyss backdrop
        GameObject bgObj = new GameObject("Backdrop");
        bgObj.transform.SetParent(overlayRoot.transform, false);
        backdropImage = bgObj.AddComponent<Image>();
        backdropImage.color = new Color(0.01f, 0.005f, 0.012f, 0.95f);
        backdropImage.raycastTarget = false;
        StretchFull(bgObj.GetComponent<RectTransform>());

        // 2. Centered horror face container (fills the screen dramatically!)
        GameObject faceHolder = new GameObject("HorrorFaceHolder");
        faceHolder.transform.SetParent(overlayRoot.transform, false);
        faceRect = faceHolder.AddComponent<RectTransform>();
        faceRect.anchorMin = new Vector2(0.5f, 0.5f);
        faceRect.anchorMax = new Vector2(0.5f, 0.5f);
        faceRect.pivot = new Vector2(0.5f, 0.5f);
        faceRect.sizeDelta = new Vector2(1240f, 1240f);
        faceRect.anchoredPosition = Vector2.zero;

        // Chromatic ghost echo layers behind the real enemy face
        GameObject echoRedObj = new GameObject("GhostEchoRed");
        echoRedObj.transform.SetParent(faceHolder.transform, false);
        ghostEchoRedImage = echoRedObj.AddComponent<RawImage>();
        ghostEchoRedImage.color = new Color(1.0f, 0.08f, 0.06f, 0.52f);
        ghostEchoRedImage.raycastTarget = false;
        echoRedRect = echoRedObj.GetComponent<RectTransform>();
        StretchFull(echoRedRect);

        GameObject echoCyanObj = new GameObject("GhostEchoCyan");
        echoCyanObj.transform.SetParent(faceHolder.transform, false);
        ghostEchoCyanImage = echoCyanObj.AddComponent<RawImage>();
        ghostEchoCyanImage.color = new Color(0.62f, 0.90f, 1.0f, 0.34f);
        ghostEchoCyanImage.raycastTarget = false;
        echoCyanRect = echoCyanObj.GetComponent<RectTransform>();
        StretchFull(echoCyanRect);

        // Primary 3D enemy face portrait
        GameObject mainFaceObj = new GameObject("PrimaryEnemyFace");
        mainFaceObj.transform.SetParent(faceHolder.transform, false);
        primaryFaceImage = mainFaceObj.AddComponent<RawImage>();
        primaryFaceImage.texture = ResolveFaceTexture(JumpscareFace.Shadow);
        primaryFaceImage.color = Color.white;
        primaryFaceImage.raycastTarget = false;
        StretchFull(mainFaceObj.GetComponent<RectTransform>());

        // Optional Inspector sprite override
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

    private Texture2D GetOrCreateProceduralHorrorTexture()
    {
        if (proceduralTexture != null) return proceduralTexture;

        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = (y / (float)(size - 1)) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x / (float)(size - 1)) * 2f - 1f;
                float headDist = Mathf.Sqrt((nx / 0.48f) * (nx / 0.48f) + (ny / 0.72f) * (ny / 0.72f));
                float headMask = 1f - SmoothStep(0.75f, 1.05f, headDist);
                float leftEye = 1f - SmoothStep(0.65f, 1.05f, EllipseDist(nx, ny, -0.21f, 0.16f, 0.13f, 0.11f));
                float rightEye = 1f - SmoothStep(0.65f, 1.05f, EllipseDist(nx, ny, 0.21f, 0.16f, 0.13f, 0.11f));
                float mouth = 1f - SmoothStep(0.72f, 1.04f, EllipseDist(nx, ny, 0f, -0.34f, 0.24f, 0.24f));
                float val = headMask * 0.72f * (1f - Mathf.Max(leftEye, rightEye) * 0.98f) * (1f - mouth * 0.98f);
                pixels[y * size + x] = new Color32((byte)(val * 245), (byte)(val * 235), (byte)(val * 238), (byte)(headMask * 255));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        proceduralTexture = tex;
        return proceduralTexture;
    }

    /// <summary>
    /// Synthesizes a visceral, loud 0.72s jumpscare stinger: chest-rattling sub-bass slam +
    /// metallic screeching tritone shriek + screaming harmonic sweep + distorted static tear.
    /// </summary>
    private AudioClip GetOrCreateProceduralStinger()
    {
        if (proceduralStinger != null) return proceduralStinger;

        const int sampleRate = 22050;
        const float duration = 0.72f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        uint rng = 0x5EED1337u;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float attack = Mathf.Clamp01(t / 0.004f); // Instantaneous shock attack!
            float decay = Mathf.Exp(-t * 3.1f);
            float env = attack * decay;

            // 1. Massive sub-bass impact dropping from 140Hz to 30Hz
            float subFreq = 30f + 110f * Mathf.Exp(-t * 16f);
            float sub = Mathf.Sin(2f * Mathf.PI * subFreq * t) * 1.15f;

            // 2. Piercing horror screech cluster with upward terror bend
            float bend = 1f + 0.18f * Mathf.Exp(-t * 9f);
            float tremolo = 0.70f + 0.30f * Mathf.Sin(2f * Mathf.PI * 44f * t);
            float shriek = (
                Mathf.Sin(2f * Mathf.PI * 622f * bend * t) * 0.42f +
                Mathf.Sin(2f * Mathf.PI * 660f * bend * t) * 0.42f +
                Mathf.Sin(2f * Mathf.PI * 932f * bend * t) * 0.34f +
                Mathf.Sin(2f * Mathf.PI * 1480f * bend * t) * 0.26f +
                Mathf.Sin(2f * Mathf.PI * 2110f * t) * 0.16f
            ) * tremolo;

            // 3. Harsh analog static rip
            rng = rng * 1664525u + 1013904223u;
            float white = ((rng >> 9) / 4194303.5f) - 1f;
            float noiseBurst = white * 0.52f * Mathf.Exp(-t * 5.2f);

            float mixed = (sub + shriek + noiseBurst) * env * 2.15f;
            samples[i] = (float)System.Math.Tanh(mixed);
        }

        proceduralStinger = AudioClip.Create("EnemyFaceJumpscareStinger", sampleCount, 1, sampleRate, false);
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
