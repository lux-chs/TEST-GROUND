using UnityEngine;

/// <summary>
/// Creepy procedural animation driver for caught 3D hallucination body parts
/// (Severed Hand, Still-Beating Heart, Waterlogged Brain, Staring Eyeball):
/// - Heart: realistic lub-dub double heartbeat throb
/// - Eyeball: sudden unsettling saccade glances toward the camera + quiver
/// - SeveredHand: eerie stillness broken by sudden spasmodic twitching jerks
/// - Brain: organic cerebral pulse & slow unsettling sway
/// </summary>
public class GrotesqueBodyPartAnimator : MonoBehaviour
{
    public enum BodyPartKind
    {
        SeveredHand,
        Heart,
        Brain,
        Eyeball
    }

    public BodyPartKind kind = BodyPartKind.SeveredHand;

    private Vector3 baseLocalPos;
    private Quaternion baseLocalRot;
    private Vector3 baseLocalScale = Vector3.one;
    private bool hasCapturedBase;
    private bool hasInitializedClock;
    private float seed;

    // Eyeball saccade state
    private Quaternion eyeTargetOffset = Quaternion.identity;
    private Quaternion eyeCurrentOffset = Quaternion.identity;
    private float nextEyeDartTime;

    // SeveredHand spasm state
    private float nextTwitchTime;
    private float twitchEndTime;
    private Vector3 twitchAxis = Vector3.forward;

    void Awake()
    {
        CaptureBaseTransform();
        EnsureClockInitialized(Time.time);
    }

    public void CaptureBaseTransform()
    {
        baseLocalPos = transform.localPosition;
        baseLocalRot = transform.localRotation;
        baseLocalScale = transform.localScale;
        hasCapturedBase = true;
    }

    private void EnsureClockInitialized(float clockTime)
    {
        if (!hasCapturedBase)
        {
            CaptureBaseTransform();
        }
        if (!hasInitializedClock)
        {
            seed = Random.Range(0f, 100f);
            nextEyeDartTime = clockTime + Random.Range(0.25f, 0.7f);
            nextTwitchTime = clockTime + Random.Range(0.25f, 0.75f);
            twitchEndTime = clockTime;
            hasInitializedClock = true;
        }
    }

    void LateUpdate()
    {
        Transform cam = Camera.main != null ? Camera.main.transform : null;
        TickAnimation(Time.time, Time.deltaTime, cam);
    }

    /// <summary>
    /// Advances the procedural body-part animation at an explicit clock time and delta.
    /// Used both at runtime (LateUpdate) and by the Unity Editor Edit Mode preview driver.
    /// </summary>
    public void TickAnimation(float clockTime, float deltaTime, Transform lookCamera = null)
    {
        EnsureClockInitialized(clockTime);

        // Guard against clock domain switches (e.g. editor clock vs Play Mode Time.time)
        if (nextEyeDartTime - clockTime > 5f) nextEyeDartTime = clockTime + Random.Range(0.25f, 0.7f);
        if (nextTwitchTime - clockTime > 5f)
        {
            nextTwitchTime = clockTime + Random.Range(0.25f, 0.75f);
            twitchEndTime = clockTime;
        }

        float t = clockTime + seed;

        switch (kind)
        {
            case BodyPartKind.Heart:
                AnimateHeartbeat(t);
                break;

            case BodyPartKind.Eyeball:
                AnimateEyeball(t, clockTime, Mathf.Max(0.0001f, deltaTime), lookCamera);
                break;

            case BodyPartKind.Brain:
                AnimateBrain(t);
                break;

            case BodyPartKind.SeveredHand:
            default:
                AnimateSeveredHand(t, clockTime);
                break;
        }
    }

    private void AnimateHeartbeat(float t)
    {
        // Lub-dub double beat cycle (~1.15 beats/sec)
        float cycle = Mathf.Repeat(t * 1.15f, 1f);
        float lub = Mathf.Exp(-Mathf.Pow((cycle - 0.14f) / 0.055f, 2f));
        float dub = Mathf.Exp(-Mathf.Pow((cycle - 0.31f) / 0.048f, 2f)) * 0.72f;
        float beat = Mathf.Clamp01(lub + dub);

        float sx = 1f + beat * 0.14f;
        float sy = 1f - beat * 0.06f + dub * 0.09f;
        float sz = 1f + beat * 0.13f;

        transform.localScale = new Vector3(baseLocalScale.x * sx, baseLocalScale.y * sy, baseLocalScale.z * sz);
        transform.localPosition = baseLocalPos + Vector3.up * (beat * 0.016f + Mathf.Sin(t * 2.1f) * 0.008f);
        transform.localRotation = baseLocalRot * Quaternion.Euler(
            Mathf.Sin(t * 2.4f) * 4.5f + beat * 5.0f,
            Mathf.Cos(t * 1.6f) * 6.0f,
            Mathf.Sin(t * 3.1f) * 3.5f);
    }

    private void AnimateEyeball(float t, float clockTime, float deltaTime, Transform lookCamera)
    {
        if (clockTime >= nextEyeDartTime)
        {
            nextEyeDartTime = clockTime + Random.Range(0.45f, 1.35f);

            // Occasionally snap to stare directly toward camera, otherwise dart erratically
            if (Random.value < 0.55f && lookCamera != null && transform.parent != null)
            {
                Vector3 toCamLocal = transform.parent.InverseTransformDirection(
                    (lookCamera.position - transform.position).normalized);
                if (toCamLocal.sqrMagnitude > 0.001f)
                {
                    eyeTargetOffset = Quaternion.Euler(
                        Mathf.Clamp(-toCamLocal.y * 28f, -26f, 26f),
                        Mathf.Clamp(toCamLocal.x * 36f, -34f, 34f),
                        Random.Range(-8f, 8f));
                }
            }
            else
            {
                eyeTargetOffset = Quaternion.Euler(
                    Random.Range(-28f, 28f),
                    Random.Range(-36f, 36f),
                    Random.Range(-10f, 10f));
            }
        }

        // Fast snappy saccade rotation + subtle micro-tremor
        eyeCurrentOffset = Quaternion.Slerp(eyeCurrentOffset, eyeTargetOffset, 1f - Mathf.Exp(-18f * deltaTime));
        float tremor = Mathf.Sin(t * 28f) * 1.4f;
        transform.localRotation = baseLocalRot * eyeCurrentOffset * Quaternion.Euler(tremor, -tremor * 0.7f, 0f);
        transform.localPosition = baseLocalPos + Vector3.up * (Mathf.Sin(t * 2.6f) * 0.012f);

        float pulse = 1f + Mathf.Sin(t * 4.5f) * 0.035f;
        transform.localScale = baseLocalScale * pulse;
    }

    private void AnimateSeveredHand(float t, float clockTime)
    {
        if (clockTime >= nextTwitchTime)
        {
            twitchEndTime = clockTime + Random.Range(0.18f, 0.36f);
            nextTwitchTime = twitchEndTime + Random.Range(0.40f, 1.10f);
            twitchAxis = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.5f, 0.5f), Random.Range(-1f, 1f)).normalized;
        }

        bool twitching = clockTime < twitchEndTime;
        float swayX = Mathf.Sin(t * 2.1f) * 5.5f;
        float swayZ = Mathf.Cos(t * 1.7f) * 7.0f;

        if (twitching)
        {
            float jerk = Mathf.Sin(t * 52f) * 16f;
            Quaternion spasm = Quaternion.AngleAxis(jerk, twitchAxis);
            transform.localRotation = baseLocalRot * Quaternion.Euler(swayX, 0f, swayZ) * spasm;
            transform.localPosition = baseLocalPos + new Vector3(
                Mathf.Sin(t * 47f) * 0.014f,
                Mathf.Cos(t * 43f) * 0.014f,
                0f);
            transform.localScale = new Vector3(
                baseLocalScale.x * (1f + Mathf.Sin(t * 50f) * 0.06f),
                baseLocalScale.y * (1f - Mathf.Sin(t * 50f) * 0.05f),
                baseLocalScale.z * (1f + Mathf.Cos(t * 48f) * 0.05f));
        }
        else
        {
            transform.localRotation = baseLocalRot * Quaternion.Euler(swayX, Mathf.Sin(t * 1.2f) * 4f, swayZ);
            transform.localPosition = baseLocalPos + Vector3.up * (Mathf.Sin(t * 2.0f) * 0.010f);
            transform.localScale = baseLocalScale;
        }
    }

    private void AnimateBrain(float t)
    {
        // Wet, rhythmic cerebral throb + eerie writhing tilt
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 3.4f);
        float swell = Mathf.Pow(pulse, 2.2f);
        float sx = 1f + swell * 0.095f;
        float sy = 1f + (1f - swell) * 0.065f;
        float sz = 1f + swell * 0.085f;

        transform.localScale = new Vector3(baseLocalScale.x * sx, baseLocalScale.y * sy, baseLocalScale.z * sz);
        transform.localPosition = baseLocalPos + Vector3.up * (Mathf.Sin(t * 2.2f) * 0.014f);
        transform.localRotation = baseLocalRot * Quaternion.Euler(
            Mathf.Sin(t * 1.9f) * 7.5f,
            Mathf.Sin(t * 1.3f) * 10f,
            Mathf.Cos(t * 2.3f) * 6.5f);
    }
}
