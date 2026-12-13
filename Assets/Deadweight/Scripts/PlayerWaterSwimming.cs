using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Full water physics, swimming/treading-water animations, pier/shore exit,
/// and deep-water buoy drowning controller for the player.
/// </summary>
public class PlayerWaterSwimming : MonoBehaviour
{
    public static bool IsPlayerSwimming { get; private set; }
    public static bool IsDrownUiVisible { get; private set; }

    [Header("Water & Buoyancy")]
    [SerializeField] private float submergeOffsetFromWater = 1.18f;
    [SerializeField] private float swimSpeed = 2.85f;
    [SerializeField] private float fastSwimSpeed = 4.15f;
    [SerializeField] private float swimAcceleration = 6.5f;
    [SerializeField] private float swimTurnSpeed = 7.0f;
    [SerializeField] private float buoyancyStrength = 9.5f;

    [Header("Buoy Drowning")]
    [SerializeField] private float buoyWarningMargin = 7.0f;
    [SerializeField] private float drownDurationSeconds = 3.6f;
    [SerializeField] private float deepUndertowPull = 0.85f;

    private BasicBehaviour basicBehaviour;
    private MoveBehaviour moveBehaviour;
    private AimBehaviourBasic aimBehaviour;
    private FishingController fishingController;
    private PlayerHealth playerHealth;
    private Rigidbody rb;
    private Animator animator;
    private Collider dockCollider;
    private Collider lighthouseDockCollider;

    private bool isSwimming;
    private bool isDrowning;
    private bool warnedNearBuoy;
    private bool showingPierClimbPrompt;
    private float breathNormalized = 1f;
    private float swimReentryCooldown;
    private Vector3 swimVelocity;

    // Animated water ripples around the swimmer
    private LineRenderer rippleRing;
    private Material rippleMaterial;
    private float rippleTimer;
    private float rippleDuration = 1.0f;
    private float rippleMaxRadius = 1.05f;

    // PSX-styled Breath / Drowning HUD bar (only visible when past the buoy)
    private GameObject drownPanelRoot;
    private TextMeshProUGUI drownHeaderText;
    private Image drownFillImage;
    private Image underwaterOverlay;

    public bool IsSwimming => isSwimming;
    public bool IsDrowning => isDrowning;

    public void ForceExitSwimmingForRespawn()
    {
        if (isSwimming)
        {
            ExitSwimming(restoreGroundControls: true);
        }
        isDrowning = false;
        HideDrownUI();
        swimReentryCooldown = 1.0f;
    }

    private void Awake()
    {
        basicBehaviour = GetComponent<BasicBehaviour>();
        moveBehaviour = GetComponent<MoveBehaviour>();
        aimBehaviour = GetComponent<AimBehaviourBasic>();
        fishingController = GetComponent<FishingController>();
        playerHealth = GetComponent<PlayerHealth>();
        rb = GetComponent<Rigidbody>();
        animator = GetComponentInChildren<Animator>();

        CreateRippleRing();
    }

    private void OnDestroy()
    {
        if (isSwimming) IsPlayerSwimming = false;
        IsDrownUiVisible = false;
        if (rippleRing != null) Destroy(rippleRing.gameObject);
        if (rippleMaterial != null) Destroy(rippleMaterial);
        if (drownPanelRoot != null) Destroy(drownPanelRoot);
        if (underwaterOverlay != null) Destroy(underwaterOverlay.gameObject);
    }

    private void Update()
    {
        if (swimReentryCooldown > 0f)
        {
            swimReentryCooldown -= Time.deltaTime;
        }

        // Guarantee water stays non-walkable trigger-only
        if (Time.frameCount == 2)
        {
            BlackwaterWaterPhysics.EnforceNonWalkableWaterColliders();
            CacheDockCollider();
        }

        // If player boards the boat or enters bed sequence, immediately leave swimming mode
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool inBed = InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive;
        if (aboardBoat || inBed || (playerHealth != null && playerHealth.IsDead))
        {
            if (isSwimming)
            {
                ExitSwimming(restoreGroundControls: !aboardBoat && !inBed);
            }
            HideDrownUI();
            return;
        }

        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            UpdateRippleRing();
            return;
        }

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position);

        if (!isSwimming)
        {
            if (swimReentryCooldown <= 0f && ShouldEnterWater(waveY))
            {
                EnterSwimming(waveY);
            }
        }
        else
        {
            HandleSwimmingUpdate(waveY);
        }

        UpdateRippleRing();
    }

    private void FixedUpdate()
    {
        if (!isSwimming || rb == null) return;
        if (BlackwaterInputGuard.IsUiBlockingGameplay) return;

        float dt = Time.fixedDeltaTime;
        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position, Time.fixedTime);

        bool botDriving = basicBehaviour != null && basicBehaviour.IsBotInputActive;
        float h = botDriving ? basicBehaviour.GetH : Input.GetAxis("Horizontal");
        float v = botDriving ? basicBehaviour.GetV : Input.GetAxis("Vertical");
        Vector2 input = new Vector2(h, v);
        if (input.sqrMagnitude > 1f) input.Normalize();

        Vector3 moveDir = Vector3.zero;
        Camera cam = Camera.main;
        if (input.sqrMagnitude > 0.01f)
        {
            Vector3 camFwd = cam != null ? cam.transform.forward : transform.forward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude < 0.001f) camFwd = Vector3.forward;
            camFwd.Normalize();

            Vector3 camRight = cam != null ? cam.transform.right : transform.right;
            camRight.y = 0f;
            if (camRight.sqrMagnitude < 0.001f) camRight = Vector3.right;
            camRight.Normalize();

            moveDir = (camFwd * input.y + camRight * input.x).normalized;
        }

        bool sprintSwim = botDriving
            ? basicBehaviour.BotWantsSprint
            : (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        float maxSpeed = sprintSwim ? fastSwimSpeed : swimSpeed;
        if (isDrowning) maxSpeed *= Mathf.Lerp(0.32f, 0.72f, breathNormalized);

        Vector3 targetVel = moveDir * (input.magnitude * maxSpeed);

        // Undertow pulls seaward when past the buoy
        if (isDrowning)
        {
            targetVel += Vector3.forward * deepUndertowPull;
        }

        swimVelocity = Vector3.Lerp(swimVelocity, targetVel, 1f - Mathf.Exp(-swimAcceleration * dt));

        // Buoyant vertical spring keeping head/shoulders above water (sinking smoothly as breath runs out)
        float sinkExtra = isDrowning ? (1f - breathNormalized) * 1.15f : 0f;
        float targetY = waveY - submergeOffsetFromWater - sinkExtra;
        Vector3 pos = rb.position + new Vector3(swimVelocity.x, 0f, swimVelocity.z) * dt;
        pos.y = Mathf.Lerp(pos.y, targetY, 1f - Mathf.Exp(-buoyancyStrength * dt));

        // Clamp within expanded sea bounds
        pos.x = Mathf.Clamp(pos.x, -110f, 110f);
        pos.z = Mathf.Clamp(pos.z, -240f, 220f);

        rb.MovePosition(pos);
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (moveDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, 1f - Mathf.Exp(-swimTurnSpeed * dt)));
            basicBehaviour?.SetLastDirection(moveDir);
        }

        // Drive TreadingWater vs Swimming animation smoothly
        if (animator != null)
        {
            float normalizedSwimSpeed = Mathf.Clamp01(swimVelocity.magnitude / Mathf.Max(0.1f, swimSpeed));
            SetAnimBool("IsSwimming", true);
            SetAnimFloat("SwimSpeed", normalizedSwimSpeed);
            SetAnimFloat("Speed", 0f);
            SetAnimBool("Grounded", false);
        }
    }

    private bool ShouldEnterWater(float waveY)
    {
        // Only enter sea water past the shoreline (never inside the underground basement!)
        if (transform.position.z < BlackwaterWaterPhysics.ShorelineZ - 0.15f) return false;
        if (transform.position.y < -4.0f) return false;

        // If standing solidly on the wooden dock or above a solid dry surface above water, do not swim
        if (HasSolidDrySupportUnderFeet(waveY)) return false;

        // Feet dropped into the water surface!
        return transform.position.y <= waveY + 0.08f;
    }

    private bool HasSolidDrySupportUnderFeet(float waveY)
    {
        int waterLayer = LayerMask.NameToLayer("Water");
        Vector3 origin = transform.position + Vector3.up * 0.45f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 0.72f, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (waterLayer >= 0 && h.collider.gameObject.layer == waterLayer) continue;
            if (h.collider.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (h.point.y > waveY + 0.02f) return true;
        }
        return false;
    }

    private void EnterSwimming(float waveY)
    {
        isSwimming = true;
        IsPlayerSwimming = true;
        isDrowning = false;
        warnedNearBuoy = false;
        breathNormalized = 1f;
        swimVelocity = Vector3.zero;

        if (basicBehaviour != null) basicBehaviour.enabled = false;
        if (moveBehaviour != null) moveBehaviour.enabled = false;
        if (aimBehaviour != null) aimBehaviour.enabled = false;

        if (rb != null)
        {
            rb.useGravity = false;
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            Vector3 p = rb.position;
            p.y = Mathf.Min(p.y, waveY - submergeOffsetFromWater * 0.75f);
            rb.position = p;
        }

        SetAnimBool("IsSwimming", true);
        SetAnimFloat("SwimSpeed", 0f);
        TriggerRipple(1.35f, 0.75f);
        DeadweightHUD.Instance?.ShowNotification("Entered the water! [WASD] Swim  |  [Shift] Fast Swim  |  Stay inside the red buoy!", 3.2f);
    }

    private void ExitSwimming(bool restoreGroundControls)
    {
        isSwimming = false;
        IsPlayerSwimming = false;
        isDrowning = false;
        warnedNearBuoy = false;
        breathNormalized = 1f;
        swimVelocity = Vector3.zero;
        swimReentryCooldown = 0.45f;

        if (showingPierClimbPrompt)
        {
            DeadweightHUD.Instance?.HidePrompt();
            showingPierClimbPrompt = false;
        }

        HideDrownUI();
        if (rippleRing != null) rippleRing.enabled = false;

        SetAnimBool("IsSwimming", false);
        SetAnimFloat("SwimSpeed", 0f);

        if (restoreGroundControls)
        {
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
            }
            if (basicBehaviour != null) basicBehaviour.enabled = true;
            if (moveBehaviour != null) moveBehaviour.enabled = true;
            if (aimBehaviour != null) aimBehaviour.enabled = true;
        }
    }

    private void HandleSwimmingUpdate(float waveY)
    {
        // 1. Auto-step back onto dry shoreline when swimming onto the beach (z <= ShorelineZ)
        if (transform.position.z <= BlackwaterWaterPhysics.ShorelineZ - 0.05f)
        {
            Vector3 exitPos = new Vector3(transform.position.x, 0.12f, BlackwaterWaterPhysics.ShorelineZ - 0.65f);
            if (Physics.Raycast(exitPos + Vector3.up * 2.0f, Vector3.down, out RaycastHit landHit, 4.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                exitPos.y = landHit.point.y + 0.05f;
            }
            transform.position = exitPos;
            if (rb != null) rb.position = exitPos;
            ExitSwimming(restoreGroundControls: true);
            return;
        }

        // 1b. Auto-step back onto Lighthouse Island plateau if swimming onto its shore
        Vector2 playerXZ = new Vector2(transform.position.x, transform.position.z);
        Vector2 lhCenterXZ = new Vector2(BlackwaterTownBuilder.LighthouseIslandCenter.x, BlackwaterTownBuilder.LighthouseIslandCenter.z);
        if (Vector2.Distance(playerXZ, lhCenterXZ) <= 10.6f)
        {
            Vector3 exitPos = new Vector3(transform.position.x, BlackwaterTownBuilder.LighthouseIslandSurfaceY + 0.08f, transform.position.z);
            if (Physics.Raycast(exitPos + Vector3.up * 2.5f, Vector3.down, out RaycastHit islandHit, 4.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                exitPos.y = Mathf.Max(BlackwaterTownBuilder.LighthouseIslandSurfaceY + 0.06f, islandHit.point.y + 0.05f);
            }
            transform.position = exitPos;
            if (rb != null) rb.position = exitPos;
            ExitSwimming(restoreGroundControls: true);
            return;
        }

        // 2. Climb back onto Wooden Pier or Lighthouse Island Dock if swimming alongside either
        CacheDockCollider();
        Collider climbTarget = null;
        Vector3 closestDockPt = Vector3.zero;
        string climbDockLabel = "Wooden Pier";
        float bestDockDist = float.MaxValue;

        if (dockCollider != null)
        {
            Vector3 closest = dockCollider.ClosestPoint(new Vector3(transform.position.x, dockCollider.bounds.center.y, transform.position.z));
            float d = Vector2.Distance(playerXZ, new Vector2(closest.x, closest.z));
            if (d < bestDockDist)
            {
                bestDockDist = d;
                climbTarget = dockCollider;
                closestDockPt = closest;
                climbDockLabel = "Wooden Pier";
            }
        }
        if (lighthouseDockCollider != null)
        {
            Vector3 closest = lighthouseDockCollider.ClosestPoint(new Vector3(transform.position.x, lighthouseDockCollider.bounds.center.y, transform.position.z));
            float d = Vector2.Distance(playerXZ, new Vector2(closest.x, closest.z));
            if (d < bestDockDist)
            {
                bestDockDist = d;
                climbTarget = lighthouseDockCollider;
                closestDockPt = closest;
                climbDockLabel = "Lighthouse Dock";
            }
        }

        if (climbTarget != null && bestDockDist <= 1.65f)
        {
            DeadweightHUD.Instance?.ShowPrompt($"{climbDockLabel}  —  [Space] Climb onto Dock");
            showingPierClimbPrompt = true;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                Bounds db = climbTarget.bounds;
                Vector3 climbPos = new Vector3(
                    Mathf.Clamp(closestDockPt.x, db.min.x + 0.55f, db.max.x - 0.55f),
                    db.max.y + 0.08f,
                    Mathf.Clamp(closestDockPt.z, db.min.z + 0.55f, db.max.z - 0.55f));
                transform.position = climbPos;
                if (rb != null) rb.position = climbPos;
                ExitSwimming(restoreGroundControls: true);
                return;
            }
        }
        else if (showingPierClimbPrompt)
        {
            DeadweightHUD.Instance?.HidePrompt();
            showingPierClimbPrompt = false;
        }

        // 3. Deep-Water Buoy Drowning Check (Lighthouse Island coastal shallows are safe)
        float buoyZ = BlackwaterWaterPhysics.GetDeepWaterBuoyZ();
        bool inLighthouseShallows = IsInLighthouseSafeWater(transform.position);
        if (transform.position.z > buoyZ && !inLighthouseShallows)
        {
            isDrowning = true;
            breathNormalized = Mathf.Max(0f, breathNormalized - (Time.deltaTime / Mathf.Max(0.5f, drownDurationSeconds)));
            ShowDrownUI(breathNormalized);

            if (breathNormalized <= 0f)
            {
                TriggerDrowningDeath();
                return;
            }
        }
        else
        {
            isDrowning = false;
            if (!inLighthouseShallows && transform.position.z > buoyZ - buoyWarningMargin)
            {
                if (!warnedNearBuoy)
                {
                    warnedNearBuoy = true;
                    DeadweightHUD.Instance?.ShowNotification("WARNING — Deep currents past the red buoy! Turn back or you will drown!", 3.2f);
                }
            }
            else
            {
                warnedNearBuoy = false;
            }

            if (breathNormalized < 1f)
            {
                breathNormalized = Mathf.Min(1f, breathNormalized + Time.deltaTime * 0.45f);
                if (breathNormalized < 0.99f) ShowDrownUI(breathNormalized);
                else HideDrownUI();
            }
            else
            {
                HideDrownUI();
            }
        }

        // 4. Periodic swim wake ripples
        float speedNow = swimVelocity.magnitude;
        if (rippleTimer >= rippleDuration * (speedNow > 0.4f ? 0.55f : 0.95f))
        {
            TriggerRipple(speedNow > 0.4f ? 1.25f : 0.85f, speedNow > 0.4f ? 0.65f : 1.05f);
        }
    }

    private void TriggerDrowningDeath()
    {
        isDrowning = false;
        HideDrownUI();
        ExitSwimming(restoreGroundControls: false);

        if (playerHealth != null)
        {
            playerHealth.KillByDrowning("Dragged beneath the black water past the harbor buoy.");
        }
        else
        {
            GameFlowManager.Instance?.TriggerGameOver("Dragged beneath the black water past the harbor buoy.");
        }
    }

    private static bool IsInLighthouseSafeWater(Vector3 worldPos)
    {
        Vector2 p = new Vector2(worldPos.x, worldPos.z);
        Vector2 islandCenter = new Vector2(BlackwaterTownBuilder.LighthouseIslandCenter.x, BlackwaterTownBuilder.LighthouseIslandCenter.z);
        if (Vector2.Distance(p, islandCenter) <= 28f) return true;

        Vector3 dockCenter = BlackwaterTownBuilder.GetLiveLighthouseDockCenter();
        if (Vector2.Distance(p, new Vector2(dockCenter.x, dockCenter.z)) <= 16f) return true;
        return false;
    }

    private void CacheDockCollider()
    {
        if (dockCollider == null)
        {
            GameObject dock = GameObject.Find("Dock_FishingZone_Placeholder");
            if (dock != null)
            {
                dockCollider = dock.GetComponent<Collider>();
            }
        }
        if (lighthouseDockCollider == null)
        {
            GameObject lhDock = GameObject.Find("LighthouseIsland_Dock");
            if (lhDock != null)
            {
                Transform deckTf = lhDock.transform.Find("IslandDock_Deck");
                lighthouseDockCollider = deckTf != null
                    ? deckTf.GetComponent<Collider>()
                    : lhDock.GetComponentInChildren<Collider>();
            }
        }
    }

    private void SetAnimBool(string paramName, bool value)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Bool)
            {
                animator.SetBool(paramName, value);
                return;
            }
        }
    }

    private void SetAnimFloat(string paramName, float value)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
        {
            if (p.name == paramName && p.type == AnimatorControllerParameterType.Float)
            {
                animator.SetFloat(paramName, value);
                return;
            }
        }
    }

    private void CreateRippleRing()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        GameObject ringObj = new GameObject("PlayerSwimRipple");
        rippleRing = ringObj.AddComponent<LineRenderer>();
        rippleRing.useWorldSpace = true;
        rippleRing.loop = true;
        rippleRing.positionCount = 28;
        rippleRing.startWidth = 0.045f;
        rippleRing.endWidth = 0.045f;
        rippleRing.shadowCastingMode = ShadowCastingMode.Off;
        rippleRing.receiveShadows = false;
        rippleRing.enabled = false;

        rippleMaterial = new Material(shader) { color = Color.white };
        rippleRing.sharedMaterial = rippleMaterial;
    }

    private void TriggerRipple(float maxRadius, float duration)
    {
        rippleMaxRadius = maxRadius;
        rippleDuration = Mathf.Max(0.25f, duration);
        rippleTimer = 0f;
        if (rippleRing != null) rippleRing.enabled = true;
    }

    private void UpdateRippleRing()
    {
        if (rippleRing == null || !isSwimming) return;

        rippleTimer += Time.deltaTime;
        if (rippleTimer > rippleDuration)
        {
            rippleRing.enabled = false;
            return;
        }

        float t = Mathf.Clamp01(rippleTimer / rippleDuration);
        float radius = Mathf.Lerp(0.28f, rippleMaxRadius, 1f - (1f - t) * (1f - t));
        float alpha = (isDrowning ? 0.85f : 0.62f) * (1f - t);
        Color col = isDrowning
            ? new Color(0.85f, 0.35f, 0.32f, alpha)
            : new Color(0.76f, 0.92f, 1.0f, alpha);

        rippleRing.startColor = col;
        rippleRing.endColor = col;
        rippleRing.startWidth = Mathf.Lerp(0.06f, 0.015f, t);
        rippleRing.endWidth = rippleRing.startWidth;

        float surfaceY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position) + 0.03f;
        Vector3 center = new Vector3(transform.position.x, surfaceY, transform.position.z);
        int count = rippleRing.positionCount;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            rippleRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        rippleRing.enabled = true;
    }

    private void EnsureDrownUI()
    {
        if (drownPanelRoot != null) return;
        DeadweightHUD hud = DeadweightHUD.Instance ?? FindAnyObjectByType<DeadweightHUD>();
        if (hud == null) return;

        // Dark blue-black submerging overlay
        GameObject ov = new GameObject("UnderwaterDrownOverlay");
        ov.transform.SetParent(hud.transform, false);
        RectTransform ovRt = ov.AddComponent<RectTransform>();
        ovRt.anchorMin = Vector2.zero;
        ovRt.anchorMax = Vector2.one;
        ovRt.offsetMin = Vector2.zero;
        ovRt.offsetMax = Vector2.zero;
        underwaterOverlay = ov.AddComponent<Image>();
        underwaterOverlay.color = new Color(0.02f, 0.08f, 0.14f, 0f);
        underwaterOverlay.raycastTarget = false;
        ov.SetActive(false);

        // PSX-framed Breath / Drowning gauge docked cleanly above hotbar (y = 142)
        drownPanelRoot = new GameObject("DrowningBreathPanel");
        drownPanelRoot.transform.SetParent(hud.transform, false);
        RectTransform panelRt = drownPanelRoot.AddComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0f);
        panelRt.anchorMax = new Vector2(0.5f, 0f);
        panelRt.pivot = new Vector2(0.5f, 0f);
        panelRt.anchoredPosition = new Vector2(0f, 142f);
        panelRt.sizeDelta = new Vector2(460f, 76f);

        Image bg = drownPanelRoot.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(bg, BlackwaterUITheme.Panel ?? BlackwaterUITheme.Tooltip, new Color(0.55f, 0.32f, 0.34f, 0.94f));
        bg.raycastTarget = false;

        GameObject headerObj = new GameObject("DrownHeader");
        headerObj.transform.SetParent(drownPanelRoot.transform, false);
        RectTransform hRt = headerObj.AddComponent<RectTransform>();
        hRt.anchorMin = new Vector2(0.5f, 1f);
        hRt.anchorMax = new Vector2(0.5f, 1f);
        hRt.anchoredPosition = new Vector2(0f, -20f);
        hRt.sizeDelta = new Vector2(436f, 26f);
        drownHeaderText = headerObj.AddComponent<TextMeshProUGUI>();
        drownHeaderText.fontSize = 15.5f;
        drownHeaderText.fontStyle = FontStyles.Bold;
        drownHeaderText.alignment = TextAlignmentOptions.Center;
        drownHeaderText.color = new Color(1f, 0.62f, 0.56f, 1f);
        drownHeaderText.outlineWidth = 0.18f;
        drownHeaderText.outlineColor = new Color32(8, 10, 14, 220);
        drownHeaderText.raycastTarget = false;

        GameObject track = new GameObject("BreathTrack");
        track.transform.SetParent(drownPanelRoot.transform, false);
        RectTransform tRt = track.AddComponent<RectTransform>();
        tRt.anchorMin = new Vector2(0.5f, 0f);
        tRt.anchorMax = new Vector2(0.5f, 0f);
        tRt.anchoredPosition = new Vector2(0f, 20f);
        tRt.sizeDelta = new Vector2(416f, 18f);
        Image trackBg = track.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(trackBg, BlackwaterUITheme.ProgressBg, new Color(0.78f, 0.82f, 0.86f, 0.95f));
        trackBg.raycastTarget = false;

        GameObject fill = new GameObject("BreathFill");
        fill.transform.SetParent(track.transform, false);
        RectTransform fRt = fill.AddComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = new Vector2(2f, 2f);
        fRt.offsetMax = new Vector2(-2f, -2f);
        drownFillImage = fill.AddComponent<Image>();
        BlackwaterUITheme.ApplySlicedSprite(drownFillImage, BlackwaterUITheme.ProgressFill, new Color(0.28f, 0.78f, 0.92f, 1f));
        drownFillImage.raycastTarget = false;

        drownPanelRoot.SetActive(false);
    }

    private void ShowDrownUI(float breath01)
    {
        EnsureDrownUI();
        if (drownPanelRoot == null) return;

        drownPanelRoot.SetActive(true);
        IsDrownUiVisible = true;
        if (drownHeaderText != null)
        {
            drownHeaderText.text = isDrowning
                ? $"!  DROWNING PAST THE BUOY — SWIM BACK!  ({Mathf.RoundToInt(breath01 * 100f)}%)"
                : $"CATCHING BREATH...  ({Mathf.RoundToInt(breath01 * 100f)}%)";
            drownHeaderText.color = isDrowning
                ? Color.Lerp(new Color(1f, 0.28f, 0.22f, 1f), new Color(1f, 0.82f, 0.65f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 16f))
                : new Color(0.75f, 0.94f, 1f, 1f);
        }

        if (drownFillImage != null)
        {
            RectTransform rt = drownFillImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(Mathf.Clamp01(breath01), 1f);
            rt.offsetMin = new Vector2(2f, 2f);
            rt.offsetMax = new Vector2(-2f, -2f);
            drownFillImage.color = Color.Lerp(new Color(0.95f, 0.20f, 0.18f, 1f), new Color(0.28f, 0.82f, 0.96f, 1f), breath01);
        }

        if (underwaterOverlay != null)
        {
            underwaterOverlay.gameObject.SetActive(isDrowning);
            underwaterOverlay.color = new Color(0.02f, 0.08f, 0.14f, isDrowning ? (1f - breath01) * 0.68f : 0f);
        }
    }

    private void HideDrownUI()
    {
        IsDrownUiVisible = false;
        if (drownPanelRoot != null && drownPanelRoot.activeSelf) drownPanelRoot.SetActive(false);
        if (underwaterOverlay != null && underwaterOverlay.gameObject.activeSelf) underwaterOverlay.gameObject.SetActive(false);
    }
}
