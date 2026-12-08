using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Editor tooling for the lives / checkpoint / fall-hazard features:
///   • generated art: the red hazard skull and the checkpoint floor ring (textures drawn by code, saved as PNGs),
///     their URP Unlit transparent materials, and a neutral "lab" reflection cubemap (no space background);
///   • installing the lives system in an open level scene (PlayerLives + CheckpointManager on GameFlow, HUD lives
///     row and checkpoint notice, respawn fade screen) and the Game Over wording in the GameMenus prefab;
///   • placement helpers for skull markers and room checkpoints (used by SciFiFacilityBuilder).
/// Every method reports what it changed.
/// </summary>
public static class LivesCheckpointSetup
{
    public const string SkullTexturePath = "Assets/Level/Textures/HazardSkull.png";
    public const string SkullMaterialPath = "Assets/Level/Materials/HazardSkull.mat";
    public const string RingTexturePath = "Assets/Level/Textures/CheckpointRing.png";
    public const string RingMaterialPath = "Assets/Level/Materials/CheckpointRing.mat";
    public const string LabReflectionPath = "Assets/Level/Textures/LabReflection.cubemap";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee"; // LiberationSans SDF

    [MenuItem("Platformer3D/Lives and Checkpoints/Install in Open Scene")]
    public static void InstallMenu()
    {
        var sb = new StringBuilder();
        sb.Append(CreateArt());
        sb.Append(UpdateGameOverPrefab());
        sb.Append(InstallLives());
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(sb.ToString());
    }

    // ============================================================================ art

    public static string CreateArt()
    {
        var sb = new StringBuilder("  LivesCheckpointSetup.CreateArt\n");
        if (!AssetDatabase.IsValidFolder("Assets/Level/Textures")) AssetDatabase.CreateFolder("Assets/Level", "Textures");
        sb.Append(WriteTexture(SkullTexturePath, DrawSkull(256)));
        sb.Append(WriteTexture(RingTexturePath, DrawRing(256)));
        sb.Append(TransparentMaterial(SkullMaterialPath, SkullTexturePath, new Color(1f, 0.12f, 0.1f, 0.55f)));
        sb.Append(TransparentMaterial(RingMaterialPath, RingTexturePath, new Color(0.5f, 0.6f, 0.7f, 0.25f)));
        sb.Append(LabReflection());
        return sb.ToString();
    }

    /// <summary>A front-facing skull silhouette: white with soft alpha edges (the material tints it red).</summary>
    private static Texture2D DrawSkull(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color32[n * n];
        const int ss = 3; // supersampling for smooth edges
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float u = (x + (sx + 0.5f) / ss) / n * 2f - 1f; // -1..1
                        float v = (y + (sy + 0.5f) / ss) / n * 2f - 1f;
                        if (SkullInside(u, v)) hits++;
                    }
                byte a = (byte)(255 * hits / (ss * ss));
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private static bool SkullInside(float u, float v)
    {
        bool cranium = Ellipse(u, v, 0f, 0.18f, 0.78f, 0.66f);
        bool cheeks = Ellipse(u, v, 0f, -0.18f, 0.62f, 0.42f);
        bool jaw = Mathf.Abs(u) < 0.42f && v > -0.78f && v < -0.3f;
        bool shape = cranium || cheeks || jaw;
        if (!shape) return false;
        bool eyeL = Ellipse(u, v, -0.31f, 0.02f, 0.22f, 0.24f);
        bool eyeR = Ellipse(u, v, 0.31f, 0.02f, 0.22f, 0.24f);
        // nose: small upside-down triangle
        bool nose = v < -0.2f && v > -0.42f && Mathf.Abs(u) < (v + 0.42f) * 0.45f + 0.01f;
        // teeth: vertical gaps in the jaw and a line between the rows
        bool teethGap = v < -0.48f && v > -0.74f && Mathf.Abs(Mathf.Repeat(u + 0.04f, 0.16f) - 0.08f) < 0.018f && Mathf.Abs(u) < 0.36f;
        bool teethLine = Mathf.Abs(v + 0.61f) < 0.02f && Mathf.Abs(u) < 0.36f;
        return !(eyeL || eyeR || nose || teethGap || teethLine);
    }

    private static bool Ellipse(float u, float v, float cx, float cy, float rx, float ry)
    {
        float dx = (u - cx) / rx, dy = (v - cy) / ry;
        return dx * dx + dy * dy <= 1f;
    }

    /// <summary>A ring with four inward ticks (checkpoint pad), white with soft edges.</summary>
    private static Texture2D DrawRing(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) / 0.07f);
                float inner = Mathf.Clamp01(1f - Mathf.Abs(r - 0.62f) / 0.025f) * 0.7f;
                bool tick = (Mathf.Abs(u) < 0.035f || Mathf.Abs(v) < 0.035f) && r > 0.66f && r < 0.8f;
                float fill = r < 0.62f ? 0.12f : 0f;
                float a = Mathf.Max(Mathf.Max(ring, inner), Mathf.Max(tick ? 1f : 0f, fill));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private static string WriteTexture(string path, Texture2D tex)
    {
        File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Default;
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.mipmapEnabled = true;
        imp.maxTextureSize = 256;
        imp.SaveAndReimport();
        return $"    {path}: 256 x 256 RGBA, drawn by code (white shape, soft alpha edges), clamp, mipmaps\n";
    }

    private static string TransparentMaterial(string path, string texturePath, Color color)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = mat == null;
        if (created)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Surface", 1f);   // transparent
        mat.SetFloat("_Blend", 0f);     // alpha
        mat.SetFloat("_Cull", 0f);      // both faces
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetShaderPassEnabled("ShadowCaster", false);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return $"    {path}: {(created ? "created" : "updated")}, URP Unlit, transparent alpha blend, two-sided, no shadows, base map {Path.GetFileName(texturePath)}, colour {color}\n";
    }

    /// <summary>Neutral grey "lab" reflections (light ceiling, mid walls, dark floor) instead of the kit's space cubemap.</summary>
    private static string LabReflection()
    {
        const int n = 32;
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(LabReflectionPath);
        bool created = cube == null;
        if (created) cube = new Cubemap(n, TextureFormat.RGBA32, false);
        var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
        var top = new Color(0.62f, 0.66f, 0.72f);
        var mid = new Color(0.34f, 0.37f, 0.41f);
        var bottom = new Color(0.12f, 0.12f, 0.13f);
        foreach (var f in faces)
        {
            var cols = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Color c;
                    if (f == CubemapFace.PositiveY) c = top;
                    else if (f == CubemapFace.NegativeY) c = bottom;
                    else
                    {
                        float h = 1f - (y + 0.5f) / n; // cubemap side faces run top to bottom
                        c = h > 0.5f ? Color.Lerp(mid, top, (h - 0.5f) * 2f) : Color.Lerp(bottom, mid, h * 2f);
                        if ((x / 4 + y / 8) % 2 == 0 && h > 0.55f) c *= 1.15f; // faint panel lights
                    }
                    cols[y * n + x] = c;
                }
            cube.SetPixels(cols, f);
        }
        cube.Apply();
        if (created) AssetDatabase.CreateAsset(cube, LabReflectionPath);
        EditorUtility.SetDirty(cube);
        AssetDatabase.SaveAssets();
        return $"    {LabReflectionPath}: {(created ? "created" : "updated")}, 32 px cubemap, grey gradient (light top, mid sides with faint panel bands, dark bottom)\n";
    }

    // ============================================================================ placement helpers

    /// <summary>A floating red skull (fall hazard marker): quad with the HazardSkull material and a HazardMarker.</summary>
    public static GameObject Skull(Transform parent, string name, Vector3 position, float size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.localScale = new Vector3(size, size, 1f);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SkullMaterialPath);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        var m = go.AddComponent<HazardMarker>();
        var so = new SerializedObject(m);
        so.FindProperty("target").objectReferenceValue = r;
        so.ApplyModifiedPropertiesWithoutUndo();
        return go;
    }

    /// <summary>
    /// A room checkpoint: trigger box over the room (with kinematic Rigidbody), a spawn point at the entrance facing
    /// north, and a floor ring marker there. Encounters = the room's own encounters (reset on respawn).
    /// </summary>
    public static RoomCheckpoint Checkpoint(Transform parent, int order, string roomName, Vector3 center, Vector3 size,
                                            Vector3 spawn, EncounterController[] encounters)
    {
        var go = new GameObject($"Checkpoint_{order:00}_{roomName.Replace(' ', '_')}");
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        var sp = new GameObject("SpawnPoint").transform;
        sp.SetParent(go.transform, false);
        sp.SetPositionAndRotation(spawn, Quaternion.identity);

        var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ring.name = "Marker";
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(go.transform, false);
        ring.transform.SetPositionAndRotation(new Vector3(spawn.x, spawn.y - 0.03f, spawn.z), Quaternion.Euler(90f, 0f, 0f));
        ring.transform.localScale = new Vector3(2.6f, 2.6f, 1f);
        var rr = ring.GetComponent<MeshRenderer>();
        rr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(RingMaterialPath);
        rr.shadowCastingMode = ShadowCastingMode.Off;
        rr.receiveShadows = false;

        var cp = go.AddComponent<RoomCheckpoint>();
        var so = new SerializedObject(cp);
        so.FindProperty("order").intValue = order;
        so.FindProperty("roomName").stringValue = roomName;
        so.FindProperty("spawnPoint").objectReferenceValue = sp;
        so.FindProperty("marker").objectReferenceValue = rr;
        var enc = so.FindProperty("encounters");
        enc.arraySize = encounters.Length;
        for (int i = 0; i < encounters.Length; i++) enc.GetArrayElementAtIndex(i).objectReferenceValue = encounters[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        return cp;
    }

    // ============================================================================ open scene: lives system

    /// <summary>
    /// GameFlow gets PlayerLives (3) and CheckpointManager; GameStateManager is wired to them and to a new
    /// RespawnScreen canvas; the HUD gets a lives row under the health bar and a checkpoint notice. Idempotent.
    /// </summary>
    public static string InstallLives()
    {
        var sb = new StringBuilder("  LivesCheckpointSetup.InstallLives\n");
        var game = Object.FindAnyObjectByType<GameStateManager>();
        if (game == null) return sb.AppendLine("    no GameStateManager: skipped").ToString();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));

        var lives = game.GetComponent<PlayerLives>();
        if (lives == null) lives = Undo.AddComponent<PlayerLives>(game.gameObject);
        var checkpoints = game.GetComponent<CheckpointManager>();
        if (checkpoints == null) checkpoints = Undo.AddComponent<CheckpointManager>(game.gameObject);
        var cso = new SerializedObject(checkpoints);
        cso.FindProperty("player").objectReferenceValue = Object.FindAnyObjectByType<PlayerController>();
        cso.FindProperty("cameraRig").objectReferenceValue = Object.FindAnyObjectByType<ThirdPersonCamera>();
        cso.ApplyModifiedPropertiesWithoutUndo();
        int wired = 0;
        foreach (var cp in Object.FindObjectsByType<RoomCheckpoint>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(cp);
            so.FindProperty("manager").objectReferenceValue = checkpoints;
            so.ApplyModifiedPropertiesWithoutUndo();
            wired++;
        }
        sb.AppendLine($"    {game.name}: PlayerLives (startingLives {lives.StartingLives}), CheckpointManager (respawn invulnerability 1.5 s); RoomCheckpoint.manager wired on {wired} room(s)");

        // Respawn fade screen: its own overlay canvas between the touch controls (100) and the escape white-out (150).
        var respawn = Object.FindAnyObjectByType<RespawnScreen>(FindObjectsInactive.Include);
        if (respawn == null)
        {
            var root = new GameObject("RespawnScreen", typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(root, "Respawn screen");
            root.layer = LayerMask.NameToLayer("UI");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 140;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            var group = root.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;
            var black = UI("Black", root.transform);
            Stretch(black);
            var img = black.gameObject.AddComponent<Image>();
            img.color = new Color(0.01f, 0.012f, 0.016f, 1f);
            var title = Text("Title", root.transform, font, "LIFE LOST", 64f, FontStyles.Bold, new Color(1f, 0.42f, 0.36f), new Vector2(0f, 40f), new Vector2(1200f, 90f));
            title.characterSpacing = 8f;
            var sub = Text("Subtitle", root.transform, font, "2 lives left", 36f, FontStyles.Normal, new Color(0.88f, 0.92f, 1f), new Vector2(0f, -40f), new Vector2(1200f, 60f));
            respawn = root.AddComponent<RespawnScreen>();
            var rso = new SerializedObject(respawn);
            rso.FindProperty("group").objectReferenceValue = group;
            rso.FindProperty("title").objectReferenceValue = title;
            rso.FindProperty("subtitle").objectReferenceValue = sub;
            rso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("    RespawnScreen (new root canvas, overlay sort 140): black full-screen Image, Title 'LIFE LOST' (TMP 64 bold, red), Subtitle lives left (TMP 36); CanvasGroup alpha 0");
        }

        var gso = new SerializedObject(game);
        gso.FindProperty("lives").objectReferenceValue = lives;
        gso.FindProperty("checkpoints").objectReferenceValue = checkpoints;
        gso.FindProperty("respawnScreen").objectReferenceValue = respawn;
        gso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("    GameStateManager: lives, checkpoints, respawnScreen assigned (respawn delay 1.3 s, fade out 0.4, hold 0.5, fade in 0.5)");

        // HUD: lives row under the health bar, checkpoint notice under that.
        var hud = GameObject.Find("HUD");
        var bar = hud != null ? hud.transform.Find("PlayerHealthBar") as RectTransform : null;
        if (hud != null && hud.transform.Find("Lives") == null)
        {
            var row = UI("Lives", hud.transform);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(1f, 1f);
            float y = bar != null ? bar.anchoredPosition.y - bar.sizeDelta.y - 12f : -90f;
            row.anchoredPosition = new Vector2(bar != null ? bar.anchoredPosition.x : -40f, y);
            row.sizeDelta = new Vector2(380f, 40f);
            var group = row.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            var back = UI("Backing", row);
            Stretch(back);
            var bimg = back.gameObject.AddComponent<Image>();
            bimg.color = new Color(0.02f, 0.05f, 0.09f, 0.55f);
            bimg.raycastTarget = false;
            var label = Text("Label", row, font, "LIVES", 26f, FontStyles.Bold, new Color(0.75f, 0.85f, 0.95f), Vector2.zero, Vector2.zero);
            var lrt = label.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f); lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(14f, 0f); lrt.sizeDelta = new Vector2(110f, 0f);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.characterSpacing = 4f;
            var knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var icons = new Image[5];
            for (int i = 0; i < icons.Length; i++)
            {
                var ic = UI("Life_" + (i + 1), row);
                ic.anchorMin = ic.anchorMax = ic.pivot = new Vector2(0f, 0.5f);
                ic.anchoredPosition = new Vector2(128f + i * 34f, 0f);
                ic.sizeDelta = new Vector2(24f, 24f);
                icons[i] = ic.gameObject.AddComponent<Image>();
                icons[i].sprite = knob;
                icons[i].color = new Color(0.35f, 1f, 0.8f);
                icons[i].raycastTarget = false;
            }
            var count = Text("Count", row, font, "x3", 28f, FontStyles.Bold, Color.white, Vector2.zero, Vector2.zero);
            var crt = count.rectTransform;
            crt.anchorMin = new Vector2(1f, 0f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = new Vector2(-14f, 0f); crt.sizeDelta = new Vector2(70f, 0f);
            count.alignment = TextAlignmentOptions.MidlineRight;
            var display = row.gameObject.AddComponent<LivesDisplay>();
            var dso = new SerializedObject(display);
            dso.FindProperty("lives").objectReferenceValue = lives;
            dso.FindProperty("group").objectReferenceValue = group;
            var arr = dso.FindProperty("icons");
            arr.arraySize = icons.Length;
            for (int i = 0; i < icons.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = icons[i];
            dso.FindProperty("countText").objectReferenceValue = count;
            dso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"    HUD/Lives (new): top-right, position ({row.anchoredPosition.x},{row.anchoredPosition.y}), 380 x 40 (under PlayerHealthBar); Backing image; Label 'LIVES' (TMP 26 bold); " +
                          "Life_1..Life_5 icons (built-in Knob sprite, 24 px, 34 px apart; only as many shown as starting lives); Count 'x3' (TMP 28 bold); LivesDisplay");

            var notice = UI("CheckpointNotice", hud.transform);
            notice.anchorMin = notice.anchorMax = notice.pivot = new Vector2(1f, 1f);
            notice.anchoredPosition = new Vector2(row.anchoredPosition.x, y - 52f);
            notice.sizeDelta = new Vector2(380f, 36f);
            var ngroup = notice.gameObject.AddComponent<CanvasGroup>();
            ngroup.alpha = 0f;
            ngroup.interactable = ngroup.blocksRaycasts = false;
            var ntext = Text("Label", notice, font, "CHECKPOINT  ·  ZONE 2", 26f, FontStyles.Bold, new Color(0.35f, 1f, 0.8f), Vector2.zero, Vector2.zero);
            Stretch(ntext.rectTransform);
            ntext.alignment = TextAlignmentOptions.MidlineRight;
            ntext.characterSpacing = 3f;
            var cn = notice.gameObject.AddComponent<CheckpointNotice>();
            var nso = new SerializedObject(cn);
            nso.FindProperty("checkpoints").objectReferenceValue = checkpoints;
            nso.FindProperty("group").objectReferenceValue = ngroup;
            nso.FindProperty("label").objectReferenceValue = ntext;
            nso.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"    HUD/CheckpointNotice (new): top-right, position ({notice.anchoredPosition.x},{notice.anchoredPosition.y}), 380 x 36; Label TMP 26 bold cyan-green, right-aligned; CheckpointNotice (2.2 s, skips the first room)");
        }
        return sb.ToString();
    }

    /// <summary>GameMenus prefab: Game Over title 'GAME OVER', Retry button labelled 'Restart Level', GameOverScreen.titleText wired.</summary>
    public static string UpdateGameOverPrefab()
    {
        var sb = new StringBuilder("  LivesCheckpointSetup.UpdateGameOverPrefab\n");
        const string path = "Assets/Prefabs/UI/GameMenus.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        var screen = root.GetComponent<GameOverScreen>();
        var panel = root.transform.Find("GameOverPanel");
        TMP_Text title = null, retryLabel = null;
        foreach (var t in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.name == "Title") title = t;
            if (t.name == "Label" && t.transform.parent != null && t.transform.parent.name == "RetryButton") retryLabel = t;
        }
        if (title != null) { sb.AppendLine($"    GameOverPanel Title '{title.text}' -> 'GAME OVER'"); title.text = "GAME OVER"; }
        if (retryLabel != null) { sb.AppendLine($"    GameOverPanel RetryButton label '{retryLabel.text}' -> 'Restart Level'"); retryLabel.text = "Restart Level"; }
        var so = new SerializedObject(screen);
        so.FindProperty("titleText").objectReferenceValue = title;
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("    GameOverScreen.titleText -> GameOverPanel Title (set at runtime: GAME OVER with lives, DEFEATED without)");
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        return sb.ToString();
    }

    // ============================================================================ UI helpers

    private static RectTransform UI(string name, Transform parent)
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

    private static TextMeshProUGUI Text(string name, Transform parent, TMP_FontAsset font, string text, float size, FontStyles style,
                                        Color color, Vector2 position, Vector2 sizeDelta)
    {
        var rt = UI(name, parent);
        rt.anchoredPosition = position;
        rt.sizeDelta = sizeDelta;
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }
}
