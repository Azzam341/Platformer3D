using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the Wilderness level v2 (Documentation/Specs/WILDERNESS_LEVEL_SPEC_V2.md): a teaching sequence over a
/// serpentine of four rows with water, bottomless pits, bridges with timed rockfall and the v1 hazards. Generates
/// meshes, materials and textures, the terrain (basins, holes), crossings, fall zones, anchors, hazards, enemy
/// spawns, dressing and the level end, then validates V1-V14 and N1-N12.
/// Re-runnable: generated assets are overwritten in place (GUIDs kept) and the scene's "Level" root is rebuilt.
/// Menu: Tools/Platformer3D/Build Wilderness Level. Batch:
/// -executeMethod WildernessLevelBuilder.BuildFromBatch (exits with code 1 if any validation fails).
/// Everything is deterministic (seed 20261120).
/// </summary>
public static class WildernessLevelBuilder
{
    // =====================================================================================================
    // Paths and constants
    // =====================================================================================================

    private const string DemoScenePath = "Assets/Scenes/Demo.unity";
    private const string WildScenePath = "Assets/Scenes/Wilderness.unity";
    private const string TitleScenePath = "Assets/Scenes/TitleScreen.unity";
    private const string AssetRoot = "Assets/Level/Wilderness";
    private const string MatDir = AssetRoot + "/Materials";
    private const string TexDir = AssetRoot + "/Textures";
    private const string MeshDir = AssetRoot + "/Meshes";
    private const string TerrainAssetPath = AssetRoot + "/WildernessTerrain.asset";
    private const string ChunkBundlePath = MeshDir + "/DetailChunks.asset";
    private const string WalkerPrefabPath = "Assets/Prefabs/EnemyWalker.prefab";
    private const string SwooperPrefabPath = "Assets/Prefabs/Swooper.prefab";
    private const string DustPrefabPath = "Assets/Prefabs/VFX/Enemy_LandingDust.prefab";
    private const string SplashPrefabPath = "Assets/Prefabs/VFX/WaterSplash.prefab";
    private const string VfxParticleMatPath = "Assets/VFX/VFX_Particle.mat";
    private const string ClipChargePath = "Assets/Audio/SFX/Enemies/turret_charge.ogg";
    private const string ClipImpactPath = "Assets/Audio/SFX/Enemies/projectile_impact.ogg";
    private const string ClipThudPath = "Assets/Audio/SFX/Enemies/swooper_land_thud.ogg";
    private const string ClipWhooshPath = "Assets/Audio/SFX/Enemies/turret_shot.ogg";
    private const string DemoTerrainMaterialGuid = "594ea882c5a793440b60ff72d896021e";
    private const string LitShader = "Universal Render Pipeline/Lit";
    private const string UnlitShader = "Universal Render Pipeline/Unlit";
    private const string Tag = "[Wilderness] ";

    private const int Seed = 20261120;
    private const int HeightRes = 1025;
    private const int AlphaRes = 512;
    // Spec: origin (-110, 0, -30), size 220 x 24 x 240. Deviation: 36 m height (floors up to 12 m + cliff 10 m + hills
    // + 6 m edge rise would clip at 24 m).
    private static readonly Vector3 TerrainOrigin = new Vector3(-110f, 0f, -30f);
    private static readonly Vector3 TerrainSize = new Vector3(220f, 36f, 240f);
    private static float CellX { get { return TerrainSize.x / (HeightRes - 1); } }
    private static float CellZ { get { return TerrainSize.z / (HeightRes - 1); } }

    private const StaticEditorFlags DressingFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;

    // Budgets (v1 spec section 5)
    private const int BudgetTrees = 450;
    private const int BudgetRocks = 300;
    private const int BudgetBushes = 250;
    private const int BudgetTufts = 1200;
    private const int BudgetTris = 250000;

    private const float BasinDepth = 2.4f;        // carved depth below the bank
    private const float SurfaceBelowBank = 0.55f; // water surface below the bank
    private const float WaterTriggerBelowSurface = 0.9f;
    private const float PitTriggerBelowBank = 3.0f;
    private const float JumpGapLimit = 1.95f;     // 75% of the 2.6 m walk-jump reach
    private const float NarrowHalf = 3.8f;        // half width of the corridor around water and pits
    private const float NarrowCliff = 3.0f;
    private const float GorgeHalf = 2.85f;
    private const float GorgeCliff = 2.5f;
    private const float ZoneZPad = 0.6f;          // carve / hole extent beyond the narrow mask (into the cliff foot)

    // =====================================================================================================
    // Route and areas
    // =====================================================================================================

    // Centreline of the path (x, z).
    private static readonly Vector2[] Route =
    {
        new Vector2(-72, 0), new Vector2(-45, 0), new Vector2(80, 0), new Vector2(88, 10), new Vector2(88, 45),
        new Vector2(80, 55), new Vector2(-80, 55), new Vector2(-88, 65), new Vector2(-88, 100), new Vector2(-80, 110),
        new Vector2(30, 110), new Vector2(42, 121), new Vector2(74, 121), new Vector2(88, 112), new Vector2(88, 155),
        new Vector2(88, 165), new Vector2(84, 165), new Vector2(-16, 165), new Vector2(-64, 165), new Vector2(-72, 165),
        new Vector2(-82, 165),
    };

    private static float[] routeS;
    private static float[] anchorS;
    private static float[] anchorY;

    private sealed class Area
    {
        public string Key;      // Start, W1, W2, Swoop, KI, F, End
        public string Label;    // hierarchy name
        public Vector2 C;
        public float R;
        public float Y;
        public Vector2 Entrance, Exit, PrevExit;
        public bool TallLimit;  // nothing above 3 m inside 0.9 R (swooper arena and final arena)
    }

    private static Area MakeArea(string key, string label, float cx, float cz, float r, Vector2 entrance, Vector2 exit, bool tall)
    {
        return new Area { Key = key, Label = label, C = new Vector2(cx, cz), R = r, Entrance = entrance, Exit = exit, TallLimit = tall };
    }

    private static readonly Area[] Areas =
    {
        MakeArea("Start", "StartingArea", -72, 0, 12f, new Vector2(-72, 0), new Vector2(-60, 0), false),
        MakeArea("W1", "Arena_W1", -24, 0, 14f, new Vector2(-38, 0), new Vector2(-10, 0), false),
        MakeArea("W2", "Arena_W2", 4, 55, 15f, new Vector2(19, 55), new Vector2(-11, 55), false),
        MakeArea("Swoop", "Arena_Swoop", -8, 110, 18f, new Vector2(-26, 110), new Vector2(10, 110), true),
        MakeArea("KI", "Arena_KnockIn", 54, 110, 24f, new Vector2(30, 110), new Vector2(74, 121), false),
        MakeArea("F", "FinalArena", -40, 165, 24f, new Vector2(-16, 165), new Vector2(-64, 165), true),
        MakeArea("End", "LevelEnd", -82, 165, 10f, new Vector2(-72, 165), new Vector2(-92, 165), false),
    };

    private static Area AreaByKey(string key)
    {
        foreach (Area a in Areas) if (a.Key == key) return a;
        return null;
    }

    private static void LinkPrevExits()
    {
        for (int i = 1; i < Areas.Length; i++) Areas[i].PrevExit = Areas[i - 1].Exit;
        Areas[0].PrevExit = Areas[0].C;
    }

    // =====================================================================================================
    // Fall zones (water basins and pits), crossings, bridges, anchors, pickups
    // =====================================================================================================

    private enum ZKind { Water, Pit }

    private sealed class ZoneDef
    {
        public string Name;
        public ZKind Kind;
        public float Row;                // z of the route row (zones are across the row)
        public float X0, X1;             // spec extent along the row
        public int Cells;                // >0: exact number of carved samples (water) / hole cells (pit)
        public bool Ellipse;             // knock-in lake
        public Vector2 EC;
        public float ERx, ERz;
        public float Damage = 20f;
        public string AnchorIn, AnchorOut;
        public bool Jump;                // crossed by a jump or by structures (gaps limited to JumpGapLimit)
        public bool Bridge;              // bridged pit, at least 14 m wide
        public bool OnRoute = true;
        // computed by ComputeZoneGeometry
        public int IxA, IxB, IzA, IzB;
        public float BankY, SMid;
        public float XMin, XMax, ZMin, ZMax;   // trigger footprint (XZ), padded
        public float HoleX0, HoleX1;           // actual open extent along the row (carved samples / hole cells)
        public float SurfaceY => BankY - SurfaceBelowBank;
        public float TriggerTop => Kind == ZKind.Water ? SurfaceY - WaterTriggerBelowSurface : BankY - PitTriggerBelowBank;
        public Vector2 Centre => new Vector2((XMin + XMax) * 0.5f, (ZMin + ZMax) * 0.5f);
    }

    private static ZoneDef ZW(string name, float row, float x0, float x1, int cells, float damage, string a0, string a1, bool jump)
    {
        return new ZoneDef { Name = name, Kind = ZKind.Water, Row = row, X0 = x0, X1 = x1, Cells = cells, Damage = damage, AnchorIn = a0, AnchorOut = a1, Jump = jump };
    }

    private static ZoneDef ZP(string name, float row, float x0, float x1, int cells, float damage, string a0, string a1, bool jump, bool bridge)
    {
        return new ZoneDef { Name = name, Kind = ZKind.Pit, Row = row, X0 = x0, X1 = x1, Cells = cells, Damage = damage, AnchorIn = a0, AnchorOut = a1, Jump = jump, Bridge = bridge };
    }

    // Order = route order (N10). Cell counts keep the jump gaps on the heightmap grid (0.215 m): S1 5 samples (1.27 m),
    // S2 8 samples (1.89 m), P1 7 hole cells (1.50 m), P2 8 hole cells (1.72 m).
    private static readonly ZoneDef[] Zones =
    {
        ZW("S1", 0, 14.0f, 15.2f, 5, 10f, "A1", "A2", true),
        ZW("S2", 0, 24.0f, 25.9f, 8, 20f, "A2", "A3", true),
        ZW("Pond", 0, 44.0f, 55.4f, 0, 20f, "A3", "A4", true),
        ZW("WS", 55, -43.8f, -34.0f, 0, 20f, "A5", "A6", true),
        ZP("P1", 110, -62.0f, -60.5f, 7, 10f, "A7", "A8", true, false),
        ZP("P2", 110, -52.0f, -50.1f, 8, 20f, "A8", "A9", true, false),
        new ZoneDef { Name = "KI", Kind = ZKind.Water, Ellipse = true, EC = new Vector2(62, 106), ERx = 9f, ERz = 8f, Damage = 20f, AnchorIn = "A10", AnchorOut = "A11", OnRoute = false },
        ZP("PB1", 165, 66.0f, 80.0f, 0, 20f, "A12", "A13", false, true),
        ZP("PB2", 165, 44.0f, 58.0f, 0, 20f, "A13", "A14", false, true),
        ZP("PB3", 165, 20.0f, 36.0f, 0, 20f, "A14", "A15", false, true),
    };

    private static ZoneDef ZoneByName(string name)
    {
        foreach (ZoneDef z in Zones) if (z.Name == name) return z;
        return null;
    }

    private sealed class AnchorDef
    {
        public string Name;
        public Vector2 Spec, Pos;
        public float GroundY;
        public float Yaw;
    }

    private static AnchorDef AN(string name, float sx, float sz, float fx, float fz)
    {
        return new AnchorDef { Name = name, Spec = new Vector2(sx, sz), Pos = new Vector2(fx, fz) };
    }

    // A10 moved: the spec position is 17 m from the lake trigger, N2 allows at most 14 m.
    private static readonly AnchorDef[] Anchors =
    {
        AN("A1", 8, 0, 8, 0), AN("A2", 19.6f, 0, 19.6f, 0), AN("A3", 34, 0, 34, 0), AN("A4", 62, 0, 62, 0),
        AN("A5", -26, 55, -26, 55), AN("A6", -52, 55, -52, 55),
        AN("A7", -72, 110, -72, 110), AN("A8", -56, 110, -56, 110), AN("A9", -42, 110, -42, 110),
        AN("A10", 36, 115, 40, 116), AN("A11", 84, 116, 84, 116),
        AN("A12", 84, 165, 84, 165), AN("A13", 62, 165, 62, 165), AN("A14", 40, 165, 40, 165), AN("A15", 14, 165, 14, 165),
    };

    private static AnchorDef AnchorByName(string name)
    {
        foreach (AnchorDef a in Anchors) if (a.Name == name) return a;
        return null;
    }

    private sealed class PickupDef
    {
        public string Name;
        public Vector2 Spec, Pos;
    }

    private static PickupDef HP(string name, float sx, float sz, float fx, float fz)
    {
        return new PickupDef { Name = name, Spec = new Vector2(sx, sz), Pos = new Vector2(fx, fz) };
    }

    // H5 moved: the spec position is 3.6 m from the sweeper hub (rests need no hazard within 8 m).
    private static readonly PickupDef[] Pickups =
    {
        HP("H1", 66, 3, 66, 3), HP("H2", -22, 58, -22, 58), HP("H3", 84, 119, 84, 119), HP("H4", 40, 168, 40, 168),
        HP("H5", 8, 168, 16, 168),
    };

    private sealed class BridgeDef
    {
        public string Name, Zone;
        public float[] SlotS, SlotT;   // rockfall slots (empty = plain bridge)
        public float Period;
        public bool Lamp;
    }

    private static BridgeDef BR(string name, string zone, float period, bool lamp, params float[] slotPairs)
    {
        int n = slotPairs.Length / 2;
        var b = new BridgeDef { Name = name, Zone = zone, Period = period, Lamp = lamp, SlotS = new float[n], SlotT = new float[n] };
        for (int i = 0; i < n; i++) { b.SlotS[i] = slotPairs[2 * i]; b.SlotT[i] = slotPairs[2 * i + 1]; }
        return b;
    }

    private static readonly BridgeDef[] Bridges =
    {
        BR("PB1", "PB1", 0f, false),
        BR("PB2", "PB2", 6f, true, 7.0f, 0.0f),
        BR("PB3", "PB3", 9f, false, 8.0f, 0.0f, 2.7f, 1.5f, 13.3f, 3.0f),
    };

    // =====================================================================================================
    // Enemy slots, hazards and cover
    // =====================================================================================================

    private sealed class SlotDef
    {
        public string Name, Enc;
        public bool Swooper;
        public bool KnockIn;
        public Vector2 Spec, Pos;
        public float Yaw;
        public float GroundY;
    }

    private static SlotDef S(string name, string enc, bool swooper, float sx, float sz, float yaw, float fx, float fz, bool knockIn = false)
    {
        return new SlotDef { Name = name, Enc = enc, Swooper = swooper, KnockIn = knockIn, Spec = new Vector2(sx, sz), Pos = new Vector2(fx, fz), Yaw = yaw };
    }

    // v1 final arena (centre (-6,230)) -> v2 final arena (centre (-40,165)): (dx, dz) -> (-40 - dz, 165 + dx), yaw - 90.
    private static Vector2 F2(float x, float z)
    {
        return new Vector2(-40f - (z - 230f), 165f + (x + 6f));
    }

    private static SlotDef FS(string name, bool swooper, float v1Yaw, float sx, float sz, float fx, float fz)
    {
        Vector2 spec = F2(sx, sz), pos = F2(fx, fz);
        return S(name, "F", swooper, spec.x, spec.y, v1Yaw - 90f, pos.x, pos.y);
    }

    private static readonly SlotDef[] Slots =
    {
        S("E1_W", "W1", false, -12, 5, 250, -12, 5),
        S("W2_A", "W2", false, -2, 62, 70, -2, 62),
        S("W2_B", "W2", false, -4, 46, 100, -4, 46),
        S("Swoop_A", "Swoop", true, 0, 118, 200, 0, 118),
        S("Swoop_B", "Swoop", true, 4, 104, 160, 4, 104),
        S("K_A", "KI", false, 50, 104, 90, 50, 104, true),
        S("K_B", "KI", false, 50, 114, 90, 50, 114, true),
        FS("F_Walker_A", false, 155, -18, 232, -18.7f, 230.1f),
        FS("F_Walker_B", false, 203, 6, 234, 6.5f, 232.6f),
        FS("F_Walker_C", false, 180, -6, 246, -6.5f, 246.2f),
        FS("F_Swooper_A", true, 160, -20, 244, -22.8f, 246.1f),
        FS("F_Swooper_B", true, 202, 10, 246, 12.3f, 247.2f),
    };

    private enum HKind { Spike, Rock, Sweeper }

    private sealed class HazDef
    {
        public string Name, Group;
        public HKind Kind;
        public Vector2 Spec, Pos;
        public float Param;      // rock zone radius / sweeper arm length
        public float Phase;
        public int Dir = 1;
        public float Speed = 35f;
        public float Damage = 12f;
        public float Knockback = 6f;
        public string AreaKey;   // null = corridor
        public bool GateGroup;   // gorge gate patches: fill the gorge by design, touch each other
        public float GroundY;
        public float GroundOverride = float.NaN; // island plate sits at bank level, not at the basin floor
        // Footprint radius used by the V9 checks: spike circumscribed circle, rock = zone radius (strike centres),
        // sweeper = arm + half bar thickness.
        public float Footprint
        {
            get
            {
                switch (Kind)
                {
                    case HKind.Spike: return 2.12f;
                    case HKind.Rock: return Param;
                    default: return Param + 0.25f;
                }
            }
        }
        // Dressing keeps clear of everything a hazard can touch: zone + impact radius for rocks.
        public float DressFootprint => Kind == HKind.Rock ? Param + ImpactRadius : Footprint;
    }

    private const float ImpactRadius = 1.8f;

    private static HazDef H(string name, string group, HKind kind, Vector2 spec, Vector2 pos, float param, float phase, string area,
                            int dir = 1, float speed = 35f)
    {
        return new HazDef { Name = name, Group = group, Kind = kind, Spec = spec, Pos = pos, Param = param, Phase = phase, AreaKey = area, Dir = dir, Speed = speed };
    }

    private static HazDef FH(string name, HKind kind, float sx, float sz, float fx, float fz, float param, float phase, int dir = 1, float speed = 35f)
    {
        return H(name, "FinalArena", kind, F2(sx, sz), F2(fx, fz), param, phase, "F", dir, speed);
    }

    private static HazDef Gate(string name, float x, float z, float phase)
    {
        HazDef h = H(name, "Gorge", HKind.Spike, new Vector2(x, z), new Vector2(x, z), 0f, phase, null);
        h.GateGroup = true;
        return h;
    }

    private static HazDef WsPlate()
    {
        HazDef h = H("WS_Spike", "Island", HKind.Spike, new Vector2(-38.9f, 55f), new Vector2(-38.9f, 55f), 0f, 0f, null);
        h.Damage = 10f;
        h.Knockback = 0f;
        return h;
    }

    private static readonly HazDef[] Hazards =
    {
        H("Spk1", "Corridors", HKind.Spike, new Vector2(62, 55), new Vector2(62, 55), 0f, 0f, null),
        Gate("Gate_A_1", 48f, 53.5f, 0f), Gate("Gate_A_2", 48f, 56.5f, 0f),
        Gate("Gate_B_1", 38f, 53.5f, 2.5f), Gate("Gate_B_2", 38f, 56.5f, 2.5f),
        WsPlate(),
        H("C3_SweeperTeach", "Corridors", HKind.Sweeper, new Vector2(6, 165), new Vector2(6, 165), 3.0f, 0f, null, 1, 30f),
        FH("F_Spike_A", HKind.Spike, -18, 222, -18, 222, 0f, 0f),
        FH("F_Spike_B", HKind.Spike, 6, 222, 6, 222, 0f, 2.5f),
        FH("F_Spike_C", HKind.Spike, -6, 238, -4.9f, 234.3f, 0f, 1.25f),
        FH("F_RockZone_A", HKind.Rock, -16, 238, -14.8f, 239.5f, 5.0f, 0f),
        FH("F_RockZone_B", HKind.Rock, 4, 240, 3.2f, 242.3f, 5.0f, 1.5f),
        FH("F_Sweeper", HKind.Sweeper, -6, 226, -6.4f, 223.5f, 4.5f, 0f, -1, 35f),
    };

    private sealed class CoverDef
    {
        public string Enc;
        public int Index;
        public Vector2 Pos;
        public float Size;
    }

    private static CoverDef CV(string enc, int index, float x, float z, float size)
    {
        return new CoverDef { Enc = enc, Index = index, Pos = new Vector2(x, z), Size = size };
    }

    private static CoverDef FC(int index, float v1x, float v1z, float size)
    {
        Vector2 p = F2(v1x, v1z);
        return CV("F", index, p.x, p.y, size);
    }

    // Size scales the rock (1.4, 0.9, 1.2) * size; visible height after 20% sinking = ~1.44 * size.
    // W1, W2 and the knock-in arena have no cover (plain ground, or the lake is the feature).
    private static readonly CoverDef[] Cover =
    {
        CV("Swoop", 1, -18, 98, 1.0f), CV("Swoop", 2, 2, 96, 1.2f), CV("Swoop", 3, -4, 124, 1.1f), CV("Swoop", 4, -18, 124, 1.0f),
        FC(1, -24, 226, 1.1f), FC(2, 12, 226, 1.2f), FC(3, -22, 214, 1.0f), FC(4, 10, 214, 1.1f), FC(5, -12, 252, 1.3f),
    };

    private sealed class EncDef
    {
        public string Key, Group;
        public int ActiveCount;
    }

    private static readonly EncDef[] Encounters =
    {
        new EncDef { Key = "W1", Group = "Enc_W1", ActiveCount = 1 },
        new EncDef { Key = "W2", Group = "Enc_W2", ActiveCount = 2 },
        new EncDef { Key = "Swoop", Group = "Enc_Swoop", ActiveCount = 1 },
        new EncDef { Key = "KI", Group = "Enc_KnockIn", ActiveCount = 2 },
        new EncDef { Key = "F", Group = "Final", ActiveCount = 5 },
    };

    // Density per 100 m2 of dressing zone: trees, rocks, bushes, tufts, flowers (clusters).
    private static readonly Dictionary<string, float[]> Densities = new Dictionary<string, float[]>
    {
        { "Start", new[] { 1.2f, 1.0f, 1.5f, 25f, 4f } },
        { "W1", new[] { 0.6f, 0.8f, 1.0f, 20f, 3f } },
        { "W2", new[] { 0.6f, 0.8f, 1.0f, 20f, 3f } },
        { "Swoop", new[] { 0.3f, 0.5f, 0.5f, 18f, 3f } },
        { "KI", new[] { 0.6f, 1.0f, 0.8f, 15f, 2f } },
        { "F", new[] { 0.5f, 1.0f, 0.5f, 12f, 2f } },
        { "End", new[] { 0.5f, 0.3f, 1.0f, 15f, 3f } },
        { "Corridors", new[] { 2.0f, 1.0f, 2.0f, 20f, 3f } },
    };

    // =====================================================================================================
    // State shared by the build steps
    // =====================================================================================================

    private static float[,] heights;       // [z, x] world-space metres
    private static bool[,] holes;          // [z, x] cell visible (false = hole), 1024 x 1024
    private static bool[,] basinMask;      // [z, x] sample is inside a water basin
    private static System.Random rng;
    private static readonly List<string> Results = new List<string>();
    private static int failCount;
    private static int errorCount;
    private static bool batchMode;   // true when started through BuildFromBatch (no dialogs)

    private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();

    private static int nTrees, nRocks, nBushes, nTufts, nFlowers, nPebbles;
    private static Mesh chunkBundleMain;

    private struct Circle
    {
        public float X, Z, R;
        public Circle(float x, float z, float r) { X = x; Z = z; R = r; }
    }

    private static readonly List<Circle> collidables = new List<Circle>();
    private static readonly List<Circle> bushCircles = new List<Circle>();

    // Scene roots created by the builder (used by the validation).
    private static Transform levelRoot, zonesRoot, anchorsRoot, crossingsRoot, pitsRoot, waterRoot, restsRoot;
    private static readonly Dictionary<string, Transform> zoneObjects = new Dictionary<string, Transform>();
    private static readonly Dictionary<string, Transform> surfaceObjects = new Dictionary<string, Transform>();
    private static readonly Dictionary<string, Transform> anchorObjects = new Dictionary<string, Transform>();
    private static readonly Dictionary<string, Transform> deckObjects = new Dictionary<string, Transform>();

    // Lanes (xz segments) along which the N1 gap rule is measured, per zone.
    private sealed class LaneDef
    {
        public string Zone;
        public Vector2 A, B;
        public bool ExpectWide;   // bridged pit: the lane next to the deck must be open (at least 14 m)
        public float MaxGap = JumpGapLimit;   // largest allowed open run (0.1 for the deck centre lane)
    }
    private static readonly List<LaneDef> lanes1 = new List<LaneDef>();

    // =====================================================================================================
    // Logging
    // =====================================================================================================

    private static void Log(string message) { Debug.Log(Tag + message); }

    private static void Error(string message)
    {
        errorCount++;
        Debug.LogError(Tag + "ERROR " + message);
    }

    private static void Check(string name, bool ok, string detail)
    {
        string line = (ok ? "PASS " : "FAIL ") + name + ": " + detail;
        Results.Add(line);
        if (!ok) failCount++;
        if (ok) Debug.Log(Tag + line); else Debug.LogError(Tag + line);
    }

    // =====================================================================================================
    // Entry points
    // =====================================================================================================

    [MenuItem("Tools/Platformer3D/Build Wilderness Level")]
    public static void BuildFromMenu()
    {
        batchMode = false;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        bool ok = RunBuild();
        EditorUtility.DisplayDialog("Wilderness Level",
            ok ? "Build finished. All checks passed (see the Console)." : "Build finished with FAILED checks or errors (see the Console).", "OK");
    }

    public static void BuildFromBatch()
    {
        batchMode = true;
        bool ok = false;
        try
        {
            ok = RunBuild();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "EXCEPTION " + e);
        }
        Debug.Log(Tag + (ok ? "RESULT OK" : "RESULT FAILED"));
        EditorApplication.Exit(ok ? 0 : 1);
    }

    // =====================================================================================================
    // Orchestration
    // =====================================================================================================

    private static bool RunBuild()
    {
        Results.Clear();
        Mats.Clear();
        Meshes.Clear();
        collidables.Clear();
        bushCircles.Clear();
        meshRadii.Clear();
        lanes1.Clear();
        zoneObjects.Clear();
        surfaceObjects.Clear();
        anchorObjects.Clear();
        deckObjects.Clear();
        failCount = 0;
        errorCount = 0;
        nTrees = nRocks = nBushes = nTufts = nFlowers = nPebbles = 0;
        rng = new System.Random(Seed);
        bool savedRunInBackground = PlayerSettings.runInBackground;

        try
        {
            Log("Build v2 started (seed " + Seed + ")");
            LinkPrevExits();
            InitRoute();
            LogMovedObjects();

            EnsureFolder(MatDir);
            EnsureFolder(TexDir);
            EnsureFolder(MeshDir);

            // Heights first: slots, hazards and anchors need the ground height.
            GenerateHeights();
            ComputeZoneGeometry();
            CarveZones();
            foreach (HazDef h in Hazards) if (h.Name == "WS_Spike") h.GroundOverride = ZoneByName("WS").BankY; // plate sits on the island
            foreach (SlotDef s in Slots) s.GroundY = HeightAt(s.Pos.x, s.Pos.y);
            foreach (HazDef h in Hazards) h.GroundY = float.IsNaN(h.GroundOverride) ? HeightAt(h.Pos.x, h.Pos.y) : h.GroundOverride;
            foreach (AnchorDef a in Anchors) a.GroundY = HeightAt(a.Pos.x, a.Pos.y);

            CreateMeshAssets();
            CreateMaterialAssets();
            TerrainLayer[] layers = CreateTerrainLayers();

            Scene scene = PrepareScene();
            if (!scene.IsValid()) { Error("could not open the Wilderness scene"); return false; }

            GameObject level = new GameObject("Level");
            Transform levelT = level.transform;
            levelRoot = levelT;

            BuildTerrain(levelT, layers);
            Transform env = NewGO("Environment", levelT).transform;
            BuildAreaMarkers(levelT);
            BuildWaterAndPits(levelT);
            BuildCrossings(levelT);
            BuildAnchors(levelT);
            BuildFallZones(levelT);
            BuildHazards(levelT);
            BuildBridgeRockfalls(levelT);
            BuildEnemySpawns(levelT);
            BuildRests(levelT);
            BuildLevelEnd(levelT);
            BuildScreenFader(levelT);
            BuildDressing(env);
            PositionPlayerAndCamera();
            ApplyFog();

            Physics.SyncTransforms();
            Validate(level);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            ConfigureBuildSettingsAndTitle(scene);
            LogSummary();
        }
        finally
        {
            if (PlayerSettings.runInBackground != savedRunInBackground)
            {
                PlayerSettings.runInBackground = savedRunInBackground;
                Log("restored PlayerSettings.runInBackground = " + savedRunInBackground);
            }
        }

        Log("Check table:");
        foreach (string r in Results) Log("  " + r);
        Log("fails: " + failCount + ", errors: " + errorCount);
        return failCount == 0 && errorCount == 0;
    }

    private static void LogMovedObjects()
    {
        foreach (SlotDef s in Slots)
            if ((s.Pos - s.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + s.Name + " (" + s.Spec.x.ToString("F1") + "," + s.Spec.y.ToString("F1") + ") -> (" + s.Pos.x.ToString("F1") + "," + s.Pos.y.ToString("F1") +
                    ")  carried over from the v1 build fixes (hazard clearance, V9 / V6)");
        foreach (HazDef h in Hazards)
            if ((h.Pos - h.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + h.Name + " (" + h.Spec.x.ToString("F1") + "," + h.Spec.y.ToString("F1") + ") -> (" + h.Pos.x.ToString("F1") + "," + h.Pos.y.ToString("F1") +
                    ")  carried over from the v1 build fixes (hazard spacing, V9)");
        foreach (AnchorDef a in Anchors)
            if ((a.Pos - a.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + a.Name + " (" + a.Spec.x.ToString("F1") + "," + a.Spec.y.ToString("F1") + ") -> (" + a.Pos.x.ToString("F1") + "," + a.Pos.y.ToString("F1") +
                    ")  N2: anchor at most 14 m from the zone trigger (spec position is 17 m from the KI lake)");
        foreach (PickupDef p in Pickups)
            if ((p.Pos - p.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + p.Name + " (" + p.Spec.x.ToString("F1") + "," + p.Spec.y.ToString("F1") + ") -> (" + p.Pos.x.ToString("F1") + "," + p.Pos.y.ToString("F1") +
                    ")  rests need no hazard within 8 m (spec position is 3.6 m from the sweeper hub)");
        Log("Check definitions: V9 spawn clearance = distance(hazard centre, spawn) - hazard footprint radius >= 5 m; footprint radius = 2.12 (spike), " +
            "zone radius (rock zone, strike centres; impact adds 1.8), arm + 0.25 (sweeper). Hazard-to-hazard = edge-to-edge >= 4 m (gate patches of one gate excepted). " +
            "Hazard-to-entrance = edge-to-point >= 8 m. V6 spacing = centre-to-centre. N1 gap = open run along a lane measured with 0.02 m rays (spec: 0.1 m).");
        Log("NOTE terrain height size is 36 m (spec 24 m): floors up to 12 m + 10 m cliff + hills + 6 m edge rise would clip at 24 m.");
        Log("NOTE S1 gap 1.27 m (spec 1.2), S2 gap 1.89 m (spec 1.9), P1 1.50 m, P2 1.72 m (spec 1.9): gaps are quantised to the 0.215 m heightmap grid; the rim ramp can add about 0.04 m.");
        Log("mode: " + (batchMode ? "batch" : "editor menu"));
    }
    // =====================================================================================================
    // Small helpers
    // =====================================================================================================

    private static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static Color Hex(string hex)
    {
        if (!ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out Color c)) c = Color.magenta;
        return c;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

    private static float Hash01(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFFu) / (float)0x1000000;
        }
    }

    private static float Dist(Vector2 a, Vector2 b) { return Vector2.Distance(a, b); }

    // Distance from point p to segment a-b.
    private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len2 = ab.sqrMagnitude;
        float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
        return Vector2.Distance(p, a + ab * t);
    }

    // =====================================================================================================
    // Route math
    // =====================================================================================================

    private struct NarrowInterval
    {
        public float S0, S1, Half, Cliff;
    }

    private static readonly List<NarrowInterval> narrow = new List<NarrowInterval>();

    private static float RouteLength { get { return routeS[routeS.Length - 1]; } }

    private static void InitRoute()
    {
        routeS = new float[Route.Length];
        for (int i = 1; i < Route.Length; i++) routeS[i] = routeS[i - 1] + Vector2.Distance(Route[i - 1], Route[i]);
        float length = RouteLength;

        // Arc position of every on-route zone.
        foreach (ZoneDef z in Zones)
        {
            if (z.Ellipse) continue;
            RouteQuery((z.X0 + z.X1) * 0.5f, z.Row, out float sMid);
            z.SMid = sMid;
        }

        // Flat intervals: 20 m either side of every fall zone and the whole route part inside each arena.
        var flats = new List<Vector2>();
        foreach (ZoneDef z in Zones)
        {
            if (z.Ellipse) continue;
            float half = (z.X1 - z.X0) * 0.5f;
            flats.Add(new Vector2(z.SMid - half - 20f, z.SMid + half + 20f));
        }
        foreach (Area a in Areas)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (float s = 0f; s <= length; s += 0.5f)
            {
                Vector2 p = RoutePoint(s, out Vector2 _);
                if (Vector2.Distance(p, a.C) > a.R + 4f) continue;
                lo = Mathf.Min(lo, s);
                hi = Mathf.Max(hi, s);
            }
            if (hi >= lo) flats.Add(new Vector2(lo - 2f, hi + 2f));
        }
        for (int i = 0; i < flats.Count; i++) flats[i] = new Vector2(Mathf.Max(0f, flats[i].x), Mathf.Min(length, flats[i].y));
        flats.Sort((a, b) => a.x.CompareTo(b.x));
        var merged = new List<Vector2>();
        foreach (Vector2 f in flats)
        {
            if (merged.Count > 0 && f.x <= merged[merged.Count - 1].y)
                merged[merged.Count - 1] = new Vector2(merged[merged.Count - 1].x, Mathf.Max(merged[merged.Count - 1].y, f.y));
            else merged.Add(f);
        }
        if (merged[0].x > 0.01f) merged.Insert(0, new Vector2(0f, 0f));
        if (merged[merged.Count - 1].y < length - 0.01f) merged.Add(new Vector2(length, length));

        // Floor height 6 -> 12 by arc length: every flat interval has one height, the rest is split by length.
        float gapTotal = 0f;
        for (int i = 1; i < merged.Count; i++) gapTotal += merged[i].x - merged[i - 1].y;
        var aS = new List<float>();
        var aY = new List<float>();
        float y = 6f;
        for (int i = 0; i < merged.Count; i++)
        {
            if (i > 0) y += 6f * (merged[i].x - merged[i - 1].y) / Mathf.Max(1f, gapTotal);
            aS.Add(merged[i].x); aY.Add(y);
            if (merged[i].y > merged[i].x + 1e-3f) { aS.Add(merged[i].y); aY.Add(y); }
        }
        anchorS = aS.ToArray();
        anchorY = aY.ToArray();
        Log("route length " + length.ToString("F0") + " m, " + merged.Count + " flat intervals, floor " + anchorY[0].ToString("F2") + " -> " + anchorY[anchorY.Length - 1].ToString("F2"));

        foreach (Area a in Areas)
        {
            RouteQuery(a.C.x, a.C.y, out float s);
            a.Y = ProfileAtS(s);
        }

        // Narrow corridor (flat banks, steep walls) around every water and pit zone, and the spike gorge.
        narrow.Clear();
        foreach (ZoneDef z in Zones)
        {
            if (z.Ellipse) continue;
            float half = (z.X1 - z.X0) * 0.5f + 3f;
            narrow.Add(new NarrowInterval { S0 = z.SMid - half, S1 = z.SMid + half, Half = NarrowHalf, Cliff = NarrowCliff });
        }
        RouteQuery(56f, 55f, out float g0);
        RouteQuery(30f, 55f, out float g1);
        narrow.Add(new NarrowInterval { S0 = Mathf.Min(g0, g1), S1 = Mathf.Max(g0, g1), Half = GorgeHalf, Cliff = GorgeCliff });
    }

    // Floor height along the route: smoothstep between the neighbouring anchors (flat between equal anchors).
    private static float ProfileAtS(float s)
    {
        if (s <= anchorS[0]) return anchorY[0];
        for (int k = 0; k < anchorS.Length - 1; k++)
        {
            if (s > anchorS[k + 1]) continue;
            float t = (s - anchorS[k]) / Mathf.Max(1e-4f, anchorS[k + 1] - anchorS[k]);
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(anchorY[k], anchorY[k + 1], t);
        }
        return anchorY[anchorY.Length - 1];
    }

    // Corridor half width (playable mask) and cliff width at arc length s: 9 m / 8 m normally, narrower near zones.
    private static void NarrowParams(float s, out float half, out float cliff)
    {
        half = 9f;
        cliff = 8f;
        foreach (NarrowInterval n in narrow)
        {
            float d = s < n.S0 ? n.S0 - s : (s > n.S1 ? s - n.S1 : 0f);
            float w = 1f - Smooth(0f, 6f, d);
            float h = Mathf.Lerp(9f, n.Half, w);
            if (h < half)
            {
                half = h;
                cliff = Mathf.Lerp(8f, n.Cliff, w);
            }
        }
    }

    // Distance from (x, z) to the route polyline and the arc length of the nearest point.
    private static float RouteQuery(float x, float z, out float s)
    {
        float best = float.MaxValue;
        s = 0f;
        for (int i = 0; i < Route.Length - 1; i++)
        {
            Vector2 a = Route[i];
            Vector2 b = Route[i + 1];
            float abx = b.x - a.x, abz = b.y - a.y;
            float len2 = abx * abx + abz * abz;
            float t = Mathf.Clamp01(((x - a.x) * abx + (z - a.y) * abz) / len2);
            float px = a.x + abx * t, pz = a.y + abz * t;
            float d = Mathf.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
            if (d < best)
            {
                best = d;
                s = routeS[i] + t * Mathf.Sqrt(len2);
            }
        }
        return best;
    }

    private static float RouteDist(float x, float z)
    {
        return RouteQuery(x, z, out float _);
    }

    // Point and unit direction on the route at arc length s.
    private static Vector2 RoutePoint(float s, out Vector2 dir)
    {
        s = Mathf.Clamp(s, 0f, RouteLength);
        for (int i = 0; i < Route.Length - 1; i++)
        {
            if (s > routeS[i + 1] && i < Route.Length - 2) continue;
            float len = routeS[i + 1] - routeS[i];
            float t = len < 1e-4f ? 0f : (s - routeS[i]) / len;
            dir = (Route[i + 1] - Route[i]).normalized;
            return Vector2.Lerp(Route[i], Route[i + 1], t);
        }
        dir = Vector2.up;
        return Route[Route.Length - 1];
    }

    // Route direction (unit) at the point of the route nearest to p.
    private static Vector2 RouteDirAt(Vector2 p)
    {
        RouteQuery(p.x, p.y, out float s);
        RoutePoint(s, out Vector2 dir);
        return dir;
    }

    private static float RouteArc(Vector2 p)
    {
        RouteQuery(p.x, p.y, out float s);
        return s;
    }

    // Playable corridor half width at the route point nearest to (x, z).
    private static float CorridorHalfAt(float x, float z)
    {
        RouteQuery(x, z, out float s);
        NarrowParams(s, out float half, out float _);
        return half;
    }

    // Distance to the playable mask: arena radius + 4 m, corridor half width. Negative = inside.
    private static float MaskDistance(float x, float z)
    {
        float dR = RouteQuery(x, z, out float s);
        NarrowParams(s, out float half, out float _);
        float d = dR - half;
        foreach (Area a in Areas)
            d = Mathf.Min(d, Vector2.Distance(new Vector2(x, z), a.C) - (a.R + 4f));
        return d;
    }

    // =====================================================================================================
    // Height field
    // =====================================================================================================

    private static void GenerateHeights()
    {
        heights = new float[HeightRes, HeightRes];
        var r = new System.Random(Seed);
        float o1x = (float)r.NextDouble() * 1000f, o1z = (float)r.NextDouble() * 1000f;
        float o2x = (float)r.NextDouble() * 1000f, o2z = (float)r.NextDouble() * 1000f;
        float o3x = (float)r.NextDouble() * 1000f, o3z = (float)r.NextDouble() * 1000f;

        for (int iz = 0; iz < HeightRes; iz++)
        {
            float z = TerrainOrigin.z + iz * CellZ;
            for (int ix = 0; ix < HeightRes; ix++)
            {
                float x = TerrainOrigin.x + ix * CellX;
                heights[iz, ix] = ComputeHeight(x, z, o1x, o1z, o2x, o2z, o3x, o3z);
            }
        }
    }

    private static float ComputeHeight(float x, float z, float o1x, float o1z, float o2x, float o2z, float o3x, float o3z)
    {
        float dR = RouteQuery(x, z, out float s);
        float baseY = ProfileAtS(s);
        NarrowParams(s, out float half, out float cliffW);

        float wArena = 0f;
        float arenaY = baseY;
        float flatDist = Mathf.Max(0f, dR - 3f);   // distance beyond the flat core of the route
        float arenaMask = float.MaxValue;           // distance beyond the nearest arena mask
        var p = new Vector2(x, z);
        foreach (Area a in Areas)
        {
            float dc = Vector2.Distance(p, a.C);
            float w = 1f - Smooth(0.85f * a.R, a.R + 4f, dc);
            if (w > wArena) { wArena = w; arenaY = a.Y; }
            flatDist = Mathf.Min(flatDist, Mathf.Max(0f, dc - 0.85f * a.R));
            arenaMask = Mathf.Min(arenaMask, dc - (a.R + 4f));
        }

        // Rolling hills fade out towards the flat cores so the blend zones stay gentle.
        float amp = 2.5f * Smooth(0f, 12f, flatDist);
        float n = 0.6f * (2f * Mathf.PerlinNoise(x / 25f + o1x, z / 25f + o1z) - 1f)
                + 0.4f * (2f * Mathf.PerlinNoise(x / 45f + o2x, z / 45f + o2z) - 1f);
        float h = baseY + amp * n;
        h = Mathf.Lerp(h, arenaY, wArena);
        h += 0.04f * (2f * Mathf.PerlinNoise(x / 6f + o3x, z / 6f + o3z) - 1f);   // micro noise

        // Border cliffs: the union of the playable masks is walkable, everything else rises 10 m (not climbable).
        float cliffRoute = 10f * Smooth(0f, cliffW, dR - half);
        float cliffArena = 10f * Smooth(0f, 8f, arenaMask);
        h += Mathf.Min(cliffRoute, cliffArena);

        float edge = Mathf.Min(Mathf.Min(x - TerrainOrigin.x, TerrainOrigin.x + TerrainSize.x - x),
                               Mathf.Min(z - TerrainOrigin.z, TerrainOrigin.z + TerrainSize.z - z));
        h += 6f * (1f - Smooth(0f, 12f, edge));
        return h;
    }

    // Quantised zone geometry (sample / cell indices), trigger footprints and bank heights.
    private static void ComputeZoneGeometry()
    {
        float ox = TerrainOrigin.x, oz = TerrainOrigin.z;
        foreach (ZoneDef z in Zones)
        {
            if (z.Ellipse)
            {
                z.BankY = AreaByKey("KI").Y;
                z.XMin = z.EC.x - z.ERx - 0.4f; z.XMax = z.EC.x + z.ERx + 0.4f;
                z.ZMin = z.EC.y - z.ERz - 0.4f; z.ZMax = z.EC.y + z.ERz + 0.4f;
                z.HoleX0 = z.EC.x - z.ERx; z.HoleX1 = z.EC.x + z.ERx;
                z.IxA = Mathf.FloorToInt((z.XMin - ox) / CellX); z.IxB = Mathf.CeilToInt((z.XMax - ox) / CellX);
                z.IzA = Mathf.FloorToInt((z.ZMin - oz) / CellZ); z.IzB = Mathf.CeilToInt((z.ZMax - oz) / CellZ);
                continue;
            }
            z.BankY = ProfileAtS(z.SMid);
            float zHalf = NarrowHalf + ZoneZPad;
            z.IzA = Mathf.CeilToInt((z.Row - zHalf - oz) / CellZ);
            z.IzB = Mathf.FloorToInt((z.Row + zHalf - oz) / CellZ);
            float xc = (z.X0 + z.X1) * 0.5f;
            if (z.Kind == ZKind.Water)
            {
                if (z.Cells > 0)
                {
                    z.IxA = Mathf.RoundToInt((xc - ox) / CellX - (z.Cells - 1) * 0.5f);
                    z.IxB = z.IxA + z.Cells - 1;
                }
                else
                {
                    z.IxA = Mathf.CeilToInt((z.X0 - ox) / CellX);
                    z.IxB = Mathf.FloorToInt((z.X1 - ox) / CellX);
                }
                z.HoleX0 = ox + z.IxA * CellX;
                z.HoleX1 = ox + z.IxB * CellX;
                z.XMin = z.HoleX0 - 0.2f; z.XMax = z.HoleX1 + 0.2f;
                z.ZMin = oz + z.IzA * CellZ - 0.3f; z.ZMax = oz + z.IzB * CellZ + 0.3f;
            }
            else
            {
                if (z.Cells > 0)
                {
                    z.IxA = Mathf.RoundToInt((xc - ox) / CellX - z.Cells * 0.5f);
                    z.IxB = z.IxA + z.Cells - 1;
                }
                else
                {
                    z.IxA = Mathf.FloorToInt((z.X0 - ox) / CellX);
                    z.IxB = Mathf.CeilToInt((z.X1 - ox) / CellX) - 1;
                }
                z.HoleX0 = ox + z.IxA * CellX;
                z.HoleX1 = ox + (z.IxB + 1) * CellX;
                z.XMin = z.HoleX0 - 0.3f; z.XMax = z.HoleX1 + 0.3f;
                z.ZMin = oz + z.IzA * CellZ - 0.3f; z.ZMax = oz + (z.IzB + 1) * CellZ + 0.3f;
            }
        }
    }

    // Carves the water basins into the height field, cuts the pit holes and records the basin mask.
    private static void CarveZones()
    {
        holes = new bool[HeightRes - 1, HeightRes - 1];
        for (int iz = 0; iz < HeightRes - 1; iz++)
            for (int ix = 0; ix < HeightRes - 1; ix++) holes[iz, ix] = true;
        basinMask = new bool[HeightRes, HeightRes];

        foreach (ZoneDef z in Zones)
        {
            if (z.Ellipse)
            {
                float floor = z.BankY - BasinDepth;
                for (int iz = Mathf.Max(0, z.IzA); iz <= Mathf.Min(HeightRes - 1, z.IzB); iz++)
                {
                    float wz = TerrainOrigin.z + iz * CellZ;
                    for (int ix = Mathf.Max(0, z.IxA); ix <= Mathf.Min(HeightRes - 1, z.IxB); ix++)
                    {
                        float wx = TerrainOrigin.x + ix * CellX;
                        float ex = (wx - z.EC.x) / z.ERx, ez = (wz - z.EC.y) / z.ERz;
                        float r = Mathf.Sqrt(ex * ex + ez * ez);
                        if (r >= 1f) continue;
                        float dIn = (1f - r) * Mathf.Min(z.ERx, z.ERz);
                        float f = Smooth(0f, 0.9f, dIn);
                        heights[iz, ix] = Mathf.Lerp(heights[iz, ix], floor, f);
                        if (f > 0.2f) basinMask[iz, ix] = true;
                    }
                }
            }
            else if (z.Kind == ZKind.Water)
            {
                float floor = z.BankY - BasinDepth;
                for (int iz = z.IzA; iz <= z.IzB; iz++)
                    for (int ix = z.IxA; ix <= z.IxB; ix++)
                    {
                        heights[iz, ix] = floor;
                        basinMask[iz, ix] = true;
                    }
            }
            else
            {
                for (int iz = z.IzA; iz <= z.IzB; iz++)
                    for (int ix = z.IxA; ix <= z.IxB; ix++) holes[iz, ix] = false;
            }
        }
    }

    // True when (x, z) lies over a hole cell.
    private static bool HoleAt(float x, float z)
    {
        int ix = Mathf.FloorToInt((x - TerrainOrigin.x) / CellX);
        int iz = Mathf.FloorToInt((z - TerrainOrigin.z) / CellZ);
        if (ix < 0 || iz < 0 || ix >= HeightRes - 1 || iz >= HeightRes - 1) return false;
        return !holes[iz, ix];
    }

    // True when (x, z) is inside a fall zone footprint (trigger box in XZ), grown by pad metres.
    private static bool InZoneFootprint(float x, float z, float pad, bool includeOffRoute = true)
    {
        foreach (ZoneDef zn in Zones)
        {
            if (!includeOffRoute && !zn.OnRoute) continue;
            if (x >= zn.XMin - pad && x <= zn.XMax + pad && z >= zn.ZMin - pad && z <= zn.ZMax + pad) return true;
        }
        return false;
    }

    // Distance in XZ from a point to the rectangle of a zone footprint (0 inside).
    private static float DistToZoneBox(float x, float z, ZoneDef zn)
    {
        float dx = Mathf.Max(Mathf.Max(zn.XMin - x, 0f), x - zn.XMax);
        float dz = Mathf.Max(Mathf.Max(zn.ZMin - z, 0f), z - zn.ZMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // Bilinear height lookup in the generated field (world metres).
    private static float HeightAt(float x, float z)
    {
        float fx = Mathf.Clamp((x - TerrainOrigin.x) / TerrainSize.x * (HeightRes - 1), 0f, HeightRes - 1.001f);
        float fz = Mathf.Clamp((z - TerrainOrigin.z) / TerrainSize.z * (HeightRes - 1), 0f, HeightRes - 1.001f);
        int x0 = (int)fx, z0 = (int)fz;
        float tx = fx - x0, tz = fz - z0;
        float a = Mathf.Lerp(heights[z0, x0], heights[z0, x0 + 1], tx);
        float b = Mathf.Lerp(heights[z0 + 1, x0], heights[z0 + 1, x0 + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    private static float SlopeDeg(float x, float z)
    {
        const float e = 0.6f;
        float gx = (HeightAt(x + e, z) - HeightAt(x - e, z)) / (2f * e);
        float gz = (HeightAt(x, z + e) - HeightAt(x, z - e)) / (2f * e);
        return Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
    }
    // =====================================================================================================
    // Procedural mesh toolkit (flat-shaded low poly)
    // =====================================================================================================

    // Indexed primitive; flat shading splits it into per-triangle vertices when it is added to a MeshData.
    private sealed class Prim
    {
        public Vector3[] V;
        public int[] T;
        public Vector3 Inside; // a point inside (or below, for planar shapes) used to orient triangles outwards
    }

    private sealed class MeshData
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<List<int>> Sub = new List<List<int>>();

        public MeshData(int submeshes)
        {
            for (int i = 0; i < submeshes; i++) Sub.Add(new List<int>());
        }

        public int TriangleCount
        {
            get
            {
                int c = 0;
                foreach (List<int> s in Sub) c += s.Count / 3;
                return c;
            }
        }

        public void AddTri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            UV.Add(new Vector2(0f, 0f)); UV.Add(new Vector2(1f, 0f)); UV.Add(new Vector2(0.5f, 1f));
            Sub[sub].Add(i); Sub[sub].Add(i + 1); Sub[sub].Add(i + 2);
        }

        // Adds a primitive transformed by m. Triangles are oriented away from the primitive's inside point.
        public void AddPrim(Prim p, Matrix4x4 m, int sub)
        {
            Vector3 centre = m.MultiplyPoint3x4(p.Inside);
            for (int t = 0; t < p.T.Length; t += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(p.V[p.T[t]]);
                Vector3 b = m.MultiplyPoint3x4(p.V[p.T[t + 1]]);
                Vector3 c = m.MultiplyPoint3x4(p.V[p.T[t + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) continue;
                n.Normalize();
                if (Vector3.Dot(n, (a + b + c) / 3f - centre) < 0f) { Vector3 tmp = b; b = c; c = tmp; n = -n; }
                AddTri(sub, a, b, c, n);
            }
        }

        // Double-sided triangle with an explicit normal (grass blades).
        public void AddBlade(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            AddTri(sub, a, b, c, n);
            AddTri(sub, a, c, b, n);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            mesh.SetUVs(0, UV);
            mesh.subMeshCount = Sub.Count;
            for (int i = 0; i < Sub.Count; i++) mesh.SetTriangles(Sub[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static Prim MakeCylinder(int sides, float radius, float height)
    {
        var v = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            v.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));          // bottom ring 0..sides-1
        }
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            v.Add(new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius));      // top ring sides..2*sides-1
        }
        int cb = v.Count; v.Add(new Vector3(0f, 0f, 0f));
        int ct = v.Count; v.Add(new Vector3(0f, height, 0f));
        var t = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            t.AddRange(new[] { i, sides + i, sides + j, i, sides + j, j });
            t.AddRange(new[] { cb, j, i });
            t.AddRange(new[] { ct, sides + i, sides + j });
        }
        return new Prim { V = v.ToArray(), T = t.ToArray(), Inside = new Vector3(0f, height * 0.5f, 0f) };
    }

    private static Prim MakeCone(int sides, float radius, float height, bool cap)
    {
        var v = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            v.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
        int apex = v.Count; v.Add(new Vector3(0f, height, 0f));
        int cb = v.Count; v.Add(Vector3.zero);
        var t = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            t.AddRange(new[] { i, apex, j });
            if (cap) t.AddRange(new[] { cb, j, i });
        }
        return new Prim { V = v.ToArray(), T = t.ToArray(), Inside = new Vector3(0f, height * 0.25f, 0f) };
    }

    private static Prim MakeIco(int subdivisions, float jitter, int jitterSeed)
    {
        float tt = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new List<Vector3>
        {
            new Vector3(-1, tt, 0), new Vector3(1, tt, 0), new Vector3(-1, -tt, 0), new Vector3(1, -tt, 0),
            new Vector3(0, -1, tt), new Vector3(0, 1, tt), new Vector3(0, -1, -tt), new Vector3(0, 1, -tt),
            new Vector3(tt, 0, -1), new Vector3(tt, 0, 1), new Vector3(-tt, 0, -1), new Vector3(-tt, 0, 1),
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        var f = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < subdivisions; s++)
        {
            var cache = new Dictionary<long, int>();
            var nf = new List<int>();
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Midpoint(v, cache, a, b), bc = Midpoint(v, cache, b, c), ca = Midpoint(v, cache, c, a);
                nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            f = nf;
        }
        if (jitter > 0f)
        {
            // Deterministic radial jitter from the vertex position, so shared vertices stay shared.
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                int hx = Mathf.RoundToInt(p.x * 1000f), hy = Mathf.RoundToInt(p.y * 1000f) + Mathf.RoundToInt(p.z * 777f);
                float k = 1f + (Hash01(hx, hy, jitterSeed) * 2f - 1f) * jitter;
                v[i] = p * k;
            }
        }
        return new Prim { V = v.ToArray(), T = f.ToArray(), Inside = Vector3.zero };
    }

    private static int Midpoint(List<Vector3> v, Dictionary<long, int> cache, int a, int b)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (cache.TryGetValue(key, out int idx)) return idx;
        v.Add(((v[a] + v[b]) * 0.5f).normalized);
        idx = v.Count - 1;
        cache[key] = idx;
        return idx;
    }

    private static Prim MakeCube()
    {
        var v = new Vector3[8];
        for (int i = 0; i < 8; i++)
            v[i] = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
        int[] t =
        {
            0, 2, 3, 0, 3, 1,  4, 5, 7, 4, 7, 6,
            0, 1, 5, 0, 5, 4,  2, 6, 7, 2, 7, 3,
            0, 4, 6, 0, 6, 2,  1, 3, 7, 1, 7, 5,
        };
        return new Prim { V = v, T = t, Inside = Vector3.zero };
    }

    private static Prim MakeOctahedron()
    {
        var v = new[]
        {
            new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0),
            new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
        };
        int[] t = { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3 };
        return new Prim { V = v, T = t, Inside = Vector3.zero };
    }

    // Flat disc (outer radius 1) in the XZ plane facing up. inner > 0 makes a ring.
    private static Prim MakeDisc(int segments, float inner)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        if (inner <= 0f)
        {
            v.Add(Vector3.zero);
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            }
            for (int i = 0; i < segments; i++) t.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % segments });
        }
        else
        {
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                v.Add(new Vector3(Mathf.Cos(a) * inner, 0f, Mathf.Sin(a) * inner));
            }
            for (int i = 0; i < segments; i++)
            {
                int o0 = i * 2, i0 = i * 2 + 1, o1 = ((i + 1) % segments) * 2, i1 = ((i + 1) % segments) * 2 + 1;
                t.AddRange(new[] { o0, i0, o1, o1, i0, i1 });
            }
        }
        return new Prim { V = v.ToArray(), T = t.ToArray(), Inside = new Vector3(0f, -1f, 0f) };
    }

    private static Matrix4x4 TRS(Vector3 pos, Vector3 scale)
    {
        return Matrix4x4.TRS(pos, Quaternion.identity, scale);
    }

    private static Matrix4x4 TRS(Vector3 pos, Quaternion rot, Vector3 scale)
    {
        return Matrix4x4.TRS(pos, rot, scale);
    }

    // ---- saved mesh assets ----

    private static Mesh SaveMesh(Mesh mesh)
    {
        string path = MeshDir + "/" + mesh.name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        Mesh result;
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            result = mesh;
        }
        else
        {
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            result = existing;
        }
        EditorUtility.SetDirty(result);
        Meshes[result.name] = result;
        return result;
    }

    private static Mesh SaveSimple(string name, Prim prim, Matrix4x4 m)
    {
        var md = new MeshData(1);
        md.AddPrim(prim, m, 0);
        return SaveMesh(md.ToMesh(name));
    }

    private static readonly Dictionary<string, int> meshTriCounts = new Dictionary<string, int>();

    private static void CreateMeshAssets()
    {
        meshTriCounts.Clear();
        Prim cyl8 = MakeCylinder(8, 0.5f, 1f);       // diameter 1, height 1, base at y 0
        Prim cone8 = MakeCone(8, 1f, 1f, true);      // radius 1, height 1, base at y 0
        Prim ico1 = MakeIco(1, 0f, 0);               // 80 triangles, radius 1
        Prim ico0 = MakeIco(0, 0.12f, 91);           // 20 triangles (bush lumps)
        Prim cube = MakeCube();
        Prim octa = MakeOctahedron();

        SaveSimple("LowPolyCylinder", cyl8, Matrix4x4.identity);
        SaveSimple("LowPolyCone", cone8, Matrix4x4.identity);
        SaveSimple("LowPolySphere", ico1, Matrix4x4.identity);
        SaveSimple("LowPolyCube", cube, Matrix4x4.identity);
        SaveSimple("DiscFlat", MakeDisc(32, 0f), Matrix4x4.identity);
        SaveSimple("RingFlat", MakeDisc(32, 0.86f), Matrix4x4.identity);

        // Rocks: jittered icospheres, three variants (convex colliders use these meshes directly).
        for (int i = 0; i < 3; i++)
            SaveSimple("LowPolyRock_" + (char)('A' + i), MakeIco(1, 0.16f, 11 + i * 17), Matrix4x4.identity);

        // Pine: submesh 0 trunk, submesh 1 foliage.
        {
            var md = new MeshData(2);
            md.AddPrim(cyl8, TRS(Vector3.zero, new Vector3(0.4f, 2.2f, 0.4f)), 0);
            md.AddPrim(cone8, TRS(new Vector3(0f, 2.2f, 0f), new Vector3(1.6f, 1.8f, 1.6f)), 1);
            md.AddPrim(cone8, TRS(new Vector3(0f, 3.4f, 0f), new Vector3(1.2f, 1.6f, 1.2f)), 1);
            md.AddPrim(cone8, TRS(new Vector3(0f, 4.5f, 0f), new Vector3(0.8f, 1.4f, 0.8f)), 1);
            SaveMesh(md.ToMesh("Tree_Pine"));
        }
        // Round tree: submesh 0 trunk, submesh 1 crowns.
        {
            var md = new MeshData(2);
            md.AddPrim(cyl8, TRS(Vector3.zero, new Vector3(0.45f, 2.0f, 0.45f)), 0);
            md.AddPrim(ico1, TRS(new Vector3(0f, 3.2f, 0f), Vector3.one * 1.7f), 1);
            md.AddPrim(ico1, TRS(new Vector3(0.9f, 2.8f, 0.5f), Vector3.one * 1.2f), 1);
            md.AddPrim(ico1, TRS(new Vector3(-0.9f, 2.8f, -0.5f), Vector3.one * 1.2f), 1);
            md.AddPrim(ico1, TRS(new Vector3(0f, 4.2f, 0.4f), Vector3.one * 1.0f), 1);
            SaveMesh(md.ToMesh("Tree_Round"));
        }
        // Bushes: 3-4 lumps in a 1.2 m cluster, three deterministic variants.
        for (int v = 0; v < 3; v++)
        {
            var md = new MeshData(1);
            var r = new System.Random(500 + v * 31);
            int lumps = 3 + (v % 2);
            for (int i = 0; i < lumps; i++)
            {
                float radius = 0.5f + (float)r.NextDouble() * 0.3f;
                float a = (float)r.NextDouble() * Mathf.PI * 2f;
                float d = (float)r.NextDouble() * 0.45f;
                Vector3 c = new Vector3(Mathf.Cos(a) * d, radius * 0.7f, Mathf.Sin(a) * d);
                md.AddPrim(ico0, TRS(c, new Vector3(radius, radius * 0.85f, radius)), 0);
            }
            SaveMesh(md.ToMesh("Bush_" + (char)('A' + v)));
        }
        // Grass tuft: three crossed blades, double sided, normals up so it shades like the ground.
        {
            var md = new MeshData(1);
            for (int i = 0; i < 3; i++)
            {
                float yaw = i * 60f * Mathf.Deg2Rad;
                Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 lean = new Vector3(-right.z, 0f, right.x) * 0.06f;
                Vector3 a = -right * 0.07f, b = right * 0.07f, c = new Vector3(0f, 0.42f, 0f) + lean;
                md.AddBlade(0, a, b, c, Vector3.up);
            }
            SaveMesh(md.ToMesh("GrassTuft"));
        }
        // Spike hazard meshes.
        {
            Prim spike = MakeCone(6, 0.12f, 0.7f, false);
            SaveSimple("SpikeCone", spike, Matrix4x4.identity);
            var md = new MeshData(1);
            for (int ix = 0; ix < 5; ix++)
                for (int iz = 0; iz < 5; iz++)
                    md.AddPrim(spike, TRS(new Vector3((ix - 2) * 0.6f, 0f, (iz - 2) * 0.6f), Vector3.one), 0);
            SaveMesh(md.ToMesh("SpikeField"));
        }
        // Water surface: 4 x 4 subdivided plane (unit square, facing up).
        {
            var md = new MeshData(1);
            const int N = 4;
            for (int ix = 0; ix < N; ix++)
                for (int iz = 0; iz < N; iz++)
                {
                    float x0 = -0.5f + ix / (float)N, x1 = -0.5f + (ix + 1) / (float)N;
                    float z0 = -0.5f + iz / (float)N, z1 = -0.5f + (iz + 1) / (float)N;
                    int i = md.V.Count;
                    md.V.Add(new Vector3(x0, 0f, z0)); md.V.Add(new Vector3(x1, 0f, z0)); md.V.Add(new Vector3(x0, 0f, z1)); md.V.Add(new Vector3(x1, 0f, z1));
                    for (int k = 0; k < 4; k++) md.N.Add(Vector3.up);
                    md.UV.Add(new Vector2(x0 + 0.5f, z0 + 0.5f)); md.UV.Add(new Vector2(x1 + 0.5f, z0 + 0.5f));
                    md.UV.Add(new Vector2(x0 + 0.5f, z1 + 0.5f)); md.UV.Add(new Vector2(x1 + 0.5f, z1 + 0.5f));
                    md.Sub[0].AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
                }
            SaveMesh(md.ToMesh("WaterPlane"));
        }
        SaveSimple("LowPolyGem", octa, Matrix4x4.identity);
    }

    private static Mesh M(string name)
    {
        if (!Meshes.TryGetValue(name, out Mesh m)) { Error("missing generated mesh " + name); return null; }
        return m;
    }

    // ---- detail chunk bundle (one asset file holding every combined tuft/flower/pebble mesh) ----

    private static void BeginChunkBundle()
    {
        var main = AssetDatabase.LoadAssetAtPath<Mesh>(ChunkBundlePath);
        if (main == null)
        {
            main = new Mesh { name = "DetailChunks_Root" };
            AssetDatabase.CreateAsset(main, ChunkBundlePath);
        }
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ChunkBundlePath))
        {
            if (o == null || o == main) continue;
            AssetDatabase.RemoveObjectFromAsset(o);
            Object.DestroyImmediate(o, true);
        }
        chunkBundleMain = main;
    }

    private static Mesh AddChunkMesh(Mesh mesh)
    {
        AssetDatabase.AddObjectToAsset(mesh, chunkBundleMain);
        return mesh;
    }

    // =====================================================================================================
    // Materials and textures
    // =====================================================================================================

    private static Material LitMat(string name, string hex, float smoothness = 0.1f, float emission = 0f, bool emissionKeyword = false)
    {
        string path = MatDir + "/" + name + ".mat";
        Shader shader = Shader.Find(LitShader);
        if (shader == null) { Error("shader not found: " + LitShader); return null; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;

        Color c = Hex(hex);
        mat.SetColor("_BaseColor", c);
        mat.SetColor("_Color", c);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        if (emission > 0f || emissionKeyword)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission > 0f ? c.linear * emission : Color.black);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
        EditorUtility.SetDirty(mat);
        Mats[name] = mat;
        return mat;
    }

    // Transparent unlit material for the falling-rock marker.
    private static Material TransparentMat(string name, Color color)
    {
        string path = MatDir + "/" + name + ".mat";
        Shader shader = Shader.Find(UnlitShader);
        if (shader == null) { Error("shader not found: " + UnlitShader); return null; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetShaderPassEnabled("ShadowCaster", false);
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        Mats[name] = mat;
        return mat;
    }

    private static Material Mat(string name)
    {
        if (!Mats.TryGetValue(name, out Material m) || m == null) { Error("missing generated material " + name); return null; }
        return m;
    }

    private static void CreateMaterialAssets()
    {
        Texture2D ripple = MakeRippleTexture();
        Texture2D gradient = MakeGradientTexture();
        LitMat("WL_Trunk", "#7A5230");
        LitMat("WL_CrownA", "#3E8E4B");
        LitMat("WL_CrownB", "#5DAA55");
        LitMat("WL_Pine", "#2F6F4A");
        LitMat("WL_Bush", "#4C9A45");
        LitMat("WL_RockLight", "#9A9EA6");
        LitMat("WL_RockDark", "#6F737C");
        LitMat("WL_GrassTuft", "#7DBB4A");
        LitMat("WL_FlowerYellow", "#F2D04B");
        LitMat("WL_FlowerWhite", "#F4F1E6");
        LitMat("WL_FlowerPink", "#E87A9C");
        LitMat("WL_Wood", "#8A5E3B");
        LitMat("WL_HazardWarn", "#FF5A1F", 0.1f, 3f);
        LitMat("WL_Beacon", "#7FE8FF", 0.1f, 2.5f);
        // Hazards
        LitMat("WL_SpikePlate", "#3B3F46", 0.1f, 0f, true);   // emission keyword on (black), so the telegraph pulse shows
        LitMat("WL_Spike", "#D9DDE3", 0.3f);
        LitMat("WL_HazYellow", "#E8B923", 0.1f, 0.8f);
        LitMat("WL_HazDark", "#1F1F24", 0.1f, 0.8f, true);
        LitMat("WL_HazHub", "#2A2D33", 0.2f);
        LitMat("WL_HazPulse", "#E8B923", 0.1f, 1.0f);
        LitMat("WL_Boulder", "#8A6F5A", 0.1f);
        TransparentMat("WL_MarkerRing", new Color(1f, 0.231f, 0.122f, 0.35f));
        TransparentMat("WL_MarkerFill", new Color(1f, 0.231f, 0.122f, 0.45f));
        // v2: water, pits, anchors, pickups, lamp, plants
        Color water = Hex("#3FA7D6");
        water.a = 0.72f;
        TransparentLitMat("WL_Water", water, 0.9f, ripple);
        PitWallMat(gradient);
        LitMat("WL_Lamp", "#FFFFFF", 0.2f, 0f, true);
        LitMat("WL_AnchorRing", "#2A8F9A", 0.1f, 0f, true);
        LitMat("WL_Pickup", "#6CFFB0", 0.2f, 1.6f);
        LitMat("WL_Lily", "#5CB05A");
        LitMat("WL_Reed", "#6E9A3C");
        CreateSplashPrefab();
    }

    // Transparent URP/Lit material (water).
    private static Material TransparentLitMat(string name, Color color, float smoothness, Texture2D map)
    {
        string path = MatDir + "/" + name + ".mat";
        Shader shader = Shader.Find(LitShader);
        if (shader == null) { Error("shader not found: " + LitShader); return null; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;

        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        if (map != null) mat.SetTexture("_BaseMap", map);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetShaderPassEnabled("ShadowCaster", false);
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        Mats[name] = mat;
        return mat;
    }

    // Unlit, two-sided material for the pit walls: the gradient texture runs rim colour -> black.
    private static Material PitWallMat(Texture2D gradient)
    {
        const string name = "WL_PitWall";
        string path = MatDir + "/" + name + ".mat";
        Shader shader = Shader.Find(UnlitShader);
        if (shader == null) { Error("shader not found: " + UnlitShader); return null; }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else mat.shader = shader;
        mat.SetColor("_BaseColor", Color.white);
        mat.SetColor("_Color", Color.white);
        if (gradient != null) mat.SetTexture("_BaseMap", gradient);
        mat.SetFloat("_Cull", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        Mats[name] = mat;
        return mat;
    }

    private static Texture2D SavePng(string fileName, int w, int h, Color32[] px, bool mips, TextureWrapMode wrap)
    {
        string path = TexDir + "/" + fileName + ".png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        tex.SetPixels32(px);
        tex.Apply(false);
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);
        File.WriteAllBytes(Path.GetFullPath(path), png);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = wrap;
            importer.mipmapEnabled = mips;
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // Tileable water ripple (128 px): near-white so the material colour stays in charge.
    private static Texture2D MakeRippleTexture()
    {
        const int N = 128;
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N * Mathf.PI * 2f, v = y / (float)N * Mathf.PI * 2f;
                float w = (Mathf.Sin(3f * u + 2f * v) + Mathf.Sin(-2f * u + 4f * v + 1.3f) + Mathf.Sin(5f * u - v + 2.1f)) / 3f;
                float b = 0.84f + 0.16f * (w * 0.5f + 0.5f);
                byte c = (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255);
                px[y * N + x] = new Color32(c, c, c, 255);
            }
        return SavePng("WaterRipple", N, N, px, true, TextureWrapMode.Repeat);
    }

    // Pit wall gradient (4 x 64): rim colour #2A2A33 at the top, black from half depth down.
    private static Texture2D MakeGradientTexture()
    {
        const int W = 4, Hh = 64;
        var px = new Color32[W * Hh];
        Color rim = Hex("#2A2A33");
        for (int y = 0; y < Hh; y++)
        {
            float depth = 1f - y / (float)(Hh - 1);   // row 63 = rim
            Color c = Color.Lerp(rim, Color.black, Mathf.Clamp01(depth / 0.5f));
            for (int x = 0; x < W; x++)
                px[y * W + x] = new Color32((byte)Mathf.RoundToInt(c.r * 255f), (byte)Mathf.RoundToInt(c.g * 255f), (byte)Mathf.RoundToInt(c.b * 255f), 255);
        }
        return SavePng("PitGradient", W, Hh, px, false, TextureWrapMode.Clamp);
    }

    // Water splash VFX prefab (generated): a short upward burst of light-blue droplets.
    private static void CreateSplashPrefab()
    {
        EnsureFolder("Assets/Prefabs/VFX");
        var go = new GameObject("WaterSplash");
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // settings can't change while playing
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(VfxParticleMatPath);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)26) });
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.5f;
        main.stopAction = ParticleSystemStopAction.None;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 1.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.88f, 1f, 0.9f), new Color(1f, 1f, 1f, 0.9f));
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 28f;
        shape.radius = 0.35f;
        shape.rotation = new Vector3(-90f, 0f, 0f); // cones emit along +Z: rotate to point up
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        GameObject asset = PrefabUtility.SaveAsPrefabAsset(go, SplashPrefabPath);
        Object.DestroyImmediate(go);
        if (asset == null) Error("could not save " + SplashPrefabPath);
    }

    private static Texture2D MakeTexture(string fileName, string hex, float noise, int styleSeed, bool strata)
    {
        const int N = 256;
        string path = TexDir + "/" + fileName + ".png";
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false, false);
        var px = new Color32[N * N];
        Color baseCol = Hex(hex);
        float ph1 = Hash01(1, 2, styleSeed) * 6.28f, ph2 = Hash01(3, 4, styleSeed) * 6.28f;
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float h = Hash01(x, y, styleSeed) * 2f - 1f;
                // Periodic low-frequency term, so the texture tiles without seams.
                float low = 0.5f * (Mathf.Sin(2f * Mathf.PI * x * 2f / N + ph1) + Mathf.Sin(2f * Mathf.PI * y * 3f / N + ph2));
                float band = strata ? 0.5f * Mathf.Sin(2f * Mathf.PI * y * 6f / N + 0.4f * low) : 0f;
                float m = 1f + noise * (0.55f * h + 0.3f * low + 0.45f * band);
                Color c = baseCol * m;
                px[y * N + x] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255), 255);
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false);
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);

        string full = Path.GetFullPath(path);
        File.WriteAllBytes(full, png);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static TerrainLayer MakeLayer(string name, Texture2D tex)
    {
        string path = AssetRoot + "/" + name + ".terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }
        layer.diffuseTexture = tex;
        layer.normalMapTexture = null;
        layer.tileSize = new Vector2(6f, 6f);
        layer.smoothness = 0f;
        layer.metallic = 0f;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static TerrainLayer[] CreateTerrainLayers()
    {
        Texture2D grass = MakeTexture("T_Grass", "#6FA843", 0.06f, 7, false);
        Texture2D dirt = MakeTexture("T_Dirt", "#A9825A", 0.08f, 13, false);
        Texture2D rock = MakeTexture("T_Rock", "#7D8087", 0.10f, 29, true);
        if (grass == null || dirt == null || rock == null) Error("terrain textures failed to import");
        Texture2D basin = MakeTexture("T_Basin", "#3F6F73", 0.08f, 41, false);
        if (basin == null) Error("basin texture failed to import");
        return new[] { MakeLayer("TL_Grass", grass), MakeLayer("TL_Dirt", dirt), MakeLayer("TL_Rock", rock), MakeLayer("TL_Basin", basin) };
    }

    // =====================================================================================================
    // Scene preparation
    // =====================================================================================================

    private static Scene PrepareScene()
    {
        if (!File.Exists(Path.GetFullPath(WildScenePath)))
        {
            if (!AssetDatabase.CopyAsset(DemoScenePath, WildScenePath))
            {
                Error("could not copy " + DemoScenePath + " to " + WildScenePath);
                return default;
            }
            AssetDatabase.Refresh();
            Log("created " + WildScenePath + " from " + DemoScenePath);
        }

        Scene scene = EditorSceneManager.OpenScene(WildScenePath, OpenSceneMode.Single);

        // Remove what belongs to the old level: terrain, obstacle course, every enemy, and the previous "Level" root.
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            bool remove = root.name == "Terrain" || root.name == "ObstacleCourse" || root.name == "Level"
                          || root.name.StartsWith("EnemyWalker") || root.name.StartsWith("Swooper") || root.name.StartsWith("Turret")
                          || root.GetComponent<EnemyChaser>() != null || root.GetComponent<SwooperController>() != null
                          || root.GetComponent<TurretController>() != null;
            if (!remove) continue;
            Log("removed scene object " + root.name);
            Object.DestroyImmediate(root);
        }
        return scene;
    }

    // =====================================================================================================
    // GameObject helpers
    // =====================================================================================================

    private static GameObject NewGO(string name, Transform parent)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject NewGO(string name, Transform parent, Vector3 worldPos)
    {
        GameObject go = NewGO(name, parent);
        go.transform.position = worldPos;
        return go;
    }

    private static MeshRenderer AddMesh(GameObject go, Mesh mesh, params Material[] mats)
    {
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        return r;
    }

    private static GameObject MeshChild(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, Quaternion? rot = null, bool shadows = true)
    {
        GameObject go = NewGO(name, parent);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        MeshRenderer r = AddMesh(go, mesh, mat);
        if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    private static void MakeStatic(GameObject go)
    {
        GameObjectUtility.SetStaticEditorFlags(go, DressingFlags);
    }

    // =====================================================================================================
    // SerializedObject helpers (private [SerializeField] fields)
    // =====================================================================================================

    private static SerializedProperty Prop(SerializedObject so, string name)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p == null) Error("missing serialized field '" + name + "' on " + so.targetObject.GetType().Name);
        return p;
    }

    private static void SetFloat(Object target, string name, float value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetInt(Object target, string name, int value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetString(Object target, string name, string value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.stringValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRef(Object target, string name, Object value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetColorProp(Object target, string name, Color value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.colorValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRefArray(Object target, string name, Object[] values)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static float GetFloat(Object target, string name)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(name);
        return p != null ? p.floatValue : float.NaN;
    }

    private static string GetString(Object target, string name)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(name);
        return p != null ? p.stringValue : null;
    }

    private static T LoadAsset<T>(string path) where T : Object
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a == null) Debug.LogWarning(Tag + "asset not found (left null): " + path);
        return a;
    }

    // =====================================================================================================
    // Terrain
    // =====================================================================================================

    private static void BuildTerrain(Transform level, TerrainLayer[] layers)
    {
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainAssetPath);
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, TerrainAssetPath);
        }
        td.heightmapResolution = HeightRes;
        td.size = TerrainSize;
        var norm = new float[HeightRes, HeightRes];
        for (int z = 0; z < HeightRes; z++)
            for (int x = 0; x < HeightRes; x++)
                norm[z, x] = Mathf.Clamp01(heights[z, x] / TerrainSize.y);
        td.SetHeights(0, 0, norm);
        td.SetHoles(0, 0, holes);

        td.alphamapResolution = AlphaRes;
        td.terrainLayers = layers;
        td.SetAlphamaps(0, 0, PaintAlphamaps());
        td.baseMapResolution = 512;
        EditorUtility.SetDirty(td);

        GameObject go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.SetParent(level, false);
        go.transform.position = TerrainOrigin;
        var terrain = go.GetComponent<Terrain>();
        terrain.heightmapPixelError = 8f;
        terrain.basemapDistance = 120f;
        string matPath = AssetDatabase.GUIDToAssetPath(DemoTerrainMaterialGuid);
        if (!string.IsNullOrEmpty(matPath)) terrain.materialTemplate = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
        Log("terrain built: " + HeightRes + "x" + HeightRes + " heightmap, holes " + (HeightRes - 1) + "x" + (HeightRes - 1) + ", size " + TerrainSize);
    }

    // Dirt along the whole route (with +-0.4 m noisy edges) and on the 0.8 m bank strip around water, rock on steep
    // ground, teal on the basin floors, grass elsewhere.
    private static float[,,] PaintAlphamaps()
    {
        var a = new float[AlphaRes, AlphaRes, 4];
        float r = new System.Random(Seed + 5).Next(0, 1000);

        // Bank strip: basin samples dilated by 4 samples (~0.86 m).
        var bank = new bool[HeightRes, HeightRes];
        for (int iz = 0; iz < HeightRes; iz++)
            for (int ix = 0; ix < HeightRes; ix++)
            {
                if (!basinMask[iz, ix]) continue;
                for (int dz = -4; dz <= 4; dz++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int jz = iz + dz, jx = ix + dx;
                        if (jz >= 0 && jx >= 0 && jz < HeightRes && jx < HeightRes) bank[jz, jx] = true;
                    }
            }

        for (int iz = 0; iz < AlphaRes; iz++)
        {
            float z = TerrainOrigin.z + (iz + 0.5f) / AlphaRes * TerrainSize.z;
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float x = TerrainOrigin.x + (ix + 0.5f) / AlphaRes * TerrainSize.x;
                int hx = Mathf.Clamp(Mathf.RoundToInt((x - TerrainOrigin.x) / CellX), 0, HeightRes - 1);
                int hz = Mathf.Clamp(Mathf.RoundToInt((z - TerrainOrigin.z) / CellZ), 0, HeightRes - 1);
                if (basinMask[hz, hx])
                {
                    a[iz, ix, 3] = 1f;
                    continue;
                }
                float dR = RouteDist(x, z);
                float edge = 0.4f * (2f * Mathf.PerlinNoise(x * 0.8f + r, z * 0.8f + r) - 1f);
                float dirt = 1f - Smooth(1.8f, 2.8f, dR + edge);
                if (bank[hz, hx]) dirt = 1f;
                float rock = Smooth(32f, 38f, SlopeDeg(x, z));
                dirt *= 1f - rock;
                float grass = Mathf.Max(0f, 1f - dirt - rock);
                float sum = grass + dirt + rock;
                a[iz, ix, 0] = grass / sum;
                a[iz, ix, 1] = dirt / sum;
                a[iz, ix, 2] = rock / sum;
            }
        }
        return a;
    }

    // =====================================================================================================
    // Area markers and starting-area props
    // =====================================================================================================

    private static Vector3 Ground(float x, float z, float lift = 0f)
    {
        return new Vector3(x, HeightAt(x, z) + lift, z);
    }

    private static readonly Dictionary<string, Transform> areaRoots = new Dictionary<string, Transform>();

    private static void BuildAreaMarkers(Transform level)
    {
        areaRoots.Clear();
        int signIndex = 0;
        // Starting area: sign and log toy in front of the player (route runs east).
        Area start = AreaByKey("Start");
        Transform sa = NewGO("StartingArea", level).transform;
        areaRoots["Start"] = sa;
        NewGO("Marker", sa, Ground(start.C.x, start.C.y));
        NewGO("PlayerStart", sa, Ground(Route[0].x, Route[0].y, 0.05f));
        BuildSignPost(sa, "SignPost_Start", new Vector2(start.C.x + 16f, start.C.y + 3.5f), 90f);
        BuildLog(sa, "Log_Start", new Vector2(start.C.x + 6f, start.C.y - 5f));

        foreach (EncDef enc in Encounters)
        {
            Area a = AreaByKey(enc.Key);
            Transform t = NewGO(a.Label, level).transform;
            areaRoots[enc.Key] = t;
            NewGO("ArenaMarker", t, Ground(a.C.x, a.C.y));
            NewGO("Entrance", t, Ground(a.Entrance.x, a.Entrance.y));
            NewGO("Exit", t, Ground(a.Exit.x, a.Exit.y));
            int n = 0;
            foreach (CoverDef cv in Cover)
            {
                if (cv.Enc != enc.Key) continue;
                n++;
                MakeRock(t, "Cover_" + n.ToString("00"), Ground(cv.Pos.x, cv.Pos.y), cv.Size, Rand(0f, 360f), n % 3, n % 2 == 0, true, true);
            }

            // Signpost 3.5 m off the path at the arena entrance (alternating sides), facing the incoming player.
            Vector2 dir = RouteDirAt(a.Entrance);
            Vector2 side = new Vector2(-dir.y, dir.x) * (signIndex++ % 2 == 0 ? 3.5f : -3.5f);
            BuildSignPost(t, "SignPost_" + a.Label, a.Entrance + side, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
        }
    }

    private static void BuildSignPost(Transform parent, string name, Vector2 xz, float yaw)
    {
        GameObject root = NewGO(name, parent, Ground(xz.x, xz.y));
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        Material wood = Mat("WL_Wood");
        MeshChild("Post", root.transform, M("LowPolyCylinder"), wood, Vector3.zero, new Vector3(0.14f, 1.7f, 0.14f));
        MeshChild("Board", root.transform, M("LowPolyCube"), wood, new Vector3(0f, 1.45f, 0f), new Vector3(1.0f, 0.6f, 0.08f));
        Material mark = Mat("WL_FlowerWhite");
        MeshChild("ArrowStem", root.transform, M("LowPolyCube"), mark, new Vector3(0f, 1.38f, -0.05f), new Vector3(0.1f, 0.3f, 0.04f));
        MeshChild("ArrowHead", root.transform, M("LowPolyCube"), mark, new Vector3(0f, 1.6f, -0.05f), new Vector3(0.26f, 0.26f, 0.04f),
                  Quaternion.Euler(0f, 0f, 45f));
        foreach (Transform c in root.transform) MakeStatic(c.gameObject);
        MakeStatic(root);
    }

    private static void BuildLog(Transform parent, string name, Vector2 xz)
    {
        Vector3 g = Ground(xz.x, xz.y);
        GameObject go = NewGO(name, parent, g + Vector3.up * 0.175f);
        go.transform.rotation = Quaternion.Euler(0f, 20f, 90f);
        go.transform.localScale = new Vector3(0.35f, 1.6f, 0.35f);
        // Mesh base is at y 0: shift so the log is centred on the transform.
        GameObject visual = NewGO("Visual", go.transform);
        visual.transform.localPosition = new Vector3(0f, -0.5f, 0f);
        AddMesh(visual, M("LowPolyCylinder"), Mat("WL_Trunk"));
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.radius = 0.5f;
        cap.height = 1f;
        cap.center = Vector3.zero;
        MakeStatic(go);
        MakeStatic(visual);
    }

    // =====================================================================================================
    // Water surfaces and pit voids
    // =====================================================================================================

    private static void SetVec2(Object target, string name, Vector2 value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.vector2Value = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildWaterAndPits(Transform level)
    {
        waterRoot = NewGO("Water", level).transform;
        pitsRoot = NewGO("Pits", level).transform;

        foreach (ZoneDef z in Zones)
        {
            if (z.Kind == ZKind.Water)
            {
                float x0 = z.Ellipse ? z.XMin : z.HoleX0 - 0.4f;
                float x1 = z.Ellipse ? z.XMax : z.HoleX1 + 0.4f;
                float z0 = z.ZMin, z1 = z.ZMax;
                var go = NewGO(z.Name, waterRoot);
                go.transform.position = new Vector3((x0 + x1) * 0.5f, z.SurfaceY, (z0 + z1) * 0.5f);
                go.transform.localScale = new Vector3(x1 - x0, 1f, z1 - z0);
                MeshRenderer r = AddMesh(go, M("WaterPlane"), Mat("WL_Water"));
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var ws = go.AddComponent<WaterSurface>();
                SetVec2(ws, "scrollSpeed", new Vector2(0.04f, 0.02f));
                SetVec2(ws, "tiling", new Vector2((x1 - x0) / 4f, (z1 - z0) / 4f));
                surfaceObjects[z.Name] = go.transform;
            }
            else
            {
                BuildPitVoid(z);
            }
        }
    }

    private static void AddQuad(MeshData md, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float vTop, float vBottom)
    {
        // Quad a-b (top edge) / c-d (bottom edge); UV v follows the depth so the texture gradient runs rim -> black.
        int i = md.V.Count;
        md.V.Add(a); md.V.Add(b); md.V.Add(c); md.V.Add(d);
        for (int k = 0; k < 4; k++) md.N.Add(normal);
        md.UV.Add(new Vector2(0f, vTop)); md.UV.Add(new Vector2(1f, vTop));
        md.UV.Add(new Vector2(0f, vBottom)); md.UV.Add(new Vector2(1f, vBottom));
        md.Sub[0].AddRange(new[] { i, i + 1, i + 2, i + 1, i + 3, i + 2 });
    }

    private static float PitV(float yRelative)
    {
        return 1f - Mathf.Clamp01(-yRelative / 16f);
    }

    // Inward-facing box under the hole: 16 m deep, 0.4 m larger than the hole on every side to hide the seams.
    private static void BuildPitVoid(ZoneDef z)
    {
        float cx = (z.HoleX0 + z.HoleX1) * 0.5f;
        float holeZ0 = TerrainOrigin.z + z.IzA * CellZ, holeZ1 = TerrainOrigin.z + (z.IzB + 1) * CellZ;
        float cz = (holeZ0 + holeZ1) * 0.5f;
        float hx = (z.HoleX1 - z.HoleX0) * 0.5f + 0.4f;
        float hz = (holeZ1 - holeZ0) * 0.5f + 0.4f;
        const float depth = 16f;

        // The side walls must reach up to the terrain surface just beyond the hole (cliff foot), or the pit would show sky.
        float topZ = z.BankY - 0.05f;
        float minH = float.MaxValue;
        for (float x = z.HoleX0; x <= z.HoleX1; x += 0.5f)
        {
            minH = Mathf.Min(minH, HeightAt(x, holeZ0 - 0.4f));
            minH = Mathf.Min(minH, HeightAt(x, holeZ1 + 0.4f));
        }
        topZ = Mathf.Max(topZ, minH - 0.12f);
        float topX = z.BankY - 0.05f;

        var md = new MeshData(1);
        float yTop = topX - z.BankY, yTopZ = topZ - z.BankY, yBot = -depth;
        // walls at +-hz run along x and bound the pit sideways (cliff side): they use the higher top
        AddQuad(md, new Vector3(-hx, yTopZ, hz), new Vector3(hx, yTopZ, hz), new Vector3(-hx, yBot, hz), new Vector3(hx, yBot, hz), new Vector3(0, 0, -1), PitV(yTopZ), PitV(yBot));
        AddQuad(md, new Vector3(hx, yTopZ, -hz), new Vector3(-hx, yTopZ, -hz), new Vector3(hx, yBot, -hz), new Vector3(-hx, yBot, -hz), new Vector3(0, 0, 1), PitV(yTopZ), PitV(yBot));
        // walls at +-hx are the near and far walls along the route
        AddQuad(md, new Vector3(hx, yTop, hz), new Vector3(hx, yTop, -hz), new Vector3(hx, yBot, hz), new Vector3(hx, yBot, -hz), new Vector3(-1, 0, 0), PitV(yTop), PitV(yBot));
        AddQuad(md, new Vector3(-hx, yTop, -hz), new Vector3(-hx, yTop, hz), new Vector3(-hx, yBot, -hz), new Vector3(-hx, yBot, hz), new Vector3(1, 0, 0), PitV(yTop), PitV(yBot));
        // floor
        AddQuad(md, new Vector3(-hx, yBot, hz), new Vector3(hx, yBot, hz), new Vector3(-hx, yBot, -hz), new Vector3(hx, yBot, -hz), Vector3.up, 0f, 0f);

        Mesh mesh = SaveMesh(md.ToMesh("PitVoid_" + z.Name));
        GameObject go = NewGO("PitVoid_" + z.Name, pitsRoot, new Vector3(cx, z.BankY, cz));
        MeshRenderer r = AddMesh(go, mesh, Mat("WL_PitWall"));
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // =====================================================================================================
    // Crossings: stepping stones, logs, decks, island
    // =====================================================================================================

    // Solid edge of the bank on each side of a water zone (the first carved sample slopes away over one cell).
    private static float WaterWestEdge(ZoneDef z) { return z.HoleX0 - CellX * 0.95f; }
    private static float WaterEastEdge(ZoneDef z) { return z.HoleX1 + CellX * 0.95f; }

    private static GameObject BuildStone(Transform parent, string name, float x, float zc, float bankY)
    {
        GameObject root = NewGO(name, parent, new Vector3(x, bankY, zc));
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(1.6f, 0.6f, 1.6f);
        box.center = new Vector3(0f, -0.3f, 0f);
        MeshChild("Visual", root.transform, M("LowPolyCylinder"), Mat("WL_RockLight"), new Vector3(0f, -2.2f, 0f), new Vector3(1.8f, 2.2f, 1.8f));
        MakeStatic(root);
        MakeStatic(root.transform.GetChild(0).gameObject);
        return root;
    }

    private static GameObject BuildLogCrossing(Transform parent, string name, float xStart, float zc, float bankY, float length)
    {
        GameObject root = NewGO(name, parent, new Vector3(xStart + length * 0.5f, bankY, zc));
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(length, 0.6f, 0.9f);
        box.center = new Vector3(0f, -0.3f, 0f);
        // Cylinder base is at y 0: rotated 90 degrees about z its axis runs along -x, so shift by half the length.
        GameObject visual = MeshChild("Visual", root.transform, M("LowPolyCylinder"), Mat("WL_Trunk"), new Vector3(length * 0.5f, -0.55f, 0f),
                                      new Vector3(1.1f, length, 1.1f), Quaternion.Euler(0f, 0f, 90f));
        MakeStatic(root);
        MakeStatic(visual);
        return root;
    }

    private static void BuildCrossings(Transform level)
    {
        crossingsRoot = NewGO("Crossings", level).transform;
        lanes1.Clear();

        // ---- S1 and S2: single jumps, lane along the route
        foreach (string nm in new[] { "S1", "S2" })
        {
            ZoneDef z = ZoneByName(nm);
            lanes1.Add(new LaneDef { Zone = nm, A = new Vector2(WaterWestEdge(z) - 3f, z.Row), B = new Vector2(WaterEastEdge(z) + 3f, z.Row) });
        }

        // ---- Pond: stones lane (z +2.5) and log + stone lane (z -2.5)
        {
            ZoneDef z = ZoneByName("Pond");
            float xw = WaterWestEdge(z), xe = WaterEastEdge(z);
            float zn = z.Row + 2.5f, zs = z.Row - 2.5f;
            // Lane N: three stones with equal gaps. Lane S: a 6.5 m log from the west bank, then one stone midway to the east bank.
            float gapN = (xe - xw - 3f * 1.6f) / 4f;
            for (int i = 0; i < 3; i++) BuildStone(crossingsRoot, "Stone_Pond_N" + (i + 1), xw + gapN + 0.8f + i * (1.6f + gapN), zn, z.BankY);
            BuildLogCrossing(crossingsRoot, "Log_Pond_S", xw - 0.1f, zs, z.BankY, 6.5f);
            float logEnd = xw - 0.1f + 6.5f;
            BuildStone(crossingsRoot, "Stone_Pond_S1", logEnd + (xe - logEnd) * 0.5f, zs, z.BankY);
            lanes1.Add(new LaneDef { Zone = "Pond", A = new Vector2(xw - 3f, zn), B = new Vector2(xe + 3f, zn) });
            lanes1.Add(new LaneDef { Zone = "Pond", A = new Vector2(xw - 3f, zs), B = new Vector2(xe + 3f, zs) });
        }

        // ---- WS lake with the island (gaps of about 1.8 m on both sides)
        {
            ZoneDef z = ZoneByName("WS");
            float xw = WaterWestEdge(z), xe = WaterEastEdge(z);
            float gap = 1.8f;
            float ix0 = xw + gap, ix1 = xe - gap;
            float len = ix1 - ix0;
            GameObject root = NewGO("Island_WS", crossingsRoot, new Vector3((ix0 + ix1) * 0.5f, z.BankY, z.Row));
            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(len, 0.6f, 5f);
            box.center = new Vector3(0f, -0.3f, 0f);
            MeshChild("Body", root.transform, M("LowPolyCube"), Mat("WL_RockDark"), new Vector3(0f, -1.25f, 0f), new Vector3(len, 2.5f, 5f));
            MeshChild("Top", root.transform, M("LowPolyCube"), Mat("WL_Bush"), new Vector3(0f, -0.06f, 0f), new Vector3(len + 0.02f, 0.12f, 5.02f));
            foreach (Transform c in root.transform) MakeStatic(c.gameObject);
            MakeStatic(root);
            lanes1.Add(new LaneDef { Zone = "WS", A = new Vector2(xw - 3f, z.Row - 2f), B = new Vector2(xe + 3f, z.Row - 2f) });
            lanes1.Add(new LaneDef { Zone = "WS", A = new Vector2(xw - 3f, z.Row + 2f), B = new Vector2(xe + 3f, z.Row + 2f) });
        }

        // ---- P1 and P2: jumps over a pit
        foreach (string nm in new[] { "P1", "P2" })
        {
            ZoneDef z = ZoneByName(nm);
            lanes1.Add(new LaneDef { Zone = nm, A = new Vector2(z.HoleX0 - 3f, z.Row), B = new Vector2(z.HoleX1 + 3f, z.Row) });
        }

        // ---- Bridges
        foreach (BridgeDef b in Bridges) BuildDeck(b);
    }

    private static void BuildDeck(BridgeDef b)
    {
        ZoneDef z = ZoneByName(b.Zone);
        float length = (z.HoleX1 - z.HoleX0) + 0.8f;   // 0.4 m resting on each bank
        float cx = (z.HoleX0 + z.HoleX1) * 0.5f;
        GameObject root = NewGO("Deck_" + b.Name, crossingsRoot, new Vector3(cx, z.BankY, z.Row));
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(length, 0.4f, 2.0f);
        box.center = new Vector3(0f, -0.2f, 0f);

        // One combined mesh: planks (0.5 m pitch), two beams, posts every 4 m (no colliders, no rails).
        var md = new MeshData(1);
        Prim cube = MakeCube();
        Prim cyl = MakeCylinder(8, 0.5f, 1f);
        int planks = Mathf.FloorToInt(length / 0.5f);
        for (int i = 0; i < planks; i++)
        {
            float x = -length * 0.5f + 0.25f + i * 0.5f;
            md.AddPrim(cube, TRS(new Vector3(x, -0.08f, 0f), new Vector3(0.44f, 0.16f, 2.0f)), 0);
        }
        foreach (float zz in new[] { -0.8f, 0.8f }) md.AddPrim(cube, TRS(new Vector3(0f, -0.26f, zz), new Vector3(length, 0.2f, 0.18f)), 0);
        for (float x = -length * 0.5f + 0.6f; x <= length * 0.5f - 0.5f; x += 4f)
            foreach (float zz in new[] { -1.05f, 1.05f })
                md.AddPrim(cyl, TRS(new Vector3(x, -2.0f, zz), new Vector3(0.14f, 2.9f, 0.14f)), 0);
        Mesh mesh = SaveMesh(md.ToMesh("DeckMesh_" + b.Name));
        GameObject visual = NewGO("Visual", root.transform);
        AddMesh(visual, mesh, Mat("WL_Wood"));
        MakeStatic(root);
        deckObjects[b.Name] = root.transform;

        // N1: the deck centre lane is continuous; the lane next to the deck must be open for the full pit width (a bridge cannot be skipped).
        lanes1.Add(new LaneDef { Zone = b.Zone, A = new Vector2(z.HoleX0 - 3f, z.Row), B = new Vector2(z.HoleX1 + 3f, z.Row), MaxGap = 0.1f });
        lanes1.Add(new LaneDef { Zone = b.Zone, A = new Vector2(z.HoleX0 - 3f, z.Row + 2.0f), B = new Vector2(z.HoleX1 + 3f, z.Row + 2.0f), ExpectWide = true });
    }

    // =====================================================================================================
    // Respawn anchors and fall zones
    // =====================================================================================================

    private static void BuildAnchors(Transform level)
    {
        anchorsRoot = NewGO("Anchors", level).transform;
        AudioClip chime = LoadAsset<AudioClip>(ClipImpactPath);
        foreach (AnchorDef a in Anchors)
        {
            Vector2 dir = RouteDirAt(a.Pos);
            a.Yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            GameObject root = NewGO(a.Name, anchorsRoot, new Vector3(a.Pos.x, a.GroundY, a.Pos.y));
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6f, 4f, 6f);
            box.center = new Vector3(0f, 2f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            GameObject sp = NewGO("SpawnPoint", root.transform);
            sp.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            sp.transform.localRotation = Quaternion.Euler(0f, a.Yaw, 0f);
            GameObject ring = MeshChild("Ring", root.transform, M("RingFlat"), Mat("WL_AnchorRing"), new Vector3(0f, 0.06f, 0f),
                                        new Vector3(1.0f, 1f, 1.0f), null, false);
            ring.GetComponent<MeshRenderer>().receiveShadows = false;
            var ra = root.AddComponent<RespawnAnchor>();
            SetRef(ra, "spawnPoint", sp.transform);
            SetFloat(ra, "yaw", a.Yaw);
            SetString(ra, "playerTag", "Player");
            SetRef(ra, "ring", ring.GetComponent<MeshRenderer>());
            SetRef(ra, "chimeClip", chime);
            anchorObjects[a.Name] = root.transform;
        }
    }

    private static void BuildFallZones(Transform level)
    {
        zonesRoot = NewGO("FallZones", level).transform;
        GameObject splash = LoadAsset<GameObject>(SplashPrefabPath);
        AudioClip thud = LoadAsset<AudioClip>(ClipThudPath);
        AudioClip whoosh = LoadAsset<AudioClip>(ClipWhooshPath);
        foreach (ZoneDef z in Zones)
        {
            Vector2 c = z.Centre;
            GameObject root = NewGO(z.Name, zonesRoot, new Vector3(c.x, z.TriggerTop - 3f, c.y));
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(z.XMax - z.XMin, 6f, z.ZMax - z.ZMin);
            box.center = Vector3.zero;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var fz = root.AddComponent<FallZone>();
            SetInt(fz, "kind", z.Kind == ZKind.Pit ? 0 : 1);
            SetFloat(fz, "playerDamage", z.Damage);
            SetBool(fz, "ignoreIFrames", true);
            SetFloat(fz, "sinkDelay", z.Kind == ZKind.Pit ? 0.30f : 0.45f);
            SetFloat(fz, "fadeOut", 0.25f);
            SetFloat(fz, "fadeIn", 0.3f);
            SetFloat(fz, "inputLock", 0.6f);
            SetBool(fz, "enemyKill", true);
            SetFloat(fz, "enemyCleanupDelay", 1.5f);
            SetFloat(fz, "objectCleanupDelay", 0.5f);
            SetRef(fz, "splashPrefab", z.Kind == ZKind.Water ? splash : null);
            SetRef(fz, "splashClip", thud);
            SetRef(fz, "whooshClip", whoosh);
            if (z.Kind == ZKind.Water && surfaceObjects.TryGetValue(z.Name, out Transform surf)) SetRef(fz, "surface", surf);

            // Anchors: entry bank first, then exit bank.
            var refs = new List<Object>();
            foreach (string an in new[] { z.AnchorIn, z.AnchorOut })
                if (anchorObjects.TryGetValue(an, out Transform at)) refs.Add(at.GetComponent<RespawnAnchor>());
                else Error("anchor " + an + " missing for zone " + z.Name);
            SetRefArray(fz, "anchors", refs.ToArray());
            zoneObjects[z.Name] = root.transform;
        }
    }

    private static void SetBool(Object target, string name, bool value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, name);
        if (p == null) return;
        p.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildScreenFader(Transform level)
    {
        GameObject go = NewGO("ScreenFader", level);
        go.AddComponent<ScreenFader>();
    }

    // =====================================================================================================
    // Bridge rockfall
    // =====================================================================================================

    private static void BuildBridgeRockfalls(Transform level)
    {
        Transform hz = level.Find("Hazards");
        if (hz == null) hz = NewGO("Hazards", level).transform;
        Transform group = NewGO("Bridges", hz).transform;
        AudioClip charge = LoadAsset<AudioClip>(ClipChargePath);
        AudioClip thud = LoadAsset<AudioClip>(ClipThudPath);
        GameObject dust = LoadAsset<GameObject>(DustPrefabPath);

        foreach (BridgeDef b in Bridges)
        {
            if (b.SlotS.Length == 0) continue;
            ZoneDef z = ZoneByName(b.Zone);
            float length = z.HoleX1 - z.HoleX0;
            // Row 4 runs west: the entry bank is the east edge of the pit; local +Z points west along the deck.
            GameObject root = NewGO(b.Name + "_Rockfall", group, new Vector3(z.HoleX1, z.BankY, z.Row));
            root.transform.rotation = Quaternion.Euler(0f, 270f, 0f);
            var rf = root.AddComponent<BridgeRockfall>();
            AudioSource audio = AddHazardAudio(root);

            var markers = new List<Object>();
            var fills = new List<Object>();
            for (int i = 0; i < b.SlotS.Length; i++)
            {
                GameObject marker = NewGO("Marker_" + (i + 1), root.transform);
                marker.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
                GameObject ring = MeshChild("Ring", marker.transform, M("RingFlat"), Mat("WL_MarkerRing"), Vector3.zero, Vector3.one, null, false);
                GameObject fill = MeshChild("Fill", marker.transform, M("DiscFlat"), Mat("WL_MarkerFill"), new Vector3(0f, 0.01f, 0f),
                                            new Vector3(0.001f, 1f, 0.001f), null, false);
                ring.GetComponent<MeshRenderer>().receiveShadows = false;
                fill.GetComponent<MeshRenderer>().receiveShadows = false;
                marker.SetActive(false);
                markers.Add(marker.transform);
                fills.Add(fill.transform);
            }
            GameObject boulder = MeshChild("Boulder", root.transform, M("LowPolyRock_A"), Mat("WL_Boulder"), new Vector3(0f, 20f, 0f), new Vector3(1.3f, 1.1f, 1.2f));
            boulder.SetActive(false);

            Renderer lamp = null;
            if (b.Lamp)
            {
                GameObject pole = NewGO("StartLamp", root.transform);
                pole.transform.localPosition = new Vector3(2.0f, 0f, -1.5f);
                MeshChild("Post", pole.transform, M("LowPolyCylinder"), Mat("WL_Wood"), Vector3.zero, new Vector3(0.14f, 1.4f, 0.14f));
                GameObject bulb = MeshChild("Bulb", pole.transform, M("LowPolySphere"), Mat("WL_Lamp"), new Vector3(0f, 1.55f, 0f), Vector3.one * 0.25f, null, false);
                lamp = bulb.GetComponent<MeshRenderer>();
            }

            SetFloat(rf, "activationRange", 40f);
            SetFloat(rf, "phaseOffset", 0f);
            SetString(rf, "playerTag", "Player");
            SetRef(rf, "audioSource", audio);
            SetFloat(rf, "sfxVolume", 0.7f);
            SetFloat(rf, "length", length);
            SetFloat(rf, "bridgeWidth", 2f);
            SetFloat(rf, "period", b.Period);
            SetSlots(rf, b);
            SetFloat(rf, "firstDelay", 2f);
            SetFloat(rf, "warningDuration", 1.5f);
            SetFloat(rf, "fallDuration", 0.45f);
            SetFloat(rf, "dropHeight", 20f);
            SetFloat(rf, "impactRadius", 1.6f);
            SetFloat(rf, "damage", 10f);
            SetFloat(rf, "knockOffSpeed", 10f);
            SetFloat(rf, "knockOffUp", 2f);
            SetFloat(rf, "contactInterval", Mathf.Max(1f, PlayerIFrame()));
            SetString(rf, "targetTag", "Player");
            SetBool(rf, "showLamp", b.Lamp);
            SetFloat(rf, "designSpeed", 4f);
            SetRef(rf, "startLamp", lamp);
            SetRefArray(rf, "markers", markers.ToArray());
            SetRefArray(rf, "markerFills", fills.ToArray());
            SetRef(rf, "boulder", boulder.transform);
            if (deckObjects.TryGetValue(b.Name, out Transform deck)) SetRef(rf, "deckVisual", deck.Find("Visual"));
            SetRef(rf, "dustPrefab", dust);
            SetRef(rf, "warningClip", charge);
            SetRef(rf, "impactClip", thud);
        }
    }

    private static void SetSlots(Object target, BridgeDef b)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, "slots");
        if (p == null) return;
        p.arraySize = b.SlotS.Length;
        for (int i = 0; i < b.SlotS.Length; i++)
        {
            SerializedProperty e = p.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("s").floatValue = b.SlotS[i];
            e.FindPropertyRelative("impactTime").floatValue = b.SlotT[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // =====================================================================================================
    // Rock factory (shared by cover, decor, stone circle and cliff walls)
    // =====================================================================================================

    private static readonly Vector3 RockStretch = new Vector3(1.4f, 0.9f, 1.2f);

    private static GameObject MakeRock(Transform parent, string name, Vector3 groundPos, float size, float yaw, int variant,
                                       bool lightMaterial, bool collider, bool isStatic, Vector3? stretch = null)
    {
        Vector3 scale = Vector3.Scale(stretch ?? RockStretch, Vector3.one * size);
        float height = 2f * scale.y;
        float sink = 0.2f * height;
        GameObject go = NewGO(name, parent);
        go.transform.position = groundPos + Vector3.up * (scale.y - sink);
        go.transform.rotation = Quaternion.Euler(Rand(-6f, 6f), yaw, Rand(-6f, 6f));
        go.transform.localScale = scale;
        Mesh mesh = M("LowPolyRock_" + (char)('A' + (variant % 3)));
        AddMesh(go, mesh, Mat(lightMaterial ? "WL_RockLight" : "WL_RockDark"));
        if (collider)
        {
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;
        }
        if (isStatic) MakeStatic(go);
        nRocks++;
        return go;
    }

    // =====================================================================================================
    // Hazards
    // =====================================================================================================

    private static AudioSource AddHazardAudio(GameObject root)
    {
        var src = root.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 3f;
        src.maxDistance = 35f;
        src.dopplerLevel = 0f;
        return src;
    }

    private static DamageSource AddDamageSource(GameObject go, GameObject owner, bool eventOnly, float damage, float knockback, float interval)
    {
        var ds = go.AddComponent<DamageSource>();
        SetInt(ds, "mode", eventOnly ? 1 : 0);
        SetFloat(ds, "damage", damage);
        SetFloat(ds, "contactInterval", interval);
        SetFloat(ds, "knockback", knockback);
        SetString(ds, "targetTag", "Player");
        SetRef(ds, "owner", owner);
        return ds;
    }

    private static void BuildHazards(Transform level)
    {
        Transform hz = level.Find("Hazards");
        if (hz == null) hz = NewGO("Hazards", level).transform;
        var groups = new Dictionary<string, Transform>();
        float interval = Mathf.Max(1f, PlayerIFrame());
        foreach (HazDef h in Hazards)
        {
            if (!groups.TryGetValue(h.Group, out Transform g)) { g = NewGO(h.Group, hz).transform; groups[h.Group] = g; }
            Vector3 pos = new Vector3(h.Pos.x, h.GroundY, h.Pos.y);
            switch (h.Kind)
            {
                case HKind.Spike: BuildSpike(h, g, pos, interval); break;
                case HKind.Rock: BuildRockZone(h, g, pos, interval); break;
                default: BuildSweeper(h, g, pos, interval); break;
            }
        }
    }

    // The player's I-frame duration (Health.iFrameDuration on the Player prefab instance in the scene).
    private static float PlayerIFrame()
    {
        PlayerHealth ph = Object.FindAnyObjectByType<PlayerHealth>();
        if (ph == null) return 1f;
        float v = GetFloat(ph, "iFrameDuration");
        return float.IsNaN(v) ? 1f : v;
    }

    private static void BuildSpike(HazDef h, Transform parent, Vector3 pos, float interval)
    {
        GameObject root = NewGO(h.Name, parent, pos);
        var spike = root.AddComponent<SpikePatch>();
        AudioSource audio = AddHazardAudio(root);

        GameObject visual = NewGO("Visual", root.transform);
        GameObject plate = MeshChild("Plate", visual.transform, M("LowPolyCube"), Mat("WL_SpikePlate"),
                                     new Vector3(0f, 0.04f, 0f), new Vector3(3f, 0.08f, 3f));
        GameObject spikes = MeshChild("Spikes", visual.transform, M("SpikeField"), Mat("WL_Spike"),
                                      new Vector3(0f, 0.08f - 0.7f - 0.02f, 0f), Vector3.one);

        GameObject trigger = NewGO("Trigger", root.transform);
        trigger.transform.localPosition = Vector3.zero;
        var box = trigger.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(3f, 1.2f, 3f);
        box.center = new Vector3(0f, 0.6f, 0f);
        box.enabled = false; // switched on only while the spikes are up
        var rb = trigger.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        DamageSource ds = AddDamageSource(trigger, root, false, h.Damage, h.Knockback, interval);
        var telegraph = trigger.AddComponent<EnemyTelegraph>();
        SetRefArray(telegraph, "renderers", new Object[] { plate.GetComponent<MeshRenderer>() });
        SetColorProp(telegraph, "idleColor", Color.black);
        Color warn = Hex("#FF5A1F").linear * 3f;
        warn.a = 1f;
        SetColorProp(telegraph, "warningColor", warn);

        // HazardBase
        SetFloat(spike, "activationRange", 40f);
        SetFloat(spike, "phaseOffset", h.Phase);
        SetString(spike, "playerTag", "Player");
        SetRef(spike, "audioSource", audio);
        SetFloat(spike, "sfxVolume", 0.7f);
        // SpikePatch
        SetFloat(spike, "idleDuration", 2f);
        SetFloat(spike, "warningDuration", 1.2f);
        SetFloat(spike, "activeDuration", 0.8f);
        SetFloat(spike, "cooldownDuration", 1f);
        SetFloat(spike, "damage", h.Damage);
        SetFloat(spike, "knockback", h.Knockback);
        SetFloat(spike, "contactInterval", interval);
        SetFloat(spike, "spikeHeight", 0.7f);
        SetFloat(spike, "warningPeekHeight", 0.12f);
        SetFloat(spike, "riseTime", 0.08f);
        SetFloat(spike, "retractTime", 0.35f);
        SetFloat(spike, "plateTopHeight", 0.08f);
        SetRef(spike, "spikeRoot", spikes.transform);
        SetRef(spike, "damageSource", ds);
        SetRef(spike, "triggerCollider", box);
        SetRef(spike, "telegraph", telegraph);
        SetRef(spike, "warningClip", LoadAsset<AudioClip>(ClipChargePath));
        SetRef(spike, "activeClip", LoadAsset<AudioClip>(ClipImpactPath));
    }

    private static void BuildRockZone(HazDef h, Transform parent, Vector3 pos, float interval)
    {
        GameObject root = NewGO(h.Name, parent, pos);
        var zone = root.AddComponent<FallingRockZone>();
        AudioSource audio = AddHazardAudio(root);

        GameObject marker = NewGO("Marker", root.transform);
        marker.transform.localScale = new Vector3(ImpactRadius, 1f, ImpactRadius);
        GameObject ring = MeshChild("Ring", marker.transform, M("RingFlat"), Mat("WL_MarkerRing"), Vector3.zero, Vector3.one, null, false);
        GameObject fill = MeshChild("Fill", marker.transform, M("DiscFlat"), Mat("WL_MarkerFill"), new Vector3(0f, 0.01f, 0f),
                                    new Vector3(0.001f, 1f, 0.001f), null, false);
        ring.GetComponent<MeshRenderer>().receiveShadows = false;
        fill.GetComponent<MeshRenderer>().receiveShadows = false;
        marker.SetActive(false);

        GameObject boulder = MeshChild("Boulder", root.transform, M("LowPolyRock_A"), Mat("WL_Boulder"), new Vector3(0f, 12f, 0f),
                                       new Vector3(1.5f, 1.2f, 1.4f));
        boulder.SetActive(false);

        GameObject impact = NewGO("Impact", root.transform);
        DamageSource ds = AddDamageSource(impact, boulder, true, 18f, 8f, interval);

        SetFloat(zone, "activationRange", 40f);
        SetFloat(zone, "phaseOffset", h.Phase);
        SetString(zone, "playerTag", "Player");
        SetRef(zone, "audioSource", audio);
        SetFloat(zone, "sfxVolume", 0.7f);
        SetFloat(zone, "zoneRadius", h.Param);
        SetFloat(zone, "impactRadius", ImpactRadius);
        SetFloat(zone, "minPointSpacing", 3f);
        SetInt(zone, "seed", 0);
        SetFloat(zone, "idleMin", 2.5f);
        SetFloat(zone, "idleMax", 4f);
        SetFloat(zone, "warningDuration", 1.5f);
        SetFloat(zone, "fallDuration", 0.35f);
        SetFloat(zone, "rubbleDuration", 0.6f);
        SetFloat(zone, "cooldownDuration", 1f);
        SetFloat(zone, "damage", 18f);
        SetFloat(zone, "knockback", 8f);
        SetFloat(zone, "contactInterval", interval);
        SetFloat(zone, "dropHeight", 12f);
        SetRef(zone, "damageSource", ds);
        SetRef(zone, "marker", marker.transform);
        SetRef(zone, "markerFill", fill.transform);
        SetRef(zone, "boulder", boulder.transform);
        SetRef(zone, "dustPrefab", LoadAsset<GameObject>(DustPrefabPath));
        SetRef(zone, "warningClip", LoadAsset<AudioClip>(ClipChargePath));
        SetRef(zone, "impactClip", LoadAsset<AudioClip>(ClipThudPath));
    }

    private static void BuildSweeper(HazDef h, Transform parent, Vector3 pos, float interval)
    {
        GameObject root = NewGO(h.Name, parent, pos);
        var sweeper = root.AddComponent<RotatingSweeper>();
        AudioSource audio = AddHazardAudio(root);
        const float thickness = 0.5f;
        const float barHeight = 0.45f;

        GameObject visual = NewGO("Visual", root.transform);
        MeshChild("Hub", visual.transform, M("LowPolyCylinder"), Mat("WL_HazHub"), Vector3.zero, new Vector3(1f, 0.9f, 1f));
        GameObject ring = MeshChild("HubRing", visual.transform, M("LowPolyCylinder"), Mat("WL_HazPulse"), new Vector3(0f, 0.9f, 0f),
                                    new Vector3(1.15f, 0.08f, 1.15f), null, false);

        // Bar: kinematic Rigidbody + trigger BoxCollider + DamageSource on the rotating child.
        GameObject bar = NewGO("Bar", root.transform);
        bar.transform.localPosition = new Vector3(0f, barHeight, 0f);
        var box = bar.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(h.Param * 2f, thickness, thickness);
        var rb = bar.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        DamageSource ds = AddDamageSource(bar, root, false, 10f, 8f, interval);

        // Visual: six alternating segments over x = -1..1 (scaled by arm length and thickness).
        GameObject barVisual = NewGO("BarVisual", bar.transform);
        barVisual.transform.localScale = new Vector3(h.Param, thickness, thickness);
        for (int i = 0; i < 6; i++)
        {
            float x = -1f + (i + 0.5f) / 3f;
            MeshChild("Segment_" + i, barVisual.transform, M("LowPolyCube"), Mat(i % 2 == 0 ? "WL_HazYellow" : "WL_HazDark"),
                      new Vector3(x, 0f, 0f), new Vector3(1f / 3f, 1f, 1f));
        }

        SetFloat(sweeper, "activationRange", 40f);
        SetFloat(sweeper, "phaseOffset", h.Phase);
        SetString(sweeper, "playerTag", "Player");
        SetRef(sweeper, "audioSource", audio);
        SetFloat(sweeper, "sfxVolume", 0.7f);
        SetFloat(sweeper, "armLength", h.Param);
        SetFloat(sweeper, "barThickness", thickness);
        SetFloat(sweeper, "barHeight", barHeight);
        SetFloat(sweeper, "angularSpeed", h.Speed);
        SetInt(sweeper, "direction", h.Dir);
        SetFloat(sweeper, "spinUpTime", 1.5f);
        SetFloat(sweeper, "startAngle", 0f);
        SetFloat(sweeper, "damage", 10f);
        SetFloat(sweeper, "knockback", 8f);
        SetFloat(sweeper, "contactInterval", interval);
        SetRef(sweeper, "bar", bar.transform);
        SetRef(sweeper, "barVisual", barVisual.transform);
        SetRef(sweeper, "barCollider", box);
        SetRef(sweeper, "damageSource", ds);
        SetRef(sweeper, "pulseRenderer", ring.GetComponent<MeshRenderer>());
    }

    // =====================================================================================================
    // Enemy spawns
    // =====================================================================================================

    private static void BuildEnemySpawns(Transform level)
    {
        Transform spawns = NewGO("EnemySpawns", level).transform;
        GameObject walker = LoadAsset<GameObject>(WalkerPrefabPath);
        GameObject swooper = LoadAsset<GameObject>(SwooperPrefabPath);
        if (walker == null || swooper == null) { Error("enemy prefabs missing"); return; }

        foreach (EncDef enc in Encounters)
        {
            Area a = AreaByKey(enc.Key);
            Transform group = NewGO(enc.Group, spawns).transform;
            foreach (SlotDef s in Slots)
            {
                if (s.Enc != enc.Key) continue;
                // Same convention as the Demo instances: the prefab root sits at ground level (walkers and the swooper's
                // home point), with the slot yaw applied. The swooper lifts itself to its hover height.
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(s.Swooper ? swooper : walker, group);
                inst.name = s.Name;
                inst.transform.SetPositionAndRotation(new Vector3(s.Pos.x, s.GroundY + 0.02f, s.Pos.y), Quaternion.Euler(0f, s.Yaw, 0f));
            }

            var eg = group.gameObject.AddComponent<EncounterGroup>();
            SetInt(eg, "activeCount", enc.ActiveCount);
            SetFloat(eg, "arenaRadius", a.R);
            if (areaRoots.TryGetValue(enc.Key, out Transform t))
            {
                SetRef(eg, "arenaCentre", t.Find("ArenaMarker"));
                SetRef(eg, "entrance", t.Find("Entrance"));
            }
        }
    }

    // =====================================================================================================
    // Rests (heal pickups)
    // =====================================================================================================

    private static void BuildRests(Transform level)
    {
        restsRoot = NewGO("Rests", level).transform;
        AudioClip clip = LoadAsset<AudioClip>(ClipImpactPath);
        foreach (PickupDef p in Pickups)
        {
            GameObject root = NewGO(p.Name, restsRoot, Ground(p.Pos.x, p.Pos.y));
            var sphere = root.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 1.0f;
            sphere.center = new Vector3(0f, 0.8f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            GameObject gem = MeshChild("Gem", root.transform, M("LowPolyGem"), Mat("WL_Pickup"), new Vector3(0f, 0.9f, 0f), new Vector3(0.28f, 0.4f, 0.28f), null, false);
            var hp = root.AddComponent<HealPickup>();
            SetFloat(hp, "healAmount", 25f);
            SetString(hp, "playerTag", "Player");
            SetRef(hp, "visual", gem.transform);
            SetRef(hp, "pickupClip", clip);
        }
    }

    // =====================================================================================================
    // Level end
    // =====================================================================================================

    private static void BuildLevelEnd(Transform level)
    {
        Area end = AreaByKey("End");
        GameObject root = NewGO("LevelEnd", level, Ground(end.C.x, end.C.y));
        var box = root.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(8f, 4f, 8f);
        box.center = new Vector3(0f, 2f, 0f);
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var le = root.AddComponent<LevelEnd>();
        SetString(le, "playerTag", "Player");
        SetString(le, "titleScene", "TitleScreen");
        SetFloat(le, "showDelay", 0.8f);
        SetString(le, "message", "LEVEL COMPLETE");
        SetInt(le, "canvasSortingOrder", 210);

        // Beacon pillar (no collider) with a point light, visible from the final exit.
        Vector3 bp = Ground(-90f, 165f);
        GameObject beacon = NewGO("Beacon", root.transform, bp);
        MeshChild("Pillar", beacon.transform, M("LowPolyCylinder"), Mat("WL_Beacon"), Vector3.zero, new Vector3(0.5f, 8f, 0.5f), null, false);
        GameObject lightGo = NewGO("BeaconLight", beacon.transform);
        lightGo.transform.localPosition = new Vector3(0f, 7f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Hex("#7FE8FF");
        light.range = 22f;
        light.intensity = 3f;
        light.shadows = LightShadows.None;

        // Stone circle: six rocks at r 5 around the centre; the three on the entrance (east) side have no collider.
        Transform circle = NewGO("StoneCircle", root.transform).transform;
        for (int i = 0; i < 6; i++)
        {
            float ang = (30f + i * 60f) * Mathf.Deg2Rad;
            Vector2 p = end.C + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 5f;
            bool front = Mathf.Cos(ang) > 0f;
            MakeRock(circle, "Stone_" + i, Ground(p.x, p.y), 0.85f + 0.1f * (i % 3), Rand(0f, 360f), i, i % 2 == 0, !front, true);
        }
    }

    // =====================================================================================================
    // Player, camera, fog
    // =====================================================================================================

    private static void PositionPlayerAndCamera()
    {
        GameObject player = GameObject.FindWithTag("Player");
        if (player == null) { Error("no object tagged Player in the scene"); return; }
        Vector3 pos = Ground(Route[0].x, Route[0].y, 0.05f);
        Quaternion rot = Quaternion.Euler(0f, 90f, 0f); // the trail runs east
        player.transform.SetPositionAndRotation(pos, rot);

        Camera cam = Camera.main;
        if (cam != null)
            cam.transform.SetPositionAndRotation(pos + rot * new Vector3(0f, 2.4f, -4.5f), Quaternion.Euler(15f, 90f, 0f));
        else Debug.LogWarning(Tag + "no main camera found");
    }

    private static void ApplyFog()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 60f;
        RenderSettings.fogEndDistance = 170f;
        RenderSettings.fogColor = new Color(0.62f, 0.78f, 0.92f, 1f);
    }
    // =====================================================================================================
    // Environment dressing
    // =====================================================================================================

    private sealed class Zone
    {
        public string Key;
        public readonly List<Vector2> Cells = new List<Vector2>();
        public float AreaM2 { get { return Cells.Count; } }
    }

    private static readonly List<Vector2[]> lanes = new List<Vector2[]>();
    private static readonly Dictionary<int, MeshData> tuftChunks = new Dictionary<int, MeshData>();
    private static readonly Dictionary<int, MeshData> pebbleChunks = new Dictionary<int, MeshData>();
    private static readonly Dictionary<int, MeshData>[] flowerChunks =
    {
        new Dictionary<int, MeshData>(), new Dictionary<int, MeshData>(), new Dictionary<int, MeshData>(),
    };
    private static Transform treesRoot, rocksRoot, bushesRoot, detailsRoot, propsRoot, cliffsRoot;
    private static readonly Dictionary<string, Transform> groupCache = new Dictionary<string, Transform>();

    private static void BuildDressing(Transform env)
    {
        collidables.Clear();
        bushCircles.Clear();
        lanes.Clear();
        tuftChunks.Clear();
        pebbleChunks.Clear();
        rimChunks.Clear();
        reedChunks.Clear();
        lilyChunks.Clear();
        foreach (var d in flowerChunks) d.Clear();
        groupCache.Clear();

        treesRoot = NewGO("Trees", env).transform;
        rocksRoot = NewGO("Rocks", env).transform;
        bushesRoot = NewGO("Bushes", env).transform;
        detailsRoot = NewGO("Details", env).transform;
        propsRoot = NewGO("Props", env).transform;
        cliffsRoot = NewGO("BorderCliffs", env).transform;

        // Cover rocks and stone-circle rocks already exist (counted in nRocks); make them block dressing too.
        foreach (CoverDef cv in Cover) collidables.Add(new Circle(cv.Pos.x, cv.Pos.y, 1.4f * cv.Size));
        Area end = AreaByKey("End");
        for (int i = 0; i < 6; i++)
        {
            float ang = (30f + i * 60f) * Mathf.Deg2Rad;
            Vector2 p = end.C + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 5f;
            collidables.Add(new Circle(p.x, p.y, 1.4f));
        }

        // Spawn lanes: each spawn to its arena centre and to its entrance (2 m wide).
        foreach (SlotDef s in Slots)
        {
            Area a = AreaByKey(s.Enc);
            lanes.Add(new[] { s.Pos, a.C });
            lanes.Add(new[] { s.Pos, a.Entrance });
        }

        Dictionary<string, Zone> zones = BuildZones();
        BeginChunkBundle();

        // Tuft budget: scale every zone down uniformly if the densities exceed it.
        float tuftScale = 1f;
        {
            float total = 0f;
            foreach (var kv in zones) total += Densities[kv.Key][3] * kv.Value.AreaM2 / 100f;
            if (total > BudgetTufts) tuftScale = BudgetTufts / total;
            Log("dressing: tuft density total " + Mathf.RoundToInt(total) + " (scale " + tuftScale.ToString("F2") + ")");
        }

        foreach (var kv in zones)
        {
            Zone z = kv.Value;
            float[] d = Densities[z.Key];
            float area = z.AreaM2;
            int trees = Mathf.RoundToInt(d[0] * area / 100f);
            int rocks = Mathf.RoundToInt(d[1] * area / 100f);
            int bushes = Mathf.RoundToInt(d[2] * area / 100f);
            int tufts = Mathf.FloorToInt(d[3] * area / 100f * tuftScale);
            int flowers = Mathf.RoundToInt(d[4] * area / 100f);
            int pebbles = Mathf.RoundToInt(5f * area / 100f);
            if (z.Key == "Start") { trees = 8; rocks = 6; bushes = 10; }
            int coverHere = 0;
            foreach (CoverDef cv in Cover) if (cv.Enc == z.Key) coverHere++;
            rocks = Mathf.Max(0, rocks - coverHere);
            if (z.Key == "End") rocks = 0; // the stone circle is the dressing here

            Transform tp = GroupFor(treesRoot, z.Key);
            Transform rp = GroupFor(rocksRoot, z.Key);
            Transform bp = GroupFor(bushesRoot, z.Key);

            if (z.Key == "Start") PlaceStartTrees(tp, trees);
            else PlaceTrees(z, tp, trees);
            PlaceRocks(z, rp, rocks);
            PlaceBushes(z, bp, bushes);
            PlaceFlowers(z, flowers);
            PlaceTufts(z, tufts);
            PlacePebbles(z, pebbles);
            Log("dressing " + z.Key + ": area " + Mathf.RoundToInt(area) + " m2, targets trees " + trees + " rocks " + rocks + " bushes " + bushes +
                " tufts " + tufts + " flower clusters " + flowers + " pebbles " + pebbles);
        }

        PlaceZoneDetails();
        PlaceBorder();
        BuildDetailChunks();
        AssetDatabase.SaveAssets();
    }

    private static Transform GroupFor(Transform root, string key)
    {
        string id = root.name + "/" + key;
        if (groupCache.TryGetValue(id, out Transform t)) return t;
        string label = key;
        foreach (Area a in Areas) if (a.Key == key) label = a.Label;
        if (key == "Corridors") label = "Corridors";
        t = NewGO(label, root).transform;
        groupCache[id] = t;
        return t;
    }

    private static Dictionary<string, Zone> BuildZones()
    {
        var zones = new Dictionary<string, Zone>();
        foreach (string k in Densities.Keys) zones[k] = new Zone { Key = k };
        for (int gx = (int)TerrainOrigin.x; gx < (int)(TerrainOrigin.x + TerrainSize.x); gx++)
        {
            for (int gz = (int)TerrainOrigin.z; gz < (int)(TerrainOrigin.z + TerrainSize.z); gz++)
            {
                var c = new Vector2(gx + 0.5f, gz + 0.5f);
                string key = null;
                foreach (Area a in Areas)
                {
                    if (Dist(c, a.C) <= a.R + 2f) { key = a.Key; break; }
                }
                if (key == null)
                {
                    float dRc = RouteQuery(c.x, c.y, out float sc);
                    NarrowParams(sc, out float halfC, out float _);
                    if (dRc <= halfC) key = "Corridors";
                }
                if (key != null && InZoneFootprint(c.x, c.y, 1.0f)) key = null;   // never dress water, pits or their banks
                if (key != null) zones[key].Cells.Add(c);
            }
        }
        return zones;
    }

    private static Vector2 RandomCell(Zone z)
    {
        Vector2 c = z.Cells[rng.Next(z.Cells.Count)];
        return c + new Vector2(Rand(-0.5f, 0.5f), Rand(-0.5f, 0.5f));
    }

    // ---- keep-out predicates ----

    private static bool ClearOfHazards(Vector2 p, float r)
    {
        // Fall zones count as hazard ground too (1.5 m margin covers decks, stones and banks).
        foreach (ZoneDef zn in Zones)
            if (DistToZoneBox(p.x, p.y, zn) - r < 1.5f) return false;
        foreach (HazDef h in Hazards)
            if (Dist(p, h.Pos) - h.DressFootprint - r < 1f) return false;
        return true;
    }

    private static bool ClearOfLanes(Vector2 p, float r)
    {
        foreach (Vector2[] l in lanes)
            if (SegDist(p, l[0], l[1]) < 1f + r) return false;
        return true;
    }

    private static bool ClearOfSpawns(Vector2 p, float r, float clearance)
    {
        foreach (SlotDef s in Slots)
            if (Dist(p, s.Pos) - r < clearance) return false;
        return true;
    }

    private static bool ClearOfCircles(List<Circle> list, Vector2 p, float r, float gap)
    {
        foreach (Circle c in list)
        {
            float dx = p.x - c.X, dz = p.y - c.Z;
            float need = r + c.R + gap;
            if (dx * dx + dz * dz < need * need) return false;
        }
        return true;
    }

    // Collidable dressing: >= 3 m + crown from the route, outside 0.8 R of every arena (0.9 R + crown for tall objects in
    // encounter 3 and the final arena), clear of hazards, spawn lanes and spawns, on gentle ground.
    private static bool CollidableOk(Vector2 p, float footprint, float crown, bool tall)
    {
        float reach = Mathf.Max(footprint, crown);
        if (RouteDist(p.x, p.y) < 3f + reach) return false;
        foreach (Area a in Areas)
        {
            float dc = Dist(p, a.C);
            if (dc - footprint < 0.8f * a.R) return false;
            if (tall && a.TallLimit && dc - crown < 0.9f * a.R) return false;
        }
        if (!ClearOfHazards(p, reach)) return false;
        if (!ClearOfLanes(p, footprint)) return false;
        if (!ClearOfSpawns(p, footprint, 4f)) return false;
        if (SlopeDeg(p.x, p.y) > 30f) return false;
        return true;
    }

    // ---- trees ----

    private static readonly Dictionary<Mesh, float> meshRadii = new Dictionary<Mesh, float>();

    // Largest horizontal distance of any vertex from the mesh origin (the true crown reach of a tree).
    private static float MeshRadius(Mesh mesh)
    {
        if (mesh == null) return 0f;
        if (meshRadii.TryGetValue(mesh, out float cached)) return cached;
        float r2 = 0f;
        foreach (Vector3 v in mesh.vertices) r2 = Mathf.Max(r2, v.x * v.x + v.z * v.z);
        float r = Mathf.Sqrt(r2);
        meshRadii[mesh] = r;
        return r;
    }

    private static GameObject MakeTree(Transform parent, Vector2 p, float scale, bool pine)
    {
        GameObject go = NewGO(pine ? "Pine" : "RoundTree", parent);
        go.transform.position = Ground(p.x, p.y, -0.05f);
        go.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        go.transform.localScale = Vector3.one * scale;
        Material foliage = pine ? Mat("WL_Pine") : Mat(rng.NextDouble() < 0.5 ? "WL_CrownA" : "WL_CrownB");
        AddMesh(go, M(pine ? "Tree_Pine" : "Tree_Round"), Mat("WL_Trunk"), foliage);
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.radius = 0.25f;
        cap.height = 2.2f;
        cap.center = new Vector3(0f, 1.1f, 0f);
        MakeStatic(go);
        nTrees++;
        return go;
    }

    private static void PlaceTrees(Zone z, Transform parent, int count)
    {
        int placed = 0;
        for (int attempt = 0; attempt < count * 120 && placed < count; attempt++)
        {
            Vector2 p = RandomCell(z);
            bool pine = rng.NextDouble() < 0.6;
            float s = Rand(0.8f, 1.4f);
            float crown = MeshRadius(M(pine ? "Tree_Pine" : "Tree_Round")) * s + 0.1f;   // true crown reach of the mesh
            if (!CollidableOk(p, 0.3f * s, crown, true)) continue;
            if (!ClearOfCircles(collidables, p, crown * 0.7f, 0.3f)) continue;
            MakeTree(parent, p, s, pine);
            collidables.Add(new Circle(p.x, p.y, crown * 0.7f));
            placed++;
        }
        if (placed < count) Log("dressing " + z.Key + ": placed " + placed + "/" + count + " trees (keep-out rules)");
    }

    // Starting area: a ring of trees at R 11-16 around the centre.
    private static void PlaceStartTrees(Transform parent, int count)
    {
        Area a = AreaByKey("Start");
        int placed = 0;
        for (int attempt = 0; attempt < count * 200 && placed < count; attempt++)
        {
            float ang = Rand(0f, Mathf.PI * 2f);
            float r = Rand(11f, 16f);
            Vector2 p = a.C + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
            bool pine = rng.NextDouble() < 0.5;
            float s = Rand(0.9f, 1.4f);
            float crown = MeshRadius(M(pine ? "Tree_Pine" : "Tree_Round")) * s + 0.1f;
            if (!CollidableOk(p, 0.3f * s, crown, false)) continue;
            if (!ClearOfCircles(collidables, p, crown * 0.7f, 0.3f)) continue;
            MakeTree(parent, p, s, pine);
            collidables.Add(new Circle(p.x, p.y, crown * 0.7f));
            placed++;
        }
        if (placed < count) Log("dressing Start: placed " + placed + "/" + count + " ring trees");
    }

    // ---- rocks (clusters of 1-3) ----

    private static void PlaceRocks(Zone z, Transform parent, int count)
    {
        int placed = 0;
        bool tallZone = z.Key == "E3" || z.Key == "F";
        for (int attempt = 0; attempt < count * 150 && placed < count; attempt++)
        {
            Vector2 centre = RandomCell(z);
            int inCluster = Mathf.Min(count - placed, rng.Next(1, 4));
            for (int k = 0; k < inCluster; k++)
            {
                Vector2 p = centre + new Vector2(Rand(-1.2f, 1.2f), Rand(-1.2f, 1.2f));
                float size = z.Key == "Start" ? (placed < 2 ? Rand(1.4f, 1.8f) : Rand(0.6f, 0.9f)) : Rand(0.6f, tallZone ? 1.4f : 2.0f);
                float fp = 1.4f * size;
                if (!CollidableOk(p, fp, fp, false)) continue;
                if (!ClearOfCircles(collidables, p, fp, 0.2f)) continue;
                MakeRock(parent, "Rock", Ground(p.x, p.y), size, Rand(0f, 360f), rng.Next(0, 3), rng.NextDouble() < 0.5, true, true);
                collidables.Add(new Circle(p.x, p.y, fp));
                placed++;
            }
        }
        if (placed < count) Log("dressing " + z.Key + ": placed " + placed + "/" + count + " rocks (keep-out rules)");
    }

    // ---- bushes (no collider) ----

    private static void PlaceBushes(Zone z, Transform parent, int count)
    {
        int placed = 0;
        for (int attempt = 0; attempt < count * 80 && placed < count; attempt++)
        {
            Vector2 p = RandomCell(z);
            float s = Rand(0.8f, 1.3f);
            float r = 0.8f * s;
            if (RouteDist(p.x, p.y) < 3.3f + r) continue;
            if (!ClearOfHazards(p, r)) continue;
            if (!ClearOfCircles(bushCircles, p, r, 0.4f)) continue;
            if (!ClearOfCircles(collidables, p, r, 0.1f)) continue;
            GameObject go = NewGO("Bush", parent);
            go.transform.position = Ground(p.x, p.y, -0.05f);
            go.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
            go.transform.localScale = Vector3.one * s;
            AddMesh(go, M("Bush_" + (char)('A' + rng.Next(0, 3))), Mat("WL_Bush"));
            MakeStatic(go);
            bushCircles.Add(new Circle(p.x, p.y, r));
            nBushes++;
            placed++;
        }
    }

    // ---- details: tufts, flowers, pebbles, combined per 40 m chunk ----

    private static MeshData Chunk(Dictionary<int, MeshData> dict, Vector2 p)
    {
        int cx = Mathf.FloorToInt((p.x - TerrainOrigin.x) / 40f);
        int cz = Mathf.FloorToInt((p.y - TerrainOrigin.z) / 40f);
        int key = cx * 100 + cz;
        if (!dict.TryGetValue(key, out MeshData md))
        {
            md = new MeshData(1);
            dict[key] = md;
        }
        return md;
    }

    private static void AppendMesh(MeshData dst, Mesh src, Matrix4x4 m)
    {
        Vector3[] v = src.vertices;
        Vector3[] n = src.normals;
        int[] t = src.GetTriangles(0);
        for (int i = 0; i < t.Length; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2];
            Vector3 na = m.MultiplyVector(n[a]).normalized;
            int idx = dst.V.Count;
            dst.V.Add(m.MultiplyPoint3x4(v[a])); dst.V.Add(m.MultiplyPoint3x4(v[b])); dst.V.Add(m.MultiplyPoint3x4(v[c]));
            dst.N.Add(na); dst.N.Add(m.MultiplyVector(n[b]).normalized); dst.N.Add(m.MultiplyVector(n[c]).normalized);
            dst.UV.Add(new Vector2(0f, 0f)); dst.UV.Add(new Vector2(1f, 0f)); dst.UV.Add(new Vector2(0.5f, 1f));
            dst.Sub[0].Add(idx); dst.Sub[0].Add(idx + 1); dst.Sub[0].Add(idx + 2);
        }
    }

    private static bool DetailOk(Vector2 p, float minRouteDist)
    {
        if (RouteDist(p.x, p.y) < minRouteDist) return false;
        return ClearOfHazards(p, 0f);
    }

    private static void PlaceTufts(Zone z, int count)
    {
        Mesh tuft = M("GrassTuft");
        int placed = 0;
        for (int attempt = 0; attempt < count * 4 && placed < count; attempt++)
        {
            Vector2 p = RandomCell(z);
            if (!DetailOk(p, 2.8f)) continue;
            float s = Rand(0.8f, 1.4f);
            Matrix4x4 m = TRS(Ground(p.x, p.y, -0.02f), Quaternion.Euler(0f, Rand(0f, 360f), 0f), new Vector3(s, s * Rand(0.8f, 1.2f), s));
            AppendMesh(Chunk(tuftChunks, p), tuft, m);
            nTufts++;
            placed++;
        }
    }

    private static void PlaceFlowers(Zone z, int clusters)
    {
        Prim octa = MakeOctahedron();
        int placed = 0;
        for (int attempt = 0; attempt < clusters * 20 && placed < clusters; attempt++)
        {
            Vector2 p = RandomCell(z);
            if (!DetailOk(p, 2.8f)) continue;
            int colour = rng.Next(0, 3);
            for (int i = 0; i < 5; i++)
            {
                Vector2 q = p + new Vector2(Rand(-0.45f, 0.45f), Rand(-0.45f, 0.45f));
                float hy = Rand(0.16f, 0.3f);
                Matrix4x4 m = TRS(Ground(q.x, q.y, hy), Quaternion.Euler(0f, Rand(0f, 90f), 0f), new Vector3(0.055f, 0.045f, 0.055f));
                Chunk(flowerChunks[colour], q).AddPrim(octa, m, 0);
                nFlowers++;
            }
            placed++;
        }
    }

    private static void PlacePebbles(Zone z, int count)
    {
        Prim octa = MakeOctahedron();
        int placed = 0;
        for (int attempt = 0; attempt < count * 6 && placed < count; attempt++)
        {
            Vector2 p = RandomCell(z);
            if (!DetailOk(p, 2.0f)) continue;
            float size = Rand(0.1f, 0.2f) * 0.5f;
            Matrix4x4 m = TRS(Ground(p.x, p.y, size * 0.2f), Quaternion.Euler(Rand(0f, 30f), Rand(0f, 360f), Rand(0f, 30f)),
                              new Vector3(size, size * 0.6f, size * Rand(0.7f, 1f)));
            Chunk(pebbleChunks, p).AddPrim(octa, m, 0);
            nPebbles++;
            placed++;
        }
    }

    private static void BuildDetailChunks()
    {
        EmitChunks(tuftChunks, "Tufts", "WL_GrassTuft", false, true);
        EmitChunks(flowerChunks[0], "FlowersYellow", "WL_FlowerYellow", false, false);
        EmitChunks(flowerChunks[1], "FlowersWhite", "WL_FlowerWhite", false, false);
        EmitChunks(flowerChunks[2], "FlowersPink", "WL_FlowerPink", false, false);
        EmitChunks(pebbleChunks, "Pebbles", "WL_RockLight", false, false);
        EmitChunks(rimChunks, "PitRimStones", "WL_RockDark", false, false);
        EmitChunks(reedChunks, "Reeds", "WL_Reed", false, false);
        EmitChunks(lilyChunks, "LilyPads", "WL_Lily", false, false);
    }

    // ---- water and pit details: rim stones around pits, reeds on water banks, lily pads (no colliders) ----

    private static readonly Dictionary<int, MeshData> rimChunks = new Dictionary<int, MeshData>();
    private static readonly Dictionary<int, MeshData> reedChunks = new Dictionary<int, MeshData>();
    private static readonly Dictionary<int, MeshData> lilyChunks = new Dictionary<int, MeshData>();

    private static void PlaceZoneDetails()
    {
        Prim ico = MakeIco(0, 0.15f, 7);        // 20 triangles
        Prim cone = MakeCone(5, 1f, 1f, false);
        Prim disc = MakeDisc(10, 0f);
        int rims = 0, reeds = 0, lilies = 0;
        foreach (ZoneDef z in Zones)
        {
            if (z.Kind == ZKind.Pit)
            {
                // 0.3 m non-colliding rock lip around the hole (hides the jagged cell edges); not on the deck.
                float zA = TerrainOrigin.z + z.IzA * CellZ, zB = TerrainOrigin.z + (z.IzB + 1) * CellZ;
                foreach (float xEdge in new[] { z.HoleX0, z.HoleX1 })
                {
                    float side = Mathf.Approximately(xEdge, z.HoleX0) ? -1f : 1f;
                    for (float zz = zA + 0.4f; zz < zB; zz += Rand(0.7f, 1.1f))
                    {
                        if (z.Bridge && Mathf.Abs(zz - z.Row) < 1.4f) continue;
                        float s = Rand(0.15f, 0.3f);
                        float x = xEdge + side * Rand(0.05f, 0.2f);
                        Matrix4x4 m = TRS(new Vector3(x, HeightAt(x, zz) + s * 0.25f, zz), Quaternion.Euler(0f, Rand(0f, 360f), 0f), new Vector3(s * 1.7f, s * 0.9f, s * 1.3f));
                        Chunk(rimChunks, new Vector2(x, zz)).AddPrim(ico, m, 0);
                        rims++;
                    }
                }
                continue;
            }

            // reeds on the banks (never within 2.2 m of the route line) and lily pads on the surface
            var bankEdges = new List<Vector2>();
            if (z.Ellipse)
            {
                for (int k = 0; k < 360; k += 22)
                {
                    float ang = k * Mathf.Deg2Rad;
                    bankEdges.Add(z.EC + new Vector2(Mathf.Cos(ang) * (z.ERx + 0.5f), Mathf.Sin(ang) * (z.ERz + 0.5f)));
                }
            }
            else if (z.HoleX1 - z.HoleX0 > 3f)
            {
                foreach (float off in new[] { -3.2f, -3.7f, 3.2f, 3.7f })
                {
                    bankEdges.Add(new Vector2(WaterWestEdge(z) - 0.3f, z.Row + off));
                    bankEdges.Add(new Vector2(WaterEastEdge(z) + 0.3f, z.Row + off));
                }
            }
            foreach (Vector2 b in bankEdges)
            {
                if (!ClearOfHazards(b, 0f) && !z.Ellipse) { /* keep reeds even in the margin: they have no collider */ }
                for (int k = 0; k < 4; k++)
                {
                    Vector2 q = b + new Vector2(Rand(-0.35f, 0.35f), Rand(-0.35f, 0.35f));
                    if (!z.Ellipse && Mathf.Abs(q.y - z.Row) < 2.2f) continue;
                    float h = Rand(0.8f, 1.3f);
                    Matrix4x4 m = TRS(new Vector3(q.x, HeightAt(q.x, q.y) - 0.02f, q.y), Quaternion.Euler(Rand(-8f, 8f), 0f, Rand(-8f, 8f)), new Vector3(0.05f, h, 0.05f));
                    Chunk(reedChunks, q).AddPrim(cone, m, 0);
                    reeds++;
                }
            }

            if (z.Ellipse || z.HoleX1 - z.HoleX0 > 3f)
            {
                int wanted = z.Ellipse ? 18 : 8;
                for (int attempt = 0; attempt < wanted * 12 && wanted > 0; attempt++)
                {
                    float x, zz;
                    if (z.Ellipse)
                    {
                        float ang = Rand(0f, Mathf.PI * 2f), rr = Mathf.Sqrt(Rand(0f, 1f)) * 0.8f;
                        x = z.EC.x + Mathf.Cos(ang) * z.ERx * rr;
                        zz = z.EC.y + Mathf.Sin(ang) * z.ERz * rr;
                    }
                    else
                    {
                        x = Rand(z.HoleX0 + 0.6f, z.HoleX1 - 0.6f);
                        zz = z.Row + Rand(-3.0f, 3.0f);
                        if (z.Name == "Pond" && (Mathf.Abs(zz - (z.Row + 2.5f)) < 1.3f || Mathf.Abs(zz - (z.Row - 2.5f)) < 1.3f)) continue;
                        if (z.Name == "WS" && Mathf.Abs(zz - z.Row) < 3.4f && x > WaterWestEdge(z) + 1.2f && x < WaterEastEdge(z) - 1.2f) continue;
                    }
                    float r = Rand(0.25f, 0.45f);
                    Matrix4x4 m = TRS(new Vector3(x, z.SurfaceY + 0.02f, zz), Quaternion.Euler(0f, Rand(0f, 360f), 0f), new Vector3(r, 1f, r));
                    Chunk(lilyChunks, new Vector2(x, zz)).AddPrim(disc, m, 0);
                    lilies++;
                    if (--wanted == 0) break;
                }
            }
        }
        Log("zone details: " + rims + " rim stones, " + reeds + " reeds, " + lilies + " lily pads");
    }

    private static void EmitChunks(Dictionary<int, MeshData> dict, string prefix, string material, bool castShadows, bool receiveShadows)
    {
        Transform parent = NewGO(prefix, detailsRoot).transform;
        foreach (var kv in dict)
        {
            if (kv.Value.V.Count == 0) continue;
            string name = prefix + "_" + (kv.Key / 100) + "_" + (kv.Key % 100);
            Mesh mesh = AddChunkMesh(kv.Value.ToMesh(name));
            GameObject go = NewGO(name, parent);
            MeshRenderer r = AddMesh(go, mesh, Mat(material));
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receiveShadows;
            MakeStatic(go);
        }
    }

    // ---- border: pine tree line and cliff-top rock walls ----

    private static void PlaceBorder()
    {
        Transform treeParent = GroupFor(treesRoot, "Border");
        Transform rockParent = cliffsRoot;

        // Pine line along the top of the cliffs (band 9 m .. 9 m + stride beyond the playable mask).
        float stride = 2.5f;
        List<Vector3> pines;
        while (true)
        {
            pines = new List<Vector3>();
            for (float gx = TerrainOrigin.x + 4f; gx < TerrainOrigin.x + TerrainSize.x - 4f; gx += stride)
            {
                for (float gz = TerrainOrigin.z + 4f; gz < TerrainOrigin.z + TerrainSize.z - 4f; gz += stride)
                {
                    float x = gx + Rand(-0.35f, 0.35f) * stride;
                    float z = gz + Rand(-0.35f, 0.35f) * stride;
                    float dm = MaskDistance(x, z);
                    if (dm < 9f || dm > 9f + stride) continue;
                    if (SlopeDeg(x, z) > 35f) continue;
                    pines.Add(new Vector3(x, Rand(0.9f, 1.7f), z));
                }
            }
            if (nTrees + pines.Count <= BudgetTrees - 10 || stride > 8f) break;
            stride += 0.25f;
        }
        foreach (Vector3 p in pines) MakeTree(treeParent, new Vector2(p.x, p.z), p.y, true);
        Log("dressing Border: " + pines.Count + " pines (stride " + stride.ToString("F2") + " m)");

        // Cliff-top rock walls: stretched rocks (6-10 m long) along the cliff, oriented along the contour.
        float rockStride = 7f;
        List<Vector4> walls;
        while (true)
        {
            walls = new List<Vector4>();
            for (float gx = TerrainOrigin.x + 4f; gx < TerrainOrigin.x + TerrainSize.x - 4f; gx += rockStride)
            {
                for (float gz = TerrainOrigin.z + 4f; gz < TerrainOrigin.z + TerrainSize.z - 4f; gz += rockStride)
                {
                    float x = gx + Rand(-0.4f, 0.4f) * rockStride;
                    float z = gz + Rand(-0.4f, 0.4f) * rockStride;
                    float dm = MaskDistance(x, z);
                    if (dm < 4.5f || dm > 4.5f + rockStride) continue;
                    const float e = 0.8f;
                    float gdx = MaskDistance(x + e, z) - MaskDistance(x - e, z);
                    float gdz = MaskDistance(x, z + e) - MaskDistance(x, z - e);
                    Vector2 grad = new Vector2(gdx, gdz);
                    if (grad.sqrMagnitude < 1e-6f) continue;
                    Vector2 tangent = new Vector2(-grad.y, grad.x).normalized;
                    walls.Add(new Vector4(x, z, Mathf.Atan2(-tangent.y, tangent.x) * Mathf.Rad2Deg, Rand(6f, 10f)));
                }
            }
            if (nRocks + walls.Count <= BudgetRocks - 20 || rockStride > 14f) break;
            rockStride += 0.5f;
        }
        int w = 0;
        foreach (Vector4 wall in walls)
        {
            Vector3 stretch = new Vector3(wall.w * 0.5f, Rand(1.2f, 2.0f), Rand(1.4f, 2.2f));
            MakeRock(rockParent, "CliffRock_" + (w++), Ground(wall.x, wall.y), 1f, wall.z, w % 3, w % 2 == 0, true, true, stretch);
        }
        Log("dressing BorderCliffs: " + walls.Count + " cliff rocks (stride " + rockStride.ToString("F1") + " m)");
    }

    // =====================================================================================================
    // Build settings and the title screen
    // =====================================================================================================

    private static void ConfigureBuildSettingsAndTitle(Scene wilderness)
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(TitleScenePath, true),
            new EditorBuildSettingsScene(DemoScenePath, true),
            new EditorBuildSettingsScene(WildScenePath, true),
        };
        Log("build settings: TitleScreen 0, Demo 1, Wilderness 2");

        Scene title = EditorSceneManager.OpenScene(TitleScenePath, OpenSceneMode.Single);
        var ts = Object.FindAnyObjectByType<TitleScreen>();
        string current = null;
        if (ts == null) Error("no TitleScreen component in " + TitleScenePath);
        else
        {
            current = GetString(ts, "gameScene");
            if (current != "Wilderness")
            {
                SetString(ts, "gameScene", "Wilderness");
                EditorSceneManager.MarkSceneDirty(title);
                EditorSceneManager.SaveScene(title);
                Log("TitleScreen.gameScene '" + current + "' -> 'Wilderness'");
            }
            current = GetString(ts, "gameScene");
        }

        // Leave the Wilderness scene open (menu runs) after reading back the title screen value.
        EditorSceneManager.OpenScene(WildScenePath, OpenSceneMode.Single);

        var scenes = EditorBuildSettings.scenes;
        bool order = scenes.Length >= 3
                     && scenes[0].path == TitleScenePath && scenes[1].path == DemoScenePath && scenes[2].path == WildScenePath
                     && scenes[0].enabled && scenes[1].enabled && scenes[2].enabled;
        Check("V13 Wiring (build settings, title)", order && current == "Wilderness",
              "build order [" + (scenes.Length > 2 ? scenes[0].path + ", " + scenes[1].path + ", " + scenes[2].path : "short") + "], TitleScreen.gameScene='" + current + "'");
    }

    private static void LogSummary()
    {
        Log("counts: trees " + nTrees + ", rocks " + nRocks + ", bushes " + nBushes + ", tufts " + nTufts +
            ", flower heads " + nFlowers + ", pebbles " + nPebbles);
    }

    // =====================================================================================================
    // Validation (V1-V14, N1-N12)
    // =====================================================================================================

    // A collider that counts as level scenery for the clearance checks: not terrain, not a trigger, not the player or an
    // enemy, and not a crossing (stones, logs, decks and the island are checked by N1/N3/N5).
    private static bool IsScenery(Collider c)
    {
        if (c == null || c is TerrainCollider || c.isTrigger) return false;
        if (c.GetComponentInParent<PlayerHealth>() != null) return false;
        if (c.GetComponentInParent<EnemyChaser>() != null) return false;
        if (c.GetComponentInParent<SwooperController>() != null) return false;
        if (crossingsRoot != null && c.transform.IsChildOf(crossingsRoot)) return false;
        return true;
    }

    private static bool AnyScenery(Collider[] cols, out string name)
    {
        foreach (Collider c in cols)
            if (IsScenery(c)) { name = c.name; return true; }
        name = null;
        return false;
    }

    private static bool AnyScenery(RaycastHit[] hits, out string name)
    {
        foreach (RaycastHit h in hits)
            if (IsScenery(h.collider)) { name = h.collider.name; return true; }
        name = null;
        return false;
    }

    private static float WorstSlopeRing(Vector2 c, float r)
    {
        float worst = SlopeDeg(c.x, c.y);
        for (int k = 0; k < 8; k++)
        {
            float ang = k * 45f * Mathf.Deg2Rad;
            worst = Mathf.Max(worst, SlopeDeg(c.x + Mathf.Cos(ang) * r, c.y + Mathf.Sin(ang) * r));
        }
        return worst;
    }

    // Longest circular run of safe start times (seconds) of a walker crossing a bridge, and the safe fraction.
    private static float SafeWindow(BridgeRockfall rf, float speed, out float safeFraction)
    {
        float period = rf.Period;
        BridgeRockfall.Slot[] slots = rf.Slots;
        float reach = rf.ImpactRadius + 0.35f;
        const float step = 0.02f;
        int n = Mathf.RoundToInt(period / step);
        var safe = new bool[n];
        int safeCount = 0;
        for (int i = 0; i < n; i++)
        {
            float tau = i * step;
            bool ok = true;
            float travel = rf.Length / speed;
            for (int j = 0; j < slots.Length && ok; j++)
            {
                // impact times of slot j that fall inside [tau, tau + travel]
                int kMin = Mathf.CeilToInt((tau - slots[j].impactTime) / period);
                for (int k = kMin; ; k++)
                {
                    float t = slots[j].impactTime + k * period;
                    if (t > tau + travel) break;
                    float pos = speed * (t - tau);
                    if (Mathf.Abs(pos - slots[j].s) < reach) { ok = false; break; }
                }
            }
            safe[i] = ok;
            if (ok) safeCount++;
        }
        safeFraction = safeCount / (float)n;
        int best = 0, run = 0;
        for (int i = 0; i < 2 * n; i++)
        {
            if (safe[i % n]) { run++; best = Mathf.Max(best, Mathf.Min(run, n)); }
            else run = 0;
        }
        return best * step;
    }

    private static Collider[] ZoneBoxOverlap(ZoneDef z)
    {
        Vector2 c = z.Centre;
        return Physics.OverlapBox(new Vector3(c.x, z.TriggerTop - 3f, c.y), new Vector3((z.XMax - z.XMin) * 0.5f, 3f, (z.ZMax - z.ZMin) * 0.5f),
                                  Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
    }

    private static void Validate(GameObject level)
    {
        Transform lt = level.transform;
        var terrain = level.GetComponentInChildren<Terrain>();
        TerrainCollider tc = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
        if (tc == null) { Check("V1 Placement", false, "no TerrainCollider"); return; }

        var spawnObjs = new List<Transform>();
        foreach (EnemyChaser e in level.GetComponentsInChildren<EnemyChaser>(true)) spawnObjs.Add(e.transform);
        foreach (SwooperController s in level.GetComponentsInChildren<SwooperController>(true)) spawnObjs.Add(s.transform);
        GameObject player = GameObject.FindWithTag("Player");
        Transform levelEnd = lt.Find("LevelEnd");
        float arcLen = RouteLength;

        // ---- V1 placement ----
        {
            var points = new List<KeyValuePair<string, Vector3>>();
            foreach (Transform t in spawnObjs) points.Add(new KeyValuePair<string, Vector3>(t.name, t.position));
            foreach (SpikePatch sp in level.GetComponentsInChildren<SpikePatch>(true)) points.Add(new KeyValuePair<string, Vector3>(sp.name, sp.transform.position));
            foreach (FallingRockZone rz in level.GetComponentsInChildren<FallingRockZone>(true)) points.Add(new KeyValuePair<string, Vector3>(rz.name, rz.transform.position));
            foreach (RotatingSweeper sw in level.GetComponentsInChildren<RotatingSweeper>(true)) points.Add(new KeyValuePair<string, Vector3>(sw.name, sw.transform.position));
            foreach (RespawnAnchor ra in level.GetComponentsInChildren<RespawnAnchor>(true)) points.Add(new KeyValuePair<string, Vector3>(ra.name, ra.transform.position));
            foreach (HealPickup hp in level.GetComponentsInChildren<HealPickup>(true)) points.Add(new KeyValuePair<string, Vector3>(hp.name, hp.transform.position));
            if (player != null) points.Add(new KeyValuePair<string, Vector3>("PlayerStart", player.transform.position));
            if (levelEnd != null) points.Add(new KeyValuePair<string, Vector3>("LevelEnd", levelEnd.position));
            int bad = 0;
            float worst = 0f;
            foreach (var kv in points)
            {
                Vector3 p = kv.Value;
                bool inside = p.x >= -105f && p.x <= 105f && p.z >= -25f && p.z <= 205f;
                float dy;
                if (kv.Key == "WS_Spike")
                {
                    // the plate sits on the island, not on terrain: check the first solid collider under it
                    dy = Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit ih, 20f, ~0, QueryTriggerInteraction.Ignore) ? Mathf.Abs(ih.point.y - p.y) : float.MaxValue;
                }
                else dy = tc.Raycast(new Ray(p + Vector3.up * 60f, Vector3.down), out RaycastHit hit, 200f) ? Mathf.Abs(hit.point.y - p.y) : float.MaxValue;
                worst = Mathf.Max(worst, dy == float.MaxValue ? 99f : dy);
                if (!inside || dy > 0.15f) { bad++; Debug.LogWarning(Tag + "V1 " + kv.Key + " at " + p + " inside=" + inside + " dy=" + dy); }
            }
            // fall zones, pits and bridges: inside the terrain only
            foreach (FallZone fz in level.GetComponentsInChildren<FallZone>(true))
            {
                Vector3 p = fz.transform.position;
                if (!(p.x >= -105f && p.x <= 105f && p.z >= -25f && p.z <= 205f)) { bad++; Debug.LogWarning(Tag + "V1 zone " + fz.name + " outside"); }
            }
            Check("V1 Placement", bad == 0 && points.Count > 0, points.Count + " objects (+" + Zones.Length + " zones), worst terrain dy " + worst.ToString("F3") + " m, bad " + bad);
        }

        // ---- V2 arena flatness and slabs ----
        {
            var r = new System.Random(Seed + 2);
            float worst = 0f;
            foreach (Area a in Areas)
            {
                for (int i = 0; i < 64; i++)
                {
                    float ang = (float)r.NextDouble() * Mathf.PI * 2f;
                    float rad = Mathf.Sqrt((float)r.NextDouble()) * 0.85f * a.R;
                    Vector2 p = a.C + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    if (InZoneFootprint(p.x, p.y, 0.5f)) continue; // basin interior
                    worst = Mathf.Max(worst, SlopeDeg(p.x, p.y));
                }
            }
            float worstSlab = 0f;
            int slabSamples = 0;
            foreach (ZoneDef z in Zones)
            {
                if (!z.OnRoute) continue;
                float half = (z.X1 - z.X0) * 0.5f;
                for (float s = z.SMid - half - 20f; s <= z.SMid + half + 20f; s += 1f)
                {
                    Vector2 p = RoutePoint(s, out Vector2 dir);
                    if (InZoneFootprint(p.x, p.y, 1.0f, false)) continue;
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    for (int k = -1; k <= 1; k++)
                    {
                        Vector2 q = p + perp * (2f * k);
                        worstSlab = Mathf.Max(worstSlab, SlopeDeg(q.x, q.y));
                        slabSamples++;
                    }
                }
            }
            Check("V2 Arena flatness", worst < 5f && worstSlab < 5f, "arenas max " + worst.ToString("F2") + " deg (64 samples x " + Areas.Length + "), slabs 20 m either side of every zone max " +
                  worstSlab.ToString("F2") + " deg over " + slabSamples + " samples (limit < 5)");
        }

        // ---- V3 route slope ----
        {
            float max = 0f, sum = 0f;
            int n = 0;
            Vector2 worstAt = Vector2.zero;
            for (float s = 0f; s <= arcLen; s += 1f)
            {
                Vector2 p = RoutePoint(s, out Vector2 dir);
                Vector2 perp = new Vector2(-dir.y, dir.x);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 q = p + perp * (2f * k);
                    if (InZoneFootprint(q.x, q.y, 0.5f, false)) continue;
                    float sl = SlopeDeg(q.x, q.y);
                    if (sl > max) { max = sl; worstAt = q; }
                    sum += sl;
                    n++;
                }
            }
            float mean = sum / Mathf.Max(1, n);
            Check("V3 Route slope", max <= 20f && mean <= 12f, "max " + max.ToString("F2") + " deg at " + worstAt + ", mean " + mean.ToString("F2") + " deg over " + n + " samples outside the zones (limits 20 / 12)");
        }

        // ---- V4 route clearance, V5 corridor width, V10 keep-out near the route ----
        {
            int hits4 = 0, samples4 = 0, hits5 = 0, samples5 = 0, hits10 = 0, samples10 = 0;
            string first4 = null, first5 = null, first10 = null;
            for (float s = 0f; s <= arcLen; s += 0.5f)
            {
                Vector2 p = RoutePoint(s, out Vector2 dir);
                if (InZoneFootprint(p.x, p.y, 0.5f, false)) continue;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 q = p + perp * (1.5f * k);
                    float y = HeightAt(q.x, q.y);
                    Collider[] cols = Physics.OverlapCapsule(new Vector3(q.x, y + 0.5f, q.y), new Vector3(q.x, y + 1.3f, q.y), 0.5f, ~0, QueryTriggerInteraction.Ignore);
                    samples4++;
                    if (AnyScenery(cols, out string n4)) { hits4++; if (first4 == null) first4 = n4 + "@" + q; }
                }
                if (Mathf.Repeat(s, 1f) < 0.01f)
                {
                    float gy = HeightAt(p.x, p.y);
                    Vector3 origin = new Vector3(p.x, gy + 1f, p.y);
                    foreach (float sign in new[] { -1f, 1f })
                    {
                        Vector3 dir3 = new Vector3(perp.x, 0f, perp.y) * sign;
                        samples5++;
                        if (AnyScenery(Physics.RaycastAll(origin, dir3, 3f, ~0, QueryTriggerInteraction.Ignore), out string n5))
                        {
                            hits5++;
                            if (first5 == null) first5 = n5 + "@" + p;
                        }
                    }
                    samples10++;
                    Collider[] near = Physics.OverlapSphere(new Vector3(p.x, gy + 0.3f, p.y), 3f, ~0, QueryTriggerInteraction.Ignore);
                    if (AnyScenery(near, out string n10)) { hits10++; if (first10 == null) first10 = n10 + "@" + p; }
                }
            }
            Check("V4 Route clearance", hits4 == 0, samples4 + " capsule samples (structures checked by N1/N5), scenery hits " + hits4 + (first4 != null ? " first " + first4 : ""));
            Check("V5 Corridor width", hits5 == 0, samples5 + " side rays (3 m), scenery hits " + hits5 + (first5 != null ? " first " + first5 : ""));
            Check("V10 Keep-out (route)", hits10 == 0, samples10 + " samples, collidable dressing within 3 m of centreline: " + hits10 + (first10 != null ? " first " + first10 : ""));
        }

        // ---- V6 enemy spacing (+ 25 m from every fall zone except the knock-in walkers) ----
        {
            var issues = new List<string>();
            float minSame = float.MaxValue, minDiff = float.MaxValue, minZone = float.MaxValue;
            for (int i = 0; i < Slots.Length; i++)
            {
                SlotDef a = Slots[i];
                Area area = AreaByKey(a.Enc);
                float dEntrance = Dist(a.Pos, area.Entrance);
                if (dEntrance < (a.Swooper ? 23f : 18f)) issues.Add(a.Name + " entrance " + dEntrance.ToString("F1"));
                if (Dist(a.Pos, Route[0]) < 20f) issues.Add(a.Name + " near player start");
                if (Dist(a.Pos, area.PrevExit) < 20f) issues.Add(a.Name + " near previous exit " + Dist(a.Pos, area.PrevExit).ToString("F1"));
                foreach (ZoneDef zn in Zones)
                {
                    float dz = DistToZoneBox(a.Pos.x, a.Pos.y, zn);
                    if (!a.KnockIn) minZone = Mathf.Min(minZone, dz);
                    if (!a.KnockIn && dz < 25f) issues.Add(a.Name + " is " + dz.ToString("F1") + " m from fall zone " + zn.Name);
                }
                for (int j = i + 1; j < Slots.Length; j++)
                {
                    SlotDef b = Slots[j];
                    float d = Dist(a.Pos, b.Pos);
                    if (a.Enc == b.Enc) { minSame = Mathf.Min(minSame, d); if (d < 10f) issues.Add(a.Name + "-" + b.Name + " " + d.ToString("F1")); }
                    else { minDiff = Mathf.Min(minDiff, d); if (d < 25f) issues.Add(a.Name + "-" + b.Name + " " + d.ToString("F1")); }
                }
            }
            Check("V6 Enemy spacing", issues.Count == 0, "min same-encounter " + minSame.ToString("F1") + " m (>=10), min cross-encounter " + minDiff.ToString("F1") + " m (>=25), min distance to a fall zone " +
                  minZone.ToString("F1") + " m (>=25, knock-in walkers excepted)" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- V7 enemy lanes ----
        {
            int hits = 0, samples = 0;
            string first = null;
            foreach (SlotDef s in Slots)
            {
                Area a = AreaByKey(s.Enc);
                foreach (Vector2 target in new[] { a.C, a.Entrance })
                {
                    float len = Dist(s.Pos, target);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(len / 0.5f));
                    for (int i = 0; i <= steps; i++)
                    {
                        Vector2 p = Vector2.Lerp(s.Pos, target, i / (float)steps);
                        float y = HeightAt(p.x, p.y);
                        Collider[] cols = Physics.OverlapCapsule(new Vector3(p.x, y + 0.6f, p.y), new Vector3(p.x, y + 1.3f, p.y), 0.5f, ~0, QueryTriggerInteraction.Ignore);
                        samples++;
                        if (AnyScenery(cols, out string nm)) { hits++; if (first == null) first = s.Name + " blocked by " + nm + "@" + p; }
                    }
                }
            }
            Check("V7 Enemy lanes", hits == 0, samples + " capsule samples, scenery hits " + hits + (first != null ? " first " + first : ""));
        }

        // ---- V8 swooper clearance ----
        {
            int bad = 0;
            string first = null;
            foreach (SwooperController sw in level.GetComponentsInChildren<SwooperController>(true))
            {
                float hover = GetFloat(sw, "hoverHeight");
                if (float.IsNaN(hover)) hover = 4f;
                Vector3 p = sw.transform.position + Vector3.up * hover;
                bool ok = true;
                if (AnyScenery(Physics.SphereCastAll(p, 0.7f, Vector3.up, 10f, ~0, QueryTriggerInteraction.Ignore), out string n1)) { ok = false; first = first ?? sw.name + " up " + n1; }
                for (int i = 0; i < 8; i++)
                {
                    float ang = i * 45f * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    if (AnyScenery(Physics.SphereCastAll(p, 0.5f, dir, 4f, ~0, QueryTriggerInteraction.Ignore), out string n2)) { ok = false; first = first ?? sw.name + " side " + n2; }
                }
                if (!tc.Raycast(new Ray(p, Vector3.down), out RaycastHit down, 12f))
                {
                    ok = false;
                    first = first ?? sw.name + " no terrain within 12 m below hover point";
                }
                if (!ok) bad++;
            }
            // No crown renderer above 3 m inside 0.9 R of the swooper and final arenas.
            int crowns = 0;
            foreach (MeshRenderer r in treesRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds b = r.bounds;
                Vector3 tp = r.transform.position;
                float top = b.max.y - HeightAt(tp.x, tp.z);
                if (top <= 3f) continue;
                var mf = r.GetComponent<MeshFilter>();
                float crownR = (mf != null ? MeshRadius(mf.sharedMesh) : 0f) * r.transform.lossyScale.x;
                foreach (Area a in Areas)
                {
                    if (!a.TallLimit) continue;
                    float dcr = Dist(new Vector2(tp.x, tp.z), a.C);
                    if (dcr - crownR < 0.9f * a.R)
                    {
                        crowns++;
                        first = first ?? r.name + " crown in " + a.Key;
                        Debug.LogWarning(Tag + "V8 crown: " + r.name + " at " + tp + " distance to " + a.Key + " centre " + dcr.ToString("F2") + ", crown radius " + crownR.ToString("F2"));
                    }
                }
            }
            Check("V8 Swooper clearance", bad == 0 && crowns == 0, "swoopers failing " + bad + ", crowns above 3 m inside 0.9 R: " + crowns + (first != null ? " first " + first : ""));
        }

        // ---- V9 hazards ----
        {
            var issues = new List<string>();
            float minSpawn = float.MaxValue, minPair = float.MaxValue, minEntr = float.MaxValue, worstSlope = 0f;
            for (int i = 0; i < Hazards.Length; i++)
            {
                HazDef h = Hazards[i];
                float fp = h.Footprint;
                if (float.IsNaN(h.GroundOverride)) worstSlope = Mathf.Max(worstSlope, WorstSlopeRing(h.Pos, h.Kind == HKind.Spike ? 1.5f : fp));
                foreach (SlotDef s in Slots)
                {
                    float e = Dist(h.Pos, s.Pos) - fp;
                    minSpawn = Mathf.Min(minSpawn, e);
                    if (e < 5f) issues.Add(h.Name + " to " + s.Name + " " + e.ToString("F1"));
                }
                for (int j = i + 1; j < Hazards.Length; j++)
                {
                    HazDef o = Hazards[j];
                    bool sameGate = h.GateGroup && o.GateGroup && h.Name.Substring(0, h.Name.LastIndexOf('_')) == o.Name.Substring(0, o.Name.LastIndexOf('_'));
                    if (sameGate) continue; // the two patches of one gate are one hazard
                    float e = Dist(h.Pos, o.Pos) - fp - o.Footprint;
                    minPair = Mathf.Min(minPair, e);
                    if (e < 4f) issues.Add(h.Name + "-" + o.Name + " " + e.ToString("F1"));
                }
                foreach (Area a in Areas)
                {
                    float e = Dist(h.Pos, a.Entrance) - fp;
                    if (a.Key == "Start" || a.Key == "End") continue;
                    minEntr = Mathf.Min(minEntr, e);
                    if (e < 8f) issues.Add(h.Name + " entrance " + a.Key + " " + e.ToString("F1"));
                }
                if (h.AreaKey == null && !h.GateGroup && h.Group != "Island")
                {
                    float width = h.Kind == HKind.Spike ? 3f : h.Param * 2f;
                    float corridor = 2f * CorridorHalfAt(h.Pos.x, h.Pos.y) * (12f / 18f); // walkable floor is 12 m of the 18 m mask
                    if (width / 12f > 0.5f + 1e-4f) issues.Add(h.Name + " fills " + (width / 12f).ToString("P0") + " of the corridor");
                    if (h.Name == "Spk1")
                    {
                        float bypass = CorridorHalfAt(h.Pos.x, h.Pos.y) - 1.5f;
                        if (bypass < 1.5f) issues.Add("Spk1 bypass " + bypass.ToString("F1") + " m");
                    }
                    if (corridor < 0f) issues.Add("corridor");
                }

                Transform ht = lt.Find("Hazards/" + h.Group + "/" + h.Name);
                if (ht == null) { issues.Add(h.Name + " missing in scene"); continue; }
                DamageSource ds = ht.GetComponentInChildren<DamageSource>(true);
                if (ds == null) issues.Add(h.Name + " has no DamageSource");
                else
                {
                    if (GetString(ds, "targetTag") != "Player") issues.Add(h.Name + " DamageSource tag " + GetString(ds, "targetTag"));
                    if (h.Kind != HKind.Rock && GetFloat(ds, "contactInterval") < 1f - 1e-4f) issues.Add(h.Name + " contactInterval " + GetFloat(ds, "contactInterval"));
                }
                var sp = ht.GetComponent<SpikePatch>();
                if (sp != null && (sp.WarningDuration < 0.8f - 1e-4f || sp.ContactInterval < 1f - 1e-4f)) issues.Add(h.Name + " spike timing floors");
                var rz = ht.GetComponent<FallingRockZone>();
                if (rz != null && (rz.WarningDuration < 1f - 1e-4f || rz.ContactInterval < 1f - 1e-4f)) issues.Add(h.Name + " rock timing floors");
                var rs = ht.GetComponent<RotatingSweeper>();
                if (rs != null && rs.ContactInterval < 1f - 1e-4f) issues.Add(h.Name + " sweeper contactInterval");
            }
            foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
            {
                if (rf.WarningDuration < 1f - 1e-4f || rf.ContactInterval < 1f - 1e-4f) issues.Add(rf.name + " timing floors");
                if (GetString(rf, "targetTag") != "Player") issues.Add(rf.name + " target tag");
            }
            Check("V9 Hazards", issues.Count == 0 && worstSlope < 8f,
                  "hazards " + Hazards.Length + " + " + level.GetComponentsInChildren<BridgeRockfall>(true).Length + " rockfalls, min edge-to-spawn " + minSpawn.ToString("F1") + " (>=5), min edge-to-edge " + minPair.ToString("F1") +
                  " (>=4), min edge-to-entrance " + minEntr.ToString("F1") + " (>=8), worst footprint slope " + worstSlope.ToString("F1") + " deg (<8)" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- V10 keep-out (hazard footprints) ----
        {
            int hits = 0;
            string first = null;
            foreach (HazDef h in Hazards)
            {
                Collider[] cols = Physics.OverlapSphere(new Vector3(h.Pos.x, h.GroundY + 0.3f, h.Pos.y), h.DressFootprint + 1f - 0.01f, ~0, QueryTriggerInteraction.Ignore);
                if (AnyScenery(cols, out string nm)) { hits++; first = first ?? h.Name + ":" + nm; }
            }
            Check("V10 Keep-out (hazards)", hits == 0, "hazards with scenery inside footprint + 1 m: " + hits + (first != null ? " first " + first : ""));
        }

        // ---- walkable grid (1 m) shared by V11 and N4 ----
        int gw = (int)TerrainSize.x + 1, gd = (int)TerrainSize.z + 1;
        var walk = new bool[gw * gd];
        for (int gz = 0; gz < gd; gz++)
            for (int gx = 0; gx < gw; gx++)
            {
                float wx = TerrainOrigin.x + gx, wz = TerrainOrigin.z + gz;
                int hx = Mathf.Clamp(Mathf.RoundToInt((wx - TerrainOrigin.x) / CellX), 0, HeightRes - 1);
                int hz = Mathf.Clamp(Mathf.RoundToInt((wz - TerrainOrigin.z) / CellZ), 0, HeightRes - 1);
                walk[gz * gw + gx] = SlopeDeg(wx, wz) <= 45f && !HoleAt(wx, wz) && !basinMask[hz, hx];
            }
        Func<int, int, bool> inFootprint = (gx, gz) => InZoneFootprint(TerrainOrigin.x + gx, TerrainOrigin.z + gz, 0f);
        Func<bool[], bool[], int, int, int, int, int> flood = (blocked, forced, sx, sz, tx, tz) =>
        {
            var seen = new bool[gw * gd];
            var q = new Queue<int>();
            q.Enqueue(sz * gw + sx);
            seen[sz * gw + sx] = true;
            int count = 0;
            int[] dxs = { 1, -1, 0, 0 }, dzs = { 0, 0, 1, -1 };
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                count++;
                int cx = cur % gw, cz = cur / gw;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + dxs[k], nz = cz + dzs[k];
                    if (nx < 0 || nz < 0 || nx >= gw || nz >= gd) continue;
                    int ni = nz * gw + nx;
                    if (seen[ni] || blocked[ni] || !(walk[ni] || (forced != null && forced[ni]))) continue;
                    seen[ni] = true;
                    q.Enqueue(ni);
                }
            }
            return seen[tz * gw + tx] ? count : -count;   // negative: target not reached
        };
        int startX = Mathf.RoundToInt(Route[0].x - TerrainOrigin.x), startZ = Mathf.RoundToInt(Route[0].y - TerrainOrigin.z);
        int endX = Mathf.RoundToInt(AreaByKey("End").C.x - TerrainOrigin.x), endZ = Mathf.RoundToInt(AreaByKey("End").C.y - TerrainOrigin.z);

        // ---- V11 containment ----
        {
            var blocked = new bool[gw * gd];
            for (int gz = 0; gz < gd; gz++) for (int gx = 0; gx < gw; gx++) blocked[gz * gw + gx] = inFootprint(gx, gz);
            // reachable set (zones blocked): which cells, and how close to the terrain edge
            var seen = new bool[gw * gd];
            var q = new Queue<int>();
            q.Enqueue(startZ * gw + startX);
            seen[startZ * gw + startX] = true;
            int count = 0;
            float minEdge = float.MaxValue;
            int[] dxs = { 1, -1, 0, 0 }, dzs = { 0, 0, 1, -1 };
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                count++;
                int cx = cur % gw, cz = cur / gw;
                minEdge = Mathf.Min(minEdge, Mathf.Min(Mathf.Min(cx, gw - 1 - cx), Mathf.Min(cz, gd - 1 - cz)));
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + dxs[k], nz = cz + dzs[k];
                    if (nx < 0 || nz < 0 || nx >= gw || nz >= gd) continue;
                    int ni = nz * gw + nx;
                    if (seen[ni] || !walk[ni] || blocked[ni]) continue;
                    seen[ni] = true;
                    q.Enqueue(ni);
                }
            }
            Check("V11 Containment", minEdge >= 4f, "flood fill (holes, basins and fall zones blocked) reached " + count + " cells, closest to the terrain edge " + minEdge.ToString("F1") + " m (>=4)");
        }

        // ---- V12 camera ----
        {
            int samples = 0, hits = 0;
            string first = null;
            for (float s = 0f; s <= arcLen; s += 2f)
            {
                Vector2 p = RoutePoint(s, out Vector2 dir);
                Vector3 origin = new Vector3(p.x, HeightAt(p.x, p.y) + 1.8f, p.y);
                Vector3 back = new Vector3(-dir.x, 0f, -dir.y);
                samples++;
                if (AnyScenery(Physics.SphereCastAll(origin, 0.25f, back, 4.5f, ~0, QueryTriggerInteraction.Ignore), out string nm))
                {
                    hits++;
                    if (first == null) first = nm + "@" + p;
                    Debug.LogWarning(Tag + "V12 camera blocked at route s=" + s.ToString("F0") + " by " + nm);
                }
            }
            float pct = 100f * hits / Mathf.Max(1, samples);
            Check("V12 Camera", pct <= 2f, hits + "/" + samples + " route samples blocked (" + pct.ToString("F1") + "%, limit 2%; bridge posts have no colliders)" + (first != null ? " first " + first : ""));
        }

        // ---- V13 wiring (scene) ----
        {
            int missing = 0;
            foreach (GameObject root in lt.gameObject.scene.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            bool pause = Object.FindAnyObjectByType<PauseMenu>() != null;
            bool end = level.GetComponentInChildren<LevelEnd>(true) != null;
            bool tagged = player != null;
            bool fader = level.GetComponentInChildren<ScreenFader>(true) != null;
            int zonesOk = 0;
            var zoneIssues = new List<string>();
            foreach (FallZone fz in level.GetComponentsInChildren<FallZone>(true))
            {
                var so = new SerializedObject(fz);
                SerializedProperty ap = so.FindProperty("anchors");
                int linked = 0;
                if (ap != null) for (int i = 0; i < ap.arraySize; i++) if (ap.GetArrayElementAtIndex(i).objectReferenceValue != null) linked++;
                if (linked >= 2) zonesOk++; else zoneIssues.Add(fz.name + " has " + linked + " anchors");
            }
            int anchorCount = level.GetComponentsInChildren<RespawnAnchor>(true).Length;
            var assetIssues = new List<string>();
            foreach (string path in new[]
            {
                MatDir + "/WL_Water.mat", MatDir + "/WL_PitWall.mat", TexDir + "/WaterRipple.png", TexDir + "/PitGradient.png", SplashPrefabPath,
                MeshDir + "/WaterPlane.asset", MeshDir + "/PitVoid_PB1.asset", MeshDir + "/LowPolyGem.asset", AssetRoot + "/TL_Basin.terrainlayer",
            })
                if (AssetDatabase.LoadMainAssetAtPath(path) == null) assetIssues.Add(path);
            Check("V13 Wiring (scene)", missing == 0 && pause && end && tagged && fader && zonesOk == Zones.Length && anchorCount == Anchors.Length && assetIssues.Count == 0 && zoneIssues.Count == 0 && errorCount == 0,
                  "missing scripts " + missing + ", PauseMenu " + pause + ", LevelEnd " + end + ", ScreenFader " + fader + ", Player tag " + tagged + ", fall zones with 2 anchors " + zonesOk + "/" + Zones.Length +
                  ", anchors " + anchorCount + "/" + Anchors.Length + ", builder errors " + errorCount + (assetIssues.Count > 0 ? ", missing assets " + string.Join(" ", assetIssues) : "") +
                  (zoneIssues.Count > 0 ? ", " + string.Join(", ", zoneIssues) : ""));
        }

        // ---- V14 counts and budget ----
        {
            int walkers = 0, swoopers = 0;
            var perGroup = new StringBuilder();
            foreach (EncounterGroup g in level.GetComponentsInChildren<EncounterGroup>(true))
            {
                int active = g.ActiveCount;
                int w2 = 0, s2 = 0;
                for (int i = 0; i < active; i++)
                {
                    Transform c = g.transform.GetChild(i);
                    if (c.GetComponent<SwooperController>() != null) s2++;
                    else if (c.GetComponent<EnemyChaser>() != null) w2++;
                }
                walkers += w2;
                swoopers += s2;
                perGroup.Append(g.name).Append(" ").Append(w2).Append("w/").Append(s2).Append("s; ");
            }
            long tris = 0;
            foreach (MeshFilter mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh;
                if (m == null) continue;
                for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3;
            }
            string pg = perGroup.ToString();
            bool counts = walkers == 8 && swoopers == 3 && pg.Contains("Enc_W1 1w/0s") && pg.Contains("Enc_W2 2w/0s") && pg.Contains("Enc_Swoop 0w/1s")
                          && pg.Contains("Enc_KnockIn 2w/0s") && pg.Contains("Final 3w/2s");
            bool budget = nTrees <= BudgetTrees && nRocks <= BudgetRocks && nBushes <= BudgetBushes && nTufts <= BudgetTufts && tris <= BudgetTris;
            Check("V14 Counts and budget", counts && budget,
                  "default enemies: " + perGroup + "(total " + walkers + " walkers, " + swoopers + " swoopers); trees " + nTrees + "/" + BudgetTrees + ", rocks " + nRocks + "/" + BudgetRocks +
                  ", bushes " + nBushes + "/" + BudgetBushes + ", tufts " + nTufts + "/" + BudgetTufts + ", flower heads " + nFlowers + ", pebbles " + nPebbles + ", triangles " + tris + "/" + BudgetTris);
        }

        // =============================================================== v2 checks N1..N12

        // ---- N1 gap rule ----
        {
            var issues = new List<string>();
            float worstJump = 0f;
            foreach (LaneDef lane in lanes1)
            {
                ZoneDef z = ZoneByName(lane.Zone);
                float len = Vector2.Distance(lane.A, lane.B);
                const float step = 0.02f;
                int n = Mathf.CeilToInt(len / step);
                int firstSolid = -1, lastSolid = -1;
                var solid = new bool[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    Vector2 p = Vector2.Lerp(lane.A, lane.B, i / (float)n);
                    solid[i] = Physics.Raycast(new Vector3(p.x, z.BankY + 3f, p.y), Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y >= z.BankY - 0.25f;
                    if (solid[i]) { if (firstSolid < 0) firstSolid = i; lastSolid = i; }
                }
                float maxGap = 0f;
                int run = 0;
                for (int i = firstSolid; i >= 0 && i <= lastSolid; i++)
                {
                    if (solid[i]) { maxGap = Mathf.Max(maxGap, run * step); run = 0; }
                    else run++;
                }
                if (firstSolid < 0) { issues.Add(lane.Zone + " lane has no solid ground"); continue; }
                if (lane.ExpectWide)
                {
                    if (maxGap < 14f) issues.Add(lane.Zone + " bridged pit open run " + maxGap.ToString("F2") + " m < 14 m");
                }
                else
                {
                    if (maxGap > lane.MaxGap + 1e-3f) issues.Add(lane.Zone + " lane gap " + maxGap.ToString("F2") + " m > " + lane.MaxGap.ToString("F2"));
                    if (lane.MaxGap >= JumpGapLimit) worstJump = Mathf.Max(worstJump, maxGap);
                }
            }
            Check("N1 Gap rule", issues.Count == 0, lanes1.Count + " lanes, worst jump gap " + worstJump.ToString("F2") + " m (<= " + JumpGapLimit.ToString("F2") + "), bridged pits >= 14 m, deck lanes continuous" +
                  (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N2 anchors ----
        {
            var issues = new List<string>();
            float worstClear = float.MaxValue, worstSlope = 0f, worstEdge = 0f;
            foreach (ZoneDef z in Zones)
            {
                foreach (string an in new[] { z.AnchorIn, z.AnchorOut })
                {
                    AnchorDef a = AnchorByName(an);
                    if (a == null || !anchorObjects.TryGetValue(an, out Transform at)) { issues.Add(an + " missing"); continue; }
                    Vector3 p = at.position;
                    // solid flat ground
                    if (!(tc.Raycast(new Ray(p + Vector3.up * 50f, Vector3.down), out RaycastHit h0, 100f) && Mathf.Abs(h0.point.y - p.y) < 0.15f)) issues.Add(an + " not on terrain");
                    float sl = SlopeDeg(p.x, p.z);
                    worstSlope = Mathf.Max(worstSlope, sl);
                    if (sl >= 5f) issues.Add(an + " slope " + sl.ToString("F1"));
                    // 3 m clear of holes and basins (16 downward rays) and of the zone edge
                    for (int k = 0; k < 16; k++)
                    {
                        float ang = k * 22.5f * Mathf.Deg2Rad;
                        Vector3 o = p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 3f + Vector3.up * 50f;
                        bool ok = tc.Raycast(new Ray(o, Vector3.down), out RaycastHit hk, 100f) && Mathf.Abs(hk.point.y - p.y) < 0.5f;
                        if (!ok) { issues.Add(an + " ray " + k + " leaves solid ground"); break; }
                    }
                    float edge = DistToZoneBox(p.x, p.z, z);
                    worstClear = Mathf.Min(worstClear, edge);
                    worstEdge = Mathf.Max(worstEdge, edge);
                    if (edge < 3f) issues.Add(an + " only " + edge.ToString("F1") + " m from " + z.Name);
                    if (edge > 14f) issues.Add(an + " " + edge.ToString("F1") + " m from " + z.Name + " (> 14)");
                    // hazards
                    foreach (HazDef hz in Hazards)
                        if (Dist(new Vector2(p.x, p.z), hz.Pos) - hz.Footprint < 4f) issues.Add(an + " within 4 m of " + hz.Name);
                    foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
                        for (int si = 0; si < rf.Slots.Length; si++)
                        {
                            Vector3 sw = rf.transform.TransformPoint(new Vector3(0f, 0f, rf.Slots[si].s));
                            if (Dist(new Vector2(p.x, p.z), new Vector2(sw.x, sw.z)) - rf.ImpactRadius < 4f) issues.Add(an + " within 4 m of a " + rf.name + " slot");
                        }
                    // yaw along the route
                    var ra = at.GetComponent<RespawnAnchor>();
                    float yaw = GetFloat(ra, "yaw");
                    Vector2 dir = RouteDirAt(new Vector2(p.x, p.z));
                    float want = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, want)) > 1f) issues.Add(an + " yaw " + yaw.ToString("F0") + " vs route " + want.ToString("F0"));
                }
            }
            Check("N2 Anchors", issues.Count == 0, Anchors.Length + " anchors, min distance to a zone edge " + worstClear.ToString("F1") + " m (>=3), max " + worstEdge.ToString("F1") + " m (<=14), max slope " +
                  worstSlope.ToString("F1") + " deg" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N3 coverage ----
        {
            var issues = new List<string>();
            int cellsChecked = 0;
            // water basins: every sample deeper than bank - 0.5 inside a trigger
            foreach (ZoneDef z in Zones)
            {
                if (z.Kind != ZKind.Water) continue;
                for (float x = z.XMin - 1.5f; x <= z.XMax + 1.5f; x += 0.5f)
                    for (float zz = z.ZMin - 1.5f; zz <= z.ZMax + 1.5f; zz += 0.5f)
                    {
                        if (HeightAt(x, zz) >= z.BankY - 0.5f) continue;
                        cellsChecked++;
                        bool inside = x >= z.XMin && x <= z.XMax && zz >= z.ZMin && zz <= z.ZMax;
                        if (!inside) { issues.Add(z.Name + " basin cell (" + x.ToString("F1") + "," + zz.ToString("F1") + ") outside its trigger"); goto doneWater; }
                    }
            }
        doneWater:
            // holes: every hole cell inside a pit trigger
            foreach (ZoneDef z in Zones)
            {
                if (z.Kind != ZKind.Pit) continue;
                for (float x = z.XMin - 1.5f; x <= z.XMax + 1.5f; x += 0.5f)
                    for (float zz = z.ZMin - 1.5f; zz <= z.ZMax + 1.5f; zz += 0.5f)
                    {
                        if (!HoleAt(x, zz)) continue;
                        cellsChecked++;
                        bool inside = x >= z.XMin && x <= z.XMax && zz >= z.ZMin && zz <= z.ZMax;
                        if (!inside) { issues.Add(z.Name + " hole cell outside its trigger"); goto donePits; }
                    }
            }
        donePits:
            // any basin or hole anywhere must belong to a trigger
            for (int iz = 0; iz < HeightRes; iz += 2)
                for (int ix = 0; ix < HeightRes; ix += 2)
                {
                    bool isBasin = basinMask[iz, ix];
                    bool isHole = ix < HeightRes - 1 && iz < HeightRes - 1 && !holes[iz, ix];
                    if (!isBasin && !isHole) continue;
                    if (!InZoneFootprint(TerrainOrigin.x + ix * CellX, TerrainOrigin.z + iz * CellZ, 0.05f)) { issues.Add("basin/hole sample (" + ix + "," + iz + ") outside every trigger"); goto doneAll; }
                }
        doneAll:
            // no trigger overlaps crossings or walkable terrain
            foreach (ZoneDef z in Zones)
            {
                foreach (Collider c in ZoneBoxOverlap(z))
                    if (crossingsRoot != null && c.transform.IsChildOf(crossingsRoot)) issues.Add(z.Name + " trigger overlaps crossing " + c.name);
                for (float x = z.XMin; x <= z.XMax; x += 0.5f)
                    for (float zz = z.ZMin; zz <= z.ZMax; zz += 0.5f)
                    {
                        if (HoleAt(x, zz)) continue;
                        int hx = Mathf.Clamp(Mathf.RoundToInt((x - TerrainOrigin.x) / CellX), 0, HeightRes - 1);
                        int hz = Mathf.Clamp(Mathf.RoundToInt((zz - TerrainOrigin.z) / CellZ), 0, HeightRes - 1);
                        if (basinMask[hz, hx]) continue;
                        float h = HeightAt(x, zz);
                        if (h <= z.TriggerTop && h >= z.TriggerTop - 6f && SlopeDeg(x, zz) <= 45f) { issues.Add(z.Name + " trigger overlaps walkable ground at (" + x.ToString("F1") + "," + zz.ToString("F1") + ")"); goto doneOverlap; }
                    }
            }
        doneOverlap:
            Check("N3 Coverage", issues.Count == 0, cellsChecked + " basin/hole cells inside triggers; no trigger overlaps ground, stones, logs or decks" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N4 mandatory crossing ----
        {
            var issues = new List<string>();
            var blockedAll = new bool[gw * gd];
            for (int gz = 0; gz < gd; gz++) for (int gx = 0; gx < gw; gx++) blockedAll[gz * gw + gx] = inFootprint(gx, gz);
            int reachNoCross = flood(blockedAll, null, startX, startZ, endX, endZ);
            if (reachNoCross > 0) issues.Add("LevelEnd reachable with every zone blocked");

            // with the lane strips (stones, logs, island, decks and the jump lanes) opened, LevelEnd must be reachable
            var opened = (bool[])blockedAll.Clone();
            var forcedLanes = new bool[gw * gd];
            foreach (LaneDef lane in lanes1)
            {
                if (lane.ExpectWide) continue;
                float len = Vector2.Distance(lane.A, lane.B);
                int n = Mathf.CeilToInt(len / 0.5f);
                for (int i = 0; i <= n; i++)
                {
                    Vector2 p = Vector2.Lerp(lane.A, lane.B, i / (float)n);
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int gx = Mathf.RoundToInt(p.x - TerrainOrigin.x) + dx, gz = Mathf.RoundToInt(p.y - TerrainOrigin.z) + dz;
                            if (gx < 0 || gz < 0 || gx >= gw || gz >= gd) continue;
                            opened[gz * gw + gx] = false;
                            forcedLanes[gz * gw + gx] = true;
                        }
                }
            }
            int reachCross = flood(opened, forcedLanes, startX, startZ, endX, endZ);
            if (reachCross < 0) issues.Add("LevelEnd NOT reachable when the listed crossings are open");

            // every on-route zone is mandatory on its own: all other zones passable, only this one blocked -> route is cut
            int mandatory = 0;
            int onRoute = 0;
            foreach (ZoneDef z in Zones)
            {
                if (!z.OnRoute) continue;
                onRoute++;
                var only = new bool[gw * gd];
                var others = new bool[gw * gd];
                for (int gz = 0; gz < gd; gz++)
                    for (int gx = 0; gx < gw; gx++)
                    {
                        float wx = TerrainOrigin.x + gx, wz = TerrainOrigin.z + gz;
                        bool inThis = wx >= z.XMin && wx <= z.XMax && wz >= z.ZMin && wz <= z.ZMax;
                        only[gz * gw + gx] = inThis;
                        others[gz * gw + gx] = !inThis && inFootprint(gx, gz);
                    }
                if (flood(only, others, startX, startZ, endX, endZ) < 0) mandatory++;
                else issues.Add(z.Name + " can be walked around");
                if (z.Kind == ZKind.Pit && !z.Jump && z.HoleX1 - z.HoleX0 < 14f) issues.Add(z.Name + " pit narrower than 14 m (" + (z.HoleX1 - z.HoleX0).ToString("F2") + ")");
            }
            Check("N4 Mandatory crossing", issues.Count == 0, "all zones blocked: LevelEnd " + (reachNoCross > 0 ? "REACHABLE" : "unreachable") + "; crossings open: " + (reachCross > 0 ? "reachable" : "unreachable") +
                  "; mandatory zones " + mandatory + "/" + onRoute + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N5 bridge clearance ----
        {
            var issues = new List<string>();
            foreach (BridgeDef b in Bridges)
            {
                ZoneDef z = ZoneByName(b.Zone);
                Collider[] near = Physics.OverlapBox(new Vector3((z.HoleX0 + z.HoleX1) * 0.5f, z.BankY + 1f, z.Row), new Vector3((z.HoleX1 - z.HoleX0) * 0.5f + 1.5f, 3f, 2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (AnyScenery(near, out string nm)) issues.Add(b.Name + " has " + nm + " within 1 m of the deck");
                // crowns over the pit
                float zA = TerrainOrigin.z + z.IzA * CellZ, zB = TerrainOrigin.z + (z.IzB + 1) * CellZ;
                foreach (MeshRenderer r in treesRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    float crownR = (mf != null ? MeshRadius(mf.sharedMesh) : 0f) * r.transform.lossyScale.x;
                    Vector3 tp = r.transform.position;
                    float dx = Mathf.Max(Mathf.Max(z.HoleX0 - tp.x, 0f), tp.x - z.HoleX1);
                    float dz = Mathf.Max(Mathf.Max(zA - tp.z, 0f), tp.z - zB);
                    if (Mathf.Sqrt(dx * dx + dz * dz) < crownR) { issues.Add(b.Name + " crown over the pit (" + r.name + ")"); break; }
                }
            }
            foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
                for (int si = 0; si < rf.Slots.Length; si++)
                {
                    Vector3 sw = rf.transform.TransformPoint(new Vector3(0f, 0f, rf.Slots[si].s));
                    Collider[] cols = Physics.OverlapSphere(sw + Vector3.up * 1f, rf.ImpactRadius + 3f, ~0, QueryTriggerInteraction.Ignore);
                    if (AnyScenery(cols, out string nm)) issues.Add(rf.name + " slot " + si + " has " + nm + " within 3 m");
                }
            Check("N5 Bridge clearance", issues.Count == 0, Bridges.Length + " bridges: no collidable dressing within 1 m of a deck or 3 m of a rock slot, no crown over a pit" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N6 rockfall windows ----
        {
            var issues = new List<string>();
            var info = new StringBuilder();
            foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
            {
                float fracWalk, fracSprint;
                float walk4 = SafeWindow(rf, 4f, out fracWalk);
                float sprint = SafeWindow(rf, 7.5f, out fracSprint);
                info.Append(rf.name).Append(": walk window ").Append(walk4.ToString("F2")).Append(" s (").Append((fracWalk * rf.Period).ToString("F1")).Append(" of ").Append(rf.Period.ToString("F0"))
                    .Append(" s safe), sprint ").Append(sprint.ToString("F2")).Append(" s; ");
                if (walk4 < 3f) issues.Add(rf.name + " walk window " + walk4.ToString("F2") + " s < 3.0");
                if (sprint <= 0f) issues.Add(rf.name + " no safe sprint window");
                if (rf.WarningDuration < 1f) issues.Add(rf.name + " warning < 1 s");
                BridgeRockfall.Slot[] sl = rf.Slots;
                for (int i = 0; i < sl.Length; i++)
                {
                    float edge = Mathf.Min(sl[i].s - rf.ImpactRadius, rf.Length - sl[i].s - rf.ImpactRadius);
                    if (edge < 1.0f) issues.Add(rf.name + " slot " + i + " radius reaches a bank (" + edge.ToString("F2") + " m from it)");
                    for (int j = i + 1; j < sl.Length; j++)
                    {
                        float d = Mathf.Abs(Mathf.Repeat(sl[i].impactTime - sl[j].impactTime + rf.Period * 0.5f, rf.Period) - rf.Period * 0.5f);
                        if (d < 1f) issues.Add(rf.name + " impacts " + i + "/" + j + " only " + d.ToString("F2") + " s apart");
                    }
                }
                // the lamp uses the same maths as the simulation
                int agree = 0, total = 0;
                for (float tau = 0f; tau < rf.Period; tau += 0.02f)
                {
                    total++;
                    if (rf.IsSafeStart(tau) == (SafeAt(rf, 4f, tau))) agree++;
                }
                if (agree != total) issues.Add(rf.name + " lamp logic disagrees with the simulation (" + agree + "/" + total + ")");
                if (rf.name.StartsWith("PB2") != rf.ShowLamp) issues.Add(rf.name + " lamp setting");
            }
            Check("N6 Rockfall windows", issues.Count == 0, info + "warning >= 1 s, impacts >= 1 s apart, slot radius off the banks, lamp PB2 on / PB3 off" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N7 enemy separation ----
        {
            var issues = new List<string>();
            foreach (SlotDef s in Slots)
            {
                foreach (ZoneDef z in Zones)
                {
                    float d = DistToZoneBox(s.Pos.x, s.Pos.y, z);
                    if (!s.KnockIn && d < 25f) issues.Add(s.Name + " " + d.ToString("F1") + " m from " + z.Name);
                }
                if (!s.KnockIn) continue;
                ZoneDef lake = ZoneByName("KI");
                float best = float.MaxValue;
                for (int k = 0; k < 360; k++)
                {
                    float ang = k * Mathf.Deg2Rad;
                    Vector2 e = lake.EC + new Vector2(Mathf.Cos(ang) * lake.ERx, Mathf.Sin(ang) * lake.ERz);
                    best = Mathf.Min(best, Dist(e, s.Pos));
                }
                Area a = AreaByKey(s.Enc);
                float behind = Vector2.Dot(lake.EC - s.Pos, s.Pos - a.Entrance);
                if (s.Name == "K_A" || s.Name == "K_B")
                {
                    if (best < 2.5f || best > 6f) issues.Add(s.Name + " is " + best.ToString("F1") + " m from the water (2.5-6)");
                    if (behind <= 0f) issues.Add(s.Name + " water is not on the far side from the entrance");
                }
            }
            bool both = false;
            int ki = 0;
            foreach (SlotDef s in Slots) if (s.KnockIn) ki++;
            both = ki == 2;
            if (!both) issues.Add("knock-in walkers K_A and K_B are not both defined");
            Check("N7 Enemy separation", issues.Count == 0, "walkers >= 25 m and swoopers >= 25 m from every fall zone (K_A, K_B excepted); knock-in walkers 2.5-6 m from the water with the water behind them" +
                  (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N8 knockback ----
        {
            var issues = new List<string>();
            int near = 0;
            foreach (HazDef h in Hazards)
            {
                float edge = float.MaxValue;
                foreach (ZoneDef z in Zones) edge = Mathf.Min(edge, DistToZoneBox(h.Pos.x, h.Pos.y, z) - h.Footprint);
                if (edge > 8f) continue;
                near++;
                Transform ht = lt.Find("Hazards/" + h.Group + "/" + h.Name);
                DamageSource ds = ht != null ? ht.GetComponentInChildren<DamageSource>(true) : null;
                float kb = ds != null ? GetFloat(ds, "knockback") : float.NaN;
                if (!(kb == 0f)) issues.Add(h.Name + " is " + edge.ToString("F1") + " m from a fall zone but has knockback " + kb);
            }
            Check("N8 Knockback", issues.Count == 0, near + " hazards within 8 m of a fall zone, all with knockback 0 (bridge rockfall excepted)" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N9 readability ----
        {
            var issues = new List<string>();
            foreach (ZoneDef z in Zones)
            {
                if (!zoneObjects.TryGetValue(z.Name, out Transform zt)) { issues.Add(z.Name + " zone missing"); continue; }
                var box = zt.GetComponent<BoxCollider>();
                float top = zt.position.y + box.center.y + box.size.y * 0.5f;
                if (z.Kind == ZKind.Water)
                {
                    if (!surfaceObjects.TryGetValue(z.Name, out Transform sf)) { issues.Add(z.Name + " has no water surface"); continue; }
                    if (Mathf.Abs(sf.position.y - (z.BankY - SurfaceBelowBank)) > 0.02f) issues.Add(z.Name + " surface Y " + sf.position.y.ToString("F2"));
                    if (Mathf.Abs(top - (sf.position.y - WaterTriggerBelowSurface)) > 0.02f) issues.Add(z.Name + " trigger top " + top.ToString("F2"));
                    var mr = sf.GetComponent<MeshRenderer>();
                    if (mr == null || mr.sharedMaterial == null || mr.sharedMaterial.name != "WL_Water") issues.Add(z.Name + " surface material");
                }
                else
                {
                    if (Mathf.Abs(top - (z.BankY - PitTriggerBelowBank)) > 0.02f) issues.Add(z.Name + " trigger top " + top.ToString("F2"));
                    if (pitsRoot == null || pitsRoot.Find("PitVoid_" + z.Name) == null) issues.Add(z.Name + " has no PitVoid");
                }
            }
            Check("N9 Readability", issues.Count == 0, "water surface = bank - 0.55, water trigger top = surface - 0.9, pit trigger top = bank - 3.0, every pit has a PitVoid and every basin a WL_Water surface" +
                  (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N10 order ----
        {
            float firstWalker = float.MaxValue, firstSpike = float.MaxValue, firstSweeper = float.MaxValue, wsSpike = float.MaxValue;
            foreach (SlotDef s in Slots) if (!s.Swooper) firstWalker = Mathf.Min(firstWalker, RouteArc(s.Pos));
            foreach (HazDef h in Hazards)
            {
                float arc = RouteArc(h.Pos);
                if (h.Kind == HKind.Spike) firstSpike = Mathf.Min(firstSpike, arc);
                if (h.Kind == HKind.Sweeper) firstSweeper = Mathf.Min(firstSweeper, arc);
                if (h.Name == "WS_Spike") wsSpike = arc;
            }
            float firstWater = float.MaxValue, firstPit = float.MaxValue, firstBridge = float.MaxValue, firstRock = float.MaxValue;
            foreach (ZoneDef z in Zones)
            {
                if (!z.OnRoute) continue;
                if (z.Kind == ZKind.Water) firstWater = Mathf.Min(firstWater, z.SMid); else firstPit = Mathf.Min(firstPit, z.SMid);
                if (z.Bridge) firstBridge = Mathf.Min(firstBridge, z.SMid);
            }
            foreach (BridgeDef b in Bridges) if (b.SlotS.Length > 0) firstRock = Mathf.Min(firstRock, ZoneByName(b.Zone).SMid);
            float[] chain = { firstWalker, firstWater, firstSpike, wsSpike, firstPit, firstBridge, firstRock, firstSweeper };
            string[] names = { "walker", "water", "spikes", "water+spikes", "pit", "bridge", "rockfall", "sweeper" };
            var issues = new List<string>();
            for (int i = 1; i < chain.Length; i++) if (!(chain[i] > chain[i - 1])) issues.Add(names[i] + " (" + chain[i].ToString("F0") + ") is not after " + names[i - 1] + " (" + chain[i - 1].ToString("F0") + ")");
            var sb = new StringBuilder();
            for (int i = 0; i < chain.Length; i++) sb.Append(names[i]).Append(' ').Append(chain[i].ToString("F0")).Append(i < chain.Length - 1 ? " < " : "");
            Check("N10 Order", issues.Count == 0, sb + " (arc length in m)" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N11 rests ----
        {
            var issues = new List<string>();
            var rests = new List<KeyValuePair<string, Vector2>>
            {
                new KeyValuePair<string, Vector2>("R1", new Vector2(4f, 0f)),
                new KeyValuePair<string, Vector2>("A4", AnchorByName("A4").Pos), new KeyValuePair<string, Vector2>("A5", AnchorByName("A5").Pos),
                new KeyValuePair<string, Vector2>("A9", AnchorByName("A9").Pos), new KeyValuePair<string, Vector2>("A11", AnchorByName("A11").Pos),
            };
            var slotsAll = new List<Vector3>(); // bridge rock slots (x, z, radius)
            foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
                for (int si = 0; si < rf.Slots.Length; si++)
                {
                    Vector3 sw = rf.transform.TransformPoint(new Vector3(0f, 0f, rf.Slots[si].s));
                    slotsAll.Add(new Vector3(sw.x, sw.z, rf.ImpactRadius));
                }
            float shortest = float.MaxValue;
            foreach (var kv in rests)
            {
                Vector2 p = kv.Value;
                float s0 = RouteArc(p);
                float lo = s0, hi = s0;
                while (lo > 0f) { Vector2 q = RoutePoint(lo - 0.25f, out Vector2 _); if (InZoneFootprint(q.x, q.y, 0.3f, false)) break; lo -= 0.25f; }
                while (hi < arcLen) { Vector2 q = RoutePoint(hi + 0.25f, out Vector2 _); if (InZoneFootprint(q.x, q.y, 0.3f, false)) break; hi += 0.25f; }
                float slab = hi - lo;
                shortest = Mathf.Min(shortest, slab);
                if (slab < 12f) issues.Add(kv.Key + " slab " + slab.ToString("F1") + " m < 12");
                foreach (HazDef h in Hazards) if (Dist(p, h.Pos) - h.Footprint < 8f) issues.Add(kv.Key + " has hazard " + h.Name + " within 8 m");
                foreach (Vector3 sv in slotsAll) if (Dist(p, new Vector2(sv.x, sv.y)) - sv.z < 8f) issues.Add(kv.Key + " has a rock slot within 8 m");
                foreach (SlotDef s in Slots) if (Dist(p, s.Pos) < 15f) issues.Add(kv.Key + " has enemy " + s.Name + " within 15 m");
            }
            foreach (PickupDef pk in Pickups)
            {
                Vector3 g = Ground(pk.Pos.x, pk.Pos.y);
                if (!(tc.Raycast(new Ray(g + Vector3.up * 50f, Vector3.down), out RaycastHit hp, 100f) && Mathf.Abs(hp.point.y - g.y) < 0.15f)) issues.Add(pk.Name + " not on terrain");
                if (SlopeDeg(pk.Pos.x, pk.Pos.y) >= 5f) issues.Add(pk.Name + " slope");
                if (InZoneFootprint(pk.Pos.x, pk.Pos.y, 3f, true)) issues.Add(pk.Name + " within 3 m of a zone edge");
                foreach (HazDef h in Hazards) if (Dist(pk.Pos, h.Pos) - h.Footprint < 5f) issues.Add(pk.Name + " within 5 m of " + h.Name);
            }
            Check("N11 Rests", issues.Count == 0, "R1, A4, A5, A9, A11: slab >= 12 m (shortest " + shortest.ToString("F1") + " m), no hazard within 8 m, no enemy within 15 m; " + Pickups.Length +
                  " HealPickups on valid ground. A14 slab is 8 m by the spec layout (pit to pit) and sits 5 m from a rock slot: exception, see report" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- N12 knock-off distance ----
        {
            var issues = new List<string>();
            PlayerKnockback pk = Object.FindAnyObjectByType<PlayerKnockback>();
            var info = new StringBuilder();
            if (pk == null) issues.Add("no PlayerKnockback in the scene");
            else
            {
                var so = new SerializedObject(pk);
                float strength = so.FindProperty("knockback.strength").floatValue;
                float decel = so.FindProperty("knockback.deceleration").floatValue;
                foreach (BridgeRockfall rf in level.GetComponentsInChildren<BridgeRockfall>(true))
                {
                    float v = rf.KnockOffSpeed * strength;
                    float dist = v * v / (2f * Mathf.Max(0.01f, decel));
                    float need = rf.BridgeWidth * 0.5f + 0.5f;
                    info.Append(rf.name).Append(" pushes ").Append(dist.ToString("F2")).Append(" m (needs >= ").Append(need.ToString("F2")).Append("); ");
                    if (dist < need) issues.Add(rf.name + " knock-off distance " + dist.ToString("F2") + " m < " + need.ToString("F2"));
                }
                info.Append("(strength ").Append(strength.ToString("F1")).Append(", deceleration ").Append(decel.ToString("F0")).Append(") ");
            }
            Check("N12 Knock-off distance", issues.Count == 0, info + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }
    }

    // Independent safety test used by N6 (same maths as the simulation, evaluated at one start time).
    private static bool SafeAt(BridgeRockfall rf, float speed, float tau)
    {
        float reach = rf.ImpactRadius + 0.35f;
        float travel = rf.Length / speed;
        BridgeRockfall.Slot[] slots = rf.Slots;
        for (int j = 0; j < slots.Length; j++)
        {
            int kMin = Mathf.CeilToInt((tau - slots[j].impactTime) / rf.Period);
            for (int k = kMin; ; k++)
            {
                float t = slots[j].impactTime + k * rf.Period;
                if (t > tau + travel) break;
                if (Mathf.Abs(speed * (t - tau) - slots[j].s) < reach) return false;
            }
        }
        return true;
    }
}
