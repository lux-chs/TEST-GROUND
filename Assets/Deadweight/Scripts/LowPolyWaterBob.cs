using UnityEngine;

/// <summary>
/// Subtle vertical swell animation for the Low Poly Environment water surface.
/// (Must live in its own matching .cs file so Unity serializes a valid MonoScript in builds.)
/// </summary>
public class LowPolyWaterBob : MonoBehaviour
{
    public float baseY = -0.15f;
    public float amplitude = 0.025f;
    public float frequency = 0.75f;

    void Update()
    {
        Vector3 p = transform.position;
        p.y = baseY + Mathf.Sin(Time.time * frequency) * amplitude;
        transform.position = p;
    }
}
