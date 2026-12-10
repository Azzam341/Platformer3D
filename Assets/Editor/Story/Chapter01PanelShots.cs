using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The 24 Chapter 01 comic illustrations, staged with the game's own models in the game's own levels: the lab
/// (SciFiFacility) and the forest (ForestEscape). Each shot is rendered by <see cref="ComicPanelStudio"/> into
/// Library/StoryRenders; Docs/tools/comic_stylize.py then inks and tones them into Assets/Story/Chapter01/Panels.
/// Menu: Platformer3D > Story > 4. Render Chapter 01 Panel Passes.
/// </summary>
public static class Chapter01PanelShots
{
    private const string LAB = "Assets/Scenes/SciFiFacility.unity";
    private const string FOREST = "Assets/Scenes/ForestEscape.unity";
    private const string A = "Assets/Jammo-Character/Animations/";
    private const string IDLE = A + "Default/a_Idle.anim", SCARED = A + "Default/a_Idle_Scared.anim", RUN = A + "Default/a_Running.anim";
    private const string WALK = A + "Default/a_Walking.anim", FALL = A + "Falling To Landing.anim";
    private const string GUN = "Assets/Animations/Player/GunIdle_Jammo.anim", JUMP2 = "Assets/Animations/Player/Jumping2_Jammo.anim";

    private static readonly Color Red = new Color(1f, 0.12f, 0.08f);
    private static readonly Color Cold = new Color(0.62f, 0.78f, 1f);
    private static readonly Color Moon = new Color(0.55f, 0.65f, 1f);

    [MenuItem("Platformer3D/Story/4. Render Chapter 01 Panel Passes (3D)")]
    public static void RenderMenu() => Debug.Log(ComicPanelStudio.Render(All()));

    public static string Render(params string[] ids)
    {
        var set = new HashSet<string>(ids);
        return ComicPanelStudio.Render(All(), s => set.Count == 0 || set.Contains(s.id));
    }

    private static ComicStudioShot Shot(string id, string env, int w, int h, Vector3 cam, Vector3 target, float fov, string palette, float sceneLights, System.Action<ComicStudio> stage)
    {
        return new ComicStudioShot
        {
            id = id, environment = env, width = w, height = h, camPos = cam, camTarget = target, fov = fov, palette = palette, sceneLights = sceneLights,
            stage = s =>
            {
                s.HideByName("Player", "Enemies", "EnergyBarrier", "StoryIntro", "Hazard", "Skull", "Walker", "Turret", "Bat_");
                stage?.Invoke(s);
            }
        };
    }

    public static List<ComicStudioShot> All()
    {
        var shots = new List<ComicStudioShot>();

        // ---------------------------------------------------------------- the lab
        shots.Add(Shot("ch01_01_facility", LAB, 2048, 1152, new Vector3(-13f, 5.6f, 287f), new Vector3(7f, 0.6f, 316f), 66f, "lab", 0.12f, s =>
        {
            for (int i = 0; i < 9; i++)
            {
                var c = s.Prop("Crate_01", new Vector3(Random.Range(-12f, 12f), 0f, Random.Range(292f, 318f)), new Vector3(270f, Random.Range(0f, 360f), Random.Range(-25f, 25f)));
                if (c != null && i % 3 == 0) c.transform.position += Vector3.up * 0.3f;
            }
            s.Prop("Beam_01", new Vector3(-2f, 0.3f, 305f), new Vector3(270f, 35f, 12f));
            s.AddLight(LightType.Spot, new Vector3(-6f, 7.6f, 300f), new Vector3(-6f, 0f, 302f), Red, 60f, 16f, 60f);
            s.AddLight(LightType.Spot, new Vector3(9f, 7.6f, 312f), new Vector3(8f, 0f, 314f), Cold, 70f, 16f, 38f);
            s.AddLight(LightType.Spot, new Vector3(-12f, 7.6f, 318f), new Vector3(-12f, 0f, 318f), Cold, 40f, 14f, 30f);
            s.AddLight(LightType.Point, new Vector3(14f, 2.5f, 296f), Vector3.zero, Red, 8f, 9f, 0f, false);
            s.Anchor("red1", new Vector3(-6f, 7.4f, 300f));
            s.Anchor("shaft1", new Vector3(9f, 7.4f, 312f));
        }));

        shots.Add(Shot("ch01_02_chambers", LAB, 2048, 878, new Vector3(0f, 1.6f, 87.1f), new Vector3(0f, 1.35f, 96f), 38f, "lab", 0.08f, s =>
        {
            Color[] rims = { new Color(0.3f, 0.9f, 1f), new Color(1f, 0.78f, 0.25f), new Color(0.4f, 1f, 0.5f), new Color(0.75f, 0.4f, 1f), new Color(1f, 0.5f, 0.2f), new Color(0.85f, 0.9f, 1f) };
            for (int i = 0; i < 6; i++)
            {
                float x = -5.75f + i * 2.3f;
                s.Chamber(new Vector3(x, 0f, 96f), 0f, 0.8f, 2.6f, false, rims[i]);
                var pose = ComicStudio.Pose(IDLE, 0.3f * i, false, i == 5);
                pose.companion = i == 1;
                s.Robot(new Vector3(x, 0.27f, 96f), 180f, pose);
                s.AddLight(LightType.Spot, new Vector3(x, 3.0f, 95.2f), new Vector3(x, 0.8f, 96.2f), rims[i], i == 5 ? 5f : 9f, 5f, 55f);
                s.AddLight(LightType.Point, new Vector3(x, 1.4f, 97.4f), Vector3.zero, rims[i], 2.5f, 2.2f, 0f, false);
                s.Anchor("c" + (i + 1), new Vector3(x, 1.35f, 96f));
            }
        }));

        shots.Add(Shot("ch01_03a_broken_chamber", LAB, 1536, 2048, new Vector3(1.3f, 0.75f, 86.6f), new Vector3(0f, 1.35f, 90f), 58f, "lab", 0.1f, s =>
        {
            var ch = s.Chamber(new Vector3(0f, 0f, 90f), 15f, 0.8f, 2.6f, true, new Color(0.3f, 0.6f, 1f));
            for (int i = 0; i < 18; i++)
            {
                var shard = s.Box(null, new Vector3(Random.Range(-1.6f, 1.8f), 0.02f, Random.Range(87.5f, 91.5f)), new Vector3(Random.Range(0.05f, 0.25f), 0.01f, Random.Range(0.05f, 0.2f)), new Color(0.75f, 0.88f, 1f), 0f, 0.95f);
                shard.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }
            for (int i = 0; i < 4; i++)
            {
                var cable = s.Cylinder(ch, new Vector3(Random.Range(-0.4f, 0.4f), 2.15f, Random.Range(-0.4f, 0.4f)), new Vector3(0.04f, Random.Range(0.3f, 0.6f), 0.04f), new Color(0.08f, 0.08f, 0.09f), 0.2f, 0.3f);
                cable.transform.localRotation = Quaternion.Euler(Random.Range(-25f, 25f), 0f, Random.Range(-25f, 25f));
            }
            s.AddLight(LightType.Spot, new Vector3(0f, 4f, 90f), new Vector3(0f, 0f, 90f), Cold, 18f, 7f, 60f);
            s.AddLight(LightType.Point, new Vector3(-1.5f, 1.2f, 93f), Vector3.zero, Red, 6f, 6f, 0f, false);
            s.Anchor("center", new Vector3(0f, 1.3f, 90f));
        }));

        shots.Add(Shot("ch01_03b_sparks", LAB, 1536, 1536, new Vector3(0.6f, 1.25f, 127.2f), new Vector3(0f, 1.3f, 130f), 50f, "lab", 0.1f, s =>
        {
            s.Prop("Wall_Console_01_Large", new Vector3(0f, 0f, 130f), new Vector3(270f, 180f, 0f));
            var panel = s.Box(null, new Vector3(0f, 1.3f, 129.75f), new Vector3(1.1f, 0.75f, 0.12f), new Color(0.12f, 0.13f, 0.15f), 0.6f, 0.4f);
            panel.transform.rotation = Quaternion.Euler(0f, 0f, 8f);
            for (int i = 0; i < 7; i++)
            {
                var cable = s.Cylinder(null, new Vector3(Random.Range(-0.45f, 0.45f), Random.Range(0.6f, 1.0f), 129.6f), new Vector3(0.035f, Random.Range(0.25f, 0.5f), 0.035f), i % 2 == 0 ? new Color(0.6f, 0.08f, 0.06f) : new Color(0.05f, 0.05f, 0.06f), 0.2f, 0.3f);
                cable.transform.rotation = Quaternion.Euler(Random.Range(-35f, 35f), 0f, Random.Range(-40f, 40f));
            }
            s.AddLight(LightType.Point, new Vector3(0.25f, 1.15f, 129.3f), Vector3.zero, new Color(0.7f, 0.9f, 1f), 1.6f, 2f, 0f, false);
            s.AddLight(LightType.Spot, new Vector3(-1.5f, 3f, 127f), new Vector3(0f, 1.2f, 130f), Red, 10f, 8f, 50f);
            s.Anchor("sparks", new Vector3(0.25f, 1.12f, 129.62f));
        }));

        shots.Add(Shot("ch01_03c_door", LAB, 1536, 2048, new Vector3(-10.2f, 1.1f, 19.4f), new Vector3(-15.3f, 1.9f, 19.7f), 52f, "lab", 0.12f, s =>
        {
            for (int i = 0; i < 8; i++)
            {
                var d = s.Box(null, new Vector3(Random.Range(-14.6f, -12.5f), 0.05f, Random.Range(18f, 21.5f)), new Vector3(Random.Range(0.1f, 0.5f), Random.Range(0.04f, 0.15f), Random.Range(0.1f, 0.4f)), new Color(0.3f, 0.32f, 0.36f), 0.7f, 0.4f);
                d.transform.rotation = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
            }
            s.AddLight(LightType.Spot, new Vector3(-12.5f, 6f, 19.6f), new Vector3(-15f, 1.5f, 19.6f), Red, 30f, 10f, 60f);
            s.AddLight(LightType.Point, new Vector3(-16.8f, 1.8f, 19.6f), Vector3.zero, Cold, 8f, 6f, 0f, false);
            s.Anchor("door", new Vector3(-15.3f, 1.9f, 19.65f));
        }));

        shots.Add(Shot("ch01_03d_corridor", LAB, 2048, 878, new Vector3(0f, 1.55f, 66f), new Vector3(0f, 1.5f, 110f), 36f, "lab", 0.2f, s =>
        {
            s.Prop("Crate_01", new Vector3(1.6f, 0f, 77f), new Vector3(270f, 25f, 18f));
            s.Prop("Crate_01", new Vector3(-1.9f, 0f, 84f), new Vector3(270f, 70f, 0f));
            s.Prop("Beam_01", new Vector3(0.3f, 0.2f, 90f), new Vector3(270f, 80f, 20f));
            s.AddLight(LightType.Point, new Vector3(0f, 3f, 104f), Vector3.zero, Cold, 12f, 10f, 0f, false);
            s.Anchor("farlight", new Vector3(0f, 3f, 104f));
        }));

        shots.Add(Shot("ch01_04_last_one", LAB, 2048, 1152, new Vector3(0.25f, 1.5f, 125.5f), new Vector3(0f, 1.38f, 128f), 40f, "lab", 0.06f, s =>
        {
            s.Chamber(new Vector3(0f, 0f, 128f), 0f, 0.85f, 2.6f);
            var pose = ComicStudio.Pose(IDLE, 0.5f, false, false);
            pose.bones["Neck"] = new Vector3(14f, 0f, 0f);
            pose.bones["Head"] = new Vector3(10f, 0f, 0f);
            var robot = s.Robot(new Vector3(0f, 0.27f, 128f), 180f, pose);
            s.EyeAnchors(robot);
            Vector3 eyes = s.anchors["eyes"];
            s.shot.camPos = eyes + new Vector3(0.22f, -0.05f, -2.7f);
            s.shot.camTarget = eyes + new Vector3(0f, -0.12f, 0f);
            s.AddLight(LightType.Spot, new Vector3(0f, 3.2f, 128.3f), new Vector3(0f, 0.5f, 127.8f), Cold, 4f, 5f, 50f);
            s.AddLight(LightType.Spot, new Vector3(0.8f, 2.5f, 130f), new Vector3(0f, 1.3f, 128f), Cold, 6f, 5f, 40f);
            s.AddLight(LightType.Point, new Vector3(4f, 2f, 136f), Vector3.zero, Red, 5f, 9f, 0f, false);
        }));

        shots.Add(Shot("ch01_05a_monitor", LAB, 2048, 1536, new Vector3(11.6f, 1.6f, 4.9f), new Vector3(14.7f, 1.78f, 6f), 44f, "alert", 0.06f, s =>
        {
            var mon = new GameObject("Monitor").transform;
            mon.SetParent(s.root.transform, false);
            mon.SetPositionAndRotation(new Vector3(14.6f, 1.8f, 6f), Quaternion.Euler(0f, 90f, 0f));
            s.Box(mon, Vector3.zero, new Vector3(1.7f, 1.05f, 0.12f), new Color(0.12f, 0.13f, 0.15f), 0.6f, 0.5f);
            var screen = s.Box(mon, new Vector3(0f, 0.02f, -0.065f), new Vector3(1.5f, 0.85f, 0.01f), Color.red);
            screen.GetComponent<Renderer>().sharedMaterial = ComicStudio.Emissive(new Color(1f, 0.08f, 0.05f), 2.2f);
            s.Box(mon, new Vector3(0f, -0.75f, 0.02f), new Vector3(0.12f, 0.5f, 0.1f), new Color(0.12f, 0.13f, 0.15f), 0.6f, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                var cable = s.Cylinder(mon, new Vector3(-0.5f + i * 0.3f, -0.9f, 0.05f), new Vector3(0.03f, 0.35f, 0.03f), new Color(0.05f, 0.05f, 0.06f), 0.2f, 0.3f);
                cable.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-20f, 20f));
            }
            s.AddLight(LightType.Point, new Vector3(13.9f, 1.8f, 6f), Vector3.zero, Red, 6f, 5f, 0f, false);
            s.Anchor("screen", new Vector3(14.53f, 1.82f, 6f));
        }));

        shots.Add(Shot("ch01_05b_awakening", LAB, 1536, 2048, new Vector3(6.9f, 0.45f, 121.1f), new Vector3(6f, 1.35f, 123.6f), 56f, "alert", 0.08f, s =>
        {
            s.Chamber(new Vector3(6f, 0f, 124.4f), 0f, 0.85f, 2.6f, false, new Color(0.35f, 0.8f, 1f));
            foreach (var r in s.excluded) r.gameObject.SetActive(false); // the glass has slid away
            s.excluded.Clear();
            var pose = ComicStudio.Pose(WALK, 0.25f, false, true);
            pose.bones["RightArm"] = new Vector3(0f, 0f, -55f);
            pose.bones["RightForeArm"] = new Vector3(0f, -30f, 0f);
            var robot = s.Robot(new Vector3(6f, 0.1f, 123.5f), 180f, pose);
            s.EyeAnchors(robot);
            s.AddLight(LightType.Spot, new Vector3(6f, 3.2f, 124.6f), new Vector3(6f, 0f, 124f), Cold, 9f, 5f, 55f);
            s.AddLight(LightType.Spot, new Vector3(3f, 6f, 121f), new Vector3(6f, 0.5f, 123.5f), Red, 35f, 10f, 55f);
            s.AddLight(LightType.Point, new Vector3(9f, 2f, 126f), Vector3.zero, Red, 6f, 6f, 0f, false);
            s.Anchor("mist", new Vector3(6f, 0.25f, 123.4f));
        }));

        shots.Add(Shot("ch01_06_guards", LAB, 2048, 1152, new Vector3(0.3f, 1.45f, 71.3f), new Vector3(0f, 1.3f, 76f), 44f, "alert", 0.08f, s =>
        {
            var glass = s.Box(null, new Vector3(0f, 1.6f, 74f), new Vector3(5.8f, 3.2f, 0.05f), Color.white);
            glass.GetComponent<Renderer>().sharedMaterial = ComicStudio.Lit(new Color(0.6f, 0.75f, 0.85f, 0.12f), 0f, 0.95f, true);
            s.excluded.Add(glass.GetComponent<Renderer>());
            s.Box(null, new Vector3(0f, 3.25f, 74f), new Vector3(6f, 0.15f, 0.2f), new Color(0.25f, 0.27f, 0.3f), 0.7f, 0.5f);
            s.Box(null, new Vector3(-0.95f, 1.6f, 74f), new Vector3(0.1f, 3.2f, 0.18f), new Color(0.25f, 0.27f, 0.3f), 0.7f, 0.5f);
            s.Guard(new Vector3(-1.5f, 0f, 76.3f), 185f, 0.2f);
            s.Guard(new Vector3(0.35f, 0f, 77.1f), 178f, 0.5f);
            s.Guard(new Vector3(1.8f, 0f, 76.1f), 172f, 0.8f);
            s.AddLight(LightType.Spot, new Vector3(0f, 3.6f, 80f), new Vector3(0f, 1.2f, 75f), Red, 40f, 10f, 70f);
            s.AddLight(LightType.Point, new Vector3(0f, 2.5f, 79f), Vector3.zero, Red, 8f, 8f, 0f, false);
            s.Anchor("glass", new Vector3(0f, 1.6f, 74f));
        }));

        shots.Add(Shot("ch01_07a_advance", LAB, 2048, 878, new Vector3(0.3f, 0.2f, 72.2f), new Vector3(0f, 0.55f, 74.8f), 66f, "alert", 0.08f, s =>
        {
            s.Guard(new Vector3(-1.2f, 0f, 73.6f), 182f, 0.1f, "Assets/Animations/Player/Walking.fbx");
            s.Guard(new Vector3(0.6f, 0f, 75.2f), 178f, 0.55f, "Assets/Animations/Player/Walking.fbx");
            s.Guard(new Vector3(2.0f, 0f, 77f), 176f, 0.3f, "Assets/Animations/Player/Walking.fbx");
            s.AddLight(LightType.Spot, new Vector3(0f, 3.5f, 82f), new Vector3(0f, 0.5f, 74f), Red, 45f, 12f, 70f);
        }));

        shots.Add(Shot("ch01_07b_door_slam", LAB, 1536, 2048, new Vector3(-1.9f, 0.6f, 102.4f), new Vector3(0.1f, 1.5f, 108.6f), 56f, "alert", 0.1f, s =>
        {
            var door = new GameObject("BlastDoor").transform;
            door.SetParent(s.root.transform, false);
            door.position = new Vector3(0f, 0.55f, 109.4f);
            s.Box(door, new Vector3(0f, 1.9f, 0f), new Vector3(6.2f, 3.8f, 0.4f), new Color(0.3f, 0.32f, 0.35f), 0.8f, 0.45f);
            s.Box(door, new Vector3(0f, 0.22f, -0.21f), new Vector3(6.2f, 0.42f, 0.02f), new Color(0.95f, 0.75f, 0.1f), 0.1f, 0.4f);
            for (int i = 0; i < 9; i++)
            {
                var stripe = s.Box(door, new Vector3(-2.8f + i * 0.7f, 0.22f, -0.225f), new Vector3(0.22f, 0.5f, 0.01f), new Color(0.05f, 0.05f, 0.05f));
                stripe.transform.localRotation = Quaternion.Euler(0f, 0f, 40f);
            }
            var pose = ComicStudio.Pose(RUN, 0.3f, false, true);
            s.Robot(new Vector3(-0.2f, 0f, 106.1f), 4f, pose);
            s.AddLight(LightType.Spot, new Vector3(0f, 4f, 104f), new Vector3(0f, 0.5f, 108f), Red, 30f, 10f, 70f);
            s.AddLight(LightType.Point, new Vector3(0f, 0.4f, 108.8f), Vector3.zero, new Color(1f, 0.7f, 0.3f), 6f, 4f, 0f, false);
            s.Anchor("impact", new Vector3(0f, 0.55f, 109.2f));
        }, roll: -9f));

        shots.Add(Shot("ch01_07c_explosion", LAB, 2048, 1152, new Vector3(5.4f, 1.25f, 47.4f), new Vector3(8.9f, 1.15f, 50.3f), 52f, "alert", 0.12f, s =>
        {
            var pose = ComicStudio.Pose(FALL, 0.12f, false, true);
            pose.bones["LeftArm"] = new Vector3(0f, 0f, 40f);
            pose.bones["RightArm"] = new Vector3(0f, 0f, -50f);
            s.Robot(new Vector3(8.2f, 0.55f, 50f), 250f, pose, new Vector3(0f, 0f, 32f));
            s.AddLight(LightType.Point, new Vector3(10.1f, 1.5f, 49.3f), Vector3.zero, new Color(1f, 0.6f, 0.2f), 30f, 12f, 0f, false);
            s.Anchor("blast", new Vector3(10.3f, 1.5f, 49.1f));
        }));

        shots.Add(Shot("ch01_07d_glass", LAB, 1536, 1536, new Vector3(0.35f, 1.2f, 89.7f), new Vector3(0f, 1.25f, 92.1f), 60f, "lab", 0.15f, s =>
        {
            var pose = ComicStudio.Pose(JUMP2, 0.35f, false, true);
            pose.bones["LeftArm"] = new Vector3(0f, 0f, 60f);
            var robot = s.Robot(new Vector3(0f, 0.75f, 92.3f), 165f, pose, new Vector3(12f, 0f, -22f));
            s.EyeAnchors(robot);
            s.AddLight(LightType.Spot, new Vector3(0f, 3.5f, 95.5f), new Vector3(0f, 1f, 92f), Cold, 30f, 8f, 60f);
            s.AddLight(LightType.Point, new Vector3(1.2f, 1.5f, 89.5f), Vector3.zero, Cold, 3f, 4f, 0f, false);
            s.Anchor("impact", new Vector3(0.1f, 1.3f, 91.3f));
        }));

        shots.Add(Shot("ch01_07e_run", LAB, 2048, 878, new Vector3(7.9f, 0.95f, 51.2f), new Vector3(11.4f, 0.9f, 52.4f), 40f, "lab", 0.15f, s =>
        {
            var pose = ComicStudio.Pose(RUN, 0.15f, false, true);
            var robot = s.Robot(new Vector3(11.4f, 0f, 52f), 0f, pose);
            s.EyeAnchors(robot);
            s.AddLight(LightType.Spot, new Vector3(8f, 3f, 49f), new Vector3(11.4f, 1f, 52f), Cold, 25f, 9f, 50f);
            s.AddLight(LightType.Spot, new Vector3(11f, 1.5f, 42f), new Vector3(11.4f, 1f, 52f), new Color(1f, 0.95f, 0.8f), 30f, 14f, 22f);
            s.Anchor("chest", ComicStudio.Bone(robot, "Spine1"));
            s.Anchor("beam", new Vector3(11f, 1.5f, 42f));
        }));

        // ---------------------------------------------------------------- the forest
        shots.Add(Shot("ch01_08_escape", FOREST, 2048, 1152, new Vector3(1.9f, 1.05f, 9.6f), new Vector3(0f, 1.6f, 1.4f), 50f, "night", 0.1f, s =>
        {
            float g = s.GroundY(0f, 2.4f);
            var pose = ComicStudio.Pose(WALK, 0.45f, false, true);
            var robot = s.Robot(new Vector3(0f, g, 2.4f), 10f, pose);
            s.EyeAnchors(robot);
            s.AddLight(LightType.Directional, new Vector3(0f, 30f, 40f), new Vector3(0f, 0f, 0f), Moon, 0.45f);
            s.AddLight(LightType.Point, new Vector3(0f, 3.4f, 0.8f), Vector3.zero, Red, 10f, 9f, 0f, false);
            s.AddLight(LightType.Spot, new Vector3(0f, 2f, -2f), new Vector3(0f, 1f, 3f), new Color(1f, 0.95f, 0.85f), 12f, 8f, 60f);
            s.Anchor("redlight", new Vector3(0f, 3.4f, 0.6f));
            s.Anchor("door", new Vector3(0f, 1.6f, -0.2f));
        }));

        shots.Add(Shot("ch01_09_forest", FOREST, 2048, 878, new Vector3(-3f, 1.6f, 50f), new Vector3(0f, 2.4f, 4f), 46f, "forest", 0.35f, s =>
        {
            float g = s.GroundY(-1.2f, 38.5f);
            float gc = s.GroundY(-3f, 50f);
            s.shot.camPos = new Vector3(-3f, gc + 1.6f, 50f);
            s.shot.camTarget = new Vector3(0f, s.GroundY(0f, 4f) + 2.4f, 4f);
            var robot = s.Robot(new Vector3(-1.2f, g, 38.5f), 8f, ComicStudio.Pose(RUN, 0.35f, false, true));
            s.Anchor("robot", ComicStudio.Bone(robot, "Spine1"));
            s.Anchor("lab", new Vector3(0f, 3f, -2f));
            s.AddLight(LightType.Directional, new Vector3(0f, 20f, 80f), Vector3.zero, new Color(1f, 0.72f, 0.5f), 0.6f);
        }));

        shots.Add(Shot("ch01_10a_look_back", FOREST, 1536, 2048, new Vector3(-1.25f, 1.25f, 60.1f), new Vector3(0.45f, 1.05f, 62.1f), 44f, "forest", 0.3f, s =>
        {
            float g = s.GroundY(0.5f, 62f);
            var pose = ComicStudio.Pose(SCARED, 1.0f, false, true);
            pose.bones["Spine2"] = new Vector3(0f, -22f, 0f);
            pose.bones["Neck"] = new Vector3(0f, -40f, 0f);
            pose.bones["Head"] = new Vector3(0f, -35f, 0f);
            s.shot.grass = false;
            var robot = s.Robot(new Vector3(0.5f, g, 62f), 0f, pose);
            s.EyeAnchors(robot);
            s.shot.camPos = new Vector3(-1.25f, g + 1.25f, 60.1f);
            s.shot.camTarget = new Vector3(0.45f, g + 1.05f, 62.1f);
            s.AddLight(LightType.Spot, new Vector3(-3f, 3f, 58f), new Vector3(0.5f, g + 1f, 62f), Cold, 18f, 9f, 45f);
            s.AddLight(LightType.Spot, new Vector3(3f, 2.5f, 66f), new Vector3(0.5f, g + 1f, 62f), new Color(0.6f, 0.9f, 0.7f), 10f, 9f, 45f);
        }));

        shots.Add(Shot("ch01_10b_pursuer", FOREST, 2048, 878, new Vector3(0.2f, 1.7f, 72f), new Vector3(0f, 2.6f, 26f), 40f, "forest", 0.12f, s =>
        {
            float gc = s.GroundY(0.2f, 72f), ge = s.GroundY(1.8f, 30f);
            s.shot.camPos = new Vector3(0.2f, gc + 1.7f, 72f);
            s.shot.camTarget = new Vector3(0f, ge + 2.6f, 26f);
            s.Anchor("eye", new Vector3(1.8f, ge + 3.4f, 30f));
            s.Anchor("beamEnd", new Vector3(-5f, 0f, 48f));
            s.AddLight(LightType.Spot, new Vector3(1.8f, ge + 3.4f, 30f), new Vector3(-5f, ge, 48f), new Color(0.85f, 0.92f, 1f), 60f, 40f, 16f);
        }));

        // The fallen companion: one staging used by four shots, framed differently.
        shots.Add(Shot("ch01_11_remains", FOREST, 2048, 1152, Vector3.zero, Vector3.zero, 48f, "forest", 0.3f, s => Remains(s, "wide")));
        shots.Add(Shot("ch01_11e_face", FOREST, 1536, 1536, Vector3.zero, Vector3.zero, 40f, "forest", 0.3f, s => Remains(s, "face")));
        shots.Add(Shot("ch01_12a_reach", FOREST, 2048, 1152, Vector3.zero, Vector3.zero, 50f, "forest", 0.3f, s => Remains(s, "reach")));

        shots.Add(Shot("ch01_12b_powered", FOREST, 1536, 1536, Vector3.zero, Vector3.zero, 36f, "forest", 0.1f, s =>
        {
            float g = s.GroundY(3f, 30f);
            s.shot.grass = false;
            var robot = s.Robot(new Vector3(3f, g, 30f), 90f, ComicStudio.Pose(GUN, 0.4f, true, true));
            Vector3 gun = GunCentre(robot);
            Vector3 right = robot.transform.right, fwd = robot.transform.forward;
            s.shot.camPos = gun + right * 0.9f + Vector3.up * 0.06f - fwd * 0.28f;
            s.shot.camTarget = gun + fwd * 0.02f + Vector3.up * 0.03f;
            s.Anchor("cell", gun + Vector3.up * 0.07f);
            s.Anchor("rings", gun + fwd * 0.18f);
            s.Anchor("muzzle", ComicStudio.Muzzle(robot));
            s.AddLight(LightType.Point, gun + Vector3.up * 0.25f - right * 0.2f, Vector3.zero, new Color(0.4f, 0.85f, 1f), 1.2f, 1.2f, 0f, false);
            s.AddLight(LightType.Spot, gun + right * 1.5f + Vector3.up * 1.5f, gun, Cold, 10f, 5f, 40f);
        }));

        shots.Add(Shot("ch01_13_first_shot", FOREST, 2048, 1152, Vector3.zero, Vector3.zero, 54f, "forest", 0.25f, s =>
        {
            float g = s.GroundY(0f, 80f);
            var robot = s.Robot(new Vector3(0f, g, 80f), 60f, ComicStudio.Pose(GUN, 0.4f, true, true));
            Vector3 chest = ComicStudio.Bone(robot, "Spine2");
            s.shot.camPos = robot.transform.position + Quaternion.Euler(0f, 12f, 0f) * new Vector3(0f, 0f, 1.55f) + new Vector3(0f, 0.25f, 0f);
            s.shot.grass = false;
            s.shot.camTarget = chest + Vector3.up * 0.1f + robot.transform.forward * 0.35f;
            s.EyeAnchors(robot);
            s.Anchor("muzzle", ComicStudio.Muzzle(robot));
            s.Anchor("gun", GunCentre(robot));
            s.Anchor("face", ComicStudio.Bone(robot, "Head"));
            s.AddLight(LightType.Point, ComicStudio.Muzzle(robot) + robot.transform.forward * 0.2f, Vector3.zero, new Color(0.45f, 0.8f, 1f), 14f, 6f, 0f, false);
            s.AddLight(LightType.Spot, robot.transform.position + new Vector3(2f, 3f, -1.5f), chest, Cold, 12f, 8f, 45f);
        }));
        return shots;
    }

    private static ComicStudioShot Shot(string id, string env, int w, int h, Vector3 cam, Vector3 target, float fov, string palette, float sceneLights, System.Action<ComicStudio> stage, float roll)
    {
        var s = Shot(id, env, w, h, cam, target, fov, palette, sceneLights, stage);
        s.roll = roll;
        return s;
    }

    private static Vector3 GunCentre(GameObject robot)
    {
        foreach (var t in robot.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Blaster"))
            {
                Bounds b = new Bounds(t.position, Vector3.zero); bool first = true;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
                return b.center;
            }
        return robot.transform.position + Vector3.up;
    }

    /// <summary>The destroyed companion in a forest clearing (left arm torn off, head turned, the blaster beside it).</summary>
    private static void Remains(ComicStudio s, string framing)
    {
        const float X = 1.6f, Z = 46f;
        float g = s.GroundY(X, Z);
        var pose = ComicStudio.Pose(IDLE, 0.2f, false, false);
        pose.companion = true;
        pose.bones["Neck"] = new Vector3(0f, 35f, 0f);
        pose.bones["RightArm"] = new Vector3(0f, 0f, -35f);
        pose.bones["LeftUpLeg"] = new Vector3(-12f, 0f, 8f);
        var body = s.Robot(new Vector3(X, g + 0.32f, Z), 100f, pose, new Vector3(-82f, 0f, 0f));
        // Tear the left arm off: move the shoulder bone away from the body and lay it down.
        Transform arm = null;
        foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name == "mixamorig:LeftArm") arm = t;
        if (arm != null)
        {
            arm.position = new Vector3(X - 0.95f, g + 0.12f, Z - 0.55f);
            arm.rotation = Quaternion.Euler(0f, 200f, 85f);
        }
        Vector3 torso = ComicStudio.Bone(body, "Spine1");
        Vector3 head = ComicStudio.Bone(body, "Head");
        Vector3 hand = ComicStudio.Bone(body, "LeftHand");
        Vector3 gunPos = new Vector3(X + 1.25f, g + 0.05f, Z - 0.35f);
        var blaster = s.Blaster(gunPos, new Vector3(0f, 35f, 92f), 1.15f);
        // Undergrowth over the body: copies of the forest's own bushes.
        GameObject bush = null;
        foreach (var go in s.scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (bush == null && t.name.StartsWith("Bush") && t.GetComponent<MeshRenderer>() != null) bush = t.gameObject;
        if (bush != null)
        {
            Vector3[] spots = { new Vector3(X + 0.35f, g, Z + 0.55f), new Vector3(X - 0.6f, g, Z + 0.4f), new Vector3(X + 0.1f, g, Z - 0.9f) };
            foreach (var p in spots)
            {
                var b = Object.Instantiate(bush, s.root.transform);
                b.transform.position = p;
                b.transform.localScale = bush.transform.lossyScale * 0.55f;
            }
        }
        s.Anchor("hand", hand);
        s.Anchor("torso", torso);
        s.Anchor("face", head);
        s.Anchor("weapon", blaster != null ? blaster.transform.position : gunPos);
        s.Anchor("glint", hand + Vector3.up * 0.05f);
        s.AddLight(LightType.Spot, new Vector3(X - 2f, g + 7f, Z - 2f), new Vector3(X, g, Z), new Color(0.85f, 0.95f, 0.8f), 22f, 12f, 35f);

        switch (framing)
        {
            case "wide":
                s.shot.camPos = new Vector3(X - 0.6f, g + 2.6f, Z - 2.7f);
                s.shot.camTarget = new Vector3(X + 0.1f, g + 0.1f, Z - 0.15f);
                break;
            case "face":
                s.shot.camPos = head + new Vector3(-0.35f, 0.95f, -0.55f);
                s.shot.camTarget = head;
                break;
            case "reach":
            {
                s.shot.grass = false;
                var reach = ComicStudio.Pose(IDLE, 0.5f, false, true);
                reach.bones["Spine"] = new Vector3(18f, 0f, 0f);
                reach.bones["Spine1"] = new Vector3(15f, 0f, 0f);
                reach.bones["Spine2"] = new Vector3(10f, 0f, 0f);
                reach.bones["RightArm"] = new Vector3(-45f, 0f, 30f);
                reach.bones["RightForeArm"] = new Vector3(0f, 0f, 20f);
                var me = s.Robot(new Vector3(X + 1.05f, g, Z - 1.25f), 10f, reach);
                Vector3 shoulder = ComicStudio.Bone(me, "RightShoulder");
                s.shot.camPos = shoulder + new Vector3(0.45f, 0.95f, -1.35f);
                s.shot.camTarget = gunPos + new Vector3(-0.1f, 0.05f, 0.1f);
                s.Anchor("myhand", ComicStudio.Bone(me, "RightHand"));
                break;
            }
        }
    }
}
