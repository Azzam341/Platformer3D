using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Builds the "SciFiFacility" level from the 3D Scifi Kit Starter Kit (Creepy Cat) plus the project's own gameplay
/// prefabs and scripts. Everything is placed by code so the level is reproducible and every placement is reported.
///
///   1. Build Barrier Prefab → Assets/Level/Materials/EnergyBarrier.mat, Assets/Prefabs/Level/EnergyBarrier.prefab
///   2. Build Scene          → Assets/Scenes/SciFiFacility.unity (a copy of Demo.unity for the player, camera, input,
///                             HUD, menus and game flow; Demo's level content is removed and the facility is built).
///                             An existing SciFiFacility.unity is first backed up to Docs/backups/ (outside Assets/)
///                             and then replaced in place, keeping its GUID.
///
/// Layout (2026-12-05 revision): a chain of small rooms, each teaching or testing one thing, joined by 6 m
/// corridors along x = 0, running north: 1 movement + camera, 2 jumping + hovering (pit with platforms, falls
/// return you to the ledge), 3 first walker, 4 combo, 5 movement + combat, 6 first locked arena, 7 advanced
/// traversal + combat (raised island), 8 second locked arena, then the escape room.
///
/// Kit conventions (measured from the kit's own example room): 6 m grid; floors are 6x6 with the pivot on the
/// (max X, min Z) corner; walls are 2 m thick, 4 m tall, 6 m long, built outside the floor area, interior face
/// along the prefab's +X; west/south/east/north walls use yaw 0/270/180/90; Wall_Simple_05_Long is the doorway
/// module (clear opening 4.93 x 3.27 m) and needs a Floor_Third_01_Strip_2x6 through the wall depth; corners use
/// Wall_Simple_01_InvertCoin. Every light inside kit prefabs is a "Baked" light that renders in real time (with
/// shadows) while nothing is baked, so they are switched off here and the level is lit by a small set of
/// real-time lights instead (mobile / WebGL budget).
/// </summary>
public static class SciFiFacilityBuilder
{
    private const string Kit = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/";
    public const string ScenePath = "Assets/Scenes/SciFiFacility.unity";
    private const string SourceScenePath = "Assets/Scenes/Demo.unity";
    public const string BarrierPrefabPath = "Assets/Prefabs/Level/EnergyBarrier.prefab";
    public const string BarrierMaterialPath = "Assets/Level/Materials/EnergyBarrier.mat";
    private const string EnemyPrefabPath = "Assets/Prefabs/EnemyWalker.prefab";
    private const float IslandHeight = 3f; // room 7's raised island: out of jump reach (1.8 m) from the entry ledge and the first platform
    private const string ParticleMaterialPath = "Assets/VFX/VFX_Particle.mat";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee"; // LiberationSans SDF

    private enum Side { West, East, South, North }
    private enum Edge { Wall, Door, Open }

    private static StringBuilder report;
    private static readonly Dictionary<string, int> kitCounts = new Dictionary<string, int>();
    private static int kitLightsDisabled;

    // ---------------------------------------------------------------------------------------------
    // Menu items
    // ---------------------------------------------------------------------------------------------

    [MenuItem("Platformer3D/SciFi Facility/1. Build Barrier Prefab")]
    public static void BuildBarrierMenu() => Debug.Log(BuildBarrierPrefab());

    [MenuItem("Platformer3D/SciFi Facility/2. Build Scene (backs up and replaces the level)")]
    public static void BuildSceneMenu() => Debug.Log(BuildScene());

    // ---------------------------------------------------------------------------------------------
    // Energy barrier prefab
    // ---------------------------------------------------------------------------------------------

    public static string BuildBarrierPrefab()
    {
        var sb = new StringBuilder("SciFiFacilityBuilder.BuildBarrierPrefab\n");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BarrierPrefabPath) != null)
            return sb.Append($"  {BarrierPrefabPath} exists: skipped (delete it to rebuild)").ToString();

        var material = AssetDatabase.LoadAssetAtPath<Material>(BarrierMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Platformer/Energy Barrier")) { name = "EnergyBarrier" };
            AssetDatabase.CreateAsset(material, BarrierMaterialPath);
            sb.AppendLine($"  created {BarrierMaterialPath} (shader Platformer/Energy Barrier, default properties)");
        }

        var root = new GameObject("EnergyBarrier");
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 2f, 0f);
        box.size = new Vector3(5.6f, 4f, 0.5f);
        var barrier = root.AddComponent<EnergyBarrier>();

        var surface = GameObject.CreatePrimitive(PrimitiveType.Quad);
        surface.name = "Surface";
        surface.transform.SetParent(root.transform, false);
        surface.transform.localPosition = new Vector3(0f, 1.66f, 0f);
        surface.transform.localScale = new Vector3(5.0f, 3.32f, 1f);
        Object.DestroyImmediate(surface.GetComponent<Collider>());
        var surfaceRenderer = surface.GetComponent<MeshRenderer>();
        surfaceRenderer.sharedMaterial = material;
        surfaceRenderer.shadowCastingMode = ShadowCastingMode.Off;
        surfaceRenderer.receiveShadows = false;
        surfaceRenderer.lightProbeUsage = LightProbeUsage.Off;
        surfaceRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        var sparks = CreateSparks(root.transform);

        var glowGo = new GameObject("Glow");
        glowGo.transform.SetParent(root.transform, false);
        glowGo.transform.localPosition = new Vector3(0f, 2f, 0f);
        var glow = glowGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(0.35f, 0.8f, 1f);
        glow.range = 6f;
        glow.intensity = 1.4f;
        glow.shadows = LightShadows.None;
        glow.lightmapBakeType = LightmapBakeType.Realtime;

        var hum = root.AddComponent<AudioSource>();
        hum.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Kit + "Sounds/Machin_Loop.wav");
        hum.loop = true;
        hum.playOnAwake = false;
        hum.spatialBlend = 1f;
        hum.volume = 0.25f;
        hum.pitch = 1.6f;
        hum.rolloffMode = AudioRolloffMode.Linear;
        hum.minDistance = 1.5f;
        hum.maxDistance = 12f;

        var sfx = root.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 1f;
        sfx.volume = 0.9f;
        sfx.rolloffMode = AudioRolloffMode.Linear;
        sfx.minDistance = 3f;
        sfx.maxDistance = 30f;

        var door = AssetDatabase.LoadAssetAtPath<AudioClip>(Kit + "Sounds/Pneumatic-door.wav");
        var so = new SerializedObject(barrier);
        SetArray(so, "surfaces", new Object[] { surfaceRenderer });
        so.FindProperty("sparks").objectReferenceValue = sparks;
        so.FindProperty("glowLight").objectReferenceValue = glow;
        so.FindProperty("humSource").objectReferenceValue = hum;
        so.FindProperty("sfxSource").objectReferenceValue = sfx;
        so.FindProperty("raiseClip").objectReferenceValue = door;
        so.FindProperty("dissipateClip").objectReferenceValue = door;
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, BarrierPrefabPath);
        Object.DestroyImmediate(root);
        sb.AppendLine($"  built {BarrierPrefabPath}: BoxCollider 5.6 x 4 x 0.5 (centre y 2, solid); EnergyBarrier; Surface quad 5.0 x 3.32 " +
                      "(EnergyBarrier.mat, no shadows); Sparks particle system (VFX_Particle.mat, script-emitted); Glow point light " +
                      "(cyan, range 6, 1.4, no shadows); hum AudioSource (Machin_Loop, loop, 3D, vol 0.25, pitch 1.6, 1.5-12 m); " +
                      "sfx AudioSource (3D, 3-30 m); raise/dissipate clip Pneumatic-door");
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    private static ParticleSystem CreateSparks(Transform parent)
    {
        var go = new GameObject("Sparks");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        main.startSpeed = 0f;
        main.gravityModifier = -0.05f;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ParticleMaterialPath);
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    // ---------------------------------------------------------------------------------------------
    // Scene
    // ---------------------------------------------------------------------------------------------

    public static string BuildScene()
    {
        report = new StringBuilder("SciFiFacilityBuilder.BuildScene (laboratory layout: huge rooms, ceilings, lives + checkpoints)\n");
        kitCounts.Clear();
        kitLightsDisabled = 0;

        if (AssetDatabase.LoadAssetAtPath<GameObject>(BarrierPrefabPath) == null)
            return report.Append("  STOP: build the barrier prefab first.").ToString();
        if (EditorSceneManager.GetActiveScene().isDirty)
            return report.Append("  STOP: the open scene has unsaved changes.").ToString();

        // Start from a copy of Demo.unity (player, camera, input, HUD, menus, game flow). An existing facility scene
        // is backed up outside Assets/ and overwritten in place, so its GUID (build list entry) stays the same.
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            string backupDir = System.IO.Path.GetFullPath("Docs/backups");
            System.IO.Directory.CreateDirectory(backupDir);
            string backup = System.IO.Path.Combine(backupDir, $"SciFiFacility_{System.DateTime.Now:yyyyMMdd_HHmmss}.unity");
            EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single); // never overwrite the open scene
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
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        report.AppendLine("  kept from Demo: Player, PlayerInput, Main Camera, EventSystem, MobileControls, HUD, GameMenus, GameFlow, Global Volume, Directional Light");

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Terrain" || root.name == "ObstacleCourse" || root.name.StartsWith("EnemyWalker") || root.name == "LevelGoal"
                || root.name == "RespawnScreen")
            {
                report.AppendLine($"  removed Demo object '{root.name}'");
                Object.DestroyImmediate(root);
            }
        }
        foreach (var n in new[] { "HUD/Lives", "HUD/CheckpointNotice" })
        {
            var go = GameObject.Find(n);
            if (go != null) { Object.DestroyImmediate(go); report.AppendLine($"  removed Demo copy of '{n}' (rebuilt below)"); }
        }
        var flow = Object.FindAnyObjectByType<GameStateManager>();
        var oldLives = flow.GetComponent<PlayerLives>();
        if (oldLives != null) Object.DestroyImmediate(oldLives);
        var oldCheckpoints = flow.GetComponent<CheckpointManager>();
        if (oldCheckpoints != null) Object.DestroyImmediate(oldCheckpoints);

        report.Append(LivesCheckpointSetup.CreateArt());

        // ---- Hierarchy ----
        var environment = Group("Environment");
        var room1 = Group("Room1_MovementCamera", environment);
        var room2 = Group("Room2_JumpHover", environment);
        var room3 = Group("Room3_FirstEnemy", environment);
        var room4 = Group("Room4_Combo", environment);
        var room5 = Group("Room5_MoveAndFight", environment);
        var room6 = Group("Room6_LockedArena01", environment);
        var room7 = Group("Room7_TraversalCombat", environment);
        var room8 = Group("Room8_LockedArena02", environment);
        var exitArea = Group("FinalRoom_Escape", environment);
        var corridors = Group("Corridors", environment);
        var spawn = Group("PlayerSpawn");
        var enemies = Group("Enemies");
        var systems = Group("EncounterSystems");
        var barriers = Group("EnergyBarriers");
        var triggers = Group("LevelTriggers");
        var checkpointGroup = Group("RoomCheckpoints", triggers);
        var tutorialZones = Group("TutorialZones", triggers);
        var fallTriggers = Group("FallRecoveryTriggers", triggers);
        var hazards = Group("FallHazardMarkers", triggers);
        var lighting = Group("Lighting");
        var audio = Group("Audio");

        // ---- Rooms: a research laboratory. 6 m grid, rooms run north along x = 0, doorways in the middle cell,
        // 6 m connecting corridors. Two wall storeys (8 m) under a ceiling; room 7 has three (12 m). ----
        string[] corridorWalls = { "Wall_Simple_03_Long" };
        string[] plainUpper = { "Wall_Cube_01_Long" };
        string[] windowUpper = { "Wall_Cube_01_Long", "Porthole_01_Long" };
        System.Func<int, System.Func<Side, int, Edge>> doors = cx => (s, i) => (s == Side.South || s == Side.North) && i == cx / 2 ? Edge.Door : Edge.Wall;

        var rooms = new List<RoomSpec>
        {
            new RoomSpec(room1, "ZONE 1", -15f, 0f, 5, 4, 2, new[] { "Wall_Simple_01_Long", "Wall_Simple_02_Long" }, windowUpper),
            new RoomSpec(room2, "ZONE 2", -15f, 34f, 5, 6, 2, new[] { "Wall_Simple_04_Long", "Wall_Simple_02_Long" }, new[] { "Porthole_01_Long", "Wall_Cube_01_Long" }) { HasFloor = (i, j) => j == 0 || j == 5 },
            new RoomSpec(room3, "ZONE 3", -15f, 80f, 5, 4, 2, new[] { "Wall_Simple_01_Long", "Wall_Up_01_Long" }, plainUpper) { Centre = (i, j) => i == 2 && j == 2 },
            new RoomSpec(room4, "ZONE 4", -15f, 114f, 5, 4, 2, new[] { "Wall_Up_01_Long", "Wall_Simple_02_Long" }, windowUpper) { Centre = (i, j) => i == 2 && j == 2 },
            new RoomSpec(room5, "ZONE 5", -15f, 148f, 5, 6, 2, new[] { "Wall_Simple_04_Long", "Wall_Simple_01_Long" }, plainUpper) { HasFloor = (i, j) => j != 1 && j != 2 },
            new RoomSpec(room6, "ZONE 6", -15f, 194f, 5, 5, 2, new[] { "Wall_Simple_01_Long", "Wall_Up_01_Long", "Wall_Simple_02_Long" }, new[] { "Porthole_01_Long", "Wall_Cube_01_Long" }) { Centre = (i, j) => i == 2 && j == 2 },
            new RoomSpec(room7, "ZONE 7", -15f, 234f, 5, 7, 3, new[] { "Wall_Simple_04_Long", "Wall_Simple_02_Long" }, new[] { "Wall_Cube_01_Long", "Wall_Cube_01_Long", "Porthole_01_Long" }) { HasFloor = (i, j) => j == 0 || j == 6 },
            new RoomSpec(room8, "ZONE 8", -21f, 286f, 7, 6, 2, new[] { "Wall_Down_01_Long", "Wall_Simple_03_Long", "Wall_Up_01_Long" }, windowUpper) { Centre = (i, j) => i == 3 && (j == 2 || j == 3) },
        };
        foreach (var r in rooms)
            Room(r.Root, r.X0, r.Z0, r.Cx, r.Cz, 0f, r.Walls, doors(r.Cx), r.HasFloor, r.Centre, layers: r.Layers, upperWalls: r.Upper, ceiling: true);
        // Final room: north wall line is the escape gate (+ extra wall cells either side, built below).
        Room(exitArea, -15f, 332f, 5, 4, 0f, new[] { "Wall_Simple_04_Long", "Wall_Simple_02_Long" },
             (s, i) => s == Side.North ? Edge.Open : (s == Side.South && i == 2 ? Edge.Door : Edge.Wall), layers: 2, upperWalls: plainUpper, ceiling: true);
        float[] corridorZ = { 26f, 72f, 106f, 140f, 186f, 226f, 278f, 324f };
        for (int k = 0; k < corridorZ.Length; k++)
            Corridor(corridors, -3f, corridorZ[k], 1, corridorWalls, $"Corridor_{k + 1}", plainUpper);

        report.Append(LabFixes.CloseWallRecesses());

        // Pits (4 m deep) and room 7's raised island.
        Pit(room2, -15f, 40f, 5, 4);
        Pit(room5, -15f, 154f, 5, 2);
        Pit(room7, -15f, 240f, 5, 2, "PitA");
        Pit(room7, -15f, 264f, 5, 1, "PitB");
        Island(room7, -15f, 252f, 5, 2, IslandHeight);

        Place("Prefabs/Doors/Door_Vert_01", room1, new Vector3(3f, 0f, 0f), 270f, "EntranceDoor_Sealed");
        report.AppendLine("  EntranceDoor_Sealed (Door_Vert_01, closed) in room 1's south doorway");

        // ---- Platforms (Stairway_Plateform_00 scaled, top at the given y, on Beam_04 supports from y -4) ----
        // Player reach: jump 1.8 m high; walking jump ~2.6 m, sprint jump ~5 m, hover 6 m or more.
        Platform(room2, "R2_Platform_1", new Vector3(0f, 0.5f, 42.5f));
        Platform(room2, "R2_Platform_2", new Vector3(5f, 1.0f, 46.5f));
        Platform(room2, "R2_Platform_3_High", new Vector3(10f, 1.6f, 51f));
        Platform(room2, "R2_Platform_4_High", new Vector3(4.5f, 2.2f, 55f));
        Platform(room2, "R2_Platform_5_HoverGap", new Vector3(-3.5f, 2.2f, 56f));
        Platform(room2, "R2_Platform_6", new Vector3(-6f, 1.2f, 61f));
        report.AppendLine("  room 2 platforms (4 x 4): (0,0.5,42.5) (5,1.0,46.5) (10,1.6,51) (4.5,2.2,55) | 4 m level hover gap | (-3.5,2.2,56) (-6,1.2,61) -> exit ledge (z 64) 1 m gap, 1.2 m drop");
        Platform(room5, "R5_Stepping_1", new Vector3(0f, 0.5f, 157f));
        Platform(room5, "R5_Stepping_2", new Vector3(0f, 0.8f, 163f));
        Platform(room5, "R5_RaisedBlock_W", new Vector3(-9f, 1.0f, 172f));
        Platform(room5, "R5_RaisedBlock_E", new Vector3(9f, 1.5f, 178f));
        report.AppendLine("  room 5: stepping platforms (0,0.5,157) and (0,0.8,163) across the 12 m pit (1 m, 2 m, 1 m gaps); raised blocks W (-9,1.0,172), E (9,1.5,178)");
        Platform(room7, "R7_Platform_1", new Vector3(-6f, 1.0f, 242.5f));
        Platform(room7, "R7_Platform_2_High", new Vector3(0f, 2.0f, 245f));
        Platform(room7, "R7_Platform_3_High", new Vector3(6f, 3.0f, 248.5f));
        Platform(room7, "R7_Island_Block", new Vector3(-3f, IslandHeight + 1.2f, 257f));
        report.AppendLine($"  room 7: P1 (-6,1.0,242.5), P2 (0,2.0,245), P3 (6,3.0,248.5) rising in 2 m gaps; island top y {IslandHeight} (z 252..264) with a block (-3,{IslandHeight + 1.2f},257); island -> exit ledge: 6 m gap, {IslandHeight} m drop (hover)");
        Platform(room8, "R8_Platform_W", new Vector3(-13f, 1.2f, 297f));
        Platform(room8, "R8_Platform_E", new Vector3(13f, 1.2f, 303f));
        report.Append(LabFixes.SolidPipes());
        report.Append(LabFixes.SolidPlatforms()); // no walkers underneath the ones that stand on a floor

        // ---- Laboratory dressing: supports, ceiling trusses and light fixtures, wall lamps, pipes, equipment ----
        foreach (var r in rooms) Dress(r.Root, r.X0, r.Z0, r.Cx, r.Cz, 4f * r.Layers, r.HasFloor);
        Dress(exitArea, -15f, 332f, 5, 4, 8f, null);
        WallProp(room1, "Walls/Wall_Table_01", Side.West, -15f, 0f, 5, 4, 1);
        WallProp(room1, "Walls/Wall_Table_01", Side.West, -15f, 0f, 5, 4, 2);
        WallProp(room1, "Walls/Wall_Bed_01", Side.East, -15f, 0f, 5, 4, 1);
        WallProp(room1, "Walls/Wall_Bed_01", Side.East, -15f, 0f, 5, 4, 2);
        WallProp(room1, "Walls/Wall_Gear_01_Half", Side.West, -15f, 0f, 5, 4, 3);
        Crate(room1, "Crate_A", new Vector3(-12f, 0f, 21f), 0f);
        Crate(room1, "Crate_B", new Vector3(-10.8f, 0f, 21.4f), 15f);
        Crate(room1, "Crate_C", new Vector3(12f, 0f, 3f), 0f);
        Fan(room1, new Vector3(0f, 8f, 12f));
        WallProp(room2, "Walls/Wall_Table_01", Side.West, -15f, 34f, 5, 6, 0);
        WallProp(room2, "Walls/Wall_Gear_02_Half", Side.East, -15f, 34f, 5, 6, 5);
        Crate(room2, "Crate_Ledge", new Vector3(12f, 0f, 67f), 0f);
        WallProp(room3, "Walls/Wall_Table_01", Side.West, -15f, 80f, 5, 4, 1);
        WallProp(room3, "Walls/Wall_Gear_03_Half", Side.East, -15f, 80f, 5, 4, 2);
        Crate(room3, "Crate_Corner", new Vector3(12.5f, 0f, 101f), 0f);
        WallProp(room4, "Walls/Wall_Bed_01", Side.West, -15f, 114f, 5, 4, 1);
        WallProp(room4, "Walls/Wall_Table_01", Side.East, -15f, 114f, 5, 4, 2);
        Crate(room4, "Crate_Corner", new Vector3(-12.5f, 0f, 135f), 0f);
        WallProp(room5, "Walls/Wall_Table_01", Side.West, -15f, 148f, 5, 6, 4);
        WallProp(room5, "Walls/Wall_Gear_01_Half", Side.East, -15f, 148f, 5, 6, 3);
        Crate(room6, "Crate_Cover_W", new Vector3(-9f, 0f, 204f), 0f);
        Crate(room6, "Crate_Cover_E", new Vector3(9f, 0f, 209f), 90f);
        Pillar(room6, "Pillar_W", new Vector3(-5f, 0f, 208f));
        Pillar(room6, "Pillar_E", new Vector3(5f, 0f, 208f));
        WallProp(room6, "Walls/Wall_Table_01", Side.West, -15f, 194f, 5, 5, 3);
        WallProp(room6, "Walls/Wall_Gear_02_Half", Side.East, -15f, 194f, 5, 5, 1);
        Fan(room6, new Vector3(0f, 8f, 209f));
        WallProp(room7, "Walls/Wall_Gear_01_Half", Side.West, -15f, 234f, 5, 7, 0);
        Pillar(room8, "Pillar_SW", new Vector3(-7f, 0f, 306f));
        Pillar(room8, "Pillar_SE", new Vector3(7f, 0f, 306f));
        Pillar(room8, "Pillar_NW", new Vector3(-7f, 0f, 314f));
        Pillar(room8, "Pillar_NE", new Vector3(7f, 0f, 314f));
        Crate(room8, "Crate_Cover_SW", new Vector3(-16f, 0f, 291f), 0f);
        Crate(room8, "Crate_Cover_SE", new Vector3(16f, 0f, 293f), 0f);
        WallProp(room8, "Walls/Wall_Table_01", Side.West, -21f, 286f, 7, 6, 4);
        WallProp(room8, "Walls/Wall_Gear_03_Half", Side.East, -21f, 286f, 7, 6, 2);
        WallProp(exitArea, "Walls/Wall_Table_01", Side.West, -15f, 332f, 5, 4, 1);
        WallProp(exitArea, "Walls/Wall_Bed_01", Side.East, -15f, 332f, 5, 4, 1);
        report.AppendLine("  equipment: lab benches (Wall_Table_01), beds (Wall_Bed_01), machinery (Wall_Gear_01/02/03_Half) in wall cells; crates; two-storey pillars (rooms 6, 8); ceiling fans (Airing_01) in rooms 1 and 6");

        // ---- Floor markings ----
        var readNorth = Quaternion.LookRotation(Vector3.right, Vector3.forward);
        var arrowNorth = Quaternion.LookRotation(Vector3.forward, Vector3.left);
        for (int n = 0; n < rooms.Count; n++)
        {
            float z = rooms[n].Z0 + (n == 0 ? 8f : 4.5f);
            Decal(rooms[n].Root, "Word_Zone", new Vector3(-0.9f, 0.02f, z), readNorth, 0.22f);
            Decal(rooms[n].Root, "Num_" + (n + 1), new Vector3(2.9f, 0.02f, z), readNorth, 0.22f);
        }
        foreach (float z in corridorZ) Decal(corridors, "Symb_Arrow", new Vector3(0f, 0.02f, z + 3f), arrowNorth, 0.4f);
        Decal(room1, "Symb_Arrow", new Vector3(0f, 0.02f, 20f), arrowNorth, 0.4f);
        Decal(room2, "Sign_Caution_01", new Vector3(-8f, 0.02f, 39.2f), readNorth, 0.3f);
        Decal(room5, "Sign_Caution_01", new Vector3(-8f, 0.02f, 153.2f), readNorth, 0.3f);
        Decal(room7, "Sign_Caution_01", new Vector3(8f, 0.02f, 239.2f), readNorth, 0.3f);
        Decal(exitArea, "Word_Exit", new Vector3(0f, 0.02f, 338f), readNorth, 0.25f);

        // ---- Player spawn ----
        spawn.position = new Vector3(0f, 0f, 4f);
        var player = Object.FindAnyObjectByType<PlayerController>();
        player.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 4f), Quaternion.identity);
        var cam = Object.FindAnyObjectByType<ThirdPersonCamera>();
        if (cam != null) cam.transform.SetPositionAndRotation(new Vector3(0f, 2.45f, -0.3f), Quaternion.Euler(14f, 0f, 0f));

        // ---- Barriers: rooms 3, 4, 5, 7 lock their exit; the arenas (6, 8) also seal the way back ----
        var barrierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrierPrefabPath);
        var b3Exit = Barrier(barrierPrefab, barriers, "Barrier_Room3_Exit", new Vector3(0f, 0f, 104.6f), true);
        var b4Exit = Barrier(barrierPrefab, barriers, "Barrier_Room4_Exit", new Vector3(0f, 0f, 138.6f), true);
        var b5Exit = Barrier(barrierPrefab, barriers, "Barrier_Room5_Exit", new Vector3(0f, 0f, 184.6f), true);
        var b6Entry = Barrier(barrierPrefab, barriers, "Barrier_Room6_Entry", new Vector3(0f, 0f, 193.4f), false);
        var b6Exit = Barrier(barrierPrefab, barriers, "Barrier_Room6_Exit", new Vector3(0f, 0f, 224.6f), true);
        var b7Exit = Barrier(barrierPrefab, barriers, "Barrier_Room7_Exit", new Vector3(0f, 0f, 276.6f), true);
        var b8Entry = Barrier(barrierPrefab, barriers, "Barrier_Room8_Entry", new Vector3(0f, 0f, 285.4f), false);
        var b8Exit = Barrier(barrierPrefab, barriers, "Barrier_Room8_Exit", new Vector3(0f, 0f, 322.6f), true);

        // ---- Enemies (dormant until their encounter starts) ----
        var enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
        float iy = IslandHeight + 0.05f;
        var e3 = new List<EnemyHealth> { Enemy(enemyPrefab, Group("Room3", enemies), "Walker_3", new Vector3(0f, 0f, 98f), 180f, 40f, 1.8f, 1f) };
        var g4 = Group("Room4", enemies);
        var e4 = new List<EnemyHealth>
        {
            Enemy(enemyPrefab, g4, "Walker_4A", new Vector3(-5f, 0f, 130f), 180f, 70f, 1.8f, 1f),
            Enemy(enemyPrefab, g4, "Walker_4B", new Vector3(5f, 0f, 131f), 180f, 70f, 1.8f, 1f),
        };
        var g5 = Group("Room5", enemies);
        var e5 = new List<EnemyHealth>
        {
            Enemy(enemyPrefab, g5, "Walker_5A_OnBlockW", new Vector3(-9f, 1.05f, 172f), 160f, 60f, 2.0f, 1f),
            Enemy(enemyPrefab, g5, "Walker_5B_Floor", new Vector3(0f, 0f, 177f), 180f, 60f, 2.0f, 1f),
            Enemy(enemyPrefab, g5, "Walker_5C_OnBlockE", new Vector3(9f, 1.55f, 178f), 200f, 60f, 2.0f, 1f),
        };
        var g6 = Group("Room6", enemies);
        var e6 = new List<EnemyHealth>
        {
            Enemy(enemyPrefab, g6, "Walker_6A", new Vector3(-7f, 0f, 216f), 180f, 60f, 1.9f, 1f),
            Enemy(enemyPrefab, g6, "Walker_6B", new Vector3(7f, 0f, 216f), 180f, 60f, 1.9f, 1f),
            Enemy(enemyPrefab, g6, "Walker_6C", new Vector3(0f, 0f, 220f), 180f, 60f, 1.9f, 1f),
        };
        var g7 = Group("Room7", enemies);
        var e7 = new List<EnemyHealth>
        {
            Enemy(enemyPrefab, g7, "Walker_7A_IslandW", new Vector3(-9f, iy, 259f), 160f, 60f, 2.0f, 1f),
            Enemy(enemyPrefab, g7, "Walker_7B_IslandE", new Vector3(9f, iy, 259f), 200f, 60f, 2.0f, 1f),
            Enemy(enemyPrefab, g7, "Walker_7C_IslandBack", new Vector3(0f, iy, 262f), 180f, 60f, 2.0f, 1f),
            Enemy(enemyPrefab, g7, "Walker_7D_OnBlock", new Vector3(-3f, IslandHeight + 1.25f, 257f), 180f, 60f, 2.0f, 1f),
        };
        var g8 = Group("Room8", enemies);
        var e8 = new List<EnemyHealth>
        {
            Enemy(enemyPrefab, g8, "Walker_8A_OnPlatformW", new Vector3(-13f, 1.25f, 297f), 120f, 60f, 2.3f, 1f),
            Enemy(enemyPrefab, g8, "Walker_8B", new Vector3(15f, 0f, 314f), 210f, 60f, 2.3f, 1f),
            Enemy(enemyPrefab, g8, "Walker_8C_Heavy", new Vector3(-8f, 0f, 318f), 160f, 110f, 1.6f, 1.25f),
            Enemy(enemyPrefab, g8, "Walker_8D_Heavy", new Vector3(6f, 0f, 319f), 200f, 110f, 1.6f, 1.25f),
        };

        // ---- Encounters ----
        var enc3 = Encounter(systems, "Encounter03_FirstEnemy", "TEST CHAMBER 1", e3, new[] { b3Exit }, "DEFEAT THE WALKER");
        var enc4 = Encounter(systems, "Encounter04_Combo", "TEST CHAMBER 2", e4, new[] { b4Exit }, "CHAIN YOUR ATTACKS");
        var enc5 = Encounter(systems, "Encounter05_MoveAndFight", "TEST CHAMBER 3", e5, new[] { b5Exit }, "CLEAR THE CHAMBER");
        var enc6 = Encounter(systems, "Encounter06_LockedArena01", "CONTAINMENT AREA 01", e6, new[] { b6Entry, b6Exit }, null);
        var enc7 = Encounter(systems, "Encounter07_TraversalCombat", "ASSEMBLY SHAFT", e7, new[] { b7Exit }, "CLEAR THE PLATFORM");
        var enc8 = Encounter(systems, "Encounter08_LockedArena02", "CONTAINMENT AREA 02", e8, new[] { b8Entry, b8Exit }, null);
        Trigger(systems, "EncounterTrigger03", enc3, new Vector3(0f, 2.5f, 94f), new Vector3(29.5f, 5f, 18f));
        Trigger(systems, "EncounterTrigger04", enc4, new Vector3(0f, 2.5f, 128f), new Vector3(29.5f, 5f, 18f));
        Trigger(systems, "EncounterTrigger05", enc5, new Vector3(0f, 2.5f, 175.5f), new Vector3(29.5f, 5f, 17f));
        Trigger(systems, "EncounterTrigger06", enc6, new Vector3(0f, 2.5f, 211f), new Vector3(29.5f, 5f, 24f));
        Trigger(systems, "EncounterTrigger07", enc7, new Vector3(0f, IslandHeight + 1.5f, 258.25f), new Vector3(29.5f, 3f, 11.5f));
        Trigger(systems, "EncounterTrigger08", enc8, new Vector3(0f, 2.5f, 306.5f), new Vector3(41.5f, 5f, 31f));
        var allEncounters = new[] { enc3, enc4, enc5, enc6, enc7, enc8 };

        // ---- Room checkpoints: every room; respawn at its entrance; its own encounters reset on respawn ----
        var roomEncounters = new[] { new EncounterController[0], new EncounterController[0], new[] { enc3 }, new[] { enc4 }, new[] { enc5 }, new[] { enc6 }, new[] { enc7 }, new[] { enc8 } };
        for (int n = 0; n < rooms.Count; n++)
        {
            var r = rooms[n];
            float x1 = r.X0 + 6f * r.Cx, z1 = r.Z0 + 6f * r.Cz, h = 4f * r.Layers;
            var spawnPos = n == 0 ? new Vector3(0f, 0.05f, 4f) : new Vector3(0f, 0.05f, r.Z0 + 3f);
            var cp = LivesCheckpointSetup.Checkpoint(checkpointGroup, n + 1, r.Name, new Vector3(0f, (h - 4.5f) / 2f, (r.Z0 + 1f + z1 - 0.5f) / 2f),
                                                     new Vector3(x1 - r.X0 - 1f, h + 4.5f, z1 - 0.5f - (r.Z0 + 1f)), spawnPos, roomEncounters[n]);
            report.AppendLine($"  checkpoint {cp.name}: room box x {r.X0 + 0.5f}..{x1 - 0.5f}, z {r.Z0 + 1f}..{z1 - 0.5f}, y -4.5..{h}; spawn {spawnPos} facing north; encounters [{string.Join(", ", roomEncounters[n].Select(e => e.name))}]");
        }
        var cpExit = LivesCheckpointSetup.Checkpoint(checkpointGroup, 9, "EXIT", new Vector3(0f, 1.75f, 344.25f), new Vector3(29f, 12.5f, 22.5f),
                                                     new Vector3(0f, 0.05f, 335f), new EncounterController[0]);
        report.AppendLine($"  checkpoint {cpExit.name}: final room z 333..355.5; spawn (0,0.05,335)");

        // ---- Fall hazards: pits return the player to the ledge they left, minus 10% of max health (never lethal) ----
        FallZone(fallTriggers, "Room2_Pit", new Vector3(0f, -2.6f, 52f), new Vector3(30f, 2.2f, 24f), Respawn(fallTriggers, "Room2_Respawn", new Vector3(0f, 0.05f, 37f)), 10f);
        FallZone(fallTriggers, "Room5_Pit", new Vector3(0f, -2.6f, 160f), new Vector3(30f, 2.2f, 12f), Respawn(fallTriggers, "Room5_Respawn", new Vector3(0f, 0.05f, 151f)), 10f);
        FallZone(fallTriggers, "Room7_PitA", new Vector3(0f, -2.6f, 246f), new Vector3(30f, 2.2f, 12f), Respawn(fallTriggers, "Room7_RespawnEntry", new Vector3(0f, 0.05f, 237f)), 10f);
        FallZone(fallTriggers, "Room7_PitB", new Vector3(0f, -2.6f, 267f), new Vector3(30f, 2.2f, 6f), Respawn(fallTriggers, "Room7_RespawnIsland", new Vector3(0f, IslandHeight + 0.05f, 254f)), 10f);
        FallZone(fallTriggers, "WorldSafetyNet", new Vector3(0f, -25f, 180f), new Vector3(200f, 10f, 420f), spawn, 0f);
        report.Append(LabFixes.SafetyNetToCheckpoint());
        var skulls = new (string pit, Vector3 p)[]
        {
            ("Room2", new Vector3(-10f, -1.3f, 45f)), ("Room2", new Vector3(12f, -1.3f, 44f)), ("Room2", new Vector3(0f, -1.3f, 51f)),
            ("Room2", new Vector3(-11f, -1.3f, 57f)), ("Room2", new Vector3(11f, -1.3f, 60f)),
            ("Room5", new Vector3(-10f, -1.3f, 160f)), ("Room5", new Vector3(10f, -1.3f, 160f)), ("Room5", new Vector3(-5f, -1.5f, 165f)),
            ("Room7A", new Vector3(-11f, -1.3f, 247f)), ("Room7A", new Vector3(11f, -1.3f, 243f)), ("Room7A", new Vector3(3f, -1.5f, 251f)),
            ("Room7B", new Vector3(-9f, -1.3f, 267f)), ("Room7B", new Vector3(0f, -1.3f, 267f)), ("Room7B", new Vector3(9f, -1.3f, 267f)),
        };
        for (int k = 0; k < skulls.Length; k++) LivesCheckpointSetup.Skull(hazards, $"HazardSkull_{skulls[k].pit}_{k + 1}", skulls[k].p, 2.4f);
        report.AppendLine($"  fall hazard markers: {skulls.Length} red skulls (2.4 m, HazardSkull.mat, HazardMarker: faces the camera, bobs, pulses) floating 1.3-1.5 m below floor level in the pits of rooms 2 (5), 5 (3), 7 (3 + 3)");

        // ---- Tutorial rooms ----
        var zone1 = Zone(tutorialZones, "Zone_Room1_MovementCamera", new Vector3(0f, 2f, 12f), new Vector3(30f, 4f, 24f));
        var zone2 = Zone(tutorialZones, "Zone_Room2_JumpHover", new Vector3(0f, 2f, 37f), new Vector3(30f, 4f, 6f));
        var zone3 = Zone(tutorialZones, "Zone_Room3_FirstEnemy", new Vector3(0f, 2f, 92f), new Vector3(30f, 4f, 24f));
        var zone4 = Zone(tutorialZones, "Zone_Room4_Combo", new Vector3(0f, 2f, 126f), new Vector3(30f, 4f, 24f));

        // ---- UI: objective banner, lives HUD, respawn screen ----
        var objective = ObjectiveBanner(allEncounters);
        report.Append(LivesCheckpointSetup.InstallLives());

        // ---- Escape ending: built for an exit room ending at z 160, moved to this one (north edge z 356) ----
        var game = Object.FindAnyObjectByType<GameStateManager>();
        var gso = new SerializedObject(game);
        gso.FindProperty("nextLevelScene").stringValue = ""; // the copied Demo points at this level: last level, no Next
        gso.ApplyModifiedPropertiesWithoutUndo();
        report.Append(SciFiFacilityAdditions.BuildEscapeGate(exitArea, lighting, game, allEncounters, objective, placeCorners: false, zShift: 196f));
        // The gate fills x -9..9 of the 30 m north wall: wall cells either side, a second storey across, corners.
        Place("Prefabs/Walls/Wall_Simple_02_Long", exitArea, new Vector3(-15f, 0f, 356f), 90f, "GateSideWall_W");
        Place("Prefabs/Walls/Wall_Simple_02_Long", exitArea, new Vector3(9f, 0f, 356f), 90f, "GateSideWall_E");
        for (int i = 0; i < 5; i++) Place("Prefabs/Walls/Wall_Cube_01_Long", exitArea, new Vector3(-15f + 6f * i, 4f, 356f), 90f, "GateUpperWall_" + (i + 1));
        foreach (float y in new[] { 0f, 4f })
        {
            Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", exitArea, new Vector3(-17f, y, 356f), 90f);
            Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", exitArea, new Vector3(15f, y, 358f), 180f);
        }
        report.AppendLine("  escape gate line z 356: Wall_Simple_02_Long at x -15..-9 and 9..15, Wall_Cube_01_Long second storey x -15..15 (y 4..8), InvertCoin corners at both storeys");

        // ---- Lighting, environment, audio ----
        Lights(lighting);
        Environment();
        Ambience(audio);
        int statics = MarkStatic(environment);
        report.AppendLine($"  static batching: {statics} environment objects marked Batching Static (ceiling fans excluded: animated)");

        // ---- Tutorial, results text, player audio, combo timing (see SciFiFacilityAdditions) ----
        report.Append(SciFiFacilityAdditions.ConfigureAudioImport());
        report.Append(SciFiFacilityAdditions.ConfigureBarrierPrefabAudio());
        report.Append(SciFiFacilityAdditions.ConfigureEnemyPrefabAudio());
        report.Append(SciFiFacilityAdditions.ConfigureComboAnimator());
        report.Append(SciFiFacilityAdditions.AddVictorySubtitleToMenus());
        report.Append(LivesCheckpointSetup.UpdateGameOverPrefab());
        report.Append(SciFiFacilityAdditions.SetEscapeTexts());
        report.Append(SciFiFacilityAdditions.InstallTutorial(zone1, zone2, zone3, zone4));
        report.Append(SciFiFacilityAdditions.InstallPlayerAudio());
        report.Append(SciFiFacilityAdditions.ApplyComboTiming());

        // ---- Save ----
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AddToBuildSettings();

        report.AppendLine("  kit prefab instances: " + string.Join(", ", kitCounts.OrderBy(k => k.Key).Select(k => $"{k.Key} x{k.Value}")));
        report.AppendLine($"  kit lights switched off: {kitLightsDisabled}");
        report.AppendLine($"  saved={saved}");
        return report.ToString();
    }

    private class RoomSpec
    {
        public Transform Root; public string Name; public float X0, Z0; public int Cx, Cz, Layers;
        public string[] Walls, Upper;
        public System.Func<int, int, bool> HasFloor, Centre;
        public RoomSpec(Transform root, string name, float x0, float z0, int cx, int cz, int layers, string[] walls, string[] upper)
        {
            Root = root; Name = name; X0 = x0; Z0 = z0; Cx = cx; Cz = cz; Layers = layers; Walls = walls; Upper = upper;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Building blocks
    // ---------------------------------------------------------------------------------------------

    private static Transform Group(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        return go.transform;
    }

    /// <summary>Instantiates a kit prefab, switches off its baked-only lights and counts it for the report.</summary>
    private static GameObject Place(string kitPath, Transform parent, Vector3 position, float yaw, string name = null, Vector3? scale = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + kitPath + ".prefab");
        if (prefab == null)
        {
            report.AppendLine($"  WARNING: kit prefab missing: {kitPath}");
            return new GameObject(name ?? kitPath);
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        if (scale.HasValue) go.transform.localScale = scale.Value;
        if (name != null) go.name = name;
        foreach (var l in go.GetComponentsInChildren<Light>(true))
        {
            if (!l.enabled) continue;
            l.enabled = false;
            kitLightsDisabled++;
        }
        string key = System.IO.Path.GetFileName(kitPath);
        kitCounts[key] = kitCounts.TryGetValue(key, out int n) ? n + 1 : 1;
        return go;
    }

    /// <summary>
    /// A rectangular room of cx x cz 6 m cells with its floor min corner at (x0, z0). Walls sit outside the floor;
    /// `layers` storeys of 4 m (upper storeys from `upperWalls`, also above doorways); optional ceiling on top.
    /// edge(side, cellIndex) chooses wall, doorway (with floor strip) or nothing for each wall cell.
    /// </summary>
    private static void Room(Transform parent, float x0, float z0, int cx, int cz, float y, string[] walls,
                             System.Func<Side, int, Edge> edge, System.Func<int, int, bool> hasFloor = null,
                             System.Func<int, int, bool> centerFloor = null, string label = null,
                             int layers = 1, string[] upperWalls = null, bool ceiling = false)
    {
        var root = label != null ? Group(label, parent) : parent;
        float x1 = x0 + 6f * cx, z1 = z0 + 6f * cz;
        int variant = 0, upperVariant = 0;
        string NextWall() => walls[variant++ % walls.Length];
        string NextUpper() => upperWalls[upperVariant++ % upperWalls.Length];

        for (int i = 0; i < cx; i++)
            for (int j = 0; j < cz; j++)
            {
                if (hasFloor != null && !hasFloor(i, j)) continue;
                bool corner = (i == 0 || i == cx - 1) && (j == 0 || j == cz - 1) && cx > 1 && cz > 1;
                if (corner)
                {
                    // Rounded corner tiles matching the InvertCoin corner walls (rotations from the kit's example room).
                    if (i == 0 && j == 0) Place("Prefabs/Floors/Floor_Angle_01_6x6", root, new Vector3(x0, y, z0), 90f);
                    else if (i == 0) Place("Prefabs/Floors/Floor_Angle_01_6x6", root, new Vector3(x0, y, z1), 180f);
                    else if (j == 0) Place("Prefabs/Floors/Floor_Angle_01_6x6", root, new Vector3(x1, y, z0), 0f);
                    else Place("Prefabs/Floors/Floor_Angle_01_6x6", root, new Vector3(x1, y, z1), 270f);
                    continue;
                }
                bool special = centerFloor != null && centerFloor(i, j);
                Place(special ? "Prefabs/Floors/Floor_Squared_02_6x6" : "Prefabs/Floors/Floor_Squared_01_6x6", root,
                      new Vector3(x0 + 6f * i + 6f, y, z0 + 6f * j), 0f);
            }

        for (int layer = 0; layer < layers; layer++)
        {
            float ly = y + 4f * layer;
            System.Func<string> pick = layer == 0 ? (System.Func<string>)NextWall : NextUpper;
            for (int j = 0; j < cz; j++)
            {
                WallCell(root, edge(Side.West, j), layer, new Vector3(x0, ly, z0 + 6f * j), 0f, new Vector3(x0, y, z0 + 6f * j), 0f, pick);
                WallCell(root, edge(Side.East, j), layer, new Vector3(x1, ly, z0 + 6f * (j + 1)), 180f, new Vector3(x1 + 2f, y, z0 + 6f * j), 0f, pick);
            }
            for (int i = 0; i < cx; i++)
            {
                WallCell(root, edge(Side.South, i), layer, new Vector3(x0 + 6f * (i + 1), ly, z0), 270f, new Vector3(x0 + 6f * i, y, z0 - 2f), 90f, pick);
                WallCell(root, edge(Side.North, i), layer, new Vector3(x0 + 6f * i, ly, z1), 90f, new Vector3(x0 + 6f * i, y, z1), 90f, pick);
            }
            // Corner pieces only where both meeting sides are built.
            bool Built(Side s, int idx) => edge(s, idx) != Edge.Open;
            if (Built(Side.West, 0) && Built(Side.South, 0)) Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", root, new Vector3(x0, ly, z0 - 2f), 0f);
            if (Built(Side.West, cz - 1) && Built(Side.North, 0)) Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", root, new Vector3(x0 - 2f, ly, z1), 90f);
            if (Built(Side.East, cz - 1) && Built(Side.North, cx - 1)) Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", root, new Vector3(x1, ly, z1 + 2f), 180f);
            if (Built(Side.East, 0) && Built(Side.South, cx - 1)) Place("Prefabs/Walls/Wall_Simple_01_InvertCoin", root, new Vector3(x1 + 2f, ly, z0), 270f);
        }
        if (ceiling) Ceiling(root, x0, z0, cx, cz, y + 4f * layers);

        report.AppendLine($"  room {(label ?? root.name)}: floor x {x0}..{x1}, z {z0}..{z1}, y {y}{(layers > 1 ? $", {layers} storeys ({4 * layers} m)" : "")}{(ceiling ? ", ceiling" : "")}");
    }

    private static void WallCell(Transform root, Edge e, int layer, Vector3 wallPos, float wallYaw, Vector3 stripPos, float stripYaw, System.Func<string> nextWall)
    {
        if (e == Edge.Open) return;
        if (e == Edge.Door && layer == 0)
        {
            Place("Prefabs/Walls/Wall_Simple_05_Long", root, wallPos, wallYaw);
            Place("Prefabs/Floors/Floor_Third_01_Strip_2x6", root, stripPos, stripYaw);
            return;
        }
        Place("Prefabs/Walls/" + nextWall(), root, wallPos, wallYaw);
    }

    /// <summary>Ceiling tiles (Roof_Squared_01, seen from below) over the floor area, plus one thin box collider for the camera.</summary>
    private static void Ceiling(Transform root, float x0, float z0, int cx, int cz, float h)
    {
        var ceiling = Group("Ceiling", root);
        for (int i = 0; i < cx; i++)
            for (int j = 0; j < cz; j++)
                Place("Prefabs/Roofs/Roof_Squared_01_6x6", ceiling, new Vector3(x0 + 6f * i + 6f, h, z0 + 6f * j), 0f);
        var col = new GameObject("CeilingCollider");
        col.transform.SetParent(ceiling, false);
        col.transform.position = new Vector3(x0 + 3f * cx, h + 0.25f, z0 + 3f * cz);
        col.AddComponent<BoxCollider>().size = new Vector3(6f * cx, 0.5f, 6f * cz);
    }

    /// <summary>One-cell-wide corridor (6 m) running north from (x0, z0): floor, two-storey side walls, ceiling, open ends.</summary>
    private static void Corridor(Transform parent, float x0, float z0, int cells, string[] walls, string label, string[] upper)
    {
        Room(parent, x0, z0, 1, cells, 0f, walls, (s, i) => s == Side.West || s == Side.East ? Edge.Wall : Edge.Open,
             label: label, layers: 2, upperWalls: upper, ceiling: true);
    }

    /// <summary>A 4 m deep pit, cx cells wide and `rows` cells long from (x0, z0): grate floor at y -4, solid faces on all sides.</summary>
    private static void Pit(Transform parent, float x0, float z0, int cx, int rows, string label = "Pit")
    {
        Room(parent, x0, z0, cx, rows, -4.02f, new[] { "Wall_Cube_01_Long" }, (s, i) => Edge.Wall, hasFloor: (i, j) => false, label: label);
        var pit = parent.Find(label);
        for (int i = 0; i < cx; i++)
            for (int j = 0; j < rows; j++)
                Place("Prefabs/Floors/Floor_Squared_02_6x6", pit, new Vector3(x0 + 6f * i + 6f, -4f, z0 + 6f * j), 0f);
    }

    /// <summary>Raised island `rows` cells deep across the room at the given height, with solid faces under its south and north edges.</summary>
    private static void Island(Transform parent, float x0, float z0, int cells, int rows, float height)
    {
        var island = Group("Island", parent);
        var faceScale = new Vector3(1f, height / 4f, 1f);
        float z1 = z0 + 6f * rows;
        for (int i = 0; i < cells; i++)
        {
            for (int j = 0; j < rows; j++)
                Place("Prefabs/Floors/Floor_Squared_01_6x6", island, new Vector3(x0 + 6f * i + 6f, height, z0 + 6f * j), 0f);
            Place("Prefabs/Walls/Wall_Cube_01_Long", island, new Vector3(x0 + 6f * i, -0.02f, z0), 90f, "Face_S", faceScale);
            Place("Prefabs/Walls/Wall_Cube_01_Long", island, new Vector3(x0 + 6f * (i + 1), -0.02f, z1), 270f, "Face_N", faceScale);
        }
        report.AppendLine($"  island: floor x {x0}..{x0 + 6f * cells}, z {z0}..{z1}, y {height}; faces Wall_Cube_01_Long scaled y {faceScale.y:0.###} from y -0.02");
    }

    /// <summary>Platform of size x size m (Stairway_Plateform_00 scaled), top at center.y, on two Beam_04 supports from y -4.</summary>
    private static void Platform(Transform parent, string name, Vector3 center, float size = 4f)
    {
        float scale = size / 6f;
        var p = Place("Prefabs/Stairways/Stairway_Plateform_00", parent, center - new Vector3(size / 2f, 0f, size / 2f), 0f, name, new Vector3(scale, 1f, scale));
        float h = center.y + 4f;
        float o = size * 0.4f;
        Place("Prefabs/Stuff/Beam_04", p.transform.parent, new Vector3(center.x - o, -4f, center.z - o), 0f, name + "_Support_A", new Vector3(1f, h / 4f, 1f));
        Place("Prefabs/Stuff/Beam_04", p.transform.parent, new Vector3(center.x + o, -4f, center.z + o), 0f, name + "_Support_B", new Vector3(1f, h / 4f, 1f));
    }

    /// <summary>
    /// Laboratory dressing for a room of height h: floor-to-ceiling support columns where wall cells meet, ceiling
    /// trusses every 12 m, hanging ceiling light fixtures in two rows, wall lamps and vertical service pipes on the
    /// side walls (only along rows that have floor, so nothing hangs over a pit).
    /// </summary>
    private static void Dress(Transform root, float x0, float z0, int cx, int cz, float h, System.Func<int, int, bool> hasFloor)
    {
        var dress = Group("LabDressing", root);
        float x1 = x0 + 6f * cx, z1 = z0 + 6f * cz;
        bool RowHasFloor(int j) => hasFloor == null || hasFloor(0, j);
        for (int j = 1; j < cz; j++)
        {
            float z = z0 + 6f * j;
            Place("Prefabs/Stuff/Beam_04", dress, new Vector3(x0 + 0.2f, 0f, z), 0f, "Support_W", new Vector3(1f, h / 4f, 1f));
            Place("Prefabs/Stuff/Beam_04", dress, new Vector3(x1 - 0.2f, 0f, z), 0f, "Support_E", new Vector3(1f, h / 4f, 1f));
        }
        for (float z = z0 + 6f; z < z1 - 1f; z += 12f)
        {
            var truss = Place("Prefabs/Stuff/Beam_04", dress, new Vector3(x0, h - 0.3f, z), 0f, "CeilingTruss", new Vector3(1f, (x1 - x0) / 4f, 1f));
            truss.transform.rotation = Quaternion.Euler(0f, 0f, -90f); // lie along +X under the ceiling
        }
        float lx = (x1 - x0) / 4f;
        for (float z = z0 + 3f; z < z1; z += 6f)
        {
            Place("Prefabs/Lights/Light_Corridor_01", dress, new Vector3((x0 + x1) / 2f - lx, h, z), 0f, "CeilingLight");
            Place("Prefabs/Lights/Light_Corridor_01", dress, new Vector3((x0 + x1) / 2f + lx, h, z), 0f, "CeilingLight");
        }
        for (int j = 0; j < cz; j++)
        {
            if (!RowHasFloor(j)) continue;
            float zc = z0 + 6f * j + 3f;
            if (j % 2 == 0)
            {
                Place("Prefabs/Lights/Light_SideLight_01", dress, new Vector3(x0 + 0.02f, 3.4f, zc), 0f, "WallLamp_W");
                Place("Prefabs/Lights/Light_SideLight_01", dress, new Vector3(x1 - 0.02f, 3.4f, zc), 180f, "WallLamp_E");
            }
            else
            {
                Place("Prefabs/Stuff/Pipes_02", dress, new Vector3(x0 + 0.45f, 0f, zc), 0f, "ServicePipes_W", new Vector3(1f, h / 4f, 1f));
                Place("Prefabs/Stuff/Pipes_03", dress, new Vector3(x1 - 0.45f, 0f, zc), 180f, "ServicePipes_E", new Vector3(1f, h / 4f, 1f));
            }
        }
    }

    /// <summary>A wall-mounted kit piece (bench, bed, machinery) placed in the frame of the given wall cell.</summary>
    private static void WallProp(Transform root, string path, Side side, float x0, float z0, int cx, int cz, int index)
    {
        float x1 = x0 + 6f * cx, z1 = z0 + 6f * cz;
        Vector3 pos; float yaw;
        switch (side)
        {
            case Side.West: pos = new Vector3(x0, 0f, z0 + 6f * index); yaw = 0f; break;
            case Side.East: pos = new Vector3(x1, 0f, z0 + 6f * (index + 1)); yaw = 180f; break;
            case Side.South: pos = new Vector3(x0 + 6f * (index + 1), 0f, z0); yaw = 270f; break;
            default: pos = new Vector3(x0 + 6f * index, 0f, z1); yaw = 90f; break;
        }
        var go = Place("Prefabs/" + path, root, pos, yaw);
        if (path.Contains("Table") || path.Contains("Bed")) AddBoxColliderFromRenderers(go); // the kit pieces have none
    }

    private static void Fan(Transform root, Vector3 position)
    {
        var fan = Place("Prefabs/Props/Airing_01", root, position, 0f, "CeilingFan");
        foreach (var src in fan.GetComponentsInChildren<AudioSource>(true)) { src.maxDistance = 16f; src.volume = 0.35f; src.rolloffMode = AudioRolloffMode.Linear; }
    }

    private static int MarkStatic(Transform environment)
    {
        int n = 0;
        foreach (var t in environment.GetComponentsInChildren<Transform>(true))
        {
            bool animated = false;
            for (var p = t; p != null; p = p.parent) if (p.name == "CeilingFan") { animated = true; break; }
            if (animated) continue;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            n++;
        }
        return n;
    }

    private static void Crate(Transform parent, string name, Vector3 position, float yaw)
    {
        var c = Place("Prefabs/Props/Crate_01", parent, position, yaw, name);
        AddBoxColliderFromRenderers(c); // the kit crate has no collider
    }

    private static void Pillar(Transform parent, string name, Vector3 center)
    {
        // Wall_Cube_01_Round occupies local x -2..0, z 0..2 (round 2 x 2 x 4 m column); two stacked reach the 8 m ceiling.
        // The kit piece's own colliders cover only its curved face; a convex collider of its mesh makes it solid
        // (2026-12-14, owner: the pillars were not solid). LabFixes applies the same to the saved scene.
        SolidPiece(Place("Prefabs/Walls/Wall_Cube_01_Round", parent, center + new Vector3(1f, 0f, -1f), 0f, name));
        SolidPiece(Place("Prefabs/Walls/Wall_Cube_01_Round", parent, center + new Vector3(1f, 4f, -1f), 0f, name + "_Upper"));
    }

    private static void SolidPiece(GameObject go)
    {
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null) continue;
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
        }
    }

    /// <summary>Swaps the floor number of a room (LabFixes.ShortenLab renumbers the rooms that are left).</summary>
    public static string ReplaceZoneNumber(Transform room, int from, int to)
    {
        var old = room.Find("Marking_Num_" + from);
        if (old == null) return $"    CHECK: {room.name}/Marking_Num_{from} not found";
        Vector3 position = old.position;
        Quaternion rotation = old.rotation;
        Object.DestroyImmediate(old.gameObject);
        Decal(room, "Num_" + to, position, rotation, 0.22f);
        return $"    floor number {from} -> {to}";
    }

    private static void Decal(Transform parent, string symbol, Vector3 position, Quaternion rotation, float scale, string name = null)
    {
        var d = Place("Prefabs/Symbols/" + symbol, parent, position, 0f, name ?? ("Marking_" + symbol));
        d.transform.rotation = rotation;
        d.transform.localScale = Vector3.one * scale;
    }

    private static void AddBoxColliderFromRenderers(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        var box = go.AddComponent<BoxCollider>();
        box.center = go.transform.InverseTransformPoint(b.center);
        Vector3 size = go.transform.InverseTransformVector(b.size);
        box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
    }

    private static EnergyBarrier Barrier(GameObject prefab, Transform parent, string name, Vector3 position, bool startActive)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(position, Quaternion.identity);
        var b = go.GetComponent<EnergyBarrier>();
        var so = new SerializedObject(b);
        so.FindProperty("startActive").boolValue = startActive;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  barrier {name} at {position}, startActive={startActive}");
        return b;
    }

    private static EnemyHealth Enemy(GameObject prefab, Transform parent, string name, Vector3 position, float yaw,
                                     float health, float speed, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = Vector3.one * scale;
        var chaser = new SerializedObject(go.GetComponent<EnemyChaser>());
        chaser.FindProperty("startDormant").boolValue = true;
        chaser.FindProperty("moveSpeed").floatValue = speed;
        chaser.ApplyModifiedPropertiesWithoutUndo();
        var hp = go.GetComponent<EnemyHealth>();
        var hso = new SerializedObject(hp);
        hso.FindProperty("maxHealth").floatValue = health;
        hso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  enemy {parent.name}/{name} at {position} yaw {yaw}: dormant, maxHealth {health}, moveSpeed {speed}, scale {scale}");
        return hp;
    }

    private static EncounterController Encounter(Transform parent, string name, string display, List<EnemyHealth> enemies, EnergyBarrier[] barriers, string objectiveTitle)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var enc = go.AddComponent<EncounterController>();
        var so = new SerializedObject(enc);
        so.FindProperty("displayName").stringValue = display;
        if (!string.IsNullOrEmpty(objectiveTitle)) so.FindProperty("objectiveTitle").stringValue = objectiveTitle;
        SetArray(so, "enemies", enemies.Cast<Object>().ToArray());
        SetArray(so, "barriers", barriers.Cast<Object>().ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  {name}: '{display}'{(string.IsNullOrEmpty(objectiveTitle) ? "" : $", objective '{objectiveTitle}'")}, enemies [{string.Join(", ", enemies.Select(e => e.name))}], barriers [{string.Join(", ", barriers.Select(b => b.name))}]");
        return enc;
    }

    private static void Trigger(Transform parent, string name, EncounterController encounter, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var t = go.AddComponent<EncounterTrigger>();
        var so = new SerializedObject(t);
        so.FindProperty("encounter").objectReferenceValue = encounter;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  {name}: trigger box centre {center} size {size} + kinematic Rigidbody; encounter -> {encounter.name}");
    }

    private static void FallZone(Transform parent, string name, Vector3 center, Vector3 size, Transform respawn, float damagePercent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var zone = go.AddComponent<FallRecoveryZone>();
        var so = new SerializedObject(zone);
        so.FindProperty("respawnPoint").objectReferenceValue = respawn;
        so.FindProperty("fallDamagePercent").floatValue = damagePercent;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  fall zone {name}: centre {center} size {size}, respawn -> {respawn.name} {respawn.position}, fallDamagePercent {damagePercent} (never lethal), killEnemies true");
    }

    private static Transform Respawn(Transform parent, string name, Vector3 position)
    {
        var t = Group(name, parent);
        t.SetPositionAndRotation(position, Quaternion.identity); // facing north, onward
        return t;
    }

    private static TutorialZone Zone(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var zone = go.AddComponent<TutorialZone>();
        report.AppendLine($"  tutorial zone {name}: trigger centre {center} size {size} + kinematic Rigidbody");
        return zone;
    }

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

        var title = UIChild("Title", root.transform);
        title.anchorMin = new Vector2(0f, 1f);
        title.anchorMax = new Vector2(1f, 1f);
        title.pivot = new Vector2(0.5f, 1f);
        title.anchoredPosition = new Vector2(0f, -12f);
        title.sizeDelta = new Vector2(-40f, 60f);
        var titleText = title.gameObject.AddComponent<TextMeshProUGUI>();
        titleText.font = font;
        titleText.text = "ELIMINATE ALL HOSTILES";
        titleText.fontSize = 44f;
        titleText.fontStyle = FontStyles.Bold;
        titleText.characterSpacing = 6f;
        titleText.alignment = TextAlignmentOptions.Center;
        titleText.color = new Color(1f, 0.45f, 0.35f);
        titleText.raycastTarget = false;

        var sub = UIChild("Subtitle", root.transform);
        sub.anchorMin = new Vector2(0f, 0f);
        sub.anchorMax = new Vector2(1f, 0f);
        sub.pivot = new Vector2(0.5f, 0f);
        sub.anchoredPosition = new Vector2(0f, 14f);
        sub.sizeDelta = new Vector2(-40f, 42f);
        var subText = sub.gameObject.AddComponent<TextMeshProUGUI>();
        subText.font = font;
        subText.text = "HOSTILES REMAINING: 3";
        subText.fontSize = 30f;
        subText.characterSpacing = 3f;
        subText.alignment = TextAlignmentOptions.Center;
        subText.color = new Color(0.92f, 0.96f, 1f);
        subText.raycastTarget = false;

        var display = root.AddComponent<ObjectiveDisplay>();
        var so = new SerializedObject(display);
        SetArray(so, "encounters", encounters.Cast<Object>().ToArray());
        so.FindProperty("group").objectReferenceValue = group;
        so.FindProperty("title").objectReferenceValue = titleText;
        so.FindProperty("subtitle").objectReferenceValue = subText;
        so.FindProperty("pulseTarget").objectReferenceValue = rt;
        so.FindProperty("introTitle").stringValue = "RESEARCH WING - SECTOR 7";
        so.FindProperty("introSubtitle").stringValue = "Hostile robots detected. Clear each area to drop its energy barrier.";
        so.FindProperty("introDuration").floatValue = 6f;
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  HUD/Objective (new): top-centre 820 x 128 at y -40; CanvasGroup; Backing image (0.02,0.05,0.09,0.55); cyan AccentLine 3 px; " +
                          $"Title TMP 44 bold spacing 6; Subtitle TMP 30 spacing 3; ObjectiveDisplay (encounters: {string.Join(", ", encounters.Select(e => e.name))}; intro 'RESEARCH WING - SECTOR 7' for 6 s)");
        return display;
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

    private static void Lights(Transform parent)
    {
        // Interior: the sun is switched off (ceilings everywhere); the lab is lit by its ceiling fixtures (point
        // lights under the light strips), a few accents, and the ambient light set in Environment().
        var sun = GameObject.Find("Directional Light");
        if (sun != null)
        {
            sun.transform.SetParent(parent, true);
            sun.GetComponent<Light>().enabled = false;
        }
        var white = new Color(0.92f, 0.96f, 1f);
        var teal = new Color(0.62f, 0.95f, 1f);
        var cool = new Color(0.72f, 0.84f, 1f);
        var violet = new Color(0.84f, 0.8f, 1f);
        var green = new Color(0.78f, 1f, 0.86f);
        var amber = new Color(1f, 0.85f, 0.62f);
        var orange = new Color(1f, 0.66f, 0.42f);
        var red = new Color(1f, 0.22f, 0.18f);
        int count = 0;
        // (name, x0, z0, cells x, cells z, ceiling height, colour, intensity)
        var rooms = new (string n, float x0, float z0, int cx, int cz, float h, Color c, float i)[]
        {
            ("Room1", -15f, 0f, 5, 4, 8f, white, 1.6f), ("Room2", -15f, 34f, 5, 6, 8f, teal, 1.5f), ("Room3", -15f, 80f, 5, 4, 8f, cool, 1.6f),
            ("Room4", -15f, 114f, 5, 4, 8f, violet, 1.6f), ("Room5", -15f, 148f, 5, 6, 8f, green, 1.5f), ("Room6", -15f, 194f, 5, 5, 8f, amber, 1.6f),
            ("Room7", -15f, 234f, 5, 7, 12f, white, 2.0f), ("Room8", -21f, 286f, 7, 6, 8f, orange, 1.6f), ("Final", -15f, 332f, 5, 4, 8f, white, 0.7f),
        };
        foreach (var r in rooms)
        {
            float x1 = r.x0 + 6f * r.cx, z1 = r.z0 + 6f * r.cz;
            float lx = (x1 - r.x0) / 4f;
            int rows = Mathf.Max(2, Mathf.RoundToInt((z1 - r.z0) / 12f));
            float step = (z1 - r.z0) / rows;
            int cols = r.cx >= 7 ? 3 : 2;
            for (int a = 0; a < cols; a++)
                for (int b = 0; b < rows; b++)
                {
                    float x = cols == 2 ? (a == 0 ? -lx : lx) : -lx * 1.4f + a * lx * 1.4f;
                    Point(parent, $"{r.n}_Ceiling_{a + 1}{b + 1}", new Vector3(x, r.h - 1.2f, r.z0 + step * (b + 0.5f)), r.c, r.i, r.h + 8f);
                    count++;
                }
        }
        // Pits glow red underneath: falling in costs health.
        Point(parent, "Room2_PitGlow", new Vector3(0f, -2.5f, 52f), red, 1.6f, 16f);
        Point(parent, "Room5_PitGlow", new Vector3(0f, -2.5f, 160f), red, 1.4f, 14f);
        Point(parent, "Room7_PitAGlow", new Vector3(0f, -2.5f, 246f), red, 1.8f, 16f);
        Point(parent, "Room7_PitBGlow", new Vector3(0f, -2.5f, 267f), red, 1.6f, 14f);
        Point(parent, "Room8_Warning", new Vector3(0f, 3.2f, 320f), red, 0.9f, 9f);
        count += 5;
        foreach (float z in new[] { 29f, 75f, 109f, 143f, 189f, 229f, 281f, 327f })
        {
            Point(parent, $"Corridor_z{z:0}", new Vector3(0f, 6.5f, z), white, 1.0f, 10f);
            count++;
        }
        report.AppendLine($"  lighting: Directional Light kept but switched off (interior); {count} real-time point lights, no shadows: a ceiling grid per room " +
                          "(room 1 white, 2 teal, 3 cool blue, 4 violet, 5 pale green, 6 amber, 7 bright white, 8 orange, final room dim white), red glow in every pit, a red warning light in room 8, one per corridor; " +
                          "the kit light fixtures (Light_Corridor_01 strips, Light_SideLight_01 lamps) give the visible lit panels (their baked lights are off)");
    }

    private static void Point(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
    {
        var go = new GameObject("Light_" + name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;
    }

    private static void Environment()
    {
        // No sky: a closed laboratory. The camera clears to a dark neutral colour (never seen behind the walls and
        // ceilings), ambient light is a brighter neutral trilight so combat stays readable, reflections come from a
        // neutral grey "lab" cubemap instead of the kit's space cubemap, and a light haze adds depth to the big rooms.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.44f, 0.48f, 0.54f);
        RenderSettings.ambientEquatorColor = new Color(0.32f, 0.34f, 0.38f);
        RenderSettings.ambientGroundColor = new Color(0.16f, 0.16f, 0.18f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0045f;
        RenderSettings.fogColor = new Color(0.08f, 0.09f, 0.1f);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(LivesCheckpointSetup.LabReflectionPath);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = cube;
        RenderSettings.reflectionIntensity = 0.8f;
        var cam = Camera.main;
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.055f, 0.06f);
        }
        report.AppendLine("  render settings: skybox none; Main Camera clears to solid (0.05,0.055,0.06); ambient Trilight (0.44,0.48,0.54)/(0.32,0.34,0.38)/(0.16,0.16,0.18); " +
                          $"fog ExpSquared 0.0045 (0.08,0.09,0.10); reflections custom {LivesCheckpointSetup.LabReflectionPath} at 0.8");
    }

    private static void Ambience(Transform parent)
    {
        var amb = new GameObject("Ambience_Facility");
        amb.transform.SetParent(parent, false);
        var src = amb.AddComponent<AudioSource>();
        src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Kit + "Sounds/Ambiant_Loop.wav");
        src.loop = true;
        src.playOnAwake = true;
        src.spatialBlend = 0f;
        src.volume = 0.3f;

        var hum = new GameObject("Ambience_StartConsoles");
        hum.transform.SetParent(parent, false);
        hum.transform.position = new Vector3(-7f, 1.5f, 6f);
        var hs = hum.AddComponent<AudioSource>();
        hs.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Kit + "Sounds/Computer_loop.wav");
        hs.loop = true;
        hs.playOnAwake = true;
        hs.spatialBlend = 1f;
        hs.volume = 0.3f;
        hs.rolloffMode = AudioRolloffMode.Linear;
        hs.minDistance = 2f;
        hs.maxDistance = 12f;
        report.AppendLine("  audio: Ambience_Facility (Ambiant_Loop, 2D, loop, 0.3); Ambience_StartConsoles (Computer_loop, 3D 2-12 m, 0.3) at (-7,1.5,6); kit machine loops kept on kit props");
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        report.AppendLine($"  added {ScenePath} to the Build Profiles scene list (index {scenes.Count - 1})");
    }

    private static void SetArray(SerializedObject so, string field, Object[] values)
    {
        var prop = so.FindProperty(field);
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
