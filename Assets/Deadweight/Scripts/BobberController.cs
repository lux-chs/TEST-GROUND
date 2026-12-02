using System;
using UnityEngine;

/// <summary>
/// Controls the physical bobber projectile: rigidbody launch, water surface detection,
/// gentle bobbing/buoyancy, bite dip/rotation, and reeling back toward the rod tip.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Collider))]
public class BobberController : MonoBehaviour
{
    [Header("Water & Buoyancy")]
    [SerializeField] private LayerMask waterLayer;
    [SerializeField] private float floatHeightOffset = 0.02f;
    [SerializeField] private float bobAmplitude = 0.06f;
    [SerializeField] private float bobFrequency = 2.2f;
    [SerializeField] private float waterDrag = 4.5f;

    [Header("Bite Visuals")]
    [SerializeField] private float biteDipDepth = 0.22f;
    [SerializeField] private float biteTiltAngle = 32f;
    [SerializeField] private float biteJitterSpeed = 16f;

    private Rigidbody rb;
    private Collider col;
    private bool inWater;
    private bool isBiting;
    private float waterSurfaceY;
    private float bobTimer;
    private Quaternion baseRotation;

    public bool IsInWater => inWater;
    public Vector3 Position => transform.position;

    public event Action<Vector3> OnHitWater;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        baseRotation = transform.rotation;
    }

    /// <summary>
    /// Initializes layer mask and launches the bobber with the given velocity.
    /// </summary>
    public void Launch(Vector3 velocity, LayerMask waterMask)
    {
        waterLayer = waterMask;
        inWater = false;
        isBiting = false;
        bobTimer = 0f;

        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearDamping = 0.1f;
        rb.angularDamping = 0.5f;
        rb.linearVelocity = velocity;
    }

    public void SetBiting(bool biting)
    {
        isBiting = biting;
    }

    /// <summary>
    /// Moves the bobber toward the rod tip while reeling. Returns true when within catch distance.
    /// </summary>
    public bool ReelToward(Vector3 targetPosition, float reelSpeed, float catchDistance, Vector3 fishPullOffset)
    {
        if (!rb.isKinematic)
        {
            rb.isKinematic = true;
        }

        Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPosition, reelSpeed * Time.deltaTime);
        nextPos += fishPullOffset * Time.deltaTime;
        transform.position = nextPos;

        return Vector3.Distance(transform.position, targetPosition) <= catchDistance;
    }

    private void FixedUpdate()
    {
        if (!inWater || rb.isKinematic) return;

        bobTimer += Time.fixedDeltaTime;
        float dip = isBiting ? -biteDipDepth : Mathf.Sin(bobTimer * bobFrequency) * bobAmplitude;
        float targetY = waterSurfaceY + floatHeightOffset + dip;

        Vector3 pos = transform.position;
        pos.y = Mathf.Lerp(pos.y, targetY, Time.fixedDeltaTime * 8f);
        transform.position = pos;

        // Dampen horizontal drift in water
        Vector3 vel = rb.linearVelocity;
        vel.x = Mathf.Lerp(vel.x, 0f, Time.fixedDeltaTime * waterDrag);
        vel.z = Mathf.Lerp(vel.z, 0f, Time.fixedDeltaTime * waterDrag);
        vel.y = 0f;
        rb.linearVelocity = vel;

        if (isBiting)
        {
            float tilt = Mathf.Sin(bobTimer * biteJitterSpeed) * biteTiltAngle;
            transform.rotation = baseRotation * Quaternion.Euler(tilt, 0f, tilt * 0.5f);
        }
        else
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, baseRotation, Time.fixedDeltaTime * 6f);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryEnterWater(other.gameObject, false);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryEnterWater(collision.gameObject, true);
    }

    private void TryEnterWater(GameObject hitObject, bool solidContact)
    {
        if (inWater) return;
        if (hitObject.CompareTag("Player") || hitObject.GetComponent<FishingZone>() != null) return;
        bool isWaterLayer = ((1 << hitObject.layer) & waterLayer.value) != 0;
        if (!isWaterLayer && !solidContact) return;

        inWater = true;
        waterSurfaceY = transform.position.y;
        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (col != null)
        {
            col.isTrigger = true;
        }

        OnHitWater?.Invoke(transform.position);
    }
}
