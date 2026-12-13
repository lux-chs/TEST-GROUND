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
            HotbarManager hotbar = FindAnyObjectByType<HotbarManager>();
            ItemData rodData = hotbar != null ? hotbar.FindSlotItemByType(ItemType.FishingRod) : null;
            GameObject src = rodData != null ? (rodData.worldPrefab ?? rodData.equippedPrefab) : null;
            if (src != null)
            {
                GameObject inst = Instantiate(src, root.transform);
                inst.SetActive(true);
                StripPhysicsAndScripts(inst);
                EnsureTexturedFishingRodFinish(inst);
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
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.PillBottleRattle, 0.96f, 0.03f, 0.03f);
                audio.PlayUi(DeadweightAudioManager.UiSfxId.Achievement, 0.78f);
                break;
            case ShowcasePropKind.FishingRod:
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.SpotlightUpgradeHum, 0.55f, 0.03f, 0.03f);
                audio.PlaySfx2D(DeadweightAudioManager.SfxId.RareCatchChime, 0.90f, 0.02f, 0.03f);
                break;
        }
    }

    private static Texture2D cachedCarbonRodTex;
    private static Texture2D cachedCorkGripTex;
    private static Texture2D cachedBrushedBrassTex;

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
                bool diagA = ((x / 4 + y / 4) & 1) == 0;
                float weave = diagA ? 0.24f : 0.14f;
                float sheen = ((x + y) % 8 == 0) ? 0.06f : 0f;
                // Subtle gold-copper wrap accent stripe every 64px
                bool accentBand = (y % 64) >= 58 && (y % 64) <= 61;
                Color c = accentBand
                    ? new Color(0.76f, 0.56f, 0.24f, 1f)
                    : new Color(weave + sheen * 0.7f, weave + 0.02f + sheen, weave + 0.05f + sheen * 1.2f, 1f);
                cachedCarbonRodTex.SetPixel(x, y, c);
            }
        }
        cachedCarbonRodTex.Apply();
        return cachedCarbonRodTex;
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
            bool ringSeam = (y % 22) == 0;
            for (int x = 0; x < size; x++)
            {
                float grain = (float)rng.NextDouble() * 0.14f - 0.07f;
                float pore = rng.NextDouble() < 0.06 ? -0.16f : 0f;
                float seam = ringSeam ? -0.14f : 0f;
                float r = Mathf.Clamp01(0.68f + grain + pore + seam);
                float g = Mathf.Clamp01(0.49f + grain * 0.8f + pore + seam);
                float b = Mathf.Clamp01(0.30f + grain * 0.6f + pore + seam);
                cachedCorkGripTex.SetPixel(x, y, new Color(r, g, b, 1f));
            }
        }
        cachedCorkGripTex.Apply();
        return cachedCorkGripTex;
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
                    Mathf.Clamp01(0.84f + streak + micro),
                    Mathf.Clamp01(0.66f + streak * 0.9f + micro),
                    Mathf.Clamp01(0.30f + streak * 0.6f),
                    1f);
                cachedBrushedBrassTex.SetPixel(x, y, c);
            }
        }
        cachedBrushedBrassTex.Apply();
        return cachedBrushedBrassTex;
    }

    private static Material MakeTexturedRodMat(Texture2D tex, Color tint, float smoothness, float metallic, Vector2 tiling)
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
        return m;
    }

    /// <summary>
    /// Textures the upgraded fishing rod showcase mesh with woven carbon-graphite, ringed cork handle,
    /// and brushed brass reel/eyelets so the upgrade cutscene looks richly detailed instead of flat clay.
    /// </summary>
    private static void EnsureTexturedFishingRodFinish(GameObject go)
    {
        Material carbonMat = MakeTexturedRodMat(GetOrCreateCarbonRodTexture(), new Color(0.82f, 0.88f, 0.95f), 0.72f, 0.45f, new Vector2(2f, 6f));
        Material corkMat = MakeTexturedRodMat(GetOrCreateCorkGripTexture(), Color.white, 0.24f, 0.04f, new Vector2(2f, 3f));
        Material brassMat = MakeTexturedRodMat(GetOrCreateBrushedBrassTexture(), Color.white, 0.80f, 0.86f, new Vector2(2f, 2f));
        Material chromeMat = MakeLitMat(new Color(0.78f, 0.82f, 0.86f), 0.88f, 0.92f);

        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
        {
            Renderer r = renderers[rIdx];
            if (r == null) continue;
            string n = r.gameObject.name.ToLowerInvariant();
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                bool hasTex = src != null && (src.mainTexture != null || (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null));
                if (hasTex) continue;

                string matName = src != null ? src.name.ToLowerInvariant() : "";
                if (n.Contains("handle") || n.Contains("grip") || n.Contains("cork") || matName.Contains("wood") || matName.Contains("cork"))
                {
                    mats[i] = corkMat;
                }
                else if (n.Contains("reel") || n.Contains("spool") || n.Contains("crank") || n.Contains("gold") || n.Contains("brass") || matName.Contains("reel"))
                {
                    mats[i] = brassMat;
                }
                else if (n.Contains("ring") || n.Contains("guide") || n.Contains("eye") || n.Contains("hook") || n.Contains("metal"))
                {
                    mats[i] = chromeMat;
                }
                else
                {
                    mats[i] = carbonMat;
                }
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static void BuildTexturedShowcaseRodVisual(Transform parent)
    {
        Material carbonMat = MakeTexturedRodMat(GetOrCreateCarbonRodTexture(), new Color(0.84f, 0.90f, 0.96f), 0.72f, 0.48f, new Vector2(2f, 8f));
        Material corkMat = MakeTexturedRodMat(GetOrCreateCorkGripTexture(), Color.white, 0.24f, 0.04f, new Vector2(2f, 3f));
        Material brassMat = MakeTexturedRodMat(GetOrCreateBrushedBrassTexture(), Color.white, 0.82f, 0.88f, new Vector2(2f, 2f));
        Material chromeMat = MakeLitMat(new Color(0.82f, 0.86f, 0.90f), 0.88f, 0.92f);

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
        reelSeat.GetComponent<Renderer>().sharedMaterial = brassMat;

        float[] guideY = { -0.02f, 0.18f, 0.36f, 0.54f };
        for (int i = 0; i < guideY.Length; i++)
        {
            GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(guide.GetComponent<Collider>());
            guide.transform.SetParent(holder.transform, false);
            float sz = Mathf.Lerp(0.036f, 0.020f, i / (float)(guideY.Length - 1));
            guide.transform.localPosition = new Vector3(sz * 0.72f, guideY[i], 0f);
            guide.transform.localScale = new Vector3(sz, 0.008f, sz);
            guide.GetComponent<Renderer>().sharedMaterial = chromeMat;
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
