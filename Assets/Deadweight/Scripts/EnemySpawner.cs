using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [Header("References")]
    public GameObject enemyPrefab;
    public Transform playerTransform;
    public List<Transform> shorelineSpawnPoints = new List<Transform>();

    [Header("Spawning Rules")]
    public float minInsanityToSpawn = 50f;
    public float baseSpawnInterval = 14f;
    public float minSpawnInterval = 6f;
    public int maxActiveAtPeak = 4;
    public float fallbackMinRadius = 14f;
    public float fallbackMaxRadius = 24f;
    public LayerMask groundMask = ~0;

    private readonly List<ShadowEnemy> activeEnemies = new List<ShadowEnemy>();
    private float nextSpawnTime;

    void Start()
    {
        if (playerTransform == null)
        {
            BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
            if (player != null) playerTransform = player.transform;
        }
        nextSpawnTime = Time.time + 5f;
    }

    void Update()
    {
        if (Time.timeScale == 0f || playerTransform == null) return;
        if (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive) return;

        InsanityManager insanityMgr = InsanityManager.Instance;
        if (insanityMgr == null || insanityMgr.insanity < minInsanityToSpawn) return;

        CleanupDeadReferences();

        int allowed = GetMaxAllowedEnemies(insanityMgr.insanity);
        if (activeEnemies.Count < allowed && Time.time >= nextSpawnTime)
        {
            SpawnEnemy();
            float interval = Mathf.Lerp(baseSpawnInterval, minSpawnInterval, insanityMgr.NormalizedInsanity);
            nextSpawnTime = Time.time + interval;
        }
    }

    public void OnCatchTriggered(float currentInsanity)
    {
        if (currentInsanity < minInsanityToSpawn || playerTransform == null) return;

        CleanupDeadReferences();
        int allowed = GetMaxAllowedEnemies(currentInsanity);
        int toSpawn = currentInsanity >= 75f ? 2 : 1;

        for (int i = 0; i < toSpawn && activeEnemies.Count < allowed; i++)
        {
            SpawnEnemy();
        }
    }

    private int GetMaxAllowedEnemies(float insanity)
    {
        if (insanity < minInsanityToSpawn) return 0;
        if (insanity < 50f) return Mathf.Min(1, maxActiveAtPeak);
        if (insanity < 75f) return Mathf.Min(2, maxActiveAtPeak);
        return maxActiveAtPeak;
    }

    public ShadowEnemy SpawnEnemy()
    {
        Vector3 spawnPos = ChooseSpawnPosition();
        GameObject enemyObj = enemyPrefab != null
            ? Instantiate(enemyPrefab, spawnPos, Quaternion.identity)
            : CreatePlaceholderShadowEnemy(spawnPos);

        ShadowEnemy enemy = enemyObj.GetComponent<ShadowEnemy>();
        if (enemy == null) enemy = enemyObj.AddComponent<ShadowEnemy>();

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
        if (shorelineSpawnPoints != null && shorelineSpawnPoints.Count > 0)
        {
            Transform best = shorelineSpawnPoints[Random.Range(0, shorelineSpawnPoints.Count)];
            if (best != null) return best.position;
        }

        float angle = Random.Range(0f, Mathf.PI * 2f);
        float dist = Random.Range(fallbackMinRadius, fallbackMaxRadius);
        Vector3 candidate = playerTransform.position + new Vector3(Mathf.Cos(angle) * dist, 5f, Mathf.Sin(angle) * dist);

        if (Physics.Raycast(candidate, Vector3.down, out RaycastHit hit, 25f, groundMask, QueryTriggerInteraction.Ignore))
        {
            return hit.point + Vector3.up * 0.05f;
        }

        return playerTransform.position + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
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
