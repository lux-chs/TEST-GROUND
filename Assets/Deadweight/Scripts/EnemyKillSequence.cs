using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Terrifying close-up Killing Animation sequence triggered when a ShadowEnemy, Robber,
/// or Boss delivers the lethal blow to the player. Locks the camera inches from the killer's
/// face, plays its full-body KillPlayer animation under a harsh crimson-white horror light,
/// slams the monster's screaming face onto the screen, then hands off to Game Over / Ending 3.
/// </summary>
public class EnemyKillSequence : MonoBehaviour
{
    public static EnemyKillSequence Instance { get; private set; }
    public static bool IsPlaying => Instance != null && Instance.isPlaying;

    private bool isPlaying;
    private Light killFaceLight;

    public static EnemyKillSequence GetOrCreate()
    {
        if (Instance != null) return Instance;
        EnemyKillSequence existing = FindAnyObjectByType<EnemyKillSequence>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        GameObject go = new GameObject("EnemyKillSequence");
        Instance = go.AddComponent<EnemyKillSequence>();
        return Instance;
    }

    public static bool TryPlayKillSequence(
        Transform killerTransform,
        Animator killerAnimator,
        Day2ScreenJumpscare.JumpscareFace faceType,
        Action onFinished)
    {
        if (killerTransform == null)
        {
            onFinished?.Invoke();
            return false;
        }

        EnemyKillSequence seq = GetOrCreate();
        if (seq == null || seq.isPlaying)
        {
            onFinished?.Invoke();
            return false;
        }

        seq.StartCoroutine(seq.KillRoutine(killerTransform, killerAnimator, faceType, onFinished));
        return true;
    }

    private IEnumerator KillRoutine(
        Transform killer,
        Animator killerAnim,
        Day2ScreenJumpscare.JumpscareFace faceType,
        Action onFinished)
    {
        isPlaying = true;
        BlackwaterInputGuard.IsCameraTransitionActive = true;

        Camera cam = Camera.main;
        ThirdPersonOrbitCamBasic orbitCam = cam != null ? cam.GetComponent<ThirdPersonOrbitCamBasic>() : null;
        if (orbitCam != null) orbitCam.enabled = false;

        BasicBehaviour player = FindAnyObjectByType<BasicBehaviour>();
        if (player != null)
        {
            Vector3 toCam = killer.position - player.transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.001f)
            {
                killer.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
            }
        }

        // Trigger the monster's dedicated close-up KillPlayer animation
        if (killerAnim != null && killerAnim.runtimeAnimatorController != null)
        {
            foreach (AnimatorControllerParameter p in killerAnim.parameters)
            {
                if (p.name == "KillPlayer" && p.type == AnimatorControllerParameterType.Trigger)
                {
                    killerAnim.SetTrigger("KillPlayer");
                    break;
                }
            }
        }

        // Create harsh horror spotlight illuminating the monster's screaming face
        GameObject lightObj = new GameObject("KillSequenceHorrorLight");
        killFaceLight = lightObj.AddComponent<Light>();
        killFaceLight.type = LightType.Point;
        killFaceLight.color = new Color(1.0f, 0.28f, 0.22f);
        killFaceLight.intensity = 6.5f;
        killFaceLight.range = 7.5f;

        Vector3 startCamPos = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion startCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        float startFov = cam != null ? cam.fieldOfView : 60f;

        // Beat 1 (0.00s - 0.62s): Camera violently whips straight into the monster's lunging claws & face!
        float whipDur = 0.62f;
        float t = 0f;
        while (t < whipDur && killer != null)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / whipDur);
            float ease = 1f - Mathf.Pow(1f - u, 3f);

            Vector3 headWorld = ResolveHeadWorldPos(killer, killerAnim);
            Vector3 killerFwd = killer.forward;
            killerFwd.y = 0f;
            if (killerFwd.sqrMagnitude < 0.001f) killerFwd = Vector3.forward;
            killerFwd.Normalize();

            Vector3 targetCamPos = headWorld + killerFwd * Mathf.Lerp(1.65f, 0.88f, ease) + Vector3.down * 0.14f;
            Quaternion targetLook = Quaternion.LookRotation((headWorld - targetCamPos).normalized, Vector3.up)
                                  * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 28f) * 8.5f);

            if (cam != null)
            {
                Vector3 shake = UnityEngine.Random.insideUnitSphere * Mathf.Lerp(0.03f, 0.11f, u);
                cam.transform.position = Vector3.Lerp(startCamPos, targetCamPos, ease) + shake;
                cam.transform.rotation = Quaternion.Slerp(startCamRot, targetLook, ease);
                cam.fieldOfView = Mathf.Lerp(startFov, 44f, ease);
            }

            if (killFaceLight != null)
            {
                killFaceLight.transform.position = headWorld + killerFwd * 0.9f + Vector3.down * 0.3f;
                killFaceLight.intensity = 5.5f + Mathf.Abs(Mathf.Sin(t * 42f)) * 4.5f;
            }

            yield return null;
        }

        // Beat 2 (0.62s - 1.24s): EXPLOSIVE ULTRA-FAST FACE JUMPSCARE SLAM + BLOOD FLASH!
        Day2ScreenJumpscare.TriggerFace(faceType, duration: 0.60f, customWhisper: null, intensity: 1.38f, showWhisperNotification: false);
        DeadweightHUD.Instance?.TriggerDamageFlash();

        float holdT = 0f;
        while (holdT < 0.62f)
        {
            holdT += Time.unscaledDeltaTime;
            if (cam != null && killer != null)
            {
                Vector3 headWorld = ResolveHeadWorldPos(killer, killerAnim);
                Vector3 killerFwd = killer.forward;
                killerFwd.y = 0f;
                if (killerFwd.sqrMagnitude < 0.001f) killerFwd = Vector3.forward;
                killerFwd.Normalize();
                Vector3 closePos = headWorld + killerFwd * 0.72f + UnityEngine.Random.insideUnitSphere * 0.12f;
                cam.transform.position = closePos;
                cam.transform.rotation = Quaternion.LookRotation((headWorld - closePos).normalized, Vector3.up)
                                       * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-12f, 12f));
            }
            yield return null;
        }

        if (killFaceLight != null)
        {
            Destroy(killFaceLight.gameObject);
            killFaceLight = null;
        }
        if (cam != null) cam.fieldOfView = startFov;

        BlackwaterInputGuard.IsCameraTransitionActive = false;
        isPlaying = false;

        onFinished?.Invoke();
    }

    private static Vector3 ResolveHeadWorldPos(Transform killer, Animator anim)
    {
        if (anim != null && anim.isHuman)
        {
            Transform hb = anim.GetBoneTransform(HumanBodyBones.Head);
            if (hb != null) return hb.position + Vector3.up * 0.08f;
        }
        return killer.position + Vector3.up * 1.68f;
    }

    void OnDestroy()
    {
        if (killFaceLight != null) Destroy(killFaceLight.gameObject);
        if (Instance == this) Instance = null;
        if (isPlaying)
        {
            BlackwaterInputGuard.IsCameraTransitionActive = false;
            isPlaying = false;
        }
    }
}
