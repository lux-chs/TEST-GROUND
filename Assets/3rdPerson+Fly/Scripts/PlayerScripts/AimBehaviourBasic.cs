using UnityEngine;
using System.Collections;

// AimBehaviour inherits from GenericBehaviour. This class corresponds to aim and strafe behaviour.
public class AimBehaviourBasic : GenericBehaviour
{
    [Header("Input Settings")]
    public string aimButton = "Aim";                                      // Default aim button axis or fallback to mouse 1.
    public string shoulderButton = "Aim Shoulder";                        // Switch shoulders button.

    [Header("Camera & Visuals")]
    public Texture2D crosshair;                                           // Optional custom crosshair texture (used if useHighContrastReticle is false).
    public bool useHighContrastReticle = true;                            // Crisp outlined tactical reticle visible in both pitch dark and bright sunset glare.
    public float aimTurnSmoothing = 0.15f;                                // Speed of turn response when aiming to match camera facing.

    [Tooltip("Pivot offset: controls the height and look-target anchor relative to player origin.")]
    public Vector3 aimPivotOffset = new Vector3(-0.5f, 1.2f, 0f);         // Negative X = left shoulder view

    [Tooltip("Cam offset: Z controls how far behind the player the camera sits. More negative = further back.")]
    public Vector3 aimCamOffset = new Vector3(-0.4f, 0.4f, -1.4f);      // Further behind the shoulder

    [Header("Aim Pitch Alignment")]
    [Tooltip("Drag mixamorig:Spine1 or mixamorig:Spine2 here from the character hierarchy.")]
    public Transform spineBone;                                           // Spine bone to rotate vertically with camera pitch.
    [Tooltip("Clockwise body yaw offset (degrees) so UpperBody RifleAimIdle aims straight at the crosshair.")]
    public float aimBodyYawOffset = 44f;                                  // Restores RifleAimIdle's bladed hip stance stripped by UpperBody mask.
    [Range(0.1f, 1.5f)]
    public float pitchWeight = 0.8f;                                      // How strongly the spine tilts with camera angle.
    public bool useCameraRightPitch = true;                               // Pitch around flattened camera right (zero sideways roll & rig-independent).
    public bool invertPitch = true;                                       // Legacy local-axis pitch toggle (used only if useCameraRightPitch is false).
    public enum PitchAxis { X, Y, Z }
    public PitchAxis bonePitchAxis = PitchAxis.X;                         // Bone local axis that bends forward/backward.

    private int aimBool;                                                  // Animator parameter hash for Aim.
    private int upperBodyLayerIndex = -1;                                 // Animator layer index for UpperBody (RifleAim).
    private float upperBodyLayerWeight;                                   // Smoothed UpperBody layer blend weight.
    private bool aim;                                                     // State boolean for aim.
    private bool botForceAim;                                             // Optional developer Auto-Play bot ADS override.
    public bool IsAiming => aim;
    public float UpperBodyAimWeight => upperBodyLayerWeight;

    public void SetBotForceAim(bool forceAim)
    {
        botForceAim = forceAim;
    }
    private HotbarManager hotbarManager;
    private Texture2D runtimeReticleTex;

    // Start is always called after any Awake functions.
    void Start()
    {
        // Set up the references.
        aimBool = Animator.StringToHash("Aim");
        hotbarManager = FindAnyObjectByType<HotbarManager>();
        ResolveAnimatorReferences();
    }

    private void ResolveAnimatorReferences()
    {
        Animator anim = behaviourManager != null ? behaviourManager.GetAnim : GetComponentInChildren<Animator>();
        if (anim == null) return;

        if (upperBodyLayerIndex < 0)
        {
            upperBodyLayerIndex = anim.GetLayerIndex("UpperBody");
        }

        if (spineBone == null && anim.isHuman)
        {
            spineBone = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                     ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                     ?? anim.GetBoneTransform(HumanBodyBones.Spine);
        }
    }

    private void OnDisable()
    {
        // Cleanly release ADS override & UpperBody layer weight whenever disabled by a cutscene or state lock
        if (aim || upperBodyLayerWeight > 0.001f)
        {
            DisableAimImmediately();
        }
    }

    // Update is used to set features regardless of the active behaviour.
    void Update()
    {
        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        ResolveAnimatorReferences();

        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;
        bool blockedByState = BlackwaterInputGuard.IsUiBlockingGameplay
                              || PlayerWaterSwimming.IsPlayerSwimming
                              || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive);

        if (blockedByState)
        {
            if (aim)
            {
                DisableAimImmediately();
            }
            ApplyAimAnimatorState(false);
            return;
        }

        // Aiming is reserved for the unlocked rifle; other held items or carrying the cooler must not enter ADS.
        bool gunUnlocked = BlackwaterLoopManager.Instance == null || BlackwaterLoopManager.Instance.gunUnlocked;
        bool carryingCooler = !aboardBoat && FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer;
        bool hasRifle = gunUnlocked && !carryingCooler && hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.Rifle);
        bool hasFishingRod = hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.FishingRod);
        if (hasFishingRod || !hasRifle)
        {
            if (aim)
            {
                DisableAimImmediately();
            }
            else
            {
                canSprint = true;
            }
            ApplyAimAnimatorState(false);
            return;
        }

        bool wantsAim = botForceAim || (Input.GetAxisRaw(aimButton) != 0) || Input.GetMouseButton(1);

        // Activate aim cleanly (synchronous — eliminates coroutine races and stale behaviour locks in the boat)
        if (wantsAim && !aim)
        {
            EnterAim(aboardBoat);
        }
        // Deactivate aim
        else if (!wantsAim && aim)
        {
            ExitAim();
        }

        // No sprinting while aiming.
        canSprint = !aim;

        // Toggle camera aim position between left and right shoulders.
        if (aim && Input.GetButtonDown(shoulderButton))
        {
            aimCamOffset.x = aimCamOffset.x * (-1);
            aimPivotOffset.x = aimPivotOffset.x * (-1);
        }

        // Drive both the Aim bool AND UpperBody layer weight so RifleAim animation plays reliably
        ApplyAimAnimatorState(aim);
    }

    private void ApplyAimAnimatorState(bool aimingNow)
    {
        Animator anim = behaviourManager != null ? behaviourManager.GetAnim : GetComponentInChildren<Animator>();
        if (anim == null || !anim.isInitialized) return;

        anim.SetBool(aimBool, aimingNow);

        if (upperBodyLayerIndex >= 0 && upperBodyLayerIndex < anim.layerCount)
        {
            float targetWeight = aimingNow ? 1f : 0f;
            upperBodyLayerWeight = Mathf.MoveTowards(upperBodyLayerWeight, targetWeight, 12f * Time.deltaTime);
            anim.SetLayerWeight(upperBodyLayerIndex, upperBodyLayerWeight);
        }
    }

    private void DisableAimImmediately()
    {
        aim = false;
        canSprint = true;
        upperBodyLayerWeight = 0f;

        if (behaviourManager != null)
        {
            if (behaviourManager.GetCamScript != null)
            {
                behaviourManager.GetCamScript.ResetTargetOffsets();
                behaviourManager.GetCamScript.ResetMaxVerticalAngle();
            }
            behaviourManager.RevokeOverridingBehaviour(this);

            Animator anim = behaviourManager.GetAnim;
            if (anim != null && anim.isInitialized)
            {
                anim.SetBool(aimBool, false);
                if (upperBodyLayerIndex >= 0 && upperBodyLayerIndex < anim.layerCount)
                {
                    anim.SetLayerWeight(upperBodyLayerIndex, 0f);
                }
            }
        }
    }

    private void EnterAim(bool aboardBoat)
    {
        // Only check BasicBehaviour locks when walking on foot (BasicBehaviour is disabled aboard the boat)
        if (!aboardBoat && behaviourManager != null && behaviourManager.enabled)
        {
            if (behaviourManager.GetTempLockStatus(this.behaviourCode))
            {
                return;
            }
        }

        aim = true;

        // Ensure negative X values for default Left-Shoulder aiming
        aimCamOffset.x = -Mathf.Abs(aimCamOffset.x);
        aimPivotOffset.x = -Mathf.Abs(aimPivotOffset.x);

        if (behaviourManager != null)
        {
            if (behaviourManager.GetAnim != null)
            {
                behaviourManager.GetAnim.SetFloat(speedFloat, 0f);
            }
            if (!aboardBoat && behaviourManager.enabled && !behaviourManager.IsOverriding(this))
            {
                behaviourManager.OverrideWithBehaviour(this);
            }
        }
    }

    private void ExitAim()
    {
        aim = false;

        if (behaviourManager != null)
        {
            if (behaviourManager.GetCamScript != null)
            {
                behaviourManager.GetCamScript.ResetTargetOffsets();
                behaviourManager.GetCamScript.ResetMaxVerticalAngle();
            }
            behaviourManager.RevokeOverridingBehaviour(this);
        }
    }

    // LocalFixedUpdate overrides the virtual function of the base class.
    public override void LocalFixedUpdate()
    {
        if (aim && behaviourManager.GetCamScript != null)
        {
            behaviourManager.GetCamScript.SetTargetOffsets(aimPivotOffset, aimCamOffset);
        }
    }

    // LocalLateUpdate handles horizontal body turning and vertical spine tilt.
    public override void LocalLateUpdate()
    {
        if (aim)
        {
            AimManagement();
            ApplyVerticalSpinePitch();
        }
    }

    // Handle aim parameters when aiming is active.
    void AimManagement()
    {
        Rotating();
    }

    // Rotate the player horizontally into a bladed rifleman stance aligned with the camera aim direction.
    void Rotating()
    {
        if (behaviourManager == null || behaviourManager.playerCamera == null || behaviourManager.GetCamScript == null)
            return;

        Vector3 forward = behaviourManager.playerCamera.TransformDirection(Vector3.forward);
        forward.y = 0.0f;
        forward = forward.normalized;

        // UpperBody layer uses an AvatarMask with Root=0, stripping RifleAimIdle's +40° bladed hip yaw.
        // Apply aimBodyYawOffset (scaled by upperBodyLayerWeight) so the hands, head, and rifle aim straight at the crosshair.
        float aimBlend = upperBodyLayerIndex >= 0 ? Mathf.Clamp01(upperBodyLayerWeight) : 1f;
        float stanceYaw = aimBodyYawOffset * aimBlend;
        Quaternion targetRotation = Quaternion.Euler(0f, behaviourManager.GetCamScript.GetH + stanceYaw, 0f);
        float angleDelta = Quaternion.Angle(transform.rotation, targetRotation);
        float turnRate = Mathf.Max(angleDelta * aimTurnSmoothing, 10f);

        behaviourManager.SetLastDirection(forward);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Mathf.Clamp01(turnRate * Time.deltaTime));
    }

    // Tilts the upper spine bone up and down to match camera pitch.
    void ApplyVerticalSpinePitch()
    {
        if (spineBone == null || behaviourManager == null || behaviourManager.playerCamera == null)
            return;

        float camPitch = behaviourManager.playerCamera.transform.eulerAngles.x;

        // Wrap angle from [0, 360] to [-180, 180] (negative = looking up, positive = looking down)
        if (camPitch > 180f) camPitch -= 360f;
        camPitch = Mathf.Clamp(camPitch, -55f, 55f);

        float blend = upperBodyLayerIndex >= 0 ? Mathf.Clamp01(upperBodyLayerWeight) : 1f;

        if (useCameraRightPitch)
        {
            Vector3 camFlatForward = behaviourManager.playerCamera.forward;
            camFlatForward.y = 0f;
            if (camFlatForward.sqrMagnitude < 0.0001f) camFlatForward = transform.forward;
            camFlatForward.Normalize();

            // World-space pitch around flattened camera right: negative camPitch tilts upward, positive tilts downward,
            // with zero sideways roll even while the torso is bladed for ADS.
            Vector3 camRight = Vector3.Cross(Vector3.up, camFlatForward).normalized;
            float calculatedAngle = camPitch * pitchWeight * blend;
            spineBone.rotation = Quaternion.AngleAxis(calculatedAngle, camRight) * spineBone.rotation;
            return;
        }

        // Legacy local-axis pitch fallback
        if (invertPitch) camPitch = -camPitch;
        float legacyAngle = camPitch * pitchWeight * blend;

        Vector3 pitchEuler = Vector3.zero;
        switch (bonePitchAxis)
        {
            case PitchAxis.X: pitchEuler = new Vector3(legacyAngle, 0f, 0f); break;
            case PitchAxis.Y: pitchEuler = new Vector3(0f, legacyAngle, 0f); break;
            case PitchAxis.Z: pitchEuler = new Vector3(0f, 0f, legacyAngle); break;
        }

        spineBone.localRotation *= Quaternion.Euler(pitchEuler);
    }

    void OnDestroy()
    {
        if (runtimeReticleTex != null)
        {
            Destroy(runtimeReticleTex);
            runtimeReticleTex = null;
        }
    }

    private Texture2D GetOrCreateHighContrastReticle()
    {
        if (runtimeReticleTex != null) return runtimeReticleTex;

        const int size = 128;
        const float half = (size - 1) * 0.5f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Deadweight_HighContrastCrosshair",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[size * size];

        // Geometry in 128px texture space (drawn at ~40px on 1080p -> ~3.2x supersampled!)
        const float dotCoreR = 4.2f;
        const float outlineWidth = 3.2f;
        const float innerGap = 15.0f;
        const float outerEnd = 38.0f;
        const float tickHalfThick = 2.6f;

        Color coreColor = new Color(1.0f, 0.99f, 0.95f, 0.98f);    // Crisp luminous white-ivory (pops in dark night)
        Color outlineColor = new Color(0.02f, 0.02f, 0.03f, 0.92f); // Jet-black outline (pops against bright sunset sun)

        for (int y = 0; y < size; y++)
        {
            float py = y - half;
            for (int x = 0; x < size; x++)
            {
                float px = x - half;

                // Signed distance to center precision dot
                float dDot = Mathf.Sqrt(px * px + py * py) - dotCoreR;

                // Signed distance to horizontal ticks (left & right)
                float ax = Mathf.Abs(px);
                float ay = Mathf.Abs(py);
                float hCenter = (innerGap + outerEnd) * 0.5f;
                float hHalfLen = (outerEnd - innerGap) * 0.5f;
                Vector2 qH = new Vector2(Mathf.Abs(ax - hCenter) - hHalfLen, ay - tickHalfThick);
                float dHoriz = new Vector2(Mathf.Max(qH.x, 0f), Mathf.Max(qH.y, 0f)).magnitude + Mathf.Min(Mathf.Max(qH.x, qH.y), 0f);

                // Signed distance to vertical ticks (top & bottom)
                Vector2 qV = new Vector2(ax - tickHalfThick, Mathf.Abs(ay - hCenter) - hHalfLen);
                float dVert = new Vector2(Mathf.Max(qV.x, 0f), Mathf.Max(qV.y, 0f)).magnitude + Mathf.Min(Mathf.Max(qV.x, qV.y), 0f);

                float sdf = Mathf.Min(dDot, Mathf.Min(dHoriz, dVert));

                // Smooth 1.2px antialiasing for razor-sharp core + solid dark outline
                float coreAlpha = 1f - Mathf.Clamp01((sdf + 0.6f) / 1.2f);
                float outlineAlpha = 1f - Mathf.Clamp01((sdf - outlineWidth + 0.6f) / 1.4f);

                if (outlineAlpha <= 0.001f)
                {
                    pixels[y * size + x] = Color.clear;
                }
                else
                {
                    Color c = Color.Lerp(outlineColor, coreColor, coreAlpha);
                    c.a = Mathf.Max(outlineAlpha * outlineColor.a, coreAlpha * coreColor.a);
                    pixels[y * size + x] = c;
                }
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        runtimeReticleTex = tex;
        return runtimeReticleTex;
    }

    // Draw the crosshair when aiming.
    void OnGUI()
    {
        if (aim && behaviourManager.GetCamScript != null)
        {
            Texture2D tex = useHighContrastReticle ? GetOrCreateHighContrastReticle() : crosshair;
            if (tex == null) return;

            float mag = behaviourManager.GetCamScript.GetCurrentPivotMagnitude(aimPivotOffset);
            if (mag < 0.05f)
            {
                float drawSize = useHighContrastReticle
                    ? Mathf.Clamp(Screen.height * 0.044f, 36f, 58f)
                    : tex.width;
                float drawHeight = useHighContrastReticle ? drawSize : tex.height;

                Color prevColor = GUI.color;
                GUI.color = Color.white;
                GUI.DrawTexture(
                    new Rect(
                        (Screen.width - drawSize) * 0.5f,
                        (Screen.height - drawHeight) * 0.5f,
                        drawSize,
                        drawHeight),
                    tex,
                    ScaleMode.ScaleToFit,
                    true);
                GUI.color = prevColor;
            }
        }
    }
}