#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Auto-configures the FreeBodyParts FBX models (SeveredHand, Heart, Brain, Eyeball) with URP Lit
/// materials + textures and exports ready-to-load runtime prefabs into Assets/Resources/Deadweight/BodyParts/
/// so DeepLureFishCatalog uses real animated 3D body parts when fishing at high insanity.
/// </summary>
[InitializeOnLoad]
public static class DeadweightBodyPartAssetImporter
{
    public const string ModelsRoot = "Assets/Deadweight/Models/BodyParts";
    public const string TexturesRoot = ModelsRoot + "/Textures";
    public const string MaterialsRoot = "Assets/Deadweight/Materials/BodyParts";
    public const string ResourcesPrefabsRoot = "Assets/Resources/Deadweight/BodyParts";

    private readonly struct BodyPartSpec
    {
        public readonly string Key;
        public readonly string FbxFile;
        public readonly string TextureFile;
        public readonly float Smoothness;

        public BodyPartSpec(string key, string fbxFile, string textureFile, float smoothness)
        {
            Key = key;
            FbxFile = fbxFile;
            TextureFile = textureFile;
            Smoothness = smoothness;
        }
    }

    private static readonly BodyPartSpec[] Specs =
    {
        new BodyPartSpec("SeveredHand", "SeveredHand.fbx", "severed_hand.png", 0.36f),
        new BodyPartSpec("Heart",       "Heart.fbx",       "heart.png",        0.64f),
        new BodyPartSpec("Brain",       "Brain.fbx",       "brain.png",        0.58f),
        new BodyPartSpec("Eyeball",     "Eyeball.fbx",     "eyeball.png",      0.86f),
    };

    private const string BuildVersionSessionKey = "Deadweight_BodyParts_BuildV3";

    static DeadweightBodyPartAssetImporter()
    {
        EditorApplication.delayCall += AutoBuildIfMissing;
    }

    private static void AutoBuildIfMissing()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;

        bool needsBuild = false;
        for (int i = 0; i < Specs.Length; i++)
        {
            string prefabPath = $"{ResourcesPrefabsRoot}/BodyPart_{Specs[i].Key}.prefab";
            if (!File.Exists(prefabPath))
            {
                needsBuild = true;
                break;
            }
        }

        // Auto-rebuild if Brain still has stray planes, or if Heart does not yet have its repaired outward-winding mesh
        if (!needsBuild)
        {
            GameObject brainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ResourcesPrefabsRoot}/BodyPart_Brain.prefab");
            if (brainPrefab != null)
            {
                foreach (Transform t in brainPrefab.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name.IndexOf("plane", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        needsBuild = true;
                        break;
                    }
                }
            }

            if (!needsBuild)
            {
                GameObject heartPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ResourcesPrefabsRoot}/BodyPart_Heart.prefab");
                MeshFilter heartMf = heartPrefab != null ? heartPrefab.GetComponentInChildren<MeshFilter>(true) : null;
                if (heartMf == null || heartMf.sharedMesh == null || heartMf.sharedMesh.vertexCount == 0 ||
                    heartMf.sharedMesh.name != "Mesh_Heart_Fixed")
                {
                    needsBuild = true;
                }
            }
        }

        if (!needsBuild && !SessionState.GetBool(BuildVersionSessionKey, false))
        {
            needsBuild = true;
        }

        if (!needsBuild) return;
        SessionState.SetBool(BuildVersionSessionKey, true);
        ImportAndBuildAllBodyParts();
    }

    [MenuItem("Tools/Deadweight/19. Import FreeBodyParts Fishing Models")]
    public static void ImportAndBuildAllBodyParts()
    {
        EnsureFolder("Assets/Deadweight", "Materials");
        EnsureFolder("Assets/Deadweight/Materials", "BodyParts");
        EnsureFolder("Assets", "Resources");
        EnsureFolder("Assets/Resources", "Deadweight");
        EnsureFolder("Assets/Resources/Deadweight", "BodyParts");

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        int built = 0;
        for (int i = 0; i < Specs.Length; i++)
        {
            BodyPartSpec spec = Specs[i];
            string fbxPath = $"{ModelsRoot}/{spec.FbxFile}";
            string texPath = $"{TexturesRoot}/{spec.TextureFile}";
            string matPath = $"{MaterialsRoot}/Mat_BodyPart_{spec.Key}.mat";
            string prefabPath = $"{ResourcesPrefabsRoot}/BodyPart_{spec.Key}.prefab";

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxAsset == null)
            {
                Debug.LogWarning($"[Deadweight] Body part FBX not found at {fbxPath}");
                continue;
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Material mat = CreateOrUpdateMaterial(matPath, tex, spec.Smoothness);

            // Remap embedded materials on the FBX importer
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer != null && mat != null)
            {
                bool changed = false;
                if (importer.importCameras) { importer.importCameras = false; changed = true; }
                if (importer.importLights) { importer.importLights = false; changed = true; }
                if (importer.importAnimation) { importer.importAnimation = false; changed = true; }
                if (!importer.isReadable) { importer.isReadable = true; changed = true; }

                var existingMap = importer.GetExternalObjectMap();
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                {
                    if (sub is Material subMat)
                    {
                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                        if (!existingMap.TryGetValue(id, out Object cur) || cur != mat)
                        {
                            importer.AddRemap(id, mat);
                            changed = true;
                        }
                    }
                }
                if (changed)
                {
                    importer.SaveAndReimport();
                    fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                    if (fbxAsset == null) continue;
                }
            }

            // Build clean runtime prefab centered on origin (unpacked so stray reference planes can be stripped cleanly)
            GameObject root = new GameObject($"BodyPart_{spec.Key}");
            GameObject model = Object.Instantiate(fbxAsset, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            // Strip stray 2D reference image planes exported inside FBX models (e.g. Brain.fbx's 'plane' and 'plane_1')
            MeshFilter[] meshFilters = model.GetComponentsInChildren<MeshFilter>(true);
            for (int mfIdx = 0; mfIdx < meshFilters.Length; mfIdx++)
            {
                MeshFilter mf = meshFilters[mfIdx];
                if (mf == null) continue;
                string childName = mf.gameObject.name.ToLowerInvariant();
                bool isNamedPlane = childName.Contains("plane") || childName.Contains("quad");
                bool isFlat2DRef = false;
                if (mf.sharedMesh != null)
                {
                    Vector3 sz = mf.sharedMesh.bounds.size;
                    float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
                    float minDim = Mathf.Min(sz.x, Mathf.Min(sz.y, sz.z));
                    if (maxDim > 0.001f && minDim < maxDim * 0.01f && mf.sharedMesh.triangles.Length <= 12)
                    {
                        isFlat2DRef = true;
                    }
                }
                if (isNamedPlane || isFlat2DRef)
                {
                    Object.DestroyImmediate(mf.gameObject);
                }
            }

            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            // Repair inverted/mixed-winding polygons on Heart.fbx natively in Unity Mesh space
            if (spec.Key == "Heart")
            {
                MeshFilter heartMf = model.GetComponentInChildren<MeshFilter>(true);
                if (heartMf != null && heartMf.sharedMesh != null && heartMf.sharedMesh.vertexCount > 0)
                {
                    string fixedMeshPath = $"{MaterialsRoot}/Mesh_Heart_Fixed.asset";
                    Mesh repaired = BuildConsistentOutwardMeshAsset(heartMf.sharedMesh, fixedMeshPath, "Mesh_Heart_Fixed");
                    if (repaired != null)
                    {
                        heartMf.sharedMesh = repaired;
                    }
                }
            }

            if (mat != null)
            {
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                    Material[] mats = new Material[count];
                    for (int m = 0; m < count; m++) mats[m] = mat;
                    r.sharedMaterials = mats;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            built++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Deadweight] Imported & built {built}/4 FreeBodyParts fishing prefabs in {ResourcesPrefabsRoot}.");

        // Refresh any open Edit Mode showcase so the user sees the repaired Heart & clean Brain immediately
        if (GameObject.Find(DeepLureFishAssetImporter.FishShowcaseName) != null)
        {
            DeepLureFishAssetImporter.SpawnAllFishShowcaseInEditMode();
        }
        else if (GameObject.Find(DeepLureFishAssetImporter.BodyPartsShowcaseName) != null)
        {
            DeepLureFishAssetImporter.SpawnBodyPartsShowcaseInEditMode();
        }
    }

    private static Material CreateOrUpdateMaterial(string matPath, Texture2D tex, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(matPath) };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.04f);

        // Enforce solid opaque rendering (never see-through)
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
        if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;

        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// Clones a closed Unity Mesh, enforces consistent outward (clockwise, positive signed volume) triangle
    /// winding across every connected manifold component using quantized vertex positions (handling UV seams),
    /// recalculates outward normals, and saves/updates the repaired Mesh asset on disk.
    /// </summary>
    private static Mesh BuildConsistentOutwardMeshAsset(Mesh srcMesh, string assetPath, string meshName)
    {
        if (srcMesh == null || srcMesh.vertexCount == 0) return null;

        Mesh repaired = Object.Instantiate(srcMesh);
        repaired.name = meshName;

        Vector3[] verts = repaired.vertices;
        if (verts == null || verts.Length == 0)
        {
            Object.DestroyImmediate(repaired);
            return null;
        }

        // Map UV-split duplicate vertices at identical 3D positions to canonical position IDs
        var posToId = new Dictionary<Vector3Int, int>(verts.Length);
        int[] vertToPosId = new int[verts.Length];
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < verts.Length; i++)
        {
            centroid += verts[i];
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(verts[i].x * 10000f),
                Mathf.RoundToInt(verts[i].y * 10000f),
                Mathf.RoundToInt(verts[i].z * 10000f));
            if (!posToId.TryGetValue(key, out int id))
            {
                id = posToId.Count;
                posToId[key] = id;
            }
            vertToPosId[i] = id;
        }
        centroid /= verts.Length;

        int totalFlipped = 0;
        int subCount = repaired.subMeshCount;
        for (int sub = 0; sub < subCount; sub++)
        {
            int[] tris = repaired.GetTriangles(sub);
            int triCount = tris.Length / 3;
            if (triCount == 0) continue;

            // Build undirected edge -> list of (triIndex, rawDirectionSign)
            var edgeMap = new Dictionary<long, List<(int tri, int sign)>>(triCount * 3);
            for (int t = 0; t < triCount; t++)
            {
                int p0 = vertToPosId[tris[t * 3]];
                int p1 = vertToPosId[tris[t * 3 + 1]];
                int p2 = vertToPosId[tris[t * 3 + 2]];
                AddUndirectedEdge(edgeMap, p0, p1, t);
                AddUndirectedEdge(edgeMap, p1, p2, t);
                AddUndirectedEdge(edgeMap, p2, p0, t);
            }

            // BFS consistent orientation per connected manifold component
            int[] orient = new int[triCount]; // 0 = unvisited, +1 = keep, -1 = flip
            var queue = new Queue<int>();
            var component = new List<int>();

            for (int start = 0; start < triCount; start++)
            {
                if (orient[start] != 0) continue;
                component.Clear();
                orient[start] = 1;
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    component.Add(cur);

                    int curOrient = orient[cur];
                    int p0 = vertToPosId[tris[cur * 3]];
                    int p1 = vertToPosId[tris[cur * 3 + 1]];
                    int p2 = vertToPosId[tris[cur * 3 + 2]];

                    PropagateEdge(edgeMap, p0, p1, cur, curOrient, orient, queue);
                    PropagateEdge(edgeMap, p1, p2, cur, curOrient, orient, queue);
                    PropagateEdge(edgeMap, p2, p0, cur, curOrient, orient, queue);
                }

                // Compute signed volume of this component relative to centroid (positive = outward CW in Unity LH)
                float signedVol = 0f;
                for (int k = 0; k < component.Count; k++)
                {
                    int ti = component[k];
                    int i0 = tris[ti * 3];
                    int i1 = orient[ti] > 0 ? tris[ti * 3 + 1] : tris[ti * 3 + 2];
                    int i2 = orient[ti] > 0 ? tris[ti * 3 + 2] : tris[ti * 3 + 1];
                    Vector3 v0 = verts[i0] - centroid;
                    Vector3 v1 = verts[i1] - centroid;
                    Vector3 v2 = verts[i2] - centroid;
                    signedVol += Vector3.Dot(v0, Vector3.Cross(v1, v2)) / 6f;
                }

                if (signedVol < 0f)
                {
                    for (int k = 0; k < component.Count; k++)
                    {
                        orient[component[k]] = -orient[component[k]];
                    }
                }
            }

            for (int t = 0; t < triCount; t++)
            {
                if (orient[t] < 0)
                {
                    int tmp = tris[t * 3 + 1];
                    tris[t * 3 + 1] = tris[t * 3 + 2];
                    tris[t * 3 + 2] = tmp;
                    totalFlipped++;
                }
            }

            repaired.SetTriangles(tris, sub);
        }

        repaired.RecalculateNormals();
        repaired.RecalculateBounds();
        repaired.RecalculateTangents();

        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            EditorUtility.CopySerialized(repaired, existing);
            existing.name = meshName;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(repaired);
            Debug.Log($"[Deadweight] Repaired {meshName} (flipped {totalFlipped} inverted triangles to outward winding).");
            return existing;
        }

        AssetDatabase.CreateAsset(repaired, assetPath);
        Debug.Log($"[Deadweight] Created {meshName} (flipped {totalFlipped} inverted triangles to outward winding).");
        return repaired;
    }

    private static long PackUndirectedEdge(int a, int b, out int rawSign)
    {
        if (a < b)
        {
            rawSign = 1;
            return ((long)a << 32) | (uint)b;
        }
        rawSign = -1;
        return ((long)b << 32) | (uint)a;
    }

    private static void AddUndirectedEdge(Dictionary<long, List<(int tri, int sign)>> map, int a, int b, int triIdx)
    {
        if (a == b) return;
        long key = PackUndirectedEdge(a, b, out int sign);
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<(int, int)>(2);
            map[key] = list;
        }
        list.Add((triIdx, sign));
    }

    private static void PropagateEdge(
        Dictionary<long, List<(int tri, int sign)>> map,
        int a,
        int b,
        int curTri,
        int curOrient,
        int[] orient,
        Queue<int> queue)
    {
        if (a == b) return;
        long key = PackUndirectedEdge(a, b, out int curRawSign);
        if (!map.TryGetValue(key, out var list) || list.Count != 2) return;

        int curDir = curRawSign * curOrient;
        for (int i = 0; i < list.Count; i++)
        {
            int nb = list[i].tri;
            if (nb == curTri || orient[nb] != 0) continue;
            // Adjacent manifold triangles must traverse their shared edge in opposite directions
            orient[nb] = -curDir * list[i].sign;
            queue.Enqueue(nb);
        }
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
#endif
