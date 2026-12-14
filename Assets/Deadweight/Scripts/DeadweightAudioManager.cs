using System.Collections;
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
        BackstoryLament,
        Ending1_ClearWaters,
        Ending1_BasementKeepsakes,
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
        CommonCatchPop,
        RareCatchChime,
        MythicCatchFanfare,
        QuotaCompleteFanfare,
        BodyPartCatchStinger,
        ShadowSpawnHorrorSting,
        JumpscareScream,
        JumpscareHorrorSlam,
        LeviathanJawCrunch,
        FootstepWood,
        FootstepGround,
        FootstepGrass,
        FootstepConcrete,
        FootstepGraveEarth,
        BuoyBellClang,
        PierWoodCreak,
        CoolerPickup,
        CoolerDrop,
        PillSwallow,
        PillBottleRattle,
        PillUnlockShimmer,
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
        BossBreachScream,
        BossAttackWail,
        BossPainShriek,
        BossDashSurge,
        BossShockwave,
        BossSummonRift,
        BossTransformEthereal,
        BoatEngineIgnition,
        BoatHullCreak,
        Ending2SubliminalDrop,
        Ending2GlitchBurst,
        Ending2SnapBackScreech,
        FlashbackDoorBreach,
        FlashbackGunshot,
        Ending3BoyNote,
        Ending3UnderwaterPlunge,
        Ending3PierThud,
        Ending3DeckStringSwell,
        Ending3Whisper,
        NpcVoiceBlip,
        NpcVoiceGruff,
        NpcVoiceWarm,
        NpcVoiceGentle,
        NpcVoiceYouth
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
    private float outgoingStartWeight = 0f;
    private float musicDuckMultiplier = 1f;
    private float musicDuckTimer = 0f;

    // Exploration phrase rotation: one-shot musical phrases separated by stretches of pure ambience
    // (prevents the old 14s fishing loop from droning on for the whole game)
    private int lastExplorationPhrase = -1;
    private bool lastExplorationWasNight;
    private float explorationRestUntil = -1f;
    private const float ExplorationRestMin = 18f;
    private const float ExplorationRestMax = 42f;

    // Ending 2 corrupted tape warp, glitch-skip & subliminal flash state
    private float ending2SilenceRemaining = 0f;
    private float ending2TapePhase = 0f;
    private float ending2NextDipTime = 0f;
    private float ending2DipRemaining = 0f;
    private float ending2NextSkipTime = 0f;

    // Ending 1 cabin flashback soft night rain bed + dedicated coastal breeze & Ending 3 cold dawn beds
    private bool flashbackRainActive;
    private AudioSource ambNightRainSource;
    private AudioSource ambCoastalBreezeSource;
    private AudioSource ambColdDawnSource;

    // Periodic distant harbor buoy bell & Ending 3 pier wood creak
    private float nextBuoyBellTime = 14f;
    private float nextPierCreakTime = 6f;
    private float nextTensionCreakTime;

    // Dread state (body part catch or low sanity)
    private float bodyPartDreadTimer = 0f;

    // Continuous environmental & vehicle beds
    private AudioSource ambDayOceanSource;
    private AudioSource ambNightFogSource;
    private AudioSource heartbeatSource;
    private AudioSource boatEngineSource;
    private AudioSource boatWakeSource;

    // Dedicated UI, NPC voice & 2D SFX voices + 3D spatial SFX pool
    private AudioSource uiSource;
    private AudioSource npcVoiceSource;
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
        StartCoroutine(PrewarmSoundtrackRoutine());
    }

    private IEnumerator PrewarmSoundtrackRoutine()
    {
        // Let initial scene boot settle at full frame rate, then pre-build soundtrack clips 1 per 4 frames
        // so Boss Act I/II/III transitions, Flashbacks, and Endings switch with 0.0 ms latency.
        float waitUntil = Time.realtimeSinceStartup + 0.85f;
        while (Time.realtimeSinceStartup < waitUntil) yield return null;

        for (int i = 0; i < DeadweightAudioSynth.DayExplorationPhraseCount; i++)
        {
            DeadweightAudioSynth.GetExplorationPhrase(false, i);
            yield return null; yield return null; yield return null;
        }
        for (int i = 0; i < DeadweightAudioSynth.NightExplorationPhraseCount; i++)
        {
            DeadweightAudioSynth.GetExplorationPhrase(true, i);
            yield return null; yield return null; yield return null;
        }

        MusicTrack[] tracksToWarm =
        {
            MusicTrack.BossAct1,
            MusicTrack.BossAct2,
            MusicTrack.BossAct3,
            MusicTrack.BackstoryTragedy,
            MusicTrack.BackstoryLament,
            MusicTrack.Ending1_ClearWaters,
            MusicTrack.Ending1_BasementKeepsakes,
            MusicTrack.Ending1_GraveElegy,
            MusicTrack.Ending2_PillsLie,
            MusicTrack.Ending3_Consumed
        };
        for (int k = 0; k < tracksToWarm.Length; k++)
        {
            GetMusicClip(tracksToWarm[k]);
            yield return null; yield return null; yield return null; yield return null;
        }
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

        ambCoastalBreezeSource = CreateVoice("AmbCoastalBreeze", loop: true, spatial: false, ignorePause: true);
        ambCoastalBreezeSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_CoastalBreeze", DeadweightAudioSynth.BuildAmbientCoastalBreeze);
        ambCoastalBreezeSource.volume = 0f;

        ambColdDawnSource = CreateVoice("AmbColdDawn", loop: true, spatial: false, ignorePause: true);
        ambColdDawnSource.clip = DeadweightAudioSynth.GetOrBuildClip("Amb_ColdDawnHarbor", DeadweightAudioSynth.BuildAmbientColdDawnHarbor);
        ambColdDawnSource.volume = 0f;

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
        npcVoiceSource = CreateVoice("NpcVoice", loop: false, spatial: false, ignorePause: true);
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

    public void SetMusicOverride(MusicTrack track, float fadeSeconds = 1.8f, bool hardStopPrevious = false)
    {
        overrideTrack = track;
        TransitionToMusic(track, fadeSeconds, hardStopPrevious);
    }

    public void ClearMusicOverride(float fadeSeconds = 2.0f)
    {
        overrideTrack = MusicTrack.None;
        TransitionToMusic(EvaluateDesiredGameplayMusic(), fadeSeconds);
    }

    /// <summary>
    /// Explicitly stops & fades out the calm exploration loop and ocean ambience the instant the Boss Fight begins,
    /// switching directly into escalating psychological horror boss music (Act I, II, or III).
    /// </summary>
    public void EnterBossFightMusic(int act, float fadeSeconds = 0.45f)
    {
        overrideTrack = MusicTrack.None;
        flashbackRainActive = false;
        bodyPartDreadTimer = 0f;
        ending2SilenceRemaining = 0f;
        MusicTrack target = act >= 3 ? MusicTrack.BossAct3 : (act == 2 ? MusicTrack.BossAct2 : MusicTrack.BossAct1);
        TransitionToMusic(target, fadeSeconds, hardStopPrevious: act == 1 && currentTrack != MusicTrack.BossAct1);
    }

    /// <summary>
    /// Smoothly cuts the heavy Act III combat drums with a dramatic resonant transformation swell
    /// and crossfades into the emotional Ending 1 ("THE REVELATION") solo felt-piano theme.
    /// </summary>
    public void TransitionBossToEnding1Revelation(float fadeSeconds = 1.65f)
    {
        flashbackRainActive = false;
        bodyPartDreadTimer = 0f;
        ending2SilenceRemaining = 0f;
        overrideTrack = MusicTrack.Ending1_ClearWaters;
        // Cut heavy combat drums quickly under the resonant golden swell, then let solo piano bloom cleanly
        TransitionToMusic(MusicTrack.Ending1_ClearWaters, Mathf.Clamp(fadeSeconds, 0.85f, 2.4f), hardStopPrevious: false);
        PlaySfx2D(SfxId.BossTransformEthereal, 0.94f, 0.01f, 0.02f);
    }

    /// <summary>
    /// Plays a terrifying multi-layered jumpscare stinger (studio scream + piercing dissonant violin screech
    /// + massive chest-rattling sub-bass slam + sharp reversed breath gasp + harsh metallic scraping).
    /// </summary>
    public void PlayTerrifyingJumpscare(float intensity = 1.0f, bool includeHorrorSting = true)
    {
        float vol = Mathf.Clamp(intensity, 0.55f, 1.25f);
        TriggerMusicDuck(0.14f, 1.35f);
        PlaySfx2D(SfxId.JumpscareHorrorSlam, Mathf.Clamp01(vol * 1.05f), 0.04f, 0.02f);
        PlaySfx2D(SfxId.JumpscareScream, Mathf.Clamp01(vol * 0.96f), 0.05f, 0.03f);
        if (includeHorrorSting)
        {
            PlaySfx2D(SfxId.ShadowSpawnHorrorSting, Mathf.Clamp01(vol * 0.72f), 0.04f, 0.04f);
        }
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
    /// Ending 2 Dark Flicker Frame: immediately cuts/ducks the warped music-box loop to zero and fires
    /// the bit-crushed static/radio-interference tear, rapid electrical crackle, and chest-thumping sub-bass drop.
    /// Call TriggerEnding2SnapBack() on the exact white-flash snap-back frame to fire the tape screech & resume music!
    /// </summary>
    public void TriggerEnding2Warp(float durationSeconds = 0.74f)
    {
        ending2SilenceRemaining = Mathf.Max(0.18f, durationSeconds);
        // Immediately cut active music deck gain to zero on THIS exact frame (zero 1-frame bleed!)
        UpdateMusicDeckGains();
        PlaySfx2D(SfxId.Ending2GlitchBurst, 1.0f, 0.01f, 0.01f);
        PlaySfx2D(SfxId.Ending2SubliminalDrop, 0.96f, 0.01f, 0.01f);
    }

    /// <summary>
    /// Ending 2 White Flash / Snap-Back Frame: plays the sharp high-pitched tape-warp screech & hard digital snap
    /// the exact millisecond bright daylight returns, immediately resuming the detuned music-box loop.
    /// </summary>
    public void TriggerEnding2SnapBack()
    {
        ending2SilenceRemaining = 0f;
        UpdateMusicDeckGains();
        PlaySfx2D(SfxId.Ending2SnapBackScreech, 0.96f, 0.01f, 0.01f);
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

        // 2. Post-Revelation Walk to Cabin & Basement Exploration (Ending 1 peace restored):
        // NEVER revert to daytime exploration music once the Truth has been revealed!
        // Seamlessly carries solo piano on the pier/grass walk -> layers warm acoustic guitar & strings in the basement!
        InsanityManager ins = InsanityManager.Instance;
        if (BasementDoor.IsAnyCutscenePlaying || (ins != null && ins.IsPeaceRestored))
        {
            bool inBasement = BasementDoor.IsAnyCutscenePlaying
                           || (cachedPlayerTf != null && cachedPlayerTf.position.y < -0.55f);
            return inBasement ? MusicTrack.Ending1_BasementKeepsakes : MusicTrack.Ending1_ClearWaters;
        }

        // 3. Check Body Part Dread or Low Sanity (< 35%)
        if (bodyPartDreadTimer > 0f || (ins != null && ins.SanityPercent < 35f && !ins.IsPeaceRestored))
        {
            return MusicTrack.DreadHorror;
        }

        // 4. Default Calm Fishing & Open Water
        return MusicTrack.CalmFishing;
    }

    public void TransitionToMusic(MusicTrack target, float fadeSeconds = 2.0f, bool hardStopPrevious = false)
    {
        if (target == currentTrack && crossfadeProgress >= 0.99f)
        {
            AudioSource cur = activeDeckIsA ? musicDeckA : musicDeckB;
            if (target == MusicTrack.None || target == MusicTrack.CalmFishing || (cur != null && cur.isPlaying)) return;
        }

        AudioSource outgoing = activeDeckIsA ? musicDeckA : musicDeckB;
        AudioSource incoming = activeDeckIsA ? musicDeckB : musicDeckA;

        // Always stop any lingering previous clip on the incoming deck before reassigning
        if (incoming != null && incoming.isPlaying)
        {
            incoming.Stop();
        }

        MusicTrack prevTrack = currentTrack;
        float prevActiveWeight = activeDeckIsA ? deckAWeight : deckBWeight;
        currentTrack = target;
        activeDeckIsA = !activeDeckIsA;

        bool isExploration = target == MusicTrack.CalmFishing;
        AudioClip clip;
        if (isExploration)
        {
            // Leaving Main Menu / Lobby (or recovering from Dread): fade out cleanly into pure coastal ocean ambience
            // for several seconds before the first open-world vignette gently blooms in.
            if (prevTrack == MusicTrack.MainMenuLobby)
            {
                clip = null;
                explorationRestUntil = Time.unscaledTime + Random.Range(7.5f, 11.5f);
            }
            else if (prevTrack == MusicTrack.DreadHorror)
            {
                clip = null;
                explorationRestUntil = Time.unscaledTime + Random.Range(4.5f, 7.5f);
            }
            else
            {
                clip = PickExplorationPhrase();
                explorationRestUntil = -1f;
            }
        }
        else
        {
            clip = GetMusicClip(target);
            explorationRestUntil = -1f;
        }
        if (incoming != null)
        {
            incoming.clip = clip;
            incoming.loop = !isExploration;
            incoming.pitch = 1f;
            if (clip != null)
            {
                incoming.time = 0f;
                incoming.volume = 0f;
                incoming.Play();
            }
            else
            {
                incoming.Stop();
                incoming.volume = 0f;
            }
        }

        if (hardStopPrevious || fadeSeconds <= 0.05f || outgoing == null || !outgoing.isPlaying)
        {
            if (outgoing != null)
            {
                outgoing.Stop();
                outgoing.clip = null;
                outgoing.volume = 0f;
            }
            outgoingStartWeight = 0f;
            crossfadeProgress = 1f;
            crossfadeDuration = 0.2f;
            deckAWeight = activeDeckIsA ? 1f : 0f;
            deckBWeight = activeDeckIsA ? 0f : 1f;
        }
        else
        {
            outgoingStartWeight = Mathf.Max(0.01f, prevActiveWeight);
            crossfadeDuration = Mathf.Clamp(fadeSeconds, 0.18f, 4.0f);
            crossfadeProgress = 0f;
            if (activeDeckIsA)
            {
                deckAWeight = 0f;
                deckBWeight = outgoingStartWeight;
            }
            else
            {
                deckBWeight = 0f;
                deckAWeight = outgoingStartWeight;
            }
        }

        if (target == MusicTrack.Ending2_PillsLie)
        {
            ending2TapePhase = 0f;
            ending2DipRemaining = 0f;
            ending2NextDipTime = Time.unscaledTime + Random.Range(3.2f, 5.2f);
            ending2NextSkipTime = Time.unscaledTime + Random.Range(4.8f, 7.6f);
        }

        UpdateMusicDeckGains();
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
            case MusicTrack.BackstoryLament:
                return DeadweightAudioSynth.GetOrBuildClip("Music_BackstoryLament", DeadweightAudioSynth.BuildMusicBackstoryLament);
            case MusicTrack.Ending1_ClearWaters:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending1_ClearWaters", DeadweightAudioSynth.BuildMusicEnding1ClearWaters);
            case MusicTrack.Ending1_BasementKeepsakes:
                return DeadweightAudioSynth.GetOrBuildClip("Music_Ending1_BasementKeepsakes", DeadweightAudioSynth.BuildMusicEnding1BasementKeepsakes);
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
                           || desired == MusicTrack.BackstoryTragedy
                           || desired == MusicTrack.BackstoryLament
                           || desired == MusicTrack.Ending2_PillsLie
                           || desired == MusicTrack.Ending3_Consumed;
            float fade = urgentSwap ? 0.55f : 1.65f;
            TransitionToMusic(desired, fade);
        }

        // 2. Advance dual-deck crossfade (explicitly fading outgoing down from its actual start weight and stopping it cleanly)
        if (crossfadeProgress < 1f)
        {
            crossfadeProgress = Mathf.Clamp01(crossfadeProgress + udt / Mathf.Max(0.15f, crossfadeDuration));
            float smooth = Mathf.SmoothStep(0f, 1f, crossfadeProgress);
            float outW = outgoingStartWeight * (1f - smooth);
            if (activeDeckIsA)
            {
                deckAWeight = smooth;
                deckBWeight = outW;
            }
            else
            {
                deckBWeight = smooth;
                deckAWeight = outW;
            }
            if (crossfadeProgress >= 1f)
            {
                AudioSource outgoing = activeDeckIsA ? musicDeckB : musicDeckA;
                if (outgoing != null)
                {
                    if (outgoing.isPlaying) outgoing.Stop();
                    outgoing.clip = null;
                    outgoing.volume = 0f;
                }
            }
        }
        else
        {
            deckAWeight = activeDeckIsA ? 1f : 0f;
            deckBWeight = activeDeckIsA ? 0f : 1f;
            AudioSource idleDeck = activeDeckIsA ? musicDeckB : musicDeckA;
            if (idleDeck != null && idleDeck.isPlaying)
            {
                idleDeck.Stop();
                idleDeck.clip = null;
                idleDeck.volume = 0f;
            }
        }

        // 2b. Exploration: when a phrase finishes, let the ocean breathe for a while, then play a different phrase
        UpdateExplorationPhraseRotation();

        // 3. Ending 2 subliminal glitch window + unsettling tape-wow pitch drift & scratched-record micro-skips
        if (ending2SilenceRemaining > 0f)
        {
            ending2SilenceRemaining = Mathf.Max(0f, ending2SilenceRemaining - udt);
        }
        AudioSource activeDeck = activeDeckIsA ? musicDeckA : musicDeckB;
        AudioSource otherDeck = activeDeckIsA ? musicDeckB : musicDeckA;
        if (otherDeck != null) otherDeck.pitch = 1f;

        if (currentTrack == MusicTrack.Ending2_PillsLie && activeDeck != null && activeDeck.isPlaying && ending2SilenceRemaining <= 0f)
        {
            ending2TapePhase += udt;
            float pitchDrift = 1.0f + Mathf.Sin(ending2TapePhase * 0.85f) * 0.022f + Mathf.Sin(ending2TapePhase * 2.35f) * 0.009f;

            // Periodic unsettling tape slowdown warp
            if (ending2DipRemaining > 0f)
            {
                ending2DipRemaining = Mathf.Max(0f, ending2DipRemaining - udt);
                float dipCurve = Mathf.Sin((ending2DipRemaining / 0.55f) * Mathf.PI);
                pitchDrift -= Mathf.Clamp01(dipCurve) * 0.11f;
            }
            else if (Time.unscaledTime >= ending2NextDipTime)
            {
                ending2DipRemaining = 0.55f;
                ending2NextDipTime = Time.unscaledTime + Random.Range(4.8f, 8.2f);
            }

            // Periodic subtle scratched-record skip
            if (Time.unscaledTime >= ending2NextSkipTime && activeDeck.clip != null && activeDeck.time > 0.25f)
            {
                activeDeck.time = Mathf.Max(0f, activeDeck.time - Random.Range(0.08f, 0.14f));
                ending2NextSkipTime = Time.unscaledTime + Random.Range(5.5f, 9.2f);
            }

            activeDeck.pitch = Mathf.Clamp(pitchDrift, 0.82f, 1.08f);
        }
        else if (activeDeck != null)
        {
            activeDeck.pitch = 1f;
        }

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

    private bool IsDarkExplorationNow()
    {
        InsanityManager ins = InsanityManager.Instance;
        return ins != null && ins.IsQuestActive && (ins.currentDay >= 3 || ins.SanityPercent < 55f);
    }

    private AudioClip PickExplorationPhrase()
    {
        bool night = IsDarkExplorationNow();
        int count = night ? DeadweightAudioSynth.NightExplorationPhraseCount : DeadweightAudioSynth.DayExplorationPhraseCount;
        int idx = Random.Range(0, count);
        if (count > 1 && night == lastExplorationWasNight && idx == lastExplorationPhrase)
        {
            idx = (idx + 1 + Random.Range(0, count - 1)) % count;
        }
        lastExplorationPhrase = idx;
        lastExplorationWasNight = night;
        return DeadweightAudioSynth.GetExplorationPhrase(night, idx);
    }

    private void UpdateExplorationPhraseRotation()
    {
        if (currentTrack != MusicTrack.CalmFishing || crossfadeProgress < 1f) return;
        AudioSource deck = activeDeckIsA ? musicDeckA : musicDeckB;
        if (deck == null) return;

        if (deck.isPlaying)
        {
            // Smoothly crossfade if day shifts to dark-night fog (or vice versa) mid-phrase
            if (IsDarkExplorationNow() != lastExplorationWasNight)
            {
                CrossfadeExplorationPalette(2.4f);
            }
            return;
        }

        if (explorationRestUntil < 0f)
        {
            explorationRestUntil = Time.unscaledTime + Random.Range(ExplorationRestMin, ExplorationRestMax);
            return;
        }
        if (Time.unscaledTime < explorationRestUntil) return;

        explorationRestUntil = -1f;
        deck.clip = PickExplorationPhrase();
        deck.loop = false;
        deck.pitch = 1f;
        deck.time = 0f;
        if (deck.clip != null) deck.Play();
    }

    private void CrossfadeExplorationPalette(float fadeSeconds)
    {
        AudioSource incoming = activeDeckIsA ? musicDeckB : musicDeckA;
        if (incoming != null && incoming.isPlaying) incoming.Stop();

        float prevActiveWeight = activeDeckIsA ? deckAWeight : deckBWeight;
        activeDeckIsA = !activeDeckIsA;
        explorationRestUntil = -1f;

        AudioClip clip = PickExplorationPhrase();
        if (incoming != null)
        {
            incoming.clip = clip;
            incoming.loop = false;
            incoming.pitch = 1f;
            if (clip != null)
            {
                incoming.time = 0f;
                incoming.volume = 0f;
                incoming.Play();
            }
        }

        outgoingStartWeight = Mathf.Max(0.01f, prevActiveWeight);
        crossfadeDuration = Mathf.Clamp(fadeSeconds, 0.4f, 4.0f);
        crossfadeProgress = 0f;
        if (activeDeckIsA)
        {
            deckAWeight = 0f;
            deckBWeight = outgoingStartWeight;
        }
        else
        {
            deckBWeight = 0f;
            deckAWeight = outgoingStartWeight;
        }
    }

    private void UpdateMusicDeckGains()
    {
        float silenceCut = ending2SilenceRemaining > 0f ? 0f : 1f;
        float trackBoost = currentTrack switch
        {
            MusicTrack.MainMenuLobby => 0.52f,
            MusicTrack.CalmFishing => 0.58f,
            MusicTrack.BossAct1 => 0.80f,
            MusicTrack.BossAct2 => 0.85f,
            MusicTrack.BossAct3 => 0.90f,
            MusicTrack.Ending1_ClearWaters => 0.68f,
            MusicTrack.Ending1_BasementKeepsakes => 0.70f,
            MusicTrack.Ending1_GraveElegy => 0.76f,
            MusicTrack.Ending2_PillsLie => 0.66f,
            MusicTrack.Ending3_Consumed => 0.56f,
            _ => 0.68f
        };
        float baseGain = EffectiveMusicBus * trackBoost * silenceCut;
        if (musicDeckA != null) musicDeckA.volume = baseGain * deckAWeight;
        if (musicDeckB != null) musicDeckB.volume = baseGain * deckBWeight;
    }

    private static void DriveAmbientBed(AudioSource src, float targetVol, float fadeUpRate, float fadeDownRate, float udt)
    {
        if (src == null || src.clip == null) return;
        if (targetVol > 0.001f)
        {
            if (!src.isPlaying)
            {
                src.volume = 0f;
                src.Play();
            }
            src.volume = Mathf.MoveTowards(src.volume, targetVol, udt * fadeUpRate);
        }
        else
        {
            if (src.isPlaying)
            {
                src.volume = Mathf.MoveTowards(src.volume, 0f, udt * fadeDownRate);
                if (src.volume <= 0.0005f)
                {
                    src.volume = 0f;
                    src.Stop();
                }
            }
            else
            {
                src.volume = 0f;
            }
        }
    }

    private void UpdateAmbienceAndHeartbeat(float udt)
    {
        bool inMenuOrLobby = DeadweightMenuLobby.Instance != null && DeadweightMenuLobby.Instance.IsMenuOrLobbyOpen;
        bool isBossFight = currentTrack == MusicTrack.BossAct1
                        || currentTrack == MusicTrack.BossAct2
                        || currentTrack == MusicTrack.BossAct3;
        bool isBackstory = currentTrack == MusicTrack.BackstoryTragedy
                        || currentTrack == MusicTrack.BackstoryLament
                        || overrideTrack == MusicTrack.BackstoryTragedy
                        || overrideTrack == MusicTrack.BackstoryLament
                        || flashbackRainActive;
        bool isEnding1Revelation = currentTrack == MusicTrack.Ending1_ClearWaters
                                || overrideTrack == MusicTrack.Ending1_ClearWaters;
        bool isEnding1Basement = currentTrack == MusicTrack.Ending1_BasementKeepsakes
                              || overrideTrack == MusicTrack.Ending1_BasementKeepsakes
                              || BasementDoor.IsAnyCutscenePlaying;
        bool isEnding1Grave = currentTrack == MusicTrack.Ending1_GraveElegy
                           || overrideTrack == MusicTrack.Ending1_GraveElegy;
        bool isEnding2 = currentTrack == MusicTrack.Ending2_PillsLie || overrideTrack == MusicTrack.Ending2_PillsLie;
        bool isEnding3 = currentTrack == MusicTrack.Ending3_Consumed || overrideTrack == MusicTrack.Ending3_Consumed;
        bool inCutsceneEnding = isBackstory || isEnding1Revelation || isEnding1Basement || isEnding1Grave || isEnding2 || isEnding3;
        bool deadSilenceNow = ending2SilenceRemaining > 0f;

        InsanityManager ins = InsanityManager.Instance;
        bool isDarkNight = !inMenuOrLobby && !isBossFight && ins != null && ins.IsQuestActive
                         && (ins.currentDay >= 3 || ins.SanityPercent < 55f);

        float sfxBus = EffectiveSfxBus;

        // Explicitly mute & stop loud daytime ocean waves during Boss Fight, Backstory Flashbacks,
        // ALL Ending 1 epilogue stages (Revelation, Walk to Cabin, Basement Keepsakes, Graveyard Finale),
        // Ending 3 cold dawn, and Ending 2 subliminal flash!
        float targetOcean = (deadSilenceNow || isBossFight || isBackstory || isEnding1Revelation || isEnding1Basement || isEnding1Grave || isEnding3) ? 0f
                          : isEnding2 ? 0.11f
                          : inMenuOrLobby ? 0.14f
                          : (isDarkNight ? 0.10f : 0.16f);

        // Night fog drone ONLY during active dark-night gameplay (explicitly off in Boss, Backstory, and all Endings!)
        float targetNight = (!deadSilenceNow && !inCutsceneEnding && !isBossFight && isDarkNight) ? 0.20f : 0f;

        // Muffled indoor cabin ambience + soft rain ONLY during Ending 1 Backstory Memory Flashback
        float targetRain = (!deadSilenceNow && isBackstory) ? 0.28f : 0f;

        // Quiet peaceful coastal breeze across all 3 Ending 1 stages (gentle on pier/grass & graveyard, softly muffled in basement)
        float targetBreeze = (!deadSilenceNow && isEnding1Grave) ? 0.18f
                           : (!deadSilenceNow && isEnding1Revelation) ? 0.14f
                           : (!deadSilenceNow && isEnding1Basement) ? 0.055f
                           : 0f;

        // Haunting cold dawn soundscape (15%-20% SFX volume: slow cold black water lapping pilings + faint hollow dawn wind)
        float targetColdDawn = (!deadSilenceNow && isEnding3) ? 0.17f : 0f;

        DriveAmbientBed(ambDayOceanSource, targetOcean * sfxBus, 0.55f, (deadSilenceNow || isBackstory || isBossFight || isEnding3) ? 3.5f : 1.4f, udt);
        DriveAmbientBed(ambNightFogSource, targetNight * sfxBus, 0.35f, 2.2f, udt);
        DriveAmbientBed(ambNightRainSource, targetRain * sfxBus, 0.65f, 2.4f, udt);
        DriveAmbientBed(ambCoastalBreezeSource, targetBreeze * sfxBus, 0.45f, 1.4f, udt);
        DriveAmbientBed(ambColdDawnSource, targetColdDawn * sfxBus, 0.45f, 1.6f, udt);

        // Lonely distant harbor buoy bell tolling softly in the fog during dusk/night gameplay OR Ending 3 cold dawn
        if (!deadSilenceNow && !isBossFight && (isDarkNight || isEnding3) && Time.unscaledTime >= nextBuoyBellTime)
        {
            nextBuoyBellTime = Time.unscaledTime + (isEnding3 ? Random.Range(5.5f, 8.5f) : Random.Range(14f, 22f));
            PlaySfx2D(SfxId.BuoyBellClang, isEnding3 ? 0.22f : 0.18f, 0.03f, 0.05f);
        }

        // Subtle creaking pier wood during Ending 3 cold dawn
        if (!deadSilenceNow && isEnding3 && Time.unscaledTime >= nextPierCreakTime)
        {
            nextPierCreakTime = Time.unscaledTime + Random.Range(5.2f, 8.8f);
            PlaySfx2D(SfxId.PierWoodCreak, 0.24f, 0.08f, 0.08f);
        }

        // Heartbeat pulse (60 -> 100 BPM scaled by low sanity or body-part dread; off in Boss/Cutscenes so boss war-drums & ending scores shine)
        float dreadIntensity = 0f;
        if (!inMenuOrLobby && !isBossFight && !inCutsceneEnding && ins != null && ins.SanityPercent < 38f && !ins.IsPeaceRestored)
        {
            dreadIntensity = Mathf.Clamp01((38f - ins.SanityPercent) / 38f);
        }
        if (!inMenuOrLobby && !isBossFight && !inCutsceneEnding && bodyPartDreadTimer > 0f)
        {
            dreadIntensity = Mathf.Max(dreadIntensity, Mathf.Clamp01(bodyPartDreadTimer / 12f) * 0.72f);
        }

        if (heartbeatSource != null)
        {
            float targetHbVol = dreadIntensity * 0.50f * sfxBus;
            heartbeatSource.volume = Mathf.MoveTowards(heartbeatSource.volume, targetHbVol, udt * 0.65f);
            heartbeatSource.pitch = Mathf.Lerp(1.0f, 1.67f, dreadIntensity);
        }
    }

    private void UpdateBoatEngineAndWake(float dt)
    {
        BoatController boat = BoatController.ActiveBoat;
        float sfxBus = EffectiveSfxBus;
        bool suppressForCutscene = currentTrack == MusicTrack.Ending3_Consumed
                                || overrideTrack == MusicTrack.Ending3_Consumed
                                || currentTrack == MusicTrack.BackstoryTragedy
                                || currentTrack == MusicTrack.BackstoryLament
                                || (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying);
        if (suppressForCutscene || boat == null || !boat.gameObject.activeInHierarchy)
        {
            if (boatEngineSource != null)
            {
                boatEngineSource.volume = Mathf.MoveTowards(boatEngineSource.volume, 0f, dt * 3.5f);
                if (boatEngineSource.volume <= 0.001f && boatEngineSource.isPlaying) boatEngineSource.Stop();
            }
            if (boatWakeSource != null)
            {
                boatWakeSource.volume = Mathf.MoveTowards(boatWakeSource.volume, 0f, dt * 3.5f);
                if (boatWakeSource.volume <= 0.001f && boatWakeSource.isPlaying) boatWakeSource.Stop();
            }
            return;
        }
        if (boatEngineSource != null && !boatEngineSource.isPlaying && boatEngineSource.clip != null) boatEngineSource.Play();
        if (boatWakeSource != null && !boatWakeSource.isPlaying && boatWakeSource.clip != null) boatWakeSource.Play();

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
                bool inEnding1Peace = InsanityManager.Instance != null && InsanityManager.Instance.IsPeaceRestored;
                bool inBasementConcrete = pos.y < -0.55f;
                bool onWood = !inBasementConcrete && ((Mathf.Abs(pos.x) < 2.8f && pos.z > 5.4f)
                           || (CabinNavigationGrid.HasValidGrid && CabinNavigationGrid.IsPositionInsideCabinFootprint(pos, 0.45f)));
                bool inGraveyardEarth = !inBasementConcrete && !onWood && pos.x < -7.5f && pos.z < -4.0f;

                SfxId stepSfx;
                float vol;
                if (inBasementConcrete)
                {
                    stepSfx = SfxId.FootstepConcrete;
                    vol = inEnding1Peace ? 0.23f : 0.34f;
                }
                else if (onWood)
                {
                    stepSfx = SfxId.FootstepWood;
                    vol = inEnding1Peace ? 0.24f : 0.34f;
                }
                else if (inGraveyardEarth)
                {
                    stepSfx = SfxId.FootstepGraveEarth;
                    vol = inEnding1Peace ? 0.22f : 0.28f;
                }
                else
                {
                    // Soft island grass footsteps when walking across the island toward the cabin
                    stepSfx = inEnding1Peace ? SfxId.FootstepGrass : SfxId.FootstepGround;
                    vol = inEnding1Peace ? 0.22f : 0.28f;
                }
                PlaySfx3D(stepSfx, pos, vol, 0.07f, 0.08f, 16f);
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
    /// Plays expressive animal-crossing/indie-horror style spoken syllable/babble SFX uniquely pitched
    /// & timbered per NPC character during dialogue typewriter reveals:
    /// Foreman Vance & Rusty Pete = deep gruff rumble, Barnaby = warm mid-tone,
    /// Sister Mara & Wife = soft gentle voice, Boy = youthful tone.
    /// </summary>
    public void PlayNpcVoiceBlip(string speakerName, float volumeScale = 1f, bool subtleCutsceneMode = false)
    {
        AudioSource src = npcVoiceSource != null ? npcVoiceSource : uiSource;
        if (src == null) return;
        float now = Time.unscaledTime;
        if (now < nextNpcVoiceTime) return;
        nextNpcVoiceTime = now + (subtleCutsceneMode ? 0.145f : 0.085f);

        string key = (speakerName ?? "").ToUpperInvariant();
        SfxId voiceId = SfxId.NpcVoiceWarm;
        float basePitch = 1.00f;
        if (key.Contains("VANCE") || key.Contains("FOREMAN"))
        {
            voiceId = SfxId.NpcVoiceGruff;
            basePitch = 0.90f;
        }
        else if (key.Contains("PETE") || key.Contains("GUNSMITH"))
        {
            voiceId = SfxId.NpcVoiceGruff;
            basePitch = 1.02f;
        }
        else if (key.Contains("BARNABY") || key.Contains("SHOP"))
        {
            voiceId = SfxId.NpcVoiceWarm;
            basePitch = 1.02f;
        }
        else if (key.Contains("FISHERMAN") || key.Contains("YOU"))
        {
            voiceId = SfxId.NpcVoiceWarm;
            basePitch = 0.90f;
        }
        else if (key.Contains("MARA") || key.Contains("SISTER"))
        {
            voiceId = SfxId.NpcVoiceGentle;
            basePitch = 0.96f;
        }
        else if (key.Contains("WIFE") || key.Contains("ECHO") || key.Contains("MOTHER"))
        {
            voiceId = SfxId.NpcVoiceGentle;
            basePitch = subtleCutsceneMode ? 0.95f : 1.00f;
        }
        else if (key.Contains("BOY") || key.Contains("CHILD"))
        {
            voiceId = SfxId.NpcVoiceYouth;
            basePitch = 1.02f;
        }

        AudioClip clip = ResolveSfxClip(voiceId);
        if (clip == null) return;

        float baseGain = subtleCutsceneMode ? 0.24f : 0.38f;
        float gain = Mathf.Clamp01(baseGain * volumeScale) * EffectiveUiBus;
        if (gain > 0.001f)
        {
            float pitchJitter = subtleCutsceneMode ? 0.045f : 0.075f;
            src.pitch = basePitch + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, gain);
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
            nextDialogueTickTime = now + 0.085f;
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
                // 75% reduced volume + ultra-faint muted paper tap so it never drowns out warped music box or glitch SFX
                baseVol = 0.022f;
                pitch = 0.94f + Random.Range(-0.06f, 0.06f);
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
            case SfxId.CommonCatchPop:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CommonCatchPop", DeadweightAudioSynth.BuildCommonCatchPop);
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
            case SfxId.JumpscareHorrorSlam:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_JumpscareHorrorSlam", DeadweightAudioSynth.BuildJumpscareHorrorSlam);
            case SfxId.LeviathanJawCrunch:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_LeviathanJawCrunch", DeadweightAudioSynth.BuildLeviathanJawCrunch);
            case SfxId.FootstepWood:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepWood", () => DeadweightAudioSynth.BuildFootstep(true));
            case SfxId.FootstepGround:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepGround", () => DeadweightAudioSynth.BuildFootstep(false));
            case SfxId.FootstepGrass:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepGrass", DeadweightAudioSynth.BuildFootstepGrass);
            case SfxId.FootstepConcrete:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepConcrete", DeadweightAudioSynth.BuildFootstepConcrete);
            case SfxId.FootstepGraveEarth:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FootstepGraveEarth", DeadweightAudioSynth.BuildFootstepGraveEarth);
            case SfxId.BuoyBellClang:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BuoyBellClang", DeadweightAudioSynth.BuildBuoyBellClang);
            case SfxId.PierWoodCreak:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PierWoodCreak", DeadweightAudioSynth.BuildPierWoodCreak);
            case SfxId.CoolerPickup:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CoolerPickup", () => DeadweightAudioSynth.BuildCoolerSfx(true));
            case SfxId.CoolerDrop:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_CoolerDrop", () => DeadweightAudioSynth.BuildCoolerSfx(false));
            case SfxId.PillSwallow:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PillSwallow", DeadweightAudioSynth.BuildSanityPillSwallow);
            case SfxId.PillBottleRattle:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PillBottleRattle", DeadweightAudioSynth.BuildPillBottleRattle);
            case SfxId.PillUnlockShimmer:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_PillUnlockShimmer", DeadweightAudioSynth.BuildPillUnlockShimmer);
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
            case SfxId.BossBreachScream:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossBreachScream", DeadweightAudioSynth.BuildBossBreachScream);
            case SfxId.BossAttackWail:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossAttackWail", DeadweightAudioSynth.BuildBossAttackWail);
            case SfxId.BossPainShriek:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_BossPainShriek", DeadweightAudioSynth.BuildBossPainShriek);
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
            case SfxId.Ending2GlitchBurst:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending2GlitchBurst", DeadweightAudioSynth.BuildEnding2GlitchBurst);
            case SfxId.Ending2SnapBackScreech:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending2SnapBackScreech", DeadweightAudioSynth.BuildEnding2SnapBackScreech);
            case SfxId.FlashbackDoorBreach:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FlashbackDoorBreach", DeadweightAudioSynth.BuildFlashbackDoorBreach);
            case SfxId.FlashbackGunshot:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_FlashbackGunshot", DeadweightAudioSynth.BuildFlashbackGunshot);
            case SfxId.Ending3BoyNote:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3BoyNote", DeadweightAudioSynth.BuildEnding3BoyNote);
            case SfxId.Ending3UnderwaterPlunge:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3UnderwaterPlunge", DeadweightAudioSynth.BuildEnding3UnderwaterPlunge);
            case SfxId.Ending3PierThud:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3PierThud", DeadweightAudioSynth.BuildEnding3PierThud);
            case SfxId.Ending3DeckStringSwell:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3DeckStringSwell", DeadweightAudioSynth.BuildEnding3DeckStringSwell);
            case SfxId.Ending3Whisper:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_Ending3Whisper", DeadweightAudioSynth.BuildEnding3Whisper);
            case SfxId.NpcVoiceBlip:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceBlip", DeadweightAudioSynth.BuildNpcVoiceBlip);
            case SfxId.NpcVoiceGruff:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceGruff", () => DeadweightAudioSynth.BuildNpcVoiceProfile(0));
            case SfxId.NpcVoiceWarm:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceWarm", () => DeadweightAudioSynth.BuildNpcVoiceProfile(1));
            case SfxId.NpcVoiceGentle:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceGentle", () => DeadweightAudioSynth.BuildNpcVoiceProfile(2));
            case SfxId.NpcVoiceYouth:
                return DeadweightAudioSynth.GetOrBuildClip("Sfx_NpcVoiceYouth", () => DeadweightAudioSynth.BuildNpcVoiceProfile(3));
            default:
                return null;
        }
    }
}
