using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class FishingZone : MonoBehaviour
{
    public enum FishingState
    {
        Idle,
        WaitingForBite,
        BiteActive,
        Reeling
    }

    [Header("References")]
    public HotbarManager hotbar;
    public InsanityManager insanityManager;
    [Tooltip("Where the bobber lands on the water. Uses an offset in front of this object if left empty.")]
    public Transform waterTargetPoint;
    public GameObject bobberPrefab;

    [Header("Normal Fishing Timing")]
    public float minBiteDelay = 2.25f;
    public float maxBiteDelay = 4.5f;
    public float biteWindowDuration = 2.5f;
    public int reelTapsRequired = 4;
    public float castCooldown = 0.5f;

    [Header("Peak Insanity Boss Struggle Settings")]
    public int bossReelTapsRequired = 12;
    public float bossStruggleDecayRate = 1.0f;
    public float bossBiteDelay = 2.0f;

    [Header("Visuals & Audio (Optional)")]
    public Color fishingLineColor = new Color(0.85f, 0.85f, 0.85f, 0.85f);
    public AudioSource audioSource;
    public AudioClip castClip;
    public AudioClip splashBiteClip;
    public AudioClip reelSuccessClip;

    private bool playerInZone;
    private Transform playerTransform;
    private FishingState state = FishingState.Idle;
    private float nextAllowedCastTime;
    private float reelProgress;
    private bool isBossStruggle;
    private InsanityManager.CatchEntry hookedEntry;
    private float hookedWeightKg;
    private int currentTargetTaps = 1;
    private float currentDecayRate;
    private float biteDelayMultiplier = 1f;
    private float reelPowerPerTap = 1f;
    private float decayMultiplier = 1f;
    private Coroutine fishingCoroutine;
    private GameObject activeBobber;
    private LineRenderer activeLine;

    public FishingState CurrentState => state;
    public bool IsFishing => state != FishingState.Idle;

    void Awake()
    {
        ApplyDifficultyBaseline();
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void Start()
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarManager>();
        if (insanityManager == null) insanityManager = InsanityManager.Instance != null ? InsanityManager.Instance : FindAnyObjectByType<InsanityManager>();
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;

        if (insanityManager != null && (insanityManager.IsBossActive || insanityManager.IsBossDefeated))
        {
            if (IsFishing) CancelFishing();
            if (playerInZone && insanityManager.IsBossActive)
            {
                DeadweightHUD.Instance?.ShowPrompt("Swap to Rifle [2] and defeat the creature from the lake!");
            }
            return;
        }

        if (!playerInZone)
        {
            if (IsFishing) CancelFishing();
            return;
        }

        bool hasRod = hotbar != null && hotbar.HasItemTypeEquipped(ItemType.FishingRod);

        if (!hasRod)
        {
            if (IsFishing) CancelFishing();
            DeadweightHUD.Instance?.ShowPrompt("Equip Fishing Rod [1] to fish at the dock");
            return;
        }

        UpdateLineVisual();

        bool actionPressed = Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0);
        bool bossReady = insanityManager != null && insanityManager.IsBossCatchReady;

        switch (state)
        {
            case FishingState.Idle:
                string idleMsg = bossReady
                    ? "Something huge is beneath the dock! Press [E] or [Left Click] to cast"
                    : "Press [E] or [Left Click] to cast fishing line";
                DeadweightHUD.Instance?.ShowPrompt(idleMsg);
                if (actionPressed && Time.time >= nextAllowedCastTime)
                {
                    StartCast(bossReady);
                }
                break;

            case FishingState.WaitingForBite:
                DeadweightHUD.Instance?.ShowPrompt(isBossStruggle ? "The water churns violently..." : "Waiting for a bite...");
                break;

            case FishingState.BiteActive:
                if (isBossStruggle)
                {
                    DeadweightHUD.Instance?.ShowPrompt("IT'S MASSIVE! Press [E] or [Left Click] to hold on!");
                }
                else
                {
                    string weightTag = hookedWeightKg >= 7.5f ? "HEAVY" : hookedWeightKg >= 3.0f ? "SOLID" : "LIGHT";
                    DeadweightHUD.Instance?.ShowPrompt($"{weightTag} BITE (~{hookedWeightKg:0.0} kg)! Press [E] or [Left Click] to reel!");
                }
                if (actionPressed)
                {
                    BeginReeling();
                }
                break;

            case FishingState.Reeling:
                int targetTaps = isBossStruggle ? Mathf.Max(4, bossReelTapsRequired) : Mathf.Max(1, currentTargetTaps);
                float decay = isBossStruggle ? bossStruggleDecayRate : currentDecayRate;

                if (decay > 0f)
                {
                    // Heavier fish fight back—reel progress slowly slips if player pauses
                    reelProgress = Mathf.Max(0.2f, reelProgress - decay * decayMultiplier * Time.deltaTime);
                }

                if (isBossStruggle || hookedWeightKg >= 5.0f)
                {
                    if (activeBobber != null)
                    {
                        float shakeScale = isBossStruggle ? 0.25f : Mathf.Lerp(0.06f, 0.18f, Mathf.InverseLerp(5f, 14f, hookedWeightKg));
                        Vector3 shake = new Vector3(Mathf.Sin(Time.time * 28f), 0f, Mathf.Cos(Time.time * 24f)) * shakeScale;
                        activeBobber.transform.position = GetWaterTargetPosition() + shake;
                    }
                }

                if (isBossStruggle)
                {
                    DeadweightHUD.Instance?.ShowPrompt("STRUGGLING! Mash [E] or [Left Click] to pull it out!");
                }
                else
                {
                    string pullLabel = hookedWeightKg >= 7.5f ? $"HEAVY CATCH (~{hookedWeightKg:0.0} kg)! Mash" : "Reeling in! Tap";
                    DeadweightHUD.Instance?.ShowPrompt($"{pullLabel} [E] or [Left Click] ({Mathf.FloorToInt(reelProgress)}/{targetTaps})");
                }

                if (actionPressed)
                {
                    reelProgress += reelPowerPerTap;
                }

                DeadweightHUD.Instance?.SetFishingProgress(reelProgress / targetTaps);

                if (reelProgress >= targetTaps)
                {
                    CompleteCatch();
                }
                break;
        }
    }

    private void StartCast(bool bossEncounter)
    {
        if (fishingCoroutine != null) StopCoroutine(fishingCoroutine);
        isBossStruggle = bossEncounter;
        state = FishingState.WaitingForBite;
        reelProgress = 0f;
        SpawnBobberAndLine();
        PlayClip(castClip);
        fishingCoroutine = StartCoroutine(FishingRoutine());
    }

    private IEnumerator FishingRoutine()
    {
        float waitTime = isBossStruggle ? bossBiteDelay : Random.Range(minBiteDelay, maxBiteDelay) * biteDelayMultiplier;
        yield return new WaitForSeconds(waitTime);

        if (state != FishingState.WaitingForBite) yield break;

        RollHookedFishDifficulty();
        state = FishingState.BiteActive;
        PlayClip(splashBiteClip);

        float window = isBossStruggle ? biteWindowDuration * 1.4f : biteWindowDuration;
        float timer = 0f;
        Vector3 basePos = activeBobber != null ? activeBobber.transform.position : GetWaterTargetPosition();
        while (state == FishingState.BiteActive && timer < window)
        {
            timer += Time.deltaTime;
            if (activeBobber != null)
            {
                float amp = isBossStruggle ? 0.35f : 0.18f;
                activeBobber.transform.position = basePos + Vector3.down * Mathf.Abs(Mathf.Sin(timer * 15f)) * amp;
            }
            yield return null;
        }

        if (state == FishingState.BiteActive)
        {
            DeadweightHUD.Instance?.ShowNotification(isBossStruggle ? "It tore free! Cast again..." : "The line went slack...", 2.2f);
            CancelFishing();
        }
    }

    private void RollHookedFishDifficulty()
    {
        if (isBossStruggle)
        {
            hookedEntry = null;
            hookedWeightKg = 45f;
            currentTargetTaps = Mathf.Max(4, bossReelTapsRequired);
            currentDecayRate = bossStruggleDecayRate;
            return;
        }

        if (insanityManager != null)
        {
            insanityManager.RollNextCatch(out hookedEntry, out hookedWeightKg);
        }
        else
        {
            hookedEntry = null;
            hookedWeightKg = Random.Range(1.0f, 12.0f);
        }

        // Heavier fish need more taps and lose progress faster while the player pauses.
        if (hookedWeightKg < 3.0f)
        {
            currentTargetTaps = Mathf.Max(2, reelTapsRequired);
            currentDecayRate = 0.18f;
        }
        else if (hookedWeightKg < 7.5f)
        {
            currentTargetTaps = reelTapsRequired + (hookedWeightKg < 5.0f ? 1 : 2);
            currentDecayRate = 0.45f;
        }
        else
        {
            currentTargetTaps = Mathf.Clamp(Mathf.RoundToInt(4f + hookedWeightKg / 3.0f), 7, 9);
            currentDecayRate = Mathf.Lerp(0.70f, 0.95f, Mathf.InverseLerp(7.5f, 14.0f, hookedWeightKg));
        }
    }

    public void ApplyRodUpgrade(int tier)
    {
        switch (tier)
        {
            case 1:
                biteDelayMultiplier = 0.75f;
                reelPowerPerTap = 2f;
                decayMultiplier = 1f;
                break;
            case 2:
                biteDelayMultiplier = 0.55f;
                reelPowerPerTap = 3f;
                decayMultiplier = 0.5f;
                break;
            default:
                biteDelayMultiplier = 1f;
                reelPowerPerTap = 1f;
                decayMultiplier = 1f;
                break;
        }
    }

    public void ApplyDifficultyBaseline()
    {
        minBiteDelay = Mathf.Max(minBiteDelay, 2.25f);
        maxBiteDelay = Mathf.Max(Mathf.Max(maxBiteDelay, minBiteDelay), 4.5f);
        biteWindowDuration = Mathf.Clamp(biteWindowDuration, 1.5f, 2.5f);
        reelTapsRequired = Mathf.Max(reelTapsRequired, 4);
        bossReelTapsRequired = Mathf.Max(bossReelTapsRequired, 12);
        bossStruggleDecayRate = Mathf.Max(bossStruggleDecayRate, 1f);
    }

    private void BeginReeling()
    {
        state = FishingState.Reeling;
        reelProgress = reelPowerPerTap;
        int targetTaps = isBossStruggle ? Mathf.Max(4, bossReelTapsRequired) : Mathf.Max(1, currentTargetTaps);
        DeadweightHUD.Instance?.SetFishingProgress(reelProgress / targetTaps);

        if (reelProgress >= targetTaps)
        {
            CompleteCatch();
        }
    }

    private void CompleteCatch()
    {
        PlayClip(reelSuccessClip);
        Vector3 catchPos = activeBobber != null ? activeBobber.transform.position : GetWaterTargetPosition();
        bool wasBoss = isBossStruggle;
        InsanityManager.CatchEntry caughtEntry = hookedEntry;
        float caughtWeight = hookedWeightKg;

        CleanupVisuals();
        state = FishingState.Idle;
        isBossStruggle = false;
        hookedEntry = null;
        hookedWeightKg = 0f;
        nextAllowedCastTime = Time.time + castCooldown;
        DeadweightHUD.Instance?.HideFishingProgress();
        DeadweightHUD.Instance?.HidePrompt();

        if (insanityManager != null)
        {
            if (wasBoss)
            {
                insanityManager.SpawnBossFromCatch(catchPos, playerTransform);
            }
            else
            {
                insanityManager.RegisterCatch(catchPos, caughtEntry, caughtWeight);
            }
        }
        else
        {
            DeadweightHUD.Instance?.ShowNotification($"Reeled in a {caughtWeight:0.0} kg catch from the dark water...", 2.5f);
        }
    }

    public void CancelFishing()
    {
        if (fishingCoroutine != null)
        {
            StopCoroutine(fishingCoroutine);
            fishingCoroutine = null;
        }

        CleanupVisuals();
        state = FishingState.Idle;
        isBossStruggle = false;
        hookedEntry = null;
        hookedWeightKg = 0f;
        currentDecayRate = 0f;
        reelProgress = 0f;
        nextAllowedCastTime = Time.time + 0.25f;
        DeadweightHUD.Instance?.HideFishingProgress();
    }

    private void SpawnBobberAndLine()
    {
        CleanupVisuals();

        Vector3 targetPos = GetWaterTargetPosition();
        if (bobberPrefab != null)
        {
            activeBobber = Instantiate(bobberPrefab, targetPos, Quaternion.identity);
        }
        else
        {
            activeBobber = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            activeBobber.name = "FishingBobber_Runtime";
            Destroy(activeBobber.GetComponent<Collider>());
            activeBobber.transform.position = targetPos;
            activeBobber.transform.localScale = Vector3.one * (isBossStruggle ? 0.28f : 0.18f);
            Renderer r = activeBobber.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.85f, 0.15f, 0.15f);
        }

        GameObject lineObj = new GameObject("FishingLine_Runtime");
        activeLine = lineObj.AddComponent<LineRenderer>();
        activeLine.positionCount = 2;
        activeLine.startWidth = 0.015f;
        activeLine.endWidth = 0.01f;
        activeLine.material = new Material(Shader.Find("Sprites/Default"));
        activeLine.startColor = fishingLineColor;
        activeLine.endColor = fishingLineColor;
        UpdateLineVisual();
    }

    private void UpdateLineVisual()
    {
        if (activeLine == null || activeBobber == null) return;

        Vector3 startPos = GetRodTipPosition();
        activeLine.SetPosition(0, startPos);
        activeLine.SetPosition(1, activeBobber.transform.position);
    }

    private Vector3 GetRodTipPosition()
    {
        if (hotbar != null && hotbar.CurrentEquippedInstance != null)
        {
            Transform tip = hotbar.CurrentEquippedInstance.transform.Find("RodTip");
            if (tip != null) return tip.position;
            return hotbar.CurrentEquippedInstance.transform.position + hotbar.CurrentEquippedInstance.transform.up * 0.8f;
        }

        if (playerTransform != null)
        {
            return playerTransform.position + Vector3.up * 1.4f + playerTransform.forward * 0.7f;
        }

        return transform.position + Vector3.up * 1.5f;
    }

    private Vector3 GetWaterTargetPosition()
    {
        if (waterTargetPoint != null) return waterTargetPoint.position;
        return transform.position + transform.forward * 4.5f + Vector3.down * 0.4f;
    }

    private void CleanupVisuals()
    {
        if (activeBobber != null)
        {
            Destroy(activeBobber);
            activeBobber = null;
        }

        if (activeLine != null)
        {
            Destroy(activeLine.gameObject);
            activeLine = null;
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        playerInZone = true;
        playerTransform = other.GetComponentInParent<BasicBehaviour>()?.transform ?? other.transform;
    }

    void OnTriggerExit(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        playerInZone = false;
        playerTransform = null;
        CancelFishing();
        DeadweightHUD.Instance?.HidePrompt();
    }

    private bool IsPlayerCollider(Collider other)
    {
        return other.CompareTag("Player") || other.GetComponentInParent<BasicBehaviour>() != null;
    }
}
