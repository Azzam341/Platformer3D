using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Chapter 02 comic illustrations ("The Awakening"), staged with the game's own models: the robot, the awakened
/// giant (Colossus prefab) and the motorcycle, in a cave built from the forest's rock art (an empty studio scene) and on
/// the chase road itself (the ForestChase level, its track built in the editor: the same segments, trees and bushes
/// the level shows when it starts). Rendered by <see cref="ComicPanelStudio"/> into Library/StoryRenders, then inked by
/// Docs/tools/comic_stylize.py into Assets/Story/Chapter02/Panels.
/// The last shot (ch02_12_hero) is the chase's first frame: the hero camera of <see cref="ChaseDirector"/> with the
/// giant frozen mid-stride (<see cref="PursuerController.HeldPoseTime"/>), so the final panel dissolves into the live
/// game view. Menu: Platformer3D > Story > 6. Render Chapter 02 Panel Passes.
/// </summary>
public static class Chapter02PanelShots
{
    private const string CHASE = "Assets/Scenes/ForestChase.unity";
    private const string A = "Assets/Jammo-Character/Animations/";
    private const string IDLE = A + "Default/a_Idle.anim", SCARED = A + "Default/a_Idle_Scared.anim", RUN = A + "Default/a_Running.anim";
    private const string WALK = A + "Default/a_Walking.anim";
    private const string JUMP2 = "Assets/Animations/Player/Jumping2_Jammo.anim";
    private const string MT = "Assets/Mountain Terrain rocks and tree/Prefab/";

    private static readonly Color Cold = new Color(0.6f, 0.75f, 0.95f);
    private static readonly Color Shaft = new Color(0.85f, 0.92f, 1f);
    private static readonly Color Red = new Color(1f, 0.12f, 0.06f);
    private static readonly Color Day = new Color(1f, 0.95f, 0.86f);
    private static readonly Color Spark = new Color(0.55f, 0.85f, 1f);

    /// <summary>The giant's place in the cave.</summary>
    private static readonly Vector3 GiantSpot = new Vector3(0f, 0f, 17f);
    /// <summary>The last panel ends a little larger than the screen (its frame just off the edges): page rect and the art's matching field of view.</summary>
    public static readonly Rect HeroScreenRect = new Rect(-12f, -12f, 1944f, 1104f);
    public static float HeroArtFov => 2f * Mathf.Atan(Mathf.Tan(ForestChaseBuilder.HeroFieldOfView * 0.5f * Mathf.Deg2Rad) * HeroScreenRect.height / 1080f) * Mathf.Rad2Deg;

    [MenuItem("Platformer3D/Story/6. Render Chapter 02 Panel Passes (3D)")]
    public static void RenderMenu() => Debug.Log(ComicPanelStudio.Render(All()));

    public static string Render(params string[] ids)
    {
        var set = new HashSet<string>(ids);
        return ComicPanelStudio.Render(All(), s => set.Count == 0 || set.Contains(s.id));
    }

    private static ComicStudioShot Shot(string id, string env, int w, int h, float fov, string palette, float sceneLights, System.Action<ComicStudio> stage, float roll = 0f)
    {
        return new ComicStudioShot
        {
            id = id, environment = env, width = w, height = h, fov = fov, palette = palette, sceneLights = sceneLights, roll = roll,
            camPos = new Vector3(0f, 1.6f, -5f), camTarget = Vector3.zero,
            stage = s =>
            {
                if (env != null) s.HideByName("StoryIntro", "ChasePool");
                stage?.Invoke(s);
            }
        };
    }

    private static Dictionary<string, Vector3> B(params (string bone, Vector3 euler)[] list)
    {
        var d = new Dictionary<string, Vector3>();
        foreach (var (bone, euler) in list) d[bone] = euler;
        return d;
    }

    /// <summary>The giant asleep: sunk onto one knee, slumped forward, head bowed (its fall clip, caught part-way, then bent).</summary>
    private const string DormantClip = "Death";
    private const float DormantTime = 0.85f;
    private static Dictionary<string, Vector3> Dormant() => B(("Head", new Vector3(22f, 0f, 0f)));

    /// <summary>Puts a robot's hand on <paramref name="target"/> with the project's two-bone IK (elbow towards <paramref name="pole"/>).</summary>
    private static void Reach(GameObject robot, bool right, Vector3 target, Vector3 pole)
    {
        string side = right ? "Right" : "Left";
        Transform upper = null, lower = null, hand = null;
        foreach (var t in robot.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == $"mixamorig:{side}Arm") upper = t;
            if (t.name == $"mixamorig:{side}ForeArm") lower = t;
            if (t.name == $"mixamorig:{side}Hand") hand = t;
        }
        TwoBoneIK.Solve(upper, lower, hand, target, pole);
    }

    private static Vector3 MechBone(GameObject giant, string bone) => ComicStudio.Bone(giant, bone);

    public static List<ComicStudioShot> All()
    {
        var shots = new List<ComicStudioShot>();

        // ================================================================ the cave (studio set)

        // 1. The deep cave: a shaft of light from a crack falls on a huge dark shape; the robot small, walking in.
        shots.Add(Shot("ch02_01_cave", null, 2048, 1152, 44f, "cave", 1f, s =>
        {
            CaveSet(s);
            s.Colossus(GiantSpot, 180f, DormantClip, DormantTime, false, true, Dormant());
            var robot = s.Robot(new Vector3(-1.4f, 0f, 7.2f), -6f, ComicStudio.Pose(WALK, 0.3f, false, true));
            s.shot.camPos = new Vector3(1.3f, 1.1f, 0.8f);
            s.shot.camTarget = new Vector3(0.1f, 1.7f, 17f);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), GiantSpot + Vector3.up * 1.2f, Shaft, 70f, 16f, 24f);
            s.AddLight(LightType.Spot, new Vector3(-1f, 2.5f, -3f), new Vector3(-1.4f, 1f, 7.2f), Cold, 6f, 14f, 30f);
            s.Anchor("crack", new Vector3(0.6f, 9.1f, 15.6f));
            s.Anchor("giant", GiantSpot + Vector3.up * 1.6f);
            s.Anchor("robot", ComicStudio.Bone(robot, "Spine1"));
        }));

        // 2. The dormant machine: slumped on one knee, still bigger than the robot standing beside it; dust and moss.
        shots.Add(Shot("ch02_02_dormant", null, 1536, 2048, 48f, "cave", 1f, s =>
        {
            CaveSet(s);
            var giant = s.Colossus(GiantSpot, 180f, DormantClip, DormantTime, false, true, Dormant());
            var pose = ComicStudio.Pose(IDLE, 0.4f, false, true);
            pose.bones["Neck"] = new Vector3(-16f, 0f, 0f);
            pose.bones["Head"] = new Vector3(-12f, 0f, 0f);
            var robot = s.Robot(new Vector3(1.2f, 0f, 14.1f), -30f, pose);
            s.shot.camPos = new Vector3(-1.9f, 0.7f, 11.0f);
            s.shot.camTarget = new Vector3(0.75f, 1.35f, 15.6f);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), GiantSpot + Vector3.up * 1.2f, Shaft, 70f, 16f, 24f);
            s.AddLight(LightType.Spot, new Vector3(-3f, 2.2f, 11.5f), GiantSpot + Vector3.up * 1.2f, Cold, 10f, 12f, 40f);
            s.Anchor("robot", ComicStudio.Bone(robot, "Head"));
            s.Anchor("giant", MechBone(giant, "Head"));
        }));

        // 3. Contact: the robot's fingertips on the back of the giant's great hand.
        shots.Add(Shot("ch02_03_contact", null, 1536, 1536, 36f, "cave", 1f, s =>
        {
            CaveSet(s);
            var giant = s.Colossus(GiantSpot, 180f, DormantClip, DormantTime, false, true, Dormant());
            // The giant's right hand rests on its knee at about the robot's chest height; the robot stands before it
            // and lays its fingertips on the back of the hand. Side view straight across the reach.
            Vector3 palm = MechBone(giant, "PalmI.R");
            Vector3 knuckle = palm + new Vector3(0f, 0.1f, -0.12f);
            var pose = ComicStudio.Pose(IDLE, 0.4f, false, true);
            pose.bones["Spine1"] = new Vector3(6f, 0f, 0f);
            var robot = s.Robot(new Vector3(palm.x + 0.08f, 0f, palm.z - 0.7f), 0f, pose);
            Reach(robot, false, knuckle, Vector3.down + Vector3.left * 0.7f);
            Vector3 hand = ComicStudio.Bone(robot, "LeftHand");
            s.shot.camPos = palm + new Vector3(-2.1f, -0.05f, -0.36f);
            s.shot.camTarget = palm + new Vector3(0.05f, -0.15f, -0.36f);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), knuckle, Shaft, 70f, 16f, 24f);
            s.AddLight(LightType.Point, hand + new Vector3(-0.9f, 0.5f, -0.2f), Vector3.zero, Cold, 3f, 3f, 0f, false);
            s.Anchor("touch", hand);
        }));

        // 4. Awakening: still on its knee, the head comes up and the eyes burn red; dust shaken loose.
        shots.Add(Shot("ch02_04_awaken", null, 2048, 878, 34f, "cave_red", 1f, s =>
        {
            CaveSet(s);
            s.Colossus(GiantSpot, 180f, DormantClip, DormantTime, true, true, B(("Head", new Vector3(-12f, 0f, 0f))));
            Vector3 head = s.anchors["head"], eyes = s.anchors["eyes"];
            s.shot.camPos = eyes + new Vector3(0.35f, -0.35f, -2.4f);
            s.shot.camTarget = eyes + new Vector3(0f, -0.15f, 0f);
            s.AddLight(LightType.Point, eyes + new Vector3(0f, -0.1f, -0.4f), Vector3.zero, Red, 6f, 3f, 0f, false);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), head, Shaft, 30f, 16f, 18f);
        }));

        // 5. The threat: from low behind the robot, the giant risen to its full height and leaning over it, eyes red.
        shots.Add(Shot("ch02_05_threat", null, 1536, 2048, 58f, "cave_red", 1f, s =>
        {
            CaveSet(s);
            s.Colossus(GiantSpot + new Vector3(0f, 0f, -1.9f), 180f, "Idle", 1.2f, true, false,
                       B(("Chest", new Vector3(16f, 0f, 0f)), ("Head", new Vector3(26f, 0f, 0f))));
            var pose = ComicStudio.Pose(SCARED, 0.6f, false, true);
            pose.bones["Neck"] = new Vector3(-25f, 0f, 0f);
            pose.bones["Head"] = new Vector3(-20f, 0f, 0f);
            var robot = s.Robot(new Vector3(1.5f, 0f, 13.4f), -14f, pose);
            Vector3 head = s.anchors["head"];
            s.shot.camPos = new Vector3(0.55f, 0.28f, 10.6f);
            s.shot.camTarget = head + new Vector3(0.45f, -0.95f, 0f);
            s.AddLight(LightType.Point, s.anchors["eyes"] + new Vector3(0f, -0.25f, -0.5f), Vector3.zero, Red, 9f, 5f, 0f, false);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), head, Shaft, 45f, 16f, 24f);
            s.AddLight(LightType.Spot, new Vector3(3f, 1.5f, 11f), ComicStudio.Bone(robot, "Spine1"), Cold, 6f, 8f, 35f);
            s.Anchor("mouth", head + new Vector3(0f, -0.1f, -0.3f));
            s.Anchor("robot", ComicStudio.Bone(robot, "Head"));
        }));

        // 6. The chase begins: the robot sprints at the camera, the giant thundering after it.
        shots.Add(Shot("ch02_06_chase", null, 2048, 878, 50f, "cave_red", 1f, s =>
        {
            CaveSet(s);
            var robot = s.Robot(new Vector3(1.15f, 0f, 6.6f), 188f, ComicStudio.Pose(RUN, 0.15f, false, true));
            var giant = s.Colossus(new Vector3(-1.3f, 0f, 10.4f), 172f, "Run", 0.35f, true, false);
            s.shot.camPos = new Vector3(0.2f, 0.75f, 2.4f);
            s.shot.camTarget = new Vector3(-0.3f, 1.6f, 11f);
            s.AddLight(LightType.Point, s.anchors["eyes"] + new Vector3(0f, 0f, -0.6f), Vector3.zero, Red, 10f, 7f, 0f, false);
            s.AddLight(LightType.Spot, new Vector3(1f, 3f, -2f), new Vector3(1.15f, 1f, 6.6f), Cold, 14f, 14f, 40f);
            s.AddLight(LightType.Spot, new Vector3(0.6f, 9.1f, 15.6f), new Vector3(-1.3f, 1.5f, 10.4f), Shaft, 40f, 16f, 30f);
            s.Anchor("robot", ComicStudio.Bone(robot, "Spine1"));
            s.Anchor("giantFoot", MechBone(giant, "Foot.L"));
        }, -6f));

        // 7. Escape: from inside the cave, the robot runs into the bright forest beyond the mouth.
        shots.Add(Shot("ch02_07_exit", null, 2048, 1152, 54f, "exit", 1f, s =>
        {
            CaveSet(s);
            OutsideForest(s);
            var robot = s.Robot(new Vector3(0.3f, 0f, 1.2f), 176f, ComicStudio.Pose(RUN, 0.4f, false, true));
            s.shot.camPos = new Vector3(-0.6f, 1.5f, 9.5f);
            s.shot.camTarget = new Vector3(0.3f, 1.9f, -12f);
            s.AddLight(LightType.Directional, new Vector3(0f, 20f, -40f), new Vector3(0f, 0f, 0f), Day, 1.6f);
            s.AddLight(LightType.Spot, new Vector3(0f, 4f, -6f), new Vector3(0.3f, 0.8f, 4f), Day, 30f, 16f, 50f);
            s.Anchor("mouth", new Vector3(0.3f, 2.2f, -4.5f));
            s.Anchor("robot", ComicStudio.Bone(robot, "Spine1"));
        }));

        // ================================================================ the road (ForestChase, track built)

        // 8. Something in the bushes: the robot stops on the road; a wrecked motorcycle leans half-hidden in the verge.
        shots.Add(Shot("ch02_08_bushes", CHASE, 2048, 1152, 42f, "day", 1f, s =>
        {
            var track = Road(s, false, false);
            Vector3 bikeAt = Wreck(s, track);
            var pose = ComicStudio.Pose(IDLE, 0.6f, false, true);
            pose.bones["Neck"] = new Vector3(10f, 0f, 0f);
            pose.bones["Head"] = new Vector3(8f, 0f, 0f);
            var robot = s.Robot(new Vector3(2.5f, 0f, 20.5f), 42f, pose);
            s.shot.camPos = new Vector3(3.7f, 1.3f, 16.6f);
            s.shot.camTarget = bikeAt + new Vector3(-1.4f, 0.55f, -0.6f);
            Fill(s, bikeAt);
            s.Anchor("robot", ComicStudio.Bone(robot, "Head"));
            s.Anchor("bike", bikeAt + Vector3.up * 0.5f);
        }));

        // 8b. The wreck, close: dead headlamp, faded paint under dust and leaves.
        shots.Add(Shot("ch02_08b_wreck", CHASE, 1536, 1536, 40f, "day", 1f, s =>
        {
            var track = Road(s, false, false);
            Wreck(s, track);
            var bike = s.root.transform.Find("BrokenMotorcycle");
            Vector3 lamp = s.anchors["lamp"], f = bike.forward, r = bike.right;
            s.shot.camPos = lamp + f * 1.5f - r * 0.6f + Vector3.up * 0.3f;
            s.shot.camTarget = lamp - f * 0.6f + Vector3.down * 0.15f;
            Fill(s, lamp);
        }));

        // 9. Electrical activation: across the bike, the robot's hand on the tank, current arcing into the machine (dark, then lit).
        foreach (bool lit in new[] { false, true })
        {
            shots.Add(Shot(lit ? "ch02_09b_spark_lit" : "ch02_09_spark", CHASE, 2048, 1152, 42f, "day", 1f, s =>
            {
                var track = Road(s, false, false);
                Vector3 bikeAt = Verge(track, 5.6f, 26f);
                var bike = s.Motorcycle(bikeAt + new Vector3(0f, 0.02f, 0f), new Vector3(0f, 190f, 0f), true, lit);
                Vector3 tank = s.anchors["tank"], right = bike.transform.right, fwd = bike.transform.forward;
                var pose = ComicStudio.Pose(IDLE, 0.3f, false, true);
                pose.bones["Spine"] = new Vector3(10f, 0f, 0f);
                pose.bones["Spine1"] = new Vector3(8f, 0f, 0f);
                Vector3 stand = new Vector3(tank.x, bikeAt.y, tank.z) + right * 0.72f - fwd * 0.1f;
                var robot = s.Robot(stand, Quaternion.LookRotation(-right).eulerAngles.y, pose);
                Reach(robot, true, tank + Vector3.up * 0.05f + right * 0.06f, Vector3.down + fwd * 0.6f);
                Reach(robot, false, s.anchors["seat"] + Vector3.up * 0.04f + right * 0.08f, Vector3.down - fwd * 0.5f);
                Vector3 hand = ComicStudio.Bone(robot, "RightHand");
                s.shot.camPos = s.anchors["lamp"] + fwd * 1.9f + right * 1.25f + Vector3.up * 0.4f;
                s.shot.camTarget = hand + right * 0.1f + new Vector3(0f, -0.1f, 0f);
                Fill(s, bikeAt);
                if (lit) s.AddLight(LightType.Spot, s.anchors["lamp"], s.anchors["lamp"] + fwd * 6f + Vector3.down, Day, 20f, 18f, 55f);
                s.AddLight(LightType.Point, hand, Vector3.zero, Spark, lit ? 1.5f : 3f, 3f, 0f, false);
                s.Anchor("hand", hand);
                s.Anchor("head", ComicStudio.Bone(robot, "Head"));
            }));
        }

        // 10. The engine catches: a low, tilted close-up of the front, the headlight blazing.
        shots.Add(Shot("ch02_10_engine", CHASE, 1536, 2048, 50f, "day", 0.8f, s =>
        {
            var track = Road(s, false, false);
            Vector3 bikeAt = Verge(track, 5.6f, 26f);
            var bike = s.Motorcycle(bikeAt + new Vector3(0f, 0.02f, 0f), new Vector3(0f, 190f, 0f), false);
            Vector3 lamp = s.anchors["lamp"];
            Vector3 fwd = bike.transform.forward;
            s.shot.camPos = lamp + fwd * 1.9f + new Vector3(0f, -0.55f, 0f) + bike.transform.right * 0.7f;
            s.shot.camTarget = s.anchors["tank"] + new Vector3(0f, -0.1f, 0f);
            s.AddLight(LightType.Spot, lamp, lamp + fwd * 6f, Day, 25f, 18f, 60f);
            Fill(s, bikeAt);
        }, 12f));

        // 11. Mounting up: the robot hops onto the seat, hands already on the grips (side view).
        shots.Add(Shot("ch02_11_mount", CHASE, 2048, 1152, 40f, "day", 1f, s =>
        {
            var track = Road(s, false, false);
            Vector3 bikeAt = Verge(track, 5.2f, 26f);
            var bike = s.Motorcycle(bikeAt + new Vector3(0f, 0.02f, 0f), new Vector3(0f, 190f, 0f), false);
            Transform bt = bike.transform;
            Vector3 right = bt.right, fwd = bt.forward, seat = s.anchors["seat"];
            var robot = s.Robot(seat, Quaternion.LookRotation(fwd).eulerAngles.y, ComicStudio.Pose(JUMP2, 0.32f, false, true));
            // Hips just above the seat, mid-hop (measured, whatever height the jump clip lifts them to).
            robot.transform.position += seat + Vector3.up * 0.3f - fwd * 0.05f - ComicStudio.Bone(robot, "Hips");
            Reach(robot, true, bt.TransformPoint(ForestChaseBuilder.GripRight), Vector3.down + right);
            Reach(robot, false, bt.TransformPoint(ForestChaseBuilder.GripLeft), Vector3.down - right);
            s.shot.camPos = seat + right * 3.2f + fwd * 0.4f + Vector3.up * 0.35f;
            s.shot.camTarget = seat + Vector3.up * 0.25f - fwd * 0.05f;
            s.AddLight(LightType.Spot, s.anchors["lamp"], s.anchors["lamp"] + fwd * 6f + Vector3.down, Day, 20f, 18f, 55f);
            Fill(s, bikeAt);
            s.Anchor("robot", ComicStudio.Bone(robot, "Head"));
            s.Anchor("hips", ComicStudio.Bone(robot, "Hips"));
        }));

        // 11b. Seated, looking back: the giant bursting out of the trees behind, eyes red.
        shots.Add(Shot("ch02_11b_look_back", CHASE, 2048, 878, 40f, "day", 1f, s =>
        {
            Road(s, true, false);
            var bike = s.SetBike(true);
            foreach (var t in bike.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "mixamorig:Neck") t.localRotation *= Quaternion.Euler(0f, 55f, 0f);
                if (t.name == "mixamorig:Head") t.localRotation *= Quaternion.Euler(-5f, 40f, 0f);
                if (t.name == "mixamorig:Spine2") t.localRotation *= Quaternion.Euler(0f, 18f, 0f);
            }
            s.Colossus(new Vector3(-1.1f, 0f, -8.5f), 4f, "Run", 0.6f, true, false);
            Vector3 head = s.anchors["riderHead"];
            s.shot.camPos = head + new Vector3(1.9f, 0.35f, 3.3f);
            s.shot.camTarget = new Vector3(-0.7f, 1.9f, -8.5f);
            s.AddLight(LightType.Point, s.anchors["eyes"] + new Vector3(0f, 0f, 0.6f), Vector3.zero, Red, 6f, 4f, 0f, false);
            Fill(s, Vector3.zero);
            s.Anchor("rider", head);
        }));

        // 12. The hand-over: the chase's first frame (hero camera, giant frozen mid-stride behind the bike).
        shots.Add(Shot("ch02_12_hero", CHASE, 2048, 1152, HeroArtFov, "day", 1f, s =>
        {
            Road(s, true, true);
            s.SetBike(true);
            s.shot.camPos = ForestChaseBuilder.HeroCameraOffset;
            s.shot.camTarget = ForestChaseBuilder.HeroLookAt;
            s.shot.far = 260f;
            Fill(s, Vector3.zero); // only the level's own lights otherwise, as the live view has
        }));
        foreach (var shot in shots) shot.skyFromDepth = true;
        return shots;
    }

    /// <summary>The wrecked motorcycle in the verge, leaning into bushes behind it. Returns its ground point.</summary>
    private static Vector3 Wreck(ComicStudio s, ChaseTrack track)
    {
        Vector3 bikeAt = Verge(track, 6.3f, 23.4f);
        s.Motorcycle(bikeAt + new Vector3(0f, 0.1f, 0f), new Vector3(0f, 205f, 24f), true);
        Bushes(s, track, bikeAt + new Vector3(1.1f, 0f, 0.8f), 6, 1.0f, 0.42f, 81);
        return bikeAt;
    }

    // ---------------------------------------------------------------- the cave set

    /// <summary>
    /// A cave hall about 12 m wide and 9 m high from z -4 (the mouth) to z 26, made from the forest's rock art: a
    /// tiled rock floor, Jermesa mountain tiles turned into the walls, the vault and the back wall, boulders along the
    /// walls and rubble, and leaf-card undergrowth around the giant's feet (the years it stood there).
    /// </summary>
    private static void CaveSet(ComicStudio s)
    {
        var rockFace = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/RockFace.mat");
        var mossy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/MossyRock.mat");
        var floor = s.Box(null, new Vector3(0f, -0.1f, 11f), new Vector3(40f, 0.2f, 44f), Color.grey);
        floor.GetComponent<Renderer>().sharedMaterial = ComicStudio.Tiled(rockFace, new Vector2(10f, 11f), new Color(0.55f, 0.55f, 0.52f));
        var mountain = AssetDatabase.LoadAssetAtPath<GameObject>(MT + "mountain_terrain_01.prefab");
        var wallMat = ComicStudio.Tiled(rockFace, new Vector2(7f, 7f), new Color(0.5f, 0.5f, 0.48f));
        // Walls: tiles stood on edge, their hills bulging into the hall; vault: a tile turned upside down.
        Tile(s, mountain, new Vector3(0f, 0f, -90f), new Vector3(1f, 0.32f, 1f), true, -2.2f, 11f, wallMat);   // left wall, faces +x
        Tile(s, mountain, new Vector3(0f, 0f, 90f), new Vector3(1f, 0.32f, 1f), false, 2.2f, 11f, wallMat);    // right wall, faces -x
        var vault = Object.Instantiate(mountain, s.root.transform);
        vault.name = "Vault";
        vault.transform.rotation = Quaternion.Euler(180f, 0f, 0f);
        vault.transform.localScale = new Vector3(1.1f, 0.45f, 1.1f);
        Paint(vault, wallMat);
        FitCentre(vault, new Vector3(0f, 0f, 11f), y: 9.5f, top: false);
        var back = Object.Instantiate(mountain, s.root.transform);
        back.name = "BackWall";
        back.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // hill faces -z
        back.transform.localScale = new Vector3(1f, 0.3f, 1f);
        Paint(back, wallMat);
        FitCentre(back, new Vector3(0f, 6f, 0f), z: 21.5f);
        // Boulders along the walls and loose rubble on the floor.
        string[] boulders = { "rock_set_01", "rock_set_02", "rock_set_04" }; // rock_set_03 is a 5 m slab: too long for the hall
        for (int i = 0; i < 16; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float z = -2f + (i / 2) * 3.2f + Random.Range(-0.6f, 0.6f);
            var rock = s.Prop(MT + boulders[i % 3] + ".prefab", new Vector3(side * Random.Range(5.3f, 6f), -0.3f, z), new Vector3(0f, Random.Range(-25f, 25f) + (side < 0 ? 0f : 180f), 0f), Vector3.one * Random.Range(1.5f, 2.1f));
            if (rock != null && i % 3 == 0) foreach (var r in rock.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mossy;
        }
        for (int i = 0; i < 14; i++)
        {
            // Loose stones along the walls (the middle of the hall stays clear for the cameras and the giant).
            float side = i % 2 == 0 ? -1f : 1f;
            var p = new Vector3(side * Random.Range(2.7f, 3.9f), -0.05f, Random.Range(-1f, 22f));
            s.Prop(MT + boulders[i % 3] + ".prefab", p, new Vector3(0f, Random.Range(0f, 360f), 0f), Vector3.one * Random.Range(0.12f, 0.26f));
        }
        // Undergrowth that grew around the giant while it slept.
        var bush = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Chase/ChaseBush_1.prefab");
        Vector3[] spots = { new Vector3(-1.1f, 0f, 17.6f), new Vector3(1.2f, 0f, 17.9f), new Vector3(-0.2f, 0f, 18.6f), new Vector3(1.9f, 0f, 16.8f), new Vector3(-2f, 0f, 16.6f) };
        for (int i = 0; i < spots.Length; i++)
        {
            var b = Object.Instantiate(bush, s.root.transform);
            b.transform.SetPositionAndRotation(spots[i], Quaternion.Euler(0f, i * 67f, 0f));
            b.transform.localScale = Vector3.one * (0.45f + 0.08f * i);
        }
        // Faint bounce light in place of ambient (the studio never touches the open scene's RenderSettings).
        s.AddLight(LightType.Directional, new Vector3(0f, 10f, 0f), new Vector3(0.3f, 0f, 12f), new Color(0.45f, 0.55f, 0.65f), 0.06f, 10f, 0f, false);
    }

    /// <summary>A mountain tile turned into a side wall: rotated, its hills squashed, the inner bulge placed at <paramref name="innerX"/>.</summary>
    private static void Tile(ComicStudio s, GameObject mountain, Vector3 euler, Vector3 scale, bool left, float innerX, float centreZ, Material mat)
    {
        var go = Object.Instantiate(mountain, s.root.transform);
        go.name = left ? "WallLeft" : "WallRight";
        go.transform.rotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        Paint(go, mat);
        var b = Bounds(go);
        Vector3 move = new Vector3(left ? innerX - b.max.x - 2.2f : innerX - b.min.x + 2.2f, -b.min.y - 1f, centreZ - b.center.z);
        go.transform.position += move;
    }

    private static void Paint(GameObject go, Material mat)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
    }

    private static void FitCentre(GameObject go, Vector3 centre, float? y = null, bool top = true, float? z = null)
    {
        var b = Bounds(go);
        Vector3 move = new Vector3(centre.x - b.center.x, 0f, 0f);
        move.y = y.HasValue ? (top ? y.Value - b.max.y : y.Value - b.min.y) : centre.y - b.center.y;
        move.z = z.HasValue ? z.Value - b.min.z : centre.z - b.center.z;
        go.transform.position += move;
    }

    private static Bounds Bounds(GameObject go)
    {
        Bounds b = new Bounds(go.transform.position, Vector3.zero); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
        return b;
    }

    /// <summary>The bright forest seen through the cave mouth: ground and trees beyond z -4.</summary>
    private static void OutsideForest(ComicStudio s)
    {
        var grass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Chase/ChaseVerge.mat");
        var ground = s.Box(null, new Vector3(0f, -0.12f, -40f), new Vector3(80f, 0.2f, 70f), Color.green);
        ground.GetComponent<Renderer>().sharedMaterial = ComicStudio.Tiled(grass, new Vector2(20f, 18f));
        var tree = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Level/Forest/Prefabs/ForestTree.prefab");
        for (int i = 0; i < 26; i++)
        {
            var p = new Vector3(Random.Range(-22f, 22f), 0f, Random.Range(-60f, -9f));
            if (Mathf.Abs(p.x) < 3.5f && p.z > -30f) p.x += Mathf.Sign(p.x + 0.01f) * 4f; // a path out
            var t = Object.Instantiate(tree, s.root.transform);
            t.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            t.transform.localScale = Vector3.one * Random.Range(1.3f, 2f);
        }
        // Rock lips framing the mouth.
        s.Prop(MT + "rock_set_02.prefab", new Vector3(-3.6f, -0.4f, -4.5f), new Vector3(0f, 30f, 0f), Vector3.one * 2.6f);
        s.Prop(MT + "rock_set_02.prefab", new Vector3(3.8f, -0.4f, -4.2f), new Vector3(0f, 200f, 0f), Vector3.one * 2.8f);
        s.Prop(MT + "rock_set_03.prefab", new Vector3(0f, 7.2f, -4.6f), new Vector3(180f, 10f, 0f), Vector3.one * 2.2f);
    }

    // ---------------------------------------------------------------- the road

    /// <summary>Builds the chase road in the ForestChase set; hides the set's bike and giant unless wanted (the giant frozen as at the hand-over).</summary>
    public static ChaseTrack Road(ComicStudio s, bool keepBike, bool keepGiant)
    {
        ChaseWorld.ResetOffset();
        var track = s.BuildChaseTrack();
        foreach (var go in s.scene.GetRootGameObjects())
        {
            if (go.GetComponent<BikeController>() != null && !keepBike) go.SetActive(false);
            var pursuer = go.GetComponent<PursuerController>();
            if (pursuer == null) continue;
            if (!keepGiant) { go.SetActive(false); continue; }
            // The giant exactly as the chase holds it before the start: PlaceBehind(start distance), frozen in its run cycle.
            go.transform.SetPositionAndRotation(new Vector3(0f, 0f, -ForestChaseBuilder.PursuerStartDistance), Quaternion.identity);
            var model = go.GetComponentInChildren<Animator>(true);
            if (model != null) model.enabled = false;
            var clips = ForestChaseBuilder.MechClips();
            if (clips.TryGetValue("Run", out var run)) run.SampleAnimation(model != null ? model.gameObject : go, pursuer.HeldPoseTime * run.length);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = true; s.character.Add(r); }
                else if (r.name.StartsWith("Eye")) s.character.Add(r);
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Eyes") s.anchors["eyes"] = t.position;
                if (t.name == "EyeL") s.anchors["eyeL"] = t.position;
                if (t.name == "EyeR") s.anchors["eyeR"] = t.position;
            }
        }
        return track;
    }

    /// <summary>A point on the verge at (x, z) on the track's ground.</summary>
    private static Vector3 Verge(ChaseTrack track, float x, float z) => new Vector3(x, track != null ? track.SurfaceHeight(x, z) : 0f, z);

    private static void Bushes(ComicStudio s, ChaseTrack track, Vector3 around, int count, float radius, float scale, int seed)
    {
        Random.InitState(seed);
        for (int i = 0; i < count; i++)
        {
            var bush = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Chase/ChaseBush_{i % 3}.prefab");
            float a = i * Mathf.PI * 2f / count + Random.Range(-0.3f, 0.3f);
            float r = radius * Random.Range(0.7f, 1.2f);
            float x = around.x + Mathf.Cos(a) * r, z = around.z + Mathf.Sin(a) * r * 1.4f;
            if (x < 5f) x = 5f + Random.Range(0f, 0.4f); // never on the road
            var b = Object.Instantiate(bush, s.root.transform);
            b.transform.SetPositionAndRotation(Verge(track, x, z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            b.transform.localScale = Vector3.one * scale * Random.Range(0.8f, 1.2f);
        }
    }

    /// <summary>Soft sky fill from the opposite side of the sun (a directional light, no shadows).</summary>
    public static void Fill(ComicStudio s, Vector3 focus)
    {
        s.AddLight(LightType.Directional, focus + new Vector3(-20f, 25f, -30f), focus, new Color(0.55f, 0.65f, 0.85f), 0.35f, 10f, 0f, false);
    }
}
