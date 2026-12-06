using UnityEngine;

/// <summary>
/// Slowly rotates the Lighthouse Island beacon lantern so its sweeping warm beam
/// guides the player across Blackwater Bay in sunset and night fog.
/// </summary>
public class LighthouseBeaconSpinner : MonoBehaviour
{
    public float degreesPerSecond = 18f;

    private void Update()
    {
        transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.Self);
    }
}
