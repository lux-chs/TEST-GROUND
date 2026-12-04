using UnityEngine;
using System.Collections;

// AimBehaviour inherits from GenericBehaviour. This class corresponds to aim and strafe behaviour.
public class AimBehaviourBasic : GenericBehaviour
{
    [Header("Input Settings")]
    public string aimButton = "Aim";                                      // Default aim button axis or fallback to mouse 1.
    public string shoulderButton = "Aim Shoulder";                        // Switch shoulders button.

    [Header("Camera & Visuals")]
    public Texture2D crosshair;                                           // Crosshair texture drawn at center screen.
    public float aimTurnSmoothing = 0.15f;                                // Speed of turn response when aiming to match camera facing.

    [Tooltip("Pivot offset: controls the height and look-target anchor relative to player origin.")]
    public Vector3 aimPivotOffset = new Vector3(-0.5f, 1.2f, 0f);         // Negative X = left shoulder view

    [Tooltip("Cam offset: Z controls how far behind the player the camera sits. More negative = further back.")]
    public Vector3 aimCamOffset = new Vector3(-0.4f, 0.4f, -1.4f);      // Further behind the shoulder

    [Header("Aim Pitch Alignment")]
    [Tooltip("Drag mixamorig:Spine1 or mixamorig:Spine2 here from the character hierarchy.")]
    public Transform spineBone;                                           // Spine bone to rotate vertically with camera pitch.
    [Range(0.1f, 1.5f)]
    public float pitchWeight = 0.8f;                                      // How strongly the spine tilts with camera angle.
    public bool invertPitch = true;                                       // Invert to ensure looking up bends the spine up.
    public enum PitchAxis { X, Y, Z }
    public PitchAxis bonePitchAxis = PitchAxis.X;                         // Bone local axis that bends forward/backward.

    private int aimBool;                                                  // Animator parameter hash for Aim.
    private bool aim;                                                     // State boolean for aim.
    public bool IsAiming => aim;
    private Coroutine activeAimCoroutine;
    private HotbarManager hotbarManager;

    // Start is always called after any Awake functions.
    void Start()
    {
        // Set up the references.
        aimBool = Animator.StringToHash("Aim");
        hotbarManager = FindAnyObjectByType<HotbarManager>();
    }

    // Update is used to set features regardless of the active behaviour.
    void Update()
    {
        if (BlackwaterInputGuard.IsUiBlockingGameplay)
        {
            if (aim || activeAimCoroutine != null)
            {
                DisableAimImmediately();
            }
            behaviourManager.GetAnim.SetBool(aimBool, false);
            return;
        }

        // Aiming is reserved for the unlocked rifle; other held items or carrying the cooler must not enter ADS.
        bool gunUnlocked = BlackwaterLoopManager.Instance == null || BlackwaterLoopManager.Instance.gunUnlocked;
        bool carryingCooler = FishBoxChest.Instance != null && FishBoxChest.Instance.IsCarriedByPlayer;
        bool hasRifle = gunUnlocked && !carryingCooler && hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.Rifle);
        bool hasFishingRod = hotbarManager != null && hotbarManager.HasItemTypeEquipped(ItemType.FishingRod);
        if (hasFishingRod || !hasRifle)
        {
            if (aim || activeAimCoroutine != null)
            {
                DisableAimImmediately();
            }
            else
            {
                canSprint = true;
            }
            behaviourManager.GetAnim.SetBool(aimBool, false);
            return;
        }

        bool wantsAim = (Input.GetAxisRaw(aimButton) != 0) || Input.GetMouseButton(1);

        // Activate aim
        if (wantsAim && !aim)
        {
            if (activeAimCoroutine != null) StopCoroutine(activeAimCoroutine);
            activeAimCoroutine = StartCoroutine(ToggleAimOn());
        }
        // Deactivate aim
        else if (!wantsAim && aim)
        {
            if (activeAimCoroutine != null) StopCoroutine(activeAimCoroutine);
            activeAimCoroutine = StartCoroutine(ToggleAimOff());
        }

        // No sprinting while aiming.
        canSprint = !aim;

        // Toggle camera aim position between left and right shoulders.
        if (aim && Input.GetButtonDown(shoulderButton))
        {
            aimCamOffset.x = aimCamOffset.x * (-1);
            aimPivotOffset.x = aimPivotOffset.x * (-1);
        }

        // Set aim boolean on the Animator Controller.
        behaviourManager.GetAnim.SetBool(aimBool, aim);
    }

    private void DisableAimImmediately()
    {
        if (activeAimCoroutine != null)
        {
            StopCoroutine(activeAimCoroutine);
            activeAimCoroutine = null;
        }

        aim = false;
        canSprint = true;

        if (behaviourManager.GetCamScript != null)
        {
            behaviourManager.GetCamScript.ResetTargetOffsets();
            behaviourManager.GetCamScript.ResetMaxVerticalAngle();
        }

        behaviourManager.RevokeOverridingBehaviour(this);
    }

    // Co-routine to start aiming mode cleanly without duplicate firing.
    private IEnumerator ToggleAimOn()
    {
        aim = true;

        if (behaviourManager.GetTempLockStatus(this.behaviourCode) || behaviourManager.IsOverriding(this))
        {
            aim = false;
            yield break;
        }

        // Ensure negative X values for default Left-Shoulder aiming
        aimCamOffset.x = -Mathf.Abs(aimCamOffset.x);
        aimPivotOffset.x = -Mathf.Abs(aimPivotOffset.x);

        behaviourManager.GetAnim.SetFloat(speedFloat, 0);
        behaviourManager.OverrideWithBehaviour(this);

        yield return null;
    }

    // Co-routine to end aiming mode and restore camera.
    private IEnumerator ToggleAimOff()
    {
        aim = false;

        if (behaviourManager.GetCamScript != null)
        {
            behaviourManager.GetCamScript.ResetTargetOffsets();
            behaviourManager.GetCamScript.ResetMaxVerticalAngle();
        }

        behaviourManager.RevokeOverridingBehaviour(this);
        yield return null;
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

    // Rotate the player horizontally to face camera view.
    void Rotating()
    {
        Vector3 forward = behaviourManager.playerCamera.TransformDirection(Vector3.forward);
        forward.y = 0.0f;
        forward = forward.normalized;

        Quaternion targetRotation = Quaternion.Euler(0, behaviourManager.GetCamScript.GetH, 0);
        float minSpeed = Quaternion.Angle(transform.rotation, targetRotation) * aimTurnSmoothing;

        behaviourManager.SetLastDirection(forward);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, minSpeed * Time.deltaTime);
    }

    // Tilts the upper spine bone up and down to match camera pitch.
    void ApplyVerticalSpinePitch()
    {
        if (spineBone == null || behaviourManager.playerCamera == null)
            return;

        float camPitch = behaviourManager.playerCamera.transform.eulerAngles.x;

        // Wrap angle from [0, 360] to [-180, 180]
        if (camPitch > 180f) camPitch -= 360f;

        // Invert pitch direction
        if (invertPitch) camPitch = -camPitch;

        float calculatedAngle = camPitch * pitchWeight;

        // Apply pitch around chosen bone axis
        Vector3 pitchEuler = Vector3.zero;
        switch (bonePitchAxis)
        {
            case PitchAxis.X: pitchEuler = new Vector3(calculatedAngle, 0f, 0f); break;
            case PitchAxis.Y: pitchEuler = new Vector3(0f, calculatedAngle, 0f); break;
            case PitchAxis.Z: pitchEuler = new Vector3(0f, 0f, calculatedAngle); break;
        }

        spineBone.localRotation *= Quaternion.Euler(pitchEuler);
    }

    // Draw the crosshair when aiming.
    void OnGUI()
    {
        if (crosshair && aim && behaviourManager.GetCamScript != null)
        {
            float mag = behaviourManager.GetCamScript.GetCurrentPivotMagnitude(aimPivotOffset);
            if (mag < 0.05f)
            {
                GUI.DrawTexture(new Rect(Screen.width / 2.0f - (crosshair.width * 0.5f),
                                         Screen.height / 2.0f - (crosshair.height * 0.5f),
                                         crosshair.width, crosshair.height), crosshair);
            }
        }
    }
}