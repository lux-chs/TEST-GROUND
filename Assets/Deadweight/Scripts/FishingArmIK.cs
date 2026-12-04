using UnityEngine;

/// <summary>
/// Procedural two-handed fishing rod pose and arm IK controller.
/// Drives a natural, readable angler stance across every fishing phase:
/// Idle/Ready -> Charging wind-up -> Crisp cast whip -> Waiting -> Bite yank -> Fighting/Reeling (with left-hand reel crank) -> Catch lift.
/// Exposes the authoritative world-space rod grip position and forward axis so HotbarManager locks the rod
/// cleanly into both hands with zero clipping or backward-pointing flips.
/// </summary>
[RequireComponent(typeof(Animator))]
public class FishingArmIK : MonoBehaviour
{
    [Header("Blend & Smoothing")]
    [SerializeField] private float blendSpeed = 9f;
    [SerializeField] private float poseSmoothSpeed = 12f;

    [Header("Right-Hand Base Grip (Player Local Space)")]
    [SerializeField] private Vector3 readyGripLocalPos = new Vector3(0.18f, 1.02f, 0.36f);
    [SerializeField] private Vector3 windupGripLocalPos = new Vector3(0.28f, 1.46f, 0.04f);
    [SerializeField] private Vector3 followThroughGripLocalPos = new Vector3(0.16f, 1.06f, 0.46f);
    [SerializeField] private Vector3 reelGripLocalPos = new Vector3(0.15f, 1.04f, 0.34f);
    [SerializeField] private Vector3 catchLiftGripLocalPos = new Vector3(0.20f, 1.34f, 0.32f);

    [Header("Two-Handed Spacing")]
    [SerializeField] private float foregripDistance = 0.22f;
    [SerializeField] private float reelCrankRadius = 0.055f;
    [SerializeField] private float reelCrankSpeed = 11f;

    private Animator animator;
    private HotbarManager hotbarManager;
    private FishingController fishingController;

    private float ikWeight;
    private Vector3 currentGripLocalPos;
    private float currentPitchDeg = 28f;
    private float currentYawDeg;
    private float currentRollDeg;
    private float crankPhase;
    private float castWhipTimer;
    private bool wasCasting;

    // World-space pose shared with HotbarManager so the rod aligns seamlessly with both hands
    private bool hasValidRodPose;
    private Vector3 worldGripPos;
    private Vector3 worldRodForward = Vector3.forward;
    private Vector3 worldRodUp = Vector3.up;

    public bool HasActiveRodPose => hasValidRodPose && ikWeight > 0.05f;
    public float ActiveWeight => ikWeight;
    public Vector3 WorldGripPosition => worldGripPos;
    public Vector3 WorldRodForward => worldRodForward;
    public Vector3 WorldRodUp => worldRodUp;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        hotbarManager = FindAnyObjectByType<HotbarManager>();
        fishingController = GetComponent<FishingController>() ?? FindAnyObjectByType<FishingController>();
        currentGripLocalPos = readyGripLocalPos;
    }

    private void Update()
    {
        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        if (fishingController == null) fishingController = GetComponent<FishingController>() ?? FindAnyObjectByType<FishingController>();

        bool suppressForFullBodyAnim = (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive)
                                       || PlayerWaterSwimming.IsPlayerSwimming
                                       || PlayerCarryPickupAnimator.IsPlayerPickingUpOrCarrying;

        bool hasRodEquipped = !suppressForFullBodyAnim &&
                              hotbarManager != null &&
                              hotbarManager.HasItemTypeEquipped(ItemType.FishingRod) &&
                              !hotbarManager.IsPlayerSprinting;

        float targetWeight = hasRodEquipped ? 1f : 0f;
        ikWeight = Mathf.MoveTowards(ikWeight, targetWeight, blendSpeed * Time.deltaTime);

        if (ikWeight <= 0.001f)
        {
            hasValidRodPose = false;
            wasCasting = false;
            return;
        }

        EvaluateRodPose(Time.deltaTime);
    }

    private void LateUpdate()
    {
        if (ikWeight > 0.001f)
        {
            ComputeWorldPose();
        }
    }

    private void EvaluateRodPose(float dt)
    {
        FishingController.FishingState state = fishingController != null
            ? fishingController.CurrentState
            : FishingController.FishingState.Idle;

        float charge = fishingController != null ? fishingController.ChargeProgress : 0f;
        float tension = fishingController != null ? fishingController.NormalizedTension : 0f;
        bool isActivelyReeling = fishingController != null && fishingController.IsActivelyReeling;
        bool isThrashing = fishingController != null && fishingController.IsFishThrashing;
        bool isNibble = fishingController != null && fishingController.IsNibbling;
        bool isCatching = fishingController != null && fishingController.IsCatchPullUp;

        if (state == FishingController.FishingState.Casting && !wasCasting)
        {
            castWhipTimer = 0f;
        }
        wasCasting = state == FishingController.FishingState.Casting;

        Vector3 targetLocalPos = readyGripLocalPos;
        float targetPitch = 28f; // degrees above horizontal (+ = upward, >90 = overhead behind)
        float targetYaw = 4f;    // slight natural outward angle to right
        float targetRoll = 0f;
        float smooth = poseSmoothSpeed;

        float t = Time.time;

        if (isCatching)
        {
            targetLocalPos = catchLiftGripLocalPos;
            targetPitch = 68f;
            targetYaw = -4f;
            smooth = 10f;
        }
        else
        {
            switch (state)
            {
                case FishingController.FishingState.Idle:
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, Mathf.Sin(t * 1.6f) * 0.012f, 0f);
                    targetPitch = 28f + Mathf.Sin(t * 1.4f) * 1.8f;
                    targetYaw = 5f + Mathf.Sin(t * 0.9f) * 1.5f;
                    break;

                case FishingController.FishingState.Charging:
                    // Smooth overhead cast wind-up proportional to charge progress
                    float easedCharge = Mathf.SmoothStep(0f, 1f, charge);
                    targetLocalPos = Vector3.Lerp(readyGripLocalPos, windupGripLocalPos, easedCharge);
                    targetPitch = Mathf.Lerp(32f, 118f, easedCharge);
                    targetYaw = Mathf.Lerp(4f, 14f, easedCharge);
                    targetRoll = Mathf.Lerp(0f, -10f, easedCharge);
                    smooth = 14f;
                    break;

                case FishingController.FishingState.Casting:
                    castWhipTimer += dt;
                    // Quick forward whip from windup (0..0.18s), then damped settle to ready forward angle
                    if (castWhipTimer < 0.16f)
                    {
                        float p = castWhipTimer / 0.16f;
                        targetLocalPos = Vector3.Lerp(windupGripLocalPos, followThroughGripLocalPos, p);
                        targetPitch = Mathf.Lerp(116f, 14f, p * p);
                        targetYaw = Mathf.Lerp(12f, 0f, p);
                        smooth = 28f;
                    }
                    else
                    {
                        targetLocalPos = Vector3.Lerp(followThroughGripLocalPos, readyGripLocalPos, Mathf.Clamp01((castWhipTimer - 0.16f) / 0.35f));
                        targetPitch = 30f;
                        targetYaw = 2f;
                        smooth = 10f;
                    }
                    break;

                case FishingController.FishingState.Waiting:
                    float nibbleDip = isNibble ? -9f * Mathf.Abs(Mathf.Sin(t * 22f)) : 0f;
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, Mathf.Sin(t * 1.5f) * 0.01f + nibbleDip * 0.002f, 0.02f);
                    targetPitch = 30f + Mathf.Sin(t * 1.3f) * 1.5f + nibbleDip;
                    targetYaw = ComputeBobberLocalYaw(12f);
                    break;

                case FishingController.FishingState.Hooked:
                    // Dramatic downward rod-tip bite yank + sharp rattle!
                    float biteShake = Mathf.Sin(t * 36f) * 4.5f;
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, -0.05f + Mathf.Sin(t * 32f) * 0.018f, 0.06f);
                    targetPitch = 12f + biteShake;
                    targetYaw = ComputeBobberLocalYaw(18f) + Mathf.Cos(t * 28f) * 3.5f;
                    smooth = 22f;
                    break;

                case FishingController.FishingState.Reeling:
                    float fightSway = isThrashing ? Mathf.Sin(t * 9.5f) * 14f : Mathf.Sin(t * 3.2f) * 4f;
                    float tremble = (0.25f + tension * 1.4f) * (isThrashing ? 2.2f : 1.0f);
                    float pitchJitter = Mathf.Sin(t * 34f) * tremble * 1.6f;
                    float yawJitter = Mathf.Cos(t * 29f) * tremble * 1.2f;

                    float pullBack = isActivelyReeling ? -0.06f : 0.01f;
                    float liftUp = isActivelyReeling ? 0.06f : 0.01f;
                    targetLocalPos = reelGripLocalPos + new Vector3(fightSway * 0.003f, liftUp, pullBack);
                    targetPitch = (isActivelyReeling ? 48f : 34f) + (isThrashing ? -7f : 0f) + pitchJitter;
                    targetYaw = ComputeBobberLocalYaw(22f) + fightSway + yawJitter;
                    targetRoll = -fightSway * 0.45f;
                    smooth = 15f;

                    if (isActivelyReeling)
                    {
                        crankPhase += dt * reelCrankSpeed * (isThrashing ? 0.65f : 1.15f);
                    }
                    break;
            }
        }

        float lerpT = 1f - Mathf.Exp(-smooth * dt);
        currentGripLocalPos = Vector3.Lerp(currentGripLocalPos, targetLocalPos, lerpT);
        currentPitchDeg = Mathf.Lerp(currentPitchDeg, targetPitch, lerpT);
        currentYawDeg = Mathf.Lerp(currentYawDeg, targetYaw, lerpT);
        currentRollDeg = Mathf.Lerp(currentRollDeg, targetRoll, lerpT);

        ComputeWorldPose();
    }

    private float ComputeBobberLocalYaw(float maxAngle)
    {
        if (fishingController == null || !fishingController.HasActiveBobber) return 0f;

        Vector3 toBobber = fishingController.ActiveBobberPosition - transform.position;
        toBobber.y = 0f;
        if (toBobber.sqrMagnitude < 0.04f) return 0f;

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;

        float signedAngle = Vector3.SignedAngle(fwd.normalized, toBobber.normalized, Vector3.up);
        return Mathf.Clamp(signedAngle * 0.55f, -maxAngle, maxAngle);
    }

    private void ComputeWorldPose()
    {
        worldGripPos = transform.TransformPoint(currentGripLocalPos);

        // Build rod direction from pitch (elevation above horizontal) and yaw in player space.
        // Pitch > 90 smoothly arcs overhead behind the shoulder during cast windup without flipping weirdly.
        float pitchRad = currentPitchDeg * Mathf.Deg2Rad;
        float yawRad = currentYawDeg * Mathf.Deg2Rad;

        Vector3 localDir = new Vector3(
            Mathf.Cos(pitchRad) * Mathf.Sin(yawRad),
            Mathf.Sin(pitchRad),
            Mathf.Cos(pitchRad) * Mathf.Cos(yawRad)).normalized;

        Vector3 localRight = new Vector3(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));
        Vector3 localUp = Vector3.Cross(localDir, localRight).normalized;
        if (localUp.sqrMagnitude < 0.001f) localUp = Vector3.up;
        if (Mathf.Abs(currentRollDeg) > 0.01f)
        {
            localUp = Quaternion.AngleAxis(currentRollDeg, localDir) * localUp;
        }

        worldRodForward = transform.TransformDirection(localDir).normalized;
        worldRodUp = transform.TransformDirection(localUp).normalized;
        hasValidRodPose = true;
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || !animator.isHuman || ikWeight <= 0.001f) return;
        // Apply on Base Layer (Layer 0, which has iKPass = true)
        if (layerIndex != 0) return;

        ComputeWorldPose();

        FishingController.FishingState state = fishingController != null
            ? fishingController.CurrentState
            : FishingController.FishingState.Idle;
        bool isActivelyReeling = fishingController != null && fishingController.IsActivelyReeling;
        bool isReelingState = state == FishingController.FishingState.Reeling;

        Vector3 rodRight = Vector3.Cross(worldRodUp, worldRodForward).normalized;
        if (rodRight.sqrMagnitude < 0.001f) rodRight = transform.right;

        // 1. RIGHT HAND: holds the main rod handle/reel seat firmly
        Vector3 rightHandPos = worldGripPos;
        Quaternion rightHandRot = Quaternion.LookRotation(worldRodForward, worldRodUp) * Quaternion.Euler(0f, 0f, -70f);

        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.RightHand, rightHandPos);
        animator.SetIKRotation(AvatarIKGoal.RightHand, rightHandRot);

        // 2. LEFT HAND: supports the foregrip in Idle/Charging/Casting/Waiting,
        //    or orbits the reel crank handle on the left side of the rod while Reeling!
        Vector3 leftHandPos;
        Quaternion leftHandRot;
        if (isReelingState)
        {
            Vector3 reelCenter = worldGripPos + worldRodForward * 0.14f - rodRight * 0.08f - worldRodUp * 0.03f;
            Vector3 crankOffset = (worldRodForward * Mathf.Cos(crankPhase) + worldRodUp * Mathf.Sin(crankPhase)) *
                                  (isActivelyReeling ? reelCrankRadius : reelCrankRadius * 0.35f);
            leftHandPos = reelCenter + crankOffset;
            leftHandRot = Quaternion.LookRotation(rodRight, worldRodUp) * Quaternion.Euler(0f, 0f, 65f);
        }
        else if (state == FishingController.FishingState.Charging || state == FishingController.FishingState.Casting)
        {
            // Both hands grip lower handle during overhead windup & whip cast
            leftHandPos = worldGripPos - worldRodForward * 0.12f - rodRight * 0.02f;
            leftHandRot = Quaternion.LookRotation(worldRodForward, worldRodUp) * Quaternion.Euler(0f, 0f, 75f);
        }
        else
        {
            // Natural two-handed angler hold: left hand steadies the foregrip ahead of the right hand
            leftHandPos = worldGripPos + worldRodForward * foregripDistance - rodRight * 0.015f;
            leftHandRot = Quaternion.LookRotation(worldRodForward, worldRodUp) * Quaternion.Euler(0f, 0f, 75f);
        }

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandPos);
        animator.SetIKRotation(AvatarIKGoal.LeftHand, leftHandRot);

        // 3. ELBOW HINTS: keep arms relaxed and anatomically natural (never twisting through torso)
        bool isOverhead = currentPitchDeg > 70f;
        Vector3 rightElbowLocal = isOverhead ? new Vector3(0.46f, 1.32f, 0.10f) : new Vector3(0.42f, 0.90f, 0.08f);
        Vector3 leftElbowLocal = isOverhead ? new Vector3(-0.34f, 1.24f, 0.14f) : new Vector3(-0.36f, 0.90f, 0.14f);

        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, ikWeight * 0.85f);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, transform.TransformPoint(rightElbowLocal));

        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, ikWeight * 0.85f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, transform.TransformPoint(leftElbowLocal));

        // 4. Subtle Head Look-At toward the water/bobber when actively fishing
        if (fishingController != null && fishingController.HasActiveBobber &&
            state != FishingController.FishingState.Idle)
        {
            animator.SetLookAtWeight(ikWeight * 0.55f, 0.12f, 0.55f, 0.35f, 0.6f);
            animator.SetLookAtPosition(fishingController.ActiveBobberPosition + Vector3.up * 0.2f);
        }
        else
        {
            animator.SetLookAtWeight(0f);
        }
    }
}
