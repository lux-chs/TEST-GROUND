using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Controls the physical 3D fishing bobber:
/// - Classic red-and-cream float visual with antenna tip
/// - Strict water surface entry (ignores dry land/boat hull as water, fires OnHitInvalidSurface instead)
/// - Animated expanding water ripple ring on splash, nibbles, bite, and reeling wake
/// - Floating billboarded 3D "!" bite indicator directly above the bobber when a fish bites
/// - Realistic water-surface reeling (skims along water with wake/splashes, only lifting out near the rod tip)
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Collider))]
public class BobberController : MonoBehaviour
{
    [Header("Water & Buoyancy")]
    [SerializeField] private LayerMask waterLayer;
    [SerializeField] private float floatHeightOffset = 0.03f;
    [SerializeField] private float bobAmplitude = 0.045f;
    [SerializeField] private float bobFrequency = 2.4f;
    [SerializeField] private float waterDrag = 5.5f;
    [SerializeField] private float fallbackSeaLevelY = -0.15f;

    [Header("Bite Visuals")]
    [SerializeField] private float biteDipDepth = 0.24f;
    [SerializeField] private float biteTiltAngle = 36f;
    [SerializeField] private float biteJitterSpeed = 18f;

    private Rigidbody rb;
    private Collider col;
    private bool inWater;
    private bool isBiting;
    private bool isReeling;
    private bool isBossStruggle;
    private bool invalidHitReported;
    private float waterSurfaceY;
    private float launchTime;
    private float bobTimer;
    private float nibbleTimer;
    private Quaternion baseRotation;

    // Animated water ripple ring
    private LineRenderer rippleRing;
    private Material rippleMaterial;
    private float rippleTimer;
    private float rippleDuration = 1.2f;
    private float rippleMaxRadius = 0.75f;
    private Color rippleColor = new Color(0.75f, 0.92f, 1f, 0.75f);

    // 3D world-space "!" bite indicator floating above the bobber
    private GameObject biteMarkerRoot;
    private Renderer[] biteMarkerRenderers;
    private Material biteMarkerMaterial;

    public bool IsInWater => inWater;
    public float WaterSurfaceY => waterSurfaceY;
    public Vector3 Position => transform.position;

    public event Action<Vector3> OnHitWater;
    public event Action<Vector3> OnHitInvalidSurface;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        baseRotation = Quaternion.identity;
        CreateRippleRing();
        CreateWorldBiteMarker();
    }

    private void OnDestroy()
    {
        if (rippleRing != null) Destroy(rippleRing.gameObject);
        if (rippleMaterial != null) Destroy(rippleMaterial);
        if (biteMarkerRoot != null) Destroy(biteMarkerRoot);
        if (biteMarkerMaterial != null) Destroy(biteMarkerMaterial);
    }

    /// <summary>
    /// Builds a clean two-tone classic fishing float (red top, cream bottom, bright antenna)
    /// when created at runtime instead of using a plain sphere.
    /// </summary>
    public static BobberController CreateStyledRuntimeBobber(Vector3 position, float scale = 1f)
    {
        GameObject root = new GameObject("RuntimeBobber");
        root.transform.position = position;

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.radius = 0.08f;

        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.mass = 0.25f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.constraints = RigidbodyConstraints.FreezeRotation;

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        // Top red hemisphere/cap
        GameObject topHalf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        topHalf.name = "FloatTop";
        topHalf.transform.SetParent(root.transform, false);
        topHalf.transform.localPosition = new Vector3(0f, 0.045f, 0f) * scale;
        topHalf.transform.localScale = new Vector3(0.14f, 0.14f, 0.14f) * scale;
        Destroy(topHalf.GetComponent<Collider>());
        ApplySimpleColor(topHalf, litShader, new Color(0.92f, 0.18f, 0.14f, 1f));

        // Bottom cream float body
        GameObject bottomHalf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bottomHalf.name = "FloatBottom";
        bottomHalf.transform.SetParent(root.transform, false);
        bottomHalf.transform.localPosition = new Vector3(0f, -0.025f, 0f) * scale;
        bottomHalf.transform.localScale = new Vector3(0.125f, 0.13f, 0.125f) * scale;
        Destroy(bottomHalf.GetComponent<Collider>());
        ApplySimpleColor(bottomHalf, litShader, new Color(0.95f, 0.92f, 0.84f, 1f));

        // High-visibility orange antenna tip sticking out of the water
        GameObject antenna = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        antenna.name = "FloatAntenna";
        antenna.transform.SetParent(root.transform, false);
        antenna.transform.localPosition = new Vector3(0f, 0.14f, 0f) * scale;
        antenna.transform.localScale = new Vector3(0.024f, 0.10f, 0.024f) * scale;
        Destroy(antenna.GetComponent<Collider>());
        ApplySimpleColor(antenna, litShader, new Color(1f, 0.68f, 0.10f, 1f));

        return root.AddComponent<BobberController>();
    }

    private static void ApplySimpleColor(GameObject obj, Shader shader, Color color)
    {
        Renderer rend = obj.GetComponent<Renderer>();
        if (rend == null) return;
        if (shader != null)
        {
            Material mat = new Material(shader) { color = color };
            rend.material = mat;
        }
        else
        {
            rend.material.color = color;
        }
    }

    public void Launch(Vector3 velocity, LayerMask waterMask)
    {
        waterLayer = waterMask;
        inWater = false;
        isBiting = false;
        isReeling = false;
        isBossStruggle = false;
        invalidHitReported = false;
        launchTime = Time.time;
        bobTimer = 0f;
        nibbleTimer = 0f;

        if (col != null) col.isTrigger = false;

        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearDamping = 0.08f;
        rb.angularDamping = 0.5f;
        rb.linearVelocity = velocity;

        SetBiteMarkerVisible(false);
    }

    public void TriggerNibble()
    {
        nibbleTimer = 0.45f;
        TriggerRipple(0.85f, 0.65f, new Color(0.85f, 0.95f, 1f, 0.85f));
    }

    public void SetBossStruggleMode(bool bossMode)
    {
        isBossStruggle = bossMode;
        if (bossMode && inWater)
        {
            TriggerRipple(2.4f, 0.7f, new Color(0.95f, 0.16f, 0.16f, 0.95f));
        }
    }

    public void SetBiting(bool biting, FishRarity rarity = FishRarity.Common)
    {
        isBiting = biting;
        SetBiteMarkerVisible(biting);
        if (biting)
        {
            if (isBossStruggle)
            {
                TriggerRipple(2.2f, 0.65f, new Color(0.96f, 0.18f, 0.16f, 0.98f));
            }
            else if (rarity == FishRarity.Mythic)
            {
                TriggerRipple(2.4f, 0.65f, new Color(1f, 0.74f, 0.18f, 0.98f));
            }
            else if (rarity == FishRarity.Rare)
            {
                TriggerRipple(1.75f, 0.58f, new Color(0.30f, 0.74f, 1f, 0.96f));
            }
            else
            {
                TriggerRipple(1.35f, 0.55f, new Color(1f, 0.78f, 0.25f, 0.95f));
            }
        }
    }

    public void SetReelingMode(bool reeling)
    {
        isReeling = reeling;
        if (reeling)
        {
            isBiting = false;
            SetBiteMarkerVisible(false);
            if (!rb.isKinematic)
            {
                rb.isKinematic = true;
            }
        }
    }

    /// <summary>
    /// Pulls the bobber smoothly ALONG the water surface toward the player/rod tip,
    /// lifting out of the water only during the final 1.35m pull-up.
    /// </summary>
    public bool ReelToward(
        Vector3 rodTipWorldPos,
        Vector3 playerPos,
        float reelSpeed,
        float catchHorizontalDist,
        Vector3 lateralOffset,
        bool isThrashing)
    {
        if (!rb.isKinematic)
        {
            rb.isKinematic = true;
        }

        Vector3 current = transform.position;
        Vector3 targetXZ = new Vector3(rodTipWorldPos.x, waterSurfaceY, rodTipWorldPos.z);
        Vector3 currentXZ = new Vector3(current.x, waterSurfaceY, current.z);

        // Move along water surface horizontally
        Vector3 nextXZ = Vector3.MoveTowards(currentXZ, targetXZ, reelSpeed * Time.deltaTime);
        nextXZ += new Vector3(lateralOffset.x, 0f, lateralOffset.z) * Time.deltaTime;

        float newHorizDist = Vector3.Distance(nextXZ, targetXZ);

        // Keep on water surface until final 1.35m lift-out arc (boss stays churning underwater!)
        float liftStartDist = Mathf.Max(catchHorizontalDist + 0.9f, 1.4f);
        float liftT = isBossStruggle
            ? 0f
            : 1f - Mathf.Clamp01((newHorizDist - catchHorizontalDist) / Mathf.Max(0.25f, liftStartDist - catchHorizontalDist));
        float splashDip = isBossStruggle
            ? (isThrashing ? -0.24f + Mathf.Sin(Time.time * 32f) * 0.07f : -0.14f + Mathf.Sin(Time.time * 18f) * 0.04f)
            : (isThrashing ? -0.14f + Mathf.Sin(Time.time * 28f) * 0.05f : -0.05f + Mathf.Sin(Time.time * 14f) * 0.02f);
        float liveWaveY = BlackwaterWaterPhysics.SampleWaveHeight(nextXZ);
        waterSurfaceY = liveWaveY;
        float surfaceY = waterSurfaceY + floatHeightOffset + splashDip;
        float targetY = Mathf.Lerp(surfaceY, rodTipWorldPos.y - 0.15f, liftT * liftT);

        transform.position = new Vector3(nextXZ.x, targetY, nextXZ.z);

        // Tilt bobber forward/sideways with wake drag
        Vector3 pullDir = (targetXZ - currentXZ);
        if (pullDir.sqrMagnitude > 0.001f)
        {
            Quaternion wakeRot = Quaternion.LookRotation(pullDir.normalized, Vector3.up) *
                                 Quaternion.Euler(isThrashing ? 48f : 28f, 0f, Mathf.Sin(Time.time * 20f) * (isThrashing ? 30f : 12f));
            transform.rotation = Quaternion.Slerp(transform.rotation, wakeRot, Time.deltaTime * 12f);
        }

        // Periodic wake ripples while skimming water
        float rippleRatio = isBossStruggle ? 0.50f : 0.72f;
        if (liftT < 0.45f && rippleTimer >= rippleDuration * rippleRatio)
        {
            TriggerRipple(
                isBossStruggle ? (isThrashing ? 2.4f : 1.65f) : (isThrashing ? 1.15f : 0.65f),
                isBossStruggle ? 0.55f : (isThrashing ? 0.45f : 0.65f),
                isBossStruggle
                    ? (isThrashing ? new Color(0.98f, 0.18f, 0.16f, 0.95f) : new Color(0.88f, 0.36f, 0.34f, 0.88f))
                    : (isThrashing ? new Color(1f, 0.65f, 0.35f, 0.85f) : new Color(0.82f, 0.95f, 1f, 0.75f)));
        }

        return newHorizDist <= catchHorizontalDist;
    }

    /// <summary>
    /// Lets a thrashing fish pull the bobber slightly away along the water surface when the player eases off.
    /// </summary>
    public void DriftAway(Vector3 awayDirXZ, float speed, Vector3 lateralOffset)
    {
        if (!rb.isKinematic) rb.isKinematic = true;

        awayDirXZ.y = 0f;
        if (awayDirXZ.sqrMagnitude > 0.0001f) awayDirXZ.Normalize();

        Vector3 pos = transform.position;
        pos += (awayDirXZ * speed + new Vector3(lateralOffset.x, 0f, lateralOffset.z)) * Time.deltaTime;
        waterSurfaceY = BlackwaterWaterPhysics.SampleWaveHeight(pos);
        pos.y = Mathf.Lerp(pos.y, waterSurfaceY + floatHeightOffset - (isBossStruggle ? 0.22f : 0.06f), Time.deltaTime * 10f);
        transform.position = pos;

        if (rippleTimer >= rippleDuration * (isBossStruggle ? 0.48f : 0.75f))
        {
            TriggerRipple(
                isBossStruggle ? 2.35f : 0.9f,
                isBossStruggle ? 0.55f : 0.55f,
                isBossStruggle ? new Color(0.95f, 0.20f, 0.18f, 0.92f) : new Color(1f, 0.72f, 0.4f, 0.8f));
        }
    }

    private void Update()
    {
        // Fallback sea-level catch in case the bobber passes between water tiles
        if (!inWater && !invalidHitReported && transform.position.y <= fallbackSeaLevelY)
        {
            EnterWaterAt(fallbackSeaLevelY);
        }

        UpdateRippleRing();
        UpdateWorldBiteMarker();
    }

    private void FixedUpdate()
    {
        if (!inWater || rb.isKinematic || isReeling) return;

        bobTimer += Time.fixedDeltaTime;

        float dip = Mathf.Sin(bobTimer * bobFrequency) * bobAmplitude;
        if (isBiting)
        {
            dip = -biteDipDepth + Mathf.Sin(bobTimer * biteJitterSpeed) * 0.045f;
            if (rippleTimer >= rippleDuration * 0.65f)
            {
                TriggerRipple(1.3f, 0.5f, new Color(1f, 0.75f, 0.22f, 0.95f));
            }
        }
        else if (nibbleTimer > 0f)
        {
            nibbleTimer -= Time.fixedDeltaTime;
            dip = -0.11f * Mathf.Sin((nibbleTimer / 0.45f) * Mathf.PI);
        }
        else if (rippleTimer >= rippleDuration)
        {
            // Gentle ambient float ripple
            TriggerRipple(0.55f, 1.35f, new Color(0.70f, 0.88f, 0.98f, 0.40f));
        }

        float waveY = BlackwaterWaterPhysics.SampleWaveHeight(transform.position, Time.fixedTime);
        float targetY = waveY + floatHeightOffset + dip;
        Vector3 pos = transform.position;
        pos.y = Mathf.Lerp(pos.y, targetY, Time.fixedDeltaTime * (isBiting ? 14f : 8f));
        transform.position = pos;

        Vector3 vel = rb.linearVelocity;
        vel.x = Mathf.Lerp(vel.x, 0f, Time.fixedDeltaTime * waterDrag);
        vel.z = Mathf.Lerp(vel.z, 0f, Time.fixedDeltaTime * waterDrag);
        vel.y = 0f;
        rb.linearVelocity = vel;

        if (isBiting)
        {
            float tilt = Mathf.Sin(bobTimer * biteJitterSpeed) * biteTiltAngle;
            transform.rotation = baseRotation * Quaternion.Euler(tilt, 0f, tilt * 0.55f);
        }
        else if (nibbleTimer > 0f)
        {
            float tilt = Mathf.Sin(bobTimer * 20f) * 14f;
            transform.rotation = baseRotation * Quaternion.Euler(tilt, 0f, 0f);
        }
        else
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, baseRotation, Time.fixedDeltaTime * 6f);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleContact(other.gameObject, false);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleContact(collision.gameObject, true);
    }

    private void HandleContact(GameObject hitObject, bool solidContact)
    {
        if (inWater || invalidHitReported || hitObject == null) return;
        if (hitObject.CompareTag("Player") || hitObject.GetComponentInParent<BasicBehaviour>() != null) return;
        if (hitObject.GetComponent<FishingZone>() != null || hitObject.GetComponentInParent<FishingZone>() != null) return;

        // Ignore brief boat-hull clearance right after leaving the rod tip when fishing from the boat
        if (Time.time - launchTime < 0.22f && hitObject.GetComponentInParent<BoatController>() != null)
        {
            return;
        }

        int waterLayerIdx = LayerMask.NameToLayer("Water");
        bool isWater = (waterLayerIdx >= 0 && hitObject.layer == waterLayerIdx) ||
                       (waterLayer.value != 0 && waterLayer.value != ~0 && ((1 << hitObject.layer) & waterLayer.value) != 0) ||
                       hitObject.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       hitObject.name.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0;

        if (isWater)
        {
            EnterWaterAt(transform.position.y);
            return;
        }

        if (solidContact)
        {
            // Hit dry land, dock planks, or boat deck — NOT valid fishing water!
            invalidHitReported = true;
            if (!rb.isKinematic) rb.linearVelocity *= 0.2f;
            OnHitInvalidSurface?.Invoke(transform.position);
        }
    }

    private void EnterWaterAt(float surfaceY)
    {
        if (inWater) return;
        inWater = true;
        waterSurfaceY = surfaceY;
        rb.useGravity = false;
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (col != null) col.isTrigger = true;

        TriggerRipple(1.1f, 0.85f, new Color(0.82f, 0.96f, 1f, 0.90f));
        OnHitWater?.Invoke(transform.position);
    }

    private void CreateRippleRing()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;

        GameObject ringObj = new GameObject("BobberRippleRing");
        rippleRing = ringObj.AddComponent<LineRenderer>();
        rippleRing.useWorldSpace = true;
        rippleRing.loop = true;
        rippleRing.positionCount = 28;
        rippleRing.startWidth = 0.04f;
        rippleRing.endWidth = 0.04f;
        rippleRing.shadowCastingMode = ShadowCastingMode.Off;
        rippleRing.receiveShadows = false;
        rippleRing.enabled = false;

        rippleMaterial = new Material(shader) { color = Color.white };
        rippleRing.sharedMaterial = rippleMaterial;
    }

    private void TriggerRipple(float maxRadius, float duration, Color color)
    {
        rippleMaxRadius = maxRadius;
        rippleDuration = Mathf.Max(0.2f, duration);
        rippleColor = color;
        rippleTimer = 0f;
        if (rippleRing != null) rippleRing.enabled = true;
    }

    private void UpdateRippleRing()
    {
        if (rippleRing == null || !inWater) return;

        rippleTimer += Time.deltaTime;
        if (rippleTimer > rippleDuration)
        {
            rippleRing.enabled = false;
            return;
        }

        float t = Mathf.Clamp01(rippleTimer / rippleDuration);
        float radius = Mathf.Lerp(0.10f, rippleMaxRadius, 1f - (1f - t) * (1f - t));
        float alpha = rippleColor.a * (1f - t);
        Color colNow = new Color(rippleColor.r, rippleColor.g, rippleColor.b, alpha);

        rippleRing.startColor = colNow;
        rippleRing.endColor = colNow;
        rippleRing.startWidth = Mathf.Lerp(0.055f, 0.015f, t);
        rippleRing.endWidth = rippleRing.startWidth;

        Vector3 center = new Vector3(transform.position.x, waterSurfaceY + 0.03f, transform.position.z);
        int count = rippleRing.positionCount;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            rippleRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        rippleRing.enabled = true;
    }

    private void CreateWorldBiteMarker()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (shader == null) return;

        biteMarkerRoot = new GameObject("BobberBiteAlert");
        biteMarkerMaterial = new Material(shader) { color = new Color(1f, 0.82f, 0.12f, 1f) };

        // Exclamation bar
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "ExclamationBar";
        bar.transform.SetParent(biteMarkerRoot.transform, false);
        bar.transform.localPosition = new Vector3(0f, 0.36f, 0f);
        bar.transform.localScale = new Vector3(0.12f, 0.44f, 0.06f);
        Destroy(bar.GetComponent<Collider>());

        // Exclamation dot
        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Cube);
        dot.name = "ExclamationDot";
        dot.transform.SetParent(biteMarkerRoot.transform, false);
        dot.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        dot.transform.localScale = new Vector3(0.12f, 0.12f, 0.06f);
        Destroy(dot.GetComponent<Collider>());

        biteMarkerRenderers = biteMarkerRoot.GetComponentsInChildren<Renderer>();
        foreach (Renderer r in biteMarkerRenderers)
        {
            r.sharedMaterial = biteMarkerMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        biteMarkerRoot.SetActive(false);
    }

    private void SetBiteMarkerVisible(bool visible)
    {
        if (biteMarkerRoot != null)
        {
            biteMarkerRoot.SetActive(visible);
        }
    }

    private void UpdateWorldBiteMarker()
    {
        if (biteMarkerRoot == null || !biteMarkerRoot.activeSelf) return;

        float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.22f;
        float bob = Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 0.16f;
        biteMarkerRoot.transform.position = new Vector3(
            transform.position.x,
            waterSurfaceY + 0.52f + bob,
            transform.position.z);
        biteMarkerRoot.transform.localScale = Vector3.one * pulse;

        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 toCam = cam.transform.position - biteMarkerRoot.transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.001f)
            {
                biteMarkerRoot.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
            }
        }

        if (biteMarkerMaterial != null)
        {
            float flash = 0.5f + 0.5f * Mathf.Sin(Time.time * 22f);
            biteMarkerMaterial.color = Color.Lerp(
                new Color(1f, 0.85f, 0.15f, 1f),
                new Color(1f, 0.26f, 0.16f, 1f),
                flash);
        }
    }
}
