using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public class Outline : MonoBehaviour
{
    public Color OutlineColor = new Color(1.0f, 0.90f, 0.36f, 0.38f);
    [Range(0.0f, 10.0f)] public float OutlineWidth = 4.0f;

    private Material outlineMaskMaterial;
    private Material outlineFillMaterial;
    private Renderer[] renderers;
    private Mesh bakedSkinnedMesh;

    void Awake()
    {
        RefreshRenderers();
        CreateMaterials();
    }

    public void RefreshRenderers()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    void CreateMaterials()
    {
        Shader hiddenColored = Shader.Find("Hidden/Internal-Colored");
        if (hiddenColored == null) return;

        outlineMaskMaterial = new Material(hiddenColored) { hideFlags = HideFlags.DontSave };
        outlineFillMaterial = new Material(hiddenColored) { hideFlags = HideFlags.DontSave };

        outlineMaskMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
        outlineMaskMaterial.SetInt("_ZWrite", 0);

        outlineFillMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        outlineFillMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        outlineFillMaterial.SetInt("_Cull", (int)CullMode.Off);
        outlineFillMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        outlineFillMaterial.SetInt("_ZWrite", 0);
    }

    public void ShowOutline(bool show)
    {
        if (show && (renderers == null || renderers.Length == 0))
        {
            RefreshRenderers();
        }
        enabled = show;
    }

    void OnRenderObject()
    {
        if (!enabled || renderers == null || outlineFillMaterial == null) return;

        float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 5.0f);
        Color drawCol = OutlineColor;
        drawCol.a = Mathf.Clamp(OutlineColor.a > 0.85f ? 0.36f : OutlineColor.a, 0.14f, 0.55f) * pulse;
        outlineFillMaterial.SetColor("_Color", drawCol);

        foreach (Renderer rend in renderers)
        {
            if (rend == null || !rend.enabled || !rend.gameObject.activeInHierarchy) continue;

            if (rend is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                if (bakedSkinnedMesh == null)
                {
                    bakedSkinnedMesh = new Mesh { name = "OutlineBakedSkinnedMesh" };
                }
                smr.BakeMesh(bakedSkinnedMesh, true);
                outlineFillMaterial.SetPass(0);
                Matrix4x4 mtx = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                Graphics.DrawMeshNow(bakedSkinnedMesh, mtx);
                continue;
            }

            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                outlineFillMaterial.SetPass(0);
                Graphics.DrawMeshNow(mf.sharedMesh, rend.transform.localToWorldMatrix);
            }
        }
    }

    void OnDestroy()
    {
        if (outlineMaskMaterial != null) DestroyImmediate(outlineMaskMaterial);
        if (outlineFillMaterial != null) DestroyImmediate(outlineFillMaterial);
        if (bakedSkinnedMesh != null) DestroyImmediate(bakedSkinnedMesh);
    }
}
