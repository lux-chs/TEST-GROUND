using System;
using UnityEngine;

/// <summary>
/// Full procedural soundtrack synthesizer for Deadweight / Blackwater Harbor.
///
/// Key architectural & musical upgrades:
///  1. Every game state has its own distinct key, tempo, harmonic palette, and instrumentation —
///     eliminating the old 15s D-minor piano/pluck loop repetition across Menu, Lobby, and Gameplay:
///       - Main Menu & Lobby : 48s spacious G-Aeolian dark-harbor soundscape (deep bowed cello swells,
///                             sparse misty Rhodes/glass dyads, lonely solo cello phrases, wide quiet air)
///       - Day Exploration   : 4 rotating coastal vignettes (A Dorian, E Aeolian, C Lydian, F#m/Asus2)
///                             played one-shot with 18–42s of pure ocean ambience between phrases
///       - Night Exploration : 3 rotating dread vignettes (B Phrygian, F# Locrian-minor, D Phrygian)
///       - Backstory Memory  : 32s B-minor claustrophobic broken music-box dread -> chamber string elegy
///       - Boss Acts I–III   : 16-bar A/B C#-Phrygian-Dominant symphonic horror-action (118 -> 132 -> 144 BPM),
///                             escalating from stalking taiko/waterphone/cellos to brass/choir to a soaring
///                             tragic violin & cello climax theme
///       - Ending 1 (3 acts) : 31s 8-bar F-major unified catharsis (intimate felt piano -> +guitar & chamber
///                             strings -> full soaring violin, cello counter-melody & ensemble)
///       - Ending 2          : 28.4s C-major sunny vintage celesta/guitar lie that sags flat & curdles minor
///       - Ending 3          : 40s C-minor abyssal dawn music-box lullaby with a submerged choir in Part B
///  2. Precomputed 4096-point multi-harmonic wavetables + loop-safe damped Schroeder hall reverb deliver
///     warm acoustic space in <10 ms per track with zero main-thread stutter.
/// </summary>
public static partial class DeadweightAudioSynth
{
    public const int DayExplorationPhraseCount = 4;
    public const int NightExplorationPhraseCount = 3;

    private const int WaveSize = 4096;
    private const int WaveMask = WaveSize - 1;
    private static bool tablesReady;
    private static float[] WaveSine;
    private static float[] WaveWarmCello;
    private static float[] WaveSoloViolin;
    private static float[] WaveSpiccato;
    private static float[] WaveDarkBrass;
    private static float[] WaveWarmPad;
    private static float[] WaveRhodesBell;
    private static float[] WaveWaterphone;

    private static void EnsureMusicTables()
    {
        if (tablesReady && WaveSine != null) return;

        WaveSine = new float[WaveSize];
        for (int i = 0; i < WaveSize; i++)
        {
            WaveSine[i] = Mathf.Sin(2f * Mathf.PI * i / WaveSize);
        }

        WaveWarmCello  = BuildHarmonicTable(new[] { 1.00f, 0.54f, 0.36f, 0.18f, 0.11f, 0.06f, 0.03f }, 0.35f);
        WaveSoloViolin = BuildHarmonicTable(new[] { 1.00f, 0.50f, 0.38f, 0.24f, 0.15f, 0.09f, 0.05f, 0.03f }, 0.52f);
        WaveSpiccato   = BuildHarmonicTable(new[] { 1.00f, 0.66f, 0.46f, 0.32f, 0.22f, 0.14f, 0.08f, 0.04f }, 0.21f);
        WaveDarkBrass  = BuildHarmonicTable(new[] { 1.00f, 0.80f, 0.62f, 0.45f, 0.31f, 0.20f, 0.12f, 0.07f }, 0.14f);
        WaveWarmPad    = BuildHarmonicTable(new[] { 1.00f, 0.34f, 0.18f, 0.06f, 0.04f }, 0.70f);
        WaveRhodesBell = BuildHarmonicTable(new[] { 1.00f, 0.28f, 0.14f, 0.09f, 0.03f, 0.02f }, 0.40f);
        WaveWaterphone = BuildHarmonicTable(new[] { 0.42f, 0.14f, 0.58f, 0.12f, 0.44f, 0.08f, 0.36f, 0.05f, 0.22f }, 0.91f);

        tablesReady = true;
    }

    private static float[] BuildHarmonicTable(float[] amps, float phaseSpread)
    {
        float[] tbl = new float[WaveSize];
        float peak = 0.0001f;
        for (int i = 0; i < WaveSize; i++)
        {
            float baseAng = 2f * Mathf.PI * i / WaveSize;
            float s = 0f;
            for (int h = 0; h < amps.Length; h++)
            {
                float ph = h * h * phaseSpread;
                s += amps[h] * Mathf.Sin((h + 1) * baseAng + ph);
            }
            tbl[i] = s;
            float a = Mathf.Abs(s);
            if (a > peak) peak = a;
        }
        float inv = 1f / peak;
        for (int i = 0; i < WaveSize; i++) tbl[i] *= inv;
        return tbl;
    }

    private static float SampleTable(float[] tbl, double phase)
    {
        int i0 = ((int)phase) & WaveMask;
        float frac = (float)(phase - (int)phase);
        return tbl[i0] + (tbl[(i0 + 1) & WaveMask] - tbl[i0]) * frac;
    }

    public static AudioClip GetExplorationPhrase(bool night, int index)
    {
        int count = night ? NightExplorationPhraseCount : DayExplorationPhraseCount;
        int idx = Mathf.Clamp(index, 0, count - 1);
        string key = (night ? "Music_ExploreNight_" : "Music_ExploreDay_") + idx;
        return GetOrBuildClip(key, () => BuildExplorationPhrase(night, idx));
    }

    // =========================================================================
    // SPATIAL REVERB & INSTRUMENT VOICES (FAST WAVETABLE DSP)
    // =========================================================================

    private static void ApplyPhraseFade(float[] buf, float fadeInSec, float fadeOutSec)
    {
        int n = buf.Length;
        int fi = Mathf.Clamp(Mathf.RoundToInt(fadeInSec * SampleRate), 1, n / 2);
        int fo = Mathf.Clamp(Mathf.RoundToInt(fadeOutSec * SampleRate), 1, n / 2);
        for (int i = 0; i < fi; i++) buf[i] *= Mathf.SmoothStep(0f, 1f, i / (float)fi);
        for (int i = 0; i < fo; i++) buf[n - 1 - i] *= Mathf.SmoothStep(0f, 1f, i / (float)fo);
    }

    /// <summary>
    /// Fast 4-comb + 2-allpass damped Schroeder hall reverb with pre-delay.
    /// When seamlessLoop is true, primes the reverb tanks with the end of the buffer so the reverb tail
    /// wraps smoothly across the loop seam with zero dropout at t = 0.
    /// </summary>
    private static void ApplyHallReverb(float[] buf, float wetMix, float feedback = 0.78f, float damp = 0.34f, bool seamlessLoop = true)
    {
        if (wetMix <= 0.001f || buf == null || buf.Length < 2048) return;
        int n = buf.Length;

        const int preLen = 397; // ~18 ms pre-delay
        const int c0Len = 677, c1Len = 809, c2Len = 953, c3Len = 1109;
        const int a0Len = 251, a1Len = 113;

        float[] pre = new float[preLen];
        float[] c0 = new float[c0Len], c1 = new float[c1Len], c2 = new float[c2Len], c3 = new float[c3Len];
        float[] a0 = new float[a0Len], a1 = new float[a1Len];

        int pIdx = 0, i0 = 0, i1 = 0, i2 = 0, i3 = 0, ia0 = 0, ia1 = 0;
        float f0 = 0f, f1 = 0f, f2 = 0f, f3 = 0f;
        float fb = Mathf.Clamp(feedback, 0.25f, 0.91f);
        float d1 = Mathf.Clamp(damp, 0.08f, 0.75f);
        float d2 = 1f - d1;
        float dryMix = 1f - wetMix * 0.28f;

        int warmup = seamlessLoop ? Mathf.Min(n, SampleRate * 2) : 0;
        int total = warmup + n;
        int startOffset = n - warmup;

        for (int step = 0; step < total; step++)
        {
            int bufIdx = step < warmup ? (startOffset + step) : (step - warmup);
            float dry = buf[bufIdx];

            float inp = pre[pIdx];
            pre[pIdx] = dry * 0.25f;
            if (++pIdx == preLen) pIdx = 0;

            float o0 = c0[i0]; f0 = o0 * d2 + f0 * d1; c0[i0] = inp + f0 * fb; if (++i0 == c0Len) i0 = 0;
            float o1 = c1[i1]; f1 = o1 * d2 + f1 * d1; c1[i1] = inp + f1 * fb; if (++i1 == c1Len) i1 = 0;
            float o2 = c2[i2]; f2 = o2 * d2 + f2 * d1; c2[i2] = inp + f2 * fb; if (++i2 == c2Len) i2 = 0;
            float o3 = c3[i3]; f3 = o3 * d2 + f3 * d1; c3[i3] = inp + f3 * fb; if (++i3 == c3Len) i3 = 0;

            float sum = o0 + o1 + o2 + o3;

            float bo0 = a0[ia0];
            float ap0 = -0.5f * sum + bo0;
            a0[ia0] = sum + 0.5f * bo0;
            if (++ia0 == a0Len) ia0 = 0;

            float bo1 = a1[ia1];
            float wet = -0.5f * ap0 + bo1;
            a1[ia1] = ap0 + 0.5f * bo1;
            if (++ia1 == a1Len) ia1 = 0;

            if (step >= warmup)
            {
                buf[bufIdx] = dry * dryMix + wet * wetMix;
            }
        }
    }

    /// <summary>Warm, chorused sustained ensemble/coastal pad using precomputed wavetables.</summary>
    private static void AddPadChord(float[] buf, float startSec, float durSec, int[] midis, float amp,
        float attackSec = 1.2f, float releaseSec = 1.6f, float brightness = 0.25f, float tremoloHz = 0f)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float per = amp / Mathf.Max(1, midis.Length);
        double stepScale = WaveSize / (double)SampleRate;
        double tremStep = tremoloHz * stepScale;

        for (int v = 0; v < midis.Length; v++)
        {
            float f = MidiToFreq(midis[v]);
            double inc1 = f * stepScale;
            double inc2 = (f * 1.0042f) * stepScale;
            double inc3 = (f * 1.998f) * stepScale;
            double ph1 = (v * 977) & WaveMask;
            double ph2 = (v * 1613) & WaveMask;
            double ph3 = (v * 521) & WaveMask;
            double phTrem = (v * 733) & WaveMask;
            float octGain = brightness * 0.45f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / attackSec) * Mathf.Clamp01((durSec - t) / releaseSec);
                if (tremoloHz > 0f)
                {
                    env *= 0.62f + 0.38f * WaveSine[((int)phTrem) & WaveMask];
                    phTrem += tremStep;
                }
                float s = SampleTable(WaveWarmPad, ph1) * 0.58f
                        + SampleTable(WaveWarmPad, ph2) * 0.34f
                        + SampleTable(WaveSine, ph3) * octGain;
                ph1 += inc1;
                ph2 += inc2;
                ph3 += inc3;
                buf[(start + i) % n] += s * env * per;
            }
        }
    }

    /// <summary>Misty muted Rhodes / electric-felt tine note with soft bell attack and long warm decay.</summary>
    private static void AddMistyRhodesNote(float[] buf, float startSec, float durSec, float freq, float amp)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double inc1 = freq * stepScale;
        double inc2 = (freq * 1.0022f) * stepScale;
        double incTine = (freq * 4.003f) * stepScale;
        double ph1 = 0.0, ph2 = 640.0, phT = 128.0;
        float decayRate = 1.9f / Mathf.Max(0.8f, durSec);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.024f);
            float tail = Mathf.Clamp01((durSec - t) / 0.25f);
            float env = attack * tail * Mathf.Exp(-t * decayRate);
            float tineEnv = Mathf.Exp(-t * 6.5f) * 0.16f;
            float s = SampleTable(WaveRhodesBell, ph1) * 0.62f
                    + SampleTable(WaveRhodesBell, ph2) * 0.32f
                    + SampleTable(WaveSine, phT) * tineEnv;
            ph1 += inc1;
            ph2 += inc2;
            phT += incTine;
            buf[(start + i) % n] += s * env * amp;
        }
    }

    /// <summary>Expressive legato solo violin or solo cello with delayed vibrato, optional pitch glide, and wooden body warmth.</summary>
    private static void AddLegatoString(float[] buf, float startSec, float durSec, float freq, float amp,
        float vibratoCents = 18f, float attackSec = 0.11f, bool isCello = false, float startFreqOverride = 0f)
    {
        EnsureMusicTables();
        float[] tbl = isCello ? WaveWarmCello : WaveSoloViolin;
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double ph1 = 0.0, ph2 = 1120.0, phVib = 0.0;
        double vibStep = (isCello ? 4.7f : 5.4f) * stepScale;
        float lp = 0f;
        float lpAlpha = isCello ? 0.24f : 0.36f;
        float release = Mathf.Min(0.22f, durSec * 0.42f);
        float f0 = startFreqOverride > 1f ? startFreqOverride : freq;
        float vibScale = vibratoCents / 1731f;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float baseF = startFreqOverride > 1f ? Mathf.Lerp(f0, freq, Mathf.Clamp01(t / 0.16f)) : freq;
            float vibAmt = Mathf.Clamp01((t - 0.16f) / 0.34f);
            float vib = WaveSine[((int)phVib) & WaveMask];
            phVib += vibStep;

            float fi = baseF * (1f + vibScale * vibAmt * vib);
            double inc = fi * stepScale;
            float raw = SampleTable(tbl, ph1) * 0.72f + SampleTable(tbl, ph2) * 0.30f;
            ph1 += inc;
            ph2 += inc * 1.0024;

            lp += (raw - lp) * lpAlpha;
            float swell = 0.78f + 0.22f * Mathf.Sin(Mathf.Clamp01(t / Mathf.Max(0.1f, durSec)) * Mathf.PI);
            float env = Mathf.Clamp01(t / attackSec) * Mathf.Clamp01((durSec - t) / release) * swell;
            buf[(start + i) % n] += lp * env * amp;
        }
    }

    /// <summary>Fast wavetable spiccato/staccato orchestral string section (3 detuned bow voices + rosin bite).</summary>
    private static void AddFastSpiccatoString(float[] buf, float startSec, float durSec, float freq, float amp,
        System.Random rng, float brightness = 0.30f)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double inc1 = (freq * 0.996f) * stepScale;
        double inc2 = freq * stepScale;
        double inc3 = (freq * 1.0045f) * stepScale;
        double ph1 = rng.Next(WaveSize), ph2 = rng.Next(WaveSize), ph3 = rng.Next(WaveSize);
        float lp = 0f;
        float alpha = Mathf.Clamp(brightness, 0.12f, 0.50f);
        float invDur = 1f / Mathf.Max(0.02f, durSec);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float u = t * invDur;
            float env = Mathf.Clamp01(t / 0.013f) * (1f - Mathf.Clamp01((u - 0.66f) / 0.34f)) * Mathf.Exp(-t * 2.3f);
            float s = (SampleTable(WaveSpiccato, ph1) + SampleTable(WaveSpiccato, ph2) + SampleTable(WaveSpiccato, ph3)) * 0.34f;
            ph1 += inc1;
            ph2 += inc2;
            ph3 += inc3;
            if (t < 0.09f)
            {
                s += (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 28f) * 0.13f;
            }
            lp += (s - lp) * alpha;
            buf[(start + i) % n] += lp * env * amp;
        }
    }

    /// <summary>Eerie oceanic horror waterphone / bowed metal harmonic rod swell with slow pitch bend.</summary>
    private static void AddWaterphoneSwell(float[] buf, float startSec, float durSec, float freqStart, float freqEnd, float amp)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double ph1 = 0.0, ph2 = 1777.0;
        for (int i = 0; i < count; i++)
        {
            float u = i / (float)Mathf.Max(1, count);
            float env = Mathf.Sin(u * Mathf.PI);
            env *= env;
            float f = Mathf.Lerp(freqStart, freqEnd, Mathf.SmoothStep(0f, 1f, u));
            double inc = f * stepScale;
            float s = SampleTable(WaveWaterphone, ph1) * 0.65f + SampleTable(WaveWaterphone, ph2) * 0.38f;
            ph1 += inc;
            ph2 += inc * 1.0075;
            buf[(start + i) % n] += s * env * amp;
        }
    }

    /// <summary>Formant-shaped choir pad ("ooh" / "aah") using per-note precomputed single-cycle formant tables (80x faster).</summary>
    private static void AddChoirPad(float[] buf, float startSec, float durSec, int[] midis, float amp,
        float attackSec = 0.9f, float releaseSec = 1.2f, bool darkOoh = false)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        const int ChoirTblSize = 512;
        const int ChoirTblMask = ChoirTblSize - 1;
        double stepScale = ChoirTblSize / (double)SampleRate;
        double vibStepScale = WaveSize / (double)SampleRate;
        float per = amp / Mathf.Max(1, midis.Length) * 0.5f;

        float f1Center = darkOoh ? 430f : 690f;
        float f1Width  = darkOoh ? 190f : 270f;
        float f2Center = darkOoh ? 920f : 1160f;
        float f2Width  = darkOoh ? 260f : 330f;

        float[] w = new float[9];
        float[] noteTbl = new float[ChoirTblSize];

        for (int v = 0; v < midis.Length; v++)
        {
            float baseF = MidiToFreq(midis[v]);
            float sum = 0f;
            for (int h = 0; h < 9; h++)
            {
                float fh = baseF * (h + 1);
                if (fh >= SampleRate * 0.45f) { w[h] = 0f; continue; }
                float a1 = (fh - f1Center) / f1Width;
                float a2 = (fh - f2Center) / f2Width;
                w[h] = Mathf.Exp(-a1 * a1) + 0.72f * Mathf.Exp(-a2 * a2) + (h == 0 ? 0.38f : 0f);
                sum += w[h];
            }
            float invSum = 1f / Mathf.Max(0.001f, sum);
            for (int h = 0; h < 9; h++) w[h] *= invSum;

            for (int sIdx = 0; sIdx < ChoirTblSize; sIdx++)
            {
                float ang = 2f * Mathf.PI * sIdx / ChoirTblSize;
                float val = 0f;
                for (int h = 0; h < 9; h++)
                {
                    if (w[h] > 0.0005f) val += w[h] * Mathf.Sin((h + 1) * ang + h * 0.4f);
                }
                noteTbl[sIdx] = val;
            }

            for (int c = 0; c < 2; c++)
            {
                float f = baseF * (c == 0 ? 0.9965f : 1.0042f);
                double ph = ((v * 137 + c * 251) & ChoirTblMask);
                double phVib = ((v * 811 + c * 1493) & WaveMask);
                double vibInc = (4.6f + 0.45f * c) * vibStepScale;

                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)SampleRate;
                    float vib = 1f + 0.0038f * WaveSine[((int)phVib) & WaveMask];
                    phVib += vibInc;

                    int i0 = ((int)ph) & ChoirTblMask;
                    float frac = (float)(ph - (int)ph);
                    float s = noteTbl[i0] + (noteTbl[(i0 + 1) & ChoirTblMask] - noteTbl[i0]) * frac;
                    ph += (f * vib) * stepScale;

                    float env = Mathf.Clamp01(t / attackSec) * Mathf.Clamp01((durSec - t) / releaseSec);
                    buf[(start + i) % n] += s * env * per;
                }
            }
        }
    }

    /// <summary>Cinematic low/mid brass swell or stab with warm low-pass filter envelope.</summary>
    private static void AddBrassVoice(float[] buf, float startSec, float durSec, float freq, float amp, float attackSec = 0.045f)
    {
        EnsureMusicTables();
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double inc1 = freq * stepScale;
        double inc2 = (freq * 1.0032f) * stepScale;
        double ph1 = 0.0, ph2 = 900.0;
        float lp = 0f;
        float release = Mathf.Max(0.05f, durSec * 0.32f);

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float raw = SampleTable(WaveDarkBrass, ph1) * 0.65f + SampleTable(WaveDarkBrass, ph2) * 0.38f;
            ph1 += inc1;
            ph2 += inc2;
            float cutoff = Mathf.Lerp(0.46f, 0.20f, Mathf.Clamp01(t * 2.4f));
            lp += (raw - lp) * cutoff;
            float env = Mathf.Clamp01(t / attackSec) * Mathf.Clamp01((durSec - t) / release);
            buf[(start + i) % n] += (float)Math.Tanh(lp * 1.3f) * env * amp;
        }
    }

    private static void AddNoiseRiser(float[] buf, float startSec, float durSec, float amp, System.Random rng)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            float u = i / (float)Mathf.Max(1, count);
            float wN = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (wN - lp) * Mathf.Lerp(0.02f, 0.45f, u * u);
            buf[(start + i) % n] += lp * u * u * amp;
        }
    }

    private static void AddDistantFoghorn(float[] buf, float startSec, float durSec, float baseFreq, float amp)
    {
        EnsureMusicTables();
        int start = Mathf.RoundToInt(startSec * SampleRate);
        int len = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        double stepScale = WaveSize / (double)SampleRate;
        double ph1 = 0.0, ph2 = 500.0;
        float lp = 0f;
        for (int i = 0; i < len; i++)
        {
            float u = i / (float)Mathf.Max(1, len);
            float env = Mathf.Sin(u * Mathf.PI);
            env *= env;
            float bend = Mathf.Lerp(1.008f, 0.996f, u);
            double inc = (baseFreq * bend) * stepScale;
            float raw = SampleTable(WaveDarkBrass, ph1) * 0.65f + SampleTable(WaveSine, ph2) * 0.45f;
            ph1 += inc;
            ph2 += inc * 1.498;
            lp += (raw - lp) * 0.08f;
            buf[(start + i) % n] += lp * env * amp;
        }
    }

    // =========================================================================
    // 1. MAIN MENU & LOBBY — "FOG OVER BLACKWATER PIER" (48s, G Aeolian)
    //    Spacious, brooding dark-coastal ambient score (zero 15s piano loop!)
    // =========================================================================

    public static AudioClip BuildMusicMainMenuLobby()
    {
        EnsureMusicTables();
        const float dur = 48.0f; // 8 slow 6-second phrases — spacious, unhurried, never nagging
        const float barDur = 6.0f;
        const int bars = 8;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // G Aeolian / dark maritime harmony:
        // Part A: Gm9 -> Ebmaj7 -> Cm9 -> D7sus4
        // Part B: Abmaj7#11 -> Fm9 -> Cm/Eb -> D7(b9)
        int[] bassRoots = { 31, 27, 24, 26, 32, 29, 27, 26 };
        int[][] padVoicings =
        {
            new[] { 43, 50, 55, 58 }, // Gm
            new[] { 39, 46, 51, 55 }, // Ebmaj7
            new[] { 36, 43, 48, 51 }, // Cm
            new[] { 38, 45, 50, 55 }, // Dsus4
            new[] { 44, 51, 56, 60 }, // Abmaj7
            new[] { 41, 48, 53, 56 }, // Fm
            new[] { 39, 48, 51, 55 }, // Cm/Eb
            new[] { 38, 45, 50, 54 }  // D
        };

        // 1. Breathing dark ocean contrabass & low-pad swells with quiet valleys between bars
        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            AddPadChord(buf, b0 + 0.15f, barDur - 0.5f, padVoicings[bar], 0.13f, 1.9f, 2.1f, 0.16f);
            AddLegatoString(buf, b0 + 0.3f, barDur - 1.1f, MidiToFreq(bassRoots[bar] + 12), 0.11f, 7f, 1.3f, isCello: true);
        }

        // 2. Sparse, misty Rhodes/glass harmonic touches — wide open silence between touches
        float[] touchTimes = { 0.8f, 2.7f, 7.1f, 9.6f, 13.4f, 19.2f, 25.0f, 27.4f, 31.3f, 37.2f, 39.8f, 43.4f };
        int[][] touchDyads =
        {
            new[] { 58, 62 }, new[] { 57, 65 },
            new[] { 55, 62 }, new[] { 58, 63 },
            new[] { 55, 60 },
            new[] { 57, 60 },
            new[] { 60, 67 }, new[] { 56, 62 },
            new[] { 56, 63 },
            new[] { 55, 60 }, new[] { 58, 62 },
            new[] { 54, 60 }
        };
        for (int k = 0; k < touchTimes.Length; k++)
        {
            int[] dyad = touchDyads[k];
            for (int d = 0; d < dyad.Length; d++)
            {
                AddMistyRhodesNote(buf, touchTimes[k] + d * 0.14f, 4.6f, MidiToFreq(dyad[d]), 0.105f);
            }
        }

        // 3. Lonely mournful solo cello motif — appears only in bars 3–4 and answers in bars 7–8
        // Phrase 1 (12s..22.5s): D4 -> Eb4 -> C4 -> D4 -> Bb3 -> A3
        float[] cello1Start = { 12.6f, 14.3f, 16.0f, 18.2f, 19.9f };
        float[] cello1Dur   = {  1.65f, 1.65f, 2.0f,  1.65f, 2.6f  };
        int[]   cello1Prev  = {  62,    62,    63,    60,    62    };
        int[]   cello1Midi  = {  62,    63,    60,    62,    57    };
        for (int k = 0; k < cello1Start.Length; k++)
        {
            AddLegatoString(buf, cello1Start[k], cello1Dur[k], MidiToFreq(cello1Midi[k]), 0.135f,
                16f, 0.28f, isCello: true, startFreqOverride: MidiToFreq(cello1Prev[k]));
        }

        // Phrase 2 (36.5s..46.8s): G4 -> F4 -> Eb4 -> D4 -> C4 -> D4
        float[] cello2Start = { 36.6f, 38.4f, 40.1f, 42.2f, 43.9f };
        float[] cello2Dur   = {  1.75f, 1.65f, 1.95f, 1.65f, 2.7f  };
        int[]   cello2Prev  = {  62,    67,    65,    63,    60    };
        int[]   cello2Midi  = {  67,    65,    63,    60,    62    };
        for (int k = 0; k < cello2Start.Length; k++)
        {
            AddLegatoString(buf, cello2Start[k], cello2Dur[k], MidiToFreq(cello2Midi[k]), 0.14f,
                18f, 0.28f, isCello: true, startFreqOverride: MidiToFreq(cello2Prev[k]));
        }

        // 4. Subtle dark coastal atmosphere details (once per 48s loop, tucked deep in fog reverb)
        AddWaterphoneSwell(buf, 22.0f, 4.2f, MidiToFreq(67), MidiToFreq(68), 0.032f);
        AddDistantFoghorn(buf, 31.2f, 4.0f, 73.4f, 0.065f); // Deep distant D2 harbor horn
        AddMusicBoxNote(buf, 3.8f, 4.0f, MidiToFreq(74), 0.038f, 1.003f);
        AddMusicBoxNote(buf, 28.4f, 4.0f, MidiToFreq(75), 0.035f, 1.003f);

        ApplyHallReverb(buf, wetMix: 0.44f, feedback: 0.84f, damp: 0.42f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate);
        return CreateMonoClip("Music_MainMenuLobby", buf);
    }

    // =========================================================================
    // 2. EXPLORATION VIGNETTES (One-shot pieces + ocean ambience rests)
    // =========================================================================

    public static AudioClip BuildMusicCalmFishing()
    {
        return BuildExplorationPhrase(false, 0);
    }

    public static AudioClip BuildExplorationPhrase(bool night, int index)
    {
        if (night)
        {
            switch (index)
            {
                case 1:  return BuildNightBlackWater();
                case 2:  return BuildNightWhispersInSwell();
                default: return BuildNightUndertow();
            }
        }
        switch (index)
        {
            case 1:  return BuildDayHarborFog();
            case 2:  return BuildDayStillWater();
            case 3:  return BuildDayWeatheredMoorings();
            default: return BuildDayMorningTide();
        }
    }

    /// <summary>Day 0: "Salt & Cedar" — A Dorian fingerpicked acoustic guitar, airy pad & gentle harp answer (~33s).</summary>
    private static AudioClip BuildDayMorningTide()
    {
        float beat = 60f / 70f;
        float barDur = beat * 4f;
        const int bars = 8;
        float dur = bars * barDur + 4.5f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7101);

        int[][] arp =
        {
            new[] { 45, 52, 57, 59, 64, 59, 57, 52 }, // Asus2 / Am9
            new[] { 40, 47, 52, 55, 59, 55, 52, 47 }, // Em7
            new[] { 43, 50, 55, 59, 64, 59, 55, 50 }, // G6
            new[] { 42, 50, 54, 57, 62, 57, 54, 50 }, // D/F#
            new[] { 41, 48, 53, 57, 60, 57, 53, 48 }, // Fmaj7
            new[] { 40, 47, 52, 55, 59, 55, 52, 47 }, // Em7
            new[] { 38, 45, 50, 53, 57, 53, 50, 45 }, // Dm9
            new[] { 45, 52, 57, 59, 64, 59, 57, 52 }  // Asus2
        };

        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            for (int step = 0; step < 8; step++)
            {
                // Leave tasteful breathing room on select off-beats
                if ((bar % 2 == 1) && (step == 5 || step == 7)) continue;
                float human = (float)(rng.NextDouble() - 0.5) * 0.022f;
                AddAcousticGuitarNote(buf, b0 + step * beat * 0.5f + human, beat * 2.2f,
                    MidiToFreq(arp[bar][step]), step == 0 ? 0.155f : 0.105f);
            }
            AddPadChord(buf, b0, barDur + 0.9f,
                new[] { arp[bar][1] + 12, arp[bar][2] + 12, arp[bar][3] + 12 }, 0.055f, 1.3f, 1.4f, 0.14f);
        }

        // Gentle sparse harp response in the second half only
        float[] mb = { 16.5f, 18.0f, 19.5f, 21.0f, 24.5f, 26.0f, 27.5f, 29.0f };
        int[] mn   = { 69,    71,    72,    67,    69,    67,    64,    69    };
        for (int k = 0; k < mb.Length; k++)
        {
            AddPluckedNote(buf, mb[k] * beat, beat * 3.0f, MidiToFreq(mn[k]), 0.115f, 0.32f);
        }

        int[] final = { 45, 52, 57, 59, 64 };
        for (int k = 0; k < final.Length; k++)
            AddAcousticGuitarNote(buf, bars * barDur + k * 0.055f, 4.0f, MidiToFreq(final[k]), 0.115f);

        ApplyHallReverb(buf, wetMix: 0.32f, feedback: 0.78f, damp: 0.36f, seamlessLoop: false);
        ApplyPhraseFade(buf, 1.8f, 3.0f);
        return CreateMonoClip("Music_ExploreDay_0", buf);
    }

    /// <summary>Day 1: "Misty Pilings" — E Aeolian open chamber strings, soft harmonics & lonely solo viola (~34s).</summary>
    private static AudioClip BuildDayHarborFog()
    {
        float beat = 60f / 62f;
        float barDur = beat * 4f;
        const int bars = 8;
        float dur = bars * barDur + 4.5f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        int[][] chords =
        {
            new[] { 40, 47, 54, 59 }, // Em9
            new[] { 48, 55, 59, 64 }, // Cmaj7
            new[] { 45, 52, 55, 60 }, // Am7
            new[] { 47, 54, 57, 59 }, // B7sus4
            new[] { 40, 47, 55, 62 }, // Em7
            new[] { 48, 55, 59, 64 }, // Cmaj7
            new[] { 45, 52, 57, 60 }, // Am
            new[] { 40, 47, 52, 59 }  // Em
        };

        for (int bar = 0; bar < bars; bar++)
        {
            int[] c = chords[bar];
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 1.1f, c, 0.105f, 1.2f, 1.4f, 0.24f);
            // Sparse slow plucked harmonics (3 notes per bar instead of busy triplets)
            AddPluckedNote(buf, b0 + 0.05f, beat * 3.4f, MidiToFreq(c[0]), 0.11f, 0.22f);
            AddPluckedNote(buf, b0 + beat * 1.5f, beat * 2.6f, MidiToFreq(c[2] + 12), 0.075f, 0.42f);
            AddPluckedNote(buf, b0 + beat * 2.75f, beat * 2.4f, MidiToFreq(c[3] + 12), 0.07f, 0.40f);
        }

        // Lonely lyrical solo viola/violin line drifting through bars 3–8
        float[] vb = { 9.0f, 11.0f, 12.5f, 14.5f, 17.0f, 19.0f, 21.0f, 23.0f, 25.0f, 27.5f, 29.5f };
        float[] vd = { 1.9f, 1.4f,  1.9f,  2.2f,  1.9f,  1.9f,  1.9f,  1.8f,  2.4f,  1.9f,  3.2f  };
        int[]   vn = { 64,   66,    67,    62,    64,    67,    71,    69,    67,    66,    64    };
        for (int k = 0; k < vb.Length; k++)
        {
            int prev = k > 0 ? vn[k - 1] : vn[k];
            AddLegatoString(buf, vb[k] * beat, vd[k] * beat, MidiToFreq(vn[k]), 0.105f, 15f, 0.24f,
                isCello: false, startFreqOverride: MidiToFreq(prev));
        }

        AddPadChord(buf, bars * barDur, 4.2f, new[] { 40, 47, 52, 59 }, 0.095f, 0.7f, 2.6f, 0.18f);

        ApplyHallReverb(buf, wetMix: 0.40f, feedback: 0.82f, damp: 0.38f, seamlessLoop: false);
        ApplyPhraseFade(buf, 2.2f, 3.2f);
        return CreateMonoClip("Music_ExploreDay_1", buf);
    }

    /// <summary>Day 2: "Glass Horizon" — C Lydian / G Mixolydian beatless ambient ocean swells & glass bells (~32s).</summary>
    private static AudioClip BuildDayStillWater()
    {
        const float barDur = 4.6f;
        const int bars = 6;
        float dur = bars * barDur + 4.8f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        int[][] chords =
        {
            new[] { 48, 55, 59, 62, 64 }, // Cmaj9
            new[] { 47, 55, 59, 62, 67 }, // G/B
            new[] { 45, 52, 55, 60, 62 }, // Am9
            new[] { 41, 48, 55, 59, 64 }, // Fmaj9#11
            new[] { 48, 55, 59, 62, 66 }, // Cmaj9#11
            new[] { 43, 50, 57, 59, 62 }  // G6/9
        };
        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 1.8f, chords[bar], 0.125f, 1.9f, 2.2f, 0.14f);
        }

        // Deliberate, crystalline glass/celesta droplets echoing across flat water
        float[] bt = { 1.4f, 3.6f, 6.2f, 8.8f, 11.4f, 14.9f, 17.2f, 20.1f, 23.0f, 25.8f, 28.4f };
        int[]   bn = { 76,   79,   74,   71,   72,    79,    78,    76,    74,    71,    76    };
        for (int k = 0; k < bt.Length; k++)
        {
            float f = MidiToFreq(bn[k]);
            AddMistyRhodesNote(buf, bt[k], 4.2f, f * 0.5f, 0.08f);
            AddMusicBoxNote(buf, bt[k] + 0.03f, 3.4f, f, 0.065f, 1.002f);
        }

        AddPadChord(buf, bars * barDur, 4.4f, new[] { 48, 55, 59, 64 }, 0.10f, 0.9f, 2.8f, 0.12f);

        ApplyHallReverb(buf, wetMix: 0.46f, feedback: 0.85f, damp: 0.40f, seamlessLoop: false);
        ApplyPhraseFade(buf, 2.8f, 3.4f);
        return CreateMonoClip("Music_ExploreDay_2", buf);
    }

    /// <summary>Day 3: "Weathered Moorings" — F#m / Asus2 coastal folk guitar fifths & warm cantabile solo cello (~32s).</summary>
    private static AudioClip BuildDayWeatheredMoorings()
    {
        float beat = 60f / 66f;
        float barDur = beat * 4f;
        const int bars = 8;
        float dur = bars * barDur + 4.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        int[][] chords =
        {
            new[] { 42, 49, 54, 57, 61 }, // F#m7
            new[] { 38, 45, 52, 54, 57 }, // Dmaj9
            new[] { 45, 52, 57, 59, 64 }, // Asus2
            new[] { 40, 47, 52, 56, 59 }, // E
            new[] { 42, 49, 54, 57, 61 }, // F#m7
            new[] { 38, 45, 50, 54, 61 }, // Dmaj7
            new[] { 40, 47, 52, 57, 59 }, // Esus4
            new[] { 42, 49, 54, 57, 61 }  // F#m
        };

        for (int bar = 0; bar < bars; bar++)
        {
            int[] c = chords[bar];
            float b0 = bar * barDur;
            AddAcousticGuitarNote(buf, b0, beat * 3.6f, MidiToFreq(c[0]), 0.15f);
            AddAcousticGuitarNote(buf, b0 + beat * 0.75f, beat * 2.8f, MidiToFreq(c[1]), 0.11f);
            AddAcousticGuitarNote(buf, b0 + beat * 1.5f, beat * 2.6f, MidiToFreq(c[3]), 0.105f);
            AddAcousticGuitarNote(buf, b0 + beat * 2.75f, beat * 2.2f, MidiToFreq(c[4]), 0.10f);
            AddPadChord(buf, b0, barDur + 0.8f, new[] { c[1], c[2], c[3] }, 0.055f, 1.2f, 1.3f, 0.14f);
        }

        // Warm cantabile solo cello melody
        float[] cb = { 4.0f, 6.0f, 8.0f, 10.5f, 12.0f, 16.5f, 18.5f, 20.0f, 22.5f, 24.0f, 26.5f, 28.0f };
        float[] cd = { 1.9f, 1.9f, 2.4f, 1.4f,  3.2f,  1.9f,  1.4f,  2.4f,  1.4f,  2.4f,  1.4f,  3.8f  };
        int[]   cn = { 61,   57,   59,   61,    56,    61,    64,    62,    59,    57,    56,    54    };
        for (int k = 0; k < cb.Length; k++)
        {
            int prev = k > 0 ? cn[k - 1] : cn[k];
            AddLegatoString(buf, cb[k] * beat, cd[k] * beat, MidiToFreq(cn[k]), 0.125f, 15f, 0.24f,
                isCello: true, startFreqOverride: MidiToFreq(prev));
        }

        ApplyHallReverb(buf, wetMix: 0.35f, feedback: 0.80f, damp: 0.38f, seamlessLoop: false);
        ApplyPhraseFade(buf, 1.8f, 3.0f);
        return CreateMonoClip("Music_ExploreDay_3", buf);
    }

    /// <summary>Night 0: "Something Beneath" — B Phrygian sub-aquatic bass drone, waterphone & detuned plucks (~30s).</summary>
    private static AudioClip BuildNightUndertow()
    {
        const float dur = 30f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Deep pulsing sub-aquatic B1 + F#2 bowed drone
        AddPadChord(buf, 0f, dur, new[] { 35, 42, 47 }, 0.135f, 3.5f, 4.0f, 0.16f);
        AddLegatoString(buf, 5.0f, 6.5f, MidiToFreq(48), 0.065f, 5f, 1.6f, isCello: true);  // Rubbing C3 Phrygian b2
        AddLegatoString(buf, 18.5f, 6.5f, MidiToFreq(48), 0.065f, 5f, 1.6f, isCello: true);

        // Eerie waterphone rod swells emerging out of the fog
        AddWaterphoneSwell(buf, 3.2f, 5.0f, MidiToFreq(60), MidiToFreq(59), 0.048f);
        AddWaterphoneSwell(buf, 13.8f, 5.4f, MidiToFreq(66), MidiToFreq(67), 0.045f);
        AddWaterphoneSwell(buf, 22.5f, 4.8f, MidiToFreq(60), MidiToFreq(58.6f), 0.042f);

        // Sparse detuned low harp plucks
        float[] times = { 2.4f, 4.6f, 8.8f, 10.9f, 16.4f, 19.2f, 24.0f, 26.1f };
        float[] notes = { 59f,  60f,  57.9f, 54f,  60f,   58.9f, 55f,   54f   };
        for (int k = 0; k < times.Length; k++)
            AddPluckedNote(buf, times[k], 3.4f, MidiToFreq(notes[k]), 0.095f, 0.28f);

        AddChoirPad(buf, 14.5f, 10.5f, new[] { 47, 54, 55 }, 0.055f, 3.2f, 3.5f, darkOoh: true);

        ApplyHallReverb(buf, wetMix: 0.48f, feedback: 0.86f, damp: 0.44f, seamlessLoop: false);
        ApplyPhraseFade(buf, 3.0f, 4.0f);
        return CreateMonoClip("Music_ExploreNight_0", buf);
    }

    /// <summary>Night 1: "Lantern on Black Water" — F# Minor / Locrian shivering tremolo strings & cello warning (~30s).</summary>
    private static AudioClip BuildNightBlackWater()
    {
        float beat = 60f / 58f;
        float barDur = beat * 4f;
        const int bars = 6;
        float dur = bars * barDur + 4.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        int[][] chords =
        {
            new[] { 42, 49, 54, 57 }, // F#m
            new[] { 38, 50, 56, 61 }, // Dmaj7#11 (tritone!)
            new[] { 44, 50, 54, 59 }, // G#ø7
            new[] { 37, 49, 53, 56 }, // C#7(b9)
            new[] { 42, 49, 54, 57 }, // F#m
            new[] { 37, 44, 50, 53 }  // C#7b5
        };

        for (int bar = 0; bar < bars; bar++)
        {
            int[] c = chords[bar];
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 0.8f, c, 0.11f, 0.9f, 1.1f, 0.28f, tremoloHz: 6.2f);
            // Creeping pizzicato bass footsteps
            AddPluckedNote(buf, b0 + 0.1f, beat * 2.2f, MidiToFreq(c[0] - 12), 0.13f, 0.18f);
            AddPluckedNote(buf, b0 + beat * 2.5f, beat * 1.8f, MidiToFreq(c[0] - 5), 0.09f, 0.18f);
        }

        // Ominous low cello motif
        float[] cb = { 4.5f, 6.5f, 8.5f, 13.0f, 15.0f, 17.0f, 19.5f, 21.5f };
        int[]   cn = { 54,   56,   57,   56,    54,    50,    53,    49    };
        for (int k = 0; k < cb.Length; k++)
            AddLegatoString(buf, cb[k] * beat, beat * 2.1f, MidiToFreq(cn[k]), 0.105f, 10f, 0.32f, isCello: true);

        AddMusicBoxNote(buf, 2.2f * barDur, 3.6f, MidiToFreq(74.15f), 0.055f, 1.011f);
        AddMusicBoxNote(buf, 4.6f * barDur, 3.6f, MidiToFreq(73.0f), 0.055f, 1.011f);

        ApplyHallReverb(buf, wetMix: 0.44f, feedback: 0.84f, damp: 0.42f, seamlessLoop: false);
        ApplyPhraseFade(buf, 2.4f, 3.2f);
        return CreateMonoClip("Music_ExploreNight_1", buf);
    }

    /// <summary>Night 2: "Whispers in the Swell" — D Phrygian dark vocal breaths, cold tritone glass & detuned tines (~30s).</summary>
    private static AudioClip BuildNightWhispersInSwell()
    {
        const float dur = 30f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        AddPadChord(buf, 0f, 16f, new[] { 38, 45, 50, 51 }, 0.11f, 3.0f, 3.5f, 0.18f);  // D + Eb rub
        AddPadChord(buf, 13f, 17f, new[] { 36, 43, 48, 54 }, 0.11f, 3.2f, 4.0f, 0.18f); // C + F# tritone

        AddChoirPad(buf, 3.0f, 10.0f, new[] { 50, 58, 62 }, 0.07f, 2.8f, 3.0f, darkOoh: true);
        AddChoirPad(buf, 16.0f, 10.5f, new[] { 49, 55, 61 }, 0.07f, 2.8f, 3.2f, darkOoh: true);

        float[] bt = { 2.0f, 5.4f, 9.2f, 14.0f, 18.2f, 21.8f, 24.6f };
        float[] bn = { 69f,  70f,  63.8f, 67f,  63f,   61.8f, 62f   };
        for (int k = 0; k < bt.Length; k++)
            AddMistyRhodesNote(buf, bt[k], 4.0f, MidiToFreq(bn[k]), 0.085f);

        AddWaterphoneSwell(buf, 10.5f, 4.8f, MidiToFreq(63), MidiToFreq(62), 0.042f);

        ApplyHallReverb(buf, wetMix: 0.50f, feedback: 0.87f, damp: 0.45f, seamlessLoop: false);
        ApplyPhraseFade(buf, 3.0f, 4.0f);
        return CreateMonoClip("Music_ExploreNight_2", buf);
    }

    // =========================================================================
    // 3. PSYCHOLOGICAL DREAD & CABIN BACKSTORY FLASHBACKS
    // =========================================================================

    /// <summary>Psychological Dread / Body Part Catch (24s fallback loop; Resources/Audio/Music_DreadHorror.wav overrides if present).</summary>
    public static AudioClip BuildMusicDreadHorror()
    {
        EnsureMusicTables();
        const float dur = 24.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(1013);
        float lpNoise = 0f, bpNoise = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float bend = Mathf.Sin(2f * Mathf.PI * t / dur) * 2.2f;
            float f1 = 41.2f + bend * 0.4f;
            float f2 = 43.65f - bend * 0.55f;
            float drone = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.22f
                        + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.19f
                        + Mathf.Sin(2f * Mathf.PI * (f2 * 2.01f) * t) * 0.07f;

            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lpNoise += (w - lpNoise) * 0.15f;
            bpNoise += (lpNoise - bpNoise) * 0.045f;
            float whisperSwell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (t / 4.0f - 0.25f)), 3f);
            buf[i] += drone + (lpNoise - bpNoise) * whisperSwell * 0.15f;
        }

        AddWaterphoneSwell(buf, 2.5f, 4.8f, MidiToFreq(61), MidiToFreq(60), 0.055f);
        AddWaterphoneSwell(buf, 13.5f, 5.2f, MidiToFreq(67), MidiToFreq(65.5f), 0.055f);

        float[] times = { 1.1f, 3.8f, 7.2f, 8.4f, 12.2f, 15.8f, 19.4f, 21.6f };
        float[] notes = { 74f,  75f,  81f,  74.3f, 80f,  73.7f, 78.4f, 74.1f };
        for (int k = 0; k < times.Length; k++)
            AddMusicBoxNote(buf, times[k], 2.8f, MidiToFreq(notes[k]), 0.105f, 1.014f);

        ApplyHallReverb(buf, wetMix: 0.44f, feedback: 0.84f, damp: 0.42f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_DreadHorror", buf);
    }

    /// <summary>Ending 1 Cabin Flashback ("MEMORY — THAT NIGHT" / "THE BREAK-IN"):
    /// 32s 8-bar B-minor claustrophobic dread pulse, high harmonic thread & halting child's music-box.</summary>
    public static AudioClip BuildMusicBackstoryTragedy()
    {
        EnsureMusicTables();
        const float dur = 32.0f;
        const float barDur = 4.0f;
        const int bars = 8;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // B minor A/B dread progression: Bm -> Gmaj7#11 -> Em9 -> F#7b9 | G -> Cmaj7 -> C#ø7 -> F#7sus4
        int[] bassRoots = { 35, 31, 28, 30, 31, 36, 37, 30 };
        int[][] padChords =
        {
            new[] { 47, 54, 59 }, new[] { 43, 50, 58 }, new[] { 40, 47, 54 }, new[] { 42, 49, 55 },
            new[] { 43, 50, 59 }, new[] { 48, 55, 59 }, new[] { 49, 55, 59 }, new[] { 42, 52, 54 }
        };

        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 0.8f, padChords[bar], 0.14f, 1.1f, 1.3f, 0.16f);
            AddLegatoString(buf, b0, barDur, MidiToFreq(bassRoots[bar] + 12), 0.12f, 5f, 0.8f, isCello: true);
        }

        // Muffled floorboard dread pulse every 2.0s + faint high violin harmonic thread in Part B
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float beatT = t % 2.0f;
            float throb = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(58f, 29f, Mathf.Clamp01(beatT * 4.5f)) * beatT)
                        * Mathf.Exp(-beatT * 8.2f) * 0.22f;
            buf[i] += throb;
        }
        AddLegatoString(buf, 16.5f, 7.0f, MidiToFreq(78), 0.045f, 6f, 1.8f); // Tense high F#5 harmonic thread
        AddLegatoString(buf, 24.5f, 6.8f, MidiToFreq(76), 0.045f, 6f, 1.8f);

        // Fragile, slightly flat wind-up nursery music-box halting mid-phrase
        float[] boxTimes = { 0.8f, 2.5f, 4.9f, 6.8f, 9.2f, 11.4f, 14.2f, 17.0f, 19.1f, 21.8f, 24.4f, 26.8f, 29.4f };
        float[] boxNotes = { 59f,  62f,  66f,  64f,  59f,  58.8f, 55f,   59f,   62f,   67f,   66f,   61.8f, 58f   };
        for (int k = 0; k < boxTimes.Length; k++)
            AddMusicBoxNote(buf, boxTimes[k], 3.1f, MidiToFreq(boxNotes[k]), 0.13f, 1.008f);

        ApplyHallReverb(buf, wetMix: 0.42f, feedback: 0.83f, damp: 0.44f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_BackstoryTragedy", buf);
    }

    /// <summary>Ending 1 Backstory Discovery ("MEMORY — WALKING HOME" / "TOO LATE"):
    /// 32s 8-bar chamber-string adagio in B minor — grieving cello/viola swells & weeping solo violin lament.</summary>
    public static AudioClip BuildMusicBackstoryLament()
    {
        EnsureMusicTables();
        const float dur = 32.0f;
        const float barDur = 4.0f;
        const int bars = 8;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Bm -> Bm/A -> Gmaj7 -> F#7 | Em7 -> Bm/D -> C#ø7 -> F#7
        int[] celloRoots = { 35, 33, 31, 30, 28, 38, 37, 30 };
        int[][] stringPads =
        {
            new[] { 47, 54, 59 }, new[] { 45, 54, 59 }, new[] { 43, 50, 59 }, new[] { 42, 49, 58 },
            new[] { 40, 47, 55 }, new[] { 50, 54, 59 }, new[] { 49, 55, 59 }, new[] { 42, 52, 58 }
        };

        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 0.7f, stringPads[bar], 0.16f, 0.9f, 1.1f, 0.24f);
            AddLegatoString(buf, b0, barDur + 0.1f, MidiToFreq(celloRoots[bar] + 12), 0.16f, 12f, 0.35f, isCello: true);
        }

        // Expressive 16-phrase weeping solo violin lament (climbs in Part B to D5/E5 cry of grief)
        int[] violinMel = { 66, 62, 61, 59, 62, 59, 58, 54, 67, 66, 71, 69, 67, 66, 64, 61 };
        for (int k = 0; k < violinMel.Length; k++)
        {
            int prev = k > 0 ? violinMel[k - 1] : violinMel[k];
            float amp = k >= 8 ? 0.195f : 0.165f;
            AddLegatoString(buf, k * 2.0f, 2.08f, MidiToFreq(violinMel[k]), amp, 22f, 0.18f,
                isCello: false, startFreqOverride: MidiToFreq(prev));
        }

        ApplyHallReverb(buf, wetMix: 0.42f, feedback: 0.83f, damp: 0.36f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_BackstoryLament", buf);
    }

    // =========================================================================
    // 4. BOSS FIGHT — "THE DROWNED WIFE'S WRATH" (Acts I, II, III)
    //    16-bar A/B Dark Symphonic Horror-Action in C# Phrygian Dominant / C#m
    //      Act I  (118 BPM): Stalking oceanic dread — taiko, waterphone, 3+3+2 cellos, low brass
    //      Act II (132 BPM): Unleashed fury — war drums, wave hits, brass stabs, gothic choir & horn theme
    //      Act III(144 BPM): Abyssal climax — double-time drums, 16th violins, full choir & tragic solo violin
    // =========================================================================

    public static AudioClip BuildMusicBossAct(int act)
    {
        EnsureMusicTables();
        float bpm = act >= 3 ? 144f : (act == 2 ? 132f : 118f);
        float beat = 60f / bpm;
        const int bars = 16;
        float barDur = beat * 4f;
        float dur = barDur * bars;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(5200 + act * 173);

        // 16-bar C# Phrygian Dominant / C# Harmonic Minor dramatic architecture:
        // Section A (bars 0..7) : C#m -> Dmaj -> C#m -> Bm | A -> G#7 -> Dmaj -> G#7
        // Section B (bars 8..15): F#m -> Dmaj -> C#m -> A  | Bm -> G#7 -> A    -> G#7(b9)
        int[] roots  = { 37, 38, 37, 35, 33, 32, 38, 32, 30, 38, 37, 33, 35, 32, 33, 32 };
        int[] thirds = {  3,  4,  3,  3,  4,  4,  4,  4,  3,  4,  3,  4,  3,  4,  4,  4 };
        int[] riff   = {  0,  0, 12,  0,  0,  1,  0,  7 };

        // 1. Driving 3+3+2 spiccato low strings (cellos & contrabasses)
        for (int bar = 0; bar < bars; bar++)
        {
            bool secB = bar >= 8;
            for (int s = 0; s < 8; s++)
            {
                bool accent = s == 0 || s == 3 || s == 6;
                if (act == 1 && !secB && !accent && (s % 2 == 1)) continue;

                float st = bar * barDur + s * beat * 0.5f;
                int midi = roots[bar] + 12 + riff[s];
                float a = (accent ? 0.30f : 0.19f) * (act >= 3 ? 1.10f : 1.0f);
                AddFastSpiccatoString(buf, st, beat * 0.43f, MidiToFreq(midi), a, rng, act >= 2 ? 0.34f : 0.25f);

                if (act >= 2 && accent)
                {
                    AddFastSpiccatoString(buf, st, beat * 0.43f, MidiToFreq(midi - 12), a * 0.72f, rng, 0.22f);
                }
                if (act >= 2 && (s == 0 || s == 3))
                {
                    AddFastSpiccatoString(buf, st + beat * 0.25f, beat * 0.21f, MidiToFreq(roots[bar] + 12), a * 0.62f, rng, 0.28f);
                }
            }
        }

        // 2. Orchestral War Percussion + Pressurized Ocean Wave Impacts
        for (int b = 0; b < bars * 4; b++)
        {
            int bar = b / 4;
            int bib = b % 4;
            float bt = b * beat;
            bool secB = bar >= 8;

            // Taut metallic hull/clock tension ticks
            AddDrumHit(buf, bt, 1850f, 0.045f, 68f, rng, 0.90f);
            if (act >= 2 || secB)
                AddDrumHit(buf, bt + beat * 0.5f, 2150f, 0.032f, 72f, rng, 0.90f);

            // Deep chest-rattling taiko war downbeat
            if (bib == 0)
                AddDrumHit(buf, bt, 43f, 0.64f, 6.2f, rng, 0.32f);

            if (act == 1)
            {
                // Stalking syncopated hull boom + eerie splash
                if (bib == 1) AddDrumHit(buf, bt + beat * 0.5f, 50f, 0.42f, 8.2f, rng, 0.30f);
                if (bib == 3 && (secB || bar % 2 == 1))
                {
                    AddWaterImpactPerc(buf, bt, 0.20f, rng);
                    AddDrumHit(buf, bt + beat * 0.5f, 68f, 0.32f, 11f, rng, 0.44f);
                }
                if (secB && (bib == 1 || bib == 3))
                    AddDrumHit(buf, bt, 142f, 0.26f, 15f, rng, 0.68f);
            }
            else
            {
                // Act II & III: Relentless combat drive
                if (bib == 2) AddDrumHit(buf, bt, 48f, 0.52f, 7.8f, rng, 0.35f);
                if (bib == 1) AddDrumHit(buf, bt + beat * 0.5f, 52f, 0.44f, 9.2f, rng, 0.34f);
                if (bib == 1 || bib == 3)
                {
                    AddDrumHit(buf, bt, 146f, act >= 3 ? 0.44f : 0.39f, 14.5f, rng, 0.70f);
                    AddWaterImpactPerc(buf, bt + beat * 0.5f, act >= 3 ? 0.26f : 0.22f, rng);
                }
                if (bib == 3)
                    AddDrumHit(buf, bt + beat * 0.5f, 76f, 0.32f, 12.5f, rng, 0.50f);
            }

            if (act >= 3)
            {
                // Act III: Thundering double-time war-toms & 4-bar phrase turnaround war rolls
                AddDrumHit(buf, bt + beat * 0.25f, 90f, 0.24f, 16f, rng, 0.58f);
                AddDrumHit(buf, bt + beat * 0.75f, 64f, 0.31f, 14f, rng, 0.54f);
                if (bar % 4 == 3 && bib >= 2)
                {
                    for (int r = 0; r < 4; r++)
                        AddDrumHit(buf, bt + r * beat * 0.25f, 116f + r * 14f, 0.23f + r * 0.03f, 20f, rng, 0.66f);
                }
            }
        }

        // 3. Pulsing dark sub-bass foundation (+ Act III abyssal sub-tremor)
        double stepScale = WaveSize / (double)SampleRate;
        double phSub = 0.0, phSaw = 0.0;
        float bassLp = 0f;
        float bassGain = act == 1 ? 0.25f : 0.31f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / barDur), 0, bars - 1);
            float eighthPhase = Mathf.Repeat(t / (beat * 0.5f), 1f);
            float pulseEnv = Mathf.Clamp01(eighthPhase / 0.055f) * Mathf.Exp(-eighthPhase * 2.3f);

            float fB = MidiToFreq(roots[bar]);
            float raw = SampleTable(WaveDarkBrass, phSaw) * 0.65f + SampleTable(WaveSine, phSub) * 0.50f;
            phSaw += fB * stepScale;
            phSub += (fB * 0.5f) * stepScale;

            bassLp += (raw - bassLp) * Mathf.Lerp(0.09f, 0.28f, pulseEnv);
            float v = (float)Math.Tanh(bassLp * 1.45f) * (0.26f + 0.74f * pulseEnv) * bassGain;
            if (act >= 3)
            {
                v += WaveSine[((int)phSub) & WaveMask] * (0.14f + 0.09f * Mathf.Sin(t * 20f));
            }
            buf[i] += v;
        }

        // 4. Cinematic Low/Mid Brass Architecture
        for (int bar = 0; bar < bars; bar++)
        {
            int r = roots[bar] + 12;
            int[] tri = { r, r + thirds[bar], r + 7 };
            float b0 = bar * barDur;
            for (int k = 0; k < tri.Length; k++)
            {
                float f = MidiToFreq(tri[k]);
                if (act == 1)
                {
                    if (bar >= 8 || bar % 2 == 1)
                        AddBrassVoice(buf, b0 + beat * 1.8f, beat * 2.1f, f, bar >= 8 ? 0.078f : 0.058f, 0.25f);
                }
                else if (act == 2)
                {
                    AddBrassVoice(buf, b0, beat * 0.65f, f, 0.085f, 0.03f);
                    AddBrassVoice(buf, b0 + beat * 1.5f, beat * 0.55f, f, 0.068f, 0.03f);
                    if (bar >= 8)
                        AddBrassVoice(buf, b0 + beat * 2.0f, beat * 1.95f, f, 0.072f, 0.14f);
                }
                else
                {
                    AddBrassVoice(buf, b0, barDur * 0.94f, f, 0.080f, 0.08f);
                }
            }
        }

        // 5. High-String Ostinatos (Act II Section B -> Act III blazing 16th-note full storm)
        if (act >= 2)
        {
            int[] pat = { 0, 1, 2, 3, 2, 1, 3, 2 };
            for (int bar = 0; bar < bars; bar++)
            {
                if (act == 2 && bar < 8) continue;
                int r = roots[bar] + 24;
                int[] tones = { r, r + thirds[bar], r + 7, r + (bar % 2 == 0 ? 8 : 12) };
                int steps = act >= 3 ? 16 : 8;
                float stepDur = barDur / steps;
                for (int s = 0; s < steps; s++)
                {
                    AddFastSpiccatoString(buf, bar * barDur + s * stepDur, stepDur * 0.86f,
                        MidiToFreq(tones[pat[s & 7]]), act >= 3 ? 0.095f : 0.115f, rng, 0.38f);
                }
            }
        }

        // 6. Gothic Dark Choir (Act II Section B "ooh", Act III full 16-bar "aah" choir)
        if (act >= 2)
        {
            for (int bar = 0; bar < bars; bar++)
            {
                if (act == 2 && bar < 8) continue;
                int r = roots[bar] + 24;
                AddChoirPad(buf, bar * barDur, barDur + 0.3f, new[] { r - 5, r, r + thirds[bar] },
                    act >= 3 ? 0.135f : 0.105f, 0.35f, 0.45f, darkOoh: act == 2);
            }
        }

        // 7. Distinct Act Lead Voices (horror waterphone/harmonics -> tragic horn call -> soaring desperate violin climax)
        if (act == 1)
        {
            // Stalking oceanic horror: sliding waterphone & eerie high violin glissandi
            AddWaterphoneSwell(buf, 1.5f * barDur, barDur * 1.8f, MidiToFreq(73), MidiToFreq(74), 0.055f);
            AddWaterphoneSwell(buf, 5.5f * barDur, barDur * 1.8f, MidiToFreq(76), MidiToFreq(74), 0.055f);
            int[] eerie = { 73, 74, 76, 73, 77, 74, 73, 72 };
            for (int k = 0; k < eerie.Length; k++)
            {
                AddLegatoString(buf, (k * 2 + 0.5f) * barDur, barDur * 1.5f, MidiToFreq(eerie[k]), 0.065f, 12f, 0.45f);
            }
        }
        else if (act == 2)
        {
            // Section A eerie violin stabs -> Section B commanding, tragic French-horn battle theme
            AddWaterphoneSwell(buf, 3.0f * barDur, barDur * 1.6f, MidiToFreq(74), MidiToFreq(73), 0.05f);
            float b8 = 8 * barDur;
            float[] hb = { 0f, 1.5f, 2f, 4f, 6f, 8f, 9.5f, 10f, 12f, 14f, 16f, 17.5f, 18f, 20f, 22f, 24f, 26f, 28f };
            float[] hd = { 1.4f, 0.5f, 1.9f, 1.9f, 1.9f, 1.4f, 0.5f, 1.9f, 1.9f, 1.9f, 1.4f, 0.5f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f, 3.6f };
            int[]   hn = { 61, 62, 64, 61, 56, 61, 62, 66, 64, 61, 62, 61, 59, 57, 56, 57, 59, 56 };
            for (int k = 0; k < hb.Length; k++)
                AddBrassVoice(buf, b8 + hb[k] * beat, hd[k] * beat, MidiToFreq(hn[k]), 0.135f, 0.06f);
        }
        else
        {
            // Act III: Soaring, heartbreakingly desperate 32-note solo violin + octave cello theme across all 16 bars!
            int[] mel =
            {
                73, 74, 76, 73, 69, 71, 73, 68,   73, 74, 77, 76, 74, 73, 71, 68,
                69, 73, 76, 77, 76, 73, 74, 78,   80, 78, 77, 74, 73, 71, 72, 73
            };
            for (int k = 0; k < mel.Length; k++)
            {
                int prev = k > 0 ? mel[k - 1] : mel[k];
                float st = k * beat * 2f;
                AddLegatoString(buf, st, beat * 2f + 0.06f, MidiToFreq(mel[k]), 0.175f, 24f, 0.06f,
                    isCello: false, startFreqOverride: MidiToFreq(prev));
                AddLegatoString(buf, st, beat * 2f + 0.06f, MidiToFreq(mel[k] - 12), 0.085f, 15f, 0.07f,
                    isCello: true, startFreqOverride: MidiToFreq(prev - 12));
            }
        }

        // 8. Dramatic cymbal/ocean swell riser into the loop downbeat
        AddNoiseRiser(buf, (bars - 1) * barDur, barDur, act >= 3 ? 0.19f : 0.13f, rng);

        ApplyHallReverb(buf, wetMix: 0.24f, feedback: 0.74f, damp: 0.36f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 5);
        return CreateMonoClip($"Music_BossAct{act}", buf);
    }

    // =========================================================================
    // 5. ENDING 1 — "CLEAR WATERS" (3 Seamless Stages Sharing One 8-Bar F-Major Arc)
    // =========================================================================

    private static readonly int[][] Ending1Chords =
    {
        new[] { 41, 53, 57, 60, 64 }, // Fmaj7
        new[] { 40, 48, 55, 60, 64 }, // C/E
        new[] { 38, 50, 57, 60, 65 }, // Dm7
        new[] { 46, 53, 58, 62, 65 }, // Bbmaj7
        new[] { 45, 52, 57, 60, 64 }, // Am7
        new[] { 38, 50, 53, 57, 62 }, // Dm
        new[] { 43, 50, 55, 58, 62 }, // Gm7
        new[] { 36, 48, 53, 55, 60 }  // C7sus4 -> resolves warmly back to Fmaj7
    };

    private static readonly float[] Ending1MelBeats =
    {
        0.5f, 2.0f, 3.0f, 4.5f, 6.0f, 7.0f, 8.5f, 10.0f, 11.25f, 12.5f, 14.0f, 15.0f,
        16.5f, 18.0f, 19.0f, 20.5f, 22.0f, 23.0f, 24.5f, 26.0f, 27.25f, 28.5f, 30.0f, 31.0f
    };

    private static readonly int[] Ending1MelNotes =
    {
        69, 67, 65, 64, 67, 72, 69, 65, 64, 62, 65, 67,
        72, 70, 69, 67, 65, 69, 74, 72, 69, 67, 65, 67
    };

    public static AudioClip BuildMusicEnding1ClearWaters() => BuildEnding1Theme("Music_Ending1_ClearWaters", 0);
    public static AudioClip BuildMusicEnding1BasementKeepsakes() => BuildEnding1Theme("Music_Ending1_BasementKeepsakes", 1);
    public static AudioClip BuildMusicEnding1GraveElegy() => BuildEnding1Theme("Music_Ending1_GraveElegy", 2);

    private static AudioClip BuildEnding1Theme(string name, int variant)
    {
        EnsureMusicTables();
        float beat = 60f / 62f;
        float barDur = beat * 4f;
        const int bars = 8;
        float dur = barDur * bars;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // 1. Intimate felt-piano chords & tender shared melody
        float chordAmp = variant == 1 ? 0.115f : (variant == 2 ? 0.145f : 0.175f);
        for (int bar = 0; bar < bars; bar++)
        {
            int[] c = Ending1Chords[bar];
            float b0 = bar * barDur;
            for (int k = 0; k < c.Length; k++)
            {
                AddFeltPianoNote(buf, b0 + k * 0.095f, beat * 4.2f, MidiToFreq(c[k]),
                    k == 0 ? chordAmp : chordAmp * 0.78f, 0.20f);
            }
            if (variant == 0)
            {
                AddFeltPianoNote(buf, b0 + beat * 2.5f, beat * 2.0f, MidiToFreq(c[2]), 0.095f, 0.18f);
            }
        }

        float melAmp = variant == 0 ? 0.215f : (variant == 1 ? 0.165f : 0.175f);
        for (int k = 0; k < Ending1MelBeats.Length; k++)
        {
            AddFeltPianoNote(buf, Ending1MelBeats[k] * beat, beat * 2.5f, MidiToFreq(Ending1MelNotes[k]), melAmp, 0.23f);
        }

        // 2. Progressive string & guitar orchestration across the 3 Ending 1 stages
        if (variant == 0)
        {
            // Stage 1 (The Truth): whisper-soft high strings gently breathe in during bars 5–8
            for (int bar = 4; bar < bars; bar++)
            {
                int[] c = Ending1Chords[bar];
                AddPadChord(buf, bar * barDur, barDur + 0.7f, new[] { c[1] + 12, c[2] + 12, c[3] + 12 }, 0.055f, 1.5f, 1.2f, 0.12f);
            }
        }
        else if (variant == 1)
        {
            // Stage 2 (Basement Keepsakes): warm chamber strings + intimate fingerpicked acoustic guitar
            for (int bar = 0; bar < bars; bar++)
            {
                int[] c = Ending1Chords[bar];
                float b0 = bar * barDur;
                AddPadChord(buf, b0, barDur + 0.6f, new[] { c[0], c[1], c[2], c[3] }, 0.095f, 1.0f, 1.0f, 0.18f);
                int[] arp = { c[0], c[1], c[2], c[3], c[4], c[3], c[2], c[1] };
                for (int s = 0; s < 8; s++)
                {
                    AddAcousticGuitarNote(buf, b0 + s * beat * 0.5f, beat * 2.2f, MidiToFreq(arp[s]), 0.13f);
                }
            }
        }
        else
        {
            // Stage 3 (Graveyard Finale): cathartic full chamber strings, solo violin + warm solo cello duet & guitar
            for (int bar = 0; bar < bars; bar++)
            {
                int[] c = Ending1Chords[bar];
                float b0 = bar * barDur;
                AddPadChord(buf, b0, barDur + 0.6f, new[] { c[0], c[1], c[2], c[3] }, 0.12f, 0.9f, 1.0f, 0.22f);
                AddLegatoString(buf, b0, barDur + 0.1f, MidiToFreq(c[0] + 12), 0.115f, 12f, 0.32f, isCello: true);
                int[] g = { c[0], c[2], c[3], c[4] };
                for (int s = 0; s < 4; s++)
                {
                    AddAcousticGuitarNote(buf, b0 + s * beat, beat * 2.4f, MidiToFreq(g[s]), 0.08f);
                }
            }

            int[] violin = { 69, 72, 76, 74, 72, 69, 74, 77, 77, 76, 74, 72, 70, 74, 76, 77 };
            for (int k = 0; k < violin.Length; k++)
            {
                int prev = k > 0 ? violin[k - 1] : violin[k];
                float amp = k < 8 ? 0.135f : 0.165f;
                AddLegatoString(buf, k * beat * 2f, beat * 2f + 0.08f, MidiToFreq(violin[k]), amp, 18f, 0.22f,
                    isCello: false, startFreqOverride: MidiToFreq(prev));
            }
        }

        ApplyHallReverb(buf, wetMix: variant == 2 ? 0.42f : 0.36f, feedback: 0.82f, damp: 0.36f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip(name, buf);
    }

    // =========================================================================
    // 6. ENDING 2 — "THE PILL'S LIE" (~28.4s Sunny Major Illusion -> Rotting Minor)
    // =========================================================================

    public static AudioClip BuildMusicEnding2PillsLie()
    {
        EnsureMusicTables();
        float beat = 60f / 90f;
        float half = beat * 16f; // ~10.67s per 4-bar pass -> ~21.3s or let's use 21.33s 8-bar A/B
        float dur = half * 2f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(2291);

        // Pass 1: Bright, deceptively sweet C-Major vintage celesta & parlor guitar (C -> G -> Am -> F)
        float[] pass1Arp =
        {
            60f, 64f, 67f, 72f, 76f, 72f, 67f, 64f,
            55f, 59f, 62f, 67f, 71f, 67f, 62f, 59f,
            57f, 60f, 64f, 69f, 72f, 69f, 64f, 60f,
            53f, 57f, 60f, 65f, 69f, 65f, 60f, 57f
        };
        // Pass 2: The same nostalgic pattern, but major 3rds/6ths quietly curdle into C minor / G7b9 / Fm6
        // while the tape motor sags progressively flat!
        float[] pass2Arp =
        {
            60f, 63f, 67f, 72f, 75f, 72f, 67f, 63f,
            55f, 59f, 62f, 68f, 71f, 67f, 62f, 58.6f,
            56f, 60f, 63f, 68f, 72f, 68f, 63f, 59.5f,
            53f, 56f, 60f, 65f, 68f, 65f, 59.4f, 56f
        };

        for (int pass = 0; pass < 2; pass++)
        {
            float[] arp = pass == 0 ? pass1Arp : pass2Arp;
            for (int i = 0; i < arp.Length; i++)
            {
                float noteStart = pass * half + i * (beat * 0.5f);
                float sag = pass == 0 ? 0f : (0.14f + i * 0.014f);
                float wow = Mathf.Sin(i * 0.78f + pass * 1.9f) * (pass == 0 ? 0.09f : 0.36f)
                          + (pass == 1 && i % 7 == 5 ? -0.42f : 0f) - sag;
                float f = MidiToFreq(arp[i] + wow);
                AddMusicBoxNote(buf, noteStart, beat * 1.35f, f, 0.19f, 1.008f + pass * 0.015f);
                AddAcousticGuitarNote(buf, noteStart, beat * 1.1f, f * 0.5f, 0.095f);
            }
        }

        // Sunny warm C-major pad in Pass 1 -> curdled C-minor / F-minor pad + eerie high tritone ghost in Pass 2
        AddPadChord(buf, 0f, half + 0.4f, new[] { 48, 55, 60, 64 }, 0.075f, 1.0f, 1.2f, 0.14f);
        AddPadChord(buf, half, half, new[] { 48, 55, 60, 63 }, 0.080f, 1.0f, 1.2f, 0.14f);
        AddWaterphoneSwell(buf, half + 2.2f, 4.5f, MidiToFreq(78), MidiToFreq(77), 0.036f);

        // Creeping low minor-second dread sub-drone + vintage vinyl dust
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.20f;
            float pass2Weight = Mathf.SmoothStep(0.25f, 1.0f, Mathf.Clamp01(t / dur));
            float darkSub = (Mathf.Sin(2f * Mathf.PI * 46.25f * t) * 0.13f
                           + Mathf.Sin(2f * Mathf.PI * 49.00f * t) * 0.11f) * pass2Weight;
            float crackle = rng.NextDouble() < 0.0010 ? ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.19f) : 0f;
            buf[i] += darkSub + (w - lp) * 0.020f + crackle;
        }

        ApplyHallReverb(buf, wetMix: 0.28f, feedback: 0.76f, damp: 0.40f, seamlessLoop: true);

        // Scratched-needle stutters & damaged memory skips (subtle in Pass 1, heavier in Pass 2)
        float[] glitchTimes = { 3.6f, 8.2f, 12.1f, 14.8f, 17.3f, 19.6f };
        for (int g = 0; g < glitchTimes.Length; g++)
        {
            int start = Mathf.Clamp(Mathf.RoundToInt(glitchTimes[g] * SampleRate), 0, n - 1);
            int grainLen = Mathf.RoundToInt((g % 2 == 0 ? 0.062f : 0.046f) * SampleRate);
            int repeats = g < 2 ? 3 : 5;
            for (int r = 0; r < repeats; r++)
            {
                int dstBase = start + r * grainLen;
                for (int j = 0; j < grainLen && dstBase + j < n; j++)
                {
                    int srcIdx = Mathf.Clamp(start + (j % Mathf.Max(1, grainLen / 2)), 0, n - 1);
                    float s = Mathf.Round(buf[srcIdx] * 6f) / 6f;
                    float click = (j < 28) ? ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.24f) : 0f;
                    buf[dstBase + j] = s * 0.92f + click;
                }
            }
        }

        ApplyLoopCrossfade(buf, SampleRate / 3);
        return CreateMonoClip("Music_Ending2_PillsLie", buf);
    }

    // =========================================================================
    // 7. ENDING 3 — "CONSUMED BY THE DEEP" (40s Abyssal Dawn Lullaby in C Minor)
    // =========================================================================

    public static AudioClip BuildMusicEnding3Consumed()
    {
        EnsureMusicTables();
        const float dur = 40.0f;
        const float barDur = 5.0f;
        const int bars = 8;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];

        // Cm -> Abmaj7 -> Fm9 -> Gsus4 | Cm/Bb -> Abmaj7 -> Dø7 -> G7(b9)
        int[] subRoots = { 36, 32, 29, 31, 34, 32, 38, 31 };
        int[][] coldPads =
        {
            new[] { 48, 51, 55 }, new[] { 44, 48, 55 }, new[] { 41, 48, 51 }, new[] { 43, 48, 50 },
            new[] { 46, 51, 55 }, new[] { 44, 51, 55 }, new[] { 50, 53, 56 }, new[] { 43, 47, 51 }
        };

        for (int bar = 0; bar < bars; bar++)
        {
            float b0 = bar * barDur;
            AddPadChord(buf, b0, barDur + 1.4f, coldPads[bar], 0.12f, 2.0f, 2.2f, 0.12f);
        }

        // Deep cold sub-aquatic pressure drone underneath
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            int bar = Mathf.Clamp((int)(t / barDur), 0, bars - 1);
            float localT = t - bar * barDur;
            float swell = 0.45f + 0.55f * Mathf.Sin(Mathf.Clamp01(localT / barDur) * Mathf.PI);
            float fSub = MidiToFreq(subRoots[bar]);
            buf[i] += (Mathf.Sin(2f * Mathf.PI * (fSub * 0.5f) * t) * 0.24f
                     + Mathf.Sin(2f * Mathf.PI * fSub * t) * 0.28f) * swell * 0.24f;
        }

        // Slow, fragile crystal music-box & soft celesta dockside lullaby with long haunting silences
        float[] times = { 1.2f, 3.3f, 6.0f, 8.0f, 11.0f, 13.4f, 16.0f, 18.0f,
                          21.2f, 23.5f, 26.0f, 28.0f, 31.0f, 33.4f, 35.8f, 37.8f };
        float[] notes = { 72f,  75f,  79f,  74f,  72f,   68f,   74f,   71f,
                          72f,  75f,  80f,  79f,  75f,   72f,   74f,   67f  };
        for (int k = 0; k < times.Length; k++)
        {
            float f = MidiToFreq(notes[k]);
            AddMusicBoxNote(buf, times[k], 4.0f, f, 0.18f, 1.0042f);
            AddMistyRhodesNote(buf, times[k] + 0.02f, 3.8f, f * 0.5f, 0.075f);
            AddMusicBoxNote(buf, times[k] + 0.46f, 3.0f, f, 0.068f, 1.0055f);
            AddMusicBoxNote(buf, times[k] + 0.96f, 2.2f, f, 0.030f, 1.0070f);
        }

        // Part B (20s..39.5s): Distant submerged choir rising gently from the black water ("He's with them now")
        AddChoirPad(buf, 20.0f, 10.0f, new[] { 60, 63, 67 }, 0.060f, 3.6f, 3.6f, darkOoh: true);
        AddChoirPad(buf, 29.5f, 10.0f, new[] { 56, 60, 67 }, 0.058f, 3.4f, 4.2f, darkOoh: true);

        ApplyHallReverb(buf, wetMix: 0.50f, feedback: 0.87f, damp: 0.44f, seamlessLoop: true);
        ApplyLoopCrossfade(buf, SampleRate / 2);
        return CreateMonoClip("Music_Ending3_Consumed", buf);
    }
}
