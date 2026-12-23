using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Boost / brake / wheelie touch buttons, the planned chase's scene values and the demo's ending screen (2026-12-24).
/// ForestChaseBuilder calls <see cref="ApplyToOpenScene"/> at the end of a rebuild; the menu item brings the existing scene,
/// the shared menus and the title screen's control lists up to date. Running it twice changes nothing.
/// </summary>
public static class ChaseUpgrade
{
    private const string ScenePath = "Assets/Scenes/ForestChase.unity";
    private const string TitlePath = "Assets/Scenes/TitleScreen.unity";
    private const string MenusPath = "Assets/Prefabs/UI/GameMenus.prefab";
    public const string EndTitle = "THANK YOU FOR PLAYING!";
    public const string EndText = "You've reached the end of our demo. We hope you enjoyed the adventure. Thank you for playing!";

    [MenuItem("Platformer3D/Fixes/Chase: Boost Controls and Demo Ending (saves ForestChase, title, menus)")]
    public static void Menu() => Debug.Log(Apply());

    public static string Apply()
    {
        var r = new StringBuilder("ChaseUpgrade.Apply\n");
        if (EditorSceneManager.GetActiveScene().isDirty) return "ChaseUpgrade: STOP: the open scene has unsaved changes.";
        MenusPrefab(r);
        var title = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        int n = 0;
        foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include)) if (AddBikeControls(t, "#8FB1C6", "42%")) n++;
        r.AppendLine($"  title screen: bike controls added to {n} lists");
        if (n > 0) { EditorSceneManager.MarkSceneDirty(title); r.AppendLine($"  title saved={EditorSceneManager.SaveScene(title)}"); }
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        ApplyToOpenScene(r);
        EditorSceneManager.MarkSceneDirty(scene);
        r.AppendLine($"  chase saved={EditorSceneManager.SaveScene(scene)}");
        return r.ToString();
    }

    public static void ApplyToOpenScene(StringBuilder r)
    {
        var director = Object.FindAnyObjectByType<ChaseDirector>(FindObjectsInactive.Include);
        var so = new SerializedObject(director);
        float[] gates = { 1100f, 1900f, 2800f, 3420f };
        var list = so.FindProperty("checkpointsAt");
        list.arraySize = gates.Length;
        for (int i = 0; i < gates.Length; i++) list.GetArrayElementAtIndex(i).floatValue = gates[i];
        so.FindProperty("checkpointClearRoad").floatValue = 100f;
        so.ApplyModifiedPropertiesWithoutUndo();
        r.AppendLine("  ChaseDirector: checkpoints 1100 / 1900 / 2800 / 3420 m, 100 m clear road after a retry");

        var tutorial = Object.FindAnyObjectByType<ChaseTutorial>(FindObjectsInactive.Include);
        so = new SerializedObject(tutorial);
        so.FindProperty("pursuer").objectReferenceValue = Object.FindAnyObjectByType<PursuerController>(FindObjectsInactive.Include);
        so.ApplyModifiedPropertiesWithoutUndo();

        var audio = Object.FindAnyObjectByType<BikeAudio>(FindObjectsInactive.Include);
        so = new SerializedObject(audio);
        var cue = so.FindProperty("boost");
        var clips = cue.FindPropertyRelative("clips");
        clips.arraySize = 1;
        clips.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/barrier_raise.wav");
        cue.FindPropertyRelative("volume").floatValue = 0.5f;
        so.ApplyModifiedPropertiesWithoutUndo();
        r.AppendLine($"  BikeAudio.boost = barrier_raise ({clips.GetArrayElementAtIndex(0).objectReferenceValue != null})");

        var game = Object.FindAnyObjectByType<GameStateManager>(FindObjectsInactive.Include);
        so = new SerializedObject(game);
        so.FindProperty("demoEnd").boolValue = true;
        so.FindProperty("victoryTitle").stringValue = EndTitle;
        so.FindProperty("victorySubtitle").stringValue = EndText;
        so.ApplyModifiedPropertiesWithoutUndo();
        r.AppendLine("  GameStateManager: demoEnd, thank-you title and text");

        var mobile = Object.FindAnyObjectByType<MobileInputUI>(FindObjectsInactive.Include);
        so = new SerializedObject(mobile);
        var jump = (Component)so.FindProperty("jumpButton").objectReferenceValue;
        // Around the thumb: jump and fire stay where they were, the new three close the arc above and beside them.
        TouchButton(so, "boostButton", jump, "BoostButton", "BOOST", new Vector2(-230f, 470f), 160f, new Color(0.35f, 0.8f, 1f), r);
        TouchButton(so, "brakeButton", jump, "BrakeButton", "BRAKE", new Vector2(-485f, 480f), 145f, new Color(1f, 0.6f, 0.35f), r);
        TouchButton(so, "wheelieButton", jump, "WheelieButton", "WHEELIE", new Vector2(-710f, 230f), 145f, Color.white, r);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void TouchButton(SerializedObject mobile, string field, Component template, string name, string label, Vector2 at, float size, Color tint, StringBuilder r)
    {
        var prop = mobile.FindProperty(field);
        var button = prop.objectReferenceValue as Component;
        if (button == null)
        {
            var go = Object.Instantiate(template.gameObject, template.transform.parent);
            go.name = name;
            go.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            button = go.GetComponent<MobileButton>();
            prop.objectReferenceValue = button;
        }
        var rt = (RectTransform)button.transform;
        rt.anchoredPosition = at;
        rt.sizeDelta = Vector2.one * size;
        // The button lays itself out from its own fields when the scene starts.
        var bso = new SerializedObject(button);
        bso.FindProperty("position").vector2Value = new Vector2(Mathf.Abs(at.x), at.y);
        bso.FindProperty("size").floatValue = size;
        foreach (var f in new[] { "normalColor", "pressedColor" })
        {
            var c = bso.FindProperty(f);
            c.colorValue = new Color(tint.r, tint.g, tint.b, c.colorValue.a);
        }
        bso.ApplyModifiedPropertiesWithoutUndo();
        var text = button.GetComponentInChildren<Text>(true);
        text.text = label;
        text.fontSize = 28;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        r.AppendLine($"  MobileControls/SafeArea/{name}: '{label}' at {at}, {size} px");
    }

    private static void MenusPrefab(StringBuilder r)
    {
        var root = PrefabUtility.LoadPrefabContents(MenusPath);
        int n = 0;
        foreach (var t in root.GetComponentsInChildren<TMP_Text>(true)) if (AddBikeControls(t, "#9FB3C8", "44%")) n++;
        var screen = root.GetComponentInChildren<VictoryScreen>(true);
        var so = new SerializedObject(screen);
        var quit = so.FindProperty("quitButton");
        if (quit.objectReferenceValue == null)
        {
            var menu = (Button)so.FindProperty("mainMenuButton").objectReferenceValue;
            var copy = Object.Instantiate(menu.gameObject, menu.transform.parent);
            copy.name = "QuitButton";
            copy.transform.SetSiblingIndex(menu.transform.GetSiblingIndex() + 1);
            copy.GetComponentInChildren<TMP_Text>(true).text = "Quit Game";
            copy.SetActive(false); // only the demo's ending shows it
            quit.objectReferenceValue = copy.GetComponent<Button>();
            so.ApplyModifiedPropertiesWithoutUndo();
            r.AppendLine("  GameMenus: VictoryPanel/Window/QuitButton added");
        }
        PrefabUtility.SaveAsPrefabAsset(root, MenusPath);
        PrefabUtility.UnloadPrefabContents(root);
        r.AppendLine($"  GameMenus: bike controls added to {n} lists");
    }

    /// <summary>Adds the motorcycle's controls to a control list, recognised by its jump line.</summary>
    private static bool AddBikeControls(TMP_Text t, string color, string pos)
    {
        string s = t.text;
        if (string.IsNullOrEmpty(s) || !s.Contains($"<pos={pos}>") || s.Contains("Bike")) return false;
        string keys = s.Contains("W A S D") ? "Left Shift|Left Ctrl|S / Down"
                    : s.Contains("Left stick") ? "LB|LT|Left stick back"
                    : s.Contains("Jump button") ? "BOOST button|BRAKE button|WHEELIE button" : null;
        if (keys == null) return false;
        var k = keys.Split('|');
        string Line(string a, string b) => $"\n<color={color}>{a}</color><pos={pos}>{b}";
        t.text = s.TrimEnd('\n') + Line("Bike boost", "Hold " + k[0]) + Line("Bike brake", "Hold " + k[1]) + Line("Wheelie", k[2]);
        EditorUtility.SetDirty(t);
        return true;
    }
}
