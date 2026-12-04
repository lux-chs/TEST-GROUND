using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [Header("References")]
    public GameObject enemyPrefab;
    public Transform playerTransform;
    public List<Transform> shorelineSpawnPoints = new List<Transform>();

    [Header("Spawning Rules")]
    public float minInsanityToSpawn = 30f;
    public float baseSpawnInterval = 24f;
    public float minSpawnInterval = 13f;
    public float catchSpawnCooldown = 18f;
    public int maxActiveAtPeak = 2;
    public float minPlayerSpawnDistance = 22f;
    public float fallbackMinRadius = 24f;
    public float fallbackMaxRadius = 36f;
    public float cabinSafePadding = 5.5f;
    public LayerMask groundMask = ~0;

    private readonly List<ShadowEnemy> activeEnemies = new List<ShadowEnemy>();
    private float nextSpawnTime;
    private float nextCatchSpawnTime;
    private bool spawnedInvisibleDay4ThisShift;
    private FishingController playerFishing;

    private static bool cachedCabinBoundsValid;
    private static Bounds cachedCabinBounds;

    public static bool IsPositionInCabinSafeZone(Vector3 worldPos, float extraPadding = 5.5f)
    {
        // Underground basement is always a safe sanctuary
        if (worldPos.y < -0.5f) return true;

        Bounds b = GetCabinSafeBounds(extraPadding);
        return worldPos.x >= b.min.x && worldPos.x <= b.max.x
            && worldPos.z >= b.min.z && worldPos.z <= b.max.z;
    }

    public static Bounds GetCabinSafeBounds(float padding = 5.5f)
    {
        if (!cachedCabinBoundsValid)
        {
            GameObject house = GameObject.Find("Cabin_House");
            if (house != null)
            {
                Transform cabinRoot = house.transform.Find(CabinHouseBuilder.CabinMarkerName) ?? house.transform;
                Renderer[] rends = cabinRoot.GetComponentsInChildren<Renderer>(true);
                bool init = false;
                Bounds combined = new Bounds(new Vector3(-14f, 4f, -18f), new Vector3(24f, 10f, 36f));
                foreach (Renderer r in rends)
                {
                    if (r == null) continue;
                    if (!init)
                    {
                        combined = r.bounds;
                        init = true;
                    }
                    else
                    {
                        combined.Encapsulate(r.bounds);
                    }
                }
                cachedCabinBounds = combined;
                cachedCabinBoundsValid = true;
            }
            else
            {
                cachedCabinBounds = new Bounds(new Vector3(-14f, 4f, -18f), new Vector3(24f, 10f, 36f));
            }
        }

        Bounds padded = cachedCabinBounds;
        padded.Expand(new Vector3(padding * 2f, 8f, padding * 2f));
        // Keep the wooden pier (z >= 7) outside the cabin safe zone
        if (padded.max.z > 5.2f)
        {
            Vector3 min = padded.min;
            Vector3 max = padded.max;
            max.z = 5.2f;
            padded.SetMinMax(min, max);
        }
        return padded;
    }

    void Start()
    {
        cachedCabinBoundsValid = false;
        if (playerTransform == null)
        {
            BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
            if (player != null)
            {
                playerTransform = player.transform;
                playerFishing = player.GetComponent<FishingController>();
            }
        }
        else
        {
            playerFishing = playerTransform.GetComponent<FishingController>();
        }
        // Enforce balanced minimum spawn distance even if scene had old 14m serialized values
        fallbackMinRadius = Mathf.Max(fallbackMinRadius, 24f);
        fallbackMaxRadius = Mathf.Max(fallbackMaxRadius, 36f);
        minPlayerSpawnDistance = Mathf.Max(minPlayerSpawnDistance, 22f);
        baseSpawnInterval = Mathf.Max(baseSpawnInterval, 22f);
        minSpawnInterval = Mathf.Max(minSpawnInterval, 12f);
        nextSpawnTime = Time.time + 12f;
    }

    void Update()
    {
        if (Time.timeScale == 0f || playerTransform == null) return;
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return;

        InsanityManager insanityMgr = InsanityManager.Instance;
        if (insanityMgr == null) return;

        // Never spawn enemies during peaceful Morning Free Roam or sky transitions
        if (insanityMgr.CurrentPhase == InsanityManager.DailyPhase.Morning_FreeRoam
            || insanityMgr.CurrentPhase == InsanityManager.DailyPhase.TransitioningToSunset)
        {
            return;
        }

        // Never spawn enemies while player is safely inside/at the Cabin House
        if (IsPositionInCabinSafeZone(playerTransform.position, cabinSafePadding)) return;

        // Pause timed spawns while player is mid-bite or reeling in a fish so fishing feels fair
        if (playerFishing != null && (playerFishing.CurrentState == FishingController.FishingState.Hooked
                                      || playerFishing.CurrentState == FishingController.FishingState.Reeling))
        {
            return;
        }

        if (insanityMgr.insanity < minInsanityToSpawn) return;

        CleanupDeadReferences();

        int allowed = GetMaxAllowedEnemies(insanityMgr.insanity);
        if (activeEnemies.Count < allowed && Time.time >= nextSpawnTime)
        {
            SpawnEnemy();
            float interval = Mathf.Lerp(baseSpawnInterval, minSpawnInterval, insanityMgr.NormalizedInsanity);
            nextSpawnTime = Time.time + interval;
        }
    }

    public void OnQuestShiftStarted(int day)
    {
        spawnedInvisibleDay4ThisShift = false;
        nextSpawnTime = Time.time + 16f;
        nextCatchSpawnTime = Time.time + 12f;
        if (day == 4 && DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Standard)
        {
            SpawnInvisibleDay4Shadow();
        }
    }

    public void SpawnInvisibleDay4Shadow()
    {
        if (spawnedInvisibleDay4ThisShift || playerTransform == null) return;
        if (IsPositionInCabinSafeZone(playerTransform.position, cabinSafePadding)) return;
        spawnedInvisibleDay4ThisShift = true;
        ShadowEnemy stalker = SpawnEnemy(isInvisibleVariant: true);
        if (stalker != null)
        {
            DeadweightHUD.Instance?.ShowNotification("A cold draft cuts across the pier... Something unseen stalks you in the dark.", 4.2f);
        }
    }

    public void OnCatchTriggered(float currentInsanity)
    {
        if (playerTransform == null) return;
        if (IsPositionInCabinSafeZone(playerTransform.position, cabinSafePadding)) return;

        InsanityManager mgr = InsanityManager.Instance;
        if (mgr != null && mgr.currentDay == 4 && DeadweightMenuLobby.ActiveDifficulty == DeadweightMenuLobby.DifficultyTier.Standard && !spawnedInvisibleDay4ThisShift)
        {
            SpawnInvisibleDay4Shadow();
            nextCatchSpawnTime = Time.time + catchSpawnCooldown;
            return;
        }

        if (currentInsanity < minInsanityToSpawn || Time.time < nextCatchSpawnTime) return;

        CleanupDeadReferences();
        int allowed = GetMaxAllowedEnemies(currentInsanity);
        if (activeEnemies.Count < allowed)
        {
            SpawnEnemy();
            nextCatchSpawnTime = Time.time + catchSpawnCooldown;
            nextSpawnTime = Mathf.Max(nextSpawnTime, Time.time + minSpawnInterval);
        }
    }

    private int GetMaxAllowedEnemies(float insanity)
    {
        if (insanity < minInsanityToSpawn) return 0;
        if (insanity < 60f) return Mathf.Min(1, maxActiveAtPeak);
        return Mathf.Max(1, maxActiveAtPeak);
    }

    public ShadowEnemy SpawnEnemy(bool isInvisibleVariant = false)
    {
        Vector3 spawnPos = ChooseSpawnPosition();
        GameObject enemyObj = enemyPrefab != null
            ? Instantiate(enemyPrefab, spawnPos, Quaternion.identity)
            : CreatePlaceholderShadowEnemy(spawnPos);

        ShadowEnemy enemy = enemyObj.GetComponent<ShadowEnemy>();
        if (enemy == null) enemy = enemyObj.AddComponent<ShadowEnemy>();

        if (isInvisibleVariant)
        {
            enemyObj.name = "InvisibleShadowEnemy_Day4";
            enemy.SetInvisibleVariant(true);
        }

        enemy.OnDied += HandleEnemyDied;
        activeEnemies.Add(enemy);
        return enemy;
    }

    private void HandleEnemyDied(ShadowEnemy enemy)
    {
        activeEnemies.Remove(enemy);
    }

    private void CleanupDeadReferences()
    {
        activeEnemies.RemoveAll(e => e == null);
    }

    public void ClearAllEnemies()
    {
        foreach (ShadowEnemy enemy in activeEnemies)
        {
            if (enemy != null)
            {
                Destroy(enemy.gameObject);
            }
        }
        activeEnemies.Clear();
    }

    private Vector3 ChooseSpawnPosition()
    {
        float minDist = Mathf.Max(20f, minPlayerSpawnDistance);

        if (shorelineSpawnPoints != null && shorelineSpawnPoints.Count > 0)
        {
            for (int attempt = 0; attempt < shorelineSpawnPoints.Count; attempt++)
            {
                Transform best = shorelineSpawnPoints[Random.Range(0, shorelineSpawnPoints.Count)];
                if (best == null) continue;
                if (IsPositionInCabinSafeZone(best.position, cabinSafePadding)) continue;
                if (playerTransform != null && Vector3.Distance(best.position, playerTransform.position) < minDist) continue;
                return best.position;
            }
        }

        float minR = Mathf.Max(minDist, fallbackMinRadius);
        float maxR = Mathf.Max(minR + 6f, fallbackMaxRadius);
        Vector3 origin = playerTransform != null ? playerTransform.position : Vector3.zero;

        // Try up to 20 candidates outside the Cabin House safe zone and at safe distance from the player
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(minR, maxR);
            Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * dist, 5f, Mathf.Sin(angle) * dist);
            if (IsPositionInCabinSafeZone(candidate, cabinSafePadding)) continue;

            if (Physics.Raycast(candidate, Vector3.down, out RaycastHit hit, 25f, groundMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 pos = hit.point + Vector3.up * 0.05f;
                if (!IsPositionInCabinSafeZone(pos, cabinSafePadding) && Vector3.Distance(pos, origin) >= minDist)
                {
                    return pos;
                }
            }
            else
            {
                Vector3 flat = new Vector3(candidate.x, 0.05f, candidate.z);
                if (!IsPositionInCabinSafeZone(flat, cabinSafePadding))
                {
                    return flat;
                }
            }
        }

        // Safe fallback far down the east shoreline away from the Cabin House
        return new Vector3(Mathf.Max(24f, origin.x + minR), 0.05f, Mathf.Min(5.5f, origin.z));
    }

    private GameObject CreatePlaceholderShadowEnemy(Vector3 position)
    {
        GameObject root = new GameObject("ShadowEnemy_Placeholder");
        root.transform.position = position;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localPosition = new Vector3(0f, 1f, 0f);
        body.transform.localScale = new Vector3(0.75f, 1f, 0.75f);
        Renderer bodyRend = body.GetComponent<Renderer>();
        if (bodyRend != null) bodyRend.material.color = new Color(0.06f, 0.06f, 0.08f);

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.tag = "Untagged";
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 2.05f, 0f);
        head.transform.localScale = Vector3.one * 0.45f;
        Renderer headRend = head.GetComponent<Renderer>();
        if (headRend != null) headRend.material.color = new Color(0.04f, 0.04f, 0.05f);

        // Glowing eyes for silhouette readability in fog
        CreateEye(head.transform, new Vector3(-0.18f, 0.08f, 0.42f));
        CreateEye(head.transform, new Vector3(0.18f, 0.08f, 0.42f));

        root.AddComponent<ShadowEnemy>();
        return root;
    }

    private void CreateEye(Transform parent, Vector3 localPos)
    {
        GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        eye.name = "Eye";
        Destroy(eye.GetComponent<Collider>());
        eye.transform.SetParent(parent, false);
        eye.transform.localPosition = localPos;
        eye.transform.localScale = Vector3.one * 0.16f;
        Renderer r = eye.GetComponent<Renderer>();
        if (r != null)
        {
            r.material.color = Color.red;
            r.material.EnableKeyword("_EMISSION");
            r.material.SetColor("_EmissionColor", Color.red * 2.5f);
        }
    }
}
