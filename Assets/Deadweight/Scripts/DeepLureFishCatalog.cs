using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Rarity tiers matching the 30-fish DeepLure 3D catalog:
/// - Common: Rows 1-3 (18 species: Bass -> Tuna)
/// - Rare: Rows 4-5 (8 species: Wahoo -> Squid)
/// - Mythic: Legendary Row 5 (4 species: Glowfin, Crystal Carp, Mistcat, Leviathan)
/// - Anomaly: High-insanity horror remains (Days 2-5)
/// </summary>
public enum FishRarity
{
    Common = 0,
    Rare = 1,
    Mythic = 2,
    Anomaly = 3
}

/// <summary>
/// Central registry, multi-pack 3D archetype mapper, rarity/weight/size/economy model, and visual builder
/// for all 30 fish across our unified 4-pack library:
///   - DeepLure3D (DL3D_Fish_Bass)
///   - CursedLake PSX Fish Pack (PSX_Barracuda, PSX_Carp, PSX_Catfish, PSX_Clownfish, PSX_Perch, PSX_Rainbow_Trout, PSX_Salmon, PSX_Tuna)
///   - Quaternius Animated Fish (Q_Shark, Q_MantaRay, Q_Whale, Q_Fish1, Q_Fish2, Q_Fish3)
///   - Pixit3D Undersea Collection (Pixit_Cuttlefish, Pixit_Puffer, Pixit_Octopus)
/// Plus live catch-flop motion, weight-accurate cube-root sizing, and a colossal articulated Leviathan!
/// </summary>
public static class DeepLureFishCatalog
{
    public enum SilhouetteKind
    {
        Standard,
        LongPredator,
        TallFlat,
        Billfish,
        Sailfish,
        Shark,
        Angler,
        Viperfish,
        Squid,
        Glowfin,
        CrystalCarp,
        Mistcat,
        Leviathan
    }

    public sealed class FishSpeciesDef
    {
        public string id;
        public string displayName;
        public FishRarity rarity;
        public string flavorText;
        public string archetypeResourceName; // Exact prefab in Resources/Deadweight/Fish/
        public bool preserveNativeColors;    // True for 1:1 native-textured species (Bass, Perch, Trout, Barracuda, Tuna, Shark)
        public float minWeightKg;
        public float maxWeightKg;
        public float baseLengthMeters;       // Real-world length at mid-weight
        public int basePrice;
        public float pricePerKg;
        public float tierWeight;             // Relative selection weight inside its rarity tier
        public float fightDifficulty;        // 0.85 (easy common) -> 3.35 (brutal Leviathan)
        public Color bodyColor;
        public Color accentColor;
        public Color emissionColor;
        public float emissionIntensity;
        public float metallic;
        public float smoothness;
        public Vector3 proportionScale;      // (Width, Height, Length) ratio tweak
        public SilhouetteKind silhouette;

        public float MidWeightKg => (minWeightKg + maxWeightKg) * 0.5f;
        public bool IsLeviathan => string.Equals(id, "Leviathan", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Optional handle attached to spawned Leviathan models so cutscenes can animate its massive jaws.</summary>
    public sealed class LeviathanJawRig : MonoBehaviour
    {
        public Transform upperJawPivot;
        public Transform lowerJawPivot;
        public Light auraLight;

        public void SetJawOpen(float open01)
        {
            float t = Mathf.Clamp01(open01);
            if (upperJawPivot != null) upperJawPivot.localRotation = Quaternion.Euler(-t * 26f, 0f, 0f);
            if (lowerJawPivot != null) lowerJawPivot.localRotation = Quaternion.Euler(t * 46f, 0f, 0f);
        }
    }

    /// <summary>Lightweight lively catch-flop animation so caught fish wiggle energetically when pulled from the water.</summary>
    public sealed class FishAliveWiggle : MonoBehaviour
    {
        public float wiggleSpeed = 11f;
        public float yawAmplitude = 10f;
        public float rollAmplitude = 7f;
        private Quaternion baseLocalRot;
        private float seed;
        private bool initialized;

        private void OnEnable()
        {
            CaptureBaseTransform();
        }

        public void CaptureBaseTransform()
        {
            baseLocalRot = transform.localRotation;
            if (!initialized)
            {
                seed = UnityEngine.Random.Range(0f, 50f);
                initialized = true;
            }
        }

        private void Update()
        {
            TickAnimation(Time.time);
        }

        /// <summary>Evaluates the catch-flop wiggle at an explicit clock time (used at runtime and in Edit Mode preview).</summary>
        public void TickAnimation(float clockTime)
        {
            if (!initialized)
            {
                CaptureBaseTransform();
            }

            float t = (clockTime + seed) * wiggleSpeed;
            float yaw = Mathf.Sin(t) * yawAmplitude;
            float roll = Mathf.Cos(t * 0.7f) * rollAmplitude;
            transform.localRotation = baseLocalRot * Quaternion.Euler(0f, yaw, roll);
        }
    }

    private const string ResourcesFishFolder = "Deadweight/Fish/";
    private const string ResourcesFishPrefix = "Deadweight/Fish/DL3D_Fish_";
    private const string ResourcesBaseMatPath = "Deadweight/Fish/DL3D_Fish_BaseMat";

    private static readonly List<FishSpeciesDef> allSpecies = BuildSpeciesList();
    private static readonly Dictionary<string, FishSpeciesDef> byNameOrId = BuildLookup(allSpecies);
    private static readonly List<FishSpeciesDef> commonPool = FilterByRarity(FishRarity.Common);
    private static readonly List<FishSpeciesDef> rarePool = FilterByRarity(FishRarity.Rare);
    private static readonly List<FishSpeciesDef> mythicPool = FilterByRarity(FishRarity.Mythic);

    private static readonly Dictionary<string, GameObject> prefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
    private static Material cachedBaseMaterial;

    public static IReadOnlyList<FishSpeciesDef> AllSpecies => allSpecies;

    // ── Species Definitions (Exact 30 fish mapped to 16+ distinct real 3D models) ─
    private static List<FishSpeciesDef> BuildSpeciesList()
    {
        return new List<FishSpeciesDef>
        {
            // ═══ COMMON — ROW 1 (Freshwater, 6 fish) ═══
            new FishSpeciesDef
            {
                id = "Bass", displayName = "Bass", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Perch", preserveNativeColors = false,
                flavorText = "Olive-backed and sturdy. A familiar weight at the end of a morning line.",
                minWeightKg = 1.2f, maxWeightKg = 5.8f, baseLengthMeters = 0.48f,
                basePrice = 10, pricePerKg = 2.6f, tierWeight = 1.25f, fightDifficulty = 1.00f,
                bodyColor = new Color(0.68f, 0.80f, 0.56f), accentColor = new Color(0.28f, 0.36f, 0.20f),
                metallic = 0.10f, smoothness = 0.52f,
                proportionScale = new Vector3(1.06f, 1.04f, 1.00f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Bluegill", displayName = "Bluegill", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Carp", preserveNativeColors = false,
                flavorText = "Small, banded, and darting quick near the dock pilings.",
                minWeightKg = 0.25f, maxWeightKg = 1.15f, baseLengthMeters = 0.22f,
                basePrice = 6, pricePerKg = 4.2f, tierWeight = 1.30f, fightDifficulty = 0.85f,
                bodyColor = new Color(0.56f, 0.74f, 0.94f), accentColor = new Color(0.90f, 0.54f, 0.24f),
                metallic = 0.14f, smoothness = 0.55f,
                proportionScale = new Vector3(0.84f, 1.18f, 0.90f), silhouette = SilhouetteKind.TallFlat
            },
            new FishSpeciesDef
            {
                id = "Perch", displayName = "Perch", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Perch", preserveNativeColors = true,
                flavorText = "Golden-green flanks with dark vertical bars. Tastes fine fried over coal.",
                minWeightKg = 0.40f, maxWeightKg = 2.00f, baseLengthMeters = 0.30f,
                basePrice = 7, pricePerKg = 3.5f, tierWeight = 1.25f, fightDifficulty = 0.90f,
                bodyColor = Color.white, accentColor = new Color(0.76f, 0.30f, 0.14f),
                metallic = 0.12f, smoothness = 0.52f,
                proportionScale = Vector3.one, silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Pike", displayName = "Pike", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Barracuda", preserveNativeColors = false,
                flavorText = "Long-jawed ambush hunter lurking in the cold coastal reeds.",
                minWeightKg = 2.2f, maxWeightKg = 11.5f, baseLengthMeters = 0.86f,
                basePrice = 14, pricePerKg = 2.2f, tierWeight = 0.95f, fightDifficulty = 1.12f,
                bodyColor = new Color(0.52f, 0.74f, 0.44f), accentColor = new Color(0.72f, 0.44f, 0.26f),
                metallic = 0.10f, smoothness = 0.50f,
                proportionScale = new Vector3(0.96f, 0.94f, 1.12f), silhouette = SilhouetteKind.LongPredator
            },
            new FishSpeciesDef
            {
                id = "Trout", displayName = "Trout", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Rainbow_Trout", preserveNativeColors = true,
                flavorText = "Speckled silver with a rose stripe. Quiet mornings used to feel like this.",
                minWeightKg = 0.80f, maxWeightKg = 4.40f, baseLengthMeters = 0.46f,
                basePrice = 9, pricePerKg = 2.8f, tierWeight = 1.20f, fightDifficulty = 0.95f,
                bodyColor = Color.white, accentColor = new Color(0.86f, 0.48f, 0.54f),
                metallic = 0.18f, smoothness = 0.58f,
                proportionScale = Vector3.one, silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "GoldKoi", displayName = "Gold Koi", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Carp", preserveNativeColors = false,
                flavorText = "Bright orange-gold scales flashing like a lantern under black water.",
                minWeightKg = 1.0f, maxWeightKg = 6.2f, baseLengthMeters = 0.52f,
                basePrice = 16, pricePerKg = 3.0f, tierWeight = 0.80f, fightDifficulty = 0.95f,
                bodyColor = new Color(1.00f, 0.66f, 0.18f), accentColor = new Color(1.00f, 0.84f, 0.36f),
                metallic = 0.20f, smoothness = 0.64f,
                proportionScale = new Vector3(1.05f, 1.04f, 0.98f), silhouette = SilhouetteKind.Standard
            },

            // ═══ COMMON — ROW 2 (Saltwater, 6 fish) ═══
            new FishSpeciesDef
            {
                id = "Albacore", displayName = "Albacore", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Tuna", preserveNativeColors = false,
                flavorText = "Compact blue-backed tuna that strikes hard and runs straight.",
                minWeightKg = 5.0f, maxWeightKg = 18.0f, baseLengthMeters = 0.92f,
                basePrice = 18, pricePerKg = 1.6f, tierWeight = 0.95f, fightDifficulty = 1.15f,
                bodyColor = new Color(0.62f, 0.78f, 0.96f), accentColor = new Color(0.22f, 0.34f, 0.56f),
                metallic = 0.30f, smoothness = 0.68f,
                proportionScale = new Vector3(0.95f, 0.94f, 1.06f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Amberjack", displayName = "Amberjack", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Salmon", preserveNativeColors = false,
                flavorText = "Broad-shouldered reef cruiser with a faint amber stripe along its flank.",
                minWeightKg = 4.5f, maxWeightKg = 22.0f, baseLengthMeters = 0.98f,
                basePrice = 18, pricePerKg = 1.5f, tierWeight = 0.90f, fightDifficulty = 1.18f,
                bodyColor = new Color(0.94f, 0.84f, 0.54f), accentColor = new Color(0.60f, 0.52f, 0.24f),
                metallic = 0.22f, smoothness = 0.62f,
                proportionScale = new Vector3(1.06f, 1.10f, 1.00f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Barracuda", displayName = "Barracuda", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Barracuda", preserveNativeColors = true,
                flavorText = "Razor-toothed silver torpedo. Don't put your fingers near its jaw.",
                minWeightKg = 3.0f, maxWeightKg = 16.0f, baseLengthMeters = 1.08f,
                basePrice = 16, pricePerKg = 1.8f, tierWeight = 0.90f, fightDifficulty = 1.18f,
                bodyColor = Color.white, accentColor = new Color(0.32f, 0.40f, 0.48f),
                metallic = 0.36f, smoothness = 0.70f,
                proportionScale = Vector3.one, silhouette = SilhouetteKind.LongPredator
            },
            new FishSpeciesDef
            {
                id = "Bonito", displayName = "Bonito", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Tuna", preserveNativeColors = false,
                flavorText = "Striped mackerel-kin prized by harbor crews for rich dark meat.",
                minWeightKg = 1.8f, maxWeightKg = 6.8f, baseLengthMeters = 0.58f,
                basePrice = 12, pricePerKg = 2.4f, tierWeight = 1.10f, fightDifficulty = 1.02f,
                bodyColor = new Color(0.56f, 0.74f, 0.94f), accentColor = new Color(0.20f, 0.34f, 0.56f),
                metallic = 0.30f, smoothness = 0.66f,
                proportionScale = new Vector3(0.92f, 0.90f, 1.10f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Grouper", displayName = "Grouper", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Catfish", preserveNativeColors = false,
                flavorText = "Heavy mottled bottom-dweller that hugs the sunken pilings.",
                minWeightKg = 4.0f, maxWeightKg = 24.0f, baseLengthMeters = 0.88f,
                basePrice = 20, pricePerKg = 1.5f, tierWeight = 0.88f, fightDifficulty = 1.22f,
                bodyColor = new Color(0.56f, 0.44f, 0.36f), accentColor = new Color(0.30f, 0.24f, 0.18f),
                metallic = 0.06f, smoothness = 0.38f,
                proportionScale = new Vector3(1.16f, 1.16f, 0.96f), silhouette = SilhouetteKind.TallFlat
            },
            new FishSpeciesDef
            {
                id = "Mackerel", displayName = "Mackerel", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Salmon", preserveNativeColors = false,
                flavorText = "Slick silver-teal schooling fish. Barnaby always buys these by the crate.",
                minWeightKg = 0.50f, maxWeightKg = 2.40f, baseLengthMeters = 0.38f,
                basePrice = 8, pricePerKg = 3.2f, tierWeight = 1.30f, fightDifficulty = 0.90f,
                bodyColor = new Color(0.64f, 0.86f, 0.96f), accentColor = new Color(0.22f, 0.46f, 0.58f),
                metallic = 0.36f, smoothness = 0.70f,
                proportionScale = new Vector3(0.84f, 0.84f, 1.12f), silhouette = SilhouetteKind.Standard
            },

            // ═══ COMMON — ROW 3 (Saltwater, 6 fish) ═══
            new FishSpeciesDef
            {
                id = "Mahi", displayName = "Mahi", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Salmon", preserveNativeColors = false,
                flavorText = "Electric gold-and-emerald flanks that fade the moment it hits the deck.",
                minWeightKg = 3.5f, maxWeightKg = 15.5f, baseLengthMeters = 0.96f,
                basePrice = 18, pricePerKg = 2.0f, tierWeight = 0.90f, fightDifficulty = 1.16f,
                bodyColor = new Color(0.82f, 0.96f, 0.34f), accentColor = new Color(0.18f, 0.72f, 0.76f),
                metallic = 0.24f, smoothness = 0.68f,
                proportionScale = new Vector3(0.88f, 1.08f, 1.16f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Mullet", displayName = "Mullet", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Salmon", preserveNativeColors = true,
                flavorText = "Humble grey harbor jumper. Common in Blackwater's shallows.",
                minWeightKg = 0.60f, maxWeightKg = 3.10f, baseLengthMeters = 0.40f,
                basePrice = 8, pricePerKg = 2.8f, tierWeight = 1.25f, fightDifficulty = 0.88f,
                bodyColor = new Color(0.84f, 0.88f, 0.90f), accentColor = new Color(0.42f, 0.46f, 0.48f),
                metallic = 0.24f, smoothness = 0.56f,
                proportionScale = new Vector3(0.94f, 0.94f, 1.02f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Sablefish", displayName = "Sablefish", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Rainbow_Trout", preserveNativeColors = false,
                flavorText = "Cold charcoal-black cod pulled from the darker trenches off the pier.",
                minWeightKg = 2.0f, maxWeightKg = 9.2f, baseLengthMeters = 0.68f,
                basePrice = 14, pricePerKg = 2.2f, tierWeight = 1.00f, fightDifficulty = 1.05f,
                bodyColor = new Color(0.36f, 0.40f, 0.45f), accentColor = new Color(0.16f, 0.18f, 0.22f),
                metallic = 0.14f, smoothness = 0.50f,
                proportionScale = new Vector3(0.92f, 0.90f, 1.12f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "SeaBass", displayName = "Sea Bass", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Perch", preserveNativeColors = false,
                flavorText = "Heavy slate-silver harbor bass. Vance counts these first on quota sheets.",
                minWeightKg = 1.5f, maxWeightKg = 8.4f, baseLengthMeters = 0.62f,
                basePrice = 13, pricePerKg = 2.4f, tierWeight = 1.15f, fightDifficulty = 1.06f,
                bodyColor = new Color(0.76f, 0.82f, 0.88f), accentColor = new Color(0.36f, 0.42f, 0.46f),
                metallic = 0.22f, smoothness = 0.58f,
                proportionScale = new Vector3(1.02f, 1.04f, 1.04f), silhouette = SilhouetteKind.Standard
            },
            new FishSpeciesDef
            {
                id = "Snapper", displayName = "Snapper", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Carp", preserveNativeColors = false,
                flavorText = "Deep crimson scales that glow red in the sunset mist.",
                minWeightKg = 1.5f, maxWeightKg = 9.5f, baseLengthMeters = 0.58f,
                basePrice = 15, pricePerKg = 2.5f, tierWeight = 1.05f, fightDifficulty = 1.06f,
                bodyColor = new Color(0.96f, 0.34f, 0.32f), accentColor = new Color(0.70f, 0.20f, 0.22f),
                metallic = 0.16f, smoothness = 0.56f,
                proportionScale = new Vector3(0.96f, 1.14f, 1.02f), silhouette = SilhouetteKind.TallFlat
            },
            new FishSpeciesDef
            {
                id = "Tuna", displayName = "Tuna", rarity = FishRarity.Common,
                archetypeResourceName = "PSX_Tuna", preserveNativeColors = true,
                flavorText = "Thick-bodied open-water powerhouse. Pulls hard enough to blister palms.",
                minWeightKg = 8.0f, maxWeightKg = 36.0f, baseLengthMeters = 1.26f,
                basePrice = 24, pricePerKg = 1.2f, tierWeight = 0.78f, fightDifficulty = 1.28f,
                bodyColor = Color.white, accentColor = new Color(0.88f, 0.74f, 0.24f),
                metallic = 0.34f, smoothness = 0.70f,
                proportionScale = new Vector3(1.08f, 1.06f, 1.04f), silhouette = SilhouetteKind.Standard
            },

            // ═══ RARE — ROW 4 + ROW 5 (Wahoo -> Squid, 8 fish) ═══
            new FishSpeciesDef
            {
                id = "Wahoo", displayName = "Wahoo", rarity = FishRarity.Rare,
                archetypeResourceName = "PSX_Barracuda", preserveNativeColors = false,
                flavorText = "Cobalt-striped speed demon of the outer current. Strips line in seconds.",
                minWeightKg = 12.0f, maxWeightKg = 45.0f, baseLengthMeters = 1.55f,
                basePrice = 50, pricePerKg = 1.5f, tierWeight = 1.25f, fightDifficulty = 1.48f,
                bodyColor = new Color(0.44f, 0.70f, 0.98f), accentColor = new Color(0.14f, 0.32f, 0.62f),
                metallic = 0.40f, smoothness = 0.74f,
                proportionScale = new Vector3(0.88f, 0.90f, 1.22f), silhouette = SilhouetteKind.LongPredator
            },
            new FishSpeciesDef
            {
                id = "Marlin", displayName = "Marlin", rarity = FishRarity.Rare,
                archetypeResourceName = "PSX_Tuna", preserveNativeColors = false,
                flavorText = "Royal-blue pelagic monarch armed with a spear-like bill.",
                minWeightKg = 45.0f, maxWeightKg = 165.0f, baseLengthMeters = 2.65f,
                basePrice = 70, pricePerKg = 0.65f, tierWeight = 1.00f, fightDifficulty = 1.78f,
                bodyColor = new Color(0.28f, 0.56f, 1.00f), accentColor = new Color(0.10f, 0.24f, 0.64f),
                metallic = 0.36f, smoothness = 0.72f,
                proportionScale = new Vector3(0.86f, 0.90f, 1.28f), silhouette = SilhouetteKind.Billfish
            },
            new FishSpeciesDef
            {
                id = "Sailfish", displayName = "Sailfish", rarity = FishRarity.Rare,
                archetypeResourceName = "PSX_Barracuda", preserveNativeColors = false,
                flavorText = "Crowned by an electric sapphire dorsal sail that slices the swell.",
                minWeightKg = 25.0f, maxWeightKg = 88.0f, baseLengthMeters = 2.38f,
                basePrice = 64, pricePerKg = 0.95f, tierWeight = 1.05f, fightDifficulty = 1.68f,
                bodyColor = new Color(0.24f, 0.62f, 1.00f), accentColor = new Color(0.12f, 0.38f, 0.96f),
                metallic = 0.34f, smoothness = 0.72f,
                proportionScale = new Vector3(0.82f, 0.94f, 1.22f), silhouette = SilhouetteKind.Sailfish
            },
            new FishSpeciesDef
            {
                id = "Swordfish", displayName = "Swordfish", rarity = FishRarity.Rare,
                archetypeResourceName = "PSX_Tuna", preserveNativeColors = false,
                flavorText = "Bronze-backed gladiator of the deep shelf. Fights like a wild horse.",
                minWeightKg = 52.0f, maxWeightKg = 185.0f, baseLengthMeters = 2.78f,
                basePrice = 74, pricePerKg = 0.62f, tierWeight = 0.95f, fightDifficulty = 1.82f,
                bodyColor = new Color(0.58f, 0.50f, 0.46f), accentColor = new Color(0.26f, 0.22f, 0.24f),
                metallic = 0.32f, smoothness = 0.66f,
                proportionScale = new Vector3(0.92f, 0.94f, 1.24f), silhouette = SilhouetteKind.Billfish
            },
            new FishSpeciesDef
            {
                id = "Shark", displayName = "Shark", rarity = FishRarity.Rare,
                archetypeResourceName = "Q_Shark", preserveNativeColors = true,
                flavorText = "Cold black eyes and sandpaper hide. Even Barnaby steps back from this one.",
                minWeightKg = 68.0f, maxWeightKg = 245.0f, baseLengthMeters = 3.05f,
                basePrice = 84, pricePerKg = 0.55f, tierWeight = 0.85f, fightDifficulty = 1.92f,
                bodyColor = new Color(0.88f, 0.90f, 0.92f), accentColor = new Color(0.24f, 0.28f, 0.32f),
                metallic = 0.14f, smoothness = 0.46f,
                proportionScale = Vector3.one, silhouette = SilhouetteKind.Shark
            },
            new FishSpeciesDef
            {
                id = "Angler", displayName = "Angler", rarity = FishRarity.Rare,
                archetypeResourceName = "Pixit_Puffer", preserveNativeColors = false,
                flavorText = "Swollen abyssal predator dangling a sickly glowing lure before its teeth.",
                minWeightKg = 6.0f, maxWeightKg = 24.0f, baseLengthMeters = 0.88f,
                basePrice = 68, pricePerKg = 2.2f, tierWeight = 1.00f, fightDifficulty = 1.52f,
                bodyColor = new Color(0.42f, 0.30f, 0.26f), accentColor = new Color(0.92f, 0.86f, 0.34f),
                emissionColor = new Color(0.32f, 0.95f, 0.76f), emissionIntensity = 0.35f,
                metallic = 0.08f, smoothness = 0.38f,
                proportionScale = new Vector3(1.12f, 1.12f, 0.96f), silhouette = SilhouetteKind.Angler
            },
            new FishSpeciesDef
            {
                id = "Viperfish", displayName = "Viperfish", rarity = FishRarity.Rare,
                archetypeResourceName = "PSX_Barracuda", preserveNativeColors = false,
                flavorText = "Needle-fanged nightmare dragged up from sunless trench water.",
                minWeightKg = 2.5f, maxWeightKg = 9.5f, baseLengthMeters = 0.64f,
                basePrice = 62, pricePerKg = 4.4f, tierWeight = 1.05f, fightDifficulty = 1.48f,
                bodyColor = new Color(0.26f, 0.28f, 0.36f), accentColor = new Color(0.72f, 0.86f, 0.96f),
                emissionColor = new Color(0.26f, 0.68f, 0.96f), emissionIntensity = 0.28f,
                metallic = 0.30f, smoothness = 0.64f,
                proportionScale = new Vector3(0.78f, 0.84f, 1.28f), silhouette = SilhouetteKind.Viperfish
            },
            new FishSpeciesDef
            {
                id = "Squid", displayName = "Squid", rarity = FishRarity.Rare,
                archetypeResourceName = "Pixit_Cuttlefish", preserveNativeColors = false,
                flavorText = "Ink-slick crimson mantle and grasping arms curling tight around the hook.",
                minWeightKg = 14.0f, maxWeightKg = 65.0f, baseLengthMeters = 1.88f,
                basePrice = 68, pricePerKg = 1.2f, tierWeight = 0.95f, fightDifficulty = 1.62f,
                bodyColor = new Color(0.78f, 0.34f, 0.36f), accentColor = new Color(0.40f, 0.14f, 0.18f),
                metallic = 0.10f, smoothness = 0.68f,
                proportionScale = new Vector3(0.92f, 0.92f, 1.22f), silhouette = SilhouetteKind.Squid
            },

            // ═══ MYTHIC / LEGENDARY — ROW 5 (4 super-rare, heavy, brutal catches!) ═══
            new FishSpeciesDef
            {
                id = "Glowfin", displayName = "Glowfin", rarity = FishRarity.Mythic,
                archetypeResourceName = "Q_MantaRay", preserveNativeColors = false,
                flavorText = "LEGENDARY MYTHIC — Bioluminescent deep-trench spirit trailing wings of cold cyan light.",
                minWeightKg = 55.0f, maxWeightKg = 125.0f, baseLengthMeters = 2.25f,
                basePrice = 245, pricePerKg = 1.6f, tierWeight = 1.15f, fightDifficulty = 2.35f,
                bodyColor = new Color(0.24f, 0.86f, 0.96f), accentColor = new Color(0.42f, 1.00f, 0.86f),
                emissionColor = new Color(0.18f, 0.88f, 1.00f), emissionIntensity = 1.40f,
                metallic = 0.35f, smoothness = 0.86f,
                proportionScale = new Vector3(1.12f, 0.95f, 1.16f), silhouette = SilhouetteKind.Glowfin
            },
            new FishSpeciesDef
            {
                id = "CrystalCarp", displayName = "Crystal Carp", rarity = FishRarity.Mythic,
                archetypeResourceName = "PSX_Carp", preserveNativeColors = false,
                flavorText = "LEGENDARY MYTHIC — Living amethyst quartz scales chiming softly in the cold fog.",
                minWeightKg = 75.0f, maxWeightKg = 170.0f, baseLengthMeters = 2.45f,
                basePrice = 285, pricePerKg = 1.5f, tierWeight = 1.05f, fightDifficulty = 2.55f,
                bodyColor = new Color(0.76f, 0.58f, 1.00f), accentColor = new Color(0.96f, 0.42f, 0.84f),
                emissionColor = new Color(0.62f, 0.34f, 0.98f), emissionIntensity = 1.15f,
                metallic = 0.68f, smoothness = 0.94f,
                proportionScale = new Vector3(1.12f, 1.14f, 1.04f), silhouette = SilhouetteKind.CrystalCarp
            },
            new FishSpeciesDef
            {
                id = "Mistcat", displayName = "Mistcat", rarity = FishRarity.Mythic,
                archetypeResourceName = "PSX_Catfish", preserveNativeColors = false,
                flavorText = "LEGENDARY MYTHIC — Ancient pale-eyed river phantom whispered about by old Blackwater skippers.",
                minWeightKg = 115.0f, maxWeightKg = 240.0f, baseLengthMeters = 2.95f,
                basePrice = 325, pricePerKg = 1.4f, tierWeight = 0.95f, fightDifficulty = 2.78f,
                bodyColor = new Color(0.56f, 0.72f, 0.78f), accentColor = new Color(0.32f, 0.48f, 0.54f),
                emissionColor = new Color(0.36f, 0.68f, 0.78f), emissionIntensity = 0.22f,
                metallic = 0.18f, smoothness = 0.58f,
                proportionScale = new Vector3(1.14f, 1.06f, 1.10f), silhouette = SilhouetteKind.Mistcat
            },
            new FishSpeciesDef
            {
                id = "Leviathan", displayName = "Leviathan", rarity = FishRarity.Mythic,
                archetypeResourceName = "Q_Shark", preserveNativeColors = false,
                flavorText = "LEGENDARY MYTHIC — A colossal abyssal titan. Few who hook it live to tell the tale.",
                minWeightKg = 480.0f, maxWeightKg = 1150.0f, baseLengthMeters = 6.80f, // BIGGGG!!
                basePrice = 540, pricePerKg = 0.75f, tierWeight = 0.70f, fightDifficulty = 3.30f,
                bodyColor = new Color(0.08f, 0.24f, 0.30f), accentColor = new Color(0.06f, 0.22f, 0.30f),
                emissionColor = new Color(0.16f, 0.92f, 0.88f), emissionIntensity = 1.15f,
                metallic = 0.24f, smoothness = 0.72f,
                proportionScale = new Vector3(1.12f, 1.12f, 1.18f), silhouette = SilhouetteKind.Leviathan
            }
        };
    }

    private static Dictionary<string, FishSpeciesDef> BuildLookup(List<FishSpeciesDef> list)
    {
        var map = new Dictionary<string, FishSpeciesDef>(StringComparer.OrdinalIgnoreCase);
        foreach (FishSpeciesDef def in list)
        {
            map[def.id] = def;
            map[def.displayName] = def;
        }
        return map;
    }

    private static List<FishSpeciesDef> FilterByRarity(FishRarity rarity)
    {
        var list = new List<FishSpeciesDef>();
        foreach (FishSpeciesDef def in allSpecies)
        {
            if (def.rarity == rarity) list.Add(def);
        }
        return list;
    }

    public static FishSpeciesDef FindSpecies(string nameOrId)
    {
        if (string.IsNullOrWhiteSpace(nameOrId)) return null;
        if (byNameOrId.TryGetValue(nameOrId.Trim(), out FishSpeciesDef exact)) return exact;
        foreach (FishSpeciesDef def in allSpecies)
        {
            if (nameOrId.IndexOf(def.displayName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                nameOrId.IndexOf(def.id, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return def;
            }
        }
        return null;
    }

    public static FishSpeciesDef GetLeviathan() => FindSpecies("Leviathan");

    /// <summary>
    /// Rolls a fish species and realistic weight.
    /// Mythic fish are SUPER RARE (~1.0% on pier, ~3.2% out in deep water on the boat, +0.25%/day).
    /// Rare fish are ~12% on pier and ~18.5% in deep water.
    /// </summary>
    private static int lastMythicRollDay = -1;
    private static readonly HashSet<string> mythicsRolledToday = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static FishSpeciesDef RollRandomFish(bool isDeepWater, int currentDay, out float weightKg)
    {
        if (currentDay != lastMythicRollDay)
        {
            lastMythicRollDay = currentDay;
            mythicsRolledToday.Clear();
        }

        float dayBonus = Mathf.Clamp(currentDay - 1, 0, 4);
        float mythicChance = (isDeepWater ? 0.032f : 0.010f) + dayBonus * 0.0025f;
        float rareChance = (isDeepWater ? 0.185f : 0.120f) + dayBonus * 0.008f;

        float roll = UnityEngine.Random.value;
        List<FishSpeciesDef> pool;
        if (roll < mythicChance)
        {
            // Avoid rolling the exact same Mythic species twice in a single day
            List<FishSpeciesDef> freshMythics = new List<FishSpeciesDef>();
            for (int i = 0; i < mythicPool.Count; i++)
            {
                if (!mythicsRolledToday.Contains(mythicPool[i].id))
                {
                    freshMythics.Add(mythicPool[i]);
                }
            }
            pool = freshMythics.Count > 0 ? freshMythics : rarePool;
        }
        else if (roll < mythicChance + rareChance)
        {
            pool = rarePool;
        }
        else
        {
            pool = commonPool;
        }

        FishSpeciesDef picked = PickWeighted(pool);
        if (picked != null && picked.rarity == FishRarity.Mythic)
        {
            mythicsRolledToday.Add(picked.id);
        }
        weightKg = RollWeightForSpecies(picked);
        return picked;
    }

    public static float RollWeightForSpecies(FishSpeciesDef def)
    {
        if (def == null) return UnityEngine.Random.Range(1.0f, 4.5f);
        float u = (UnityEngine.Random.value + UnityEngine.Random.value) * 0.5f;
        if (UnityEngine.Random.value < 0.14f)
        {
            u = Mathf.Lerp(u, 1f, UnityEngine.Random.Range(0.25f, 0.70f));
        }
        float w = Mathf.Lerp(def.minWeightKg, def.maxWeightKg, u);
        return Mathf.Round(w * 10f) * 0.1f;
    }

    private static FishSpeciesDef PickWeighted(List<FishSpeciesDef> pool)
    {
        if (pool == null || pool.Count == 0) return allSpecies[0];
        float total = 0f;
        for (int i = 0; i < pool.Count; i++) total += Mathf.Max(0.01f, pool[i].tierWeight);
        float r = UnityEngine.Random.value * total;
        float acc = 0f;
        for (int i = 0; i < pool.Count; i++)
        {
            acc += Mathf.Max(0.01f, pool[i].tierWeight);
            if (r <= acc) return pool[i];
        }
        return pool[pool.Count - 1];
    }

    // ── Economy & Weight-Accurate Sizing ─────────────────────────────────────

    public static int CalculateSellValue(FishSpeciesDef def, float weightKg, bool isHallucination)
    {
        if (isHallucination)
        {
            return Mathf.Clamp(Mathf.RoundToInt(26f + weightKg * 4.5f), 25, 78);
        }

        if (def == null)
        {
            return Mathf.Max(8, Mathf.RoundToInt(10f + weightKg * 2.4f));
        }

        float raw = def.basePrice + weightKg * def.pricePerKg;
        return Mathf.Max(6, Mathf.RoundToInt(raw));
    }

    public static int CalculateSellValueByName(string fishName, float weightKg, bool isHallucination)
    {
        return CalculateSellValue(FindSpecies(fishName), weightKg, isHallucination);
    }

    public static float ComputeTargetLengthMeters(FishSpeciesDef def, float weightKg)
    {
        if (def == null)
        {
            return Mathf.Clamp(0.28f * Mathf.Pow(Mathf.Max(0.2f, weightKg), 0.333f), 0.20f, 2.2f);
        }

        float midW = Mathf.Max(0.2f, def.MidWeightKg);
        float ratio = Mathf.Clamp(weightKg / midW, 0.35f, 2.4f);
        float length = def.baseLengthMeters * Mathf.Pow(ratio, 1f / 3f);

        if (def.IsLeviathan)
        {
            return Mathf.Clamp(length, 5.8f, 9.2f);
        }

        return Mathf.Clamp(length, 0.18f, 3.8f);
    }

    // ── Distinguishable Rarity Styling (100% LiberationSans-safe ASCII) ──────

    public static string GetRarityName(FishRarity rarity)
    {
        return rarity switch
        {
            FishRarity.Common => "COMMON",
            FishRarity.Rare => "RARE",
            FishRarity.Mythic => "MYTHIC",
            FishRarity.Anomaly => "ANOMALY",
            _ => "COMMON"
        };
    }

    public static string GetRarityHex(FishRarity rarity)
    {
        return rarity switch
        {
            FishRarity.Common => "#D4E2EC",   // Crisp Coastal Silver-White
            FishRarity.Rare => "#4AB8FF",     // Bright Deep-Ocean Sapphire Blue
            FishRarity.Mythic => "#FFB830",   // Molten Legendary Gold
            FishRarity.Anomaly => "#FF5454",  // Blood Crimson
            _ => "#D4E2EC"
        };
    }

    public static Color GetRarityColor(FishRarity rarity)
    {
        return rarity switch
        {
            FishRarity.Common => new Color(0.83f, 0.89f, 0.93f, 1f),
            FishRarity.Rare => new Color(0.29f, 0.72f, 1.00f, 1f),
            FishRarity.Mythic => new Color(1.00f, 0.74f, 0.18f, 1f),
            FishRarity.Anomaly => new Color(1.00f, 0.33f, 0.33f, 1f),
            _ => Color.white
        };
    }

    public static Color GetRarityRowBgColor(FishRarity rarity, bool selected)
    {
        if (selected)
        {
            return rarity switch
            {
                FishRarity.Rare => new Color(0.16f, 0.38f, 0.62f, 1f),
                FishRarity.Mythic => new Color(0.56f, 0.38f, 0.10f, 1f),
                FishRarity.Anomaly => new Color(0.52f, 0.14f, 0.18f, 1f),
                _ => new Color(0.28f, 0.42f, 0.52f, 1f)
            };
        }

        return rarity switch
        {
            FishRarity.Rare => new Color(0.09f, 0.19f, 0.32f, 0.94f),
            FishRarity.Mythic => new Color(0.30f, 0.21f, 0.06f, 0.96f),
            FishRarity.Anomaly => new Color(0.28f, 0.10f, 0.12f, 0.94f),
            _ => new Color(0.12f, 0.15f, 0.20f, 0.92f)
        };
    }

    public static string GetRarityRichBadge(FishRarity rarity)
    {
        return rarity switch
        {
            FishRarity.Common => "<color=#B5C7D4>[COMMON]</color>",
            FishRarity.Rare => "<b><color=#4AB8FF>[RARE]</color></b>",
            FishRarity.Mythic => "<b><color=#FFB830>[* MYTHIC *]</color></b>",
            FishRarity.Anomaly => "<b><color=#FF5454>[ANOMALY]</color></b>",
            _ => "<color=#B5C7D4>[COMMON]</color>"
        };
    }

    public static string FormatFishRichLabel(string fishName, FishRarity rarity)
    {
        string hex = GetRarityHex(rarity);
        string badge = GetRarityRichBadge(rarity);
        if (rarity == FishRarity.Mythic)
        {
            return $"{badge} <b><color={hex}>{fishName.ToUpperInvariant()}</color></b>";
        }
        if (rarity == FishRarity.Rare || rarity == FishRarity.Anomaly)
        {
            return $"{badge} <b><color={hex}>{fishName}</color></b>";
        }
        return $"{badge} <color={hex}>{fishName}</color>";
    }

    public static FishRarity ResolveRarity(string fishName, bool isHallucination, FishRarity fallback = FishRarity.Common)
    {
        if (isHallucination) return FishRarity.Anomaly;
        FishSpeciesDef def = FindSpecies(fishName);
        return def != null ? def.rarity : fallback;
    }

    // ── Multi-Pack 3D Visual Builder ─────────────────────────────────────────

    private static GameObject LoadCachedResourcePrefab(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return null;
        if (prefabCache.TryGetValue(resourcePath, out GameObject cached))
        {
            return cached;
        }
        GameObject loaded = Resources.Load<GameObject>(resourcePath);
        prefabCache[resourcePath] = loaded;
        return loaded;
    }

    private static GameObject ResolveBestPrefabForSpecies(FishSpeciesDef def, out bool isExactDeepLureOverride)
    {
        isExactDeepLureOverride = false;
        if (def != null)
        {
            // 1. Always load the species' mapped clean archetype (PSXPack / Quaternius / Pixit3D) first
            if (!string.IsNullOrEmpty(def.archetypeResourceName))
            {
                GameObject archetype = LoadCachedResourcePrefab(ResourcesFishFolder + def.archetypeResourceName);
                if (archetype != null) return archetype;
            }

            // 2. Fallback to a dedicated DeepLure3D prefab only if no archetype was mapped (skip broken DL3D_Fish_Bass)
            if (!string.Equals(def.id, "Bass", StringComparison.OrdinalIgnoreCase))
            {
                GameObject exact = LoadCachedResourcePrefab(ResourcesFishPrefix + def.id);
                if (exact != null)
                {
                    isExactDeepLureOverride = true;
                    return exact;
                }
            }
        }

        // 3. Safe watertight fallback
        return LoadCachedResourcePrefab(ResourcesFishFolder + "PSX_Perch")
            ?? LoadCachedResourcePrefab(ResourcesFishFolder + "PSX_Tuna");
    }

    /// <summary>
    /// Instantiates a real 3D fish model accurately scaled to its rolled weight (in meters).
    /// Root local +Z = fish forward, +Y = dorsal up, origin = body center.
    /// </summary>
    public static GameObject BuildFishVisual(
        FishSpeciesDef def,
        float weightKg,
        bool isHallucination,
        float overrideTargetLengthMeters = -1f,
        bool buildArticulatedLeviathanJaws = false,
        bool addLiveWiggle = true,
        string catchDisplayName = null)
    {
        string safeName = def != null
            ? def.displayName
            : (!string.IsNullOrEmpty(catchDisplayName) ? catchDisplayName : (isHallucination ? "Anomaly" : "Fish"));
        GameObject root = new GameObject($"FishVisual_{safeName}");

        if (isHallucination)
        {
            BuildHallucinationVisual(root.transform, weightKg, catchDisplayName);
            return root;
        }

        float targetLength = overrideTargetLengthMeters > 0.05f
            ? overrideTargetLengthMeters
            : ComputeTargetLengthMeters(def, weightKg);

        if (def != null && def.silhouette == SilhouetteKind.Leviathan)
        {
            GameObject levHolder = new GameObject("FishModelNormalized");
            levHolder.transform.SetParent(root.transform, false);
            LeviathanVisualBuilder.BuildLeviathanVisual(levHolder.transform, def, root, isAmbushCutscene: buildArticulatedLeviathanJaws);
            levHolder.transform.localScale = Vector3.Scale(def.proportionScale, Vector3.one * targetLength);
            return root;
        }

        GameObject prefab = ResolveBestPrefabForSpecies(def, out bool isExactDeepLureOverride);

        if (def != null && def.silhouette == SilhouetteKind.Squid && prefab == null)
        {
            BuildSquidVisual(root.transform, def, targetLength);
            return root;
        }

        GameObject modelHolder = new GameObject("FishModelNormalized");
        modelHolder.transform.SetParent(root.transform, false);

        if (prefab != null)
        {
            GameObject inst = UnityEngine.Object.Instantiate(prefab, modelHolder.transform);
            inst.name = "MeshRoot";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            StripPhysicsAndHideLod1(inst);
            bool isPsxPackFish = prefab.name.StartsWith("PSX_", StringComparison.OrdinalIgnoreCase);
            NormalizeMeshToUnitLengthForwardZ(inst, out Vector3 normalizedSize, isPsxPackFish);

            if (def != null)
            {
                ApplySpeciesTintAndFinish(inst, def, keepExactColors: isExactDeepLureOverride && def.preserveNativeColors);

                modelHolder.transform.localScale = Vector3.Scale(def.proportionScale, Vector3.one * targetLength);

                // Clean Mythic lighting accents only (NO blocky primitive cubes/poles glued onto fish meshes!)
                AddSpeciesSilhouetteAccents(modelHolder.transform, def, normalizedSize, root, buildArticulatedLeviathanJaws);
            }
            else
            {
                modelHolder.transform.localScale = Vector3.one * targetLength;
            }
        }
        else
        {
            BuildSculptedFallbackFish(modelHolder.transform, def, targetLength, root);
        }

        // Add lively catch-flop wiggle on catch previews (not on the ambush cutscene Leviathan)
        if (addLiveWiggle && !buildArticulatedLeviathanJaws)
        {
            FishAliveWiggle wiggle = modelHolder.AddComponent<FishAliveWiggle>();
            bool isBig = targetLength > 2.0f;
            wiggle.wiggleSpeed = isBig ? 5.5f : 12.0f;
            wiggle.yawAmplitude = isBig ? 5.5f : 10.5f;
            wiggle.rollAmplitude = isBig ? 3.5f : 7.0f;
        }

        return root;
    }

    private static void StripPhysicsAndHideLod1(GameObject inst)
    {
        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(c);
            else UnityEngine.Object.DestroyImmediate(c);
        }
        foreach (Rigidbody rb in inst.GetComponentsInChildren<Rigidbody>(true))
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(rb);
            else UnityEngine.Object.DestroyImmediate(rb);
        }

        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
        bool hasLod0 = false;
        foreach (Renderer r in renderers)
        {
            if (r != null && r.name.IndexOf("LOD0", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasLod0 = true;
                break;
            }
        }

        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (hasLod0 && r.name.IndexOf("LOD1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.gameObject.SetActive(false);
                continue;
            }
            if (r is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
            }
        }
    }

    private static void NormalizeMeshToUnitLengthForwardZ(GameObject inst, out Vector3 normalizedExtents, bool rollPsxUpright = false)
    {
        normalizedExtents = new Vector3(0.24f, 0.34f, 1.0f);
        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(false);
        if (renderers == null || renderers.Length == 0) return;

        Transform space = inst.transform.parent != null ? inst.transform.parent : inst.transform;
        if (!TryComputeBoundsInSpace(renderers, space, out Bounds b)) return;

        // 1. Align the longest horizontal axis with local +Z (fish nose-to-tail).
        if (b.size.x > b.size.z * 1.15f)
        {
            inst.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            TryComputeBoundsInSpace(renderers, space, out b);
        }

        // 2. CursedLake PSXPack FBX models export lying flat on their side from Blender (dorsal height along X).
        // Roll ONLY PSXPack fish +90 deg around Z so they stand upright, while Quaternius (Shark/MantaRay)
        // and Pixit3D models keep their native upright orientation without pectoral fins triggering a sideways flip!
        if (rollPsxUpright && b.size.x > b.size.y * 1.12f)
        {
            inst.transform.localRotation = Quaternion.Euler(0f, 0f, 90f) * inst.transform.localRotation;
            TryComputeBoundsInSpace(renderers, space, out b);
        }

        float maxLen = Mathf.Max(0.001f, Mathf.Max(b.size.z, Mathf.Max(b.size.x, b.size.y)));
        float invScale = 1f / maxLen;
        inst.transform.localScale *= invScale;

        // Recompute exact local bounds after scaling and recenter squarely onto parent origin (0,0,0)
        // Using localBounds avoids stale frame-0 world AABBs on SkinnedMeshRenderers that previously sent fish floating away!
        if (TryComputeBoundsInSpace(renderers, space, out b))
        {
            inst.transform.localPosition -= b.center;
            normalizedExtents = b.size;
        }
    }

    private static bool TryComputeBoundsInSpace(Renderer[] renderers, Transform targetSpace, out Bounds bounds)
    {
        bounds = default;
        bool hasAny = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

            Bounds lb = r.localBounds;
            if (lb.size.sqrMagnitude < 0.000001f)
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) lb = mf.sharedMesh.bounds;
            }
            if (lb.size.sqrMagnitude < 0.000001f) continue;

            Vector3 mn = lb.min;
            Vector3 mx = lb.max;
            for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            for (int z = 0; z <= 1; z++)
            {
                Vector3 corner = new Vector3(x == 0 ? mn.x : mx.x, y == 0 ? mn.y : mx.y, z == 0 ? mn.z : mx.z);
                Vector3 worldPt = r.transform.TransformPoint(corner);
                Vector3 spacePt = targetSpace.InverseTransformPoint(worldPt);
                if (!hasAny)
                {
                    bounds = new Bounds(spacePt, Vector3.zero);
                    hasAny = true;
                }
                else
                {
                    bounds.Encapsulate(spacePt);
                }
            }
        }
        return hasAny;
    }

    private static Texture2D cachedProceduralScaleTex;

    private static Texture2D GetOrCreateProceduralFishScaleTexture()
    {
        if (cachedProceduralScaleTex != null) return cachedProceduralScaleTex;

        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Deadweight_ProceduralFishScaleTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Repeat
        };

        const float cols = 16f;
        const float rows = 16f;
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float rowIdx = Mathf.Floor(v * rows);
                float cellU = Mathf.Repeat(u * cols + (rowIdx % 2f) * 0.5f, 1f) - 0.5f;
                float cellV = Mathf.Repeat(v * rows, 1f) - 0.5f;
                float dist = Mathf.Sqrt(cellU * cellU * 1.35f + cellV * cellV * 1.15f);

                // Overlapping scale rim + organic skin mottle
                float scaleRidge = Mathf.SmoothStep(0.55f, 0.30f, dist);
                float grain = Mathf.PerlinNoise(u * 14f + 2.3f, v * 14f + 5.7f);
                float tone = Mathf.Clamp(0.76f + scaleRidge * 0.16f + (grain - 0.5f) * 0.14f, 0.64f, 1.0f);
                tex.SetPixel(x, y, new Color(tone, tone, tone, 1f));
            }
        }
        tex.Apply(updateMipmaps: true, makeNoLongerReadable: false);
        cachedProceduralScaleTex = tex;
        return cachedProceduralScaleTex;
    }

    /// <summary>
    /// Clones each renderer's existing materials, guarantees every mesh has a real or procedural fish-scale texture,
    /// and blends/tints with the species palette while preserving original scale textures and dark eye contrast!
    /// </summary>
    private static void ApplySpeciesTintAndFinish(GameObject target, FishSpeciesDef def, bool keepExactColors = false)
    {
        if (target == null || def == null) return;

        Shader fallbackLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(false);

        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            Material[] srcMats = r.sharedMaterials;
            if (srcMats == null || srcMats.Length == 0) continue;

            Material[] cloned = new Material[srcMats.Length];
            for (int i = 0; i < srcMats.Length; i++)
            {
                Material src = srcMats[i];
                Material m = src != null
                    ? new Material(src) { name = $"{src.name}_{def.id}" }
                    : new Material(fallbackLit) { name = $"FishMat_{def.id}" };

                // Upgrade stray Standard shaders to URP Lit at runtime if URP is active
                if (fallbackLit != null && m.shader != fallbackLit &&
                    m.shader != null && m.shader.name.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Texture savedTex = m.mainTexture;
                    Color savedCol = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                    m.shader = fallbackLit;
                    if (savedTex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", savedTex);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", savedCol);
                }

                bool hasTex = m.mainTexture != null || (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null);
                Color existing = m.HasProperty("_BaseColor")
                    ? m.GetColor("_BaseColor")
                    : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                float lum = existing.r * 0.299f + existing.g * 0.587f + existing.b * 0.114f;

                // Ensure untextured Quaternius/Pixit meshes (Shark, MantaRay, Puffer, Cuttlefish) receive a crisp organic scale/skin texture
                if (!hasTex && lum >= 0.14f)
                {
                    Texture2D scaleTex = GetOrCreateProceduralFishScaleTexture();
                    m.mainTexture = scaleTex;
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", scaleTex);
                }

                if (!keepExactColors && !def.preserveNativeColors)
                {
                    // Keep very dark eye materials dark so multi-material creatures keep crisp eyes!
                    Color finalCol;
                    if (!hasTex && lum < 0.14f)
                    {
                        finalCol = existing;
                    }
                    else if (hasTex)
                    {
                        // Textured PSX fish: multiply with species tint so scales stay crisp
                        finalCol = new Color(
                            Mathf.Clamp01(existing.r * def.bodyColor.r),
                            Mathf.Clamp01(existing.g * def.bodyColor.g),
                            Mathf.Clamp01(existing.b * def.bodyColor.b),
                            1f);
                    }
                    else
                    {
                        // Multi-material LowPoly fish: blend existing shading contrast into species color
                        float shade = Mathf.Clamp(0.55f + lum * 0.65f, 0.45f, 1.2f);
                        finalCol = new Color(
                            Mathf.Clamp01(def.bodyColor.r * shade),
                            Mathf.Clamp01(def.bodyColor.g * shade),
                            Mathf.Clamp01(def.bodyColor.b * shade),
                            1f);
                    }

                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", finalCol);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", finalCol);
                }

                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", def.metallic);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", def.smoothness);
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", def.smoothness);

                bool isDarkEyeSlot = !hasTex && lum < 0.14f;
                if (!isDarkEyeSlot && def.emissionIntensity > 0.01f && m.HasProperty("_EmissionColor"))
                {
                    // Cap emission on textured Mythics so the diffuse scale/skin detail is never washed out to flat white
                    float clampedEmission = hasTex ? Mathf.Min(def.emissionIntensity, 0.35f) : Mathf.Min(def.emissionIntensity, 0.55f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", def.emissionColor * clampedEmission);
                }

                cloned[i] = m;
            }
            r.sharedMaterials = cloned;
        }
    }

    private static Material CreateAccentMaterial(Color color, float smoothness, float metallic, Color emission = default, float emissionIntensity = 0f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (emissionIntensity > 0.01f && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission * emissionIntensity);
        }
        return mat;
    }

    private static void AddSpeciesSilhouetteAccents(
        Transform holder,
        FishSpeciesDef def,
        Vector3 normSize,
        GameObject root,
        bool buildArticulatedLeviathanJaws)
    {
        if (def == null) return;

        // Keep every fish's real 3D mesh 100% clean (no blocky primitive cubes or cylinder poles sticking out!).
        // Only add subtle bioluminescent Mythic glow lights, plus articulated jaws exclusively for the secret Leviathan ambush cutscene.
        switch (def.silhouette)
        {
            case SilhouetteKind.Glowfin:
                AddSubtleMythicLight(holder, new Color(0.22f, 0.92f, 1.0f), 2.5f, 5.0f);
                break;

            case SilhouetteKind.CrystalCarp:
                AddSubtleMythicLight(holder, new Color(0.78f, 0.42f, 1.0f), 2.2f, 4.5f);
                break;

            case SilhouetteKind.Mistcat:
                AddSubtleMythicLight(holder, new Color(0.64f, 0.86f, 0.94f), 2.0f, 4.5f);
                break;

            case SilhouetteKind.Leviathan:
                // Handled directly by LeviathanVisualBuilder with articulated sculpted jaws & controlled aura light.
                break;
        }
    }

    private static void BuildSquidVisual(Transform root, FishSpeciesDef def, float targetLength)
    {
        GameObject holder = new GameObject("SquidMesh");
        holder.transform.SetParent(root, false);
        holder.transform.localScale = Vector3.one * targetLength;

        Material bodyMat = CreateAccentMaterial(def.bodyColor, 0.70f, 0.10f);
        Material finMat = CreateAccentMaterial(def.accentColor, 0.62f, 0.08f);
        Material eyeMat = CreateAccentMaterial(new Color(0.05f, 0.05f, 0.07f), 0.95f, 0.1f);

        CreateCleanPrimitive(PrimitiveType.Capsule, "Mantle", holder.transform,
            new Vector3(0f, 0f, 0.14f), Quaternion.Euler(90f, 0f, 0f),
            new Vector3(0.18f, 0.34f, 0.16f), bodyMat);
        CreateCleanPrimitive(PrimitiveType.Cube, "MantleFin", holder.transform,
            new Vector3(0f, 0f, 0.36f), Quaternion.Euler(0f, 45f, 0f),
            new Vector3(0.24f, 0.025f, 0.24f), finMat);
        CreateCleanPrimitive(PrimitiveType.Sphere, "Head", holder.transform,
            new Vector3(0f, 0f, -0.10f), Quaternion.identity,
            new Vector3(0.16f, 0.15f, 0.16f), bodyMat);
        for (int side = -1; side <= 1; side += 2)
        {
            CreateCleanPrimitive(PrimitiveType.Sphere, "SquidEye", holder.transform,
                new Vector3(side * 0.072f, 0.018f, -0.10f), Quaternion.identity,
                Vector3.one * 0.048f, eyeMat);
        }
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f;
            float rx = Mathf.Cos(a) * 0.055f;
            float ry = Mathf.Sin(a) * 0.055f;
            bool longTentacle = i == 0 || i == 4;
            float len = longTentacle ? 0.32f : 0.22f;
            CreateCleanPrimitive(PrimitiveType.Cylinder, $"Tentacle_{i}", holder.transform,
                new Vector3(rx * 1.4f, ry * 1.4f, -0.14f - len * 0.72f),
                Quaternion.Euler(90f + ry * 120f, rx * 120f, 0f),
                new Vector3(0.024f, len, 0.024f), finMat);
        }
    }

    private static void BuildSculptedFallbackFish(Transform holder, FishSpeciesDef def, float targetLength, GameObject root)
    {
        Color col = def != null ? def.bodyColor : new Color(0.40f, 0.65f, 0.78f);
        Material bodyMat = CreateAccentMaterial(col, 0.55f, 0.15f, def != null ? def.emissionColor : default, def != null ? def.emissionIntensity : 0f);
        Material finMat = CreateAccentMaterial(def != null ? def.accentColor : new Color(0.28f, 0.48f, 0.62f), 0.45f, 0.10f);

        CreateCleanPrimitive(PrimitiveType.Capsule, "Body", holder, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(0.26f, 0.44f, 0.34f), bodyMat);
        CreateCleanPrimitive(PrimitiveType.Cube, "Tail", holder, new Vector3(0f, 0f, -0.44f), Quaternion.Euler(45f, 0f, 0f), new Vector3(0.05f, 0.24f, 0.24f), finMat);
        CreateCleanPrimitive(PrimitiveType.Cube, "Dorsal", holder, new Vector3(0f, 0.20f, 0f), Quaternion.identity, new Vector3(0.03f, 0.14f, 0.32f), finMat);

        Vector3 prop = def != null ? def.proportionScale : Vector3.one;
        holder.localScale = Vector3.Scale(prop, Vector3.one * targetLength);
        if (def != null)
        {
            AddSpeciesSilhouetteAccents(holder, def, new Vector3(0.26f, 0.34f, 1.0f), root, buildArticulatedLeviathanJaws: false);
        }
    }

    private static void BuildHallucinationVisual(Transform parent, float weightKg, string catchDisplayName = null)
    {
        GrotesqueBodyPartAnimator.BodyPartKind kind = ResolveBodyPartKind(catchDisplayName);
        string resourcePath = kind switch
        {
            GrotesqueBodyPartAnimator.BodyPartKind.Heart => "Deadweight/BodyParts/BodyPart_Heart",
            GrotesqueBodyPartAnimator.BodyPartKind.Brain => "Deadweight/BodyParts/BodyPart_Brain",
            GrotesqueBodyPartAnimator.BodyPartKind.Eyeball => "Deadweight/BodyParts/BodyPart_Eyeball",
            _ => "Deadweight/BodyParts/BodyPart_SeveredHand"
        };

        GameObject prefab = Resources.Load<GameObject>(resourcePath);
        if (prefab != null)
        {
            GameObject holder = new GameObject($"BodyPartHolder_{kind}");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = Vector3.zero;
            holder.transform.localRotation = Quaternion.identity;

            GameObject inst = UnityEngine.Object.Instantiate(prefab, holder.transform);
            inst.name = $"BodyPartModel_{kind}";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(c);
                else UnityEngine.Object.DestroyImmediate(c);
            }

            // Normalize real 3D body part to crisp visible angler catch dimensions (~0.26m - 0.42m)
            float targetSize = kind switch
            {
                GrotesqueBodyPartAnimator.BodyPartKind.Eyeball => Mathf.Lerp(0.18f, 0.28f, Mathf.InverseLerp(0.5f, 8f, weightKg)),
                GrotesqueBodyPartAnimator.BodyPartKind.Heart   => Mathf.Lerp(0.24f, 0.34f, Mathf.InverseLerp(0.5f, 8f, weightKg)),
                GrotesqueBodyPartAnimator.BodyPartKind.Brain   => Mathf.Lerp(0.26f, 0.38f, Mathf.InverseLerp(0.5f, 10f, weightKg)),
                _                                              => Mathf.Lerp(0.32f, 0.44f, Mathf.InverseLerp(0.5f, 10f, weightKg))
            };

            Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
            if (renderers != null && renderers.Length > 0)
            {
                Bounds combined = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    if (renderers[i] != null) combined.Encapsulate(renderers[i].bounds);
                }

                float maxDim = Mathf.Max(combined.size.x, Mathf.Max(combined.size.y, combined.size.z));
                if (maxDim > 0.0001f)
                {
                    float scaleFactor = targetSize / maxDim;
                    inst.transform.localScale *= scaleFactor;

                    // Re-center model geometry squarely onto holder origin so animations pivot cleanly
                    Bounds scaledBounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                    {
                        if (renderers[i] != null) scaledBounds.Encapsulate(renderers[i].bounds);
                    }
                    Vector3 centerOffset = holder.transform.position - scaledBounds.center;
                    inst.transform.position += centerOffset;
                }
            }

            GrotesqueBodyPartAnimator anim = holder.AddComponent<GrotesqueBodyPartAnimator>();
            anim.kind = kind;
            anim.CaptureBaseTransform();
            return;
        }

        // Fallback if prefabs have not finished importing yet
        float scale = Mathf.Clamp(Mathf.Lerp(0.35f, 0.95f, Mathf.InverseLerp(1f, 12f, weightKg)), 0.30f, 1.0f);
        Material fleshMat = CreateAccentMaterial(new Color(0.48f, 0.04f, 0.05f), 0.65f, 0.05f, new Color(0.25f, 0.01f, 0.01f), 0.4f);
        Material darkMat = CreateAccentMaterial(new Color(0.28f, 0.02f, 0.03f), 0.50f, 0.05f);

        CreateCleanPrimitive(PrimitiveType.Sphere, "Core", parent, Vector3.zero, Quaternion.identity, Vector3.one * (0.28f * scale), fleshMat);
        CreateCleanPrimitive(PrimitiveType.Sphere, "Lump1", parent, new Vector3(0.16f, 0.07f, 0.05f) * scale, Quaternion.identity, Vector3.one * (0.18f * scale), darkMat);
        CreateCleanPrimitive(PrimitiveType.Sphere, "Lump2", parent, new Vector3(-0.14f, -0.06f, 0.04f) * scale, Quaternion.identity, Vector3.one * (0.14f * scale), fleshMat);
    }

    private static GrotesqueBodyPartAnimator.BodyPartKind ResolveBodyPartKind(string catchDisplayName)
    {
        if (!string.IsNullOrEmpty(catchDisplayName))
        {
            string lower = catchDisplayName.ToLowerInvariant();
            if (lower.Contains("heart")) return GrotesqueBodyPartAnimator.BodyPartKind.Heart;
            if (lower.Contains("brain")) return GrotesqueBodyPartAnimator.BodyPartKind.Brain;
            if (lower.Contains("eye"))   return GrotesqueBodyPartAnimator.BodyPartKind.Eyeball;
            if (lower.Contains("hand"))  return GrotesqueBodyPartAnimator.BodyPartKind.SeveredHand;
        }

        return GrotesqueBodyPartAnimator.BodyPartKind.SeveredHand;
    }

    private static GameObject CreateCleanPrimitive(
        PrimitiveType type,
        string name,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Vector3 localScale,
        Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(col);
            else UnityEngine.Object.DestroyImmediate(col);
        }
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;
        Renderer r = go.GetComponent<Renderer>();
        if (r != null && mat != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
        }
        return go;
    }

    private static Light AddSubtleMythicLight(Transform parent, Color color, float intensity, float range)
    {
        GameObject lightObj = new GameObject("MythicAuraLight");
        lightObj.transform.SetParent(parent, false);
        lightObj.transform.localPosition = new Vector3(0f, 0.12f, 0.15f);
        Light l = lightObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        return l;
    }
}
