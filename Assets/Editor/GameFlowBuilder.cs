using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Phase 1 (essential game loop) scene tooling. Builds the menu and level-goal prefabs and installs the
/// game-flow objects into an open scene, so the setup is reproducible and every change is reported.
///
///   1. Build Prefabs                 → Assets/Prefabs/UI/GameMenus.prefab, Assets/Prefabs/Level/LevelGoal.prefab,
///                                      Assets/Level/Materials/Level_Goal.mat (existing files are kept).
///   2. Install In Open Level Scene   → GameFlow (GameStateManager + LevelStats), GameMenus, LevelGoal,
///                                      touch pause button, PlayerDeathPose, UIJoystickSubmit. Skips anything
///                                      already present.
///   3. Install In Open Menu Scene    → UIJoystickSubmit on the EventSystem.
///
/// The install steps mark the scene dirty but do not save it.
/// </summary>
public static class GameFlowBuilder
{
    public const string MenusPrefabPath = "Assets/Prefabs/UI/GameMenus.prefab";
    public const string GoalPrefabPath = "Assets/Prefabs/Level/LevelGoal.prefab";
    public const string GoalMaterialPath = "Assets/Level/Materials/Level_Goal.mat";
    /// <summary>Top of Platform_D, the last platform of the Demo obstacle course (after the hover gap).</summary>
    public static readonly Vector3 DemoGoalPosition = new Vector3(610f, 2f, 485.5f);
    private const string DefaultFontGuid = "8f586378b4e144a9851e7b34d9b748ee"; // LiberationSans SDF (used by the HUD and title)

    private static readonly Color DimColor = new Color(0.02f, 0.03f, 0.06f, 0.72f);
    private static readonly Color GameOverDimColor = new Color(0.12f, 0.01f, 0.02f, 0.78f);
    private static readonly Color WindowColor = new Color(0.09f, 0.11f, 0.17f, 0.97f);
    private static readonly Color ButtonNormal = new Color(0.18f, 0.22f, 0.32f, 1f);
    private static readonly Color ButtonHighlight = new Color(0.25f, 0.50f, 0.82f, 1f);
    private static readonly Color ButtonPressed = new Color(0.16f, 0.36f, 0.62f, 1f);
    private static readonly Color ButtonDisabled = new Color(0.15f, 0.15f, 0.18f, 0.5f);
    private static readonly Color SubtleText = new Color(0.68f, 0.74f, 0.82f, 1f);
    private static readonly Color DefeatColor = new Color(1f, 0.38f, 0.38f, 1f);
    private static readonly Color VictoryColor = new Color(0.45f, 1f, 0.6f, 1f);
    private static readonly Color GoalColor = new Color(0.3f, 1f, 0.55f, 1f);

    private static Sprite uiSprite;
    private static TMP_FontAsset font;

    // ---------------------------------------------------------------------------------------------
    // Menu items
    // ---------------------------------------------------------------------------------------------

    [MenuItem("Platformer3D/Game Flow/1. Build Prefabs")]
    public static void BuildPrefabsMenu() => Debug.Log(BuildPrefabs());

    [MenuItem("Platformer3D/Game Flow/2. Install In Open Level Scene")]
    public static void InstallLevelMenu() => Debug.Log(InstallInOpenLevelScene(DemoGoalPosition));

    [MenuItem("Platformer3D/Game Flow/3. Install In Open Menu Scene")]
    public static void InstallMenuSceneMenu() => Debug.Log(InstallInOpenMenuScene());

    /// <summary>Builds the goal material, LevelGoal prefab and GameMenus prefab. Returns a change report.</summary>
    public static string BuildPrefabs()
    {
        var report = new StringBuilder("GameFlowBuilder.BuildPrefabs\n");
        EnsureFolder("Assets/Prefabs", "UI");
        EnsureFolder("Assets/Prefabs", "Level");
        // Never overwrite: a rebuilt prefab gets new internal IDs, which would drop the Inspector
        // assignments that scenes have made on their instances. Delete a prefab to rebuild it.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(GoalPrefabPath) == null) BuildGoalPrefab(report);
        else report.AppendLine($"  {GoalPrefabPath} exists: skipped (delete it to rebuild)");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(MenusPrefabPath) == null) BuildMenusPrefab(report);
        else report.AppendLine($"  {MenusPrefabPath} exists: skipped (delete it to rebuild)");
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    // ---------------------------------------------------------------------------------------------
    // Level goal
    // ---------------------------------------------------------------------------------------------

    private static void BuildGoalPrefab(StringBuilder report)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(GoalMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Level_Goal" };
            material.SetColor("_BaseColor", GoalColor);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", GoalColor * 2.5f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(material, GoalMaterialPath);
            report.AppendLine($"  created {GoalMaterialPath} (URP Lit, base {GoalColor}, emission x2.5)");
        }

        var root = new GameObject("LevelGoal");
        var trigger = root.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, 1.25f, 0f);
        trigger.size = new Vector3(2.4f, 2.5f, 2.4f);
        var body = root.AddComponent<Rigidbody>(); // kinematic body guarantees trigger events with the CharacterController
        body.isKinematic = true;
        body.useGravity = false;
        var goal = root.AddComponent<LevelGoal>();

        var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = "Pad";
        pad.transform.SetParent(root.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.03f, 0f);
        pad.transform.localScale = new Vector3(2.2f, 0.03f, 2.2f);
        Object.DestroyImmediate(pad.GetComponent<Collider>());
        pad.GetComponent<MeshRenderer>().sharedMaterial = material;

        var beacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beacon.name = "Beacon";
        beacon.transform.SetParent(root.transform, false);
        beacon.transform.localPosition = new Vector3(0f, 1.3f, 0f);
        beacon.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
        beacon.transform.localScale = Vector3.one * 0.45f;
        Object.DestroyImmediate(beacon.GetComponent<Collider>());
        beacon.GetComponent<MeshRenderer>().sharedMaterial = material;

        SetRef(goal, "beacon", beacon.transform);

        PrefabUtility.SaveAsPrefabAsset(root, GoalPrefabPath);
        Object.DestroyImmediate(root);
        report.AppendLine($"  built {GoalPrefabPath}: trigger box 2.4x2.5x2.4 + kinematic Rigidbody + LevelGoal; children Pad (cylinder 2.2 wide), Beacon (spinning cube 0.45)");
    }

    // ---------------------------------------------------------------------------------------------
    // Menus
    // ---------------------------------------------------------------------------------------------

    private static void BuildMenusPrefab(StringBuilder report)
    {
        LoadStyleAssets();

        var root = new GameObject("GameMenus", typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200; // above HUD (-1) and touch controls (100), below the scene fader (1000)
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        // ---- Pause ----
        var pause = MakePanel(root.transform, "PausePanel", DimColor, 640f, out RectTransform pauseWindow);
        MakeText(pauseWindow, "Title", "PAUSED", 60f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        var resume = MakeButton(pauseWindow, "ResumeButton", "Resume");
        var restart = MakeButton(pauseWindow, "RestartButton", "Restart Level");
        var controls = MakeButton(pauseWindow, "ControlsButton", "Controls");
        var mainMenu = MakeButton(pauseWindow, "MainMenuButton", "Main Menu");
        SetRef(pause, "firstSelected", resume);

        // ---- Controls ----
        var controlsPanel = MakePanel(root.transform, "ControlsPanel", DimColor, 1560f, out RectTransform controlsWindow);
        MakeText(controlsWindow, "Title", "CONTROLS", 56f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        var columns = NewUI("Columns", controlsWindow);
        var hl = columns.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 40f;
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = true;
        hl.childForceExpandHeight = false;
        MakeControlsColumn(columns.transform, "KeyboardMouse", "KEYBOARD & MOUSE", new[]
        {
            ("Move", "W A S D / Arrows"), ("Camera", "Mouse"), ("Jump", "Space"),
            ("Hover", "Hold Space mid-jump"), ("Sprint", "Left Shift"),
            ("Attack", "Left Mouse / J"), ("Pause", "Esc"),
            ("Bike boost", "Hold Left Shift"), ("Bike brake", "Hold Left Ctrl"), ("Wheelie", "S / Down"),
        });
        MakeControlsColumn(columns.transform, "Gamepad", "GAMEPAD", new[]
        {
            ("Move", "Left stick / D-pad"), ("Camera", "Right stick"), ("Jump", "A"),
            ("Hover", "Hold A mid-jump"), ("Sprint", "Left stick click / LT"),
            ("Attack", "X / RT / RB"), ("Switch weapon", "Y / LB"), ("Reset camera", "Right stick click"),
            ("Pause", "Start / Select"), ("Back", "B (in menus)"),
            ("Bike boost", "Hold LB"), ("Bike brake", "Hold LT"), ("Wheelie", "Left stick back"),
        });
        MakeControlsColumn(columns.transform, "Touch", "TOUCH", new[]
        {
            ("Move", "Left joystick"), ("Camera", "Drag on the right side"), ("Jump", "Jump button"),
            ("Hover", "Hold Jump mid-jump"), ("Sprint", "Sprint button"),
            ("Attack", "Attack button"), ("Pause", "II button (top left)"),
            ("Bike boost", "Hold BOOST button"), ("Bike brake", "Hold BRAKE button"), ("Wheelie", "WHEELIE button"),
        });
        var controlsBack = MakeButton(MakeCenteredRow(controlsWindow, "BackRow").transform, "BackButton", "Back", 84f, 420f);
        SetRef(controlsPanel, "firstSelected", controlsBack);

        // ---- Confirm ----
        var confirmPanel = MakePanel(root.transform, "ConfirmPanel", DimColor, 860f, out RectTransform confirmWindow);
        var message = MakeText(confirmWindow, "Message", "Are you sure?", 36f, FontStyles.Normal, TextAlignmentOptions.Center, Color.white);
        var confirmRow = MakeCenteredRow(confirmWindow, "Buttons");
        var confirmButton = MakeButton(confirmRow.transform, "ConfirmButton", "Confirm", 84f, 320f);
        var cancelButton = MakeButton(confirmRow.transform, "CancelButton", "Cancel", 84f, 320f);
        SetHorizontalNavigation(confirmButton, cancelButton);
        var dialog = confirmPanel.gameObject.AddComponent<ConfirmDialog>();
        SetRef(dialog, "panel", confirmPanel);
        SetRef(dialog, "message", message);
        SetRef(dialog, "confirmButton", confirmButton);
        SetRef(dialog, "confirmLabel", confirmButton.GetComponentInChildren<TMP_Text>());
        SetRef(dialog, "cancelButton", cancelButton);
        SetRef(confirmPanel, "firstSelected", cancelButton);

        // ---- Game Over ----
        var gameOver = MakePanel(root.transform, "GameOverPanel", GameOverDimColor, 640f, out RectTransform gameOverWindow);
        MakeText(gameOverWindow, "Title", "DEFEATED", 64f, FontStyles.Bold, TextAlignmentOptions.Center, DefeatColor);
        var detail = MakeText(gameOverWindow, "Detail", "1 death this run", 30f, FontStyles.Normal, TextAlignmentOptions.Center, SubtleText);
        var retry = MakeButton(gameOverWindow, "RetryButton", "Retry");
        var gameOverMenu = MakeButton(gameOverWindow, "MainMenuButton", "Main Menu");
        SetRef(gameOver, "firstSelected", retry);

        // ---- Victory / results ----
        var victory = MakePanel(root.transform, "VictoryPanel", DimColor, 760f, out RectTransform victoryWindow);
        MakeText(victoryWindow, "Title", "LEVEL COMPLETE", 60f, FontStyles.Bold, TextAlignmentOptions.Center, VictoryColor);
        var statsRow = NewUI("Stats", victoryWindow);
        var statsLayout = statsRow.AddComponent<HorizontalLayoutGroup>();
        statsLayout.padding = new RectOffset(24, 24, 8, 16);
        statsLayout.childControlWidth = statsLayout.childControlHeight = true;
        statsLayout.childForceExpandWidth = true;
        statsLayout.childForceExpandHeight = false;
        var labels = MakeText(statsRow.transform, "Labels", "Time\nEnemies defeated\nDamage taken\nDeaths", 34f, FontStyles.Normal, TextAlignmentOptions.TopLeft, SubtleText);
        var values = MakeText(statsRow.transform, "Values", "0:00.0\n0 / 0\n0\n0", 34f, FontStyles.Bold, TextAlignmentOptions.TopRight, Color.white);
        labels.lineSpacing = values.lineSpacing = 20f;
        var next = MakeButton(victoryWindow, "NextLevelButton", "Next Level");
        var replay = MakeButton(victoryWindow, "ReplayButton", "Replay Level");
        var victoryMenu = MakeButton(victoryWindow, "MainMenuButton", "Main Menu");
        SetRef(victory, "firstSelected", replay);

        // ---- Views ----
        var pauseMenu = root.AddComponent<PauseMenu>();
        SetRef(pauseMenu, "pausePanel", pause);
        SetRef(pauseMenu, "controlsPanel", controlsPanel);
        SetRef(pauseMenu, "confirmDialog", dialog);
        SetRef(pauseMenu, "resumeButton", resume);
        SetRef(pauseMenu, "restartButton", restart);
        SetRef(pauseMenu, "controlsButton", controls);
        SetRef(pauseMenu, "mainMenuButton", mainMenu);
        SetRef(pauseMenu, "controlsBackButton", controlsBack);

        var gameOverScreen = root.AddComponent<GameOverScreen>();
        SetRef(gameOverScreen, "panel", gameOver);
        SetRef(gameOverScreen, "detailText", detail);
        SetRef(gameOverScreen, "retryButton", retry);
        SetRef(gameOverScreen, "mainMenuButton", gameOverMenu);

        var victoryScreen = root.AddComponent<VictoryScreen>();
        SetRef(victoryScreen, "panel", victory);
        SetRef(victoryScreen, "statLabels", labels);
        SetRef(victoryScreen, "statValues", values);
        SetRef(victoryScreen, "nextLevelButton", next);
        SetRef(victoryScreen, "replayButton", replay);
        SetRef(victoryScreen, "mainMenuButton", victoryMenu);

        // Every panel starts hidden; the views show them on state changes.
        foreach (var p in new[] { pause, controlsPanel, confirmPanel, gameOver, victory }) p.gameObject.SetActive(false);

        PrefabUtility.SaveAsPrefabAsset(root, MenusPrefabPath);
        Object.DestroyImmediate(root);
        report.AppendLine($"  built {MenusPrefabPath}: Canvas (overlay, sort 200, 1920x1080 match 0.5) with PauseMenu, GameOverScreen, VictoryScreen;");
        report.AppendLine("    panels (inactive): PausePanel [Resume, Restart Level, Controls, Main Menu], ControlsPanel [3 columns + Back],");
        report.AppendLine("    ConfirmPanel [ConfirmDialog: Confirm, Cancel], GameOverPanel [Retry, Main Menu], VictoryPanel [stats, Next Level, Replay Level, Main Menu]");
    }

    private static void MakeControlsColumn(Transform parent, string name, string heading, (string action, string binding)[] rows)
    {
        var column = NewUI(name, parent);
        var vl = column.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 14f;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        MakeText(column.transform, "Heading", heading, 30f, FontStyles.Bold, TextAlignmentOptions.TopLeft, ButtonHighlight);
        var body = new StringBuilder();
        foreach (var (action, binding) in rows)
            body.Append("<color=#9FB3C8>").Append(action).Append("</color><pos=44%>").Append(binding).Append('\n');
        var text = MakeText(column.transform, "Body", body.ToString().TrimEnd('\n'), 26f, FontStyles.Normal, TextAlignmentOptions.TopLeft, Color.white);
        text.lineSpacing = 18f;
    }

    // ---------------------------------------------------------------------------------------------
    // Scene install
    // ---------------------------------------------------------------------------------------------

    /// <summary>Installs the game-flow objects into the open level scene. Returns a change report.</summary>
    public static string InstallInOpenLevelScene(Vector3 goalPosition)
    {
        var report = new StringBuilder($"GameFlowBuilder.InstallInOpenLevelScene ({EditorSceneManager.GetActiveScene().path})\n");

        var input = Object.FindAnyObjectByType<PlayerInputHandler>();
        var playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
        if (input == null || playerHealth == null)
            return report.Append("  STOP: scene has no PlayerInputHandler or PlayerHealth; nothing installed.").ToString();

        // GameFlow: state manager + stats
        var game = Object.FindAnyObjectByType<GameStateManager>();
        if (game == null)
        {
            var flow = new GameObject("GameFlow");
            Undo.RegisterCreatedObjectUndo(flow, "Install game flow");
            game = flow.AddComponent<GameStateManager>();
            var stats = flow.AddComponent<LevelStats>();
            SetRef(game, "input", input);
            SetRef(game, "playerHealth", playerHealth);
            SetRef(game, "stats", stats);
            SetRef(stats, "playerHealth", playerHealth);
            report.AppendLine($"  added root 'GameFlow' with GameStateManager (input={input.name}, playerHealth={playerHealth.name}, stats=LevelStats) + LevelStats (playerHealth={playerHealth.name})");
        }
        else report.AppendLine("  GameStateManager already present: skipped");

        // Menus
        if (Object.FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include) == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MenusPrefabPath);
            if (prefab == null) return report.Append("  STOP: build the prefabs first (GameMenus.prefab missing).").ToString();
            var menus = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(menus, "Install game menus");
            SetRef(menus.GetComponent<PauseMenu>(), "game", game);
            SetRef(menus.GetComponent<GameOverScreen>(), "game", game);
            SetRef(menus.GetComponent<VictoryScreen>(), "game", game);
            report.AppendLine($"  added prefab instance 'GameMenus' ({MenusPrefabPath}); PauseMenu.game, GameOverScreen.game, VictoryScreen.game -> GameFlow");
        }
        else report.AppendLine("  PauseMenu already present: skipped");

        // Level goal
        if (Object.FindAnyObjectByType<LevelGoal>(FindObjectsInactive.Include) == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GoalPrefabPath);
            if (prefab == null) return report.Append("  STOP: build the prefabs first (LevelGoal.prefab missing).").ToString();
            var goal = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(goal, "Install level goal");
            goal.transform.position = goalPosition;
            SetRef(goal.GetComponent<LevelGoal>(), "gameState", game);
            report.AppendLine($"  added prefab instance 'LevelGoal' ({GoalPrefabPath}) at {goalPosition}; LevelGoal.gameState -> GameFlow; requireAllEnemiesDefeated = false");
        }
        else report.AppendLine("  LevelGoal already present: skipped");

        // Touch pause button
        var mobile = Object.FindAnyObjectByType<MobileInputUI>(FindObjectsInactive.Include);
        if (mobile != null)
        {
            var so = new SerializedObject(mobile);
            if (so.FindProperty("pauseButton").objectReferenceValue == null)
            {
                var attack = so.FindProperty("attackButton").objectReferenceValue as MobileButton;
                if (attack == null) report.AppendLine("  WARNING: MobileInputUI has no attackButton to copy; touch pause button not added");
                else
                {
                    var pauseGo = Object.Instantiate(attack.gameObject, attack.transform.parent);
                    Undo.RegisterCreatedObjectUndo(pauseGo, "Add touch pause button");
                    pauseGo.name = "PauseButton";
                    var label = pauseGo.GetComponentInChildren<Text>(true);
                    if (label != null) label.text = "II";
                    var pauseButton = pauseGo.GetComponent<MobileButton>();
                    var bso = new SerializedObject(pauseButton);
                    bso.FindProperty("applyLayout").boolValue = true;
                    // Top-left: the HUD's player health bar occupies the top-right corner.
                    bso.FindProperty("anchorCorner").enumValueIndex = (int)MobileButton.Corner.TopLeft;
                    bso.FindProperty("position").vector2Value = new Vector2(100f, 100f);
                    bso.FindProperty("size").floatValue = 120f;
                    bso.ApplyModifiedPropertiesWithoutUndo();
                    var rt = (RectTransform)pauseGo.transform; // same values MobileButton.ApplyLayout writes at runtime
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(100f, -100f);
                    rt.sizeDelta = Vector2.one * 120f;
                    so.FindProperty("pauseButton").objectReferenceValue = pauseButton;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    report.AppendLine($"  added '{attack.transform.parent.name}/PauseButton' (copy of {attack.name}, label 'II', MobileButton corner TopLeft, position (100,100), size 120); MobileInputUI.pauseButton -> PauseButton");
                }
            }
            else report.AppendLine("  MobileInputUI.pauseButton already set: skipped");
        }
        else report.AppendLine("  no MobileInputUI in scene: touch pause button skipped");

        // Death pose fallback on the player
        var controller = playerHealth.GetComponent<PlayerController>();
        if (controller != null && controller.GetComponent<PlayerDeathPose>() == null)
        {
            Undo.AddComponent<PlayerDeathPose>(controller.gameObject);
            report.AppendLine($"  added component PlayerDeathPose to '{controller.name}' (defaults: fallAngle 80, fallDuration 0.55, backwards)");
        }
        else report.AppendLine("  PlayerDeathPose already present (or no PlayerController): skipped");

        report.Append(AddJoystickSubmit());
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return report.ToString();
    }

    /// <summary>Adds UIJoystickSubmit to the open menu scene's EventSystem. Returns a change report.</summary>
    public static string InstallInOpenMenuScene()
    {
        var report = new StringBuilder($"GameFlowBuilder.InstallInOpenMenuScene ({EditorSceneManager.GetActiveScene().path})\n");
        report.Append(AddJoystickSubmit());
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return report.ToString();
    }

    private static string AddJoystickSubmit()
    {
        var es = Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (es == null) return "  no EventSystem in scene: UIJoystickSubmit skipped\n";
        if (es.GetComponent<UIJoystickSubmit>() != null) return "  UIJoystickSubmit already on EventSystem: skipped\n";
        Undo.AddComponent<UIJoystickSubmit>(es.gameObject);
        return $"  added component UIJoystickSubmit to '{es.name}' (submit = <Joystick>/trigger)\n";
    }

    // ---------------------------------------------------------------------------------------------
    // UI helpers
    // ---------------------------------------------------------------------------------------------

    private static void LoadStyleAssets()
    {
        uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(DefaultFontGuid));
        if (font == null) font = TMP_Settings.defaultFontAsset;
    }

    private static GameObject NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    /// <summary>Full-screen panel: dimmed background that blocks clicks, plus a centred auto-height window.</summary>
    private static UIPanel MakePanel(Transform parent, string name, Color dim, float windowWidth, out RectTransform window)
    {
        var panelGo = NewUI(name, parent);
        Stretch((RectTransform)panelGo.transform);
        panelGo.AddComponent<CanvasGroup>();
        var panel = panelGo.AddComponent<UIPanel>();

        var dimGo = NewUI("Dim", panelGo.transform);
        Stretch((RectTransform)dimGo.transform);
        dimGo.AddComponent<Image>().color = dim; // raycast target: clicks never reach the game behind the menu

        var windowGo = NewUI("Window", panelGo.transform);
        window = (RectTransform)windowGo.transform;
        window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(windowWidth, 0f);
        var image = windowGo.AddComponent<Image>();
        image.sprite = uiSprite;
        image.type = Image.Type.Sliced;
        image.color = WindowColor;
        var layout = windowGo.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(56, 56, 44, 52);
        layout.spacing = 18f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = windowGo.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        SetRef(panel, "window", window);
        return panel;
    }

    private static GameObject MakeCenteredRow(Transform parent, string name)
    {
        var row = NewUI(name, parent);
        var layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 24f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return row;
    }

    private static TextMeshProUGUI MakeText(Transform parent, string name, string text, float size, FontStyles style,
                                            TextAlignmentOptions alignment, Color color)
    {
        var go = NewUI(name, parent);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    /// <summary>Menu button: tinted sliced image (normal / highlighted / pressed / selected) with a centred label.</summary>
    private static Button MakeButton(Transform parent, string name, string label, float height = 84f, float width = -1f)
    {
        var go = NewUI(name, parent);
        var image = go.AddComponent<Image>();
        image.sprite = uiSprite;
        image.type = Image.Type.Sliced;
        image.color = Color.white; // the button's colour tint provides the actual colour

        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = ButtonNormal;
        colors.highlightedColor = ButtonHighlight;
        colors.selectedColor = ButtonHighlight;
        colors.pressedColor = ButtonPressed;
        colors.disabledColor = ButtonDisabled;
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f; // uGUI colour fades ignore the time scale, so they animate while paused
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.Vertical };

        var element = go.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = height;
        if (width > 0f) element.minWidth = element.preferredWidth = width;

        var text = MakeText(go.transform, "Label", label, 34f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        Stretch(text.rectTransform);
        return button;
    }

    private static void SetHorizontalNavigation(params Selectable[] row)
    {
        foreach (var s in row) s.navigation = new Navigation { mode = Navigation.Mode.Horizontal };
    }

    /// <summary>Assigns a private serialized reference field (the same as dragging it in the Inspector).</summary>
    private static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null)
        {
            Debug.LogError($"GameFlowBuilder: field '{field}' not found on {target.GetType().Name}.");
            return;
        }
        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{child}")) AssetDatabase.CreateFolder(parent, child);
    }
}
