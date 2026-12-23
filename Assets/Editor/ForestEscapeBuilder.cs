using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Builds "ForestEscape", the level after the laboratory (SciFiFacility loads it through its Next Level button).
/// The robot steps out of the lab's half-open emergency door into a low-poly forest and runs north:
///
///   0 lab door in the hillside → 1 forest trail → 2 walker clearing → 3 river crossing (rafts, no enemies) →
///   4 river meadow (walkers) → 5 river rapids (walkers on an island and the far bank, rafts) → 6 bat glade (one bat) →
///   7 rocky ascent (bats over rock ledges) → 8 cliff bridge (no enemies) → 9 turret ridge (one turret) →
///   10 gorge bridge (turret covers the far half; rock spire with cover) → 11 pine grove (walkers + bat) →
///   12 cave-mouth arena (walkers, bats and a turret) → 13 cave entrance (fade to black, level complete).
///
/// Everything is placed by code so the level is reproducible and every placement is reported:
///   • terrain: a faceted low-poly mesh (2 m grid, vertex colours, Platformer/Vertex Color Lit) generated from a
///     path corridor (height, width, valley walls) carved by rivers, a ravine and two gorges; chunked 32 x 32 m with
///     mesh colliders; invisible boundary walls (collider-only mesh on layer Ignore Raycast) 3.5 m outside the
///     corridor so the steep valley sides can't be climbed out of;
///   • platforms: generated rock pillars (flat tops at exact heights), log rafts (MovingPlatform), Polytope bridges;
///   • mountains, rocks and trees: Jermesa Studio "Mountain Terrain, Rocks and Tree" (mountain_terrain_01, rock_set_01..04,
///     tree_01 through the ForestTree variant: alpha-clipped leaves, trunk collider only, distance culling);
///   • other dressing: k0rveen LowPoly Environment Pack + Polytope Lowpoly Environment (bushes, grass, flowers, logs,
///     mushrooms, water, bridge, fence), the 3D Scifi Kit door pieces for the lab exit;
///   • gameplay: the existing enemy prefabs (walker, bat, turret), EncounterController / EncounterTrigger,
///     RoomCheckpoint (+ lives), FallRecoveryZone, hazard skulls, TutorialPrompts, ObjectiveDisplay, EscapeEnding.
/// The scene starts as a copy of Demo.unity (player with the blaster, camera, input, HUD, menus, game flow); the
/// player starts in Gun mode. An existing ForestEscape.unity is backed up to Docs/backups and replaced in place.
/// </summary>
public static partial class ForestEscapeBuilder
{
    public const string ScenePath = "Assets/Scenes/ForestEscape.unity";
    public const string SceneName = "ForestEscape";
    private const string SourceScenePath = "Assets/Scenes/Demo.unity";
    private const string LabScenePath = "Assets/Scenes/SciFiFacility.unity";
    private const string Folder = "Assets/Level/Forest";
    private const string MeshAssetPath = Folder + "/ForestMeshes.asset";
    private const string LabGlowMaterialPath = Folder + "/LabDoorGlow.mat";
    private const string AlarmLampMaterialPath = Folder + "/AlarmLamp.mat";
    private const string CaveVoidMaterialPath = Folder + "/CaveVoid.mat";
    private const string CaveShadeMaterialPath = Folder + "/CaveShade.mat";
    private const string DeepForestProfilePath = Folder + "/DeepForestProfile.asset";
    private const string CaveProfilePath = Folder + "/CaveMouthProfile.asset";
    private const string MT = "Assets/Mountain Terrain rocks and tree/Prefab/"; // Jermesa Studio "Mountain Terrain, Rocks and Tree" (free, Asset Store)
    private const string ForestTreePath = Folder + "/Prefabs/ForestTree.prefab";
    private const string LeavesMaterialPath = Folder + "/ForestTreeLeaves.mat";
    private const string K = "Assets/LowPoly Environment Pack/Prefabs/";
    private const string PT = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs/";
    private const string BridgePrefabPath = "Assets/Polytope Studio/Lowpoly_Village/Prefabs/Modular/Bridge/PT_Wooden_Bridge_02.prefab";
    private const string FencePrefabPath = "Assets/Polytope Studio/Lowpoly_Village/Prefabs/Modular/Fence/PT_Modular_Fence_Wood_02.prefab";
    private const string KitRoot = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/Prefabs/";
    private const string WaterMaterialPath = "Assets/Polytope Studio/Lowpoly_Environments/Sources/Materials/PT_Water_mat.mat";
    private const string SkyMaterialPath = "Assets/LowPoly Environment Pack/Demo/Skybox.mat";
    private const string WalkerPath = "Assets/Prefabs/EnemyWalker.prefab";
    private const string BatPath = "Assets/Prefabs/EnemyBat.prefab";
    private const string TurretPath = "Assets/Prefabs/EnemyTurret.prefab";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string ParticleMaterialPath = "Assets/VFX/VFX_Particle.mat";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee"; // LiberationSans SDF
    private const int BoundaryLayer = 2; // Ignore Raycast: blocks bodies, ignored by the camera, the blaster and turret shells

    private static StringBuilder report;
    private static readonly Dictionary<string, GameObject> prefabCache = new Dictionary<string, GameObject>();
    private static readonly Dictionary<string, int> propCounts = new Dictionary<string, int>();
    private static readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private static readonly HashSet<Collider> terrainColliders = new HashSet<Collider>();
    private static readonly List<(Vector2 c, float r)> exclusions = new List<(Vector2, float)>();
    private static System.Random rng;

    // =================================================================================================
    // Layout data (metres; x across, z forward = north, y up)
    // =================================================================================================

    /// <summary>Corridor point: centre (x, z), walking height y, half width w, height of the valley sides above y.</summary>
    private struct PathPoint
    {
        public float x, z, y, w, wall;
        public PathPoint(float x, float z, float y, float w, float wall) { this.x = x; this.z = z; this.y = y; this.w = w; this.wall = wall; }
    }

    private static readonly PathPoint[] DesignPath =
    {
        // 0-1 lab door apron and forest trail
        new PathPoint(0f, -3f, -0.05f, 4f, 16f),
        new PathPoint(0f, 4f, -0.05f, 5f, 10f),
        new PathPoint(-1f, 13f, 0f, 4f, 7f),
        new PathPoint(-6f, 24f, -0.3f, 4f, 6f),
        new PathPoint(-5f, 35f, 0f, 4f, 7f),
        new PathPoint(1f, 45f, 0.2f, 4.5f, 6f),
        // 2 walker clearing
        new PathPoint(4f, 54f, 0.3f, 6f, 5f),
        new PathPoint(5f, 63f, 0.3f, 12f, 5f),
        new PathPoint(6f, 72f, 0.3f, 13f, 5f),
        new PathPoint(5f, 80f, 0.3f, 11f, 5f),
        new PathPoint(3f, 88f, 0.2f, 6f, 5f),
        // 3 river crossing (river centre z 106)
        new PathPoint(1f, 94f, 0f, 8f, 5f),
        new PathPoint(0f, 106f, 0f, 8f, 5f),
        new PathPoint(0f, 118f, 0.2f, 8f, 5f),
        // 4 river meadow
        new PathPoint(2f, 125f, 0.3f, 12f, 4f),
        new PathPoint(2f, 133f, 0.3f, 12f, 4f),
        new PathPoint(0f, 141f, 0.1f, 7f, 5f),
        // 5 river rapids (river centre z 160)
        new PathPoint(0f, 148f, 0f, 9f, 5f),
        new PathPoint(0f, 160f, 0f, 9f, 5f),
        new PathPoint(0f, 173f, 0.1f, 8f, 5f),
        // 6 deeper forest and the bat glade
        new PathPoint(-3f, 182f, 0.4f, 4.5f, 7f),
        new PathPoint(-8f, 191f, 0.8f, 5f, 7f),
        new PathPoint(-9f, 200f, 1.0f, 13f, 6f),
        new PathPoint(-8f, 210f, 1.0f, 13f, 6f),
        new PathPoint(-3f, 220f, 1.0f, 5f, 7f),
        // 7 ravine rim, rock ledges up to the cliff top (y 8)
        new PathPoint(-1f, 229f, 1.0f, 6f, 7f),
        new PathPoint(0f, 259f, 8f, 6f, 7f),
        new PathPoint(-2f, 268f, 8f, 6f, 7f),
        // 8 cliff bridge over gorge 1
        new PathPoint(-2f, 289f, 8f, 6f, 7f),
        // 9 turret ridge
        new PathPoint(-2f, 306f, 8f, 7f, 6f),
        new PathPoint(2f, 314f, 8f, 12f, 6f),
        new PathPoint(2f, 326f, 8f, 12f, 6f),
        new PathPoint(0f, 334f, 8f, 6f, 6f),
        // 10 gorge bridge
        new PathPoint(0f, 352f, 8f, 6f, 7f),
        // 11 pine grove
        new PathPoint(0f, 369f, 8.2f, 6f, 6f),
        new PathPoint(-2f, 378f, 8.5f, 12f, 6f),
        new PathPoint(-2f, 392f, 8.5f, 12f, 6f),
        new PathPoint(0f, 401f, 8.5f, 5f, 7f),
        new PathPoint(0f, 403.5f, 8.5f, 5f, 7f),
        // 12 drop into the cave-mouth arena (floor 4.5)
        new PathPoint(0f, 405.5f, 4.5f, 6f, 10f),
        new PathPoint(0f, 416f, 4.5f, 15f, 10f),
        new PathPoint(0f, 430f, 4.5f, 15f, 10f),
        // 13 cave mouth: a narrow notch into a high cliff
        new PathPoint(0f, 440f, 4.5f, 7f, 16f),
        new PathPoint(0f, 448f, 4.5f, 3.5f, 20f),
        new PathPoint(0f, 457f, 4.5f, 3f, 20f),
    };

    /// <summary>A carved channel: river (water surface), ravine or gorge (deep floor).</summary>
    private class Channel
    {
        public string Name; public Vector2[] Line; public float Half, Edge, Floor; public float Water = float.NaN;
    }

    private static readonly Channel River1 = new Channel
    {
        Name = "River1", Half = 10f, Edge = 2f, Floor = -3.0f, Water = -1.4f,
        Line = new[] { new Vector2(-95f, 96f), new Vector2(-30f, 104f), new Vector2(-12f, 106f), new Vector2(12f, 106f), new Vector2(30f, 108f), new Vector2(95f, 116f) },
    };
    private static readonly Channel River2 = new Channel
    {
        Name = "River2", Half = 10f, Edge = 2f, Floor = -3.0f, Water = -1.4f,
        Line = new[] { new Vector2(-95f, 168f), new Vector2(-28f, 162f), new Vector2(-12f, 160f), new Vector2(12f, 160f), new Vector2(28f, 158f), new Vector2(95f, 150f) },
    };
    private static readonly Channel Ravine = new Channel
    {
        Name = "Ravine", Half = 12f, Edge = 2f, Floor = -6f,
        Line = new[] { new Vector2(-22f, 244f), new Vector2(22f, 244f) },
    };
    private static readonly Channel Gorge1 = new Channel
    {
        Name = "Gorge1", Half = 12f, Edge = 2.5f, Floor = -22f, Water = -20.8f,
        Line = new[] { new Vector2(-95f, 284f), new Vector2(-25f, 289f), new Vector2(25f, 289f), new Vector2(95f, 295f) },
    };
    private static readonly Channel Gorge2 = new Channel
    {
        Name = "Gorge2", Half = 12f, Edge = 2.5f, Floor = -22f, Water = -20.8f,
        Line = new[] { new Vector2(-95f, 358f), new Vector2(-25f, 352f), new Vector2(25f, 352f), new Vector2(95f, 347f) },
    };
    private static readonly Channel[] DesignChannels = { River1, River2, Ravine, Gorge1, Gorge2 };

    /// <summary>Active layout: the design one while the original sections are placed, then the world one (with the inserted sections).</summary>
    private static PathPoint[] path = DesignPath;
    private static Channel[] channels = DesignChannels;

    // Terrain grid
    private const float Cell = 2f;
    private const float GridX0 = -90f, GridX1 = 90f, GridZ0 = -40f, GridZ1 = 480f;
    private const int ChunkCells = 16;
    private const float BoundaryOffset = 3.5f;  // invisible walls this far outside the corridor edge
    private const float TerrainReach = 55f;     // terrain is generated up to this far outside the corridor

    // =================================================================================================
    // Menu
    // =================================================================================================

    [MenuItem("Platformer3D/Forest Escape/1. Build Scene (backs up and replaces the level)")]
    public static void BuildSceneMenu() => Debug.Log(BuildScene());

    [MenuItem("Platformer3D/Forest Escape/2. Link SciFiFacility -> ForestEscape (Next Level)")]
    public static void LinkMenu() => Debug.Log(LinkLabToForest());

    // =================================================================================================
    // Scene
    // =================================================================================================

    public static string BuildScene()
    {
        report = new StringBuilder("ForestEscapeBuilder.BuildScene\n");
        prefabCache.Clear();
        propCounts.Clear();
        generatedMeshes.Clear();
        terrainColliders.Clear();
        exclusions.Clear();
        groups.Clear();
        terrains.Clear();
        shiftedGround.Clear();
        logMeshes.Clear();
        rng = new System.Random(20261209);
        path = DesignPath;
        channels = DesignChannels;

        if (EditorSceneManager.GetActiveScene().isDirty)
            return report.Append("  STOP: the open scene has unsaved changes.").ToString();
        if (Shader.Find(WaterShader) == null) return report.Append($"  STOP: shader {WaterShader} not found (import Assets/Shaders/FlowingWater.shader first)").ToString();
        vertexCache.Clear();
        foreach (var required in new[] { WalkerPath, BatPath, TurretPath, PickupPrefabBuilder.HealthPath, PickupPrefabBuilder.AmmoPath, MT + "tree_01.prefab", $"{TexRoot}Sky/{SkyHdri}_4k.hdr" })
            if (AssetDatabase.LoadMainAssetAtPath(required) == null) return report.Append($"  STOP: missing {required}").ToString();

        EnsureFolder("Assets/Level", "Forest");
        report.Append(SciFiFacilityAdditions.ConfigureAudioImport());

        // ---- Scene file: a copy of Demo (player + blaster, camera, input, HUD, menus, game flow) ----
        EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single); // never overwrite an open forest scene
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            string backupDir = System.IO.Path.GetFullPath("Docs/backups");
            System.IO.Directory.CreateDirectory(backupDir);
            string backup = System.IO.Path.Combine(backupDir, $"ForestEscape_{System.DateTime.Now:yyyyMMdd_HHmmss}.unity");
            System.IO.File.Copy(System.IO.Path.GetFullPath(ScenePath), backup, false);
            System.IO.File.Copy(System.IO.Path.GetFullPath(SourceScenePath), System.IO.Path.GetFullPath(ScenePath), true);
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
            report.AppendLine($"  previous {ScenePath} backed up to {backup}; replaced by a copy of {SourceScenePath} (scene GUID kept)");
        }
        else
        {
            AssetDatabase.CopyAsset(SourceScenePath, ScenePath);
            report.AppendLine($"  copied {SourceScenePath} -> {ScenePath}");
        }
        if (AssetDatabase.LoadMainAssetAtPath(MeshAssetPath) != null)
        {
            AssetDatabase.DeleteAsset(MeshAssetPath);
            report.AppendLine($"  deleted the previous {MeshAssetPath} (regenerated below)");
        }
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Terrain" || root.name == "ObstacleCourse" || root.name.StartsWith("EnemyWalker") || root.name == "LevelGoal"
                || root.name == "BatTest" || root.name == "TurretTest")
            {
                report.AppendLine($"  removed Demo object '{root.name}'");
                Object.DestroyImmediate(root);
            }
        }
        report.AppendLine("  kept from Demo: Main Camera, Directional Light, Global Volume, Player (blaster, PlayerWeaponMode, PlayerGun), PlayerInput, EventSystem, " +
                          "MobileControls, HUD (health, lives, checkpoint notice, combat mode, crosshair), GameFlow (GameStateManager, LevelStats, PlayerLives, CheckpointManager), GameMenus, RespawnScreen");

        // ---- Hierarchy ----
        var environment = Group("Environment");
        var terrainGroup = Group("Terrain", environment);
        var boundaryGroup = Group("BoundaryWalls", environment);
        var water = Group("Water", environment);
        var cliffs = Group("RockCliffs", environment);
        var labExit = Group("S00_LabExit", environment);
        var trail = Group("S01_ForestTrail", environment);
        var clearing = Group("S02_WalkerClearing", environment);
        var river1 = Group("S03_RiverCrossing", environment);
        var meadow = Group("S04_RiverMeadow", environment);
        var rapids = Group("S05_RiverRapids", environment);
        var glade = Group("S06_BatGlade", environment);
        var ascent = Group("S07_RockyAscent", environment);
        var bridge1 = Group("S08_CliffBridge", environment);
        var ridge = Group("S09_TurretRidge", environment);
        var gorge2 = Group("S10_GorgeBridge", environment);
        var grove = Group("S11_PineGrove", environment);
        var arena = Group("S12_CaveMouthArena", environment);
        var cave = Group("S13_CaveEntrance", environment);
        var vegetation = Group("Vegetation", environment);
        var backdrop = Group("Backdrop", environment);
        var platforms = Group("MovingPlatforms");
        var enemies = Group("Enemies");
        var systems = Group("EncounterSystems");
        var triggers = Group("LevelTriggers");
        var checkpointGroup = Group("RoomCheckpoints", triggers);
        var tutorialZones = Group("TutorialZones", triggers);
        var fallTriggers = Group("FallRecoveryTriggers", triggers);
        var hazards = Group("FallHazardMarkers", triggers);
        var lighting = Group("Lighting");
        var audio = Group("Audio");
        var volumes = Group("PostVolumes");

        // ---- Materials, textures, terrain layers ----
        EnsureHDAssets();

        // ---- Pass 1: the original sections in design space ----
        BuildTerrainTiles(terrainGroup, false);
        BuildLabExit(labExit, lighting, audio);
        var p = BuildPlatformsAndBridges(river1, rapids, ascent, bridge1, ridge, gorge2, arena, platforms);
        DressSections(trail, clearing, river1, meadow, rapids, glade, ascent, bridge1, ridge, gorge2, grove, arena);
        BuildCaveEntrance(cave, lighting, audio);
        var e = BuildEnemiesAndEncounters(enemies, systems, p);
        Volumes(volumes);
        Ambience(audio);

        // ---- Extension: move everything after the inserts north, rebuild the ground in world space ----
        ShiftToWorld(environment, platforms, enemies, systems, lighting, audio, volumes);
        path = WorldPath();
        channels = WorldChannels();
        BuildTerrainTiles(terrainGroup, true);
        ReGroundShifted();
        BuildBoundary(boundaryGroup);
        BuildWater(water);
        Physics.SyncTransforms();

        // ---- New sections ----
        BuildWaterfallPool(environment, platforms, enemies, systems, audio, e);
        BuildCanyon(environment, enemies, systems, e);
        BuildHollow(environment, enemies, systems, audio, e);
        e.All = new[] { e.E1, e.E2, e.E3, e.E4, e.E5, e.E6, e.E7, e.E10, e.E8, e.E11, e.E12, e.Final };
        Physics.SyncTransforms();

        // ---- Cliffs from rocks, vegetation ----
        BuildRockCliffs(cliffs);
        Physics.SyncTransforms();
        Scatter(vegetation, backdrop);
        Physics.SyncTransforms();

        // ---- Pickups and enemy drops (2026-12-14) ----
        PlacePickups();
        AddLootDrops(e);
        Finish(); // river ends, ravine water (2026-12-24)
        CombatTuning.ApplyToOpenScene(report);

        // ---- Player: starts outside the lab door with the blaster drawn ----
        var player = Object.FindAnyObjectByType<PlayerController>();
        player.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 2.5f), Quaternion.identity);
        var weapon = player.GetComponent<PlayerWeaponMode>();
        var wso = new SerializedObject(weapon);
        wso.FindProperty("startMode").enumValueIndex = (int)PlayerWeaponMode.CombatMode.Gun;
        wso.ApplyModifiedPropertiesWithoutUndo();
        int ignoreBoundary = ~(1 << BoundaryLayer);
        var gun = player.GetComponent<PlayerGun>();
        var gso2 = new SerializedObject(gun);
        gso2.FindProperty("hitMask").intValue = ignoreBoundary;
        // Heat and energy cells (2026-12-14): sounds for overheat / cooled / empty; values are the script defaults.
        SetCue(gso2, "overheatSound", "gun_overheat", 0.85f);
        SetCue(gso2, "cooledSound", "gun_cooled", 0.6f);
        SetCue(gso2, "drySound", "gun_dry", 0.7f);
        gso2.FindProperty("useAmmo").boolValue = true;
        gso2.FindProperty("maxAmmo").intValue = PlayerGun.AmmoCap;
        gso2.FindProperty("startAmmo").intValue = 15;
        gso2.FindProperty("respawnAmmo").intValue = 12;
        gso2.ApplyModifiedPropertiesWithoutUndo();
        var hudRoot = GameObject.Find("HUD");
        var gunStatus = hudRoot.AddComponent<GunStatusDisplay>();
        var gsd = new SerializedObject(gunStatus);
        gsd.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));
        gsd.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  Player/PlayerGun heat + cells: see CombatTuning (9 shots in a row), cool delay 0.35 s, cool 0.55/s, overheated lock until cool (0.5/s, 2 s); " +
                          "useAmmo on, maxAmmo 25, startAmmo 15, respawnAmmo 12; overheatSound gun_overheat 0.85, cooledSound gun_cooled 0.6, drySound gun_dry 0.7; " +
                          "HUD + GunStatusDisplay (builds a heat bar + cell count 58 px under the crosshair at runtime, Gun mode only; LiberationSans SDF)");
        var camRig = Object.FindAnyObjectByType<ThirdPersonCamera>();
        var cso = new SerializedObject(camRig);
        cso.FindProperty("collisionMask").intValue = ignoreBoundary;
        cso.ApplyModifiedPropertiesWithoutUndo();
        camRig.transform.SetPositionAndRotation(new Vector3(0f, 2.45f, -1.8f), Quaternion.Euler(14f, 0f, 0f));
        var cam = camRig.GetComponent<Camera>();
        cam.farClipPlane = 340f;
        cam.clearFlags = CameraClearFlags.Skybox;
        report.AppendLine("  Player at (0,0.05,2.5) facing north, just outside the lab door; PlayerWeaponMode.startMode = Gun (blaster drawn from the start, no pickup); " +
                          "PlayerGun.hitMask = everything except Ignore Raycast (the invisible boundary walls); Main Camera (0,2.45,-1.8) pitch 14, far clip 340, clears to skybox; " +
                          "ThirdPersonCamera.collisionMask = everything except Ignore Raycast");

        // ---- Checkpoints, fall hazards, tutorial (world) ----
        BuildCheckpoints(checkpointGroup, e);
        BuildFallZones(fallTriggers, hazards, p);
        var zones = BuildTutorialZones(tutorialZones);

        // ---- UI and flow ----
        var objective = ObjectiveBanner(e.All);
        report.Append(LivesCheckpointSetup.InstallLives());
        report.Append(InstallTutorial(zones));
        var game = Object.FindAnyObjectByType<GameStateManager>();
        var gameSo = new SerializedObject(game);
        // Chapter 02 (the motorcycle chase) follows the cave once its scene exists (ForestChaseBuilder).
        bool chaseExists = System.IO.File.Exists(ForestChaseBuilder.ScenePath);
        gameSo.FindProperty("nextLevelScene").stringValue = chaseExists ? ForestChaseBuilder.SceneName : "";
        gameSo.FindProperty("victoryTitle").stringValue = "FOREST ESCAPED";
        gameSo.FindProperty("victorySubtitle").stringValue = "The robot slips into the dark of the cave. Whatever is hunting it will have to follow.";
        gameSo.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  GameFlow/GameStateManager: nextLevelScene '{(chaseExists ? ForestChaseBuilder.SceneName : "")}' ({(chaseExists ? "the cave continues into Chapter 02" : "last level for now")}), victoryTitle 'FOREST ESCAPED', victorySubtitle set");
        BuildCaveEnding(cave, lighting, game, e.Final, objective);
        report.Append(Chapter01IntroBuilder.InstallIntoOpenScene(Chapter01IntroBuilder.Part2Forest)); // Chapter 01 story part 2 + gun as a story unlock

        // ---- Sky, sun, statics ----
        SkyAndSun(lighting);
        int statics = MarkStatic(environment);
        report.AppendLine($"  static: {statics} environment objects marked static (Occludee; Batching Static except trees and mountains, whose high-poly meshes would bloat the combined batches; terrain, mountains and cave rocks Occluder; moving platforms excluded)");

        // ---- Checks (no Play Mode) ----
        Validate(e);
        CheckBoundaries();

        // ---- Save ----
        SaveMeshes();
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AddToBuildSettings();
        report.AppendLine("  props placed: " + string.Join(", ", propCounts.OrderBy(k => k.Key).Select(k => $"{k.Key} x{k.Value}")));
        report.AppendLine($"  saved={saved}");
        return report.ToString();
    }

    /// <summary>SciFiFacility's results screen offers Next Level → ForestEscape (only GameStateManager.nextLevelScene changes).</summary>
    public static string LinkLabToForest()
    {
        var sb = new StringBuilder("ForestEscapeBuilder.LinkLabToForest\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previousPath = active.path;
        var lab = EditorSceneManager.OpenScene(LabScenePath, OpenSceneMode.Single);
        var game = Object.FindAnyObjectByType<GameStateManager>();
        if (game == null) return sb.Append("  STOP: no GameStateManager in SciFiFacility").ToString();
        var so = new SerializedObject(game);
        string before = so.FindProperty("nextLevelScene").stringValue;
        so.FindProperty("nextLevelScene").stringValue = SceneName;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(lab);
        bool saved = EditorSceneManager.SaveScene(lab);
        sb.AppendLine($"  {LabScenePath}: {game.name}/GameStateManager.nextLevelScene '{before}' -> '{SceneName}' (results screen shows Next Level); saved={saved}");
        if (!string.IsNullOrEmpty(previousPath) && previousPath != LabScenePath) EditorSceneManager.OpenScene(previousPath, OpenSceneMode.Single);
        return sb.ToString();
    }

    // =================================================================================================
    // Terrain
    // =================================================================================================

    /// <summary>Nearest corridor segment by distance outside its edge: walking height, signed distance outside the edge (e &lt; 0 inside), valley side height, distance to the centre line.</summary>
    private static void Corridor(float x, float z, out float y, out float e, out float wall, out float centre)
    {
        y = 0f; e = float.MaxValue; wall = 6f; centre = float.MaxValue;
        for (int i = 0; i < path.Length - 1; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            float abx = b.x - a.x, abz = b.z - a.z;
            float len2 = abx * abx + abz * abz;
            float t = len2 > 0f ? Mathf.Clamp01(((x - a.x) * abx + (z - a.z) * abz) / len2) : 0f;
            float qx = a.x + abx * t, qz = a.z + abz * t;
            float d = Mathf.Sqrt((x - qx) * (x - qx) + (z - qz) * (z - qz));
            float w = Mathf.Lerp(a.w, b.w, t);
            if (d - w < e)
            {
                e = d - w;
                y = Mathf.Lerp(a.y, b.y, t);
                wall = Mathf.Lerp(a.wall, b.wall, t);
            }
            if (d < centre) centre = d;
        }
    }

    private static float CorridorWidthAt(float x, float z)
    {
        float best = float.MaxValue, width = 4f;
        for (int i = 0; i < path.Length - 1; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            float abx = b.x - a.x, abz = b.z - a.z;
            float len2 = abx * abx + abz * abz;
            float t = len2 > 0f ? Mathf.Clamp01(((x - a.x) * abx + (z - a.z) * abz) / len2) : 0f;
            float d = Vector2.Distance(new Vector2(x, z), new Vector2(a.x + abx * t, a.z + abz * t));
            float w = Mathf.Lerp(a.w, b.w, t);
            if (d - w < best) { best = d - w; width = w; }
        }
        return width;
    }

    private static float DistanceToLine(Vector2[] line, float x, float z)
    {
        float best = float.MaxValue;
        var p = new Vector2(x, z);
        for (int i = 0; i < line.Length - 1; i++)
        {
            Vector2 a = line[i], ab = line[i + 1] - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    private static float Noise(float x, float z, float scale, float offset) => Mathf.PerlinNoise(x * scale + offset, z * scale + offset * 1.7f) - 0.5f;

    private static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// <summary>Terrain height: the corridor (flat walking surface, valley sides beyond), then channels carved out.</summary>
    private static float Height(float x, float z)
    {
        Corridor(x, z, out float py, out float e, out float wall, out _);
        float edgeNoise = Noise(x, z, 0.09f, 31f) * 3f;
        float eo = e + edgeNoise;
        float h;
        if (eo <= 0f)
        {
            float w = CorridorWidthAt(x, z);
            h = py + Noise(x, z, 0.06f, 7f) * 0.6f * Mathf.Clamp01((w - 7f) / 4f) * Mathf.Clamp01(-eo / 3f);
        }
        else
        {
            h = py + wall * Smooth01(eo / 9f) + Noise(x, z, 0.07f, 3f) * 2.2f * Mathf.Clamp01(eo / 4f);
            if (eo > 14f) h += (eo - 14f) * 0.4f + Noise(x, z, 0.03f, 11f) * 6f * Mathf.Clamp01((eo - 14f) / 10f);
        }
        foreach (var c in channels)
        {
            float d = DistanceToLine(c.Line, x, z);
            if (d >= c.Half + c.Edge) continue;
            float floor = c.Floor + Noise(x, z, 0.15f, 5f) * (c.Floor < -10f ? 3f : 0.6f);
            float carved = d <= c.Half ? floor : Mathf.Lerp(floor, h, Smooth01((d - c.Half) / c.Edge));
            h = Mathf.Min(h, carved);
        }
        return h;
    }

    private static uint Hash(int a, int b, int s)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(s * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return h;
        }
    }

    private static float Hash01(int a, int b, int s) => (Hash(a, b, s) & 0xffffff) / 16777215f;

    private static void BuildWater(Transform parent)
    {
        foreach (var c in channels)
        {
            if (float.IsNaN(c.Water)) continue;
            var line = (Vector2[])c.Line.Clone(); // run the water 3 m past each end, under the banks, so it never ends in a straight cut
            float past = c.Name == "WaterfallPool" ? 13f : 3f; // the pool's basin reaches further
            line[0] -= (line[1] - line[0]).normalized * past;
            line[line.Length - 1] += (line[line.Length - 1] - line[line.Length - 2]).normalized * past;
            var mesh = StripMesh($"Water_{c.Name}", line, c.Water, c.Floor < -10f ? c.Half + 1f : c.Half + c.Edge + 0.5f);
            generatedMeshes.Add(mesh);
            var go = new GameObject($"Water_{c.Name}");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = WaterFor(c);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            report.AppendLine($"  Water/Water_{c.Name}: strip mesh along the channel at y {c.Water} (UV0 0.1 per metre, V downstream; UV1.x -1..1 across), {mr.sharedMaterial.name}.mat (Platformer3D/Flowing Water), no shadows, no collider");
        }
    }

    private static UnityEngine.Mesh StripMesh(string name, Vector2[] line, float y, float halfWidth)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        var uv = new List<Vector2>();
        var across = new List<Vector2>();
        float run = 0f;
        for (int i = 0; i < line.Length; i++)
        {
            Vector2 dir = i < line.Length - 1 ? (line[i + 1] - line[i]).normalized : (line[i] - line[i - 1]).normalized;
            if (i > 0 && i < line.Length - 1) dir = ((line[i + 1] - line[i]).normalized + (line[i] - line[i - 1]).normalized).normalized;
            Vector2 side = new Vector2(-dir.y, dir.x) * halfWidth;
            if (i > 0) run += Vector2.Distance(line[i], line[i - 1]);
            v.Add(new Vector3(line[i].x - side.x, y, line[i].y - side.y));
            v.Add(new Vector3(line[i].x + side.x, y, line[i].y + side.y));
            uv.Add(new Vector2(0f, run * 0.1f)); uv.Add(new Vector2(halfWidth * 0.2f, run * 0.1f));
            across.Add(new Vector2(-1f, run)); across.Add(new Vector2(1f, run));
            if (i > 0)
            {
                int k = v.Count - 4;
                t.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 }); // wound so the normals face up
            }
        }
        var mesh = new UnityEngine.Mesh { name = name };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, across);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =================================================================================================
    // Lab exit (section 0)
    // =================================================================================================

    private static void BuildLabExit(Transform parent, Transform lighting, Transform audio)
    {
        // The lab's half-open emergency door (the same 3D Scifi Kit pieces as SciFiFacility's escape gate, seen from
        // outside), set into the hillside. The gap is closed by a glowing light panel (there is no way back).
        var gate = Group("EmergencyExit", parent);
        Kit("Prefabs/Walls/Wall_Simple_01_Half", gate, new Vector3(-9f, 0f, -5f), 90f, Vector3.one, "HalfWall_W");
        Kit("Prefabs/Walls/Wall_Simple_01_Half", gate, new Vector3(5f, 0f, -5f), 90f, Vector3.one, "HalfWall_E");
        var leaves = new[]
        {
            Kit("Prefabs/Doors/DoorWay_01_Large", gate, new Vector3(-0.9f, 0f, -4f), 0f, Vector3.one, "DoorLeaf_L"),
            Kit("Prefabs/Doors/DoorWay_01_Large", gate, new Vector3(0.9f, 0f, -4f), 0f, new Vector3(-1f, 1f, 1f), "DoorLeaf_R"),
            Kit("Prefabs/Doors/Door_Left_01", gate, new Vector3(-0.9f, 0f, -4f), 0f, Vector3.one, "DoorFrame_L"),
            Kit("Prefabs/Doors/Door_Right_01", gate, new Vector3(0.9f, 0f, -4f), 0f, Vector3.one, "DoorFrame_R"),
        };
        foreach (var go in leaves)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) { a.playOnAwake = false; a.enabled = false; }
        }
        for (int i = 0; i < 3; i++) Kit("Prefabs/Walls/Wall_Cube_01_Long", gate, new Vector3(-9f + 6f * i, 4f, -5f), 90f, Vector3.one, "UpperWall_" + (i + 1));
        Kit("Prefabs/Floors/Floor_Third_01_Strip_2x6", gate, new Vector3(-3f, 0f, -5f), 90f, Vector3.one, "GapFloor");
        Kit("Prefabs/Floors/Floor_Squared_01_6x6", gate, new Vector3(3f, 0f, -3f), 0f, Vector3.one, "ApronFloor");
        Box(gate, "Blocker_L", new Vector3(-2.95f, 2.1f, -4f), new Vector3(4.1f, 4.2f, 2f), false);
        Box(gate, "Blocker_R", new Vector3(2.95f, 2.1f, -4f), new Vector3(4.1f, 4.2f, 2f), false);

        var glowMat = MaterialAsset(LabGlowMaterialPath, "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", new Color(1.7f, 2.0f, 2.3f, 1f)));
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "LabLightPanel";
        panel.transform.SetParent(gate, false);
        panel.transform.position = new Vector3(0f, 2.1f, -8.2f);
        panel.transform.localScale = new Vector3(6f, 4.2f, 6f);
        var pr = panel.GetComponent<MeshRenderer>();
        pr.sharedMaterial = glowMat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false; // its BoxCollider stays: the solid stop behind the door gap

        ChainLinkFence(parent);

        // Rocks bedding the door into the hillside.
        Prop(K + "Rock_6", parent, new Vector3(-10.5f, 0f, -2.5f), 20f, 1.6f, "DoorRock_W");
        Prop(K + "Rock_2", parent, new Vector3(10.5f, 0f, -2.8f), -30f, 1.7f, "DoorRock_E");
        Prop(K + "Rock_4", parent, new Vector3(7.5f, 0f, -1.2f), 60f, 1.2f, "DoorRock_E2");
        Prop(K + "Rock_5", parent, new Vector3(-7.4f, 0f, -1.0f), 110f, 1.1f, "DoorRock_W2");
        exclusions.Add((new Vector2(0f, -2f), 11f));
        Mountain(parent, new Vector3(0f, -1.5f, -27f), 180f, 1.35f, "LabHill"); // the lab is built into this mountain

        // Lights: cold lab light spilling out of the door, a pulsing red alarm above it.
        var spill = NewLight(lighting, "Light_LabDoorSpill", LightType.Spot, new Vector3(0f, 3.4f, -6.5f), new Color(0.75f, 0.9f, 1f), 7f, 22f);
        spill.transform.rotation = Quaternion.Euler(24f, 0f, 0f);
        spill.spotAngle = 75f;
        spill.innerSpotAngle = 30f;
        NewLight(lighting, "Light_LabDoorGlow", LightType.Point, new Vector3(0f, 2f, -3f), new Color(0.75f, 0.9f, 1f), 2.5f, 9f);
        var alarm = NewLight(lighting, "Light_LabAlarm", LightType.Point, new Vector3(0f, 4.7f, -2.6f), new Color(1f, 0.15f, 0.1f), 3f, 11f);
        var pulse = alarm.gameObject.AddComponent<LightPulse>();
        var pso = new SerializedObject(pulse);
        pso.FindProperty("minIntensity").floatValue = 0.2f;
        pso.FindProperty("maxIntensity").floatValue = 4f;
        pso.FindProperty("frequency").floatValue = 0.85f;
        pso.ApplyModifiedPropertiesWithoutUndo();
        var lampMat = MaterialAsset(AlarmLampMaterialPath, "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", new Color(3f, 0.35f, 0.25f, 1f)));
        var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lamp.name = "AlarmLamp";
        Object.DestroyImmediate(lamp.GetComponent<Collider>());
        lamp.transform.SetParent(gate, false);
        lamp.transform.position = new Vector3(0f, 4.55f, -2.95f);
        lamp.transform.localScale = new Vector3(0.45f, 0.3f, 0.45f);
        lamp.GetComponent<MeshRenderer>().sharedMaterial = lampMat;

        // No alarm sound here (2026-12-24): it wailed on every start and retry. The red lamp stays.
        report.AppendLine("  S00_LabExit/EmergencyExit: 3D Scifi Kit pieces as in SciFiFacility's escape gate, seen from outside (wall line z -5..-3): HalfWall_W (-9,0,-5) / HalfWall_E (5,0,-5) Wall_Simple_01_Half yaw 90; " +
                          "DoorLeaf_L/R DoorWay_01_Large (±0.9,0,-4) (R mirrored), DoorFrame_L/R (kit colliders and door sounds off); UpperWall_1..3 Wall_Cube_01_Long y 4; GapFloor strip; ApronFloor 6x6 (x -3..3, z -3..3); " +
                          "Blocker_L/R box colliders; LabLightPanel cube (6 x 4.2 x 6 at (0,2.1,-8.2), LabDoorGlow.mat URP Unlit HDR cool white, keeps its BoxCollider = no way back into the lab); " +
                          "PerimeterFence: chain-link lab fence (see below); rocks DoorRock_W/E/E2/W2; LabHill (Jermesa mountain_terrain_01 x1.35 centred (0,-1.5,-27)) behind the door");
        report.AppendLine("  lab exit lights/audio: Light_LabDoorSpill (spot, cool white 7, range 22, 75 deg, pitched 24 deg north out of the door), Light_LabDoorGlow (point 2.5, range 9), " +
                          "Light_LabAlarm (point red, LightPulse 0.2..4 at 0.85 Hz) + AlarmLamp sphere (AlarmLamp.mat unlit HDR red)");
    }

    // =================================================================================================
    // Platforms, rafts, bridges (exact geometry: every gap is reported)
    // =================================================================================================

    private class Platforms
    {
        public Vector3 IslandE, L2, SpireTop, T1Mount, T2Mount, T3Mount;
        public float DeckY;
    }

    private static Platforms BuildPlatformsAndBridges(Transform river1, Transform rapids, Transform ascent, Transform bridge1, Transform ridge, Transform gorge2, Transform arena, Transform moving)
    {
        var p = new Platforms();
        // ---- River crossing 1: no enemies. Start slab → raft A (waits at the path, sails 8 m east) → stone B →
        //      ferry raft C (rides north) → landing slab. Banks at y 0, water -1.4, raft tops -0.6.
        var s1 = Pillar(river1, "StartSlab", new Vector3(0f, 0.05f, 96.4f), 2.2f, 3.3f, 101, true);
        var b1 = Pillar(river1, "SteppingStone_B", new Vector3(0f, 0.0f, 105.6f), 1.6f, 3.2f, 102, false);
        var l1 = Pillar(river1, "LandingSlab", new Vector3(0f, 0.05f, 115.8f), 2.2f, 3.3f, 103, true);
        Raft(moving, "Raft_A_River1", new Vector3(0f, -0.6f, 101.4f), new Vector2(4.4f, 2.4f), new Vector3(6.5f, 0f, 0f), 2.6f, 1.8f, 0f);
        Raft(moving, "Raft_C_River1_Ferry", new Vector3(0f, -0.6f, 108.8f), new Vector2(2.6f, 2.8f), new Vector3(0f, 0f, 2.9f), 2.4f, 1.5f, 0.25f);
        report.AppendLine("  river crossing 1 (gaps edge to edge): StartSlab north edge z 98.6 → 1.6 m, drop 0.65 → Raft_A (4.4 x 2.4, z 100.2..102.6, waits 1.8 s at x 0, sails 6.5 m east in 2.6 s) → 1.4 m, up 0.6 → " +
                          "SteppingStone_B (z 104.0..107.2) → 0.2 m → Raft_C ferry (2.6 x 2.8, south edge 107.4 → 110.3, 2.4 s trips, 1.5 s waits) → 0.5 m → LandingSlab (south edge 113.6)");

        // ---- River rapids: raft D (west) → island E (walker) → ferry raft F → landing slab (walker waits) ----
        Pillar(rapids, "StartSlab", new Vector3(0f, 0.05f, 150.4f), 2.2f, 3.3f, 104, true);
        var island = Pillar(rapids, "Island_E", new Vector3(0f, 0.15f, 161.2f), 3.4f, 3.6f, 105, true);
        Pillar(rapids, "LandingSlab", new Vector3(0f, 0.05f, 172.4f), 2.2f, 3.3f, 106, true);
        Raft(moving, "Raft_D_Rapids", new Vector3(0f, -0.6f, 155.4f), new Vector2(4.4f, 2.4f), new Vector3(-8f, 0f, 0f), 2.6f, 1.4f, 0f);
        Raft(moving, "Raft_F_Rapids_Ferry", new Vector3(0f, -0.6f, 166.2f), new Vector2(2.6f, 2.8f), new Vector3(0f, 0f, 2.4f), 2.2f, 1.4f, 0.5f);
        p.IslandE = new Vector3(0f, 0.15f, 161.2f);
        p.L2 = new Vector3(0f, 0.05f, 172.4f);
        Prop(K + "Rock_4", rapids, new Vector3(-1.9f, 0.15f, 162.6f), 30f, 0.8f, "IslandCoverRock", keepCollider: true);
        report.AppendLine("  river rapids: StartSlab north edge 152.6 → 1.6 m → Raft_D (z 154.2..156.6, waits at x 0, sails 8 m west) → 1.2 m, up 0.75 → Island_E (r 3.4, top 0.15, z 157.8..164.6, a cover rock) → 0.2 m → " +
                          "Raft_F ferry (south edge 164.8 → 167.2) → 0.2 m → LandingSlab (south edge 170.2)");

        // ---- Rocky ascent: rim slab and seven rock ledges rising out of the ravine (floor -6) to the cliff top (8) ----
        var ledges = new (string n, Vector3 top, float r)[]
        {
            ("RimSlab", new Vector3(-0.5f, 1.25f, 228.6f), 2.0f),
            ("Ledge_1", new Vector3(0.0f, 2.2f, 233.6f), 1.6f),
            ("Ledge_2", new Vector3(3.4f, 3.3f, 236.9f), 1.6f),
            ("Ledge_3", new Vector3(0.6f, 4.4f, 240.5f), 1.6f),
            ("Ledge_4", new Vector3(-3.2f, 5.4f, 243.4f), 1.6f),
            ("Ledge_5", new Vector3(-1.0f, 6.4f, 247.4f), 1.6f),
            ("Ledge_6", new Vector3(2.6f, 7.3f, 250.4f), 1.6f),
            ("Ledge_7", new Vector3(1.0f, 8.0f, 254.6f), 2.2f),
            ("TopSlab", new Vector3(0.5f, 8.05f, 259.4f), 2.2f),
        };
        var gapText = new StringBuilder();
        for (int i = 0; i < ledges.Length; i++)
        {
            Pillar(ascent, ledges[i].n, ledges[i].top, ledges[i].r, ledges[i].top.y + 7.5f, 110 + i, true); // green moss caps read against the tan cliff
            if (i > 0)
            {
                var a = ledges[i - 1];
                var b = ledges[i];
                float gap = Vector2.Distance(new Vector2(a.top.x, a.top.z), new Vector2(b.top.x, b.top.z)) - a.r - b.r;
                gapText.Append($"{a.n}→{b.n} gap {gap:F2} m rise {b.top.y - a.top.y:F2}; ");
            }
            exclusions.Add((new Vector2(ledges[i].top.x, ledges[i].top.z), ledges[i].r + 1f));
        }
        report.AppendLine("  rocky ascent (generated rock pillars, flat tops with green moss caps so the edges read against the cliff): " + gapText);

        // ---- Bridges (Polytope PT_Wooden_Bridge_02 sections, 4.47 m long, 1.8 m wide) ----
        PlankBridge(bridge1, "CliffBridge", -2f, 274.0f, 304.2f, 8.0f, new[] { (283.3f, 284.7f), (293.6f, 295.0f) });
        Pillar(bridge1, "BridgeSupportSpire", new Vector3(-2f, 7.7f, 289.1f), 1.2f, 29f, 120, false);
        Pillar(gorge2, "MidSpanSpire", new Vector3(0f, 7.97f, 352f), 3.6f, 30f, 121, true);
        p.SpireTop = new Vector3(0f, 7.97f, 352f);
        PlankBridge(gorge2, "GorgeBridge_South", 0f, 336.8f, 349.2f, 8.0f, new (float, float)[0]);
        PlankBridge(gorge2, "GorgeBridge_North", -2f, 354.8f, 367.4f, 8.0f, new[] { (359.1f, 360.5f) });
        Prop(MT + "rock_set_02", gorge2, new Vector3(1.9f, 7.97f, 353.9f), 20f, 0.95f, "SpireCoverRock", keepCollider: true);
        exclusions.Add((new Vector2(-2f, 289f), 18f));
        exclusions.Add((new Vector2(0f, 352f), 18f));

        // ---- Turret mounts (low rock mounds) ----
        p.T1Mount = new Vector3(8f, 9.0f, 327f);
        p.T2Mount = new Vector3(6f, 9.6f, 372f);
        p.T3Mount = new Vector3(-9f, 7.5f, 434f);
        Pillar(ridge, "TurretMound_T1", p.T1Mount, 1.8f, 4f, 130, true);
        Pillar(gorge2, "TurretMound_T2", p.T2Mount, 1.7f, 4.5f, 131, true);
        Pillar(arena, "TurretLedge_T3", p.T3Mount, 2.0f, 6f, 132, true);
        report.AppendLine($"  turret mounds: T1 {p.T1Mount} r 1.8 (turret ridge), T2 {p.T2Mount} r 1.7 (far rim of the gorge bridge), T3 {p.T3Mount} r 2.0, 3 m above the arena floor (not climbable)");
        return p;
    }

    /// <summary>
    /// Generated rock column with a flat top at <paramref name="top"/> (pivot) for exact platforming heights.
    /// Two materials: the top (mossy rock, or bare rock) and the sides (CC0 rock face), with world-scaled UVs and
    /// smooth side normals so the photo textures read as one rock.
    /// </summary>
    private static GameObject Pillar(Transform parent, string name, Vector3 top, float radius, float height, int seed, bool grassy)
    {
        var mesh = PillarMesh(name, radius, height, seed);
        generatedMeshes.Add(mesh);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = top;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { grassy ? mossyRockMat : rockFaceMat, rockFaceMat };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        Count("RockPillar (textured)");
        return go;
    }

    private static UnityEngine.Mesh PillarMesh(string name, float radius, float height, int seed)
    {
        var r = new System.Random(seed);
        const int sides = 18;
        float[] ys = { 0f, -0.22f, -0.8f, -height * 0.3f, -height * 0.62f, -height };
        float[] rs = { 1.0f, 1.04f, 1.08f, 1.13f, 1.19f, 1.3f };
        var ring = new Vector3[ys.Length, sides];
        float phase = (float)r.NextDouble() * Mathf.PI;
        for (int k = 0; k < ys.Length; k++)
            for (int s = 0; s < sides; s++)
            {
                float a = phase + s * Mathf.PI * 2f / sides + (float)(r.NextDouble() - 0.5) * 0.12f;
                float rad = radius * rs[k] * (1f + (float)(r.NextDouble() - 0.5) * (k == 0 ? 0.05f : 0.14f));
                float y = ys[k] + (k == 0 ? 0f : (float)(r.NextDouble() - 0.5) * 0.2f);
                ring[k, s] = new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad);
            }
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var topTris = new List<int>(); var sideTris = new List<int>();
        int c0 = v.Count;
        v.Add(Vector3.zero); n.Add(Vector3.up); uv.Add(Vector2.zero);
        for (int s = 0; s < sides; s++) { v.Add(ring[0, s]); n.Add(Vector3.up); uv.Add(new Vector2(ring[0, s].x, ring[0, s].z) / 2.5f); }
        for (int s = 0; s < sides; s++) topTris.AddRange(new[] { c0, c0 + 1 + (s + 1) % sides, c0 + 1 + s });
        float circumference = 2f * Mathf.PI * radius * 1.1f;
        int baseIndex = v.Count;
        for (int k = 0; k < ys.Length; k++)
            for (int s = 0; s <= sides; s++)
            {
                Vector3 p = ring[k, s % sides];
                Vector3 dir = new Vector3(p.x, 0f, p.z).normalized;
                v.Add(p);
                n.Add((dir + Vector3.up * (k == 0 ? 0.5f : 0.12f)).normalized);
                uv.Add(new Vector2(s / (float)sides * circumference / 3f, p.y / 3f));
            }
        for (int k = 0; k < ys.Length - 1; k++)
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIndex + k * (sides + 1) + s, i1 = i0 + 1, i2 = i0 + sides + 1, i3 = i2 + 1;
                sideTris.AddRange(new[] { i0, i1, i3, i0, i3, i2 });
            }
        var mesh = new UnityEngine.Mesh { name = "Pillar_" + name };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(topTris, 0);
        mesh.SetTriangles(sideTris, 1);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>Log raft: a box collider whose top face is at <paramref name="top"/>.y, bark logs (CC0 pine bark) as the visual, MovingPlatform.</summary>
    private static GameObject Raft(Transform parent, string name, Vector3 top, Vector2 size, Vector3 travel, float travelTime, float pause, float phase)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = top - Vector3.up * 0.5f;
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.25f, 0f);
        box.size = new Vector3(size.x, 0.5f, size.y);
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        bool alongX = size.x >= size.y;
        float length = alongX ? size.x : size.y, width = alongX ? size.y : size.x;
        int logs = Mathf.Max(3, Mathf.RoundToInt(width / 0.5f));
        float radius = width / logs * 0.5f;
        for (int k = 0; k < logs; k++)
        {
            float offset = -width * 0.5f + radius + k * radius * 2f;
            var log = new GameObject("Log_" + (k + 1));
            log.transform.SetParent(visual, false);
            log.transform.localRotation = Quaternion.Euler(0f, alongX ? 90f : 0f, 0f);
            log.transform.localPosition = alongX ? new Vector3(0f, radius, offset) : new Vector3(offset, radius, 0f);
            log.AddComponent<MeshFilter>().sharedMesh = LogMesh(length * (0.94f + 0.04f * (k % 3)), radius, 600 + k);
            log.AddComponent<MeshRenderer>().sharedMaterials = new[] { barkMat, logEndMat };
            Count("Log (raft)");
        }
        foreach (float along in new[] { -0.32f, 0.32f })
        {
            var lash = new GameObject("Lashing");
            lash.transform.SetParent(visual, false);
            lash.transform.localRotation = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
            lash.transform.localPosition = alongX ? new Vector3(along * length, 2f * radius - 0.03f, 0f) : new Vector3(0f, 2f * radius - 0.03f, along * length);
            lash.AddComponent<MeshFilter>().sharedMesh = LogMesh(width + 0.1f, 0.035f, 650);
            lash.AddComponent<MeshRenderer>().sharedMaterials = new[] { ropeMat, ropeMat };
        }
        var mp = root.AddComponent<MovingPlatform>();
        var so = new SerializedObject(mp);
        so.FindProperty("travel").vector3Value = travel;
        so.FindProperty("travelTime").floatValue = travelTime;
        so.FindProperty("pauseTime").floatValue = pause;
        so.FindProperty("startPhase").floatValue = phase;
        so.FindProperty("surface").objectReferenceValue = box;
        so.FindProperty("visual").objectReferenceValue = visual;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  MovingPlatforms/{name}: top {top}, {size.x} x {size.y} m BoxCollider (top face = standing height), {logs} bark logs (r {radius:F2}) + 2 rope lashings under Visual (bobs 0.05 m / 1.2 deg), " +
                          $"MovingPlatform travel {travel} in {travelTime} s, {pause} s waits, phase {phase}");
        return root;
    }

    // =================================================================================================
    // Hand-placed dressing per section
    // =================================================================================================

    private static Vector3 G(float x, float z) => OnGround(new Vector3(x, 0f, z));

    private static void DressSections(Transform trail, Transform clearing, Transform river1, Transform meadow, Transform rapids, Transform glade,
                                      Transform ascent, Transform bridge1, Transform ridge, Transform gorge2, Transform grove, Transform arena)
    {
        // 1 trail: fallen trunks half across the path (optional hops), rocks at the bends, a cut log pile
        Log(trail, "FallenLog_A", G(-2.6f, 18.5f), 75f, 4.6f, 0.27f, 401, true);
        Log(trail, "FallenLog_B", G(-4.2f, 29.5f), -20f, 4.2f, 0.3f, 402, true);
        Prop(K + "Rock_6", trail, G(-9.5f, 22f), 40f, 1.1f, "TrailRock_A", keepCollider: true);
        Prop(K + "Rock_2", trail, G(3.5f, 39f), 130f, 1.0f, "TrailRock_B", keepCollider: true);
        Vector3 pile = G(5.2f, 12f);
        Log(trail, "LogPile_1", pile + new Vector3(0f, 0f, -0.27f), 92f, 3.0f, 0.25f, 411, true);
        Log(trail, "LogPile_2", pile + new Vector3(0f, 0f, 0.27f), 88f, 3.1f, 0.25f, 412, true);
        Log(trail, "LogPile_3", pile + new Vector3(0.1f, 0.43f, 0f), 95f, 2.9f, 0.24f, 413, false);
        // 2 clearing: open, two rocks for cover at the sides, a fallen trunk
        Prop(K + "Rock_6", clearing, G(-4f, 70f), 10f, 0.9f, "ClearingRock_W", keepCollider: true);
        Prop(K + "Rock_2", clearing, G(15f, 68f), 80f, 1.0f, "ClearingRock_E", keepCollider: true);
        Log(clearing, "ClearingLog", G(-1f, 77f), 25f, 3.6f, 0.3f, 421, true);
        // 4 meadow: a cover rock
        Prop(K + "Rock_5", meadow, G(-8f, 127f), 60f, 1.3f, "MeadowRock", keepCollider: true);
        // 6 glade: a fallen trunk
        Log(glade, "GladeLog", G(-17f, 203f), 30f, 5.0f, 0.36f, 431, true);
        // 7 ascent: boulders on the ravine floor (no colliders: a fall always reaches the fall zone)
        for (int i = 0; i < 8; i++)
            Prop(K + (i % 2 == 0 ? "Rock_3" : "Rock_6"), ascent, G(-16f + i * 4.5f, 238f + (float)rng.NextDouble() * 12f) - Vector3.up * 0.5f, (float)rng.NextDouble() * 360f, 1.0f + (float)rng.NextDouble() * 0.6f, null);
        // 9 ridge: cover rocks
        Prop(K + "Rock_6", ridge, G(-5f, 316f), 20f, 1.0f, "Cover_A", keepCollider: true);
        Prop(K + "Rock_2", ridge, G(5f, 317.5f), 100f, 1.0f, "Cover_B", keepCollider: true);
        Prop(K + "Rock_6", ridge, G(-3f, 325.5f), 200f, 0.9f, "Cover_C", keepCollider: true);
        // 11 grove: fallen trunks and a rock for cover
        Log(grove, "GroveLog_A", G(-7f, 383f), 70f, 5.4f, 0.38f, 441, true);
        Log(grove, "GroveLog_B", G(5f, 386f), -40f, 4.6f, 0.34f, 442, true);
        Prop(K + "Rock_6", grove, G(1f, 390f), 0f, 0.9f, "GroveRock", keepCollider: true);
        // 12 arena: cover rocks and rocks either side of the drop
        Prop(K + "Rock_6", arena, G(-3f, 419f), 30f, 1.0f, "ArenaCover_A", keepCollider: true);
        Prop(K + "Rock_2", arena, G(6f, 423f), 75f, 1.2f, "ArenaCover_B", keepCollider: true);
        Prop(K + "Rock_6", arena, G(-1f, 431.5f), 160f, 0.9f, "ArenaCover_C", keepCollider: true);
        Prop(K + "Rock_4", arena, G(-6.5f, 407f), 0f, 1.4f, "DropRock_W", keepCollider: true);
        Prop(K + "Rock_5", arena, G(6.5f, 407.3f), 90f, 1.5f, "DropRock_E", keepCollider: true);
        // 2026-12-14 (owner: rocks were blocking the path): every hand-placed rock keeps a 2.2 m lane either side of the
        // path's centre line clear; cover rocks still stand beside the trail.
        foreach (var t in new[] { trail, clearing, meadow, ridge, grove, arena })
            foreach (Transform child in t)
                if (child.name.Contains("Rock") || child.name.Contains("Cover")) KeepTrailLane(child.gameObject, 2.2f);
        report.AppendLine("  hand-placed dressing (all on the ground; rocks are Jermesa rocks, logs are bark logs): trail FallenLog_A/B (capsule colliders, 0.55-0.6 m hops), TrailRock_A/B, LogPile_1..3; " +
                          "clearing rocks + ClearingLog; meadow rock; GladeLog; ravine floor boulders (no colliders); ridge Cover_A/B/C; GroveLog_A/B + GroveRock; arena ArenaCover_A/B/C and rocks either side of the drop");
    }

    // =================================================================================================
    // Cave entrance (section 13)
    // =================================================================================================

    private static Light caveGlow;

    private static void BuildCaveEntrance(Transform parent, Transform lighting, Transform audio)
    {
        // Arch: two big rock pillars and a lintel over the notch in the cliff; darkness inside.
        Prop(K + "Rock_6", parent, new Vector3(-5.9f, 4.3f, 445.5f), 8f, 1.8f, "CaveArch_PillarW", keepCollider: true, scaleY: 3.4f);
        Prop(K + "Rock_6", parent, new Vector3(5.9f, 4.3f, 446.0f), 188f, 1.8f, "CaveArch_PillarE", keepCollider: true, scaleY: 3.6f);
        Prop(K + "Rock_3", parent, new Vector3(0f, 11.0f, 447.4f), 90f, 3.0f, "CaveArch_Lintel", keepCollider: false, scaleY: 1.5f);
        Mountain(parent, new Vector3(0f, 2.0f, 484f), 180f, 2.1f, "CaveMountain");
        Mountain(parent, new Vector3(-27f, 3.0f, 462f), 70f, 1.4f, "CaveCliff_W");
        Mountain(parent, new Vector3(27f, 3.0f, 465f), -110f, 1.4f, "CaveCliff_E");
        exclusions.Add((new Vector2(0f, 448f), 9f));

        var voidMat = MaterialAsset(CaveVoidMaterialPath, "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", Color.black));
        var shadeMat = MaterialAsset(CaveShadeMaterialPath, "Universal Render Pipeline/Unlit", m =>
        {
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.5f));
            MakeTransparent(m);
        });
        var voidBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
        voidBox.name = "CaveVoid";
        voidBox.transform.SetParent(parent, false);
        voidBox.transform.position = new Vector3(0f, 9f, 461f);
        voidBox.transform.localScale = new Vector3(12f, 10f, 18f);
        voidBox.GetComponent<MeshRenderer>().sharedMaterial = voidMat;
        voidBox.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        float[] shadeZ = { 448.6f, 449.8f, 450.9f };
        for (int i = 0; i < shadeZ.Length; i++)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "CaveShade_" + (i + 1);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(new Vector3(0f, 8.5f, shadeZ[i]), Quaternion.identity);
            q.transform.localScale = new Vector3(11f, 9f, 1f);
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = shadeMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        caveGlow = NewLight(lighting, "Light_CaveGlow", LightType.Point, new Vector3(0f, 6.2f, 449.5f), new Color(0.35f, 0.9f, 1f), 2.2f, 9f);
        NewLight(lighting, "Light_CaveMouthBounce", LightType.Point, new Vector3(0f, 7f, 441f), new Color(1f, 0.78f, 0.55f), 1.2f, 12f);
        Fireflies(parent, new Vector3(0f, 6f, 440f));
        NewAudio(audio, "Ambience_CaveDrone", new Vector3(0f, 6f, 451f), "cave_drone_loop", 0.6f, 4f, 40f);
        report.AppendLine("  S13_CaveEntrance: arch from k0rveen rocks (CaveArch_PillarW/E Rock_6 x1.8 at x ±5.9, stretched tall (5 m opening); CaveArch_Lintel Rock_3 x3 turned across the opening; all three become Jermesa rocks), the Jermesa mountain_terrain_01 behind it (CaveMountain x2.1) and either side (CaveCliff_W/E x1.4); " +
                          "CaveVoid (black unlit box from z 452, its collider stops the player), CaveShade_1..3 (transparent black quads, CaveShade.mat alpha 0.5) at z 448.6/449.8/450.9 for a fade into darkness; " +
                          "Light_CaveGlow (cyan point 2.2, range 9) inside, Light_CaveMouthBounce (warm 1.2, range 12); Fireflies particles; Ambience_CaveDrone (cave_drone_loop, 3D 4-40 m, 0.6)");
    }

    private static void Fireflies(Transform parent, Vector3 centre)
    {
        var go = new GameObject("Fireflies");
        go.transform.SetParent(parent, false);
        go.transform.position = centre;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 1f, 0.45f, 1f), new Color(0.5f, 1f, 0.8f, 1f));
        main.maxParticles = 40;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 6f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(18f, 4f, 16f);
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 0.3f;
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.3f, 0.6f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        colour.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ParticleMaterialPath);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
    }

    // =================================================================================================
    // Vegetation scatter
    // =================================================================================================

    private static void Scatter(Transform vegetation, Transform backdrop)
    {
        var trees = Group("Trees", vegetation);
        var bushes = Group("Bushes", vegetation);
        var rocks = Group("Rocks", vegetation);
        rocks.gameObject.AddComponent<NonWalkableSurface>(); // loose rocks by the path edge: not stepping stones out of the level
        int treeCount = 0, colliders = 0, bushCount = 0, rockCount = 0, mountains = 0, rocksLeftOut = 0;
        bool NearRock(float x, float z, float r)
        {
            foreach (var q in placedRocks) if ((q.x - x) * (q.x - x) + (q.z - z) * (q.z - z) < r * r) return true;
            return false;
        }

        // Trees (Jermesa tree_01): jittered 5.2 m grid on the valley sides (2.5..20 m outside the path edge).
        for (float x = TerrainX0 + 4f; x < -TerrainX0 - 4f; x += 5.2f)
            for (float z = -20f; z < 785f; z += 5.2f)
            {
                float px = x + ((float)rng.NextDouble() - 0.5f) * 4.5f, pz = z + ((float)rng.NextDouble() - 0.5f) * 4.5f;
                Corridor(px, pz, out _, out float e, out _, out _);
                if (e < 2.5f || e > 20f) continue;
                if (e > 11f && rng.NextDouble() < 0.35) continue;
                if (NearChannel(px, pz, 1.5f) || Excluded(px, pz) || NearRock(px, pz, 2.8f)) continue;
                if (!TryGround(px, pz, out Vector3 g, out Vector3 normal) || normal.y < 0.72f) continue;
                float scale = 1.2f + (float)rng.NextDouble() * 0.6f;
                var tree = Prop(ForestTreePath, trees, g - Vector3.up * 0.15f, (float)rng.NextDouble() * 360f, scale, null, scaleY: scale * (0.9f + (float)rng.NextDouble() * 0.3f));
                treeCount++;
                if (e < BoundaryOffset + 1.5f)
                {
                    var cap = tree.AddComponent<CapsuleCollider>();
                    cap.radius = 0.2f;
                    cap.height = 4f;
                    cap.center = new Vector3(0f, 2f, 0f);
                    colliders++;
                }
            }

        // Bushes (leaf cards): along the path edges, outside the trail.
        for (float x = TerrainX0 + 2f; x < -TerrainX0 - 2f; x += 3.5f)
            for (float z = -15f; z < 780f; z += 3.5f)
            {
                float px = x + ((float)rng.NextDouble() - 0.5f) * 2.5f, pz = z + ((float)rng.NextDouble() - 0.5f) * 2.5f;
                Corridor(px, pz, out _, out float e, out _, out _);
                if (e < 1.0f || e > 6.5f || rng.NextDouble() > 0.42) continue;
                if (NearChannel(px, pz, 0.5f) || Excluded(px, pz) || NearRock(px, pz, 1.8f)) continue;
                if (!TryGround(px, pz, out Vector3 g, out Vector3 normal) || normal.y < 0.7f) continue;
                Bush(bushes, g, (float)rng.NextDouble() * 360f, 0.8f + (float)rng.NextDouble() * 0.7f, rng.Next(3));
                bushCount++;
            }

        // Loose rocks inside the valley sides (Jermesa rocks; collision kept where reachable).
        for (float x = TerrainX0 + 6f; x < -TerrainX0 - 6f; x += 9f)
            for (float z = -10f; z < 770f; z += 9f)
            {
                float px = x + ((float)rng.NextDouble() - 0.5f) * 6f, pz = z + ((float)rng.NextDouble() - 0.5f) * 6f;
                Corridor(px, pz, out _, out float e, out _, out _);
                if (e < 1.5f || e > 10f || rng.NextDouble() > 0.4) continue;
                if (NearChannel(px, pz, 1f) || Excluded(px, pz) || NearRock(px, pz, 3f)) continue;
                if (!TryGround(px, pz, out Vector3 g, out Vector3 rockNormal) || rockNormal.y < 0.82f) continue;
                double roll = rng.NextDouble();
                string rp = roll < 0.15 ? PT + "Rocks/PT_Menhir_Rock_02" : K + "Rock_" + (1 + rng.Next(6));
                float rockScale = 0.8f + (float)rng.NextDouble() * 0.9f;
                var loose = Prop(rp, rocks, g - Vector3.up * (0.25f + 0.2f * rockScale), (float)rng.NextDouble() * 360f, rockScale, null, keepCollider: e < BoundaryOffset + 2f);
                Footprint(loose, out float looseEdge, out _, out _);
                if (looseEdge < 0.5f) { Object.DestroyImmediate(loose); rocksLeftOut++; continue; } // would reach into the corridor
                rockCount++;
            }

        // Backdrop mountains (Jermesa mountain_terrain_01) beyond the valley sides.
        for (float z = -30f; z < 840f; z += 26f)
            foreach (float side in new[] { -1f, 1f })
            {
                float px = side * (42f + (float)rng.NextDouble() * 22f), pz = z + ((float)rng.NextDouble() - 0.5f) * 10f;
                Corridor(px, pz, out _, out float e, out _, out _);
                if (e < 30f || NearChannel(px, pz, 6f)) continue;
                if (!TryGround(px, pz, out Vector3 g, out _)) g = new Vector3(px, Height(px, pz), pz);
                Mountain(backdrop, g - Vector3.up * (1.5f + (float)rng.NextDouble() * 2f), (float)rng.NextDouble() * 360f, 1.7f + (float)rng.NextDouble() * 1.1f, null);
                mountains++;
            }
        report.AppendLine($"  vegetation: {treeCount} trees (Jermesa tree_01 via ForestTree, scale 1.2-1.8, height x0.9-1.2, random yaw; kept clear of the cliff rocks), {colliders} reachable ones with a trunk CapsuleCollider (local r 0.2, h 4); " +
                          $"{bushCount} leaf-card bushes along the path edges (no colliders); {rockCount} loose rocks (Jermesa rock_set, collision where reachable, NonWalkableSurface; {rocksLeftOut} left out because they reached within 0.5 m of the corridor edge); {mountains} backdrop mountains (Jermesa mountain_terrain_01, sunk below their footprint, no colliders); " +
                          "ground cover is the terrain's detail grass and wildflowers (no low-poly plants, flowers or mushrooms left)");
    }

    /// <summary>Every tree is the Jermesa tree_01 (ForestTree variant); variety comes from scale, height and yaw.</summary>
    private static string TreeFor(float z, double roll) => ForestTreePath;

    /// <summary>
    /// Prefab variant of the Jermesa tree_01: alpha-clipped double-sided leaves (the pack's URP leaves are transparent,
    /// which casts no shadows and sorts badly), its whole-canopy convex collider removed (it would block the camera
    /// and the blaster; reachable trees get a trunk capsule in the scene), and a LODGroup that culls the tree when
    /// it is smaller than 4% of the screen (far trees are in fog anyway). The pack's own files are not edited.
    /// </summary>
    private static void EnsureForestTree()
    {
        EnsureFolder(Folder, "Prefabs");
        // Alpha-tested foliage vanishes in the distance unless the mip maps keep the leaf coverage; the alpha is also
        // treated as transparency so the leaf edges don't pick up dark fringes. (Import settings only.)
        const string leafTexture = "Assets/Mountain Terrain rocks and tree/Materials/Trees/tree_01/beech_leaf_01.png";
        if (AssetImporter.GetAtPath(leafTexture) is TextureImporter leafImporter &&
            (!leafImporter.mipMapsPreserveCoverage || !Mathf.Approximately(leafImporter.alphaTestReferenceValue, 0.25f) || !leafImporter.alphaIsTransparency))
        {
            leafImporter.mipMapsPreserveCoverage = true;
            leafImporter.alphaTestReferenceValue = 0.25f;
            leafImporter.alphaIsTransparency = true;
            leafImporter.SaveAndReimport();
            report.AppendLine($"  {leafTexture}: import settings Mip Maps Preserve Coverage on (alpha cutoff 0.25), Alpha Is Transparency on");
        }
        var leavesSource = AssetDatabase.LoadAssetAtPath<Material>("Assets/Mountain Terrain rocks and tree/Materials/Trees/tree_01/leaves_01.mat");
        var leaves = MaterialAsset(LeavesMaterialPath, "Universal Render Pipeline/Simple Lit", m =>
        {
            m.SetTexture("_BaseMap", leavesSource != null ? leavesSource.GetTexture("_BaseMap") : null);
            m.SetColor("_BaseColor", leavesSource != null && leavesSource.HasProperty("_BaseColor") ? leavesSource.GetColor("_BaseColor") : Color.white);
            var normal = leavesSource != null && leavesSource.HasProperty("_BumpMap") ? leavesSource.GetTexture("_BumpMap") : null;
            m.SetTexture("_BumpMap", normal);
            if (normal != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.25f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_ZWrite", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetFloat("_SpecularHighlights", 0f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
        });
        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Mountain Terrain rocks and tree/Materials/Trees/tree_01/bark_01.mat");
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(MT + "tree_01.prefab");
        bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(ForestTreePath) != null;
        GameObject root = existing ? PrefabUtility.LoadPrefabContents(ForestTreePath) : (GameObject)PrefabUtility.InstantiatePrefab(source);
        root.name = "ForestTree";
        var mr = root.GetComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { bark, leaves };
        foreach (var c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);
        var lod = root.GetComponent<LODGroup>();
        if (lod == null) lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.04f, new Renderer[] { mr }) });
        lod.fadeMode = LODFadeMode.None;
        lod.RecalculateBounds();
        PrefabUtility.SaveAsPrefabAsset(root, ForestTreePath);
        if (existing) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        report.AppendLine($"  {ForestTreePath}: {(existing ? "updated" : "created")} prefab variant of Jermesa tree_01 (bark_01 + {LeavesMaterialPath}: URP Simple Lit, opaque, alpha clip 0.25, both faces, normal map; " +
                          "pack convex canopy collider removed; LODGroup culls below 4% screen height)");
    }

    /// <summary>
    /// Jermesa mountain_terrain_01 (30 x 30 m tile with a flat grass rim, pivot on a corner) centred on
    /// <paramref name="centre"/>, no collider. Its base is lowered to below the lowest ground under the whole footprint,
    /// so the square rim is always buried and only the mountain rises out of the terrain.
    /// </summary>
    private static GameObject Mountain(Transform parent, Vector3 centre, float yaw, float scale, string name)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        float half = 15f * scale, lowest = centre.y;
        for (int a = -2; a <= 2; a++)
            for (int b = -2; b <= 2; b++)
            {
                Vector3 q = centre + rot * new Vector3(a * half / 2f, 0f, b * half / 2f);
                lowest = Mathf.Min(lowest, TryGround(q.x, q.z, out Vector3 g, out _) ? g.y : Height(q.x, q.z));
            }
        centre.y = Mathf.Min(centre.y, lowest - 1f);
        Vector3 pivot = centre - rot * new Vector3(-15f, 0f, -15f) * scale;
        return Prop(MT + "mountain_terrain_01", parent, pivot, yaw, scale, name);
    }

    private static bool NearChannel(float x, float z, float margin)
    {
        foreach (var c in channels) if (DistanceToLine(c.Line, x, z) < c.Half + c.Edge + margin) return true;
        return false;
    }

    private static bool Excluded(float x, float z)
    {
        foreach (var (c, r) in exclusions) if ((new Vector2(x, z) - c).sqrMagnitude < r * r) return true;
        return false;
    }

    // =================================================================================================
    // Enemies and encounters
    // =================================================================================================

    private class Encounters
    {
        public EncounterController E1, E2, E3, E4, E5, E6, E7, E8, E10, E11, E12, Final;
        public EncounterController[] All;
        public List<GameObject> Spawned = new List<GameObject>();
    }

    private static Encounters BuildEnemiesAndEncounters(Transform enemies, Transform systems, Platforms p)
    {
        var e = new Encounters();
        var walker = Load(WalkerPath);
        var bat = Load(BatPath);
        var turret = Load(TurretPath);

        // 2 Walker clearing: one walker across the open clearing, 18 m from where it wakes.
        var g1 = Group("E1_WalkerClearing", enemies);
        var w1 = Walker(walker, g1, "Walker_Clearing", new Vector3(8f, 0f, 80f), 180f, 2.0f, e);
        e.E1 = Encounter(systems, "Encounter01_WalkerClearing", "FOREST CLEARING", "DEFEAT THE WALKER", new[] { w1 }, true);
        Trigger(systems, "EncounterTrigger01", e.E1, new Vector3(5f, 2.5f, 61f), new Vector3(36f, 6f, 4f));

        // 4 Meadow: two walkers.
        var g2 = Group("E2_RiverMeadow", enemies);
        var w2a = Walker(walker, g2, "Walker_Meadow_W", new Vector3(-5f, 0f, 134f), 170f, 2.4f, e);
        var w2b = Walker(walker, g2, "Walker_Meadow_E", new Vector3(8f, 0f, 136f), 200f, 2.4f, e);
        e.E2 = Encounter(systems, "Encounter02_RiverMeadow", "RIVER MEADOW", "CLEAR THE MEADOW", new[] { w2a, w2b }, true);
        Trigger(systems, "EncounterTrigger02", e.E2, new Vector3(1f, 2.5f, 121.5f), new Vector3(34f, 6f, 3f));

        // 5 Rapids: a walker on island E, one on the far bank; woken when the player steps onto the start slab, so
        //   they are waiting at the island edge and the landing while the player rides the rafts.
        var g3 = Group("E3_RiverRapids", enemies);
        var w3a = Walker(walker, g3, "Walker_Island", p.IslandE + new Vector3(0.8f, 0f, 1.6f), 180f, 2.4f, e);
        var w3b = Walker(walker, g3, "Walker_FarBank", new Vector3(0f, 0f, 176f), 180f, 2.4f, e);
        e.E3 = Encounter(systems, "Encounter03_RiverRapids", "RIVER RAPIDS", "CLEAR THE CROSSING", new[] { w3a, w3b }, true);
        Trigger(systems, "EncounterTrigger03", e.E3, new Vector3(0f, 2f, 150.6f), new Vector3(9f, 5f, 4.4f));

        // 6 Bat glade: one bat perched in a fruit tree in the middle of an open glade.
        var g4 = Group("E4_BatGlade", enemies);
        var tree4 = Prop(ForestTreePath, GameObject.Find("Environment/S06_BatGlade").transform, OnGround(new Vector3(-9f, 0f, 208f)), 25f, 1.6f, "BatTree_Glade");
        var b4 = PerchedBat(bat, g4, "Bat_Glade", tree4, new Vector3(-6f, 0f, 196f), e);
        e.E4 = Encounter(systems, "Encounter04_BatGlade", "BAT GLADE", "SHOOT DOWN THE BAT", new[] { b4 }, true);
        Trigger(systems, "EncounterTrigger04", e.E4, new Vector3(-8f, 3f, 197f), new Vector3(36f, 6f, 3f));

        // 7 Rocky ascent: a bat patrolling over the ledges and one perched in a dead tree at the top.
        var g5 = Group("E5_RockyAscent", enemies);
        var b5a = PatrolBat(bat, g5, "Bat_Ascent_Patrol", new Vector3(1f, 11f, 241f), e);
        var tree5 = Prop(ForestTreePath, GameObject.Find("Environment/S07_RockyAscent").transform, OnGround(new Vector3(-5.5f, 0f, 264f)), 160f, 1.5f, "BatTree_Ascent");
        var b5b = PerchedBat(bat, g5, "Bat_Ascent_Perched", tree5, new Vector3(0f, 0f, 250f), e);
        e.E5 = Encounter(systems, "Encounter05_RockyAscent", "ROCKY ASCENT", "DEFEAT THE BATS", new[] { b5a, b5b }, true);
        Trigger(systems, "EncounterTrigger05", e.E5, new Vector3(-0.5f, 3f, 227f), new Vector3(24f, 6f, 4f));

        // 9 Turret ridge: the turret is active from the start (idle sweep, 12 m ring); the encounter only tracks it.
        var g6 = Group("E6_TurretRidge", enemies);
        var t1 = Turret(turret, g6, "Turret_Ridge", p.T1Mount, new Vector3(-2f, 0f, 306f), 12f, 16f, e);
        e.E6 = Encounter(systems, "Encounter06_TurretRidge", "TURRET RIDGE", "DESTROY THE TURRET", new[] { t1 }, false);
        Trigger(systems, "EncounterTrigger06", e.E6, new Vector3(-1f, 10.5f, 307.5f), new Vector3(28f, 6f, 3f));

        // 10 Gorge bridge: covers the far half of the bridge; the spire with its rock is out of range unless provoked.
        var g7 = Group("E7_GorgeBridge", enemies);
        var t2 = Turret(turret, g7, "Turret_Gorge", p.T2Mount, new Vector3(0f, 0f, 352f), 15f, 20f, e);
        e.E7 = Encounter(systems, "Encounter07_GorgeBridge", "GORGE CROSSING", "SILENCE THE TURRET", new[] { t2 }, false);
        Trigger(systems, "EncounterTrigger07", e.E7, new Vector3(0f, 10.5f, 335.5f), new Vector3(22f, 6f, 3f));

        // 11 Pine grove: first two-type fight (walkers + bat). It waits until the gorge turret (which stands at the
        //    grove's entrance) is destroyed, so a player who runs past the turret never meets all three types here.
        var g8 = Group("E8_PineGrove", enemies);
        var w8a = Walker(walker, g8, "Walker_Grove_W", new Vector3(-8f, 0f, 392f), 160f, 2.4f, e);
        var w8b = Walker(walker, g8, "Walker_Grove_E", new Vector3(4.5f, 0f, 395f), 200f, 2.4f, e);
        var b8 = PatrolBat(bat, g8, "Bat_Grove_Patrol", new Vector3(-2f, 14f, 388f), e);
        e.E8 = Encounter(systems, "Encounter08_PineGrove", "PINE GROVE", "CLEAR THE GROVE", new[] { w8a, w8b, b8 }, true);
        Trigger(systems, "EncounterTrigger08", e.E8, new Vector3(-1f, 10.5f, 376f), new Vector3(32f, 6f, 3f), e.E7);

        // 12 Cave-mouth arena: walkers on the ground, bats above, a turret on a ledge.
        var g9 = Group("E9_CaveMouthArena", enemies);
        var w9a = Walker(walker, g9, "Walker_Arena_W", new Vector3(-6f, 0f, 433f), 170f, 2.4f, e);
        var w9b = Walker(walker, g9, "Walker_Arena_E", new Vector3(7f, 0f, 437f), 200f, 2.4f, e);
        var tree9 = Prop(ForestTreePath, GameObject.Find("Environment/S12_CaveMouthArena").transform, OnGround(new Vector3(10f, 0f, 427f)), 200f, 1.5f, "BatTree_Arena");
        var b9a = PerchedBat(bat, g9, "Bat_Arena_Perched", tree9, new Vector3(0f, 0f, 410f), e);
        var b9b = PatrolBat(bat, g9, "Bat_Arena_Patrol", new Vector3(-3f, 11f, 425f), e);
        var t3 = Turret(turret, g9, "Turret_Arena", p.T3Mount, new Vector3(0f, 0f, 410f), 12f, 16f, e);
        e.Final = Encounter(systems, "Encounter09_CaveMouth", "CAVE MOUTH", "BREAK THROUGH", new[] { w9a, w9b, b9a, b9b, t3 }, true);
        Trigger(systems, "EncounterTrigger09", e.Final, new Vector3(0f, 6.5f, 410f), new Vector3(30f, 5f, 4f));

        e.All = new[] { e.E1, e.E2, e.E3, e.E4, e.E5, e.E6, e.E7, e.E8, e.Final };
        return e;
    }

    private static EnemyHealth Walker(GameObject prefab, Transform parent, string name, Vector3 xz, float yaw, float speed, Encounters e)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        Vector3 ground = OnGround(xz, includePlatforms: true);
        go.transform.SetPositionAndRotation(ground + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
        var so = new SerializedObject(go.GetComponent<EnemyChaser>());
        so.FindProperty("startDormant").boolValue = true;
        so.FindProperty("moveSpeed").floatValue = speed;
        so.FindProperty("avoidLedges").boolValue = true;
        so.FindProperty("ledgeProbeDistance").floatValue = 0.6f;
        so.FindProperty("maxStepDown").floatValue = 0.45f;
        so.ApplyModifiedPropertiesWithoutUndo();
        e.Spawned.Add(go);
        report.AppendLine($"  enemy {parent.name}/{name} (EnemyWalker) at {go.transform.position} yaw {yaw}: dormant until its encounter, moveSpeed {speed}, avoidLedges on (probe 0.6 m, max step down 0.45 m), prefab health 60");
        return go.GetComponent<EnemyHealth>();
    }

    private static EnemyHealth PerchedBat(GameObject prefab, Transform parent, string name, GameObject tree, Vector3 faceTowards, Encounters e)
    {
        Vector3 treePos = tree.transform.position;
        Vector3 toward = faceTowards - treePos;
        toward.y = 0f;
        toward.Normalize();
        float crown = CrownUnderside(tree, treePos, toward, out Vector3 spot);
        var trunk = tree.AddComponent<CapsuleCollider>();
        trunk.radius = 0.28f;
        trunk.height = Mathf.Max(1f, crown - treePos.y);
        trunk.center = new Vector3(0f, trunk.height * 0.5f, 0f);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(new Vector3(spot.x, crown - 0.24f, spot.z), Quaternion.LookRotation(toward, Vector3.up));
        var so = new SerializedObject(go.GetComponent<EnemyBat>());
        so.FindProperty("startMode").enumValueIndex = (int)EnemyBat.StartMode.Perched;
        so.FindProperty("startDormant").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        BatPrefabBuilder.ApplyEditorPose(go, BatVisual.Mode.Perched);
        e.Spawned.Add(go);
        report.AppendLine($"  enemy {parent.name}/{name} (EnemyBat, Perched, dormant) at {go.transform.position} under the crown of {tree.name} ({crown - treePos.y:F2} m up; trunk CapsuleCollider r 0.28)");
        return go.GetComponent<EnemyHealth>();
    }

    private static EnemyHealth PatrolBat(GameObject prefab, Transform parent, string name, Vector3 centre, Encounters e)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(centre, Quaternion.Euler(0f, 180f, 0f));
        var so = new SerializedObject(go.GetComponent<EnemyBat>());
        so.FindProperty("startMode").enumValueIndex = (int)EnemyBat.StartMode.Patrolling;
        so.FindProperty("startDormant").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        BatPrefabBuilder.ApplyEditorPose(go, BatVisual.Mode.Flying);
        e.Spawned.Add(go);
        report.AppendLine($"  enemy {parent.name}/{name} (EnemyBat, Patrolling 4 m loop, dormant) centred at {centre}");
        return go.GetComponent<EnemyHealth>();
    }

    private static EnemyHealth Turret(GameObject prefab, Transform parent, string name, Vector3 mount, Vector3 faceTowards, float detection, float lose, Encounters e)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        Vector3 face = faceTowards - mount;
        face.y = 0f;
        go.transform.SetPositionAndRotation(mount, Quaternion.LookRotation(face.normalized, Vector3.up));
        var so = new SerializedObject(go.GetComponent<TurretEnemy>());
        so.FindProperty("startDormant").boolValue = false;
        so.FindProperty("detectionRange").floatValue = detection;
        so.FindProperty("loseRange").floatValue = lose;
        int ignoreBoundary = ~(1 << BoundaryLayer);
        so.FindProperty("visionMask").intValue = ignoreBoundary;
        so.FindProperty("shellHitMask").intValue = ignoreBoundary;
        so.ApplyModifiedPropertiesWithoutUndo();
        e.Spawned.Add(go);
        report.AppendLine($"  enemy {parent.name}/{name} (EnemyTurret) on {mount} facing {faceTowards}: active from the start (idle sweep, range ring), detectionRange {detection}, loseRange {lose}, " +
                          "visionMask and shellHitMask ignore the boundary walls; prefab health 60, 3-shell bursts, 1.5 s between bursts");
        return go.GetComponent<EnemyHealth>();
    }

    private static EncounterController Encounter(Transform parent, string name, string display, string objectiveTitle, EnemyHealth[] list, bool wake)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var enc = go.AddComponent<EncounterController>();
        var so = new SerializedObject(enc);
        so.FindProperty("displayName").stringValue = display;
        so.FindProperty("objectiveTitle").stringValue = objectiveTitle;
        so.FindProperty("wakeEnemiesOnStart").boolValue = wake;
        SetArray(so, "enemies", list.Cast<Object>().ToArray());
        SetArray(so, "barriers", new Object[0]);
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  {name}: '{display}', objective '{objectiveTitle}', enemies [{string.Join(", ", list.Select(x => x.name))}], no barriers, wakeEnemiesOnStart {wake}" +
                          (wake ? " (dormant enemies power up alerted)" : " (turret keeps its own detection range; the encounter only tracks it)"));
        return enc;
    }

    private static void Trigger(Transform parent, string name, EncounterController encounter, Vector3 centre, Vector3 size, params EncounterController[] requires)
    {
        var go = TriggerBox(parent, name, centre, size);
        var t = go.AddComponent<EncounterTrigger>();
        var so = new SerializedObject(t);
        so.FindProperty("encounter").objectReferenceValue = encounter;
        SetArray(so, "requiredComplete", requires.Cast<Object>().ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  {name}: trigger centre {centre} size {size} (spans the walkable corridor) + kinematic Rigidbody → {encounter.name}" +
                          (requires.Length > 0 ? $"; starts only once [{string.Join(", ", requires.Select(r => r.name))}] is complete" : ""));
    }

    /// <summary>Lowest crown point above the trunk, a little way towards <paramref name="towards"/> (as BatPrefabBuilder does).</summary>
    private static float CrownUnderside(GameObject tree, Vector3 treePos, Vector3 towards, out Vector3 spot)
    {
        var temp = new List<MeshCollider>();
        var lod = tree.GetComponentInChildren<LODGroup>();
        var renderers = lod != null && lod.GetLODs().Length > 0 ? lod.GetLODs()[0].renderers : tree.GetComponentsInChildren<Renderer>();
        foreach (var r in renderers)
        {
            if (r == null) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mc = r.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            temp.Add(mc);
        }
        Physics.SyncTransforms();
        float best = float.NaN;
        spot = treePos + towards * 1.3f;
        foreach (float offset in new[] { 1.3f, 1.0f, 1.6f, 0.8f, 1.9f })
        {
            Vector3 p = treePos + towards * offset;
            float lowest = float.PositiveInfinity;
            foreach (var mc in temp)
                if (mc.Raycast(new Ray(p + Vector3.up * 0.3f, Vector3.up), out var h, 12f)) lowest = Mathf.Min(lowest, h.point.y);
            if (float.IsInfinity(lowest) || lowest - treePos.y < 1.9f) continue;
            best = lowest;
            spot = p;
            break;
        }
        foreach (var mc in temp) Object.DestroyImmediate(mc);
        Physics.SyncTransforms();
        return float.IsNaN(best) ? treePos.y + 2.6f : best;
    }

    // =================================================================================================
    // Checkpoints, fall hazards, tutorial zones
    // =================================================================================================

    private static Vector3 Spawn(float x, float z) => OnGround(new Vector3(x, 0f, z)) + Vector3.up * 0.05f;

    /// <summary>Room checkpoints in world coordinates, in level order (including the two inserted sections).</summary>
    private static void BuildCheckpoints(Transform parent, Encounters e)
    {
        var none = new EncounterController[0];
        var list = new (string name, Vector3 c, Vector3 s, Vector3 spawn, EncounterController[] enc)[]
        {
            ("FOREST EDGE", new Vector3(-2f, 3f, 22f), new Vector3(26f, 14f, 52f), new Vector3(0f, 0.05f, 2.5f), none),
            ("WALKER CLEARING", new Vector3(5f, 3f, 70f), new Vector3(30f, 14f, 36f), Spawn(4f, 55f), new[] { e.E1 }),
            ("RIVER CROSSING", new Vector3(1f, 2f, 94f), new Vector3(20f, 12f, 10f), Spawn(1f, 92f), none),
            ("RIVER MEADOW", new Vector3(1f, 3f, 129f), new Vector3(28f, 14f, 20f), Spawn(0.5f, 120.5f), new[] { e.E2 }),
            ("RIVER RAPIDS", new Vector3(0f, 2f, 145f), new Vector3(20f, 12f, 8f), Spawn(0f, 144.5f), new[] { e.E3 }),
            ("BAT GLADE", new Vector3(-6f, 4f, 196f), new Vector3(30f, 14f, 40f), Spawn(-3.5f, 181f), new[] { e.E4 }),
            ("ROCKY ASCENT", new Vector3(-1f, 4f, 224.5f), new Vector3(16f, 12f, 7f), Spawn(-1.5f, 223f), new[] { e.E5 }),
            ("CLIFF BRIDGE", new Vector3(-1f, 10f, 266f), new Vector3(18f, 10f, 14f), Spawn(-1f, 263.5f), none),
            ("TURRET RIDGE", new Vector3(1f, 10f, 314f), new Vector3(30f, 10f, 18f), Spawn(-2f, 306.5f), new[] { e.E6 }),
            ("GORGE CROSSING", new Vector3(0f, 10f, 330.5f), new Vector3(20f, 10f, 9f), Spawn(0f, 332.5f), new[] { e.E7 }),
            ("WATERFALL POOL", new Vector3(0f, 9f, 419f), new Vector3(28f, 14f, 44f), Spawn(0f, 400f), new[] { e.E10 }),
            ("PINE GROVE", new Vector3(-1f, 11f, 485f), new Vector3(30f, 10f, 34f), Spawn(0f, 471f), new[] { e.E8 }),
            ("ROCK CANYON", new Vector3(0f, 11f, 541f), new Vector3(24f, 12f, 72f), Spawn(0f, 507f), new[] { e.E11 }),
            ("MOSSY HOLLOW", new Vector3(-1f, 10f, 618f), new Vector3(30f, 14f, 54f), Spawn(0f, 592f), new[] { e.E12 }),
            ("CAVE MOUTH", new Vector3(0f, 7f, W(424f)), new Vector3(34f, 12f, 36f), Spawn(0f, W(409.5f)), new[] { e.Final }),
        };
        for (int i = 0; i < list.Length; i++)
        {
            var cp = LivesCheckpointSetup.Checkpoint(parent, i + 1, list[i].name, list[i].c, list[i].s, list[i].spawn, list[i].enc);
            report.AppendLine($"  checkpoint {cp.name}: box centre {list[i].c} size {list[i].s}; spawn {list[i].spawn} facing north; encounters [{string.Join(", ", list[i].enc.Select(x => x.name))}]");
        }
    }

    private static void BuildFallZones(Transform parent, Transform hazards, Platforms p)
    {
        var r1 = Respawn(parent, "River1_Respawn", Spawn(0f, 93f));
        var r2s = Respawn(parent, "River2_RespawnSouth", Spawn(0f, 147f));
        var r2n = Respawn(parent, "River2_RespawnIsland", p.IslandE + new Vector3(-1.2f, 0.05f, -1.5f));
        var rv = Respawn(parent, "Ravine_Respawn", Spawn(-1f, 225.5f));
        var g1 = Respawn(parent, "Gorge1_Respawn", Spawn(-2f, 271f));
        var g2s = Respawn(parent, "Gorge2_RespawnSouth", Spawn(0f, 335f));
        var g2n = Respawn(parent, "Gorge2_RespawnSpire", p.SpireTop + new Vector3(-1.2f, 0.05f, -1.8f));
        var ps = Respawn(parent, "Pool_RespawnSouth", Spawn(0f, 403f));
        var pn = Respawn(parent, "Pool_RespawnIsland", new Vector3(0.9f, 6.65f, 426.6f));
        var hs = Respawn(parent, "HollowStream_Respawn", Spawn(-2f, 614f));
        var start = Respawn(parent, "LevelStart_Respawn", new Vector3(0f, 0.05f, 2.5f));
        FallZone(parent, "River1_Water", new Vector3(0f, -2.6f, 106f), new Vector3(30f, 2f, 22f), r1, 10f);
        FallZone(parent, "River2_Water_South", new Vector3(0f, -2.6f, 155.4f), new Vector3(30f, 2f, 15.2f), r2s, 10f);
        FallZone(parent, "River2_Water_North", new Vector3(0f, -2.6f, 168f), new Vector3(30f, 2f, 10f), r2n, 10f);
        FallZone(parent, "Ravine_Floor", new Vector3(0f, -4.5f, 244f), new Vector3(50f, 2f, 30f), rv, 10f);
        FallZone(parent, "Gorge1_Drop", new Vector3(-2f, -12f, 289f), new Vector3(46f, 4f, 34f), g1, 10f);
        FallZone(parent, "Gorge2_Drop_South", new Vector3(0f, -12f, 344.8f), new Vector3(46f, 4f, 15.6f), g2s, 10f);
        FallZone(parent, "Gorge2_Drop_North", new Vector3(0f, -12f, 360f), new Vector3(46f, 4f, 15f), g2n, 10f);
        FallZone(parent, "Pool_Water_South", new Vector3(0f, 3.8f, 415.5f), new Vector3(30f, 2f, 13f), ps, 10f);
        FallZone(parent, "Pool_Water_North", new Vector3(0f, 3.8f, 429f), new Vector3(30f, 2f, 14f), pn, 10f);
        FallZone(parent, "HollowStream_Water", new Vector3(0f, 4.9f, 624f), new Vector3(60f, 2f, 9f), hs, 10f);
        FallZone(parent, "WorldSafetyNet", new Vector3(0f, -45f, 380f), new Vector3(400f, 10f, 1000f), start, 0f);
        report.Append(LabFixes.SafetyNetToCheckpoint());

        var skulls = new (string n, Vector3 p)[]
        {
            ("River1", new Vector3(-6f, -0.4f, 104f)), ("River1", new Vector3(7f, -0.4f, 109f)),
            ("River2", new Vector3(-7f, -0.4f, 160f)), ("River2", new Vector3(6f, -0.4f, 165f)),
            ("Ravine", new Vector3(-7f, -1.5f, 239f)), ("Ravine", new Vector3(7f, -1.5f, 247f)),
            ("Gorge1", new Vector3(-2f, 4.5f, 284.0f)), ("Gorge1", new Vector3(-2f, 4.5f, 294.3f)),
            ("Gorge2", new Vector3(-6f, 4.5f, 344f)), ("Gorge2", new Vector3(-2f, 4.5f, 359.8f)),
            ("Pool", new Vector3(-6f, 5.6f, 416f)), ("Pool", new Vector3(6f, 5.6f, 428f)),
            ("Hollow", new Vector3(-5f, 6.7f, 624.5f)), ("Hollow", new Vector3(5f, 6.7f, 623.5f)),
        };
        for (int i = 0; i < skulls.Length; i++) LivesCheckpointSetup.Skull(hazards, $"HazardSkull_{skulls[i].n}_{i + 1}", skulls[i].p, 2.4f);
        report.AppendLine($"  fall hazard skulls: {skulls.Length} (2 per river, the ravine, the pool and the hollow's stream beside the jump lines; in the gorges under the bridge gaps) as in the lab: red, face the camera, bob");
    }

    private static Transform Respawn(Transform parent, string name, Vector3 position)
    {
        var t = new GameObject(name).transform; // a placed object, not a group
        t.SetParent(parent, false);
        t.SetPositionAndRotation(position, Quaternion.identity);
        return t;
    }

    private static void FallZone(Transform parent, string name, Vector3 centre, Vector3 size, Transform respawn, float percent)
    {
        var go = TriggerBox(parent, name, centre, size);
        var zone = go.AddComponent<FallRecoveryZone>();
        var so = new SerializedObject(zone);
        so.FindProperty("respawnPoint").objectReferenceValue = respawn;
        so.FindProperty("fallDamagePercent").floatValue = percent;
        so.FindProperty("killEnemies").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  fall zone {name}: centre {centre} size {size} → {respawn.name} {respawn.position}, {percent}% max health (never lethal), kills enemies that fall in");
    }

    private class TutorialZones { public TutorialZone Start, Clearing, Supplies, River, Rapids, Glade, Ridge, Gorge, Waterfall, Canyon, Hollow, Arena; }

    private static TutorialZones BuildTutorialZones(Transform parent)
    {
        TutorialZone Z(string n, Vector3 c, Vector3 s)
        {
            var go = TriggerBox(parent, n, c, s);
            report.AppendLine($"  tutorial zone {n}: centre {c} size {s}");
            return go.AddComponent<TutorialZone>();
        }
        return new TutorialZones
        {
            Start = Z("Zone_LabExit", new Vector3(0f, 2f, 6f), new Vector3(16f, 6f, 20f)),
            Clearing = Z("Zone_WalkerClearing", new Vector3(5f, 2.5f, 62f), new Vector3(26f, 6f, 8f)),
            Supplies = Z("Zone_Supplies", new Vector3(3f, 2.5f, 86f), new Vector3(16f, 6f, 5f)),
            River = Z("Zone_RiverCrossing", new Vector3(1f, 2f, 92f), new Vector3(20f, 6f, 8f)),
            Rapids = Z("Zone_RiverRapids", new Vector3(0f, 2f, 146f), new Vector3(20f, 6f, 8f)),
            Glade = Z("Zone_BatGlade", new Vector3(-8f, 3f, 197f), new Vector3(26f, 6f, 6f)),
            Ridge = Z("Zone_TurretRidge", new Vector3(-1f, 10.5f, 306f), new Vector3(20f, 6f, 6f)),
            Gorge = Z("Zone_GorgeBridge", new Vector3(0f, 10.5f, 349f), new Vector3(10f, 6f, 8f)),
            Waterfall = Z("Zone_WaterfallPool", new Vector3(0f, 8.5f, 400f), new Vector3(24f, 6f, 6f)),
            Canyon = Z("Zone_RockCanyon", new Vector3(0f, 10.5f, 510f), new Vector3(22f, 6f, 6f)),
            Hollow = Z("Zone_MossyHollow", new Vector3(-2f, 10f, 600f), new Vector3(22f, 6f, 6f)),
            Arena = Z("Zone_CaveMouth", new Vector3(0f, 6.5f, W(410f)), new Vector3(20f, 5f, 6f)),
        };
    }

    // =================================================================================================
    // UI: objective banner, tutorial prompts, cave fade-out
    // =================================================================================================

    private static ObjectiveDisplay ObjectiveBanner(EncounterController[] encounters)
    {
        var hud = GameObject.Find("HUD");
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));
        var root = new GameObject("Objective", typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(hud.transform, false);
        var rt = (RectTransform)root.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -40f);
        rt.sizeDelta = new Vector2(820f, 128f);
        var group = root.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        var back = UIChild("Backing", root.transform);
        Stretch(back);
        var img = back.gameObject.AddComponent<Image>();
        img.color = new Color(0.02f, 0.05f, 0.09f, 0.55f);
        img.raycastTarget = false;
        var line = UIChild("AccentLine", root.transform);
        line.anchorMin = new Vector2(0f, 1f);
        line.anchorMax = new Vector2(1f, 1f);
        line.pivot = new Vector2(0.5f, 1f);
        line.sizeDelta = new Vector2(0f, 3f);
        var lineImg = line.gameObject.AddComponent<Image>();
        lineImg.color = new Color(0.35f, 0.85f, 1f, 0.9f);
        lineImg.raycastTarget = false;
        var title = Text(root.transform, "Title", font, "ESCAPE THROUGH THE FOREST", 44f, FontStyles.Bold, 6f, new Color(1f, 0.45f, 0.35f));
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -12f);
        title.rectTransform.sizeDelta = new Vector2(-40f, 60f);
        var sub = Text(root.transform, "Subtitle", font, "HOSTILES REMAINING: 1", 30f, FontStyles.Normal, 3f, new Color(0.92f, 0.96f, 1f));
        sub.rectTransform.anchorMin = new Vector2(0f, 0f);
        sub.rectTransform.anchorMax = new Vector2(1f, 0f);
        sub.rectTransform.pivot = new Vector2(0.5f, 0f);
        sub.rectTransform.anchoredPosition = new Vector2(0f, 14f);
        sub.rectTransform.sizeDelta = new Vector2(-40f, 42f);
        var display = root.AddComponent<ObjectiveDisplay>();
        var so = new SerializedObject(display);
        SetArray(so, "encounters", encounters.Cast<Object>().ToArray());
        so.FindProperty("group").objectReferenceValue = group;
        so.FindProperty("title").objectReferenceValue = title;
        so.FindProperty("subtitle").objectReferenceValue = sub;
        so.FindProperty("pulseTarget").objectReferenceValue = rt;
        so.FindProperty("introTitle").stringValue = "ESCAPE THROUGH THE FOREST";
        so.FindProperty("introSubtitle").stringValue = "The lab's robots are on your trail. Keep moving and find somewhere to hide.";
        so.FindProperty("introDuration").floatValue = 6f;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  HUD/Objective (new, same layout as SciFiFacility's): top-centre 820 x 128 at y -40; CanvasGroup; Backing image (0.02,0.05,0.09,0.55); cyan AccentLine 3 px; Title TMP 44 bold spacing 6; " +
                          "Subtitle TMP 30 spacing 3; ObjectiveDisplay (all " + encounters.Length + " encounters; intro 'ESCAPE THROUGH THE FOREST' / 'The lab's robots are on your trail. Keep moving and find somewhere to hide.' for 6 s)");
        return display;
    }

    private static string InstallTutorial(TutorialZones z)
    {
        var sb = new StringBuilder("  InstallTutorial (forest)\n");
        var hud = GameObject.Find("HUD");
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));
        var root = new GameObject("TutorialPrompt", typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(hud.transform, false);
        var rt = (RectTransform)root.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 300f);
        rt.sizeDelta = new Vector2(860f, 92f);
        var group = root.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        group.alpha = 0f;
        var back = UIChild("Backing", root.transform);
        Stretch(back);
        var img = back.gameObject.AddComponent<Image>();
        img.color = new Color(0.02f, 0.05f, 0.09f, 0.6f);
        img.raycastTarget = false;
        var accent = UIChild("Accent", root.transform);
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(0f, 1f);
        accent.pivot = new Vector2(0f, 0.5f);
        accent.sizeDelta = new Vector2(5f, 0f);
        var accentImg = accent.gameObject.AddComponent<Image>();
        accentImg.color = new Color(0.35f, 0.85f, 1f, 0.95f);
        accentImg.raycastTarget = false;
        var label = Text(root.transform, "Label", font, "", 30f, FontStyles.Normal, 0f, new Color(0.92f, 0.96f, 1f));
        Stretch(label.rectTransform);
        label.rectTransform.offsetMin = new Vector2(24f, 6f);
        label.rectTransform.offsetMax = new Vector2(-20f, -6f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 20f;
        label.fontSizeMax = 30f;
        var ui = root.AddComponent<AudioSource>();
        ui.playOnAwake = false;
        ui.spatialBlend = 0f;
        ui.volume = 0.6f;
        var prompts = root.AddComponent<TutorialPrompts>();
        var so = new SerializedObject(prompts);
        so.FindProperty("input").objectReferenceValue = Object.FindAnyObjectByType<PlayerInputHandler>();
        so.FindProperty("player").objectReferenceValue = Object.FindAnyObjectByType<PlayerController>();
        so.FindProperty("group").objectReferenceValue = group;
        so.FindProperty("label").objectReferenceValue = label;
        so.FindProperty("uiSource").objectReferenceValue = ui;
        so.FindProperty("promptSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "ui_prompt.wav");
        so.FindProperty("startDelay").floatValue = 6.5f; // after the level intro banner
        so.FindProperty("prefsKey").stringValue = "Tutorial.ForestEscape";
        string bat = "Bats fly out of punch reach - aim up and shoot. After a swoop a bat sits dazed on the ground: punch it!";
        string turret = "Turrets fire 3-shot bursts inside their ring - keep moving, hide behind rocks, shoot back between bursts";
        string gorge = "The turret covers the far half of the bridge - stop on the rock spire and fight it from behind the rock";
        string river = "Rafts drift back and forth - hop on while one waits beside you, and ride it across";
        string rapids = "Robots can't swim: knock walkers into the river, or shoot them from the raft";
        string arena = "Robots, bats and a turret - deal with the turret on the ledge first, and keep moving";
        string pool = "The far side of the pool is in a turret's range - wait on the stone for a burst to end, then ride over and hide behind the island rock";
        string canyonHint = "Walkers below, a turret on the ledge - push from rock to rock and keep moving";
        string supplies = "Energy cells are scarce (25 at most): save the blaster for turrets and bats, use fists on walkers. Holding the trigger too long overheats it. Green kits repair you";
        string hollow = "Hop the stones over the stream - a bat guards the water and walkers wait on the far bank";
        var data = new (TutorialPrompts.Action action, TutorialZone zone, bool always, float duration, string kb, string pad, string touch)[]
        {
            (TutorialPrompts.Action.Hint, z.Start, false, 6f,
                Key("Left Mouse / J") + "fire the blaster you took from the lab   " + Key("Right Mouse") + "fists",
                Key("X") + "fire the blaster you took from the lab   " + Key("Y") + "fists",
                Key("Attack") + "fire the blaster you took from the lab   " + Key("MODE") + "fists"),
            (TutorialPrompts.Action.Attack, z.Start, true, 0f, Key("Left Mouse / J") + "Fire", Key("X") + "Fire", Key("Attack button") + "Fire"),
            (TutorialPrompts.Action.Hint, z.Clearing, false, 6f,
                "Walker ahead - shoot it before it reaches you, or switch to fists " + Key("Right Mouse") + "and punch",
                "Walker ahead - shoot it before it reaches you, or switch to fists " + Key("Y") + "and punch",
                "Walker ahead - shoot it before it reaches you, or switch to fists " + Key("MODE") + "and punch"),
            (TutorialPrompts.Action.Hint, z.Supplies, false, 7f, supplies, supplies, supplies),
            (TutorialPrompts.Action.Hint, z.River, false, 6f, river, river, river),
            (TutorialPrompts.Action.Hint, z.Rapids, false, 6f, rapids, rapids, rapids),
            (TutorialPrompts.Action.Hint, z.Glade, false, 7f, bat, bat, bat),
            (TutorialPrompts.Action.Hint, z.Ridge, false, 7f, turret, turret, turret),
            (TutorialPrompts.Action.Hint, z.Gorge, false, 6f, gorge, gorge, gorge),
            (TutorialPrompts.Action.Hint, z.Waterfall, false, 7f, pool, pool, pool),
            (TutorialPrompts.Action.Hint, z.Canyon, false, 6f, canyonHint, canyonHint, canyonHint),
            (TutorialPrompts.Action.Hint, z.Hollow, false, 6f, hollow, hollow, hollow),
            (TutorialPrompts.Action.Hint, z.Arena, false, 5f, arena, arena, arena),
        };
        var steps = so.FindProperty("steps");
        steps.arraySize = data.Length;
        for (int i = 0; i < data.Length; i++)
        {
            var el = steps.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("action").enumValueIndex = (int)data[i].action;
            el.FindPropertyRelative("zone").objectReferenceValue = data[i].zone;
            el.FindPropertyRelative("alwaysShow").boolValue = data[i].always;
            el.FindPropertyRelative("duration").floatValue = data[i].duration;
            el.FindPropertyRelative("keyboardMouse").stringValue = data[i].kb;
            el.FindPropertyRelative("gamepad").stringValue = data[i].pad;
            el.FindPropertyRelative("touch").stringValue = data[i].touch;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("    HUD/TutorialPrompt (new): bottom-centre 860 x 92 at y 300; CanvasGroup alpha 0; Backing image (0.02,0.05,0.09,0.6); cyan Accent 5 px; Label TMP 30 (auto-size 20-30); AudioSource 2D 0.6 + ui_prompt; " +
                      "TutorialPrompts startDelay 6.5, prefsKey Tutorial.ForestEscape; steps: Hint blaster controls (Zone_LabExit, 6 s), Attack 'Fire' (always), Hint walker (Zone_WalkerClearing), " +
                      "Hint cells / overheat / repair kits (Zone_Supplies, 7 s), Hint rafts (Zone_RiverCrossing), Hint knock walkers in (Zone_RiverRapids), Hint bats (Zone_BatGlade, 7 s), Hint turrets (Zone_TurretRidge, 7 s), Hint spire (Zone_GorgeBridge), Hint pool (Zone_WaterfallPool, 7 s), Hint canyon (Zone_RockCanyon), Hint hollow stones (Zone_MossyHollow), Hint arena (Zone_CaveMouth, 5 s)");
        return sb.ToString();
    }

    private static string Key(string k) => $"<color=#7FD8FF><b>{k}</b></color>   ";

    private static void BuildCaveEnding(Transform cave, Transform lighting, GameStateManager game, EncounterController final, ObjectiveDisplay feedback)
    {
        // Fade to black: EscapeEnding (the lab's ending script) with a black overlay instead of white.
        var fadeGo = new GameObject("CaveFadeOut", typeof(RectTransform));
        fadeGo.layer = LayerMask.NameToLayer("UI");
        var canvas = fadeGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;
        var scaler = fadeGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var group = fadeGo.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
        var black = UIChild("Black", fadeGo.transform);
        Stretch(black);
        var img = black.gameObject.AddComponent<Image>();
        img.color = new Color(0.005f, 0.008f, 0.01f, 1f);
        img.raycastTarget = false;

        var swellGo = new GameObject("CaveSwell");
        swellGo.transform.SetParent(cave, false);
        var swell = swellGo.AddComponent<AudioSource>();
        swell.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "cave_swell.wav");
        swell.playOnAwake = false;
        swell.spatialBlend = 0f;
        swell.volume = 0.9f;

        var trig = TriggerBox(cave, "CaveEndTrigger", new Vector3(0f, 6f, W(448.8f)), new Vector3(6.5f, 4f, 1.2f));
        var ending = trig.AddComponent<EscapeEnding>();
        var so = new SerializedObject(ending);
        so.FindProperty("game").objectReferenceValue = game;
        SetArray(so, "requiredEncounters", new Object[] { final });
        so.FindProperty("feedback").objectReferenceValue = feedback;
        so.FindProperty("lockedTitle").stringValue = "NOT SAFE YET";
        so.FindProperty("lockedSubtitle").stringValue = "Shake off the robots before you hide";
        so.FindProperty("whiteout").objectReferenceValue = group;
        so.FindProperty("brightenDuration").floatValue = 2.6f;
        so.FindProperty("holdDuration").floatValue = 0.6f;
        SetArray(so, "flareLights", new Object[] { caveGlow });
        so.FindProperty("lightBoost").floatValue = 2f;
        so.FindProperty("driftSpeed").floatValue = 1.1f;
        so.FindProperty("driftDirection").vector3Value = Vector3.forward;
        so.FindProperty("swell").objectReferenceValue = swell;
        so.FindProperty("continueToNextLevel").boolValue = true; // with a next level (the chase) the fade goes straight on; without one, the results show
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  CaveFadeOut (new root canvas, overlay sort 150): full-screen Black image (0.005,0.008,0.01), CanvasGroup alpha 0; " +
                          "S13_CaveEntrance/CaveEndTrigger (box 6.5 x 4 x 1.2 at (0,6,628.8), kinematic Rigidbody, EscapeEnding: requires Encounter09_CaveMouth, locked text 'NOT SAFE YET' / 'Shake off the robots before you hide', " +
                          "fade to black 2.6 s, hold 0.6 s, the robot walks on into the cave at 1.1 m/s, Light_CaveGlow x2, CaveSwell (cave_swell, 2D 0.9), continueToNextLevel on) → ForestChase (Chapter 02) when it exists, else the results screen 'FOREST ESCAPED'");
    }

    // =================================================================================================
    // Lighting, atmosphere, post volumes, audio
    // =================================================================================================

    private static void Volumes(Transform parent)
    {
        var deep = Profile(DeepForestProfilePath, -0.3f, -6f, new Color(0.92f, 1f, 0.9f));
        var caveProfile = Profile(CaveProfilePath, -0.35f, -10f, new Color(0.88f, 0.95f, 1f));
        LocalVolume(parent, "DeepForestVolume", new Vector3(-5f, 6f, 202f), new Vector3(40f, 24f, 44f), 10f, deep);
        LocalVolume(parent, "CaveMouthVolume", new Vector3(0f, 9f, 440f), new Vector3(36f, 24f, 30f), 12f, caveProfile);
        report.AppendLine($"  PostVolumes: DeepForestVolume (local box 40 x 24 x 44 at (-5,6,202), blend 10 m, {DeepForestProfilePath}: Color Adjustments exposure -0.3, saturation -6, faint green filter); " +
                          $"CaveMouthVolume (36 x 24 x 30 at (0,9,440), blend 12 m, {CaveProfilePath}: exposure -0.35, saturation -10, cool filter)");
    }

    private static VolumeProfile Profile(string path, float exposure, float saturation, Color filter)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        if (!profile.TryGet(out ColorAdjustments ca))
        {
            ca = profile.Add<ColorAdjustments>(true);
            ca.name = "ColorAdjustments";
            AssetDatabase.AddObjectToAsset(ca, profile);
        }
        ca.postExposure.Override(exposure);
        ca.saturation.Override(saturation);
        ca.colorFilter.Override(filter);
        EditorUtility.SetDirty(ca);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static void LocalVolume(Transform parent, string name, Vector3 centre, Vector3 size, float blend, VolumeProfile profile)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = centre;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var v = go.AddComponent<Volume>();
        v.isGlobal = false;
        v.blendDistance = blend;
        v.priority = 5f;
        v.sharedProfile = profile;
    }

    private static void Ambience(Transform parent)
    {
        var wind = new GameObject("Ambience_ForestWind");
        wind.transform.SetParent(parent, false);
        var src = wind.AddComponent<AudioSource>();
        src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "forest_wind_loop.wav");
        src.loop = true;
        src.playOnAwake = true;
        src.spatialBlend = 0f;
        src.volume = 0.22f;
        NewAudio(parent, "Ambience_River1", new Vector3(0f, -0.5f, 106f), "river_loop", 0.7f, 5f, 34f);
        NewAudio(parent, "Ambience_River2", new Vector3(0f, -0.5f, 160f), "river_loop", 0.75f, 5f, 34f);
        NewAudio(parent, "Ambience_Gorge1River", new Vector3(-2f, -18f, 289f), "river_loop", 0.5f, 10f, 45f);
        NewAudio(parent, "Ambience_Gorge2River", new Vector3(0f, -18f, 352f), "river_loop", 0.5f, 10f, 45f);
        report.AppendLine("  audio: Ambience_ForestWind (forest_wind_loop, 2D, 0.22); Ambience_River1/River2 (river_loop, 3D 5-34 m, 0.7/0.75) at the crossings; Ambience_Gorge1River/Gorge2River (river_loop far below, 3D 10-45 m, 0.5); " +
                          "all clips generated by Docs/tools/synth_sfx.py forest (no licence)");
    }

    private static AudioSource NewAudio(Transform parent, string name, Vector3 position, string clip, float volume, float min, float max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var s = go.AddComponent<AudioSource>();
        s.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + clip + ".wav");
        s.loop = true;
        s.playOnAwake = true;
        s.spatialBlend = 1f;
        s.volume = volume;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = min;
        s.maxDistance = max;
        return s;
    }

    private static Light NewLight(Transform parent, string name, LightType type, Vector3 position, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var l = go.AddComponent<Light>();
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;
        return l;
    }

    // =================================================================================================
    // Checks without Play Mode
    // =================================================================================================

    private static void Validate(Encounters e)
    {
        Physics.SyncTransforms();
        // Route: sample the corridor centre line every metre; report stretches without ground (expected: the crossings).
        var gaps = new List<string>();
        float runStart = float.NaN;
        for (int i = 0; i < path.Length - 1; i++)
        {
            var a = path[i];
            var b = path[i + 1];
            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            for (float s = 0f; s < len; s += 1f)
            {
                float t = s / len;
                Vector3 p = new Vector3(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.z, b.z, t));
                bool ground = false;
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 5f, ~(1 << BoundaryLayer), QueryTriggerInteraction.Ignore))
                    if (!(h.collider is CharacterController)) { ground = true; break; }
                if (!ground && float.IsNaN(runStart)) runStart = p.z;
                if (ground && !float.IsNaN(runStart)) { gaps.Add($"z {runStart:F0}..{p.z:F0}"); runStart = float.NaN; }
            }
        }
        report.AppendLine($"  CHECK route: corridor centre line without ground within 2 m below the path height: [{string.Join(", ", gaps)}] " +
                          "(expected only at the river crossings (rafts move), the ravine ledges and between bridge sections / beside the offset gorge bridge)");

        // Enemy spawns: grounded walkers, nothing solid overlapping their capsule.
        int problems = 0;
        foreach (var go in e.Spawned)
        {
            if (go.TryGetComponent(out CharacterController cc))
            {
                float s = go.transform.lossyScale.x;
                Vector3 c = go.transform.position + cc.center * s;
                float half = Mathf.Max(0f, cc.height * 0.5f * s - cc.radius * s);
                var hits = Physics.OverlapCapsule(c + Vector3.up * (half + 0.05f), c + Vector3.down * (half - 0.05f), cc.radius * s * 0.9f, ~(1 << BoundaryLayer), QueryTriggerInteraction.Ignore);
                foreach (var h in hits)
                    if (!h.transform.IsChildOf(go.transform)) { problems++; report.AppendLine($"  CHECK WARNING: {go.name} overlaps {h.name}"); }
                if (!Physics.Raycast(go.transform.position + Vector3.up * 0.5f, Vector3.down, 1.5f, ~(1 << BoundaryLayer), QueryTriggerInteraction.Ignore))
                { problems++; report.AppendLine($"  CHECK WARNING: {go.name} has no ground under it"); }
            }
        }
        report.AppendLine($"  CHECK enemy spawns: {e.Spawned.Count} enemies, {problems} problems (walkers: ground within 1 m, no overlap with level geometry)");
    }

    // =================================================================================================
    // Pickups (2026-12-14): repair kits lying in quiet spots, energy-cell caches before the turret fights,
    // and energy cells dropped by every defeated enemy
    // =================================================================================================

    /// <summary>World (x, z): health kits after fights and before hard stretches; a few cell caches.
    /// (A method, not a static field: W() reads Inserts from another partial file, and static initialisers across
    /// partial files run in no defined order.)</summary>
    private static (string name, bool health, float x, float z)[] PickupSpots() => new[]
    {
        ("Health_ClearingExit", true, 6.5f, 89f),
        ("Health_MeadowExit", true, -4.5f, 141.5f),
        ("Health_RapidsLanding", true, 3f, 178f),
        ("Health_GladeEdge", true, -16f, 214f),
        ("Health_AscentTop", true, 3f, 264f),
        ("Cells_RidgeApproach", false, -4f, 308f),
        ("Health_RidgeEnd", true, 5f, 331f),
        ("Health_PoolLanding", true, -4f, 441f),
        ("Cells_PoolExit", false, 4f, 462f),
        ("Health_GroveExit", true, -6f, 497f),
        ("Cells_CanyonEntry", false, 2.5f, 505f),
        ("Health_CanyonEnd", true, -3f, 576f),
        ("Cells_HollowEntry", false, 3f, 593f),
        ("Health_HollowSouth", true, -8f, 612f),
        ("Health_HollowNorth", true, -2f, 648f),
        ("Cells_ArenaDrop", false, 7f, W(409f)),
        ("Health_ArenaSide", true, -11f, W(420f)),
    };

    private static void PlacePickups()
    {
        var group = Group("Pickups");
        var health = Load(PickupPrefabBuilder.HealthPath);
        var cells = Load(PickupPrefabBuilder.AmmoPath);
        Physics.SyncTransforms();
        int placed = 0;
        var spots = PickupSpots();
        foreach (var (name, isHealth, x, z) in spots)
        {
            // On the ground (or a rock pillar), inside the corridor, nothing solid around it; nudged towards the
            // path's centre line if the spot is taken.
            Vector2 spot = new Vector2(x, z);
            Vector3 at = Vector3.zero;
            bool ok = false;
            for (int k = 0; k < 8 && !ok; k++)
            {
                if (TryGround(spot.x, spot.y, out Vector3 g, out Vector3 normal, true) && normal.y > 0.8f)
                {
                    Corridor(spot.x, spot.y, out _, out float e, out _, out _);
                    at = g + Vector3.up * 0.55f;
                    bool blocked = false;
                    foreach (var c in Physics.OverlapSphere(at, 0.45f, ~(1 << BoundaryLayer), QueryTriggerInteraction.Ignore))
                        if (!terrainColliders.Contains(c)) { blocked = true; break; }
                    ok = e < -0.6f && !blocked;
                }
                if (!ok) spot = Vector2.MoveTowards(spot, NearestOnPath(spot.x, spot.y), 0.8f);
            }
            if (!ok) { report.AppendLine($"  CHECK WARNING: pickup {name} found no clear ground near ({x}, {z})"); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(isHealth ? health : cells, group);
            go.name = name;
            go.transform.SetPositionAndRotation(at, Quaternion.identity);
            if (!isHealth)
            {
                var so = new SerializedObject(go.GetComponent<AmmoPickup>());
                so.FindProperty("cells").intValue = 6;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            placed++;
            string kind = isHealth ? "HealthPickup, 35% of max health" : "AmmoPickup cache, 6 cells";
            string nudged = (new Vector2(at.x, at.z) - new Vector2(x, z)).sqrMagnitude > 0.01f ? $" (nudged from ({x}, {z}))" : "";
            report.AppendLine($"  pickup Pickups/{name} ({kind}) at {at}{nudged}");
        }
        report.AppendLine($"  pickups: {placed} of {spots.Length} placed (prefabs from PickupPrefabBuilder; placed pickups never expire)");
    }

    /// <summary>Every enemy drops energy cells when it dies (EnemyLootDrop): an uncommon chance, see CombatTuning.</summary>
    private static void AddLootDrops(Encounters e)
    {
        var ammo = Load(PickupPrefabBuilder.AmmoPath).GetComponent<AmmoPickup>();
        int walkers = 0, bats = 0, turrets = 0;
        foreach (var go in e.Spawned)
        {
            if (go == null || go.GetComponent<EnemyHealth>() == null) continue;
            bool turret = go.GetComponent<TurretEnemy>() != null, bat = go.GetComponent<EnemyBat>() != null;
            var drop = go.AddComponent<EnemyLootDrop>();
            var so = new SerializedObject(drop);
            so.FindProperty("ammoPrefab").objectReferenceValue = ammo;
            so.FindProperty("chance").floatValue = turret ? 0.5f : 0.25f;
            so.FindProperty("count").intValue = 1;
            so.FindProperty("cellsPerPickup").intValue = turret ? 5 : 4;
            so.FindProperty("dropHeight").floatValue = turret ? 1.4f : bat ? 0.2f : 0.8f;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (turret) turrets++; else if (bat) bats++; else walkers++;
        }
        report.AppendLine($"  enemy drops: EnemyLootDrop (AmmoPickup) on {walkers} walkers and {bats} bats (25%, 4 cells), {turrets} turrets (50%, 5 cells); drops pop out in an arc, fly to the player within 2.5 m, blink out after 30 s");
    }

    private static void SetCue(SerializedObject so, string cue, string clip, float volume)
    {
        var clips = so.FindProperty(cue + ".clips");
        clips.arraySize = 1;
        clips.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + clip + ".wav");
        so.FindProperty(cue + ".volume").floatValue = volume;
    }

    // =================================================================================================
    // Helpers
    // =================================================================================================

    private static Transform Group(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        groups.Add(go.transform);
        return go.transform;
    }

    private static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    private static GameObject Load(string path)
    {
        if (!path.EndsWith(".prefab")) path += ".prefab";
        if (prefabCache.TryGetValue(path, out var go)) return go;
        go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) report.AppendLine($"  WARNING: prefab missing: {path}");
        prefabCache[path] = go;
        return go;
    }

    private static void Count(string key) => propCounts[key] = propCounts.TryGetValue(key, out int n) ? n + 1 : 1;

    private static readonly Dictionary<string, (string path, float factor)> RockSwap = new Dictionary<string, (string, float)>
    {
        { "Rock_1", (MT + "rock_set_03", 0.7f) }, { "Rock_2", (MT + "rock_set_01", 1.8f) }, { "Rock_3", (MT + "rock_set_01", 1.6f) },
        { "Rock_4", (MT + "rock_set_04", 1.1f) }, { "Rock_5", (MT + "rock_set_03", 0.75f) }, { "Rock_6", (MT + "rock_set_02", 1.25f) },
        { "PT_Menhir_Rock_02", (MT + "rock_set_02", 0.95f) }, { "PT_River_Rock_Pile_02", (MT + "rock_set_04", 0.2f) },
    };

    /// <summary>Instantiates a pack prefab; colliders are removed unless kept (or a box is added for logs).</summary>
    private static GameObject Prop(string path, Transform parent, Vector3 position, float yaw, float scale, string name,
                                   bool keepCollider = false, bool addBox = false, float scaleY = 0f)
    {
        // Rocks come from the Jermesa pack: k0rveen / Polytope rock names map to rock_set_01..04 at a similar size.
        if (RockSwap.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(path), out var swap))
        {
            path = swap.path;
            scale *= swap.factor;
            if (scaleY > 0f) scaleY *= swap.factor;
        }
        var prefab = Load(path);
        if (prefab == null) return new GameObject(name ?? path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (name != null) go.name = name;
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        Vector3 baseScale = prefab.transform.localScale;
        go.transform.localScale = new Vector3(baseScale.x * scale, baseScale.y * (scaleY > 0f ? scaleY : scale), baseScale.z * scale);
        if (!keepCollider) foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        if (addBox)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(b.center);
                Vector3 size = go.transform.InverseTransformVector(b.size);
                box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.9f;
            }
        }
        Count(System.IO.Path.GetFileNameWithoutExtension(path));
        return go;
    }

    /// <summary>Instantiates a 3D Scifi Kit prefab with its baked-only lights switched off.</summary>
    private static GameObject Kit(string path, Transform parent, Vector3 position, float yaw, Vector3 scale, string name)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(Load(KitRoot + path.Replace("Prefabs/", "")), parent);
        go.name = name;
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = scale;
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
        Count(System.IO.Path.GetFileName(path));
        return go;
    }

    private static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, bool trigger)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = centre;
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        box.isTrigger = trigger;
        return go;
    }

    private static GameObject TriggerBox(Transform parent, string name, Vector3 centre, Vector3 size)
    {
        var go = Box(parent, name, centre, size, true);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        return go;
    }

    /// <summary>Ground under (x, z) on the generated terrain (and, optionally, the rock pillars).</summary>
    private static Vector3 OnGround(Vector3 xz, bool includePlatforms = false)
    {
        return TryGround(xz.x, xz.z, out Vector3 g, out _, includePlatforms) ? g : new Vector3(xz.x, Height(xz.x, xz.z), xz.z);
    }

    private static bool TryGround(float x, float z, out Vector3 point, out Vector3 normal, bool includePlatforms = false)
    {
        point = default;
        normal = Vector3.up;
        float best = float.NegativeInfinity;
        foreach (var h in Physics.RaycastAll(new Vector3(x, 80f, z), Vector3.down, 200f, ~(1 << BoundaryLayer), QueryTriggerInteraction.Ignore))
        {
            bool terrain = terrainColliders.Contains(h.collider);
            bool pillar = includePlatforms && h.collider.name.Length > 0 && h.collider.GetComponent<MeshFilter>() != null && h.collider.GetComponent<MeshFilter>().sharedMesh != null
                          && h.collider.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Pillar_");
            if (!terrain && !pillar) continue;
            if (h.point.y > best) { best = h.point.y; point = h.point; normal = h.normal; }
        }
        return !float.IsNegativeInfinity(best);
    }

    private static Material MaterialAsset(string path, string shader, System.Action<Material> setup)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find(shader)) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader.name != shader) m.shader = Shader.Find(shader);
        setup(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void MakeTransparent(Material m)
    {
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
    }

    private static RectTransform UIChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static TextMeshProUGUI Text(Transform parent, string name, TMP_FontAsset font, string text, float size, FontStyles style, float spacing, Color color)
    {
        var rt = UIChild(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.characterSpacing = spacing;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }

    private static void SetArray(SerializedObject so, string field, Object[] values)
    {
        var prop = so.FindProperty(field);
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static int MarkStatic(Transform environment)
    {
        int n = 0;
        foreach (var t in environment.GetComponentsInChildren<Transform>(true))
        {
            if (t.GetComponentInParent<MovingPlatform>() != null || t.GetComponent<ParticleSystem>() != null) continue;
            bool heavy = t.GetComponentInParent<LODGroup>() != null || t.name.StartsWith("mountain_terrain") || t.name == "CaveMountain"
                         || t.name.StartsWith("CaveCliff") || t.name == "LabHill";
            var flags = heavy ? StaticEditorFlags.OccludeeStatic : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;
            if (t.name.StartsWith("Terrain_") || t.name.StartsWith("mountain_terrain") || t.name.StartsWith("CaveArch") || t.name.StartsWith("CaveCliff")
                || t.name == "CaveMountain" || t.name == "LabHill")
                flags |= StaticEditorFlags.OccluderStatic;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            n++;
        }
        return n;
    }

    private static void SaveMeshes()
    {
        if (generatedMeshes.Count == 0) return;
        AssetDatabase.CreateAsset(generatedMeshes[0], MeshAssetPath);
        for (int i = 1; i < generatedMeshes.Count; i++) AssetDatabase.AddObjectToAsset(generatedMeshes[i], MeshAssetPath);
        AssetDatabase.SaveAssets();
        report.AppendLine($"  {MeshAssetPath}: {generatedMeshes.Count} generated meshes (terrain chunks, boundary walls, water strips, rock pillars)");
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        int labIndex = scenes.FindIndex(s => s.path == LabScenePath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (labIndex >= 0) scenes.Insert(labIndex + 1, entry); else scenes.Add(entry);
        EditorBuildSettings.scenes = scenes.ToArray();
        report.AppendLine($"  added {ScenePath} to the Build Profiles scene list after SciFiFacility (index {scenes.IndexOf(entry)})");
    }
}
