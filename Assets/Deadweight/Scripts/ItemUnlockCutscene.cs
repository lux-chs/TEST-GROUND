using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Plays cinematic camera cutscenes whenever a story item or gear upgrade is unlocked
/// (Day 3 Rusty Pete's Hunting Rifle, Day 3 Barnaby's Sanity Pills, Day 3 Sister Mara's Boat Spotlight,
/// and Rod / Gun upgrades).
/// Smoothly glides the camera to frame the item or target with letterbox bars and canonical story caption,
/// then smoothly returns camera and control to the player.
/// </summary>
public class ItemUnlockCutscene : MonoBehaviour
{
    public enum ShowcasePropKind
    {
        None,
        Rifle,
        SanityPills,
        FishingRod
    }

    public static ItemUnlockCutscene Instance { get; private set; }
    public bool IsPlaying { get; private set; }

    private GameObject canvasRoot;
    private RectTransform topBar;
    private RectTransform bottomBar;
    private CanvasGroup textGroup;
    private TextMeshProUGUI badgeLabel;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI storyLabel;
    private TextMeshProUGUI skipHintLabel;

    private Coroutine activeRoutine;

    public static ItemUnlockCutscene GetOrCreate()
    {
        if (Instance != null) return Instance;
        ItemUnlockCutscene existing = FindAnyObjectByType<ItemUnlockCutscene>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("ItemUnlockCutsceneManager");
        Instance = go.AddComponent<ItemUnlockCutscene>();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (canvasRoot != null) Destroy(canvasRoot);
    }

    public static void PlayRifleUnlock(Transform rustyPeteTransform, Action onCompleted = null)
    {
        GetOrCreate().PlayPropShowcaseCutscene(
            badge: "ITEM UNLOCKED  —  DAY 3",
            itemTitle: "HUNTING RIFLE  [SLOT 3]",
            storyQuote: "Rusty Pete: \"Things are waking up out there at sunset. Take my rifle—cleaned and loaded. Hold [RMB] to aim down sights and [LMB] to fire.\"",
            propKind: ShowcasePropKind.Rifle,
            anchorTransform: rustyPeteTransform,
            holdDuration: 6.2f,
            onMidCutsceneAction: null,
            onCompleted: onCompleted);
    }

    public static void PlaySanityPillsUnlock(Transform barnabyTransform, Action onCompleted = null)
    {
        GetOrCreate().PlayPropShowcaseCutscene(
            badge: "ITEM UNLOCKED  —  DAY 3",
            itemTitle: "SANITY PILLS [H]  &  HP PILLS [J]",
            storyQuote: "Barnaby: \"Bad memories get loud out on the fog. I just got Sanity Pills under the counter—swallow one when the fish start looking wrong.\"",
            propKind: ShowcasePropKind.SanityPills,
            anchorTransform: barnabyTransform,
            holdDuration: 6.2f,
            onMidCutsceneAction: null,
            onCompleted: onCompleted);
    }

    public static void PlaySpotlightUnlock(Transform sisterMaraTransform, Action onMidIgnite = null, Action onCompleted = null)
    {
        GetOrCreate().PlayBoatSpotlightCutscene(
            badge: "UPGRADE UNLOCKED  —  DAY 3",
            itemTitle: "BOAT SPOTLIGHT",
            storyQuote: "Sister Mara: \"Medicine only hides the guilt; it doesn't forgive you. Let me reinforce your boat's spotlight so you can pierce the darkness.\"",
            fallbackAnchor: sisterMaraTransform,
            holdDuration: 6.4f,
            onMidIgnite: onMidIgnite,
            onCompleted: onCompleted);
    }

    public static void PlayGearUpgradeUnlock(string gearName, string description, ShowcasePropKind propKind, Action onCompleted = null)
    {
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        GetOrCreate().PlayPropShowcaseCutscene(
            badge: "GEAR UNLOCKED",
            itemTitle: gearName.ToUpperInvariant(),
            storyQuote: description,
            propKind: propKind,
            anchorTransform: player != null ? player.transform : null,
            holdDuration: 2.2f,
            onMidCutsceneAction: null,
            onCompleted: onCompleted);
    }

    private void PlayPropShowcaseCutscene(
        string badge,
        string itemTitle,
        string storyQuote,
        ShowcasePropKind propKind,
        Transform anchorTransform,
        float holdDuration,
        Action onMidCutsceneAction,
        Action onCompleted)
    {
        if (IsPlaying)
        {
            onMidCutsceneAction?.Invoke();
        PlayUnlockShowcaseSfx(propKind);
            onCompleted?.Invoke();
            return;
        }

        // Close any open shop UI so the 3D camera cutscene is unobstructed
        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
        {
            DeadweightInventoryUI.Instance.Close();
        }

        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = StartCoroutine(PropShowcaseRoutine(
            badge, itemTitle, storyQuote, propKind, anchorTransform, holdDuration, onMidCutsceneAction, onCompleted));
    }

    private void PlayBoatSpotlightCutscene(
        string badge,
        string itemTitle,
        string storyQuote,
        Transform fallbackAnchor,
        float holdDuration,
        Action onMidIgnite,
        Action onCompleted)
    {
        if (IsPlaying)
        {
            onMidIgnite?.Invoke();
            onCompleted?.Invoke();
            return;
        }

        if (DeadweightInventoryUI.Instance != null && DeadweightInventoryUI.Instance.IsOpen)
        {
            DeadweightInventoryUI.Instance.Close();
        }

        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = StartCoroutine(BoatSpotlightRoutine(
            badge, itemTitle, storyQuote, fallbackAnchor, holdDuration, onMidIgnite, onCompleted));
    }

    private IEnumerator PropShowcaseRoutine(
        string badge,
        string itemTitle,
        string storyQuote,
        ShowcasePropKind propKind,
        Transform anchorTransform,
        float holdDuration,
        Action onMidCutsceneAction,
        Action onCompleted)
    {
        IsPlaying = true;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        EnsureOverlayUI();

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();

        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        if (orbitCam != null) orbitCam.enabled = false;
        LockPlayer(player, locked: true, out bool savedBasic, out bool savedMove, out bool savedAim);

        Vector3 savedPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 savedEuler = savedRot.eulerAngles;
        float savedPitch = savedEuler.x > 180f ? savedEuler.x - 360f : savedEuler.x;

        // Temporarily hide the carried Fish Cooler so unlocked rods/weapons NEVER clip through it
        FishBoxChest carriedCooler = FishBoxChest.Instance ?? FindAnyObjectByType<FishBoxChest>();
        List<Renderer> hiddenCoolerRenderers = new List<Renderer>();
        if (carriedCooler != null && carriedCooler.IsCarriedByPlayer)
        {
            foreach (Renderer r in carriedCooler.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    hiddenCoolerRenderers.Add(r);
                }
            }
        }

        // Place showcase prop cleanly between anchor (NPC or player) and the camera direction
        Transform refTf = anchorTransform != null ? anchorTransform : (player != null ? player.transform : null);
        Vector3 refForward = refTf != null ? refTf.forward : Vector3.forward;
        refForward.y = 0f;
        if (refForward.sqrMagnitude < 0.001f) refForward = Vector3.forward;
        refForward.Normalize();
        Vector3 refRight = Vector3.Cross(Vector3.up, refForward).normalized;

        bool anchoredToNpc = anchorTransform != null && (player == null || anchorTransform != player.transform);
        float propForwardDist = anchoredToNpc ? 1.32f : (propKind == ShowcasePropKind.FishingRod ? 1.05f : 1.25f);
        float propHeightOffset = anchoredToNpc ? 1.38f : (propKind == ShowcasePropKind.FishingRod ? 1.62f : 1.44f);
        Vector3 propPos = refTf != null
            ? refTf.position + refForward * propForwardDist + refRight * (anchoredToNpc ? 0.42f : 0f) + Vector3.up * propHeightOffset
            : savedPos + savedRot * Vector3.forward * 2.2f;

        GameObject propRoot = SpawnShowcaseProp(propKind, propPos);
        Vector3 camFocusPos = propPos + refForward * (anchoredToNpc ? 1.38f : 1.60f) + Vector3.up * (anchoredToNpc ? 0.34f : 0.24f);
        Quaternion camFocusRot = Quaternion.LookRotation((propPos - camFocusPos).normalized, Vector3.up);

        // Compute an exterior curved arc waypoint so camera glide-in & glide-out sweep cleanly around the player
        // instead of clipping straight through the player's head/body!
        Vector3 glideMidArc = (savedPos + camFocusPos) * 0.5f + refRight * 1.85f + Vector3.up * 0.55f;

        PrepareBannerText(badge, itemTitle, storyQuote);
        canvasRoot.SetActive(true);
        DeadweightHUD.Instance?.HidePrompt();

        // 1. Arc camera around the player to showcase prop + slide in letterbox bars
        const float glideIn = 0.85f;
        float t = 0f;
        while (t < glideIn)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / glideIn));
            if (cam != null)
            {
                float inv = 1f - s;
                cam.transform.position = (inv * inv) * savedPos + (2f * inv * s) * glideMidArc + (s * s) * camFocusPos;
                cam.transform.rotation = Quaternion.Slerp(savedRot, camFocusRot, s);
            }
            SetLetterboxProgress(s);
            if (textGroup != null) textGroup.alpha = Mathf.InverseLerp(0.35f, 1f, s);
            RotateShowcaseProp(propRoot, Time.unscaledDeltaTime);
            yield return null;
        }

        onMidCutsceneAction?.Invoke();
        PlayUnlockShowcaseSfx(propKind);

        // 2. Gentle orbit & showcase hold (skippable after 0.65s with Space or Esc)
        float elapsed = 0f;
        Vector3 orbitOffset = camFocusPos - propPos;
        while (elapsed < holdDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed > 0.65f && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())))
            {
                break;
            }

            float angle = Mathf.Sin(elapsed * 0.9f) * 14f;
            Vector3 rotatedOffset = Quaternion.Euler(0f, angle, 0f) * orbitOffset;
            if (cam != null)
            {
                cam.transform.position = propPos + rotatedOffset;
                cam.transform.rotation = Quaternion.LookRotation((propPos - cam.transform.position).normalized, Vector3.up);
            }
            RotateShowcaseProp(propRoot, Time.unscaledDeltaTime);
            yield return null;
        }

        // 3. Arc smoothly back around the player to the original camera pose (never clipping through head/torso)
        Vector3 returnStartPos = cam != null ? cam.transform.position : camFocusPos;
        Quaternion returnStartRot = cam != null ? cam.transform.rotation : camFocusRot;
        Vector3 returnMidArc = (returnStartPos + savedPos) * 0.5f + refRight * 1.85f + Vector3.up * 0.55f;
        const float glideOut = 0.70f;
        t = 0f;
        while (t < glideOut)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / glideOut));
            if (cam != null)
            {
                float inv = 1f - s;
                cam.transform.position = (inv * inv) * returnStartPos + (2f * inv * s) * returnMidArc + (s * s) * savedPos;
                cam.transform.rotation = Quaternion.Slerp(returnStartRot, savedRot, s);
            }
            SetLetterboxProgress(1f - s);
            if (textGroup != null) textGroup.alpha = 1f - Mathf.Clamp01(s * 1.4f);
            RotateShowcaseProp(propRoot, Time.unscaledDeltaTime);
            yield return null;
        }

        if (propRoot != null) Destroy(propRoot);
        for (int i = 0; i < hiddenCoolerRenderers.Count; i++)
        {
            if (hiddenCoolerRenderers[i] != null) hiddenCoolerRenderers[i].enabled = true;
        }
        canvasRoot.SetActive(false);

        if (cam != null) cam.transform.SetPositionAndRotation(savedPos, savedRot);
        if (orbitCam != null)
        {
            orbitCam.SetAngles(savedEuler.y, -savedPitch);
            orbitCam.enabled = orbitWasEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
        }

        RestorePlayer(player, savedBasic, savedMove, savedAim);
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        IsPlaying = false;
        activeRoutine = null;

        onCompleted?.Invoke();
    }

    private IEnumerator BoatSpotlightRoutine(
        string badge,
        string itemTitle,
        string storyQuote,
        Transform fallbackAnchor,
        float holdDuration,
        Action onMidIgnite,
        Action onCompleted)
    {
        IsPlaying = true;
        BlackwaterInputGuard.IsCameraTransitionActive = true;
        EnsureOverlayUI();

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();

        bool orbitWasEnabled = orbitCam != null && orbitCam.enabled;
        if (orbitCam != null) orbitCam.enabled = false;
        LockPlayer(player, locked: true, out bool savedBasic, out bool savedMove, out bool savedAim);

        Vector3 savedPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion savedRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 savedEuler = savedRot.eulerAngles;
        float savedPitch = savedEuler.x > 180f ? savedEuler.x - 360f : savedEuler.x;

        BoatController boat = BoatController.ActiveBoat ?? FindAnyObjectByType<BoatController>();
        Vector3 targetPoint;
        Vector3 camFocusPos;
        if (boat != null)
        {
            Vector3 bowFwd = boat.VisualBowForward;
            Vector3 bowRight = Vector3.Cross(Vector3.up, bowFwd).normalized;
            targetPoint = boat.transform.position + bowFwd * 1.2f + Vector3.up * 0.9f;
            camFocusPos = targetPoint + bowFwd * 4.8f + bowRight * 2.8f + Vector3.up * 2.2f;
        }
        else
        {
            Transform refTf = fallbackAnchor != null ? fallbackAnchor : (player != null ? player.transform : null);
            targetPoint = refTf != null ? refTf.position + Vector3.up * 1.3f : savedPos + savedRot * Vector3.forward * 4f;
            camFocusPos = targetPoint + Vector3.forward * 3.2f + Vector3.up * 1.2f;
        }
        Quaternion camFocusRot = Quaternion.LookRotation((targetPoint - camFocusPos).normalized, Vector3.up);

        PrepareBannerText(badge, itemTitle, storyQuote);
        canvasRoot.SetActive(true);
        DeadweightHUD.Instance?.HidePrompt();

        // 1. Glide camera over to frame the boat bow & spotlight
        const float glideIn = 0.95f;
        float t = 0f;
        while (t < glideIn)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / glideIn));
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(savedPos, camFocusPos, s);
                cam.transform.rotation = Quaternion.Slerp(savedRot, camFocusRot, s);
            }
            SetLetterboxProgress(s);
            if (textGroup != null) textGroup.alpha = Mathf.InverseLerp(0.35f, 1f, s);
            yield return null;
        }

        // Ignite the boat spotlight visibly during the cutscene!
        onMidIgnite?.Invoke();
        DeadweightAudioManager.Instance?.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.92f, 0.02f, 0.03f);
        DeadweightAudioManager.Instance?.PlayUi(DeadweightAudioManager.UiSfxId.Achievement, 0.72f);
        GameObject tempBeamLight = null;
        if (boat != null)
        {
            tempBeamLight = new GameObject("SpotlightCutsceneFlare");
            tempBeamLight.transform.position = targetPoint + Vector3.up * 0.35f;
            Light flare = tempBeamLight.AddComponent<Light>();
            flare.type = LightType.Point;
            flare.color = new Color(1f, 0.94f, 0.74f);
            flare.intensity = 10f;
            flare.range = 14f;
        }

        float elapsed = 0f;
        Vector3 orbitOffset = camFocusPos - targetPoint;
        while (elapsed < holdDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed > 0.65f && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || (Input.GetKeyDown(KeyCode.Escape) && BlackwaterInputGuard.TryConsumeEscape())))
            {
                break;
            }

            float angle = Mathf.Sin(elapsed * 0.7f) * 10f;
            Vector3 rotatedOffset = Quaternion.Euler(0f, angle, 0f) * orbitOffset;
            if (cam != null)
            {
                cam.transform.position = targetPoint + rotatedOffset;
                cam.transform.rotation = Quaternion.LookRotation((targetPoint - cam.transform.position).normalized, Vector3.up);
            }
            yield return null;
        }

        if (tempBeamLight != null) Destroy(tempBeamLight);

        // Return smoothly to player camera
        Vector3 returnStartPos = cam != null ? cam.transform.position : camFocusPos;
        Quaternion returnStartRot = cam != null ? cam.transform.rotation : camFocusRot;
        const float glideOut = 0.80f;
        t = 0f;
        while (t < glideOut)
        {
            t += Time.unscaledDeltaTime;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / glideOut));
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(returnStartPos, savedPos, s);
                cam.transform.rotation = Quaternion.Slerp(returnStartRot, savedRot, s);
            }
            SetLetterboxProgress(1f - s);
            if (textGroup != null) textGroup.alpha = 1f - Mathf.Clamp01(s * 1.4f);
            yield return null;
        }

        canvasRoot.SetActive(false);

        if (cam != null) cam.transform.SetPositionAndRotation(savedPos, savedRot);
        if (orbitCam != null)
        {
            orbitCam.SetAngles(savedEuler.y, -savedPitch);
            orbitCam.enabled = orbitWasEnabled || !BlackwaterInputGuard.IsDevFreeCamActive;
        }

        RestorePlayer(player, savedBasic, savedMove, savedAim);
        BlackwaterInputGuard.IsCameraTransitionActive = false;
        IsPlaying = false;
        activeRoutine = null;

        onCompleted?.Invoke();
    }

    private static void RotateShowcaseProp(GameObject propRoot, float dt)
    {
        if (propRoot == null) return;
        propRoot.transform.Rotate(Vector3.up, 42f * dt, Space.World);
    }

    private static GameObject SpawnShowcaseProp(ShowcasePropKind kind, Vector3 worldPos)
    {
        GameObject root = new GameObject("ItemUnlockShowcaseProp");
        root.transform.position = worldPos;

        // Warm cinematic highlight light on the unlocked item
        GameObject lightObj = new GameObject("ShowcaseLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(0.3f, 0.55f, 0.5f);
        Light spot = lightObj.AddComponent<Light>();
        spot.type = LightType.Point;
        spot.color = new Color(1f, 0.90f, 0.72f);
        spot.intensity = 1.9f;
        spot.range = 4.5f;

        if (kind == ShowcasePropKind.Rifle)
        {
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            ItemData rifleData = hotbar != null ? hotbar.GetRifleItemDataForShowcase() : null;
            GameObject src = rifleData != null ? (rifleData.worldPrefab ?? rifleData.equippedPrefab) : null;
            if (src != null)
            {
                GameObject inst = Instantiate(src, root.transform);
                inst.SetActive(true);
                StripPhysicsAndScripts(inst);
                EnsureCleanWeaponMaterialFinish(inst);
                NormalizeAndCenterProp(inst, targetMaxDimension: 1.05f);
            }
            else
            {
                BuildFallbackRifleVisual(root.transform);
            }
        }
        else if (kind == ShowcasePropKind.FishingRod)
        {
            // Studio 3-point rim lighting for the Upgraded Fishing Rod showcase so carbon weave,
            // metallic gold/steel guides, cork grip, and brushed spinning reel gleam cleanly
            AddShowcaseStudioLight(root.transform, "ShowcaseRimCool", new Vector3(-0.78f, 0.42f, -0.72f), new Color(0.76f, 0.88f, 1.0f), 3.4f, 5.5f);
            AddShowcaseStudioLight(root.transform, "ShowcaseFillWarm", new Vector3(0.75f, -0.15f, 0.68f), new Color(1.0f, 0.88f, 0.70f), 2.1f, 4.8f);
            spot.intensity = 3.2f;
            spot.range = 6.0f;

            int showcaseTier = DeadweightInventory.Instance != null ? Mathf.Max(1, DeadweightInventory.Instance.equippedRodTier) : 2;
            if (DeadweightInventory.Instance != null && DeadweightInventory.Instance.rodTiers != null && DeadweightInventory.Instance.rodTiers.Count > 2 && DeadweightInventory.Instance.rodTiers[2].purchased)
            {
                showcaseTier = 2;
            }

            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            ItemData rodData = hotbar != null ? hotbar.FindSlotItemByType(ItemType.FishingRod) : null;
            GameObject src = rodData != null ? (rodData.worldPrefab ?? rodData.equippedPrefab) : null;
            if (src != null)
            {
                GameObject inst = Instantiate(src, root.transform);
                inst.SetActive(true);
                StripPhysicsAndScripts(inst);
                ApplyUpgradedFishingRodPBR(inst, showcaseTier);
                NormalizeAndCenterProp(inst, targetMaxDimension: 1.08f);
                inst.transform.localRotation *= Quaternion.Euler(0f, 0f, -20f);
            }
            else
            {
                BuildTexturedShowcaseRodVisual(root.transform);
            }
        }
        else if (kind == ShowcasePropKind.SanityPills)
        {
            BuildSanityPillBottleVisual(root.transform);
        }

        return root;
    }

    private static void AddShowcaseStudioLight(Transform parent, string lightName, Vector3 localPos, Color color, float intensity, float range)
    {
        GameObject obj = new GameObject(lightName);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = localPos;
        Light l = obj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
    }

    private static void PlayUnlockShowcaseSfx(ShowcasePropKind kind)
    {
        DeadweightAudioManager audio = DeadweightAudioManager.Instance;
        if (audio == null) return;

        switch (kind)
        {
            case ShowcasePropKind.Rifle:
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.GunUnlockRack, 0.96f, 0.02f, 0.03f);
                audio.PlayUi(DeadweightAudioManager.UiSfxId.Achievement, 0.78f);
                break;
            case ShowcasePropKind.SanityPills:
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.PillUnlockShimmer, 0.96f, 0.02f, 0.03f);
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.PillBottleRattle, 0.85f, 0.03f, 0.03f);
                break;
            case ShowcasePropKind.FishingRod:
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.55f, 0.03f, 0.03f);
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.RareCatchChime, 0.90f, 0.02f, 0.03f);
                break;
        }
    }

    private static Texture2D cachedCarbonRodTex;
    private static Texture2D cachedCarbonRodNormal;
    private static Texture2D cachedFiberglassRodTex;
    private static Texture2D cachedCorkGripTex;
    private static Texture2D cachedCorkGripNormal;
    private static Texture2D cachedBrushedMetalTex;
    private static Texture2D cachedBrushedMetalNormal;
    private static Texture2D cachedBrushedBrassTex;

    private static Texture2D BuildNormalFromAlbedo(Texture2D src, float strength)
    {
        if (src == null) return null;
        int w = src.width;
        int h = src.height;
        Color[] pix = src.GetPixels();
        Texture2D norm = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
        norm.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < h; y++)
        {
            int ym = (y - 1 + h) % h;
            int yp = (y + 1) % h;
            for (int x = 0; x < w; x++)
            {
                int xm = (x - 1 + w) % w;
                int xp = (x + 1) % w;
                float l = pix[y * w + xm].grayscale;
                float r = pix[y * w + xp].grayscale;
                float d = pix[ym * w + x].grayscale;
                float u = pix[yp * w + x].grayscale;
                Vector3 n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                norm.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
        }
        norm.Apply();
        return norm;
    }

    private static Texture2D GetOrCreateCarbonRodTexture()
    {
        if (cachedCarbonRodTex != null) return cachedCarbonRodTex;
        const int size = 128;
        cachedCarbonRodTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        cachedCarbonRodTex.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int cell = (x / 4 + y / 4) & 3;
                float weave = (cell == 0 || cell == 1) ? 0.21f : 0.11f;
                float fiber = ((x + y) % 4 == 0) ? 0.055f : 0f;
                // Gold-bronze varnished composite wrap accent bands along the rod shaft
                bool accentBand = (y % 64) >= 57 && (y % 64) <= 60;
                Color c = accentBand
                    ? new Color(0.82f, 0.62f, 0.24f, 1f)
                    : new Color(weave + fiber * 0.7f, weave + 0.015f + fiber * 0.9f, weave + 0.042f + fiber * 1.15f, 1f);
                cachedCarbonRodTex.SetPixel(x, y, c);
            }
        }
        cachedCarbonRodTex.Apply();
        cachedCarbonRodNormal = BuildNormalFromAlbedo(cachedCarbonRodTex, 2.2f);
        return cachedCarbonRodTex;
    }

    private static Texture2D GetOrCreateFiberglassRodTexture()
    {
        if (cachedFiberglassRodTex != null) return cachedFiberglassRodTex;
        const int size = 128;
        cachedFiberglassRodTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        cachedFiberglassRodTex.wrapMode = TextureWrapMode.Repeat;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool diag = ((x / 5 + y / 5) & 1) == 0;
                float baseTone = diag ? 0.28f : 0.20f;
                bool goldTrim = (y % 48) >= 44 && (y % 48) <= 46;
                Color c = goldTrim
                    ? new Color(0.84f, 0.66f, 0.28f, 1f)
                    : new Color(baseTone * 0.82f, baseTone * 0.92f, baseTone * 1.18f, 1f);
                cachedFiberglassRodTex.SetPixel(x, y, c);
            }
        }
        cachedFiberglassRodTex.Apply();
        return cachedFiberglassRodTex;
    }

    private static Texture2D GetOrCreateCorkGripTexture()
    {
        if (cachedCorkGripTex != null) return cachedCorkGripTex;
        const int size = 128;
        cachedCorkGripTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        cachedCorkGripTex.wrapMode = TextureWrapMode.Repeat;
        System.Random rng = new System.Random(4421);
        for (int y = 0; y < size; y++)
        {
            bool rubberBand = (y < 14) || (y > size - 14);
            bool ringSeam = (y % 20) == 0;
            for (int x = 0; x < size; x++)
            {
                if (rubberBand)
                {
                    bool knurl = ((x / 3 + y / 3) & 1) == 0;
                    float k = knurl ? 0.16f : 0.10f;
                    cachedCorkGripTex.SetPixel(x, y, new Color(k, k, k * 1.05f, 1f));
                    continue;
                }
                float grain = (float)rng.NextDouble() * 0.14f - 0.07f;
                float pore = rng.NextDouble() < 0.07 ? -0.18f : 0f;
                float seam = ringSeam ? -0.15f : 0f;
                float r = Mathf.Clamp01(0.70f + grain + pore + seam);
                float g = Mathf.Clamp01(0.50f + grain * 0.8f + pore + seam);
                float b = Mathf.Clamp01(0.31f + grain * 0.6f + pore + seam);
                cachedCorkGripTex.SetPixel(x, y, new Color(r, g, b, 1f));
            }
        }
        cachedCorkGripTex.Apply();
        cachedCorkGripNormal = BuildNormalFromAlbedo(cachedCorkGripTex, 2.8f);
        return cachedCorkGripTex;
    }

    private static Texture2D GetOrCreateBrushedMetalTexture()
    {
        if (cachedBrushedMetalTex != null) return cachedBrushedMetalTex;
        const int size = 128;
        cachedBrushedMetalTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        cachedBrushedMetalTex.wrapMode = TextureWrapMode.Repeat;
        System.Random rng = new System.Random(7703);
        for (int y = 0; y < size; y++)
        {
            float streak = (float)rng.NextDouble() * 0.14f - 0.07f;
            for (int x = 0; x < size; x++)
            {
                float micro = (float)rng.NextDouble() * 0.03f;
                float v = Mathf.Clamp01(0.68f + streak + micro);
                cachedBrushedMetalTex.SetPixel(x, y, new Color(v * 0.94f, v * 0.97f, v * 1.02f, 1f));
            }
        }
        cachedBrushedMetalTex.Apply();
        cachedBrushedMetalNormal = BuildNormalFromAlbedo(cachedBrushedMetalTex, 1.8f);
        return cachedBrushedMetalTex;
    }

    private static Texture2D GetOrCreateBrushedBrassTexture()
    {
        if (cachedBrushedBrassTex != null) return cachedBrushedBrassTex;
        const int size = 128;
        cachedBrushedBrassTex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        cachedBrushedBrassTex.wrapMode = TextureWrapMode.Repeat;
        System.Random rng = new System.Random(7731);
        for (int y = 0; y < size; y++)
        {
            float streak = (float)rng.NextDouble() * 0.10f - 0.05f;
            for (int x = 0; x < size; x++)
            {
                float micro = (float)rng.NextDouble() * 0.03f;
                Color c = new Color(
                    Mathf.Clamp01(0.88f + streak + micro),
                    Mathf.Clamp01(0.69f + streak * 0.9f + micro),
                    Mathf.Clamp01(0.28f + streak * 0.6f),
                    1f);
                cachedBrushedBrassTex.SetPixel(x, y, c);
            }
        }
        cachedBrushedBrassTex.Apply();
        return cachedBrushedBrassTex;
    }

    private static Material MakeTexturedRodMat(Texture2D tex, Texture2D normalTex, Color tint, float smoothness, float metallic, Vector2 tiling)
    {
        Material m = MakeLitMat(tint, smoothness, metallic);
        if (tex != null)
        {
            if (m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", tex);
                m.SetTextureScale("_BaseMap", tiling);
            }
            m.mainTexture = tex;
            m.mainTextureScale = tiling;
        }
        if (normalTex != null && m.HasProperty("_BumpMap"))
        {
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_BumpMap", normalTex);
            m.SetTextureScale("_BumpMap", tiling);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0.65f);
        }
        return m;
    }

    /// <summary>
    /// Shared PBR texturing & multi-material upgrade pipeline for the Upgraded Fishing Rod, used BOTH
    /// in the ItemUnlockCutscene upgrade preview AND when equipped in the player's hands:
    /// - Dark carbon-fiber / varnished composite shaft with woven normal map
    /// - Textured cork / rubberized grip with tactile grain
    /// - Brushed-metal spinning reel with metallic sheen
    /// - Metallic gold/steel line guides along the upper shaft
    /// Re-UVs and partitions single-mesh palette FBX rods (Fishing_Rod.fbx) so textures never collapse flat.
    /// </summary>
    public static void ApplyUpgradedFishingRodPBR(GameObject go, int rodTier = 2)
    {
        if (go == null) return;

        Texture2D shaftTex = rodTier >= 2 ? GetOrCreateCarbonRodTexture() : GetOrCreateFiberglassRodTexture();
        GetOrCreateCarbonRodTexture(); // Ensure cachedCarbonRodNormal initialized
        Texture2D corkTex = GetOrCreateCorkGripTexture();
        Texture2D brushedMetalTex = GetOrCreateBrushedMetalTexture();
        Texture2D brassTex = GetOrCreateBrushedBrassTexture();

        Color shaftTint = rodTier >= 2 ? new Color(0.86f, 0.91f, 0.98f) : new Color(0.92f, 0.88f, 0.82f);
        Material shaftMat = MakeTexturedRodMat(shaftTex, cachedCarbonRodNormal, shaftTint, 0.78f, 0.44f, new Vector2(2f, 8f));
        Material corkMat = MakeTexturedRodMat(corkTex, cachedCorkGripNormal, Color.white, 0.24f, 0.04f, new Vector2(2f, 3f));
        Material reelMetalMat = MakeTexturedRodMat(brushedMetalTex, cachedBrushedMetalNormal, new Color(0.84f, 0.88f, 0.92f), 0.82f, 0.88f, new Vector2(3f, 3f));
        Material goldGuideMat = MakeTexturedRodMat(brassTex, cachedBrushedMetalNormal, Color.white, 0.88f, 0.92f, new Vector2(2f, 2f));
        Material steelGuideMat = MakeTexturedRodMat(brushedMetalTex, cachedBrushedMetalNormal, new Color(0.90f, 0.93f, 0.96f), 0.90f, 0.94f, new Vector2(2f, 2f));

        MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>(true);
        if (filters.Length == 1 && filters[0] != null && filters[0].sharedMesh != null && filters[0].sharedMesh.isReadable)
        {
            MeshFilter mf = filters[0];
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                PartitionAndTextureSingleMeshRod(mf, mr, shaftMat, corkMat, reelMetalMat, goldGuideMat, steelGuideMat);
                return;
            }
        }

        // Multi-part / placeholder fishing rod hierarchy
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
        {
            Renderer r = renderers[rIdx];
            if (r == null || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
            string n = r.gameObject.name.ToLowerInvariant();
            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) mats = new Material[1];
            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                string matName = src != null ? src.name.ToLowerInvariant() : "";
                if (n.Contains("handle") || n.Contains("grip") || n.Contains("cork") || matName.Contains("wood") || matName.Contains("cork"))
                {
                    mats[i] = corkMat;
                }
                else if (n.Contains("reel") || n.Contains("spool") || n.Contains("crank") || matName.Contains("reel"))
                {
                    mats[i] = reelMetalMat;
                }
                else if (n.Contains("ring") || n.Contains("guide") || n.Contains("eye") || n.Contains("hook") || n.Contains("gold") || n.Contains("brass"))
                {
                    mats[i] = goldGuideMat;
                }
                else
                {
                    mats[i] = shaftMat;
                }
            }
            r.sharedMaterials = mats;
        }
    }

    private static void PartitionAndTextureSingleMeshRod(
        MeshFilter mf,
        MeshRenderer mr,
        Material shaftMat,
        Material corkMat,
        Material reelMetalMat,
        Material goldGuideMat,
        Material steelGuideMat)
    {
        Mesh src = mf.sharedMesh;
        Vector3[] verts = src.vertices;
        int[] tris = src.triangles;
        if (verts == null || verts.Length < 12 || tris == null || tris.Length < 12)
        {
            mr.sharedMaterial = shaftMat;
            return;
        }

        Bounds b = src.bounds;
        Vector3 sz = b.size;
        int axisIdx = (sz.x >= sz.y && sz.x >= sz.z) ? 0 : (sz.y >= sz.z ? 1 : 2);
        int perpA = (axisIdx + 1) % 3;
        int perpB = (axisIdx + 2) % 3;

        float minA = b.min[axisIdx];
        float maxA = b.max[axisIdx];
        float lenA = Mathf.Max(0.001f, maxA - minA);

        // Determine which end is the thicker butt/grip end (larger radial spread) vs thinner tip end
        float spreadLow = 0f, spreadHigh = 0f;
        int cntLow = 0, cntHigh = 0;
        float midP0 = b.center[perpA], midP1 = b.center[perpB];
        for (int i = 0; i < verts.Length; i++)
        {
            float t = (verts[i][axisIdx] - minA) / lenA;
            float r = Mathf.Sqrt((verts[i][perpA] - midP0) * (verts[i][perpA] - midP0) + (verts[i][perpB] - midP1) * (verts[i][perpB] - midP1));
            if (t < 0.28f) { spreadLow += r; cntLow++; }
            else if (t > 0.72f) { spreadHigh += r; cntHigh++; }
        }
        bool buttAtMin = (cntLow == 0 || cntHigh == 0) || (spreadLow / Mathf.Max(1, cntLow)) >= (spreadHigh / Mathf.Max(1, cntHigh));

        // Estimate true shaft centerline using tip half (free of spinning reel offset)
        float shaftP0 = 0f, shaftP1 = 0f;
        int shaftCnt = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            float t = (verts[i][axisIdx] - minA) / lenA;
            float tFromButt = buttAtMin ? t : (1f - t);
            if (tFromButt > 0.45f)
            {
                shaftP0 += verts[i][perpA];
                shaftP1 += verts[i][perpB];
                shaftCnt++;
            }
        }
        if (shaftCnt > 0)
        {
            shaftP0 /= shaftCnt;
            shaftP1 /= shaftCnt;
        }
        else
        {
            shaftP0 = midP0;
            shaftP1 = midP1;
        }

        // Measure typical shaft radius vs reel protrusion direction
        float avgShaftR = 0f;
        float maxReelOff = 0f;
        Vector2 reelDir2D = new Vector2(0f, -1f);
        for (int i = 0; i < verts.Length; i++)
        {
            float t = (verts[i][axisIdx] - minA) / lenA;
            float tFromButt = buttAtMin ? t : (1f - t);
            float d0 = verts[i][perpA] - shaftP0;
            float d1 = verts[i][perpB] - shaftP1;
            float r = Mathf.Sqrt(d0 * d0 + d1 * d1);
            if (tFromButt > 0.45f) avgShaftR += r;
            if (tFromButt >= 0.08f && tFromButt <= 0.42f && r > maxReelOff)
            {
                maxReelOff = r;
                if (r > 0.0001f) reelDir2D = new Vector2(d0 / r, d1 / r);
            }
        }
        avgShaftR = shaftCnt > 0 ? Mathf.Max(0.001f, avgShaftR / shaftCnt) : lenA * 0.015f;
        float reelRadiusThreshold = Mathf.Max(avgShaftR * 2.2f, maxReelOff * 0.36f);

        // Clone mesh and compute crisp cylindrical UVs around the shaft so PBR weave/cork/metal textures wrap cleanly!
        Mesh pbrMesh = Instantiate(src);
        pbrMesh.name = src.name + "_UpgradedPBR";
        Vector2[] uvs = new Vector2[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            float t = (verts[i][axisIdx] - minA) / lenA;
            float tFromButt = buttAtMin ? t : (1f - t);
            float d0 = verts[i][perpA] - shaftP0;
            float d1 = verts[i][perpB] - shaftP1;
            float angle01 = (Mathf.Atan2(d1, d0) / (Mathf.PI * 2f)) + 0.5f;
            uvs[i] = new Vector2(angle01 * 2f, tFromButt * 3.5f);
        }
        pbrMesh.uv = uvs;

        // Partition triangles into 4 PBR material zones: 0=Carbon Shaft, 1=Cork Grip, 2=Brushed Metal Reel, 3=Gold/Steel Line Guides
        List<int> shaftTris = new List<int>(tris.Length);
        List<int> corkTris = new List<int>(tris.Length / 4);
        List<int> reelTris = new List<int>(tris.Length / 4);
        List<int> guideTris = new List<int>(tris.Length / 8);

        for (int tIdx = 0; tIdx + 2 < tris.Length; tIdx += 3)
        {
            int i0 = tris[tIdx];
            int i1 = tris[tIdx + 1];
            int i2 = tris[tIdx + 2];
            Vector3 c = (verts[i0] + verts[i1] + verts[i2]) / 3f;
            float t = (c[axisIdx] - minA) / lenA;
            float tFromButt = buttAtMin ? t : (1f - t);
            float d0 = c[perpA] - shaftP0;
            float d1 = c[perpB] - shaftP1;
            float r = Mathf.Sqrt(d0 * d0 + d1 * d1);

            if (tFromButt >= 0.08f && tFromButt <= 0.40f && r > reelRadiusThreshold)
            {
                reelTris.Add(i0); reelTris.Add(i1); reelTris.Add(i2);
            }
            else if (tFromButt < 0.25f)
            {
                corkTris.Add(i0); corkTris.Add(i1); corkTris.Add(i2);
            }
            else if (tFromButt >= 0.34f && r > avgShaftR * 1.95f)
            {
                guideTris.Add(i0); guideTris.Add(i1); guideTris.Add(i2);
            }
            else
            {
                shaftTris.Add(i0); shaftTris.Add(i1); shaftTris.Add(i2);
            }
        }

        List<Material> matList = new List<Material>(4);
        List<int[]> subMeshes = new List<int[]>(4);
        if (shaftTris.Count > 0) { subMeshes.Add(shaftTris.ToArray()); matList.Add(shaftMat); }
        if (corkTris.Count > 0) { subMeshes.Add(corkTris.ToArray()); matList.Add(corkMat); }
        if (reelTris.Count > 0) { subMeshes.Add(reelTris.ToArray()); matList.Add(reelMetalMat); }
        if (guideTris.Count > 0) { subMeshes.Add(guideTris.ToArray()); matList.Add(goldGuideMat); }

        if (subMeshes.Count > 0)
        {
            pbrMesh.subMeshCount = subMeshes.Count;
            for (int s = 0; s < subMeshes.Count; s++)
            {
                pbrMesh.SetTriangles(subMeshes[s], s);
            }
            pbrMesh.RecalculateNormals();
            pbrMesh.RecalculateTangents();
            mf.sharedMesh = pbrMesh;
            mr.sharedMaterials = matList.ToArray();
        }
        else
        {
            mr.sharedMaterial = shaftMat;
        }

        // Attach crisp metallic gold/steel line guide rings & brushed-metal reel ferrule accents if not already added
        Transform existingAccents = mf.transform.Find("UpgradedRodPbrAccent");
        if (existingAccents != null) Destroy(existingAccents.gameObject);

        GameObject accentRoot = new GameObject("UpgradedRodPbrAccent");
        accentRoot.transform.SetParent(mf.transform, false);

        Vector3 axisDir = Vector3.zero;
        axisDir[axisIdx] = buttAtMin ? 1f : -1f;
        Vector3 reelOutDir = Vector3.zero;
        reelOutDir[perpA] = reelDir2D.x;
        reelOutDir[perpB] = reelDir2D.y;
        if (reelOutDir.sqrMagnitude < 0.001f) reelOutDir[perpA] = 1f;
        reelOutDir.Normalize();
        Quaternion alignToAxis = Quaternion.FromToRotation(Vector3.up, axisDir);

        float[] guideFracs = { 0.36f, 0.54f, 0.72f, 0.88f, 0.985f };
        for (int g = 0; g < guideFracs.Length; g++)
        {
            float frac = guideFracs[g];
            float posA = buttAtMin ? Mathf.Lerp(minA, maxA, frac) : Mathf.Lerp(maxA, minA, frac);
            Vector3 shaftPos = Vector3.zero;
            shaftPos[axisIdx] = posA;
            shaftPos[perpA] = shaftP0;
            shaftPos[perpB] = shaftP1;

            // Metallic gold/steel ferrule wrap around the shaft
            float collarR = Mathf.Lerp(avgShaftR * 1.45f, avgShaftR * 0.95f, g / (float)(guideFracs.Length - 1));
            GameObject collar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            collar.name = $"RodGuideCollar_{g}";
            Destroy(collar.GetComponent<Collider>());
            collar.transform.SetParent(accentRoot.transform, false);
            collar.transform.localPosition = shaftPos;
            collar.transform.localRotation = alignToAxis;
            collar.transform.localScale = new Vector3(collarR * 2.1f, lenA * 0.008f, collarR * 2.1f);
            collar.GetComponent<Renderer>().sharedMaterial = (g % 2 == 0) ? goldGuideMat : steelGuideMat;

            // Precision protruding metallic line guide ring on the reel/line side
            float ringR = Mathf.Lerp(avgShaftR * 1.75f, avgShaftR * 1.05f, g / (float)(guideFracs.Length - 1));
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = $"RodLineGuide_{g}";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(accentRoot.transform, false);
            ring.transform.localPosition = shaftPos + reelOutDir * (collarR + ringR * 0.85f);
            ring.transform.localRotation = alignToAxis;
            ring.transform.localScale = new Vector3(ringR * 1.8f, lenA * 0.0055f, ringR * 1.8f);
            ring.GetComponent<Renderer>().sharedMaterial = (g == guideFracs.Length - 1 || g % 2 == 0) ? goldGuideMat : steelGuideMat;
        }

        // Brushed-metal reel seat collar & brass drag spool accent right at the reel junction
        float reelSeatA = buttAtMin ? Mathf.Lerp(minA, maxA, 0.245f) : Mathf.Lerp(maxA, minA, 0.245f);
        Vector3 reelSeatPos = Vector3.zero;
        reelSeatPos[axisIdx] = reelSeatA;
        reelSeatPos[perpA] = shaftP0;
        reelSeatPos[perpB] = shaftP1;
        GameObject seatCollar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        seatCollar.name = "RodReelSeatCollar";
        Destroy(seatCollar.GetComponent<Collider>());
        seatCollar.transform.SetParent(accentRoot.transform, false);
        seatCollar.transform.localPosition = reelSeatPos;
        seatCollar.transform.localRotation = alignToAxis;
        seatCollar.transform.localScale = new Vector3(avgShaftR * 3.1f, lenA * 0.022f, avgShaftR * 3.1f);
        seatCollar.GetComponent<Renderer>().sharedMaterial = goldGuideMat;
    }

    private static void BuildTexturedShowcaseRodVisual(Transform parent)
    {
        Texture2D carbonTex = GetOrCreateCarbonRodTexture();
        Texture2D corkTex = GetOrCreateCorkGripTexture();
        Texture2D brushedMetalTex = GetOrCreateBrushedMetalTexture();
        Texture2D brassTex = GetOrCreateBrushedBrassTexture();

        Material carbonMat = MakeTexturedRodMat(carbonTex, cachedCarbonRodNormal, new Color(0.86f, 0.91f, 0.98f), 0.78f, 0.46f, new Vector2(2f, 8f));
        Material corkMat = MakeTexturedRodMat(corkTex, cachedCorkGripNormal, Color.white, 0.24f, 0.04f, new Vector2(2f, 3f));
        Material reelMetalMat = MakeTexturedRodMat(brushedMetalTex, cachedBrushedMetalNormal, new Color(0.86f, 0.90f, 0.94f), 0.84f, 0.90f, new Vector2(3f, 3f));
        Material brassMat = MakeTexturedRodMat(brassTex, cachedBrushedMetalNormal, Color.white, 0.88f, 0.92f, new Vector2(2f, 2f));
        Material chromeMat = MakeLitMat(new Color(0.86f, 0.90f, 0.94f), 0.90f, 0.94f);

        GameObject holder = new GameObject("TexturedUpgradedRod");
        holder.transform.SetParent(parent, false);
        holder.transform.localRotation = Quaternion.Euler(0f, 0f, -24f);

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(shaft.GetComponent<Collider>());
        shaft.transform.SetParent(holder.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0.14f, 0f);
        shaft.transform.localScale = new Vector3(0.022f, 0.46f, 0.022f);
        shaft.GetComponent<Renderer>().sharedMaterial = carbonMat;

        GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(grip.GetComponent<Collider>());
        grip.transform.SetParent(holder.transform, false);
        grip.transform.localPosition = new Vector3(0f, -0.34f, 0f);
        grip.transform.localScale = new Vector3(0.042f, 0.15f, 0.042f);
        grip.GetComponent<Renderer>().sharedMaterial = corkMat;

        GameObject reelSeat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(reelSeat.GetComponent<Collider>());
        reelSeat.transform.SetParent(holder.transform, false);
        reelSeat.transform.localPosition = new Vector3(0.055f, -0.22f, 0f);
        reelSeat.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        reelSeat.transform.localScale = new Vector3(0.078f, 0.045f, 0.078f);
        reelSeat.GetComponent<Renderer>().sharedMaterial = reelMetalMat;

        GameObject spoolAccent = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(spoolAccent.GetComponent<Collider>());
        spoolAccent.transform.SetParent(holder.transform, false);
        spoolAccent.transform.localPosition = new Vector3(0.088f, -0.22f, 0f);
        spoolAccent.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        spoolAccent.transform.localScale = new Vector3(0.058f, 0.022f, 0.058f);
        spoolAccent.GetComponent<Renderer>().sharedMaterial = brassMat;

        float[] guideY = { -0.02f, 0.18f, 0.36f, 0.54f };
        for (int i = 0; i < guideY.Length; i++)
        {
            GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(guide.GetComponent<Collider>());
            guide.transform.SetParent(holder.transform, false);
            float sz = Mathf.Lerp(0.036f, 0.020f, i / (float)(guideY.Length - 1));
            guide.transform.localPosition = new Vector3(sz * 0.72f, guideY[i], 0f);
            guide.transform.localScale = new Vector3(sz, 0.008f, sz);
            guide.GetComponent<Renderer>().sharedMaterial = (i % 2 == 0) ? brassMat : chromeMat;
        }
    }

    private static void StripPhysicsAndScripts(GameObject go)
    {
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (InteractableItem ii in go.GetComponentsInChildren<InteractableItem>(true)) Destroy(ii);
        foreach (LineRenderer lr in go.GetComponentsInChildren<LineRenderer>(true)) Destroy(lr);
        foreach (TrailRenderer tr in go.GetComponentsInChildren<TrailRenderer>(true)) Destroy(tr);
    }

    /// <summary>
    /// Ensures upgraded rifle showcase meshes never render as pure chalk-white untextured clay
    /// by upgrading Standard shaders and tinting pure-white untextured materials to dark gunmetal.
    /// </summary>
    private static void EnsureCleanWeaponMaterialFinish(GameObject go)
    {
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                if (src == null)
                {
                    mats[i] = MakeLitMat(new Color(0.20f, 0.22f, 0.25f), 0.55f, 0.68f);
                    changed = true;
                    continue;
                }

                bool hasTex = src.mainTexture != null || (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null);
                Color baseCol = src.HasProperty("_BaseColor")
                    ? src.GetColor("_BaseColor")
                    : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
                bool looksBlankWhite = !hasTex && baseCol.r > 0.85f && baseCol.g > 0.85f && baseCol.b > 0.85f;
                bool nonUrp = litShader != null && src.shader != litShader &&
                              (src.shader == null || src.shader.name.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) < 0);

                if (looksBlankWhite || nonUrp)
                {
                    Material clone = new Material(src);
                    if (nonUrp && litShader != null) clone.shader = litShader;
                    if (looksBlankWhite)
                    {
                        Color metal = new Color(0.22f, 0.24f, 0.28f, 1f);
                        if (clone.HasProperty("_BaseColor")) clone.SetColor("_BaseColor", metal);
                        if (clone.HasProperty("_Color")) clone.SetColor("_Color", metal);
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", 0.62f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", 0.52f);
                    }
                    mats[i] = clone;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static void NormalizeAndCenterProp(GameObject inst, float targetMaxDimension)
    {
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim > 0.001f)
        {
            float scaleFactor = targetMaxDimension / maxDim;
            inst.transform.localScale *= scaleFactor;
        }

        // Recompute bounds after scaling and recenter to parent origin
        b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        Vector3 worldOffset = inst.transform.parent.position - b.center;
        inst.transform.position += worldOffset;
    }

    private static void BuildFallbackRifleVisual(Transform parent)
    {
        Material woodMat = MakeLitMat(new Color(0.32f, 0.20f, 0.11f), 0.25f, 0.05f);
        Material steelMat = MakeLitMat(new Color(0.20f, 0.22f, 0.25f), 0.60f, 0.75f);

        GameObject stock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stock.transform.SetParent(parent, false);
        stock.transform.localPosition = new Vector3(-0.18f, 0f, 0f);
        stock.transform.localScale = new Vector3(0.55f, 0.11f, 0.07f);
        stock.GetComponent<Renderer>().sharedMaterial = woodMat;
        Destroy(stock.GetComponent<Collider>());

        GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barrel.transform.SetParent(parent, false);
        barrel.transform.localPosition = new Vector3(0.24f, 0.03f, 0f);
        barrel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        barrel.transform.localScale = new Vector3(0.04f, 0.36f, 0.04f);
        barrel.GetComponent<Renderer>().sharedMaterial = steelMat;
        Destroy(barrel.GetComponent<Collider>());
    }

    private static void BuildSanityPillBottleVisual(Transform parent)
    {
        Material amberMat = MakeLitMat(new Color(0.68f, 0.36f, 0.08f), 0.75f, 0.05f);
        Material capWhiteMat = MakeLitMat(new Color(0.92f, 0.93f, 0.94f), 0.45f, 0.02f);
        Material labelMat = MakeLitMat(new Color(0.86f, 0.92f, 0.86f), 0.20f, 0f);
        Material crossMat = MakeLitMat(new Color(0.18f, 0.62f, 0.38f), 0.30f, 0f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.transform.SetParent(parent, false);
        body.transform.localPosition = Vector3.zero;
        body.transform.localScale = new Vector3(0.17f, 0.16f, 0.17f);
        body.GetComponent<Renderer>().sharedMaterial = amberMat;
        Destroy(body.GetComponent<Collider>());

        GameObject label = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        label.transform.SetParent(parent, false);
        label.transform.localPosition = new Vector3(0f, -0.008f, 0f);
        label.transform.localScale = new Vector3(0.176f, 0.088f, 0.176f);
        label.GetComponent<Renderer>().sharedMaterial = labelMat;
        Destroy(label.GetComponent<Collider>());

        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cap.transform.SetParent(parent, false);
        cap.transform.localPosition = new Vector3(0f, 0.175f, 0f);
        cap.transform.localScale = new Vector3(0.155f, 0.040f, 0.155f);
        cap.GetComponent<Renderer>().sharedMaterial = capWhiteMat;
        Destroy(cap.GetComponent<Collider>());

        // Small green medical cross on front of bottle
        GameObject cH = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cH.transform.SetParent(parent, false);
        cH.transform.localPosition = new Vector3(0f, -0.008f, 0.090f);
        cH.transform.localScale = new Vector3(0.072f, 0.022f, 0.010f);
        cH.GetComponent<Renderer>().sharedMaterial = crossMat;
        Destroy(cH.GetComponent<Collider>());

        GameObject cV = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cV.transform.SetParent(parent, false);
        cV.transform.localPosition = new Vector3(0f, -0.008f, 0.090f);
        cV.transform.localScale = new Vector3(0.022f, 0.072f, 0.010f);
        cV.GetComponent<Renderer>().sharedMaterial = crossMat;
        Destroy(cV.GetComponent<Collider>());
    }

    private static Material MakeLitMat(Color color, float smoothness, float metallic)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        return m;
    }

    private static void LockPlayer(BasicBehaviour player, bool locked, out bool savedBasic, out bool savedMove, out bool savedAim)
    {
        savedBasic = false;
        savedMove = false;
        savedAim = false;
        if (player == null) return;

        MoveBehaviour mb = player.GetComponent<MoveBehaviour>();
        AimBehaviourBasic ab = player.GetComponent<AimBehaviourBasic>();
        savedBasic = player.enabled;
        savedMove = mb != null && mb.enabled;
        savedAim = ab != null && ab.enabled;

        if (locked)
        {
            player.enabled = false;
            if (mb != null) mb.enabled = false;
            if (ab != null) ab.enabled = false;

            Rigidbody rb = player.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                rb.linearVelocity = Vector3.zero;
#else
                rb.velocity = Vector3.zero;
#endif
            }
            Animator anim = player.GetComponentInChildren<Animator>();
            if (anim != null && anim.isInitialized)
            {
                anim.SetFloat("Speed", 0f);
            }
        }
    }

    private static void RestorePlayer(BasicBehaviour player, bool savedBasic, bool savedMove, bool savedAim)
    {
        if (player == null) return;
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        MoveBehaviour mb = player.GetComponent<MoveBehaviour>();
        AimBehaviourBasic ab = player.GetComponent<AimBehaviourBasic>();

        if (!aboardBoat)
        {
            player.enabled = savedBasic;
            if (mb != null) mb.enabled = savedMove;
            if (ab != null) ab.enabled = savedAim;
        }
        else if (ab != null)
        {
            ab.enabled = true;
        }
    }

    private void EnsureOverlayUI()
    {
        if (canvasRoot != null) return;

        canvasRoot = new GameObject("ItemUnlockCutsceneCanvas");
        Canvas canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 95;
        CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Top cinematic letterbox bar
        GameObject topObj = new GameObject("TopLetterbox");
        topObj.transform.SetParent(canvasRoot.transform, false);
        topBar = topObj.AddComponent<RectTransform>();
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 1f);
        topBar.sizeDelta = new Vector2(0f, 0f);
        Image topImg = topObj.AddComponent<Image>();
        topImg.color = new Color(0.02f, 0.02f, 0.03f, 0.96f);
        topImg.raycastTarget = false;

        // Bottom cinematic letterbox bar
        GameObject botObj = new GameObject("BottomLetterbox");
        botObj.transform.SetParent(canvasRoot.transform, false);
        bottomBar = botObj.AddComponent<RectTransform>();
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.sizeDelta = new Vector2(0f, 0f);
        Image botImg = botObj.AddComponent<Image>();
        botImg.color = new Color(0.02f, 0.02f, 0.03f, 0.96f);
        botImg.raycastTarget = false;

        GameObject textContainer = new GameObject("TextContainer");
        textContainer.transform.SetParent(canvasRoot.transform, false);
        RectTransform tcRt = textContainer.AddComponent<RectTransform>();
        tcRt.anchorMin = Vector2.zero;
        tcRt.anchorMax = Vector2.one;
        tcRt.offsetMin = Vector2.zero;
        tcRt.offsetMax = Vector2.zero;
        textGroup = textContainer.AddComponent<CanvasGroup>();
        textGroup.alpha = 0f;
        textGroup.blocksRaycasts = false;

        badgeLabel = DeadweightUIBuilder.CreateLabel(
            textContainer.transform, "UnlockBadge", "ITEM UNLOCKED",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f),
            20f, TextAlignmentOptions.Center, 820f, new Color(0.95f, 0.80f, 0.45f), 32f);
        badgeLabel.fontStyle = FontStyles.Bold;

        titleLabel = DeadweightUIBuilder.CreateLabel(
            textContainer.transform, "UnlockTitle", "HUNTING RIFLE",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -74f),
            36f, TextAlignmentOptions.Center, 1080f, Color.white, 48f);
        titleLabel.fontStyle = FontStyles.Bold;

        storyLabel = DeadweightUIBuilder.CreateLabel(
            textContainer.transform, "UnlockStory", "",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 76f),
            22f, TextAlignmentOptions.Center, 1380f, new Color(0.90f, 0.92f, 0.95f), 96f);
        storyLabel.textWrappingMode = TextWrappingModes.Normal;

        skipHintLabel = DeadweightUIBuilder.CreateLabel(
            textContainer.transform, "SkipHint", "[Space] Skip",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-120f, 24f),
            16f, TextAlignmentOptions.Right, 200f, new Color(0.65f, 0.70f, 0.76f, 0.8f), 28f);

        canvasRoot.SetActive(false);
    }

    private void PrepareBannerText(string badge, string title, string quote)
    {
        if (badgeLabel != null) badgeLabel.text = badge;
        if (titleLabel != null) titleLabel.text = title;
        if (storyLabel != null) storyLabel.text = quote;
        if (textGroup != null) textGroup.alpha = 0f;
        SetLetterboxProgress(0f);
    }

    private void SetLetterboxProgress(float p)
    {
        float clamped = Mathf.Clamp01(p);
        if (topBar != null) topBar.sizeDelta = new Vector2(0f, 118f * clamped);
        if (bottomBar != null) bottomBar.sizeDelta = new Vector2(0f, 146f * clamped);
    }
}
