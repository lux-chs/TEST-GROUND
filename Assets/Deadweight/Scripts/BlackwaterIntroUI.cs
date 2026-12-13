using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full 3D cinematic opening sequence for Blackwater Harbor (Day 1):
/// Sweeps Camera.main across five live establishing shots (Blackwater Sea & Title Card,
/// Cabin House & Locked Basement, Harbor Pier & Foreman Vance, Town & Lighthouse Beam,
/// and a final push-in to the Fisherman) with animated 2.39:1 letterbox bars, cross-fades,
/// atmospheric audio drone, subtitles, and [Space/Click] Next + Hold [E] Skip controls.
/// </summary>
public class BlackwaterIntroUI : MonoBehaviour
{
    public static BlackwaterIntroUI Instance { get; private set; }

    public GameObject introRoot;
    public TextMeshProUGUI introText;
    public CanvasGroup textCanvasGroup;

    private struct IntroShot
    {
        public string chapterTag;
        public string titleBig;
        public string subtitle;
        public Vector3 startPos;
        public Vector3 endPos;
        public Vector3 lookStart;
        public Vector3 lookEnd;
        public float startFov;
        public float endFov;
        public float duration;
    }

    private bool isPlaying;
    public bool IsPlaying => isPlaying;
    private bool skipRequested;
    private const string IntroCutsceneId = "Intro";

    // Cinematic UI chrome (built dynamically inside introRoot so no scene prefab changes are required)
    private bool chromeBuilt;
    private RectTransform topBarRt;
    private RectTransform bottomBarRt;
    private Image fadeCurtain;
    private CanvasGroup titleCardGroup;
    private TextMeshProUGUI titleMainText;
    private TextMeshProUGUI titleSubText;
    private TextMeshProUGUI chapterLabel;
    private CutsceneSkipWidget skipWidget;

    // Camera & audio restoration state
    private Camera mainCam;
    private ThirdPersonOrbitCamBasic orbitCam;
    private bool savedOrbitEnabled;
    private Vector3 savedCamPos;
    private Quaternion savedCamRot;
    private float savedCamFov = 60f;
    private AudioSource ambientSource;
    private static AudioClip cachedIntroAmbientClip;

    void Awake()
    {
        if (Instance != null && Instance != this && !Instance.gameObject.name.EndsWith("_PendingDestroy"))
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        RestoreGameplayStateImmediate();
    }

    public void ForceStopForDevPreview()
    {
        StopAllCoroutines();
        isPlaying = false;
        skipRequested = true;
        skipWidget?.HideAndReset();
        RestoreGameplayStateImmediate();
        if (introRoot != null) introRoot.SetActive(false);
        Time.timeScale = 1f;
    }

    public void PlayIntroSequence(System.Action onComplete = null)
    {
        if (isPlaying || introRoot == null || introText == null)
        {
            onComplete?.Invoke();
            return;
        }
        StartCoroutine(IntroCinematicRoutine(onComplete));
    }

    private IEnumerator IntroCinematicRoutine(System.Action onComplete)
    {
        isPlaying = true;
        skipRequested = false;

        EnsureCinematicChrome();
        skipWidget?.BeginCutscene(IntroCutsceneId);

        // Keep Time.timeScale = 1 so ocean waves, lighthouse beam, and NPC idle animations stay alive
        Time.timeScale = 1f;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        SetPlayerMovementFrozen(true);

        CaptureAndTakeOverCamera();
        StartIntroAmbientAudio();

        introRoot.SetActive(true);
        introRoot.transform.SetAsLastSibling();

        if (fadeCurtain != null) SetAlpha(fadeCurtain, 1f);
        if (textCanvasGroup != null) textCanvasGroup.alpha = 0f;
        if (titleCardGroup != null) titleCardGroup.alpha = 0f;
        SetLetterboxProgress(0f);

        IntroShot[] shots = BuildDynamicWorldShots();

        // Slide letterbox bars in while lifting the opening curtain
        StartCoroutine(AnimateLetterbox(0f, 1f, 0.75f));

        for (int i = 0; i < shots.Length; i++)
        {
            if (skipRequested) break;
            yield return RunShot(shots[i], isFirstShot: i == 0, isLastShot: i == shots.Length - 1);
        }

        // Mark intro seen once completed so repeat playthroughs unlock Hold [E] Skip
        skipWidget?.MarkCompleted();
        skipWidget?.HideAndReset();

        // Smooth fade to black, restore camera & hide letterbox, then fade back into live gameplay
        if (fadeCurtain != null) yield return FadeImageAlpha(fadeCurtain, fadeCurtain.color.a, 1f, 0.45f, allowSkip: false);

        StopIntroAmbientAudio();
        RestoreGameplayStateImmediate();

        if (textCanvasGroup != null) textCanvasGroup.alpha = 0f;
        if (titleCardGroup != null) titleCardGroup.alpha = 0f;
        SetLetterboxProgress(0f);

        if (fadeCurtain != null) yield return FadeImageAlpha(fadeCurtain, 1f, 0f, 0.45f, allowSkip: false);

        introRoot.SetActive(false);
        isPlaying = false;
        onComplete?.Invoke();
    }

    private IEnumerator RunShot(IntroShot shot, bool isFirstShot, bool isLastShot)
    {
        if (chapterLabel != null) chapterLabel.text = shot.chapterTag ?? "";
        if (introText != null) introText.text = shot.subtitle ?? "";

        bool showTitle = !string.IsNullOrEmpty(shot.titleBig);
        if (showTitle && titleMainText != null)
        {
            titleMainText.text = shot.titleBig;
            if (titleSubText != null) titleSubText.text = "BLACKWATER HARBOR  —  DAY 1";
        }
        if (titleCardGroup != null) titleCardGroup.alpha = 0f;
        if (textCanvasGroup != null) textCanvasGroup.alpha = 0f;

        // Place camera at shot start immediately while curtain is dark
        ApplyShotPose(shot, 0f);

        float elapsed = 0f;
        float dur = Mathf.Max(2.5f, shot.duration);
        float fadeInDur = isFirstShot ? 0.95f : 0.55f;
        float fadeOutDur = isLastShot ? 0.65f : 0.45f;

        while (elapsed < dur)
        {
            UpdateSkipInput();
            if (skipRequested) yield break;

            elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(elapsed / dur);
            float smoothU = Mathf.SmoothStep(0f, 1f, u);
            ApplyShotPose(shot, smoothU);

            // Curtain cross-fade at start and end of each shot
            if (fadeCurtain != null)
            {
                float alpha = 0f;
                if (elapsed < fadeInDur)
                {
                    alpha = 1f - Mathf.Clamp01(elapsed / fadeInDur);
                }
                else if (elapsed > dur - fadeOutDur)
                {
                    alpha = Mathf.Clamp01((elapsed - (dur - fadeOutDur)) / fadeOutDur);
                }
                SetAlpha(fadeCurtain, alpha);
            }

            // Subtitle & Title Card alpha envelope
            float textIn = Mathf.Clamp01((elapsed - 0.35f) / 0.55f);
            float textOut = Mathf.Clamp01((dur - elapsed - 0.25f) / 0.45f);
            float envelope = Mathf.Min(textIn, textOut);

            if (textCanvasGroup != null) textCanvasGroup.alpha = envelope;
            if (showTitle && titleCardGroup != null)
            {
                float titleIn = Mathf.Clamp01((elapsed - 0.50f) / 0.80f);
                float titleOut = Mathf.Clamp01((dur - elapsed - 0.40f) / 0.65f);
                titleCardGroup.alpha = Mathf.Min(titleIn, titleOut);
            }

            yield return null;
        }
    }

    private void ApplyShotPose(IntroShot shot, float t)
    {
        if (mainCam == null) return;
        Vector3 pos = Vector3.Lerp(shot.startPos, shot.endPos, t);
        Vector3 look = Vector3.Lerp(shot.lookStart, shot.lookEnd, t);
        Vector3 dir = look - pos;
        if (dir.sqrMagnitude > 0.0001f)
        {
            mainCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized, Vector3.up));
        }
        mainCam.fieldOfView = Mathf.Lerp(shot.startFov, shot.endFov, t);
    }

    private IntroShot[] BuildDynamicWorldShots()
    {
        // Dynamically resolve live scene landmarks so every shot frames the actual world
        GameObject cabinObj = GameObject.Find("Cabin_House");
        Vector3 cabinCenter = cabinObj != null ? cabinObj.transform.position : new Vector3(-14f, 0f, -18f);

        GameObject dockObj = GameObject.Find("Dock_FishingZone_Placeholder");
        Vector3 dockCenter = dockObj != null ? dockObj.transform.position : new Vector3(0f, 0.4f, 9f);
        float dockTopY = dockCenter.y + 0.5f;
        if (dockObj != null)
        {
            Collider dockCol = dockObj.GetComponentInChildren<Collider>();
            if (dockCol != null) dockTopY = Mathf.Max(dockTopY, dockCol.bounds.max.y);
            Renderer dockRend = dockObj.GetComponentInChildren<Renderer>();
            if (dockRend != null) dockTopY = Mathf.Max(dockTopY, dockRend.bounds.max.y);
        }

        Vector3 vancePos = HarborPathwayBuilder.ForemanVancePos;
        foreach (HarborNPC npc in FindObjectsByType<HarborNPC>(FindObjectsInactive.Include))
        {
            if (npc != null && npc.role == HarborNPC.NPCRole.ForemanVance_QuestGiver)
            {
                vancePos = npc.transform.position;
                break;
            }
        }

        GameObject lighthouseObj = GameObject.Find("Landmark_LighthouseIsland");
        Vector3 lighthousePos = lighthouseObj != null ? lighthouseObj.transform.position + Vector3.up * 6.5f : new Vector3(-42f, 8f, 65f);

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        Vector3 playerPos = player != null ? player.transform.position : new Vector3(0f, 0.5f, 7.5f);
        Vector3 playerFwd = player != null ? player.transform.forward : Vector3.forward;
        playerFwd.y = 0f;
        if (playerFwd.sqrMagnitude < 0.01f) playerFwd = Vector3.forward;
        playerFwd.Normalize();
        Vector3 playerRight = Vector3.Cross(Vector3.up, playerFwd).normalized;

        return new IntroShot[]
        {
            // Shot 1: Sweeping crane over the misty Blackwater Ocean toward the harbor
            new IntroShot
            {
                chapterTag = "PROLOGUE",
                titleBig = "DEADWEIGHT",
                subtitle = "Blackwater sleeps beneath a heavy fog—and the water never forgets what it takes.",
                startPos = new Vector3(-18f, 11.5f, 36f),
                endPos = new Vector3(12f, 7.2f, 22f),
                lookStart = new Vector3(0f, 2.2f, 4f),
                lookEnd = new Vector3(-4f, 2.4f, -6f),
                startFov = 54f,
                endFov = 48f,
                duration = 5.6f
            },
            // Shot 2: Slow tracking dolly across the lonely Cabin House & locked basement shed
            new IntroShot
            {
                chapterTag = "THE CABIN ON THE SHORE",
                titleBig = null,
                subtitle = "People come to Blackwater to disappear, or to outrun memories they can't bear to face.\nYou stay by the water because the quiet is the only thing that drowns out the silence back home.",
                startPos = cabinCenter + new Vector3(-12f, 3.6f, 14f),
                endPos = cabinCenter + new Vector3(9f, 2.9f, 12f),
                lookStart = cabinCenter + new Vector3(0f, 2.2f, 0f),
                lookEnd = cabinCenter + new Vector3(1.5f, 2.0f, -1f),
                startFov = 48f,
                endFov = 44f,
                duration = 6.4f
            },
            // Shot 3: Elevated harbor glide cleanly above the pier, boat, Fish Cooler, and Foreman Vance (zero deck clipping)
            new IntroShot
            {
                chapterTag = "BLACKWATER PIER",
                titleBig = null,
                subtitle = "The rules of the harbor are simple: walk the dock in the morning, speak to Foreman Vance to set sail at sunset, and bring back your daily quota before dark.",
                startPos = new Vector3(vancePos.x - 5.2f, Mathf.Max(vancePos.y + 3.2f, dockTopY + 3.4f), vancePos.z - 4.8f),
                endPos = new Vector3(dockCenter.x + 6.4f, Mathf.Max(dockTopY + 3.4f, 3.8f), dockCenter.z + 5.2f),
                lookStart = new Vector3(vancePos.x, Mathf.Max(vancePos.y + 1.25f, dockTopY + 0.6f), vancePos.z),
                lookEnd = new Vector3(dockCenter.x, dockTopY + 0.45f, dockCenter.z + 1.0f),
                startFov = 46f,
                endFov = 48f,
                duration = 6.2f
            },
            // Shot 4: Wide sweep across Blackwater Town looking out to Sister Mara's Lighthouse
            new IntroShot
            {
                chapterTag = "THE DEEP WATER",
                titleBig = null,
                subtitle = "The locals say the deep water plays tricks on a guilty mind—that if you stare into the black too long, the things you buried start floating back to the surface.",
                startPos = new Vector3(16f, 6.8f, 6f),
                endPos = new Vector3(-12f, 8.2f, 18f),
                lookStart = new Vector3(-8f, 3.5f, 20f),
                lookEnd = lighthousePos,
                startFov = 52f,
                endFov = 45f,
                duration = 6.4f
            },
            // Shot 5: Intimate push-in landing behind the Fisherman ready for Day 1
            new IntroShot
            {
                chapterTag = "DAY 1 — MORNING",
                titleBig = null,
                subtitle = "Keep your eyes on your bobber. Keep your nerve steady. And whatever you pull up from the bottom...\ndon't let it break your mind before you make it back to shore.",
                startPos = playerPos + playerRight * 3.0f + playerFwd * 2.2f + Vector3.up * 1.95f,
                endPos = playerPos - playerFwd * 3.1f + playerRight * 0.45f + Vector3.up * 1.85f,
                lookStart = playerPos + Vector3.up * 1.45f,
                lookEnd = playerPos + Vector3.up * 1.48f + playerFwd * 1.5f,
                startFov = 44f,
                endFov = 56f,
                duration = 5.6f
            }
        };
    }

    private void CaptureAndTakeOverCamera()
    {
        mainCam = Camera.main;
        if (mainCam == null) return;

        savedCamPos = mainCam.transform.position;
        savedCamRot = mainCam.transform.rotation;
        savedCamFov = mainCam.fieldOfView;

        orbitCam = mainCam.GetComponent<ThirdPersonOrbitCamBasic>();
        if (orbitCam != null)
        {
            savedOrbitEnabled = orbitCam.enabled;
            orbitCam.enabled = false;
        }
    }

    private void RestoreGameplayStateImmediate()
    {
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        SetPlayerMovementFrozen(false);

        if (mainCam != null)
        {
            mainCam.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            mainCam.fieldOfView = savedCamFov;
        }
        if (orbitCam != null)
        {
            orbitCam.enabled = savedOrbitEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
        }
        StopIntroAmbientAudio();
    }

    private static void SetPlayerMovementFrozen(bool frozen)
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player == null) return;

        MoveBehaviour move = player.GetComponent<MoveBehaviour>();
        if (move != null) move.enabled = !frozen;
        AimBehaviourBasic aim = player.GetComponent<AimBehaviourBasic>();
        if (aim != null) aim.enabled = !frozen;

        if (frozen)
        {
            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
#else
                rb.velocity = Vector3.zero;
#endif
                rb.angularVelocity = Vector3.zero;
            }
        }
    }

    private void UpdateSkipInput()
    {
        if (skipWidget != null && skipWidget.UpdateSkip())
        {
            skipRequested = true;
        }
    }

    private void EnsureCinematicChrome()
    {
        if (chromeBuilt || introRoot == null) return;
        chromeBuilt = true;

        // Make introRoot transparent so the live 3D camera shots are fully visible!
        Image rootBg = introRoot.GetComponent<Image>();
        if (rootBg != null)
        {
            rootBg.color = new Color(0f, 0f, 0f, 0f);
            rootBg.raycastTarget = false;
        }

        // Full-screen black fade curtain for smooth film transitions
        GameObject curtainObj = new GameObject("FadeCurtain", typeof(RectTransform), typeof(Image));
        curtainObj.transform.SetParent(introRoot.transform, false);
        curtainObj.transform.SetAsFirstSibling();
        RectTransform cRt = curtainObj.GetComponent<RectTransform>();
        cRt.anchorMin = Vector2.zero;
        cRt.anchorMax = Vector2.one;
        cRt.offsetMin = Vector2.zero;
        cRt.offsetMax = Vector2.zero;
        fadeCurtain = curtainObj.GetComponent<Image>();
        fadeCurtain.color = new Color(0f, 0f, 0f, 1f);
        fadeCurtain.raycastTarget = false;

        // Top 2.39:1 Letterbox bar
        GameObject topBar = new GameObject("LetterboxTop", typeof(RectTransform), typeof(Image));
        topBar.transform.SetParent(introRoot.transform, false);
        topBarRt = topBar.GetComponent<RectTransform>();
        topBarRt.anchorMin = new Vector2(0f, 1f);
        topBarRt.anchorMax = new Vector2(1f, 1f);
        topBarRt.pivot = new Vector2(0.5f, 1f);
        topBarRt.sizeDelta = new Vector2(0f, 128f);
        topBarRt.anchoredPosition = new Vector2(0f, 128f);
        Image topImg = topBar.GetComponent<Image>();
        topImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        topImg.raycastTarget = false;

        // Bottom 2.39:1 Letterbox bar
        GameObject botBar = new GameObject("LetterboxBottom", typeof(RectTransform), typeof(Image));
        botBar.transform.SetParent(introRoot.transform, false);
        bottomBarRt = botBar.GetComponent<RectTransform>();
        bottomBarRt.anchorMin = new Vector2(0f, 0f);
        bottomBarRt.anchorMax = new Vector2(1f, 0f);
        bottomBarRt.pivot = new Vector2(0.5f, 0f);
        bottomBarRt.sizeDelta = new Vector2(0f, 152f);
        bottomBarRt.anchoredPosition = new Vector2(0f, -152f);
        Image botImg = botBar.GetComponent<Image>();
        botImg.color = new Color(0.01f, 0.01f, 0.02f, 0.98f);
        botImg.raycastTarget = false;

        // Chapter tag inside top bar
        chapterLabel = CreateCinemaText(topBar.transform, "ChapterTag", "PROLOGUE",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
            15f, FontStyles.Bold, new Color(0.76f, 0.80f, 0.84f, 0.85f), new Vector2(700f, 34f));
        chapterLabel.characterSpacing = 6f;

        // Centered Title Card for Shot 1 ("DEADWEIGHT")
        GameObject titleObj = new GameObject("IntroTitleCard", typeof(RectTransform), typeof(CanvasGroup));
        titleObj.transform.SetParent(introRoot.transform, false);
        RectTransform titleRt = titleObj.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 0.56f);
        titleRt.anchorMax = new Vector2(0.5f, 0.56f);
        titleRt.sizeDelta = new Vector2(960f, 160f);
        titleCardGroup = titleObj.GetComponent<CanvasGroup>();
        titleCardGroup.alpha = 0f;

        titleMainText = CreateCinemaText(titleObj.transform, "TitleMain", "DEADWEIGHT",
            new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), Vector2.zero,
            64f, FontStyles.Bold, new Color(0.94f, 0.91f, 0.84f, 0.96f), new Vector2(920f, 84f));
        titleMainText.characterSpacing = 14f;

        titleSubText = CreateCinemaText(titleObj.transform, "TitleSub", "BLACKWATER HARBOR  —  DAY 1",
            new Vector2(0.5f, 0.22f), new Vector2(0.5f, 0.22f), Vector2.zero,
            20f, FontStyles.Normal, new Color(0.78f, 0.82f, 0.86f, 0.88f), new Vector2(760f, 36f));
        titleSubText.characterSpacing = 6f;

        // Re-anchor existing introText neatly centered inside the bottom letterbox bar as a crisp movie subtitle
        if (introText != null)
        {
            introText.transform.SetParent(botBar.transform, false);
            RectTransform rt = introText.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.52f);
            rt.anchorMax = new Vector2(0.5f, 0.52f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1320f, 92f);
            introText.fontSize = 23f;
            introText.enableAutoSizing = true;
            introText.fontSizeMin = 17f;
            introText.fontSizeMax = 24f;
            introText.alignment = TextAlignmentOptions.Center;
            introText.color = new Color(0.95f, 0.93f, 0.88f, 0.98f);
            introText.textWrappingMode = TextWrappingModes.Normal;
        }

        // Bottom-right Hold [E] Skip widget with circular donut progress ring (hidden on first play; donut hidden until holding E)
        skipWidget = CutsceneSkipWidget.Create(botBar.transform, new Vector2(-34f, 0f));
    }

    private static TextMeshProUGUI CreateCinemaText(
        Transform parent, string name, string text,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pos,
        float fontSize, FontStyles style, Color color, Vector2 size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private IEnumerator AnimateLetterbox(float from, float to, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(from, to, Mathf.Clamp01(t / Mathf.Max(0.01f, duration)));
            SetLetterboxProgress(s);
            yield return null;
        }
        SetLetterboxProgress(to);
    }

    private void SetLetterboxProgress(float p)
    {
        p = Mathf.Clamp01(p);
        if (topBarRt != null) topBarRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(128f, 0f, p));
        if (bottomBarRt != null) bottomBarRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-152f, 0f, p));
    }

    private IEnumerator FadeImageAlpha(Image img, float from, float to, float duration, bool allowSkip)
    {
        if (img == null) yield break;
        float t = 0f;
        while (t < duration)
        {
            if (allowSkip)
            {
                UpdateSkipInput();
                if (skipRequested) yield break;
            }
            t += Time.unscaledDeltaTime;
            SetAlpha(img, Mathf.Lerp(from, to, Mathf.Clamp01(t / Mathf.Max(0.01f, duration))));
            yield return null;
        }
        SetAlpha(img, to);
    }

    private static void SetAlpha(Image img, float a)
    {
        if (img == null) return;
        Color c = img.color;
        c.a = Mathf.Clamp01(a);
        img.color = c;
    }

    private void StartIntroAmbientAudio()
    {
        if (ambientSource == null)
        {
            ambientSource = gameObject.AddComponent<AudioSource>();
            ambientSource.spatialBlend = 0f;
            ambientSource.loop = true;
            ambientSource.playOnAwake = false;
        }
        if (cachedIntroAmbientClip == null)
        {
            cachedIntroAmbientClip = BuildOceanDroneClip();
        }
        ambientSource.clip = cachedIntroAmbientClip;
        float sfxBus = DeadweightAudioManager.Instance != null ? DeadweightAudioManager.Instance.EffectiveSfxBus : 1f;
        ambientSource.volume = 0.14f * sfxBus;
        ambientSource.Play();
    }

    private void StopIntroAmbientAudio()
    {
        if (ambientSource != null && ambientSource.isPlaying)
        {
            ambientSource.Stop();
        }
    }

    private static AudioClip BuildOceanDroneClip()
    {
        const int sr = 22050;
        const float dur = 6.0f;
        int count = Mathf.RoundToInt(sr * dur);
        float[] samples = new float[count];
        float noiseLP = 0f;
        System.Random rng = new System.Random(42);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)sr;
            float loopEnv = Mathf.Sin(Mathf.PI * (t / dur));
            float swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 0.22f * t);

            // Soft low D-minor cello/foghorn pad (D2=73.4Hz, A2=110Hz, F3=174.6Hz)
            float pad = Mathf.Sin(2f * Mathf.PI * 73.42f * t) * 0.34f
                      + Mathf.Sin(2f * Mathf.PI * 110.0f * t) * 0.22f
                      + Mathf.Sin(2f * Mathf.PI * 174.61f * t) * 0.08f * swell;

            // Gentle distant ocean surf (low-pass filtered noise)
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            noiseLP += (white - noiseLP) * 0.045f;
            float surf = noiseLP * 0.45f * swell;

            samples[i] = Mathf.Clamp((pad + surf) * (0.4f + 0.6f * loopEnv), -0.9f, 0.9f);
        }

        AudioClip clip = AudioClip.Create("BlackwaterIntroOceanDrone", count, 1, sr, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
