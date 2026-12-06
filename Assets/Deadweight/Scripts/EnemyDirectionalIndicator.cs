using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Screen-center elliptical directional arrow HUD that warns the player of nearby
/// Shadow Enemies (including the Day 4 Invisible Shadow) and Bosses.
/// </summary>
public class EnemyDirectionalIndicator : MonoBehaviour
{
    public const int MaxIndicators = 6;

    [Header("Layout & Detection")]
    public float ringRadiusX = 250f;
    public float ringRadiusY = 165f;
    public float maxDetectDistance = 52f;
    public float arrowSize = 40f;

    private readonly List<Image> arrowPool = new List<Image>(MaxIndicators);
    private Sprite arrowSprite;

    void Awake()
    {
        arrowSprite = CreateArrowSprite();
        EnsurePool();
    }

    private void EnsurePool()
    {
        if (arrowPool.Count >= MaxIndicators) return;

        for (int i = arrowPool.Count; i < MaxIndicators; i++)
        {
            GameObject obj = new GameObject($"EnemyArrow_{i}");
            obj.transform.SetParent(transform, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(arrowSize, arrowSize);

            Image img = obj.AddComponent<Image>();
            img.sprite = arrowSprite;
            img.raycastTarget = false;
            img.color = Color.red;
            obj.SetActive(false);
            arrowPool.Add(img);
        }
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null || BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            HideAll();
            return;
        }

        EnsurePool();
        int used = 0;

        // 1. Boss indicators (highest priority)
        for (int i = 0; i < BossEnemy.ActiveBosses.Count && used < MaxIndicators; i++)
        {
            BossEnemy boss = BossEnemy.ActiveBosses[i];
            if (boss == null || boss.IsDefeated) continue;
            if (PositionArrow(arrowPool[used], cam, boss.transform.position, isBoss: true, isInvisible: false))
            {
                used++;
            }
        }

        // 2. Shadow enemies (including Day 4 Invisible Shadow; Day 2 harmless apparitions use subtle ghostly tint)
        for (int i = 0; i < ShadowEnemy.ActiveEnemies.Count && used < MaxIndicators; i++)
        {
            ShadowEnemy enemy = ShadowEnemy.ActiveEnemies[i];
            if (enemy == null || enemy.IsDead) continue;
            if (PositionArrow(arrowPool[used], cam, enemy.transform.position, isBoss: false, isInvisible: enemy.IsInvisibleVariant, isApparition: enemy.IsJumpscareApparition))
            {
                used++;
            }
        }

        for (int i = used; i < arrowPool.Count; i++)
        {
            if (arrowPool[i] != null && arrowPool[i].gameObject.activeSelf)
            {
                arrowPool[i].gameObject.SetActive(false);
            }
        }
    }

    private bool PositionArrow(Image arrow, Camera cam, Vector3 worldPos, bool isBoss, bool isInvisible, bool isApparition = false)
    {
        Vector3 toEnemy = worldPos - cam.transform.position;
        float dist = toEnemy.magnitude;
        if (dist > maxDetectDistance || dist < 0.1f) return false;

        // Horizontal camera-relative vector so looking up/down never flips the directional arrow
        Vector3 flatFwd = cam.transform.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
        flatFwd.Normalize();

        Vector3 flatRight = cam.transform.right;
        flatRight.y = 0f;
        if (flatRight.sqrMagnitude < 0.001f) flatRight = Vector3.right;
        flatRight.Normalize();

        Vector3 flatToEnemy = toEnemy;
        flatToEnemy.y = 0f;
        if (flatToEnemy.sqrMagnitude < 0.001f) flatToEnemy = flatFwd;
        flatToEnemy.Normalize();

        float localX = Vector3.Dot(flatToEnemy, flatRight);
        float localY = Vector3.Dot(flatToEnemy, flatFwd);
        Vector2 dir2D = new Vector2(localX, localY).normalized;

        float angleDeg = -Mathf.Atan2(dir2D.x, dir2D.y) * Mathf.Rad2Deg;

        RectTransform rt = arrow.rectTransform;
        rt.anchoredPosition = new Vector2(dir2D.x * ringRadiusX, dir2D.y * ringRadiusY);
        rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

        float closeness = 1f - Mathf.Clamp01(dist / maxDetectDistance);
        float pulseSpeed = Mathf.Lerp(4f, 12f, closeness);
        float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * pulseSpeed);
        float scale = (isBoss ? 1.25f : 1.0f) * Mathf.Lerp(0.82f, 1.22f, closeness);
        rt.localScale = Vector3.one * scale;

        Color baseCol = isBoss
            ? new Color(1.0f, 0.36f, 0.14f, 0.94f)
            : isApparition
                ? new Color(0.60f, 0.78f, 0.94f, 0.62f)
                : isInvisible
                    ? new Color(0.76f, 0.62f, 1.0f, 0.88f)
                    : new Color(0.92f, 0.18f, 0.18f, 0.90f);
        baseCol.a *= pulse * Mathf.Lerp(0.45f, 1.0f, closeness);
        arrow.color = baseCol;

        if (!arrow.gameObject.activeSelf) arrow.gameObject.SetActive(true);
        return true;
    }

    private void HideAll()
    {
        for (int i = 0; i < arrowPool.Count; i++)
        {
            if (arrowPool[i] != null && arrowPool[i].gameObject.activeSelf)
            {
                arrowPool[i].gameObject.SetActive(false);
            }
        }
    }

    private static Sprite CreateArrowSprite()
    {
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "EnemyDirectionArrow_Tex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size; // 0 = bottom, 1 = top (tip)
            for (int x = 0; x < size; x++)
            {
                float nx = ((x + 0.5f) / size) * 2f - 1f; // -1..1
                float absX = Mathf.Abs(nx);

                // Sleek chevron arrow pointing straight up (+Y)
                float outerEdge = (1f - ny) * 0.92f;
                float innerCut = (0.58f - ny) * 0.92f;
                bool insideOuter = ny <= 0.95f && ny >= 0.12f && absX <= outerEdge;
                bool insideNotch = ny < 0.44f && absX < Mathf.Max(0f, (0.44f - ny) * 1.15f);
                bool insideChevron = insideOuter && !insideNotch;

                if (insideChevron)
                {
                    float edgeDist = Mathf.Min(outerEdge - absX, ny - 0.12f);
                    float alpha = Mathf.Clamp01(edgeDist * 14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
                else
                {
                    pixels[y * size + x] = Color.clear;
                }
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
