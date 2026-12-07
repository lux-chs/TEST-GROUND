using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Screen-space directional path indicators pointing toward active story objectives and newly unlocked NPCs
/// (Foreman Vance, Day 3 Rusty Pete / Barnaby / Sister Mara, Fish Cooler, Cabin Bed, Basement Door)
/// so players can always locate them cleanly across Blackwater Harbor.
/// </summary>
public class ObjectiveDirectionalIndicator : MonoBehaviour
{
    private const int MaxIndicators = 6;

    [Header("Elliptical Guide Ring (1920x1080 Canvas Units)")]
    public float radiusX = 430f;
    public float radiusY = 250f;
    public float minShowDistance = 4.2f;

    private struct ObjectiveTarget
    {
        public Vector3 worldPos;
        public string label;
        public Color color;
    }

    private class MarkerSlot
    {
        public GameObject root;
        public RectTransform rootRt;
        public RectTransform arrowRt;
        public Image arrowImg;
        public TextMeshProUGUI labelText;
        public CanvasGroup group;
    }

    private readonly List<MarkerSlot> pool = new List<MarkerSlot>(MaxIndicators);
    private readonly List<ObjectiveTarget> activeTargets = new List<ObjectiveTarget>(MaxIndicators);
    private static Sprite cachedArrowSprite;

    private HarborNPC[] cachedNpcs;
    private float nextNpcCacheTime;
    private SleepBedZone cachedBedZone;
    private BasementDoor cachedBasementDoor;

    void Awake()
    {
        if (cachedArrowSprite == null)
        {
            cachedArrowSprite = CreateObjectiveArrowSprite();
        }
        BuildPool();
    }

    private void BuildPool()
    {
        for (int i = 0; i < MaxIndicators; i++)
        {
            GameObject slotObj = new GameObject($"ObjectiveArrow_{i}");
            slotObj.transform.SetParent(transform, false);

            RectTransform rootRt = slotObj.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(180f, 52f);

            CanvasGroup cg = slotObj.AddComponent<CanvasGroup>();
            cg.interactable = false;
            cg.blocksRaycasts = false;

            GameObject arrowObj = new GameObject("Arrow");
            arrowObj.transform.SetParent(slotObj.transform, false);
            RectTransform arrowRt = arrowObj.AddComponent<RectTransform>();
            arrowRt.anchorMin = new Vector2(0.5f, 0.5f);
            arrowRt.anchorMax = new Vector2(0.5f, 0.5f);
            arrowRt.pivot = new Vector2(0.5f, 0.5f);
            arrowRt.anchoredPosition = new Vector2(0f, 8f);
            arrowRt.sizeDelta = new Vector2(28f, 34f);

            Image arrowImg = arrowObj.AddComponent<Image>();
            arrowImg.sprite = cachedArrowSprite;
            arrowImg.raycastTarget = false;

            GameObject lblObj = new GameObject("Label");
            lblObj.transform.SetParent(slotObj.transform, false);
            RectTransform lblRt = lblObj.AddComponent<RectTransform>();
            lblRt.anchorMin = new Vector2(0.5f, 0.5f);
            lblRt.anchorMax = new Vector2(0.5f, 0.5f);
            lblRt.pivot = new Vector2(0.5f, 0.5f);
            lblRt.anchoredPosition = new Vector2(0f, -16f);
            lblRt.sizeDelta = new Vector2(190f, 24f);

            TextMeshProUGUI lbl = lblObj.AddComponent<TextMeshProUGUI>();
            lbl.fontSize = 13f;
            lbl.fontStyle = FontStyles.Bold;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.textWrappingMode = TextWrappingModes.NoWrap;
            lbl.overflowMode = TextOverflowModes.Overflow;
            lbl.color = Color.white;
            lbl.raycastTarget = false;

            slotObj.SetActive(false);

            pool.Add(new MarkerSlot
            {
                root = slotObj,
                rootRt = rootRt,
                arrowRt = arrowRt,
                arrowImg = arrowImg,
                labelText = lbl,
                group = cg
            });
        }
    }

    void LateUpdate()
    {
        bool hideAll = BlackwaterInputGuard.IsUiBlockingGameplay
            || (GameFlowManager.Instance != null && !GameFlowManager.Instance.IsGameplayActive)
            || (CutsceneDialogueManager.Instance != null && CutsceneDialogueManager.Instance.IsPlaying)
            || (GraveEpilogueCutscene.Instance != null && GraveEpilogueCutscene.Instance.IsPlaying)
            || (LeviathanAmbushCutscene.Instance != null && LeviathanAmbushCutscene.Instance.IsPlaying)
            || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive)
            || (cachedBasementDoor != null && cachedBasementDoor.IsCutscenePlaying);

        Camera cam = Camera.main;
        if (hideAll || cam == null)
        {
            HideUnusedFrom(0);
            return;
        }

        if (Time.unscaledTime >= nextNpcCacheTime || cachedNpcs == null)
        {
            cachedNpcs = FindObjectsByType<HarborNPC>();
            cachedBedZone = FindAnyObjectByType<SleepBedZone>();
            cachedBasementDoor = FindAnyObjectByType<BasementDoor>();
            nextNpcCacheTime = Time.unscaledTime + 2.0f;
        }

        GatherActiveObjectiveTargets();

        Vector3 camPos = cam.transform.position;
        Vector3 camFwd = cam.transform.forward;
        camFwd.y = 0f;
        if (camFwd.sqrMagnitude < 0.0001f) camFwd = Vector3.forward;
        camFwd.Normalize();
        Vector3 camRight = Vector3.Cross(Vector3.up, camFwd).normalized;

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        Vector3 refPos = player != null ? player.transform.position : camPos;

        int slotIndex = 0;
        for (int i = 0; i < activeTargets.Count && slotIndex < pool.Count; i++)
        {
            ObjectiveTarget target = activeTargets[i];
            Vector3 toTarget = target.worldPos - refPos;
            float dist = new Vector2(toTarget.x, toTarget.z).magnitude;
            if (dist < minShowDistance) continue;

            Vector3 flatDir = target.worldPos - camPos;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.001f) continue;
            flatDir.Normalize();

            float rightDot = Vector3.Dot(flatDir, camRight);
            float fwdDot = Vector3.Dot(flatDir, camFwd);
            float angleRad = Mathf.Atan2(rightDot, fwdDot);

            float sin = Mathf.Sin(angleRad);
            float cos = Mathf.Cos(angleRad);

            // Slight separation when multiple objective markers point in similar directions
            float ringBoost = 1f + (slotIndex * 0.055f);
            Vector2 anchoredPos = new Vector2(sin * radiusX * ringBoost, cos * radiusY * ringBoost);

            MarkerSlot slot = pool[slotIndex++];
            if (!slot.root.activeSelf) slot.root.SetActive(true);
            slot.rootRt.anchoredPosition = anchoredPos;

            float deg = -angleRad * Mathf.Rad2Deg;
            slot.arrowRt.localRotation = Quaternion.Euler(0f, 0f, deg);

            float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 3.5f + slotIndex);
            slot.arrowImg.color = new Color(target.color.r, target.color.g, target.color.b, pulse);
            slot.labelText.color = new Color(
                Mathf.Lerp(target.color.r, 1f, 0.45f),
                Mathf.Lerp(target.color.g, 1f, 0.45f),
                Mathf.Lerp(target.color.b, 1f, 0.45f),
                0.96f);
            slot.labelText.text = $"{target.label} ({Mathf.RoundToInt(dist)}m)";
            slot.group.alpha = 0.92f;
        }

        HideUnusedFrom(slotIndex);
    }

    private void GatherActiveObjectiveTargets()
    {
        activeTargets.Clear();

        InsanityManager mgr = InsanityManager.Instance;
        BlackwaterLoopManager loop = BlackwaterLoopManager.Instance;
        int day = mgr != null ? mgr.currentDay : (loop != null ? loop.currentDay : 1);

        // 1. After Boss defeat & truth reveal -> guide straight to Basement Door
        if (mgr != null && (mgr.IsPeaceRestored || mgr.IsBossDefeated))
        {
            if (cachedBasementDoor != null)
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = cachedBasementDoor.transform.position + Vector3.up * 1.4f,
                    label = "BASEMENT DOOR",
                    color = new Color(0.95f, 0.84f, 0.48f, 1f)
                });
            }
            return;
        }

        // 2. Day 3+ newly unlocked NPCs (highlight until the player claims their unlock!)
        if (day >= 3 && loop != null)
        {
            if (!loop.gunUnlocked && TryFindNpcPos(HarborNPC.NPCRole.RustyPete_Gunsmith, out Vector3 petePos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = petePos,
                    label = "RUSTY PETE [RIFLE]",
                    color = new Color(0.42f, 0.86f, 1.0f, 1f)
                });
            }
            if (!loop.pillsUnlocked && TryFindNpcPos(HarborNPC.NPCRole.Barnaby_Shopkeeper, out Vector3 barnabyPos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = barnabyPos,
                    label = "BARNABY [PILLS]",
                    color = new Color(0.45f, 0.96f, 0.68f, 1f)
                });
            }
            if (!loop.spotlightUnlocked && TryFindNpcPos(HarborNPC.NPCRole.SisterMara_Lighthouse, out Vector3 maraPos))
            {
                activeTargets.Add(new ObjectiveTarget
                {
                    worldPos = maraPos,
                    label = "SISTER MARA [LIGHT]",
                    color = new Color(1.0f, 0.82f, 0.36f, 1f)
                });
            }
        }

        // 3. Active phase story objective
        if (mgr == null) return;

        switch (mgr.CurrentPhase)
        {
            case InsanityManager.DailyPhase.Morning_FreeRoam:
                if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceStartPos))
                {
                    activeTargets.Add(new ObjectiveTarget
                    {
                        worldPos = vanceStartPos,
                        label = "FOREMAN VANCE [SHIFT]",
                        color = new Color(1.0f, 0.78f, 0.32f, 1f)
                    });
                }
                break;

            case InsanityManager.DailyPhase.Sunset_QuestActive:
                // Remind the player where their Fish Cooler is if they haven't picked it up or put it on the boat yet
                FishBoxChest cooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
                if (cooler != null && !cooler.IsCarriedByPlayer && !cooler.IsOnBoat)
                {
                    activeTargets.Add(new ObjectiveTarget
                    {
                        worldPos = cooler.transform.position + Vector3.up * 0.6f,
                        label = "FISH COOLER",
                        color = new Color(0.40f, 0.82f, 1.0f, 1f)
                    });
                }
                break;

            case InsanityManager.DailyPhase.Night_TurnInRequired:
                if (TryFindNpcPos(HarborNPC.NPCRole.ForemanVance_QuestGiver, out Vector3 vanceTurnInPos))
                {
                    activeTargets.Add(new ObjectiveTarget
                    {
                        worldPos = vanceTurnInPos,
                        label = "FOREMAN VANCE [TURN IN]",
                        color = new Color(1.0f, 0.78f, 0.32f, 1f)
                    });
                }
                break;

            case InsanityManager.DailyPhase.Night_ReadyToSleep:
                if (cachedBedZone != null)
                {
                    activeTargets.Add(new ObjectiveTarget
                    {
                        worldPos = cachedBedZone.transform.position + Vector3.up * 1.0f,
                        label = "CABIN BED [SLEEP]",
                        color = new Color(0.72f, 0.88f, 1.0f, 1f)
                    });
                }
                break;
        }
    }

    private bool TryFindNpcPos(HarborNPC.NPCRole role, out Vector3 pos)
    {
        pos = Vector3.zero;
        if (cachedNpcs == null) return false;
        for (int i = 0; i < cachedNpcs.Length; i++)
        {
            HarborNPC npc = cachedNpcs[i];
            if (npc != null && npc.gameObject.activeInHierarchy && npc.role == role)
            {
                pos = npc.transform.position + Vector3.up * 1.6f;
                return true;
            }
        }
        return false;
    }

    private void HideUnusedFrom(int startIdx)
    {
        for (int i = startIdx; i < pool.Count; i++)
        {
            if (pool[i].root.activeSelf) pool[i].root.SetActive(false);
        }
    }

    private static Sprite CreateObjectiveArrowSprite()
    {
        const int w = 48;
        const int h = 56;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "ObjectiveChevronArrowTex",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color clear = new Color(0f, 0f, 0f, 0f);
        float halfW = w * 0.5f;

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1); // 0 = bottom, 1 = tip
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs((x + 0.5f) - halfW) / halfW; // 0 = center, 1 = edge
                float outerLimit = (1f - ny) * 0.92f;
                float innerLimit = (0.58f - ny) * 0.88f;

                bool insideOuter = dx <= outerLimit && ny >= 0.08f;
                bool insideNotch = ny < 0.56f && dx < innerLimit;

                if (insideOuter && !insideNotch)
                {
                    float edgeDist = Mathf.Min(outerLimit - dx, ny - 0.08f);
                    float alpha = Mathf.Clamp01(edgeDist * 14f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
                else
                {
                    tex.SetPixel(x, y, clear);
                }
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }
}
