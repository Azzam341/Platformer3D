using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Chapter 01 storyboard, "THE LAST ONE", in two parts around the lab level:
///   Part 1 (opens SciFiFacility): the lab, the five that vanished, the last one, its awakening and the alarm; the
///          awakening panel fills the screen, the robot's eyes flare and the white dissolves into the live lab.
///   Part 2 (opens ForestEscape, after the lab's exit): out into the night, the forest, the fallen companion and its
///          gun, the first shot, then the dissolve into the forest level.
/// The attack page (guards, the door, the blast, the glass, the run) is not played: the lab level is the playable
/// version of that escape. Add <see cref="Page04_TheAttack"/> back at the start of part 2 to show it as a cut-scene.
/// Page coordinates are 1920 x 1080 pixels from the top-left (y down); times are seconds from the start of each page.
///
/// Rules this storyboard keeps: every sound belongs to an on-screen action (and a word cue plays its sound in the same
/// frame as its word); no two neighbouring panels use the same entrance; pauses before the reveals; no explanation of
/// why the five escaped, who destroyed the companion or what is hunting the robot.
/// </summary>
public static partial class Chapter01IntroBuilder
{
    // Page colours.
    private static readonly Color LabBg = new Color(0.025f, 0.035f, 0.055f);
    private static readonly Color AlertBg = new Color(0.07f, 0.012f, 0.02f);
    private static readonly Color ForestBg = new Color(0.018f, 0.04f, 0.028f);

    // Word colours.
    private static readonly Color Steel = new Color(0.84f, 0.9f, 0.98f);
    private static readonly Color Electric = new Color(0.62f, 0.93f, 1f);
    private static readonly Color Fire = new Color(1f, 0.6f, 0.14f);
    private static readonly Color Alarm = new Color(1f, 0.38f, 0.32f);
    private static readonly Color Servo = new Color(1f, 0.84f, 0.38f);
    private static readonly Color Energy = new Color(0.5f, 0.86f, 1f);
    private static readonly Color Leaf = new Color(0.72f, 0.9f, 0.66f);

    // Art positions (0..1 of the image, y down) measured by the panel studio's projected anchors (Library/StoryRenders/*_meta.json).
    private static readonly float[] ChamberX = { 0.098f, 0.259f, 0.42f, 0.58f, 0.741f, 0.902f };

    /// <summary>Part 1, before the lab level: up to the robot waking in its chamber.</summary>
    private static List<ComicPage> BuildPart1Lab() => new List<ComicPage>
    {
        Page00_BeneathTheRuins(),
        Page01_FiveDisappeared(),
        Page02_TheLastOne(),
        Page03_Activation(), // ends in the hand-over to the lab level
    };

    /// <summary>Part 2, after the lab level's exit: out into the night, the forest and the gun.</summary>
    private static List<ComicPage> BuildPart2Forest() => new List<ComicPage>
    {
        Page05_Escape(),
        Page06_IntoTheUnknown(),
        Page07_SomethingFollowing(),
        Page08_TheRemains(),
        Page09_TheWeapon(),
        Page10_TheFirstShot(), // ends in the hand-over to the forest level
    };

    // ================================================================ SCENE 1: THE LABORATORY

    /// <summary>Panels 1-2: the dark facility, then six chambers lighting up one by one. "Six were created."</summary>
    private static ComicPage Page00_BeneathTheRuins()
    {
        var p = Page("01 Beneath the ruins", LabBg, 8.6f, ComicPageExit.FallAway, 0.7f);
        Ambience(p, 0f, 0, "story_lab_hum_loop", 0.5f, 2.5f);

        var facility = Panel(p, "facility", "ch01_01_facility", 70, 50, 1780, 610);
        facility.skewBottomRight = new Vector2(0f, -46f);
        facility.zoom = 1.25f; facility.zoomEnd = 1f; facility.focusEnd = new Vector2(0.5f, 0.55f); facility.driftDuration = 8f;
        facility.tint = new Color(0.95f, 0.97f, 1f);
        // The camera starts close on the facility and pulls back to make room for the chambers.
        Cue(p, new ComicCameraCue { at = 0f, focus = new Vector2(960f, 370f), zoom = 1.12f, duration = 0f });
        Cue(p, new ComicPanelInCue { at = 0.4f, panel = "facility", entrance = ComicEntrance.FadeFromBlack, duration = 2.2f });
        Cue(p, new ComicCaptionCue { at = 1.8f, text = "Somewhere beneath the ruins...", position = new Vector2(110f, 585f) });
        Cue(p, new ComicCameraCue { at = 3.4f, focus = new Vector2(960f, 540f), zoom = 1f, duration = 1.4f });

        // One wide illustration cut into six chamber panels; each chamber's light flickers on as its panel snaps in.
        for (int i = 0; i < 6; i++)
        {
            var c = Panel(p, "c" + (i + 1), "ch01_02_chambers", 105 + i * 288, 700, 270, 330);
            c.focus = c.focusEnd = new Vector2(ChamberX[i], 0.5f);
            c.zoom = c.zoomEnd = 2.05f;
            c.skewTopLeft = new Vector2(0f, i % 2 == 0 ? 12f : -6f);
            c.skewTopRight = new Vector2(0f, i % 2 == 0 ? -6f : 12f);
            c.tint = new Color(0.22f, 0.24f, 0.28f);
            float at = 4.3f + i * 0.16f;
            Cue(p, new ComicPanelInCue { at = at, panel = c.id, entrance = ComicEntrance.SnapFromBottom, duration = 0.32f });
            Cue(p, new ComicPanelTintCue { at = at + 0.22f, panel = c.id, tint = new Color(0.9f, 0.95f, 1f), duration = 0.35f, flicker = true });
            Cue(p, new ComicSoundCue { at = at + 0.22f, clip = Sfx("story_light_tick"), volume = 0.7f, pitch = 0.9f + i * 0.05f });
        }
        Cue(p, new ComicCaptionCue { at = 6.0f, text = "Six were created.", position = new Vector2(1330f, 590f) });
        // Foreshadowing: five chambers go dark again, the sixth stays lit.
        for (int i = 0; i < 5; i++)
            Cue(p, new ComicPanelTintCue { at = 7.4f + i * 0.05f, panel = "c" + (i + 1), tint = new Color(0.3f, 0.33f, 0.38f), duration = 0.8f });
        return p;
    }

    /// <summary>Panel 3: rapid fragments of the past. Nothing shows who did it. "Five disappeared."</summary>
    private static ComicPage Page01_FiveDisappeared()
    {
        var p = Page("02 Five disappeared", LabBg, 6.6f, ComicPageExit.SlideLeft, 0.4f);

        var broken = Panel(p, "broken", "ch01_03a_broken_chamber", 80, 60, 560, 640, -1.5f);
        broken.skewBottomRight = new Vector2(-60f, 0f);
        broken.zoomEnd = 1.1f; broken.driftDuration = 6f;
        Cue(p, new ComicPanelInCue { at = 0.15f, panel = "broken", entrance = ComicEntrance.Slam, duration = 0.16f });

        var sparks = Panel(p, "sparks", "ch01_03b_sparks", 690, 40, 560, 430, 2f);
        sparks.layers.Add(new ComicLayerDef { id = "glow", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.42f, 0.42f, 0.3f, 0.3f), additive = true, color = new Color(0.6f, 0.9f, 1f), alpha = 0f, flicker = 18f });
        Cue(p, new ComicPanelInCue { at = 0.6f, panel = "sparks", entrance = ComicEntrance.SnapFromRight, duration = 0.3f });
        // The machine shorts out: word, crackle and the panel's glow in the same instant.
        Cue(p, new ComicWordCue { at = 0.95f, text = "BZZT!", position = new Vector2(1140f, 130f), rotation = 8f, size = 112f, color = Electric, style = ComicWordStyle.Flicker, hold = 0.8f, sound = Sfx("story_spark"), volume = 0.8f });
        Cue(p, new ComicLayerCue { at = 0.95f, panel = "sparks", layer = "glow", alpha = 1f, duration = 0.4f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicFlashCue { at = 0.95f, color = new Color(0.75f, 0.9f, 1f), peak = 0.18f, attack = 0.02f, release = 0.15f });
        Cue(p, new ComicLayerCue { at = 2.4f, panel = "sparks", layer = "glow", alpha = 0f, duration = 0.5f });

        Panel(p, "door", "ch01_03c_door", 1300, 50, 540, 700, 1.5f);
        Cue(p, new ComicPanelInCue { at = 1.5f, panel = "door", entrance = ComicEntrance.SnapFromTop, duration = 0.35f });

        var corridor = Panel(p, "corridor", "ch01_03d_corridor", 150, 640, 1620, 380, -1f);
        corridor.skewTopLeft = new Vector2(0f, 40f);
        corridor.focus = new Vector2(0.4f, 0.5f); corridor.focusEnd = new Vector2(0.6f, 0.5f); corridor.zoom = corridor.zoomEnd = 1.1f; corridor.driftDuration = 5f;
        Cue(p, new ComicPanelInCue { at = 2.3f, panel = "corridor", entrance = ComicEntrance.WipeLeftToRight, duration = 0.9f });
        Cue(p, new ComicCaptionCue { at = 3.4f, text = "Five disappeared.", position = new Vector2(700f, 525f) });
        Cue(p, new ComicCameraCue { at = 3.0f, focus = new Vector2(960f, 700f), zoom = 1.06f, duration = 3.5f, ease = ComicEaseType.InOutQuad });
        return p;
    }

    /// <summary>Panel 4: the protagonist in the dark; a slow reveal, then its eyes light up. "One was left behind."</summary>
    private static ComicPage Page02_TheLastOne()
    {
        var p = Page("03 The last one", LabBg, 7.4f, ComicPageExit.FadeBlack, 0.7f, 0.06f);
        Ambience(p, 0f, 0, "story_lab_hum_loop", 0.22f, 2f); // the room goes quiet

        var last = Panel(p, "lastone", "ch01_04_last_one", 150, 80, 1620, 920);
        last.tint = new Color(0.55f, 0.62f, 0.75f);
        last.focus = new Vector2(0.5f, 0.45f); last.zoom = 1.05f; last.focusEnd = new Vector2(0.5f, 0.42f); last.zoomEnd = 1.25f; last.driftDuration = 8f;
        // Eye glows sit on the illustration's eyes (Follow Art keeps them there while the art drifts).
        last.layers.Add(new ComicLayerDef { id = "halo", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.42f, 0.34f, 0.16f, 0.2f), additive = true, color = new Color(0.5f, 0.8f, 1f, 0.6f), alpha = 0f });
        last.layers.Add(new ComicLayerDef { id = "eyeL", texture = Fx("fx_eye_glow"), followArt = true, rect = new Rect(0.522f, 0.375f, 0.03f, 0.107f), additive = true, color = new Color(0.85f, 0.95f, 1f), alpha = 0f });
        last.layers.Add(new ComicLayerDef { id = "eyeR", texture = Fx("fx_eye_glow"), followArt = true, rect = new Rect(0.448f, 0.397f, 0.03f, 0.107f), additive = true, color = new Color(0.85f, 0.95f, 1f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 0.4f, panel = "lastone", entrance = ComicEntrance.FadeFromBlack, duration = 3.2f });
        // A held beat in the dark, then the eyes come on with their power hum.
        Cue(p, new ComicLayerCue { at = 3.9f, panel = "lastone", layer = "eyeL", alpha = 1f, duration = 0.9f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 3.9f, panel = "lastone", layer = "eyeR", alpha = 1f, duration = 0.9f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 3.9f, panel = "lastone", layer = "halo", alpha = 1f, duration = 1.2f });
        Cue(p, new ComicSoundCue { at = 3.9f, clip = Sfx("story_eye_glow"), volume = 0.8f });
        Cue(p, new ComicPanelTintCue { at = 4.1f, panel = "lastone", tint = new Color(0.8f, 0.86f, 0.95f), duration = 1.5f });
        Cue(p, new ComicCaptionCue { at = 5.0f, text = "One was left behind.", position = new Vector2(660f, 960f) });
        return p;
    }

    // ================================================================ SCENE 2: THE ESCAPE

    /// <summary>
    /// Panels 5-6 and the end of part 1: warning, awakening, first movement; the personnel behind the glass and the
    /// alarm. Then the awakening panel fills the screen, the robot's eyes flare, the white dissolves into the live lab
    /// and the level starts: PROLOGUE, THE FACILITY, "Escape the facility."
    /// </summary>
    private static ComicPage Page03_Activation()
    {
        var p = Page("04 Activation", AlertBg, 13.6f, ComicPageExit.None, 0f);
        // Red warning light floods the page, then keeps pulsing.
        Cue(p, new ComicFlashCue { at = 0f, color = new Color(1f, 0.08f, 0.08f), peak = 0.55f, attack = 0.02f, release = 0.35f });
        Cue(p, new ComicFlashCue { at = 0.6f, color = new Color(1f, 0.08f, 0.08f), peak = 0.16f, attack = 0.12f, release = 0.4f, repeat = 9, period = 0.75f });

        Panel(p, "monitor", "ch01_05a_monitor", 90, 60, 800, 480, -2f);
        Cue(p, new ComicPanelInCue { at = 0f, panel = "monitor", entrance = ComicEntrance.Slam, duration = 0.14f });
        Cue(p, new ComicShakeCue { at = 0.05f, amplitude = 10f, duration = 0.25f });
        // The monitor's message and its warning beeps start together; the text blinks with the beeps.
        Cue(p, new ComicLabelCue { at = 0.2f, text = "CONTAINMENT FAILURE", style = ComicLabelStyle.Monitor, position = new Vector2(490f, 276f), rotation = -2f, size = 50f, blinkPeriod = 0.22f });
        Cue(p, new ComicSoundCue { at = 0.2f, clip = Sfx("story_warning_beep"), volume = 0.85f });

        var awake = Panel(p, "awake", "ch01_05b_awakening", 960, 30, 880, 1010, 1.5f);
        awake.tint = new Color(1f, 0.86f, 0.86f);
        // Framed on the face (eyes at 0.47 of the portrait art), so the full-screen close-up at the end keeps the eyes centred.
        awake.focus = awake.focusEnd = new Vector2(0.5f, 0.47f);
        awake.zoomEnd = 1.12f; awake.driftDuration = 9f;
        awake.layers.Add(new ComicLayerDef { id = "mist", texture = Fx("fx_mist"), rect = new Rect(-0.1f, 0.5f, 1.2f, 0.5f), color = new Color(0.85f, 0.9f, 1f, 0.85f), alpha = 0f, drift = new Vector2(60f, -30f), driftDuration = 4f });
        // Eye glows on the illustration's eyes (anchors eyeL 0.534/0.475, eyeR 0.402/0.478), off until the final flare.
        awake.layers.Add(new ComicLayerDef { id = "halo", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.167f, 0.302f, 0.6f, 0.35f), additive = true, color = new Color(0.75f, 0.9f, 1f, 0.45f), alpha = 0f });
        awake.layers.Add(new ComicLayerDef { id = "eyeL", texture = Fx("fx_eye_glow"), followArt = true, rect = new Rect(0.517f, 0.448f, 0.034f, 0.055f), additive = true, color = new Color(0.85f, 0.95f, 1f), alpha = 0f });
        awake.layers.Add(new ComicLayerDef { id = "eyeR", texture = Fx("fx_eye_glow"), followArt = true, rect = new Rect(0.385f, 0.45f, 0.034f, 0.055f), additive = true, color = new Color(0.85f, 0.95f, 1f), alpha = 0f });
        // The chamber opens: the panel splits open from the centre like its doors, with the hiss.
        Cue(p, new ComicPanelInCue { at = 1.3f, panel = "awake", entrance = ComicEntrance.SplitHorizontal, duration = 0.55f });
        Cue(p, new ComicWordCue { at = 1.3f, text = "HSSSSS", position = new Vector2(1400f, 935f), rotation = -4f, size = 118f, color = Steel, style = ComicWordStyle.Stretch, hold = 1.0f, sound = Sfx("story_chamber_hiss"), volume = 0.85f });
        Cue(p, new ComicLayerCue { at = 1.35f, panel = "awake", layer = "mist", alpha = 0.9f, duration = 0.6f });
        // First movement in years.
        Cue(p, new ComicCameraCue { at = 2.3f, focus = new Vector2(1400f, 520f), zoom = 1.12f, duration = 0.9f });
        Cue(p, new ComicWordCue { at = 2.6f, text = "WHIRRR", position = new Vector2(1185f, 380f), rotation = 10f, size = 104f, color = Servo, style = ComicWordStyle.Stretch, hold = 0.9f, sound = Sfx("story_servo_whirr"), volume = 0.8f });
        Cue(p, new ComicCameraCue { at = 3.7f, focus = new Vector2(960f, 540f), zoom = 1f, duration = 0.6f });

        // Identification: the personnel behind the glass, the alert banner and the klaxon, together.
        var guards = Panel(p, "guards", "ch01_06_guards", 60, 570, 1000, 470, 2f);
        guards.tint = new Color(1f, 0.9f, 0.9f);
        Cue(p, new ComicPanelInCue { at = 4.0f, panel = "guards", entrance = ComicEntrance.SlideFromLeft, duration = 0.55f });
        Cue(p, new ComicLabelCue { at = 4.6f, text = "UNAUTHORIZED MOVEMENT DETECTED", style = ComicLabelStyle.Alert, position = new Vector2(560f, 610f), rotation = 2f, size = 42f, blinkPeriod = 0.4f });
        Ambience(p, 4.6f, 1, "story_alarm_loop", 0.45f, 0.15f);
        Cue(p, new ComicEventCue { at = 4.6f, eventId = "PrepareWorld", fireOnSkip = true }); // the lab starts rendering, still hidden

        // End of part 1. The other panels fall away and the robot fills the screen...
        Cue(p, new ComicClearPageCue { at = 6.0f, exit = ComicPageExit.FallAway, duration = 0.6f, keep = new List<string> { "awake" } });
        Cue(p, new ComicPanelMoveCue { at = 6.0f, panel = "awake", to = new Rect(-60f, -40f, 2040f, 1160f), rotation = 0f, duration = 1.0f });
        // ...its eyes flare with their power hum, and the light burns to white...
        Cue(p, new ComicLayerCue { at = 7.0f, panel = "awake", layer = "eyeL", alpha = 1f, duration = 0.5f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 7.0f, panel = "awake", layer = "eyeR", alpha = 1f, duration = 0.5f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 7.0f, panel = "awake", layer = "halo", alpha = 1f, duration = 0.7f });
        Cue(p, new ComicSoundCue { at = 7.0f, clip = Sfx("story_eye_glow"), volume = 0.85f });
        Cue(p, new ComicFlashCue { at = 7.4f, color = Color.white, peak = 1f, attack = 0.3f, release = 1.1f });
        Ambience(p, 7.4f, 0, null, 0f, 0.6f);
        Ambience(p, 7.4f, 1, null, 0f, 0.6f);
        // ...and the white fades into the live lab, the robot standing where the level begins.
        Cue(p, new ComicEventCue { at = 7.7f, eventId = "RevealWorld", fireOnSkip = true });
        Cue(p, new ComicRevealWorldCue { at = 7.7f, duration = 0.15f });
        Cue(p, new ComicMarkerCue { at = 8.7f, markerName = "skip" });

        // Title card on the live game view. The lab is the prologue; the forest opens Chapter 01.
        Cue(p, new ComicLabelCue { at = 8.8f, text = "PROLOGUE", style = ComicLabelStyle.Kicker, position = new Vector2(480f, 766f), size = 40f, hold = 4.0f, space = ComicSpace.Screen });
        Cue(p, new ComicLabelCue { at = 9.05f, text = "THE FACILITY", style = ComicLabelStyle.Title, position = new Vector2(480f, 846f), size = 112f, hold = 3.8f, space = ComicSpace.Screen });
        Cue(p, new ComicEventCue { at = 9.5f, eventId = "GameplayStart", fireOnSkip = true });
        Cue(p, new ComicLabelCue { at = 9.9f, text = "Escape the facility.", style = ComicLabelStyle.Subtitle, position = new Vector2(480f, 982f), size = 46f, hold = 3.2f, space = ComicSpace.Screen });
        return p;
    }

    /// <summary>
    /// Panel 7: the attack, in rapid diagonal panels: boots, the door, gunfire, the blast, the glass, the run.
    /// Not in either part (the lab level plays this escape); kept so it can be added back to part 2.
    /// </summary>
    private static ComicPage Page04_TheAttack()
    {
        var p = Page("05 The attack", AlertBg, 8.6f, ComicPageExit.FallAway, 0.6f, 0.16f);

        var advance = Panel(p, "advance", "ch01_07a_advance", -30, 40, 1110, 330, -4f);
        advance.layers.Add(SpeedLines(new Color(1f, 0.85f, 0.85f, 0.35f), 1.6f));
        Cue(p, new ComicPanelInCue { at = 0f, panel = "advance", entrance = ComicEntrance.SnapFromLeft, duration = 0.3f });
        // One boots clip holds four steps; the two words land on the first and third.
        Cue(p, new ComicWordCue { at = 0.1f, text = "STOMP", position = new Vector2(300f, 300f), rotation = -6f, size = 72f, color = Alarm, style = ComicWordStyle.Pop, hold = 0.35f, sound = Sfx("story_boots"), volume = 0.9f });
        Cue(p, new ComicWordCue { at = 0.78f, text = "STOMP", position = new Vector2(760f, 120f), rotation = 5f, size = 82f, color = Alarm, style = ComicWordStyle.Pop, hold = 0.35f });

        // The security door slams down in front of the robot.
        Panel(p, "slam", "ch01_07b_door_slam", 1130, 20, 760, 560, 3f);
        Cue(p, new ComicPanelInCue { at = 1.4f, panel = "slam", entrance = ComicEntrance.DropSlam, duration = 0.22f });
        Cue(p, new ComicWordCue { at = 1.48f, text = "CLANG!", position = new Vector2(1500f, 470f), rotation = -10f, size = 170f, color = Steel, style = ComicWordStyle.Slam, hold = 0.9f, sound = Sfx("story_door_slam") });
        Cue(p, new ComicShakeCue { at = 1.48f, amplitude = 18f, duration = 0.45f });
        Cue(p, new ComicJoltCue { at = 1.48f, strength = 0.05f, duration = 0.3f });

        // The personnel open fire...
        Cue(p, new ComicWordCue { at = 2.5f, text = "BRAKKA", position = new Vector2(520f, 285f), rotation = 4f, size = 90f, color = Alarm, style = ComicWordStyle.Trail, hold = 0.5f, sound = Sfx("story_guard_fire"), volume = 0.85f });
        Cue(p, new ComicFlashCue { at = 2.5f, color = new Color(1f, 0.3f, 0.2f), peak = 0.15f, attack = 0.01f, release = 0.06f, repeat = 3, period = 0.1f });

        // ...and the blast: the biggest impact of the sequence.
        var boom = Panel(p, "boom", "ch01_07c_explosion", 240, 330, 1340, 560, -2f);
        boom.layers.Add(new ComicLayerDef { id = "lines", texture = Fx("fx_focus_lines"), rect = new Rect(-0.1f, -0.25f, 1.2f, 1.5f), color = new Color(0f, 0f, 0f, 0.65f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 3.1f, panel = "boom", entrance = ComicEntrance.Slam, duration = 0.12f });
        Cue(p, new ComicLayerCue { at = 3.1f, panel = "boom", layer = "lines", alpha = 1f, duration = 0.05f });
        Cue(p, new ComicWordCue { at = 3.1f, text = "BOOM!", position = new Vector2(900f, 600f), rotation = -6f, size = 260f, color = Fire, style = ComicWordStyle.Explode, hold = 1.1f, exit = ComicWordExit.Burst, sound = Sfx("story_explosion") });
        Cue(p, new ComicFlashCue { at = 3.1f, color = Color.white, peak = 0.85f, attack = 0.01f, release = 0.35f });
        Cue(p, new ComicShakeCue { at = 3.1f, amplitude = 42f, duration = 0.9f });
        Cue(p, new ComicJoltCue { at = 3.1f, strength = 0.11f, duration = 0.45f });

        // Through the glass.
        var glass = Panel(p, "glass", "ch01_07d_glass", 1100, 500, 760, 540, 6f);
        glass.layers.Add(new ComicLayerDef { id = "crack", texture = Fx("fx_crack"), rect = new Rect(0.1f, 0f, 0.8f, 1f), color = new Color(0.85f, 0.95f, 1f, 0.85f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 4.6f, panel = "glass", entrance = ComicEntrance.SpinSlam, duration = 0.2f });
        Cue(p, new ComicLayerCue { at = 4.65f, panel = "glass", layer = "crack", alpha = 1f, duration = 0.05f });
        Cue(p, new ComicWordCue { at = 4.65f, text = "CRASH!", position = new Vector2(1480f, 760f), rotation = 9f, size = 190f, color = Electric, style = ComicWordStyle.Shatter, hold = 1.0f, exit = ComicWordExit.Scatter, sound = Sfx("story_glass_crash") });
        Cue(p, new ComicShakeCue { at = 4.65f, amplitude = 22f, duration = 0.5f });

        // The run down the corridor.
        var run = Panel(p, "run", "ch01_07e_run", 30, 820, 1860, 240, -1.5f);
        run.layers.Add(SpeedLines(new Color(1f, 1f, 1f, 0.4f), 2.4f));
        Cue(p, new ComicCameraCue { at = 5.9f, focus = new Vector2(960f, 820f), zoom = 1.12f, duration = 0.8f });
        Cue(p, new ComicPanelInCue { at = 6.0f, panel = "run", entrance = ComicEntrance.SnapFromRight, duration = 0.35f });
        Cue(p, new ComicWordCue { at = 6.1f, text = "TAK TAK TAK", position = new Vector2(520f, 900f), rotation = -4f, size = 70f, color = Steel, style = ComicWordStyle.Trail, hold = 1.0f, sound = Sfx("story_robot_run"), volume = 0.85f });
        Cue(p, new ComicCameraCue { at = 7.6f, focus = new Vector2(960f, 540f), zoom = 1f, duration = 0.6f });
        return p;
    }

    /// <summary>Panel 8, the start of part 2: out of the lab into the overgrown night. "Containment failed."</summary>
    private static ComicPage Page05_Escape()
    {
        var p = Page("06 Escape", new Color(0.02f, 0.03f, 0.045f), 6.0f, ComicPageExit.FadeBlack, 0.8f, 0.08f);
        Ambience(p, 0f, 1, "story_alarm_loop", 0.12f, 2f);           // the lab's alarm, faint behind the robot
        Ambience(p, 0.3f, 0, "forest_wind_loop", 0.45f, 2.5f, true); // outside air replaces the lab hum

        var escape = Panel(p, "escape", "ch01_08_escape", 40, 40, 1840, 1000);
        escape.zoom = 1.3f; escape.zoomEnd = 1f; escape.driftDuration = 6f;
        escape.layers.Add(new ComicLayerDef { id = "emergency", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.39f, 0.17f, 0.2f, 0.26f), additive = true, color = new Color(1f, 0.15f, 0.1f, 0.5f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 0.2f, panel = "escape", entrance = ComicEntrance.UnfoldVertical, duration = 0.5f });
        Cue(p, new ComicLayerCue { at = 0.4f, panel = "escape", layer = "emergency", alpha = 0.8f, duration = 0.5f, mode = ComicLayerMode.Pulse, period = 0.75f });
        Cue(p, new ComicCaptionCue { at = 2.0f, text = "Containment failed.", position = new Vector2(120f, 905f) });
        return p;
    }

    // ================================================================ SCENE 3: THE FOREST

    /// <summary>Panel 9: the wide forest with a parallax foreground. "The world had moved on."</summary>
    private static ComicPage Page06_IntoTheUnknown()
    {
        var p = Page("07 Into the unknown", ForestBg, 6.0f, ComicPageExit.SlideLeft, 0.5f);
        var forest = Panel(p, "forest", "ch01_09_forest", 40, 130, 1840, 820);
        forest.skewTopLeft = new Vector2(0f, 30f);
        forest.skewBottomRight = new Vector2(0f, -30f);
        forest.focus = new Vector2(0.42f, 0.5f); forest.focusEnd = new Vector2(0.58f, 0.5f); forest.zoom = 1.12f; forest.zoomEnd = 1.05f; forest.driftDuration = 7f;
        // Foreground undergrowth drifts faster than the art behind it: parallax.
        forest.layers.Add(new ComicLayerDef { id = "ferns", texture = Fx("fx_ferns"), rect = new Rect(-0.1f, 0.62f, 1.3f, 0.45f), drift = new Vector2(-160f, 0f), driftDuration = 7f });
        Cue(p, new ComicPanelInCue { at = 0.2f, panel = "forest", entrance = ComicEntrance.WipeLeftToRight, duration = 1.1f });
        Cue(p, new ComicSoundCue { at = 0.6f, clip = Sfx("story_forest_steps"), volume = 0.8f });
        Cue(p, new ComicCaptionCue { at = 1.8f, text = "The world had moved on.", position = new Vector2(110f, 70f) });
        return p;
    }

    /// <summary>Panel 10: the robot looks back; far behind, a light and a red eye. The pursuer is never shown.</summary>
    private static ComicPage Page07_SomethingFollowing()
    {
        var p = Page("08 Something is following", ForestBg, 6.0f, ComicPageExit.Cut, 0.05f, 0.08f);
        Ambience(p, 0f, 0, "forest_wind_loop", 0.2f, 1.5f);
        Ambience(p, 0f, 1, null, 0f, 1f); // the alarm is gone

        var look = Panel(p, "lookback", "ch01_10a_look_back", 1000, 50, 840, 980, 1.5f);
        look.tint = new Color(0.85f, 0.9f, 0.95f);
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "lookback", entrance = ComicEntrance.SnapFromRight, duration = 0.4f });

        var pursuer = Panel(p, "pursuer", "ch01_10b_pursuer", 80, 300, 880, 470, -1.5f);
        pursuer.tint = new Color(0.7f, 0.75f, 0.8f);
        pursuer.layers.Add(new ComicLayerDef { id = "eye", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.445f, 0.425f, 0.06f, 0.09f), additive = true, color = new Color(1f, 0.15f, 0.1f), alpha = 0f });
        Cue(p, new ComicPanelInCue { at = 1.3f, panel = "pursuer", entrance = ComicEntrance.WipeRightToLeft, duration = 1.6f });
        Cue(p, new ComicSoundCue { at = 1.6f, clip = Sfx("story_pursuer_scan"), volume = 0.85f });
        Cue(p, new ComicLayerCue { at = 2.4f, panel = "pursuer", layer = "eye", alpha = 1f, duration = 0.8f, mode = ComicLayerMode.Pulse, period = 1.2f });
        Cue(p, new ComicCameraCue { at = 2.6f, focus = new Vector2(520f, 535f), zoom = 1.18f, duration = 3.0f, ease = ComicEaseType.InOutQuad });
        return p;
    }

    /// <summary>Panel 11: the discovery, at the robot's pace: the clearing, something under the leaves, a hand, the torso, the face (pause), the weapon.</summary>
    private static ComicPage Page08_TheRemains()
    {
        var p = Page("09 The remains", ForestBg, 11.4f, ComicPageExit.SlideUp, 0.45f, 0.08f);
        Ambience(p, 0f, 0, "forest_wind_loop", 0f, 0.05f);   // a moment of silence after the cut
        Ambience(p, 0.7f, 0, "forest_wind_loop", 0.25f, 2.5f);

        var clearing = Panel(p, "clearing", "ch01_11_remains", 60, 50, 1160, 600);
        clearing.tint = new Color(0.5f, 0.55f, 0.5f);
        clearing.zoomEnd = 1.08f; clearing.driftDuration = 10f;
        clearing.layers.Add(new ComicLayerDef { id = "ferns", texture = Fx("fx_ferns"), rect = new Rect(-0.05f, 0.45f, 1.1f, 0.6f) });
        Cue(p, new ComicPanelInCue { at = 0.3f, panel = "clearing", entrance = ComicEntrance.FadeFromBlack, duration = 1.4f });

        // Something under the leaves: the robot brushes them aside.
        Crop(p, "glint", "ch01_11_remains", new Vector2(0.371f, 0.614f), 3.2f, 900, 430, 330, 250, 4f);
        Cue(p, new ComicWordCue { at = 1.9f, text = "SHFF", position = new Vector2(1085f, 420f), rotation = 6f, size = 64f, color = Leaf, style = ComicWordStyle.Pop, hold = 0.7f, sound = Sfx("story_leaves_rustle"), volume = 0.8f });
        Cue(p, new ComicPanelInCue { at = 2.0f, panel = "glint", entrance = ComicEntrance.Pop, duration = 0.25f });

        Crop(p, "hand", "ch01_11_remains", new Vector2(0.373f, 0.626f), 2.4f, 1270, 50, 590, 330, -2f);
        Cue(p, new ComicPanelInCue { at = 3.4f, panel = "hand", entrance = ComicEntrance.SlideFromRight, duration = 0.9f });
        Crop(p, "torso", "ch01_11_remains", new Vector2(0.34f, 0.41f), 2.0f, 1270, 410, 590, 330, 1.5f);
        Cue(p, new ComicPanelInCue { at = 4.8f, panel = "torso", entrance = ComicEntrance.SlideFromBottom, duration = 0.8f });

        // The face: the slowest reveal of the page, then a pause in near-silence.
        var face = Panel(p, "face", "ch01_11e_face", 60, 690, 760, 350, -1f);
        face.tint = new Color(0.75f, 0.8f, 0.75f);
        face.zoom = face.zoomEnd = 1.15f;
        Ambience(p, 6.2f, 0, "forest_wind_loop", 0.1f, 1f);
        Cue(p, new ComicPanelInCue { at = 6.3f, panel = "face", entrance = ComicEntrance.WipeTopToBottom, duration = 1.6f });

        // ...and beside it, the weapon, intact.
        var weapon = Crop(p, "weapon", "ch01_11_remains", new Vector2(0.696f, 0.488f), 2.6f, 860, 690, 1000, 350, 1f);
        weapon.layers.Add(new ComicLayerDef { id = "glint", texture = Fx("fx_burst"), followArt = true, rect = new Rect(0.66f, 0.44f, 0.07f, 0.1f), additive = true, color = new Color(0.6f, 0.9f, 1f), alpha = 0f, spin = 30f });
        Ambience(p, 9.0f, 0, "forest_wind_loop", 0.25f, 1.5f);
        Cue(p, new ComicPanelInCue { at = 9.0f, panel = "weapon", entrance = ComicEntrance.WipeLeftToRight, duration = 0.8f });
        Cue(p, new ComicCameraCue { at = 9.6f, focus = new Vector2(1360f, 865f), zoom = 1.25f, duration = 1.6f });
        Cue(p, new ComicLayerCue { at = 9.9f, panel = "weapon", layer = "glint", alpha = 1f, duration = 0.3f });
        Cue(p, new ComicLayerCue { at = 10.6f, panel = "weapon", layer = "glint", alpha = 0f, duration = 0.6f });
        return p;
    }

    /// <summary>Panel 12: the protagonist takes the weapon; CLICK, the energy cell lights blue. The gun unlocks here.</summary>
    private static ComicPage Page09_TheWeapon()
    {
        var p = Page("10 The weapon", ForestBg, 6.6f, ComicPageExit.FallAway, 0.5f, 0.08f);

        var reach = Panel(p, "reach", "ch01_12a_reach", 60, 60, 1220, 640, -1f);
        reach.focus = new Vector2(0.5f, 0.55f); reach.focusEnd = new Vector2(0.5f, 0.55f); reach.zoom = 1.05f; reach.zoomEnd = 1.15f; reach.driftDuration = 4f;
        Cue(p, new ComicPanelInCue { at = 0f, panel = "reach", entrance = ComicEntrance.SlideFromLeft, duration = 0.5f });

        var powered = Panel(p, "powered", "ch01_12b_powered", 1020, 330, 840, 700, 2.5f);
        powered.tint = new Color(0.85f, 0.88f, 0.9f);
        powered.layers.Add(new ComicLayerDef { id = "cell", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.4f, 0.36f, 0.14f, 0.15f), additive = true, color = new Color(0.4f, 0.9f, 1f), alpha = 0f });
        powered.layers.Add(new ComicLayerDef { id = "aura", texture = Fx("fx_glow"), followArt = true, rect = new Rect(0.3f, 0.28f, 0.55f, 0.4f), additive = true, color = new Color(0.3f, 0.7f, 1f, 0.5f), alpha = 0f });
        // Lifted from the moss.
        Cue(p, new ComicPanelInCue { at = 1.3f, panel = "powered", entrance = ComicEntrance.Slam, duration = 0.18f });
        Cue(p, new ComicSoundCue { at = 1.3f, clip = Sfx("story_weapon_lift"), volume = 0.9f });
        // The switch: word, click and the gun unlock are one moment.
        Cue(p, new ComicCameraCue { at = 2.5f, focus = new Vector2(1440f, 680f), zoom = 1.14f, duration = 1.2f });
        Cue(p, new ComicWordCue { at = 2.4f, text = "CLICK!", position = new Vector2(1560f, 470f), rotation = -8f, size = 96f, color = Energy, style = ComicWordStyle.Flicker, hold = 0.7f, sound = Sfx("story_weapon_click") });
        Cue(p, new ComicEventCue { at = 2.4f, eventId = "WeaponActivated", fireOnSkip = true });
        // The energy cell wakes.
        Cue(p, new ComicLayerCue { at = 2.65f, panel = "powered", layer = "cell", alpha = 1f, duration = 0.5f, mode = ComicLayerMode.Flicker });
        Cue(p, new ComicLayerCue { at = 2.65f, panel = "powered", layer = "aura", alpha = 0.8f, duration = 0.8f, mode = ComicLayerMode.Pulse, period = 1.1f });
        Cue(p, new ComicPanelTintCue { at = 2.65f, panel = "powered", tint = Color.white, duration = 0.6f });
        Cue(p, new ComicFlashCue { at = 2.65f, color = new Color(0.4f, 0.8f, 1f), peak = 0.22f, attack = 0.05f, release = 0.5f });
        Cue(p, new ComicWordCue { at = 2.65f, text = "VMMMMM", position = new Vector2(1450f, 985f), rotation = 3f, size = 76f, color = Energy, style = ComicWordStyle.Rumble, hold = 1.2f, sound = Sfx("story_weapon_powerup"), volume = 0.85f });
        Cue(p, new ComicCaptionCue { at = 4.2f, text = "Not everything had been lost.", position = new Vector2(110f, 760f) });
        return p;
    }

    /// <summary>
    /// Panel 13 and the transition: the turn, the aim, a held silence, BANG. The shot panel expands to the full screen,
    /// burns to white and dissolves into the live forest; CHAPTER 01: THE FOREST, "Find a way out.", gameplay.
    /// </summary>
    private static ComicPage Page10_TheFirstShot()
    {
        var p = Page("11 The first shot", ForestBg, 11.5f, ComicPageExit.None, 0f, 0.08f);
        Cue(p, new ComicEventCue { at = 0f, eventId = "PrepareWorld", fireOnSkip = true }); // the 3D world starts rendering, still hidden
        Ambience(p, 0f, 0, "forest_wind_loop", 0.15f, 1f);

        var turn = Crop(p, "turn", "ch01_13_first_shot", new Vector2(0.53f, 0.33f), 2.3f, 100, 90, 1720, 300, -2f);
        turn.tint = new Color(0.75f, 0.8f, 0.85f);
        Cue(p, new ComicPanelInCue { at = 0.1f, panel = "turn", entrance = ComicEntrance.SnapFromLeft, duration = 0.35f });
        var aim = Crop(p, "aim", "ch01_13_first_shot", new Vector2(0.38f, 0.43f), 2.6f, 1240, 430, 560, 360, 3f);
        aim.tint = new Color(0.8f, 0.85f, 0.9f);
        Cue(p, new ComicPanelInCue { at = 1.1f, panel = "aim", entrance = ComicEntrance.Pop, duration = 0.25f });
        Ambience(p, 1.5f, 0, "forest_wind_loop", 0f, 0.5f); // held silence before the shot

        // BANG: panel, word, sound, flash and shake in one frame.
        var shot = Panel(p, "shot", "ch01_13_first_shot", 150, 170, 1620, 760, -2f);
        shot.layers.Add(new ComicLayerDef { id = "lines", texture = Fx("fx_focus_lines"), rect = new Rect(-0.1f, -0.2f, 1.2f, 1.4f), color = new Color(1f, 1f, 1f, 0.25f) });
        shot.layers.Add(new ComicLayerDef { id = "burst", texture = Fx("fx_burst"), followArt = true, rect = new Rect(0.19f, 0.26f, 0.17f, 0.25f), additive = true, color = new Color(0.55f, 0.85f, 1f) });
        Cue(p, new ComicPanelInCue { at = 2.3f, panel = "shot", entrance = ComicEntrance.Slam, duration = 0.1f });
        Cue(p, new ComicWordCue { at = 2.3f, text = "BANG!", position = new Vector2(520f, 330f), rotation = -10f, size = 280f, color = Energy, style = ComicWordStyle.Explode, hold = 1.2f, exit = ComicWordExit.Burst, sound = Sfx("story_first_shot") });
        Cue(p, new ComicFlashCue { at = 2.3f, color = new Color(0.75f, 0.92f, 1f), peak = 0.95f, attack = 0.01f, release = 0.4f });
        Cue(p, new ComicShakeCue { at = 2.3f, amplitude = 38f, duration = 0.7f });
        Cue(p, new ComicJoltCue { at = 2.3f, strength = 0.1f, duration = 0.4f });
        Cue(p, new ComicLayerCue { at = 2.5f, panel = "shot", layer = "burst", alpha = 0.25f, duration = 0.8f });

        // The other panels fall away and the shot expands to fill the screen...
        Cue(p, new ComicClearPageCue { at = 3.7f, exit = ComicPageExit.FallAway, duration = 0.6f, keep = new List<string> { "shot" } });
        Cue(p, new ComicPanelMoveCue { at = 3.7f, panel = "shot", to = new Rect(-60f, -40f, 2040f, 1160f), rotation = 0f, duration = 0.9f });
        // ...burns to white, and the white fades into the live forest.
        Cue(p, new ComicFlashCue { at = 4.9f, color = Color.white, peak = 1f, attack = 0.25f, release = 1.1f });
        Ambience(p, 5.0f, 0, null, 0f, 0.5f);
        Cue(p, new ComicEventCue { at = 5.15f, eventId = "RevealWorld", fireOnSkip = true });
        Cue(p, new ComicRevealWorldCue { at = 5.15f, duration = 0.15f });
        Cue(p, new ComicMarkerCue { at = 6.2f, markerName = "skip" });

        // Chapter title card on the live game view.
        Cue(p, new ComicLabelCue { at = 6.3f, text = "CHAPTER 01", style = ComicLabelStyle.Kicker, position = new Vector2(480f, 766f), size = 40f, hold = 4.0f, space = ComicSpace.Screen });
        Cue(p, new ComicLabelCue { at = 6.55f, text = "THE FOREST", style = ComicLabelStyle.Title, position = new Vector2(480f, 846f), size = 112f, hold = 3.8f, space = ComicSpace.Screen });
        Cue(p, new ComicEventCue { at = 7.0f, eventId = "GameplayStart", fireOnSkip = true });
        Cue(p, new ComicLabelCue { at = 7.4f, text = "Find a way out.", style = ComicLabelStyle.Subtitle, position = new Vector2(480f, 982f), size = 46f, hold = 3.2f, space = ComicSpace.Screen });
        return p;
    }

    // ================================================================ authoring helpers

    private static ComicPage Page(string name, Color bg, float duration, ComicPageExit exit, float exitDuration, float halftone = 0.12f) =>
        new ComicPage { name = name, background = bg, duration = duration, exit = exit, exitDuration = exitDuration, halftone = halftone };

    private static ComicPanelDef Panel(ComicPage p, string id, string art, float x, float y, float w, float h, float rotation = 0f)
    {
        var def = new ComicPanelDef { id = id, art = Art(art), rect = new Rect(x, y, w, h), rotation = rotation };
        p.panels.Add(def);
        return def;
    }

    /// <summary>A close-up panel cut from a larger illustration (consistent detail shots from one drawing).</summary>
    private static ComicPanelDef Crop(ComicPage p, string id, string art, Vector2 focus, float zoom, float x, float y, float w, float h, float rotation)
    {
        var def = Panel(p, id, art, x, y, w, h, rotation);
        def.focus = def.focusEnd = focus;
        def.zoom = def.zoomEnd = zoom;
        return def;
    }

    private static T Cue<T>(ComicPage p, T cue) where T : ComicCue
    {
        p.cues.Add(cue);
        return cue;
    }

    private static void Ambience(ComicPage p, float at, int channel, string clip, float volume, float fade, bool existingSfx = false)
    {
        AudioClip c = null;
        if (!string.IsNullOrEmpty(clip))
            c = clip.StartsWith("story_") ? Sfx(clip) : Load<AudioClip>($"Assets/Audio/SFX/{clip}.wav");
        p.cues.Add(new ComicAmbienceCue { at = at, channel = channel, clip = c, volume = volume, fade = fade });
    }

    private static ComicLayerDef SpeedLines(Color color, float speed) =>
        new ComicLayerDef { id = "speed", texture = Fx("fx_speed_lines"), rect = new Rect(0f, 0f, 1f, 1f), color = color, uvScroll = new Vector2(speed, 0f), uvTiling = new Vector2(2f, 1f) };
}
