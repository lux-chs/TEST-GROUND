using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 100% copyright-free procedural PCM DSP synthesizer for Deadweight / Blackwater Harbor.
/// Synthesizes adaptive music loops, ambient ocean/night beds, boat engine, gameplay/combat/boss SFX,
/// and tactile UI sounds in real time with soft-clipping limiting and zero external dependencies.
/// Also checks Resources/Audio/&lt;key&gt; first so optional local CC0 .ogg/.mp3/.wav files cleanly override any clip.
/// </summary>
public static class DeadweightAudioSynth
{
    public const int SampleRate = 22050;
    private static readonly Dictionary<string, AudioClip> ClipCache = new Dictionary<string, AudioClip>(64);

    public static AudioClip GetOrBuildClip(string key, Func<AudioClip> builder)
    {
        if (ClipCache.TryGetValue(key, out AudioClip cached) && cached != null)
        {
            return cached;
        }

        // Optional local CC0 override: place any .ogg/.mp3/.wav in Assets/Resources/Audio/<key>
        AudioClip overrideClip = Resources.Load<AudioClip>("Audio/" + key);
        if (overrideClip != null)
        {
            ClipCache[key] = overrideClip;
            return overrideClip;
        }

        AudioClip built = builder != null ? builder() : null;
        if (built != null)
        {
            ClipCache[key] = built;
        }
        return built;
    }

    private static AudioClip CreateMonoClip(string name, float[] data, bool applyLimiter = true)
    {
        if (applyLimiter)
        {
            ApplySoftLimiter(data, 0.92f);
        }
        AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static void ApplySoftLimiter(float[] samples, float targetPeak)
    {
        float peak = 0.0001f;
        for (int i = 0; i < samples.Length; i++)
        {
            float a = Mathf.Abs(samples[i]);
            if (a > peak) peak = a;
        }
        // Normalize BOTH quiet beds (ocean waves, melodies) and loud transients cleanly to targetPeak
        float norm = Mathf.Min(14f, targetPeak / peak);
        for (int i = 0; i < samples.Length; i++)
        {
            float x = samples[i] * norm;
            // Smooth tanh soft-knee saturation prevents digital clipping
            samples[i] = (float)Math.Tanh(x * 1.15f) * 0.92f;
        }
    }

    private static void ApplyLoopCrossfade(float[] samples, int fadeSamples)
    {
        int n = samples.Length;
        fadeSamples = Mathf.Clamp(fadeSamples, 32, n / 6);
        for (int i = 0; i < fadeSamples; i++)
        {
            float u = i / (float)fadeSamples;
            int tailIdx = n - fadeSamples + i;
            float blended = samples[i] * u + samples[tailIdx] * (1f - u);
            samples[i] = blended;
            samples[tailIdx] = blended;
        }
    }

    private static float MidiToFreq(float midi) => 440f * Mathf.Pow(2f, (midi - 69f) / 12f);

    private static void AddPluckedNote(float[] buf, float startSec, float durSec, float freq, float amp, float brightness = 0.45f)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        float alpha = Mathf.Clamp(brightness * 0.35f, 0.04f, 0.45f);
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.012f);
            float decay = Mathf.Exp(-t * (2.2f / Mathf.Max(0.25f, durSec)));
            float raw = Mathf.Sin(2f * Mathf.PI * freq * t)
                      + 0.42f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * Mathf.Exp(-t * 3.5f)
                      + 0.18f * Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * Mathf.Exp(-t * 6.0f);
            lp += (raw - lp) * alpha;
            buf[idx] += lp * attack * decay * amp;
        }
    }

    private static void AddPianoNote(float[] buf, float startSec, float durSec, float freq, float amp)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.008f);
            float env = Mathf.Exp(-t * (2.6f / Mathf.Max(0.4f, durSec)));
            float s = Mathf.Sin(2f * Mathf.PI * freq * t)
                    + 0.38f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * Mathf.Exp(-t * 2.2f)
                    + 0.16f * Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * Mathf.Exp(-t * 4.5f)
                    + 0.07f * Mathf.Sin(2f * Mathf.PI * freq * 4f * t) * Mathf.Exp(-t * 7.5f);
            buf[idx] += s * attack * env * amp;
        }
    }

    private static void AddMusicBoxNote(float[] buf, float startSec, float durSec, float freq, float amp, float detune = 1.003f)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.003f);
            float env = Mathf.Exp(-t * 2.8f);
            float bell = Mathf.Sin(2f * Mathf.PI * freq * t)
                       + 0.32f * Mathf.Sin(2f * Mathf.PI * freq * 2.756f * t) * Mathf.Exp(-t * 5.2f)
                       + 0.18f * Mathf.Sin(2f * Mathf.PI * freq * detune * t);
            buf[idx] += bell * attack * env * amp;
        }
    }

    private static void AddDrumHit(float[] buf, float startSec, float baseFreq, float amp, float decayRate, System.Random rng, float noiseMix = 0.28f)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(0.42f * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float freq = Mathf.Lerp(baseFreq * 2.2f, baseFreq, Mathf.Clamp01(t * 14f));
            float body = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * decayRate);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (white - lp) * 0.25f;
            float impact = lp * Mathf.Exp(-t * (decayRate * 2.1f)) * noiseMix;
            buf[idx] += (body + impact) * amp;
        }
    }

    // =========================================================================
    // 1. ADAPTIVE MUSIC LOOPS
    // =========================================================================

    /// <summary>
    /// Main Menu & Lobby Theme: Haunting dark-coastal piano, warm low cello swells,
    /// delicate distant harbor bell resonance, and melancholic D-minor progression (~62 BPM).
    /// </summary>
    public static AudioClip BuildMusicMainMenuLobby()
    {
        float beat = 60f / 62f; // 62 BPM
        float dur = beat * 16f; // ~15.48s seamless loop
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Rich dark coastal cello & warm pad drone (D2 -> Bb1 -> G1 -> A1 across 4 bars)
        float[] rootMidi = { 38f, 34f, 31f, 33f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / (4f * beat)), 0, 3);
            float barLocalT = t - bar * 4f * beat;
            float barEnv = Mathf.Sin(Mathf.Clamp01(barLocalT / (4f * beat)) * Mathf.PI);
            float rootF = MidiToFreq(rootMidi[bar]);
            float fifthF = MidiToFreq(rootMidi[bar] + 7f);

            float cello = (Mathf.Sin(2f * Mathf.PI * rootF * t) * 0.55f
                         + Mathf.Sin(2f * Mathf.PI * rootF * 2f * t) * 0.24f
                         + Mathf.Sin(2f * Mathf.PI * fifthF * t) * 0.22f) * (0.45f + 0.55f * barEnv) * 0.28f;
            buf[i] += cello;
        }

        // Haunting solo coastal piano arpeggios & melody (Dm -> Bbmaj7 -> Gm7 -> Asus4/A)
        int[][] chords =
        {
            new[] { 50, 57, 62, 65 },
            new[] { 46, 53, 57, 62 },
            new[] { 43, 50, 53, 58 },
            new[] { 45, 52, 57, 61 }
        };
        for (int bar = 0; bar < 4; bar++)
        {
            float b0 = bar * 4f * beat;
            for (int k = 0; k < chords[bar].Length; k++)
            {
                AddPianoNote(buf, b0 + k * (beat * 0.85f), beat * 3.1f, MidiToFreq(chords[bar][k]), 0.22f);
            }
        }

        // Memorable sparse high-register melancholic melody + distant harbor bell shimmer
        float[] melBeats = { 0.5f, 2.5f, 4.5f, 6.5f, 8.5f, 10.0f, 11.5f, 12.5f, 14.25f };
        int[] melNotes = { 69, 65, 62, 69, 67, 65, 62, 64, 61 };
        for (int m = 0; m < melBeats.Length; m++)
        {
            AddPianoNote(buf, melBeats[m] * beat, beat * 2.4f, MidiToFreq(melNotes[m]), 0.24f);
            if (m % 3 == 0)
            {
                AddMusicBoxNote(buf, melBeats[m] * beat + 0.06f, beat * 2.6f, MidiToFreq(melNotes[m] + 12), 0.085f, 1.003f);
            }
        }

        // Soft distant harbor foghorn sigh around bar 3 (low resonant brass fifth)
        int hornStart = Mathf.RoundToInt(8.2f * beat * SampleRate);
        int hornLen = Mathf.RoundToInt(3.2f * SampleRate);
        for (int i = 0; i < hornLen; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 3.2f;
            float env = Mathf.Sin(u * Mathf.PI) * 0.11f;
            float horn = Mathf.Sin(2f * Mathf.PI * 110f * t)
                       + 0.45f * Mathf.Sin(2f * Mathf.PI * 164.8f * t)
                       + 0.22f * Mathf.Sin(2f * Mathf.PI * 220f * t);
            buf[(hornStart + i) % n] += horn * env;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_MainMenuLobby", buf);
    }

    /// <summary>Calm Fishing & Open Water: gentle sparse acoustic/water-harp motif (68 BPM, zero baked ocean noise).</summary>
    public static AudioClip BuildMusicCalmFishing()
    {
        float beat = 60f / 68f; // 68 BPM
        float dur = beat * 16f; // 16-beat loop (~14.12s)
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Gentle warm harmonic pad underneath (D2 + A2 + F3 very soft)
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * t / dur);
            float pad = Mathf.Sin(2f * Mathf.PI * MidiToFreq(38) * t) * 0.08f
                      + Mathf.Sin(2f * Mathf.PI * MidiToFreq(45) * t) * 0.055f
                      + Mathf.Sin(2f * Mathf.PI * MidiToFreq(53) * t) * 0.032f;
            buf[i] += pad * swell;
        }

        // Sparse melancholic Dorian acoustic/water-harp plucks
        float[] beats = { 0f, 1.5f, 3f, 4f, 6f, 7.5f, 8f, 9.5f, 11f, 12f, 13.5f, 14.5f };
        int[] midiNotes = { 50, 57, 60, 57, 53, 57, 62, 60, 57, 55, 57, 52 };
        for (int k = 0; k < beats.Length; k++)
        {
            AddPluckedNote(buf, beats[k] * beat, beat * 2.3f, MidiToFreq(midiNotes[k]), 0.19f, 0.42f);
        }
        // Soft bass roots on bars 1, 2, 3, 4
        AddPluckedNote(buf, 0f * beat, beat * 3.8f, MidiToFreq(38), 0.16f, 0.22f);
        AddPluckedNote(buf, 4f * beat, beat * 3.8f, MidiToFreq(41), 0.15f, 0.22f);
        AddPluckedNote(buf, 8f * beat, beat * 3.8f, MidiToFreq(43), 0.15f, 0.22f);
        AddPluckedNote(buf, 12f * beat, beat * 3.8f, MidiToFreq(45), 0.14f, 0.22f);

        ApplyLoopCrossfade(buf, SampleRate / 3);
        return CreateMonoClip("Music_CalmFishing", buf);
    }

    /// <summary>Psychological Dread / Body Part Catch: detuned bending cello drones, whisper textures, erratic music-box.</summary>
    public static AudioClip BuildMusicDreadHorror()
    {
        float dur = 12.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(1013);
        float lpNoise = 0f;
        float bpNoise = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            // Slowly bending minor-second dissonant cello drones (D1 & Eb1)
            float bend = Mathf.Sin(2f * Mathf.PI * t / dur) * 2.4f;
            float f1 = 41.2f + bend * 0.4f;
            float f2 = 43.65f - bend * 0.55f;
            float f3 = 87.3f + Mathf.Sin(2f * Mathf.PI * 2f * t / dur) * 1.8f;

            float drone = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.22f
                        + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.19f
                        + Mathf.Sin(2f * Mathf.PI * f3 * t) * 0.08f
                        + Mathf.Sin(2f * Mathf.PI * (f2 * 3.01f) * t) * 0.04f;

            // Faint reversed-like breath/whisper texture (bandpass filtered modulated noise)
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lpNoise += (w - lpNoise) * 0.16f;
            bpNoise += (lpNoise - bpNoise) * 0.05f;
            float whisperBand = lpNoise - bpNoise;
            float whisperSwell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (t / 3.0f - 0.25f)), 3f);

            buf[i] += drone + whisperBand * whisperSwell * 0.16f;
        }

        // Sparse erratic high-pitched detuned music-box notes
        float[] times = { 0.8f, 2.9f, 5.4f, 6.2f, 8.7f, 10.6f };
        float[] notes = { 74f, 75f, 81f, 74.3f, 80f, 73.7f };
        for (int k = 0; k < times.Length; k++)
        {
            AddMusicBoxNote(buf, times[k], 2.4f, MidiToFreq(notes[k]), 0.11f, 1.012f);
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_DreadHorror", buf);
    }

    /// <summary>Boss Fight Acts I–III: terrifying pounding war drums, aggressive distorted bass/cello ostinato, dissonant horror strings & ghost shrieks.</summary>
    public static AudioClip BuildMusicBossAct(int act)
    {
        float bpm = act >= 3 ? 148f : (act == 2 ? 132f : 116f);
        float beat = 60f / bpm;
        int totalBeats = 16;
        float dur = beat * totalBeats;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(2000 + act * 77);

        // Aggressive driving 8th-note distorted cello & sub-bass ostinato (D Phrygian / tritone horror)
        int[] ostinato = act >= 3
            ? new[] { 38, 39, 38, 44, 38, 39, 45, 44 }
            : (act == 2
                ? new[] { 38, 38, 39, 44, 38, 41, 39, 38 }
                : new[] { 38, 38, 41, 38, 44, 38, 39, 38 });

        int steps = totalBeats * 2;
        for (int s = 0; s < steps; s++)
        {
            float st = s * (beat * 0.5f);
            float f = MidiToFreq(ostinato[s % ostinato.Length]);
            int start = Mathf.RoundToInt(st * SampleRate);
            int len = Mathf.RoundToInt(beat * 0.48f * SampleRate);
            float accent = (s % 4 == 0) ? 1.25f : 0.88f;
            for (int i = 0; i < len; i++)
            {
                int idx = (start + i) % n;
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 4.4f);
                float raw = Mathf.Sin(2f * Mathf.PI * f * t)
                          + 0.65f * Mathf.Sin(2f * Mathf.PI * f * 2f * t)
                          + 0.40f * Mathf.Sin(2f * Mathf.PI * f * 3f * t)
                          + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 4f * t);
                float gritty = (float)System.Math.Tanh(raw * (act >= 3 ? 1.85f : 1.45f));
                buf[idx] += gritty * env * accent * (act >= 3 ? 0.34f : 0.28f);
            }
        }

        // Heavy cinematic war-drums + terrifying metallic anvil/slams
        for (int b = 0; b < totalBeats; b++)
        {
            float bt = b * beat;
            // Big low war-drum stomp on every downbeat + driving syncopation
            AddDrumHit(buf, bt, (b % 4 == 0) ? 46f : 56f, (b % 4 == 0) ? 0.54f : 0.38f, 8.2f, rng, 0.42f);
            if (b % 2 == 1)
            {
                // Sharp metallic horror snare/anvil slam
                AddDrumHit(buf, bt, 148f, act >= 2 ? 0.34f : 0.24f, 16f, rng, 0.62f);
            }
            if (act >= 2)
            {
                AddDrumHit(buf, bt + beat * 0.5f, 76f, 0.28f, 13f, rng, 0.48f);
            }
            if (act >= 3)
            {
                AddDrumHit(buf, bt + beat * 0.25f, 92f, 0.22f, 18f, rng, 0.55f);
                AddDrumHit(buf, bt + beat * 0.75f, 64f, 0.26f, 15f, rng, 0.52f);
            }
        }

        // Screeching horror violin/string cluster stabs on dramatic bars (unmistakably tense & scary!)
        float[] stabBeats = act >= 3 ? new[] { 0f, 3.5f, 6f, 8f, 11.5f, 14f } : new[] { 0f, 6f, 8f, 14f };
        for (int k = 0; k < stabBeats.Length; k++)
        {
            int start = Mathf.RoundToInt(stabBeats[k] * beat * SampleRate);
            int len = Mathf.RoundToInt(beat * (act >= 3 ? 1.8f : 2.2f) * SampleRate);
            float baseMidi = (k % 2 == 0) ? 74f : 75f; // D5 / Eb5 clash
            for (int i = 0; i < len; i++)
            {
                int idx = (start + i) % n;
                float t = i / (float)SampleRate;
                float u = t / (len / (float)SampleRate);
                float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 1.4f);
                float bend = Mathf.Sin(t * 28f) * (act >= 2 ? 14f : 8f);
                float fA = MidiToFreq(baseMidi) + bend;
                float fB = MidiToFreq(baseMidi + 1.0f) - bend * 0.7f; // Minor-2nd screech
                float fC = MidiToFreq(baseMidi + 6.0f);               // Tritone horror edge
                float screech = (Mathf.Sin(2f * Mathf.PI * fA * t) * 0.36f
                               + Mathf.Sin(2f * Mathf.PI * fB * t) * 0.34f
                               + Mathf.Sin(2f * Mathf.PI * fC * t) * 0.22f) * env * (act >= 3 ? 0.22f : 0.16f);
                buf[idx] += screech;
            }
        }

        // Sub-bass dread rumble + eerie spectral wail sweeps across all acts (escalating Act I -> II -> III)
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float subPulse = Mathf.Sin(2f * Mathf.PI * 36.7f * t) * (0.16f + 0.09f * Mathf.Sin(2f * Mathf.PI * t / (beat * 2f)));
            float swell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (t / (beat * 8f))), 2f);
            float wailFreq = (act >= 3 ? 740f : 560f) + Mathf.Sin(t * 2.4f) * 65f;
            float ghostWail = (Mathf.Sin(2f * Mathf.PI * wailFreq * t) * 0.055f
                             + Mathf.Sin(2f * Mathf.PI * (wailFreq * 1.498f) * t) * 0.032f) * swell;

            float extra = 0f;
            if (act >= 2)
            {
                float brass = (Mathf.Sin(2f * Mathf.PI * MidiToFreq(50) * t) * 0.15f
                             + Mathf.Sin(2f * Mathf.PI * MidiToFreq(51) * t) * 0.13f
                             + Mathf.Sin(2f * Mathf.PI * MidiToFreq(56) * t) * 0.12f) * swell;
                extra += brass;
            }
            if (act >= 3)
            {
                float tremor = Mathf.Sin(2f * Mathf.PI * 32.7f * t) * (0.14f + 0.10f * Mathf.Sin(t * 18f));
                float shriek = Mathf.Sin(2f * Mathf.PI * (MidiToFreq(81.5f) + Mathf.Sin(t * 11f) * 18f) * t) * 0.065f
                             * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / (beat * 4f)));
                extra += tremor + shriek;
            }
            buf[i] += subPulse + ghostWail + extra;
        }

        ApplyLoopCrossfade(buf, SampleRate / 4);
        return CreateMonoClip($"Music_BossAct{act}", buf);
    }

    /// <summary>Ending 1 Cabin Backstory Flashback: dark tragic brooding low strings, cold dread pulse & mournful cello (ZERO piano).</summary>
    public static AudioClip BuildMusicBackstoryTragedy()
    {
        float dur = 16.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Dark tragic progression: Dm -> Bbm/D -> Gm -> A7b9 (pure brooding bowed strings, zero piano!)
        float[] bassNotes = { 38f, 34f, 31f, 33f };
        float[] leadNotes = { 57f, 56f, 55f, 52f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / 4.0f), 0, 3);
            float localT = t - bar * 4.0f;
            float swell = Mathf.Sin(Mathf.Clamp01(localT / 4.0f) * Mathf.PI);
            float fBass = MidiToFreq(bassNotes[bar]);
            float fLead = MidiToFreq(leadNotes[bar]) + Mathf.Sin(t * 4.2f) * 0.9f;
            float fMinor = MidiToFreq(bassNotes[bar] + 15f);

            float cello = (Mathf.Sin(2f * Mathf.PI * fBass * t) * 0.55f
                         + Mathf.Sin(2f * Mathf.PI * fBass * 2f * t) * 0.28f
                         + Mathf.Sin(2f * Mathf.PI * fBass * 3f * t) * 0.12f) * (0.45f + 0.55f * swell) * 0.34f;
            float viola = (Mathf.Sin(2f * Mathf.PI * fLead * t) * 0.45f
                         + Mathf.Sin(2f * Mathf.PI * fMinor * t) * 0.25f) * swell * 0.22f;
            // Slow heavy ominous heart-throb pulse underneath (every 2s)
            float beatT = t % 2.0f;
            float throb = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(64f, 32f, Mathf.Clamp01(beatT * 4f)) * beatT)
                        * Mathf.Exp(-beatT * 8f) * 0.26f;

            buf[i] = cello + viola + throb;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_BackstoryTragedy", buf);
    }

    /// <summary>Ending 1 Basement Keepsakes & Graveyard Farewell: deeply moving solo cello elegy, warm organ pad & delicate harp harmonics.</summary>
    public static AudioClip BuildMusicEnding1GraveElegy()
    {
        float beat = 60f / 54f; // Slow reverent 54 BPM
        float dur = beat * 16f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Warm bittersweet hymn progression: Gm -> EbMaj7 -> Cm7 -> Dsus4 -> D
        float[] roots = { 43f, 39f, 36f, 38f };
        float[] thirds = { 58f, 55f, 51f, 54f };
        float[] celloMel = { 62f, 63f, 62f, 58f, 60f, 58f, 55f, 57f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / (4f * beat)), 0, 3);
            float localT = t - bar * 4f * beat;
            float padEnv = 0.55f + 0.45f * Mathf.Sin(Mathf.Clamp01(localT / (4f * beat)) * Mathf.PI);

            float fR = MidiToFreq(roots[bar]);
            float fT = MidiToFreq(thirds[bar]);
            float organPad = (Mathf.Sin(2f * Mathf.PI * fR * t) * 0.42f
                            + Mathf.Sin(2f * Mathf.PI * fR * 2f * t) * 0.18f
                            + Mathf.Sin(2f * Mathf.PI * fT * t) * 0.22f) * padEnv * 0.24f;

            int melIdx = Mathf.Clamp((int)(t / (2f * beat)), 0, celloMel.Length - 1);
            float melLocal = t - melIdx * 2f * beat;
            float melEnv = Mathf.Sin(Mathf.Clamp01(melLocal / (2f * beat)) * Mathf.PI);
            float fMel = MidiToFreq(celloMel[melIdx]) + Mathf.Sin(t * 4.8f) * 1.1f;
            float soloCello = (Mathf.Sin(2f * Mathf.PI * fMel * t) * 0.52f
                             + Mathf.Sin(2f * Mathf.PI * fMel * 2f * t) * 0.22f
                             + Mathf.Sin(2f * Mathf.PI * fMel * 3f * t) * 0.08f) * melEnv * 0.28f;

            buf[i] += organPad + soloCello;
        }

        // Delicate high harp plucks (distinct from Revelation's solo piano)
        float[] harpBeats = { 0f, 2f, 4f, 6f, 8f, 10f, 12f, 14f };
        int[] harpNotes = { 67, 74, 70, 74, 67, 72, 69, 74 };
        for (int k = 0; k < harpBeats.Length; k++)
        {
            AddPluckedNote(buf, harpBeats[k] * beat, beat * 2.8f, MidiToFreq(harpNotes[k]), 0.13f, 0.55f);
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_Ending1_GraveElegy", buf);
    }

    /// <summary>Ending 1 (Clear Waters): Emotional solo piano & delicate music-box in warm major/relative-minor.</summary>
    public static AudioClip BuildMusicEnding1ClearWaters()
    {
        float beat = 60f / 64f;
        float dur = beat * 16f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Warm chordal piano progression: Fmaj7 -> C -> Dm7 -> Bbmaj7
        int[][] chords =
        {
            new[] { 41, 53, 57, 60, 64 },
            new[] { 48, 55, 60, 64 },
            new[] { 50, 57, 60, 65 },
            new[] { 46, 53, 58, 62 }
        };
        for (int bar = 0; bar < 4; bar++)
        {
            float barStart = bar * 4f * beat;
            for (int c = 0; c < chords[bar].Length; c++)
            {
                AddPianoNote(buf, barStart + c * 0.08f, beat * 3.9f, MidiToFreq(chords[bar][c]), 0.14f);
            }
        }

        // Delicate solo melody + music-box sparkle
        float[] melBeats = { 0.5f, 2f, 3f, 4.5f, 6f, 7f, 8.5f, 10f, 11.5f, 12.5f, 14f };
        int[] melNotes = { 69, 67, 65, 64, 67, 72, 69, 65, 64, 62, 65 };
        for (int k = 0; k < melBeats.Length; k++)
        {
            AddPianoNote(buf, melBeats[k] * beat, beat * 1.9f, MidiToFreq(melNotes[k]), 0.17f);
            if (k % 2 == 0)
            {
                AddMusicBoxNote(buf, melBeats[k] * beat + 0.04f, beat * 2.0f, MidiToFreq(melNotes[k] + 12), 0.075f, 1.001f);
            }
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_Ending1_ClearWaters", buf);
    }

    /// <summary>Ending 2 (The Pill's Lie): Corrupted, glitchy fake-happy sunlit melody with tape detune drift, digital stutters & creeping dark undertone.</summary>
    public static AudioClip BuildMusicEnding2PillsLie()
    {
        float beat = 60f / 96f;
        float dur = beat * 16f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(2291);

        // Brittle, slightly uncanny fake-happy melody that drifts subtly flat/sharp like a corrupted memory tape
        float[] arp =
        {
            60f, 64f, 67f, 72f, 67f, 64f, 67f, 71.75f,
            55f, 59f, 62f, 67f, 62f, 58.8f, 62f, 66.6f,
            57f, 60f, 64f, 69f, 64f, 60.25f, 63.7f, 68.5f,
            53f, 57f, 60f, 65f, 59.6f, 56.7f, 60f, 64.4f
        };
        for (int i = 0; i < arp.Length; i++)
        {
            // Alternate brittle detuned music-box & warped plucks so the "happy" veil feels artificial
            float drift = Mathf.Sin(i * 0.7f) * 0.16f;
            float f = MidiToFreq(arp[i] + drift);
            AddMusicBoxNote(buf, i * (beat * 0.5f), beat * 1.15f, f, 0.16f, 1.014f);
            AddPluckedNote(buf, i * (beat * 0.5f), beat * 0.95f, f * 0.5f, 0.11f, 0.55f);
        }

        // Sinister dissonant sub-bass corruption hiding underneath the fake sunlit surface
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float dreadSwell = 0.45f + 0.55f * Mathf.Sin(2f * Mathf.PI * t / (dur * 0.5f));
            float darkSub = (Mathf.Sin(2f * Mathf.PI * 46.25f * t) * 0.15f
                           + Mathf.Sin(2f * Mathf.PI * 49.00f * t) * 0.12f) * dreadSwell;
            buf[i] += darkSub;
        }

        // Corrupted digital stutter-glitches & bit-crushed tape skips at eerie moments
        float[] glitchTimes = { 2.35f, 5.10f, 7.65f, 9.15f };
        for (int g = 0; g < glitchTimes.Length; g++)
        {
            int start = Mathf.Clamp(Mathf.RoundToInt(glitchTimes[g] * SampleRate), 0, n - 1);
            int grainLen = Mathf.RoundToInt(0.055f * SampleRate);
            int repeats = (g % 2 == 0) ? 5 : 4;
            for (int r = 0; r < repeats; r++)
            {
                int dstBase = start + r * grainLen;
                for (int j = 0; j < grainLen && dstBase + j < n; j++)
                {
                    int srcIdx = Mathf.Clamp(start + (j % Mathf.Max(1, grainLen / 2)), 0, n - 1);
                    // Bit-crush quantization + sharp static pop
                    float s = Mathf.Round(buf[srcIdx] * 6f) / 6f;
                    float click = (j < 24) ? ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.18f) : 0f;
                    buf[dstBase + j] = s * 0.95f + click;
                }
            }
        }

        ApplyLoopCrossfade(buf, SampleRate / 3);
        return CreateMonoClip("Music_Ending2_PillsLie", buf);
    }

    /// <summary>Ending 3 (Consumed by the Deep): Haunting cold abyssal tragedy — slow weeping minor strings, deep empty ocean drone, ghostly choir & lonely cold music-box.</summary>
    public static AudioClip BuildMusicEnding3Consumed()
    {
        float dur = 16.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(3033);
        float lp1 = 0f, lp2 = 0f;

        // Cold tragic abyssal chord cycle: Cm -> Abmaj7 -> Fm -> Gsus4 (deep hollow underwater sorrow)
        float[] subRoots = { 36f, 32f, 29f, 31f };
        float[] stringTop = { 55f, 56f, 53f, 55f };
        float[] stringMid = { 51f, 48f, 48f, 50f };

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / 4.0f), 0, 3);
            float localT = t - bar * 4.0f;
            float barSwell = Mathf.Sin(Mathf.Clamp01(localT / 4.0f) * Mathf.PI);

            float fSub = MidiToFreq(subRoots[bar]);
            float fMid = MidiToFreq(stringMid[bar]) + Mathf.Sin(t * 2.6f) * 0.7f;
            float fTop = MidiToFreq(stringTop[bar]) + Mathf.Sin(t * 3.1f) * 1.0f;

            // Deep empty ocean abyss drone
            float abyss = (Mathf.Sin(2f * Mathf.PI * fSub * t) * 0.45f
                         + Mathf.Sin(2f * Mathf.PI * fSub * 1.5f * t) * 0.16f) * (0.55f + 0.45f * barSwell) * 0.34f;

            // Weeping slow minor bowed strings
            float strings = (Mathf.Sin(2f * Mathf.PI * fMid * t) * 0.38f
                           + Mathf.Sin(2f * Mathf.PI * fTop * t) * 0.34f
                           + Mathf.Sin(2f * Mathf.PI * fTop * 2f * t) * 0.10f) * barSwell * 0.25f;

            // Ghostly distant choir shimmer (eerie hollow vowel formant)
            float choirSwell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (t / 8.0f - 0.15f)), 2.2f);
            float choir = (Mathf.Sin(2f * Mathf.PI * MidiToFreq(67) * t) * 0.08f
                         + Mathf.Sin(2f * Mathf.PI * MidiToFreq(68) * t) * 0.055f) * choirSwell;

            // Soft cold dawn wind texture (very subtle so music shines!)
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.06f;
            lp2 += (lp1 - lp2) * 0.025f;
            float coldAir = (lp1 - lp2) * 0.10f * (0.6f + 0.4f * barSwell);

            buf[i] = abyss + strings + choir + coldAir;
        }

        // Lonely echoing cold music-box notes (for the Boy watching the black water)
        float[] noteTimes = { 1.2f, 5.4f, 9.6f, 13.4f };
        int[] noteMidis = { 79, 75, 72, 74 };
        for (int k = 0; k < noteTimes.Length; k++)
        {
            AddMusicBoxNote(buf, noteTimes[k], 3.4f, MidiToFreq(noteMidis[k]), 0.12f, 1.005f);
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_Ending3_Consumed", buf);
    }

    // =========================================================================
    // 2. CONTINUOUS AMBIENT & VEHICLE LOOPS
    // =========================================================================

    public static AudioClip BuildAmbientOceanWaves()
    {
        // Soft, warm two-pole low-passed coastal waves + subtle distant gulls (routed strictly on SFX bus)
        float dur = 12.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4041);
        float lp1 = 0f, lp2 = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.055f;
            lp2 += (lp1 - lp2) * 0.042f;
            float wave1 = 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 6.0f), 2.0f);
            float wave2 = 0.25f + 0.75f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 4.0f + 1.3f), 2.4f);
            buf[i] = lp2 * (wave1 * 0.45f + wave2 * 0.25f);
        }

        // Soft distant gull call around t=4.6s
        int gullStart = Mathf.RoundToInt(4.6f * SampleRate);
        int gullLen = Mathf.RoundToInt(0.62f * SampleRate);
        for (int i = 0; i < gullLen; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.62f;
            float freq = Mathf.Lerp(1780f, 1180f, u * u) + Mathf.Sin(u * 16f) * 28f;
            float env = Mathf.Sin(u * Mathf.PI) * 0.016f;
            buf[(gullStart + i) % n] += Mathf.Sin(2f * Mathf.PI * freq * t) * env;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        ApplySoftLimiter(buf, 0.56f);
        return CreateMonoClip("Amb_OceanWaves", buf, applyLimiter: false);
    }

    public static AudioClip BuildAmbientNightRain()
    {
        // Gentle night rain patter for Ending 1 cabin flashback
        float dur = 6.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4099);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.24f;
            lp2 += (lp1 - lp2) * 0.08f;
            buf[i] = (lp1 - lp2) * 0.42f + lp2 * 0.28f;
        }
        ApplyLoopCrossfade(buf, SampleRate / 3);
        ApplySoftLimiter(buf, 0.48f);
        return CreateMonoClip("Amb_NightRain", buf, applyLimiter: false);
    }

    public static AudioClip BuildAmbientNightFogDrone()
    {
        float dur = 12.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4049);
        float lp = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.055f;
            float drone = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.14f
                        + Mathf.Sin(2f * Mathf.PI * 58.27f * t) * 0.11f;
            buf[i] = lp * 0.28f + drone;
        }

        // Distant buoy bell clang around t=6.5s
        int bellStart = Mathf.RoundToInt(6.5f * SampleRate);
        int bellLen = Mathf.RoundToInt(2.8f * SampleRate);
        for (int i = 0; i < bellLen; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 1.45f) * 0.14f;
            float bell = Mathf.Sin(2f * Mathf.PI * 415f * t)
                       + 0.45f * Mathf.Sin(2f * Mathf.PI * 822f * t) * Mathf.Exp(-t * 2.2f)
                       + 0.25f * Mathf.Sin(2f * Mathf.PI * 1165f * t) * Mathf.Exp(-t * 3.0f);
            buf[(bellStart + i) % n] += bell * env;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Amb_NightFogDrone", buf);
    }

    public static AudioClip BuildHeartbeatLoop()
    {
        // 1.0s loop = 60 BPM base; AudioSource.pitch scales smoothly 1.0 -> 1.67 (60 -> 100 BPM)
        int n = SampleRate;
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float b1 = Mathf.Exp(-t * 15f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(88f, 38f, Mathf.Clamp01(t * 5f)) * t);
            float t2 = Mathf.Max(0f, t - 0.24f);
            float b2 = t >= 0.24f ? Mathf.Exp(-t2 * 17f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(78f, 34f, Mathf.Clamp01(t2 * 5f)) * t2) * 0.78f : 0f;
            buf[i] = (b1 + b2) * 0.72f;
        }
        return CreateMonoClip("Amb_HeartbeatLoop", buf);
    }

    public static AudioClip BuildBoatEngineLoop()
    {
        float dur = 2.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(5011);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            // Low diesel chug pulse (~11Hz cylinder firing modulated over 44Hz/88Hz/132Hz)
            float chug = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 11f * t);
            float rumble = Mathf.Sin(2f * Mathf.PI * 44f * t) * 0.35f
                         + Mathf.Sin(2f * Mathf.PI * 88f * t) * 0.22f
                         + Mathf.Sin(2f * Mathf.PI * 132f * t) * 0.12f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.14f;
            buf[i] = (rumble + lp * 0.22f) * chug;
        }
        ApplyLoopCrossfade(buf, SampleRate / 10);
        return CreateMonoClip("Sfx_BoatEngineLoop", buf);
    }

    public static AudioClip BuildBoatWakeLoop()
    {
        float dur = 3.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(5023);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.24f;
            lp2 += (lp1 - lp2) * 0.06f;
            float froth = (lp1 - lp2) * 0.55f + lp2 * 0.35f;
            float chop = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * 2.666f * t);
            buf[i] = froth * chop;
        }
        ApplyLoopCrossfade(buf, SampleRate / 8);
        return CreateMonoClip("Sfx_BoatWakeLoop", buf);
    }

    // =========================================================================
    // 3. FISHING, ENVIRONMENT, ITEM, COMBAT & BOSS SFX
    // =========================================================================

    public static AudioClip BuildCastWhoosh()
    {
        int n = Mathf.RoundToInt(0.42f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6001);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.42f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float alpha = Mathf.Lerp(0.08f, 0.42f, Mathf.Sin(u * Mathf.PI));
            lp += (w - lp) * alpha;
            float whoosh = lp * Mathf.Sin(u * Mathf.PI) * 0.72f;
            // Thin line zip whistle near end
            float zip = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(900f, 2400f, u) * t) * Mathf.Exp(-Mathf.Abs(u - 0.62f) * 14f) * 0.14f;
            buf[i] = whoosh + zip;
        }
        return CreateMonoClip("Sfx_CastWhoosh", buf);
    }

    public static AudioClip BuildBobberPlop()
    {
        int n = Mathf.RoundToInt(0.28f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6007);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float f = Mathf.Lerp(260f, 640f, Mathf.Clamp01(t / 0.11f));
            float bloop = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 18f) * 0.72f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.25f;
            float splash = lp * Mathf.Exp(-t * 14f) * 0.34f;
            buf[i] = bloop + splash;
        }
        return CreateMonoClip("Sfx_BobberPlop", buf);
    }

    public static AudioClip BuildBobberNibble()
    {
        int n = Mathf.RoundToInt(0.26f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float f = Mathf.Lerp(420f, 190f, Mathf.Clamp01(t / 0.14f));
            float tug = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 16f) * 0.65f;
            float creak = Mathf.Sin(2f * Mathf.PI * (760f + Mathf.Sin(t * 95f) * 60f) * t) * Mathf.Exp(-t * 12f) * 0.18f;
            buf[i] = tug + creak;
        }
        return CreateMonoClip("Sfx_BobberNibble", buf);
    }

    public static AudioClip BuildReelRatchetClick()
    {
        int n = Mathf.RoundToInt(0.055f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6011);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float click = Mathf.Sin(2f * Mathf.PI * 1950f * t) * Mathf.Exp(-t * 120f) * 0.55f
                        + Mathf.Sin(2f * Mathf.PI * 980f * t) * Mathf.Exp(-t * 85f) * 0.32f
                        + (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 140f) * 0.24f;
            buf[i] = click;
        }
        return CreateMonoClip("Sfx_ReelRatchetClick", buf);
    }

    public static AudioClip BuildFishSplashCatch()
    {
        int n = Mathf.RoundToInt(0.85f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6019);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.30f;
            // Big splash + wet flapping tail pulses
            float flap = 1f + 0.55f * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 11f * t));
            float splash = lp * Mathf.Exp(-t * 4.2f) * flap * 0.62f;
            // Subtle bright catch chime (A5 + E6)
            float chime = (Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.18f
                         + Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * 0.14f) * Mathf.Exp(-t * 3.8f) * Mathf.Clamp01(t / 0.02f);
            buf[i] = splash + chime;
        }
        return CreateMonoClip("Sfx_FishSplashCatch", buf);
    }

    public static AudioClip BuildBodyPartCatchStinger()
    {
        // Heavy wet squelch + muffled bone/flesh thud + dissonant bowed metal horror sting + 3kHz fading tinnitus + heartbeat
        int n = Mathf.RoundToInt(2.6f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6661);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * Mathf.Lerp(0.32f, 0.08f, Mathf.Clamp01(t / 0.5f));

            // 0.0-0.38s wet squelch & heavy meat thud
            float squelch = lp * Mathf.Exp(-t * 7.5f) * (0.6f + 0.4f * Mathf.Sin(t * 62f)) * 0.58f;
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(115f, 42f, Mathf.Clamp01(t * 7f)) * t) * Mathf.Exp(-t * 11f) * 0.65f;

            // Bowed metal horror scrape + sub-bass drop
            float subDrop = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(82f, 29f, Mathf.Clamp01(t * 0.85f)) * t) * Mathf.Exp(-t * 1.15f) * 0.52f;
            float scrape = (Mathf.Sin(2f * Mathf.PI * 622f * t)
                          + Mathf.Sin(2f * Mathf.PI * 659f * t)
                          + 0.7f * Mathf.Sin(2f * Mathf.PI * 1295f * t))
                          * Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 1.6f) * 0.16f;

            // Brief ringing 3kHz tinnitus fade
            float tinnitus = Mathf.Sin(2f * Mathf.PI * 3000f * t) * Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.35f) * 0.065f;

            // Heartbeat thump at t=0.55s
            float th = Mathf.Max(0f, t - 0.55f);
            float hb = t >= 0.55f ? Mathf.Sin(2f * Mathf.PI * 52f * th) * Mathf.Exp(-th * 14f) * 0.45f : 0f;

            buf[i] = squelch + thud + subDrop + scrape + tinnitus + hb;
        }
        return CreateMonoClip("Sfx_BodyPartCatchStinger", buf);
    }

    public static AudioClip BuildFootstep(bool wood)
    {
        int n = Mathf.RoundToInt(0.18f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(wood ? 7001 : 7009);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * (wood ? 0.22f : 0.34f);
            if (wood)
            {
                // Hollow pier plank thump + subtle creak
                float knock = Mathf.Sin(2f * Mathf.PI * 165f * t) * Mathf.Exp(-t * 28f) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * 340f * t) * Mathf.Exp(-t * 36f) * 0.25f;
                float creak = Mathf.Sin(2f * Mathf.PI * (520f - t * 400f) * t) * Mathf.Exp(-t * 22f) * 0.10f;
                buf[i] = knock + creak + lp * Mathf.Exp(-t * 30f) * 0.24f;
            }
            else
            {
                float grit = lp * Mathf.Exp(-t * 24f) * 0.55f;
                float low = Mathf.Sin(2f * Mathf.PI * 95f * t) * Mathf.Exp(-t * 32f) * 0.28f;
                buf[i] = grit + low;
            }
        }
        return CreateMonoClip(wood ? "Sfx_FootstepWood" : "Sfx_FootstepGround", buf);
    }

    public static AudioClip BuildCoolerSfx(bool pickup)
    {
        int n = Mathf.RoundToInt(0.32f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(pickup ? 7101 : 7109);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            float thudFreq = pickup ? 140f : 92f;
            float thud = Mathf.Sin(2f * Mathf.PI * thudFreq * t) * Mathf.Exp(-t * (pickup ? 20f : 15f)) * 0.65f;
            // Hollow plastic/metal latch rattle
            float tLatch = Mathf.Max(0f, t - 0.08f);
            float latch = t >= 0.08f
                ? (Mathf.Sin(2f * Mathf.PI * 1120f * tLatch) + 0.5f * Mathf.Sin(2f * Mathf.PI * 1680f * tLatch)) * Mathf.Exp(-tLatch * 34f) * (pickup ? 0.28f : 0.16f)
                : 0f;
            buf[i] = thud + latch + lp * Mathf.Exp(-t * 22f) * 0.25f;
        }
        return CreateMonoClip(pickup ? "Sfx_CoolerPickup" : "Sfx_CoolerDrop", buf);
    }

    public static AudioClip BuildSanityPillSwallow()
    {
        int n = Mathf.RoundToInt(1.35f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7201);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.25f;
            // 0.0-0.25s plastic bottle rattle
            float rattle = t < 0.26f ? Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 48f)), 2f) * 0.25f : 0f;
            // 0.30-0.52s dry swallow gulp
            float tg = Mathf.Max(0f, t - 0.30f);
            float gulp = (t >= 0.30f && t < 0.55f)
                ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(240f, 110f, tg / 0.25f) * tg) * Mathf.Exp(-tg * 14f) * 0.42f
                : 0f;
            // 0.45-1.30s calming exhale + warm shimmer sweep
            float te = Mathf.Max(0f, t - 0.45f);
            float exhale = t >= 0.45f ? lp * Mathf.Sin(Mathf.Clamp01(te / 0.85f) * Mathf.PI) * 0.26f : 0f;
            float shimmer = t >= 0.48f
                ? (Mathf.Sin(2f * Mathf.PI * 523.25f * te) * 0.14f
                 + Mathf.Sin(2f * Mathf.PI * 659.25f * te) * 0.11f
                 + Mathf.Sin(2f * Mathf.PI * 783.99f * te) * 0.09f) * Mathf.Clamp01(te / 0.12f) * Mathf.Exp(-te * 2.6f)
                : 0f;
            buf[i] = rattle + gulp + exhale + shimmer;
        }
        return CreateMonoClip("Sfx_PillSwallow", buf);
    }

    public static AudioClip BuildPadlockSfx(bool unlock)
    {
        int n = Mathf.RoundToInt((unlock ? 0.52f : 0.30f) * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float clank1 = (Mathf.Sin(2f * Mathf.PI * 620f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 1480f * t)) * Mathf.Exp(-t * 24f) * 0.48f;
            float t2 = Mathf.Max(0f, t - 0.15f);
            float snap = (unlock && t >= 0.15f)
                ? (Mathf.Sin(2f * Mathf.PI * 980f * t2) + 0.7f * Mathf.Sin(2f * Mathf.PI * 2120f * t2)) * Mathf.Exp(-t2 * 26f) * 0.55f
                : 0f;
            buf[i] = clank1 + snap;
        }
        return CreateMonoClip(unlock ? "Sfx_PadlockUnlock" : "Sfx_PadlockClank", buf);
    }

    public static AudioClip BuildCabinDoorCreak()
    {
        int n = Mathf.RoundToInt(0.62f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.62f;
            float f = Mathf.Lerp(320f, 540f, u) + Mathf.Sin(t * 32f) * 28f;
            float env = Mathf.Sin(u * Mathf.PI) * 0.42f;
            float creak = (Mathf.Sin(2f * Mathf.PI * f * t)
                         + 0.45f * Mathf.Sin(2f * Mathf.PI * f * 2.02f * t)
                         + 0.22f * Mathf.Sin(2f * Mathf.PI * f * 3.05f * t)) * env;
            buf[i] = creak;
        }
        return CreateMonoClip("Sfx_CabinDoorCreak", buf);
    }

    public static AudioClip BuildFlashlightClick()
    {
        int n = Mathf.RoundToInt(0.08f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float c1 = Mathf.Sin(2f * Mathf.PI * 2400f * t) * Mathf.Exp(-t * 140f) * 0.55f;
            float t2 = Mathf.Max(0f, t - 0.025f);
            float c2 = t >= 0.025f ? Mathf.Sin(2f * Mathf.PI * 3100f * t2) * Mathf.Exp(-t2 * 160f) * 0.45f : 0f;
            buf[i] = c1 + c2;
        }
        return CreateMonoClip("Sfx_FlashlightClick", buf);
    }

    public static AudioClip BuildPaperRustle()
    {
        int n = Mathf.RoundToInt(0.30f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7331);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.30f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = w - prev * 0.72f;
            prev = w;
            buf[i] = hp * Mathf.Sin(u * Mathf.PI) * 0.38f;
        }
        return CreateMonoClip("Sfx_PaperRustle", buf);
    }

    public static AudioClip BuildRifleShot()
    {
        // Multi-layered Heavy Magnum Rifle: deep sub-bass chest punch + loud supersonic crack
        // + open-water slapback reverb tail + delayed metallic bolt cycle & brass shell-casing clink
        int n = Mathf.RoundToInt(1.05f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(8001);
        float lp = 0f, revLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.44f;
            revLp += (w - revLp) * 0.14f;

            // 1. Supersonic muzzle crack (<18ms razor transient)
            float crack = w * Mathf.Exp(-t * 58f) * 1.15f;
            // 2. Deep sub-bass chest punch (115Hz -> 30Hz drop)
            float chestPunch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(118f, 30f, Mathf.Clamp01(t * 10f)) * t) * Mathf.Exp(-t * 9.5f) * 1.10f;
            // 3. Open-water rolling reverb tail + subtle slapback echoes
            float waterTail = lp * Mathf.Exp(-t * 5.6f) * 0.68f + revLp * Mathf.Exp(-t * 3.1f) * 0.34f;
            float slap1 = (t > 0.12f) ? revLp * Mathf.Exp(-(t - 0.12f) * 6.5f) * 0.22f : 0f;
            float slap2 = (t > 0.25f) ? revLp * Mathf.Exp(-(t - 0.25f) * 5.2f) * 0.14f : 0f;

            // 4. Delayed metallic bolt cycle (0.28s) + brass shell-casing clink (0.44s)
            float tb = Mathf.Max(0f, t - 0.28f);
            float boltCycle = (t >= 0.28f && t < 0.40f)
                ? (Mathf.Sin(2f * Mathf.PI * 1450f * tb) * 0.14f + w * 0.10f) * Mathf.Exp(-tb * 42f)
                : 0f;
            float ts = Mathf.Max(0f, t - 0.44f);
            float shellClink = (t >= 0.44f)
                ? (Mathf.Sin(2f * Mathf.PI * 3850f * ts) * 0.13f + Mathf.Sin(2f * Mathf.PI * 5720f * ts) * 0.08f) * Mathf.Exp(-ts * 46f)
                : 0f;

            buf[i] = crack + chestPunch + waterTail + slap1 + slap2 + boltCycle + shellClink;
        }
        return CreateMonoClip("Sfx_RifleShot", buf);
    }

    public static AudioClip BuildRifleReload()
    {
        // Crisp 3-click magazine reload sequence: mag out, mag lock-in, bolt rack
        int n = Mathf.RoundToInt(1.05f * SampleRate);
        float[] buf = new float[n];
        float[] clicks = { 0.06f, 0.44f, 0.78f };
        float[] freqs = { 1120f, 1680f, 2260f };
        for (int c = 0; c < clicks.Length; c++)
        {
            int start = Mathf.RoundToInt(clicks[c] * SampleRate);
            int len = Mathf.RoundToInt(0.11f * SampleRate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)SampleRate;
                buf[start + i] += (Mathf.Sin(2f * Mathf.PI * freqs[c] * t) * 0.48f
                                 + Mathf.Sin(2f * Mathf.PI * freqs[c] * 1.62f * t) * 0.26f
                                 + Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.22f) * Mathf.Exp(-t * 52f);
            }
        }
        return CreateMonoClip("Sfx_RifleReload", buf);
    }

    public static AudioClip BuildRifleEmptyClick()
    {
        int n = Mathf.RoundToInt(0.09f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            buf[i] = (Mathf.Sin(2f * Mathf.PI * 1900f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 3100f * t)) * Mathf.Exp(-t * 95f) * 0.55f;
        }
        return CreateMonoClip("Sfx_RifleEmptyClick", buf);
    }

    public static AudioClip BuildBulletImpact(int kind) // 0=Water, 1=Ricochet, 2=Enemy
    {
        int n = Mathf.RoundToInt(0.36f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(8100 + kind * 17);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            if (kind == 0) // Water splash geyser
            {
                buf[i] = lp * Mathf.Exp(-t * 8.5f) * 0.65f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(320f, 120f, t * 4f) * t) * Mathf.Exp(-t * 18f) * 0.35f;
            }
            else if (kind == 1) // Wood/concrete ricochet spark
            {
                float zing = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2600f, 920f, Mathf.Clamp01(t * 5f)) * t) * Mathf.Exp(-t * 16f) * 0.42f;
                float chip = w * Mathf.Exp(-t * 48f) * 0.48f;
                buf[i] = zing + chip;
            }
            else // Heavy wet/spectral enemy impact
            {
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 48f, Mathf.Clamp01(t * 9f)) * t) * Mathf.Exp(-t * 16f) * 0.74f;
                float wet = lp * Mathf.Exp(-t * 20f) * 0.45f;
                buf[i] = thud + wet;
            }
        }
        string name = kind == 0 ? "Sfx_ImpactWater" : (kind == 1 ? "Sfx_ImpactRicochet" : "Sfx_ImpactEnemy");
        return CreateMonoClip(name, buf);
    }

    public static AudioClip BuildBossAbility(int kind) // 0=Shriek, 1=DashSurge, 2=ShockwaveBoom, 3=ShadowSummonRift
    {
        float dur = kind == 0 ? 1.85f : (kind == 2 ? 1.35f : 1.15f);
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(8500 + kind * 31);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / dur;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.18f;

            if (kind == 0) // Echoing aquatic shriek
            {
                float f = Mathf.Lerp(480f, 1120f, Mathf.Sin(u * Mathf.PI * 0.85f)) + Mathf.Sin(t * 28f) * 55f;
                float shriek = (Mathf.Sin(2f * Mathf.PI * f * t)
                              + 0.48f * Mathf.Sin(2f * Mathf.PI * f * 1.49f * t)
                              + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2.04f * t)) * Mathf.Sin(u * Mathf.PI) * 0.36f;
                float sub = Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 1.5f) * 0.35f;
                buf[i] = shriek + sub + lp * Mathf.Sin(u * Mathf.PI) * 0.28f;
            }
            else if (kind == 1) // Rushing water surge before dash
            {
                float rush = lp * Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.7f) * 0.72f;
                float low = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 150f, u) * t) * Mathf.Sin(u * Mathf.PI) * 0.35f;
                buf[i] = rush + low;
            }
            else if (kind == 2) // Deep sub-bass boom on shockwave ring
            {
                float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 28f, Mathf.Clamp01(t * 2.2f)) * t) * Mathf.Exp(-t * 2.8f) * 0.88f;
                float crackle = lp * Mathf.Exp(-t * 5.2f) * 0.42f;
                buf[i] = boom + crackle;
            }
            else // Dark whispering rift on Drowned Shadow summon
            {
                float rift = (Mathf.Sin(2f * Mathf.PI * (220f - u * 90f) * t)
                            + Mathf.Sin(2f * Mathf.PI * (233f - u * 85f) * t)) * Mathf.Sin(u * Mathf.PI) * 0.24f;
                float whisper = (w - lp) * Mathf.Sin(u * Mathf.PI) * (0.5f + 0.5f * Mathf.Sin(t * 19f)) * 0.26f;
                buf[i] = rift + whisper;
            }
        }
        string name = kind == 0 ? "Sfx_BossShriek" : (kind == 1 ? "Sfx_BossDashSurge" : (kind == 2 ? "Sfx_BossShockwave" : "Sfx_BossSummonRift"));
        return CreateMonoClip(name, buf);
    }

    // =========================================================================
    // 4. UI & SYSTEM FEEDBACK SOUNDS
    // =========================================================================

    public static AudioClip BuildUiHover()
    {
        // Soft wooden/air tap (120ms, gentle)
        int n = Mathf.RoundToInt(0.12f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9001);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.18f;
            float woodTap = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 52f) * 0.34f;
            float air = lp * Mathf.Exp(-t * 42f) * 0.18f;
            buf[i] = woodTap + air;
        }
        return CreateMonoClip("Ui_Hover", buf);
    }

    public static AudioClip BuildUiClick(bool isBack)
    {
        int n = Mathf.RoundToInt(0.13f * SampleRate);
        float[] buf = new float[n];
        float hiFreq = isBack ? 980f : 1420f;
        float loFreq = isBack ? 195f : 280f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float click = Mathf.Sin(2f * Mathf.PI * hiFreq * t) * Mathf.Exp(-t * 88f) * 0.42f;
            float thud = Mathf.Sin(2f * Mathf.PI * loFreq * t) * Mathf.Exp(-t * 36f) * 0.38f;
            buf[i] = click + thud;
        }
        return CreateMonoClip(isBack ? "Ui_Back" : "Ui_Click", buf);
    }

    public static AudioClip BuildUiToggle()
    {
        // Played at pitch 1.15f for ON, 0.85f for OFF
        int n = Mathf.RoundToInt(0.11f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float snap1 = Mathf.Sin(2f * Mathf.PI * 1100f * t) * Mathf.Exp(-t * 110f) * 0.48f;
            float t2 = Mathf.Max(0f, t - 0.028f);
            float snap2 = t >= 0.028f ? Mathf.Sin(2f * Mathf.PI * 1580f * t2) * Mathf.Exp(-t2 * 95f) * 0.40f : 0f;
            buf[i] = snap1 + snap2;
        }
        return CreateMonoClip("Ui_Toggle", buf);
    }

    public static AudioClip BuildUiSliderTick()
    {
        int n = Mathf.RoundToInt(0.045f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            buf[i] = Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 145f) * 0.32f;
        }
        return CreateMonoClip("Ui_SliderTick", buf);
    }

    public static AudioClip BuildUiAchievement()
    {
        // Rich 3-note atmospheric harmonic chime blended with faint deep ocean resonance
        int n = Mathf.RoundToInt(2.15f * SampleRate);
        float[] buf = new float[n];
        AddPianoNote(buf, 0.00f, 1.85f, MidiToFreq(62), 0.24f); // D4
        AddPianoNote(buf, 0.14f, 1.85f, MidiToFreq(69), 0.24f); // A4
        AddPianoNote(buf, 0.28f, 1.80f, MidiToFreq(74), 0.26f); // D5
        AddMusicBoxNote(buf, 0.30f, 1.75f, MidiToFreq(81), 0.12f, 1.002f); // A5 shimmer
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            // Deep ocean sub-resonance underneath
            buf[i] += Mathf.Sin(2f * Mathf.PI * 73.42f * t) * Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.4f) * 0.22f;
        }
        return CreateMonoClip("Ui_Achievement", buf);
    }

    public static AudioClip BuildUiDialogueTick()
    {
        // Ultra-soft low-passed quiet paper tap (never harsh or piercing over solo piano)
        int n = Mathf.RoundToInt(0.032f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9111);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.14f;
            float softTap = Mathf.Sin(2f * Mathf.PI * 360f * t) * Mathf.Exp(-t * 165f) * 0.20f;
            buf[i] = softTap + lp * Mathf.Exp(-t * 140f) * 0.22f;
        }
        ApplySoftLimiter(buf, 0.40f);
        return CreateMonoClip("Ui_DialogueTick", buf, applyLimiter: false);
    }

    public static AudioClip BuildUiObjectiveChime()
    {
        int n = Mathf.RoundToInt(0.75f * SampleRate);
        float[] buf = new float[n];
        AddPianoNote(buf, 0.00f, 0.65f, MidiToFreq(57), 0.20f);
        AddPianoNote(buf, 0.11f, 0.62f, MidiToFreq(64), 0.22f);
        return CreateMonoClip("Ui_ObjectiveChime", buf);
    }

    public static AudioClip BuildEnding3BoyNote()
    {
        // Single delicate echoing music-box note with gentle delay taps
        int n = Mathf.RoundToInt(3.4f * SampleRate);
        float[] buf = new float[n];
        AddMusicBoxNote(buf, 0.02f, 2.8f, MidiToFreq(76), 0.36f, 1.005f);
        AddMusicBoxNote(buf, 0.46f, 2.2f, MidiToFreq(76), 0.14f, 1.006f);
        AddMusicBoxNote(buf, 0.92f, 1.8f, MidiToFreq(76), 0.06f, 1.007f);
        return CreateMonoClip("Sfx_Ending3BoyNote", buf);
    }

    // =========================================================================
    // 5. SHOP ECONOMY, UPGRADES, FISHING TENSION/RARITY, LEVIATHAN & ENDINGS SFX
    // =========================================================================

    public static AudioClip BuildCashRegisterChime()
    {
        // Crisp ka-ching bell chime + metallic coin-clink burst
        int n = Mathf.RoundToInt(0.95f * SampleRate);
        float[] buf = new float[n];
        // Mechanical drawer slide click + bell ding
        AddMusicBoxNote(buf, 0.04f, 0.85f, 2093.0f, 0.34f, 1.002f); // C7
        AddMusicBoxNote(buf, 0.09f, 0.80f, 2637.0f, 0.30f, 1.003f); // E7
        // Metallic coin clinks
        float[] coinT = { 0.16f, 0.24f, 0.31f, 0.39f };
        float[] coinF = { 4186f, 4698f, 3951f, 5274f };
        for (int c = 0; c < coinT.Length; c++)
        {
            int start = Mathf.RoundToInt(coinT[c] * SampleRate);
            int len = Mathf.RoundToInt(0.12f * SampleRate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)SampleRate;
                buf[start + i] += (Mathf.Sin(2f * Mathf.PI * coinF[c] * t) + 0.45f * Mathf.Sin(2f * Mathf.PI * coinF[c] * 1.38f * t))
                                * Mathf.Exp(-t * 36f) * 0.18f;
            }
        }
        return CreateMonoClip("Sfx_CashRegisterChime", buf);
    }

    public static AudioClip BuildPillBottleRattle()
    {
        int n = Mathf.RoundToInt(0.45f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9201);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.45f;
            float shake = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 42f)), 2.2f) * Mathf.Sin(u * Mathf.PI);
            float plastic = (Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 2340f * t) * 0.25f) * shake;
            float beads = (float)(rng.NextDouble() * 2.0 - 1.0) * shake * 0.32f;
            buf[i] = plastic + beads;
        }
        return CreateMonoClip("Sfx_PillBottleRattle", buf);
    }

    public static AudioClip BuildGunUnlockRack()
    {
        // Heavy metallic rifle bolt-rack + locking click
        int n = Mathf.RoundToInt(0.62f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9211);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.35f;
            // Slide back (0.04s) + heavy lock forward (0.28s) + sear click (0.42s)
            float s1 = (t >= 0.04f && t < 0.22f) ? (lp * 0.45f + Mathf.Sin(2f * Mathf.PI * 920f * t) * 0.32f) * Mathf.Exp(-(t - 0.04f) * 18f) : 0f;
            float s2 = (t >= 0.26f) ? (Mathf.Sin(2f * Mathf.PI * 640f * (t - 0.26f)) * 0.55f + Mathf.Sin(2f * Mathf.PI * 1840f * (t - 0.26f)) * 0.38f) * Mathf.Exp(-(t - 0.26f) * 28f) : 0f;
            float s3 = (t >= 0.42f) ? Mathf.Sin(2f * Mathf.PI * 2450f * (t - 0.42f)) * Mathf.Exp(-(t - 0.42f) * 65f) * 0.45f : 0f;
            buf[i] = s1 + s2 + s3;
        }
        return CreateMonoClip("Sfx_GunUnlockRack", buf);
    }

    public static AudioClip BuildSpotlightUpgradeHum()
    {
        // Mechanical wrench ratchet clicks -> rising electrical power hum
        int n = Mathf.RoundToInt(1.35f * SampleRate);
        float[] buf = new float[n];
        float[] ratchets = { 0.05f, 0.16f, 0.27f };
        for (int r = 0; r < ratchets.Length; r++)
        {
            int start = Mathf.RoundToInt(ratchets[r] * SampleRate);
            int len = Mathf.RoundToInt(0.07f * SampleRate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)SampleRate;
                buf[start + i] += (Mathf.Sin(2f * Mathf.PI * 1720f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 2900f * t)) * Mathf.Exp(-t * 75f) * 0.42f;
            }
        }
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            if (t >= 0.36f)
            {
                float u = Mathf.Clamp01((t - 0.36f) / 0.96f);
                float freq = Mathf.Lerp(95f, 340f, u * u);
                float env = Mathf.Sin(u * Mathf.PI);
                float hum = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.42f
                           + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.22f
                           + Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.18f) * env;
                buf[i] += hum;
            }
        }
        return CreateMonoClip("Sfx_SpotlightUpgradeHum", buf);
    }

    public static AudioClip BuildLineTensionCreak()
    {
        int n = Mathf.RoundToInt(0.24f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.24f;
            float f = Mathf.Lerp(620f, 890f, u) + Mathf.Sin(t * 74f) * 48f;
            float creak = (Mathf.Sin(2f * Mathf.PI * f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * f * 2.04f * t)) * Mathf.Sin(u * Mathf.PI) * 0.42f;
            buf[i] = creak;
        }
        return CreateMonoClip("Sfx_LineTensionCreak", buf);
    }

    public static AudioClip BuildRareCatchChime()
    {
        // Energetic water splash + shimmering ascending harmonic chime (Rare & Mythic Glowfin)
        int n = Mathf.RoundToInt(1.65f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9241);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            buf[i] += lp * Mathf.Exp(-t * 4.5f) * 0.36f;
        }
        int[] notes = { 62, 66, 69, 74, 78, 81 }; // D major 9 ascending shimmer
        for (int k = 0; k < notes.Length; k++)
        {
            AddMusicBoxNote(buf, 0.05f + k * 0.095f, 1.25f, MidiToFreq(notes[k]), 0.22f, 1.003f);
        }
        return CreateMonoClip("Sfx_RareCatchChime", buf);
    }

    public static AudioClip BuildShadowSpawnHorrorSting()
    {
        // Chilling bowed-metal dissonant scrape + wet squelch + slow deep heartbeat thump (replaces sawtooth buzzer!)
        int n = Mathf.RoundToInt(1.85f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9257);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 1.85f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.16f;

            // Bowed metal scrape (inharmonic eerie resonances, smooth attack — zero harsh sawtooth buzz)
            float bowEnv = Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 1.45f);
            float scrape = (Mathf.Sin(2f * Mathf.PI * (554f + Mathf.Sin(t * 3.5f) * 8f) * t) * 0.24f
                          + Mathf.Sin(2f * Mathf.PI * (587f - Mathf.Sin(t * 2.7f) * 7f) * t) * 0.22f
                          + Mathf.Sin(2f * Mathf.PI * 1192f * t) * 0.11f) * bowEnv;

            // Sickening wet squelch
            float squelch = lp * Mathf.Exp(-t * 6.0f) * (0.6f + 0.4f * Mathf.Sin(t * 44f)) * 0.42f;

            // Slow deep heartbeat thump
            float hb1 = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(78f, 34f, Mathf.Clamp01(t * 5f)) * t) * Mathf.Exp(-t * 11f) * 0.65f;
            float t2 = Mathf.Max(0f, t - 0.34f);
            float hb2 = t >= 0.34f ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 30f, Mathf.Clamp01(t2 * 5f)) * t2) * Mathf.Exp(-t2 * 12f) * 0.52f : 0f;

            buf[i] = scrape + squelch + hb1 + hb2;
        }
        return CreateMonoClip("Sfx_ShadowSpawnHorrorSting", buf);
    }

    public static AudioClip BuildLeviathanJawCrunch()
    {
        // Deep sub-bass jaw snap + splintering wooden boat hull crunch + muffled underwater fade
        int n = Mathf.RoundToInt(2.1f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9277);
        float lp = 0f, deepLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.32f;
            deepLp += (w - deepLp) * 0.045f;

            float jawSnap = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 24f, Mathf.Clamp01(t * 5f)) * t) * Mathf.Exp(-t * 4.5f) * 1.0f;
            float woodCrunch = lp * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 65f))) * Mathf.Exp(-t * 5.2f) * 0.78f;
            float underwaterFade = (t >= 0.35f) ? deepLp * Mathf.Exp(-(t - 0.35f) * 1.2f) * 0.52f : 0f;
            buf[i] = jawSnap + woodCrunch + underwaterFade;
        }
        return CreateMonoClip("Sfx_LeviathanJawCrunch", buf);
    }

    public static AudioClip BuildFootstepConcrete()
    {
        int n = Mathf.RoundToInt(0.16f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7027);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.42f;
            float tap = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 42f) * 0.42f
                      + Mathf.Sin(2f * Mathf.PI * 780f * t) * Mathf.Exp(-t * 65f) * 0.22f;
            buf[i] = tap + lp * Mathf.Exp(-t * 36f) * 0.38f;
        }
        return CreateMonoClip("Sfx_FootstepConcrete", buf);
    }

    public static AudioClip BuildBuoyBellClang()
    {
        int n = Mathf.RoundToInt(3.2f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 1.15f);
            float bell = Mathf.Sin(2f * Mathf.PI * 392f * t) * 0.45f
                       + Mathf.Sin(2f * Mathf.PI * 778f * t) * 0.24f * Mathf.Exp(-t * 1.6f)
                       + Mathf.Sin(2f * Mathf.PI * 1168f * t) * 0.14f * Mathf.Exp(-t * 2.4f);
            buf[i] = bell * env;
        }
        return CreateMonoClip("Sfx_BuoyBellClang", buf);
    }

    public static AudioClip BuildBoatEngineIgnition()
    {
        int n = Mathf.RoundToInt(1.65f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9311);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.18f;
            if (t < 0.65f)
            {
                // Starter cranking pulses
                float crank = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 7.5f * t), 2f);
                buf[i] = (Mathf.Sin(2f * Mathf.PI * 62f * t) * 0.45f + lp * 0.28f) * crank;
            }
            else
            {
                // Catching & settling into steady diesel rumble
                float u = (t - 0.65f) / 1.0f;
                float rpm = Mathf.Lerp(95f, 52f, u);
                float chug = 0.68f + 0.32f * Mathf.Sin(2f * Mathf.PI * 12f * t);
                buf[i] = (Mathf.Sin(2f * Mathf.PI * rpm * t) * 0.52f + Mathf.Sin(2f * Mathf.PI * rpm * 2f * t) * 0.26f + lp * 0.25f) * chug * Mathf.Lerp(1f, 0.55f, u);
            }
        }
        return CreateMonoClip("Sfx_BoatEngineIgnition", buf);
    }

    public static AudioClip BuildBoatHullCreak()
    {
        int n = Mathf.RoundToInt(0.95f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.95f;
            float bump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 44f, Mathf.Clamp01(t * 7f)) * t) * Mathf.Exp(-t * 11f) * 0.58f;
            float f = Mathf.Lerp(210f, 340f, u) + Mathf.Sin(t * 24f) * 18f;
            float groan = (Mathf.Sin(2f * Mathf.PI * f * t) + 0.45f * Mathf.Sin(2f * Mathf.PI * f * 2.03f * t)) * Mathf.Sin(u * Mathf.PI) * 0.26f;
            buf[i] = bump + groan;
        }
        return CreateMonoClip("Sfx_BoatHullCreak", buf);
    }

    public static AudioClip BuildEnding2SubliminalDrop()
    {
        // Sharp heartbeat double-thump + deep horror sub-bass drop (played in dead silence!)
        int n = Mathf.RoundToInt(0.95f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float b1 = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(96f, 34f, Mathf.Clamp01(t * 5.5f)) * t) * Mathf.Exp(-t * 13f) * 0.92f;
            float t2 = Mathf.Max(0f, t - 0.22f);
            float b2 = t >= 0.22f ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(84f, 30f, Mathf.Clamp01(t2 * 5.5f)) * t2) * Mathf.Exp(-t2 * 14f) * 0.80f : 0f;
            float subDrop = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(74f, 26f, Mathf.Clamp01(t / 0.72f)) * t) * Mathf.Exp(-t * 2.4f) * 0.72f;
            buf[i] = b1 + b2 + subDrop;
        }
        return CreateMonoClip("Sfx_Ending2SubliminalDrop", buf);
    }

    public static AudioClip BuildFlashbackDoorBreach()
    {
        int n = Mathf.RoundToInt(0.55f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9401);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            float slam = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 38f, Mathf.Clamp01(t * 8f)) * t) * Mathf.Exp(-t * 10f) * 0.85f;
            float splinter = lp * Mathf.Exp(-t * 12f) * 0.55f;
            buf[i] = slam + splinter;
        }
        return CreateMonoClip("Sfx_FlashbackDoorBreach", buf);
    }

    public static AudioClip BuildFlashbackGunshot()
    {
        // Distant indoor gunshot + brief ear-ringing fade (for Ending 1 cabin tragedy flashback)
        int n = Mathf.RoundToInt(1.35f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9413);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.24f;
            float crack = lp * Mathf.Exp(-t * 14f) * 0.82f;
            float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 36f, Mathf.Clamp01(t * 9f)) * t) * Mathf.Exp(-t * 12f) * 0.70f;
            float ring = Mathf.Sin(2f * Mathf.PI * 2850f * t) * Mathf.Clamp01(t / 0.06f) * Mathf.Exp(-t * 1.9f) * 0.075f;
            buf[i] = crack + boom + ring;
        }
        return CreateMonoClip("Sfx_FlashbackGunshot", buf);
    }

    public static AudioClip BuildBiteAlert()
    {
        // Unmistakable 2D fishing bite indicator: snappy underwater tug splash + crisp high line-ping chime
        int n = Mathf.RoundToInt(0.42f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9511);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.35f;
            float tug = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 620f, Mathf.Clamp01(t * 14f)) * t) * Mathf.Exp(-t * 16f) * 0.58f;
            float splash = lp * Mathf.Exp(-t * 12f) * 0.44f;
            float ping = (t >= 0.03f)
                ? (Mathf.Sin(2f * Mathf.PI * 1318.5f * (t - 0.03f)) * 0.36f
                 + Mathf.Sin(2f * Mathf.PI * 1975.5f * (t - 0.03f)) * 0.22f) * Mathf.Exp(-(t - 0.03f) * 14f)
                : 0f;
            buf[i] = tug + splash + ping;
        }
        return CreateMonoClip("Sfx_BiteAlert", buf);
    }

    public static AudioClip BuildMythicCatchFanfare()
    {
        // Grand 3rd-tier Mythic fish catch: deep resonant warm ocean brass swell + sparkling golden arpeggio + grand splash
        int n = Mathf.RoundToInt(2.45f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9533);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            float splash = lp * Mathf.Exp(-t * 3.8f) * 0.38f;
            float hornEnv = Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-t * 1.15f);
            float horn = (Mathf.Sin(2f * Mathf.PI * MidiToFreq(50) * t) * 0.32f
                        + Mathf.Sin(2f * Mathf.PI * MidiToFreq(57) * t) * 0.24f
                        + Mathf.Sin(2f * Mathf.PI * MidiToFreq(62) * t) * 0.20f) * hornEnv;
            buf[i] = splash + horn;
        }
        int[] notes = { 62, 66, 69, 74, 78, 81, 86 }; // Radiant ascending D-major 9 -> D6 climax
        for (int k = 0; k < notes.Length; k++)
        {
            AddMusicBoxNote(buf, 0.06f + k * 0.085f, 1.85f, MidiToFreq(notes[k]), 0.26f, 1.002f);
            AddPianoNote(buf, 0.06f + k * 0.085f, 1.45f, MidiToFreq(notes[k] - 12), 0.16f);
        }
        return CreateMonoClip("Sfx_MythicCatchFanfare", buf);
    }

    public static AudioClip BuildQuotaCompleteFanfare()
    {
        // Rewarding shift-complete chord swell + crisp harbor bell payout chime after turning in quota to Foreman Vance
        int n = Mathf.RoundToInt(2.15f * SampleRate);
        float[] buf = new float[n];
        int[] chord = { 57, 61, 64, 69, 73 }; // Bright uplifting A major 9
        for (int k = 0; k < chord.Length; k++)
        {
            AddPianoNote(buf, 0.04f + k * 0.08f, 1.75f, MidiToFreq(chord[k]), 0.24f);
            AddMusicBoxNote(buf, 0.08f + k * 0.09f, 1.65f, MidiToFreq(chord[k] + 12), 0.16f, 1.002f);
        }
        // Crisp cash bell peak on resolution
        AddMusicBoxNote(buf, 0.42f, 1.25f, 2093.0f, 0.28f, 1.003f);
        return CreateMonoClip("Sfx_QuotaCompleteFanfare", buf);
    }

    public static AudioClip BuildBossTransformEthereal()
    {
        // Luminous golden wind-chime cascade + warm ascending ethereal harmonic release during Boss -> Wife transformation
        int n = Mathf.RoundToInt(3.6f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9619);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 3.6f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.14f;

            float swell = Mathf.Sin(u * Mathf.PI);
            float fRise = Mathf.Lerp(174.6f, 349.2f, u * u); // F3 -> F4 radiant rise
            float choir = (Mathf.Sin(2f * Mathf.PI * fRise * t) * 0.30f
                         + Mathf.Sin(2f * Mathf.PI * (fRise * 1.5f) * t) * 0.22f
                         + Mathf.Sin(2f * Mathf.PI * (fRise * 2.0f) * t) * 0.14f) * swell;
            float air = lp * swell * 0.14f;
            buf[i] = choir + air;
        }
        int[] chimes = { 65, 69, 72, 76, 77, 81, 84, 88 };
        for (int k = 0; k < chimes.Length; k++)
        {
            AddMusicBoxNote(buf, 0.20f + k * 0.28f, 1.9f, MidiToFreq(chimes[k]), 0.18f, 1.003f);
        }
        return CreateMonoClip("Sfx_BossTransformEthereal", buf);
    }

    public static AudioClip BuildJumpscareScream()
    {
        // Fallback terrifying layered horror shriek + violent sub-slam (overridden by studio Sfx_JumpscareScream.wav)
        int n = Mathf.RoundToInt(1.65f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9643);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.45f;
            float slam = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 28f, Mathf.Clamp01(t * 7f)) * t) * Mathf.Exp(-t * 5.2f) * 0.95f;
            float f1 = Mathf.Lerp(980f, 1740f, Mathf.Clamp01(t * 3.5f)) + Mathf.Sin(t * 62f) * 95f;
            float f2 = f1 * 1.06f; // Piercing dissonant shriek
            float shriekEnv = Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-t * 1.65f);
            float scream = (float)System.Math.Tanh((Mathf.Sin(2f * Mathf.PI * f1 * t) + Mathf.Sin(2f * Mathf.PI * f2 * t) + lp * 0.75f) * 1.8f) * shriekEnv * 0.72f;
            buf[i] = slam + scream;
        }
        return CreateMonoClip("Sfx_JumpscareScream", buf);
    }

    public static AudioClip BuildCoinClink()
    {
        int n = Mathf.RoundToInt(0.45f * SampleRate);
        float[] buf = new float[n];
        float[] times = { 0f, 0.08f, 0.17f };
        float[] freqs = { 4435f, 5274f, 4186f };
        for (int k = 0; k < times.Length; k++)
        {
            int start = Mathf.RoundToInt(times[k] * SampleRate);
            int len = Mathf.RoundToInt(0.18f * SampleRate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)SampleRate;
                buf[start + i] += (Mathf.Sin(2f * Mathf.PI * freqs[k] * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * freqs[k] * 1.42f * t))
                                * Mathf.Exp(-t * 28f) * 0.34f;
            }
        }
        return CreateMonoClip("Sfx_CoinClink", buf);
    }

    public static AudioClip BuildNpcVoiceBlip()
    {
        // Natural soft vowel-formant speech syllable (pitched per NPC character in DeadweightAudioManager!)
        int n = Mathf.RoundToInt(0.085f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.085f;
            float env = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-t * 10f);
            // Warm vocal fundamental (~210Hz) + vowel formants (~580Hz, ~1180Hz)
            float f0 = Mathf.Lerp(205f, 232f, u);
            float voice = Mathf.Sin(2f * Mathf.PI * f0 * t) * 0.52f
                        + Mathf.Sin(2f * Mathf.PI * (f0 * 2.75f) * t) * 0.28f
                        + Mathf.Sin(2f * Mathf.PI * (f0 * 5.2f) * t) * 0.12f;
            buf[i] = voice * env * 0.85f;
        }
        return CreateMonoClip("Sfx_NpcVoiceBlip", buf);
    }
}
