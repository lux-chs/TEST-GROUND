using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 100% copyright-free procedural PCM DSP synthesizer for Deadweight / Blackwater Harbor.
/// Synthesizes adaptive music loops, ambient ocean/night beds, boat engine, gameplay/combat/boss SFX,
/// and tactile UI sounds in real time with soft-clipping limiting and zero external dependencies.
/// Also checks Resources/Audio/&lt;key&gt; first so optional local CC0 .ogg/.mp3/.wav files cleanly override any clip.
/// </summary>
public static partial class DeadweightAudioSynth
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

    /// <summary>Warm, intimate felt-piano note with soft hammer bloom and lush sustain pedal decay.</summary>
    private static void AddFeltPianoNote(float[] buf, float startSec, float durSec, float freq, float amp, float warmth = 0.22f)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        float alpha = Mathf.Clamp(warmth, 0.08f, 0.45f);
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.018f);
            float tailFade = 1f - Mathf.Clamp01((t - (durSec - 0.18f)) / 0.18f);
            float env = Mathf.Exp(-t * (1.85f / Mathf.Max(0.6f, durSec))) * tailFade;
            // Subtle sympathetic string detuning for authentic acoustic piano chorus
            float s = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.62f
                    + Mathf.Sin(2f * Mathf.PI * (freq * 1.0014f) * t) * 0.26f
                    + Mathf.Sin(2f * Mathf.PI * (freq * 2.0008f) * t) * 0.24f * Mathf.Exp(-t * 2.4f)
                    + Mathf.Sin(2f * Mathf.PI * (freq * 3.0015f) * t) * 0.09f * Mathf.Exp(-t * 4.8f);
            lp += (s - lp) * alpha;
            buf[idx] += lp * attack * env * amp;
        }
    }

    /// <summary>Warm fingerpicked acoustic guitar note with gentle finger-pluck body resonance.</summary>
    private static void AddAcousticGuitarNote(float[] buf, float startSec, float durSec, float freq, float amp)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.006f);
            float env = Mathf.Exp(-t * (2.6f / Mathf.Max(0.45f, durSec)));
            float raw = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.60f
                      + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.34f * Mathf.Exp(-t * 2.8f)
                      + Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * 0.18f * Mathf.Exp(-t * 5.2f)
                      + Mathf.Sin(2f * Mathf.PI * freq * 4f * t) * 0.08f * Mathf.Exp(-t * 8.5f);
            float alpha = Mathf.Lerp(0.38f, 0.14f, Mathf.Clamp01(t * 2.5f));
            lp += (raw - lp) * alpha;
            buf[idx] += lp * attack * env * amp;
        }
    }

    /// <summary>Driving orchestral spiccato/staccato bowed string ensemble (3 detuned bow voices + rosin bite, zero 8-bit beep).</summary>
    private static void AddBowedStaccatoString(float[] buf, float startSec, float durSec, float freq, float amp, System.Random rng, float brightness = 0.28f)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(durSec * SampleRate);
        int n = buf.Length;
        float lp = 0f;
        float alpha = Mathf.Clamp(brightness, 0.10f, 0.48f);
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float u = t / Mathf.Max(0.02f, durSec);
            float attack = Mathf.Clamp01(t / 0.014f);
            float release = 1f - Mathf.Clamp01((u - 0.68f) / 0.32f);
            float env = attack * release * Mathf.Exp(-t * 2.4f);

            // 3-voice detuned saw-harmonic string section (rich orchestral texture, never sterile arcade square/sine)
            float f1 = freq * 0.996f;
            float f2 = freq * 1.000f;
            float f3 = freq * 1.0045f;
            float s = 0f;
            for (int h = 1; h <= 5; h++)
            {
                float hAmp = 1f / (h * 1.15f);
                s += (Mathf.Sin(2f * Mathf.PI * f1 * h * t)
                    + Mathf.Sin(2f * Mathf.PI * f2 * h * t)
                    + Mathf.Sin(2f * Mathf.PI * f3 * h * t)) * (hAmp * 0.33f);
            }
            float rosin = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 26f) * 0.14f;
            lp += ((s + rosin) - lp) * alpha;
            buf[idx] += (float)Math.Tanh(lp * 1.35f) * env * amp;
        }
    }

    /// <summary>Rhythmic pressurized water-impact percussion burst for high-energy ocean boss combat.</summary>
    private static void AddWaterImpactPerc(float[] buf, float startSec, float amp, System.Random rng)
    {
        int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
        int count = Mathf.RoundToInt(0.24f * SampleRate);
        int n = buf.Length;
        float lp = 0f, hpPrev = 0f;
        for (int i = 0; i < count; i++)
        {
            int idx = (start + i) % n;
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.28f;
            float spray = (lp - hpPrev * 0.55f);
            hpPrev = lp;
            float splash = spray * Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 14f) * 0.72f;
            float slap = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(175f, 54f, Mathf.Clamp01(t * 16f)) * t) * Mathf.Exp(-t * 18f) * 0.58f;
            buf[idx] += (splash + slap) * amp;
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

    // (All adaptive music builders live in DeadweightAudioSynth.Music.cs)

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
        // Muffled indoor cabin room-tone + soft night rain pattering outside on roof & glass (Ending 1 flashback)
        float dur = 8.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4099);
        float lp1 = 0f, lp2 = 0f, roomLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.18f;
            lp2 += (lp1 - lp2) * 0.055f;
            roomLp += (w - roomLp) * 0.018f;
            float rainOutside = (lp1 - lp2) * 0.36f + lp2 * 0.24f;
            // Warm muffled indoor wooden cabin air resonance
            float cabinRoom = roomLp * 0.45f + Mathf.Sin(2f * Mathf.PI * 64f * t) * 0.035f;
            buf[i] = rainOutside + cabinRoom;
        }
        ApplyLoopCrossfade(buf, SampleRate / 3);
        ApplySoftLimiter(buf, 0.46f);
        return CreateMonoClip("Amb_NightRain", buf, applyLimiter: false);
    }

    public static AudioClip BuildAmbientCoastalBreeze()
    {
        // Gentle, peaceful coastal breeze (NO loud surf, NO gulls) for Ending 1 Basement Keepsakes & Graveyard farewell
        float dur = 10.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4127);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float gust = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 5.0f), 1.8f);
            lp1 += (w - lp1) * Mathf.Lerp(0.045f, 0.095f, gust);
            lp2 += (lp1 - lp2) * 0.028f;
            buf[i] = (lp1 - lp2) * 0.34f * gust + lp2 * 0.20f;
        }
        ApplyLoopCrossfade(buf, SampleRate / 2);
        ApplySoftLimiter(buf, 0.36f);
        return CreateMonoClip("Amb_CoastalBreeze", buf, applyLimiter: false);
    }

    public static AudioClip BuildAmbientColdDawnHarbor()
    {
        // Ending 3 Quiet Cold Dawn Soundscape (ZERO harsh white-noise static!):
        // Slow cold lapping black water against wooden pier pilings + faint hollow coastal dawn wind sigh
        float dur = 12.0f;
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(4159);
        float wLp1 = 0f, wLp2 = 0f, wLp3 = 0f;
        float lapLp1 = 0f, lapLp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);

            // 3-pole ultra-smooth hollow coastal dawn wind (zero harsh static hiss!)
            float windSwell = 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 6.0f), 2.2f);
            wLp1 += (w - wLp1) * 0.045f;
            wLp2 += (wLp1 - wLp2) * 0.024f;
            wLp3 += (wLp2 - wLp3) * 0.015f;
            float hollowWind = (wLp2 - wLp3) * 0.42f * windSwell
                             + Mathf.Sin(2f * Mathf.PI * (184f + Mathf.Sin(t * 0.65f) * 11f) * t) * 0.020f * windSwell;

            // Slow, cold black water gently lapping against wet wooden pier pilings every ~3.0s
            float lapCycle = t % 3.0f;
            float lapEnv = Mathf.Clamp01(lapCycle / 0.18f) * Mathf.Exp(-lapCycle * 1.95f);
            lapLp1 += (w - lapLp1) * 0.068f;
            lapLp2 += (lapLp1 - lapLp2) * 0.042f;
            float pilingLap = lapLp2 * lapEnv * 0.48f
                            + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(96f, 48f, Mathf.Clamp01(lapCycle * 2.4f)) * lapCycle) * lapEnv * 0.18f;

            buf[i] = hollowWind + pilingLap;
        }
        ApplyLoopCrossfade(buf, SampleRate / 2);
        ApplySoftLimiter(buf, 0.34f);
        return CreateMonoClip("Amb_ColdDawnHarbor", buf, applyLimiter: false);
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
        // Distinct audible bait nibble cue: sharp water bloop / bobber dip + crisp taut fishing-line click
        int n = Mathf.RoundToInt(0.32f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6009);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.30f;

            // Sharp water bloop / bobber dip (up-then-down bubble resonance)
            float fBloop = t < 0.065f
                ? Mathf.Lerp(280f, 760f, t / 0.065f)
                : Mathf.Lerp(760f, 340f, Mathf.Clamp01((t - 0.065f) / 0.12f));
            float bloop = Mathf.Sin(2f * Mathf.PI * fBloop * t) * Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * 14f) * 0.74f;
            float waterDip = lp * Mathf.Exp(-t * 18f) * 0.34f;

            // Taut fishing-line snap/click at t=0.055s so you can clearly hear bites without staring at the bobber!
            float tc = Mathf.Max(0f, t - 0.055f);
            float lineClick = t >= 0.055f
                ? (Mathf.Sin(2f * Mathf.PI * 2350f * tc) * 0.46f
                 + Mathf.Sin(2f * Mathf.PI * 1480f * tc) * 0.28f) * Mathf.Exp(-tc * 68f)
                : 0f;

            buf[i] = bloop + waterDip + lineClick;
        }
        return CreateMonoClip("Sfx_BobberNibble", buf);
    }

    public static AudioClip BuildCommonCatchPop()
    {
        // Common Fish: light water splash + soft wooden marimba/pluck pop
        int n = Mathf.RoundToInt(0.68f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(6017);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.26f;
            float lightSplash = lp * Mathf.Exp(-t * 6.5f) * 0.44f;
            // Warm soft wooden marimba/pluck pop (G4 -> D5)
            float pop1 = (Mathf.Sin(2f * Mathf.PI * 392.0f * t) * 0.50f
                        + Mathf.Sin(2f * Mathf.PI * 1568.0f * t) * 0.14f * Mathf.Exp(-t * 28f))
                        * Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t * 9.5f);
            float t2 = Mathf.Max(0f, t - 0.085f);
            float pop2 = t >= 0.085f
                ? (Mathf.Sin(2f * Mathf.PI * 587.33f * t2) * 0.44f
                 + Mathf.Sin(2f * Mathf.PI * 2349.3f * t2) * 0.10f * Mathf.Exp(-t2 * 30f))
                 * Mathf.Clamp01(t2 / 0.005f) * Mathf.Exp(-t2 * 8.5f)
                : 0f;
            buf[i] = lightSplash + pop1 + pop2;
        }
        return CreateMonoClip("Sfx_CommonCatchPop", buf);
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
        // Multi-layered Heavy Magnum Rifle: razor-sharp supersonic muzzle crack + deep chest punch
        // + wide open-water slapback reverb tail + crisp metallic bolt cycle & brass shell-casing clinks
        int n = Mathf.RoundToInt(1.20f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(8001);
        float lp = 0f, revLp = 0f, prevW = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = w - prevW * 0.72f;
            prevW = w;
            lp += (w - lp) * 0.48f;
            revLp += (w - revLp) * 0.13f;

            // 1. Razor-sharp supersonic muzzle crack (<16ms transient whip + high crack)
            float crack = (w * 0.85f + hp * 0.75f) * Mathf.Exp(-t * 64f) * 1.32f;
            // 2. Heavy chamber boom & chest punch (132Hz -> 28Hz drop)
            float chestPunch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(134f, 28f, Mathf.Clamp01(t * 11f)) * t) * Mathf.Exp(-t * 9.8f) * 1.15f;
            // 3. Open-water rolling reverb tail + 3 wide-harbor slapback reflections
            float waterTail = lp * Mathf.Exp(-t * 5.2f) * 0.68f + revLp * Mathf.Exp(-t * 2.5f) * 0.42f;
            float slap1 = (t > 0.13f) ? revLp * Mathf.Exp(-(t - 0.13f) * 5.8f) * 0.28f : 0f;
            float slap2 = (t > 0.28f) ? revLp * Mathf.Exp(-(t - 0.28f) * 4.6f) * 0.18f : 0f;
            float slap3 = (t > 0.46f) ? revLp * Mathf.Exp(-(t - 0.46f) * 4.0f) * 0.10f : 0f;

            // 4. Crisp metallic bolt cycle (0.26s) + bright brass shell-casing clink bounce (0.44s & 0.56s)
            float tb = Mathf.Max(0f, t - 0.26f);
            float boltCycle = (t >= 0.26f && t < 0.40f)
                ? (Mathf.Sin(2f * Mathf.PI * 1680f * tb) * 0.18f + Mathf.Sin(2f * Mathf.PI * 2650f * tb) * 0.12f + hp * 0.14f) * Mathf.Exp(-tb * 40f)
                : 0f;
            float ts1 = Mathf.Max(0f, t - 0.44f);
            float shellClink1 = (t >= 0.44f)
                ? (Mathf.Sin(2f * Mathf.PI * 4120f * ts1) * 0.16f + Mathf.Sin(2f * Mathf.PI * 6180f * ts1) * 0.11f) * Mathf.Exp(-ts1 * 42f)
                : 0f;
            float ts2 = Mathf.Max(0f, t - 0.57f);
            float shellClink2 = (t >= 0.57f)
                ? (Mathf.Sin(2f * Mathf.PI * 4320f * ts2) * 0.10f + Mathf.Sin(2f * Mathf.PI * 6450f * ts2) * 0.06f) * Mathf.Exp(-ts2 * 52f)
                : 0f;

            buf[i] = crack + chestPunch + waterTail + slap1 + slap2 + slap3 + boltCycle + shellClink1 + shellClink2;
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
            else // Crisp heavy wet/spectral boss & enemy impact thud
            {
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(185f, 44f, Mathf.Clamp01(t * 11f)) * t) * Mathf.Exp(-t * 15f) * 0.88f;
                float slap = w * Mathf.Exp(-t * 68f) * 0.45f;
                float wet = lp * Mathf.Exp(-t * 16f) * 0.54f;
                float spectral = (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(920f, 340f, Mathf.Clamp01(t * 5f)) * t) * 0.20f) * Mathf.Exp(-t * 14f);
                buf[i] = thud + slap + wet + spectral;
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
        // Ultra-faint, muted soft paper tap (75% quieter, zero sharp beep — never competes with music or glitch SFX)
        int n = Mathf.RoundToInt(0.028f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9111);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.16f;
            lp2 += (lp1 - lp2) * 0.08f;
            float paperBrush = (lp1 - lp2) * Mathf.Exp(-t * 155f) * 0.36f;
            float mutedThump = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 190f) * 0.14f;
            buf[i] = paperBrush + mutedThump;
        }
        ApplySoftLimiter(buf, 0.22f);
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
        // Beat 4: Single haunting, crystal-clear music-box chime echoing out over the dark ripples
        int n = Mathf.RoundToInt(4.4f * SampleRate);
        float[] buf = new float[n];
        float f = MidiToFreq(79); // Crystal G5 over the C-minor dawn lullaby
        AddMusicBoxNote(buf, 0.02f, 3.6f, f, 0.40f, 1.0025f);
        AddFeltPianoNote(buf, 0.02f, 2.8f, f * 0.5f, 0.12f, 0.22f);
        // Long crystal echo taps receding across the black water
        AddMusicBoxNote(buf, 0.48f, 3.0f, f, 0.18f, 1.0035f);
        AddMusicBoxNote(buf, 0.98f, 2.5f, f, 0.085f, 1.0045f);
        AddMusicBoxNote(buf, 1.52f, 2.0f, f, 0.038f, 1.0055f);
        return CreateMonoClip("Sfx_Ending3BoyNote", buf);
    }

    public static AudioClip BuildEnding3UnderwaterPlunge()
    {
        // Beat 1 — Consumed in the Deep: deep sub-bass plunge, deeply muffled underwater audio (zero harsh static),
        // and TWO slow, fading muffled heartbeat thumps before fading to black (~2.85s)
        int n = Mathf.RoundToInt(2.85f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9767);
        float lp1 = 0f, lp2 = 0f, lp3 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 2.85f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);

            // Dynamic 3-pole underwater low-pass filter sinking deeper into dark water
            float cut = Mathf.Lerp(0.065f, 0.012f, u);
            lp1 += (w - lp1) * cut;
            lp2 += (lp1 - lp2) * cut;
            lp3 += (lp2 - lp3) * cut;

            float waterEnv = Mathf.Clamp01(t / 0.14f) * (1f - Mathf.SmoothStep(0.68f, 1.0f, u));
            float muffledWash = lp3 * 4.2f * waterEnv;

            // Deep chest-sinking sub-bass plunge (108Hz -> 25Hz)
            float plunge = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(108f, 25f, Mathf.Clamp01(t * 1.15f)) * t)
                         * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 1.45f) * 0.78f;

            // Heartbeat #1 (louder, muffled underwater at t = 1.02s: lub-dub)
            float h1 = 0f;
            if (t >= 1.02f)
            {
                float dt1 = t - 1.02f;
                float lub1 = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(72f, 34f, Mathf.Clamp01(dt1 * 6f)) * dt1) * Mathf.Exp(-dt1 * 13f);
                float dub1 = dt1 >= 0.24f ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(64f, 30f, Mathf.Clamp01((dt1 - 0.24f) * 6f)) * (dt1 - 0.24f)) * Mathf.Exp(-(dt1 - 0.24f) * 15f) * 0.72f : 0f;
                h1 = (lub1 + dub1) * 0.62f;
            }
            // Heartbeat #2 (fading weaker into abyssal silence at t = 1.92s: lub-dub)
            float h2 = 0f;
            if (t >= 1.92f)
            {
                float dt2 = t - 1.92f;
                float lub2 = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(64f, 30f, Mathf.Clamp01(dt2 * 6f)) * dt2) * Mathf.Exp(-dt2 * 14f);
                float dub2 = dt2 >= 0.26f ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(56f, 28f, Mathf.Clamp01((dt2 - 0.26f) * 6f)) * (dt2 - 0.26f)) * Mathf.Exp(-(dt2 - 0.26f) * 16f) * 0.62f : 0f;
                h2 = (lub2 + dub2) * 0.34f;
            }

            buf[i] = muffledWash + plunge + h1 + h2;
        }
        return CreateMonoClip("Sfx_Ending3UnderwaterPlunge", buf);
    }

    public static AudioClip BuildEnding3PierThud()
    {
        // Beat 2: Dull, hollow wooden hull thud + wet timber creak as the empty boat bumps the pier pilings
        int n = Mathf.RoundToInt(1.05f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9781);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 1.05f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.075f;

            // Dull hollow wooden hull bump against pier piling
            float hollowThud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(92f, 44f, Mathf.Clamp01(t * 7f)) * t) * Mathf.Exp(-t * 8.5f) * 0.84f
                             + Mathf.Sin(2f * Mathf.PI * 138f * t) * Mathf.Exp(-t * 14f) * 0.28f
                             + lp * Mathf.Exp(-t * 9f) * 0.42f;
            // Subtle settling wood piling groan right after impact
            float tg = Mathf.Max(0f, t - 0.14f);
            float groanF = Mathf.Lerp(172f, 248f, Mathf.Clamp01(tg / 0.78f)) + Mathf.Sin(tg * 22f) * 14f;
            float groan = t >= 0.14f
                ? (Mathf.Sin(2f * Mathf.PI * groanF * tg) * 0.26f + Mathf.Sin(2f * Mathf.PI * groanF * 2.02f * tg) * 0.12f)
                  * Mathf.Sin(Mathf.Clamp01(tg / 0.85f) * Mathf.PI)
                : 0f;
            buf[i] = hollowThud + groan;
        }
        return CreateMonoClip("Sfx_Ending3PierThud", buf);
    }

    public static AudioClip BuildEnding3DeckStringSwell()
    {
        // Beat 3 — Over-the-Deck Inspection: subtle tragic low cello/string swell + faint cold wind whistling over empty helm (~5.0s)
        int n = Mathf.RoundToInt(5.0f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9791);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 5.0f;
            float env = Mathf.Sin(u * Mathf.PI);
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.08f;
            lp2 += (lp1 - lp2) * 0.03f;

            // Subtle mournful low C-minor string swell (C2 + G2 + Eb3)
            float vib = Mathf.Sin(t * 3.6f) * 0.7f;
            float strings = (Mathf.Sin(2f * Mathf.PI * 65.41f * t) * 0.42f
                           + Mathf.Sin(2f * Mathf.PI * 130.81f * t) * 0.24f
                           + Mathf.Sin(2f * Mathf.PI * (155.56f + vib) * t) * 0.22f
                           + Mathf.Sin(2f * Mathf.PI * 196.00f * t) * 0.14f) * env * 0.38f;

            // Faint lonely wind whistling gently over the empty helm
            float windF = 415f + Mathf.Sin(t * 1.1f) * 28f;
            float helmWhistle = (Mathf.Sin(2f * Mathf.PI * windF * t) * 0.045f + (lp1 - lp2) * 0.18f) * Mathf.Pow(env, 1.3f);

            buf[i] = strings + helmWhistle;
        }
        ApplySoftLimiter(buf, 0.52f);
        return CreateMonoClip("Sfx_Ending3DeckStringSwell", buf, applyLimiter: false);
    }

    public static AudioClip BuildEnding3Whisper()
    {
        // Beat 5 — Final Whisper: faint, eerie, breathy whisper texture layered softly beneath final slow music-box notes (~4.2s)
        int n = Mathf.RoundToInt(4.2f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9803);
        float bp1 = 0f, bp2 = 0f, hpPrev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            // Soft formant-shaped airy breath (two gentle whispered phrases: "Don't worry..." / "He's with them now...")
            float hp = w - hpPrev * 0.78f;
            hpPrev = w;
            bp1 += (hp - bp1) * 0.22f;
            bp2 += (bp1 - bp2) * 0.08f;
            float breath = bp1 - bp2;

            float phrase1 = (t >= 0.20f && t <= 1.45f)
                ? Mathf.Sin(Mathf.Clamp01((t - 0.20f) / 1.25f) * Mathf.PI) * (0.55f + 0.45f * Mathf.Sin(t * 11f))
                : 0f;
            float phrase2 = (t >= 1.95f && t <= 3.65f)
                ? Mathf.Sin(Mathf.Clamp01((t - 1.95f) / 1.70f) * Mathf.PI) * (0.55f + 0.45f * Mathf.Sin(t * 9.5f))
                : 0f;
            float breathEnv = phrase1 + phrase2;

            // Faint hollow formant shimmer inside the breath so it feels unmistakably whispered
            float formant = (Mathf.Sin(2f * Mathf.PI * (640f + Mathf.Sin(t * 4.2f) * 35f) * t) * 0.028f
                           + Mathf.Sin(2f * Mathf.PI * (1280f - Mathf.Sin(t * 3.1f) * 45f) * t) * 0.016f) * breathEnv;
            buf[i] = breath * breathEnv * 0.45f + formant;
        }
        // Final two slow, fragile descending music-box notes beneath the whisper (Eb5 -> C5)
        AddMusicBoxNote(buf, 0.35f, 3.2f, MidiToFreq(75), 0.16f, 1.004f);
        AddMusicBoxNote(buf, 0.82f, 2.4f, MidiToFreq(75), 0.065f, 1.005f);
        AddMusicBoxNote(buf, 2.10f, 3.4f, MidiToFreq(72), 0.18f, 1.004f);
        AddMusicBoxNote(buf, 2.62f, 2.6f, MidiToFreq(72), 0.075f, 1.005f);

        ApplySoftLimiter(buf, 0.48f);
        return CreateMonoClip("Sfx_Ending3Whisper", buf, applyLimiter: false);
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
        // Rare Fish: bigger water splash + bright 3-note ascending chime chord (D5 -> F#5 -> A5)
        int n = Mathf.RoundToInt(1.45f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9241);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.30f;
            float splash = lp * Mathf.Exp(-t * 4.2f) * 0.56f
                         + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 95f, Mathf.Clamp01(t * 6f)) * t) * Mathf.Exp(-t * 10f) * 0.28f;
            buf[i] += splash;
        }
        int[] triad = { 74, 78, 81 }; // Bright 3-note ascending D major chime chord
        for (int k = 0; k < triad.Length; k++)
        {
            AddMusicBoxNote(buf, 0.04f + k * 0.11f, 1.25f, MidiToFreq(triad[k]), 0.30f, 1.002f);
            AddPianoNote(buf, 0.04f + k * 0.11f, 1.15f, MidiToFreq(triad[k] - 12), 0.16f);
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
            lp += (w - lp) * 0.34f;
            float tap = Mathf.Sin(2f * Mathf.PI * 210f * t) * Mathf.Exp(-t * 40f) * 0.42f
                      + Mathf.Sin(2f * Mathf.PI * 620f * t) * Mathf.Exp(-t * 62f) * 0.16f;
            buf[i] = tap + lp * Mathf.Exp(-t * 34f) * 0.34f;
        }
        return CreateMonoClip("Sfx_FootstepConcrete", buf);
    }

    public static AudioClip BuildFootstepGrass()
    {
        // Soft coastal island grass swish + muted earth heel thump (warm grounded foley under Ending 1 score)
        int n = Mathf.RoundToInt(0.22f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7039);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.22f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.32f;
            lp2 += (lp1 - lp2) * 0.08f;
            // Gentle rustle of grass blades + soft muffled soil compression
            float rustle = (lp1 - lp2) * Mathf.Sin(u * Mathf.PI) * 0.46f;
            float earth = Mathf.Sin(2f * Mathf.PI * 82f * t) * Mathf.Exp(-t * 26f) * 0.28f;
            buf[i] = rustle + earth;
        }
        ApplySoftLimiter(buf, 0.72f);
        return CreateMonoClip("Sfx_FootstepGrass", buf, applyLimiter: false);
    }

    public static AudioClip BuildFootstepGraveEarth()
    {
        // Soft solemn graveyard earth & fine gravel step (intimate foley under Ending 1 graveyard finale)
        int n = Mathf.RoundToInt(0.20f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(7057);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.20f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (w - lp1) * 0.40f;
            lp2 += (lp1 - lp2) * 0.10f;
            float grit = (lp1 - lp2) * Mathf.Clamp01(u / 0.16f) * Mathf.Exp(-t * 16f) * 0.52f;
            float heel = Mathf.Sin(2f * Mathf.PI * 96f * t) * Mathf.Exp(-t * 30f) * 0.34f;
            buf[i] = grit + heel;
        }
        ApplySoftLimiter(buf, 0.72f);
        return CreateMonoClip("Sfx_FootstepGraveEarth", buf, applyLimiter: false);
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
        // Multi-stage Combat-to-Emotion Boss-to-Wife transformation sequence (~4.65s):
        // Stage 0 (0.0-0.9s): Dramatic resonant combat-cut impact & warm sub gong (cleanly cuts heavy Act III war drums!)
        // Stage 1 (0.1-1.4s): Echoing spectral wail dissolving into a deep golden harmonic shimmer
        // Stage 2 (1.0-2.8s): Rushing wind & calming water ripples
        // Stage 3 (1.9-3.7s): Crystalline golden F-major harmonic swell as she shrinks to human size
        // Stage 4 (3.0-4.65s): Warm felt-piano Fmaj9 resolution chord handing smoothly into Ending1_ClearWaters!
        int n = Mathf.RoundToInt(4.65f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9619);
        float lpWind = 0f, lpWater = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lpWind += (w - lpWind) * 0.11f;
            lpWater += (w - lpWater) * 0.24f;

            // Stage 0: Dramatic resonant combat-cut swell (deep warm F1/F2 resonant boom + air wash)
            float cutBoom = (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(87.3f, 43.65f, Mathf.Clamp01(t * 2.2f)) * t) * 0.52f
                           + Mathf.Sin(2f * Mathf.PI * 174.61f * t) * 0.24f) * Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 1.45f);

            // Stage 1: Echoing spectral wail descending & dissolving into warm resonance
            float s1Env = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 2.05f);
            float wailF = Mathf.Lerp(920f, 349.2f, Mathf.Clamp01(t / 1.15f)) + Mathf.Sin(t * 18f) * 26f * Mathf.Exp(-t * 2.5f);
            float spectralWail = (Mathf.Sin(2f * Mathf.PI * wailF * t) * 0.28f
                                + Mathf.Sin(2f * Mathf.PI * (wailF * 1.498f) * t) * 0.14f) * s1Env;
            float deepShimmer = Mathf.Sin(2f * Mathf.PI * 174.6f * t) * Mathf.Clamp01(t / 0.35f) * Mathf.Exp(-Mathf.Max(0f, t - 0.6f) * 0.85f) * 0.28f;

            // Stage 2: Rushing wind + calming water ripples
            float windEnv = (t >= 0.75f && t <= 3.05f) ? Mathf.Sin(Mathf.Clamp01((t - 0.75f) / 2.30f) * Mathf.PI) : 0f;
            float rippleMod = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 3.5f * t);
            float windAndWater = lpWind * windEnv * 0.28f + (lpWater - lpWind) * windEnv * rippleMod * 0.16f;

            // Stage 3: Warm golden F-major harmonic swell (1.75s -> 3.85s)
            float s3U = Mathf.Clamp01((t - 1.75f) / 2.10f);
            float s3Env = (t >= 1.75f && t <= 3.95f) ? Mathf.Sin(s3U * Mathf.PI) : 0f;
            float fRise = Mathf.Lerp(261.6f, 523.25f, s3U * s3U);
            float goldenSwell = (Mathf.Sin(2f * Mathf.PI * fRise * t) * 0.22f
                               + Mathf.Sin(2f * Mathf.PI * (fRise * 1.25f) * t) * 0.17f
                               + Mathf.Sin(2f * Mathf.PI * (fRise * 1.50f) * t) * 0.15f) * s3Env;

            buf[i] = cutBoom + spectralWail + deepShimmer + windAndWater + goldenSwell;
        }

        // Delicate crystalline golden shimmer during shrink (1.95s -> 3.15s)
        int[] chimes = { 65, 69, 72, 76, 77, 81 };
        for (int k = 0; k < chimes.Length; k++)
        {
            AddMusicBoxNote(buf, 1.95f + k * 0.19f, 1.75f, MidiToFreq(chimes[k]), 0.14f, 1.002f);
        }

        // Stage 4: Warm felt-piano Fmaj9 resolution chord as she stands on the water as the Wife (3.00s)
        int[] resolveChord = { 41, 53, 60, 64, 67, 69 };
        for (int k = 0; k < resolveChord.Length; k++)
        {
            AddFeltPianoNote(buf, 2.98f + k * 0.08f, 1.65f, MidiToFreq(resolveChord[k]), 0.18f, 0.22f);
        }

        return CreateMonoClip("Sfx_BossTransformEthereal", buf);
    }

    public static AudioClip BuildJumpscareHorrorSlam()
    {
        // Genuinely terrifying multi-layered horror jumpscare:
        // 1. Sharp reversed breath gasp (0.00-0.06s anticipation snap)
        // 2. Massive chest-rattling sub-bass slam (155Hz -> 24Hz)
        // 3. Sudden piercing dissonant shriek / screeching violin cluster (minor-2nd + tritone)
        // 4. Harsh metallic scraping & distorted breath roar
        int n = Mathf.RoundToInt(1.55f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9649);
        float lp = 0f, prevW = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.42f;
            float hp = w - prevW * 0.82f;
            prevW = w;

            // 1. Sharp reversed breath gasp spike right at impact
            float gaspEnv = t < 0.055f ? Mathf.Pow(t / 0.055f, 2.4f) : Mathf.Exp(-(t - 0.055f) * 14f);
            float breathGasp = hp * gaspEnv * 0.65f;

            // 2. Massive chest-rattling sub-bass slam (instant attack at t=0.045s)
            float ts = Mathf.Max(0f, t - 0.040f);
            float slam = t >= 0.040f
                ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(155f, 24f, Mathf.Clamp01(ts * 8.5f)) * ts) * Mathf.Exp(-ts * 4.4f) * 1.25f
                : 0f;

            // 3. Piercing dissonant violin screech / banshee shriek
            float shriekEnv = t >= 0.038f ? (Mathf.Clamp01((t - 0.038f) / 0.012f) * Mathf.Exp(-(t - 0.038f) * 2.1f)) : 0f;
            float bend = Mathf.Lerp(1180f, 2260f, Mathf.Clamp01(ts * 4.5f)) + Mathf.Sin(ts * 78f) * 125f;
            float vlnRaw = Mathf.Sin(2f * Mathf.PI * bend * ts) * 0.45f
                         + Mathf.Sin(2f * Mathf.PI * (bend * 1.061f) * ts) * 0.42f   // Razor minor 2nd
                         + Mathf.Sin(2f * Mathf.PI * (bend * 1.414f) * ts) * 0.34f   // Tritone shriek
                         + Mathf.Sin(2f * Mathf.PI * (bend * 0.503f) * ts) * 0.28f;
            float shriek = (float)System.Math.Tanh(vlnRaw * 2.2f) * shriekEnv * 0.85f;

            // 4. Harsh metallic scraping overtones
            float scrapeEnv = t >= 0.045f ? Mathf.Exp(-(t - 0.045f) * 2.8f) : 0f;
            float scrapeF = 1620f + Mathf.Sin(ts * 31f) * 240f;
            float metalScrape = (Mathf.Sin(2f * Mathf.PI * scrapeF * ts)
                               + Mathf.Sin(2f * Mathf.PI * (scrapeF * 1.73f) * ts) * 0.65f
                               + lp * 0.85f) * scrapeEnv * 0.38f;

            buf[i] = breathGasp + slam + shriek + metalScrape;
        }
        return CreateMonoClip("Sfx_JumpscareHorrorSlam", buf);
    }

    public static AudioClip BuildBossPainShriek()
    {
        // Visceral pained aquatic spectral shriek when the Boss is hit by rifle fire
        int n = Mathf.RoundToInt(0.72f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9661);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.72f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.25f;
            float f = Mathf.Lerp(1380f, 520f, u * u) + Mathf.Sin(t * 48f) * 85f;
            float env = Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 3.8f);
            float wail = (float)System.Math.Tanh((Mathf.Sin(2f * Mathf.PI * f * t)
                                                + 0.65f * Mathf.Sin(2f * Mathf.PI * (f * 1.07f) * t)
                                                + 0.40f * Mathf.Sin(2f * Mathf.PI * (f * 1.52f) * t)) * 1.5f) * env * 0.68f;
            float wet = lp * Mathf.Exp(-t * 9f) * 0.35f;
            buf[i] = wail + wet;
        }
        return CreateMonoClip("Sfx_BossPainShriek", buf);
    }

    public static AudioClip BuildBossAttackWail()
    {
        // Enraged, blood-curdling echoing aquatic banshee scream when launching attacks or lunges
        int n = Mathf.RoundToInt(2.15f * SampleRate);
        float[] dry = new float[n];
        float[] buf = new float[n];
        var rng = new System.Random(9677);
        float lp = 0f;
        int coreLen = Mathf.RoundToInt(1.22f * SampleRate);
        for (int i = 0; i < coreLen; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 1.22f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.24f;
            float f = Mathf.Lerp(560f, 1680f, Mathf.Sin(u * Mathf.PI * 0.72f)) + Mathf.Sin(t * 42f) * 86f;
            float env = Mathf.Clamp01(t / 0.032f) * Mathf.Sin(u * Mathf.PI);
            float banshee = (float)System.Math.Tanh((Mathf.Sin(2f * Mathf.PI * f * t)
                                                   + 0.64f * Mathf.Sin(2f * Mathf.PI * (f * 1.062f) * t)
                                                   + 0.52f * Mathf.Sin(2f * Mathf.PI * (f * 1.495f) * t)
                                                   + 0.30f * Mathf.Sin(2f * Mathf.PI * (f * 2.03f) * t)) * 1.85f) * env * 0.66f;
            float sub = Mathf.Sin(2f * Mathf.PI * 56f * t) * Mathf.Exp(-t * 2.2f) * 0.44f;
            float surge = lp * env * 0.42f;
            dry[i] = banshee + sub + surge;
        }
        // Multi-tap open-water aquatic cavern echo tail (+0.26s, +0.54s, +0.84s)
        int d1 = Mathf.RoundToInt(0.26f * SampleRate);
        int d2 = Mathf.RoundToInt(0.54f * SampleRate);
        int d3 = Mathf.RoundToInt(0.84f * SampleRate);
        float echoLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float e = (i >= d1 ? dry[i - d1] * 0.44f : 0f)
                    + (i >= d2 ? dry[i - d2] * 0.24f : 0f)
                    + (i >= d3 ? dry[i - d3] * 0.12f : 0f);
            echoLp += (e - echoLp) * 0.30f;
            buf[i] = dry[i] + echoLp;
        }
        return CreateMonoClip("Sfx_BossAttackWail", buf);
    }

    public static AudioClip BuildBossBreachScream()
    {
        // Blood-curdling echoing aquatic banshee breach/phase-transition scream + roaring water eruption (~2.85s)
        int n = Mathf.RoundToInt(2.85f * SampleRate);
        float[] dry = new float[n];
        float[] buf = new float[n];
        var rng = new System.Random(9683);
        float lp = 0f;
        int coreLen = Mathf.RoundToInt(1.85f * SampleRate);
        for (int i = 0; i < coreLen; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 1.85f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.22f;

            // Massive water-breach eruption + sub-bass surge
            float breachBoom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(118f, 28f, Mathf.Clamp01(t * 2.4f)) * t) * Mathf.Exp(-t * 2.1f) * 0.72f;
            float waterRoar = lp * Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.45f) * 0.56f;

            // Piercing, haunting banshee shriek rising from low throat groan to screeching spectral climax
            float f = Mathf.Lerp(420f, 1840f, Mathf.Pow(Mathf.Sin(u * Mathf.PI * 0.68f), 0.85f)) + Mathf.Sin(t * 48f) * 98f;
            float screamEnv = Mathf.Clamp01((t - 0.06f) / 0.09f) * Mathf.Sin(u * Mathf.PI);
            float banshee = (float)System.Math.Tanh((Mathf.Sin(2f * Mathf.PI * f * t) * 0.62f
                                                   + Mathf.Sin(2f * Mathf.PI * (f * 1.058f) * t) * 0.54f
                                                   + Mathf.Sin(2f * Mathf.PI * (f * 1.414f) * t) * 0.42f
                                                   + Mathf.Sin(2f * Mathf.PI * (f * 2.02f) * t) * 0.24f) * 1.95f) * screamEnv * 0.72f;
            dry[i] = breachBoom + waterRoar + banshee;
        }
        // Haunting wide-water 3-tap banshee echo across the dark sea
        int d1 = Mathf.RoundToInt(0.32f * SampleRate);
        int d2 = Mathf.RoundToInt(0.66f * SampleRate);
        int d3 = Mathf.RoundToInt(1.00f * SampleRate);
        float echoLp = 0f;
        for (int i = 0; i < n; i++)
        {
            float e = (i >= d1 ? dry[i - d1] * 0.46f : 0f)
                    + (i >= d2 ? dry[i - d2] * 0.26f : 0f)
                    + (i >= d3 ? dry[i - d3] * 0.14f : 0f);
            echoLp += (e - echoLp) * 0.26f;
            buf[i] = dry[i] + echoLp;
        }
        return CreateMonoClip("Sfx_BossBreachScream", buf);
    }

    public static AudioClip BuildPillUnlockShimmer()
    {
        // Hollow plastic pill-bottle rattle + soft restorative shimmer chime when unlocking/buying pills
        int n = Mathf.RoundToInt(1.05f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9689);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float rattleEnv = t < 0.42f ? Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 46f)), 2.2f) * Mathf.Sin((t / 0.42f) * Mathf.PI) : 0f;
            float plastic = (Mathf.Sin(2f * Mathf.PI * 1520f * t) * 0.36f + Mathf.Sin(2f * Mathf.PI * 2420f * t) * 0.24f) * rattleEnv;
            float beads = (float)(rng.NextDouble() * 2.0 - 1.0) * rattleEnv * 0.32f;
            buf[i] = plastic + beads;
        }
        // Soft warm ascending shimmer chime right after the rattle
        int[] notes = { 69, 73, 76, 81 }; // Soft A major shimmer
        for (int k = 0; k < notes.Length; k++)
        {
            AddMusicBoxNote(buf, 0.26f + k * 0.085f, 0.72f, MidiToFreq(notes[k]), 0.22f, 1.002f);
        }
        return CreateMonoClip("Sfx_PillUnlockShimmer", buf);
    }

    public static AudioClip BuildEnding2GlitchBurst()
    {
        // Ending 2 Dark Flicker Frame: harsh bit-crushed static / radio-interference tear
        // + rapid electrical crackle pops + chest-thumping sub-bass drop (instant attack on frame 0!)
        int n = Mathf.RoundToInt(0.74f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9719);
        float heldSample = 0f;
        float prevW = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = w - prevW * 0.85f;
            prevW = w;

            // Sample-rate reduction + 3-bit quantization for genuinely harsh bit-crushed static tear
            if (i % 6 == 0) heldSample = Mathf.Round(w * 3.5f) / 3.5f;
            bool stutterGate = ((int)(t * 34f) % 4) != 2;
            float bitcrushTear = stutterGate ? heldSample * 0.62f : w * 0.18f;

            // Radio-interference carrier whine sweeping erratically across tear slices
            float radioF = 1120f + Mathf.Sin(t * 94f) * 480f + (((int)(t * 22f) % 2 == 0) ? 380f : -220f);
            float radioInterf = (float)Math.Tanh(Mathf.Sin(2f * Mathf.PI * radioF * t) * 2.8f) * 0.24f;

            // Rapid electrical crackle arcs (sharp high-voltage pops)
            float crackle = rng.NextDouble() < 0.048 ? (hp * 1.15f) : 0f;

            // Massive chest-thumping sub-bass drop (110Hz -> 24Hz) locked cleanly to frame 0
            float subDrop = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(112f, 24f, Mathf.Clamp01(t * 4.2f)) * t) * Mathf.Exp(-t * 2.8f) * 0.96f;

            float env = Mathf.Clamp01(t / 0.004f) * (1f - Mathf.Clamp01((t - 0.64f) / 0.10f));
            buf[i] = (bitcrushTear + radioInterf + crackle + subDrop) * env;
        }
        return CreateMonoClip("Sfx_Ending2GlitchBurst", buf);
    }

    public static AudioClip BuildEnding2SnapBackScreech()
    {
        // Ending 2 White Flash / Snap-Back Frame: hard digital snap transient + sharp high-pitched tape-warp screech
        // played the exact millisecond bright daylight returns & the warped music-box resumes!
        int n = Mathf.RoundToInt(0.34f * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9733);
        float prevW = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.34f;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = w - prevW * 0.88f;
            prevW = w;

            // 1. Razor-sharp hard digital snap (<8ms impulse right at t=0)
            float digitalSnap = (hp * 1.25f + Mathf.Sin(2f * Mathf.PI * 3650f * t) * 0.65f) * Mathf.Exp(-t * 145f);

            // 2. Sharp high-pitched tape-warp speed-up screech (720Hz -> 3350Hz whip -> 1680Hz lock)
            float fWarp = t < 0.11f
                ? Mathf.Lerp(720f, 3350f, t / 0.11f)
                : Mathf.Lerp(3350f, 1580f, Mathf.Clamp01((t - 0.11f) / 0.23f));
            float screechEnv = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 7.8f);
            float tapeScreech = (float)Math.Tanh((Mathf.Sin(2f * Mathf.PI * fWarp * t) * 0.56f
                                                + Mathf.Sin(2f * Mathf.PI * (fWarp * 1.49f) * t) * 0.28f
                                                + Mathf.Sin(2f * Mathf.PI * (fWarp * 0.502f) * t) * 0.22f) * 1.75f) * screechEnv * 0.68f;

            // 3. Crisp bright flash air-shimmer tail
            float flashAir = hp * Mathf.Exp(-t * 18f) * 0.22f * (1f - u);

            buf[i] = digitalSnap + tapeScreech + flashAir;
        }
        return CreateMonoClip("Sfx_Ending2SnapBackScreech", buf);
    }

    public static AudioClip BuildPierWoodCreak()
    {
        // Subtle hollow weathered pier timber groan for Ending 3 cold dawn soundscape
        int n = Mathf.RoundToInt(1.25f * SampleRate);
        float[] buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 1.25f;
            float f = Mathf.Lerp(185f, 295f, u) + Mathf.Sin(t * 19f) * 22f;
            float env = Mathf.Sin(u * Mathf.PI) * (0.65f + 0.35f * Mathf.Sin(t * 27f));
            float wood = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.45f
                        + Mathf.Sin(2f * Mathf.PI * f * 2.04f * t) * 0.24f
                        + Mathf.Sin(2f * Mathf.PI * f * 3.11f * t) * 0.10f) * env;
            buf[i] = wood;
        }
        return CreateMonoClip("Sfx_PierWoodCreak", buf);
    }

    public static AudioClip BuildNpcVoiceProfile(int profile)
    {
        // Expressive Animal-Crossing / indie-horror style spoken syllable/babble SFX per character timbre:
        // 0 = Deep Gruff Rumble (Foreman Vance, Rusty Pete)
        // 1 = Warm Mid-Tone (Barnaby, Fisherman)
        // 2 = Soft Gentle Airy (Sister Mara, Wife)
        // 3 = Soft Youthful (Boy on Pier)
        float dur = profile == 0 ? 0.095f : (profile == 2 ? 0.105f : 0.088f);
        int n = Mathf.RoundToInt(dur * SampleRate);
        float[] buf = new float[n];
        var rng = new System.Random(9800 + profile * 41);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / dur;
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.18f;
            float env = Mathf.Clamp01(u / 0.14f) * Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-t * 6.5f);

            float f0, f1, f2, breathMix, grit;
            switch (profile)
            {
                case 0: // Deep gruff rumble
                    f0 = Mathf.Lerp(112f, 128f, u);
                    f1 = 420f;
                    f2 = 960f;
                    breathMix = 0.14f;
                    grit = 1.45f;
                    break;
                case 2: // Soft, warm, gentle breathy voice (Wife / Sister Mara — zero harsh digital beep!)
                    f0 = Mathf.Lerp(218f, 242f, Mathf.Sin(u * Mathf.PI * 0.85f));
                    f1 = 465f;
                    f2 = 760f;
                    breathMix = 0.22f;
                    grit = 0.72f;
                    break;
                case 3: // Youthful soft voice (Boy)
                    f0 = Mathf.Lerp(325f, 368f, u);
                    f1 = 880f;
                    f2 = 1920f;
                    breathMix = 0.10f;
                    grit = 0.92f;
                    break;
                default: // Warm mid-tone (Barnaby / Fisherman)
                    f0 = Mathf.Lerp(178f, 206f, u);
                    f1 = 560f;
                    f2 = 1220f;
                    breathMix = 0.10f;
                    grit = 1.10f;
                    break;
            }

            float raw = profile == 2
                ? (Mathf.Sin(2f * Mathf.PI * f0 * t) * 0.68f
                 + Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.16f
                 + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.04f
                 + lp * breathMix)
                : (Mathf.Sin(2f * Mathf.PI * f0 * t) * 0.56f
                 + Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.28f
                 + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.14f
                 + lp * breathMix);
            float smoothEnv = profile == 2 ? (Mathf.Sin(u * Mathf.PI) * Mathf.Sin(u * Mathf.PI)) : env;
            buf[i] = (float)System.Math.Tanh(raw * grit) * smoothEnv;
        }
        string name = profile switch
        {
            0 => "Sfx_NpcVoiceGruff",
            2 => "Sfx_NpcVoiceGentle",
            3 => "Sfx_NpcVoiceYouth",
            _ => "Sfx_NpcVoiceWarm"
        };
        if (profile == 2)
        {
            ApplySoftLimiter(buf, 0.54f);
            return CreateMonoClip(name, buf, applyLimiter: false);
        }
        return CreateMonoClip(name, buf);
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
