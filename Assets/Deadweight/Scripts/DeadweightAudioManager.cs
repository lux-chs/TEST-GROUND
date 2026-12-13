using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central 100% copyright-free Audio Manager for Deadweight / Blackwater Harbor.
/// - Four real-time volume buses (Master, Music, SFX, UI) persisted via PlayerPrefs
/// - Smooth dual-deck adaptive music crossfader (1.5s–2.5s):
///     CalmFishing, DreadHorror (body part / sanity < 35%), BossAct1/2/3, Ending1/2/3
/// - Continuous ocean/night ambient beds, sanity heartbeat (60->100 BPM), dynamic boat engine & wake,
///   and automatic surface-aware footsteps (wood pier/cabin vs coastal ground)
/// - 16-voice 3D spatialized SFX pool with subtle pitch (±5%) & gain (±8%) variation
/// - Dedicated UI audio channel that remains responsive even while paused
/// </summary>
[DefaultExecutionOrder(-50)]
public class DeadweightAudioManager : MonoBehaviour
{
    public enum MusicTrack
    {
        None = 0,
        MainMenuLobby,
        CalmFishing,
        DreadHorror,
        BossAct1,
        BossAct2,
        BossAct3,
        BackstoryTragedy,
        Ending1_ClearWaters,
        Ending1_GraveElegy,
        Ending2_PillsLie,
        Ending3_Consumed
    }

    public enum SfxId
    {
        CastWhoosh,
        BobberPlop,
        BobberNibble,
        BiteAlert,
        ReelRatchetClick,
        LineTensionCreak,
        FishSplashCatch,
        RareCatchChime,
        MythicCatchFanfare,
        QuotaCompleteFanfare,
        BodyPartCatchStinger,
        ShadowSpawnHorrorSting,
        JumpscareScream,
        LeviathanJawCrunch,
        FootstepWood,
        FootstepGround,
        FootstepConcrete,
        BuoyBellClang,
        CoolerPickup,
        CoolerDrop,
        PillSwallow,
        PillBottleRattle,
        CashRegisterChime,
        CoinClink,
        GunUnlockRack,
        SpotlightUpgradeHum,
        PadlockClank,
        PadlockUnlock,
        CabinDoorCreak,
        FlashlightClick,
        PaperRustle,
        RifleShot,
        RifleReload,
        RifleEmptyClick,
        ImpactWater,
        ImpactRicochet,
        ImpactEnemy,
        BossShriek,
        BossRoar,
        BossDashSurge,
        BossShockwave,
        BossSummonRift,
        BossTransformEthereal,
        BoatEngineIgnition,
        BoatHullCreak,
        Ending2SubliminalDrop,
        FlashbackDoorBreach,
        FlashbackGunshot,
        Ending3BoyNote,
        NpcVoiceBlip
    }

    public enum UiSfxId
    {
        Hover,
        Click,
        Back,
        ToggleOn,
        ToggleOff,
        SliderTick,
        Achievement,
        DialogueTick,
        ObjectiveChime
    }

    private const string PrefMaster = "DW_Vol_Master";
    private const string PrefMusic = "DW_Vol_Music";
    private const string PrefSfx = "DW_Vol_SFX";
    private const string PrefUi = "DW_Vol_UI";

    public static DeadweightAudioManager Instance { get; private set; }

    [Header("Volume Buses (0..1)")]
    [Range(0f, 1f)] public float masterVolume = 0.85f;
    [Range(0f, 1f)] public float musicVolume = 0.65f;
    [Range(0f, 1f)] public float sfxVolume = 0.85f;
    [Range(0f, 1f)] public float uiVolume = 0.78f;

    // Dual-deck adaptive music crossfader
    private AudioSource musicDeckA;
    private AudioSource musicDeckB;
    private bool activeDeckIsA = true;
    private MusicTrack currentTrack = MusicTrack.None;
    private MusicTrack overrideTrack = MusicTrack.None;
    private float crossfadeProgress = 1f;
    private float crossfadeDuration = 2.0f;
    private float deckAWeight = 0f;
    private float deckBWeight = 0f;
    private float musicDuckMultiplier = 1f;
    private float musicDuckTimer = 0f;

    // Ending 2 dead-silence subliminal flash window (ZERO cartoon pitch wobble!)
    private float ending2SilenceRemaining = 0f;

    // Ending 1 cabin flashback soft night rain bed
    private bool flashbackRainActive;
    private AudioSource ambNightRainSource;

    // Periodic distant harbor buoy bell
    private float nextBuoyBellTime = 14f;
    private float nextTensionCreakTime;

    // Dread state (body part catch or low sanity)
    private float bodyPartDreadTimer = 0f;

    // Continuous environmental & vehicle beds
    private AudioSource ambDayOceanSource;
    private AudioSource ambNightFogSource;
    private AudioSource heartbeatSource;
    private AudioSource boatEngineSource;
    private AudioSource boatWakeSource;

    // Dedicated UI & 2D SFX voices + 3D spatial SFX pool
    private AudioSource uiSource;
    private AudioSource sfx2DSource;
    private readonly List<AudioSource> spatialPool = new List<AudioSource>(16);
    private int spatialPoolCursor;

    // Footstep & UI rate limiters
    private Transform cachedPlayerTf;
    private Vector3 lastPlayerPos;
    private bool hasLastPlayerPos;
    private float footstepDistanceAccum;
    private float nextDialogueTickTime;
    private float nextNpcVoiceTime;
    private float nextReelClickTime;
    private float nextSliderTickTime;
    private float nextHoverTime;
    private float nextListenerCheckTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        GetOrCreate();
    }

    public static DeadweightAudioManager GetOrCreate()
    {
        if (Instance != null) return Instance;
        DeadweightAudioManager existing = FindAnyObjectByType<DeadweightAudioManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("DeadweightAudioManager");
        Instance = go.AddComponent<DeadweightAudioManager>();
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

        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, 0.85f));
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusic, 0.65f));
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, 0.85f));
        uiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefUi, 0.78f));

        EnsureActiveAudioListener();
        BuildAudioSources();
        ApplyBusVolumes();
        SceneManager.sceneLoaded += OnSceneLoadedResetAudioState;
        TransitionToMusic(EvaluateDesiredGameplayMusic(), 0.65f);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedResetAudioState;
    }

    private void OnSceneLoadedResetAudioState(Scene scene, LoadSceneMode mode)
    {
        overrideTrack = MusicTrack.None;
        flashbackRainActive = false;
        ending2SilenceRemaining = 0f;
        bodyPartDreadTimer = 0f;
        musicDuckTimer = 0f;
        musicDuckMultiplier = 1f;
        cachedPlayerTf = null;
        hasLastPlayerPos = false;
        EnsureActiveAudioListener();
    }

    private void EnsureActiveAudioListener()
    {
        AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
        for (int i = 0; i < listeners.Length; i++)
        {
            if (listeners[i] != null && listeners[i].enabled && listeners[i].gameObject.activeInHierarchy)
            {
                return;
            }
        }

        Camera cam = Camera.main ?? FindAnyObjectByType<Camera>();
        if (cam != null && cam.gameObject.activeInHierarchy)
        {
            AudioListener existing = cam.GetComponent<AudioListener>();
            if (existing != null) existing.enabled = true;
            else cam.gameObject.AddComponent<AudioListener>();
        }
        else if (GetComponent<AudioListener>() == null)
        {
            gameObject.AddComponent<AudioListener>();
        }
    }

    private void BuildAudioSources()
    {
        musicDeckA = CreateVoice("MusicDeckA", loop: true, spatial: false, ignorePause: true);
        musicDeckB = CreateVoice("MusicDeckB", loop: true, spatial: false, ignorePause: true);

        ambDayOceanSource = CreateVoice("AmbDayOcean", loop: true, spatial: false, ignorePause: true);
        ambDayOceanSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_OceanWaves", DeadweightAudioSynth.BuildAmbientOceanWaves);
        ambDayOceanSource.volume = 0f;
        ambDayOceanSource.Play();

        ambNightFogSource = CreateVoice("AmbNightFog", loop: true, spatial: false, ignorePause: true);
        ambNightFogSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_NightFogDrone", DeadweightAudioSynth.BuildAmbientNightFogDrone);
        ambNightFogSource.volume = 0f;
        ambNightFogSource.Play();

        ambNightRainSource = CreateVoice("AmbNightRain", loop: true, spatial: false, ignorePause: true);
        ambNightRainSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_NightRain", DeadweightAudioSynth.BuildAmbientNightRain);
        ambNightRainSource.volume = 0f;
        ambNightRainSource.Play();

        heartbeatSource = CreateVoice("HeartbeatLoop", loop: true, spatial: false, ignorePause: false);
        heartbeatSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_HeartbeatLoop", DeadweightAudioSynth.BuildHeartbeatLoop);
        heartbeatSource.volume = 0f;
        heartbeatSource.Play();

        boatEngineSource = CreateVoice("BoatEngineLoop", loop: true, spatial: true, ignorePause: false);
        boatEngineSource.clip = DeadweightAudioSynth.GetOrBuildClip("Sfx_BoatEngineLoop", DeadweightAudioSynth.BuildBoatEngineLoop);
        boatEngineSource.minDistance = 4f;
        boatEngineSource.maxDistance = 38f;
        boatEngineSource.volume = 0f;
        boatEngineSource.Play();

        boatWakeSource = CreateVoice("BoatWakeLoop", loop: true, spatial: true, ignorePause: false);
        boatWakeSource.clip = DeadweightAudioSynth.GetOrBuildClip("Sfx_BoatWakeLoop", DeadweightAudioSynth.BuildBoatWakeLoop);
        boatWakeSource.minDistance = 4f;
        boatWakeSource.maxDistance = 36f;
        boatWakeSource.volume = 0f;
        boatWakeSource.Play();

        uiSource = CreateVoice("UiVoice", loop: false, spatial: false, ignorePause: true);
        sfx2DSource = CreateVoice("Sfx2DVoice", loop: false, spatial: false, ignorePause: false);

        for (int i = 0; i < 16; i++)
        {
            AudioSource s = CreateVoice($"SpatialSfx_{i}", loop: false, spatial: true, ignorePause: false);
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 2.5f;
            s.maxDistance = 48f;
            spatialPool.Add(s);
        }
    }

    private AudioSource CreateVoice(string childName, bool loop, bool spatial, bool ignorePause)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = spatial ? 1f : 0f;
        src.ignoreListenerPause = ignorePause;
        src.dopplerLevel = 0f;
        return src;
    }

    // =========================================================================
    // VOLUME BUSES (SETTINGS MENU)
    // =========================================================================

    public void SetMasterVolume(float value)
    {
        masterVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefMaster, masterVolume);
        ApplyBusVolumes();
    }

    public void SetMusicVolume(float value)
    {
        musicVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefMusic, musicVolume);
        ApplyBusVolumes();
    }

    public void SetSfxVolume(float value)
    {
        sfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
        ApplyBusVolumes();
    }

    public void SetUiVolume(float value)
    {
        uiVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefUi, uiVolume);
        ApplyBusVolumes();
    }

    public float EffectiveMusicBus => masterVolume * musicVolume * musicDuckMultiplier;
    public float EffectiveSfxBus => masterVolume * sfxVolume;
    public float EffectiveUiBus => masterVolume * uiVolume;

    private void ApplyBusVolumes()
    {
        // Keep AudioListener at 1 so per-bus gains control everything cleanly (and UI works consistently)
        AudioListener.volume = 1f;
        UpdateMusicDeckGains();
    }

    // =========================================================================
    // ADAPTIVE MUSIC SYSTEM
    // =========================================================================

    public void SetMusicOverride(MusicTrack track, float fadeSeconds = 1.8f)
    {
        overrideTrack = track;
        TransitionToMusic(track, fadeSeconds);
    }

    public void ClearMusicOverride(float fadeSeconds = 2.0f)
    {
        overrideTrack = MusicTrack.None;
        TransitionToMusic(EvaluateDesiredGameplayMusic(), fadeSeconds);
    }

    public void TriggerBodyPartDread(float durationSeconds = 24f)
    {
        bodyPartDreadTimer = Mathf.Max(bodyPartDreadTimer, durationSeconds);
        // Briefly duck calm music while the horror stinger hits, then crossfade into DreadHorror
        musicDuckMultiplier = 0.25f;
        musicDuckTimer = 1.45f;
        if (overrideTrack == MusicTrack.None)
        {
            TransitionToMusic(MusicTrack.DreadHorror, 1.65f);
        }
    }

    public void EaseBodyPartDread()
    {
        bodyPartDreadTimer = Mathf.Min(bodyPartDreadTimer, 2.5f);
    }

    public void OnSanityPillTaken()
    {
        bodyPartDreadTimer = 0f;
        PlaySfx2D(SfxId.PillSwallow, 0.92f, 0.03f, 0.04f);
        if (overrideTrack == MusicTrack.None && currentTrack == MusicTrack.DreadHorror)
        {
            TransitionToMusic(EvaluateDesiredGameplayMusic(), 2.2f);
        }
    }

    public void TriggerMusicDuck(float duckMultiplier = 0.25f, float holdSeconds = 1.6f)
    {
        musicDuckMultiplier = Mathf.Clamp(duckMultiplier, 0.05f, 1f);
        musicDuckTimer = Mathf.Max(musicDuckTimer, holdSeconds);
    }

    public void SetFlashbackRainActive(bool active)
    {
        flashbackRainActive = active;
    }

    /// <summary>
    /// Ending 2 subliminal flash: cuts all daylight music & ocean ambience cleanly to dead silence
    /// for 0.72s while firing a sharp double-heartbeat & deep horror sub-drop, then snaps back to sunny audio.
    /// </summary>
    public void TriggerEnding2Warp(float durationSeconds = 0.72f)
    {
        ending2SilenceRemaining = Mathf.Max(0.25f, durationSeconds);
        PlaySfx2D(SfxId.Ending2SubliminalDrop, 0.96f, 0.02f, 0.02f);
    }

    private MusicTrack EvaluateDesiredGameplayMusic()
    {
        // Safety self-heal: if a live Boss Fight is actively underway outside of an ending cutscene,
        // NEVER let a stale overrideTrack (e.g. piano from a previous ending) block the 3-Act Boss music!
        bool inActiveEnding = (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlaying)
                           || (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying);
        if (!inActiveEnding && BossEnemy.ActiveBosses != null && BossEnemy.ActiveBosses.Count > 0)
        {
            BossEnemy liveBoss = BossEnemy.ActiveBosses[0];
            if (liveBoss != null && !liveBoss.IsDefeated)
            {
                if (overrideTrack != MusicTrack.None) overrideTrack = MusicTrack.None;
                if (liveBoss.CurrentAct >= 3) return MusicTrack.BossAct3;
                if (liveBoss.CurrentAct == 2) return MusicTrack.BossAct2;
                return MusicTrack.BossAct1;
            }
        }

        if (overrideTrack != MusicTrack.None) return overrideTrack;

        // 0. Dedicated haunting coastal music while on Main Menu or Lobby (including Settings opened from Menu/Lobby)
        if (DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen)
        {
            return MusicTrack.MainMenuLobby;
        }

        // 1. Check active Boss Fight (Acts I, II, III)
        if (BossEnemy.ActiveBosses != null && BossEnemy.ActiveBosses.Count > 0)
        {
            BossEnemy boss = BossEnemy.ActiveBosses[0];
            if (boss != null && !boss.IsDefeated)
            {
                if (boss.CurrentAct >= 3) return MusicTrack.BossAct3;
                if (boss.CurrentAct == 2) return MusicTrack.BossAct2;
                return MusicTrack.BossAct1;
            }
        }

        // 2. Check Body Part Dread or Low Sanity (< 35%)
        InsanityManager ins = InsanityManager.Instance;
        if (bodyPartDreadTimer > 0f || (ins != null && ins.SanityPercent < 35f && !ins.IsPeaceRestored))
        {
            return MusicTrack.DreadHorror;
        }

        // 3. Default Calm Fishing & Open Water
        return MusicTrack.CalmFishing;
    }

    public void TransitionToMusic(MusicTrack target, float fadeSeconds = 2.0f)
    {
        if (target == currentTrack && crossfadeProgress >= 0.99f) return;
        currentTrack = target;
        crossfadeDuration = Mathf.Clamp(fadeSeconds, 0.2f, 4.0f);
        crossfadeProgress = 0f;

        AudioSource incoming = activeDeckIsA ? musicDeckB : musicDeckA;
        activeDeckIsA = !activeDeckIsA;

        AudioClip clip = GetMusicClip(target);
        if (incoming != null)
        {
            incoming.clip = clip;
            incoming.pitch = 1f;
            if (clip != null)
            {
                incoming.time = 0f;
                incoming.Play();
            }
            else
            {
                incoming.Stop();
            }
        }
    }

    private static AudioClip GetMusicClip(MusicTrack track)
    {
        switch (track)
        {
            case MusicTrack.MainMenuLobby:
                return DeadweightAudioSynth.GetOrBuildClip("Music_MainMenuLobby", DeadweightAudioSynth.BuildMusicMainMenuLobby);
            case MusicTrack.CalmFishing:
                return DeadweightAudioSynth.GetOrBuildClip("Music_CalmFishing", DeadweightAudioSynth.BuildMusicCalmFishing);
            case MusicTrack.DreadHorror:
                return DeadweightAudioSynth.GetOrBuildClip("Music_DreadHorror", DeadweightAudioSynth.BuildMusicDreadHorror);
            case MusicTrack.BossAct1:
                return DeadweightAudioSynth.GetOrBuildClip("Music_BossAct1", () => DeadweightAudioSynth.BuildMusicBossAct(1));
            case MusicTrack.BossAct2:
                return DeadweightAudioSynth.GetOrBuildClip("Music_BossAct2", () => DeadweightAudioSynth.BuildMusicBossAct(2));
            case MusicTrack.BossAct3:
                return DeadweightAudioSynth.GetOrBuildClip("Music_BossAct3", () => DeadweightAudioSynth.BuildMusicBossAct(3));
            case MusicTrack.BackstoryTragedy:
                return DeadweightAudioSynth.GetOrBuildClip("Music_BackstoryTragedy", DeadweightAudioSynth.BuildMusicBackstoryTragedy);
            case MusicTrack.Ending1_ClearWaters:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending1_ClearWaters", DeadweightAudioSynth.BuildMusicEnding1ClearWaters);
            case MusicTrack.Ending1_GraveElegy:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending1_GraveElegy", DeadweightAudioSynth.BuildMusicEnding1GraveElegy);
            case MusicTrack.Ending2_PillsLie:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending2_PillsLie", DeadweightAudioSynth.BuildMusicEnding2PillsLie);
            case MusicTrack.Ending3_Consumed:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending3_Consumed", DeadweightAudioSynth.BuildMusicEnding3Consumed);
            default:
                return null;
        }
    }

    // =========================================================================
    // PER-FRAME UPDATE: CROSSFADES, AMBIENCE, HEARTBEAT, BOAT & FOOTSTEPS
    // =========================================================================

    private void Update()
    {
        float udt = Time.unscaledDeltaTime;
        float dt = Time.deltaTime;

        if (bodyPartDreadTimer > 0f)
        {
            bodyPartDreadTimer = Mathf.Max(0f, bodyPartDreadTimer - dt);
        }

        if (musicDuckTimer > 0f)
        {
            musicDuckTimer -= udt;
            if (musicDuckTimer <= 0f)
            {
                musicDuckMultiplier = Mathf.MoveTowards(musicDuckMultiplier, 1f, udt * 0.9f);
            }
        }
        else if (musicDuckMultiplier < 1f)
        {
            musicDuckMultiplier = Mathf.MoveTowards(musicDuckMultiplier, 1f, udt * 0.85f);
        }

        // 1. Evaluate adaptive music state
        MusicTrack desired = EvaluateDesiredGameplayMusic();
        if (desired != currentTrack)
        {
            bool urgentSwap = desired == MusicTrack.BossAct1
                           || desired == MusicTrack.BossAct2
                           || desired == MusicTrack.BossAct3
                           || desired == MusicTrack.BackstoryTragedy;
            float fade = urgentSwap ? 0.75f : 2.0f;
            TransitionToMusic(desired, fade);
        }

        // 2. Advance dual-deck crossfade
        if (crossfadeProgress < 1f)
        {
            crossfadeProgress = Mathf.Clamp01(crossfadeProgress + udt / Mathf.Max(0.15f, crossfadeDuration));
            float smooth = Mathf.SmoothStep(0f, 1f, crossfadeProgress);
            if (activeDeckIsA)
            {
                deckAWeight = smooth;
                deckBWeight = 1f - smooth;
            }
            else
            {
                deckBWeight = smooth;
                deckAWeight = 1f - smooth;
            }
            if (crossfadeProgress >= 1f)
            {
                AudioSource outgoing = activeDeckIsA ? musicDeckB : musicDeckA;
                if (outgoing != null && outgoing.isPlaying) outgoing.Stop();
            }
        }
        else
        {
            deckAWeight = activeDeckIsA ? 1f : 0f;
            deckBWeight = activeDeckIsA ? 0f : 1f;
        }

        // Ending 2 dead-silence window (NO pitch wobble — pure clean silence snap!)
        if (ending2SilenceRemaining > 0f)
        {
            ending2SilenceRemaining = Mathf.Max(0f, ending2SilenceRemaining - udt);
        }
        if (musicDeckA != null) musicDeckA.pitch = 1f;
        if (musicDeckB != null) musicDeckB.pitch = 1f;

        if (Time.unscaledTime >= nextListenerCheckTime)
        {
            nextListenerCheckTime = Time.unscaledTime + 1.5f;
            EnsureActiveAudioListener();
        }

        UpdateMusicDeckGains();
        UpdateAmbienceAndHeartbeat(udt);
        UpdateBoatEngineAndWake(dt);
        UpdatePlayerFootsteps(dt);
    }

    private void UpdateMusicDeckGains()
    {
        float silenceCut = ending2SilenceRemaining > 0f ? 0f : 1f;
        float baseGain = EffectiveMusicBus * 0.68f * silenceCut;
        if (musicDeckA != null) musicDeckA.volume = baseGain * deckAWeight;
        if (musicDeckB != null) musicDeckB.volume = baseGain * deckBWeight;
    }

    private void UpdateAmbienceAndHeartbeat(float udt)
    {
        bool inMenuOrLobby = DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen;
        bool isBackstory = overrideTrack == MusicTrack.BackstoryTragedy || flashbackRainActive;
        bool isEnding1 = overrideTrack == MusicTrack.Ending1_ClearWaters || overrideTrack == MusicTrack.Ending1_GraveElegy;
        bool isEnding1Grave = overrideTrack == MusicTrack.Ending1_GraveElegy;
        bool isEnding2 = overrideTrack == MusicTrack.Ending2_PillsLie;
        bool isEnding3 = overrideTrack == MusicTrack.Ending3_Consumed;
        bool inCutsceneEnding = isBackstory || isEnding1 || isEnding2 || isEnding3;
        bool deadSilenceNow = ending2SilenceRemaining > 0f;

        InsanityManager ins = InsanityManager.Instance;
        bool isDarkNight = !inMenuOrLobby && ins != null && ins.IsQuestActive
                         && (ins.currentDay >= 3 || ins.SanityPercent < 55f);

        // Strictly routed through SFX bus; completely mute ocean waves (0%) during indoor cabin backstory flashback!
        float sfxBus = EffectiveSfxBus;
        float targetOcean = (deadSilenceNow || isBackstory) ? 0f
                          : isEnding1Grave ? 0.04f
                          : isEnding3 ? 0.16f
                          : isEnding1 ? 0.10f
                          : isEnding2 ? 0.16f
                          : inMenuOrLobby ? 0.15f
                          : (isDarkNight ? 0.12f : 0.18f);
        float targetNight = (!deadSilenceNow && !inCutsceneEnding && isDarkNight) ? 0.22f : 0f;
        float targetRain = (!deadSilenceNow && isBackstory) ? 0.26f : 0f;

        if (ambDayOceanSource != null)
        {
            if (!ambDayOceanSource.isPlaying && ambDayOceanSource.clip != null) ambDayOceanSource.Play();
            ambDayOceanSource.volume = (deadSilenceNow || isBackstory)
                ? Mathf.MoveTowards(ambDayOceanSource.volume, 0f, udt * 2.8f)
                : Mathf.MoveTowards(ambDayOceanSource.volume, targetOcean * sfxBus, udt * 0.55f);
        }
        if (ambNightFogSource != null)
        {
            if (!ambNightFogSource.isPlaying && ambNightFogSource.clip != null) ambNightFogSource.Play();
            ambNightFogSource.volume = deadSilenceNow
                ? 0f
                : Mathf.MoveTowards(ambNightFogSource.volume, targetNight * sfxBus, udt * 0.35f);
        }
        if (ambNightRainSource != null)
        {
            if (!ambNightRainSource.isPlaying && ambNightRainSource.clip != null) ambNightRainSource.Play();
            ambNightRainSource.volume = Mathf.MoveTowards(ambNightRainSource.volume, targetRain * sfxBus, udt * 0.45f);
        }

        // Occasional distant harbor buoy bell during dusk/night or Ending 3
        if (!deadSilenceNow && (isDarkNight || isEnding3) && Time.unscaledTime >= nextBuoyBellTime)
        {
            nextBuoyBellTime = Time.unscaledTime + (isEnding3 ? Random.Range(7.5f, 11.5f) : Random.Range(14f, 22f));
            PlaySfx2D(SfxId.BuoyBellClang, isEnding3 ? 0.22f : 0.18f, 0.04f, 0.06f);
        }

        // Heartbeat pulse (60 -> 100 BPM scaled by low sanity or body-part dread)
        float dreadIntensity = 0f;
        if (!inMenuOrLobby && ins != null && ins.SanityPercent < 38f && !ins.IsPeaceRestored && !inCutsceneEnding)
        {
            dreadIntensity = Mathf.Clamp01((38f - ins.SanityPercent) / 38f);
        }
        if (!inMenuOrLobby && bodyPartDreadTimer > 0f && !inCutsceneEnding)
        {
            dreadIntensity = Mathf.Max(dreadIntensity, Mathf.Clamp01(bodyPartDreadTimer / 12f) * 0.72f);
        }

        if (heartbeatSource != null)
        {
            float targetHbVol = dreadIntensity * 0.50f * sfxBus;
            heartbeatSource.volume = Mathf.MoveTowards(heartbeatSource.volume, targetHbVol, udt * 0.45f);
            // 1.0 pitch = 60 BPM, 1.67 pitch = 100 BPM
            heartbeatSource.pitch = Mathf.Lerp(1.0f, 1.67f, dreadIntensity);
        }
    }

    private void UpdateBoatEngineAndWake(float dt)
    {
        BoatController boat = BoatController.ActiveBoat;
        float sfxBus = EffectiveSfxBus;
        if (boat == null || !boat.gameObject.activeInHierarchy)
        {
            if (boatEngineSource != null) boatEngineSource.volume = Mathf.MoveTowards(boatEngineSource.volume, 0f, dt * 1.5f);
            if (boatWakeSource != null) boatWakeSource.volume = Mathf.MoveTowards(boatWakeSource.volume, 0f, dt * 1.5f);
            return;
        }

        Vector3 boatPos = boat.transform.position;
        if (boatEngineSource != null) boatEngineSource.transform.position = boatPos;
        if (boatWakeSource != null) boatWakeSource.transform.position = boatPos;

        float speedRatio = Mathf.Clamp01(Mathf.Abs(boat.CurrentSpeed) / 11f);
        bool aboard = boat.IsPlayerAboard;
        bool driving = boat.IsDrivingBoat;

        if (boatEngineSource != null)
        {
            float targetVol = aboard ? (driving ? Mathf.Lerp(0.24f, 0.46f, speedRatio) : 0.14f) : 0f;
            float targetPitch = driving ? Mathf.Lerp(0.84f, 1.52f, speedRatio) : 0.78f;
            boatEngineSource.volume = Mathf.MoveTowards(boatEngineSource.volume, targetVol * sfxBus, dt * 0.8f);
            boatEngineSource.pitch = Mathf.Lerp(boatEngineSource.pitch, targetPitch, dt * 5f);
        }

        if (boatWakeSource != null)
        {
            float targetWakeVol = aboard ? Mathf.Lerp(0.10f, 0.42f, speedRatio) : 0.06f;
            boatWakeSource.volume = Mathf.MoveTowards(boatWakeSource.volume, targetWakeVol * sfxBus, dt * 0.9f);
            boatWakeSource.pitch = Mathf.Lerp(0.85f, 1.25f, speedRatio);
        }
    }

    private void UpdatePlayerFootsteps(float dt)
    {
        if (Time.timeScale <= 0.01f || BlackwaterInputGuard.IsUiBlockingGameplay || PlayerWaterSwimming.IsPlayerSwimming) return;
        if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard)
        {
            hasLastPlayerPos = false;
            return;
        }

        if (cachedPlayerTf == null)
        {
            BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>();
            if (bb != null) cachedPlayerTf = bb.transform;
        }
        if (cachedPlayerTf == null) return;

        Vector3 pos = cachedPlayerTf.position;
        if (!hasLastPlayerPos)
        {
            lastPlayerPos = pos;
            hasLastPlayerPos = true;
            return;
        }

        float horizStep = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(lastPlayerPos.x, lastPlayerPos.z));
        lastPlayerPos = pos;

        // Ignore teleports or idle jitter
        if (horizStep > 0.015f && horizStep < 1.8f)
        {
            footstepDistanceAccum += horizStep;
            if (footstepDistanceAccum >= 1.45f)
            {
                footstepDistanceAccum = 0f;
                bool inBasementConcrete = pos.y < -0.55f;
                bool onWood = !inBasementConcrete && ((Mathf.Abs(pos.x) < 2.6f && pos.z > 5.8f)
                           || (CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.IsPositionInsideCabinFootprint(pos, 0.4f)));
                SfxId stepSfx = inBasementConcrete ? SfxId.FootstepConcrete : (onWood ? SfxId.FootstepWood : SfxId.FootstepGround);
                PlaySfx3D(stepSfx, pos, inBasementConcrete ? 0.34f : (onWood ? 0.34f : 0.28f), 0.07f, 0.08f, 16f);
            }
        }
    }

    // =========================================================================
    // PUBLIC SFX & UI PLAYBACK API
    // =========================================================================

    public void PlaySfx2D(SfxId id, float volume = 1f, float pitchVar = 0.05f, float gainVar = 0.08f)
    {
        if (sfx2DSource == null) return;
        AudioClip clip = ResolveSfxClip(id);
        if (clip == null) return;

        sfx2DSource.pitch = 1f + Random.Range(-pitchVar, pitchVar);
        float gain = Mathf.Clamp01(volume * (1f + Random.Range(-gainVar, gainVar))) * EffectiveSfxBus;
        if (gain > 0.001f)
        {
            sfx2DSource.PlayOneShot(clip, gain);
        }
    }

    public void PlaySfx3D(SfxId id, Vector3 worldPos, float volume = 1f, float pitchVar = 0.05f, float gainVar = 0.08f, float maxDistance = 48f)
    {
        if (spatialPool.Count == 0)
        {
            PlaySfx2D(id, volume, pitchVar, gainVar);
            return;
        }

        AudioClip clip = ResolveSfxClip(id);
        if (clip == null) return;

        AudioSource voice = spatialPool[spatialPoolCursor];
        spatialPoolCursor = (spatialPoolCursor + 1) % spatialPool.Count;
        if (voice == null) return;

        voice.transform.position = worldPos;
        voice.maxDistance = Mathf.Max(8f, maxDistance);
        voice.pitch = 1f + Random.Range(-pitchVar, pitchVar);
        float gain = Mathf.Clamp01(volume * (1f + Random.Range(-gainVar, gainVar))) * EffectiveSfxBus;
        if (gain > 0.001f)
        {
            voice.PlayOneShot(clip, gain);
        }
    }

    /// <summary>Rate-limited fishing reel ratchet crank (cadence scales with reeling velocity).</summary>
    public void PlayReelRatchetTick(Vector3 worldPos, float speed01)
    {
        float interval = Mathf.Lerp(0.42f, 0.24f, Mathf.Clamp01(speed01));
        if (Time.time < nextReelClickTime) return;
        nextReelClickTime = Time.time + interval;
        PlaySfx3D(SfxId.ReelRatchetClick, worldPos, 0.42f, 0.06f, 0.08f, 20f);
    }

    /// <summary>Rate-limited rhythmic taut line-tension creaking when fishing tension enters the red zone.</summary>
    public void PlayLineTensionCreak(Vector3 worldPos, float tension01)
    {
        float interval = Mathf.Lerp(0.95f, 0.55f, Mathf.Clamp01((tension01 - 0.70f) / 0.30f));
        if (Time.time < nextTensionCreakTime) return;
        nextTensionCreakTime = Time.time + interval;
        PlaySfx3D(SfxId.LineTensionCreak, worldPos, 0.56f, 0.07f, 0.08f, 18f);
    }

    /// <summary>
    /// Plays a natural, character-pitched speech syllable during NPC dialogue typewriter reveals
    /// (Foreman Vance = gruff low, Rusty Pete = gritty low, Barnaby = warm mid, Sister Mara & Wife = gentle high, Boy = youthful).
    /// </summary>
    public void PlayNpcVoiceBlip(string speakerName, float volumeScale = 1f)
    {
        if (uiSource == null) return;
        float now = Time.unscaledTime;
        if (now < nextNpcVoiceTime) return;
        nextNpcVoiceTime = now + 0.088f;

        AudioClip clip = ResolveSfxClip(SfxId.NpcVoiceBlip);
        if (clip == null) return;

        string key = (speakerName ?? "").ToUpperInvariant();
        float basePitch = 0.96f;
        if (key.Contains("VANCE") || key.Contains("FOREMAN")) basePitch = 0.72f;
        else if (key.Contains("PETE") || key.Contains("GUNSMITH")) basePitch = 0.78f;
        else if (key.Contains("BARNABY") || key.Contains("SHOP")) basePitch = 0.90f;
        else if (key.Contains("FISHERMAN") || key.Contains("YOU")) basePitch = 0.86f;
        else if (key.Contains("MARA") || key.Contains("SISTER")) basePitch = 1.18f;
        else if (key.Contains("WIFE") || key.Contains("ECHO") || key.Contains("MOTHER")) basePitch = 1.28f;
        else if (key.Contains("BOY") || key.Contains("CHILD")) basePitch = 1.44f;

        float gain = Mathf.Clamp01(0.28f * volumeScale) * EffectiveUiBus;
        if (gain > 0.001f)
        {
            uiSource.pitch = basePitch + Random.Range(-0.07f, 0.07f);
            uiSource.PlayOneShot(clip, gain);
        }
    }

    public void PlayUi(UiSfxId id, float volumeScale = 1f)
    {
        if (uiSource == null) return;
        float now = Time.unscaledTime;

        if (id == UiSfxId.Hover)
        {
            if (now < nextHoverTime) return;
            nextHoverTime = now + 0.055f;
        }
        else if (id == UiSfxId.DialogueTick)
        {
            if (now < nextDialogueTickTime) return;
            nextDialogueTickTime = now + 0.055f;
        }
        else if (id == UiSfxId.SliderTick)
        {
            if (now < nextSliderTickTime) return;
            nextSliderTickTime = now + 0.045f;
        }

        AudioClip clip = null;
        float baseVol = 0.65f;
        float pitch = 1f + Random.Range(-0.04f, 0.04f);

        switch (id)
        {
            case UiSfxId.Hover:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Hover", DeadweightAudioSynth.BuildUiHover);
                baseVol = 0.34f;
                break;
            case UiSfxId.Click:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Click", () => DeadweightAudioSynth.BuildUiClick(false));
                baseVol = 0.64f;
                break;
            case UiSfxId.Back:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Back", () => DeadweightAudioSynth.BuildUiClick(true));
                baseVol = 0.58f;
                break;
            case UiSfxId.ToggleOn:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Toggle", DeadweightAudioSynth.BuildUiToggle);
                baseVol = 0.62f;
                pitch = 1.15f + Random.Range(-0.02f, 0.02f);
                break;
            case UiSfxId.ToggleOff:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Toggle", DeadweightAudioSynth.BuildUiToggle);
                baseVol = 0.58f;
                pitch = 0.85f + Random.Range(-0.02f, 0.02f);
                break;
            case UiSfxId.SliderTick:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_SliderTick", DeadweightAudioSynth.BuildUiSliderTick);
                baseVol = 0.36f;
                break;
            case UiSfxId.Achievement:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_Achievement", DeadweightAudioSynth.BuildUiAchievement);
                baseVol = 0.82f;
                pitch = 1f;
                break;
            case UiSfxId.DialogueTick:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_DialogueTick", DeadweightAudioSynth.BuildUiDialogueTick);
                // Lowered 75% (0.24 -> 0.06) so gentle paper tap never drowns out Ending 1 solo piano
                baseVol = 0.06f;
                pitch = 1f + Random.Range(-0.06f, 0.06f);
                break;
            case UiSfxId.ObjectiveChime:
                clip = DeadweightAudioSynth.GetOrBuildClip("Ui_ObjectiveChime", DeadweightAudioSynth.BuildUiObjectiveChime);
                baseVol = 0.55f;
                pitch = 1f;
                break;
        }

        if (clip == null) return;
        float gain = Mathf.Clamp01(baseVol * volumeScale) * EffectiveUiBus;
        if (gain > 0.001f)
        {
            uiSource.pitch = pitch;
            uiSource.PlayOneShot(clip, gain);
        }
    }

    private static AudioClip ResolveSfxClip(SfxId id)
    {
        switch (id)
        {
            case SfxId.CastWhoosh:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CastWhoosh", DeadweightAudioSynth.BuildCastWhoosh);
            case SfxId.BobberPlop:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BobberPlop", DeadweightAudioSynth.BuildBobberPlop);
            case SfxId.BobberNibble:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BobberNibble", DeadweightAudioSynth.BuildBobberNibble);
            case SfxId.BiteAlert:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BiteAlert", DeadweightAudioSynth.BuildBiteAlert);
            case SfxId.ReelRatchetClick:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_ReelRatchetClick", DeadweightAudioSynth.BuildReelRatchetClick);
            case SfxId.LineTensionCreak:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_LineTensionCreak", DeadweightAudioSynth.BuildLineTensionCreak);
            case SfxId.FishSplashCatch:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FishSplashCatch", DeadweightAudioSynth.BuildFishSplashCatch);
            case SfxId.RareCatchChime:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_RareCatchChime", DeadweightAudioSynth.BuildRareCatchChime);
            case SfxId.MythicCatchFanfare:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_MythicCatchFanfare", DeadweightAudioSynth.BuildMythicCatchFanfare);
            case SfxId.QuotaCompleteFanfare:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_QuotaCompleteFanfare", DeadweightAudioSynth.BuildQuotaCompleteFanfare);
            case SfxId.BodyPartCatchStinger:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BodyPartCatchStinger", DeadweightAudioSynth.BuildBodyPartCatchStinger);
            case SfxId.ShadowSpawnHorrorSting:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_ShadowSpawnHorrorSting", DeadweightAudioSynth.BuildShadowSpawnHorrorSting);
            case SfxId.JumpscareScream:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_JumpscareScream", DeadweightAudioSynth.BuildJumpscareScream);
            case SfxId.LeviathanJawCrunch:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_LeviathanJawCrunch", DeadweightAudioSynth.BuildLeviathanJawCrunch);
            case SfxId.FootstepWood:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepWood", () => DeadweightAudioSynth.BuildFootstep(true));
            case SfxId.FootstepGround:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepGround", () => DeadweightAudioSynth.BuildFootstep(false));
            case SfxId.FootstepConcrete:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepConcrete", DeadweightAudioSynth.BuildFootstepConcrete);
            case SfxId.BuoyBellClang:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BuoyBellClang", DeadweightAudioSynth.BuildBuoyBellClang);
            case SfxId.CoolerPickup:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CoolerPickup", () => DeadweightAudioSynth.BuildCoolerSfx(true));
            case SfxId.CoolerDrop:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CoolerDrop", () => DeadweightAudioSynth.BuildCoolerSfx(false));
            case SfxId.PillSwallow:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PillSwallow", DeadweightAudioSynth.BuildSanityPillSwallow);
            case SfxId.PillBottleRattle:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PillBottleRattle", DeadweightAudioSynth.BuildPillBottleRattle);
            case SfxId.CashRegisterChime:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CashRegisterChime", DeadweightAudioSynth.BuildCashRegisterChime);
            case SfxId.CoinClink:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CoinClink", DeadweightAudioSynth.BuildCoinClink);
            case SfxId.GunUnlockRack:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_GunUnlockRack", DeadweightAudioSynth.BuildGunUnlockRack);
            case SfxId.SpotlightUpgradeHum:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_SpotlightUpgradeHum", DeadweightAudioSynth.BuildSpotlightUpgradeHum);
            case SfxId.PadlockClank:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PadlockClank", () => DeadweightAudioSynth.BuildPadlockSfx(false));
            case SfxId.PadlockUnlock:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PadlockUnlock", () => DeadweightAudioSynth.BuildPadlockSfx(true));
            case SfxId.CabinDoorCreak:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CabinDoorCreak", DeadweightAudioSynth.BuildCabinDoorCreak);
            case SfxId.FlashlightClick:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FlashlightClick", DeadweightAudioSynth.BuildFlashlightClick);
            case SfxId.PaperRustle:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PaperRustle", DeadweightAudioSynth.BuildPaperRustle);
            case SfxId.RifleShot:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_RifleShot", DeadweightAudioSynth.BuildRifleShot);
            case SfxId.RifleReload:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_RifleReload", DeadweightAudioSynth.BuildRifleReload);
            case SfxId.RifleEmptyClick:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_RifleEmptyClick", DeadweightAudioSynth.BuildRifleEmptyClick);
            case SfxId.ImpactWater:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_ImpactWater", () => DeadweightAudioSynth.BuildBulletImpact(0));
            case SfxId.ImpactRicochet:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_ImpactRicochet", () => DeadweightAudioSynth.BuildBulletImpact(1));
            case SfxId.ImpactEnemy:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_ImpactEnemy", () => DeadweightAudioSynth.BuildBulletImpact(2));
            case SfxId.BossShriek:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossShriek", () => DeadweightAudioSynth.BuildBossAbility(0));
            case SfxId.BossRoar:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossRoar", () => DeadweightAudioSynth.BuildBossAbility(0));
            case SfxId.BossDashSurge:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossDashSurge", () => DeadweightAudioSynth.BuildBossAbility(1));
            case SfxId.BossShockwave:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossShockwave", () => DeadweightAudioSynth.BuildBossAbility(2));
            case SfxId.BossSummonRift:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossSummonRift", () => DeadweightAudioSynth.BuildBossAbility(3));
            case SfxId.BossTransformEthereal:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossTransformEthereal", DeadweightAudioSynth.BuildBossTransformEthereal);
            case SfxId.BoatEngineIgnition:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BoatEngineIgnition", DeadweightAudioSynth.BuildBoatEngineIgnition);
            case SfxId.BoatHullCreak:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BoatHullCreak", DeadweightAudioSynth.BuildBoatHullCreak);
            case SfxId.Ending2SubliminalDrop:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending2SubliminalDrop", DeadweightAudioSynth.BuildEnding2SubliminalDrop);
            case SfxId.FlashbackDoorBreach:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FlashbackDoorBreach", DeadweightAudioSynth.BuildFlashbackDoorBreach);
            case SfxId.FlashbackGunshot:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FlashbackGunshot", DeadweightAudioSynth.BuildFlashbackGunshot);
            case SfxId.Ending3BoyNote:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3BoyNote", DeadweightAudioSynth.BuildEnding3BoyNote);
            case SfxId.NpcVoiceBlip:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceBlip", DeadweightAudioSynth.BuildNpcVoiceBlip);
            default:
                return null;
        }
    }
}
