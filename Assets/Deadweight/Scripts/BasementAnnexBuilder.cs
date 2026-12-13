using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Builds the rustic Cellar Shed on the West side of the FurnishedCabin, aligns and prepares
/// Basement.fbx's L-shaped concrete staircase & textured interior, hides extra decorative FBX doors,
/// wires the locked BasementDoor + slow-walk descent cutscene + wife & children keepsake vignette,
/// builds snag-free stair ramp colliders + BasementStairAssist, and carves the visual ground opening.
/// </summary>
public static class BasementAnnexBuilder
{
    public const string AnnexRootName = "Basement_CellarShed";
    public const string CutoutTagName = "_StairwellCarved";

    private const string AnnexMatResPrefix = "Deadweight/BasementAnnex/";
    private const string AnnexMatEditorPrefix = "Assets/Resources/Deadweight/BasementAnnex/";
    private const string AnnexTexResPrefix = "Deadweight/BasementAnnex/Textures/";
    private const string GeneratedMeshesEditorFolder = "Assets/Deadweight/Materials/CabinBasementAnnex/GeneratedMeshes";

    private static readonly Dictionary<string, Material> RuntimeMatCache = new Dictionary<string, Material>();

    public struct CabinAnchorLayout
    {
        public float westWallX;          // West exterior wall (Building.fbx X = -5.02)
        public float westRoofOverhangX;  // West roof overhang outer edge (Building.fbx X = -5.73)
        public float cabinFrontZ;        // Cabin front wall Z (Building.fbx Z = +7.53)
        public float cabinCenterZ;       // Cabin mid Z
        public float groundY;
        public float cabinScale;
    }

    public struct BasementPlacementResult
    {
        public float baseScale;
        public float basementFloorY;
        public float interiorMinX;
        public float interiorMaxX;
        public float interiorMinZ;
        public float doorPlaneZ;
        public float stairTopZ;
        public float shaftTopY;
        public Vector3 bottomOfStairsPos;
        public Bounds basementWorldBounds;
        public BasementDoor entranceDoor;
    }

    /// <summary>
    /// Measures exact West-side wall and roof anchor coordinates from FurnishedCabin_Root
    /// so the Cellar Shed sits cleanly on the other (West) side of the house without blocking any windows.
    /// </summary>
    public static CabinAnchorLayout MeasureCabinAnchors(GameObject cabinInst, Bounds cabinBounds, float groundY, float cabinScale)
    {
        Transform buildingTf = FindBuildingMeshTransform(cabinInst);
        if (buildingTf != null)
        {
            return new CabinAnchorLayout
            {
                westWallX = buildingTf.TransformPoint(new Vector3(-5.02f, 0f, 0f)).x,
                westRoofOverhangX = buildingTf.TransformPoint(new Vector3(-5.73f, 0f, 0f)).x,
                cabinFrontZ = buildingTf.TransformPoint(new Vector3(0f, 0f, 7.53f)).z,
                cabinCenterZ = buildingTf.TransformPoint(Vector3.zero).z,
                groundY = groundY,
                cabinScale = cabinScale
            };
        }

        return new CabinAnchorLayout
        {
            westWallX = cabinBounds.min.x + 0.72f * cabinScale,
            westRoofOverhangX = cabinBounds.min.x,
            cabinFrontZ = cabinBounds.max.z - 4.0f * cabinScale,
            cabinCenterZ = cabinBounds.center.z,
            groundY = groundY,
            cabinScale = cabinScale
        };
    }

    private static Transform FindBuildingMeshTransform(GameObject cabinInst)
    {
        if (cabinInst == null) return null;
        foreach (MeshFilter mf in cabinInst.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            string n = mf.gameObject.name;
            string m = mf.sharedMesh.name;
            if ((n.Equals("Building", System.StringComparison.OrdinalIgnoreCase)
                 || m.Equals("Building", System.StringComparison.OrdinalIgnoreCase))
                && !n.Contains("COL") && !m.Contains("COL"))
            {
                return mf.transform;
            }
        }
        return null;
    }

    /// <summary>
    /// Scales Basement3D_Root proportionally to the player, places it cleanly on the West (other) side
    /// of the house as a rustic backyard Cellar Shed with its locked entrance door facing +Z toward the yard,
    /// builds the wife & children's keepsake showcase inside the basement, and wires the cutscene & stairs.
    /// </summary>
    public static BasementPlacementResult SetupConnectedBasementAndAnnex(
        Transform houseRoot,
        GameObject basementInst,
        CabinAnchorLayout cabin,
        float playerHeight)
    {
        RuntimeMatCache.Clear();

        // 1. Character-proportional scale against Basement.fbx's 5.00m main room ceiling:
        //    For a ~1.89m player -> ceiling ~2.84m (baseScale ~0.567x), doorways ~2.41m, boxes ~0.57m.
        float targetCeiling = Mathf.Clamp(playerHeight * 1.50f, 2.75f, 3.05f);
        float baseScale = Mathf.Clamp(targetCeiling / 5.00f, 0.54f, 0.60f);

        const float wallT = 0.22f;

        // Place the Cellar Shed cleanly on the West side of the house (~0.95m clear of the West roof overhang)
        float shedOuterMaxX = cabin.westRoofOverhangX - 0.95f;
        float interiorMaxX = shedOuterMaxX - wallT;
        float interiorMinX = interiorMaxX - 4.00f * baseScale;

        // Align the shed front door clearly visible near the front-west yard (well clear of the front patio)
        float doorPlaneZ = cabin.cabinFrontZ - 2.2f * cabin.cabinScale;
        float interiorMinZ = doorPlaneZ - (4.01f - (-6.08f)) * baseScale; // nativeZ = +4.01
        float stairTopZ = interiorMinZ + (4.01f - (-3.39f)) * baseScale;  // nativeZ = -3.39

        float floorTargetY = cabin.groundY + 0.004f;
        float basementFloorY = floorTargetY - 7.80f * baseScale;
        float shaftTopY = floorTargetY + (12.85f - 7.80f) * baseScale;

        // 2. Place, orient (180 deg Y so door faces +Z & basement extends underground West), and prepare Basement3D_Root
        if (basementInst != null)
        {
            basementInst.transform.SetParent(houseRoot, false);
            basementInst.transform.localScale = Vector3.one * baseScale;
            basementInst.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            // Anchor native (-18.64, 7.80, +4.01) -> world (interiorMinX, floorTargetY, interiorMinZ)
            float bx = interiorMinX - 18.64f * baseScale;
            float by = basementFloorY;
            float bz = interiorMinZ + 4.01f * baseScale;
            basementInst.transform.position = new Vector3(bx, by, bz);
            Physics.SyncTransforms();

            PrepareBasementMeshesAndColliders(basementInst, baseScale);
            Physics.SyncTransforms();
        }

        // 3. Build the West-side Cellar Shed, Locked Door, Keepsake Vignette, Cutscene Waypoints & Smooth Stairs
        GameObject shedRoot = new GameObject(AnnexRootName);
        shedRoot.transform.SetParent(houseRoot, false);

        // Build family keepsakes inside the open basement hall + capture focus/camera transforms for the cutscene
        BuildFamilyKeepsakesDisplay(
            shedRoot.transform,
            basementInst,
            basementFloorY,
            baseScale,
            out GameObject keepsakeRoot,
            out Light revealLight,
            out Transform[] focusPoints,
            out Transform[] camPoints);

        // Build scripted slow-walk waypoints from the shed doorway down both flights into the basement hall
        Transform[] descentWaypoints = BuildCutsceneWaypoints(
            shedRoot.transform,
            basementInst,
            baseScale,
            interiorMinX,
            interiorMaxX,
            interiorMinZ,
            doorPlaneZ,
            stairTopZ,
            floorTargetY,
            basementFloorY);

        BasementDoor entranceDoor = BuildCellarShedStructureAndDoor(
            shedRoot.transform,
            cabin,
            baseScale,
            interiorMinX,
            interiorMaxX,
            interiorMinZ,
            doorPlaneZ,
            stairTopZ,
            shaftTopY,
            floorTargetY,
            wallT,
            keepsakeRoot,
            revealLight,
            descentWaypoints,
            focusPoints,
            camPoints);

        BuildStairwellCollidersAndAssist(
            shedRoot.transform,
            baseScale,
            interiorMinX,
            interiorMaxX,
            interiorMinZ,
            doorPlaneZ,
            floorTargetY,
            basementFloorY);

        // 4. Record stairwell cutout rect & carve visual ground meshes immediately
        BasementStairwellCutoutData cutout = houseRoot.GetComponent<BasementStairwellCutoutData>();
        if (cutout == null) cutout = houseRoot.gameObject.AddComponent<BasementStairwellCutoutData>();
        cutout.holeMinX = interiorMinX + 0.02f;
        cutout.holeMaxX = interiorMaxX - 0.02f;
        cutout.holeMinZ = interiorMinZ + 0.02f;
        cutout.holeMaxZ = stairTopZ + 0.25f;
        cutout.groundY = cabin.groundY;

        CarveGroundForCutout(cutout);

        Vector3 bottomOfStairsPos = basementInst != null
            ? basementInst.transform.TransformPoint(new Vector3(-13.0f, 0.15f, 1.8f))
            : new Vector3(interiorMinX - 3.2f, basementFloorY + 0.15f, interiorMinZ + 1.2f);
        bottomOfStairsPos.y = basementFloorY + 0.12f;

        Bounds worldBounds = ComputeBasementMainBounds(basementInst, basementFloorY, baseScale);

        Debug.Log(
            $"[Deadweight] Built West-side Cellar Shed & textured Basement3D ({baseScale:F3}x, " +
            $"ceiling={5.0f * baseScale:F2}m, floorY={basementFloorY:F2}m, shedX=[{interiorMinX:F2},{interiorMaxX:F2}], doorZ={doorPlaneZ:F2}).");

        return new BasementPlacementResult
        {
            baseScale = baseScale,
            basementFloorY = basementFloorY,
            interiorMinX = interiorMinX,
            interiorMaxX = interiorMaxX,
            interiorMinZ = interiorMinZ,
            doorPlaneZ = doorPlaneZ,
            stairTopZ = stairTopZ,
            shaftTopY = shaftTopY,
            bottomOfStairsPos = bottomOfStairsPos,
            basementWorldBounds = worldBounds,
            entranceDoor = entranceDoor
        };
    }

    /// <summary>
    /// Cleans up Basement.fbx meshes:
    /// 1. Removes static closed top entrance door (Cube.052/053) AND the two extra decorative rusty
    ///    doors inside the basement (Cube.003/004) so only the real shed entrance door exists.
    /// 2. Trims lower-stairwell shaft walls strictly below ground and trims front porch overhang flush.
    /// 3. Disables jagged stepped MeshColliders on stairs (replaced by smooth ramp BoxColliders).
    /// 4. Guarantees every concrete wall, floor, stair, and ceiling renderer has a textured material (NEVER white!).
    /// </summary>
    private static void PrepareBasementMeshesAndColliders(GameObject basementInst, float baseScale)
    {
        Transform bRoot = basementInst.transform;

        Material fallbackFloorMat = LoadAnnexMaterial("Annex_BasementFloor", new Color(0.32f, 0.33f, 0.31f));
        Material fallbackWallMat = LoadAnnexMaterial("Annex_BasementWall", new Color(0.36f, 0.35f, 0.34f));
        Material fallbackCeilingMat = LoadAnnexMaterial("Annex_BasementCeiling", new Color(0.28f, 0.29f, 0.30f));

        foreach (MeshCollider mc in basementInst.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc == null) continue;
            if (!mc.isTrigger && mc.convex) mc.convex = false;
        }

        foreach (MeshFilter mf in basementInst.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            string n = mf.gameObject.name;

            // Remove static closed entrance door (Cube.052/053) AND extra decorative doors inside basement (Cube.003/004)
            if (n == "Cube.052" || n == "Cube.053" || n == "Cube.003" || n == "Cube.004")
            {
                mf.gameObject.SetActive(false);
                continue;
            }

            // Trim stairwell concrete walls/ceiling & top landing slab so nothing pokes above ground outside the shed
            if (n == "Plane.015" || n == "Plane.018" || n == "Plane.023" ||
                n == "Plane.024" || n == "Plane.025" || n == "Cube.050")
            {
                TrimStairwellMeshInPlace(mf, bRoot);
            }

            // Guarantee interior concrete walls, floors, ceilings & stairs are NEVER left untextured white
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Material[] mats = mr.sharedMaterials;
                bool changedMat = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material cur = mats[m];
                    if (cur == null) continue;
                    string mn = cur.name.ToLowerInvariant();
                    bool hasTex = cur.mainTexture != null || (cur.HasProperty("_BaseMap") && cur.GetTexture("_BaseMap") != null);
                    if (!hasTex)
                    {
                        if (mn == "concreat" || n == "Plane")
                        {
                            mats[m] = fallbackFloorMat;
                            changedMat = true;
                        }
                        else if (mn.Contains("wet"))
                        {
                            mats[m] = fallbackCeilingMat;
                            changedMat = true;
                        }
                        else if (mn.Contains("concreat") || mn == "material.001" || n.StartsWith("Plane.") || n == "Cube.002" || n == "Cube.050")
                        {
                            mats[m] = fallbackWallMat;
                            changedMat = true;
                        }
                    }
                }
                if (changedMat)
                {
                    mr.sharedMaterials = mats;
                }
            }

            // Disable jagged stepped MeshCollider on stairs & snag colliders on flat cardboard sheets / ceiling pipes
            bool disableCollider =
                n == "Cube.002" || n == "Cube.050" ||
                n == "Plane.019" || n == "Plane.020" || n == "Plane.021" || n == "Plane.022" ||
                n == "Cube" || n == "Cube.005" || n == "Cube.007" || n == "Cube.008" ||
                n == "Cube.009" || n == "Cube.010" || n == "Cube.011" || n == "Cube.012" ||
                n == "Cube.013" || n == "Cube.014" || n == "Cube.015" ||
                n == "Circle" || n == "Circle.001" || n == "Cylinder.002" || n.StartsWith("B");

            MeshCollider existingMc = mf.GetComponent<MeshCollider>();
            if (disableCollider)
            {
                if (existingMc != null) existingMc.enabled = false;
            }
            else if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
            else if (existingMc != null)
            {
                existingMc.sharedMesh = mf.sharedMesh;
                existingMc.convex = false;
                existingMc.enabled = true;
            }
        }
    }

    private static void TrimStairwellMeshInPlace(MeshFilter mf, Transform basementRoot)
    {
        Mesh src = mf.sharedMesh;
        if (src == null) return;

        Mesh clone = Object.Instantiate(src);
        clone.name = src.name + "_Trimmed";

        Vector3[] verts = clone.vertices;
        bool modified = false;

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 worldPt = mf.transform.TransformPoint(verts[i]);
            Vector3 nativePt = basementRoot.InverseTransformPoint(worldPt);
            bool vertChanged = false;

            // Clamp the empty shaft walls above the LOWER stair flight strictly below ground
            if (nativePt.x > -18.58f && nativePt.y > 7.60f)
            {
                nativePt.y = 7.60f;
                vertChanged = true;
            }

            // Trim front porch overhang lip flush to the shed doorway wall
            if (nativePt.z < -6.28f && nativePt.y >= 7.65f)
            {
                nativePt.z = -6.28f;
                vertChanged = true;
            }

            if (vertChanged)
            {
                Vector3 newWorld = basementRoot.TransformPoint(nativePt);
                verts[i] = mf.transform.InverseTransformPoint(newWorld);
                modified = true;
            }
        }

        if (modified)
        {
            clone.vertices = verts;
            clone.RecalculateBounds();
            mf.sharedMesh = PersistMeshIfEditor(clone, "Trimmed_" + mf.gameObject.name);
        }
        else
        {
            Object.DestroyImmediate(clone);
        }
    }

    /// <summary>
    /// Builds the rustic wooden & slate-foundation Backyard Cellar Shed on the West side of the house
    /// with a pitched dark-shingle gable roof, timber corner posts, exterior porch lantern, and the
    /// single locked wooden BasementDoor entrance.
    /// </summary>
    private static BasementDoor BuildCellarShedStructureAndDoor(
        Transform parent,
        CabinAnchorLayout cabin,
        float baseScale,
        float interiorMinX,
        float interiorMaxX,
        float interiorMinZ,
        float doorPlaneZ,
        float stairTopZ,
        float shaftTopY,
        float floorY,
        float wallT,
        GameObject keepsakeRoot,
        Light revealLight,
        Transform[] descentWaypoints,
        Transform[] focusPoints,
        Transform[] camPoints)
    {
        Material shedWoodMat = LoadAnnexMaterial("Annex_DoorWood", new Color(0.36f, 0.24f, 0.15f));
        Material plywoodMat = LoadAnnexMaterial("Annex_Plywood", new Color(0.42f, 0.30f, 0.19f));
        Material slateMat = LoadAnnexMaterial("Annex_Slate", new Color(0.28f, 0.29f, 0.31f));
        Material roofMat = LoadAnnexMaterial("Annex_RoofShingles", new Color(0.22f, 0.22f, 0.20f));
        Material fasciaMat = LoadAnnexMaterial("Annex_RoofFascia", new Color(0.14f, 0.14f, 0.15f));
        Material ironMat = LoadAnnexMaterial("Annex_DarkIron", new Color(0.20f, 0.20f, 0.22f));
        Material concreteMat = LoadAnnexMaterial("Annex_BasementCeiling", new Color(0.34f, 0.34f, 0.34f));

        // Exact doorway opening matching Basement.fbx's Cube.051 opening
        float doorMinX = interiorMinX + (18.92f - 18.64f) * baseScale;
        float doorMaxX = interiorMinX + (20.93f - 18.64f) * baseScale;
        float doorW = doorMaxX - doorMinX;
        float doorH = 4.25f * baseScale;
        float doorTopY = floorY + doorH;

        const float plinthH = 0.26f;
        float outerMinX = interiorMinX - wallT;
        float outerMaxX = interiorMaxX + wallT;
        float outerMinZ = interiorMinZ - wallT;
        float outerMaxZ = doorPlaneZ + wallT;
        float shedW = outerMaxX - outerMinX;
        float shedD = outerMaxZ - outerMinZ;
        float shedMidX = (outerMinX + outerMaxX) * 0.5f;
        float shedMidZ = (outerMinZ + outerMaxZ) * 0.5f;

        float eaveTopY = shaftTopY + 0.08f; // ~2.94m wall height, classic backyard shed proportion
        float ridgeY = eaveTopY + 0.78f;    // pitched gable peak
        float plinthTopY = cabin.groundY + plinthH;
        float wallH = Mathf.Max(0.6f, eaveTopY - plinthTopY);
        float wallMidY = plinthTopY + wallH * 0.5f;

        // ── 1. Stone / Slate Foundation Plinth (all 4 sides) ─────────────────
        CreateWorldMappedBox(parent, "Shed_Plinth_West",
            new Vector3(outerMinX + wallT * 0.5f - 0.02f, cabin.groundY + plinthH * 0.5f - 0.04f, shedMidZ),
            new Vector3(wallT + 0.06f, plinthH + 0.08f, shedD + 0.08f),
            Quaternion.identity, slateMat, 0.5f, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Plinth_East",
            new Vector3(outerMaxX - wallT * 0.5f + 0.02f, cabin.groundY + plinthH * 0.5f - 0.04f, shedMidZ),
            new Vector3(wallT + 0.06f, plinthH + 0.08f, shedD + 0.08f),
            Quaternion.identity, slateMat, 0.5f, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Plinth_South",
            new Vector3(shedMidX, cabin.groundY + plinthH * 0.5f - 0.04f, outerMinZ + wallT * 0.5f - 0.02f),
            new Vector3(shedW + 0.08f, plinthH + 0.08f, wallT + 0.06f),
            Quaternion.identity, slateMat, 0.5f, addCollider: true);

        float leftPierW = Mathf.Max(0.08f, doorMinX - outerMinX);
        float rightPierW = Mathf.Max(0.10f, outerMaxX - doorMaxX);
        CreateWorldMappedBox(parent, "Shed_Plinth_NorthLeft",
            new Vector3(outerMinX + leftPierW * 0.5f, cabin.groundY + plinthH * 0.5f - 0.04f, outerMaxZ - wallT * 0.5f + 0.02f),
            new Vector3(leftPierW + 0.04f, plinthH + 0.08f, wallT + 0.06f),
            Quaternion.identity, slateMat, 0.5f, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Plinth_NorthRight",
            new Vector3(doorMaxX + rightPierW * 0.5f, cabin.groundY + plinthH * 0.5f - 0.04f, outerMaxZ - wallT * 0.5f + 0.02f),
            new Vector3(rightPierW + 0.04f, plinthH + 0.08f, wallT + 0.06f),
            Quaternion.identity, slateMat, 0.5f, addCollider: true);

        // ── 2. Weathered Timber Shed Walls ───────────────────────────────────
        const float woodUvScale = 0.55f;
        CreateWorldMappedBox(parent, "Shed_Wall_West",
            new Vector3(outerMinX + wallT * 0.5f, wallMidY, shedMidZ),
            new Vector3(wallT, wallH, shedD),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Wall_East",
            new Vector3(outerMaxX - wallT * 0.5f, wallMidY, shedMidZ),
            new Vector3(wallT, wallH, shedD),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Wall_South",
            new Vector3(shedMidX, wallMidY, outerMinZ + wallT * 0.5f),
            new Vector3(shedW, wallH, wallT),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);

        // Front (+Z) shed wall framing the entrance doorway
        CreateWorldMappedBox(parent, "Shed_Wall_NorthLeft",
            new Vector3(outerMinX + leftPierW * 0.5f, wallMidY, doorPlaneZ + wallT * 0.5f),
            new Vector3(leftPierW, wallH, wallT),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_Wall_NorthRight",
            new Vector3(doorMaxX + rightPierW * 0.5f, wallMidY, doorPlaneZ + wallT * 0.5f),
            new Vector3(rightPierW, wallH, wallT),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);

        float headerH = Mathf.Max(0.15f, eaveTopY - doorTopY);
        CreateWorldMappedBox(parent, "Shed_Wall_NorthHeader",
            new Vector3((doorMinX + doorMaxX) * 0.5f, doorTopY + headerH * 0.5f, doorPlaneZ + wallT * 0.5f),
            new Vector3(doorW + 0.04f, headerH, wallT),
            Quaternion.identity, plywoodMat, woodUvScale, addCollider: true);

        // Four vertical dark timber corner posts (gives crisp handcrafted shed silhouette)
        const float postW = 0.14f;
        float postH = eaveTopY - cabin.groundY;
        float postY = cabin.groundY + postH * 0.5f;
        CreateWorldMappedBox(parent, "Shed_Post_NW", new Vector3(outerMinX + 0.03f, postY, outerMaxZ - 0.03f), new Vector3(postW, postH, postW), Quaternion.identity, fasciaMat, 0.8f, addCollider: false);
        CreateWorldMappedBox(parent, "Shed_Post_NE", new Vector3(outerMaxX - 0.03f, postY, outerMaxZ - 0.03f), new Vector3(postW, postH, postW), Quaternion.identity, fasciaMat, 0.8f, addCollider: false);
        CreateWorldMappedBox(parent, "Shed_Post_SW", new Vector3(outerMinX + 0.03f, postY, outerMinZ + 0.03f), new Vector3(postW, postH, postW), Quaternion.identity, fasciaMat, 0.8f, addCollider: false);
        CreateWorldMappedBox(parent, "Shed_Post_SE", new Vector3(outerMaxX - 0.03f, postY, outerMinZ + 0.03f), new Vector3(postW, postH, postW), Quaternion.identity, fasciaMat, 0.8f, addCollider: false);

        // ── 3. Symmetrical Pitched Gable Shed Roof (dark shingles matching the main house) ──
        // Front & back triangular timber gable ends
        CreateSymmetricGablePrism(parent, "Shed_Gable_North", outerMinX, outerMaxX, eaveTopY, ridgeY, doorPlaneZ, outerMaxZ, plywoodMat);
        CreateSymmetricGablePrism(parent, "Shed_Gable_South", outerMinX, outerMaxX, eaveTopY, ridgeY, outerMinZ, interiorMinZ, plywoodMat);

        float halfSpanX = shedW * 0.5f + 0.36f; // generous 36cm eave overhang on West & East
        float roofDropY = (ridgeY - eaveTopY) * (halfSpanX / (shedW * 0.5f));
        float slopeLen = Mathf.Sqrt(halfSpanX * halfSpanX + roofDropY * roofDropY);
        float pitchDeg = Mathf.Atan2(roofDropY, halfSpanX) * Mathf.Rad2Deg;
        float roofLenZ = shedD + 0.72f; // overhangs nicely over the front shed door & rear wall
        float roofCenterZ = shedMidZ + 0.14f;
        const float roofT = 0.13f;

        // West roof slope
        Vector3 westSlopeMid = new Vector3(shedMidX - halfSpanX * 0.5f, ridgeY - roofDropY * 0.5f + roofT * 0.45f, roofCenterZ);
        Quaternion westSlopeRot = Quaternion.Euler(0f, 0f, pitchDeg);
        CreateWorldMappedBox(parent, "Shed_Roof_West", westSlopeMid, new Vector3(slopeLen, roofT, roofLenZ), westSlopeRot, roofMat, 0.6f, addCollider: true);

        // East roof slope
        Vector3 eastSlopeMid = new Vector3(shedMidX + halfSpanX * 0.5f, ridgeY - roofDropY * 0.5f + roofT * 0.45f, roofCenterZ);
        Quaternion eastSlopeRot = Quaternion.Euler(0f, 0f, -pitchDeg);
        CreateWorldMappedBox(parent, "Shed_Roof_East", eastSlopeMid, new Vector3(slopeLen, roofT, roofLenZ), eastSlopeRot, roofMat, 0.6f, addCollider: true);

        // Dark charcoal ridge beam cap & eave fascia trim
        CreateWorldMappedBox(parent, "Shed_Roof_RidgeCap",
            new Vector3(shedMidX, ridgeY + roofT * 0.65f, roofCenterZ),
            new Vector3(0.24f, 0.12f, roofLenZ + 0.06f),
            Quaternion.identity, fasciaMat, 0.6f, addCollider: false);
        CreateWorldMappedBox(parent, "Shed_Roof_FasciaWest",
            new Vector3(shedMidX - halfSpanX, ridgeY - roofDropY + roofT * 0.2f, roofCenterZ),
            new Vector3(0.07f, 0.16f, roofLenZ + 0.04f),
            Quaternion.identity, fasciaMat, 0.6f, addCollider: false);
        CreateWorldMappedBox(parent, "Shed_Roof_FasciaEast",
            new Vector3(shedMidX + halfSpanX, ridgeY - roofDropY + roofT * 0.2f, roofCenterZ),
            new Vector3(0.07f, 0.16f, roofLenZ + 0.04f),
            Quaternion.identity, fasciaMat, 0.6f, addCollider: false);

        // ── 4. Stone Entry Pad & Connecting Path toward Front Yard ───────────
        const float padDepth = 1.55f;
        CreateWorldMappedBox(parent, "Shed_EntrySlatePad",
            new Vector3(shedMidX, cabin.groundY - 0.015f, outerMaxZ + padDepth * 0.5f - 0.05f),
            new Vector3(shedW + 0.35f, 0.04f, padDepth),
            Quaternion.identity, slateMat, 0.45f, addCollider: true);
        CreateWorldMappedBox(parent, "Shed_DoorThreshold",
            new Vector3((doorMinX + doorMaxX) * 0.5f, cabin.groundY - 0.01f, doorPlaneZ + wallT * 0.5f),
            new Vector3(doorW + 0.14f, 0.03f, wallT + 0.14f),
            Quaternion.identity, slateMat, 0.6f, addCollider: true);

        // ── 5. Single Clean Locked Shed Entrance Door (BasementDoor!) ────────
        BasementDoor entranceDoor = BuildLockedShedEntranceDoor(
            parent,
            doorMinX,
            doorMaxX,
            floorY,
            doorTopY,
            doorPlaneZ + wallT * 0.62f,
            wallT,
            shedWoodMat,
            fasciaMat,
            ironMat,
            keepsakeRoot,
            revealLight,
            descentWaypoints,
            focusPoints,
            camPoints);

        // ── 6. Exterior Wall Lantern beside Shed Door ────────────────────────
        BuildExteriorWallLantern(
            parent,
            new Vector3(doorMaxX + Mathf.Min(0.45f, rightPierW * 0.5f), floorY + doorH * 0.78f, outerMaxZ + 0.12f),
            ironMat);

        // ── 7. Lower Stairwell Concrete Ceiling Cap (raised cleanly above brick ceiling to eliminate Z-fighting) ──
        float lowerMinX = interiorMinX - 3.66f * baseScale;
        float lowerMaxX = interiorMinX + 0.08f;
        float lowerMaxZ = interiorMinZ + 4.02f * baseScale;
        float capY = floorY - (7.80f - 7.60f) * baseScale + 0.18f;
        CreateWorldMappedBox(parent, "Shed_LowerStairCeilingCap",
            new Vector3((lowerMinX + lowerMaxX) * 0.5f, capY, (interiorMinZ + lowerMaxZ) * 0.5f),
            new Vector3(lowerMaxX - lowerMinX, 0.08f, lowerMaxZ - interiorMinZ),
            Quaternion.identity, concreteMat, 0.5f, addCollider: false);

        // ── 8. Interior Stairwell Handrail & Moody Warm Stair Bulbs ──────────
        float midLandingY = floorY - (7.80f - 3.91f) * baseScale;
        BuildStairHandrail(parent,
            new Vector3(interiorMaxX - 0.10f, floorY + 0.92f, stairTopZ + 0.05f),
            new Vector3(interiorMaxX - 0.10f, midLandingY + 0.92f, interiorMinZ + 3.85f * baseScale),
            ironMat, "Shed_StairRail_Upper");

        CreateStairBulb(parent, "Shed_StairLight_Top",
            new Vector3((interiorMinX + interiorMaxX) * 0.5f, shaftTopY - 0.25f, (stairTopZ + doorPlaneZ) * 0.5f),
            new Color(1.0f, 0.78f, 0.48f), 1.3f, 7.0f, ironMat);
        CreateStairBulb(parent, "Shed_StairLight_Mid",
            new Vector3((interiorMinX + interiorMaxX) * 0.5f, midLandingY + 2.35f, interiorMinZ + 1.1f * baseScale),
            new Color(0.95f, 0.76f, 0.46f), 1.35f, 8.5f, ironMat);

        return entranceDoor;
    }

    /// <summary>
    /// Builds the single locked wooden Cellar Shed Entrance Door with strictly unique mesh asset keys
    /// and local-space child alignment under DoorPivot so leaf, trim, iron straps, handle, and padlock
    /// always align cleanly and swing together as one solid piece.
    /// </summary>
    private static BasementDoor BuildLockedShedEntranceDoor(
        Transform parent,
        float doorMinX,
        float doorMaxX,
        float floorY,
        float doorTopY,
        float doorZ,
        float wallT,
        Material woodMat,
        Material trimMat,
        Material ironMat,
        GameObject keepsakeRoot,
        Light revealLight,
        Transform[] descentWaypoints,
        Transform[] focusPoints,
        Transform[] camPoints)
    {
        float doorW = doorMaxX - doorMinX;
        float doorH = doorTopY - floorY;
        float centerX = (doorMinX + doorMaxX) * 0.5f;

        GameObject doorRoot = new GameObject("Basement_EntranceDoor");
        doorRoot.transform.SetParent(parent, false);
        doorRoot.transform.position = new Vector3(centerX, floorY, doorZ);

        // Heavy framed timber jambs & lintel
        const float frameT = 0.085f;
        float frameDepth = wallT + 0.08f;
        CreateWorldMappedBox(doorRoot.transform, "ShedDoor_FrameLeft",
            new Vector3(doorMinX + frameT * 0.5f, floorY + doorH * 0.5f, doorZ - wallT * 0.10f),
            new Vector3(frameT, doorH, frameDepth),
            Quaternion.identity, trimMat, 0.6f, addCollider: true);
        CreateWorldMappedBox(doorRoot.transform, "ShedDoor_FrameRight",
            new Vector3(doorMaxX - frameT * 0.5f, floorY + doorH * 0.5f, doorZ - wallT * 0.10f),
            new Vector3(frameT, doorH, frameDepth),
            Quaternion.identity, trimMat, 0.6f, addCollider: true);
        CreateWorldMappedBox(doorRoot.transform, "ShedDoor_FrameTop",
            new Vector3(centerX, doorTopY - frameT * 0.5f, doorZ - wallT * 0.10f),
            new Vector3(doorW + 0.12f, frameT + 0.03f, frameDepth + 0.04f),
            Quaternion.identity, trimMat, 0.6f, addCollider: true);

        // Hinge pivot on the East (+X) jamb, swinging OUTWARD (+Z) by +108 deg when unlocked
        float leafW = doorW - frameT * 2f - 0.02f;
        float leafH = doorH - frameT - 0.02f;
        const float leafT = 0.075f;

        GameObject pivot = new GameObject("ShedDoor_Pivot");
        pivot.transform.SetParent(doorRoot.transform, false);
        pivot.transform.position = new Vector3(doorMaxX - frameT - 0.01f, floorY, doorZ + 0.02f);

        // Build all swinging door pieces strictly in pivot-local space with unique mesh names
        CreateLocalMappedBox(pivot.transform, "ShedDoor_LeafMain",
            new Vector3(-leafW * 0.5f, leafH * 0.5f + 0.01f, 0f),
            new Vector3(leafW, leafH, leafT),
            Quaternion.identity, woodMat, 0.55f, addCollider: true);

        // Raised horizontal shed door rails on exterior face
        CreateLocalMappedBox(pivot.transform, "ShedDoor_RailTop",
            new Vector3(-leafW * 0.5f, leafH - 0.16f, leafT * 0.5f + 0.012f),
            new Vector3(leafW - 0.06f, 0.13f, 0.024f),
            Quaternion.identity, trimMat, 0.6f, addCollider: false);
        CreateLocalMappedBox(pivot.transform, "ShedDoor_RailMid",
            new Vector3(-leafW * 0.5f, leafH * 0.50f, leafT * 0.5f + 0.012f),
            new Vector3(leafW - 0.06f, 0.12f, 0.024f),
            Quaternion.identity, trimMat, 0.6f, addCollider: false);
        CreateLocalMappedBox(pivot.transform, "ShedDoor_RailBot",
            new Vector3(-leafW * 0.5f, 0.18f, leafT * 0.5f + 0.012f),
            new Vector3(leafW - 0.06f, 0.14f, 0.024f),
            Quaternion.identity, trimMat, 0.6f, addCollider: false);

        // Wrought-iron strap hinges anchored near hinge (local X = 0)
        CreateLocalMappedBox(pivot.transform, "ShedDoor_HingeTop",
            new Vector3(-0.24f, leafH * 0.78f, leafT * 0.5f + 0.026f),
            new Vector3(0.44f, 0.06f, 0.02f),
            Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateLocalMappedBox(pivot.transform, "ShedDoor_HingeBot",
            new Vector3(-0.24f, leafH * 0.22f, leafT * 0.5f + 0.026f),
            new Vector3(0.44f, 0.06f, 0.02f),
            Quaternion.identity, ironMat, 1f, addCollider: false);

        // Iron handles on exterior & interior faces near latch edge (local X = -leafW + 0.14)
        float handleLocalX = -leafW + 0.14f;
        float handleLocalY = leafH * 0.46f;
        CreateLocalMappedBox(pivot.transform, "ShedDoor_HandleExt",
            new Vector3(handleLocalX, handleLocalY, leafT * 0.5f + 0.04f),
            new Vector3(0.045f, 0.22f, 0.06f),
            Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateLocalMappedBox(pivot.transform, "ShedDoor_HandleInt",
            new Vector3(handleLocalX, handleLocalY, -(leafT * 0.5f + 0.04f)),
            new Vector3(0.045f, 0.22f, 0.06f),
            Quaternion.identity, ironMat, 1f, addCollider: false);

        // Visible heavy iron padlock hanging on the exterior latch until boss is defeated
        GameObject padlockRoot = new GameObject("ShedDoor_Padlock");
        padlockRoot.transform.SetParent(pivot.transform, false);
        padlockRoot.transform.localPosition = new Vector3(-leafW + 0.06f, handleLocalY - 0.12f, leafT * 0.5f + 0.055f);
        CreateLocalMappedBox(padlockRoot.transform, "ShedDoor_PadlockBody",
            new Vector3(0f, -0.04f, 0f), new Vector3(0.11f, 0.13f, 0.05f),
            Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateLocalMappedBox(padlockRoot.transform, "ShedDoor_PadlockShackle",
            new Vector3(0f, 0.05f, 0f), new Vector3(0.075f, 0.07f, 0.025f),
            Quaternion.identity, ironMat, 1f, addCollider: false);

        // Interact trigger outside the shed doorway
        BoxCollider trig = doorRoot.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0f, doorH * 0.5f, 0.55f);
        trig.size = new Vector3(doorW + 1.4f, doorH + 0.4f, 2.8f);

        BasementDoor bd = doorRoot.AddComponent<BasementDoor>();
        bd.doorPivot = pivot.transform;
        bd.openLocalEulerAngles = new Vector3(0f, 108f, 0f);
        bd.openSpeed = 3.2f;
        bd.padlockVisual = padlockRoot;
        bd.keepsakeDisplayRoot = keepsakeRoot;
        bd.basementRevealLight = revealLight;
        bd.descentWaypoints = descentWaypoints;
        bd.keepsakeFocusPoints = focusPoints;
        bd.keepsakeCameraPoints = camPoints;

        GameObject graveRoot = GameObject.Find("Grave_Epilogue_Placeholder");
        if (graveRoot != null)
        {
            Transform cam = graveRoot.transform.Find("GraveCameraView");
            if (cam != null) bd.graveCameraViewPoint = cam;
        }

        return bd;
    }

    /// <summary>
    /// Builds the emotional display of the dead wife & children's belongings right inside
    /// the open basement hall (her wool coat & scarf, framed family portraits with candles,
    /// children's painted blocks, carved wooden toy boat, plush bear, and open memory chest).
    /// </summary>
    private static void BuildFamilyKeepsakesDisplay(
        Transform parent,
        GameObject basementInst,
        float basementFloorY,
        float baseScale,
        out GameObject keepsakeRoot,
        out Light revealLight,
        out Transform[] focusPoints,
        out Transform[] camPoints)
    {
        Material woodMat = LoadAnnexMaterial("Annex_DoorWood", new Color(0.36f, 0.24f, 0.15f));
        Material plywoodMat = LoadAnnexMaterial("Annex_Plywood", new Color(0.45f, 0.34f, 0.22f));
        Material ironMat = LoadAnnexMaterial("Annex_DarkIron", new Color(0.20f, 0.20f, 0.22f));
        Material glowMat = LoadAnnexMaterial("Annex_WarmBulbGlow", new Color(1.0f, 0.84f, 0.52f));

        // Center of the family keepsake memorial vignette inside the open basement floor
        // (native X = -6.0, Z = 0.0 -> ~4m straight ahead after walking down the lower stairs!)
        Vector3 baseCenter = basementInst != null
            ? basementInst.transform.TransformPoint(new Vector3(-6.2f, 0f, 0.0f))
            : new Vector3(-26f, basementFloorY, -16f);
        baseCenter.y = basementFloorY;

        keepsakeRoot = new GameObject("Basement_FamilyKeepsakes");
        keepsakeRoot.transform.SetParent(parent, false);
        keepsakeRoot.transform.position = baseCenter;

        // ── Vignette A: Wife's Draped Wool Coat, Scarf & Framed Family Photo Table ──
        Vector3 tableCenter = baseCenter + new Vector3(-0.6f, 0f, 0.45f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TableTop",
            tableCenter + new Vector3(0f, 0.78f, 0f), new Vector3(1.15f, 0.07f, 1.85f),
            Quaternion.identity, woodMat, 0.8f, addCollider: true);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TableLeg1", tableCenter + new Vector3(-0.48f, 0.38f, -0.80f), new Vector3(0.08f, 0.76f, 0.08f), Quaternion.identity, woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TableLeg2", tableCenter + new Vector3( 0.48f, 0.38f, -0.80f), new Vector3(0.08f, 0.76f, 0.08f), Quaternion.identity, woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TableLeg3", tableCenter + new Vector3(-0.48f, 0.38f,  0.80f), new Vector3(0.08f, 0.76f, 0.08f), Quaternion.identity, woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TableLeg4", tableCenter + new Vector3( 0.48f, 0.38f,  0.80f), new Vector3(0.08f, 0.76f, 0.08f), Quaternion.identity, woodMat, 1f, addCollider: false);

        // Framed family portraits standing on the table
        Material photoMat = CreateTintedKeepsakeMat("Keepsake_PhotoPaper", new Color(0.86f, 0.80f, 0.68f));
        Material coatMat = CreateTintedKeepsakeMat("Keepsake_WifeCoat", new Color(0.44f, 0.12f, 0.14f));
        Material scarfMat = CreateTintedKeepsakeMat("Keepsake_WifeScarf", new Color(0.78f, 0.72f, 0.60f));

        Vector3 frame1Pos = tableCenter + new Vector3(-0.10f, 0.99f, -0.25f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_PhotoFrame1", frame1Pos, new Vector3(0.05f, 0.34f, 0.28f), Quaternion.Euler(0f, 18f, -8f), woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_PhotoArt1", frame1Pos + new Vector3(0.025f, 0f, 0f), new Vector3(0.015f, 0.26f, 0.20f), Quaternion.Euler(0f, 18f, -8f), photoMat, 1f, addCollider: false);

        Vector3 frame2Pos = tableCenter + new Vector3(0.05f, 0.94f, 0.22f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_PhotoFrame2", frame2Pos, new Vector3(0.045f, 0.25f, 0.32f), Quaternion.Euler(0f, -15f, -6f), woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_PhotoArt2", frame2Pos + new Vector3(0.022f, 0f, 0f), new Vector3(0.015f, 0.18f, 0.24f), Quaternion.Euler(0f, -15f, -6f), photoMat, 1f, addCollider: false);

        // Memorial candles on table
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_Candle1", tableCenter + new Vector3(0.22f, 0.89f, -0.52f), new Vector3(0.06f, 0.16f, 0.06f), Quaternion.identity, scarfMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_CandleFlame1", tableCenter + new Vector3(0.22f, 0.99f, -0.52f), new Vector3(0.03f, 0.05f, 0.03f), Quaternion.identity, glowMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_Candle2", tableCenter + new Vector3(0.20f, 0.87f, 0.56f), new Vector3(0.055f, 0.12f, 0.055f), Quaternion.identity, scarfMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_CandleFlame2", tableCenter + new Vector3(0.20f, 0.95f, 0.56f), new Vector3(0.028f, 0.045f, 0.028f), Quaternion.identity, glowMat, 1f, addCollider: false);

        // Wife's wooden coat stand & burgundy wool coat + scarf right beside the photo table
        Vector3 standPos = tableCenter + new Vector3(-0.35f, 0f, -1.35f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_CoatStandBase", standPos + new Vector3(0f, 0.04f, 0f), new Vector3(0.46f, 0.08f, 0.46f), Quaternion.identity, woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_CoatStandPole", standPos + new Vector3(0f, 0.88f, 0f), new Vector3(0.07f, 1.72f, 0.07f), Quaternion.identity, woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_WifeCoatTorso", standPos + new Vector3(0.08f, 1.18f, 0f), new Vector3(0.24f, 0.92f, 0.46f), Quaternion.Euler(0f, 12f, 5f), coatMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_WifeCoatSleeveL", standPos + new Vector3(0.06f, 1.16f, -0.26f), new Vector3(0.14f, 0.62f, 0.12f), Quaternion.Euler(8f, 12f, 4f), coatMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_WifeCoatSleeveR", standPos + new Vector3(0.10f, 1.16f,  0.26f), new Vector3(0.14f, 0.62f, 0.12f), Quaternion.Euler(-8f, 12f, 4f), coatMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_WifeScarfDrape", standPos + new Vector3(0.16f, 1.46f, 0.04f), new Vector3(0.14f, 0.42f, 0.22f), Quaternion.Euler(0f, 12f, -4f), scarfMat, 1f, addCollider: false);

        // ── Vignette B: Children's Open Toy Chest, Painted Blocks, Toy Boat & Plush Bear ──
        Vector3 toyCenter = baseCenter + new Vector3(0.55f, 0f, -0.75f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_ToyChestBase", toyCenter + new Vector3(0f, 0.24f, 0f), new Vector3(0.70f, 0.48f, 1.05f), Quaternion.Euler(0f, -18f, 0f), plywoodMat, 0.8f, addCollider: true);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_ToyChestLid", toyCenter + new Vector3(-0.34f, 0.68f, -0.10f), new Vector3(0.08f, 0.56f, 1.04f), Quaternion.Euler(0f, -18f, 22f), woodMat, 0.8f, addCollider: false);

        // Painted wooden children's alphabet blocks on the floor
        Material blockRed = CreateTintedKeepsakeMat("Keepsake_BlockRed", new Color(0.66f, 0.22f, 0.18f));
        Material blockBlue = CreateTintedKeepsakeMat("Keepsake_BlockBlue", new Color(0.20f, 0.36f, 0.58f));
        Material blockYellow = CreateTintedKeepsakeMat("Keepsake_BlockYellow", new Color(0.76f, 0.62f, 0.22f));
        Material plushMat = CreateTintedKeepsakeMat("Keepsake_TeddyPlush", new Color(0.54f, 0.36f, 0.22f));

        Vector3 blocksCenter = toyCenter + new Vector3(0.68f, 0f, 0.35f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_Block1", blocksCenter + new Vector3(0f, 0.065f, 0f), Vector3.one * 0.13f, Quaternion.Euler(0f, 15f, 0f), blockRed, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_Block2", blocksCenter + new Vector3(0.16f, 0.065f, -0.08f), Vector3.one * 0.13f, Quaternion.Euler(0f, -25f, 0f), blockBlue, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_Block3", blocksCenter + new Vector3(0.07f, 0.195f, -0.03f), Vector3.one * 0.13f, Quaternion.Euler(0f, 8f, 0f), blockYellow, 1f, addCollider: false);

        // Miniature carved wooden toy sailboat (echoes the harbor theme!)
        Vector3 boatPos = toyCenter + new Vector3(0.62f, 0.07f, -0.25f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_ToyBoatHull", boatPos, new Vector3(0.20f, 0.10f, 0.44f), Quaternion.Euler(0f, 34f, 0f), blockBlue, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_ToyBoatMast", boatPos + new Vector3(0f, 0.22f, 0f), new Vector3(0.025f, 0.36f, 0.025f), Quaternion.Euler(0f, 34f, 0f), woodMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_ToyBoatSail", boatPos + new Vector3(0.02f, 0.24f, 0.04f), new Vector3(0.015f, 0.26f, 0.22f), Quaternion.Euler(0f, 34f, 0f), photoMat, 1f, addCollider: false);

        // Small teddy bear seated against the toy chest
        Vector3 bearPos = toyCenter + new Vector3(0.44f, 0.16f, 0.12f);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TeddyBody", bearPos, new Vector3(0.18f, 0.22f, 0.16f), Quaternion.Euler(0f, 65f, 0f), plushMat, 1f, addCollider: false);
        CreateWorldMappedBox(keepsakeRoot.transform, "Keepsake_TeddyHead", bearPos + new Vector3(0f, 0.18f, 0f), new Vector3(0.15f, 0.15f, 0.15f), Quaternion.Euler(0f, 65f, 0f), plushMat, 1f, addCollider: false);

        // Warm golden reveal light above the family keepsakes
        GameObject lightGo = new GameObject("Basement_KeepsakeRevealLight");
        lightGo.transform.SetParent(keepsakeRoot.transform, false);
        lightGo.transform.position = baseCenter + new Vector3(0.15f, 2.25f, -0.15f);
        revealLight = lightGo.AddComponent<Light>();
        revealLight.type = LightType.Point;
        revealLight.color = new Color(1.0f, 0.84f, 0.54f);
        revealLight.intensity = 2.0f;
        revealLight.range = 8.5f;
        revealLight.enabled = false;

        // Cutscene focal & camera viewpoints for Phase 3 reveal pan
        Transform f1 = CreateMarker(keepsakeRoot.transform, "Focus_WifeCoatAndPhotos", tableCenter + new Vector3(-0.15f, 1.05f, -0.45f));
        Transform f2 = CreateMarker(keepsakeRoot.transform, "Focus_ChildrensToys", toyCenter + new Vector3(0.42f, 0.28f, 0.02f));
        Transform f3 = CreateMarker(keepsakeRoot.transform, "Focus_FullMemorial", baseCenter + new Vector3(-0.15f, 0.85f, -0.15f));

        Transform c1 = CreateMarker(keepsakeRoot.transform, "Cam_WifeCoatAndPhotos", tableCenter + new Vector3(1.85f, 1.38f, -0.35f));
        Transform c2 = CreateMarker(keepsakeRoot.transform, "Cam_ChildrensToys", toyCenter + new Vector3(1.70f, 1.02f, 0.60f));
        Transform c3 = CreateMarker(keepsakeRoot.transform, "Cam_FullMemorial", baseCenter + new Vector3(2.45f, 1.48f, 0.40f));

        focusPoints = new[] { f1, f2, f3 };
        camPoints = new[] { c1, c2, c3 };
    }

    private static Transform[] BuildCutsceneWaypoints(
        Transform parent,
        GameObject basementInst,
        float baseScale,
        float interiorMinX,
        float interiorMaxX,
        float interiorMinZ,
        float doorPlaneZ,
        float stairTopZ,
        float floorY,
        float basementFloorY)
    {
        GameObject wpRoot = new GameObject("Basement_CutsceneWaypoints");
        wpRoot.transform.SetParent(parent, false);

        float stairMidX = (interiorMinX + interiorMaxX) * 0.5f;
        float doorMinX = interiorMinX + (18.92f - 18.64f) * baseScale;
        float doorMaxX = interiorMinX + (20.93f - 18.64f) * baseScale;
        float doorCenterX = (doorMinX + doorMaxX) * 0.5f;
        float topStairEntryX = Mathf.Lerp(doorCenterX, stairMidX, 0.45f);

        float midLandingY = floorY - (7.80f - 3.91f) * baseScale;
        float upperBotZ = interiorMinZ + (4.01f - 0.25f) * baseScale;
        float midLandingZ = interiorMinZ + 2.00f * baseScale;
        float lowerBotX = interiorMinX - (18.64f - 14.70f) * baseScale;

        Vector3 hallStandPos = basementInst != null
            ? basementInst.transform.TransformPoint(new Vector3(-12.0f, 0f, 0.65f))
            : new Vector3(lowerBotX - 1.5f, basementFloorY, midLandingZ);
        hallStandPos.y = basementFloorY;

        Transform wp0 = CreateMarker(wpRoot.transform, "WP_0_DoorThreshold", new Vector3(doorCenterX, floorY, doorPlaneZ + 0.85f));
        Transform wp1 = CreateMarker(wpRoot.transform, "WP_1_TopOfStairs", new Vector3(topStairEntryX, floorY, stairTopZ + 0.05f));
        Transform wp1b = CreateMarker(wpRoot.transform, "WP_1b_UpperStairsBottom", new Vector3(stairMidX, midLandingY, upperBotZ));
        Transform wp2 = CreateMarker(wpRoot.transform, "WP_2_MidLanding", new Vector3(stairMidX, midLandingY, midLandingZ));
        Transform wp3 = CreateMarker(wpRoot.transform, "WP_3_LowerStepsStart", new Vector3(interiorMinX + 0.06f, midLandingY, midLandingZ));
        Transform wp4 = CreateMarker(wpRoot.transform, "WP_4_BasementEntry", new Vector3(lowerBotX, basementFloorY, midLandingZ));
        Transform wp5 = CreateMarker(wpRoot.transform, "WP_5_MemorialLook", hallStandPos);

        return new[] { wp0, wp1, wp1b, wp2, wp3, wp4, wp5 };
    }

    private static Transform CreateMarker(Transform parent, string name, Vector3 worldPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        return go.transform;
    }

    /// <summary>
    /// Builds snag-free, high-friction smooth ramp BoxColliders & flat landings over
    /// Basement.fbx's two concrete stair flights, with flush top-lip overlap so walking UP
    /// never catches on the final step and never requires jumping.
    /// </summary>
    private static void BuildStairwellCollidersAndAssist(
        Transform parent,
        float baseScale,
        float interiorMinX,
        float interiorMaxX,
        float interiorMinZ,
        float doorPlaneZ,
        float floorY,
        float basementFloorY)
    {
        GameObject stairColRoot = new GameObject("Basement_StairColliders");
        stairColRoot.transform.SetParent(parent, false);

#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial stairPhysMat = GetOrCreateStairPhysicsMaterial();
#else
        PhysicMaterial stairPhysMat = GetOrCreateStairPhysicsMaterial();
#endif

        float midLandingY = floorY - (7.80f - 3.91f) * baseScale;
        float stairWidth = interiorMaxX - interiorMinX;
        float stairCenterX = (interiorMinX + interiorMaxX) * 0.5f;

        // 1. Top Landing Floor: keep strictly within the shed footprint so it never protrudes past exterior walls
        float upperTopZ = interiorMinZ + (4.01f - (-3.39f)) * baseScale;
        float topLandingMinZ = upperTopZ + 0.14f;
        float topLandingMaxZ = doorPlaneZ + 0.12f;
        CreateSolidPhysicsBox(stairColRoot.transform, "Landing_TopFloor",
            new Vector3(stairCenterX, floorY - 0.08f, (topLandingMinZ + topLandingMaxZ) * 0.5f),
            new Vector3(Mathf.Max(0.4f, stairWidth - 0.06f), 0.16f, Mathf.Max(0.4f, topLandingMaxZ - topLandingMinZ)),
            Quaternion.identity, stairPhysMat);

        // 2. Upper Flight Smooth Ramp (extended gently at both bottom and top to soften slope & eliminate top lip)
        float upperBotZ = interiorMinZ + (4.01f - 0.18f) * baseScale;
        Vector3 upperTopPt = new Vector3(stairCenterX, floorY + 0.01f, upperTopZ + 0.18f);
        Vector3 upperBotPt = new Vector3(stairCenterX, midLandingY - 0.01f, upperBotZ - 0.30f);
        CreateStairRampAndAssist(stairColRoot.transform, "StairFlight_Upper",
            upperTopPt, upperBotPt, stairWidth + 0.12f, floorY, stairPhysMat);

        // 3. Mid-Landing Floor: recessed slightly on the lower-flight edge so the lower ramp crests smoothly
        float lowerTopX = interiorMinX + (18.64f - 18.56f) * baseScale;
        float midFloorMinX = lowerTopX + 0.14f;
        float midFloorMaxX = interiorMaxX + 0.15f;
        float midLandingMaxZ = interiorMinZ + 4.01f * baseScale;
        CreateSolidPhysicsBox(stairColRoot.transform, "Landing_MidFloor",
            new Vector3((midFloorMinX + midFloorMaxX) * 0.5f, midLandingY - 0.08f, (interiorMinZ + midLandingMaxZ) * 0.5f),
            new Vector3(Mathf.Max(0.5f, midFloorMaxX - midFloorMinX), 0.16f, (midLandingMaxZ - interiorMinZ) + 0.25f),
            Quaternion.identity, stairPhysMat);

        // 4. Lower Flight Smooth Ramp (softened slope + flush overlap onto Mid-Landing)
        float lowerCenterZ = interiorMinZ + 2.00f * baseScale;
        float lowerBotX = interiorMinX - (18.64f - 15.00f) * baseScale;
        Vector3 lowerTopPt = new Vector3(lowerTopX + 0.18f, midLandingY + 0.01f, lowerCenterZ);
        Vector3 lowerBotPt = new Vector3(lowerBotX - 0.32f, basementFloorY - 0.01f, lowerCenterZ);
        CreateStairRampAndAssist(stairColRoot.transform, "StairFlight_Lower",
            lowerTopPt, lowerBotPt, 4.00f * baseScale + 0.12f, midLandingY, stairPhysMat);
    }

    private static void CreateStairRampAndAssist(
        Transform parent,
        string name,
        Vector3 topEdgeCenter,
        Vector3 bottomEdgeCenter,
        float width,
        float topLandingY,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial physMat)
#else
        PhysicMaterial physMat)
#endif
    {
        Vector3 upVec = topEdgeCenter - bottomEdgeCenter;
        float slopeLen = upVec.magnitude;
        Vector3 upDir = upVec / Mathf.Max(0.001f, slopeLen);

        Vector3 right = Vector3.Cross(Vector3.up, upDir).normalized;
        Vector3 normal = Vector3.Cross(upDir, right).normalized;
        if (normal.y < 0f) normal = -normal;

        Quaternion rot = Quaternion.LookRotation(upDir, normal);
        const float slabThick = 0.22f;
        Vector3 mid = (topEdgeCenter + bottomEdgeCenter) * 0.5f;

        CreateSolidPhysicsBox(parent, name + "_RampCollider",
            mid - normal * (slabThick * 0.5f),
            new Vector3(width, slabThick, slopeLen + 0.12f),
            rot, physMat);

        // Stair assist trigger kept cleanly inside the stairwell walls so it never fires outside the shed
        GameObject assistObj = new GameObject(name + "_AssistTrigger");
        assistObj.transform.SetParent(parent, false);
        assistObj.transform.SetPositionAndRotation(mid + normal * 0.85f + upDir * 0.12f, rot);

        BoxCollider trig = assistObj.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.size = new Vector3(Mathf.Max(0.4f, width - 0.24f), 1.9f, slopeLen + 0.55f);

        BasementStairAssist assist = assistObj.AddComponent<BasementStairAssist>();
        assist.worldClimbDirection = upDir;
        assist.topLandingY = topLandingY;
    }

    private static void CreateSolidPhysicsBox(
        Transform parent,
        string name,
        Vector3 worldPos,
        Vector3 size,
        Quaternion rot,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial mat)
#else
        PhysicMaterial mat)
#endif
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(worldPos, rot);
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = size;
        bc.sharedMaterial = mat;
    }

    private static void BuildExteriorWallLantern(Transform parent, Vector3 pos, Material ironMat)
    {
        GameObject root = new GameObject("Shed_PorchLantern");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;

        CreateWorldMappedBox(root.transform, "ShedLantern_Mount",
            pos + new Vector3(0f, 0f, -0.09f), new Vector3(0.12f, 0.22f, 0.04f),
            Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateWorldMappedBox(root.transform, "ShedLantern_Arm",
            pos + new Vector3(0f, 0.06f, -0.01f), new Vector3(0.05f, 0.05f, 0.15f),
            Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateWorldMappedBox(root.transform, "ShedLantern_Cap",
            pos + new Vector3(0f, 0.04f, 0.05f), new Vector3(0.16f, 0.05f, 0.16f),
            Quaternion.identity, ironMat, 1f, addCollider: false);

        GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bulb.name = "ShedLantern_Glass";
        bulb.transform.SetParent(root.transform, false);
        bulb.transform.position = pos + new Vector3(0f, -0.07f, 0.05f);
        bulb.transform.localScale = new Vector3(0.11f, 0.16f, 0.11f);
        Collider bc = bulb.GetComponent<Collider>();
        if (bc != null) Object.DestroyImmediate(bc);
        Renderer br = bulb.GetComponent<Renderer>();
        if (br != null) br.sharedMaterial = LoadAnnexMaterial("Annex_WarmBulbGlow", new Color(1f, 0.84f, 0.52f, 1f));

        GameObject lightGo = new GameObject("ShedLantern_Light");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.position = pos + new Vector3(0f, -0.10f, 0.22f);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1.0f, 0.78f, 0.44f);
        l.intensity = 1.75f;
        l.range = 8.5f;
    }

    private static void BuildStairHandrail(Transform parent, Vector3 startPt, Vector3 endPt, Material ironMat, string name)
    {
        Vector3 delta = endPt - startPt;
        float len = delta.magnitude;
        if (len < 0.2f) return;

        Quaternion rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
        CreateWorldMappedBox(parent, name, (startPt + endPt) * 0.5f,
            new Vector3(0.055f, 0.055f, len), rot, ironMat, 1f, addCollider: false);
        CreateWorldMappedBox(parent, name + "_MountA",
            Vector3.Lerp(startPt, endPt, 0.18f) + new Vector3(0.05f, -0.02f, 0f),
            new Vector3(0.10f, 0.04f, 0.04f), Quaternion.identity, ironMat, 1f, addCollider: false);
        CreateWorldMappedBox(parent, name + "_MountB",
            Vector3.Lerp(startPt, endPt, 0.82f) + new Vector3(0.05f, -0.02f, 0f),
            new Vector3(0.10f, 0.04f, 0.04f), Quaternion.identity, ironMat, 1f, addCollider: false);
    }

    private static void CreateStairBulb(Transform parent, string name, Vector3 worldPos, Color color, float intensity, float range, Material ironMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = worldPos;

        CreateWorldMappedBox(root.transform, name + "_Socket",
            worldPos + Vector3.up * 0.10f, new Vector3(0.12f, 0.06f, 0.12f),
            Quaternion.identity, ironMat, 1f, addCollider: false);

        GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bulb.name = "BulbMesh";
        bulb.transform.SetParent(root.transform, false);
        bulb.transform.position = worldPos;
        bulb.transform.localScale = Vector3.one * 0.10f;
        Collider col = bulb.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        Renderer r = bulb.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = LoadAnnexMaterial("Annex_WarmBulbGlow", color);

        Light l = root.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
    }

    private static Bounds ComputeBasementMainBounds(GameObject basementInst, float floorY, float baseScale)
    {
        if (basementInst != null)
        {
            Vector3 c = basementInst.transform.TransformPoint(new Vector3(0f, 2.5f, 0f));
            return new Bounds(c, new Vector3(30f * baseScale, 5.0f * baseScale, 8.0f * baseScale));
        }
        return new Bounds(new Vector3(-32f, floorY + 1.4f, -18f), new Vector3(16f, 2.8f, 4.6f));
    }

    // ════════════════════════════════════════════════════════════════════════
    //  VISUAL GROUND CUTOUT (Carves exact stairwell hole in Shore_GroundUnderlay & FieldTiles)
    // ════════════════════════════════════════════════════════════════════════

    public static void CarveGroundForExistingBasement()
    {
        GameObject house = GameObject.Find("Cabin_House");
        GameObject basementObj = house != null
            ? (house.transform.Find(CabinHouseBuilder.BasementMarkerName)?.gameObject ?? GameObject.Find(CabinHouseBuilder.BasementMarkerName))
            : GameObject.Find(CabinHouseBuilder.BasementMarkerName);

        BasementStairwellCutoutData cutout = house != null ? house.GetComponent<BasementStairwellCutoutData>() : null;
        if (cutout == null && basementObj != null)
        {
            cutout = basementObj.GetComponentInParent<BasementStairwellCutoutData>() ?? basementObj.AddComponent<BasementStairwellCutoutData>();
        }
        if (cutout == null) return;

        // Recompute live world-space stairwell opening from Basement3D_Root's current position/rotation
        // so moving or rotating the house/basement in the Scene View always carves the hole in the right spot.
        // Note: With Basement3D_Root rotated 180 deg around Y, native X = -18.64 is interiorMinX (West shed wall)
        // and native X = -22.64 is interiorMaxX (East shed wall) — strictly inside the cellar shed footprint.
        if (basementObj != null)
        {
            Transform bt = basementObj.transform;
            Vector3 c0 = bt.TransformPoint(new Vector3(-18.64f, 7.80f, 4.01f));
            Vector3 c1 = bt.TransformPoint(new Vector3(-22.64f, 7.80f, 4.01f));
            Vector3 c2 = bt.TransformPoint(new Vector3(-18.64f, 7.80f, -3.64f));
            Vector3 c3 = bt.TransformPoint(new Vector3(-22.64f, 7.80f, -3.64f));

            cutout.holeMinX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x)) + 0.02f;
            cutout.holeMaxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x)) - 0.02f;
            cutout.holeMinZ = Mathf.Min(Mathf.Min(c0.z, c1.z), Mathf.Min(c2.z, c3.z)) + 0.02f;
            cutout.holeMaxZ = Mathf.Max(Mathf.Max(c0.z, c1.z), Mathf.Max(c2.z, c3.z)) - 0.02f;
            cutout.groundY = c0.y;
        }

        CarveGroundForCutout(cutout);
    }

    public static void CarveGroundForCutout(BasementStairwellCutoutData cutout)
    {
        if (cutout == null) return;
        float minX = cutout.holeMinX;
        float maxX = cutout.holeMaxX;
        float minZ = cutout.holeMinZ;
        float maxZ = cutout.holeMaxZ;
        if (maxX - minX < 0.2f || maxZ - minZ < 0.2f) return;

        GameObject envRoot = GameObject.Find(LowPolyEnvironmentBuilder.EnvironmentRootName);
        if (envRoot != null)
        {
            Transform terrainRoot = envRoot.transform.Find(LowPolyEnvironmentBuilder.TerrainRootName);
            Transform fields = terrainRoot != null ? terrainRoot.Find("Shore_LowPolyFields") : null;
            if (fields != null)
            {
                foreach (MeshFilter mf in fields.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    Renderer rend = mf.GetComponent<Renderer>();
                    if (rend == null || !rend.enabled) continue;

                    // Reset Shore_GroundUnderlay back to a clean uncarved plane before carving so any
                    // previously misaligned hole (e.g. outside the West shed wall) is completely healed.
                    if (mf.gameObject.name == "Shore_GroundUnderlay")
                    {
                        RestoreUncarvedPlaneMesh(mf);
                    }

                    Bounds rb = rend.bounds;
                    if (rb.max.x < minX || rb.min.x > maxX || rb.max.z < minZ || rb.min.z > maxZ) continue;

                    CarveRectHoleOutOfMeshFilter(mf, minX, maxX, minZ, maxZ);
                }
            }
        }

        GameObject rootPlane = LowPolyEnvironmentBuilder.FindRootPlane();
        if (rootPlane != null)
        {
            Renderer pr = rootPlane.GetComponent<Renderer>();
            MeshFilter pmf = rootPlane.GetComponent<MeshFilter>();
            if (pr != null && pr.enabled && pmf != null && pmf.sharedMesh != null)
            {
                RestoreUncarvedPlaneMesh(pmf);
                CarveRectHoleOutOfMeshFilter(pmf, minX, maxX, minZ, maxZ);
            }
        }
    }

    private static void RestoreUncarvedPlaneMesh(MeshFilter mf)
    {
        if (mf == null) return;
        Mesh builtinPlane = Resources.GetBuiltinResource<Mesh>("New-Plane.fbx");
        if (builtinPlane != null)
        {
            mf.sharedMesh = builtinPlane;
            return;
        }

        GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Plane);
        MeshFilter tmpMf = tmp.GetComponent<MeshFilter>();
        if (tmpMf != null && tmpMf.sharedMesh != null)
        {
            mf.sharedMesh = tmpMf.sharedMesh;
        }
        Object.DestroyImmediate(tmp);
    }

    private struct ClipVert
    {
        public Vector3 worldPos;
        public Vector3 worldNormal;
        public Vector2 uv;
    }

    private static void CarveRectHoleOutOfMeshFilter(MeshFilter mf, float minX, float maxX, float minZ, float maxZ)
    {
        Mesh src = mf.sharedMesh;
        if (src == null) return;
        try
        {
            if (src.vertices == null || src.vertices.Length == 0) return;
        }
        catch
        {
            return;
        }

        Vector3[] srcVerts = src.vertices;
        Vector3[] srcNormals = src.normals;
        Vector2[] srcUvs = src.uv;
        bool hasNormals = srcNormals != null && srcNormals.Length == srcVerts.Length;
        bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

        Transform tf = mf.transform;
        int subCount = src.subMeshCount;

        var outVerts = new List<Vector3>(srcVerts.Length + 64);
        var outNormals = new List<Vector3>(srcVerts.Length + 64);
        var outUvs = new List<Vector2>(srcVerts.Length + 64);
        var outSubTris = new List<int>[subCount];

        bool carvedAny = false;
        var polyA = new List<ClipVert>(8);
        var polyB = new List<ClipVert>(8);

        for (int s = 0; s < subCount; s++)
        {
            int[] tris = src.GetTriangles(s);
            var dstTris = new List<int>(tris.Length);
            outSubTris[s] = dstTris;

            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];

                ClipVert v0 = MakeClipVert(tf, srcVerts[i0], hasNormals ? srcNormals[i0] : Vector3.up, hasUvs ? srcUvs[i0] : Vector2.zero);
                ClipVert v1 = MakeClipVert(tf, srcVerts[i1], hasNormals ? srcNormals[i1] : Vector3.up, hasUvs ? srcUvs[i1] : Vector2.zero);
                ClipVert v2 = MakeClipVert(tf, srcVerts[i2], hasNormals ? srcNormals[i2] : Vector3.up, hasUvs ? srcUvs[i2] : Vector2.zero);

                float triMinX = Mathf.Min(v0.worldPos.x, Mathf.Min(v1.worldPos.x, v2.worldPos.x));
                float triMaxX = Mathf.Max(v0.worldPos.x, Mathf.Max(v1.worldPos.x, v2.worldPos.x));
                float triMinZ = Mathf.Min(v0.worldPos.z, Mathf.Min(v1.worldPos.z, v2.worldPos.z));
                float triMaxZ = Mathf.Max(v0.worldPos.z, Mathf.Max(v1.worldPos.z, v2.worldPos.z));

                if (triMaxX <= minX || triMinX >= maxX || triMaxZ <= minZ || triMinZ >= maxZ)
                {
                    EmitTri(tf, v0, v1, v2, outVerts, outNormals, outUvs, dstTris);
                    continue;
                }

                carvedAny = true;

                if (triMinX >= minX && triMaxX <= maxX && triMinZ >= minZ && triMaxZ <= maxZ) continue;

                polyA.Clear();
                polyA.Add(v0); polyA.Add(v1); polyA.Add(v2);

                ClipHalfPlane(polyA, polyB, 0, minX, keepLess: true);
                EmitConvexPoly(tf, polyB, outVerts, outNormals, outUvs, dstTris);

                ClipHalfPlane(polyA, polyB, 0, maxX, keepLess: false);
                EmitConvexPoly(tf, polyB, outVerts, outNormals, outUvs, dstTris);

                ClipHalfPlane(polyA, polyB, 0, minX, keepLess: false);
                var strip = new List<ClipVert>(polyB.Count);
                ClipHalfPlane(polyB, strip, 0, maxX, keepLess: true);

                if (strip.Count >= 3)
                {
                    ClipHalfPlane(strip, polyB, 2, minZ, keepLess: true);
                    EmitConvexPoly(tf, polyB, outVerts, outNormals, outUvs, dstTris);

                    ClipHalfPlane(strip, polyB, 2, maxZ, keepLess: false);
                    EmitConvexPoly(tf, polyB, outVerts, outNormals, outUvs, dstTris);
                }
            }
        }

        if (!carvedAny) return;

        Mesh carved = new Mesh();
        carved.name = src.name.EndsWith(CutoutTagName) ? src.name : (src.name + CutoutTagName);
        if (outVerts.Count > 65000) carved.indexFormat = IndexFormat.UInt32;
        carved.SetVertices(outVerts);
        carved.SetNormals(outNormals);
        carved.SetUVs(0, outUvs);
        carved.subMeshCount = subCount;
        for (int s = 0; s < subCount; s++) carved.SetTriangles(outSubTris[s], s);
        carved.RecalculateBounds();
        string parentTag = mf.transform.parent != null ? mf.transform.parent.name + "_" : string.Empty;
        string assetName = "Carved_" + parentTag + mf.gameObject.name;
        carved.name = assetName;
        mf.sharedMesh = PersistMeshIfEditor(carved, assetName);
    }

    private static ClipVert MakeClipVert(Transform tf, Vector3 localPos, Vector3 localNormal, Vector2 uv)
    {
        return new ClipVert
        {
            worldPos = tf.TransformPoint(localPos),
            worldNormal = tf.TransformDirection(localNormal).normalized,
            uv = uv
        };
    }

    private static void ClipHalfPlane(List<ClipVert> input, List<ClipVert> output, int axis, float planeVal, bool keepLess)
    {
        output.Clear();
        int count = input.Count;
        if (count < 3) return;

        for (int i = 0; i < count; i++)
        {
            ClipVert a = input[i];
            ClipVert b = input[(i + 1) % count];
            float va = axis == 0 ? a.worldPos.x : a.worldPos.z;
            float vb = axis == 0 ? b.worldPos.x : b.worldPos.z;
            bool inA = keepLess ? (va <= planeVal + 1e-5f) : (va >= planeVal - 1e-5f);
            bool inB = keepLess ? (vb <= planeVal + 1e-5f) : (vb >= planeVal - 1e-5f);

            if (inA && inB) output.Add(b);
            else if (inA && !inB) output.Add(LerpClipVert(a, b, (planeVal - va) / (vb - va)));
            else if (!inA && inB)
            {
                output.Add(LerpClipVert(a, b, (planeVal - va) / (vb - va)));
                output.Add(b);
            }
        }
    }

    private static ClipVert LerpClipVert(ClipVert a, ClipVert b, float t)
    {
        t = Mathf.Clamp01(t);
        return new ClipVert
        {
            worldPos = Vector3.Lerp(a.worldPos, b.worldPos, t),
            worldNormal = Vector3.Lerp(a.worldNormal, b.worldNormal, t).normalized,
            uv = Vector2.Lerp(a.uv, b.uv, t)
        };
    }

    private static void EmitConvexPoly(Transform tf, List<ClipVert> poly, List<Vector3> outVerts, List<Vector3> outNormals, List<Vector2> outUvs, List<int> outTris)
    {
        if (poly.Count < 3) return;
        for (int i = 1; i < poly.Count - 1; i++)
        {
            EmitTri(tf, poly[0], poly[i], poly[i + 1], outVerts, outNormals, outUvs, outTris);
        }
    }

    private static void EmitTri(Transform tf, ClipVert v0, ClipVert v1, ClipVert v2, List<Vector3> outVerts, List<Vector3> outNormals, List<Vector2> outUvs, List<int> outTris)
    {
        int bIdx = outVerts.Count;
        outVerts.Add(tf.InverseTransformPoint(v0.worldPos));
        outVerts.Add(tf.InverseTransformPoint(v1.worldPos));
        outVerts.Add(tf.InverseTransformPoint(v2.worldPos));
        outNormals.Add(tf.InverseTransformDirection(v0.worldNormal).normalized);
        outNormals.Add(tf.InverseTransformDirection(v1.worldNormal).normalized);
        outNormals.Add(tf.InverseTransformDirection(v2.worldNormal).normalized);
        outUvs.Add(v0.uv);
        outUvs.Add(v1.uv);
        outUvs.Add(v2.uv);
        outTris.Add(bIdx);
        outTris.Add(bIdx + 1);
        outTris.Add(bIdx + 2);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  WORLD-SCALE UV MESH PRIMITIVES & PERSISTENT MATERIALS
    // ════════════════════════════════════════════════════════════════════════

    public static GameObject CreateWorldMappedBox(
        Transform parent,
        string name,
        Vector3 worldCenter,
        Vector3 size,
        Quaternion rot,
        Material mat,
        float uvTilesPerMeter,
        bool addCollider)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(worldCenter, rot);

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = PersistMeshIfEditor(BuildBoxMeshWorldUV(size, uvTilesPerMeter), "Box_" + name);

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;

        if (addCollider)
        {
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        return go;
    }

    public static GameObject CreateLocalMappedBox(
        Transform parent,
        string name,
        Vector3 localCenter,
        Vector3 size,
        Quaternion localRot,
        Material mat,
        float uvTilesPerMeter,
        bool addCollider)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localCenter;
        go.transform.localRotation = localRot;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = PersistMeshIfEditor(BuildBoxMeshWorldUV(size, uvTilesPerMeter), "Box_" + name);

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;

        if (addCollider)
        {
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        return go;
    }

    private static Mesh BuildBoxMeshWorldUV(Vector3 s, float uvm)
    {
        float hx = s.x * 0.5f, hy = s.y * 0.5f, hz = s.z * 0.5f;
        float ux = s.x * uvm, uy = s.y * uvm, uz = s.z * uvm;

        Vector3[] v =
        {
            new Vector3(-hx, -hy,  hz), new Vector3( hx, -hy,  hz), new Vector3( hx,  hy,  hz), new Vector3(-hx,  hy,  hz),
            new Vector3( hx, -hy, -hz), new Vector3(-hx, -hy, -hz), new Vector3(-hx,  hy, -hz), new Vector3( hx,  hy, -hz),
            new Vector3( hx, -hy,  hz), new Vector3( hx, -hy, -hz), new Vector3( hx,  hy, -hz), new Vector3( hx,  hy,  hz),
            new Vector3(-hx, -hy, -hz), new Vector3(-hx, -hy,  hz), new Vector3(-hx,  hy,  hz), new Vector3(-hx,  hy, -hz),
            new Vector3(-hx,  hy,  hz), new Vector3( hx,  hy,  hz), new Vector3( hx,  hy, -hz), new Vector3(-hx,  hy, -hz),
            new Vector3(-hx, -hy, -hz), new Vector3( hx, -hy, -hz), new Vector3( hx, -hy,  hz), new Vector3(-hx, -hy,  hz),
        };

        Vector3[] n =
        {
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            Vector3.back, Vector3.back, Vector3.back, Vector3.back,
            Vector3.right, Vector3.right, Vector3.right, Vector3.right,
            Vector3.left, Vector3.left, Vector3.left, Vector3.left,
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            Vector3.down, Vector3.down, Vector3.down, Vector3.down,
        };

        Vector2[] uv =
        {
            new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy),
            new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uy), new Vector2(0, uy),
            new Vector2(0, 0), new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy),
            new Vector2(0, 0), new Vector2(uz, 0), new Vector2(uz, uy), new Vector2(0, uy),
            new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uz), new Vector2(0, uz),
            new Vector2(0, 0), new Vector2(ux, 0), new Vector2(ux, uz), new Vector2(0, uz),
        };

        int[] tris =
        {
             0, 1, 2,  0, 2, 3,
             4, 5, 6,  4, 6, 7,
             8, 9,10,  8,10,11,
            12,13,14, 12,14,15,
            16,17,18, 16,18,19,
            20,21,22, 20,22,23,
        };

        Mesh m = new Mesh { name = "WorldUVBox" };
        m.vertices = v;
        m.normals = n;
        m.uv = uv;
        m.triangles = tris;
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>
    /// Creates a symmetrical triangular gable prism filling the pitched roof triangle on front/back shed walls.
    /// </summary>
    private static void CreateSymmetricGablePrism(
        Transform parent,
        string name,
        float minX,
        float maxX,
        float baseY,
        float peakY,
        float minZ,
        float maxZ,
        Material mat)
    {
        float w = maxX - minX;
        float hw = w * 0.5f;
        float h = Mathf.Max(0.05f, peakY - baseY);
        float d = Mathf.Max(0.05f, maxZ - minZ);

        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(minX, baseY, minZ);

        Vector3[] v =
        {
            // +Z face (North)
            new Vector3(0, 0, d), new Vector3(w, 0, d), new Vector3(hw, h, d),
            // -Z face (South)
            new Vector3(w, 0, 0), new Vector3(0, 0, 0), new Vector3(hw, h, 0),
            // West roof slope quad
            new Vector3(0, 0, 0), new Vector3(0, 0, d), new Vector3(hw, h, d), new Vector3(hw, h, 0),
            // East roof slope quad
            new Vector3(hw, h, 0), new Vector3(hw, h, d), new Vector3(w, 0, d), new Vector3(w, 0, 0),
        };

        const float uvm = 0.55f;
        Vector2[] uv =
        {
            new Vector2(0, 0), new Vector2(w * uvm, 0), new Vector2(hw * uvm, h * uvm),
            new Vector2(0, 0), new Vector2(w * uvm, 0), new Vector2(hw * uvm, h * uvm),
            new Vector2(0, 0), new Vector2(0, d * uvm), new Vector2(hw * uvm, d * uvm), new Vector2(hw * uvm, 0),
            new Vector2(0, 0), new Vector2(0, d * uvm), new Vector2(hw * uvm, d * uvm), new Vector2(hw * uvm, 0),
        };

        int[] tris =
        {
            0, 1, 2,
            3, 4, 5,
            6, 7, 8,  6, 8, 9,
            10,11,12, 10,12,13
        };

        Mesh m = new Mesh { name = name };
        m.vertices = v;
        m.uv = uv;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();

        Mesh persisted = PersistMeshIfEditor(m, "Gable_" + name);
        go.AddComponent<MeshFilter>().sharedMesh = persisted;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.AddComponent<MeshCollider>().sharedMesh = persisted;
    }

    private static Material CreateTintedKeepsakeMat(string name, Color color)
    {
        if (RuntimeMatCache.TryGetValue(name, out Material cached) && cached != null) return cached;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolderPath(GeneratedMeshesEditorFolder);
            string path = $"{GeneratedMeshesEditorFolder}/{SanitizeAssetKey(name)}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                if (existing.HasProperty("_Color")) existing.SetColor("_Color", color);
                if (existing.HasProperty("_BaseColor")) existing.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(existing);
                RuntimeMatCache[name] = existing;
                return existing;
            }
            Material created = new Material(GetDefaultLitShader()) { name = name };
            if (created.HasProperty("_Color")) created.SetColor("_Color", color);
            if (created.HasProperty("_BaseColor")) created.SetColor("_BaseColor", color);
            if (created.HasProperty("_Glossiness")) created.SetFloat("_Glossiness", 0.18f);
            if (created.HasProperty("_Smoothness")) created.SetFloat("_Smoothness", 0.18f);
            AssetDatabase.CreateAsset(created, path);
            RuntimeMatCache[name] = created;
            return created;
        }
#endif
        Material runtimeMat = new Material(GetDefaultLitShader()) { name = name };
        if (runtimeMat.HasProperty("_Color")) runtimeMat.SetColor("_Color", color);
        if (runtimeMat.HasProperty("_BaseColor")) runtimeMat.SetColor("_BaseColor", color);
        if (runtimeMat.HasProperty("_Glossiness")) runtimeMat.SetFloat("_Glossiness", 0.18f);
        if (runtimeMat.HasProperty("_Smoothness")) runtimeMat.SetFloat("_Smoothness", 0.18f);
        RuntimeMatCache[name] = runtimeMat;
        return runtimeMat;
    }

    private static Mesh PersistMeshIfEditor(Mesh mesh, string assetKey)
    {
        if (mesh == null) return null;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolderPath(GeneratedMeshesEditorFolder);
            string safe = SanitizeAssetKey(assetKey);
            string path = $"{GeneratedMeshesEditorFolder}/{safe}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = mesh.name;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
#endif
        return mesh;
    }

#if UNITY_6000_0_OR_NEWER
    private static PhysicsMaterial GetOrCreateStairPhysicsMaterial()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolderPath(GeneratedMeshesEditorFolder);
            string path = $"{GeneratedMeshesEditorFolder}/BasementStair_HighFriction.physicMaterial";
            PhysicsMaterial existing = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (existing != null)
            {
                existing.staticFriction = 1.4f;
                existing.dynamicFriction = 1.1f;
                existing.bounciness = 0f;
                existing.frictionCombine = PhysicsMaterialCombine.Maximum;
                existing.bounceCombine = PhysicsMaterialCombine.Minimum;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            PhysicsMaterial created = new PhysicsMaterial("BasementStair_HighFriction")
            {
                staticFriction = 1.4f,
                dynamicFriction = 1.1f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Maximum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(created, path);
            return created;
        }
#endif
        return new PhysicsMaterial("BasementStair_HighFriction")
        {
            staticFriction = 1.4f,
            dynamicFriction = 1.1f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Maximum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
    }
#else
    private static PhysicMaterial GetOrCreateStairPhysicsMaterial()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EnsureEditorFolderPath(GeneratedMeshesEditorFolder);
            string path = $"{GeneratedMeshesEditorFolder}/BasementStair_HighFriction.physicMaterial";
            PhysicMaterial existing = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(path);
            if (existing != null)
            {
                existing.staticFriction = 1.4f;
                existing.dynamicFriction = 1.1f;
                existing.bounciness = 0f;
                existing.frictionCombine = PhysicMaterialCombine.Maximum;
                existing.bounceCombine = PhysicMaterialCombine.Minimum;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            PhysicMaterial created = new PhysicMaterial("BasementStair_HighFriction")
            {
                staticFriction = 1.4f,
                dynamicFriction = 1.1f,
                bounciness = 0f,
                frictionCombine = PhysicMaterialCombine.Maximum,
                bounceCombine = PhysicMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(created, path);
            return created;
        }
#endif
        return new PhysicMaterial("BasementStair_HighFriction")
        {
            staticFriction = 1.4f,
            dynamicFriction = 1.1f,
            bounciness = 0f,
            frictionCombine = PhysicMaterialCombine.Maximum,
            bounceCombine = PhysicMaterialCombine.Minimum
        };
    }
#endif

#if UNITY_EDITOR
    private static void EnsureEditorFolderPath(string fullPath)
    {
        string[] parts = fullPath.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(cur, parts[i]);
            }
            cur = next;
        }
    }

    private static string SanitizeAssetKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "AnnexMesh";
        foreach (char c in System.IO.Path.GetInvalidFileNameChars())
        {
            key = key.Replace(c, '_');
        }
        return key.Replace(' ', '_').Replace('.', '_');
    }
#endif

    public static Material LoadAnnexMaterial(string matName, Color fallbackColor)
    {
        if (RuntimeMatCache.TryGetValue(matName, out Material cached) && cached != null) return cached;

        Material mat = Resources.Load<Material>(AnnexMatResPrefix + matName);
#if UNITY_EDITOR
        if (mat == null)
        {
            mat = AssetDatabase.LoadAssetAtPath<Material>(AnnexMatEditorPrefix + matName + ".mat");
        }
#endif
        if (mat == null)
        {
            mat = new Material(GetDefaultLitShader()) { name = matName };
            string texBase = matName.Replace("Annex_", "CabinAnnex_");
            Texture2D albedo = Resources.Load<Texture2D>(AnnexTexResPrefix + texBase + "_Albedo");
            Texture2D normal = Resources.Load<Texture2D>(AnnexTexResPrefix + texBase + "_Normal");
            Color c = albedo != null ? Color.white : fallbackColor;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (albedo != null)
            {
                mat.mainTexture = albedo;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
            }
            if (normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.20f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.20f);
        }

        RuntimeMatCache[matName] = mat;
        return mat;
    }

    private static Shader GetDefaultLitShader()
    {
        if (GraphicsSettings.currentRenderPipeline != null)
        {
            Shader urp = Shader.Find("Universal Render Pipeline/Lit");
            if (urp != null) return urp;
        }
        return Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit");
    }
}
