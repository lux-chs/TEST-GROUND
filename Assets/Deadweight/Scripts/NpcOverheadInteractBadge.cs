using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// High-contrast floating overhead interaction marker directly above an NPC's head.
/// Built with an unlit dark charcoal plate + bright luminous border + crisp "E" glyph
/// so it stays 100% readable against both bright sunlit sky and pitch-black night fog.
/// </summary>
public class NpcOverheadInteractBadge : MonoBehaviour
{
    private const float MaxVisibleDistance = 16f;
    private static Sprite cachedBadgeSprite;

    private Transform anchorRoot;
    private Transform badgeTransform;
    private SpriteRenderer badgeRenderer;
    private TextMeshPro glyphText;
    private float baseHeight = 2.15f;
    private bool inInteractRange;

    public static NpcOverheadInteractBadge AttachToNpc(Transform npcRoot, HarborNPC.NPCRole role)
    {
        if (npcRoot == null) return null;

        NpcOverheadInteractBadge existing = npcRoot.GetComponent<NpcOverheadInteractBadge>();
        if (existing != null) return existing;

        NpcOverheadInteractBadge badge = npcRoot.gameObject.AddComponent<NpcOverheadInteractBadge>();
        badge.Initialize(npcRoot, role);
        return badge;
    }

    public void SetInInteractRange(bool inRange)
    {
        inInteractRange = inRange;
    }

    private void Initialize(Transform npcRoot, HarborNPC.NPCRole role)
    {
        anchorRoot = npcRoot;
        baseHeight = ComputeHeadClearanceHeight(npcRoot, role);

        Transform old = npcRoot.Find("NpcOverheadInteractBadge");
        if (old != null) Destroy(old.gameObject);

        GameObject holder = new GameObject("NpcOverheadInteractBadge");
        holder.transform.SetParent(npcRoot, false);
        holder.transform.localPosition = new Vector3(0f, baseHeight, 0f);
        badgeTransform = holder.transform;

        // Unlit SpriteRenderer with high-contrast dark center + glowing ivory/gold rim
        GameObject plateObj = new GameObject("BadgePlate");
        plateObj.transform.SetParent(holder.transform, false);
        plateObj.transform.localPosition = Vector3.zero;
        plateObj.transform.localScale = Vector3.one * 0.28f;

        badgeRenderer = plateObj.AddComponent<SpriteRenderer>();
        badgeRenderer.sprite = GetOrCreateBadgeSprite();
        badgeRenderer.sortingOrder = 50;
        badgeRenderer.shadowCastingMode = ShadowCastingMode.Off;
        badgeRenderer.receiveShadows = false;

        // Crisp luminous "E" centered on the dark plate (high contrast in both day & night)
        GameObject txtObj = new GameObject("BadgeKeyText");
        txtObj.transform.SetParent(holder.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        txtObj.transform.localScale = Vector3.one * 0.1f;

        glyphText = txtObj.AddComponent<TextMeshPro>();
        glyphText.text = "E";
        glyphText.fontSize = 18.5f;
        glyphText.fontStyle = FontStyles.Bold;
        glyphText.alignment = TextAlignmentOptions.Center;
        glyphText.color = new Color(1.0f, 0.96f, 0.84f, 1.0f);
        glyphText.rectTransform.sizeDelta = new Vector2(3.0f, 3.0f);
        glyphText.sortingOrder = 51;
    }

    private static float ComputeHeadClearanceHeight(Transform npcRoot, HarborNPC.NPCRole role)
    {
        Transform model = npcRoot.Find("CharacterModel");
        if (model != null)
        {
            Renderer[] rends = model.GetComponentsInChildren<Renderer>(true);
            float highestY = float.MinValue;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || !rends[i].enabled) continue;
                if (rends[i].bounds.max.y > highestY) highestY = rends[i].bounds.max.y;
            }
            if (highestY > float.MinValue)
            {
                float localTop = highestY - npcRoot.position.y;
                if (localTop > 0.75f && localTop < 3.2f)
                {
                    return localTop + 0.34f;
                }
            }
        }

        return role == HarborNPC.NPCRole.BoyOnPier ? 1.62f : 2.18f;
    }

    void LateUpdate()
    {
        if (badgeTransform == null || anchorRoot == null) return;

        bool hide = BlackwaterInputGuard.IsUiBlockingGameplay
            || BlackwaterInputGuard.IsCutsceneActive
            || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
            || (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard);

        Camera cam = Camera.main;
        if (hide || cam == null)
        {
            if (badgeTransform.gameObject.activeSelf) badgeTransform.gameObject.SetActive(false);
            return;
        }

        float dist = Vector3.Distance(cam.transform.position, anchorRoot.position + Vector3.up * 1.4f);
        bool visible = inInteractRange || dist <= MaxVisibleDistance;
        if (badgeTransform.gameObject.activeSelf != visible)
        {
            badgeTransform.gameObject.SetActive(visible);
        }
        if (!visible) return;

        // Recompute head height gently if CharacterModel finished settling
        float t = Time.unscaledTime;
        float bob = Mathf.Sin(t * (inInteractRange ? 4.2f : 2.2f)) * (inInteractRange ? 0.042f : 0.025f);
        badgeTransform.localPosition = new Vector3(0f, baseHeight + bob, 0f);

        // Face camera cleanly (billboard)
        Vector3 toCam = badgeTransform.position - cam.transform.position;
        if (toCam.sqrMagnitude > 0.0001f)
        {
            badgeTransform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
        }

        float targetScale = inInteractRange ? 1.16f : Mathf.Lerp(0.95f, 0.72f, Mathf.Clamp01(dist / MaxVisibleDistance));
        float pulse = inInteractRange ? (1f + Mathf.Sin(t * 5.2f) * 0.06f) : 1f;
        badgeTransform.localScale = Vector3.one * (targetScale * pulse);

        if (badgeRenderer != null)
        {
            badgeRenderer.color = inInteractRange
                ? new Color(1.0f, 0.94f, 0.72f, 1.0f)
                : new Color(0.92f, 0.94f, 0.96f, 0.86f);
        }
        if (glyphText != null)
        {
            glyphText.color = inInteractRange
                ? new Color(1.0f, 0.92f, 0.56f, 1.0f)
                : new Color(0.96f, 0.97f, 0.98f, 0.94f);
        }
    }

    private static Sprite GetOrCreateBadgeSprite()
    {
        if (cachedBadgeSprite != null) return cachedBadgeSprite;

        const int size = 128;
        const float half = (size - 1) * 0.5f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "NpcOverheadBadgeTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] px = new Color[size * size];
        Color darkCenter = new Color(0.05f, 0.07f, 0.10f, 0.94f);
        Color outerRing = new Color(1.0f, 0.95f, 0.78f, 1.0f);
        Color darkHalo = new Color(0.02f, 0.03f, 0.05f, 0.85f);

        for (int y = 0; y < size; y++)
        {
            float dy = Mathf.Abs((y - half) / half);
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs((x - half) / half);
                // Rounded diamond / squircle silhouette with dark outer halo + bright rim + dark center
                float d = (dx + dy) * 0.68f + Mathf.Sqrt(dx * dx + dy * dy) * 0.36f;

                Color c = Color.clear;
                if (d < 0.76f)
                {
                    c = darkCenter;
                }
                else if (d < 0.90f)
                {
                    float edge = Mathf.SmoothStep(0.74f, 0.79f, d);
                    c = Color.Lerp(darkCenter, outerRing, edge);
                }
                else if (d < 1.00f)
                {
                    float outerFade = 1f - Mathf.SmoothStep(0.91f, 0.99f, d);
                    c = new Color(darkHalo.r, darkHalo.g, darkHalo.b, darkHalo.a * outerFade);
                }
                px[y * size + x] = c;
            }
        }

        tex.SetPixels(px);
        tex.Apply(false, true);
        cachedBadgeSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return cachedBadgeSprite;
    }
}
