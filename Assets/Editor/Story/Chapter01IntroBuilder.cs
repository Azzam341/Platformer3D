using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Builds the Chapter 01 story comic from code: import settings for its art, the comic theme (fonts, materials,
/// effect textures) and the two ComicSequence assets from the storyboard (<c>Chapter01IntroBuilder.Storyboard.cs</c>),
/// then wires the game's flow around them:
///   Title screen → Play → SciFiFacility, which opens with part 1 (the lab, up to the robot waking) → the lab level →
///   the lab's exit goes straight on to ForestEscape → part 2 (out into the night, the forest, the gun) → the forest
///   level → its results screen → Main Menu.
/// Each level gets a StoryIntro object (ComicPlayer + StoryIntroDirector); in the forest the player's gun is a story
/// unlock. Re-run after changing the storyboard or replacing panel art; assets are updated in place, so references and
/// GUIDs stay stable. ForestEscapeBuilder calls <see cref="InstallIntoOpenScene"/> too, so a level rebuild keeps part 2.
/// </summary>
public static partial class Chapter01IntroBuilder
{
    /// <summary>One part of the Chapter 01 story: its sequence, the level it opens and whether the gun is found in it.</summary>
    public sealed class StoryPart
    {
        public readonly string Id, Resource, ScenePath, Label;
        public readonly bool UnlocksGun;
        public StoryPart(string id, string resource, string scenePath, bool unlocksGun, string label)
        {
            Id = id; Resource = resource; ScenePath = scenePath; UnlocksGun = unlocksGun; Label = label;
        }
        public string AssetPath => $"Assets/Story/Resources/{Resource}.asset";
    }

    private const string TitleScenePath = "Assets/Scenes/TitleScreen.unity";
    private const string LabScenePath = "Assets/Scenes/SciFiFacility.unity";
    private const string ForestScenePath = "Assets/Scenes/ForestEscape.unity";
    private const string LabSceneName = "SciFiFacility";
    private const string ForestSceneName = "ForestEscape";

    public static readonly StoryPart Part1Lab = new StoryPart("chapter01_part1_lab", "StorySequences/Chapter01_Part1_Lab", LabScenePath, false, "Part 1 (lab)");
    public static readonly StoryPart Part2Forest = new StoryPart("chapter01_part2_forest", "StorySequences/Chapter01_Part2_Forest", ForestScenePath, true, "Part 2 (forest)");
    // The first version was one intro in ForestEscape; its asset becomes part 2 (same GUID) and its seen flag is cleared by the reset.
    private const string LegacyIntroId = "chapter01_intro";
    private const string LegacySequencePath = "Assets/Story/Resources/StorySequences/Chapter01_Intro.asset";

    private const string ThemePath = "Assets/Story/Shared/ComicTheme_Main.asset";
    private const string FontDir = "Assets/Story/Shared/Fonts";
    private const string FxDir = "Assets/Story/Shared/Textures";
    private const string PanelDir = "Assets/Story/Chapter01/Panels";
    private const string StoryAudioDir = "Assets/Audio/Story";
    private const string PreviewScenePath = "Assets/Story/Chapter01/Chapter01_IntroPreview.unity";

    [MenuItem("Platformer3D/Story/1. Build Chapter 01 Story (theme, fonts, both parts)")]
    public static void BuildMenu() => Debug.Log(BuildAll());

    [MenuItem("Platformer3D/Story/2. Install Story Flow (title > lab > forest, saves the scenes)")]
    public static void InstallMenu() => Debug.Log(InstallStoryFlow());

    [MenuItem("Platformer3D/Story/3. Build Story Preview Scene")]
    public static void PreviewMenu() => Debug.Log(BuildPreviewScene());

    [MenuItem("Platformer3D/Story/Reset Story Progress (gun unlock + seen flags)")]
    public static void ResetMenu()
    {
        GameProgress.ResetAll(Part1Lab.Id, Part2Forest.Id, LegacyIntroId);
        Debug.Log("Story: progress reset. The gun is locked until part 2 unlocks it again. (Both parts play on every new game anyway.)");
    }

    // ---------------------------------------------------------------- build

    public static string BuildAll()
    {
        var report = new StringBuilder("Chapter 01 story build\n");
        EnsureFolder("Assets/Story/Resources/StorySequences");
        report.Append(ConfigureTextures());
        var theme = BuildTheme(report);
        if (AssetDatabase.LoadAssetAtPath<ComicSequence>(LegacySequencePath) != null && AssetDatabase.LoadAssetAtPath<ComicSequence>(Part2Forest.AssetPath) == null)
        {
            string error = AssetDatabase.MoveAsset(LegacySequencePath, Part2Forest.AssetPath);
            report.AppendLine(string.IsNullOrEmpty(error) ? $"  moved {LegacySequencePath} to {Part2Forest.AssetPath} (GUID kept)" : "  ERROR moving the old intro: " + error);
        }
        BuildSequence(Part1Lab, BuildPart1Lab(), theme, report);
        BuildSequence(Part2Forest, BuildPart2Forest(), theme, report);
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static void BuildSequence(StoryPart part, List<ComicPage> pages, ComicTheme theme, StringBuilder report)
    {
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
        seq.startDelay = 0.6f;
        seq.skipMarker = "skip";
        seq.pages = pages;
        EditorUtility.SetDirty(seq);
        report.AppendLine($"  {part.Label}: {part.AssetPath} (id '{part.Id}')");
        report.Append(Summarise(seq));
    }

    private static string Summarise(ComicSequence seq)
    {
        var sb = new StringBuilder();
        float t = seq.startDelay;
        int cues = 0, words = 0, sounds = 0, panels = 0;
        var missing = new List<string>();
        for (int i = 0; i < seq.pages.Count; i++)
        {
            var p = seq.pages[i];
            sb.AppendLine($"  page {i:00} '{p.name}' starts {t:0.0}s, {p.panels.Count} panels, {p.cues.Count} cues, {p.duration:0.0}s + exit {p.exit} {p.exitDuration:0.0}s");
            panels += p.panels.Count;
            cues += p.cues.Count;
            foreach (var panel in p.panels) if (panel.art == null) missing.Add($"{p.name}/{panel.id}");
            foreach (var c in p.cues)
            {
                if (c is ComicWordCue w) { words++; if (w.sound != null) sounds++; }
                if (c is ComicSoundCue s && s.clip != null) sounds++;
                if (c is ComicEventCue e) sb.AppendLine($"    event '{e.eventId}' at {t + e.at:0.00}s (fires on skip: {e.fireOnSkip})");
                if (c is ComicMarkerCue m) sb.AppendLine($"    marker '{m.markerName}' at {t + m.at:0.00}s");
            }
            t += p.duration + (p.exit == ComicPageExit.None ? 0f : p.exitDuration);
        }
        sb.AppendLine($"  total {t:0.0}s, {seq.pages.Count} pages, {panels} panels, {cues} cues, {words} sound-effect words, {sounds} cues with sound");
        sb.AppendLine(missing.Count == 0 ? "  CHECK art: every panel has an image" : "  CHECK art MISSING: " + string.Join(", ", missing));
        return sb.ToString();
    }

    // ---------------------------------------------------------------- textures

    private static string ConfigureTextures()
    {
        var sb = new StringBuilder();
        int panels = 0, fx = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PanelDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Configure(path, false, TextureWrapMode.Clamp, 2048)) panels++;
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { FxDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            bool repeat = path.Contains("halftone") || path.Contains("speed_lines");
            if (Configure(path, true, repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, 1024)) fx++;
        }
        sb.AppendLine($"  textures: {panels} panel images (UI, no mipmaps, clamp, max 2048, compressed) and {fx} effect textures (alpha, max 1024) re-imported where settings differed");
        return sb.ToString();
    }

    private static bool Configure(string path, bool alpha, TextureWrapMode wrap, int maxSize)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return false;
        bool changed = ti.textureType != TextureImporterType.Default || ti.mipmapEnabled || ti.wrapMode != wrap ||
                       ti.maxTextureSize != maxSize || ti.npotScale != TextureImporterNPOTScale.None ||
                       ti.alphaIsTransparency != alpha || ti.textureCompression != TextureImporterCompression.Compressed;
        if (!changed) return false;
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = true;
        ti.mipmapEnabled = false;
        ti.wrapMode = wrap;
        ti.filterMode = FilterMode.Bilinear;
        ti.maxTextureSize = maxSize;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        ti.alphaIsTransparency = alpha;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SaveAndReimport();
        return true;
    }

    // ---------------------------------------------------------------- theme, fonts, materials

    private static ComicTheme BuildTheme(StringBuilder report)
    {
        var theme = AssetDatabase.LoadAssetAtPath<ComicTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<ComicTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
            report.AppendLine("  created " + ThemePath);
        }
        var anton = FontAsset("Anton-Regular", "Anton SDF", report);
        var bangers = FontAsset("Bangers-Regular", "Bangers SDF", report);
        theme.captionFont = anton;
        theme.captionMaterial = anton != null ? anton.material : null;
        theme.sfxFont = bangers;
        theme.sfxMaterial = SfxMaterial(bangers, report);
        theme.halftone = Fx("fx_halftone");
        theme.halftoneTile = 96f;
        theme.additiveMaterial = AdditiveMaterial(report);
        EditorUtility.SetDirty(theme);
        return theme;
    }

    private const string Charset = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~…–—'’";

    private static TMP_FontAsset FontAsset(string fontFile, string assetName, StringBuilder report)
    {
        string path = $"{FontDir}/{assetName}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;
        var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/{fontFile}.ttf");
        if (font == null) { report.AppendLine($"  ERROR font file {fontFile}.ttf not found"); return null; }
        var fa = TMP_FontAsset.CreateFontAsset(font, 96, 10, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        fa.name = assetName;
        AssetDatabase.CreateAsset(fa, path);
        fa.atlasTextures[0].name = assetName + " Atlas";
        AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
        fa.material.name = assetName + " Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        fa.TryAddCharacters(Charset, out string missing);
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        report.AppendLine($"  created TMP font asset {path} (dynamic, ASCII pre-rendered{(string.IsNullOrEmpty(missing) ? "" : ", not in font: " + missing)})");
        return fa;
    }

    private static Material SfxMaterial(TMP_FontAsset font, StringBuilder report)
    {
        if (font == null) return null;
        string path = $"{FontDir}/Bangers SDF - Comic Ink.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(font.material);
            AssetDatabase.CreateAsset(mat, path);
            report.AppendLine("  created " + path);
        }
        var shader = Shader.Find("TextMeshPro/Mobile/Distance Field");
        if (shader != null) mat.shader = shader;
        mat.SetTexture("_MainTex", font.atlasTexture);
        mat.SetFloat("_FaceDilate", 0.12f);
        mat.EnableKeyword("OUTLINE_ON");
        mat.SetColor("_OutlineColor", new Color(0.02f, 0.02f, 0.03f, 1f));
        mat.SetFloat("_OutlineWidth", 0.3f);
        mat.EnableKeyword("UNDERLAY_ON");
        mat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.85f));
        mat.SetFloat("_UnderlayOffsetX", 0.75f);
        mat.SetFloat("_UnderlayOffsetY", -0.75f);
        mat.SetFloat("_UnderlayDilate", 0.3f);
        mat.SetFloat("_UnderlaySoftness", 0.05f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material AdditiveMaterial(StringBuilder report)
    {
        const string path = "Assets/Story/Shared/Materials/ComicAdditive.mat";
        EnsureFolder("Assets/Story/Shared/Materials");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Platformer3D/UI/Comic Additive");
        if (shader == null) { report.AppendLine("  ERROR shader Platformer3D/UI/Comic Additive not found"); return null; }
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            report.AppendLine("  created " + path);
        }
        mat.shader = shader;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------------------------------------------------------------- install the story flow

    /// <summary>
    /// Wires the whole flow and saves each scene (backups in Docs/backups): the title's Play starts the lab; the lab
    /// opens with part 1 and its exit goes straight on to ForestEscape; the forest opens with part 2.
    /// </summary>
    public static string InstallStoryFlow()
    {
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) return "Story: the open scene has unsaved changes; save it, then run the install again.";
        string previous = active.path;
        var sb = new StringBuilder("Chapter 01 story flow install\n");
        sb.Append(EditAndSave(TitleScenePath, InstallTitle));
        sb.Append(EditAndSave(LabScenePath, () => InstallIntoOpenScene(Part1Lab) + InstallLabExit()));
        sb.Append(EditAndSave(ForestScenePath, () => InstallIntoOpenScene(Part2Forest)));
        sb.Append(CheckBuildList());
        if (!string.IsNullOrEmpty(previous) && previous != SceneManager.GetActiveScene().path)
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    private static string EditAndSave(string path, System.Func<string> edit)
    {
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        string backup = BackupScene(path);
        string report = edit();
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return report + $"  scene backup: {backup}, saved={saved}\n";
    }

    /// <summary>TitleScreen: Play starts a new game in the lab (it used to open the Demo test scene).</summary>
    private static string InstallTitle()
    {
        var title = Object.FindAnyObjectByType<TitleScreen>();
        if (title == null) return "Title (" + SceneManager.GetActiveScene().name + ")\n  WARNING no TitleScreen component\n";
        var so = new SerializedObject(title);
        var scene = so.FindProperty("gameScene");
        string before = scene.stringValue;
        scene.stringValue = LabSceneName;
        so.ApplyModifiedPropertiesWithoutUndo();
        return $"Title ({SceneManager.GetActiveScene().name})\n  {title.name}/TitleScreen: gameScene '{before}' -> '{LabSceneName}'\n";
    }

    /// <summary>SciFiFacility's exit: no results screen, the forest (and part 2) follows the white-out straight away.</summary>
    private static string InstallLabExit()
    {
        var sb = new StringBuilder();
        var game = Object.FindAnyObjectByType<GameStateManager>();
        if (game != null)
        {
            var gso = new SerializedObject(game);
            var next = gso.FindProperty("nextLevelScene");
            if (next.stringValue != ForestSceneName)
            {
                sb.AppendLine($"  {game.name}/GameStateManager: nextLevelScene '{next.stringValue}' -> '{ForestSceneName}'");
                next.stringValue = ForestSceneName;
                gso.ApplyModifiedPropertiesWithoutUndo();
            }
            else sb.AppendLine($"  {game.name}/GameStateManager: nextLevelScene already '{ForestSceneName}'");
        }
        else sb.AppendLine("  WARNING no GameStateManager: the lab can't load the forest");
        var ending = Object.FindAnyObjectByType<EscapeEnding>();
        if (ending != null)
        {
            var eso = new SerializedObject(ending);
            eso.FindProperty("continueToNextLevel").boolValue = true;
            eso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"  {ending.name}/EscapeEnding: continueToNextLevel = true (white-out, then {ForestSceneName} loads; no results screen)");
        }
        else sb.AppendLine("  WARNING no EscapeEnding in the lab");
        return sb.ToString();
    }

    private static string CheckBuildList()
    {
        var sb = new StringBuilder("Build list\n");
        var scenes = EditorBuildSettings.scenes;
        foreach (var path in new[] { TitleScenePath, LabScenePath, ForestScenePath })
        {
            int index = -1;
            for (int i = 0; i < scenes.Length; i++) if (scenes[i].path == path && scenes[i].enabled) index = i;
            sb.AppendLine(index >= 0 ? $"  CHECK {path}: in the build list (index {index})" : $"  CHECK FAILED {path}: not in the build list or disabled");
        }
        bool titleFirst = scenes.Length > 0 && scenes[0].path == TitleScenePath;
        sb.AppendLine(titleFirst ? "  CHECK the title screen is the first scene" : "  CHECK FAILED the title screen is not the first scene");
        return sb.ToString();
    }

    /// <summary>
    /// Adds (or replaces) the StoryIntro object for <paramref name="part"/> in the open level scene. Does not save.
    /// ForestEscapeBuilder calls it with <see cref="Part2Forest"/>, so a level rebuild keeps the intro.
    /// </summary>
    public static string InstallIntoOpenScene(StoryPart part)
    {
        var sb = new StringBuilder($"Story intro install: {part.Label} ({SceneManager.GetActiveScene().name})\n");
        var old = GameObject.Find("StoryIntro");
        if (old != null) { Object.DestroyImmediate(old); sb.AppendLine("  replaced the previous StoryIntro object"); }

        var go = new GameObject("StoryIntro");
        var player = go.AddComponent<ComicPlayer>();
        var director = go.AddComponent<StoryIntroDirector>();
        var input = Object.FindAnyObjectByType<PlayerInputHandler>();

        var pso = new SerializedObject(player);
        pso.FindProperty("sequence").objectReferenceValue = null; // loaded from Resources by the director, only when it plays
        pso.FindProperty("playOnStart").boolValue = false;
        pso.FindProperty("sortingOrder").intValue = 900;
        pso.FindProperty("input").objectReferenceValue = input;
        pso.ApplyModifiedPropertiesWithoutUndo();

        var hud = GameObject.Find("HUD");
        var hudCanvas = hud != null ? hud.GetComponent<Canvas>() : null;
        var tutorials = Object.FindObjectsByType<TutorialPrompts>(FindObjectsInactive.Include);
        var dso = new SerializedObject(director);
        dso.FindProperty("playRule").enumValueIndex = (int)StoryIntroDirector.PlayRule.EveryNewRun;
        dso.FindProperty("sequenceResource").stringValue = part.Resource;
        dso.FindProperty("introId").stringValue = part.Id;
        dso.FindProperty("unlocksGun").boolValue = part.UnlocksGun;
        dso.FindProperty("player").objectReferenceValue = player;
        var hide = dso.FindProperty("hideUntilGameplay");
        hide.arraySize = hudCanvas != null ? 1 : 0;
        if (hudCanvas != null) hide.GetArrayElementAtIndex(0).objectReferenceValue = hudCanvas;
        var defer = dso.FindProperty("deferUntilGameplay");
        defer.arraySize = tutorials.Length;
        for (int i = 0; i < tutorials.Length; i++) defer.GetArrayElementAtIndex(i).objectReferenceValue = tutorials[i];
        dso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"  StoryIntro: ComicPlayer (sorting 900, input {(input != null ? input.name : "none")}, sequence loaded at runtime) + " +
                      $"StoryIntroDirector (EveryNewRun, Resources/{part.Resource}, id '{part.Id}', unlocksGun {part.UnlocksGun}, " +
                      $"hides {(hudCanvas != null ? "HUD" : "nothing")}, defers {tutorials.Length} TutorialPrompts)");
        if (input == null) sb.AppendLine("  WARNING no PlayerInputHandler: the comic reads Escape / Start / B directly");
        if (hudCanvas == null) sb.AppendLine("  WARNING no HUD canvas found: the HUD stays visible over the comic's reveal");

        var weapon = Object.FindAnyObjectByType<PlayerWeaponMode>();
        if (part.UnlocksGun)
        {
            if (weapon != null)
            {
                var wso = new SerializedObject(weapon);
                wso.FindProperty("requiresGunUnlock").boolValue = true;
                wso.FindProperty("startMode").enumValueIndex = (int)PlayerWeaponMode.CombatMode.Gun;
                wso.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine("  Player/PlayerWeaponMode: requiresGunUnlock = true, startMode = Gun (armed once the gun is unlocked by the intro)");
            }
            else sb.AppendLine("  WARNING no PlayerWeaponMode in the scene");
        }
        else sb.AppendLine(weapon != null ? "  WARNING this part does not give the gun, but the player has a PlayerWeaponMode (left unchanged)"
                                          : "  no gun in this level (the gun is found in part 2)");
        if (Object.FindAnyObjectByType<EventSystem>() == null) sb.AppendLine("  WARNING no EventSystem: the skip prompt can't be clicked (keys still skip)");
        return sb.ToString();
    }

    private static string BackupScene(string path)
    {
        EnsureFolder("Docs/backups", false);
        string name = Path.GetFileNameWithoutExtension(path) + "_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity";
        string dest = Path.Combine("Docs/backups", name).Replace('\\', '/');
        File.Copy(path, dest, true);
        return dest;
    }

    // ---------------------------------------------------------------- preview scene

    public static string BuildPreviewScene()
    {
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) return "Story: the open scene has unsaved changes; save it, then build the preview again.";
        string previous = active.path;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        camGo.tag = "MainCamera";
        camGo.AddComponent<AudioListener>();
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<InputSystemUIInputModule>();
        // One player per part; the inactive ones are previewed by switching which object is active (Chapter 02 added 2026-12-15).
        foreach (var part in new[] { Part1Lab, Part2Forest, ForestChaseBuilder.Chapter02 })
        {
            var go = new GameObject("ComicPlayer_" + part.Label.Replace(" ", "").Replace("(", "_").Replace(")", ""));
            var player = go.AddComponent<ComicPlayer>();
            var so = new SerializedObject(player);
            so.FindProperty("sequence").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ComicSequence>(part.AssetPath);
            so.FindProperty("playOnStart").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            go.SetActive(part == Part1Lab);
        }
        bool saved = EditorSceneManager.SaveScene(scene, PreviewScenePath);
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return $"Story preview scene {PreviewScenePath} saved={saved} (camera, EventSystem, ComicPlayer_Part1_lab active, ComicPlayer_Part2_forest and the Chapter 02 player inactive, " +
               $"each playing its part on Start; activate the other one to preview it; R replays in the Editor). Not in the build list. Reopened {previous}.";
    }

    // ---------------------------------------------------------------- helpers

    private static Texture2D Art(string id) => Load<Texture2D>($"{PanelDir}/{id}.png");
    private static Texture2D Fx(string name) => Load<Texture2D>($"{FxDir}/{name}.png");
    private static AudioClip Sfx(string name) => Load<AudioClip>($"{StoryAudioDir}/{name}.wav");

    private static T Load<T>(string path) where T : Object
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a == null) Debug.LogWarning("Chapter01IntroBuilder: missing " + path);
        return a;
    }

    private static void EnsureFolder(string path, bool assetFolder = true)
    {
        if (!assetFolder) { Directory.CreateDirectory(path); return; }
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
