using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds the real 3D wooden Signpost model exported directly from sign.blend
/// (Assets/Deadweight/Models/Environment/Signs/Signpost.fbx: upright Y-up vertical post,
/// upper wooden arrow board along X facing -Z, lower wooden arrow board along Z facing -X)
/// with carved/engraved text strictly fitted inside the unobstructed outer face of each wooden board.
/// </summary>
public static class EngravedSignpostBuilder
{
    public const string ResourcePrefabPath = "Deadweight/Environment/Signpost";
    public const string AssetPrefabPath = "Assets/Resources/Deadweight/Environment/Signpost.prefab";
    public const string FbxAssetPath = "Assets/Deadweight/Models/Environment/Signs/Signpost.fbx";
    public const string MarkerChildName = "RealEngravedSign_V4_ProportionalAligned";

    // Realistic harbor signpost proportions next to a ~1.8m character (1.27m wide x 1.63m tall at scale 1.0)
    public static readonly Vector3 BaseSignProportions = new Vector3(0.76f, 0.96f, 0.76f);

    private static readonly Regex RichTagRegex = new Regex("<[^>]+>", RegexOptions.Compiled);

    public static GameObject CreateEngravedSignpost(
        Transform parent,
        string name,
        Vector3 worldPos,
        float yawDegrees,
        string rawLabel,
        float uniformScale = 1.0f)
    {
        GameObject root = new GameObject(name);
        if (parent != null) root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDegrees, 0f));

        GameObject marker = new GameObject(MarkerChildName);
        marker.transform.SetParent(root.transform, false);

        GameObject signPrefab = Resources.Load<GameObject>(ResourcePrefabPath);
#if UNITY_EDITOR
        if (signPrefab == null) signPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPrefabPath);
        if (signPrefab == null) signPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxAssetPath);
#endif

        GameObject modelObj = null;
        if (signPrefab != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && PrefabUtility.IsPartOfPrefabAsset(signPrefab))
            {
                modelObj = (GameObject)PrefabUtility.InstantiatePrefab(signPrefab, root.transform);
            }
#endif
            if (modelObj == null)
            {
                modelObj = Object.Instantiate(signPrefab, root.transform);
            }

            modelObj.name = "SignpostModel";
            modelObj.transform.localPosition = Vector3.zero;
            modelObj.transform.localRotation = Quaternion.identity;
            modelObj.transform.localScale = BaseSignProportions * uniformScale;

            foreach (Collider col in modelObj.GetComponentsInChildren<Collider>(true))
            {
                if (col == null) continue;
                if (Application.isPlaying) Object.Destroy(col);
                else
                {
#if UNITY_EDITOR
                    if (!PrefabUtility.IsPartOfPrefabInstance(col)) Object.DestroyImmediate(col);
                    else col.enabled = false;
#else
                    Object.DestroyImmediate(col);
#endif
                }
            }

            foreach (Renderer r in modelObj.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.shadowCastingMode = ShadowCastingMode.On;
            }
        }
        else
        {
            modelObj = BuildMinimalFallbackBoard(root.transform, uniformScale);
        }

        SplitSignLines(rawLabel, out string upperText, out string lowerText);
        StampEngravedTextOnPlanks(root.transform, modelObj.transform, upperText, lowerText, uniformScale);

        return root;
    }

    /// <summary>
    /// Replaces an existing placeholder or legacy signpost GameObject in-place (preserving parent and position,
    /// with optional yaw override to correct signpost arrow alignment).
    /// </summary>
    public static void UpgradeExistingSignInPlace(
        GameObject existingSign,
        string rawLabel,
        float uniformScale = 1.0f,
        float? overrideYawDegrees = null)
    {
        if (existingSign == null) return;
        if (existingSign.transform.Find(MarkerChildName) != null) return;

        Transform parent = existingSign.transform.parent;
        string signName = existingSign.name;
        Vector3 pos = existingSign.transform.position;
        float yaw = overrideYawDegrees.HasValue ? overrideYawDegrees.Value : existingSign.transform.eulerAngles.y;

        DeadweightUIBuilder.SafeDestroyGameObject(existingSign);
        CreateEngravedSignpost(parent, signName, pos, yaw, rawLabel, uniformScale);
    }

    private static void SplitSignLines(string rawLabel, out string upperText, out string lowerText)
    {
        upperText = "";
        lowerText = "";
        if (string.IsNullOrEmpty(rawLabel)) return;

        string clean = RichTagRegex.Replace(rawLabel, "");
        clean = clean.Replace("←", "").Replace("→", "").Replace("↑", "").Replace("↓", "").Trim();

        int sepIdx = clean.IndexOf("||");
        if (sepIdx >= 0)
        {
            upperText = CleanMultilineBlock(clean.Substring(0, sepIdx));
            lowerText = CleanMultilineBlock(clean.Substring(sepIdx + 2));
            return;
        }

        string[] lines = clean.Split('\n');
        var nonEmpty = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (!string.IsNullOrEmpty(trimmed)) nonEmpty.Add(trimmed);
        }

        if (nonEmpty.Count == 0) return;
        if (nonEmpty.Count == 1)
        {
            upperText = nonEmpty[0];
            lowerText = "";
            return;
        }
        if (nonEmpty.Count == 2)
        {
            upperText = nonEmpty[0];
            lowerText = nonEmpty[1];
            return;
        }

        upperText = nonEmpty[0];
        lowerText = string.Join("\n", nonEmpty.GetRange(1, nonEmpty.Count - 1));
    }

    private static string CleanMultilineBlock(string block)
    {
        if (string.IsNullOrWhiteSpace(block)) return "";
        string[] lines = block.Split('\n');
        var list = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (!string.IsNullOrEmpty(t)) list.Add(t);
        }
        return string.Join("\n", list);
    }

    private static void StampEngravedTextOnPlanks(
        Transform root,
        Transform modelRoot,
        string upperText,
        string lowerText,
        float uniformScale)
    {
        // Measure exact Upper (wide along X) and Lower (wide along Z) plank bounds from Signpost.fbx in root-local space
        bool hasUpper = false;
        Bounds upperBounds = default;
        bool hasLower = false;
        Bounds lowerBounds = default;

        float scaleX = BaseSignProportions.x * uniformScale;
        float scaleY = BaseSignProportions.y * uniformScale;
        float scaleZ = BaseSignProportions.z * uniformScale;

        float minBoardY = 0.85f * scaleY;
        float boardArmThreshold = 0.22f * Mathf.Min(scaleX, scaleZ);

        MeshFilter[] filters = modelRoot.GetComponentsInChildren<MeshFilter>(true);
        for (int f = 0; f < filters.Length; f++)
        {
            MeshFilter mf = filters[f];
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            Vector3[] verts = mf.sharedMesh.vertices;
            Transform t = mf.transform;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 local = root.InverseTransformPoint(t.TransformPoint(verts[i]));
                if (local.y < minBoardY) continue;

                // Upper board spans along X (|x| > 0.22 * scale, y in [1.315, 1.658])
                if (Mathf.Abs(local.x) > boardArmThreshold)
                {
                    if (!hasUpper) { upperBounds = new Bounds(local, Vector3.zero); hasUpper = true; }
                    else upperBounds.Encapsulate(local);
                }

                // Lower board spans along Z (|z| > 0.22 * scale, y in [0.936, 1.289])
                if (Mathf.Abs(local.z) > boardArmThreshold)
                {
                    if (!hasLower) { lowerBounds = new Bounds(local, Vector3.zero); hasLower = true; }
                    else lowerBounds.Encapsulate(local);
                }
            }
        }

        // Exact pre-measured Signpost.fbx (exported upright from sign.blend) fallback bounds
        if (!hasUpper)
        {
            upperBounds = new Bounds(
                new Vector3(0f, 1.4865f * scaleY, -0.0555f * scaleZ),
                new Vector3(1.667f * scaleX, 0.344f * scaleY, 0.051f * scaleZ));
        }
        if (!hasLower)
        {
            lowerBounds = new Bounds(
                new Vector3(-0.089f * scaleX, 1.1125f * scaleY, 0f),
                new Vector3(0.066f * scaleX, 0.353f * scaleY, 1.627f * scaleZ));
        }

        // Flush on the unobstructed outer wooden face of each plank (zero floating, zero post overlap, zero mirror bleed)
        float surfaceEpsilon = 0.0045f * Mathf.Min(scaleX, scaleZ);

        // 1. Upper Plank (wide along X; unobstructed front face at min.z facing -Z)
        if (!string.IsNullOrEmpty(upperText))
        {
            float w = upperBounds.size.x * 0.62f;
            float h = upperBounds.size.y * 0.58f;
            float cx = upperBounds.center.x + upperBounds.size.x * 0.01f;
            float cy = upperBounds.center.y;
            float cz = upperBounds.min.z - surfaceEpsilon;

            CreateEngravedTextPair(
                root, "Engraved_Upper_Front", upperText,
                new Vector3(cx, cy, cz),
                Quaternion.identity,
                w, h, uniformScale);
        }

        // 2. Lower Plank (wide along Z; unobstructed outer face at min.x facing -X)
        //    Shift center slightly along -Z (-0.075 * length) so text stays 100% inside the full-height flat region
        //    and NEVER extends over the sloped splintered tip at +Z!
        if (!string.IsNullOrEmpty(lowerText))
        {
            float w = lowerBounds.size.z * 0.56f;
            float h = lowerBounds.size.y * 0.58f;
            float cx = lowerBounds.min.x - surfaceEpsilon;
            float cy = lowerBounds.center.y;
            float cz = lowerBounds.center.z - lowerBounds.size.z * 0.075f;

            CreateEngravedTextPair(
                root, "Engraved_Lower_Front", lowerText,
                new Vector3(cx, cy, cz),
                Quaternion.Euler(0f, 90f, 0f),
                w, h, uniformScale);
        }
    }

    /// <summary>
    /// Creates a two-layer chiseled/engraved wood text effect pressed flat onto the wooden board's outer face:
    /// a subtle pale wood-bevel catch-light slightly behind & down-right + a deep dark carved timber groove on top.
    /// Text auto-sizes strictly within (boxWidth x boxHeight) so it NEVER overflows outside the plank.
    /// </summary>
    private static void CreateEngravedTextPair(
        Transform parent,
        string name,
        string text,
        Vector3 localPos,
        Quaternion localRot,
        float boxWidth,
        float boxHeight,
        float uniformScale)
    {
        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = localRot;

        float bevelShift = 0.0032f * uniformScale;

        // Layer 1: Subtle pale wood-rim catch-light tucked slightly behind the dark groove
        GameObject bevelObj = new GameObject("CarvedBevelHighlight");
        bevelObj.transform.SetParent(holder.transform, false);
        bevelObj.transform.localPosition = new Vector3(bevelShift, -bevelShift, 0.0012f * uniformScale);
        bevelObj.transform.localRotation = Quaternion.identity;
        ConfigureEngravedTmp(
            bevelObj.AddComponent<TextMeshPro>(),
            text,
            boxWidth,
            boxHeight,
            new Color(0.68f, 0.57f, 0.44f, 0.42f));

        // Layer 2: Deep dark chiseled/wood-burned recess sitting flush on the board
        GameObject grooveObj = new GameObject("CarvedDarkGroove");
        grooveObj.transform.SetParent(holder.transform, false);
        grooveObj.transform.localPosition = Vector3.zero;
        grooveObj.transform.localRotation = Quaternion.identity;
        ConfigureEngravedTmp(
            grooveObj.AddComponent<TextMeshPro>(),
            text,
            boxWidth,
            boxHeight,
            new Color(0.08f, 0.048f, 0.025f, 0.96f));
    }

    private static void ConfigureEngravedTmp(
        TextMeshPro tmp,
        string text,
        float boxWidth,
        float boxHeight,
        Color color)
    {
        tmp.text = text;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.20f;
        tmp.fontSizeMax = 1.05f;
        tmp.characterSpacing = 1.0f;
        tmp.lineSpacing = -4f;
        tmp.color = color;
        tmp.margin = Vector4.zero;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Truncate;
        tmp.rectTransform.sizeDelta = new Vector2(Mathf.Max(0.35f, boxWidth), Mathf.Max(0.12f, boxHeight));
    }

    private static GameObject BuildMinimalFallbackBoard(Transform parent, float scale)
    {
        GameObject fallback = new GameObject("SignpostFallback");
        fallback.transform.SetParent(parent, false);
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.transform.SetParent(fallback.transform, false);
        pole.transform.localPosition = new Vector3(0f, 0.85f * scale, 0f);
        pole.transform.localScale = new Vector3(0.11f, 0.85f, 0.11f) * scale;
        Collider pc = pole.GetComponent<Collider>();
        if (pc != null) { if (Application.isPlaying) Object.Destroy(pc); else Object.DestroyImmediate(pc); }

        GameObject upper = GameObject.CreatePrimitive(PrimitiveType.Cube);
        upper.transform.SetParent(fallback.transform, false);
        upper.transform.localPosition = new Vector3(0f, 1.486f * scale, -0.055f * scale);
        upper.transform.localScale = new Vector3(1.66f, 0.34f, 0.052f) * scale;
        Collider uc = upper.GetComponent<Collider>();
        if (uc != null) { if (Application.isPlaying) Object.Destroy(uc); else Object.DestroyImmediate(uc); }

        GameObject lower = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lower.transform.SetParent(fallback.transform, false);
        lower.transform.localPosition = new Vector3(-0.089f * scale, 1.112f * scale, 0f);
        lower.transform.localScale = new Vector3(0.066f, 0.35f, 1.62f) * scale;
        Collider lc = lower.GetComponent<Collider>();
        if (lc != null) { if (Application.isPlaying) Object.Destroy(lc); else Object.DestroyImmediate(lc); }

        return fallback;
    }
}
