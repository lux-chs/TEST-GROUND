using UnityEngine;
using UnityEngine.Serialization;

// MoveBehaviour inherits from GenericBehaviour. This class corresponds to basic walk and run behaviour, it is the default behaviour.
public class MoveBehaviour : GenericBehaviour
{
	public float walkSpeed = 0.15f;                 // Default walk speed.
	public float runSpeed = 1.0f;                   // Default run speed.
	public float sprintSpeed = 2.0f;                // Default sprint speed.
	public float speedDampTime = 0.1f;              // Default damp time to change the animations based on current speed.
	public string jumpButton = "Jump";              // Default jump button.
	public float jumpHeight = 1.5f;                 // Default jump height.
	public float jumpInertialForce = 10f;          // Default horizontal inertial force when jumping.

	[Header("Auto Step-Up (Pier & Steps)")]
	public bool enableAutoStepUp = true;            // Smoothly step up ledges like the wooden pier without jumping.
	public float maxStepHeight = 0.72f;             // Max ledge height to auto step up (pier is ~0.48m).
	public float stepClimbSpeed = 7.5f;             // Vertical climb rate when stepping onto a ledge.
	public float stepForwardAssist = 2.6f;          // Gentle forward push onto the step lip.

	private float speed, speedSeeker;               // Moving speed.
	private CapsuleCollider playerCapsule;          // Cached collider for auto step-up probes.
	private int jumpBool;                           // Animator variable related to jumping.
	private int groundedBool;                       // Animator variable related to whether or not the player is on ground.
	private bool jump;                              // Boolean to determine whether or not the player started a jump.
	private bool isColliding;                       // Boolean to determine if the player has collided with an obstacle.

	// Start is always called after any Awake functions.
	void Start()
	{
		// Set up the references.
		jumpBool = Animator.StringToHash("Jump");
		groundedBool = Animator.StringToHash("Grounded");
		playerCapsule = GetComponent<CapsuleCollider>();
		behaviourManager.GetAnim.SetBool(groundedBool, true);

		// Subscribe and register this behaviour as the default behaviour.
		behaviourManager.SubscribeBehaviour(this);
		behaviourManager.RegisterDefaultBehaviour(this.behaviourCode);
		speedSeeker = runSpeed;
	}

	// Update is used to set features regardless the active behaviour.
	void Update()
	{
		// Get jump input.
		if (!jump && Input.GetButtonDown(jumpButton) && behaviourManager.IsCurrentBehaviour(this.behaviourCode) && !behaviourManager.IsOverriding())
		{
			jump = true;
		}
	}

	// LocalFixedUpdate overrides the virtual function of the base class.
	public override void LocalFixedUpdate()
	{
		// Call the basic movement manager.
		MovementManagement(behaviourManager.GetH, behaviourManager.GetV);

		// Call the jump manager.
		JumpManagement();
	}

	// Execute the idle and walk/run jump movements.
	void JumpManagement()
	{
		// Start a new jump.
		if (jump && !behaviourManager.GetAnim.GetBool(jumpBool) && behaviourManager.IsGrounded())
		{
			// Set jump related parameters.
			behaviourManager.LockTempBehaviour(this.behaviourCode);
			behaviourManager.GetAnim.SetBool(jumpBool, true);
			// Apply jump physics (both idle and locomotion)
			GetComponent<CapsuleCollider>().material.dynamicFriction = 0f;
			GetComponent<CapsuleCollider>().material.staticFriction = 0f;
			RemoveVerticalVelocity();

			float velocity = 2f * Mathf.Abs(Physics.gravity.y) * jumpHeight;
			velocity = Mathf.Sqrt(velocity);
			behaviourManager.GetRigidBody.AddForce(Vector3.up * velocity, ForceMode.VelocityChange);
		}

		// Is already jumping?
		else if (behaviourManager.GetAnim.GetBool(jumpBool))
		{
			// Keep forward movement while in the air.
			if (!behaviourManager.IsGrounded() && !isColliding && behaviourManager.GetTempLockStatus())
			{
				behaviourManager.GetRigidBody.AddForce(transform.forward * (jumpInertialForce * Physics.gravity.magnitude * sprintSpeed), ForceMode.Acceleration);
			}
			// Has landed?
			if ((behaviourManager.GetRigidBody.linearVelocity.y <= 0) && behaviourManager.IsGrounded())
			{
				behaviourManager.GetAnim.SetBool(groundedBool, true);
				// Change back player friction to default.
				GetComponent<CapsuleCollider>().material.dynamicFriction = 0.6f;
				GetComponent<CapsuleCollider>().material.staticFriction = 0.6f;
				// Set jump related parameters.
				jump = false;
				behaviourManager.GetAnim.SetBool(jumpBool, false);
				behaviourManager.UnlockTempBehaviour(this.behaviourCode);
			}
		}
	}

	// Deal with the basic player movement
	void MovementManagement(float horizontal, float vertical)
	{
		// On ground, obey gravity.
		if (behaviourManager.IsGrounded())
			behaviourManager.GetRigidBody.useGravity = true;

		// Avoid takeoff when reached a slope end.
		else if (!behaviourManager.GetAnim.GetBool(jumpBool) && behaviourManager.GetRigidBody.linearVelocity.y > 0)
		{
			RemoveVerticalVelocity();
		}

		// Call function that deals with player orientation.
		Vector3 moveDir = Rotating(horizontal, vertical);

		// Set proper speed.
		Vector2 dir = new Vector2(horizontal, vertical);
		speed = Vector2.ClampMagnitude(dir, 1f).magnitude;
		// This is for PC only, gamepads control speed via analog stick.
		speedSeeker += Input.GetAxis("Mouse ScrollWheel");
		speedSeeker = Mathf.Clamp(speedSeeker, walkSpeed, runSpeed);
		speed *= speedSeeker;
		if (behaviourManager.IsSprinting())
		{
			speed = sprintSpeed;
		}

		behaviourManager.GetAnim.SetFloat(speedFloat, speed, speedDampTime, Time.deltaTime);

		// Automatic big step-up onto ledges (such as the wooden pier or cabin steps) without needing to jump.
		if (enableAutoStepUp && dir.sqrMagnitude > 0.04f && moveDir.sqrMagnitude > 0.01f)
		{
			HandleAutoStepUp(moveDir.normalized);
		}
	}

	private void HandleAutoStepUp(Vector3 moveDir)
	{
		if (jump || behaviourManager.GetAnim.GetBool(jumpBool)) return;
		if (PlayerWaterSwimming.IsPlayerSwimming) return;

		Rigidbody rb = behaviourManager.GetRigidBody;
		if (rb == null || rb.isKinematic) return;
		if (playerCapsule == null) playerCapsule = GetComponent<CapsuleCollider>();
		if (playerCapsule == null) return;

		float footY = playerCapsule.bounds.min.y;
		float radius = Mathf.Max(0.18f, playerCapsule.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)));
		float height = Mathf.Max(1.2f, playerCapsule.height * Mathf.Abs(transform.lossyScale.y));
		float probeDist = radius + 0.36f;

		Vector3 baseXZ = new Vector3(rb.position.x, 0f, rb.position.z);
		int waterLayer = LayerMask.NameToLayer("Water");

		// Probe straight ahead and slight diagonals so approaching the pier at an angle works smoothly
		float[] yawOffsets = { 0f, 24f, -24f };
		float[] lowHeights = { 0.08f, 0.28f };

		bool foundStep = false;
		float bestStepTopY = float.MinValue;
		Vector3 bestProbeDir = moveDir;

		for (int a = 0; a < yawOffsets.Length; a++)
		{
			Vector3 probeDir = Quaternion.Euler(0f, yawOffsets[a], 0f) * moveDir;
			probeDir.y = 0f;
			if (probeDir.sqrMagnitude < 0.001f) continue;
			probeDir.Normalize();

			bool hitObstacle = false;
			RaycastHit obstacleHit = default;

			for (int h = 0; h < lowHeights.Length; h++)
			{
				Vector3 lowOrigin = baseXZ + Vector3.up * (footY + lowHeights[h]);
				if (TryRaycastIgnoreSelf(lowOrigin, probeDir, probeDist, waterLayer, out RaycastHit hit) && hit.normal.y < 0.65f)
				{
					hitObstacle = true;
					obstacleHit = hit;
					break;
				}
			}

			if (!hitObstacle) continue;

			// Ensure space above maxStepHeight is clear (don't climb walls or fences)
			Vector3 upperOrigin = baseXZ + Vector3.up * (footY + maxStepHeight + 0.08f);
			if (TryRaycastIgnoreSelf(upperOrigin, probeDir, probeDist + 0.10f, waterLayer, out _))
			{
				continue;
			}

			// Probe straight down just past the ledge edge to find the exact top surface
			Vector3 edgePastXZ = new Vector3(obstacleHit.point.x, 0f, obstacleHit.point.z) + probeDir * 0.16f;
			Vector3 downOrigin = edgePastXZ + Vector3.up * (footY + maxStepHeight + 0.14f);
			if (!TryRaycastIgnoreSelf(downOrigin, Vector3.down, maxStepHeight + 0.20f, waterLayer, out RaycastHit topHit))
			{
				continue;
			}

			if (topHit.normal.y < 0.65f) continue;

			float stepDelta = topHit.point.y - footY;
			if (stepDelta < 0.04f || stepDelta > maxStepHeight) continue;

			// Verify headroom above the step top so the player won't clip into low ceilings
			Vector3 headCheckPos = new Vector3(edgePastXZ.x, topHit.point.y + height - radius, edgePastXZ.z);
			if (IsBlockedAtHead(headCheckPos, radius * 0.8f, waterLayer)) continue;

			if (topHit.point.y > bestStepTopY)
			{
				bestStepTopY = topHit.point.y;
				bestProbeDir = probeDir;
				foundStep = true;
			}
		}

		if (!foundStep) return;

		float neededRise = (bestStepTopY + 0.025f) - footY;
		if (neededRise <= 0f) return;

		float riseThisStep = Mathf.Min(neededRise, stepClimbSpeed * Time.fixedDeltaTime);
		Vector3 nextPos = rb.position + Vector3.up * riseThisStep + bestProbeDir * (stepForwardAssist * Time.fixedDeltaTime);
		rb.MovePosition(nextPos);

		Vector3 vel = rb.linearVelocity;
		if (vel.y < 0f) vel.y = 0f;
		rb.linearVelocity = vel;
	}

	private bool TryRaycastIgnoreSelf(Vector3 origin, Vector3 dir, float maxDist, int waterLayer, out RaycastHit bestHit)
	{
		bestHit = default;
		RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
		if (hits == null || hits.Length == 0) return false;

		float bestDist = float.MaxValue;
		bool found = false;
		for (int i = 0; i < hits.Length; i++)
		{
			Collider col = hits[i].collider;
			if (col == null) continue;
			if (col.transform.IsChildOf(transform)) continue;
			if (waterLayer >= 0 && col.gameObject.layer == waterLayer) continue;
			if (hits[i].distance < bestDist)
			{
				bestDist = hits[i].distance;
				bestHit = hits[i];
				found = true;
			}
		}
		return found;
	}

	private bool IsBlockedAtHead(Vector3 center, float checkRadius, int waterLayer)
	{
		Collider[] hits = Physics.OverlapSphere(center, checkRadius, ~0, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < hits.Length; i++)
		{
			Collider col = hits[i];
			if (col == null || col.transform.IsChildOf(transform)) continue;
			if (waterLayer >= 0 && col.gameObject.layer == waterLayer) continue;
			return true;
		}
		return false;
	}

	// Remove vertical rigidbody velocity.
	private void RemoveVerticalVelocity()
	{
		Vector3 horizontalVelocity = behaviourManager.GetRigidBody.linearVelocity;
		horizontalVelocity.y = 0;
		behaviourManager.GetRigidBody.linearVelocity = horizontalVelocity;
	}

	// Rotate the player to match correct orientation, according to camera and key pressed.
	Vector3 Rotating(float horizontal, float vertical)
	{
		// Get camera forward direction, without vertical component.
		Vector3 forward = behaviourManager.playerCamera.TransformDirection(Vector3.forward);

		// Player is moving on ground, Y component of camera facing is not relevant.
		forward.y = 0.0f;
		forward = forward.normalized;

		// Calculate target direction based on camera forward and direction key.
		Vector3 right = new Vector3(forward.z, 0, -forward.x);
		Vector3 targetDirection = forward * vertical + right * horizontal;

		// Lerp current direction to calculated target direction.
		if ((behaviourManager.IsMoving() && targetDirection != Vector3.zero))
		{
			Quaternion targetRotation = Quaternion.LookRotation(targetDirection);

			Quaternion newRotation = Quaternion.Slerp(behaviourManager.GetRigidBody.rotation, targetRotation, behaviourManager.turnSmoothing);
			behaviourManager.GetRigidBody.MoveRotation(newRotation);
			behaviourManager.SetLastDirection(targetDirection);
		}
		// If idle, Ignore current camera facing and consider last moving direction.
		if (!(Mathf.Abs(horizontal) > 0.9 || Mathf.Abs(vertical) > 0.9))
		{
			behaviourManager.Repositioning();
		}

		return targetDirection;
	}

	// Collision detection.
	private void OnCollisionStay(Collision collision)
	{
		isColliding = true;
		// Slide on vertical obstacles
		if (behaviourManager.IsCurrentBehaviour(this.GetBehaviourCode()) && collision.GetContact(0).normal.y <= 0.1f)
		{
			GetComponent<CapsuleCollider>().material.dynamicFriction = 0f;
			GetComponent<CapsuleCollider>().material.staticFriction = 0f;
		}
	}
	private void OnCollisionExit(Collision collision)
	{
		isColliding = false;
		GetComponent<CapsuleCollider>().material.dynamicFriction = 0.6f;
		GetComponent<CapsuleCollider>().material.staticFriction = 0.6f;
	}
}
