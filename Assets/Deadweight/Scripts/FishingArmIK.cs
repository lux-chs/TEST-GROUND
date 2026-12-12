using UnityEngine;

/// <summary>
/// Procedural two-handed fishing rod pose and arm IK controller.
/// Drives a natural, anatomically reachable angler stance across every fishing phase:
/// Idle/Ready -> Charging wind-up -> Crisp cast whip -> Waiting -> Bite yank -> Fighting/Reeling (with left-hand reel crank) -> Catch lift.
/// Accounts for wrist-to-palm offset, character arm reach, and exposes the live solved palm grip pose
/// so HotbarManager locks the rod cleanly into both hands with zero floating or misalignment.
/// </summary>
[DefaultExecutionOrder(10)]
[RequireComponent(typeof(Animator))]
public class FishingArmIK : MonoBehaviour
{
    public enum LeftHandGripMode
    {
        Foregrip,
        ButtGrip,
        ReelCrank
    }

    [Header("Blend & Smoothing")]
    [SerializeField] private float blendSpeed = 9f;
    [SerializeField] private float poseSmoothSpeed = 12f;

    [Header("Right-Hand Palm Grip (Player Local Space)")]
    [SerializeField] private Vector3 readyGripLocalPos = new Vector3(0.06f, 1.09f, 0.17f);
    [SerializeField] private Vector3 windupGripLocalPos = new Vector3(0.16f, 1.54f, 0.08f);
    [SerializeField] private Vector3 followThroughGripLocalPos = new Vector3(0.06f, 1.12f, 0.22f);
    [SerializeField] private Vector3 reelGripLocalPos = new Vector3(0.08f, 1.10f, 0.17f);
    [SerializeField] private Vector3 catchLiftGripLocalPos = new Vector3(0.07f, 1.25f, 0.17f);

    [Header("Two-Handed Spacing & Palm Geometry")]
    [SerializeField] private float foregripDistance = 0.15f;
    [SerializeField] private float buttGripDistance = 0.14f;
    [SerializeField] private float reelCrankRadius = 0.065f;
    [SerializeField] private float reelCrankSpeed = 13.5f;
    [SerializeField] private float palmSurfaceOffset = 0.024f;

    private Animator animator;
    private HotbarManager hotbarManager;
    private FishingController fishingController;

    private Transform rightUpperArmBone;
    private Transform rightForeArmBone;
    private Transform rightHandBone;
    private Transform rightIndexBone;
    private Transform leftUpperArmBone;
    private Transform leftForeArmBone;
    private Transform leftHandBone;
    private Transform leftIndexBone;
    private bool handBonesCached;

    private float rightArmMaxReach = 0.43f;
    private float leftArmMaxReach = 0.43f;
    private float rightPalmForwardDist = 0.096f;
    private float leftPalmForwardDist = 0.102f;

    private float ikWeight;
    private Vector3 currentGripLocalPos;
    private float currentPitchDeg = 26f;
    private float currentYawDeg = -12f;
    private float currentRollDeg;
    private float crankPhase;
    private float castWhipTimer;
    private bool wasCasting;

    private LeftHandGripMode activeLeftGripMode = LeftHandGripMode.Foregrip;
    private LeftHandGripMode previousLeftGripMode = LeftHandGripMode.Foregrip;
    private float leftModeStableWeight = 1f;

    // World-space target pose & last solved IK orientations
    private bool hasValidRodPose;
    private Vector3 worldGripPos;
    private Vector3 worldRodForward = Vector3.forward;
    private Vector3 worldRodUp = Vector3.up;
    private Quaternion lastRightHandIKRot = Quaternion.identity;
    private Quaternion lastLeftHandIKRot = Quaternion.identity;
    private bool hasAppliedIKThisFrame;

    public bool HasActiveRodPose => hasValidRodPose && ikWeight > 0.05f;
    public float ActiveWeight => ikWeight;
    public Vector3 WorldGripPosition => worldGripPos;
    public Vector3 WorldRodForward => worldRodForward;
    public Vector3 WorldRodUp => worldRodUp;
    public LeftHandGripMode ActiveLeftGripMode => activeLeftGripMode;

    private void Awake()
    {
        UpgradeLegacySerializedDefaults();

        animator = GetComponent<Animator>();
        hotbarManager = FindAnyObjectByType<HotbarManager>();
        fishingController = GetComponent<FishingController>();
        if (fishingController == null) fishingController = GetComponentInParent<FishingController>();
        if (fishingController == null) fishingController = FindAnyObjectByType<FishingController>();
        currentGripLocalPos = readyGripLocalPos;

        CacheHandBones();
    }

    private void UpgradeLegacySerializedDefaults()
    {
        // Upgrade older scene-serialized poses (readyGripLocalPos=(0.18,1.02,0.36), foregripDistance=0.22,
        // reelCrankRadius=0.115) which exceeded the Fisherman rig's 0.437m arm length.
        if (readyGripLocalPos.z > 0.28f || readyGripLocalPos.x > 0.13f)
        {
            readyGripLocalPos = new Vector3(0.06f, 1.09f, 0.17f);
            windupGripLocalPos = new Vector3(0.16f, 1.54f, 0.08f);
            followThroughGripLocalPos = new Vector3(0.06f, 1.12f, 0.22f);
            reelGripLocalPos = new Vector3(0.08f, 1.10f, 0.17f);
            catchLiftGripLocalPos = new Vector3(0.07f, 1.25f, 0.17f);
        }
        if (foregripDistance > 0.19f || foregripDistance < 0.08f)
        {
            foregripDistance = 0.15f;
        }
        if (buttGripDistance <= 0.01f || buttGripDistance > 0.20f)
        {
            buttGripDistance = 0.14f;
        }
        if (reelCrankRadius > 0.09f)
        {
            reelCrankRadius = 0.065f;
        }
        if (palmSurfaceOffset <= 0.001f)
        {
            palmSurfaceOffset = 0.024f;
        }
    }

    private void CacheHandBones()
    {
        if (animator == null || !animator.isHuman) return;

        rightUpperArmBone = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rightForeArmBone = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
        rightIndexBone = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        if (rightIndexBone == null) rightIndexBone = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        if (rightIndexBone == null) rightIndexBone = FindChildRecursive(rightHandBone, "mixamorig:RightHandIndex1");
        if (rightIndexBone == null && rightHandBone != null && rightHandBone.childCount > 0)
        {
            rightIndexBone = rightHandBone.GetChild(0);
        }

        leftUpperArmBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        leftForeArmBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        leftHandBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        leftIndexBone = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
        if (leftIndexBone == null) leftIndexBone = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        if (leftIndexBone == null) leftIndexBone = FindChildRecursive(leftHandBone, "mixamorig:LeftHandIndex1");
        if (leftIndexBone == null && leftHandBone != null && leftHandBone.childCount > 0)
        {
            leftIndexBone = leftHandBone.GetChild(0);
        }

        MeasureRigDimensions();
        handBonesCached = rightHandBone != null && leftHandBone != null;
    }

    private void MeasureRigDimensions()
    {
        if (rightUpperArmBone != null && rightForeArmBone != null && rightHandBone != null)
        {
            float len = Vector3.Distance(rightUpperArmBone.position, rightForeArmBone.position)
                        + Vector3.Distance(rightForeArmBone.position, rightHandBone.position);
            if (len > 0.18f && len < 1.2f) rightArmMaxReach = len;
        }

        if (leftUpperArmBone != null && leftForeArmBone != null && leftHandBone != null)
        {
            float len = Vector3.Distance(leftUpperArmBone.position, leftForeArmBone.position)
                        + Vector3.Distance(leftForeArmBone.position, leftHandBone.position);
            if (len > 0.18f && len < 1.2f) leftArmMaxReach = len;
        }

        if (rightHandBone != null && rightIndexBone != null)
        {
            float d = Vector3.Distance(rightHandBone.position, rightIndexBone.position);
            if (d > 0.03f && d < 0.25f) rightPalmForwardDist = Mathf.Clamp(d * 0.72f, 0.055f, 0.12f);
        }

        if (leftHandBone != null && leftIndexBone != null)
        {
            float d = Vector3.Distance(leftHandBone.position, leftIndexBone.position);
            if (d > 0.03f && d < 0.25f) leftPalmForwardDist = Mathf.Clamp(d * 0.70f, 0.055f, 0.12f);
        }
    }

    private void Update()
    {
        hasAppliedIKThisFrame = false;

        if (!handBonesCached) CacheHandBones();
        if (hotbarManager == null) hotbarManager = FindAnyObjectByType<HotbarManager>();
        if (fishingController == null)
        {
            fishingController = GetComponent<FishingController>();
            if (fishingController == null) fishingController = GetComponentInParent<FishingController>();
            if (fishingController == null) fishingController = FindAnyObjectByType<FishingController>();
        }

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
        float targetPitch = 26f;   // degrees above horizontal (+ = upward, >90 = overhead behind)
        float targetYaw = -12f;    // slight natural inward angle so both hands reach the shaft comfortably
        float targetRoll = 0f;
        float smooth = poseSmoothSpeed;

        float t = Time.time;

        if (isCatching)
        {
            targetLocalPos = catchLiftGripLocalPos;
            targetPitch = 60f;
            targetYaw = -10f;
            smooth = 10f;
            activeLeftGripMode = LeftHandGripMode.Foregrip;
        }
        else
        {
            switch (state)
            {
                case FishingController.FishingState.Idle:
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, Mathf.Sin(t * 1.6f) * 0.010f, 0f);
                    targetPitch = 26f + Mathf.Sin(t * 1.4f) * 1.6f;
                    targetYaw = -12f + Mathf.Sin(t * 0.9f) * 1.4f;
                    activeLeftGripMode = LeftHandGripMode.Foregrip;
                    break;

                case FishingController.FishingState.Charging:
                    // Smooth overhead cast wind-up proportional to charge progress
                    float easedCharge = Mathf.SmoothStep(0f, 1f, charge);
                    targetLocalPos = Vector3.Lerp(readyGripLocalPos, windupGripLocalPos, easedCharge);
                    targetPitch = Mathf.Lerp(28f, 108f, easedCharge);
                    targetYaw = Mathf.Lerp(-10f, 4f, easedCharge);
                    targetRoll = Mathf.Lerp(0f, -8f, easedCharge);
                    smooth = 14f;
                    activeLeftGripMode = LeftHandGripMode.ButtGrip;
                    break;

                case FishingController.FishingState.Casting:
                    castWhipTimer += dt;
                    // Quick forward whip from windup (0..0.16s), then damped settle to ready forward angle
                    if (castWhipTimer < 0.16f)
                    {
                        float p = castWhipTimer / 0.16f;
                        targetLocalPos = Vector3.Lerp(windupGripLocalPos, followThroughGripLocalPos, p);
                        targetPitch = Mathf.Lerp(108f, 18f, p * p);
                        targetYaw = Mathf.Lerp(4f, -10f, p);
                        smooth = 28f;
                        activeLeftGripMode = LeftHandGripMode.ButtGrip;
                    }
                    else
                    {
                        targetLocalPos = Vector3.Lerp(followThroughGripLocalPos, readyGripLocalPos, Mathf.Clamp01((castWhipTimer - 0.16f) / 0.35f));
                        targetPitch = 28f;
                        targetYaw = -11f;
                        smooth = 10f;
                        activeLeftGripMode = castWhipTimer < 0.28f ? LeftHandGripMode.ButtGrip : LeftHandGripMode.Foregrip;
                    }
                    break;

                case FishingController.FishingState.Waiting:
                    float nibbleDip = isNibble ? -8f * Mathf.Abs(Mathf.Sin(t * 22f)) : 0f;
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, Mathf.Sin(t * 1.5f) * 0.008f + nibbleDip * 0.0015f, 0.01f);
                    targetPitch = 28f + Mathf.Sin(t * 1.3f) * 1.4f + nibbleDip;
                    targetYaw = -11f + ComputeBobberLocalYaw(10f);
                    activeLeftGripMode = LeftHandGripMode.Foregrip;
                    break;

                case FishingController.FishingState.Hooked:
                    // Sharp downward rod-tip bite yank + rattle (kept cleanly within two-handed arm reach)
                    float biteShake = Mathf.Sin(t * 36f) * 4.2f;
                    targetLocalPos = readyGripLocalPos + new Vector3(0f, -0.025f + Mathf.Sin(t * 32f) * 0.012f, 0.02f);
                    targetPitch = 14f + biteShake;
                    targetYaw = -10f + ComputeBobberLocalYaw(12f) + Mathf.Cos(t * 28f) * 3.0f;
                    smooth = 22f;
                    activeLeftGripMode = LeftHandGripMode.Foregrip;
                    break;

                case FishingController.FishingState.Reeling:
                    float fightSway = isThrashing ? Mathf.Sin(t * 10.5f) * 14f : Mathf.Sin(t * 3.6f) * 5.0f;
                    float tremble = (0.35f + tension * 1.5f) * (isThrashing ? 2.2f : 1.0f);
                    float pitchJitter = Mathf.Sin(t * 34f) * tremble * 1.6f;
                    float yawJitter = Mathf.Cos(t * 29f) * tremble * 1.2f;

                    // Dynamic angler rod-pumping rhythm while reeling
                    float reelPump = isActivelyReeling ? Mathf.Sin(t * 4.4f) : 0f;
                    float pullBack = isActivelyReeling ? (-0.045f - reelPump * 0.025f) : 0.0f;
                    float liftUp = isActivelyReeling ? (0.065f + reelPump * 0.040f) : 0.005f;
                    targetLocalPos = reelGripLocalPos + new Vector3(fightSway * 0.0025f, liftUp, pullBack);
                    targetPitch = (isActivelyReeling ? (46f + reelPump * 7.5f) : 32f) + (isThrashing ? -8f : 0f) + pitchJitter;
                    targetYaw = -10f + ComputeBobberLocalYaw(16f) + fightSway + yawJitter;
                    targetRoll = -fightSway * 0.45f;
                    smooth = 16f;
                    activeLeftGripMode = LeftHandGripMode.ReelCrank;

                    if (isActivelyReeling)
                    {
                        crankPhase += dt * reelCrankSpeed * (isThrashing ? 0.72f : 1.25f);
                    }
                    else
                    {
                        crankPhase += dt * reelCrankSpeed * 0.18f;
                    }
                    break;
            }
        }

        if (activeLeftGripMode != previousLeftGripMode)
        {
            previousLeftGripMode = activeLeftGripMode;
            leftModeStableWeight = 0f;
        }
        else if (activeLeftGripMode != LeftHandGripMode.ReelCrank)
        {
            leftModeStableWeight = Mathf.MoveTowards(leftModeStableWeight, 1f, dt * 6.5f);
        }
        else
        {
            leftModeStableWeight = 0f;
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
        // Pitch > 90 smoothly arcs overhead behind the shoulder during cast windup without flipping.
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

    /// <summary>
    /// Computes the exact world-space rod grip position and forward axis directly from the solved
    /// Animator hand bones so the rod shaft stays centered inside both palms with zero gap or drift.
    /// Call from LateUpdate (after OnAnimatorIK has finished).
    /// </summary>
    public bool TryGetSolvedGripPose(out Vector3 solvedRightPalmWorld, out Vector3 solvedRodForward, out Vector3 solvedRodUp)
    {
        solvedRightPalmWorld = worldGripPos;
        solvedRodForward = worldRodForward;
        solvedRodUp = worldRodUp;

        if (!HasActiveRodPose) return false;
        if (!handBonesCached) CacheHandBones();
        if (rightHandBone == null) return true;

        // Compute the true world center of the right palm hollow from the solved wrist bone
        Vector3 rFingerDir = GetLiveFingerDirection(rightHandBone, rightIndexBone, lastRightHandIKRot);
        Vector3 rPalmOut = hasAppliedIKThisFrame ? -(lastRightHandIKRot * Vector3.up) : -rightHandBone.forward;
        solvedRightPalmWorld = rightHandBone.position
                               + rFingerDir * rightPalmForwardDist
                               + rPalmOut * palmSurfaceOffset;

        // During two-handed shaft holds (Foregrip or ButtGrip), align the rod axis directly through both solved palms
        if (leftHandBone != null && activeLeftGripMode != LeftHandGripMode.ReelCrank && ikWeight > 0.65f && leftModeStableWeight > 0.05f)
        {
            Vector3 lFingerDir = GetLiveFingerDirection(leftHandBone, leftIndexBone, lastLeftHandIKRot);
            Vector3 lPalmOut = hasAppliedIKThisFrame ? -(lastLeftHandIKRot * Vector3.up) : -leftHandBone.forward;
            Vector3 solvedLeftPalmWorld = leftHandBone.position
                                          + lFingerDir * leftPalmForwardDist
                                          + lPalmOut * palmSurfaceOffset;

            Vector3 handSpan = activeLeftGripMode == LeftHandGripMode.ButtGrip
                ? (solvedRightPalmWorld - solvedLeftPalmWorld)
                : (solvedLeftPalmWorld - solvedRightPalmWorld);

            if (handSpan.sqrMagnitude > 0.0049f) // >= 7 cm separation
            {
                Vector3 spanDir = handSpan.normalized;
                if (Vector3.Dot(spanDir, worldRodForward) > 0.6f)
                {
                    float lockWeight = Mathf.InverseLerp(0.65f, 0.92f, ikWeight) * leftModeStableWeight;
                    solvedRodForward = Vector3.Slerp(worldRodForward, spanDir, lockWeight).normalized;
                }
            }
        }

        Vector3 projectedUp = Vector3.ProjectOnPlane(worldRodUp, solvedRodForward);
        if (projectedUp.sqrMagnitude > 0.0001f)
        {
            solvedRodUp = projectedUp.normalized;
        }

        return true;
    }

    private static Vector3 GetLiveFingerDirection(Transform handBone, Transform indexBone, Quaternion fallbackIKRot)
    {
        if (handBone != null && indexBone != null)
        {
            Vector3 diff = indexBone.position - handBone.position;
            if (diff.sqrMagnitude > 0.0001f) return diff.normalized;
        }
        return fallbackIKRot * Vector3.forward;
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || !animator.isHuman || ikWeight <= 0.001f) return;
        // Apply on Base Layer (Layer 0, which has iKPass = true)
        if (layerIndex != 0) return;

        if (!handBonesCached) CacheHandBones();
        MeasureRigDimensions();
        ComputeWorldPose();

        FishingController.FishingState state = fishingController != null
            ? fishingController.CurrentState
            : FishingController.FishingState.Idle;
        bool isActivelyReeling = fishingController != null && fishingController.IsActivelyReeling;
        bool isReelingState = activeLeftGripMode == LeftHandGripMode.ReelCrank;

        Vector3 rodRight = Vector3.Cross(worldRodUp, worldRodForward).normalized;
        if (rodRight.sqrMagnitude < 0.001f) rodRight = transform.right;

        // In Unity Humanoid IK goal space:
        //   +Z = wrist -> fingertips
        //   +Y = back of hand (dorsal), so -Y = out of palm
        //   -X = right thumb / +X = left thumb
        //
        // 1. RIGHT HAND: palm (-Y) cradles the rod handle from underneath-right, thumb (-X) runs forward along
        //    the top of the shaft, and curled fingers (+Z) wrap across and up around the handle.
        Vector3 rightFingersDir = (-rodRight * 0.82f - worldRodUp * 0.15f + worldRodForward * 0.55f).normalized;
        Vector3 rightBackOfHandDir = (rodRight * 0.45f - worldRodUp * 0.82f + worldRodForward * 0.35f).normalized;
        Quaternion rightHandRot = Quaternion.LookRotation(rightFingersDir, rightBackOfHandDir);
        lastRightHandIKRot = rightHandRot;

        Vector3 rightWristPos = worldGripPos - rightHandRot * new Vector3(0f, -palmSurfaceOffset, rightPalmForwardDist);
        rightWristPos = ClampToArmReach(rightUpperArmBone, rightWristPos, rightArmMaxReach * 0.96f);

        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.RightHand, rightWristPos);
        animator.SetIKRotation(AvatarIKGoal.RightHand, rightHandRot);

        // 2. LEFT HAND: wraps cleanly around the foregrip/butt shaft with palm (-Y) cradling from underneath-left,
        //    or cranks the spinning reel handle on the left side while Reeling.
        Vector3 leftPalmTarget;
        Quaternion leftHandRot;
        float leftPalmOffsetY = palmSurfaceOffset;

        if (isReelingState)
        {
            float reelFwd = 0.10f;
            float reelDrop = 0.065f;
            if (hotbarManager != null && hotbarManager.TryGetEquippedReelLocalOffsetFromGrip(out float measuredFwd, out float measuredDrop))
            {
                reelFwd = measuredFwd;
                reelDrop = measuredDrop;
            }

            Vector3 reelCenter = worldGripPos + worldRodForward * reelFwd - worldRodUp * reelDrop - rodRight * 0.068f;
            float radius = isActivelyReeling ? Mathf.Clamp(reelCrankRadius, 0.045f, 0.075f) : Mathf.Clamp(reelCrankRadius * 0.38f, 0.02f, 0.035f);
            Vector3 crankOffset = (worldRodForward * Mathf.Cos(crankPhase) + worldRodUp * Mathf.Sin(crankPhase)) * radius;
            leftPalmTarget = reelCenter + crankOffset;

            // Left palm (-Y) faces right (+rodRight) onto the reel crank knob with thumb (+X) up (+worldRodUp)
            Vector3 crankFingersDir = (rodRight * 0.55f + worldRodForward * 0.83f).normalized;
            Vector3 crankBackOfHandDir = (-rodRight * 0.83f + worldRodForward * 0.55f).normalized;
            leftHandRot = Quaternion.LookRotation(crankFingersDir, crankBackOfHandDir);
            leftPalmOffsetY = 0.020f;
        }
        else if (activeLeftGripMode == LeftHandGripMode.ButtGrip)
        {
            // Both hands grip lower handle during overhead windup & forward whip cast
            leftPalmTarget = worldGripPos - worldRodForward * buttGripDistance;
            Vector3 leftFingersDir = (rodRight * 0.82f - worldRodUp * 0.15f + worldRodForward * 0.55f).normalized;
            Vector3 leftBackOfHandDir = (-rodRight * 0.45f - worldRodUp * 0.82f + worldRodForward * 0.35f).normalized;
            leftHandRot = Quaternion.LookRotation(leftFingersDir, leftBackOfHandDir);
        }
        else
        {
            // Natural two-handed angler hold: left palm wraps around the foregrip ahead of the reel
            leftPalmTarget = worldGripPos + worldRodForward * foregripDistance;
            Vector3 leftFingersDir = (rodRight * 0.82f - worldRodUp * 0.15f + worldRodForward * 0.55f).normalized;
            Vector3 leftBackOfHandDir = (-rodRight * 0.45f - worldRodUp * 0.82f + worldRodForward * 0.35f).normalized;
            leftHandRot = Quaternion.LookRotation(leftFingersDir, leftBackOfHandDir);
        }

        lastLeftHandIKRot = leftHandRot;

        Vector3 leftWristPos = leftPalmTarget - leftHandRot * new Vector3(0f, -leftPalmOffsetY, leftPalmForwardDist);
        leftWristPos = ClampToArmReach(leftUpperArmBone, leftWristPos, leftArmMaxReach * 0.96f);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, ikWeight);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, leftWristPos);
        animator.SetIKRotation(AvatarIKGoal.LeftHand, leftHandRot);

        hasAppliedIKThisFrame = true;

        // 3. ELBOW HINTS: keep arms bent naturally outside the torso and pump the left elbow smoothly while cranking
        bool isOverhead = currentPitchDeg > 70f;
        float leftCrankElbowY = isReelingState && isActivelyReeling ? Mathf.Sin(crankPhase) * 0.055f : 0f;
        float leftCrankElbowZ = isReelingState && isActivelyReeling ? Mathf.Cos(crankPhase) * 0.045f : 0f;
        Vector3 rightElbowLocal = isOverhead ? new Vector3(0.38f, 1.38f, 0.10f) : new Vector3(0.34f, 1.04f, 0.04f);
        Vector3 leftElbowLocal = isOverhead
            ? new Vector3(-0.28f, 1.32f, 0.12f)
            : new Vector3(-0.32f, 1.04f + leftCrankElbowY, 0.06f + leftCrankElbowZ);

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

    private static Vector3 ClampToArmReach(Transform shoulderBone, Vector3 targetWristWorld, float maxReach)
    {
        if (shoulderBone == null || maxReach <= 0.05f) return targetWristWorld;

        Vector3 shoulderPos = shoulderBone.position;
        Vector3 delta = targetWristWorld - shoulderPos;
        float dist = delta.magnitude;
        if (dist > maxReach && dist > 0.0001f)
        {
            return shoulderPos + (delta / dist) * maxReach;
        }
        return targetWristWorld;
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == targetName) return child;
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }
}
