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

    /// <summary>Calm Fishing & Open Water: warm sparse D Dorian acoustic plucked motif (~70 BPM).</summary>
    public static AudioClip BuildMusicCalmFishing()
    {
        float beat = 60f / 70f; // 70 BPM
        float dur = beat * 16f; // 16-beat loop (~13.71s)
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

        // Sparse melancholic Dorian acoustic plucks (D3, F3, A3, C4, E4, D4, B3, A3)
        float[] beats = { 0f, 1.5f, 3f, 4f, 6f, 7.5f, 8f, 9.5f, 11f, 12f, 13.5f, 14.5f };
        int[] midiNotes = { 50, 57, 60, 57, 53, 57, 62, 60, 57, 55, 57, 52 };
        for (int k = 0; k < beats.Length; k++)
        {
            AddPluckedNote(buf, beats[k] * beat, beat * 2.2f, MidiToFreq(midiNotes[k]), 0.19f, 0.38f);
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

    /// <summary>Boss Fight Act I: dark driving low-string ostinato + war-drum/water-impact percussion (110 BPM).</summary>
    public static AudioClip BuildMusicBossAct(int act)
    {
        float bpm = act >= 3 ? 140f : (act == 2 ? 128f : 110f);
        float beat = 60f / bpm;
        int totalBeats = 16;
        float dur = beat * totalBeats;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(2000 + act * 77);

        // Driving 8th-note dark low-string ostinato (D minor / Phrygian tension)
        int[] ostinato = act >= 3
            ? new[] { 38, 38, 39, 38, 44, 38, 39, 41 }
            : (act == 2
                ? new[] { 38, 38, 41, 38, 44, 41, 39, 38 }
                : new[] { 38, 38, 41, 38, 45, 38, 43, 41 });

        int steps = totalBeats * 2;
        for (int s = 0; s < steps; s++)
        {
            float st = s * (beat * 0.5f);
            float f = MidiToFreq(ostinato[s % ostinato.Length]);
            int start = Mathf.RoundToInt(st * SampleRate);
            int len = Mathf.RoundToInt(beat * 0.46f * SampleRate);
            for (int i = 0; i < len; i++)
            {
                int idx = (start + i) % n;
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 5.2f);
                // Bowed sawtooth-like low string stack
                float saw = (Mathf.Sin(2f * Mathf.PI * f * t)
                          + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 2f * t)
                          + 0.28f * Mathf.Sin(2f * Mathf.PI * f * 3f * t)) * 0.55f;
                buf[idx] += saw * env * (act >= 3 ? 0.26f : 0.21f);
            }
        }

        // Heavy war-drum & water-impact percussion
        for (int b = 0; b < totalBeats; b++)
        {
            float bt = b * beat;
            if (b % 4 == 0 || b % 4 == 2)
            {
                AddDrumHit(buf, bt, 54f, 0.38f, 9.5f, rng, 0.35f);
            }
            if (act >= 2 && (b % 2 == 1))
            {
                AddDrumHit(buf, bt, 82f, 0.24f, 14f, rng, 0.42f);
            }
            if (act >= 3)
            {
                AddDrumHit(buf, bt + beat * 0.5f, 68f, 0.22f, 16f, rng, 0.48f);
            }
        }

        // Act II+: Dissonant brass swells & eerie vocal formant pads; Act III: sub-bass tremors & piercing harmonic tension
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            if (act >= 2)
            {
                float swell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (t / (beat * 8f))), 2f);
                float brass = Mathf.Sin(2f * Mathf.PI * MidiToFreq(50) * t) * 0.12f
                            + Mathf.Sin(2f * Mathf.PI * MidiToFreq(51) * t) * 0.10f
                            + Mathf.Sin(2f * Mathf.PI * MidiToFreq(56) * t) * 0.09f;
                // Vocal-like eerie formant sweep (~620Hz / 1180Hz)
                float formant = Mathf.Sin(2f * Mathf.PI * (610f + Mathf.Sin(t * 2.1f) * 45f) * t) * 0.045f
                              + Mathf.Sin(2f * Mathf.PI * 1160f * t) * 0.025f;
                buf[i] += (brass + formant) * swell;
            }
            if (act >= 3)
            {
                float tremor = Mathf.Sin(2f * Mathf.PI * 36.7f * t) * (0.16f + 0.08f * Mathf.Sin(t * 14f));
                float shriekTone = Mathf.Sin(2f * Mathf.PI * MidiToFreq(81.5f) * t) * 0.045f
                                 * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / (beat * 4f)));
                buf[i] += tremor + shriekTone;
            }
        }

        ApplyLoopCrossfade(buf, SampleRate / 4);
        return CreateMonoClip($"Music_BossAct{act}", buf);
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

    /// <summary>Ending 2 (The Pill's Lie): Bright, overly cheerful sunlit major-key acoustic loop.</summary>
    public static AudioClip BuildMusicEnding2PillsLie()
    {
        float beat = 60f / 104f;
        float dur = beat * 16f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Sunlit C Major -> G -> Am -> F upbeat acoustic arpeggio
        int[] arp =
        {
            60, 64, 67, 72, 67, 64, 67, 72,
            55, 59, 62, 67, 62, 59, 62, 67,
            57, 60, 64, 69, 64, 60, 64, 69,
            53, 57, 60, 65, 60, 57, 60, 65
        };
        for (int i = 0; i < arp.Length; i++)
        {
            AddPluckedNote(buf, i * (beat * 0.5f), beat * 1.1f, MidiToFreq(arp[i]), 0.18f, 0.72f);
        }
        int[] bass = { 48, 43, 45, 41 };
        for (int bar = 0; bar < 4; bar++)
        {
            AddPluckedNote(buf, bar * 4f * beat, beat * 2.5f, MidiToFreq(bass[bar]), 0.17f, 0.45f);
            AddPluckedNote(buf, (bar * 4f + 2f) * beat, beat * 1.8f, MidiToFreq(bass[bar] + 7), 0.13f, 0.45f);
        }

        ApplyLoopCrossfade(buf, SampleRate / 3);
        return CreateMonoClip("Music_Ending2_PillsLie", buf);
    }

    /// <summary>Ending 3 (Consumed by the Deep): Cold hollow dawn wind + slow black water lapping.</summary>
    public static AudioClip BuildMusicEnding3Consumed()
    {
        float dur = 12.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(3033);
        float lp1 = 0f, lp2 = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.08f;
            lp2 += (lp1 - lp2) * 0.03f;
            float windSwell = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * t / dur);
            float hollow = Mathf.Sin(2f * Mathf.PI * (146.8f + Mathf.Sin(t * 0.7f) * 3f) * t) * 0.05f * windSwell;
            float lapSwell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 4.0f), 2f);
            buf[i] = (lp1 - lp2) * 0.28f * windSwell + lp2 * 0.34f * lapSwell + hollow;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_Ending3_Consumed", buf);
    }

    // =========================================================================
    // 2. CONTINUOUS AMBIENT & VEHICLE LOOPS
    // =========================================================================

    public static AudioClip BuildAmbientOceanWaves()
    {
        float dur = 10.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4041);
        float lp = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.09f;
            float wave1 = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 5.0f), 1.8f);
            float wave2 = 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 3.333f + 1.2f), 2.2f);
            buf[i] = lp * (wave1 * 0.42f + wave2 * 0.24f);
        }

        // Subtle distant gull cry around t=4.2s
        int gullStart = Mathf.RoundToInt(4.2f * SampleRate);
        int gullLen = Mathf.RoundToInt(0.65f * SampleRate);
        for (int i = 0; i < gullLen; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.65f;
            float freq = Mathf.Lerp(1850f, 1220f, u * u) + Mathf.Sin(u * 18f) * 35f;
            float env = Mathf.Sin(u * Mathf.PI) * 0.045f;
            buf[(gullStart + i) % n] += Mathf.Sin(2f * Mathf.PI * freq * t) * env;
        }

        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Amb_OceanWaves", buf);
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
        // Punchy supersonic crack + deep low-end boom + metallic bolt/shell eject clink
        int n = Mathf.RoundToInt(0.68f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(8001);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.36f;

            float crack = w * Mathf.Exp(-t * 42f) * 0.95f;
            float tail = lp * Mathf.Exp(-t * 7.5f) * 0.62f;
            float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(150f, 38f, Mathf.Clamp01(t * 9f)) * t) * Mathf.Exp(-t * 11f) * 0.85f;

            // Metallic bolt/shell eject clink at t=0.26s
            float tc = Mathf.Max(0f, t - 0.26f);
            float clink = t >= 0.26f
                ? (Mathf.Sin(2f * Mathf.PI * 3450f * tc) * 0.14f + Mathf.Sin(2f * Mathf.PI * 5200f * tc) * 0.09f) * Mathf.Exp(-tc * 45f)
                : 0f;
            buf[i] = crack + tail + boom + clink;
        }
        return CreateMonoClip("Sfx_RifleShot", buf);
    }

    public static AudioClip BuildRifleReload()
    {
        int n = Mathf.RoundToInt(0.95f * SampleRate);
        float[] buf = new float[n];
        float[] clicks = { 0.05f, 0.32f, 0.68f, 0.78f };
        float[] freqs = { 1250f, 880f, 1620f, 2240f };
        for (int c = 0; c < clicks.Length; c++)
        {
            int start = Mathf.RoundToInt(clicks[c] * SampleRate);
            int len = Mathf.RoundToInt(0.09f * SampleRate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)SampleRate;
                buf[start + i] += (Mathf.Sin(2f * Mathf.PI * freqs[c] * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * freqs[c] * 1.7f * t))
                                * Mathf.Exp(-t * 62f) * 0.45f;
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
        int n = Mathf.RoundToInt(0.036f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9111);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float tap = Mathf.Sin(2f * Mathf.PI * 640f * t) * Mathf.Exp(-t * 150f) * 0.24f;
            float paper = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 130f) * 0.16f;
            buf[i] = tap + paper;
        }
        return CreateMonoClip("Ui_DialogueTick", buf);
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
        int n = Mathf.RoundToInt(2.8f * SampleRate);
        float[] buf = new float[n];
        AddMusicBoxNote(buf, 0.02f, 2.7f, MidiToFreq(76), 0.38f, 1.006f);
        return CreateMonoClip("Sfx_Ending3BoyNote", buf);
    }
}
