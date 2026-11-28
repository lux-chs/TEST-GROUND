using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a multi-room cabin with exterior/interior walls, framed swinging doors,
/// cut-out glass windows, a front porch, pitched roof with ceiling, and a walkable
/// underground basement with stairs and keepsake alcove.
/// Safe to run in both Edit Mode (from Editor tools) and Play Mode.
/// </summary>
public static class CabinHouseBuilder
{
    public struct WallOpening
    {
        public float minPos;
        public float maxPos;
        public float minY;
        public float maxY;
        public bool isWindow;

        public WallOpening(float minPos, float maxPos, float minY, float maxY, bool isWindow)
        {
            this.minPos = minPos;
            this.maxPos = maxPos;
            this.minY = minY;
            this.maxY = maxY;
            this.isWindow = isWindow;
        }
    }

    private static readonly Dictionary<Color32, Material> SharedColorMaterials = new Dictionary<Color32, Material>();
    private static Material sharedGlassMaterial;

    public static GameObject BuildOrRebuildHouse(Vector3 origin, bool removeLegacyRootWalls = false)
    {
        SharedColorMaterials.Clear();
        sharedGlassMaterial = null;

        DestroyIfExists("Cabin_House");
        DestroyIfExists("Cabin_House_Placeholder");
        DestroyIfExists("Cabin_SleepBed_Placeholder");
        DestroyIfExists("Cabin_BasementDoor_Placeholder");

        if (removeLegacyRootWalls)
        {
            string[] legacyNames = { "Wall_North", "Wall_South", "Wall_East", "Wall_West" };
            foreach (string n in legacyNames)
            {
                GameObject go = GameObject.Find(n);
                if (go != null && go.transform.parent == null)
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        // Dimensions: 12 x 10 m (X: -6..+6, Z: -5..+5), ceiling at Y = 3.2, basement floor top at Y = -3.4
        const float W = 12f;
        const float D = 10f;
        const float H = 3.2f;
        const float extThick = 0.24f;
        const float intThick = 0.20f;

        Color wallCol = new Color(0.36f, 0.25f, 0.17f);
        Color trimCol = new Color(0.22f, 0.14f, 0.09f);
        Color floorCol = new Color(0.27f, 0.19f, 0.12f);
        Color ceilingCol = new Color(0.30f, 0.22f, 0.15f);
        Color roofCol = new Color(0.17f, 0.11f, 0.08f);
        Color stoneCol = new Color(0.25f, 0.24f, 0.23f);
        Color doorCol = new Color(0.28f, 0.17f, 0.10f);
        Color brassCol = new Color(0.82f, 0.68f, 0.28f);

        GameObject house = new GameObject("Cabin_House");
        house.transform.position = origin;
        Transform ht = house.transform;

        // ── Ground Floor Slabs (Top at Y = +0.10, leaving stairwell X:+2.8..+6.0, Z:+0.1..+4.9 open) ──
        CreateBox(ht, "Floor_Living",       new Vector3(-2.5f, 0f,  0.0f), new Vector3(7.0f, 0.2f, 10.0f), floorCol);
        CreateBox(ht, "Floor_Bedroom",      new Vector3( 3.5f, 0f, -2.5f), new Vector3(5.0f, 0.2f,  5.0f), floorCol);
        CreateBox(ht, "Floor_StairLanding", new Vector3( 1.9f, 0f,  2.5f), new Vector3(1.8f, 0.2f,  5.0f), floorCol);

        // Ceiling slab so interior feels enclosed (leaving no gap under pitched roof)
        CreateBox(ht, "Ceiling_Main", new Vector3(0f, H + 0.08f, 0f), new Vector3(W + 0.1f, 0.16f, D + 0.1f), ceilingCol);

        // ── Exterior Walls with Proper Cut-Out Windows & Front Door ──
        // North Wall (Z = -5.0, X: -6..+6) — Living Room window + Bedroom window
        BuildWallX(ht, "Wall_North", -D * 0.5f, -W * 0.5f, W * 0.5f, H, extThick, wallCol, trimCol, new[]
        {
            new WallOpening(-2.2f, -0.4f, 1.0f, 2.3f, true),
            new WallOpening( 2.4f,  4.4f, 1.0f, 2.3f, true)
        });

        // South Wall (Z = +5.0, X: -6..+6) — Living window, Front Door (-3.2..-1.4), Stairwell window
        BuildWallX(ht, "Wall_South", D * 0.5f, -W * 0.5f, W * 0.5f, H, extThick, wallCol, trimCol, new[]
        {
            new WallOpening(-5.2f, -3.8f, 1.0f, 2.3f, true),
            new WallOpening(-3.2f, -1.4f, 0.1f, 2.4f, false),
            new WallOpening( 2.4f,  4.4f, 1.0f, 2.3f, true)
        });

        // West Wall (X = -6.0, Z: -5..+5) — Two windows flanking the fireplace
        BuildWallZ(ht, "Wall_West", -W * 0.5f, -D * 0.5f, D * 0.5f, H, extThick, wallCol, trimCol, new[]
        {
            new WallOpening(-3.6f, -2.0f, 1.0f, 2.3f, true),
            new WallOpening( 2.0f,  3.6f, 1.0f, 2.3f, true)
        });

        // East Wall (X = +6.0, Z: -5..+5) — Bedroom window + Stairwell window
        BuildWallZ(ht, "Wall_East", W * 0.5f, -D * 0.5f, D * 0.5f, H, extThick, wallCol, trimCol, new[]
        {
            new WallOpening(-3.3f, -1.7f, 1.0f, 2.3f, true),
            new WallOpening( 1.7f,  3.3f, 1.0f, 2.3f, true)
        });

        // Front Door Frame + Swinging Door Leaf + Handle
        CreateDoorFrameX(ht, "FrontDoor_Frame", -3.2f, -1.4f, D * 0.5f, 0.1f, 2.4f, extThick + 0.06f, trimCol);
        CreateSwingDoor(ht, "FrontDoor", "Front Door",
            new Vector3(-3.16f, 0.11f, D * 0.5f),
            new Vector3(1.72f, 2.26f, 0.09f),
            new Vector3(0.86f, 1.13f, 0f),
            new Vector3(0f, -95f, 0f),
            doorCol, brassCol, true);

        // ── Interior Partition Walls & Room Doors ────────────────────
        // Bedroom / Stairwell divider at Z = 0, X: +1..+6
        CreateBox(ht, "Wall_Int_BedStair", new Vector3(3.5f, H * 0.5f, 0f), new Vector3(5.0f, H, intThick), wallCol);

        // Living Room / East Wing divider at X = +1, Z: -5..+5
        // Bedroom Door (Z: -3.4..-1.6) & Basement Stairs Door (Z: +1.2..+3.0)
        BuildWallZ(ht, "Wall_Int_EastWing", 1.0f, -D * 0.5f, D * 0.5f, H, intThick, wallCol, trimCol, new[]
        {
            new WallOpening(-3.4f, -1.6f, 0.1f, 2.4f, false),
            new WallOpening( 1.2f,  3.0f, 0.1f, 2.4f, false)
        });

        CreateDoorFrameZ(ht, "BedroomDoor_Frame", 1.0f, -3.4f, -1.6f, 0.1f, 2.4f, intThick + 0.06f, trimCol);
        CreateSwingDoor(ht, "BedroomDoor", "Bedroom Door",
            new Vector3(1.0f, 0.11f, -3.36f),
            new Vector3(0.09f, 2.26f, 1.72f),
            new Vector3(0f, 1.13f, 0.86f),
            new Vector3(0f, 95f, 0f),
            doorCol, brassCol, false);

        CreateDoorFrameZ(ht, "StairDoor_Frame", 1.0f, 1.2f, 3.0f, 0.1f, 2.4f, intThick + 0.06f, trimCol);
        CreateSwingDoor(ht, "StairDoor", "Basement Stairs Door",
            new Vector3(1.0f, 0.11f, 1.24f),
            new Vector3(0.09f, 2.26f, 1.72f),
            new Vector3(0f, 1.13f, 0.86f),
            new Vector3(0f, 95f, 0f),
            doorCol, brassCol, false);

        // ── Front Porch & Steps (Outside South Front Door) ───────────
        CreateBox(ht, "Porch_Deck",  new Vector3(-2.3f, 0.00f, 5.9f), new Vector3(3.4f, 0.18f, 1.8f), floorCol);
        CreateBox(ht, "Porch_Step1", new Vector3(-2.3f, -0.04f, 6.95f), new Vector3(2.4f, 0.10f, 0.35f), floorCol);
        CreateBox(ht, "Porch_PostL", new Vector3(-3.8f, 1.4f, 6.65f), new Vector3(0.16f, 2.8f, 0.16f), trimCol);
        CreateBox(ht, "Porch_PostR", new Vector3(-0.8f, 1.4f, 6.65f), new Vector3(0.16f, 2.8f, 0.16f), trimCol);
        CreateBox(ht, "Porch_Roof",  new Vector3(-2.3f, 2.85f, 5.9f), new Vector3(3.6f, 0.14f, 1.9f), roofCol);

        GameObject porchLightObj = new GameObject("PorchLantern");
        porchLightObj.transform.SetParent(ht, false);
        porchLightObj.transform.localPosition = new Vector3(-2.3f, 2.6f, 6.4f);
        Light porchLight = porchLightObj.AddComponent<Light>();
        porchLight.type = LightType.Point;
        porchLight.color = new Color(1f, 0.78f, 0.45f);
        porchLight.intensity = 1.6f;
        porchLight.range = 8f;

        // ── Pitched Roof & Chimney ───────────────────────────────────
        float rh = 1.5f;
        GameObject sl = CreateBox(ht, "Roof_Left",
            new Vector3(-W * 0.25f, H + rh * 0.5f + 0.1f, 0f),
            new Vector3(W * 0.56f, 0.22f, D + 0.9f),
            roofCol);
        sl.transform.localEulerAngles = new Vector3(0f, 0f, 24f);

        GameObject sr = CreateBox(ht, "Roof_Right",
            new Vector3(W * 0.25f, H + rh * 0.5f + 0.1f, 0f),
            new Vector3(W * 0.56f, 0.22f, D + 0.9f),
            roofCol);
        sr.transform.localEulerAngles = new Vector3(0f, 0f, -24f);

        CreateBox(ht, "Chimney", new Vector3(-5.1f, H + rh + 0.4f, 0f), new Vector3(0.8f, 2.0f, 0.9f), stoneCol);

        // ── Living Room Furniture (West Wing) ────────────────────────
        // Fireplace on West wall
        CreateBox(ht, "Hearth_Base",  new Vector3(-5.4f, 0.20f,  0f),    new Vector3(0.9f, 0.4f, 2.0f), stoneCol);
        CreateBox(ht, "Hearth_Back",  new Vector3(-5.76f, 0.9f,  0f),    new Vector3(0.22f, 1.6f, 2.0f), stoneCol);
        CreateBox(ht, "Hearth_Left",  new Vector3(-5.35f, 0.7f, -0.88f), new Vector3(0.9f, 1.4f, 0.22f), stoneCol);
        CreateBox(ht, "Hearth_Right", new Vector3(-5.35f, 0.7f,  0.88f), new Vector3(0.9f, 1.4f, 0.22f), stoneCol);
        CreateBox(ht, "Hearth_Mantel", new Vector3(-5.35f, 1.55f, 0f),   new Vector3(0.98f, 0.14f, 2.15f), trimCol);

        GameObject fire = new GameObject("FireGlow");
        fire.transform.SetParent(ht, false);
        fire.transform.localPosition = new Vector3(-5.2f, 0.5f, 0f);
        Light fl = fire.AddComponent<Light>();
        fl.type = LightType.Point;
        fl.color = new Color(1f, 0.52f, 0.14f);
        fl.intensity = 2.2f;
        fl.range = 9f;

        // Rug
        CreateBox(ht, "Living_Rug", new Vector3(-2.4f, 0.11f, 0.2f), new Vector3(3.2f, 0.02f, 2.6f), new Color(0.45f, 0.18f, 0.16f));

        // Table & Chair
        CreateBox(ht, "Table_Top",  new Vector3(-2.4f, 0.90f,  0.2f),  new Vector3(1.8f, 0.10f, 1.1f),  new Color(0.36f, 0.24f, 0.14f));
        CreateBox(ht, "Table_Leg1", new Vector3(-3.2f, 0.45f, -0.25f), new Vector3(0.10f, 0.85f, 0.10f), trimCol);
        CreateBox(ht, "Table_Leg2", new Vector3(-1.6f, 0.45f, -0.25f), new Vector3(0.10f, 0.85f, 0.10f), trimCol);
        CreateBox(ht, "Table_Leg3", new Vector3(-3.2f, 0.45f,  0.65f), new Vector3(0.10f, 0.85f, 0.10f), trimCol);
        CreateBox(ht, "Table_Leg4", new Vector3(-1.6f, 0.45f,  0.65f), new Vector3(0.10f, 0.85f, 0.10f), trimCol);
        CreateBox(ht, "Chair_Seat", new Vector3(-2.4f, 0.50f,  1.15f), new Vector3(0.55f, 0.08f, 0.55f), new Color(0.30f, 0.20f, 0.12f));
        CreateBox(ht, "Chair_Back", new Vector3(-2.4f, 0.82f,  1.40f), new Vector3(0.55f, 0.60f, 0.07f), new Color(0.30f, 0.20f, 0.12f));

        // Bookshelf against North wall
        CreateBox(ht, "Shelf_Frame", new Vector3(-4.2f, 1.2f, -4.68f), new Vector3(1.6f, 2.2f, 0.34f), trimCol);
        string[] bookColors = { "#8B4513", "#2F4F4F", "#800020", "#4682B4" };
        for (int b = 0; b < bookColors.Length; b++)
        {
            ColorUtility.TryParseHtmlString(bookColors[b], out Color bc2);
            CreateBox(ht, $"Book_{b}", new Vector3(-4.65f + b * 0.30f, 1.35f, -4.58f), new Vector3(0.20f, 0.28f, 0.14f), bc2);
        }

        // ── Bedroom Furniture (North-East Room) ──────────────────────
        GameObject bed = new GameObject("SleepBed");
        bed.transform.SetParent(ht, false);
        bed.transform.localPosition = new Vector3(4.3f, 0.27f, -3.2f);
        CreateBox(bed.transform, "BedFrame", Vector3.zero,                   new Vector3(1.6f, 0.34f, 2.5f), trimCol);
        CreateBox(bed.transform, "Mattress", new Vector3(0f, 0.24f, 0f),     new Vector3(1.45f, 0.20f, 2.3f), new Color(0.78f, 0.74f, 0.70f));
        CreateBox(bed.transform, "Blanket",  new Vector3(0f, 0.26f, 0.35f),  new Vector3(1.48f, 0.21f, 1.5f), new Color(0.24f, 0.32f, 0.42f));
        CreateBox(bed.transform, "Pillow",   new Vector3(0f, 0.38f, -0.85f), new Vector3(0.90f, 0.14f, 0.50f), new Color(0.92f, 0.92f, 0.94f));

        GameObject sleepTrigger = new GameObject("SleepTrigger");
        sleepTrigger.transform.SetParent(bed.transform, false);
        BoxCollider bc = sleepTrigger.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.size = new Vector3(2.8f, 2.4f, 3.4f);
        sleepTrigger.AddComponent<SleepBedZone>();

        // Nightstand & Bedroom Lamp
        CreateBox(ht, "Nightstand", new Vector3(2.9f, 0.38f, -4.25f), new Vector3(0.6f, 0.56f, 0.6f), trimCol);
        GameObject bedLightObj = new GameObject("BedroomLamp");
        bedLightObj.transform.SetParent(ht, false);
        bedLightObj.transform.localPosition = new Vector3(3.5f, 2.6f, -2.5f);
        Light bedLight = bedLightObj.AddComponent<Light>();
        bedLight.type = LightType.Point;
        bedLight.color = new Color(1f, 0.82f, 0.55f);
        bedLight.intensity = 1.5f;
        bedLight.range = 6.5f;

        // ── Basement Stairwell Guardrail & Steps (X:+2.8 -> +5.8, Y:0 -> -3.4) ──
        // Handrail along Z = 0.95 & Z = 4.05 on landing edge
        CreateBox(ht, "Stair_Rail_N", new Vector3(4.3f, 0.65f, 0.95f), new Vector3(3.0f, 0.08f, 0.08f), trimCol);
        CreateBox(ht, "Stair_Post_N1", new Vector3(2.85f, 0.38f, 0.95f), new Vector3(0.08f, 0.56f, 0.08f), trimCol);
        CreateBox(ht, "Stair_Post_N2", new Vector3(5.75f, 0.38f, 0.95f), new Vector3(0.08f, 0.56f, 0.08f), trimCol);

        int steps = 14;
        for (int s = 0; s < steps; s++)
        {
            float sx = 2.90f + s * 0.215f;
            float sy = -0.12f - s * 0.24f;
            CreateBox(ht, $"Stair_{s}", new Vector3(sx, sy, 2.5f), new Vector3(0.26f, 0.24f, 2.8f), floorCol);
        }

        // ── Underground Basement Room (Floor top at Y = -3.4) ─────────
        CreateBox(ht, "Basement_Floor",  new Vector3( 0.25f, -3.5f,  0.25f), new Vector3(11.5f, 0.2f, 9.5f), stoneCol);
        CreateBox(ht, "Basement_Wall_N", new Vector3( 0.25f, -1.75f, -4.5f), new Vector3(11.5f, 3.5f, 0.25f), stoneCol);
        CreateBox(ht, "Basement_Wall_S", new Vector3( 0.25f, -1.75f,  5.0f), new Vector3(11.5f, 3.5f, 0.25f), stoneCol);
        CreateBox(ht, "Basement_Wall_W", new Vector3(-5.5f,  -1.75f,  0.25f), new Vector3(0.25f, 3.5f, 9.5f), stoneCol);
        CreateBox(ht, "Basement_Wall_E", new Vector3( 6.0f,  -1.75f,  0.25f), new Vector3(0.25f, 3.5f, 9.5f), stoneCol);

        // Support pillars & ceiling beams
        CreateBox(ht, "Basement_Pillar_1", new Vector3(-1.5f, -1.75f, -1.5f), new Vector3(0.28f, 3.3f, 0.28f), trimCol);
        CreateBox(ht, "Basement_Pillar_2", new Vector3(-1.5f, -1.75f,  2.0f), new Vector3(0.28f, 3.3f, 0.28f), trimCol);
        CreateBox(ht, "Basement_Beam_1",   new Vector3( 0.25f, -0.22f, -1.5f), new Vector3(11.2f, 0.22f, 0.26f), trimCol);
        CreateBox(ht, "Basement_Beam_2",   new Vector3( 0.25f, -0.22f,  2.0f), new Vector3(11.2f, 0.22f, 0.26f), trimCol);

        // Basement props
        CreateBox(ht, "Basement_Crate1", new Vector3(-4.4f, -2.95f, -3.2f), new Vector3(0.9f, 0.9f, 0.9f), wallCol);
        CreateBox(ht, "Basement_Crate2", new Vector3(-3.3f, -3.05f, -3.4f), new Vector3(0.7f, 0.7f, 0.7f), wallCol);
        CreateBox(ht, "Basement_Shelf",  new Vector3(-4.9f, -2.35f,  3.2f), new Vector3(0.7f, 2.1f, 1.8f), trimCol);

        GameObject baseLightObj = new GameObject("BasementBulb");
        baseLightObj.transform.SetParent(ht, false);
        baseLightObj.transform.localPosition = new Vector3(0.5f, -0.55f, 0.5f);
        Light baseLight = baseLightObj.AddComponent<Light>();
        baseLight.type = LightType.Point;
        baseLight.color = new Color(0.92f, 0.82f, 0.66f);
        baseLight.intensity = 1.9f;
        baseLight.range = 12f;

        // Basement Keepsake / Truth Door at the far West end of the basement
        CreateBasementKeepsakeDoor(ht, new Vector3(-4.1f, -3.4f, 0.2f), doorCol, trimCol);

        // Volume trigger that lets player walk below y=0 through terrain/ground
        GameObject baseVol = new GameObject("BasementCollisionVolume");
        baseVol.transform.SetParent(ht, false);
        baseVol.transform.localPosition = new Vector3(0.5f, -1.6f, 0.25f);
        BoxCollider volCol = baseVol.AddComponent<BoxCollider>();
        volCol.isTrigger = true;
        volCol.size = new Vector3(11.6f, 4.4f, 9.6f);
        baseVol.AddComponent<BasementVolume>();

        return house;
    }

    private static void BuildWallX(Transform parent, string prefix, float zPos, float xMin, float xMax, float wallH, float thick, Color wallCol, Color trimCol, WallOpening[] openings)
    {
        float cursor = xMin;
        for (int i = 0; i < openings.Length; i++)
        {
            WallOpening op = openings[i];
            if (op.minPos > cursor + 0.01f)
            {
                float segW = op.minPos - cursor;
                CreateBox(parent, $"{prefix}_Seg{i}", new Vector3(cursor + segW * 0.5f, wallH * 0.5f, zPos), new Vector3(segW, wallH, thick), wallCol);
            }

            float opW = op.maxPos - op.minPos;
            float opCenterX = (op.minPos + op.maxPos) * 0.5f;
            if (op.minY > 0.01f)
            {
                CreateBox(parent, $"{prefix}_SillWall{i}", new Vector3(opCenterX, op.minY * 0.5f, zPos), new Vector3(opW, op.minY, thick), wallCol);
            }
            if (op.maxY < wallH - 0.01f)
            {
                float topH = wallH - op.maxY;
                CreateBox(parent, $"{prefix}_Header{i}", new Vector3(opCenterX, op.maxY + topH * 0.5f, zPos), new Vector3(opW, topH, thick), wallCol);
            }

            if (op.isWindow)
            {
                CreateWindowX(parent, $"{prefix}_Window{i}", opCenterX, zPos, opW, op.minY, op.maxY, thick, trimCol);
            }

            cursor = op.maxPos;
        }

        if (cursor < xMax - 0.01f)
        {
            float segW = xMax - cursor;
            CreateBox(parent, $"{prefix}_End", new Vector3(cursor + segW * 0.5f, wallH * 0.5f, zPos), new Vector3(segW, wallH, thick), wallCol);
        }
    }

    private static void BuildWallZ(Transform parent, string prefix, float xPos, float zMin, float zMax, float wallH, float thick, Color wallCol, Color trimCol, WallOpening[] openings)
    {
        float cursor = zMin;
        for (int i = 0; i < openings.Length; i++)
        {
            WallOpening op = openings[i];
            if (op.minPos > cursor + 0.01f)
            {
                float segD = op.minPos - cursor;
                CreateBox(parent, $"{prefix}_Seg{i}", new Vector3(xPos, wallH * 0.5f, cursor + segD * 0.5f), new Vector3(thick, wallH, segD), wallCol);
            }

            float opD = op.maxPos - op.minPos;
            float opCenterZ = (op.minPos + op.maxPos) * 0.5f;
            if (op.minY > 0.01f)
            {
                CreateBox(parent, $"{prefix}_SillWall{i}", new Vector3(xPos, op.minY * 0.5f, opCenterZ), new Vector3(thick, op.minY, opD), wallCol);
            }
            if (op.maxY < wallH - 0.01f)
            {
                float topH = wallH - op.maxY;
                CreateBox(parent, $"{prefix}_Header{i}", new Vector3(xPos, op.maxY + topH * 0.5f, opCenterZ), new Vector3(thick, topH, opD), wallCol);
            }

            if (op.isWindow)
            {
                CreateWindowZ(parent, $"{prefix}_Window{i}", xPos, opCenterZ, opD, op.minY, op.maxY, thick, trimCol);
            }

            cursor = op.maxPos;
        }

        if (cursor < zMax - 0.01f)
        {
            float segD = zMax - cursor;
            CreateBox(parent, $"{prefix}_End", new Vector3(xPos, wallH * 0.5f, cursor + segD * 0.5f), new Vector3(thick, wallH, segD), wallCol);
        }
    }

    private static void CreateWindowX(Transform parent, string name, float centerX, float zPos, float width, float minY, float maxY, float wallThick, Color trimCol)
    {
        float h = maxY - minY;
        float midY = (minY + maxY) * 0.5f;
        float frameT = 0.06f;
        float frameD = wallThick + 0.06f;

        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(centerX, midY, zPos);

        CreateBox(root.transform, "Sill",   new Vector3(0f, -h * 0.5f + frameT * 0.5f, 0f), new Vector3(width + 0.08f, frameT, frameD + 0.06f), trimCol);
        CreateBox(root.transform, "Top",    new Vector3(0f,  h * 0.5f - frameT * 0.5f, 0f), new Vector3(width, frameT, frameD), trimCol);
        CreateBox(root.transform, "Left",   new Vector3(-width * 0.5f + frameT * 0.5f, 0f, 0f), new Vector3(frameT, h, frameD), trimCol);
        CreateBox(root.transform, "Right",  new Vector3( width * 0.5f - frameT * 0.5f, 0f, 0f), new Vector3(frameT, h, frameD), trimCol);
        CreateBox(root.transform, "MullionV", Vector3.zero, new Vector3(0.04f, h - frameT * 2f, 0.05f), trimCol);
        CreateBox(root.transform, "MullionH", Vector3.zero, new Vector3(width - frameT * 2f, 0.04f, 0.05f), trimCol);

        GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Cube);
        glass.name = "Glass";
        glass.transform.SetParent(root.transform, false);
        glass.transform.localScale = new Vector3(width - frameT * 2f, h - frameT * 2f, 0.02f);
        Renderer r = glass.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetGlassMaterial();
    }

    private static void CreateWindowZ(Transform parent, string name, float xPos, float centerZ, float width, float minY, float maxY, float wallThick, Color trimCol)
    {
        float h = maxY - minY;
        float midY = (minY + maxY) * 0.5f;
        float frameT = 0.06f;
        float frameD = wallThick + 0.06f;

        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.localPosition = new Vector3(xPos, midY, centerZ);

        CreateBox(root.transform, "Sill",   new Vector3(0f, -h * 0.5f + frameT * 0.5f, 0f), new Vector3(frameD + 0.06f, frameT, width + 0.08f), trimCol);
        CreateBox(root.transform, "Top",    new Vector3(0f,  h * 0.5f - frameT * 0.5f, 0f), new Vector3(frameD, frameT, width), trimCol);
        CreateBox(root.transform, "Left",   new Vector3(0f, 0f, -width * 0.5f + frameT * 0.5f), new Vector3(frameD, h, frameT), trimCol);
        CreateBox(root.transform, "Right",  new Vector3(0f, 0f,  width * 0.5f - frameT * 0.5f), new Vector3(frameD, h, frameT), trimCol);
        CreateBox(root.transform, "MullionV", Vector3.zero, new Vector3(0.05f, h - frameT * 2f, 0.04f), trimCol);
        CreateBox(root.transform, "MullionH", Vector3.zero, new Vector3(0.05f, 0.04f, width - frameT * 2f), trimCol);

        GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Cube);
        glass.name = "Glass";
        glass.transform.SetParent(root.transform, false);
        glass.transform.localScale = new Vector3(0.02f, h - frameT * 2f, width - frameT * 2f);
        Renderer r = glass.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetGlassMaterial();
    }

    private static void CreateDoorFrameX(Transform parent, string name, float xMin, float xMax, float zPos, float minY, float maxY, float depth, Color trimCol)
    {
        float h = maxY - minY;
        float midY = (minY + maxY) * 0.5f;
        float w = xMax - xMin;
        float jambT = 0.07f;

        GameObject frame = new GameObject(name);
        frame.transform.SetParent(parent, false);
        CreateBox(frame.transform, "Jamb_L", new Vector3(xMin + jambT * 0.5f, midY, zPos), new Vector3(jambT, h, depth), trimCol);
        CreateBox(frame.transform, "Jamb_R", new Vector3(xMax - jambT * 0.5f, midY, zPos), new Vector3(jambT, h, depth), trimCol);
        CreateBox(frame.transform, "Lintel", new Vector3((xMin + xMax) * 0.5f, maxY - jambT * 0.5f, zPos), new Vector3(w, jambT, depth), trimCol);
    }

    private static void CreateDoorFrameZ(Transform parent, string name, float xPos, float zMin, float zMax, float minY, float maxY, float depth, Color trimCol)
    {
        float h = maxY - minY;
        float midY = (minY + maxY) * 0.5f;
        float d = zMax - zMin;
        float jambT = 0.07f;

        GameObject frame = new GameObject(name);
        frame.transform.SetParent(parent, false);
        CreateBox(frame.transform, "Jamb_L", new Vector3(xPos, midY, zMin + jambT * 0.5f), new Vector3(depth, h, jambT), trimCol);
        CreateBox(frame.transform, "Jamb_R", new Vector3(xPos, midY, zMax - jambT * 0.5f), new Vector3(depth, h, jambT), trimCol);
        CreateBox(frame.transform, "Lintel", new Vector3(xPos, maxY - jambT * 0.5f, (zMin + zMax) * 0.5f), new Vector3(depth, jambT, d), trimCol);
    }

    private static void CreateSwingDoor(Transform parent, string name, string label, Vector3 hingeLocalPos, Vector3 leafScale, Vector3 leafOffset, Vector3 openAngles, Color doorCol, Color brassCol, bool xOriented)
    {
        GameObject hinge = new GameObject(name);
        hinge.transform.SetParent(parent, false);
        hinge.transform.localPosition = hingeLocalPos;

        GameObject leaf = CreateBox(hinge.transform, "DoorLeaf", leafOffset, leafScale, doorCol);

        // Doorknob on both faces near the latch edge
        Vector3 knobPos = xOriented
            ? new Vector3(leafScale.x * 0.40f, -0.10f, 0f)
            : new Vector3(0f, -0.10f, leafScale.z * 0.40f);
        Vector3 knobScale = xOriented
            ? new Vector3(0.08f, 0.08f, leafScale.z + 0.10f)
            : new Vector3(leafScale.x + 0.10f, 0.08f, 0.08f);
        CreateBox(leaf.transform, "Knob", new Vector3(knobPos.x / leafScale.x, knobPos.y / leafScale.y, knobPos.z / leafScale.z),
            new Vector3(knobScale.x / leafScale.x, knobScale.y / leafScale.y, knobScale.z / leafScale.z), brassCol);

        BoxCollider trig = hinge.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = leafOffset;
        trig.size = new Vector3(Mathf.Max(2.2f, leafScale.x + 1.4f), 2.4f, Mathf.Max(2.2f, leafScale.z + 1.4f));

        SwingDoor door = hinge.AddComponent<SwingDoor>();
        door.doorLabel = label;
        door.doorPivot = hinge.transform;
        door.openLocalEulerAngles = openAngles;
    }

    private static void CreateBasementKeepsakeDoor(Transform parent, Vector3 localPos, Color doorCol, Color trimCol)
    {
        GameObject root = new GameObject("Basement_KeepsakeDoor");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localPos;

        CreateDoorFrameZ(root.transform, "KeepsakeFrame", 0f, -0.8f, 0.8f, 0f, 2.3f, 0.24f, trimCol);

        GameObject pivot = new GameObject("DoorPivot");
        pivot.transform.SetParent(root.transform, false);
        pivot.transform.localPosition = new Vector3(0f, 0f, -0.74f);
        CreateBox(pivot.transform, "DoorLeaf", new Vector3(0f, 1.12f, 0.74f), new Vector3(0.10f, 2.24f, 1.48f), doorCol);

        GameObject keepsakes = new GameObject("FamilyKeepsakes");
        keepsakes.transform.SetParent(root.transform, false);
        keepsakes.transform.localPosition = new Vector3(-0.75f, 0.45f, 0f);
        CreateBox(keepsakes.transform, "MemoryBox", Vector3.zero, new Vector3(0.55f, 0.45f, 0.75f), new Color(0.42f, 0.26f, 0.14f));
        CreateBox(keepsakes.transform, "FamilyPhotoFrame", new Vector3(0f, 0.38f, 0f), new Vector3(0.05f, 0.32f, 0.28f), new Color(0.85f, 0.80f, 0.72f));

        GameObject lightObj = new GameObject("BasementRevealLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(-0.4f, 1.8f, 0f);
        Light revealLight = lightObj.AddComponent<Light>();
        revealLight.type = LightType.Point;
        revealLight.intensity = 2.0f;
        revealLight.range = 6f;
        revealLight.enabled = false;

        BoxCollider trig = root.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.center = new Vector3(0.3f, 1.2f, 0f);
        trig.size = new Vector3(2.6f, 2.4f, 2.6f);

        BasementDoor bd = root.AddComponent<BasementDoor>();
        bd.doorPivot = pivot.transform;
        bd.keepsakeDisplayRoot = keepsakes;
        bd.basementRevealLight = revealLight;

        GameObject graveRoot = GameObject.Find("Grave_Epilogue_Placeholder");
        if (graveRoot != null)
        {
            Transform cam = graveRoot.transform.Find("GraveCameraView");
            if (cam != null) bd.graveCameraViewPoint = cam;
        }
    }

    private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = scale;
        Renderer r = box.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetColorMaterial(color);
        return box;
    }

    private static Material GetColorMaterial(Color color)
    {
        Color32 key = color;
        if (SharedColorMaterials.TryGetValue(key, out Material mat) && mat != null)
        {
            return mat;
        }

        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        mat = new Material(shader) { color = color };
        SharedColorMaterials[key] = mat;
        return mat;
    }

    private static Material GetGlassMaterial()
    {
        if (sharedGlassMaterial != null) return sharedGlassMaterial;

        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        Material mat = new Material(shader);
        mat.color = new Color(0.68f, 0.84f, 0.94f, 0.28f);

        // Configure Standard shader for Transparent rendering
        mat.SetFloat("_Mode", 3f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;

        sharedGlassMaterial = mat;
        return sharedGlassMaterial;
    }

    private static void DestroyIfExists(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null)
        {
            Object.DestroyImmediate(go);
        }
    }
}
