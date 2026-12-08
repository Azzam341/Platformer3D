using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Second pass on the SciFiFacility level and the shared gameplay setup:
///   • gameplay sound effects (player, robot walker prefab, energy barrier prefab) using Assets/Audio/SFX
///     (sounds synthesised by Docs/tools/synth_sfx.py);
///   • faster first-to-second combo hit (data + Animator transition offset);
///   • results screen subtitle (GameMenus prefab) and the level's "ESCAPED" text;
///   • tutorial prompt banner;
///   • the final escape door: a half-open large kit door with blinding white light pouring out and the
///     EscapeEnding cinematic (replaces the earlier sliding exit door and goal pad).
/// Every method returns a change report. Asset methods are idempotent; scene methods expect the scene open.
/// </summary>
public static class SciFiFacilityAdditions
{
    private const string Kit = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee";
    public const string EscapeLightMaterialPath = "Assets/Level/Materials/EscapeLight.mat";
    public const string ShaftMaterialPath = "Assets/Level/Materials/EscapeShaft.mat";
    public const string SpillMaterialPath = "Assets/Level/Materials/EscapeFloorSpill.mat";
    public const string ShaftMeshPath = "Assets/Level/Meshes/EscapeShaftVolume.asset";
    public const string SpillMeshPath = "Assets/Level/Meshes/EscapeFloorSpill.asset";
    public const string GlowProfilePath = "Assets/Settings/EscapeGlowProfile.asset";

    [MenuItem("Platformer3D/SciFi Facility/3. Apply Additions (assets + open scene)")]
    public static void ApplyMenu()
    {
        var sb = new StringBuilder();
        sb.Append(ConfigureAudioImport());
        sb.Append(ConfigureBarrierPrefabAudio());
        sb.Append(ConfigureEnemyPrefabAudio());
        sb.Append(ConfigureComboAnimator());
        sb.Append(AddVictorySubtitleToMenus());
        sb.Append(ApplyToOpenScene(EditorSceneManager.GetActiveScene().path.EndsWith("SciFiFacility.unity")));
        Debug.Log(sb.ToString());
    }

    // ============================================================================ assets

    public static string ConfigureAudioImport()
    {
        var sb = new StringBuilder("ConfigureAudioImport\n");
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Sfx.TrimEnd('/') }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) continue;
            var s = imp.defaultSampleSettings;
            if (s.loadType == AudioClipLoadType.DecompressOnLoad && s.compressionFormat == AudioCompressionFormat.Vorbis && Mathf.Approximately(s.quality, 0.6f)) continue;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            imp.defaultSampleSettings = s;
            imp.forceToMono = true;
            imp.SaveAndReimport();
            n++;
        }
        sb.AppendLine($"  {n} clips in {Sfx}: Decompress On Load, Vorbis quality 0.6, mono");
        return sb.ToString();
    }

    public static string ConfigureBarrierPrefabAudio()
    {
        var sb = new StringBuilder("ConfigureBarrierPrefabAudio\n");
        var root = PrefabUtility.LoadPrefabContents(SciFiFacilityBuilder.BarrierPrefabPath);
        var barrier = root.GetComponent<EnergyBarrier>();
        var so = new SerializedObject(barrier);
        so.FindProperty("raiseClip").objectReferenceValue = Clip("barrier_raise");
        so.FindProperty("dissipateClip").objectReferenceValue = Clip("barrier_dissipate");
        so.FindProperty("raisePitch").floatValue = 1f;
        so.FindProperty("dissipatePitch").floatValue = 1f;
        var hum = so.FindProperty("humSource").objectReferenceValue as AudioSource;
        so.ApplyModifiedPropertiesWithoutUndo();
        if (hum != null)
        {
            hum.clip = Clip("barrier_hum_loop");
            hum.pitch = 1f;
            hum.volume = 0.3f;
        }
        PrefabUtility.SaveAsPrefabAsset(root, SciFiFacilityBuilder.BarrierPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        sb.AppendLine($"  {SciFiFacilityBuilder.BarrierPrefabPath}: raiseClip barrier_raise, dissipateClip barrier_dissipate, pitches 1.0; hum AudioSource clip barrier_hum_loop, pitch 1.0, volume 0.3");
        return sb.ToString();
    }

    public static string ConfigureEnemyPrefabAudio()
    {
        var sb = new StringBuilder("ConfigureEnemyPrefabAudio\n");
        const string path = "Assets/Prefabs/EnemyWalker.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        var audio = root.GetComponent<EnemyAudio>();
        if (audio != null)
        {
            PrefabUtility.UnloadPrefabContents(root);
            return sb.AppendLine("  EnemyAudio already on EnemyWalker: skipped").ToString();
        }
        var src = root.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1.5f;
        src.maxDistance = 20f;
        src.dopplerLevel = 0f;
        audio = root.AddComponent<EnemyAudio>();
        var so = new SerializedObject(audio);
        so.FindProperty("source").objectReferenceValue = src;
        Cue(so.FindProperty("step"), new[] { "enemy_step_01", "enemy_step_02", "enemy_step_03" }, 0.35f, 0.9f, 1.1f, 0.1f);
        Cue(so.FindProperty("attack"), new[] { "enemy_attack_01", "enemy_attack_02" }, 0.8f, 0.95f, 1.05f, 0.4f);
        Cue(so.FindProperty("death"), new[] { "enemy_death" }, 0.9f, 0.95f, 1.05f, 1f);
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        sb.AppendLine($"  {path}: added AudioSource (3D, linear 1.5-20 m, doppler 0, not on awake) and EnemyAudio " +
                      "(step enemy_step_01-03 vol 0.35 pitch 0.9-1.1 cooldown 0.1, every 0.75 m walked; attack enemy_attack_01-02 vol 0.8 cooldown 0.4; death enemy_death vol 0.9)");
        return sb.ToString();
    }

    /// <summary>Uppercut now starts 18% into its clip when chained: keep the Any State transition offset in step.</summary>
    public static string ConfigureComboAnimator()
    {
        var sb = new StringBuilder("ConfigureComboAnimator\n");
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Animations/Player/PlayerAnimator.controller");
        foreach (var t in ctrl.layers[0].stateMachine.anyStateTransitions)
        {
            if (t.destinationState == null || t.destinationState.name != "Attack2_Uppercut") continue;
            float before = t.offset;
            t.offset = 0.18f;
            EditorUtility.SetDirty(t);
            sb.AppendLine($"  PlayerAnimator.controller Any State -> Attack2_Uppercut: offset {before} -> 0.18 (duration {t.duration} unchanged)");
        }
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    public static string AddVictorySubtitleToMenus()
    {
        var sb = new StringBuilder("AddVictorySubtitleToMenus\n");
        const string path = "Assets/Prefabs/UI/GameMenus.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        var window = root.transform.Find("VictoryPanel/Window");
        var title = window.Find("Title").GetComponent<TMP_Text>();
        var sub = window.Find("Subtitle");
        if (sub == null)
        {
            var go = new GameObject("Subtitle", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(window, false);
            go.transform.SetSiblingIndex(title.transform.GetSiblingIndex() + 1);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = title.font;
            tmp.fontSize = 30f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.68f, 0.74f, 0.82f);
            tmp.raycastTarget = false;
            tmp.text = "";
            go.SetActive(false);
            sub = go.transform;
            sb.AppendLine("  VictoryPanel/Window/Subtitle (TMP 30, grey, centred, inactive) added after Title");
        }
        var screen = root.GetComponent<VictoryScreen>();
        var so = new SerializedObject(screen);
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("subtitleText").objectReferenceValue = sub.GetComponent<TMP_Text>();
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        sb.AppendLine("  VictoryScreen.titleText -> VictoryPanel/Window/Title; subtitleText -> VictoryPanel/Window/Subtitle");
        return sb.ToString();
    }

    // ============================================================================ open scene

    /// <summary>
    /// Player audio and combo timing (any level); results texts (SciFiFacility). The facility's tutorial zones and
    /// escape gate belong to its room layout and are built by <see cref="SciFiFacilityBuilder.BuildScene"/>.
    /// </summary>
    public static string ApplyToOpenScene(bool isFacility)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var sb = new StringBuilder($"ApplyToOpenScene ({scene.path})\n");
        sb.Append(InstallPlayerAudio());
        sb.Append(ApplyComboTiming());
        if (isFacility) sb.Append(SetEscapeTexts());
        EditorSceneManager.MarkSceneDirty(scene);
        return sb.ToString();
    }

    public static string InstallPlayerAudio()
    {
        var sb = new StringBuilder("  InstallPlayerAudio\n");
        var player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null) return sb.AppendLine("    no PlayerController: skipped").ToString();
        if (player.GetComponent<PlayerAudio>() != null) return sb.AppendLine("    PlayerAudio already present: skipped").ToString();

        var sfx = Undo.AddComponent<AudioSource>(player.gameObject);
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f; // the camera always follows the player: 2D keeps the player's own sounds steady
        var loop = Undo.AddComponent<AudioSource>(player.gameObject);
        loop.playOnAwake = false;
        loop.loop = true;
        loop.spatialBlend = 0f;
        loop.volume = 0f;
        loop.clip = Clip("player_hover_loop");
        var audio = Undo.AddComponent<PlayerAudio>(player.gameObject);
        var so = new SerializedObject(audio);
        so.FindProperty("sfxSource").objectReferenceValue = sfx;
        so.FindProperty("loopSource").objectReferenceValue = loop;
        so.FindProperty("hoverLoop").objectReferenceValue = Clip("player_hover_loop");
        so.FindProperty("hoverVolume").floatValue = 0.3f;
        Cue(so.FindProperty("jump"), new[] { "player_jump_01", "player_jump_02" }, 0.55f, 0.95f, 1.08f, 0.1f);
        Cue(so.FindProperty("landSoft"), new[] { "player_land_soft_01", "player_land_soft_02" }, 0.5f, 0.95f, 1.05f, 0.15f);
        Cue(so.FindProperty("landHard"), new[] { "player_land_hard" }, 0.75f, 0.95f, 1.05f, 0.3f);
        var swings = so.FindProperty("swings");
        swings.arraySize = 3;
        Cue(swings.GetArrayElementAtIndex(0), new[] { "player_swing_01" }, 0.45f, 0.95f, 1.08f, 0.05f);
        Cue(swings.GetArrayElementAtIndex(1), new[] { "player_swing_02" }, 0.5f, 0.95f, 1.05f, 0.05f);
        Cue(swings.GetArrayElementAtIndex(2), new[] { "player_swing_03" }, 0.55f, 0.95f, 1.02f, 0.05f);
        var impacts = so.FindProperty("impacts");
        impacts.arraySize = 3;
        Cue(impacts.GetArrayElementAtIndex(0), new[] { "hit_light_01", "hit_light_02" }, 0.6f, 0.95f, 1.08f, 0.05f);
        Cue(impacts.GetArrayElementAtIndex(1), new[] { "hit_medium_01", "hit_medium_02" }, 0.75f, 0.95f, 1.05f, 0.05f);
        Cue(impacts.GetArrayElementAtIndex(2), new[] { "hit_heavy_01", "hit_heavy_02" }, 0.9f, 0.95f, 1.02f, 0.05f);
        Cue(so.FindProperty("damage"), new[] { "player_damage_01", "player_damage_02" }, 0.7f, 0.95f, 1.05f, 0.25f);
        Cue(so.FindProperty("death"), new[] { "player_death" }, 0.85f, 1f, 1f, 1f);
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"    '{player.name}': added AudioSource (sfx, 2D), AudioSource (hover loop, 2D, loop), PlayerAudio " +
                      "(jump 0.55; land soft 0.5 / hard 0.75 from 13 m/s; hover loop 0.3; swings 0.45/0.5/0.55; impacts light 0.6 / medium 0.75 / heavy 0.9; damage 0.7 cooldown 0.25; death 0.85)");
        return sb.ToString();
    }

    public static string ApplyComboTiming()
    {
        var sb = new StringBuilder("  ApplyComboTiming\n");
        var combo = Object.FindAnyObjectByType<PlayerMeleeCombo>();
        if (combo == null) return sb.AppendLine("    no PlayerMeleeCombo: skipped").ToString();
        var so = new SerializedObject(combo);
        var attacks = so.FindProperty("attacks");
        var a0 = attacks.GetArrayElementAtIndex(0);
        var a1 = attacks.GetArrayElementAtIndex(1);
        float c0 = a0.FindPropertyRelative("chainCancelPoint").floatValue, s1 = a1.FindPropertyRelative("startOffset").floatValue;
        a0.FindPropertyRelative("chainCancelPoint").floatValue = 0.62f;
        a1.FindPropertyRelative("startOffset").floatValue = 0.18f;
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"    attack 0 (Punch) chainCancelPoint {c0} -> 0.62 (= its hit end); attack 1 (Uppercut) startOffset {s1} -> 0.18. Attack 2 (Kick) unchanged.");
        return sb.ToString();
    }

    public static string SetEscapeTexts()
    {
        var game = Object.FindAnyObjectByType<GameStateManager>();
        var so = new SerializedObject(game);
        so.FindProperty("victoryTitle").stringValue = "ESCAPED";
        so.FindProperty("victorySubtitle").stringValue = "The robot broke out of the facility.";
        so.ApplyModifiedPropertiesWithoutUndo();
        return "  GameFlow GameStateManager: victoryTitle 'ESCAPED', victorySubtitle 'The robot broke out of the facility.'\n";
    }

    /// <summary>
    /// HUD prompt banner with room-based steps: Move / Look / Sprint in room 1, Jump / Hover in room 2, Attack and a
    /// short hint in room 3 (first walker), the three-hit combo in room 4.
    /// </summary>
    public static string InstallTutorial(TutorialZone movementRoom, TutorialZone jumpRoom, TutorialZone firstFightRoom, TutorialZone comboRoom)
    {
        var sb = new StringBuilder("  InstallTutorial\n");
        if (Object.FindAnyObjectByType<TutorialPrompts>(FindObjectsInactive.Include) != null) return sb.AppendLine("    already present: skipped").ToString();
        var hud = GameObject.Find("HUD");
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));

        var root = new GameObject("TutorialPrompt", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(root, "Tutorial");
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(hud.transform, false);
        var rt = (RectTransform)root.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 300f); // above the bottom row of touch controls
        rt.sizeDelta = new Vector2(780f, 92f);
        var group = root.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        group.alpha = 0f;

        var back = Child("Backing", root.transform);
        Stretch(back);
        var img = back.gameObject.AddComponent<Image>();
        img.color = new Color(0.02f, 0.05f, 0.09f, 0.6f);
        img.raycastTarget = false;
        var accent = Child("Accent", root.transform);
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(0f, 1f);
        accent.pivot = new Vector2(0f, 0.5f);
        accent.sizeDelta = new Vector2(5f, 0f);
        var accentImg = accent.gameObject.AddComponent<Image>();
        accentImg.color = new Color(0.35f, 0.85f, 1f, 0.95f);
        accentImg.raycastTarget = false;
        var labelRt = Child("Label", root.transform);
        Stretch(labelRt);
        labelRt.offsetMin = new Vector2(24f, 6f);
        labelRt.offsetMax = new Vector2(-20f, -6f);
        var label = labelRt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = 30f;
        label.enableAutoSizing = true;
        label.fontSizeMin = 22f;
        label.fontSizeMax = 30f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.92f, 0.96f, 1f);
        label.raycastTarget = false;
        label.text = "";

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
        so.FindProperty("promptSound").objectReferenceValue = Clip("ui_prompt");
        so.FindProperty("startDelay").floatValue = 3f;
        const string hint = "Walkers hit back - watch your health, top right";
        const string skull = "<color=#FF5A50><b>Red skull</b></color>   marks a fall hazard - falling in costs 10% health";
        var data = new (TutorialPrompts.Action action, TutorialZone zone, bool always, float duration, string kb, string pad, string touch)[]
        {
            (TutorialPrompts.Action.Move, movementRoom, false, 0f, Key("W A S D") + "Move", Key("Left Stick") + "Move", Key("Left joystick") + "Move"),
            (TutorialPrompts.Action.Look, movementRoom, false, 0f, Key("Mouse") + "Look around", Key("Right Stick") + "Look around", Key("Drag right side") + "Look around"),
            (TutorialPrompts.Action.Sprint, movementRoom, false, 0f, Key("Hold Shift") + "Sprint", Key("Left Stick Press") + "Sprint", Key("Sprint button") + "Sprint"),
            (TutorialPrompts.Action.Hint, jumpRoom, false, 5.5f, skull, skull, skull),
            (TutorialPrompts.Action.Jump, jumpRoom, false, 0f, Key("Space") + "Jump onto the platforms", Key("A") + "Jump onto the platforms", Key("Jump button") + "Jump onto the platforms"),
            (TutorialPrompts.Action.Hover, jumpRoom, false, 0f, Key("Hold Space") + "in the air to hover across gaps", Key("Hold A") + "in the air to hover across gaps", Key("Hold Jump") + "in the air to hover across gaps"),
            (TutorialPrompts.Action.Attack, firstFightRoom, true, 0f, Key("J / Left Mouse") + "Attack", Key("X") + "Attack", Key("Attack button") + "Attack"),
            (TutorialPrompts.Action.Hint, firstFightRoom, false, 4.5f, hint, hint, hint),
            (TutorialPrompts.Action.Combo, comboRoom, true, 9f, Key("J / Left Mouse") + "again mid-swing: chain 3 hits - the last hits hardest",
                                                              Key("X") + "again mid-swing: chain 3 hits - the last hits hardest",
                                                              Key("Attack") + "again mid-swing: chain 3 hits - the last hits hardest"),
        };
        var steps = so.FindProperty("steps");
        steps.arraySize = data.Length;
        for (int i = 0; i < data.Length; i++)
        {
            var e = steps.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("action").enumValueIndex = (int)data[i].action;
            e.FindPropertyRelative("zone").objectReferenceValue = data[i].zone;
            e.FindPropertyRelative("alwaysShow").boolValue = data[i].always;
            e.FindPropertyRelative("duration").floatValue = data[i].duration;
            e.FindPropertyRelative("keyboardMouse").stringValue = data[i].kb;
            e.FindPropertyRelative("gamepad").stringValue = data[i].pad;
            e.FindPropertyRelative("touch").stringValue = data[i].touch;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("    HUD/TutorialPrompt (new): bottom-centre 780 x 92 at y 300; CanvasGroup; Backing image (0.02,0.05,0.09,0.6); cyan Accent bar 5 px; Label TMP 30 (auto-size 22-30); " +
                      "AudioSource (2D, 0.6) + ui_prompt; TutorialPrompts startDelay 3, minShow 1.2, maxShow 7, gap 0.8, rememberAcrossSessions off; steps: " +
                      $"Move, Look, Sprint ({movementRoom.name}); Hint 'Red skull marks a fall hazard - falling in costs 10% health' 5.5 s, Jump, Hover ({jumpRoom.name}); Attack (always), Hint 4.5 s ({firstFightRoom.name}); Combo (always, 9 s, {comboRoom.name})");
        return sb.ToString();
    }

    private static string Key(string k) => $"<color=#7FD8FF><b>{k}</b></color>   ";

    /// <summary>
    /// Builds the escape gate in the exit room's north wall line (z 160..162, x -9..9): two 4 m half walls, the kit's
    /// large double door (DoorWay_01_Large halves) held 1.8 m open with its side frames, light pouring through the
    /// gap (unlit white light box behind, additive light-shaft volume and floor spill, spot + point light, dust),
    /// a local bloom volume, the white-out overlay and the EscapeEnding trigger in the gap.
    /// Positions below are for an exit room whose north floor edge is at z 160; zShift moves the whole gate
    /// (and its corner pieces and lights) north or south to the actual exit room.
    /// </summary>
    public static string BuildEscapeGate(Transform exitArea, Transform lighting, GameStateManager game,
                                         EncounterController[] required, ObjectiveDisplay feedback, bool placeCorners, float zShift = 0f)
    {
        var sb = new StringBuilder("    BuildEscapeGate\n");
        var gate = new GameObject("EscapeGate").transform;
        Undo.RegisterCreatedObjectUndo(gate.gameObject, "Escape gate");
        gate.SetParent(exitArea, false);

        var shifted = new List<Transform>(); // placed outside the gate group: moved separately by zShift
        if (placeCorners)
        {
            shifted.Add(PlaceKit("Prefabs/Walls/Wall_Simple_01_InvertCoin", exitArea, new Vector3(-11f, 0f, 160f), 90f, Vector3.one).transform);
            shifted.Add(PlaceKit("Prefabs/Walls/Wall_Simple_01_InvertCoin", exitArea, new Vector3(9f, 0f, 162f), 180f, Vector3.one).transform);
        }
        PlaceKit("Prefabs/Walls/Wall_Simple_01_Half", gate, new Vector3(-9f, 0f, 160f), 90f, Vector3.one, "HalfWall_W");
        PlaceKit("Prefabs/Walls/Wall_Simple_01_Half", gate, new Vector3(5f, 0f, 160f), 90f, Vector3.one, "HalfWall_E");
        var leafL = PlaceKit("Prefabs/Doors/DoorWay_01_Large", gate, new Vector3(-0.9f, 0f, 161f), 0f, Vector3.one, "DoorLeaf_L");
        var leafR = PlaceKit("Prefabs/Doors/DoorWay_01_Large", gate, new Vector3(0.9f, 0f, 161f), 0f, new Vector3(-1f, 1f, 1f), "DoorLeaf_R");
        var frameL = PlaceKit("Prefabs/Doors/Door_Left_01", gate, new Vector3(-0.9f, 0f, 161f), 0f, Vector3.one, "DoorFrame_L");
        var frameR = PlaceKit("Prefabs/Doors/Door_Right_01", gate, new Vector3(0.9f, 0f, 161f), 0f, Vector3.one, "DoorFrame_R");
        int disabled = 0;
        foreach (var go in new[] { leafL, leafR, frameL, frameR })
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) { c.enabled = false; disabled++; }
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) a.playOnAwake = false;
        }
        PlaceKit("Prefabs/Floors/Floor_Third_01_Strip_2x6", gate, new Vector3(-3f, 0f, 160f), 90f, Vector3.one, "GapFloor");
        PlaceKit("Prefabs/Floors/Floor_Squared_01_6x6", gate, new Vector3(3f, 0f, 162f), 0f, Vector3.one, "LightChamberFloor");

        // Solid blockers: the only way through the gate is the 1.8 m gap.
        var blockers = new GameObject("GateBlockers").transform;
        blockers.SetParent(gate, false);
        Box(blockers, "Blocker_L", new Vector3(-2.95f, 2.1f, 161f), new Vector3(4.1f, 4.2f, 2f), false);
        Box(blockers, "Blocker_R", new Vector3(2.95f, 2.1f, 161f), new Vector3(4.1f, 4.2f, 2f), false);
        Box(blockers, "Chamber_Back", new Vector3(0f, 2f, 167.5f), new Vector3(6f, 4f, 0.5f), false);
        Box(blockers, "Chamber_W", new Vector3(-3.2f, 2f, 165f), new Vector3(0.4f, 4f, 6f), false);
        Box(blockers, "Chamber_E", new Vector3(3.2f, 2f, 165f), new Vector3(0.4f, 4f, 6f), false);
        sb.AppendLine($"      gate: HalfWall_W (-9,0,160) / HalfWall_E (5,0,160) Wall_Simple_01_Half yaw 90; DoorLeaf_L DoorWay_01_Large (-0.9,0,161); DoorLeaf_R DoorWay_01_Large (0.9,0,161) scale (-1,1,1); " +
                      $"DoorFrame_L Door_Left_01 (-0.9,0,161); DoorFrame_R Door_Right_01 (0.9,0,161): 1.8 m gap x -0.9..0.9; their {disabled} kit colliders disabled; " +
                      "GateBlockers box colliders L/R (x 0.9..5, z 160..162, h 4.2) + light-chamber back/side stops; GapFloor strip (-3,0,160) yaw 90; LightChamberFloor (3,0,162)");

        // Light: blinding white chamber behind the gap.
        var lightMat = MaterialAsset(EscapeLightMaterialPath, "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", new Color(4f, 3.9f, 3.7f, 1f)));
        var chamber = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chamber.name = "LightChamber";
        chamber.transform.SetParent(gate, false);
        chamber.transform.position = new Vector3(0f, 2.1f, 165.1f);
        chamber.transform.localScale = new Vector3(11f, 4.2f, 6.2f);
        Object.DestroyImmediate(chamber.GetComponent<Collider>());
        var cr = chamber.GetComponent<MeshRenderer>();
        cr.sharedMaterial = lightMat;
        cr.shadowCastingMode = ShadowCastingMode.Off;
        cr.receiveShadows = false;

        var shaftMat = MaterialAsset(ShaftMaterialPath, "Platformer/Light Shaft", m => { m.SetFloat("_Intensity", 0.55f); m.SetFloat("_LengthFalloff", 1.6f); });
        var spillMat = MaterialAsset(SpillMaterialPath, "Platformer/Light Shaft", m => { m.SetFloat("_Intensity", 0.9f); m.SetFloat("_LengthFalloff", 1.3f); m.SetFloat("_EdgeOnFade", 0f); m.SetFloat("_DustAmount", 0.15f); });
        var shaftMesh = MeshAsset(ShaftMeshPath, BuildShaftMesh());
        var spillMesh = MeshAsset(SpillMeshPath, BuildSpillMesh());
        MeshObject(gate, "LightShaftVolume", shaftMesh, shaftMat);
        MeshObject(gate, "LightFloorSpill", spillMesh, spillMat);

        var spot = new GameObject("Light_EscapeSpot").AddComponent<Light>();
        spot.transform.SetParent(lighting, false);
        // Inside the light chamber, behind the half-open door, with hard shadows: the door leaves block it, so the
        // light only escapes through the gap as a wedge across the floor (the one shadowed light in the level).
        spot.transform.SetPositionAndRotation(new Vector3(0f, 3.4f, 164.5f), Quaternion.Euler(22f, 180f, 0f));
        spot.type = LightType.Spot;
        spot.color = new Color(1f, 0.97f, 0.92f);
        spot.intensity = 9f;
        spot.range = 28f;
        spot.spotAngle = 70f;
        spot.innerSpotAngle = 25f;
        spot.shadows = LightShadows.Hard;
        var glow = new GameObject("Light_EscapeGlow").AddComponent<Light>();
        glow.transform.SetParent(lighting, false);
        glow.transform.position = new Vector3(0f, 1.6f, 162.4f);
        glow.type = LightType.Point;
        glow.color = Color.white;
        glow.intensity = 3f;
        glow.range = 9f;
        glow.shadows = LightShadows.None;

        var dust = Dust(gate);

        // Audio
        var hum = new GameObject("EscapeLightHum").AddComponent<AudioSource>();
        hum.transform.SetParent(gate, false);
        hum.transform.position = new Vector3(0f, 2f, 161.5f);
        hum.clip = Clip("escape_light_loop");
        hum.loop = true;
        hum.playOnAwake = true;
        hum.spatialBlend = 1f;
        hum.rolloffMode = AudioRolloffMode.Linear;
        hum.minDistance = 3f;
        hum.maxDistance = 24f;
        hum.volume = 0.5f;
        var swell = new GameObject("EscapeSwell").AddComponent<AudioSource>();
        swell.transform.SetParent(gate, false);
        swell.clip = Clip("escape_swell");
        swell.playOnAwake = false;
        swell.spatialBlend = 0f;
        swell.volume = 0.9f;

        // Local bloom so the doorway reads as blinding; the rest of the level keeps the global look.
        var volumeGo = new GameObject("EscapeGlowVolume");
        volumeGo.transform.SetParent(gate, false);
        volumeGo.transform.position = new Vector3(0f, 3f, 153f);
        var vbox = volumeGo.AddComponent<BoxCollider>();
        vbox.isTrigger = true;
        vbox.size = new Vector3(24f, 10f, 28f);
        var volume = volumeGo.AddComponent<Volume>();
        volume.isGlobal = false;
        volume.blendDistance = 8f;
        volume.priority = 10f;
        volume.sharedProfile = GlowProfile();

        // White-out overlay (between HUD/touch controls and the menus).
        var whiteGo = new GameObject("EscapeWhiteout", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(whiteGo, "Whiteout");
        whiteGo.layer = LayerMask.NameToLayer("UI");
        var canvas = whiteGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;
        var scaler = whiteGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var wgroup = whiteGo.AddComponent<CanvasGroup>();
        wgroup.alpha = 0f;
        wgroup.interactable = wgroup.blocksRaycasts = false;
        var white = Child("White", whiteGo.transform);
        Stretch(white);
        var wimg = white.gameObject.AddComponent<Image>();
        wimg.color = new Color(1f, 0.99f, 0.96f, 1f);
        wimg.raycastTarget = false;

        // The ending trigger, in the door gap.
        var trig = Box(gate, "EscapeTrigger", new Vector3(0f, 1.8f, 161.7f), new Vector3(1.8f, 3.6f, 0.8f), true);
        var rb = trig.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var ending = trig.gameObject.AddComponent<EscapeEnding>();
        var so = new SerializedObject(ending);
        so.FindProperty("game").objectReferenceValue = game;
        var req = so.FindProperty("requiredEncounters");
        req.arraySize = required.Length;
        for (int i = 0; i < required.Length; i++) req.GetArrayElementAtIndex(i).objectReferenceValue = required[i];
        so.FindProperty("feedback").objectReferenceValue = feedback;
        so.FindProperty("whiteout").objectReferenceValue = wgroup;
        var flares = so.FindProperty("flareLights");
        flares.arraySize = 2;
        flares.GetArrayElementAtIndex(0).objectReferenceValue = spot;
        flares.GetArrayElementAtIndex(1).objectReferenceValue = glow;
        so.FindProperty("swell").objectReferenceValue = swell;
        so.FindProperty("driftDirection").vector3Value = Vector3.forward;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (zShift != 0f)
        {
            var offset = new Vector3(0f, 0f, zShift);
            gate.position += offset; // every gate child moves with it
            shifted.Add(spot.transform);
            shifted.Add(glow.transform);
            foreach (var t in shifted) t.position += offset;
            sb.AppendLine($"      shifted by z {zShift:+0.##;-0.##} (all z values below + {zShift}): gate north wall line at z {160f + zShift}");
        }

        sb.AppendLine("      light: LightChamber cube (11 x 4.2 x 6.2 at (0,2.1,165.1), URP Unlit HDR white 4/3.9/3.7, no collider/shadows); LightShaftVolume + LightFloorSpill meshes " +
                      "(Platformer/Light Shaft, additive) fanning from the gap into the room; Light_EscapeSpot (spot 9, range 28, 70 deg, hard shadows, inside the chamber pointing south through the gap) and Light_EscapeGlow (point 3, range 9); " +
                      $"EscapeDust particles; EscapeLightHum (escape_light_loop, 3D 3-24 m, 0.5); EscapeSwell (escape_swell, 2D); EscapeGlowVolume (local, blend 8 m, priority 10, {GlowProfilePath}: Bloom 0.9 / threshold 1.1 / scatter 0.8)");
        sb.AppendLine("      EscapeWhiteout canvas (overlay sort 150, white image, alpha 0); EscapeTrigger (box 1.8 x 3.6 x 0.8 at (0,1.8,161.7) in the gap, kinematic Rigidbody, EscapeEnding: " +
                      $"required encounters [{string.Join(", ", required.Select(r => r.name))}], feedback ObjectiveDisplay, whiteout, flare lights spot+glow x3, swell, drift 1.2 m/s north, brighten 2.2 s, hold 0.5 s)");
        return sb.ToString();
    }

    // ============================================================================ helpers

    private static AudioClip Clip(string name)
    {
        var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + name + ".wav");
        if (c == null) Debug.LogWarning("Missing clip " + name);
        return c;
    }

    private static void Cue(SerializedProperty cue, string[] clips, float volume, float pitchMin, float pitchMax, float cooldown)
    {
        var arr = cue.FindPropertyRelative("clips");
        arr.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = Clip(clips[i]);
        cue.FindPropertyRelative("volume").floatValue = volume;
        cue.FindPropertyRelative("pitch").vector2Value = new Vector2(pitchMin, pitchMax);
        cue.FindPropertyRelative("cooldown").floatValue = cooldown;
    }

    private static GameObject PlaceKit(string path, Transform parent, Vector3 position, float yaw, Vector3 scale, string name = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + path + ".prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Undo.RegisterCreatedObjectUndo(go, "Kit piece");
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = scale;
        if (name != null) go.name = name;
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false; // baked-mode kit lights render in real time unbaked
        return go;
    }

    private static Transform Box(Transform parent, string name, Vector3 centre, Vector3 size, bool trigger)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = centre;
        var b = go.AddComponent<BoxCollider>();
        b.size = size;
        b.isTrigger = trigger;
        return go.transform;
    }

    private static Vector3 Centre(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return t.position;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b.center;
    }

    private static Material MaterialAsset(string path, string shader, System.Action<Material> setup)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find(shader)) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
        setup(m);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Mesh MeshAsset(string path, Mesh mesh)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;
        var dir = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Level", "Meshes");
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void MeshObject(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    /// <summary>Open frustum (left, right, top faces) from the 1.8 x 3.9 m door gap (z 160) out to 8.4 x 5 m at z 152. uv.y = 0 at the door.</summary>
    private static Mesh BuildShaftMesh()
    {
        Vector3 nl0 = new Vector3(-0.9f, 0.05f, 160f), nl1 = new Vector3(-0.9f, 3.9f, 160f), nr0 = new Vector3(0.9f, 0.05f, 160f), nr1 = new Vector3(0.9f, 3.9f, 160f);
        Vector3 fl0 = new Vector3(-4.2f, 0.05f, 152f), fl1 = new Vector3(-4.2f, 5f, 152f), fr0 = new Vector3(4.2f, 0.05f, 152f), fr1 = new Vector3(4.2f, 5f, 152f);
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
        void Quad(Vector3 nearA, Vector3 nearB, Vector3 farA, Vector3 farB)
        {
            int i = v.Count;
            v.AddRange(new[] { nearA, nearB, farA, farB });
            uv.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            tris.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
        }
        Quad(nl0, nl1, fl0, fl1); // left wall of the beam
        Quad(nr0, nr1, fr0, fr1); // right
        Quad(nl1, nr1, fl1, fr1); // top
        var m = new Mesh { name = "EscapeShaftVolume" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    /// <summary>Floor trapezoid of light from the gap (1.8 m) spreading to 9 m wide, 10 m into the room.</summary>
    private static Mesh BuildSpillMesh()
    {
        var m = new Mesh { name = "EscapeFloorSpill" };
        m.SetVertices(new List<Vector3> { new Vector3(-0.9f, 0.03f, 160f), new Vector3(0.9f, 0.03f, 160f), new Vector3(-4.5f, 0.03f, 150f), new Vector3(4.5f, 0.03f, 150f) });
        m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
        m.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    private static ParticleSystem Dust(Transform parent)
    {
        var go = new GameObject("EscapeDust");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0f, 2f, 156f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 7f;
        main.startSpeed = 0.06f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
        main.startColor = new Color(1f, 0.97f, 0.9f, 0.55f);
        main.gravityModifier = -0.003f;
        main.maxParticles = 150;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 14f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(5f, 3.5f, 7f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Particle.mat");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    private static VolumeProfile GlowProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(GlowProfilePath);
        if (profile != null) return profile;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, GlowProfilePath);
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.9f);
        bloom.threshold.Override(1.1f);
        bloom.scatter.Override(0.8f);
        bloom.name = "Bloom";
        AssetDatabase.AddObjectToAsset(bloom, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static RectTransform Child(string name, Transform parent)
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
}
