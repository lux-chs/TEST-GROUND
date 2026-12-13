using UnityEngine;
using UnityEngine.EventSystems;

// This class corresponds to the 3rd person camera features.
public class ThirdPersonOrbitCamBasic : MonoBehaviour
{
	public Transform player;                                            // Player's reference.
	public Vector3 pivotOffset = new Vector3(0.0f, 1.7f, 0.0f);         // Offset to repoint the camera.
	public Vector3 camOffset = new Vector3(0.0f, 0.0f, -3.0f);          // Offset to relocate the camera related to the player position.
	public float smooth = 10f;                                          // Speed of camera responsiveness.
	public float horizontalAimingSpeed = 6f;                            // Horizontal turn speed.
	public float verticalAimingSpeed = 6f;                              // Vertical turn speed.
	public float maxVerticalAngle = 30f;                                // Camera max clamp angle.
	public float minVerticalAngle = -60f;                               // Camera min clamp angle.
	public string XAxis = "Analog X";                                   // The default horizontal axis input name.
	public string YAxis = "Analog Y";                                   // The default vertical axis input name.

	[Header("Cursor Settings")]
	public bool lockCursorOnStart = true;                               // Auto lock and hide cursor on play.

	[Header("Anti-Clipping & Wall Clearance")]
	public float wallCollisionRadius = 0.26f;                           // SphereCast radius for walls, basement shed, and furniture.
	public float wallCollisionBuffer = 0.24f;                           // Pull-in buffer off walls/sheds so near-plane corners never peek through.
	public float coolerClearancePadding = 0.24f;                        // Extra shell around the Fish Cooler so the camera never enters it.

	private float angleH = 0;                                           // Float to store camera horizontal angle related to mouse movement.
	private float angleV = 0;                                           // Float to store camera vertical angle related to mouse movement.
	private Transform cam;                                              // This transform.
	private Camera camComponent;                                        // Cached Camera component.
	private Vector3 smoothPivotOffset;                                  // Camera current pivot offset on interpolation.
	private Vector3 smoothCamOffset;                                    // Camera current offset on interpolation.
	private Vector3 targetPivotOffset;                                  // Camera pivot offset target to interpolate.
	private Vector3 targetCamOffset;                                    // Camera offset target to interpolate.
	private float defaultFOV;                                           // Default camera Field of View.
	private float targetFOV;                                            // Target camera Field of View.
	private float targetMaxVerticalAngle;                               // Custom camera max vertical clamp angle.
	private SphereCollider probeSphere;                                 // Hidden trigger-only sphere used for Physics.ComputePenetration push-out.

	// Smooth boss-combat pull-back offset (scales smoothly as Boss grows from 2.5x -> 4.0x -> 5.5x)
	private float bossExtraBackDist;
	private float bossExtraHeight;
	private float bossExtraFov;
	private float bossExtraMaxPitch;
	private float smoothBossBackDist;
	private float smoothBossHeight;
	private float smoothBossFov;

	public void SetBossCombatZoomOut(float extraBackDist, float extraHeight, float extraFov, float extraMaxPitch = 18f)
	{
		bossExtraBackDist = Mathf.Max(0f, extraBackDist);
		bossExtraHeight = Mathf.Max(0f, extraHeight);
		bossExtraFov = Mathf.Max(0f, extraFov);
		bossExtraMaxPitch = Mathf.Max(0f, extraMaxPitch);
	}

	public void ResetBossCombatZoomOut()
	{
		bossExtraBackDist = 0f;
		bossExtraHeight = 0f;
		bossExtraFov = 0f;
		bossExtraMaxPitch = 0f;
	}

	// Get the camera horizontal angle.
	public float GetH => angleH;

	// Sync camera orbit angles (e.g. when transitioning from boat chase camera).
	public void SetAngles(float horizontal, float vertical)
	{
		angleH = horizontal;
		angleV = Mathf.Clamp(vertical, minVerticalAngle, targetMaxVerticalAngle);
	}

	void Awake()
	{
		// Reference to the camera transform.
		cam = transform;
		camComponent = cam.GetComponent<Camera>();
		if (camComponent != null && camComponent.nearClipPlane > 0.05f)
		{
			camComponent.nearClipPlane = 0.04f;
		}

		// Set camera default position.
		cam.position = player.position + Quaternion.identity * pivotOffset + Quaternion.identity * camOffset;
		cam.rotation = Quaternion.identity;

		// Set up references and default values.
		smoothPivotOffset = pivotOffset;
		smoothCamOffset = camOffset;
		defaultFOV = camComponent != null ? camComponent.fieldOfView : 60f;
		angleH = player.eulerAngles.y;

		ResetTargetOffsets();
		ResetFOV();
		ResetMaxVerticalAngle();

		// Lock and hide the cursor
		if (lockCursorOnStart)
		{
			Cursor.lockState = CursorLockMode.Locked;
			Cursor.visible = false;
		}
	}

	void OnDestroy()
	{
		if (probeSphere != null) Destroy(probeSphere.gameObject);
	}

	void Update()
	{
		if (player == null) return;

		// Cursor locking/unlocking on Escape is owned by GameFlowManager / modal UIs
		// so [Esc] never fights Pause, Inventory, or Fishing cancel.
		if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked && Time.timeScale > 0f)
		{
			bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
			if (!overUI)
			{
				Cursor.lockState = CursorLockMode.Locked;
				Cursor.visible = false;
			}
		}

		// Only rotate camera while the cursor is locked
		if (Cursor.lockState == CursorLockMode.Locked)
		{
			angleH += Mathf.Clamp(Input.GetAxis("Mouse X"), -1, 1) * horizontalAimingSpeed;
			angleV += Mathf.Clamp(Input.GetAxis("Mouse Y"), -1, 1) * verticalAimingSpeed;
		}

		// Joystick:
		angleH += Mathf.Clamp(Input.GetAxis(XAxis), -1, 1) * 60 * horizontalAimingSpeed * Time.deltaTime;
		angleV += Mathf.Clamp(Input.GetAxis(YAxis), -1, 1) * 60 * verticalAimingSpeed * Time.deltaTime;

		// Set vertical movement limit (allow looking higher during giant boss encounters).
		float effectiveMaxV = targetMaxVerticalAngle + bossExtraMaxPitch;
		angleV = Mathf.Clamp(angleV, minVerticalAngle, effectiveMaxV);

		// Smoothly interpolate giant-boss combat pull-back offsets
		float bossLerp = 1f - Mathf.Exp(-3.2f * Time.deltaTime);
		smoothBossBackDist = Mathf.Lerp(smoothBossBackDist, bossExtraBackDist, bossLerp);
		smoothBossHeight = Mathf.Lerp(smoothBossHeight, bossExtraHeight, bossLerp);
		smoothBossFov = Mathf.Lerp(smoothBossFov, bossExtraFov, bossLerp);

		// Set camera orientation.
		Quaternion camYRotation = Quaternion.Euler(0, angleH, 0);
		Quaternion aimRotation = Quaternion.Euler(-angleV, angleH, 0);
		cam.rotation = aimRotation;

		// Set FOV.
		if (camComponent == null) camComponent = cam.GetComponent<Camera>();
		if (camComponent != null)
		{
			camComponent.fieldOfView = Mathf.Lerp(camComponent.fieldOfView, targetFOV + smoothBossFov, Time.deltaTime * 3.5f);
		}

		// Safe origin strictly inside the player's upper chest/head capsule (never inside an exterior wall)
		Vector3 safeHeadOrigin = player.position + Vector3.up * 1.46f;
		Vector3 effectivePivotOffset = targetPivotOffset + Vector3.up * smoothBossHeight;
		Vector3 effectiveCamOffset = targetCamOffset + new Vector3(0f, 0f, -smoothBossBackDist);
		Vector3 desiredPivotWorld = player.position + camYRotation * effectivePivotOffset;

		// Ensure the pivot itself never pokes through a wall/shed/ceiling
		Vector3 originToPivot = desiredPivotWorld - safeHeadOrigin;
		float pivotDist = originToPivot.magnitude;
		Vector3 clampedPivotWorld = desiredPivotWorld;
		if (pivotDist > 0.02f && TryFindNearestObstacle(safeHeadOrigin, originToPivot / pivotDist, pivotDist, aimRotation, out float pivotHitDist))
		{
			clampedPivotWorld = safeHeadOrigin + (originToPivot / pivotDist) * Mathf.Max(0f, pivotHitDist - 0.16f);
		}

		Vector3 desiredCamWorld = clampedPivotWorld + aimRotation * effectiveCamOffset;
		Vector3 castVec = desiredCamWorld - clampedPivotWorld;
		float desiredDist = castVec.magnitude;
		float safeDist = desiredDist;
		bool blocked = false;

		if (desiredDist > 0.02f)
		{
			Vector3 castDir = castVec / desiredDist;
			if (TryFindNearestObstacle(clampedPivotWorld, castDir, desiredDist, aimRotation, out float hitDist))
			{
				blocked = true;
				safeDist = Mathf.Max(0.32f, hitDist - wallCollisionBuffer);
			}
		}

		Vector3 noCollisionOffset = desiredDist > 0.001f
			? (effectiveCamOffset / desiredDist) * Mathf.Min(desiredDist, safeDist)
			: Vector3.zero;

		// Instant pull-in when obstructed (zero frames clipping into Basement Shed / walls / cooler!),
		// smooth ease-out when space behind camera opens back up.
		smoothPivotOffset = Vector3.Lerp(smoothPivotOffset, effectivePivotOffset, Time.deltaTime * smooth);
		if (blocked && noCollisionOffset.sqrMagnitude < smoothCamOffset.sqrMagnitude)
		{
			smoothCamOffset = noCollisionOffset;
		}
		else
		{
			smoothCamOffset = Vector3.Lerp(smoothCamOffset, noCollisionOffset, Time.deltaTime * smooth);
		}

		Vector3 finalCamPos = clampedPivotWorld + aimRotation * smoothCamOffset;

		// Secondary hard frustum sweep from safeHeadOrigin -> finalCamPos so no corner of the near-plane can pierce any wall/shed
		Vector3 headToCam = finalCamPos - safeHeadOrigin;
		float headDist = headToCam.magnitude;
		if (headDist > 0.04f && TryFindNearestObstacle(safeHeadOrigin, headToCam / headDist, headDist, aimRotation, out float hardDist))
		{
			float clampedDist = Mathf.Max(0.28f, hardDist - wallCollisionBuffer);
			finalCamPos = safeHeadOrigin + (headToCam / headDist) * clampedDist;
		}

		// Explicit depenetration against ALL solid colliders (shed walls, roof, door, shelves) + carried/grounded Fish Cooler bounds
		finalCamPos = ResolveColliderOverlaps(finalCamPos);
		finalCamPos = PushOutOfFishCoolerAndTorso(finalCamPos, safeHeadOrigin, aimRotation);

		cam.position = finalCamPos;
	}

	// Set camera offsets to custom values.
	public void SetTargetOffsets(Vector3 newPivotOffset, Vector3 newCamOffset)
	{
		targetPivotOffset = newPivotOffset;
		targetCamOffset = newCamOffset;
	}

	// Reset camera offsets to default values.
	public void ResetTargetOffsets()
	{
		targetPivotOffset = pivotOffset;
		targetCamOffset = camOffset;
	}

	public void ResetYCamOffset() { targetCamOffset.y = camOffset.y; }
	public void SetYCamOffset(float y) { targetCamOffset.y = y; }
	public void SetXCamOffset(float x) { targetCamOffset.x = x; }
	public void SetFOV(float customFOV) { this.targetFOV = customFOV; }
	public void ResetFOV() { this.targetFOV = defaultFOV; }
	public void SetMaxVerticalAngle(float angle) { this.targetMaxVerticalAngle = angle; }
	public void ResetMaxVerticalAngle() { this.targetMaxVerticalAngle = maxVerticalAngle; }

	private bool ShouldIgnoreCameraCollider(Collider col)
	{
		if (col == null || col.isTrigger) return true;
		Transform t = col.transform;
		if (t == transform || t.IsChildOf(transform)) return true;
		if (probeSphere != null && col == probeSphere) return true;
		// Ignore water layer/surfaces and pickupable items so orbiting never snags over docks or boats
		if (col.gameObject.layer == LayerMask.NameToLayer("Water")) return true;
		if (col.gameObject.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
		if (col.GetComponentInParent<InteractableItem>() != null) return true;
		// Ignore player's own capsule (and carried cooler's disabled colliders); grounded FishBoxChest stays solid!
		if (player != null && (t == player || t.IsChildOf(player))) return true;
		if (col.GetComponentInParent<HarborNPC>() != null) return true;
		if (col.GetComponentInParent<ShadowEnemy>() != null) return true;
		if (col.GetComponentInParent<BossEnemy>() != null) return true;
		return false;
	}

	/// <summary>
	/// Sweeps a sphere + all 4 padded near-clip frustum corners from origin along dir
	/// so thin walls like the Basement Shed, cabin walls, and shop shelves can never be seen through.
	/// </summary>
	private bool TryFindNearestObstacle(Vector3 origin, Vector3 dir, float maxDist, Quaternion camRot, out float nearestDist)
	{
		nearestDist = maxDist;
		if (maxDist <= 0.02f || dir.sqrMagnitude < 0.0001f) return false;

		bool found = false;

		// 1. SphereCastAll along center ray
		RaycastHit[] sphereHits = Physics.SphereCastAll(origin, wallCollisionRadius, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < sphereHits.Length; i++)
		{
			RaycastHit h = sphereHits[i];
			if (ShouldIgnoreCameraCollider(h.collider)) continue;
			if (h.distance < nearestDist)
			{
				nearestDist = h.distance;
				found = true;
			}
		}

		// 2. 5-ray frustum sweep (center + 4 near-plane corners) so angled wall edges never clip the frustum
		float halfH = 0.16f;
		float halfW = 0.24f;
		if (camComponent != null)
		{
			float nearD = Mathf.Max(0.14f, camComponent.nearClipPlane + 0.10f);
			halfH = Mathf.Max(0.14f, nearD * Mathf.Tan(camComponent.fieldOfView * 0.5f * Mathf.Deg2Rad));
			halfW = Mathf.Max(0.18f, halfH * camComponent.aspect);
		}

		Vector3 right = camRot * Vector3.right;
		Vector3 up = camRot * Vector3.up;
		Vector3[] offsets =
		{
			Vector3.zero,
			(right * halfW + up * halfH),
			(-right * halfW + up * halfH),
			(right * halfW - up * halfH),
			(-right * halfW - up * halfH),
		};

		for (int c = 0; c < offsets.Length; c++)
		{
			Vector3 rayEnd = origin + dir * maxDist + offsets[c];
			Vector3 rayVec = rayEnd - origin;
			float rayLen = rayVec.magnitude;
			if (rayLen <= 0.02f) continue;

			RaycastHit[] hits = Physics.RaycastAll(origin, rayVec / rayLen, rayLen, ~0, QueryTriggerInteraction.Ignore);
			for (int i = 0; i < hits.Length; i++)
			{
				RaycastHit h = hits[i];
				if (ShouldIgnoreCameraCollider(h.collider)) continue;
				// Project hit distance back onto main dir axis
				float projDist = Vector3.Dot(h.point - origin, dir);
				if (projDist >= 0f && projDist < nearestDist)
				{
					nearestDist = projDist;
					found = true;
				}
			}
		}

		// 3. Test against the Fish Cooler bounds ONLY when placed on the ground/table/boat
		//    (NEVER when carried in front of the player's chest — otherwise orbiting to the front
		//    would raycast-hit the carried cooler and slam the camera into the Fisherman's face!)
		if (TryGetExpandedFishCoolerBounds(out Bounds coolerBounds, includeWhenCarried: false, padding: coolerClearancePadding))
		{
			Ray ray = new Ray(origin, dir);
			if (!coolerBounds.Contains(origin) && coolerBounds.IntersectRay(ray, out float coolerHitDist))
			{
				if (coolerHitDist >= 0f && coolerHitDist < nearestDist)
				{
					nearestDist = coolerHitDist;
					found = true;
				}
			}
		}

		return found;
	}

	private Vector3 ResolveColliderOverlaps(Vector3 camPos)
	{
		float radius = 0.22f;
		Collider[] overlaps = Physics.OverlapSphere(camPos, radius, ~0, QueryTriggerInteraction.Ignore);
		if (overlaps == null || overlaps.Length == 0) return camPos;

		EnsureProbeSphere(radius);
		probeSphere.radius = radius;

		for (int pass = 0; pass < 2; pass++)
		{
			for (int i = 0; i < overlaps.Length; i++)
			{
				Collider col = overlaps[i];
				if (ShouldIgnoreCameraCollider(col)) continue;

				if (Physics.ComputePenetration(
					probeSphere, camPos, Quaternion.identity,
					col, col.transform.position, col.transform.rotation,
					out Vector3 pushDir, out float pushDist))
				{
					if (pushDist > 0.0001f && pushDist < 1.5f)
					{
						camPos += pushDir * (pushDist + 0.02f);
					}
				}
			}
		}
		return camPos;
	}

	/// <summary>
	/// Ensures the camera never slips inside the carried/grounded Fish Cooler or the Fisherman's head/torso,
	/// pushing cleanly outside/above the cooler without ever hiding the character.
	/// </summary>
	private Vector3 PushOutOfFishCoolerAndTorso(Vector3 camPos, Vector3 safeHeadOrigin, Quaternion camRot)
	{
		// Only push out if the camera physically enters the cooler's tight shell (0.08m when carried, 0.20m when grounded)
		FishBoxChest cooler = FishBoxChest.Instance;
		float pad = (cooler != null && cooler.IsCarriedByPlayer) ? 0.08f : 0.20f;
		if (TryGetExpandedFishCoolerBounds(out Bounds coolerBounds, includeWhenCarried: true, padding: pad) && coolerBounds.Contains(camPos))
		{
			Vector3 center = coolerBounds.center;
			Vector3 delta = camPos - center;
			float dx = coolerBounds.extents.x - Mathf.Abs(delta.x);
			float dy = coolerBounds.extents.y - Mathf.Abs(delta.y);
			float dz = coolerBounds.extents.z - Mathf.Abs(delta.z);

			if (dy <= dx && dy <= dz)
			{
				camPos.y = coolerBounds.max.y + 0.04f;
			}
			else if (dx <= dz)
			{
				camPos.x = center.x + (delta.x >= 0f ? coolerBounds.extents.x + 0.04f : -(coolerBounds.extents.x + 0.04f));
			}
			else
			{
				camPos.z = center.z + (delta.z >= 0f ? coolerBounds.extents.z + 0.04f : -(coolerBounds.extents.z + 0.04f));
			}
		}

		// Keep camera outside the Fisherman's head sphere (radius 0.28m) so it never clips into his face/ears
		Vector3 headCenter = player.position + Vector3.up * 1.56f;
		Vector3 fromHead = camPos - headCenter;
		float headDist = fromHead.magnitude;
		if (headDist < 0.28f)
		{
			Vector3 pushDir = headDist > 0.001f ? (fromHead / headDist) : -(camRot * Vector3.forward);
			Vector3 candidate = headCenter + pushDir * 0.30f;
			if (!Physics.CheckSphere(candidate, 0.14f, ~0, QueryTriggerInteraction.Ignore))
			{
				camPos = candidate;
			}
			else
			{
				camPos = headCenter + Vector3.up * 0.36f;
			}
		}

		return camPos;
	}

	private bool TryGetExpandedFishCoolerBounds(out Bounds bounds, bool includeWhenCarried, float padding)
	{
		bounds = default;
		FishBoxChest cooler = FishBoxChest.Instance;
		if (cooler == null) return false;
		if (!includeWhenCarried && cooler.IsCarriedByPlayer) return false;

		bool init = false;
		foreach (Renderer r in cooler.GetComponentsInChildren<Renderer>(false))
		{
			if (r == null || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
			if (!init)
			{
				bounds = r.bounds;
				init = true;
			}
			else
			{
				bounds.Encapsulate(r.bounds);
			}
		}

		if (!init) return false;
		bounds.Expand(padding * 2f);
		return true;
	}

	private void EnsureProbeSphere(float radius)
	{
		if (probeSphere != null) return;
		GameObject go = new GameObject("CamCollisionProbe");
		go.hideFlags = HideFlags.HideAndDontSave;
		probeSphere = go.AddComponent<SphereCollider>();
		probeSphere.isTrigger = true;
		probeSphere.radius = radius;
	}

	// Get camera magnitude.
	public float GetCurrentPivotMagnitude(Vector3 finalPivotOffset)
	{
		return Mathf.Abs((finalPivotOffset - smoothPivotOffset).magnitude);
	}
}
