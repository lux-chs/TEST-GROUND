using UnityEngine;

/// <summary>
/// Persists the world-space XZ opening of the basement stairwell on Cabin_House
/// so terrain builders and stylers can cleanly re-carve the visual ground cutout.
/// (Must live in its own matching .cs file so Unity serializes a valid MonoScript in builds.)
/// </summary>
public class BasementStairwellCutoutData : MonoBehaviour
{
    public float holeMinX;
    public float holeMaxX;
    public float holeMinZ;
    public float holeMaxZ;
    public float groundY;
}
