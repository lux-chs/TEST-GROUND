using UnityEngine;

/// <summary>
/// Runtime MonoBehaviour placed on caught-fish world objects so they can be
/// picked up into the hotbar (slot 2 / 3) and inspected.
/// </summary>
public class CaughtFishItem : MonoBehaviour
{
    public string fishName;
    public string flavorText;
    public float weightKg;
    public bool isHallucination;
    public int sellValue;

    // ── Visual builder ──────────────────────────────────────────────
    public static GameObject CreateFishPrefab(
        string name, float weightKg, bool isHallucination,
        Vector3 worldPos, Quaternion rot, Transform parent = null)
    {
        GameObject root = new GameObject($"Fish_{name}");
        root.transform.position = worldPos;
        root.transform.rotation = rot;
        if (parent != null) root.transform.SetParent(parent, true);

        float scale = Mathf.Lerp(0.5f, 1.4f, Mathf.InverseLerp(0.5f, 14f, weightKg));

        if (isHallucination)
        {
            // Dark bloody sphere cluster
            AddSphere(root.transform, "Core",   Vector3.zero,              0.26f * scale, new Color(0.45f, 0.02f, 0.02f));
            AddSphere(root.transform, "Lump1",  new Vector3(0.18f, 0.08f, 0.05f) * scale, 0.16f * scale, new Color(0.35f, 0.01f, 0.01f));
            AddSphere(root.transform, "Lump2",  new Vector3(-0.14f, -0.06f, 0.04f) * scale, 0.12f * scale, new Color(0.28f, 0.01f, 0.01f));
        }
        else
        {
            // Body
            AddCapsule(root.transform, "Body", Vector3.zero,
                new Vector3(0.26f, 0.50f, 0.18f) * scale,
                Quaternion.Euler(0f, 0f, 90f),
                new Color(0.40f, 0.65f, 0.78f));

            // Tail
            AddCube(root.transform, "Tail",
                new Vector3(-0.44f * scale, 0f, 0f),
                new Vector3(0.22f, 0.22f, 0.07f) * scale,
                Quaternion.Euler(0f, 0f, 45f),
                new Color(0.28f, 0.48f, 0.62f));

            // Eye
            AddSphere(root.transform, "Eye",
                new Vector3(0.32f * scale, 0.07f * scale, 0.08f * scale),
                0.055f * scale,
                new Color(0.05f, 0.05f, 0.05f));

            // Dorsal fin
            AddCube(root.transform, "DorsalFin",
                new Vector3(0f, 0.26f * scale, 0f),
                new Vector3(0.28f, 0.14f, 0.04f) * scale,
                Quaternion.identity,
                new Color(0.22f, 0.42f, 0.56f));
        }

        // Collider for pickup
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = Vector3.zero;
        col.size   = Vector3.one * 0.5f * scale;

        return root;
    }

    // ── Primitive helpers ───────────────────────────────────────────
    private static void AddSphere(Transform parent, string n, Vector3 lPos, float radius, Color col)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        g.name = n;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lPos;
        g.transform.localScale    = Vector3.one * radius;
        g.GetComponent<Renderer>().material.color = col;
    }

    private static void AddCapsule(Transform parent, string n, Vector3 lPos, Vector3 lScale, Quaternion lRot, Color col)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        g.name = n;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lPos;
        g.transform.localScale    = lScale;
        g.transform.localRotation = lRot;
        g.GetComponent<Renderer>().material.color = col;
    }

    private static void AddCube(Transform parent, string n, Vector3 lPos, Vector3 lScale, Quaternion lRot, Color col)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = n;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lPos;
        g.transform.localScale    = lScale;
        g.transform.localRotation = lRot;
        g.GetComponent<Renderer>().material.color = col;
    }
}
