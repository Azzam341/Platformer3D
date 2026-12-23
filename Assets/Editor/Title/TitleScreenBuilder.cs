using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Builds the 3D title screen in Assets/Scenes/TitleScreen.unity: a dark corner of the lab where pod 06 stands broken
/// open (shattered glass tube, fallen strut, hanging cables that spark, mist, a puddle of coolant), with a bank of
/// monitors behind it showing the robot's schematics (half plating, half machinery: make_title_schematics.py) and
/// lab readouts. A slow camera drifts across the set (TitleCameraDrift) behind the menu: Play, Levels (level select,
/// 2026-12-15), Controls, Settings, Quit.
///
///   1. Render Schematic Passes (TitleSchematicShots) → Library/StoryRenders/title_*
///   (then)  py -3.13 Docs/tools/make_title_schematics.py &lt;project&gt; → Assets/Level/Title/Screens
///   2. Build Title Scene → backs up the scene to Docs/backups, removes everything but the EventSystem and rebuilds.
/// Generated assets (materials, meshes, volume profile, UI gradient) live in Assets/Level/Title and are updated in
/// place, so their GUIDs stay stable.
/// </summary>
public static class TitleScreenBuilder
{
    private const string ScenePath = "Assets/Scenes/TitleScreen.unity";
    private const string Root = "Assets/Level/Title";
    private const string ScreensDir = Root + "/Screens";
    private const string MatDir = Root + "/Materials";
    private const string MeshDir = Root + "/Meshes";
    private const string ProfilePath = Root + "/TitleVolumeProfile.asset";
    private const string GradientPath = Root + "/UI/title_shade.png";
    private const string Kit = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/Prefabs/";
    private const string LiberationGuid = "8f586378b4e144a9851e7b34d9b748ee";
    private const string AntonPath = "Assets/Story/Shared/Fonts/Anton SDF.asset";
    private const string HumPath = "Assets/Audio/Story/story_lab_hum_loop.wav";
    private const string SparkPath = "Assets/Audio/Story/story_spark.wav";
    private const string MistPath = "Assets/Story/Shared/Textures/fx_mist.png";

    // Set layout (metres). Room: x -6..6, z 0..12, two storeys; the camera looks north from z ~1.5.
    private static readonly Vector3 PodPos = new Vector3(3.0f, 0f, 6.8f);
    private const float PodRadius = 0.85f, PodBase = 0.3f, PodTop = 3.05f;
    private static readonly Vector3 BankCentre = new Vector3(0.45f, 0f, 10f);

    // Palette.
    private static readonly Color Cyan = new Color(0.35f, 0.88f, 1f);
    private static readonly Color Red = new Color(1f, 0.12f, 0.08f);
    private static readonly Color Orange = new Color(1f, 0.55f, 0.2f);
    private static readonly Color Metal = new Color(0.3f, 0.33f, 0.37f);
    private static readonly Color DarkMetal = new Color(0.09f, 0.1f, 0.115f);

    private static StringBuilder report;

    [MenuItem("Platformer3D/Title/2. Build Title Scene (backs up and replaces the title)")]
    public static void BuildMenu() => Debug.Log(Build());

    public static string Build()
    {
        report = new StringBuilder("TitleScreenBuilder.Build\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return report.Append("  STOP: the open scene has unsaved changes; save it first.").ToString();
        foreach (var n in new[] { "front", "quarter", "head", "roster", "data" })
            if (!File.Exists($"{ScreensDir}/title_screen_{n}.png"))
                return report.Append($"  STOP: {ScreensDir}/title_screen_{n}.png missing. Run Title > 1, then make_title_schematics.py.").ToString();

        EnsureFolder(Root); EnsureFolder(MatDir); EnsureFolder(MeshDir); EnsureFolder(Root + "/UI");
        ConfigureScreenTextures();
        string previous = active.path;

        // Back up, open, clear (the EventSystem is kept: input module + UIJoystickSubmit).
        Directory.CreateDirectory("Docs/backups");
        string backup = $"Docs/backups/TitleScreen_{System.DateTime.Now:yyyyMMdd_HHmmss}.unity";
        File.Copy(ScenePath, backup, true);
        report.AppendLine("  scene backup: " + backup);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        string gameScene = "SciFiFacility";
        var oldTitle = Object.FindAnyObjectByType<TitleScreen>();
        if (oldTitle != null) gameScene = new SerializedObject(oldTitle).FindProperty("gameScene").stringValue;
        EventSystem eventSystem = null;
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.GetComponent<EventSystem>() != null) { eventSystem = go.GetComponent<EventSystem>(); continue; }
            Object.DestroyImmediate(go);
        }
        if (eventSystem == null)
        {
            var es = new GameObject("EventSystem");
            eventSystem = es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
            es.AddComponent<UIJoystickSubmit>();
        }

        BuildRoom();
        BuildPod();
        BuildMonitorBank();
        BuildProps();
        BuildLighting();
        var cam = BuildCamera();
        BuildVolume();
        BuildAudio();
        BuildUI(gameScene);

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        report.AppendLine($"  saved={saved}; TitleScreen.gameScene '{gameScene}'");
        if (!string.IsNullOrEmpty(previous) && previous != ScenePath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return report.ToString();
    }

    // ================================================================ room

    private static void BuildRoom()
    {
        var set = new GameObject("Set").transform;
        float x0 = -6f, z0 = 0f;
        int cx = 2, cz = 2;
        float x1 = x0 + 6f * cx, z1 = z0 + 6f * cz;
        // Floors (pivot on the tile's max-X/min-Z corner); rounded tiles in the two back corners.
        for (int i = 0; i < cx; i++)
            for (int j = 0; j < cz; j++)
            {
                if (j == cz - 1 && i == 0) { Kit_("Floors/Floor_Angle_01_6x6", set, new Vector3(x0, 0f, z1), 180f); continue; }
                if (j == cz - 1 && i == cx - 1) { Kit_("Floors/Floor_Angle_01_6x6", set, new Vector3(x1, 0f, z1), 270f); continue; }
                Kit_(i == 1 && j == 1 ? "Floors/Floor_Squared_02_6x6" : "Floors/Floor_Squared_01_6x6", set, new Vector3(x0 + 6f * i + 6f, 0f, z0 + 6f * j), 0f);
            }
        string[] west = { "Wall_Up_01_Long", "Wall_Simple_01_Long" }, east = { "Wall_Simple_02_Long", "Wall_Up_01_Long" };
        string[] north = { "Wall_Simple_04_Long", "Wall_Simple_04_Long" }, upper = { "Porthole_01_Long", "Wall_Cube_01_Long" };
        for (int layer = 0; layer < 2; layer++)
        {
            float y = 4f * layer;
            for (int j = 0; j < cz; j++)
            {
                Kit_("Walls/" + (layer == 0 ? west[j] : upper[j]), set, new Vector3(x0, y, z0 + 6f * j), 0f);
                Kit_("Walls/" + (layer == 0 ? east[j] : upper[1 - j]), set, new Vector3(x1, y, z0 + 6f * (j + 1)), 180f);
            }
            for (int i = 0; i < cx; i++) Kit_("Walls/" + (layer == 0 ? north[i] : "Wall_Cube_01_Long"), set, new Vector3(x0 + 6f * i, y, z1), 90f);
            Kit_("Walls/Wall_Simple_01_InvertCoin", set, new Vector3(x0 - 2f, y, z1), 90f);
            Kit_("Walls/Wall_Simple_01_InvertCoin", set, new Vector3(x1, y, z1 + 2f), 180f);
        }
        var ceiling = new GameObject("Ceiling").transform;
        ceiling.SetParent(set, false);
        for (int i = 0; i < cx; i++)
            for (int j = 0; j < cz; j++)
                Kit_("Roofs/Roof_Squared_01_6x6", ceiling, new Vector3(x0 + 6f * i + 6f, 8f, z0 + 6f * j), 0f);
        // Beams and pipes for depth.
        Kit_("Stuff/Beam_01", set, new Vector3(-5.85f, 0f, 6f), 0f);
        Kit_("Stuff/Beam_01", set, new Vector3(5.85f, 0f, 6f), 180f);
        Kit_("Stuff/Pipes_02", set, new Vector3(-5.6f, 0f, 10.6f), 0f);
        Kit_("Stuff/Pipes_02", set, new Vector3(5.6f, 0f, 2.5f), 180f);
        report.AppendLine("  Set: 3D Scifi Kit room x -6..6, z 0..12, two storeys + ceiling at 8 m (open to the south, behind the camera); beams, pipes; kit lights switched off");
    }

    // ================================================================ pod 06

    private static void BuildPod()
    {
        var pod = new GameObject("Pod06").transform;
        pod.position = PodPos;
        var metal = Lit("Title_Metal", Metal, 0.75f, 0.55f);
        var dark = Lit("Title_DarkMetal", DarkMetal, 0.6f, 0.45f);
        var glass = FresnelGlass("Title_Glass", new Color(0.55f, 0.82f, 1f), 0.05f, 0.75f, 1.3f);
        var rim = Unlit("Title_PodRim", Cyan * 3f);
        var warn = Unlit("Title_PodWarning", Red * 2.5f);

        // Base and cap.
        Prim(PrimitiveType.Cylinder, "Base", pod, new Vector3(0f, PodBase * 0.5f, 0f), new Vector3(PodRadius * 2.5f, PodBase * 0.5f, PodRadius * 2.5f), metal);
        Prim(PrimitiveType.Cylinder, "BaseStep", pod, new Vector3(0f, 0.04f, 0f), new Vector3(PodRadius * 2.9f, 0.04f, PodRadius * 2.9f), dark);
        var ring = Prim(PrimitiveType.Cylinder, "RimLight", pod, new Vector3(0f, PodBase + 0.01f, 0f), new Vector3(PodRadius * 2.1f, 0.012f, PodRadius * 2.1f), rim);
        Prim(PrimitiveType.Cylinder, "FloorPlate", pod, new Vector3(0f, PodBase + 0.015f, 0f), new Vector3(PodRadius * 1.85f, 0.012f, PodRadius * 1.85f), dark);
        Prim(PrimitiveType.Cylinder, "Cap", pod, new Vector3(0f, PodTop + 0.2f, 0f), new Vector3(PodRadius * 2.5f, 0.2f, PodRadius * 2.5f), metal);
        Prim(PrimitiveType.Cylinder, "CapLip", pod, new Vector3(0f, PodTop + 0.02f, 0f), new Vector3(PodRadius * 2.15f, 0.04f, PodRadius * 2.15f), dark);
        var capLight = Prim(PrimitiveType.Cylinder, "CapLight", pod, new Vector3(0f, PodTop - 0.03f, 0f), new Vector3(PodRadius * 1.5f, 0.01f, PodRadius * 1.5f), Unlit("Title_CapLight", Cyan * 1.6f));
        // Conduits from the cap up into the ceiling.
        for (int i = 0; i < 3; i++)
        {
            float a = i * 120f + 30f;
            var off = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 0.55f);
            Prim(PrimitiveType.Cylinder, "Conduit" + i, pod, off + Vector3.up * 5.7f, new Vector3(0.22f, 2.4f, 0.22f), dark);
        }
        // Warning band and the pod number on the base.
        var band = Prim(PrimitiveType.Cube, "WarningStrip", pod, new Vector3(0f, 0.2f, -PodRadius * 1.24f), new Vector3(0.9f, 0.05f, 0.02f), warn);
        var label = new GameObject("PodNumber");
        label.transform.SetParent(pod, false);
        label.transform.localPosition = new Vector3(0f, 0.17f, -PodRadius * 1.255f);
        var tmp = label.AddComponent<TextMeshPro>();
        tmp.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(LiberationGuid));
        tmp.text = "POD 06";
        tmp.fontSize = 1.1f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.characterSpacing = 12f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.75f, 0.92f, 1f);
        tmp.rectTransform.sizeDelta = new Vector2(1.6f, 0.3f);
        band.transform.localPosition += Vector3.up * 0.09f;

        // Struts: three stand, one is torn off and lies on the floor.
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 45f;
            var p = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, PodRadius * 1.08f);
            if (i == 2)
            {
                var stub = Prim(PrimitiveType.Cube, "StrutStub", pod, p + Vector3.up * (PodBase + 0.35f), new Vector3(0.1f, 0.7f, 0.1f), metal);
                stub.transform.localRotation = Quaternion.Euler(8f, a, -6f);
                var fallen = Prim(PrimitiveType.Cube, "StrutFallen", pod, new Vector3(-1.5f, 0.06f, -1.1f), new Vector3(0.1f, 2.1f, 0.1f), metal);
                fallen.transform.localRotation = Quaternion.Euler(86f, 25f, 0f);
                var top = Prim(PrimitiveType.Cube, "StrutTop", pod, p + Vector3.up * (PodTop - 0.3f), new Vector3(0.1f, 0.6f, 0.1f), metal);
                top.transform.localRotation = Quaternion.Euler(-14f, a, 10f);
                continue;
            }
            var strut = Prim(PrimitiveType.Cube, "Strut" + i, pod, p + Vector3.up * ((PodBase + PodTop) * 0.5f), new Vector3(0.1f, PodTop - PodBase, 0.1f), metal);
            strut.transform.localRotation = Quaternion.Euler(0f, a, 0f);
        }

        // The broken glass tube and the shards on the floor.
        var tops = TubeTops();
        var tube = MeshObject("GlassTube", pod, SaveMesh("Title_BrokenTube", BrokenTubeMesh(tops)), glass);
        tube.transform.localPosition = Vector3.zero;
        // The broken edge catches the light: a thin bright band along the jagged rim.
        var edge = MeshObject("GlassEdge", pod, SaveMesh("Title_BrokenTubeEdge", TubeEdgeMesh(tops)), Unlit("Title_GlassEdge", new Color(0.6f, 0.85f, 1f) * 0.65f));
        edge.transform.localPosition = Vector3.zero;
        var shards = MeshObject("GlassShards", pod, SaveMesh("Title_FloorShards", ShardsMesh()), Glass("Title_GlassShards", new Color(0.7f, 0.9f, 1f, 0.3f)));
        shards.transform.localPosition = Vector3.zero;
        var puddle = MeshObject("Coolant", pod, SaveMesh("Title_Puddle", PuddleMesh()), Lit("Title_Coolant", new Color(0.02f, 0.06f, 0.07f), 0.1f, 0.97f));
        puddle.transform.localPosition = new Vector3(-0.2f, 0.006f, -1.6f);

        // Hanging cables from the cap's broken front; the longest one sparks.
        var cableMat = Lit("Title_Cable", new Color(0.03f, 0.03f, 0.035f), 0.1f, 0.35f);
        Vector3 sparkEnd = Vector3.zero;
        float[,] cables = { { -0.35f, 1.15f, 0.12f }, { 0.1f, 1.75f, -0.1f }, { 0.45f, 0.9f, 0.2f } };
        for (int i = 0; i < cables.GetLength(0); i++)
        {
            var start = new Vector3(cables[i, 0], PodTop - 0.02f, -PodRadius * 0.75f);
            var end = start + new Vector3(cables[i, 2], -cables[i, 1], -0.25f);
            Cable("Cable" + i, pod, start, end, 0.022f, 0.12f, cableMat);
            if (i == 1) sparkEnd = end;
        }
        BuildSparks(pod, sparkEnd);
        BuildMist(pod);

        // Inner light: the pod's dying lamp.
        var inner = PointLight("PodInnerLight", pod, new Vector3(0f, 1.2f, -0.3f), Cyan, 2.2f, 4f);
        var f = inner.gameObject.AddComponent<LightFlicker>();
        Set(f, "mode", (int)LightFlicker.Mode.Fault);
        Set(f, "amount", 0.85f);
        Set(f, "faultInterval", 3.5f);
        SetRef(f, "emissive", capLight.GetComponent<Renderer>());
        var ringFlicker = ring.AddComponent<LightFlicker>();
        Set(ringFlicker, "mode", (int)LightFlicker.Mode.Pulse);
        Set(ringFlicker, "amount", 0.5f);
        Set(ringFlicker, "speed", 1.6f);
        SetRef(ringFlicker, "emissive", ring.GetComponent<Renderer>());
        report.AppendLine($"  Pod06 at {PodPos}: base, cap, 3 conduits, 3 struts + torn strut, procedural broken glass tube (front smashed; Glass Fresnel shader) with a lit broken edge, floor shards, " +
                          "coolant puddle, POD 06 label, 3 hanging cables (sparking), mist, flickering inner light, pulsing rim");
    }

    private static void BuildSparks(Transform parent, Vector3 localPos)
    {
        var go = new GameObject("CableSparks");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(70f, 180f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.useUnscaledTime = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.5f, 0.15f));
        main.gravityModifier = 1.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.01f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.bounce = 0.35f;
        collision.dampen = 0.4f;
        collision.lifetimeLoss = 0.25f;
        collision.quality = ParticleSystemCollisionQuality.Low;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        r.lengthScale = 1.5f;
        r.sharedMaterial = SparkMaterial();

        var flash = PointLight("SparkFlash", go.transform, Vector3.zero, Orange, 0f, 3.2f);
        var audio = go.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0.6f;
        audio.minDistance = 2f;
        audio.maxDistance = 20f;
        var burst = go.AddComponent<SparkBurst>();
        SetRef(burst, "sparks", ps);
        SetRef(burst, "flash", flash);
        SetRef(burst, "audioSource", audio);
        SetRef(burst, "crackle", AssetDatabase.LoadAssetAtPath<AudioClip>(SparkPath));
        Set(burst, "volume", 0.35f);
    }

    private static void BuildMist(Transform parent)
    {
        var go = new GameObject("PodMist");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, PodBase + 0.05f, -0.3f);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.useUnscaledTime = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.12f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.45f, 0.6f, 0.7f, 0.07f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 40;
        var emission = ps.emission;
        emission.rateOverTime = 3.5f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 1.1f;
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        vel.y = new ParticleSystem.MinMaxCurve(0.0f, 0.02f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.12f, -0.02f); // creeping out of the pod toward the camera
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = MistMaterial();
    }

    // ================================================================ monitors

    private static void BuildMonitorBank()
    {
        var bank = new GameObject("MonitorBank").transform;
        bank.position = BankCentre;
        var frameMat = Lit("Title_MonitorFrame", new Color(0.05f, 0.055f, 0.065f), 0.6f, 0.5f);
        var postMat = Lit("Title_DarkMetal", DarkMetal, 0.6f, 0.45f);
        // name, local position (centre), size (w, h), yaw, tint, glitch, drop-out
        var screens = new (string id, Vector3 pos, Vector2 size, float yaw, Color tint, float glitch, float dropout)[]
        {
            ("front",   new Vector3(0f, 2.45f, 0.4f),    new Vector2(3.6f, 2.025f), 0f,   Color.white, 0.12f, 0f),
            ("head",    new Vector3(-2.75f, 3.05f, 0f),  new Vector2(1.6f, 1.2f),   -16f, Color.white, 0.2f,  0f),
            ("roster",  new Vector3(-2.75f, 1.65f, 0f),  new Vector2(1.6f, 1.2f),   -16f, Color.white, 0.25f, 0.55f),
            ("quarter", new Vector3(2.75f, 3.05f, 0f),   new Vector2(1.6f, 1.2f),   16f,  Color.white, 0.18f, 0f),
            ("data",    new Vector3(2.75f, 1.65f, 0f),   new Vector2(1.6f, 1.2f),   16f,  new Color(1f, 0.92f, 0.9f), 0.3f, 0f),
        };
        int seed = 1;
        foreach (var s in screens)
        {
            var mon = new GameObject("Monitor_" + s.id).transform;
            mon.SetParent(bank, false);
            mon.localPosition = s.pos;
            mon.localRotation = Quaternion.Euler(0f, s.yaw, 0f);
            Prim(PrimitiveType.Cube, "Bezel", mon, new Vector3(0f, 0f, 0.06f), new Vector3(s.size.x + 0.14f, s.size.y + 0.14f, 0.12f), frameMat);
            // The quad's visible face points -Z: toward the room.
            Prim(PrimitiveType.Quad, "Screen", mon, Vector3.zero, new Vector3(s.size.x, s.size.y, 1f), ScreenMaterial(s.id, s.tint, s.glitch, s.dropout, seed++));
            var led = Prim(PrimitiveType.Cube, "StatusLed", mon, new Vector3(s.size.x * 0.5f - 0.05f, -s.size.y * 0.5f - 0.045f, -0.005f), new Vector3(0.03f, 0.015f, 0.01f),
                           Unlit(s.dropout > 0f ? "Title_LedRed" : "Title_LedGreen", (s.dropout > 0f ? Red : new Color(0.3f, 1f, 0.5f)) * 3f));
            // Mount: an arm back to the frame behind.
            Prim(PrimitiveType.Cube, "Arm", mon, new Vector3(0f, 0f, 0.3f), new Vector3(0.12f, 0.12f, 0.5f), postMat);
        }
        // Frame: two posts and a top beam, a lower shelf.
        Prim(PrimitiveType.Cube, "PostL", bank, new Vector3(-1.95f, 2.2f, 0.75f), new Vector3(0.16f, 4.4f, 0.16f), postMat);
        Prim(PrimitiveType.Cube, "PostR", bank, new Vector3(1.95f, 2.2f, 0.75f), new Vector3(0.16f, 4.4f, 0.16f), postMat);
        Prim(PrimitiveType.Cube, "Beam", bank, new Vector3(0f, 4.0f, 0.75f), new Vector3(7.2f, 0.16f, 0.16f), postMat);
        Prim(PrimitiveType.Cube, "Shelf", bank, new Vector3(0f, 0.95f, 0.55f), new Vector3(7.2f, 0.08f, 0.5f), postMat);
        // Control desk in front of the main screen, with a glowing strip.
        var desk = new GameObject("ControlDesk").transform;
        desk.SetParent(bank, false);
        desk.localPosition = new Vector3(0f, 0f, -0.55f);
        var deskTop = Prim(PrimitiveType.Cube, "Top", desk, new Vector3(0f, 0.85f, 0f), new Vector3(3.2f, 0.08f, 0.8f), Lit("Title_Metal", Metal, 0.75f, 0.55f));
        deskTop.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
        Prim(PrimitiveType.Cube, "Body", desk, new Vector3(0f, 0.42f, 0.1f), new Vector3(3.1f, 0.84f, 0.6f), postMat);
        Prim(PrimitiveType.Cube, "Strip", desk, new Vector3(0f, 0.78f, -0.31f), new Vector3(3.0f, 0.02f, 0.01f), Unlit("Title_DeskStrip", Cyan * 2.2f));
        for (int k = 0; k < 7; k++)
        {
            var key = Prim(PrimitiveType.Cube, "Key" + k, desk, new Vector3(-1.2f + k * 0.4f, 0.9f, -0.05f), new Vector3(0.22f, 0.02f, 0.14f),
                           Unlit(k % 3 == 1 ? "Title_KeyAmber" : "Title_KeyCyan", (k % 3 == 1 ? Orange : Cyan) * 1.2f));
            key.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
        }
        report.AppendLine($"  MonitorBank at {BankCentre}: 5 screens (Platformer3D/Monitor Screen) - centre 3.6 x 2.0 m front schematic; left head + roster (roster screen keeps dropping out); " +
                          "right three-quarter + chamber readout; bezels, arms, posts, beam, shelf, control desk with lit keys");
    }

    // ================================================================ props

    private static void BuildProps()
    {
        var props = new GameObject("Props").transform;
        Kit_("Props/Crate_01", props, new Vector3(-4.2f, 0f, 8.5f), 20f);
        Kit_("Props/Crate_01", props, new Vector3(-4.4f, 0.75f, 8.3f), 35f);
        Kit_("Props/Crate_01", props, new Vector3(4.6f, 0f, 8.6f), -15f);
        Kit_("Walls/Wall_Table_01", props, new Vector3(-6f, 0f, 1.5f), 0f);
        Kit_("Walls/Wall_Gear_01_Half", props, new Vector3(6f, 0f, 8.75f), 180f);
        Kit_("Symbols/Sign_Danger_01", props, new Vector3(-5.98f, 2.6f, 9.5f), 0f, 0.18f);
        // Floor cables from the pod to the desk.
        var mat = Lit("Title_Cable", new Color(0.03f, 0.03f, 0.035f), 0.1f, 0.35f);
        Cable("FloorCableA", props, PodPos + new Vector3(0.9f, 0.03f, 0.6f), BankCentre + new Vector3(-0.6f, 0.03f, -0.9f), 0.035f, -0.0f, mat, 6, 0.25f);
        Cable("FloorCableB", props, PodPos + new Vector3(0.6f, 0.03f, 0.9f), BankCentre + new Vector3(0.9f, 0.03f, -0.9f), 0.03f, -0.0f, mat, 6, -0.3f);
        report.AppendLine("  Props: crates, wall table (west), gear module (east), danger sign, floor cables from the pod to the desk");
    }

    // ================================================================ lighting, camera, post, audio

    private static void BuildLighting()
    {
        var lighting = new GameObject("Lighting").transform;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.06f, 0.09f, 0.13f);
        RenderSettings.ambientEquatorColor = new Color(0.035f, 0.05f, 0.07f);
        RenderSettings.ambientGroundColor = new Color(0.012f, 0.014f, 0.02f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.02f, 0.035f, 0.05f);
        RenderSettings.fogDensity = 0.045f;
        RenderSettings.skybox = null;
        // No sky in here: keep the default sky's reflection off the glass and metal.
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 0.12f;

        var key = new GameObject("KeySpot").AddComponent<Light>();
        key.transform.SetParent(lighting, false);
        key.type = LightType.Spot;
        key.transform.position = PodPos + new Vector3(-0.8f, 6.2f, -1.6f);
        key.transform.LookAt(PodPos + Vector3.up * 1.1f);
        key.color = new Color(0.72f, 0.86f, 1f);
        key.intensity = 30f;
        key.range = 12f;
        key.spotAngle = 52f;
        key.innerSpotAngle = 25f;
        key.shadows = LightShadows.Soft;
        key.shadowStrength = 0.85f;

        foreach (var x in new[] { -1.2f, 1.6f })
        {
            var glow = PointLight("ScreenGlow", lighting, BankCentre + new Vector3(x, 2.4f, -1.2f), new Color(0.35f, 0.8f, 1f), 7f, 7.5f);
            var fl = glow.gameObject.AddComponent<LightFlicker>();
            Set(fl, "mode", (int)LightFlicker.Mode.Flicker);
            Set(fl, "amount", 0.15f);
            Set(fl, "speed", 9f);
        }
        var fill = PointLight("CameraFill", lighting, new Vector3(-1.5f, 2.8f, 1.6f), new Color(0.45f, 0.55f, 0.75f), 2.2f, 9f);
        fill.shadows = LightShadows.None;

        // Alarm beacon high on the east wall: a red spot that sweeps the room.
        var beacon = new GameObject("AlarmBeacon").transform;
        beacon.SetParent(lighting, false);
        beacon.position = new Vector3(5.6f, 3.7f, 9.4f);
        Prim(PrimitiveType.Sphere, "Dome", beacon, Vector3.zero, Vector3.one * 0.22f, Unlit("Title_BeaconDome", Red * 2f));
        var pivot = new GameObject("Rotor").transform;
        pivot.SetParent(beacon, false);
        var spot = new GameObject("BeaconSpot").AddComponent<Light>();
        spot.transform.SetParent(pivot, false);
        spot.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
        spot.type = LightType.Spot;
        spot.color = Red;
        spot.intensity = 26f;
        spot.range = 15f;
        spot.spotAngle = 38f;
        spot.innerSpotAngle = 12f;
        spot.shadows = LightShadows.None;
        var spin = pivot.gameObject.AddComponent<LightFlicker>();
        SetRef(spin, "target", spot);
        Set(spin, "mode", (int)LightFlicker.Mode.Pulse);
        Set(spin, "amount", 0.1f);
        Set(spin, "spin", 95f);
        report.AppendLine("  Lighting: trilight ambient (dark blue), exp2 fog 0.045; KeySpot (soft shadows) over the pod; 2 flickering screen-glow points; camera fill; " +
                          "red AlarmBeacon spot sweeping at 95 deg/s; pod inner light (fault flicker); spark flash light");
    }

    private static Camera BuildCamera()
    {
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        var cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.01f, 0.016f, 0.024f);
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 60f;
        cam.allowHDR = true;
        go.AddComponent<AudioListener>();
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        var drift = go.AddComponent<TitleCameraDrift>();
        Set(drift, "subject", PodPos + Vector3.up * 1.9f);
        Set(drift, "distance", 8.5f);
        Set(drift, "angleA", -8f);
        Set(drift, "angleB", 9f);
        Set(drift, "heightA", 1.6f);
        Set(drift, "heightB", 1.95f);
        Set(drift, "frameOffset", 18.5f);
        Set(drift, "travelTime", 30f);
        var pose = drift.PoseAt(0f);
        go.transform.SetPositionAndRotation(pose.position, pose.rotation);
        report.AppendLine($"  Main Camera: FOV 40, HDR, post-processing, FXAA; TitleCameraDrift arcs around the pod (8.5 m, -8 to +9 deg, height 1.6-1.95, " +
                          "view turned 18.5 deg left so the pod sits right of centre), 30 s per pass, push-in intro");
        return cam;
    }

    private static void BuildVolume()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }
        T Get<T>() where T : VolumeComponent
        {
            if (!profile.TryGet(out T c)) { c = profile.Add<T>(true); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); }
            return c;
        }
        var bloom = Get<Bloom>();
        bloom.active = true;
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(1.1f);
        bloom.scatter.Override(0.65f);
        bloom.tint.Override(new Color(0.85f, 0.95f, 1f));
        var tone = Get<Tonemapping>();
        tone.mode.Override(TonemappingMode.ACES);
        var color = Get<ColorAdjustments>();
        color.postExposure.Override(0.35f);
        color.contrast.Override(14f);
        color.saturation.Override(-4f);
        var vignette = Get<Vignette>();
        vignette.intensity.Override(0.38f);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(Color.black);
        EditorUtility.SetDirty(profile);

        var go = new GameObject("Global Volume");
        var v = go.AddComponent<Volume>();
        v.isGlobal = true;
        v.priority = 1f;
        v.sharedProfile = profile;
        report.AppendLine($"  Global Volume ({ProfilePath}): Bloom 1.1 / threshold 0.9 / scatter 0.65, ACES, exposure +0.35, contrast 14, saturation -4, vignette 0.38");
    }

    private static void BuildAudio()
    {
        var go = new GameObject("Ambience");
        var a = go.AddComponent<AudioSource>();
        a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(HumPath);
        a.loop = true;
        a.playOnAwake = true;
        a.volume = 0.32f;
        a.spatialBlend = 0f;
        report.AppendLine("  Ambience: story_lab_hum_loop (2D, loop, 0.32); sparks crackle with story_spark");
    }

    // ================================================================ UI

    private static void BuildUI(string gameScene)
    {
        var liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(LiberationGuid));
        var anton = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AntonPath) ?? liberation;

        var root = new GameObject("TitleCanvas", typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        // A dark shade on the left so the menu reads over the set.
        var shade = UI("Shade", root.transform);
        shade.anchorMin = new Vector2(0f, 0f);
        shade.anchorMax = new Vector2(0.62f, 1f);
        shade.offsetMin = shade.offsetMax = Vector2.zero;
        var shadeImg = shade.gameObject.AddComponent<Image>();
        shadeImg.sprite = GradientSprite();
        shadeImg.color = new Color(0.01f, 0.02f, 0.035f, 0.92f);
        shadeImg.raycastTarget = false;

        var menu = UI("Menu", root.transform);
        menu.anchorMin = Vector2.zero;
        menu.anchorMax = Vector2.one;
        menu.offsetMin = menu.offsetMax = Vector2.zero;
        var menuGroup = menu.gameObject.AddComponent<CanvasGroup>();

        var kicker = Text("Kicker", menu, "CHAPTER 01  -  THE LAST ONE", liberation, 26f, new Color(0.45f, 0.85f, 1f), TextAlignmentOptions.BottomLeft);
        Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(140f, -188f), new Vector2(1000f, 40f));
        kicker.characterSpacing = 8f;
        var title = Text("Title", menu, SettingsSetup.GameName.ToUpperInvariant(), anton, 140f, Color.white, TextAlignmentOptions.TopLeft);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(134f, -232f), new Vector2(1000f, 170f));
        title.characterSpacing = 6f;
        var accent = UI("Accent", menu);
        Place(accent, new Vector2(0f, 1f), new Vector2(142f, -408f), new Vector2(380f, 4f));
        accent.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.88f, 1f, 0.9f);
        var sub = Text("Subtitle", menu, "Six were created. One was left behind.", liberation, 32f, new Color(0.62f, 0.78f, 0.9f), TextAlignmentOptions.TopLeft);
        sub.fontStyle = FontStyles.Italic;
        Place(sub.rectTransform, new Vector2(0f, 1f), new Vector2(142f, -428f), new Vector2(900f, 50f));

        var play = MenuButton(menu, "PlayButton", "PLAY", liberation, new Vector2(140f, -566f));
        var levels = MenuButton(menu, "LevelsButton", "LEVELS", liberation, new Vector2(140f, -652f));
        var controls = MenuButton(menu, "ControlsButton", "CONTROLS", liberation, new Vector2(140f, -738f));
        var settings = MenuButton(menu, "SettingsButton", "SETTINGS", liberation, new Vector2(140f, -824f));
        var quit = MenuButton(menu, "QuitButton", "QUIT", liberation, new Vector2(140f, -910f));
        Chain(play, levels, controls, settings, quit);

        var (panel, back) = ControlsPanel(root.transform, liberation, anton);
        var (levelsPanel, levelSelect, levelsBack) = LevelSelectPanel(root.transform, liberation, anton);

        // Settings: the shared panel (built at runtime by SettingsMenu), drawn over everything else on this canvas.
        var settingsRt = UI("SettingsMenu", root.transform);
        settingsRt.anchorMin = Vector2.zero;
        settingsRt.anchorMax = Vector2.one;
        settingsRt.offsetMin = settingsRt.offsetMax = Vector2.zero;
        var settingsMenu = settingsRt.gameObject.AddComponent<SettingsMenu>();
        SettingsSetup.SetFonts(settingsMenu);

        var titleScreen = root.AddComponent<TitleScreen>();
        var so = new SerializedObject(titleScreen);
        so.FindProperty("gameScene").stringValue = gameScene;
        so.FindProperty("playButton").objectReferenceValue = play;
        so.FindProperty("levelsButton").objectReferenceValue = levels;
        so.FindProperty("levelsPanel").objectReferenceValue = levelsPanel;
        so.FindProperty("levelSelect").objectReferenceValue = levelSelect;
        so.FindProperty("levelsBackButton").objectReferenceValue = levelsBack;
        so.FindProperty("controlsButton").objectReferenceValue = controls;
        so.FindProperty("settingsButton").objectReferenceValue = settings;
        so.FindProperty("settingsMenu").objectReferenceValue = settingsMenu;
        so.FindProperty("quitButton").objectReferenceValue = quit;
        so.FindProperty("controlsPanel").objectReferenceValue = panel;
        so.FindProperty("controlsBackButton").objectReferenceValue = back;
        so.FindProperty("menuGroup").objectReferenceValue = menuGroup;
        so.ApplyModifiedPropertiesWithoutUndo();
        panel.gameObject.SetActive(false);
        levelsPanel.gameObject.SetActive(false);
        report.AppendLine("  TitleCanvas (overlay, sort 10, 1920x1080 match 0.5): left shade gradient; Menu (CanvasGroup, fades in): kicker 'CHAPTER 01 - THE LAST ONE', " +
                          "title 'UNIT 06' (Anton 140), accent bar, tagline 'Six were created. One was left behind.', buttons PLAY / LEVELS / CONTROLS / SETTINGS / QUIT (y -566..-910, 86 apart, explicit up/down navigation); SettingsMenu; " +
                          "ControlsPanel (UIPanel, 3 columns incl. weapon switch, Back); LevelSelectPanel (see below); TitleScreen wired");
    }

    private static Button MenuButton(RectTransform parent, string name, string label, TMP_FontAsset font, Vector2 pos)
    {
        var rt = UI(name, parent);
        Place(rt, new Vector2(0f, 1f), pos, new Vector2(440f, 78f));
        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var colors = b.colors;
        colors.normalColor = new Color(0.05f, 0.09f, 0.13f, 0.55f);
        colors.highlightedColor = new Color(0.12f, 0.5f, 0.7f, 0.92f);
        colors.selectedColor = new Color(0.12f, 0.5f, 0.7f, 0.92f);
        colors.pressedColor = new Color(0.08f, 0.36f, 0.52f, 1f);
        colors.disabledColor = new Color(0.1f, 0.1f, 0.12f, 0.4f);
        colors.fadeDuration = 0.08f;
        b.colors = colors;
        var bar = UI("Bar", rt);
        bar.anchorMin = new Vector2(0f, 0f);
        bar.anchorMax = new Vector2(0f, 1f);
        bar.pivot = new Vector2(0f, 0.5f);
        bar.sizeDelta = new Vector2(6f, 0f);
        bar.anchoredPosition = Vector2.zero;
        var barImg = bar.gameObject.AddComponent<Image>();
        barImg.color = new Color(0.35f, 0.88f, 1f, 0.95f);
        barImg.raycastTarget = false;
        var t = Text("Label", rt, label, font, 38f, Color.white, TextAlignmentOptions.MidlineLeft);
        t.fontStyle = FontStyles.Bold;
        t.characterSpacing = 10f;
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = new Vector2(34f, 0f);
        t.rectTransform.offsetMax = new Vector2(-20f, 0f);
        t.raycastTarget = false;
        return b;
    }

    private static void Chain(params Button[] buttons)
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            nav.selectOnUp = i > 0 ? buttons[i - 1] : null;
            nav.selectOnDown = i < buttons.Length - 1 ? buttons[i + 1] : null;
            buttons[i].navigation = nav;
        }
    }

    private static (UIPanel, Button) ControlsPanel(Transform parent, TMP_FontAsset font, TMP_FontAsset heading)
    {
        var rt = UI("ControlsPanel", parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var dim = rt.gameObject.AddComponent<Image>();
        dim.color = new Color(0.005f, 0.012f, 0.02f, 0.82f);
        var panel = rt.gameObject.AddComponent<UIPanel>();

        var window = UI("Window", rt);
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(1600f, 760f);
        var wimg = window.gameObject.AddComponent<Image>();
        wimg.color = new Color(0.03f, 0.06f, 0.09f, 1f);
        var edge = UI("TopEdge", window);
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = new Vector2(1f, 1f);
        edge.sizeDelta = new Vector2(0f, 4f);
        edge.anchoredPosition = new Vector2(0f, -2f);
        edge.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.88f, 1f, 0.9f);

        var title = Text("Title", window, "CONTROLS", heading, 64f, Color.white, TextAlignmentOptions.TopLeft);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -40f), new Vector2(800f, 90f));
        string[] heads = { "KEYBOARD & MOUSE", "GAMEPAD", "TOUCH" };
        var rows = new[]
        {
            new[] { ("Move", "W A S D / Arrows"), ("Camera", "Mouse"), ("Jump", "Space"), ("Hover", "Hold Space mid-jump"), ("Sprint", "Left Shift"),
                    ("Attack / Shoot", "Left Mouse / J"), ("Switch weapon", "Right Mouse"), ("Pause", "Esc"),
                    ("Bike boost", "Hold Left Shift"), ("Bike brake", "Hold Left Ctrl"), ("Wheelie", "S / Down") },
            new[] { ("Move", "Left stick / D-pad"), ("Camera", "Right stick"), ("Jump", "A"), ("Hover", "Hold A mid-jump"), ("Sprint", "Left stick click / LT"),
                    ("Attack / Shoot", "X / RT / RB"), ("Switch weapon", "Y / LB"), ("Reset camera", "Right stick click"), ("Pause", "Start / Select"), ("Back", "B (in menus)"),
                    ("Bike boost", "Hold LB"), ("Bike brake", "Hold LT"), ("Wheelie", "Left stick back") },
            new[] { ("Move", "Left joystick"), ("Camera", "Drag on the right side"), ("Jump", "Jump button"), ("Hover", "Hold Jump mid-jump"), ("Sprint", "Sprint button"),
                    ("Attack / Shoot", "Attack button"), ("Switch weapon", "MODE button"), ("Pause", "II button (top left)"),
                    ("Bike boost", "Hold BOOST button"), ("Bike brake", "Hold BRAKE button"), ("Wheelie", "WHEELIE button") },
        };
        for (int c = 0; c < 3; c++)
        {
            float x = 60f + c * 510f;
            var h = Text("Heading" + c, window, heads[c], font, 28f, new Color(0.35f, 0.88f, 1f), TextAlignmentOptions.TopLeft);
            h.fontStyle = FontStyles.Bold;
            Place(h.rectTransform, new Vector2(0f, 1f), new Vector2(x, -160f), new Vector2(480f, 40f));
            var body = new StringBuilder();
            foreach (var (action, binding) in rows[c])
                body.Append("<color=#8FB1C6>").Append(action).Append("</color><pos=42%>").Append(binding).Append('\n');
            var t = Text("Body" + c, window, body.ToString().TrimEnd('\n'), font, 24f, Color.white, TextAlignmentOptions.TopLeft);
            t.lineSpacing = 22f;
            Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(x, -214f), new Vector2(480f, 440f));
        }
        var note = Text("Note", window, "The weapon switch works once the robot has found its blaster.", font, 22f, new Color(0.55f, 0.66f, 0.75f), TextAlignmentOptions.BottomLeft);
        Place(note.rectTransform, new Vector2(0f, 0f), new Vector2(60f, 50f), new Vector2(1000f, 34f));
        var back = MenuButton(window, "BackButton", "BACK", font, Vector2.zero);
        var brt = (RectTransform)back.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0f);
        brt.anchoredPosition = new Vector2(-50f, 40f);
        brt.sizeDelta = new Vector2(300f, 72f);
        back.navigation = new Navigation { mode = Navigation.Mode.None };

        var pso = new SerializedObject(panel);
        pso.FindProperty("firstSelected").objectReferenceValue = back;
        pso.FindProperty("window").objectReferenceValue = window;
        pso.ApplyModifiedPropertiesWithoutUndo();
        return (panel, back);
    }

    /// <summary>
    /// Level select (2026-12-15): dimmed full-screen panel with a window of one card per level in
    /// <see cref="LevelSelectSetup.Levels"/> (thumbnail, chapter, name, objective, status), and Back.
    /// Each card is a button that starts its level; LevelSelectMenu opens / locks them from the saved progress.
    /// </summary>
    private static (UIPanel, LevelSelectMenu, Button) LevelSelectPanel(Transform parent, TMP_FontAsset font, TMP_FontAsset heading)
    {
        var rt = UI("LevelSelectPanel", parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var dim = rt.gameObject.AddComponent<Image>();
        dim.color = new Color(0.005f, 0.012f, 0.02f, 0.82f);
        var panel = rt.gameObject.AddComponent<UIPanel>();
        var select = rt.gameObject.AddComponent<LevelSelectMenu>();

        const float windowW = 1600f, windowH = 860f;
        var window = UI("Window", rt);
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(windowW, windowH);
        window.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.09f, 1f);
        var edge = UI("TopEdge", window);
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = new Vector2(1f, 1f);
        edge.sizeDelta = new Vector2(0f, 4f);
        edge.anchoredPosition = new Vector2(0f, -2f);
        edge.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.88f, 1f, 0.9f);
        var title = Text("Title", window, "SELECT LEVEL", heading, 64f, Color.white, TextAlignmentOptions.TopLeft);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -40f), new Vector2(800f, 90f));
        string hintText = LevelSelectSetup.LockUnreachedLevels
            ? "A level opens once you have reached it in the story. Each one starts with its part of the story (skippable)."
            : "Each level starts with its part of the story (skippable). Finished levels show CLEARED and your best time.";
        var hint = Text("Hint", window, hintText, font, 24f, new Color(0.55f, 0.66f, 0.75f), TextAlignmentOptions.TopLeft);
        Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(62f, -122f), new Vector2(1480f, 36f));

        var levels = LevelSelectSetup.Levels;
        int n = levels.Length;
        const float gap = 40f, top = -184f, cardH = 540f;
        float cardW = Mathf.Min(720f, (windowW - 120f - gap * (n - 1)) / n);
        float x0 = (windowW - (n * cardW + (n - 1) * gap)) * 0.5f;
        float thumbW = cardW - 16f, thumbH = thumbW * 440f / 1024f;
        var buttons = new Button[n];
        var lso = new SerializedObject(select);
        lso.FindProperty("lockUnreached").boolValue = LevelSelectSetup.LockUnreachedLevels;
        var cards = lso.FindProperty("cards");
        cards.arraySize = n;
        var cardReport = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            var level = levels[i];
            var card = UI("Card_" + level.Scene, window);
            Place(card, new Vector2(0f, 1f), new Vector2(x0 + i * (cardW + gap), top), new Vector2(cardW, cardH));
            var frame = card.gameObject.AddComponent<Image>();
            frame.color = Color.white;
            var b = card.gameObject.AddComponent<Button>();
            b.targetGraphic = frame;
            // The button tints only a 4 px frame (the body on top stays dark), so the selection reads as a cyan
            // outline and the card's cyan kicker text keeps its contrast.
            var colors = b.colors;
            colors.normalColor = new Color(0.13f, 0.21f, 0.28f, 1f);
            colors.highlightedColor = new Color(0.35f, 0.88f, 1f, 1f);
            colors.selectedColor = new Color(0.35f, 0.88f, 1f, 1f);
            colors.pressedColor = new Color(0.22f, 0.65f, 0.82f, 1f);
            colors.disabledColor = new Color(0.08f, 0.09f, 0.1f, 1f);
            colors.fadeDuration = 0.08f;
            b.colors = colors;
            buttons[i] = b;
            var body = UI("Body", card);
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = new Vector2(4f, 4f);
            body.offsetMax = new Vector2(-4f, -4f);
            var bodyImg = body.gameObject.AddComponent<Image>();
            bodyImg.color = new Color(0.04f, 0.08f, 0.12f, 1f);
            bodyImg.raycastTarget = false;

            var thumbRt = UI("Thumbnail", card);
            thumbRt.anchorMin = thumbRt.anchorMax = thumbRt.pivot = new Vector2(0.5f, 1f);
            thumbRt.sizeDelta = new Vector2(thumbW, thumbH);
            thumbRt.anchoredPosition = new Vector2(0f, -8f);
            var thumb = thumbRt.gameObject.AddComponent<Image>();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(LevelSelectSetup.ThumbPath(level.Scene));
            thumb.sprite = sprite;
            thumb.color = sprite != null ? Color.white : new Color(0.08f, 0.12f, 0.16f, 1f);
            thumb.raycastTarget = false;

            var lockRt = UI("Locked", thumbRt);
            lockRt.anchorMin = Vector2.zero;
            lockRt.anchorMax = Vector2.one;
            lockRt.offsetMin = lockRt.offsetMax = Vector2.zero;
            var lockImg = lockRt.gameObject.AddComponent<Image>();
            lockImg.color = new Color(0.01f, 0.015f, 0.02f, 0.78f);
            lockImg.raycastTarget = false;
            var lockText = Text("Label", lockRt, "LOCKED", heading, 60f, new Color(1f, 0.55f, 0.45f), TextAlignmentOptions.Center);
            lockText.characterSpacing = 8f;
            lockText.rectTransform.anchorMin = Vector2.zero;
            lockText.rectTransform.anchorMax = Vector2.one;
            lockText.rectTransform.offsetMin = lockText.rectTransform.offsetMax = Vector2.zero;

            float y = -(8f + thumbH);
            var kicker = Text("Kicker", card, level.Kicker, font, 24f, new Color(0.45f, 0.85f, 1f), TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 8f;
            kicker.fontStyle = FontStyles.Bold;
            Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(26f, y - 18f), new Vector2(cardW - 52f, 32f));
            var name = Text("Name", card, level.Name, heading, 58f, Color.white, TextAlignmentOptions.TopLeft);
            name.characterSpacing = 4f;
            name.enableAutoSizing = true; // narrower cards with three or more levels
            name.fontSizeMin = 36f;
            name.fontSizeMax = 58f;
            Place(name.rectTransform, new Vector2(0f, 1f), new Vector2(24f, y - 50f), new Vector2(cardW - 48f, 72f));
            var objective = Text("Objective", card, level.Objective, font, 24f, new Color(0.62f, 0.78f, 0.9f), TextAlignmentOptions.TopLeft);
            objective.textWrappingMode = TextWrappingModes.Normal; // up to two lines
            Place(objective.rectTransform, new Vector2(0f, 1f), new Vector2(26f, y - 124f), new Vector2(cardW - 52f, 68f));
            var status = Text("Status", card, "NOT CLEARED YET", font, 24f, new Color(0.62f, 0.78f, 0.9f), TextAlignmentOptions.BottomLeft);
            status.fontStyle = FontStyles.Bold;
            status.characterSpacing = 4f;
            Place(status.rectTransform, new Vector2(0f, 0f), new Vector2(26f, 22f), new Vector2(cardW - 52f, 34f));

            var el = cards.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("scene").stringValue = level.Scene;
            el.FindPropertyRelative("button").objectReferenceValue = b;
            el.FindPropertyRelative("status").objectReferenceValue = status;
            el.FindPropertyRelative("lockOverlay").objectReferenceValue = lockRt.gameObject;
            el.FindPropertyRelative("alwaysOpen").boolValue = level.AlwaysOpen;
            el.FindPropertyRelative("openWhenGunFound").boolValue = level.OpenWhenGunFound;
            el.FindPropertyRelative("showBestDistance").boolValue = level.ShowBestDistance;
            cardReport.Append($"Card_{level.Scene} ({level.Kicker} / {level.Name}, thumbnail {(sprite != null ? LevelSelectSetup.ThumbPath(level.Scene) : "MISSING: run Title > 3")}{(level.AlwaysOpen ? ", always open" : "")}{(level.OpenWhenGunFound ? ", opens once the blaster is found" : "")}{(level.ShowBestDistance ? ", status shows the best distance" : "")}); ");
        }
        lso.ApplyModifiedPropertiesWithoutUndo();

        var back = MenuButton(window, "BackButton", "BACK", font, Vector2.zero);
        var brt = (RectTransform)back.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 0f);
        brt.anchoredPosition = new Vector2(-50f, 40f);
        brt.sizeDelta = new Vector2(300f, 72f);

        // Navigation: cards left / right, down to Back; Back up to the first card.
        for (int i = 0; i < n; i++)
            buttons[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = i > 0 ? buttons[i - 1] : null,
                selectOnRight = i < n - 1 ? buttons[i + 1] : null,
                selectOnDown = back,
            };
        back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = n > 0 ? buttons[0] : null };

        var pso = new SerializedObject(panel);
        pso.FindProperty("firstSelected").objectReferenceValue = back;
        pso.FindProperty("window").objectReferenceValue = window;
        pso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  LevelSelectPanel (UIPanel + LevelSelectMenu, lockUnreached {LevelSelectSetup.LockUnreachedLevels}): dim 0.82, window {windowW} x {windowH} with cyan top edge, title 'SELECT LEVEL' (Anton 64), hint line; " +
                          $"{n} cards {cardW:F0} x {cardH} (button tints a 4 px frame: dim normal / cyan selected / dark disabled, dark body; thumbnail {thumbW:F0} x {thumbH:F0}, LOCKED overlay, kicker, name Anton 58, objective, status line): {cardReport}" +
                          "Back (bottom right, 300 x 72); navigation cards left/right, down to Back, Back up to the first card");
        return (panel, select, back);
    }

    private static Sprite GradientSprite()
    {
        const int w = 256, h = 4;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int x = 0; x < w; x++)
        {
            float k = x / (w - 1f);
            float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.25f, 1f, k));
            for (int y = 0; y < h; y++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        File.WriteAllBytes(GradientPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(GradientPath);
        var ti = (TextureImporter)AssetImporter.GetAtPath(GradientPath);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(GradientPath);
    }

    private static RectTransform UI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0f, anchor.y);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static TextMeshProUGUI Text(string name, Transform parent, string text, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
    {
        var rt = UI(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    // ================================================================ meshes

    private const int TubeSegments = 72;

    /// <summary>Height of the glass at each of the tube's segments: whole at the back, smashed open at the front.</summary>
    private static float[] TubeTops()
    {
        var rng = new System.Random(606);
        int n = TubeSegments;
        float y0 = PodBase, y1 = PodTop;
        var tops = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = i * 360f / n;
            // Angle from the front (-Z, toward the camera): 0 at the front, PI at the back.
            float fromFront = Mathf.Abs(Mathf.DeltaAngle(a, 270f)) * Mathf.Deg2Rad;
            float jag = (float)rng.NextDouble();
            float h;
            if (fromFront < 1.45f) h = y0 + 0.05f + jag * 0.35f + (i % 4 == 0 ? 0.3f + (float)rng.NextDouble() * 0.85f : 0f);
            else if (fromFront < 2.05f)
            {
                float k = (fromFront - 1.45f) / 0.6f;
                h = Mathf.Lerp(y0 + 0.5f, y1, k * k) + (i % 2 == 0 ? 0.25f + jag * 0.45f : -0.15f * jag);
            }
            else h = y1;
            tops[i] = Mathf.Clamp(h, y0 + 0.04f, y1);
        }
        tops[n] = tops[0];
        return tops;
    }

    /// <summary>The pod's glass tube, up to <paramref name="tops"/>: a jagged opening toward the camera.</summary>
    private static Mesh BrokenTubeMesh(float[] tops)
    {
        int n = TubeSegments;
        float r = PodRadius, y0 = PodBase, y1 = PodTop;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts.Add(dir * r + Vector3.up * y0); uvs.Add(new Vector2(i / (float)n, 0f)); normals.Add(dir);
            verts.Add(dir * r + Vector3.up * tops[i]); uvs.Add(new Vector2(i / (float)n, (tops[i] - y0) / (y1 - y0))); normals.Add(dir);
        }
        for (int i = 0; i < n; i++)
        {
            int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            tris.AddRange(new[] { b0, t0, t1, b0, t1, b1 });
        }
        var mesh = new Mesh { name = "Title_BrokenTube" };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A thin band just below the glass's broken top edge (wherever it is below the cap).</summary>
    private static Mesh TubeEdgeMesh(float[] tops)
    {
        int n = TubeSegments;
        float r = PodRadius + 0.004f;
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (tops[i] >= PodTop - 0.01f && tops[i + 1] >= PodTop - 0.01f) continue; // intact up to the cap: no edge
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
            var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            int b = verts.Count;
            verts.Add(d0 * r + Vector3.up * tops[i]);
            verts.Add(d0 * r + Vector3.up * (tops[i] - 0.018f));
            verts.Add(d1 * r + Vector3.up * tops[i + 1]);
            verts.Add(d1 * r + Vector3.up * (tops[i + 1] - 0.018f));
            normals.Add(d0); normals.Add(d0); normals.Add(d1); normals.Add(d1);
            tris.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3, b, b + 1, b + 2, b + 1, b + 3, b + 2 }); // both faces
        }
        var mesh = new Mesh { name = "Title_BrokenTubeEdge" };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Glass shards scattered in front of the pod (one mesh, flat triangles lying on the floor).</summary>
    private static Mesh ShardsMesh()
    {
        var rng = new System.Random(66);
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int k = 0; k < 70; k++)
        {
            // Fan out toward the camera (-Z), denser near the pod.
            float a = Mathf.Deg2Rad * (270f + (float)(rng.NextDouble() * 2 - 1) * 70f);
            float d = PodRadius + 0.1f + Mathf.Pow((float)rng.NextDouble(), 1.6f) * 2.6f;
            var c = new Vector3(Mathf.Cos(a) * d, 0.006f + (float)rng.NextDouble() * 0.004f, Mathf.Sin(a) * d);
            float s = 0.04f + (float)rng.NextDouble() * 0.16f;
            float rot = (float)rng.NextDouble() * Mathf.PI * 2f;
            int baseIndex = verts.Count;
            for (int v = 0; v < 3; v++)
            {
                float va = rot + v * 2.1f + (float)rng.NextDouble() * 0.6f;
                float vr = s * (0.4f + (float)rng.NextDouble());
                verts.Add(c + new Vector3(Mathf.Cos(va) * vr, (float)rng.NextDouble() * 0.01f, Mathf.Sin(va) * vr));
            }
            tris.AddRange(new[] { baseIndex, baseIndex + 1, baseIndex + 2 });
        }
        var mesh = new Mesh { name = "Title_FloorShards" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        var normals = mesh.normals;
        for (int i = 0; i < normals.Length; i++) if (normals[i].y < 0f) normals[i] = -normals[i];
        mesh.normals = normals;
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>An irregular coolant puddle (fan of a noisy outline).</summary>
    private static Mesh PuddleMesh()
    {
        var rng = new System.Random(7);
        const int n = 40;
        var verts = new List<Vector3> { Vector3.zero };
        var tris = new List<int>();
        float phase = (float)rng.NextDouble() * 10f;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            float r = 0.9f + 0.28f * Mathf.Sin(a * 3f + phase) + 0.15f * Mathf.Sin(a * 7f + phase * 2f) + (float)rng.NextDouble() * 0.06f;
            verts.Add(new Vector3(Mathf.Cos(a) * r * 1.35f, 0f, Mathf.Sin(a) * r * 0.8f));
        }
        for (int i = 0; i < n; i++) tris.AddRange(new[] { 0, 1 + (i + 1) % n, 1 + i });
        var mesh = new Mesh { name = "Title_Puddle" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        var normals = new Vector3[verts.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        mesh.normals = normals;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh SaveMesh(string name, Mesh built)
    {
        string path = $"{MeshDir}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null) { AssetDatabase.CreateAsset(built, path); return built; }
        existing.Clear();
        existing.SetVertices(built.vertices);
        existing.SetNormals(built.normals);
        if (built.uv != null && built.uv.Length == built.vertexCount) existing.SetUVs(0, built.uv);
        existing.SetTriangles(built.triangles, 0);
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(built);
        return existing;
    }

    // ================================================================ materials

    private static Material MatAsset(string name, string shader)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var s = Shader.Find(shader);
        if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, path); }
        else if (m.shader != s) m.shader = s;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Lit(string name, Color color, float metallic, float smooth)
    {
        var m = MatAsset(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }

    private static Material Unlit(string name, Color hdr)
    {
        var m = MatAsset(name, "Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", hdr);
        return m;
    }

    private static Material Glass(string name, Color color)
    {
        var m = MatAsset(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.96f);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 1f); // premultiplied: reflections stay bright on clear glass
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.doubleSidedGI = true;
        return m;
    }

    private static Material FresnelGlass(string name, Color tint, float baseAlpha, float rimAlpha, float rimGlow)
    {
        var m = MatAsset(name, "Platformer3D/Glass Fresnel");
        m.SetColor("_Tint", tint);
        m.SetFloat("_BaseAlpha", baseAlpha);
        m.SetFloat("_RimAlpha", rimAlpha);
        m.SetFloat("_RimGlow", rimGlow);
        return m;
    }

    private static Material ScreenMaterial(string id, Color tint, float glitch, float dropout, int seed)
    {
        var m = MatAsset("Title_Screen_" + id, "Platformer3D/Monitor Screen");
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/title_screen_{id}.png"));
        m.SetColor("_Tint", tint);
        m.SetFloat("_Brightness", id == "front" ? 1.7f : 1.45f);
        m.SetFloat("_Glitch", glitch);
        m.SetFloat("_Dropout", dropout);
        m.SetFloat("_Seed", seed);
        m.SetFloat("_ScanlineCount", id == "front" ? 520f : 360f);
        return m;
    }

    private static Material SparkMaterial()
    {
        var m = MatAsset("Title_Spark", "Platformer/VFX Additive");
        m.SetColor("_Color", new Color(1f, 0.62f, 0.25f) * 6f);
        m.SetFloat("_Shape", 1f);
        m.SetFloat("_Opacity", 0f);
        m.SetFloat("_Core", 1.2f);
        return m;
    }

    private static Material MistMaterial()
    {
        var m = MatAsset("Title_Mist", "Universal Render Pipeline/Particles/Unlit");
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MistPath));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    private static void ConfigureScreenTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ScreensDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;
            int max = path.Contains("front") ? 2048 : 1024;
            if (ti.maxTextureSize == max && ti.mipmapEnabled && ti.wrapMode == TextureWrapMode.Clamp && ti.textureCompression == TextureImporterCompression.Compressed) continue;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.anisoLevel = 4;
            ti.maxTextureSize = max;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
        }
        report.AppendLine("  screen textures: mipmaps, clamp, aniso 4, compressed; front max 2048, others 1024");
    }

    // ================================================================ helpers

    private static GameObject Kit_(string prefab, Transform parent, Vector3 pos, float yaw, float scale = 1f)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + prefab + ".prefab");
        if (asset == null) { report.AppendLine("  WARNING kit prefab missing: " + prefab); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (scale != 1f) go.transform.localScale = Vector3.one * scale;
        // The kit's lights are "Baked" lights that render in real time while nothing is baked: the set uses its own.
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
        return go;
    }

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    /// <summary>A cable from <paramref name="a"/> to <paramref name="b"/> (local), sagging or curving sideways.</summary>
    private static void Cable(string name, Transform parent, Vector3 a, Vector3 b, float radius, float sag, Material mat, int pieces = 5, float sideways = 0f)
    {
        var root = new GameObject(name).transform;
        root.SetParent(parent, false);
        Vector3 prev = a;
        Vector3 side = Vector3.Cross((b - a).normalized, Vector3.up);
        if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
        for (int i = 1; i <= pieces; i++)
        {
            float t = i / (float)pieces;
            Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * sag + side.normalized * Mathf.Sin(t * Mathf.PI) * sideways;
            var seg = Prim(PrimitiveType.Cylinder, "Piece" + i, root, (prev + p) * 0.5f, Vector3.one, mat);
            seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (p - prev).normalized);
            seg.transform.localScale = new Vector3(radius * 2f, Vector3.Distance(prev, p) * 0.5f + radius, radius * 2f);
            prev = p;
        }
    }

    private static Light PointLight(string name, Transform parent, Vector3 pos, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    private static void Set(Object target, string field, float value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { report.AppendLine($"  WARNING no field {field} on {target.GetType().Name}"); return; }
        if (p.propertyType == SerializedPropertyType.Enum || p.propertyType == SerializedPropertyType.Integer) p.intValue = (int)value; else p.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Set(Object target, string field, Vector3 value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).vector3Value = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
