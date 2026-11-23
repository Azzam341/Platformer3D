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
/// Builds the Wilderness level (see Documentation/Specs/WILDERNESS_LEVEL_SPEC.md): generated meshes, materials and
/// textures, the terrain, dressing, hazards, enemy spawns, the level end, then validates V1-V14.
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
    private const string ClipChargePath = "Assets/Audio/SFX/Enemies/turret_charge.ogg";
    private const string ClipImpactPath = "Assets/Audio/SFX/Enemies/projectile_impact.ogg";
    private const string ClipThudPath = "Assets/Audio/SFX/Enemies/swooper_land_thud.ogg";
    private const string DemoTerrainMaterialGuid = "594ea882c5a793440b60ff72d896021e";
    private const string LitShader = "Universal Render Pipeline/Lit";
    private const string UnlitShader = "Universal Render Pipeline/Unlit";
    private const string Tag = "[Wilderness] ";

    private const int Seed = 20261120;
    private const int HeightRes = 513;
    private const int AlphaRes = 512;
    // Spec: origin (-60, 0, -20), size 120 x 24 x 320. Deviation: 10 m more terrain behind the start (origin z -30,
    // depth 330 so the far end stays at z 300) so the start arena's cliff foot is not within 4 m of the terrain edge
    // (V11), and 32 m height so floors (11 m) + cliff (10 m) + edge rise (6 m) do not clip.
    private static readonly Vector3 TerrainOrigin = new Vector3(-60f, 0f, -30f);
    private static readonly Vector3 TerrainSize = new Vector3(120f, 32f, 330f);

    private const StaticEditorFlags DressingFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;

    // Budgets (spec section 5)
    private const int BudgetTrees = 450;
    private const int BudgetRocks = 300;
    private const int BudgetBushes = 250;
    private const int BudgetTufts = 1200;
    private const int BudgetTris = 250000;

    // =====================================================================================================
    // Route and areas
    // =====================================================================================================

    // Centreline of the path (x, z). Index = spec waypoint P0..P18.
    private static readonly Vector2[] Route =
    {
        new Vector2(0, -4), new Vector2(0, 14), new Vector2(4, 26), new Vector2(6, 40), new Vector2(6, 54),
        new Vector2(-2, 70), new Vector2(-8, 82), new Vector2(-8, 98), new Vector2(-8, 114), new Vector2(-2, 128),
        new Vector2(4, 142), new Vector2(6, 160), new Vector2(6, 178), new Vector2(0, 194), new Vector2(-6, 208),
        new Vector2(-6, 230), new Vector2(-6, 254), new Vector2(-2, 264), new Vector2(0, 278),
    };

    // Floor height at each waypoint; NaN = interpolated by arc length (smoothstep) between the neighbouring anchors.
    private static readonly float[] RouteAnchorY =
    {
        6f, 6f, 6.5f, 6.5f, 6.5f, float.NaN, 8f, 8f, 8f, float.NaN, 7f, 7f, 7f, float.NaN, 9f, 9f, 9f, float.NaN, 11f,
    };

    private static float[] routeS;
    private static float[] anchorS;
    private static float[] anchorY;

    private sealed class Area
    {
        public string Key;      // Start, E1, E2, E3, F, End
        public string Label;    // hierarchy name
        public Vector2 C;
        public float R;
        public float Y;
        public int EntranceIdx = -1;
        public int ExitIdx = -1;
        public int PrevExitIdx = -1;
        public bool TallLimit;  // nothing above 3 m inside 0.9 R (encounter 3 and final)
    }

    private static readonly Area[] Areas =
    {
        new Area { Key = "Start", Label = "StartingArea", C = new Vector2(0, 0), R = 12f, Y = 6.0f },
        new Area { Key = "E1", Label = "Encounter_01", C = new Vector2(6, 40), R = 15f, Y = 6.5f, EntranceIdx = 2, ExitIdx = 4, PrevExitIdx = 1 },
        new Area { Key = "E2", Label = "Encounter_02", C = new Vector2(-8, 98), R = 16f, Y = 8.0f, EntranceIdx = 6, ExitIdx = 8, PrevExitIdx = 4 },
        new Area { Key = "E3", Label = "Encounter_03", C = new Vector2(6, 160), R = 18f, Y = 7.0f, EntranceIdx = 10, ExitIdx = 12, PrevExitIdx = 8, TallLimit = true },
        new Area { Key = "F", Label = "FinalArena", C = new Vector2(-6, 230), R = 24f, Y = 9.0f, EntranceIdx = 14, ExitIdx = 16, PrevExitIdx = 12, TallLimit = true },
        new Area { Key = "End", Label = "LevelEnd", C = new Vector2(0, 278), R = 10f, Y = 11.0f },
    };

    private static Area AreaByKey(string key)
    {
        foreach (Area a in Areas) if (a.Key == key) return a;
        return null;
    }

    // =====================================================================================================
    // Enemy slots, hazards and cover (spec coordinates + final coordinates after validation fixes)
    // =====================================================================================================

    private sealed class SlotDef
    {
        public string Name, Enc;
        public bool Swooper;
        public Vector2 Spec, Pos;
        public float Yaw;
        public float GroundY;
    }

    private static SlotDef S(string name, string enc, bool swooper, float sx, float sz, float yaw, float fx, float fz)
    {
        return new SlotDef { Name = name, Enc = enc, Swooper = swooper, Spec = new Vector2(sx, sz), Pos = new Vector2(fx, fz), Yaw = yaw };
    }

    // Spec position, then final position. Differences are logged as MOVED (see SpecFixReason).
    private static readonly SlotDef[] Slots =
    {
        S("E1_Walker_A", "E1", false, -2, 46, 163, -2, 46),
        S("E1_Walker_B", "E1", false, 14, 48, 204, 14, 48),
        S("E1_Walker_C", "E1", false, 6, 55, 184, 6, 55),
        S("E2_Walker_A", "E2", false, -18, 100, 151, -19.4f, 100.2f),
        S("E2_Walker_B", "E2", false, 0, 102, 202, 1.7f, 102.2f),
        S("E2_Walker_C", "E2", false, -9, 111, 178, -8.9f, 113.3f),
        S("E3_Swooper_A", "E3", true, -1, 165, 168, -1, 165),
        S("E3_Swooper_B", "E3", true, 14, 168, 201, 14, 168),
        S("F_Walker_A", "F", false, -18, 232, 155, -18.7f, 230.1f),
        S("F_Walker_B", "F", false, 6, 234, 203, 6.5f, 232.6f),
        S("F_Walker_C", "F", false, -6, 246, 180, -6.5f, 246.2f),
        S("F_Swooper_A", "F", true, -20, 244, 160, -22.8f, 246.1f),
        S("F_Swooper_B", "F", true, 10, 246, 202, 12.3f, 247.2f),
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
        public string AreaKey;   // null = corridor
        public float GroundY;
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

    private static HazDef H(string name, string group, HKind kind, float sx, float sz, float fx, float fz, float param, float phase, string area, int dir = 1, float speed = 35f)
    {
        return new HazDef { Name = name, Group = group, Kind = kind, Spec = new Vector2(sx, sz), Pos = new Vector2(fx, fz), Param = param, Phase = phase, AreaKey = area, Dir = dir, Speed = speed };
    }

    private static readonly HazDef[] Hazards =
    {
        H("C1_SpikeTeach", "Corridors", HKind.Spike, 0, 68, 0, 68, 0, 0f, null),
        H("C3_SweeperTeach", "Corridors", HKind.Sweeper, -3, 200, -1.9f, 197.2f, 3.0f, 0f, null, 1, 30f),
        H("E2_Spike_A", "Encounter_02", HKind.Spike, -15, 95, -15.4f, 92.7f, 0, 0f, "E2"),
        H("E2_Spike_B", "Encounter_02", HKind.Spike, -1, 96, -0.4f, 94.5f, 0, 2.5f, "E2"),
        H("E2_RockZone", "Encounter_02", HKind.Rock, -8, 104, -9.1f, 102.5f, 5.5f, 0f, "E2"),
        H("F_Spike_A", "FinalArena", HKind.Spike, -18, 222, -18, 222, 0, 0f, "F"),
        H("F_Spike_B", "FinalArena", HKind.Spike, 6, 222, 6, 222, 0, 2.5f, "F"),
        H("F_Spike_C", "FinalArena", HKind.Spike, -6, 238, -4.9f, 234.3f, 0, 1.25f, "F"),
        H("F_RockZone_A", "FinalArena", HKind.Rock, -16, 238, -14.8f, 239.5f, 5.0f, 0f, "F"),
        H("F_RockZone_B", "FinalArena", HKind.Rock, 4, 240, 3.2f, 242.3f, 5.0f, 1.5f, "F"),
        H("F_Sweeper", "FinalArena", HKind.Sweeper, -6, 226, -6.4f, 223.5f, 4.5f, 0f, "F", -1, 35f),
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

    // Size scales the rock (1.4, 0.9, 1.2) * size; visible height after 20% sinking = ~1.44 * size.
    private static readonly CoverDef[] Cover =
    {
        CV("E1", 1, -8, 36, 0.8f), CV("E1", 2, 19, 38, 0.9f), CV("E1", 3, 0, 52, 0.8f),
        CV("E2", 1, -22, 90, 0.8f), CV("E2", 2, 6, 92, 1.0f), CV("E2", 3, -1, 110, 0.9f),
        CV("E3", 1, -4, 152, 1.0f), CV("E3", 2, 16, 154, 1.2f), CV("E3", 3, -6, 172, 1.1f), CV("E3", 4, 20, 170, 1.0f),
        CV("F", 1, -24, 226, 1.1f), CV("F", 2, 12, 226, 1.2f), CV("F", 3, -22, 214, 1.0f), CV("F", 4, 10, 214, 1.1f),
        CV("F", 5, -12, 252, 1.3f),
    };

    private sealed class EncDef
    {
        public string Key, Group;
        public int ActiveCount;
    }

    private static readonly EncDef[] Encounters =
    {
        new EncDef { Key = "E1", Group = "Enc1", ActiveCount = 2 },
        new EncDef { Key = "E2", Group = "Enc2", ActiveCount = 3 },
        new EncDef { Key = "E3", Group = "Enc3", ActiveCount = 2 },
        new EncDef { Key = "F", Group = "Final", ActiveCount = 5 },
    };

    // Density per 100 m2 of dressing zone: trees, rocks, bushes, tufts, flowers (clusters).
    private static readonly Dictionary<string, float[]> Densities = new Dictionary<string, float[]>
    {
        { "Start", new[] { 1.2f, 1.0f, 1.5f, 25f, 4f } },
        { "E1", new[] { 0.6f, 0.8f, 1.0f, 20f, 3f } },
        { "E2", new[] { 0.6f, 1.0f, 0.8f, 15f, 2f } },
        { "E3", new[] { 0.3f, 0.5f, 0.5f, 18f, 3f } },
        { "F", new[] { 0.5f, 1.0f, 0.5f, 12f, 2f } },
        { "End", new[] { 0.5f, 0.3f, 1.0f, 15f, 3f } },
        { "Corridors", new[] { 2.0f, 1.0f, 2.0f, 20f, 3f } },
    };

    // =====================================================================================================
    // State shared by the build steps
    // =====================================================================================================

    private static float[,] heights;       // [z, x] world-space metres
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
        failCount = 0;
        errorCount = 0;
        nTrees = nRocks = nBushes = nTufts = nFlowers = nPebbles = 0;
        rng = new System.Random(Seed);
        bool savedRunInBackground = PlayerSettings.runInBackground;

        try
        {
            Log("Build started (seed " + Seed + ")");
            InitRoute();
            LogMovedObjects();

            EnsureFolder(MatDir);
            EnsureFolder(TexDir);
            EnsureFolder(MeshDir);

            // Heights first: slots and hazards need the ground height.
            GenerateHeights();
            foreach (SlotDef s in Slots) s.GroundY = HeightAt(s.Pos.x, s.Pos.y);
            foreach (HazDef h in Hazards) h.GroundY = HeightAt(h.Pos.x, h.Pos.y);

            CreateMeshAssets();
            CreateMaterialAssets();
            TerrainLayer[] layers = CreateTerrainLayers();

            Scene scene = PrepareScene();
            if (!scene.IsValid()) { Error("could not open the Wilderness scene"); return false; }

            GameObject level = new GameObject("Level");
            Transform levelT = level.transform;

            BuildTerrain(levelT, layers);
            Transform env = NewGO("Environment", levelT).transform;
            BuildAreaMarkers(levelT);
            BuildHazards(levelT);
            BuildEnemySpawns(levelT);
            BuildLevelEnd(levelT);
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
        const string slotReason = "validation V9: hazard clearance (edge to spawn >= 5 m) and V6 spacing";
        const string hazReason = "validation V9: hazard-to-hazard edge >= 4 m, hazard-to-spawn >= 5 m, hazard-to-entrance >= 8 m";
        foreach (SlotDef s in Slots)
            if ((s.Pos - s.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + s.Name + " (" + s.Spec.x + "," + s.Spec.y + ") -> (" + s.Pos.x + "," + s.Pos.y + ")  " + slotReason);
        foreach (HazDef h in Hazards)
            if ((h.Pos - h.Spec).sqrMagnitude > 1e-4f)
                Log("MOVED " + h.Name + " (" + h.Spec.x + "," + h.Spec.y + ") -> (" + h.Pos.x + "," + h.Pos.y + ")  " + hazReason);
        Log("Check definitions: V9 spawn clearance = distance(hazard centre, spawn) - hazard footprint radius >= 5 m; " +
            "footprint radius = 2.12 (spike, circumscribed circle of 3x3), zone radius (rock zone, strike centres; impact adds 1.8), " +
            "arm + 0.25 (sweeper). Hazard-to-hazard = edge-to-edge >= 4 m. Hazard-to-entrance = edge-to-point >= 8 m. " +
            "V6 spacing = centre-to-centre.");
        Log("NOTE terrain extents differ from the spec: origin z -30 (spec -20), depth 330 (spec 320), height 32 m (spec 24 m). " +
            "Reason: the start arena's playable mask ends 4 m from the spec edge (V11 needs the walkable cliff foot >= 4 m from the edge), " +
            "and 11 m floor + 10 m cliff + 6 m edge rise would clip at 24 m.");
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

    private static void InitRoute()
    {
        routeS = new float[Route.Length];
        for (int i = 1; i < Route.Length; i++) routeS[i] = routeS[i - 1] + Vector2.Distance(Route[i - 1], Route[i]);

        var aS = new List<float>();
        var aY = new List<float>();
        for (int i = 0; i < Route.Length; i++)
        {
            if (float.IsNaN(RouteAnchorY[i])) continue;
            aS.Add(routeS[i]);
            aY.Add(RouteAnchorY[i]);
        }
        anchorS = aS.ToArray();
        anchorY = aY.ToArray();
    }

    private static float RouteLength { get { return routeS[routeS.Length - 1]; } }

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

    // Distance to the playable mask: arena radius + 4 m, corridor 9 m. Negative = inside.
    private static float MaskDistance(float x, float z)
    {
        float d = RouteDist(x, z) - 9f;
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

        float stepX = TerrainSize.x / (HeightRes - 1);
        float stepZ = TerrainSize.z / (HeightRes - 1);
        for (int iz = 0; iz < HeightRes; iz++)
        {
            float z = TerrainOrigin.z + iz * stepZ;
            for (int ix = 0; ix < HeightRes; ix++)
            {
                float x = TerrainOrigin.x + ix * stepX;
                heights[iz, ix] = ComputeHeight(x, z, o1x, o1z, o2x, o2z, o3x, o3z);
            }
        }
    }

    private static float ComputeHeight(float x, float z, float o1x, float o1z, float o2x, float o2z, float o3x, float o3z)
    {
        float dR = RouteQuery(x, z, out float s);
        float baseY = ProfileAtS(s);

        float wArena = 0f;
        float arenaY = baseY;
        float flatDist = Mathf.Max(0f, dR - 3f);   // distance beyond the flat core of the route
        float maskDist = dR - 9f;                    // distance beyond the playable mask
        var p = new Vector2(x, z);
        foreach (Area a in Areas)
        {
            float dc = Vector2.Distance(p, a.C);
            float w = 1f - Smooth(0.85f * a.R, a.R + 4f, dc);
            if (w > wArena) { wArena = w; arenaY = a.Y; }
            flatDist = Mathf.Min(flatDist, Mathf.Max(0f, dc - 0.85f * a.R));
            maskDist = Mathf.Min(maskDist, dc - (a.R + 4f));
        }

        // Rolling hills fade out towards the flat cores so the blend zones stay gentle.
        float amp = 2.5f * Smooth(0f, 12f, flatDist);
        float n = 0.6f * (2f * Mathf.PerlinNoise(x / 25f + o1x, z / 25f + o1z) - 1f)
                + 0.4f * (2f * Mathf.PerlinNoise(x / 45f + o2x, z / 45f + o2z) - 1f);
        float h = baseY + amp * n;
        h = Mathf.Lerp(h, arenaY, wArena);
        h += 0.04f * (2f * Mathf.PerlinNoise(x / 6f + o3x, z / 6f + o3z) - 1f);   // micro noise

        // Border cliffs (peak gradient ~60 degrees, not climbable) and an extra rise at the terrain edge.
        if (maskDist > 0f) h += 10f * Smooth(0f, 8f, maskDist);
        float edge = Mathf.Min(Mathf.Min(x - TerrainOrigin.x, TerrainOrigin.x + TerrainSize.x - x),
                               Mathf.Min(z - TerrainOrigin.z, TerrainOrigin.z + TerrainSize.z - z));
        h += 6f * (1f - Smooth(0f, 12f, edge));
        return h;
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
        return new[] { MakeLayer("TL_Grass", grass), MakeLayer("TL_Dirt", dirt), MakeLayer("TL_Rock", rock) };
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
        Log("terrain built: " + HeightRes + "x" + HeightRes + " heightmap, size " + TerrainSize);
    }

    // Dirt along the whole route (with +-0.4 m noisy edges), rock on steep ground, grass elsewhere.
    private static float[,,] PaintAlphamaps()
    {
        var a = new float[AlphaRes, AlphaRes, 3];
        float r = new System.Random(Seed + 5).Next(0, 1000);
        for (int iz = 0; iz < AlphaRes; iz++)
        {
            float z = TerrainOrigin.z + (iz + 0.5f) / AlphaRes * TerrainSize.z;
            for (int ix = 0; ix < AlphaRes; ix++)
            {
                float x = TerrainOrigin.x + (ix + 0.5f) / AlphaRes * TerrainSize.x;
                float dR = RouteDist(x, z);
                float edge = 0.4f * (2f * Mathf.PerlinNoise(x * 0.8f + r, z * 0.8f + r) - 1f);
                float dirt = 1f - Smooth(1.8f, 2.8f, dR + edge);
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
    // Area markers (Encounter_xx / StartingArea) and starting-area props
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
        // Starting area
        Area start = AreaByKey("Start");
        Transform sa = NewGO("StartingArea", level).transform;
        areaRoots["Start"] = sa;
        NewGO("Marker", sa, Ground(start.C.x, start.C.y));
        NewGO("PlayerStart", sa, Ground(Route[0].x, Route[0].y, 0.05f));
        BuildSignPost(sa, "SignPost_Start", new Vector2(-3.5f, 16f), 0f);
        BuildLog(sa, "Log_Start", new Vector2(5f, 6f));

        // Encounters
        foreach (EncDef enc in Encounters)
        {
            Area a = AreaByKey(enc.Key);
            Transform t = NewGO(a.Label, level).transform;
            areaRoots[enc.Key] = t;
            NewGO("ArenaMarker", t, Ground(a.C.x, a.C.y));
            NewGO("Entrance", t, Ground(Route[a.EntranceIdx].x, Route[a.EntranceIdx].y));
            NewGO("Exit", t, Ground(Route[a.ExitIdx].x, Route[a.ExitIdx].y));
            int n = 0;
            foreach (CoverDef cv in Cover)
            {
                if (cv.Enc != enc.Key) continue;
                n++;
                MakeRock(t, "Cover_" + n.ToString("00"), Ground(cv.Pos.x, cv.Pos.y), cv.Size, Rand(0f, 360f), n % 3, n % 2 == 0, true, true);
            }

            // Signpost 3.5 m off the path at the arena entrance (alternating sides), facing the incoming player.
            Vector2 p = Route[a.EntranceIdx];
            Vector2 dir = (Route[a.EntranceIdx + 1] - Route[a.EntranceIdx - 1]).normalized;
            Vector2 side = new Vector2(-dir.y, dir.x) * (signIndex++ % 2 == 0 ? 3.5f : -3.5f);
            BuildSignPost(t, "SignPost_" + a.Label, p + side, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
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
        Transform hz = NewGO("Hazards", level).transform;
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
        DamageSource ds = AddDamageSource(trigger, root, false, 12f, 6f, interval);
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
        SetFloat(spike, "damage", 12f);
        SetFloat(spike, "knockback", 6f);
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
        Vector3 bp = Ground(0f, 285f);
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

        // Stone circle: six rocks at r 5 around the centre; the three on the entrance (south) side have no collider.
        Transform circle = NewGO("StoneCircle", root.transform).transform;
        for (int i = 0; i < 6; i++)
        {
            float ang = (30f + i * 60f) * Mathf.Deg2Rad;
            Vector2 p = end.C + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 5f;
            bool front = Mathf.Sin(ang) < 0f;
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
        player.transform.SetPositionAndRotation(pos, Quaternion.identity);

        Camera cam = Camera.main;
        if (cam != null)
            cam.transform.SetPositionAndRotation(pos + new Vector3(0f, 2.4f, -4.5f), Quaternion.Euler(15f, 0f, 0f));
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
            lanes.Add(new[] { s.Pos, Route[a.EntranceIdx] });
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
                if (key == null && RouteDist(c.x, c.y) <= 9f) key = "Corridors";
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
    // Validation (V1-V14)
    // =====================================================================================================

    // A collider that counts as level scenery for the clearance checks: not terrain, not a trigger, not the player or an enemy.
    private static bool IsScenery(Collider c)
    {
        if (c == null || c is TerrainCollider || c.isTrigger) return false;
        if (c.GetComponentInParent<PlayerHealth>() != null) return false;
        if (c.GetComponentInParent<EnemyChaser>() != null) return false;
        if (c.GetComponentInParent<SwooperController>() != null) return false;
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

    private static T FindIn<T>(Transform root, string path) where T : Component
    {
        Transform t = root.Find(path);
        return t != null ? t.GetComponent<T>() : null;
    }

    private static void Validate(GameObject level)
    {
        Transform lt = level.transform;
        var terrain = level.GetComponentInChildren<Terrain>();
        TerrainCollider tc = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
        if (tc == null) { Check("V1 Placement", false, "no TerrainCollider"); return; }

        // Collect placed objects from the real scene.
        var spawnObjs = new List<Transform>();
        foreach (EnemyChaser e in level.GetComponentsInChildren<EnemyChaser>(true)) spawnObjs.Add(e.transform);
        foreach (SwooperController s in level.GetComponentsInChildren<SwooperController>(true)) spawnObjs.Add(s.transform);
        var hazObjs = new List<HazardBase>(level.GetComponentsInChildren<HazardBase>(true));
        GameObject player = GameObject.FindWithTag("Player");
        Transform levelEnd = lt.Find("LevelEnd");

        // ---- V1 placement ----
        {
            var points = new List<KeyValuePair<string, Vector3>>();
            foreach (Transform t in spawnObjs) points.Add(new KeyValuePair<string, Vector3>(t.name, t.position));
            foreach (HazardBase h in hazObjs) points.Add(new KeyValuePair<string, Vector3>(h.name, h.transform.position));
            if (player != null) points.Add(new KeyValuePair<string, Vector3>("PlayerStart", player.transform.position));
            if (levelEnd != null) points.Add(new KeyValuePair<string, Vector3>("LevelEnd", levelEnd.position));
            int bad = 0;
            float worst = 0f;
            foreach (var kv in points)
            {
                Vector3 p = kv.Value;
                bool inside = p.x >= -55f && p.x <= 55f && p.z >= -15f && p.z <= 295f;
                float dy = float.MaxValue;
                if (tc.Raycast(new Ray(p + Vector3.up * 60f, Vector3.down), out RaycastHit hit, 200f)) dy = Mathf.Abs(hit.point.y - p.y);
                worst = Mathf.Max(worst, dy == float.MaxValue ? 99f : dy);
                if (!inside || dy > 0.15f) { bad++; Debug.LogWarning(Tag + "V1 " + kv.Key + " at " + p + " inside=" + inside + " dy=" + dy); }
            }
            Check("V1 Placement", bad == 0 && points.Count > 0, points.Count + " objects, worst terrain dy " + worst.ToString("F3") + " m, bad " + bad);
        }

        // ---- V2 arena flatness ----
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
                    worst = Mathf.Max(worst, SlopeDeg(p.x, p.y));
                }
            }
            Check("V2 Arena flatness", worst < 5f, "max slope " + worst.ToString("F2") + " deg over 64 samples x " + Areas.Length + " areas (limit < 5)");
        }

        // ---- V3 route slope ----
        {
            float max = 0f, sum = 0f;
            int n = 0;
            Vector2 worstAt = Vector2.zero;
            for (float s = 0f; s <= RouteLength; s += 1f)
            {
                Vector2 p = RoutePoint(s, out Vector2 dir);
                Vector2 perp = new Vector2(-dir.y, dir.x);
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 q = p + perp * (2f * k);
                    float sl = SlopeDeg(q.x, q.y);
                    if (sl > max) { max = sl; worstAt = q; }
                    sum += sl;
                    n++;
                }
            }
            float mean = sum / Mathf.Max(1, n);
            Check("V3 Route slope", max <= 20f && mean <= 12f, "max " + max.ToString("F2") + " deg at " + worstAt + ", mean " + mean.ToString("F2") + " deg over " + n + " samples (limits 20 / 12)");
        }

        // ---- V4 route clearance, V5 corridor width, V10 keep-out near the route ----
        {
            int hits4 = 0, samples4 = 0, hits5 = 0, samples5 = 0, hits10 = 0, samples10 = 0;
            string first4 = null, first5 = null, first10 = null;
            for (float s = 0f; s <= RouteLength; s += 0.5f)
            {
                Vector2 p = RoutePoint(s, out Vector2 dir);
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
            Check("V4 Route clearance", hits4 == 0, samples4 + " capsule samples, scenery hits " + hits4 + (first4 != null ? " first " + first4 : ""));
            Check("V5 Corridor width", hits5 == 0, samples5 + " side rays (3 m), scenery hits " + hits5 + (first5 != null ? " first " + first5 : ""));
            Check("V10 Keep-out (route)", hits10 == 0, samples10 + " samples, collidable dressing within 3 m of centreline: " + hits10 + (first10 != null ? " first " + first10 : ""));
        }

        // ---- V6 enemy spacing ----
        {
            var issues = new List<string>();
            float minSame = float.MaxValue, minDiff = float.MaxValue;
            for (int i = 0; i < Slots.Length; i++)
            {
                SlotDef a = Slots[i];
                Area area = AreaByKey(a.Enc);
                float dEntrance = Dist(a.Pos, Route[area.EntranceIdx]);
                if (dEntrance < (a.Swooper ? 23f : 18f)) issues.Add(a.Name + " entrance " + dEntrance.ToString("F1"));
                if (Dist(a.Pos, Route[0]) < 20f) issues.Add(a.Name + " near player start");
                if (Dist(a.Pos, Route[area.PrevExitIdx]) < 20f) issues.Add(a.Name + " near previous exit " + Dist(a.Pos, Route[area.PrevExitIdx]).ToString("F1"));
                for (int j = i + 1; j < Slots.Length; j++)
                {
                    SlotDef b = Slots[j];
                    float d = Dist(a.Pos, b.Pos);
                    if (a.Enc == b.Enc) { minSame = Mathf.Min(minSame, d); if (d < 10f) issues.Add(a.Name + "-" + b.Name + " " + d.ToString("F1")); }
                    else { minDiff = Mathf.Min(minDiff, d); if (d < 25f) issues.Add(a.Name + "-" + b.Name + " " + d.ToString("F1")); }
                }
            }
            Check("V6 Enemy spacing", issues.Count == 0, "min same-encounter " + minSame.ToString("F1") + " m (>=10), min cross-encounter " + minDiff.ToString("F1") + " m (>=25)" +
                  (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
        }

        // ---- V7 enemy lanes ----
        {
            int hits = 0, samples = 0;
            string first = null;
            foreach (SlotDef s in Slots)
            {
                Area a = AreaByKey(s.Enc);
                foreach (Vector2 target in new[] { a.C, Route[a.EntranceIdx] })
                {
                    float len = Dist(s.Pos, target);
                    int steps = Mathf.CeilToInt(len / 0.5f);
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
            // No crown renderer above 3 m inside 0.9 R of the encounter-3 and final arenas.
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
                        Debug.LogWarning(Tag + "V8 crown: " + r.name + " in " + r.transform.parent.name + " at " + tp + " distance to " + a.Key + " centre " + dcr.ToString("F2") +
                                         ", crown radius " + crownR.ToString("F2") + ", limit " + (0.9f * a.R).ToString("F2"));
                    }
                }
            }
            Check("V8 Swooper clearance", bad == 0 && crowns == 0, "swoopers failing " + bad + ", crowns above 3 m inside 0.9 R: " + crowns + (first != null ? " first " + first : ""));
        }

        // ---- V9 hazards ----
        {
            var issues = new List<string>();
            float minSpawn = float.MaxValue, minPair = float.MaxValue, minEntr = float.MaxValue, worstSlope = 0f;
            Vector2[] entrances = { Route[2], Route[6], Route[10], Route[14] };
            for (int i = 0; i < Hazards.Length; i++)
            {
                HazDef h = Hazards[i];
                float fp = h.Footprint;
                worstSlope = Mathf.Max(worstSlope, SlopeDeg(h.Pos.x, h.Pos.y));
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * 45f * Mathf.Deg2Rad;
                    Vector2 q = h.Pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * fp;
                    worstSlope = Mathf.Max(worstSlope, SlopeDeg(q.x, q.y));
                }
                foreach (SlotDef s in Slots)
                {
                    float e = Dist(h.Pos, s.Pos) - fp;
                    minSpawn = Mathf.Min(minSpawn, e);
                    if (e < 5f) issues.Add(h.Name + " to " + s.Name + " " + e.ToString("F1"));
                }
                for (int j = i + 1; j < Hazards.Length; j++)
                {
                    float e = Dist(h.Pos, Hazards[j].Pos) - fp - Hazards[j].Footprint;
                    minPair = Mathf.Min(minPair, e);
                    if (e < 4f) issues.Add(h.Name + "-" + Hazards[j].Name + " " + e.ToString("F1"));
                }
                foreach (Vector2 en in entrances)
                {
                    float e = Dist(h.Pos, en) - fp;
                    minEntr = Mathf.Min(minEntr, e);
                    if (e < 8f) issues.Add(h.Name + " entrance " + e.ToString("F1"));
                }
                if (h.AreaKey == null)
                {
                    float width = h.Kind == HKind.Spike ? 3f : h.Param * 2f;
                    if (width / 12f > 0.5f + 1e-4f) issues.Add(h.Name + " fills " + (width / 12f).ToString("P0") + " of the corridor");
                }

                // Component values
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
                var hb = ht.GetComponent<HazardBase>();
                if (hb != null && hb.PhaseOffset < 0f) issues.Add(h.Name + " negative phase");
            }
            Check("V9 Hazards", issues.Count == 0 && worstSlope < 8f,
                  "hazards " + Hazards.Length + ", min edge-to-spawn " + minSpawn.ToString("F1") + " (>=5), min edge-to-edge " + minPair.ToString("F1") + " (>=4), min edge-to-entrance " +
                  minEntr.ToString("F1") + " (>=8), worst footprint slope " + worstSlope.ToString("F1") + " deg (<8)" + (issues.Count > 0 ? "; issues: " + string.Join(", ", issues) : ""));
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

        // ---- V11 containment ----
        {
            int w = (int)TerrainSize.x + 1, d = (int)TerrainSize.z + 1;
            var visited = new bool[w * d];
            var queue = new Queue<int>();
            int sx = Mathf.RoundToInt(Route[0].x - TerrainOrigin.x), sz = Mathf.RoundToInt(Route[0].y - TerrainOrigin.z);
            visited[sz * w + sx] = true;
            queue.Enqueue(sz * w + sx);
            int count = 0;
            float minEdge = float.MaxValue;
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                count++;
                int cx = cur % w, cz = cur / w;
                minEdge = Mathf.Min(minEdge, Mathf.Min(Mathf.Min(cx, w - 1 - cx), Mathf.Min(cz, d - 1 - cz)));
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + dx[k], nz = cz + dz[k];
                    if (nx < 0 || nz < 0 || nx >= w || nz >= d) continue;
                    int ni = nz * w + nx;
                    if (visited[ni]) continue;
                    // A cell is walkable when the surface slope there is 45 degrees or less (the player's slope limit).
                    if (SlopeDeg(TerrainOrigin.x + nx, TerrainOrigin.z + nz) > 45f) continue;
                    visited[ni] = true;
                    queue.Enqueue(ni);
                }
            }
            Check("V11 Containment", minEdge >= 4f, "flood fill reached " + count + " cells, closest to the terrain edge " + minEdge.ToString("F1") + " m (>=4)");
        }

        // ---- V12 camera ----
        {
            int samples = 0, hits = 0;
            string first = null;
            for (float s = 0f; s <= RouteLength; s += 2f)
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
            Check("V12 Camera", pct <= 2f, hits + "/" + samples + " route samples blocked (" + pct.ToString("F1") + "%, limit 2%)" + (first != null ? " first " + first : ""));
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
            Check("V13 Wiring (scene)", missing == 0 && pause && end && tagged && errorCount == 0,
                  "missing scripts " + missing + ", PauseMenu " + pause + ", LevelEnd " + end + ", Player tag " + tagged + ", builder errors " + errorCount);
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
            bool counts = walkers == 8 && swoopers == 4 && perGroup.ToString().Contains("Enc1 2w/0s") && perGroup.ToString().Contains("Enc2 3w/0s")
                          && perGroup.ToString().Contains("Enc3 0w/2s") && perGroup.ToString().Contains("Final 3w/2s");
            bool budget = nTrees <= BudgetTrees && nRocks <= BudgetRocks && nBushes <= BudgetBushes && nTufts <= BudgetTufts && tris <= BudgetTris;
            Check("V14 Counts and budget", counts && budget,
                  "default enemies: " + perGroup + "(total " + walkers + " walkers, " + swoopers + " swoopers); trees " + nTrees + "/" + BudgetTrees + ", rocks " + nRocks + "/" + BudgetRocks +
                  ", bushes " + nBushes + "/" + BudgetBushes + ", tufts " + nTufts + "/" + BudgetTufts + ", flower heads " + nFlowers + ", pebbles " + nPebbles + ", triangles " + tris + "/" + BudgetTris);
        }
    }
}
