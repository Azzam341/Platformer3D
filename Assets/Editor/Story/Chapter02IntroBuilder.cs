using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Chapter 02, "THE AWAKENING": the comic that opens the motorcycle chase (ForestChase). It plays where the forest's
/// cave ending left off: deep in the cave the robot finds a dormant giant, touches it, the giant wakes ("Survival of the
/// fittest."), the robot runs, bursts out into daylight, finds a wrecked motorcycle in the bushes, revives it with its
/// own current, hops on, and the last panel (drawn from the chase's own first frame) grows to the screen and dissolves
/// into the live game: CHAPTER 02 / THE AWAKENING, and the ride starts.
/// Built from code like Chapter 01 (same comic system, theme and rules: every sound belongs to an on-screen action, a
/// sound-effect word and its sound start in the same frame, no two neighbouring panels enter the same way).
/// Art: Assets/Story/Chapter02/Panels (Chapter02PanelShots + Docs/tools/comic_stylize.py). Page coordinates are
/// 1920 x 1080 from the top-left (y down); times are seconds from the start of each page.
/// Menu: Platformer3D > Story > 5. Build Chapter 02 Story. Re-running updates the asset in place (GUID kept).
/// </summary>
public static class Chapter02IntroBuilder
{
    private const string PanelDir = "Assets/Story/Chapter02/Panels";
    private const string FxDir = "Assets/Story/Shared/Textures";
    private const string ThemePath = "Assets/Story/Shared/ComicTheme_Main.asset";

    // Page colours.
    private static readonly Color CaveBg = new Color(0.012f, 0.016f, 0.022f);
    private static readonly Color RedBg = new Color(0.07f, 0.012f, 0.02f);
    private static readonly Color LightBg = new Color(0.86f, 0.88f, 0.84f);
    private static readonly Color DayBg = new Color(0.025f, 0.045f, 0.035f);

    // Word colours.
    private static readonly Color Steel = new Color(0.84f, 0.9f, 0.98f);
    private static readonly Color Electric = new Color(0.62f, 0.93f, 1f);
    private static readonly Color Alarm = new Color(1f, 0.38f, 0.32f);
    private static readonly Color Fire = new Color(1f, 0.6f, 0.14f);
    private static readonly Color Servo = new Color(1f, 0.84f, 0.38f);
    private static readonly Color Leaf = new Color(0.72f, 0.9f, 0.66f);
    private static readonly Color Headlight = new Color(1f, 0.93f, 0.62f);
    private static readonly Color RedEye = new Color(1f, 0.18f, 0.1f);

    [MenuItem("Platformer3D/Story/5. Build Chapter 02 Story (the awakening)")]
    public static void BuildMenu() => Debug.Log(BuildAll());

    [MenuItem("Platformer3D/Story/7. Install Chapter 02 Into ForestChase (saves the scene)")]
    public static void InstallMenu() => Debug.Log(InstallIntoChase());

    public static string BuildAll()
    {
        var report = new StringBuilder("Chapter 02 story build\n");
        report.Append(ConfigureTextures());
        var theme = AssetDatabase.LoadAssetAtPath<ComicTheme>(ThemePath);
        if (theme == null) return report.Append("  STOP: no comic theme at " + ThemePath + " (run Story > 1 first)").ToString();
        var part = ForestChaseBuilder.Chapter02;
        var seq = AssetDatabase.LoadAssetAtPath<ComicSequence>(part.AssetPath);
        if (seq == null)
        {
            seq = ScriptableObject.CreateInstance<ComicSequence>();
            AssetDatabase.CreateAsset(seq, part.AssetPath);
            report.AppendLine("  created " + part.AssetPath);
        }
        seq.sequenceId = part.Id;
        seq.theme = theme;
        seq.backdrop = Color.black;
        seq.startDelay = 0.5f;
        seq.skipMarker = "skip";
        seq.pages = new List<ComicPage>
        {
            Page01_SomethingInTheDark(),
            Page02_TheDormantMachine(),
            Page03_Contact(),
            Page04_Awakening(),
            Page05_TheThreat(),
            Page06_TheChaseBegins(),
            Page07_Escape(),
            Page08_SomethingInTheBushes(),
            Page09_TheSpark(),
            Page10_TheEngine(),
            Page11_MountUp(),
            Page12_Ride(), // ends in the hand-over to the chase
        };
        EditorUtility.SetDirty(seq);
        AssetDatabase.SaveAssets();
        report.AppendLine($"  {part.Label}: {part.AssetPath} (id '{part.Id}')");
        report.Append(Summarise(seq));
        return report.ToString();
    }

    /// <summary>Puts the Chapter 02 StoryIntro into ForestChase and saves it (ForestChaseBuilder's scene build does this too).</summary>
    public static string InstallIntoChase()
    {
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return "Chapter 02 install: the open scene has unsaved changes; save it first.";
        string previous = active.path;
        var scene = EditorSceneManager.OpenScene(ForestChaseBuilder.ScenePath, OpenSceneMode.Single);
        string r = Chapter01IntroBuilder.InstallIntoOpenScene(ForestChaseBuilder.Chapter02);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        if (!string.IsNullOrEmpty(previous) && previous != ForestChaseBuilder.ScenePath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return r + $"  saved={saved}\n";
    }

    // ================================================================ THE CAVE

    /// <summary>Panel 1: the deeper cave, a shaft of light on a huge dark shape; then a closer look at the shape.</summary>
    private static ComicPage Page01_SomethingInTheDark()
    {
        var p = Page("01 Something in the dark", CaveBg, 7.4f, ComicPageExit.FadeBlack, 0.5f, 0.06f);
        Ambience(p, 0f, 0, "story2_cave_loop", 0.55f, 2.5f);
        Ambience(p, 0f, 1, null, 0f, 0.5f);

        var cave = Panel(p, "cave", "ch02_01_cave", 60, 60, 1800, 700);
        cave.focus = new Vector2(0.4f, 0.52f); cave.zoom = 1.05f; cave.focusEnd = new Vector2(0.48f, 0.5f); cave.zoomEnd = 1.25f; cave.driftDuration = 7f;
        cave.tint = new Color(0.9f, 0.93f, 1f);
        Cue(p, new ComicPanelInCue { at = 0.3f, panel = "cave", entrance = ComicEntrance.FadeFromBlack, duration = 2.4f });
        Cue(p, new ComicCaptionCue { at = 1.7f, text = "The cave went deeper than it looked.", position = new Vector2(100f, 790f) });

        // The shape in the light, closer (cut from the same drawing).
        var shape = Crop(p, "shape", "ch02_01_cave", new Vector2(0.49f, 0.47f), 3.2f, 1230, 560, 620, 460, 2f);
        shape.tint = new Color(0.55f, 0.6f, 0.7f);
        Cue(p, new ComicPanelInCue { at = 4.1f, panel = "shape", entrance = ComicEntrance.SnapFromBottom, duration = 0.3f });
        Cue(p, new ComicPanelTintCue { at = 4.5f, panel = "shape", tint = Color.white, duration = 1.4f });
        Cue(p, new ComicCaptionCue { at = 5.0f, text = "Something was waiting in the dark.", position = new Vector2(100f, 930f) });
        return p;
    }

    /// <summary>Panel 2: the dormant machine in detail: slumped, dull with dust, twice the robot's size.</summary>
    private static ComicPage Page02_TheDormantMachine()
    {
        var p = Page("02 The dormant machine", CaveBg, 7.2f, ComicPageExit.SlideLeft, 0.45f, 0.06f);

        var dormant = Panel(p, "dormant", "ch02_02_dormant", 1090, 40, 770, 1000, 1.5f);
        dormant.zoom = 1f; dormant.zoomEnd = 1.08f; dormant.focusEnd = new Vector2(0.5f, 0.45f); dormant.driftDuration = 7f;
        Cue(p, new ComicPanelInCue { at = 0.2f, panel = "dormant", entrance = ComicEntrance.WipeTopToBottom, duration = 1.8f });

        // The dead eyes, then the robot looking up at it (both cut from the same drawing).
        var face = Crop(p, "face", "ch02_02_dormant", new Vector2(0.35f, 0.27f), 3.0f, 70, 70, 960, 420, -1f);
        face.tint = new Color(0.8f, 0.84f, 0.9f);
        Cue(p, new ComicPanelInCue { at = 2.2f, panel = "face", entrance = ComicEntrance.SlideFromLeft, duration = 0.6f });
        var look = Crop(p, "look", "ch02_02_dormant", new Vector2(0.84f, 0.5f), 2.3f, 70, 540, 960, 400, 1f);
        Cue(p, new ComicPanelInCue { at = 3.4f, panel = "look", entrance = ComicEntrance.SlideFromBottom, duration = 0.6f });
        Cue(p, new ComicCaptionCue { at = 4.4f, text = "Twice its height. Silent for years.", position = new Vector2(90f, 960f) });
        return p;
    }

    /// <summary>Panel 3: contact. The robot's fingertips on the giant's hand. TAP.</summary>
    private static ComicPage Page03_Contact()
    {
        var p = Page("03 Contact", CaveBg, 4.8f, ComicPageExit.Cut, 0.05f, 0.05f);
        Ambience(p, 0f, 0, "story2_cave_loop", 0.2f, 1.2f); // the cave holds its breath

        var contact = Panel(p, "contact", "ch02_03_contact", 460, 70, 1000, 940, -1f);
        contact.focus = new Vector2(0.45f, 0.45f); contact.zoom = 1.1f; contact.focusEnd = new Vector2(0.45f, 0.43f); contact.zoomEnd = 1.25f; contact.driftDuration = 4.5f;
        contact.layers.Add(new ComicLayerDef { id = "lines", texture = Fx("fx_focus_lines"), rect = new Rect(-0.2f, -0.2f, 1.4f, 1.4f), color = new Color(0f, 0f, 0f, 0.55f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 0.15f, panel = "contact", entrance = ComicEntrance.SlideFromLeft, duration = 0.7f });

        // The touch: word, tap and a white tick in the same frame, then a held beat.
        Vector2 touch = PagePoint(contact, new Vector2(0.45f, 0.429f));
        Cue(p, new ComicWordCue { at = 1.9f, text = "TAP", position = touch + new Vector2(150f, -150f), rotation = -8f, size = 120f, color = Steel, style = ComicWordStyle.Pop, hold = 1.0f, sound = Sfx("story2_tap"), volume = 0.9f });
        Cue(p, new ComicLayerCue { at = 1.9f, panel = "contact", layer = "lines", alpha = 1f, duration = 0.05f });
        Cue(p, new ComicFlashCue { at = 1.9f, color = Color.white, peak = 0.22f, attack = 0.01f, release = 0.25f });
        Cue(p, new ComicCameraCue { at = 1.9f, focus = touch, zoom = 1.1f, duration = 0.3f, ease = ComicEaseType.OutCubic });
        return p;
    }

    /// <summary>Panel 4: the awakening. K-CHUNK! The eyes burn red; the machine powers up.</summary>
    private static ComicPage Page04_Awakening()
    {
        var p = Page("04 Awakening", RedBg, 5.4f, ComicPageExit.FallAway, 0.5f, 0.14f);
        Ambience(p, 0f, 0, "story2_cave_loop", 0.35f, 0.3f);

        var awake = Panel(p, "awake", "ch02_04_awaken", 30, 250, 1860, 580, -2f);
        awake.focus = awake.focusEnd = new Vector2(0.47f, 0.36f);
        awake.layers.Add(Glow("halo", "fx_glow", new Vector2(0.466f, 0.29f), new Vector2(0.24f, 0.5f), new Color(1f, 0.2f, 0.12f, 0.55f)));
        awake.layers.Add(Glow("eyeL", "fx_eye_glow", new Vector2(0.515f, 0.271f), new Vector2(0.035f, 0.1f), new Color(1f, 0.55f, 0.45f)));
        awake.layers.Add(Glow("eyeR", "fx_eye_glow", new Vector2(0.416f, 0.31f), new Vector2(0.035f, 0.1f), new Color(1f, 0.55f, 0.45f)));
        // Panel, word, the clank, red flash and shake: one frame.
        Cue(p, new ComicPanelInCue { at = 0f, panel = "awake", entrance = ComicEntrance.Slam, duration = 0.12f });
        Cue(p, new ComicWordCue { at = 0f, text = "K-CHUNK!", position = new Vector2(1480f, 330f), rotation = -9f, size = 190f, color = Steel, style = ComicWordStyle.Slam, hold = 1.1f, sound = Sfx("story2_kchunk") });
        Cue(p, new ComicShakeCue { at = 0f, amplitude = 26f, duration = 0.5f });
        Cue(p, new ComicJoltCue { at = 0f, strength = 0.07f, duration = 0.35f });
        Cue(p, new ComicFlashCue { at = 0f, color = new Color(1f, 0.1f, 0.06f), peak = 0.5f, attack = 0.01f, release = 0.35f });
        // The eyes come on.
        Cue(p, new ComicLayerCue { at = 0.25f, panel = "awake", layer = "eyeL", alpha = 1f, duration = 0.5f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 0.25f, panel = "awake", layer = "eyeR", alpha = 1f, duration = 0.5f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 0.3f, panel = "awake", layer = "halo", alpha = 1f, duration = 0.8f });
        // It powers up: the hum swells while the camera closes in on the eyes.
        Vector2 eyes = PagePoint(awake, new Vector2(0.466f, 0.29f));
        Cue(p, new ComicWordCue { at = 1.5f, text = "VRRRMMMM", position = new Vector2(520f, 770f), rotation = 4f, size = 96f, color = Alarm, style = ComicWordStyle.Rumble, hold = 1.8f, sound = Sfx("story2_mech_power"), volume = 0.9f });
        Cue(p, new ComicCameraCue { at = 1.5f, focus = eyes, zoom = 1.18f, duration = 2.6f, ease = ComicEaseType.InOutQuad });
        Cue(p, new ComicLayerCue { at = 2.2f, panel = "awake", layer = "halo", alpha = 0.7f, duration = 0.4f, mode = ComicLayerMode.Pulse, period = 0.9f });
        return p;
    }

    /// <summary>Panel 5: the threat. Risen to full height over the little robot: "Survival of the fittest."</summary>
    private static ComicPage Page05_TheThreat()
    {
        var p = Page("05 The threat", RedBg, 7.2f, ComicPageExit.SlideUp, 0.45f, 0.14f);

        var threat = Panel(p, "threat", "ch02_05_threat", 980, 20, 840, 1040, 2f);
        threat.layers.Add(Glow("eyeL", "fx_eye_glow", new Vector2(0.429f, 0.334f), new Vector2(0.05f, 0.05f), new Color(1f, 0.55f, 0.45f), 1f));
        threat.layers.Add(Glow("eyeR", "fx_eye_glow", new Vector2(0.341f, 0.336f), new Vector2(0.05f, 0.05f), new Color(1f, 0.55f, 0.45f), 1f));
        // It stands: the panel drops in with the thud of its weight.
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "threat", entrance = ComicEntrance.DropSlam, duration = 0.25f });
        Cue(p, new ComicWordCue { at = 0.3f, text = "THOOM", position = new Vector2(1600f, 960f), rotation = 6f, size = 130f, color = Fire, style = ComicWordStyle.Slam, hold = 0.8f, sound = Sfx("story2_stomp") });
        Cue(p, new ComicShakeCue { at = 0.3f, amplitude = 18f, duration = 0.4f });

        // The line, in the machine's own voice: the balloon and the voice start together; the text types at its pace.
        Vector2 mouth = PagePoint(threat, new Vector2(0.383f, 0.326f));
        Cue(p, new ComicSpeechCue
        {
            at = 1.2f, text = "SURVIVAL OF THE FITTEST.", position = new Vector2(560f, 250f), tailTip = mouth + new Vector2(-30f, 10f),
            style = ComicBalloonStyle.Machine, size = 64f, maxWidth = 560f,
            fill = new Color(0.05f, 0.05f, 0.06f), ink = new Color(0.9f, 0.14f, 0.08f), textColor = new Color(1f, 0.35f, 0.28f),
            typeSpeed = 10f, tremble = 1.6f, hold = 5.2f, voice = Sfx("story2_mech_voice"), volume = 1f
        });
        Cue(p, new ComicLayerCue { at = 1.2f, panel = "threat", layer = "eyeL", alpha = 0.6f, duration = 0.3f, mode = ComicLayerMode.Pulse, period = 0.55f });
        Cue(p, new ComicLayerCue { at = 1.2f, panel = "threat", layer = "eyeR", alpha = 0.6f, duration = 0.3f, mode = ComicLayerMode.Pulse, period = 0.55f });
        Cue(p, new ComicCameraCue { at = 1.0f, focus = new Vector2(960f, 420f), zoom = 1.06f, duration = 4.5f, ease = ComicEaseType.InOutQuad });

        // The robot, small at its feet (cut from the same drawing).
        var small = Crop(p, "small", "ch02_05_threat", new Vector2(0.86f, 0.6f), 2.4f, 110, 640, 720, 380, -2f);
        Cue(p, new ComicPanelInCue { at = 4.0f, panel = "small", entrance = ComicEntrance.SnapFromLeft, duration = 0.3f });
        return p;
    }

    /// <summary>Panel 6: the chase begins. The robot sprints; the giant thunders after it.</summary>
    private static ComicPage Page06_TheChaseBegins()
    {
        var p = Page("06 The chase begins", RedBg, 4.8f, ComicPageExit.FallAway, 0.5f, 0.16f);
        Ambience(p, 0f, 0, "story2_cave_loop", 0.3f, 0.5f);

        var run = Panel(p, "run", "ch02_06_chase", -30, 220, 1980, 640, -3f);
        run.layers.Add(SpeedLines(new Color(1f, 0.9f, 0.85f, 0.22f), 2.2f));
        Cue(p, new ComicPanelInCue { at = 0f, panel = "run", entrance = ComicEntrance.SnapFromRight, duration = 0.3f });
        Cue(p, new ComicWordCue { at = 0.3f, text = "TAK TAK TAK", position = new Vector2(1430f, 820f), rotation = -4f, size = 70f, color = Steel, style = ComicWordStyle.Trail, hold = 1.4f, sound = Sfx("story_robot_run"), volume = 0.8f });
        // Three footfalls of the giant, each a word, a thud and a shake.
        float[] stomps = { 0.55f, 1.3f, 2.05f };
        Vector2[] where = { new Vector2(480f, 300f), new Vector2(820f, 860f), new Vector2(1260f, 280f) };
        for (int i = 0; i < stomps.Length; i++)
        {
            Cue(p, new ComicWordCue { at = stomps[i], text = "STOMP!", position = where[i], rotation = i % 2 == 0 ? -7f : 6f, size = 118f + i * 16f, color = Fire, style = ComicWordStyle.Slam, hold = 0.45f, sound = Sfx("story2_stomp"), volume = 0.75f + i * 0.1f });
            Cue(p, new ComicShakeCue { at = stomps[i], amplitude = 12f + i * 4f, duration = 0.3f });
        }
        Cue(p, new ComicCameraCue { at = 0.2f, focus = new Vector2(960f, 540f), zoom = 1.08f, duration = 4f, ease = ComicEaseType.InOutQuad });
        return p;
    }

    /// <summary>Panel 7: out of the dark into daylight: a moment of relief.</summary>
    private static ComicPage Page07_Escape()
    {
        var p = Page("07 Escape", LightBg, 4.6f, ComicPageExit.SlideLeft, 0.45f, 0.06f);
        Ambience(p, 0f, 0, null, 0f, 1.2f);                              // the cave falls away behind
        Ambience(p, 0.2f, 1, "forest_wind_loop", 0.45f, 2f);            // open air
        Cue(p, new ComicFlashCue { at = 0f, color = Color.white, peak = 1f, attack = 0.01f, release = 1.3f });
        var exit = Panel(p, "exit", "ch02_07_exit", 120, 70, 1680, 940);
        exit.zoom = 1.18f; exit.zoomEnd = 1f; exit.driftDuration = 4.6f;
        Cue(p, new ComicPanelInCue { at = 0f, panel = "exit", entrance = ComicEntrance.Fade, duration = 0.3f });
        Cue(p, new ComicCaptionCue { at = 1.6f, text = "Out into the light.", position = new Vector2(150f, 900f) });
        return p;
    }

    // ================================================================ THE FOREST ROAD

    /// <summary>Panel 8: something in the bushes: a wrecked motorcycle, long dead.</summary>
    private static ComicPage Page08_SomethingInTheBushes()
    {
        var p = Page("08 Something in the bushes", DayBg, 6.2f, ComicPageExit.SlideLeft, 0.45f, 0.08f);
        Ambience(p, 0f, 1, "forest_wind_loop", 0.35f, 1f);

        var road = Panel(p, "road", "ch02_08_bushes", 60, 60, 1240, 700, -1f);
        road.focus = new Vector2(0.42f, 0.5f); road.zoom = 1.05f; road.focusEnd = new Vector2(0.55f, 0.48f); road.zoomEnd = 1.12f; road.driftDuration = 6f;
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "road", entrance = ComicEntrance.WipeLeftToRight, duration = 0.9f });
        Cue(p, new ComicSoundCue { at = 0.9f, clip = Sfx("story_forest_steps"), volume = 0.55f });

        var wreck = Panel(p, "wreck", "ch02_08b_wreck", 1240, 360, 640, 660, 2.5f);
        Cue(p, new ComicWordCue { at = 2.3f, text = "SHFF", position = new Vector2(1330f, 385f), rotation = -6f, size = 70f, color = Leaf, style = ComicWordStyle.Pop, hold = 0.7f, sound = Sfx("story_leaves_rustle"), volume = 0.8f });
        Cue(p, new ComicPanelInCue { at = 2.4f, panel = "wreck", entrance = ComicEntrance.Pop, duration = 0.25f });
        Cue(p, new ComicCaptionCue { at = 3.4f, text = "Half-buried in the brush... a machine. Long dead.", position = new Vector2(90f, 830f), maxWidth = 1000f });
        return p;
    }

    /// <summary>Panel 9: the robot pours its own current into the wreck. ZZZT! ... KRRR-CHNK! The lamp lights.</summary>
    private static ComicPage Page09_TheSpark()
    {
        var p = Page("09 The spark", DayBg, 6.8f, ComicPageExit.FallAway, 0.5f, 0.08f);
        Ambience(p, 0f, 1, "forest_wind_loop", 0.25f, 1f);

        var spark = Panel(p, "spark", "ch02_09_spark", 80, 70, 1760, 940, -1f);
        spark.focus = new Vector2(0.52f, 0.48f); spark.zoom = 1.1f; spark.focusEnd = new Vector2(0.58f, 0.48f); spark.zoomEnd = 1.25f; spark.driftDuration = 6.8f;
        // The same drawing with the lamp alive, cross-faded in at the KRRR-CHNK; glows on the hand and the lamp.
        spark.layers.Add(new ComicLayerDef { id = "lit", texture = Art("ch02_09b_spark_lit"), followArt = true, rect = new Rect(0f, 0f, 1f, 1f), alpha = 0f });
        spark.layers.Add(Glow("arc", "fx_glow", new Vector2(0.525f, 0.453f), new Vector2(0.16f, 0.26f), new Color(0.55f, 0.88f, 1f), 0f, 16f));
        spark.layers.Add(Glow("lamp", "fx_glow", new Vector2(0.711f, 0.526f), new Vector2(0.2f, 0.34f), new Color(1f, 0.93f, 0.7f), 0f, 8f));
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "spark", entrance = ComicEntrance.SlideFromBottom, duration = 0.6f });

        // The current goes in: word, crackle, blue flash, arcs.
        Cue(p, new ComicWordCue { at = 1.0f, text = "ZZZT!", position = new Vector2(700f, 230f), rotation = -10f, size = 150f, color = Electric, style = ComicWordStyle.Flicker, hold = 0.8f, sound = Sfx("story2_zzzt") });
        Cue(p, new ComicFlashCue { at = 1.0f, color = new Color(0.55f, 0.85f, 1f), peak = 0.3f, attack = 0.01f, release = 0.2f });
        Cue(p, new ComicLayerCue { at = 1.0f, panel = "spark", layer = "arc", alpha = 1f, duration = 0.3f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicShakeCue { at = 1.0f, amplitude = 8f, duration = 0.25f });
        Cue(p, new ComicWordCue { at = 2.1f, text = "ZZZT!", position = new Vector2(1360f, 300f), rotation = 8f, size = 112f, color = Electric, style = ComicWordStyle.Flicker, hold = 0.7f, sound = Sfx("story2_zzzt"), volume = 0.8f, pitch = 1.15f });
        Cue(p, new ComicFlashCue { at = 2.1f, color = new Color(0.55f, 0.85f, 1f), peak = 0.2f, attack = 0.01f, release = 0.2f });

        // ...and the machine answers: the clunk of something old engaging, the lamp coming on.
        Cue(p, new ComicWordCue { at = 3.3f, text = "KRRR-CHNK!", position = new Vector2(1230f, 830f), rotation = -6f, size = 150f, color = Servo, style = ComicWordStyle.Slam, hold = 1.1f, sound = Sfx("story2_krrr_chnk") });
        Cue(p, new ComicLayerCue { at = 3.3f, panel = "spark", layer = "lit", alpha = 1f, duration = 0.35f });
        Cue(p, new ComicLayerCue { at = 3.35f, panel = "spark", layer = "lamp", alpha = 1f, duration = 0.45f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 3.4f, panel = "spark", layer = "arc", alpha = 0f, duration = 0.6f });
        Cue(p, new ComicFlashCue { at = 3.3f, color = new Color(1f, 0.92f, 0.65f), peak = 0.35f, attack = 0.02f, release = 0.4f });
        Cue(p, new ComicJoltCue { at = 3.3f, strength = 0.05f, duration = 0.3f });
        Cue(p, new ComicCameraCue { at = 3.4f, focus = PagePoint(spark, new Vector2(0.66f, 0.5f)), zoom = 1.12f, duration = 1.8f, ease = ComicEaseType.InOutQuad });
        return p;
    }

    /// <summary>Panel 10: the engine catches. VRRROOOM! The headlight blazes.</summary>
    private static ComicPage Page10_TheEngine()
    {
        var p = Page("10 The engine", DayBg, 4.4f, ComicPageExit.SlideUp, 0.4f, 0.1f);
        var engine = Panel(p, "engine", "ch02_10_engine", 1060, 30, 800, 1020, 3f);
        engine.layers.Add(Glow("lamp", "fx_glow", new Vector2(0.661f, 0.441f), new Vector2(0.4f, 0.3f), new Color(1f, 0.93f, 0.7f, 0.8f), 0f));
        engine.layers.Add(new ComicLayerDef { id = "lines", texture = Fx("fx_focus_lines"), rect = new Rect(-0.2f, -0.2f, 1.4f, 1.4f), color = new Color(0f, 0f, 0f, 0.5f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 0.05f, panel = "engine", entrance = ComicEntrance.Slam, duration = 0.12f });
        Cue(p, new ComicWordCue { at = 0.05f, text = "VRRROOOM!", position = new Vector2(560f, 520f), rotation = -8f, size = 200f, color = Headlight, style = ComicWordStyle.Explode, hold = 1.3f, exit = ComicWordExit.Burst, sound = Sfx("story2_engine_start") });
        Cue(p, new ComicShakeCue { at = 0.05f, amplitude = 22f, duration = 0.8f });
        Cue(p, new ComicJoltCue { at = 0.05f, strength = 0.08f, duration = 0.35f });
        Cue(p, new ComicFlashCue { at = 0.05f, color = new Color(1f, 0.95f, 0.8f), peak = 0.55f, attack = 0.01f, release = 0.35f });
        Cue(p, new ComicLayerCue { at = 0.05f, panel = "engine", layer = "lines", alpha = 1f, duration = 0.05f });
        Cue(p, new ComicLayerCue { at = 0.1f, panel = "engine", layer = "lamp", alpha = 1f, duration = 0.3f, mode = ComicLayerMode.Pulse, period = 0.35f });
        Ambience(p, 1.1f, 0, "chase_engine_loop", 0.35f, 0.6f); // the motor settles into its idle
        return p;
    }

    /// <summary>Panel 11: the robot hops on; behind it, the giant is still coming.</summary>
    private static ComicPage Page11_MountUp()
    {
        var p = Page("11 Mount up", DayBg, 5.6f, ComicPageExit.FallAway, 0.5f, 0.08f);
        Ambience(p, 0f, 0, "chase_engine_loop", 0.3f, 0.3f);

        var mount = Panel(p, "mount", "ch02_11_mount", 70, 60, 1180, 664, -1.5f);
        mount.focus = new Vector2(0.55f, 0.48f); mount.zoom = 1.1f; mount.focusEnd = new Vector2(0.55f, 0.45f); mount.zoomEnd = 1.15f; mount.driftDuration = 5f;
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "mount", entrance = ComicEntrance.SnapFromLeft, duration = 0.35f });
        Cue(p, new ComicWordCue { at = 0.45f, text = "HUP!", position = new Vector2(330f, 160f), rotation = -8f, size = 86f, color = Steel, style = ComicWordStyle.Pop, hold = 0.7f, sound = Sfx("story2_tap"), volume = 0.7f, pitch = 0.7f });

        // Behind: the giant bursting out of the trees, eyes red.
        var back = Panel(p, "back", "ch02_11b_look_back", 440, 600, 1430, 430, 1f);
        back.focus = back.focusEnd = new Vector2(0.58f, 0.52f);
        back.layers.Add(SpeedLines(new Color(1f, 1f, 1f, 0.25f), 1.8f));
        Cue(p, new ComicPanelInCue { at = 2.0f, panel = "back", entrance = ComicEntrance.SnapFromRight, duration = 0.3f });
        Cue(p, new ComicWordCue { at = 2.1f, text = "STOMP", position = new Vector2(760f, 650f), rotation = 6f, size = 110f, color = Fire, style = ComicWordStyle.Slam, hold = 0.5f, sound = Sfx("story2_stomp"), volume = 0.9f });
        Cue(p, new ComicShakeCue { at = 2.1f, amplitude = 14f, duration = 0.3f });
        Cue(p, new ComicWordCue { at = 2.8f, text = "STOMP", position = new Vector2(1180f, 990f), rotation = -5f, size = 124f, color = Fire, style = ComicWordStyle.Slam, hold = 0.5f, sound = Sfx("story2_stomp") });
        Cue(p, new ComicShakeCue { at = 2.8f, amplitude = 18f, duration = 0.35f });
        Cue(p, new ComicCaptionCue { at = 3.4f, text = "It was still coming.", position = new Vector2(90f, 790f) });
        return p;
    }

    /// <summary>
    /// Panel 12 and the hand-over: the robot on the bike, the giant at its back. The panel grows to just past the screen
    /// edges, framed exactly like the chase camera's first view, and dissolves into the live game: the drawing comes to
    /// life. CHAPTER 02 / THE AWAKENING, and the ride starts.
    /// </summary>
    private static ComicPage Page12_Ride()
    {
        var p = Page("12 Ride", DayBg, 11.4f, ComicPageExit.None, 0f, 0.08f);
        Cue(p, new ComicEventCue { at = 0f, eventId = "PrepareWorld", fireOnSkip = true }); // the chase starts rendering, still hidden
        Cue(p, new ComicCameraCue { at = 0f, focus = new Vector2(960f, 540f), zoom = 1f, duration = 0f });
        Ambience(p, 0f, 0, "chase_engine_loop", 0.45f, 0.4f);

        var hero = Panel(p, "hero", "ch02_12_hero", 200, 118, 1520, 855); // exactly 16:9: the whole drawing
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "hero", entrance = ComicEntrance.UnfoldHorizontal, duration = 0.45f });
        Cue(p, new ComicWordCue { at = 0.5f, text = "VRRM!", position = new Vector2(1500f, 120f), rotation = 6f, size = 110f, color = Headlight, style = ComicWordStyle.Stretch, hold = 0.9f, sound = Sfx("story2_engine_start"), volume = 0.6f, pitch = 1.2f });

        // The panel grows to fill the screen (just past its edges, so its frame leaves the view)...
        Cue(p, new ComicPanelMoveCue { at = 1.7f, panel = "hero", to = Chapter02PanelShots.HeroScreenRect, rotation = 0f, duration = 0.9f });
        Ambience(p, 2.6f, 0, null, 0f, 0.7f);
        Ambience(p, 2.6f, 1, null, 0f, 0.7f);
        // ...and dissolves into the live view of the same frame.
        Cue(p, new ComicEventCue { at = 2.7f, eventId = "RevealWorld", fireOnSkip = true });
        Cue(p, new ComicRevealWorldCue { at = 2.7f, duration = 1.1f });
        Cue(p, new ComicMarkerCue { at = 3.9f, markerName = "skip" });

        // Chapter title card on the live game view; the ride starts under it.
        Cue(p, new ComicLabelCue { at = 3.9f, text = "CHAPTER 02", style = ComicLabelStyle.Kicker, position = new Vector2(480f, 766f), size = 40f, hold = 4.0f, space = ComicSpace.Screen });
        Cue(p, new ComicLabelCue { at = 4.15f, text = "THE AWAKENING", style = ComicLabelStyle.Title, position = new Vector2(480f, 846f), size = 112f, hold = 3.8f, space = ComicSpace.Screen });
        Cue(p, new ComicEventCue { at = 4.3f, eventId = "GameplayStart", fireOnSkip = true });
        Cue(p, new ComicLabelCue { at = 4.7f, text = "Outrun it.", style = ComicLabelStyle.Subtitle, position = new Vector2(480f, 982f), size = 46f, hold = 3.2f, space = ComicSpace.Screen });
        return p;
    }

    // ================================================================ helpers

    private static ComicPage Page(string name, Color bg, float duration, ComicPageExit exit, float exitDuration, float halftone = 0.12f) =>
        new ComicPage { name = name, background = bg, duration = duration, exit = exit, exitDuration = exitDuration, halftone = halftone };

    private static ComicPanelDef Panel(ComicPage p, string id, string art, float x, float y, float w, float h, float rotation = 0f)
    {
        var def = new ComicPanelDef { id = id, art = Art(art), rect = new Rect(x, y, w, h), rotation = rotation };
        p.panels.Add(def);
        return def;
    }

    /// <summary>A close-up panel cut from a larger illustration.</summary>
    private static ComicPanelDef Crop(ComicPage p, string id, string art, Vector2 focus, float zoom, float x, float y, float w, float h, float rotation)
    {
        var def = Panel(p, id, art, x, y, w, h, rotation);
        def.focus = def.focusEnd = focus;
        def.zoom = def.zoomEnd = zoom;
        return def;
    }

    /// <summary>A glow on a detail of the drawing (centre and size as 0..1 of the image, y down).</summary>
    private static ComicLayerDef Glow(string id, string texture, Vector2 centre, Vector2 size, Color color, float alpha = 0f, float flicker = 0f) =>
        new ComicLayerDef { id = id, texture = Fx(texture), followArt = true, rect = new Rect(centre.x - size.x * 0.5f, centre.y - size.y * 0.5f, size.x, size.y), additive = true, color = color, alpha = alpha, flicker = flicker };

    private static ComicLayerDef SpeedLines(Color color, float speed) =>
        new ComicLayerDef { id = "speed", texture = Fx("fx_speed_lines"), rect = new Rect(0f, 0f, 1f, 1f), color = color, uvScroll = new Vector2(speed, 0f), uvTiling = new Vector2(2f, 1f) };

    /// <summary>
    /// Where a point of a panel's drawing (0..1 of the image, y down) lands on the page when the panel enters (its
    /// entrance focus and zoom; the panel's tilt is ignored). Places words and balloon tails on the art.
    /// </summary>
    private static Vector2 PagePoint(ComicPanelDef def, Vector2 image)
    {
        Rect uv = ComicLayout.Cover(def.art, def.rect.size, def.focus, def.zoom);
        float u = (image.x - uv.x) / uv.width;
        float vUp = (1f - image.y - uv.y) / uv.height;
        return new Vector2(def.rect.x + u * def.rect.width, def.rect.y + (1f - vUp) * def.rect.height);
    }

    private static T Cue<T>(ComicPage p, T cue) where T : ComicCue
    {
        p.cues.Add(cue);
        return cue;
    }

    private static void Ambience(ComicPage p, float at, int channel, string clip, float volume, float fade) =>
        p.cues.Add(new ComicAmbienceCue { at = at, channel = channel, clip = string.IsNullOrEmpty(clip) ? null : Sfx(clip), volume = volume, fade = fade });

    private static Texture2D Art(string id) => Load<Texture2D>($"{PanelDir}/{id}.png");
    private static Texture2D Fx(string name) => Load<Texture2D>($"{FxDir}/{name}.png");

    /// <summary>A sound from Assets/Audio/Story, or from Assets/Audio/SFX if it is not a story sound.</summary>
    private static AudioClip Sfx(string name)
    {
        var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/Story/{name}.wav");
        if (c == null) c = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/SFX/{name}.wav");
        if (c == null) Debug.LogWarning("Chapter02IntroBuilder: missing sound " + name);
        return c;
    }

    private static T Load<T>(string path) where T : Object
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a == null) Debug.LogWarning("Chapter02IntroBuilder: missing " + path);
        return a;
    }

    private static string ConfigureTextures()
    {
        int n = 0;
        if (!AssetDatabase.IsValidFolder(PanelDir)) return "  WARNING no panel folder " + PanelDir + "\n";
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PanelDir }))
        {
            var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
            if (ti == null) continue;
            bool changed = ti.textureType != TextureImporterType.Default || ti.mipmapEnabled || ti.wrapMode != TextureWrapMode.Clamp ||
                           ti.maxTextureSize != 2048 || ti.npotScale != TextureImporterNPOTScale.None || ti.alphaIsTransparency ||
                           ti.textureCompression != TextureImporterCompression.Compressed;
            if (!changed) continue;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 2048;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
            n++;
        }
        return $"  textures: {n} Chapter 02 panel images re-imported as UI art (no mipmaps, clamp, max 2048, compressed)\n";
    }

    private static string Summarise(ComicSequence seq)
    {
        var sb = new StringBuilder();
        float t = seq.startDelay;
        int cues = 0, words = 0, sounds = 0, panels = 0, balloons = 0;
        var missing = new List<string>();
        for (int i = 0; i < seq.pages.Count; i++)
        {
            var p = seq.pages[i];
            sb.AppendLine($"  page {i:00} '{p.name}' starts {t:0.0}s, {p.panels.Count} panels, {p.cues.Count} cues, {p.duration:0.0}s + exit {p.exit} {p.exitDuration:0.0}s");
            panels += p.panels.Count;
            cues += p.cues.Count;
            foreach (var panel in p.panels)
            {
                if (panel.art == null) missing.Add($"{p.name}/{panel.id}");
                foreach (var l in panel.layers) if (l.texture == null) missing.Add($"{p.name}/{panel.id}/{l.id}");
            }
            foreach (var c in p.cues)
            {
                if (c is ComicWordCue w) { words++; if (w.sound != null) sounds++; else if (!string.IsNullOrEmpty(w.text)) missing.Add($"{p.name}/word {w.text} (no sound)"); }
                if (c is ComicSoundCue s) { if (s.clip != null) sounds++; else missing.Add($"{p.name}/sound"); }
                if (c is ComicSpeechCue sp) { balloons++; if (sp.voice == null) missing.Add($"{p.name}/voice"); }
                if (c is ComicEventCue e) sb.AppendLine($"    event '{e.eventId}' at {t + e.at:0.00}s (fires on skip: {e.fireOnSkip})");
                if (c is ComicMarkerCue m) sb.AppendLine($"    marker '{m.markerName}' at {t + m.at:0.00}s");
            }
            t += p.duration + (p.exit == ComicPageExit.None ? 0f : p.exitDuration);
        }
        sb.AppendLine($"  total {t:0.0}s, {seq.pages.Count} pages, {panels} panels, {cues} cues, {words} sound-effect words, {balloons} speech balloon(s), {sounds} cues with sound");
        sb.AppendLine(missing.Count == 0 ? "  CHECK art and sound: every panel, layer, word and voice has its asset" : "  CHECK MISSING: " + string.Join(", ", missing));
        return sb.ToString();
    }
}
