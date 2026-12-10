using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Renders the robot for the title screen's schematic monitors, with the comic panel studio (<see cref="ComicPanelStudio"/>):
/// every view is shot twice from the same camera, once as the normal robot ("shell") and once as its inner machinery
/// ("frame": an endoskeleton of rods, servo joints, pistons, a rib frame, a glowing power core and a head frame behind
/// the visor, built from the robot's own bones). Docs/tools/make_title_schematics.py puts the halves side by side
/// (half plating, half machinery) with grid, outlines and callouts, into Assets/Level/Title/Screens.
/// Passes go to Library/StoryRenders/title_*.
/// </summary>
public static class TitleSchematicShots
{
    [MenuItem("Platformer3D/Title/1. Render Schematic Passes (3D)")]
    public static void RenderMenu() => Debug.Log(RenderAll());

    public static string RenderAll() => ComicPanelStudio.Render(Shots());

    // Studio colours.
    private static readonly Color Steel = new Color(0.6f, 0.63f, 0.68f);
    private static readonly Color DarkSteel = new Color(0.2f, 0.22f, 0.25f);
    private static readonly Color Servo = new Color(1f, 0.52f, 0.12f);
    private static readonly Color Cable = new Color(0.07f, 0.075f, 0.085f);
    private static readonly Color Board = new Color(0.05f, 0.2f, 0.18f);
    private static readonly Color Core = new Color(0.35f, 0.9f, 1f);

    private static IEnumerable<ComicStudioShot> Shots()
    {
        // Front: the whole robot, centred, facing the camera (robot faces +Z).
        var frontCam = new Vector3(0f, 0.82f, 6.5f);
        var frontTarget = new Vector3(0f, 0.82f, 0f);
        foreach (var frame in new[] { false, true })
            yield return Shot("title_front_" + (frame ? "frame" : "shell"), 2048, 1152, frontCam, frontTarget, 17.5f, 0f, frame);

        // Three-quarter: the robot turned 35 degrees, so the depth of the machinery shows.
        foreach (var frame in new[] { false, true })
            yield return Shot("title_quarter_" + (frame ? "frame" : "shell"), 1536, 1152, frontCam, frontTarget, 17.5f, -35f, frame);

        // Head: three-quarter close-up of the head.
        var headTarget = new Vector3(0.03f, 1.16f, 0.15f);
        var headCam = headTarget + Quaternion.Euler(8f, 32f, 0f) * new Vector3(0f, 0f, 3.4f);
        foreach (var frame in new[] { false, true })
            yield return Shot("title_head_" + (frame ? "frame" : "shell"), 1536, 1152, headCam, headTarget, 21f, 0f, frame);
    }

    private static ComicStudioShot Shot(string id, int w, int h, Vector3 cam, Vector3 target, float fov, float yaw, bool frame) =>
        new ComicStudioShot
        {
            id = id, width = w, height = h, environment = null, palette = "schematic",
            camPos = cam, camTarget = target, fov = fov, far = 40f, clear = Color.black, sceneLights = 0f, grass = false,
            stage = s => Stage(s, yaw, frame),
        };

    private static void Stage(ComicStudio s, float yaw, bool frame)
    {
        var pose = ComicStudio.Pose(null, 0f, false, true); // the rig's rest pose: arms out, symmetric
        var robot = s.Robot(Vector3.zero, yaw, pose);
        s.EyeAnchors(robot);
        var bones = Bones(robot);
        foreach (var kv in bones) s.Anchor("bone_" + kv.Key, kv.Value.position);
        s.Anchor("core", CorePosition(robot));
        s.Anchor("visor", ComicStudio.PartCentre(robot, "head_screen_low"));
        s.Anchor("headTop", bones.TryGetValue("HeadTop_End", out var top) ? top.position : robot.transform.position + Vector3.up * 1.5f);
        s.Anchor("ground", robot.transform.position);

        // Lights: key from the front left, cool fill from the right, cyan rim from behind.
        s.AddLight(LightType.Directional, new Vector3(-3f, 4f, 5f), new Vector3(0f, 0.8f, 0f), new Color(1f, 0.97f, 0.92f), 1.3f, 30f, 0f, false);
        s.AddLight(LightType.Point, new Vector3(3f, 1.2f, 3f), Vector3.zero, new Color(0.55f, 0.7f, 1f), 6f, 8f, 0f, false);
        s.AddLight(LightType.Point, new Vector3(0f, 2.2f, -2.5f), Vector3.zero, new Color(0.4f, 0.9f, 1f), 8f, 6f, 0f, false);
        s.AddLight(LightType.Point, new Vector3(-2f, -0.5f, 3f), Vector3.zero, new Color(0.35f, 0.4f, 0.55f), 3f, 6f, 0f, false);

        if (!frame) return;

        // Frame: hide the plating (the visor's eye lights stay: they sit on the optic board), build the machinery.
        foreach (var r in robot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name != "head_eyes_low") r.enabled = false;
        Endoskeleton(s, robot, bones);
    }

    // ---------------------------------------------------------------- endoskeleton

    private static Dictionary<string, Transform> Bones(GameObject robot)
    {
        var d = new Dictionary<string, Transform>();
        foreach (var t in robot.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("mixamorig:")) d[t.name.Substring(10)] = t;
        return d;
    }

    private static Vector3 CorePosition(GameObject robot)
    {
        var chest = ComicStudio.PartCentre(robot, "chest_low");
        return chest + robot.transform.forward * 0.02f + Vector3.down * 0.03f;
    }

    private static float RodRadius(string bone)
    {
        if (bone.Contains("Hand") && bone != "LeftHand" && bone != "RightHand") return 0.011f; // fingers
        if (bone.Contains("Spine") || bone == "Neck") return 0.04f;
        if (bone.Contains("Leg") || bone.Contains("Foot") || bone.Contains("Toe")) return 0.032f;
        return 0.026f; // arms, shoulders
    }

    private static void Endoskeleton(ComicStudio s, GameObject robot, Dictionary<string, Transform> bones)
    {
        var parts = new List<GameObject>();
        var fwd = robot.transform.forward;
        var right = robot.transform.right;

        foreach (var kv in bones)
        {
            string name = kv.Key;
            var b = kv.Value;
            if (b.parent == null || !b.parent.name.StartsWith("mixamorig:")) continue;
            if (name == "HeadTop_End" || name.Contains("Ear") || name == "Head") continue; // the head has its own frame
            string parentName = b.parent.name.Substring(10);
            Vector3 a = b.parent.position, c = b.position;
            float len = Vector3.Distance(a, c);
            if (len < 0.015f) continue;
            float r = RodRadius(name);
            parts.Add(Rod(s, a, c, r, Steel, 0.85f, 0.65f));

            bool limb = parentName == "LeftArm" || parentName == "RightArm" || parentName == "LeftForeArm" || parentName == "RightForeArm" ||
                        parentName == "LeftUpLeg" || parentName == "RightUpLeg" || parentName == "LeftLeg" || parentName == "RightLeg";
            if (limb)
            {
                // A hydraulic piston beside the main strut: dark sleeve plus a bright inner rod.
                Vector3 dir = (c - a).normalized;
                Vector3 side = Vector3.Cross(dir, fwd).sqrMagnitude > 0.01f ? Vector3.Cross(dir, fwd).normalized : right;
                Vector3 off = side * r * 2.4f;
                Vector3 p0 = Vector3.Lerp(a, c, 0.12f) + off, p1 = Vector3.Lerp(a, c, 0.55f) + off, p2 = Vector3.Lerp(a, c, 0.88f) + off;
                parts.Add(Rod(s, p0, p1, r * 0.7f, DarkSteel, 0.6f, 0.45f));
                parts.Add(Rod(s, p1, p2, r * 0.38f, new Color(0.85f, 0.88f, 0.92f), 1f, 0.85f));
            }
        }

        // Motor housings on the limbs: a dark drum around the middle of each segment, with ribs.
        string[,] segments = { { "LeftArm", "LeftForeArm" }, { "RightArm", "RightForeArm" }, { "LeftForeArm", "LeftHand" }, { "RightForeArm", "RightHand" },
                               { "LeftUpLeg", "LeftLeg" }, { "RightUpLeg", "RightLeg" }, { "LeftLeg", "LeftFoot" }, { "RightLeg", "RightFoot" } };
        for (int i = 0; i < segments.GetLength(0); i++)
        {
            if (!bones.TryGetValue(segments[i, 0], out var from) || !bones.TryGetValue(segments[i, 1], out var to)) continue;
            bool leg = segments[i, 0].Contains("Leg");
            float hr = leg ? 0.058f : 0.044f;
            Vector3 a = from.position, c = to.position, dir = (c - a).normalized;
            parts.Add(Rod(s, Vector3.Lerp(a, c, 0.28f), Vector3.Lerp(a, c, 0.68f), hr, DarkSteel, 0.65f, 0.45f));
            for (int k = 0; k < 3; k++)
                parts.Add(Disc(s, Vector3.Lerp(a, c, 0.33f + k * 0.15f), dir, hr + 0.007f, 0.009f, Steel, 0.85f, 0.6f));
        }

        // Spine: a stack of vertebra discs from the hips to the neck.
        string[] spine = { "Hips", "Spine", "Spine1", "Spine2", "Neck" };
        for (int i = 0; i < spine.Length - 1; i++)
        {
            if (!bones.TryGetValue(spine[i], out var a) || !bones.TryGetValue(spine[i + 1], out var b)) continue;
            Vector3 dir = (b.position - a.position).normalized;
            for (int k = 0; k < 2; k++)
                parts.Add(Disc(s, Vector3.Lerp(a.position, b.position, 0.25f + k * 0.5f), dir, 0.052f, 0.022f, DarkSteel, 0.7f, 0.5f));
        }

        // Shoulder and hip housings, palm blocks.
        foreach (var name in new[] { "LeftArm", "RightArm", "LeftUpLeg", "RightUpLeg" })
            if (bones.TryGetValue(name, out var j)) parts.Add(Ball(s, j.position, name.Contains("Leg") ? 0.07f : 0.06f, DarkSteel));
        foreach (var name in new[] { "LeftHand", "RightHand" })
            if (bones.TryGetValue(name, out var hand) && bones.TryGetValue(name + "Middle1", out var knuckle))
            {
                var palm = s.Box(null, Vector3.zero, new Vector3(0.09f, 0.03f, Vector3.Distance(hand.position, knuckle.position) * 0.9f), DarkSteel, 0.7f, 0.5f);
                palm.transform.SetPositionAndRotation((hand.position + knuckle.position) * 0.5f, Quaternion.LookRotation(knuckle.position - hand.position, Vector3.up));
                parts.Add(palm);
            }

        // Joints: a ball at every bone; servo housings with orange rings at the big joints.
        string[] servos = { "LeftShoulder", "RightShoulder", "LeftArm", "RightArm", "LeftForeArm", "RightForeArm", "LeftHand", "RightHand",
                            "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg", "LeftFoot", "RightFoot", "Neck", "Hips" };
        foreach (var kv in bones)
        {
            string name = kv.Key;
            if (name == "HeadTop_End" || name.Contains("Ear") || name.EndsWith("4") || name.Contains("Toe_End")) continue;
            float r = RodRadius(name) * 1.45f;
            parts.Add(Ball(s, kv.Value.position, r, DarkSteel));
            if (System.Array.IndexOf(servos, name) < 0) continue;
            float sr = Mathf.Max(0.05f, RodRadius(name) * 2.1f);
            parts.Add(Disc(s, kv.Value.position, fwd, sr, sr * 0.55f, DarkSteel, 0.7f, 0.5f));
            parts.Add(Disc(s, kv.Value.position + fwd * sr * 0.3f, fwd, sr * 0.78f, 0.012f, Servo, 0.4f, 0.55f));
            parts.Add(Disc(s, kv.Value.position + fwd * sr * 0.33f, fwd, sr * 0.4f, 0.014f, DarkSteel, 0.8f, 0.6f));
        }

        // Torso: a rib frame of three hoops around the spine, a pelvis cradle, the power core.
        Bounds chest = PartBounds(robot, "chest_low"), pelvis = PartBounds(robot, "pelvis_low");
        for (int i = 0; i < 3; i++)
        {
            float y = chest.center.y + (i - 1) * chest.size.y * 0.27f;
            float sx = chest.size.x * (i == 2 ? 0.36f : 0.42f), sz = chest.size.z * 0.4f;
            parts.AddRange(Hoop(s, new Vector3(chest.center.x, y, chest.center.z), right, fwd, sx, sz, 0.013f, Steel, 18));
        }
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 top = chest.center + right * side * chest.size.x * 0.38f + Vector3.up * chest.size.y * 0.3f;
            Vector3 bottom = chest.center + right * side * chest.size.x * 0.3f - Vector3.up * chest.size.y * 0.3f;
            parts.Add(Rod(s, top, bottom, 0.012f, Steel, 0.85f, 0.6f));
        }
        parts.AddRange(Hoop(s, pelvis.center, right, fwd, pelvis.size.x * 0.42f, pelvis.size.z * 0.42f, 0.016f, DarkSteel, 16));

        // Back plate behind the ribs.
        var plate = s.Box(null, Vector3.zero, new Vector3(chest.size.x * 0.55f, chest.size.y * 0.62f, 0.03f), DarkSteel, 0.6f, 0.45f);
        plate.transform.SetPositionAndRotation(chest.center - fwd * chest.size.z * 0.28f, Quaternion.LookRotation(fwd, Vector3.up));
        parts.Add(plate);

        Vector3 core = CorePosition(robot);
        // Capacitor cells around the core.
        for (int k = 0; k < 4; k++)
        {
            Vector3 off = right * ((k & 1) == 0 ? -0.13f : 0.13f) + Vector3.up * ((k & 2) == 0 ? -0.07f : 0.07f) - fwd * 0.02f;
            parts.Add(Rod(s, core + off - Vector3.up * 0.04f, core + off + Vector3.up * 0.04f, 0.02f, k % 2 == 0 ? Servo : Steel, 0.5f, 0.55f));
        }
        var coreBall = Ball(s, core, 0.075f, Core);
        coreBall.GetComponent<Renderer>().sharedMaterial = ComicStudio.Emissive(Core, 2.2f);
        parts.Add(coreBall);
        parts.AddRange(Hoop(s, core, right, Vector3.up, 0.1f, 0.1f, 0.009f, Servo, 20));
        parts.AddRange(Hoop(s, core, Vector3.up, fwd, 0.1f, 0.1f, 0.009f, Steel, 20));

        // Cables from the core to the shoulders and the neck.
        foreach (var target in new[] { "LeftShoulder", "RightShoulder", "Neck" })
            if (bones.TryGetValue(target, out var t)) parts.AddRange(CableRun(s, core, t.position, 0.009f));

        // Head: a box frame inside the helmet, the optic board behind the visor, a processor and the antenna mounts.
        Bounds head = PartBounds(robot, "head_main_low");
        Vector3 hc = head.center;
        Vector3 he = new Vector3(head.size.x * 0.4f, head.size.y * 0.38f, head.size.z * 0.38f);
        parts.AddRange(BoxFrame(s, hc, right, Vector3.up, fwd, he, 0.012f, Steel));
        Vector3 visor = ComicStudio.PartCentre(robot, "head_screen_low");
        var board = s.Box(null, Vector3.zero, new Vector3(0.36f, 0.2f, 0.02f), Board, 0.2f, 0.4f);
        board.transform.SetPositionAndRotation(visor - fwd * 0.04f, Quaternion.LookRotation(fwd, Vector3.up));
        parts.Add(board);
        var chip = s.Box(null, Vector3.zero, new Vector3(0.16f, 0.12f, 0.1f), DarkSteel, 0.6f, 0.5f);
        chip.transform.SetPositionAndRotation(hc - fwd * 0.12f + Vector3.up * 0.04f, Quaternion.LookRotation(fwd, Vector3.up));
        parts.Add(chip);
        var chipLight = s.Box(null, Vector3.zero, new Vector3(0.1f, 0.02f, 0.005f), Core, 0f, 0.5f);
        chipLight.transform.SetPositionAndRotation(hc - fwd * 0.065f + Vector3.up * 0.06f, Quaternion.LookRotation(fwd, Vector3.up));
        chipLight.GetComponent<Renderer>().sharedMaterial = ComicStudio.Emissive(Core, 2f);
        parts.Add(chipLight);
        if (bones.TryGetValue("Neck", out var neck)) parts.Add(Rod(s, neck.position, hc - Vector3.up * he.y, 0.03f, Steel, 0.85f, 0.6f));
        foreach (var ear in new[] { "LeftEar", "RightEar" })
            if (bones.TryGetValue(ear, out var e))
            {
                parts.Add(Rod(s, hc, e.position, 0.02f, Steel, 0.85f, 0.6f));
                Vector3 axis = (e.position - hc).normalized;
                parts.Add(Disc(s, e.position, axis, 0.07f, 0.04f, DarkSteel, 0.7f, 0.5f));
                parts.Add(Disc(s, e.position + axis * 0.02f, axis, 0.055f, 0.012f, Servo, 0.4f, 0.55f));
            }

        // Feet: sole plates under the ankles.
        foreach (var foot in new[] { "Left", "Right" })
            if (bones.TryGetValue(foot + "Foot", out var f) && bones.TryGetValue(foot + "ToeBase", out var toe))
            {
                Vector3 mid = (f.position + toe.position) * 0.5f;
                Vector3 along = toe.position - f.position; along.y = 0f;
                if (along.sqrMagnitude < 1e-4f) along = fwd;
                var sole = s.Box(null, Vector3.zero, new Vector3(0.14f, 0.025f, along.magnitude + 0.14f), DarkSteel, 0.7f, 0.5f);
                sole.transform.SetPositionAndRotation(new Vector3(mid.x, 0.02f, mid.z), Quaternion.LookRotation(along.normalized, Vector3.up));
                parts.Add(sole);
            }

        foreach (var p in parts)
            foreach (var r in p.GetComponentsInChildren<Renderer>()) s.character.Add(r);
    }

    private static Bounds PartBounds(GameObject robot, string part)
    {
        foreach (var r in robot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == part)
            {
                var mesh = new Mesh();
                r.BakeMesh(mesh);
                var b = mesh.bounds;
                Object.DestroyImmediate(mesh);
                var m = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                var wb = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    wb.Encapsulate(m.MultiplyPoint3x4(corner));
                }
                return wb;
            }
        return new Bounds(robot.transform.position + Vector3.up * 0.7f, Vector3.one * 0.4f);
    }

    // ---------------------------------------------------------------- primitives

    private static GameObject Rod(ComicStudio s, Vector3 a, Vector3 b, float radius, Color color, float metallic, float smooth)
    {
        var go = s.Cylinder(null, Vector3.zero, Vector3.one, color, metallic, smooth);
        float len = Vector3.Distance(a, b);
        go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, (b - a).normalized));
        go.transform.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);
        return go;
    }

    private static GameObject Ball(ComicStudio s, Vector3 p, float radius, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(s.root.transform, false);
        go.transform.position = p;
        go.transform.localScale = Vector3.one * radius * 2f;
        go.GetComponent<Renderer>().sharedMaterial = ComicStudio.Lit(color, 0.75f, 0.55f);
        return go;
    }

    /// <summary>A flat cylinder (servo housing, ring) whose round face points along <paramref name="axis"/>.</summary>
    private static GameObject Disc(ComicStudio s, Vector3 p, Vector3 axis, float radius, float thickness, Color color, float metallic, float smooth)
    {
        var go = s.Cylinder(null, Vector3.zero, Vector3.one, color, metallic, smooth);
        go.transform.SetPositionAndRotation(p, Quaternion.FromToRotation(Vector3.up, axis.normalized));
        go.transform.localScale = new Vector3(radius * 2f, thickness * 0.5f, radius * 2f);
        return go;
    }

    /// <summary>An elliptical hoop of short bars in the plane of <paramref name="u"/> and <paramref name="v"/>.</summary>
    private static List<GameObject> Hoop(ComicStudio s, Vector3 c, Vector3 u, Vector3 v, float ru, float rv, float radius, Color color, int segments)
    {
        var list = new List<GameObject>();
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            Vector3 p0 = c + u * Mathf.Cos(a0) * ru + v * Mathf.Sin(a0) * rv;
            Vector3 p1 = c + u * Mathf.Cos(a1) * ru + v * Mathf.Sin(a1) * rv;
            list.Add(Rod(s, p0, p1, radius, color, 0.85f, 0.6f));
        }
        return list;
    }

    private static List<GameObject> BoxFrame(ComicStudio s, Vector3 c, Vector3 x, Vector3 y, Vector3 z, Vector3 e, float radius, Color color)
    {
        var list = new List<GameObject>();
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = c + x * e.x * ((i & 1) == 0 ? -1 : 1) + y * e.y * ((i & 2) == 0 ? -1 : 1) + z * e.z * ((i & 4) == 0 ? -1 : 1);
        for (int i = 0; i < 8; i++)
            for (int bit = 1; bit < 8; bit <<= 1)
                if ((i & bit) == 0) list.Add(Rod(s, corners[i], corners[i | bit], radius, color, 0.85f, 0.6f));
        foreach (var corner in corners) list.Add(Ball(s, corner, radius * 1.8f, DarkSteel));
        return list;
    }

    /// <summary>A sagging cable in four straight pieces.</summary>
    private static List<GameObject> CableRun(ComicStudio s, Vector3 a, Vector3 b, float radius)
    {
        var list = new List<GameObject>();
        Vector3 prev = a;
        for (int i = 1; i <= 4; i++)
        {
            float t = i / 4f;
            Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * 0.035f;
            list.Add(Rod(s, prev, p, radius, Cable, 0.1f, 0.3f));
            prev = p;
        }
        return list;
    }
}
