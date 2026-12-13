using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Clean 2-pass stencil silhouette outline for interactable objects (URP & WebGL compatible).
/// Draws ONLY a crisp glowing rim strictly around the outer silhouette of the object while keeping
/// the object's interior textures & lighting 100% untouched (no full-body yellow highlight wash).
/// </summary>
[DisallowMultipleComponent]
public class Outline : MonoBehaviour
{
    private const string MaskChildPrefix = "__DeadweightOutlineMask";
    private const string HullChildPrefix = "__DeadweightOutlineHull";

    private static readonly Color DefaultSilhouetteColor = new Color(0.55f, 0.98f, 0.95f, 1.0f);
    private static readonly int OutlineColorProp = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineWidthProp = Shader.PropertyToID("_OutlineWidth");
    private static readonly int MeshCenterProp = Shader.PropertyToID("_MeshCenter");
    private static readonly int UseRadialBlendProp = Shader.PropertyToID("_UseRadialBlend");

    public Color OutlineColor = new Color(0.55f, 0.98f, 0.95f, 1.0f);
    [Range(0.0f, 10.0f)] public float OutlineWidth = 4.2f;

    // Static cache of smooth-normal meshes so sharp-edged low-poly props expand seamlessly without split corners
    private static readonly Dictionary<Mesh, Mesh> smoothMeshCache = new Dictionary<Mesh, Mesh>();
    private static Shader cachedMaskShader;
    private static Shader cachedHullShader;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        smoothMeshCache.Clear();
        cachedMaskShader = null;
        cachedHullShader = null;
    }

    private Material maskMaterial;
    private Material hullMaterial;
    private readonly List<GameObject> overlayObjects = new List<GameObject>(8);
    private readonly List<Renderer> overlayHullRenderers = new List<Renderer>(4);
    private MaterialPropertyBlock propBlock;
    private bool overlaysBuilt;
    private bool isShowing;

    void Awake()
    {
        propBlock = new MaterialPropertyBlock();
        CreateMaterials();
    }

    public void RefreshRenderers()
    {
        DestroyOverlays();
        overlaysBuilt = false;
        if (isShowing)
        {
            BuildOverlaysIfNeeded();
            SetOverlaysActive(true);
        }
    }

    public void ShowOutline(bool show)
    {
        isShowing = show;
        if (show)
        {
            EnsureMaterials();
            BuildOverlaysIfNeeded();
            SetOverlaysActive(true);
            UpdateOutlineProperties();
        }
        else
        {
            SetOverlaysActive(false);
        }
        enabled = show;
    }

    void OnEnable()
    {
        if (isShowing)
        {
            EnsureMaterials();
            BuildOverlaysIfNeeded();
            SetOverlaysActive(true);
            UpdateOutlineProperties();
        }
    }

    void OnDisable()
    {
        SetOverlaysActive(false);
    }

    void LateUpdate()
    {
        if (!isShowing || overlayObjects.Count == 0) return;
        UpdateOutlineProperties();
    }

    private void EnsureMaterials()
    {
        if (maskMaterial != null && hullMaterial != null) return;
        CreateMaterials();
    }

    private void CreateMaterials()
    {
        if (cachedMaskShader == null)
        {
            cachedMaskShader = Resources.Load<Shader>("Shaders/DeadweightOutlineMask")
                               ?? Shader.Find("Deadweight/OutlineMask");
        }
        if (cachedHullShader == null)
        {
            cachedHullShader = Resources.Load<Shader>("Shaders/DeadweightOutlineHull")
                               ?? Shader.Find("Deadweight/OutlineHull");
        }

        if (cachedMaskShader != null && cachedMaskShader.isSupported && maskMaterial == null)
        {
            maskMaterial = new Material(cachedMaskShader) { hideFlags = HideFlags.DontSave };
        }
        if (cachedHullShader != null && cachedHullShader.isSupported && hullMaterial == null)
        {
            hullMaterial = new Material(cachedHullShader) { hideFlags = HideFlags.DontSave };
        }
    }

    private void BuildOverlaysIfNeeded()
    {
        if (overlaysBuilt || maskMaterial == null || hullMaterial == null) return;

        Renderer[] sourceRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < sourceRenderers.Length; i++)
        {
            Renderer src = sourceRenderers[i];
            if (src == null || !src.enabled) continue;
            if (src.gameObject.name.StartsWith(MaskChildPrefix) || src.gameObject.name.StartsWith(HullChildPrefix)) continue;
            if (!(src is MeshRenderer) && !(src is SkinnedMeshRenderer)) continue;

            if (src is SkinnedMeshRenderer smr)
            {
                if (smr.sharedMesh == null) continue;
                Mesh smoothMesh = GetOrBuildSmoothMesh(smr.sharedMesh, out bool usedSmoothNormals);
                CreateSkinnedOverlay(smr, smoothMesh, maskMaterial, MaskChildPrefix, isHull: false, usedSmoothNormals: true);
                CreateSkinnedOverlay(smr, smoothMesh, hullMaterial, HullChildPrefix, isHull: true, usedSmoothNormals: usedSmoothNormals);
            }
            else if (src is MeshRenderer mr)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Mesh smoothMesh = GetOrBuildSmoothMesh(mf.sharedMesh, out bool usedSmoothNormals);
                CreateMeshOverlay(mr, mf.sharedMesh, maskMaterial, MaskChildPrefix, isHull: false, usedSmoothNormals: true);
                CreateMeshOverlay(mr, smoothMesh, hullMaterial, HullChildPrefix, isHull: true, usedSmoothNormals: usedSmoothNormals);
            }
        }

        if (overlayObjects.Count > 0)
        {
            overlaysBuilt = true;
        }
    }

    private void CreateMeshOverlay(MeshRenderer source, Mesh mesh, Material mat, string namePrefix, bool isHull, bool usedSmoothNormals)
    {
        GameObject obj = new GameObject(namePrefix);
        obj.hideFlags = HideFlags.DontSave;
        obj.layer = source.gameObject.layer;
        obj.transform.SetParent(source.transform, false);
        obj.transform.localPosition = Vector3.zero;
        obj.transform.localRotation = Quaternion.identity;
        obj.transform.localScale = Vector3.one;

        MeshFilter mf = obj.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = obj.AddComponent<MeshRenderer>();
        int subCount = Mathf.Max(1, mesh.subMeshCount);
        Material[] mats = new Material[subCount];
        for (int s = 0; s < subCount; s++) mats[s] = mat;
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        overlayObjects.Add(obj);
        if (isHull)
        {
            ConfigureHullPropertyBlock(mr, mesh, usedSmoothNormals);
            overlayHullRenderers.Add(mr);
        }
    }

    private void CreateSkinnedOverlay(SkinnedMeshRenderer source, Mesh mesh, Material mat, string namePrefix, bool isHull, bool usedSmoothNormals)
    {
        GameObject obj = new GameObject(namePrefix);
        obj.hideFlags = HideFlags.DontSave;
        obj.layer = source.gameObject.layer;
        obj.transform.SetParent(source.transform, false);
        obj.transform.localPosition = Vector3.zero;
        obj.transform.localRotation = Quaternion.identity;
        obj.transform.localScale = Vector3.one;

        SkinnedMeshRenderer smr = obj.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = source.bones;
        smr.rootBone = source.rootBone;
        smr.updateWhenOffscreen = source.updateWhenOffscreen;

        int subCount = Mathf.Max(1, mesh.subMeshCount);
        Material[] mats = new Material[subCount];
        for (int s = 0; s < subCount; s++) mats[s] = mat;
        smr.sharedMaterials = mats;
        smr.shadowCastingMode = ShadowCastingMode.Off;
        smr.receiveShadows = false;
        smr.lightProbeUsage = LightProbeUsage.Off;
        smr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        smr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        overlayObjects.Add(obj);
        if (isHull)
        {
            ConfigureHullPropertyBlock(smr, mesh, usedSmoothNormals);
            overlayHullRenderers.Add(smr);
        }
    }

    private void ConfigureHullPropertyBlock(Renderer hullRend, Mesh mesh, bool usedSmoothNormals)
    {
        if (propBlock == null) propBlock = new MaterialPropertyBlock();
        hullRend.GetPropertyBlock(propBlock);
        Vector3 center = mesh != null ? mesh.bounds.center : Vector3.zero;
        propBlock.SetVector(MeshCenterProp, new Vector4(center.x, center.y, center.z, 0f));
        propBlock.SetFloat(UseRadialBlendProp, usedSmoothNormals ? 0f : 0.45f);
        hullRend.SetPropertyBlock(propBlock);
    }

    private void UpdateOutlineProperties()
    {
        if (hullMaterial == null) return;

        // Upgrade legacy low-alpha yellow wash tints (e.g. alpha <= 0.55) to the crisp luminous cyan-white silhouette color
        Color baseCol = OutlineColor;
        bool isLegacyYellowWash = baseCol.a < 0.60f && baseCol.r > 0.85f && baseCol.g > 0.75f && baseCol.b < 0.55f;
        if (isLegacyYellowWash)
        {
            baseCol = DefaultSilhouetteColor;
        }

        float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 4.2f);
        baseCol.a = Mathf.Clamp01(Mathf.Max(0.92f, baseCol.a)) * pulse;

        hullMaterial.SetColor(OutlineColorProp, baseCol);
        hullMaterial.SetFloat(OutlineWidthProp, Mathf.Clamp(OutlineWidth, 1.5f, 8.0f));
    }

    private void SetOverlaysActive(bool active)
    {
        for (int i = 0; i < overlayObjects.Count; i++)
        {
            GameObject go = overlayObjects[i];
            if (go != null && go.activeSelf != active)
            {
                go.SetActive(active);
            }
        }
    }

    private void DestroyOverlays()
    {
        for (int i = 0; i < overlayObjects.Count; i++)
        {
            if (overlayObjects[i] != null)
            {
                if (Application.isPlaying) Destroy(overlayObjects[i]);
                else DestroyImmediate(overlayObjects[i]);
            }
        }
        overlayObjects.Clear();
        overlayHullRenderers.Clear();
    }

    private static Mesh GetOrBuildSmoothMesh(Mesh source, out bool usedSmoothNormals)
    {
        usedSmoothNormals = false;
        if (source == null || !source.isReadable) return source;

        if (smoothMeshCache.TryGetValue(source, out Mesh cached) && cached != null)
        {
            usedSmoothNormals = true;
            return cached;
        }

        Vector3[] verts = source.vertices;
        Vector3[] normals = source.normals;
        if (verts == null || verts.Length == 0 || normals == null || normals.Length != verts.Length)
        {
            return source;
        }

        // Average normals of coincident vertices so hard-edged boxes/doors expand cleanly with zero corner splits
        var accum = new Dictionary<Vector3Int, Vector3>(verts.Length);
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(verts[i].x * 1000f),
                Mathf.RoundToInt(verts[i].y * 1000f),
                Mathf.RoundToInt(verts[i].z * 1000f));
            if (accum.TryGetValue(key, out Vector3 sum))
                accum[key] = sum + normals[i];
            else
                accum[key] = normals[i];
        }

        Vector3[] smoothNormals = new Vector3[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(verts[i].x * 1000f),
                Mathf.RoundToInt(verts[i].y * 1000f),
                Mathf.RoundToInt(verts[i].z * 1000f));
            Vector3 avg = accum[key];
            smoothNormals[i] = avg.sqrMagnitude > 1e-6f ? avg.normalized : normals[i];
        }

        Mesh copy = Instantiate(source);
        copy.name = source.name + "_SmoothOutline";
        copy.hideFlags = HideFlags.DontSave;
        copy.normals = smoothNormals;

        smoothMeshCache[source] = copy;
        usedSmoothNormals = true;
        return copy;
    }

    void OnDestroy()
    {
        DestroyOverlays();
        if (maskMaterial != null) DestroyImmediate(maskMaterial);
        if (hullMaterial != null) DestroyImmediate(hullMaterial);
    }
}
