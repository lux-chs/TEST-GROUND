using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds gritty packed-dirt / cobblestone horror pathways with lantern posts and signposts
/// connecting the Pier/Port, Cabin, scattered Harbor NPCs (Barnaby, Rusty Pete, Sister Mara),
/// and the PSX Horror Graveyard, while clearing overlapping trees/bushes from the trails.
/// </summary>
public static class HarborPathwayBuilder
{
    public const string PathwaysRootName = "Blackwater_Pathways";
    public const string VersionMarkerName = "Pathways_V1";

    // Scattered NPC & landmark world positions (all clear of Cabin_House & shoreline z=7.5)
    public static readonly Vector3 PierCrossroadsPos = new Vector3(0f, 0f, 3.2f);
    public static readonly Vector3 ForemanVancePos = new Vector3(-2.8f, 0f, 6.2f);
    public static readonly Vector3 BoyOnPierPos = new Vector3(-1.45f, 0.48f, 13.6f);
    public static readonly Vector3 BarnabyPos = new Vector3(24.0f, 0f, -2.5f);
    public static readonly Vector3 RustyPetePos = new Vector3(-36.0f, 0f, 1.5f);
    public static readonly Vector3 SisterMaraPos = new Vector3(46.0f, 0f, 2.0f);
    public static readonly Vector3 GraveyardGateApproachPos = new Vector3(67.0f, 0f, -92.0f);

    private static Material cachedPathMat;
    private static Material cachedPostWoodMat;
    private static Material cachedLanternGlowMat;
    private static Material cachedSignBoardMat;

    private static readonly Vector3[][] AllTrails =
    {
        // 1. Pier Entrance -> Harbor Crossroads -> Cabin Front Yard
        new[]
        {
            new Vector3(0f, 0f, 7.2f),
            new Vector3(0f, 0f, 3.2f),
            new Vector3(-7.5f, 0f, 3.5f),
            new Vector3(-14.0f, 0f, 4.2f)
        },
        // 2. West Trail: Cabin Front -> Rusty Pete's Gunsmith Workshop
        new[]
        {
            new Vector3(-14.0f, 0f, 4.2f),
            new Vector3(-24.5f, 0f, 3.2f),
            new Vector3(-34.5f, 0f, 1.8f)
        },
        // 3. East Coastal Trail: Harbor Crossroads -> Barnaby's Stall -> Sister Mara's Overlook
        new[]
        {
            new Vector3(0f, 0f, 3.2f),
            new Vector3(11.5f, 0f, 0.8f),
            new Vector3(23.5f, 0f, -2.0f),
            new Vector3(35.0f, 0f, 0.0f),
            new Vector3(45.5f, 0f, 1.8f)
        },
        // 4. Graveyard Trail: Branches off East Trail -> Winds through woods to PSX Graveyard West Gate
        new[]
        {
            new Vector3(15.5f, 0f, -0.4f),
            new Vector3(21.0f, 0f, -18.0f),
            new Vector3(30.5f, 0f, -38.0f),
            new Vector3(42.0f, 0f, -60.0f),
            new Vector3(53.0f, 0f, -80.0f),
            new Vector3(61.5f, 0f, -90.5f),
            new Vector3(68.5f, 0f, -92.0f)
        }
    };

    private static readonly Vector3[] NpcClearingCenters =
    {
        new Vector3(24.0f, 0f, -2.5f),  // Barnaby
        new Vector3(-36.0f, 0f, 1.5f),  // Rusty Pete
        new Vector3(46.0f, 0f, 2.0f),   // Sister Mara
        new Vector3(-2.8f, 0f, 6.2f),   // Foreman Vance
        new Vector3(2.8f, 0f, 6.2f)     // Port Fish Box
    };

    public static void BuildOrRefreshPathways()
    {
        // Force-refresh material instances so Edit Mode persists real Material assets
        cachedPathMat = null;
        cachedPostWoodMat = null;
        cachedLanternGlowMat = null;
        cachedSignBoardMat = null;
        EnsureMaterials();
        ClearFoliageAlongTrailsAndClearings();

        GameObject existing = GameObject.Find(PathwaysRootName);
        if (existing != null && existing.transform.Find(VersionMarkerName) != null)
        {
            return;
        }
        if (existing != null)
        {
            DeadweightUIBuilder.SafeDestroyGameObject(existing);
        }

        GameObject root = new GameObject(PathwaysRootName);
        Transform rt = root.transform;

        GameObject marker = new GameObject(VersionMarkerName);
        marker.transform.SetParent(rt, false);

        // Build each winding trail as connected ground-hugging dirt/cobble segments + circular junctions
        for (int t = 0; t < AllTrails.Length; t++)
        {
            Vector3[] pts = AllTrails[t];
            float width = t == 3 ? 3.2f : 2.9f;
            float lanternSpacing = t == 3 ? 20f : 16f;
            BuildPolylineTrail(rt, $"Trail_{t}", pts, width, lanternSpacing);
        }

        // Packed-dirt clearing pads under each scattered NPC so their stalls sit on solid ground
        CreateClearingPad(rt, "Pad_HarborCrossroads", PierCrossroadsPos, 4.4f);
        CreateClearingPad(rt, "Pad_BarnabyMarket", BarnabyPos, 5.2f);
        CreateClearingPad(rt, "Pad_RustyPeteWorkshop", RustyPetePos, 5.2f);
        CreateClearingPad(rt, "Pad_SisterMaraOverlook", SisterMaraPos, 4.6f);

        // Rustic harbor signposts so players immediately know where every path leads
        CreateSignpost(rt, "Sign_Crossroads", new Vector3(3.4f, 0f, 1.6f), 170f,
            "← RUSTY PETE\nBARNABY & MARA →\nGRAVEYARD →");
        CreateSignpost(rt, "Sign_GraveyardFork", new Vector3(14.2f, 0f, -2.6f), 135f,
            "GRAVEYARD →\n<size=75%>Keep to the lanterns</size>");
        CreateSignpost(rt, "Sign_GraveyardGate", new Vector3(64.5f, 0f, -88.2f), 90f,
            "BLACKWATER\nGRAVEYARD");
    }

    private static void BuildPolylineTrail(Transform parent, string trailName, Vector3[] points, float width, float lanternSpacing)
    {
        if (points == null || points.Length < 2) return;

        GameObject group = new GameObject(trailName);
        group.transform.SetParent(parent, false);
        Transform gt = group.transform;

        float distSinceLantern = lanternSpacing * 0.45f;
        int lanternSide = 1;

        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a = points[i];
            Vector3 b = points[i + 1];
            Vector3 delta = b - a;
            delta.y = 0f;
            float len = delta.magnitude;
            if (len < 0.25f) continue;

            Vector3 dir = delta / len;
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

            // Slightly overlap ends so joints stay seamless
            float segLen = len + width * 0.35f;
            Vector3 mid = (a + b) * 0.5f;

            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seg.name = $"Seg_{i}";
            seg.transform.SetParent(gt, false);
            seg.transform.SetPositionAndRotation(new Vector3(mid.x, 0.014f, mid.z), rot);
            seg.transform.localScale = new Vector3(width, 0.028f, segLen);
            StripCollider(seg);

            Renderer r = seg.GetComponent<Renderer>();
            if (r != null)
            {
                if (Application.isPlaying)
                {
                    Material inst = new Material(cachedPathMat);
                    Vector2 tiling = new Vector2(1.4f, Mathf.Max(1f, segLen / 2.6f));
                    if (inst.HasProperty("_BaseMap")) inst.SetTextureScale("_BaseMap", tiling);
                    if (inst.HasProperty("_MainTex")) inst.SetTextureScale("_MainTex", tiling);
                    r.sharedMaterial = inst;
                }
                else
                {
                    r.sharedMaterial = cachedPathMat;
                }
            }

            // Place alternating rustic border rocks/curb posts and horror trail lanterns
            float walked = 0f;
            while (walked < len)
            {
                float step = 3.2f;
                walked += step;
                if (walked > len - 0.8f) break;

                Vector3 p = a + dir * walked;
                distSinceLantern += step;

                if (distSinceLantern >= lanternSpacing)
                {
                    distSinceLantern = 0f;
                    Vector3 postPos = p + right * (lanternSide * (width * 0.62f + 0.35f));
                    CreateTrailLanternPost(gt, $"Lantern_{i}_{Mathf.RoundToInt(walked)}", postPos, rot);
                    lanternSide = -lanternSide;
                }
                else
                {
                    // Subtle weathered trail border stones
                    float side = ((i + Mathf.RoundToInt(walked)) % 2 == 0) ? 1f : -1f;
                    Vector3 kerbPos = p + right * (side * (width * 0.52f));
                    CreateTrailKerbStone(gt, kerbPos);
                }
            }
        }
    }

    private static void CreateClearingPad(Transform parent, string name, Vector3 center, float diameter)
    {
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = name;
        pad.transform.SetParent(parent, false);
        pad.transform.position = new Vector3(center.x, 0.010f, center.z);
        pad.transform.localScale = new Vector3(diameter, 0.012f, diameter);
        StripCollider(pad);

        Renderer r = pad.GetComponent<Renderer>();
        if (r != null)
        {
            if (Application.isPlaying)
            {
                Material inst = new Material(cachedPathMat);
                Vector2 tiling = new Vector2(2.2f, 2.2f);
                if (inst.HasProperty("_BaseMap")) inst.SetTextureScale("_BaseMap", tiling);
                if (inst.HasProperty("_MainTex")) inst.SetTextureScale("_MainTex", tiling);
                r.sharedMaterial = inst;
            }
            else
            {
                r.sharedMaterial = cachedPathMat;
            }
        }
    }

    private static void CreateTrailKerbStone(Transform parent, Vector3 pos)
    {
        GameObject stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stone.name = "KerbStone";
        stone.transform.SetParent(parent, false);
        stone.transform.position = new Vector3(pos.x, 0.05f, pos.z);
        stone.transform.rotation = Quaternion.Euler(0f, (pos.x * 37f + pos.z * 19f) % 360f, 0f);
        stone.transform.localScale = new Vector3(0.32f, 0.10f, 0.24f);
        StripCollider(stone);

        Renderer r = stone.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = cachedPostWoodMat;
    }

    private static void CreateTrailLanternPost(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), rot);

        // Weathered wooden post + cross-arm
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        pole.transform.localScale = new Vector3(0.11f, 1.25f, 0.11f);
        StripCollider(pole);
        Renderer pr = pole.GetComponent<Renderer>();
        if (pr != null) pr.sharedMaterial = cachedPostWoodMat;

        GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        arm.name = "CrossArm";
        arm.transform.SetParent(root.transform, false);
        arm.transform.localPosition = new Vector3(0f, 2.38f, 0.22f);
        arm.transform.localScale = new Vector3(0.08f, 0.08f, 0.52f);
        StripCollider(arm);
        Renderer ar = arm.GetComponent<Renderer>();
        if (ar != null) ar.sharedMaterial = cachedPostWoodMat;

        // Warm dim horror lantern hanging from cross-arm
        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lamp.name = "LanternBulb";
        lamp.transform.SetParent(root.transform, false);
        lamp.transform.localPosition = new Vector3(0f, 2.16f, 0.42f);
        lamp.transform.localScale = new Vector3(0.16f, 0.24f, 0.16f);
        StripCollider(lamp);
        Renderer lr = lamp.GetComponent<Renderer>();
        if (lr != null) lr.sharedMaterial = cachedLanternGlowMat;

        GameObject lightObj = new GameObject("TrailLight");
        lightObj.transform.SetParent(lamp.transform, false);
        Light pt = lightObj.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = new Color(1.0f, 0.66f, 0.30f);
        pt.intensity = 1.65f;
        pt.range = 8.5f;
    }

    private static void CreateSignpost(Transform parent, string name, Vector3 pos, float yaw, string label)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), Quaternion.Euler(0f, yaw, 0f));

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "SignPole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 0.95f, 0f);
        pole.transform.localScale = new Vector3(0.10f, 0.95f, 0.10f);
        StripCollider(pole);
        Renderer pr = pole.GetComponent<Renderer>();
        if (pr != null) pr.sharedMaterial = cachedPostWoodMat;

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "SignBoard";
        board.transform.SetParent(root.transform, false);
        board.transform.localPosition = new Vector3(0f, 1.72f, 0f);
        board.transform.localScale = new Vector3(1.55f, 0.62f, 0.08f);
        StripCollider(board);
        Renderer br = board.GetComponent<Renderer>();
        if (br != null) br.sharedMaterial = cachedSignBoardMat;

        GameObject txtObj = new GameObject("SignText");
        txtObj.transform.SetParent(root.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 2.38f, 0f);
        TextMeshPro tmp = txtObj.AddComponent<TextMeshPro>();
        tmp.text = label;
        tmp.fontSize = 2.1f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.92f, 0.86f, 0.72f, 0.95f);
        tmp.rectTransform.sizeDelta = new Vector2(4.4f, 1.4f);
        txtObj.AddComponent<NpcNameplateBillboard>();
    }

    private static void ClearFoliageAlongTrailsAndClearings()
    {
        GameObject envRoot = GameObject.Find(LowPolyEnvironmentBuilder.EnvironmentRootName);
        if (envRoot == null) return;

        Transform terrainRoot = envRoot.transform.Find(LowPolyEnvironmentBuilder.TerrainRootName);
        if (terrainRoot == null) return;

        Transform foliage = terrainRoot.Find("Harbor_Foliage");
        if (foliage != null)
        {
            List<GameObject> toRemove = new List<GameObject>();
            for (int i = 0; i < foliage.childCount; i++)
            {
                Transform child = foliage.GetChild(i);
                if (child == null) continue;
                Vector3 p = child.position;
                bool isTree = child.name.StartsWith("Tree_");
                float trailClear = isTree ? 4.4f : 2.6f;
                float clearingClear = isTree ? 6.8f : 4.2f;

                if (IsNearAnyTrail(p, trailClear) || IsNearAnyClearing(p, clearingClear))
                {
                    toRemove.Add(child.gameObject);
                }
            }
            foreach (GameObject go in toRemove)
            {
                DeadweightUIBuilder.SafeDestroyGameObject(go);
            }
        }

        Transform rocks = terrainRoot.Find("Shore_Rocks");
        if (rocks != null)
        {
            List<GameObject> toRemove = new List<GameObject>();
            for (int i = 0; i < rocks.childCount; i++)
            {
                Transform child = rocks.GetChild(i);
                if (child == null) continue;
                if (IsNearAnyClearing(child.position, 5.2f))
                {
                    toRemove.Add(child.gameObject);
                }
            }
            foreach (GameObject go in toRemove)
            {
                DeadweightUIBuilder.SafeDestroyGameObject(go);
            }
        }
    }

    private static bool IsNearAnyClearing(Vector3 pos, float radius)
    {
        float rSq = radius * radius;
        for (int i = 0; i < NpcClearingCenters.Length; i++)
        {
            float dx = pos.x - NpcClearingCenters[i].x;
            float dz = pos.z - NpcClearingCenters[i].z;
            if (dx * dx + dz * dz <= rSq) return true;
        }
        return false;
    }

    private static bool IsNearAnyTrail(Vector3 pos, float radius)
    {
        float rSq = radius * radius;
        for (int t = 0; t < AllTrails.Length; t++)
        {
            Vector3[] pts = AllTrails[t];
            for (int i = 0; i < pts.Length - 1; i++)
            {
                if (PointToSegmentDistSqXZ(pos, pts[i], pts[i + 1]) <= rSq)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static float PointToSegmentDistSqXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        float abx = b.x - a.x;
        float abz = b.z - a.z;
        float apx = p.x - a.x;
        float apz = p.z - a.z;
        float abLenSq = abx * abx + abz * abz;
        float t = abLenSq > 0.0001f ? Mathf.Clamp01((apx * abx + apz * abz) / abLenSq) : 0f;
        float cx = a.x + abx * t;
        float cz = a.z + abz * t;
        float dx = p.x - cx;
        float dz = p.z - cz;
        return dx * dx + dz * dz;
    }

    private static void StripCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }
    }

    private static void EnsureMaterials()
    {
        if (cachedPathMat != null) return;

        Texture2D pathTex = HorrorEnvironmentStyler.PersistTextureIfEditor(CreateGrittyCobbleDirtTexture(256), "Blackwater_PathwayTex");

        cachedPathMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_PathwayDirtCobble_Mat");
        ApplyColor(cachedPathMat, new Color(0.30f, 0.27f, 0.22f, 1f), smoothness: 0.10f);
        if (cachedPathMat.HasProperty("_BaseMap"))
        {
            cachedPathMat.SetTexture("_BaseMap", pathTex);
            cachedPathMat.SetTextureScale("_BaseMap", new Vector2(1.5f, 3.5f));
        }
        if (cachedPathMat.HasProperty("_MainTex"))
        {
            cachedPathMat.SetTexture("_MainTex", pathTex);
            cachedPathMat.SetTextureScale("_MainTex", new Vector2(1.5f, 3.5f));
        }
        HorrorEnvironmentStyler.MarkAssetDirty(cachedPathMat);

        cachedPostWoodMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_TrailPost_Mat");
        ApplyColor(cachedPostWoodMat, new Color(0.18f, 0.14f, 0.11f, 1f), smoothness: 0.12f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedPostWoodMat);

        cachedSignBoardMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_SignBoard_Mat");
        ApplyColor(cachedSignBoardMat, new Color(0.24f, 0.18f, 0.13f, 1f), smoothness: 0.14f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedSignBoardMat);

        cachedLanternGlowMat = HorrorEnvironmentStyler.GetOrCreateMaterial("Blackwater_TrailLantern_Mat");
        ApplyColor(cachedLanternGlowMat, new Color(1.0f, 0.72f, 0.34f, 1f), smoothness: 0.4f);
        cachedLanternGlowMat.EnableKeyword("_EMISSION");
        if (cachedLanternGlowMat.HasProperty("_EmissionColor"))
            cachedLanternGlowMat.SetColor("_EmissionColor", new Color(1.0f, 0.64f, 0.24f) * 2.2f);
        HorrorEnvironmentStyler.MarkAssetDirty(cachedLanternGlowMat);
    }

    private static void ApplyColor(Material mat, Color color, float smoothness)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
    }

    private static Texture2D CreateGrittyCobbleDirtTexture(int size)
    {
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                // Damp dark center dirt with rough stone speckles & darkened muddy edges
                float edgeFade = 1f - Mathf.Pow(Mathf.Abs(u * 2f - 1f), 2.4f) * 0.42f;
                float n1 = Mathf.PerlinNoise(u * 9f + 3.1f, v * 9f + 1.7f);
                float n2 = Mathf.PerlinNoise(u * 27f + 7.4f, v * 27f + 5.2f);
                float cobble = Mathf.PerlinNoise(u * 16f + 11.3f, v * 16f + 9.8f);
                float h = (n1 * 0.5f + n2 * 0.3f + (cobble > 0.66f ? 0.25f : 0f)) * edgeFade;
                Color c = Color.Lerp(new Color(0.28f, 0.24f, 0.19f), new Color(0.76f, 0.70f, 0.58f), Mathf.Clamp01(h));
                pixels[y * size + x] = c;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Blackwater_PathwayTex",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        tex.SetPixels(pixels);
        tex.Apply(true);
        return tex;
    }
}
