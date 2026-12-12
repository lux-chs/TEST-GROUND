using UnityEngine;

/// <summary>
/// Ensures smooth, zero-slip, zero-snag 3rd-person walking UP and DOWN basement staircases
/// for a root-motion + Rigidbody + CapsuleCollider player (BasicBehaviour / MoveBehaviour).
/// Includes smooth top-step cresting so the player never gets stuck on the final step.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BasementStairAssist : MonoBehaviour
{
    [Tooltip("Unit direction in world space pointing UP the staircase slope.")]
    public Vector3 worldClimbDirection = new Vector3(0f, 0.65f, 0.76f);

    [Tooltip("World Y height of the landing at the top of this stair flight.")]
    public float topLandingY = 0f;

    [Tooltip("Base climb speed along the stair ramp when walking/running up.")]
    public float walkClimbSpeed = 2.65f;

    [Tooltip("Climb speed along the stair ramp when sprinting up.")]
    public float sprintClimbSpeed = 4.0f;

    [Tooltip("Downward stick force when walking down stairs so the player stays planted.")]
    public float descendGroundStick = 3.0f;

    private BasicBehaviour activePlayer;
    private Rigidbody activeRb;
    private Collider activeCol;
    private Animator activeAnim;
    private int jumpBoolHash;
    private int overlapCount;

    private BasementDoor cachedDoor;

    void Awake()
    {
        jumpBoolHash = Animator.StringToHash("Jump");
    }

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    void FixedUpdate()
    {
        if (overlapCount <= 0 || activePlayer == null || activeRb == null) return;
        if (activeRb.isKinematic) return;

        // NEVER hijack player velocity outside a locked/closed cellar shed!
        if (cachedDoor == null) cachedDoor = BasementDoor.Instance ?? FindAnyObjectByType<BasementDoor>();
        if (cachedDoor != null && !cachedDoor.IsOpen) return;

        // Do not interfere if the player intentionally jumped
        if (activeAnim != null && activeAnim.GetBool(jumpBoolHash)) return;

        Vector3 upDir = worldClimbDirection.sqrMagnitude > 0.001f
            ? worldClimbDirection.normalized
            : Vector3.up;

        Vector3 flatUp = new Vector3(upDir.x, 0f, upDir.z);
        if (flatUp.sqrMagnitude < 0.001f) return;
        flatUp.Normalize();

#if UNITY_6000_0_OR_NEWER
        Vector3 vel = activeRb.linearVelocity;
#else
        Vector3 vel = activeRb.velocity;
#endif

        float footY = activeCol != null ? activeCol.bounds.min.y : activePlayer.transform.position.y;

        if (!activePlayer.IsMoving())
        {
            // Prevent gravity from sliding the CapsuleCollider backward down the ramp while standing still
            float downhillSpeed = Vector3.Dot(vel, -upDir);
            if (downhillSpeed > 0f)
            {
                vel += upDir * downhillSpeed;
            }
            vel.x *= 0.2f;
            vel.z *= 0.2f;
            if (vel.y < 0f && footY < topLandingY - 0.02f) vel.y = 0f;
            SetVelocity(activeRb, vel);
            return;
        }

        Vector3 moveForward = activePlayer.transform.forward;
        moveForward.y = 0f;
        if (moveForward.sqrMagnitude < 0.001f) return;
        moveForward.Normalize();

        float align = Vector3.Dot(moveForward, flatUp);

        if (align > 0.15f)
        {
            float baseSpeed = (activePlayer.IsSprinting() ? sprintClimbSpeed : walkClimbSpeed) * Mathf.Clamp01(align * 1.3f);

            if (footY >= topLandingY - 0.03f)
            {
                // Already crested the top step: glide horizontally onto the landing with zero bounce
                Vector3 landingVel = flatUp * baseSpeed;
                landingVel.y = Mathf.Min(vel.y, 0f);
                vel = Vector3.Lerp(vel, landingVel, 0.55f);
            }
            else
            {
                // Climbing the ramp: guide smoothly up the slope and add gentle lip clearance near the final step
                Vector3 desiredVel = upDir * baseSpeed;
                float distBelowTop = topLandingY - footY;
                if (distBelowTop < 0.45f)
                {
                    desiredVel.y = Mathf.Max(desiredVel.y, 1.35f);
                    desiredVel.x = flatUp.x * Mathf.Max(baseSpeed * 0.85f, 1.8f);
                    desiredVel.z = flatUp.z * Mathf.Max(baseSpeed * 0.85f, 1.8f);
                }
                vel = Vector3.Lerp(vel, desiredVel, 0.65f);
            }

            SetVelocity(activeRb, vel);
        }
        else if (align < -0.15f)
        {
            // Walking DOWN the stairs: gently keep feet planted on the ramp
            if (vel.y > -descendGroundStick && footY < topLandingY + 0.12f)
            {
                vel.y = Mathf.Lerp(vel.y, -descendGroundStick * Mathf.Clamp01(-align * 1.25f), 0.35f);
                SetVelocity(activeRb, vel);
            }
        }
    }

    private static void SetVelocity(Rigidbody rb, Vector3 v)
    {
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = v;
#else
        rb.velocity = v;
#endif
    }

    void OnTriggerEnter(Collider other)
    {
        if (other == null || other.isTrigger) return;
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null) return;

        overlapCount++;
        activePlayer = player;
        activeRb = player.GetComponent<Rigidbody>();
        activeCol = player.GetComponent<Collider>();
        activeAnim = player.GetComponent<Animator>() ?? player.GetComponentInChildren<Animator>();
    }

    void OnTriggerExit(Collider other)
    {
        if (other == null || other.isTrigger) return;
        BasicBehaviour player = other.GetComponentInParent<BasicBehaviour>();
        if (player == null || player != activePlayer) return;

        overlapCount = Mathf.Max(0, overlapCount - 1);
        if (overlapCount == 0)
        {
            activePlayer = null;
            activeRb = null;
            activeCol = null;
            activeAnim = null;
        }
    }

    void OnDisable()
    {
        overlapCount = 0;
        activePlayer = null;
        activeRb = null;
        activeCol = null;
        activeAnim = null;
    }
}
