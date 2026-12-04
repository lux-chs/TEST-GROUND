using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Coordinates the player's Mixamo Picking_Up (full-body one-shot) and Carrying (upper-body layer)
/// animations for picking up the Fish Cooler and dropped world items.
/// Auto-attached to the player GameObject on demand.
/// </summary>
public class PlayerCarryPickupAnimator : MonoBehaviour
{
    public const string CarryLayerName = "CarryLayer";

    public static PlayerCarryPickupAnimator Instance { get; private set; }
    public static bool IsPlayerPickingUp => Instance != null && Instance.isPickingUp;
    public static bool IsPlayerCarrying => Instance != null && Instance.isCarrying;
    public static bool IsPlayerPickingUpOrCarrying => IsPlayerPickingUp || IsPlayerCarrying;

    private Animator animator;
    private BasicBehaviour basicBehaviour;
    private MoveBehaviour moveBehaviour;
    private AimBehaviourBasic aimBehaviour;
    private Rigidbody playerRb;

    private int carryLayerIndex = -1;
    private float carryLayerWeight;
    private bool isCarrying;
    private bool isPickingUp;
    private Coroutine pickupRoutine;

    public bool IsCarrying => isCarrying;
    public bool IsPickingUp => isPickingUp;
    public Animator CachedAnimator => animator;

    public static PlayerCarryPickupAnimator GetOrAdd(Transform playerTransform)
    {
        if (playerTransform == null)
        {
            BasicBehaviour bb = FindAnyObjectByType<BasicBehaviour>();
            if (bb != null) playerTransform = bb.transform;
        }
        if (playerTransform == null) return null;

        PlayerCarryPickupAnimator comp = playerTransform.GetComponent<PlayerCarryPickupAnimator>();
        if (comp == null) comp = playerTransform.gameObject.AddComponent<PlayerCarryPickupAnimator>();
        comp.ResolveReferences();
        return comp;
    }

    void Awake()
    {
        Instance = this;
        ResolveReferences();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void ResolveReferences()
    {
        if (basicBehaviour == null) basicBehaviour = GetComponent<BasicBehaviour>();
        if (moveBehaviour == null) moveBehaviour = GetComponent<MoveBehaviour>();
        if (aimBehaviour == null) aimBehaviour = GetComponent<AimBehaviourBasic>();
        if (playerRb == null) playerRb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        if (animator != null && carryLayerIndex < 0)
        {
            carryLayerIndex = animator.GetLayerIndex(CarryLayerName);
        }
    }

    public void SetCarrying(bool carrying)
    {
        ResolveReferences();
        isCarrying = carrying;

        if (animator != null && HasParam(animator, "IsCarrying"))
        {
            animator.SetBool("IsCarrying", carrying);
        }
    }

    /// <summary>
    /// Faces the target, plays the Picking_Up animation, invokes onGrabMoment halfway through the bend,
    /// and restores movement cleanly once the player rises back up.
    /// </summary>
    public bool PlayPickupSequence(
        Vector3 targetWorldPos,
        float grabDelay = 0.26f,
        float recoveryDuration = 0.14f,
        Action onGrabMoment = null,
        Action onFinished = null)
    {
        ResolveReferences();
        if (isPickingUp) return false;

        if (pickupRoutine != null) StopCoroutine(pickupRoutine);
        pickupRoutine = StartCoroutine(PickupCoroutine(targetWorldPos, grabDelay, recoveryDuration, onGrabMoment, onFinished));
        return true;
    }

    private IEnumerator PickupCoroutine(
        Vector3 targetWorldPos,
        float grabDelay,
        float recoveryDuration,
        Action onGrabMoment,
        Action onFinished)
    {
        isPickingUp = true;

        bool wasBasicEnabled = basicBehaviour != null && basicBehaviour.enabled;
        bool wasMoveEnabled = moveBehaviour != null && moveBehaviour.enabled;
        bool wasAimEnabled = aimBehaviour != null && aimBehaviour.enabled;
        bool aboardBoat = BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard;

        // Lock player locomotion briefly so the bend-down animation plants feet cleanly
        if (!aboardBoat)
        {
            if (basicBehaviour != null) basicBehaviour.enabled = false;
            if (moveBehaviour != null) moveBehaviour.enabled = false;
        }
        if (aimBehaviour != null) aimBehaviour.enabled = false;

        if (playerRb != null && !playerRb.isKinematic)
        {
#if UNITY_6000_0_OR_NEWER
            playerRb.linearVelocity = new Vector3(0f, playerRb.linearVelocity.y, 0f);
#else
            playerRb.velocity = new Vector3(0f, playerRb.velocity.y, 0f);
#endif
        }

        // Smoothly face toward the target item on the XZ plane
        Vector3 flatDir = targetWorldPos - transform.position;
        flatDir.y = 0f;
        Quaternion startRot = transform.rotation;
        Quaternion targetRot = flatDir.sqrMagnitude > 0.0025f
            ? Quaternion.LookRotation(flatDir.normalized, Vector3.up)
            : startRot;

        if (animator != null)
        {
            SetFloatIfExists(animator, "Speed", 0f);
            SetFloatIfExists(animator, "H", 0f);
            SetFloatIfExists(animator, "V", 0f);

            if (HasParam(animator, "PickUp"))
            {
                animator.ResetTrigger("PickUp");
                animator.SetTrigger("PickUp");
            }
            if (animator.HasState(0, Animator.StringToHash("PickingUp")))
            {
                animator.CrossFadeInFixedTime("PickingUp", 0.10f, 0, 0f);
            }
        }

        float elapsed = 0f;
        float safeGrab = Mathf.Max(0.15f, grabDelay);
        while (elapsed < safeGrab)
        {
            elapsed += Time.deltaTime;
            float rotT = Mathf.Clamp01(elapsed / 0.16f);
            if (!aboardBoat)
            {
                transform.rotation = Quaternion.Slerp(startRot, targetRot, rotT);
            }
            yield return null;
        }

        try
        {
            onGrabMoment?.Invoke();
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }

        float recElapsed = 0f;
        float safeRec = Mathf.Max(0.06f, recoveryDuration);
        while (recElapsed < safeRec)
        {
            recElapsed += Time.deltaTime;
            yield return null;
        }

        isPickingUp = false;

        // Immediately blend Layer 0 back to Idle/Locomotion so root-motion walking is NEVER stalled by PickingUp tail frames
        if (animator != null && animator.HasState(0, Animator.StringToHash("Idle")))
        {
            animator.CrossFadeInFixedTime("Idle", 0.14f, 0);
        }

        // Restore player movement cleanly (respecting boat state or active cutscenes)
        bool stillBlocked = (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard)
                            || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive)
                            || BlackwaterInputGuard.IsCameraTransitionActive;
        if (!stillBlocked)
        {
            if (basicBehaviour != null && wasBasicEnabled) basicBehaviour.enabled = true;
            if (moveBehaviour != null && wasMoveEnabled) moveBehaviour.enabled = true;
            if (aimBehaviour != null && wasAimEnabled) aimBehaviour.enabled = true;
        }
        else if (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard)
        {
            if (aimBehaviour != null) aimBehaviour.enabled = true;
        }

        pickupRoutine = null;
        onFinished?.Invoke();
    }

    void Update()
    {
        ResolveReferences();
        if (animator == null) return;

        bool suppressCarry = isPickingUp
                             || PlayerWaterSwimming.IsPlayerSwimming
                             || (InsanityManager.Instance != null && InsanityManager.Instance.IsBedSequenceActive)
                             || (BoatController.ActiveBoat != null && BoatController.ActiveBoat.IsPlayerAboard);

        float targetWeight = (isCarrying && !suppressCarry) ? 1f : 0f;
        carryLayerWeight = Mathf.MoveTowards(carryLayerWeight, targetWeight, Time.deltaTime * 7.5f);

        if (carryLayerIndex >= 0 && carryLayerIndex < animator.layerCount)
        {
            animator.SetLayerWeight(carryLayerIndex, carryLayerWeight);
        }
    }

    private static bool HasParam(Animator anim, string paramName)
    {
        if (anim == null || !anim.isInitialized) return false;
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == paramName) return true;
        }
        return false;
    }

    private static void SetFloatIfExists(Animator anim, string paramName, float val)
    {
        if (HasParam(anim, paramName)) anim.SetFloat(paramName, val);
    }
}
