using UnityEngine;

[DisallowMultipleComponent]
public class Outline : MonoBehaviour
{
    public Color OutlineColor = Color.yellow;
    [Range(0.0f, 10.0f)] public float OutlineWidth = 4.0f;

    private Material outlineMaskMaterial;
    private Material outlineFillMaterial;
    private Renderer[] renderers;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        CreateMaterials();
    }

    void CreateMaterials()
    {
        outlineMaskMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.DontSave };
        outlineFillMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.DontSave };

        outlineMaskMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        outlineMaskMaterial.SetInt("_ZWrite", 0);

        outlineFillMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        outlineFillMaterial.SetInt("_ZWrite", 0);
    }

    public void ShowOutline(bool show)
    {
        enabled = show;
    }

    void OnRenderObject()
    {
        if (!enabled || renderers == null) return;

        outlineFillMaterial.SetColor("_Color", OutlineColor);

        foreach (var rend in renderers)
        {
            if (rend == null || !rend.gameObject.activeInHierarchy) continue;

            // Draw simple wire/silhouette around meshes
            Material mat = outlineFillMaterial;
            mat.SetPass(0);

            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Graphics.DrawMeshNow(mf.sharedMesh, rend.transform.localToWorldMatrix);
            }
        }
    }

    void OnDestroy()
    {
        if (outlineMaskMaterial) DestroyImmediate(outlineMaskMaterial);
        if (outlineFillMaterial) DestroyImmediate(outlineFillMaterial);
    }
}