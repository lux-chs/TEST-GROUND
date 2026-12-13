using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Procedural sculpted 3D builder for the Mythic Abyssal Leviathan.
/// Builds a cohesive, faceted dark-abyssal sea-serpent / mosasaur monster with:
/// - Articulated, watertight upper cranium and lower mandible that unhinge cleanly
/// - Curved, razor-sharp conical fangs rooted directly along the inner jawbone rims
/// - Recessed dark-crimson gullet/palate strictly inside the mouth cavity (zero snout clipping)
/// - Embedded glowing molten-amber slit eyes beneath sculpted horned brow ridges
/// - Flared gill frills, jagged dorsal spine crest, swept pectoral wing-fins, and crescent caudal tail
/// - Selective bioluminescent lateral photophores & fin veins (never a washed-out solid cyan blob)
/// - Multi-segment live serpentine body undulation
///
/// Coordinate convention (unit-length normalized before outer targetLength scaling):
///   Local +Z = forward (snout tip around +0.48, tail fin tip around -0.56)
///   Local +Y = dorsal up
///   Local +X = creature right
/// </summary>
public static class LeviathanVisualBuilder
{
    /// <summary>
    /// Subtle multi-segment serpentine body undulation for the Leviathan's torso and tail.
    /// </summary>
    public sealed class LeviathanSerpentMotion : MonoBehaviour
    {
        public Transform[] spineSegments;
        public Transform[] pectoralFins;
        public float swimSpeed = 3.2f;
        public float baseYawAmp = 7.5f;
        public float phaseOffset = 0.85f;
        public bool aggressiveThrash;

        private Quaternion[] baseSpineRots;
        private Quaternion[] baseFinRots;
        private float seed;
        private bool initialized;

        private void Awake()
        {
            seed = Random.Range(0f, 40f);
            CacheBaseRotations();
            initialized = true;
        }

        public void CacheBaseRotations()
        {
            if (spineSegments != null)
            {
                baseSpineRots = new Quaternion[spineSegments.Length];
                for (int i = 0; i < spineSegments.Length; i++)
                {
                    baseSpineRots[i] = spineSegments[i] != null ? spineSegments[i].localRotation : Quaternion.identity;
                }
            }
            if (pectoralFins != null)
            {
                baseFinRots = new Quaternion[pectoralFins.Length];
                for (int i = 0; i < pectoralFins.Length; i++)
                {
                    baseFinRots[i] = pectoralFins[i] != null ? pectoralFins[i].localRotation : Quaternion.identity;
                }
            }
        }

        private void Update()
        {
            TickAnimation(Time.unscaledTime);
        }

        /// <summary>Evaluates serpentine torso & fin undulation at an explicit clock time (runtime + Edit Mode preview).</summary>
        public void TickAnimation(float clockTime)
        {
            if (!initialized || (spineSegments != null && baseSpineRots == null) || (pectoralFins != null && baseFinRots == null))
            {
                if (!initialized) seed = Random.Range(0f, 40f);
                CacheBaseRotations();
                initialized = true;
            }

            float dtClock = clockTime + seed;
            float speed = aggressiveThrash ? swimSpeed * 1.95f : swimSpeed;
            float ampMult = aggressiveThrash ? 1.55f : 1.0f;

            if (spineSegments != null && baseSpineRots != null)
            {
                for (int i = 0; i < spineSegments.Length; i++)
                {
                    Transform seg = spineSegments[i];
                    if (seg == null) continue;
                    float segWeight = 1f + i * 0.48f;
                    float phase = dtClock * speed - i * phaseOffset;
                    float yaw = Mathf.Sin(phase) * baseYawAmp * segWeight * ampMult;
                    float pitch = Mathf.Cos(phase * 0.65f) * (baseYawAmp * 0.22f) * segWeight;
                    seg.localRotation = baseSpineRots[i] * Quaternion.Euler(pitch, yaw, 0f);
                }
            }

            if (pectoralFins != null && baseFinRots != null)
            {
                for (int i = 0; i < pectoralFins.Length; i++)
                {
                    Transform fin = pectoralFins[i];
                    if (fin == null) continue;
                    float side = (i % 2 == 0) ? 1f : -1f;
                    float wave = Mathf.Sin(dtClock * (speed * 0.72f)) * (aggressiveThrash ? 14f : 7f);
                    fin.localRotation = baseFinRots[i] * Quaternion.Euler(0f, wave * 0.35f * side, wave * side);
                }
            }
        }
    }

    // ── Shared cached procedural meshes (built once per session, zero per-spawn GC bloat) ──
    private static Mesh cachedUpperSkullMesh;
    private static Mesh cachedUpperPalateMesh;
    private static Mesh cachedLowerJawMesh;
    private static Mesh cachedLowerInnerMesh;
    private static Mesh cachedGulletMesh;
    private static Mesh cachedFangMesh;
    private static Mesh cachedHornMesh;
    private static Mesh cachedTorso0Mesh;
    private static Mesh cachedTorso1Mesh;
    private static Mesh cachedTorso2Mesh;
    private static Mesh cachedTailMesh;
    private static Mesh cachedPectoralFinMesh;
    private static Mesh cachedPelvicFinMesh;
    private static Mesh cachedCaudalFinMesh;
    private static Mesh cachedGillFrillMesh;
    private static Mesh cachedDorsalSpikeMesh;
    private static Mesh cachedPhotophoreMesh;
    private static Mesh cachedEyeBallMesh;
    private static Mesh cachedPupilSlitMesh;

    private static Texture2D cachedAbyssalScaleTex;

    /// <summary>
    /// Populates <paramref name="holder"/> (normalized unit-length space) with a sculpted Abyssal Leviathan
    /// and configures <see cref="DeepLureFishCatalog.LeviathanJawRig"/> on <paramref name="root"/>.
    /// </summary>
    public static void BuildLeviathanVisual(
        Transform holder,
        DeepLureFishCatalog.FishSpeciesDef def,
        GameObject root,
        bool isAmbushCutscene)
    {
        EnsureMeshesBuilt();

        // Species-driven bioluminescence (respects emissionColor & emissionIntensity from DeepLureFishCatalog!)
        Color bioColor = def != null && def.emissionColor.maxColorComponent > 0.01f
            ? def.emissionColor
            : new Color(0.16f, 0.92f, 0.88f);
        float bioIntensity = def != null ? Mathf.Max(0f, def.emissionIntensity) : 1.15f;

        Color scaleBase = def != null
            ? Color.Lerp(new Color(0.05f, 0.12f, 0.16f), def.bodyColor, 0.28f)
            : new Color(0.06f, 0.14f, 0.19f);
        Color armorDark = new Color(scaleBase.r * 0.62f, scaleBase.g * 0.68f, scaleBase.b * 0.74f, 1f);
        Color finBase = def != null
            ? Color.Lerp(new Color(0.05f, 0.18f, 0.24f), def.accentColor, 0.45f)
            : new Color(0.06f, 0.22f, 0.28f);

        Texture2D scaleTex = GetOrCreateAbyssalScaleTexture();

        // Dark, wet, sculpted abyssal scales — ONLY whisper-subtle ambient rim glow so ridges & shadows read sharply!
        Material scaleMat = MakeLitMat("Leviathan_AbyssalScales", scaleBase, 0.72f, 0.24f, scaleTex,
            bioColor, bioIntensity * 0.055f);
        Material armorMat = MakeLitMat("Leviathan_CranialArmor", armorDark, 0.58f, 0.32f, scaleTex,
            bioColor, bioIntensity * 0.03f);
        Material finMat = MakeLitMat("Leviathan_FinMembrane", finBase, 0.65f, 0.12f, null,
            bioColor, bioIntensity * 0.28f);
        Material biolumMat = MakeLitMat("Leviathan_BiolumNode", Color.Lerp(bioColor, Color.white, 0.25f), 0.90f, 0.05f, null,
            bioColor, Mathf.Clamp(bioIntensity * 1.35f, 0.15f, 3.2f));
        Material eyeMat = MakeLitMat("Leviathan_AmberEye", new Color(1.0f, 0.78f, 0.18f), 0.95f, 0.08f, null,
            new Color(1.0f, 0.58f, 0.08f), isAmbushCutscene ? 2.6f : 1.85f);
        Material pupilMat = MakeLitMat("Leviathan_Pupil", new Color(0.02f, 0.01f, 0.01f), 0.95f, 0.05f, null,
            Color.black, 0f);
        Material mawMat = MakeLitMat("Leviathan_InnerMaw", new Color(0.22f, 0.03f, 0.05f), 0.48f, 0.04f, null,
            new Color(0.42f, 0.04f, 0.06f), isAmbushCutscene ? 0.35f : 0.18f);
        Material fangMat = MakeLitMat("Leviathan_RazorFang", new Color(0.90f, 0.87f, 0.76f), 0.78f, 0.06f, null,
            new Color(0.85f, 0.92f, 0.90f), 0.06f);

        // ── 1. CHEST / NECK / SHOULDERS (Segment 0, static anchor at holder) ──
        GameObject chestObj = CreateMeshPart("Leviathan_Chest", cachedTorso0Mesh, holder,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);

        // Dark recessed abyssal gullet strictly inside the neck volume behind the jaw hinge
        CreateMeshPart("Leviathan_Gullet", cachedGulletMesh, chestObj.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, mawMat, castShadows: false);

        // Swept pectoral wing-fins attached to lower-mid shoulders
        Transform[] pecFins = new Transform[2];
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? 1f : -1f;
            GameObject fin = CreateMeshPart(side > 0f ? "PectoralFin_R" : "PectoralFin_L",
                cachedPectoralFinMesh, chestObj.transform,
                new Vector3(side * 0.072f, -0.022f, 0.105f),
                Quaternion.Euler(6f, side * -12f, side * -18f),
                new Vector3(side, 1f, 1f),
                finMat);
            pecFins[s] = fin.transform;
        }

        // Flared abyssal gill frills / cheek spines framing the head from front-on & side-on
        for (int side = -1; side <= 1; side += 2)
        {
            for (int g = 0; g < 3; g++)
            {
                float yOff = 0.038f - g * 0.034f;
                float zOff = 0.205f - g * 0.016f;
                float roll = (18f - g * 20f) * side;
                float yaw = (26f + g * 5f) * side;
                float sz = 1.0f - g * 0.12f;

                CreateMeshPart($"GillFrill_{(side > 0 ? "R" : "L")}_{g}", cachedGillFrillMesh, chestObj.transform,
                    new Vector3(side * 0.070f, yOff, zOff),
                    Quaternion.Euler(-6f + g * 5f, yaw, roll),
                    new Vector3(side * sz, sz, sz),
                    g == 1 ? finMat : armorMat);
            }
        }

        // Chest dorsal spikes & lateral bioluminescent photophores
        AddDorsalSpikes(chestObj.transform, armorMat, biolumMat,
            new[] { 0.19f, 0.135f, 0.075f },
            new[] { 0.076f, 0.082f, 0.080f },
            new[] { 0.85f, 1.08f, 1.00f });
        AddLateralPhotophores(chestObj.transform, biolumMat,
            new[] { 0.175f, 0.115f, 0.055f },
            new[] { 0.084f, 0.090f, 0.087f },
            new[] { 0.012f, 0.008f, 0.004f },
            0.011f);

        // ── 2. ARTICULATED UPPER CRANIUM / SNOUT (hinged at z = +0.22) ──
        GameObject upperPivot = new GameObject("UpperJawPivot");
        upperPivot.transform.SetParent(holder, false);
        upperPivot.transform.localPosition = new Vector3(0f, 0.014f, 0.220f);

        CreateMeshPart("UpperSkull", cachedUpperSkullMesh, upperPivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);
        CreateMeshPart("UpperPalate", cachedUpperPalateMesh, upperPivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, mawMat, castShadows: false);

        // Swept-back Abyssal Crown Horns & Brow Crests
        for (int side = -1; side <= 1; side += 2)
        {
            string tag = side > 0 ? "R" : "L";
            // Primary swept crown horn rising from supraorbital brow ridge
            CreateMeshPart($"CrownHorn_{tag}", cachedHornMesh, upperPivot.transform,
                new Vector3(side * 0.054f, 0.054f, 0.055f),
                Quaternion.Euler(22f, side * 14f, side * -18f),
                new Vector3(side * 1.0f, 1.0f, 1.0f),
                armorMat);

            // Secondary lower temporal horn
            CreateMeshPart($"CheekHorn_{tag}", cachedHornMesh, upperPivot.transform,
                new Vector3(side * 0.068f, 0.022f, 0.022f),
                Quaternion.Euler(4f, side * 26f, side * -34f),
                new Vector3(side * 0.72f, 0.72f, 0.72f),
                armorMat);

            // Embedded glowing amber abyssal eye tucked directly under the brow socket (NEVER floating!)
            Vector3 eyePos = new Vector3(side * 0.056f, 0.024f, 0.095f);
            GameObject eyeGo = CreateMeshPart($"AbyssalEye_{tag}", cachedEyeBallMesh, upperPivot.transform,
                eyePos,
                Quaternion.Euler(0f, side * 22f, 0f),
                new Vector3(0.016f, 0.014f, 0.020f),
                eyeMat, castShadows: false);

            // Menacing vertical predator slit pupil on the outer-forward face of the eyeball
            CreateMeshPart($"EyePupil_{tag}", cachedPupilSlitMesh, eyeGo.transform,
                new Vector3(side * 0.36f, 0f, 0.62f),
                Quaternion.Euler(0f, side * 32f, 0f),
                new Vector3(0.28f, 0.78f, 0.34f),
                pupilMat, castShadows: false);

            // Bioluminescent brow-ridge accent nodes along snout
            for (int b = 0; b < 3; b++)
            {
                float bz = 0.08f + b * 0.052f;
                float bw = UpperJawHalfWidth(bz) - 0.002f;
                float by = 0.014f - b * 0.003f;
                CreateMeshPart($"SnoutPhotophore_{tag}_{b}", cachedPhotophoreMesh, upperPivot.transform,
                    new Vector3(side * bw, by, bz),
                    Quaternion.Euler(0f, side * 18f, 0f),
                    new Vector3(0.0075f, 0.0065f, 0.013f),
                    biolumMat, castShadows: false);
            }
        }

        // Upper curved razor fangs rooted strictly along the upper jawbone gumline
        AddUpperFangs(upperPivot.transform, fangMat);

        // ── 3. ARTICULATED LOWER MANDIBLE / JAW (hinged at z = +0.22) ──
        GameObject lowerPivot = new GameObject("LowerJawPivot");
        lowerPivot.transform.SetParent(holder, false);
        lowerPivot.transform.localPosition = new Vector3(0f, -0.016f, 0.220f);

        CreateMeshPart("LowerMandible", cachedLowerJawMesh, lowerPivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);
        CreateMeshPart("LowerInnerMouth", cachedLowerInnerMesh, lowerPivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, mawMat, castShadows: false);

        // Lower curved razor fangs rooted strictly along the lower jawbone gumline
        AddLowerFangs(lowerPivot.transform, fangMat);

        // ── 4. CHAINED SERPENTINE TORSO & TAIL SEGMENTS ──
        GameObject seg1Pivot = new GameObject("SpineSeg1_MidBody");
        seg1Pivot.transform.SetParent(holder, false);
        seg1Pivot.transform.localPosition = new Vector3(0f, 0f, 0.020f);
        CreateMeshPart("MidBodyMesh", cachedTorso1Mesh, seg1Pivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);
        AddDorsalSpikes(seg1Pivot.transform, armorMat, biolumMat,
            new[] { -0.025f, -0.085f, -0.145f },
            new[] { 0.072f, 0.066f, 0.058f },
            new[] { 0.95f, 0.88f, 0.78f });
        AddLateralPhotophores(seg1Pivot.transform, biolumMat,
            new[] { -0.03f, -0.095f, -0.155f },
            new[] { 0.080f, 0.072f, 0.064f },
            new[] { 0.002f, 0f, -0.002f },
            0.010f);

        GameObject seg2Pivot = new GameObject("SpineSeg2_RearBody");
        seg2Pivot.transform.SetParent(seg1Pivot.transform, false);
        seg2Pivot.transform.localPosition = new Vector3(0f, 0f, -0.180f);
        CreateMeshPart("RearBodyMesh", cachedTorso2Mesh, seg2Pivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);
        AddDorsalSpikes(seg2Pivot.transform, armorMat, biolumMat,
            new[] { -0.030f, -0.095f, -0.155f },
            new[] { 0.052f, 0.044f, 0.036f },
            new[] { 0.68f, 0.58f, 0.48f });
        AddLateralPhotophores(seg2Pivot.transform, biolumMat,
            new[] { -0.045f, -0.125f },
            new[] { 0.056f, 0.044f },
            new[] { -0.002f, -0.002f },
            0.0085f);

        // Pelvic trailing fins on rear body
        for (int side = -1; side <= 1; side += 2)
        {
            CreateMeshPart(side > 0 ? "PelvicFin_R" : "PelvicFin_L", cachedPelvicFinMesh, seg2Pivot.transform,
                new Vector3(side * 0.042f, -0.028f, -0.035f),
                Quaternion.Euler(10f, side * -10f, side * -28f),
                new Vector3(side, 1f, 1f),
                finMat);
        }

        GameObject seg3Pivot = new GameObject("SpineSeg3_Tail");
        seg3Pivot.transform.SetParent(seg2Pivot.transform, false);
        seg3Pivot.transform.localPosition = new Vector3(0f, 0f, -0.180f);
        CreateMeshPart("TailMesh", cachedTailMesh, seg3Pivot.transform,
            Vector3.zero, Quaternion.identity, Vector3.one, scaleMat);
        CreateMeshPart("CaudalTailFin", cachedCaudalFinMesh, seg3Pivot.transform,
            new Vector3(0f, 0f, -0.195f), Quaternion.identity, Vector3.one, finMat);

        // ── 5. ATTACH LIVE SERPENT UNDULATION + JAW RIG + CONTROLLED AURA LIGHT ──
        LeviathanSerpentMotion serpent = holder.gameObject.AddComponent<LeviathanSerpentMotion>();
        serpent.spineSegments = new[] { seg1Pivot.transform, seg2Pivot.transform, seg3Pivot.transform };
        serpent.pectoralFins = pecFins;
        serpent.aggressiveThrash = isAmbushCutscene;
        serpent.CacheBaseRotations();

        DeepLureFishCatalog.LeviathanJawRig rig = root.GetComponent<DeepLureFishCatalog.LeviathanJawRig>()
            ?? root.AddComponent<DeepLureFishCatalog.LeviathanJawRig>();
        rig.upperJawPivot = upperPivot.transform;
        rig.lowerJawPivot = lowerPivot.transform;
        rig.SetJawOpen(isAmbushCutscene ? 0.14f : 0.22f);

        // Controlled moody bioluminescent point light (illuminates the Leviathan & water without blowing out details)
        GameObject lightObj = new GameObject("MythicAuraLight");
        lightObj.transform.SetParent(holder, false);
        lightObj.transform.localPosition = new Vector3(0f, 0.14f, 0.28f);
        Light aura = lightObj.AddComponent<Light>();
        aura.type = LightType.Point;
        aura.color = Color.Lerp(bioColor, new Color(0.28f, 0.90f, 0.95f), 0.35f);
        aura.intensity = isAmbushCutscene ? 2.6f : 2.1f;
        aura.range = isAmbushCutscene ? 11.0f : 8.5f;
        rig.auraLight = aura;
    }

    // ── Jaw Width Profiles (shared by skull meshes AND fang placement so fangs NEVER float!) ──

    private static float UpperJawHalfWidth(float localZ)
    {
        float t = Mathf.Clamp01(localZ / 0.255f);
        // Broad muscular cheeks tapering smoothly to a fierce crocodilian snout tip
        return Mathf.Lerp(0.082f, 0.018f, Mathf.Pow(t, 1.32f));
    }

    private static float LowerJawHalfWidth(float localZ)
    {
        float t = Mathf.Clamp01(localZ / 0.238f);
        return Mathf.Lerp(0.072f, 0.014f, Mathf.Pow(t, 1.35f));
    }

    private static void AddUpperFangs(Transform upperPivot, Material fangMat)
    {
        // 7 curved sharp fangs per side + 2 prominent front fangs along the upper jaw arch
        const int perSide = 7;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < perSide; i++)
            {
                float frac = i / (float)(perSide - 1); // 0 = rear cheek, 1 = front snout
                float z = Mathf.Lerp(0.042f, 0.228f, frac);
                float halfW = UpperJawHalfWidth(z) - 0.007f;
                float x = side * Mathf.Max(0.010f, halfW);

                // Front fangs (i == perSide - 1 and perSide - 2) are prominent abyssal tusks
                float fangLen = (i == perSide - 1) ? 0.044f
                              : (i == perSide - 2) ? 0.036f
                              : Mathf.Lerp(0.022f, 0.032f, frac);
                float fangThick = fangLen * 0.26f;

                // Rooted directly inside the upper jaw rim (y = -0.004), pointing DOWN (-Y) and hooked back (-Z) & slightly inward
                Quaternion rot = Quaternion.Euler(8f, side * -6f, 180f - side * 6f);
                CreateMeshPart($"UpperFang_{(side > 0 ? "R" : "L")}_{i}", cachedFangMesh, upperPivot,
                    new Vector3(x, -0.004f, z),
                    rot,
                    new Vector3(fangThick, fangLen, fangThick),
                    fangMat);
            }
        }
    }

    private static void AddLowerFangs(Transform lowerPivot, Material fangMat)
    {
        // 6 curved sharp fangs per side staggered cleanly between upper fangs
        const int perSide = 6;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < perSide; i++)
            {
                float frac = i / (float)(perSide - 1);
                float z = Mathf.Lerp(0.052f, 0.214f, frac);
                float halfW = LowerJawHalfWidth(z) - 0.006f;
                float x = side * Mathf.Max(0.008f, halfW);

                float fangLen = (i == perSide - 1) ? 0.040f
                              : (i == perSide - 2) ? 0.031f
                              : Mathf.Lerp(0.019f, 0.028f, frac);
                float fangThick = fangLen * 0.25f;

                // Rooted directly inside the lower jaw rim (y = +0.004), pointing UP (+Y) and hooked back (-Z) & slightly inward
                Quaternion rot = Quaternion.Euler(-10f, side * -6f, side * 6f);
                CreateMeshPart($"LowerFang_{(side > 0 ? "R" : "L")}_{i}", cachedFangMesh, lowerPivot,
                    new Vector3(x, 0.004f, z),
                    rot,
                    new Vector3(fangThick, fangLen, fangThick),
                    fangMat);
            }
        }
    }

    private static void AddDorsalSpikes(
        Transform parent,
        Material armorMat,
        Material biolumMat,
        float[] zPositions,
        float[] yRoots,
        float[] scales)
    {
        for (int i = 0; i < zPositions.Length; i++)
        {
            float s = scales[i];
            GameObject spike = CreateMeshPart($"DorsalSpike_{i}", cachedDorsalSpikeMesh, parent,
                new Vector3(0f, yRoots[i] - 0.006f, zPositions[i]),
                Quaternion.Euler(-22f, 0f, 0f),
                new Vector3(s, s, s),
                armorMat);

            // Subtle glowing bioluminescent vein node at the base of each spine
            CreateMeshPart($"DorsalNode_{i}", cachedPhotophoreMesh, spike.transform,
                new Vector3(0f, 0.016f, -0.004f),
                Quaternion.identity,
                new Vector3(0.006f, 0.010f, 0.010f),
                biolumMat, castShadows: false);
        }
    }

    private static void AddLateralPhotophores(
        Transform parent,
        Material biolumMat,
        float[] zPositions,
        float[] halfWidths,
        float[] yPositions,
        float size)
    {
        for (int i = 0; i < zPositions.Length; i++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                CreateMeshPart($"Photophore_{(side > 0 ? "R" : "L")}_{i}", cachedPhotophoreMesh, parent,
                    new Vector3(side * (halfWidths[i] - 0.002f), yPositions[i], zPositions[i]),
                    Quaternion.identity,
                    new Vector3(size * 0.55f, size * 0.65f, size * 1.45f),
                    biolumMat, castShadows: false);
            }
        }
    }

    // ── Procedural Mesh Construction ──────────────────────────────────────────

    private static void EnsureMeshesBuilt()
    {
        if (cachedUpperSkullMesh != null) return;

        cachedUpperSkullMesh = BuildUpperSkullMesh();
        cachedUpperPalateMesh = BuildUpperPalateMesh();
        cachedLowerJawMesh = BuildLowerMandibleMesh();
        cachedLowerInnerMesh = BuildLowerInnerMouthMesh();
        cachedGulletMesh = BuildGulletMesh();
        cachedFangMesh = BuildCurvedFangMesh();
        cachedHornMesh = BuildSweptHornMesh();

        // Segment 0 (Chest/Neck): z from +0.235 back to +0.015 (slight overlap with skull & seg1)
        cachedTorso0Mesh = BuildLoftedBodyMesh("Leviathan_Torso0", new[]
        {
            new RingSpec( 0.012f, 0.088f, 0.082f,  0.000f, 0.18f),
            new RingSpec( 0.070f, 0.094f, 0.086f,  0.002f, 0.22f),
            new RingSpec( 0.140f, 0.092f, 0.085f,  0.003f, 0.24f),
            new RingSpec( 0.205f, 0.084f, 0.076f,  0.002f, 0.20f),
            new RingSpec( 0.238f, 0.074f, 0.064f,  0.000f, 0.12f)
        }, capBack: true, capFront: true);

        // Segment 1 (Mid-Body, local z from +0.025 to -0.195)
        cachedTorso1Mesh = BuildLoftedBodyMesh("Leviathan_Torso1", new[]
        {
            new RingSpec(-0.195f, 0.064f, 0.060f, -0.002f, 0.22f),
            new RingSpec(-0.125f, 0.074f, 0.069f, -0.001f, 0.24f),
            new RingSpec(-0.050f, 0.083f, 0.077f,  0.000f, 0.24f),
            new RingSpec( 0.022f, 0.088f, 0.082f,  0.000f, 0.18f)
        }, capBack: true, capFront: true);

        // Segment 2 (Rear-Body, local z from +0.020 to -0.195)
        cachedTorso2Mesh = BuildLoftedBodyMesh("Leviathan_Torso2", new[]
        {
            new RingSpec(-0.195f, 0.036f, 0.040f, -0.002f, 0.26f),
            new RingSpec(-0.120f, 0.047f, 0.048f, -0.002f, 0.24f),
            new RingSpec(-0.045f, 0.058f, 0.055f, -0.002f, 0.22f),
            new RingSpec( 0.020f, 0.064f, 0.060f, -0.002f, 0.20f)
        }, capBack: true, capFront: true);

        // Segment 3 (Serpent Tail, local z from +0.018 to -0.210)
        cachedTailMesh = BuildLoftedBodyMesh("Leviathan_Tail", new[]
        {
            new RingSpec(-0.210f, 0.008f, 0.014f,  0.000f, 0.25f),
            new RingSpec(-0.140f, 0.017f, 0.023f, -0.001f, 0.26f),
            new RingSpec(-0.065f, 0.027f, 0.032f, -0.002f, 0.26f),
            new RingSpec( 0.018f, 0.036f, 0.040f, -0.002f, 0.24f)
        }, capBack: true, capFront: true);

        cachedPectoralFinMesh = BuildSweptFinMesh("Leviathan_PecFin", spanX: 0.21f, chordZ: 0.15f, sweepBack: 0.16f, thickness: 0.010f);
        cachedPelvicFinMesh = BuildSweptFinMesh("Leviathan_PelvicFin", spanX: 0.105f, chordZ: 0.085f, sweepBack: 0.095f, thickness: 0.007f);
        cachedCaudalFinMesh = BuildCaudalTailFinMesh();
        cachedGillFrillMesh = BuildGillFrillMesh();
        cachedDorsalSpikeMesh = BuildDorsalSpikeMesh();
        cachedPhotophoreMesh = BuildDiamondGemMesh("Leviathan_Photophore");
        cachedEyeBallMesh = BuildLowPolySphereMesh("Leviathan_EyeSphere", rings: 8, segs: 12);
        cachedPupilSlitMesh = BuildDiamondGemMesh("Leviathan_PupilSlit");
    }

    private struct RingSpec
    {
        public float z;
        public float rx;
        public float ry;
        public float yOffset;
        public float dorsalCrest;

        public RingSpec(float z, float rx, float ry, float yOffset, float dorsalCrest)
        {
            this.z = z;
            this.rx = rx;
            this.ry = ry;
            this.yOffset = yOffset;
            this.dorsalCrest = dorsalCrest;
        }
    }

    private static Mesh BuildLoftedBodyMesh(string name, RingSpec[] rings, bool capBack, bool capFront)
    {
        const int sides = 10;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int r = 0; r < rings.Length; r++)
        {
            RingSpec spec = rings[r];
            float v = r / (float)Mathf.Max(1, rings.Length - 1);
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                float cos = Mathf.Cos(a);
                float sin = Mathf.Sin(a);

                // Pronounced armored dorsal keel (+Y) & subtle armored lateral ridge
                float ridgeBoost = sin > 0.72f ? (sin - 0.72f) / 0.28f * spec.dorsalCrest : 0f;
                float x = cos * spec.rx;
                float y = spec.yOffset + sin * spec.ry * (1f + ridgeBoost);
                verts.Add(new Vector3(x, y, spec.z));
                uvs.Add(new Vector2(s / (float)sides, v * 2.0f));
            }
        }

        // Connect adjacent rings (z increases with r -> outward CW winding is (a, b, d) and (a, d, c))
        for (int r = 0; r < rings.Length - 1; r++)
        {
            int r0 = r * sides;
            int r1 = (r + 1) * sides;
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                int a = r0 + s;
                int b = r0 + sNext;
                int c = r1 + s;
                int d = r1 + sNext;
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        if (capBack)
        {
            int cIdx = verts.Count;
            RingSpec back = rings[0];
            verts.Add(new Vector3(0f, back.yOffset, back.z - 0.004f));
            uvs.Add(new Vector2(0.5f, 0f));
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                tris.Add(cIdx); tris.Add(sNext); tris.Add(s);
            }
        }

        if (capFront)
        {
            int cIdx = verts.Count;
            RingSpec front = rings[rings.Length - 1];
            int baseIdx = (rings.Length - 1) * sides;
            verts.Add(new Vector3(0f, front.yOffset, front.z + 0.004f));
            uvs.Add(new Vector2(0.5f, 1f));
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                tris.Add(cIdx); tris.Add(baseIdx + s); tris.Add(baseIdx + sNext);
            }
        }

        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildUpperSkullMesh()
    {
        // Vaulted armored crocodilian/sea-dragon cranium & snout (local z = -0.025 to +0.258)
        float[] zs = { -0.025f, 0.020f, 0.075f, 0.130f, 0.185f, 0.232f, 0.258f };
        float[] heights = { 0.056f, 0.068f, 0.066f, 0.048f, 0.036f, 0.022f, 0.009f };
        float[] browFlare = { 0.000f, 0.004f, 0.011f, 0.006f, 0.002f, 0.000f, 0.000f };

        // 8-point cross-section around the arch: bottom-right -> side -> brow -> top -> brow -> side -> bottom-left -> palate-center
        const int ringPts = 8;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int r = 0; r < zs.Length; r++)
        {
            float z = zs[r];
            float w = UpperJawHalfWidth(Mathf.Max(0f, z));
            float h = heights[r];
            float bf = browFlare[r];
            float bottomY = -0.006f;
            float v = r / (float)(zs.Length - 1);

            // Ordered CCW in XY from right-bottom up and around (matches our (a,b,d)/(a,d,c) outward formula!)
            Vector3[] ring =
            {
                new Vector3( w,          bottomY,          z), // 0: right jaw rim
                new Vector3( w * 0.96f,  h * 0.45f,        z), // 1: right cheek
                new Vector3( w * 0.72f + bf, h * 0.88f,    z), // 2: right brow ridge
                new Vector3( 0f,         h,                z), // 3: dorsal nasal crest
                new Vector3(-(w * 0.72f + bf), h * 0.88f,  z), // 4: left brow ridge
                new Vector3(-w * 0.96f,  h * 0.45f,        z), // 5: left cheek
                new Vector3(-w,          bottomY,          z), // 6: left jaw rim
                new Vector3( 0f,         bottomY + 0.004f, z)  // 7: underside palate center
            };

            for (int s = 0; s < ringPts; s++)
            {
                verts.Add(ring[s]);
                uvs.Add(new Vector2(s / (float)ringPts, v * 1.5f));
            }
        }

        ConnectRingSlices(verts, uvs, tris, zs.Length, ringPts, capBack: true, capFront: true,
            new Vector3(0f, 0.020f, -0.032f), new Vector3(0f, 0.002f, 0.266f));

        return CreateFlatFacetedMesh("Leviathan_UpperSkull", verts, uvs, tris);
    }

    private static Mesh BuildUpperPalateMesh()
    {
        // Recessed crimson upper palate roof strictly inset inside the upper jaw
        float[] zs = { 0.005f, 0.075f, 0.155f, 0.228f };
        var verts = new List<Vector3>();
        var tris = new List<int>();

        for (int r = 0; r < zs.Length; r++)
        {
            float z = zs[r];
            float w = Mathf.Max(0.008f, UpperJawHalfWidth(z) - 0.011f);
            verts.Add(new Vector3(-w, -0.008f, z));
            verts.Add(new Vector3(0f, -0.002f, z));
            verts.Add(new Vector3(w, -0.008f, z));
        }

        // Normals facing DOWN (-Y) into the open mouth
        for (int r = 0; r < zs.Length - 1; r++)
        {
            int a = r * 3;
            int b = (r + 1) * 3;
            tris.Add(a);     tris.Add(b + 1); tris.Add(b);
            tris.Add(a);     tris.Add(a + 1); tris.Add(b + 1);
            tris.Add(a + 1); tris.Add(b + 2); tris.Add(b + 1);
            tris.Add(a + 1); tris.Add(a + 2); tris.Add(b + 2);
        }

        Mesh mesh = new Mesh { name = "Leviathan_UpperPalate" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildLowerMandibleMesh()
    {
        // Heavy armored lower jawbone (local z = -0.020 to +0.238)
        float[] zs = { -0.020f, 0.025f, 0.085f, 0.145f, 0.200f, 0.238f };
        float[] depths = { 0.044f, 0.046f, 0.042f, 0.034f, 0.024f, 0.011f };

        const int ringPts = 8;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int r = 0; r < zs.Length; r++)
        {
            float z = zs[r];
            float w = LowerJawHalfWidth(Mathf.Max(0f, z));
            float d = depths[r];
            float topY = 0.006f;
            float v = r / (float)(zs.Length - 1);

            // Ordered CCW in XY so (a,b,d)/(a,d,c) points OUTWARD!
            Vector3[] ring =
            {
                new Vector3( w,         topY,          z), // 0: right jaw rim
                new Vector3( 0f,        topY - 0.004f, z), // 1: top inner floor center
                new Vector3(-w,         topY,          z), // 2: left jaw rim
                new Vector3(-w * 0.92f, -d * 0.45f,    z), // 3: left cheek lower
                new Vector3(-w * 0.56f, -d * 0.88f,    z), // 4: left chin angle
                new Vector3( 0f,        -d,            z), // 5: armored chin keel
                new Vector3( w * 0.56f, -d * 0.88f,    z), // 6: right chin angle
                new Vector3( w * 0.92f, -d * 0.45f,    z)  // 7: right cheek lower
            };

            for (int s = 0; s < ringPts; s++)
            {
                verts.Add(ring[s]);
                uvs.Add(new Vector2(s / (float)ringPts, v * 1.4f));
            }
        }

        ConnectRingSlices(verts, uvs, tris, zs.Length, ringPts, capBack: true, capFront: true,
            new Vector3(0f, -0.018f, -0.026f), new Vector3(0f, 0.000f, 0.246f));

        return CreateFlatFacetedMesh("Leviathan_LowerMandible", verts, uvs, tris);
    }

    private static Mesh BuildLowerInnerMouthMesh()
    {
        // Recessed crimson floor & tongue ridge strictly inside lower jawbone
        float[] zs = { 0.005f, 0.075f, 0.145f, 0.212f };
        var verts = new List<Vector3>();
        var tris = new List<int>();

        for (int r = 0; r < zs.Length; r++)
        {
            float z = zs[r];
            float w = Mathf.Max(0.007f, LowerJawHalfWidth(z) - 0.010f);
            float tongueLift = r == 1 ? 0.011f : (r == 2 ? 0.008f : 0.004f);
            verts.Add(new Vector3(-w, 0.007f, z));
            verts.Add(new Vector3(0f, 0.007f + tongueLift, z));
            verts.Add(new Vector3(w, 0.007f, z));
        }

        // Normals facing UP (+Y) into the open mouth
        for (int r = 0; r < zs.Length - 1; r++)
        {
            int a = r * 3;
            int b = (r + 1) * 3;
            tris.Add(a);     tris.Add(b);     tris.Add(b + 1);
            tris.Add(a);     tris.Add(b + 1); tris.Add(a + 1);
            tris.Add(a + 1); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(a + 1); tris.Add(b + 2); tris.Add(a + 2);
        }

        Mesh mesh = new Mesh { name = "Leviathan_LowerInnerMouth" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildGulletMesh()
    {
        // Inward-facing dark crimson abyssal throat tunnel strictly inside Chest (z = +0.11 to +0.228)
        // Smaller than Chest radii (0.084/0.076) so it NEVER pokes through the outside skin!
        const int sides = 10;
        float[] zs = { 0.110f, 0.165f, 0.228f };
        float[] rxs = { 0.014f, 0.044f, 0.062f };
        float[] rys = { 0.012f, 0.036f, 0.048f };

        var verts = new List<Vector3>();
        var tris = new List<int>();

        for (int r = 0; r < zs.Length; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * rxs[r], Mathf.Sin(a) * rys[r], zs[r]));
            }
        }

        // Reverse winding so interior throat walls face INWARD toward the camera looking into the jaws!
        for (int r = 0; r < zs.Length - 1; r++)
        {
            int r0 = r * sides;
            int r1 = (r + 1) * sides;
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                int a = r0 + s;
                int b = r0 + sNext;
                int c = r1 + s;
                int d = r1 + sNext;
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }
        }

        // Deep throat back wall facing +Z
        int cIdx = verts.Count;
        verts.Add(new Vector3(0f, 0f, zs[0]));
        for (int s = 0; s < sides; s++)
        {
            int sNext = (s + 1) % sides;
            tris.Add(cIdx); tris.Add(s); tris.Add(sNext);
        }

        Mesh mesh = new Mesh { name = "Leviathan_Gullet" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildCurvedFangMesh()
    {
        // Unit-height (y = 0 base -> y = 1 razor tip) curved, tapered 6-sided conical predator fang
        const int sides = 6;
        const int steps = 4;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int st = 0; st < steps; st++)
        {
            float t = st / (float)steps; // 0 .. 0.75
            float radius = Mathf.Lerp(0.50f, 0.14f, t);
            float y = t;
            float zCurve = -t * t * 0.28f; // subtle predator backward hook toward throat
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * radius, y, zCurve + Mathf.Sin(a) * radius * 1.15f));
                uvs.Add(new Vector2(s / (float)sides, t));
            }
        }

        // Sharp razor tip at y = 1.0
        int tipIdx = verts.Count;
        verts.Add(new Vector3(0f, 1.0f, -0.34f));
        uvs.Add(new Vector2(0.5f, 1f));

        // Note: y increases with st, and around +Y axis: (cos a, y, sin a)
        // Cross(p(s+1)-p(s), p(st+1)-p(s)) = Cross((-sin, 0, cos), (0, 1, 0)) = (-cos, 0, -sin) -> INWARD
        // So outward winding around +Y is (a, c, d) and (a, d, b)!
        for (int st = 0; st < steps - 1; st++)
        {
            int r0 = st * sides;
            int r1 = (st + 1) * sides;
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                int a = r0 + s;
                int b = r0 + sNext;
                int c = r1 + s;
                int d = r1 + sNext;
                tris.Add(a); tris.Add(c); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(b);
            }
        }

        int lastRing = (steps - 1) * sides;
        for (int s = 0; s < sides; s++)
        {
            int sNext = (s + 1) % sides;
            tris.Add(lastRing + s); tris.Add(tipIdx); tris.Add(lastRing + sNext);
        }

        return CreateFlatFacetedMesh("Leviathan_CurvedFang", verts, uvs, tris);
    }

    private static Mesh BuildSweptHornMesh()
    {
        // Swept-back armored abyssal dragon horn (extends from root at origin toward -Z/+Y)
        const int sides = 5;
        const int steps = 5;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int st = 0; st < steps; st++)
        {
            float t = st / (float)steps;
            float radius = Mathf.Lerp(0.018f, 0.0045f, t);
            float z = -t * 0.145f;
            float y = t * 0.042f + t * t * 0.022f;
            float x = t * 0.024f;
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius, z));
                uvs.Add(new Vector2(s / (float)sides, t));
            }
        }

        int tipIdx = verts.Count;
        verts.Add(new Vector3(0.032f, 0.072f, -0.175f));
        uvs.Add(new Vector2(0.5f, 1f));

        // z decreases with st -> opposite of z-increasing winding!
        for (int st = 0; st < steps - 1; st++)
        {
            int r0 = st * sides;
            int r1 = (st + 1) * sides;
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                int a = r0 + s;
                int b = r0 + sNext;
                int c = r1 + s;
                int d = r1 + sNext;
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }
        }

        int lastRing = (steps - 1) * sides;
        for (int s = 0; s < sides; s++)
        {
            int sNext = (s + 1) % sides;
            tris.Add(lastRing + s); tris.Add(tipIdx); tris.Add(lastRing + sNext);
        }

        return CreateFlatFacetedMesh("Leviathan_SweptHorn", verts, uvs, tris);
    }

    private static Mesh BuildSweptFinMesh(string name, float spanX, float chordZ, float sweepBack, float thickness)
    {
        // Faceted swept-back wing-fin extending along +X (mirror via scale.x = -1 for left side)
        Vector3 rootFront = new Vector3(0f, 0f, chordZ * 0.45f);
        Vector3 rootMid   = new Vector3(0f, 0f, -chordZ * 0.05f);
        Vector3 rootBack  = new Vector3(0f, 0f, -chordZ * 0.55f);
        Vector3 midLead   = new Vector3(spanX * 0.55f, 0.004f, -sweepBack * 0.28f);
        Vector3 midTrail  = new Vector3(spanX * 0.48f, -0.004f, -sweepBack * 0.85f);
        Vector3 tip       = new Vector3(spanX, -0.015f, -sweepBack);

        Vector3 topRidge  = new Vector3(spanX * 0.25f, thickness, -sweepBack * 0.12f);
        Vector3 botRidge  = new Vector3(spanX * 0.25f, -thickness, -sweepBack * 0.12f);

        var verts = new List<Vector3>
        {
            rootFront, rootMid, rootBack, midLead, midTrail, tip, topRidge, botRidge
        };
        var uvs = new List<Vector2>
        {
            new Vector2(0,1), new Vector2(0,0.5f), new Vector2(0,0),
            new Vector2(0.55f,0.8f), new Vector2(0.5f,0.1f), new Vector2(1,0.3f),
            new Vector2(0.25f,0.6f), new Vector2(0.25f,0.6f)
        };
        var tris = new List<int>();

        // Top surface (+Y outward)
        AddTri(tris, 0, 3, 6);
        AddTri(tris, 3, 5, 6);
        AddTri(tris, 5, 4, 6);
        AddTri(tris, 4, 2, 6);
        AddTri(tris, 2, 1, 6);
        AddTri(tris, 1, 0, 6);

        // Bottom surface (-Y outward)
        AddTri(tris, 0, 7, 3);
        AddTri(tris, 3, 7, 5);
        AddTri(tris, 5, 7, 4);
        AddTri(tris, 4, 7, 2);
        AddTri(tris, 2, 7, 1);
        AddTri(tris, 1, 7, 0);

        return CreateFlatFacetedMesh(name, verts, uvs, tris);
    }

    private static Mesh BuildCaudalTailFinMesh()
    {
        // Dramatic tall asymmetric crescent abyssal tail fin (in YZ plane, swept toward -Z)
        var verts = new List<Vector3>
        {
            new Vector3(0f,  0.014f,  0.010f), // 0: root top
            new Vector3(0f, -0.014f,  0.010f), // 1: root bottom
            new Vector3(0f,  0.145f, -0.155f), // 2: upper crescent tip (longer!)
            new Vector3(0f,  0.045f, -0.085f), // 3: upper notch
            new Vector3(0f,  0.000f, -0.068f), // 4: center fork
            new Vector3(0f, -0.040f, -0.080f), // 5: lower notch
            new Vector3(0f, -0.115f, -0.130f), // 6: lower crescent tip
            new Vector3( 0.008f, 0f, -0.032f), // 7: right spine ridge
            new Vector3(-0.008f, 0f, -0.032f)  // 8: left spine ridge
        };
        var uvs = new List<Vector2>();
        for (int i = 0; i < verts.Count; i++) uvs.Add(new Vector2(verts[i].z * -5f, verts[i].y * 3f + 0.5f));

        var tris = new List<int>();
        // Right side (+X outward)
        AddTri(tris, 0, 7, 2);
        AddTri(tris, 2, 7, 3);
        AddTri(tris, 3, 7, 4);
        AddTri(tris, 4, 7, 5);
        AddTri(tris, 5, 7, 6);
        AddTri(tris, 6, 7, 1);
        AddTri(tris, 1, 7, 0);

        // Left side (-X outward)
        AddTri(tris, 0, 2, 8);
        AddTri(tris, 2, 3, 8);
        AddTri(tris, 3, 4, 8);
        AddTri(tris, 4, 5, 8);
        AddTri(tris, 5, 6, 8);
        AddTri(tris, 6, 1, 8);
        AddTri(tris, 1, 0, 8);

        return CreateFlatFacetedMesh("Leviathan_CaudalFin", verts, uvs, tris);
    }

    private static Mesh BuildGillFrillMesh()
    {
        // Swept jagged cheek/gill plate extending outward (+X) and backward (-Z) with clean front/back thickness
        var verts = new List<Vector3>
        {
            new Vector3(0f,     0.015f,  0.014f), // 0: root top
            new Vector3(0f,    -0.015f,  0.014f), // 1: root bottom
            new Vector3(0.088f, 0.022f, -0.085f), // 2: sharp swept tip
            new Vector3(0.034f,-0.018f, -0.056f), // 3: trailing edge
            new Vector3(0.028f, 0.002f, -0.012f), // 4: front/outer face ridge (+Z)
            new Vector3(0.020f, 0.002f, -0.034f)  // 5: back/inner face ridge (-Z)
        };
        var uvs = new List<Vector2>
        {
            Vector2.zero, Vector2.up, Vector2.one, Vector2.right, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f)
        };
        var tris = new List<int>();
        // Front face (+Z / +X outward)
        AddTri(tris, 0, 4, 2);
        AddTri(tris, 2, 4, 3);
        AddTri(tris, 3, 4, 1);
        AddTri(tris, 1, 4, 0);

        // Back face (-Z / -X outward)
        AddTri(tris, 0, 2, 5);
        AddTri(tris, 2, 3, 5);
        AddTri(tris, 3, 1, 5);
        AddTri(tris, 1, 0, 5);

        return CreateFlatFacetedMesh("Leviathan_GillFrill", verts, uvs, tris);
    }

    private static Mesh BuildDorsalSpikeMesh()
    {
        // Blade-like swept dorsal spine (narrow in X, tall in Y, swept back in -Z)
        var verts = new List<Vector3>
        {
            new Vector3( 0.008f, 0f,      0.018f), // 0: right front base
            new Vector3(-0.008f, 0f,      0.018f), // 1: left front base
            new Vector3(-0.007f, 0f,     -0.022f), // 2: left back base
            new Vector3( 0.007f, 0f,     -0.022f), // 3: right back base
            new Vector3( 0f,     0.068f, -0.032f)  // 4: sharp swept apex
        };
        var uvs = new List<Vector2>
        {
            new Vector2(0,0), new Vector2(1,0), new Vector2(1,0.5f), new Vector2(0,0.5f), new Vector2(0.5f,1)
        };
        var tris = new List<int>();
        AddTri(tris, 0, 4, 1); // front
        AddTri(tris, 1, 4, 2); // left
        AddTri(tris, 2, 4, 3); // back
        AddTri(tris, 3, 4, 0); // right

        return CreateFlatFacetedMesh("Leviathan_DorsalSpike", verts, uvs, tris);
    }

    private static Mesh BuildDiamondGemMesh(string name)
    {
        // Compact 8-triangle octahedron (bioluminescent photophore / vertical slit pupil)
        var verts = new List<Vector3>
        {
            new Vector3( 0f,  1f,  0f), // 0: top
            new Vector3( 0f, -1f,  0f), // 1: bottom
            new Vector3( 1f,  0f,  0f), // 2: +X
            new Vector3( 0f,  0f,  1f), // 3: +Z
            new Vector3(-1f,  0f,  0f), // 4: -X
            new Vector3( 0f,  0f, -1f)  // 5: -Z
        };
        var uvs = new List<Vector2>
        {
            new Vector2(0.5f,1), new Vector2(0.5f,0),
            new Vector2(0,0.5f), new Vector2(0.25f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0.75f,0.5f)
        };
        var tris = new List<int>();
        // Upper 4 faces
        AddTri(tris, 0, 3, 2);
        AddTri(tris, 0, 4, 3);
        AddTri(tris, 0, 5, 4);
        AddTri(tris, 0, 2, 5);
        // Lower 4 faces
        AddTri(tris, 1, 2, 3);
        AddTri(tris, 1, 3, 4);
        AddTri(tris, 1, 4, 5);
        AddTri(tris, 1, 5, 2);

        return CreateFlatFacetedMesh(name, verts, uvs, tris);
    }

    private static Mesh BuildLowPolySphereMesh(string name, int rings, int segs)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();

        verts.Add(new Vector3(0f, 1f, 0f)); // 0: north pole
        for (int r = 1; r < rings; r++)
        {
            float phi = (r / (float)rings) * Mathf.PI;
            float sinP = Mathf.Sin(phi);
            float cosP = Mathf.Cos(phi);
            for (int s = 0; s < segs; s++)
            {
                float theta = (s / (float)segs) * Mathf.PI * 2f;
                verts.Add(new Vector3(sinP * Mathf.Cos(theta), cosP, sinP * Mathf.Sin(theta)));
            }
        }
        int southIdx = verts.Count;
        verts.Add(new Vector3(0f, -1f, 0f));

        // Top cap
        for (int s = 0; s < segs; s++)
        {
            int sNext = (s + 1) % segs;
            tris.Add(0); tris.Add(1 + sNext); tris.Add(1 + s);
        }
        // Middle bands
        for (int r = 0; r < rings - 2; r++)
        {
            int r0 = 1 + r * segs;
            int r1 = 1 + (r + 1) * segs;
            for (int s = 0; s < segs; s++)
            {
                int sNext = (s + 1) % segs;
                tris.Add(r0 + s); tris.Add(r0 + sNext); tris.Add(r1 + sNext);
                tris.Add(r0 + s); tris.Add(r1 + sNext); tris.Add(r1 + s);
            }
        }
        // Bottom cap
        int lastRow = 1 + (rings - 2) * segs;
        for (int s = 0; s < segs; s++)
        {
            int sNext = (s + 1) % segs;
            tris.Add(southIdx); tris.Add(lastRow + s); tris.Add(lastRow + sNext);
        }

        Mesh m = new Mesh { name = name };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static void ConnectRingSlices(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        int sliceCount,
        int ringPts,
        bool capBack,
        bool capFront,
        Vector3 backCenter,
        Vector3 frontCenter)
    {
        for (int r = 0; r < sliceCount - 1; r++)
        {
            int r0 = r * ringPts;
            int r1 = (r + 1) * ringPts;
            for (int s = 0; s < ringPts; s++)
            {
                int sNext = (s + 1) % ringPts;
                int a = r0 + s;
                int b = r0 + sNext;
                int c = r1 + s;
                int d = r1 + sNext;
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        if (capBack)
        {
            int cIdx = verts.Count;
            verts.Add(backCenter);
            uvs.Add(new Vector2(0.5f, 0f));
            for (int s = 0; s < ringPts; s++)
            {
                int sNext = (s + 1) % ringPts;
                tris.Add(cIdx); tris.Add(sNext); tris.Add(s);
            }
        }

        if (capFront)
        {
            int cIdx = verts.Count;
            int lastBase = (sliceCount - 1) * ringPts;
            verts.Add(frontCenter);
            uvs.Add(new Vector2(0.5f, 1f));
            for (int s = 0; s < ringPts; s++)
            {
                int sNext = (s + 1) % ringPts;
                tris.Add(cIdx); tris.Add(lastBase + s); tris.Add(lastBase + sNext);
            }
        }
    }

    private static Mesh CreateFlatFacetedMesh(string name, List<Vector3> srcVerts, List<Vector2> srcUvs, List<int> srcTris)
    {
        int triCount = srcTris.Count;
        Vector3[] flatVerts = new Vector3[triCount];
        Vector2[] flatUvs = new Vector2[triCount];
        int[] flatTris = new int[triCount];

        bool hasUvs = srcUvs != null && srcUvs.Count == srcVerts.Count;
        for (int i = 0; i < triCount; i++)
        {
            int vi = srcTris[i];
            flatVerts[i] = srcVerts[vi];
            flatUvs[i] = hasUvs ? srcUvs[vi] : Vector2.zero;
            flatTris[i] = i;
        }

        Mesh mesh = new Mesh { name = name };
        mesh.vertices = flatVerts;
        mesh.uv = flatUvs;
        mesh.triangles = flatTris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddTri(List<int> tris, int a, int b, int c)
    {
        tris.Add(a);
        tris.Add(b);
        tris.Add(c);
    }

    private static GameObject CreateMeshPart(
        string name,
        Mesh mesh,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Vector3 localScale,
        Material mat,
        bool castShadows = true)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return go;
    }

    private static Material MakeLitMat(
        string name,
        Color baseColor,
        float smoothness,
        float metallic,
        Texture2D tex,
        Color emissionColor,
        float emissionIntensity)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (tex != null)
        {
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emissionIntensity > 0.005f && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor * emissionIntensity);
        }
        return mat;
    }

    private static Texture2D GetOrCreateAbyssalScaleTexture()
    {
        if (cachedAbyssalScaleTex != null) return cachedAbyssalScaleTex;

        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Leviathan_AbyssalArmorScaleTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Repeat
        };

        const float cols = 12f;
        const float rows = 14f;
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float rowIdx = Mathf.Floor(v * rows);
                float cellU = Mathf.Repeat(u * cols + (rowIdx % 2f) * 0.5f, 1f) - 0.5f;
                float cellV = Mathf.Repeat(v * rows, 1f) - 0.5f;
                float dist = Mathf.Sqrt(cellU * cellU * 1.4f + cellV * cellV * 1.15f);

                // Heavy armored sea-dragon scale plates with dark crevices
                float plate = Mathf.SmoothStep(0.56f, 0.24f, dist);
                float ridge = Mathf.SmoothStep(0.32f, 0.16f, Mathf.Abs(cellU));
                float noise = Mathf.PerlinNoise(u * 10f + 1.7f, v * 10f + 4.2f);
                float shade = Mathf.Clamp(0.52f + plate * 0.34f + ridge * 0.08f + (noise - 0.5f) * 0.16f, 0.38f, 1.0f);
                tex.SetPixel(x, y, new Color(shade, shade * 1.03f, shade * 1.06f, 1f));
            }
        }
        tex.Apply(updateMipmaps: true, makeNoLongerReadable: false);
        cachedAbyssalScaleTex = tex;
        return cachedAbyssalScaleTex;
    }
}
