using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds Chapter 02's playable part, "ForestChase": the motorcycle chase after the forest's cave
/// (2026-12-15). Everything is generated, so the level is reproducible:
///   1. Prefabs (Assets/Prefabs/Chase): the Colossus (Quaternius Mike mech, CC0, scaled to twice the robot's height,
///      red eye glow, Run / Punch animator), fallen logs (full width and half width), a boulder, the chase walker
///      (EnemyWalker variant: no contact DamageSource, a ChaseHazard instead), the chase bat (EnemyBat model and wing
///      animation with ChaseBat flight), leaf-card bushes, rock scenery without colliders, and the ravine warning skull.
///   2. The scene: a copy of Demo (game flow, HUD, menus, input, EventSystem) with the platformer player, level and lives
///      removed; the motorcycle rig (CC0 Poly Pizza motorcycle, recoloured; the robot from the player model seated with
///      RiderRig IK; BikeController / BikeJump / BikeVisual / BikeHoverTrails / BikeAudio; PlayerHealth); BikeCamera on
///      the Main Camera; ChaseTrack; the Colossus; ChaseDirector + ChaseTutorial; ChaseHUD on the HUD; the forest's HDRI
///      sky, sun and fog; the Chapter 02 story intro (StoryIntro + StoryIntroDirector).
/// Menu Platformer3D/Chase. Hand edits in ForestChase.unity are lost on rebuild (the old scene is backed up).
/// </summary>
public static class ForestChaseBuilder
{
    public const string ScenePath = "Assets/Scenes/ForestChase.unity";
    public const string SceneName = "ForestChase";
    private const string DemoPath = "Assets/Scenes/Demo.unity";
    private const string ForestPath = "Assets/Scenes/ForestEscape.unity";
    private const string Folder = "Assets/Level/Chase";
    private const string PrefabFolder = "Assets/Prefabs/Chase";
    private const string MeshAssetPath = Folder + "/ChaseMeshes.asset";
    private const string ForestTex = "Assets/Level/Forest/Textures/";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string MT = "Assets/Mountain Terrain rocks and tree/Prefab/";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee"; // LiberationSans SDF

    public static readonly Chapter01IntroBuilder.StoryPart Chapter02 =
        new Chapter01IntroBuilder.StoryPart("chapter02_awakening", "StorySequences/Chapter02_Awakening", ScenePath, false, "Chapter 02 (the awakening)");

    // Prefab paths
    public const string ColossusPath = PrefabFolder + "/Colossus.prefab";
    private const string LogFullPath = PrefabFolder + "/ChaseLogFull.prefab";
    private const string LogHalfPath = PrefabFolder + "/ChaseLogHalf.prefab";
    private const string RockPath = PrefabFolder + "/ChaseRock.prefab";
    private const string WalkerPath = PrefabFolder + "/ChaseWalker.prefab";
    private const string BatPath = PrefabFolder + "/ChaseBat.prefab";
    private const string GapSkullPath = PrefabFolder + "/ChaseGapSkull.prefab";
    private const string TurretPath = PrefabFolder + "/ChaseTurret.prefab";
    private const string ShellPath = PrefabFolder + "/ChaseShell.prefab";
    private const string CheckpointGatePath = PrefabFolder + "/ChaseCheckpointGate.prefab";
    private const string BlasterModelPath = "Assets/Weapons/Prefabs/Blaster.prefab";

    /// <summary>Bike anchors in the bike root's space (forward +Z), measured on the scaled model.</summary>
    public static readonly Vector3 GripLeft = new Vector3(-0.30f, 1.08f, 0.45f), GripRight = new Vector3(0.30f, 1.08f, 0.45f);
    public static readonly Vector3 PegLeft = new Vector3(-0.26f, 0.32f, 0.05f), PegRight = new Vector3(0.26f, 0.32f, 0.05f);
    public const float SeatHeight = 0.90f, SeatZ = -0.38f, BikeScale = 2.4f;

    /// <summary>
    /// The hand-over framing (ChaseDirector's hero camera, relative to the bike) and the giant's starting distance.
    /// The comic's last panel (Chapter02PanelShots ch02_12_hero) is rendered from exactly these, so it dissolves into
    /// the live view. Change them here, rebuild the scene and re-render that panel.
    /// </summary>
    public static Vector3 HeroCameraOffset = new Vector3(4.2f, 1.0f, 5.6f);
    public static Vector3 HeroLookAt = new Vector3(-0.9f, 1.8f, -3.5f);
    public static float HeroFieldOfView = 40f;
    public static float PursuerStartDistance = 4.5f;

    private static StringBuilder report;

    [MenuItem("Platformer3D/Chase/1. Build Chase Prefabs (colossus, hazards, walker, bat, bushes)")]
    public static void PrefabsMenu() => Debug.Log(BuildPrefabs());

    [MenuItem("Platformer3D/Chase/2. Build Chase Scene (backs up and replaces ForestChase)")]
    public static void SceneMenu() => Debug.Log(BuildScene());

    [MenuItem("Platformer3D/Chase/3. Link ForestEscape -> ForestChase (the cave ending continues)")]
    public static void LinkMenu() => Debug.Log(LinkForestToChase());

    [MenuItem("Platformer3D/Chase/4. Checkpoint Gates (prefab + wire into ForestChase, no rebuild)")]
    public static void CheckpointMenu() => Debug.Log(InstallCheckpointGates());

    private const string RampPath = PrefabFolder + "/ChaseFinaleRamp.prefab";

    [MenuItem("Platformer3D/Chase/5. Ending (ramp + ChaseFinale into ForestChase, no rebuild)")]
    public static void FinaleMenu() => Debug.Log(InstallFinale());

    /// <summary>Adds the ending to the existing ForestChase scene (2026-12-23). A full rebuild (step 2) does the same.</summary>
    public static string InstallFinale()
    {
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return "ForestChaseBuilder.InstallFinale: STOP: the open scene has unsaved changes.";
        report = new StringBuilder("ForestChaseBuilder.InstallFinale\n");
        var scene = active.path == ScenePath ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var director = Object.FindAnyObjectByType<ChaseDirector>(FindObjectsInactive.Include);
        if (director == null) return report.AppendLine("  STOP: no ChaseDirector in ForestChase").ToString();
        AddFinale(director);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        report.AppendLine($"  saved={saved}");
        return report.ToString();
    }

    private static Material Blended(string name, Color color, Texture2D texture) => Mat(name, "Universal Render Pipeline/Particles/Unlit", m =>
    {
        m.SetColor("_BaseColor", color);
        m.SetTexture("_BaseMap", texture);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
    });

    /// <summary>The ramp before the ravine: a steel deck on trestles, light strips along its edges and arrows up the middle.</summary>
    private static void FinaleRampPrefab()
    {
        const float length = 16f, height = 3f, width = 7f; // = ChaseFinale.rampLength / rampHeight
        var frame = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/CheckpointGate_Frame.mat");
        var glow = Mat("FinaleRamp_Light", "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", new Color(2.6f, 1.1f, 0.2f)));
        var deckMat = Lit("FinaleRamp_Deck", new Color(0.3f, 0.31f, 0.33f), 0.35f, 0.35f);
        var root = new GameObject("ChaseFinaleRamp");
        var deck = new GameObject("Deck").transform; // its +Z runs up the slope, y 0 = the riding surface
        deck.SetParent(root.transform, false);
        deck.localRotation = Quaternion.Euler(-Mathf.Atan2(height, length) * Mathf.Rad2Deg, 0f, 0f);
        float slope = Mathf.Sqrt(length * length + height * height);
        GateBox(deck, "Plate", new Vector3(0f, -0.1f, slope * 0.5f), new Vector3(width, 0.2f, slope), deckMat);
        foreach (float side in new[] { -1f, 1f })
        {
            GateBox(deck, "Rail", new Vector3(side * width * 0.5f, 0f, slope * 0.5f), new Vector3(0.25f, 0.5f, slope), frame);
            GateBox(deck, "Strip", new Vector3(side * (width * 0.5f - 0.18f), 0.27f, slope * 0.5f), new Vector3(0.12f, 0.06f, slope - 0.4f), glow);
        }
        for (int i = 0; i < 4; i++)
            foreach (float side in new[] { -1f, 1f })
            {
                var bar = GateBox(deck, "Arrow", new Vector3(side * 0.62f, 0.015f, 3.2f + i * 3.4f), new Vector3(0.28f, 0.03f, 1.8f), glow);
                bar.transform.localRotation = Quaternion.Euler(0f, -side * 45f, 0f);
            }
        for (int i = 1; i <= 4; i++)
        {
            float z = i * 4f - 0.35f, top = height * z / length - 0.15f;
            foreach (float side in new[] { -1f, 1f })
                GateBox(root.transform, "Leg", new Vector3(side * (width * 0.5f - 0.2f), top * 0.5f, z), new Vector3(0.3f, top, 0.3f), frame);
            GateBox(root.transform, "Beam", new Vector3(0f, top - 0.15f, z), new Vector3(width - 0.4f, 0.24f, 0.3f), frame);
        }
        PrefabUtility.SaveAsPrefabAsset(root, RampPath);
        Object.DestroyImmediate(root);
        report.AppendLine($"  {RampPath}: ramp {length} m long, {height} m high, {width} m wide (FinaleRamp_Deck steel, CheckpointGate_Frame rails, legs and beams, FinaleRamp_Light unlit HDR orange edge strips and arrows); no colliders (the cutscene drives the bike)");
    }

    /// <summary>Puts the ending (<see cref="ChaseFinale"/>) on ChaseSystems and wires it.</summary>
    private static void AddFinale(ChaseDirector director)
    {
        FinaleRampPrefab();
        var puff = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/Textures/Others/Smoke.png");
        var smoke = Blended("Finale_Smoke", Color.white, puff);
        var skid = Blended("Finale_Skid", Color.white, null);
        AssetDatabase.SaveAssets();
        if (!director.TryGetComponent(out ChaseFinale finale)) finale = director.gameObject.AddComponent<ChaseFinale>();
        var bike = Object.FindAnyObjectByType<BikeController>(FindObjectsInactive.Include);
        var so = new SerializedObject(finale);
        void Set(string field, Object value)
        {
            so.FindProperty(field).objectReferenceValue = value;
            report.AppendLine($"  ChaseSystems/ChaseFinale.{field} = {(value != null ? value.name : "(NOT FOUND)")}");
        }
        Set("bike", bike);
        Set("bikeVisual", bike.GetComponent<BikeVisual>());
        Set("rider", bike.GetComponentInChildren<RiderRig>(true));
        Set("bikeCamera", Object.FindAnyObjectByType<BikeCamera>(FindObjectsInactive.Include));
        Set("pursuer", Object.FindAnyObjectByType<PursuerController>(FindObjectsInactive.Include));
        Set("track", Object.FindAnyObjectByType<ChaseTrack>(FindObjectsInactive.Include));
        Set("game", Object.FindAnyObjectByType<GameStateManager>(FindObjectsInactive.Include));
        Set("rampPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(RampPath));
        Set("cliffMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/RockFace.mat"));
        Set("fireMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Particle.mat"));
        Set("smokeMaterial", smoke);
        Set("skidMaterial", skid);
        Set("trailMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Trail.mat"));
        Set("roarClip", Clip("chase_mech_roar"));
        Set("wallHitClip", Clip("chase_mech_grab"));
        Set("blastClip", Clip("chase_finale_blast"));
        Set("skidClip", Clip("chase_finale_skid"));
        var hide = so.FindProperty("hideCanvases");
        hide.arraySize = 0;
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (!c.isRootCanvas || (c.name != "HUD" && c.name != "MobileControls")) continue;
            hide.arraySize++;
            hide.GetArrayElementAtIndex(hide.arraySize - 1).objectReferenceValue = c;
            report.AppendLine($"  ChaseSystems/ChaseFinale.hideCanvases += {c.name}");
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        var dso = new SerializedObject(director);
        dso.FindProperty("finale").objectReferenceValue = finale;
        dso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  ChaseSystems/ChaseDirector.finale = ChaseFinale (ravine at 4900 m = 3:00 into a clean ride, 46 m wide, 26 m deep; road clear from 4700 m, cutscene from 4790 m)");
    }

    /// <summary>
    /// Adds the checkpoint gates to the existing ForestChase scene without rebuilding it (2026-12-15): builds the gate
    /// prefab and sets ChaseDirector.checkpointGatePrefab. A full rebuild (step 2) does the same.
    /// </summary>
    public static string InstallCheckpointGates()
    {
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return "ForestChaseBuilder.InstallCheckpointGates: STOP: the open scene has unsaved changes.";
        report = new StringBuilder("ForestChaseBuilder.InstallCheckpointGates\n");
        CheckpointGatePrefab();
        AssetDatabase.SaveAssets();
        var scene = active.path == ScenePath ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var director = Object.FindAnyObjectByType<ChaseDirector>(FindObjectsInactive.Include);
        if (director == null) return report.AppendLine("  STOP: no ChaseDirector in ForestChase").ToString();
        var so = new SerializedObject(director);
        so.FindProperty("checkpointGatePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CheckpointGatePath);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        report.AppendLine($"  {ScenePath}: ChaseSystems/ChaseDirector.checkpointGatePrefab -> {CheckpointGatePath} " +
                          $"(checkpointsAt 1100 / 1900 / 2800 m and checkpointClearRoad 130 m are the script defaults); saved={saved}");
        return report.ToString();
    }

    // =================================================================================================
    // Materials
    // =================================================================================================

    private static Material Mat(string name, string shader, System.Action<Material> setup)
    {
        string path = $"{Folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)) { name = name }; AssetDatabase.CreateAsset(m, path); }
        else if (m.shader.name != shader) m.shader = Shader.Find(shader);
        setup(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Texture2D Tex(string slug, string map)
    {
        foreach (var ext in new[] { "jpg", "png" })
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ForestTex}{slug}/{slug}_{map}_2k.{ext}");
            if (t != null) return t;
        }
        return null;
    }

    private static Material Ground(string name, string slug, Color tint, float smooth) => Mat(name, "Universal Render Pipeline/Lit", m =>
    {
        m.SetTexture("_BaseMap", Tex(slug, "diffuse"));
        m.SetColor("_BaseColor", tint);
        var n = Tex(slug, "nor_gl");
        m.SetTexture("_BumpMap", n);
        if (n != null) m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
    });

    private static Material Lit(string name, Color color, float metallic, float smooth, Color emission = default) => Mat(name, "Universal Render Pipeline/Lit", m =>
    {
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        else m.DisableKeyword("_EMISSION");
        m.enableInstancing = true;
    });

    /// <summary>Motorcycle colours: working (the robot's red with dark metal, a bright headlight) or broken (the same red faded and dusty, dead lamp).</summary>
    public static Material[] BikeMaterials(bool broken)
    {
        EnsureFolder("Assets/Level", "Chase");
        if (broken)
            return new[]
            {
                // The same red as the working bike, faded and dusty (the comic's revived bike becomes the chase bike).
                Lit("BikeBroken_Frame", new Color(0.36f, 0.13f, 0.1f), 0.25f, 0.08f),
                Lit("BikeBroken_Dark", new Color(0.12f, 0.11f, 0.1f), 0.25f, 0.08f),
                Lit("BikeBroken_Lamp", new Color(0.3f, 0.28f, 0.22f), 0.1f, 0.25f),
            };
        return new[]
        {
            Lit("Bike_Frame", new Color(0.62f, 0.06f, 0.08f), 0.55f, 0.62f),
            Lit("Bike_Dark", new Color(0.07f, 0.07f, 0.08f), 0.6f, 0.45f),
            Lit("Bike_Lamp", new Color(1f, 0.92f, 0.7f), 0f, 0.8f, new Color(3.2f, 2.8f, 1.9f)),
        };
    }

    /// <summary>Applies working / broken colours to a motorcycle model (FBX materials LightPurple, DarkPurple, Yellow).</summary>
    public static void PaintBike(GameObject model, bool broken)
    {
        var mats = BikeMaterials(broken);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var list = r.sharedMaterials;
            for (int i = 0; i < list.Length; i++)
            {
                string n = list[i] != null ? list[i].name : "";
                list[i] = n.Contains("Light") ? mats[0] : n.Contains("Yellow") ? mats[2] : mats[1];
            }
            r.sharedMaterials = list;
        }
    }

    public static Material MechMaterial() => Mat("Colossus", "Universal Render Pipeline/Lit", m =>
    {
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Mechs/Textures/Mike_Texture.png"));
        m.SetColor("_BaseColor", new Color(0.86f, 0.88f, 0.92f));
        m.SetFloat("_Metallic", 0.35f);
        m.SetFloat("_Smoothness", 0.28f);
    });

    // =================================================================================================
    // Prefabs
    // =================================================================================================

    public static string BuildPrefabs()
    {
        report = new StringBuilder("ForestChaseBuilder.BuildPrefabs\n");
        EnsureFolder("Assets/Level", "Chase");
        EnsureFolder("Assets/Prefabs", "Chase");
        BuildColossus();

        var bark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/LogBark.mat");
        var logEnd = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/LogEnd.mat");
        // Generated meshes live in one asset; a rebuild updates them in place (same IDs, so references stay valid).
        var fullMesh = PersistMesh(LogMesh("ChaseLogFull", 12f, 0.36f, 11));
        var halfMesh = PersistMesh(LogMesh("ChaseLogHalf", 5.6f, 0.34f, 12));
        var bushes = new[] { PersistMesh(BushMesh(401)), PersistMesh(BushMesh(402)), PersistMesh(BushMesh(403)) };

        HazardLog(LogFullPath, "ChaseLogFull", fullMesh, 12f, bark, logEnd, 20f, 0.5f);
        HazardLog(LogHalfPath, "ChaseLogHalf", halfMesh, 5.6f, bark, logEnd, 18f, 0.55f);
        HazardRock();
        ChaseWalker();
        ChaseBatPrefab();
        GapSkull();
        CheckpointGatePrefab();
        ChaseShellPrefab();   // before the turret, which references it
        ChaseTurretPrefab();
        var leaves = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/ForestTreeLeaves.mat");
        for (int i = 0; i < bushes.Length; i++)
        {
            var go = new GameObject($"ChaseBush_{i}");
            go.AddComponent<MeshFilter>().sharedMesh = bushes[i];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = leaves;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabFolder}/ChaseBush_{i}.prefab");
            Object.DestroyImmediate(go);
        }
        for (int i = 1; i <= 4; i++)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{MT}rock_set_0{i}.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            go.name = $"ChaseSceneryRock_{i}";
            PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabFolder}/ChaseSceneryRock_{i}.prefab");
            Object.DestroyImmediate(go);
        }
        report.AppendLine($"  bushes: {PrefabFolder}/ChaseBush_0..2 (26 leaf cards each, ForestTreeLeaves, no shadows); scenery rocks ChaseSceneryRock_1..4 (Jermesa rock_set_01..04 variants, colliders removed)");
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static void BuildColossus()
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Mechs/Mike.fbx");
        var root = new GameObject("Colossus");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
        model.name = "Model";
        var mat = MechMaterial();
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { r.sharedMaterial = mat; r.updateWhenOffscreen = true; }
        // Twice the robot (1.75 m): measured standing in the Idle pose.
        var clips = MechClips();
        clips["Idle"].SampleAnimation(model, 0.2f);
        var rs = model.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float scale = 3.5f / b.size.y;
        model.transform.localScale = Vector3.one * scale;
        if (!model.TryGetComponent<Animator>(out var anim)) anim = model.AddComponent<Animator>();
        anim.runtimeAnimatorController = ColossusController(clips);
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        // Red eye glow on the head: two emissive lenses in front of the eye sockets and a red point light.
        Transform head = null;
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == "Head") head = t;
        var eyeMat = Mat("ColossusEye", "Universal Render Pipeline/Unlit", m => m.SetColor("_BaseColor", new Color(4f, 0.35f, 0.25f)));
        Physics.SyncTransforms();
        rs = model.GetComponentsInChildren<Renderer>();
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        Vector3 headPos = head != null ? head.position : new Vector3(0f, b.max.y - 0.4f, 0f);
        var eyes = new GameObject("Eyes").transform;
        eyes.SetParent(head != null ? head : model.transform, true);
        eyes.position = headPos;
        foreach (float side in new[] { -1f, 1f })
        {
            var e = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(e.GetComponent<Collider>());
            e.name = side < 0 ? "EyeL" : "EyeR";
            e.transform.SetParent(eyes, true);
            e.transform.position = headPos + new Vector3(side * 0.17f, 0.06f, 0.3f);
            e.transform.localScale = Vector3.one * (0.13f / Mathf.Max(0.001f, e.transform.lossyScale.x / e.transform.localScale.x));
            var er = e.GetComponent<MeshRenderer>();
            er.sharedMaterial = eyeMat;
            er.shadowCastingMode = ShadowCastingMode.Off;
        }
        var lightGo = new GameObject("EyeLight");
        lightGo.transform.SetParent(eyes, false);
        lightGo.transform.position = headPos + new Vector3(0f, 0.05f, 0.45f);
        var l = lightGo.AddComponent<Light>();
        // A small red glow on the face only (a wider light washed the whole body red).
        l.type = LightType.Point; l.color = new Color(1f, 0.15f, 0.08f); l.intensity = 2f; l.range = 2.2f; l.shadows = LightShadows.None;

        var audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false; audio.spatialBlend = 0.4f; audio.minDistance = 6f; audio.maxDistance = 60f; audio.rolloffMode = AudioRolloffMode.Linear; audio.dopplerLevel = 0f;
        var p = root.AddComponent<PursuerController>();
        var so = new SerializedObject(p);
        so.FindProperty("animator").objectReferenceValue = anim;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        SetCue(so, "stomp", 0.75f, "chase_mech_stomp_01", "chase_mech_stomp_02");
        SetCue(so, "roar", 0.8f, "chase_mech_roar");
        so.FindProperty("grabSound").objectReferenceValue = Clip("chase_mech_grab");
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, ColossusPath);
        Object.DestroyImmediate(root);
        report.AppendLine($"  {ColossusPath}: Quaternius Mike mech (CC0) x{scale:F3} = 3.5 m (twice the robot), material Colossus.mat (Mike_Texture), Animator Colossus.controller (Run default; Punch, Idle, Walk, Death), " +
                          "red eye lenses (ColossusEye.mat, unlit HDR) + red point light on the Head bone (intensity 2, range 2.2: the face only); AudioSource; PursuerController (stomp chase_mech_stomp_01/02, roar, grab)");
    }

    public static Dictionary<string, AnimationClip> MechClips()
    {
        var d = new Dictionary<string, AnimationClip>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Mechs/Mike.fbx"))
            if (o is AnimationClip c && !c.name.StartsWith("__")) d[c.name] = c;
        return d;
    }

    private static AnimatorController ColossusController(Dictionary<string, AnimationClip> clips)
    {
        EnsureFolder("Assets/Animations", "Colossus");
        const string path = "Assets/Animations/Colossus/Colossus.controller";
        // A rebuild clears and refills the existing controller (same asset, so references stay valid).
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        var sm = ctrl.layers[0].stateMachine;
        foreach (var child in sm.states) sm.RemoveState(child.state);
        AnimatorState run = null;
        foreach (var n in new[] { "Run", "Punch", "Idle", "Walk", "Death" })
        {
            if (!clips.TryGetValue(n, out var clip)) continue;
            var st = sm.AddState(n);
            st.motion = clip;
            if (n == "Run") run = st;
        }
        if (run != null) sm.defaultState = run;
        return ctrl;
    }

    private static void HazardLog(string path, string name, Mesh mesh, float length, Material bark, Material end, float damage, float slowdown)
    {
        var go = new GameObject(name);
        var vis = new GameObject("Log");
        vis.transform.SetParent(go.transform, false);
        vis.transform.localPosition = new Vector3(0f, 0.34f, 0f);
        vis.AddComponent<MeshFilter>().sharedMesh = mesh;
        vis.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, end };
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.38f, 0f);
        box.size = new Vector3(0.8f, 0.76f, length);
        var h = go.AddComponent<ChaseHazard>();
        SetHazard(h, ChaseHazard.Kind.Log, damage, slowdown);
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {path}: bark log {length} m (along local Z; spawned turned across the road), top 0.7 m, trigger box, ChaseHazard Log {damage} dmg, slowdown {slowdown}");
    }

    private static void HazardRock()
    {
        var go = new GameObject("ChaseRock");
        var rock = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MT + "rock_set_04.prefab"), go.transform);
        foreach (var c in rock.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        rock.transform.localScale = Vector3.one * 1.05f;
        rock.transform.localPosition = new Vector3(0f, -0.15f, 0f);
        var sphere = go.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.center = new Vector3(0f, 0.65f, 0f);
        sphere.radius = 0.95f;
        SetHazard(go.AddComponent<ChaseHazard>(), ChaseHazard.Kind.Rock, 25f, 0.45f);
        PrefabUtility.SaveAsPrefabAsset(go, RockPath);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {RockPath}: Jermesa rock_set_04 x1.05 (collider removed) + trigger sphere r 0.95, ChaseHazard Rock 25 dmg, slowdown 0.45");
    }

    private static void ChaseWalker()
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/EnemyWalker.prefab"));
        go.name = "ChaseWalker";
        foreach (var d in go.GetComponentsInChildren<DamageSource>(true)) Object.DestroyImmediate(d); // the bike handles contact
        foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);  // no health bar on the road
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.6f, 0.1f);
        box.size = new Vector3(1.3f, 1.2f, 1.3f);
        SetHazard(go.AddComponent<ChaseHazard>(), ChaseHazard.Kind.Walker, 22f, 0.5f);
        var so = new SerializedObject(go.GetComponent<EnemyChaser>());
        so.FindProperty("startDormant").boolValue = false;
        so.FindProperty("detectionRange").floatValue = 38f;
        so.FindProperty("loseRange").floatValue = 60f;
        so.FindProperty("moveSpeed").floatValue = 2.2f;
        so.FindProperty("avoidLedges").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        SetMaxHealth(go, 40f); // two blaster bolts
        SetTarget(go.AddComponent<ChaseTarget>(), 0.75f);
        PrefabUtility.SaveAsPrefabAsset(go, WalkerPath);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {WalkerPath}: EnemyWalker variant: contact DamageSource removed, health bar hidden, trigger box + ChaseHazard Walker 22 dmg (rammed walkers are knocked away and die); " +
                          "EnemyChaser awake, detection 38 m, moveSpeed 2.2 (drifts towards the bike's line), no ledge avoidance; EnemyHealth 40 (two blaster bolts); ChaseTarget aim 0.75 m");
    }

    private static void ChaseBatPrefab()
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/EnemyBat.prefab"));
        go.name = "ChaseBat";
        foreach (var d in go.GetComponentsInChildren<DamageSource>(true)) Object.DestroyImmediate(d);
        foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
        foreach (var mb in go.GetComponents<MonoBehaviour>())
            if (mb is BatAudio) Object.DestroyImmediate(mb);
        foreach (var mb in go.GetComponents<MonoBehaviour>())
            if (mb is EnemyBat) Object.DestroyImmediate(mb);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        go.transform.localScale = Vector3.one * 1.5f;
        var sphere = go.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 0.55f;
        if (!go.TryGetComponent<AudioSource>(out var audio)) audio = go.AddComponent<AudioSource>();
        audio.playOnAwake = false; audio.spatialBlend = 0.7f; audio.minDistance = 4f; audio.maxDistance = 50f;
        SetHazard(go.AddComponent<ChaseHazard>(), ChaseHazard.Kind.Bat, 18f, 0.7f);
        go.AddComponent<Hurtbox>();            // the trigger sphere is also where bolts hit it
        SetMaxHealth(go, 20f);                 // one blaster bolt
        SetTarget(go.AddComponent<ChaseTarget>(), 0f);
        var bat = go.AddComponent<ChaseBat>();
        var so = new SerializedObject(bat);
        so.FindProperty("visual").objectReferenceValue = go.GetComponentInChildren<BatVisual>(true);
        so.FindProperty("audioSource").objectReferenceValue = audio;
        so.FindProperty("screech").objectReferenceValue = Clip("bat_screech_01");
        so.FindProperty("swatSound").objectReferenceValue = Clip("bat_hurt_01");
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(go, BatPath);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {BatPath}: EnemyBat variant x1.5: EnemyBat AI, BatAudio, DamageSource removed, own colliders off; BatVisual kept (wings); trigger sphere r 0.55 + ChaseHazard Bat 18 dmg; " +
                          "ChaseBat (screech bat_screech_01, 0.75 s warning, 1.5 s swoop across the road at 1.25 m, aimed at the bike's line; swatted with bat_hurt_01); " +
                          "Hurtbox on the trigger sphere, EnemyHealth 20 (one blaster bolt), ChaseTarget aim 0 m");
    }

    private static void GapSkull()
    {
        var holder = new GameObject("tmp");
        var skull = LivesCheckpointSetup.Skull(holder.transform, "ChaseGapSkull", new Vector3(0f, 1.6f, 0f), 1.6f);
        var root = new GameObject("ChaseGapSkull");
        skull.transform.SetParent(root.transform, true);
        PrefabUtility.SaveAsPrefabAsset(root, GapSkullPath);
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(holder);
        report.AppendLine($"  {GapSkullPath}: the levels' red hazard skull (1.6 m, 1.6 m up), placed on both road edges 10 m before a ravine");
    }

    /// <summary>
    /// Checkpoint gate over the road (ChaseCheckpointGate, 2026-12-15): dark metal posts well outside the ride area
    /// (x ±8.4, beyond the roadside turrets at ±6.8) reaching below the verge, a crossbar 6.4 m up, cyan light strips
    /// (green once passed), a "CHECKPOINT  1100 M" sign facing the rider and a glowing line across the road.
    /// No colliders: the director decides when a checkpoint counts.
    /// </summary>
    private static void CheckpointGatePrefab()
    {
        var frame = Lit("CheckpointGate_Frame", new Color(0.08f, 0.1f, 0.12f), 0.3f, 0.35f); // painted metal: little sky reflection
        // Unlit HDR colour (like the giant's eyes): URP can drop a Lit material's _EMISSION keyword, an Unlit colour always glows.
        var glow = Mat("CheckpointGate_Light", "Universal Render Pipeline/Unlit", m => { m.SetColor("_BaseColor", new Color(0.7f, 1.7f, 2f)); m.enableInstancing = true; });
        var root = new GameObject("ChaseCheckpointGate");
        const float x = 8.4f, h = 6.4f, below = 1.6f;
        var lights = new List<Renderer>();
        foreach (float side in new[] { -1f, 1f })
        {
            string s = side < 0f ? "Left" : "Right";
            GateBox(root.transform, "Post" + s, new Vector3(side * x, (h - below) * 0.5f, 0f), new Vector3(0.55f, h + below, 0.55f), frame);
            lights.Add(GateBox(root.transform, "Strip" + s, new Vector3(side * (x - 0.34f), h * 0.5f + 0.2f, 0f), new Vector3(0.2f, h - 1.4f, 0.36f), glow));
        }
        GateBox(root.transform, "Crossbar", new Vector3(0f, h, 0f), new Vector3(2f * x + 0.55f, 0.6f, 0.55f), frame);
        lights.Add(GateBox(root.transform, "StripTop", new Vector3(0f, h - 0.4f, 0f), new Vector3(2f * x - 0.8f, 0.2f, 0.36f), glow));
        lights.Add(GateBox(root.transform, "RoadLine", new Vector3(0f, 0.03f, 0f), new Vector3(11.6f, 0.03f, 0.6f), glow));
        GateBox(root.transform, "Sign", new Vector3(0f, h + 1f, 0f), new Vector3(7.2f, 1.4f, 0.35f), frame);

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(root.transform, false);
        var rt = (RectTransform)labelGo.transform;
        rt.localPosition = new Vector3(0f, h + 1f, -0.2f); // the face the approaching rider sees (the bike rides +Z)
        rt.sizeDelta = new Vector2(6.8f, 1.15f);
        var label = labelGo.AddComponent<TextMeshPro>();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));
        if (font != null) label.font = font;
        label.text = "CHECKPOINT";
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 1f;
        label.fontSizeMax = 12f;
        label.characterSpacing = 6f;
        label.color = new Color(0.55f, 0.9f, 1f);

        var gate = root.AddComponent<ChaseCheckpointGate>();
        var so = new SerializedObject(gate);
        var arr = so.FindProperty("lights");
        arr.arraySize = lights.Count;
        for (int i = 0; i < lights.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = lights[i];
        so.FindProperty("label").objectReferenceValue = label;
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(root, CheckpointGatePath);
        Object.DestroyImmediate(root);
        report.AppendLine($"  {CheckpointGatePath}: checkpoint gate (CheckpointGate_Frame painted dark metal, CheckpointGate_Light unlit HDR cyan): posts at x ±{x} " +
                          $"from {-below} m to {h} m, crossbar at {h} m, light strips on the posts and under the crossbar, sign 'CHECKPOINT  <metres> M' " +
                          "(TextMeshPro, LiberationSans SDF) facing the rider, glowing line across the road; no colliders; ChaseCheckpointGate (cyan, pulse then green when passed)");
    }

    private static Renderer GateBox(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        return r;
    }

    private static void SetMaxHealth(GameObject go, float max)
    {
        var h = go.GetComponent<EnemyHealth>();
        if (h == null) return;
        var so = new SerializedObject(h);
        so.FindProperty("maxHealth").floatValue = max;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetTarget(ChaseTarget t, float aimHeight)
    {
        var so = new SerializedObject(t);
        so.FindProperty("aimHeight").floatValue = aimHeight;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static AudioClip[] Clips(params string[] names)
    {
        var list = new List<AudioClip>();
        foreach (var n in names) { var c = Clip(n); if (c != null) list.Add(c); }
        return list.ToArray();
    }

    private static void SetClips(SerializedObject so, string field, AudioClip[] clips)
    {
        var p = so.FindProperty(field);
        p.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
    }

    /// <summary>The turret's cannon shell as a moving chase hazard (the level's turret shell look).</summary>
    private static void ChaseShellPrefab()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/TurretShell.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "ChaseShell";
        var cannon = go.GetComponent<CannonShell>();
        var shell = go.AddComponent<ChaseHazard>();
        SetHazard(shell, ChaseHazard.Kind.Shell, 14f, 0.7f);
        var cs = go.AddComponent<ChaseShell>();
        var so = new SerializedObject(cs);
        if (cannon != null)
        {
            var co = new SerializedObject(cannon);
            so.CopyFromSerializedProperty(co.FindProperty("body"));
            so.CopyFromSerializedProperty(co.FindProperty("trail"));
            so.CopyFromSerializedProperty(co.FindProperty("trailStyle"));
            so.CopyFromSerializedProperty(co.FindProperty("spin"));
        }
        var turretSrc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/EnemyTurret.prefab").GetComponent<TurretEnemy>();
        if (turretSrc != null) CopyRenamed(new SerializedObject(turretSrc), "explosionEffect", so, "burst");
        SetClips(so, "burstClips", Clips("shell_explode_01", "shell_explode_02"));
        so.ApplyModifiedPropertiesWithoutUndo();
        if (cannon != null) Object.DestroyImmediate(cannon);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
        var sphere = go.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 0.35f;
        var body = go.GetComponent<Rigidbody>();
        if (body == null) body = go.AddComponent<Rigidbody>();
        body.isKinematic = true; // a moving trigger: kinematic, so moving it every frame is cheap
        body.useGravity = false;
        PrefabUtility.SaveAsPrefabAsset(go, ShellPath);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {ShellPath}: TurretShell look (body, fiery trail) as a moving hazard: trigger sphere r 0.35 + kinematic Rigidbody, ChaseHazard Shell 14 dmg slowdown 0.7, ChaseShell (bursts on the bike or the ground: the turret's explosion effect, shell_explode_01/02)");
    }

    /// <summary>The level's cannon turret with the chase behaviour (wakes as the bike nears, leads it, bursts of 3).</summary>
    private static void ChaseTurretPrefab()
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/EnemyTurret.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "ChaseTurret";
        var old = go.GetComponent<TurretEnemy>();
        var turret = go.AddComponent<ChaseTurret>();
        var so = new SerializedObject(turret);
        var oo = new SerializedObject(old);
        foreach (var f in new[] { "yawPivot", "pitchPivot", "muzzles", "statusLight", "statusLamp", "muzzleLight", "idleColor", "alertColor", "firingColor", "lampGlow", "muzzleFlash", "deathBurst" })
            so.CopyFromSerializedProperty(oo.FindProperty(f));
        so.FindProperty("shellPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ShellPath);
        SetClips(so, "lockClips", Clips("turret_lock"));
        SetClips(so, "fireClips", Clips("turret_fire_01", "turret_fire_02"));
        SetClips(so, "hurtClips", Clips("turret_hurt_01", "turret_hurt_02"));
        SetClips(so, "deathClips", Clips("turret_death"));
        so.ApplyModifiedPropertiesWithoutUndo();
        foreach (var mb in go.GetComponents<MonoBehaviour>()) if (mb is TurretAudio) Object.DestroyImmediate(mb);
        Object.DestroyImmediate(old);
        foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false); // no health bar on the road
        foreach (var lr in go.GetComponentsInChildren<LineRenderer>(true)) lr.gameObject.SetActive(false); // no range ring
        SetMaxHealth(go, 40f); // two blaster bolts
        SetTarget(go.AddComponent<ChaseTarget>(), 1.0f);
        PrefabUtility.SaveAsPrefabAsset(go, TurretPath);
        Object.DestroyImmediate(go);
        report.AppendLine($"  {TurretPath}: EnemyTurret model (TurretEnemy, TurretAudio, health bar and range ring removed) with ChaseTurret (wakes 62 m ahead of the bike, 0.35 s lock, bursts of 3 shells 0.3 s apart every 1 s at 30 m/s, leading the bike 0.8; " +
                          "turret_lock / turret_fire_01-02 / turret_hurt_01-02 / turret_death), EnemyHealth 40 (two bolts), ChaseTarget aim 1 m");
    }

    /// <summary>Copies a serialized field to a field of another name with the same type.</summary>
    private static void CopyRenamed(SerializedObject from, string fromField, SerializedObject to, string toField)
    {
        var a = from.FindProperty(fromField);
        var b = to.FindProperty(toField);
        if (a == null || b == null) return;
        // Same structure: copy child by child (ImpactSettings is a plain serializable class).
        var ia = a.Copy(); var end = a.GetEndProperty();
        bool enter = true;
        while (ia.NextVisible(enter) && !SerializedProperty.EqualContents(ia, end))
        {
            enter = false;
            string rel = ia.propertyPath.Substring(fromField.Length);
            var tb = to.FindProperty(toField + rel);
            if (tb == null) continue;
            switch (ia.propertyType)
            {
                case SerializedPropertyType.Boolean: tb.boolValue = ia.boolValue; break;
                case SerializedPropertyType.Float: tb.floatValue = ia.floatValue; break;
                case SerializedPropertyType.Integer: tb.intValue = ia.intValue; break;
                case SerializedPropertyType.Color: tb.colorValue = ia.colorValue; break;
                case SerializedPropertyType.Vector2: tb.vector2Value = ia.vector2Value; break;
                case SerializedPropertyType.Vector3: tb.vector3Value = ia.vector3Value; break;
            }
        }
    }

    private static void SetHazard(ChaseHazard h, ChaseHazard.Kind kind, float damage, float slowdown)
    {
        var so = new SerializedObject(h);
        so.FindProperty("kind").enumValueIndex = (int)kind;
        so.FindProperty("damage").floatValue = damage;
        so.FindProperty("slowdown").floatValue = slowdown;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Stores a generated mesh in ChaseMeshes.asset, overwriting the stored mesh of the same name if there is one.</summary>
    private static Mesh PersistMesh(Mesh fresh)
    {
        if (AssetDatabase.LoadMainAssetAtPath(MeshAssetPath) == null)
        {
            AssetDatabase.CreateAsset(fresh, MeshAssetPath);
            return fresh;
        }
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(MeshAssetPath))
            if (o is Mesh m && m.name == fresh.name)
            {
                EditorUtility.CopySerialized(fresh, m);
                m.name = fresh.name;
                EditorUtility.SetDirty(m);
                Object.DestroyImmediate(fresh);
                return m;
            }
        AssetDatabase.AddObjectToAsset(fresh, MeshAssetPath);
        return fresh;
    }

    private static Mesh LogMesh(string name, float length, float radius, int seed)
    {
        var r = new System.Random(seed);
        const int sides = 12;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var side = new List<int>(); var caps = new List<int>();
        float half = length * 0.5f;
        float[] wobble = new float[sides];
        for (int i = 0; i < sides; i++) wobble[i] = 1f + ((float)r.NextDouble() - 0.5f) * 0.12f;
        for (int ring = 0; ring <= 1; ring++)
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float rr = radius * wobble[i % sides];
                v.Add(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, ring == 0 ? -half : half));
                n.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
                uv.Add(new Vector2(i / (float)sides * 2f, ring * length / 1.5f));
            }
        for (int i = 0; i < sides; i++)
        {
            int a = i, b = i + 1, c = i + sides + 1, d = i + sides + 2;
            side.AddRange(new[] { a, c, b, b, c, d });
        }
        foreach (float zc in new[] { -half, half })
        {
            int centre = v.Count;
            v.Add(new Vector3(0f, 0f, zc)); n.Add(new Vector3(0f, 0f, Mathf.Sign(zc))); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float rr = radius * wobble[i];
                v.Add(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, zc)); n.Add(new Vector3(0f, 0f, Mathf.Sign(zc)));
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int p0 = centre + 1 + i, p1 = centre + 1 + (i + 1) % sides;
                if (zc > 0f) caps.AddRange(new[] { centre, p0, p1 }); else caps.AddRange(new[] { centre, p1, p0 });
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
        m.subMeshCount = 2;
        m.SetTriangles(side, 0);
        m.SetTriangles(caps, 1);
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }

    private static Mesh BushMesh(int seed)
    {
        var r = new System.Random(seed);
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int c = 0; c < 26; c++)
        {
            float yaw = (float)r.NextDouble() * 360f, pitch = (float)(r.NextDouble() - 0.5) * 50f;
            float size = 0.9f + (float)r.NextDouble() * 0.6f;
            Vector3 centre = new Vector3((float)(r.NextDouble() - 0.5) * 1.3f, 0.35f + (float)r.NextDouble() * 0.75f, (float)(r.NextDouble() - 0.5) * 1.3f);
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 right = rot * Vector3.right * size * 0.5f, up = rot * Vector3.up * size * 0.5f;
            int k = v.Count;
            foreach (var p in new[] { centre - right - up, centre + right - up, centre + right + up, centre - right + up })
            {
                v.Add(p);
                n.Add((p - new Vector3(0f, 0.2f, 0f)).normalized);
            }
            uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
            t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
        var mesh = new Mesh { name = $"ChaseBush_{seed}" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    // =================================================================================================
    // Scene
    // =================================================================================================

    public static string BuildScene()
    {
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return "ForestChaseBuilder: STOP: the open scene has unsaved changes.";
        string prefabReport = BuildPrefabs();
        report = new StringBuilder("ForestChaseBuilder.BuildScene\n").Append(prefabReport);

        // ---- Scene file: a copy of Demo (game flow, HUD, menus, input) ----
        EditorSceneManager.OpenScene(DemoPath, OpenSceneMode.Single);
        if (File.Exists(ScenePath))
        {
            Directory.CreateDirectory("Docs/backups");
            string backup = $"Docs/backups/ForestChase_{System.DateTime.Now:yyyyMMdd_HHmmss}.unity";
            File.Copy(ScenePath, backup, true);
            File.Copy(DemoPath, ScenePath, true);
            AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
            report.AppendLine($"  previous {ScenePath} backed up to {backup}; replaced by a copy of {DemoPath} (GUID kept)");
        }
        else { AssetDatabase.CopyAsset(DemoPath, ScenePath); report.AppendLine($"  copied {DemoPath} -> {ScenePath}"); }
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var player = Object.FindAnyObjectByType<PlayerController>();
        var hoverSource = player.GetComponent<HoverTrails>();
        var playerHealthSource = player.GetComponent<PlayerHealth>();

        // ---- Bike rig (rider copied from the player model before the player is removed) ----
        var playerGo = player.gameObject;
        var gunSource = player.GetComponent<PlayerGun>();
        var bike = BuildBike(playerGo, hoverSource);
        var blaster = MountBlaster(bike, gunSource);
        // Read the on-foot blaster's particle look now: the player is deleted from this copy of Demo below.
        Material fxMaterial = null; float fxGlow = 3f, fxGravity = 0.8f;
        if (gunSource != null)
        {
            var g = new SerializedObject(gunSource);
            fxMaterial = g.FindProperty("particleMaterial").objectReferenceValue as Material;
            fxGlow = g.FindProperty("particleGlow").floatValue;
            fxGravity = g.FindProperty("sparkGravity").floatValue;
        }
        var remove = new List<GameObject>();
        foreach (var root in scene.GetRootGameObjects())
        {
            string n = root.name;
            if (n == "Terrain" || n == "ObstacleCourse" || n.StartsWith("EnemyWalker") || n == "LevelGoal" || n == "BatTest" || n == "TurretTest"
                || n == "RespawnScreen" || root == playerGo)
                remove.Add(root);
        }
        foreach (var root in remove)
        {
            report.AppendLine($"  removed Demo object '{root.name}'");
            Object.DestroyImmediate(root);
        }

        // ---- Game flow: no lives or checkpoints (a death is Game Over: Retry restarts the chase) ----
        var game = Object.FindAnyObjectByType<GameStateManager>();
        foreach (var c in game.GetComponents<MonoBehaviour>())
            if (c is PlayerLives || c is CheckpointManager) Object.DestroyImmediate(c);
        var bikeHealth = bike.GetComponent<PlayerHealth>();
        var gso = new SerializedObject(game);
        gso.FindProperty("nextLevelScene").stringValue = "";
        gso.FindProperty("playerHealth").objectReferenceValue = bikeHealth;
        foreach (var f in new[] { "lives", "checkpoints", "respawnScreen" }) gso.FindProperty(f).objectReferenceValue = null;
        gso.ApplyModifiedPropertiesWithoutUndo();
        var stats = game.GetComponent<LevelStats>();
        if (stats != null)
        {
            var sso = new SerializedObject(stats);
            sso.FindProperty("playerHealth").objectReferenceValue = bikeHealth;
            sso.ApplyModifiedPropertiesWithoutUndo();
        }
        report.AppendLine("  GameFlow: PlayerLives and CheckpointManager removed (a crash or being caught is Game Over); GameStateManager.nextLevelScene '' (last level for now), " +
                          "playerHealth -> Bike/PlayerHealth, lives / checkpoints / respawnScreen cleared; LevelStats.playerHealth -> Bike/PlayerHealth");

        // ---- HUD ----
        var hud = GameObject.Find("HUD");
        foreach (var n in new[] { "Lives", "CombatMode", "Crosshair", "CheckpointNotice" })
        {
            var t = hud.transform.Find(n);
            if (t != null) { Object.DestroyImmediate(t.gameObject); report.AppendLine($"  HUD/{n} removed"); }
        }
        var bar = hud.GetComponentInChildren<HealthBar>(true);
        if (bar != null)
        {
            var bso = new SerializedObject(bar);
            bso.FindProperty("healthSource").objectReferenceValue = bike.GetComponent<PlayerHealth>();
            bso.ApplyModifiedPropertiesWithoutUndo();
        }
        var chaseHud = hud.AddComponent<ChaseHUD>();
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));
        var hso = new SerializedObject(chaseHud);
        hso.FindProperty("font").objectReferenceValue = font;
        hso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  HUD: PlayerHealthBar now shows the bike's PlayerHealth; added ChaseHUD (distance, best, DANGER meter, prompt box, hit flash; LiberationSans SDF)");

        // ---- Touch controls: steer (joystick) and jump only ----
        var mobile = Object.FindAnyObjectByType<MobileInputUI>(FindObjectsInactive.Include);
        if (mobile != null)
        {
            var mso = new SerializedObject(mobile);
            foreach (var f in new[] { "sprintButton", "weaponButton", "lookArea" })
            {
                var obj = mso.FindProperty(f).objectReferenceValue as Component;
                if (obj != null) { obj.gameObject.SetActive(false); report.AppendLine($"  MobileControls: {obj.name} hidden (no sprint / weapon switch / camera look on the bike)"); }
            }
            report.AppendLine("  MobileControls: the attack button stays: it fires the bike's blaster");
        }

        // ---- Camera ----
        var camGo = GameObject.Find("Main Camera");
        var tpc = camGo.GetComponent<ThirdPersonCamera>();
        if (tpc != null) Object.DestroyImmediate(tpc);
        var cam = camGo.GetComponent<Camera>();
        cam.farClipPlane = 320f;
        cam.nearClipPlane = 0.1f;
        cam.clearFlags = CameraClearFlags.Skybox;
        var bikeCam = camGo.AddComponent<BikeCamera>();
        var cso = new SerializedObject(bikeCam);
        cso.FindProperty("bike").objectReferenceValue = bike.GetComponent<BikeController>();
        cso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  Main Camera: ThirdPersonCamera replaced by BikeCamera (offset (0, 4.4, -9.6), look 14 m ahead, FOV 60-70 with speed), far clip 320, clears to the sky");

        // ---- Sky, sun, fog (the forest's) ----
        SkyAndSun();

        // ---- Track, pursuer, systems ----
        var track = BuildTrack();
        var colossus = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ColossusPath));
        colossus.transform.position = new Vector3(0f, 0f, -6f);
        var pso = new SerializedObject(colossus.GetComponent<PursuerController>());
        pso.FindProperty("bike").objectReferenceValue = bike.GetComponent<BikeController>();
        pso.FindProperty("chaseCamera").objectReferenceValue = bikeCam;
        pso.ApplyModifiedPropertiesWithoutUndo();

        var systems = new GameObject("ChaseSystems");
        var effects = systems.AddComponent<ChaseEffects>();
        var eso = new SerializedObject(effects);
        eso.FindProperty("particleMaterial").objectReferenceValue = fxMaterial;
        eso.FindProperty("particleGlow").floatValue = fxGlow;
        eso.FindProperty("sparkGravity").floatValue = fxGravity;
        eso.ApplyModifiedPropertiesWithoutUndo();
        var bso2 = new SerializedObject(blaster);
        bso2.FindProperty("input").objectReferenceValue = Object.FindAnyObjectByType<PlayerInputHandler>();
        bso2.ApplyModifiedPropertiesWithoutUndo();
        var tutorial = systems.AddComponent<ChaseTutorial>();
        var tso = new SerializedObject(tutorial);
        tso.FindProperty("hud").objectReferenceValue = chaseHud;
        tso.FindProperty("blaster").objectReferenceValue = blaster;
        tso.FindProperty("bike").objectReferenceValue = bike.GetComponent<BikeController>();
        tso.FindProperty("input").objectReferenceValue = Object.FindAnyObjectByType<PlayerInputHandler>();
        tso.ApplyModifiedPropertiesWithoutUndo();
        var director = systems.AddComponent<ChaseDirector>();
        var dso = new SerializedObject(director);
        dso.FindProperty("bike").objectReferenceValue = bike.GetComponent<BikeController>();
        dso.FindProperty("bikeCamera").objectReferenceValue = bikeCam;
        dso.FindProperty("pursuer").objectReferenceValue = colossus.GetComponent<PursuerController>();
        dso.FindProperty("track").objectReferenceValue = track;
        dso.FindProperty("tutorial").objectReferenceValue = tutorial;
        dso.FindProperty("hud").objectReferenceValue = chaseHud;
        dso.FindProperty("game").objectReferenceValue = game;
        dso.FindProperty("walkerPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPath);
        dso.FindProperty("batPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(BatPath);
        dso.FindProperty("logFullPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(LogFullPath);
        dso.FindProperty("logHalfPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(LogHalfPath);
        dso.FindProperty("rockPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(RockPath);
        dso.FindProperty("gapMarkerPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(GapSkullPath);
        dso.FindProperty("turretPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(TurretPath);
        dso.FindProperty("shellPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ShellPath);
        dso.FindProperty("checkpointGatePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CheckpointGatePath);
        dso.FindProperty("blaster").objectReferenceValue = blaster;
        dso.FindProperty("heroCameraOffset").vector3Value = HeroCameraOffset;
        dso.FindProperty("heroLookAt").vector3Value = HeroLookAt;
        dso.FindProperty("heroFieldOfView").floatValue = HeroFieldOfView;
        dso.FindProperty("pursuerStartDistance").floatValue = PursuerStartDistance;
        dso.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  ChaseSystems: ChaseEffects (shared sparks / flash particles with the blaster's VFX_Particle, 8 sound sources); ChaseDirector (intro 17 m/s for 2.6 s, hero camera {HeroCameraOffset} looking at {HeroLookAt} from the bike, FOV {HeroFieldOfView} (= the comic's last panel), giant {PursuerStartDistance} m behind; " +
                          "tutorial log at 300 m, walker at 480 m, walker wall (blaster lesson) at 650 m, free play from 760 m; " +
                          "stages: walkers (single, pairs, columns, slaloms), logs from 1100 m, bats from 1500 m, turrets from 1900 m, rocks and ravines from 2300 m, mixed from 2800 m; " +
                          "speed 20 -> 34 m/s over 4 km; reaction window 2.1 -> 1.25 s, min 22 m; filler enemy between rows 45 -> 85 %; each blaster kill pushes the giant back 0.35 m; " +
                          "checkpoint gates at 1100 / 1900 / 2800 m (Retry resumes there, 130 m clear road); " +
                          "turret and shell prefabs, blaster) + ChaseTutorial (blaster)");

        AddFinale(director);

        var wind = new GameObject("Ambience_ForestWind");
        var ws = wind.AddComponent<AudioSource>();
        ws.clip = Clip("forest_wind_loop");
        ws.loop = true; ws.playOnAwake = true; ws.spatialBlend = 0f; ws.volume = 0.25f;

        // ---- Story intro (Chapter 02 comic) ----
        report.Append(Chapter01IntroBuilder.InstallIntoOpenScene(Chapter02));

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        AddToBuildSettings();
        report.AppendLine($"  saved={saved}");
        return report.ToString();
    }

    private static GameObject BuildBike(GameObject playerTemplate, HoverTrails hoverSource)
    {
        var bike = new GameObject("Bike");
        bike.tag = "Player";
        bike.transform.position = Vector3.zero;
        var rb = bike.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var cap = bike.AddComponent<CapsuleCollider>();
        cap.isTrigger = true;
        cap.direction = 2;
        cap.center = new Vector3(0f, 0.85f, -0.15f);
        cap.radius = 0.42f;
        cap.height = 2.3f;
        var health = bike.AddComponent<PlayerHealth>();
        var hso = new SerializedObject(health);
        hso.FindProperty("maxHealth").floatValue = 100f;
        hso.FindProperty("iFrameDuration").floatValue = 0.2f;
        hso.ApplyModifiedPropertiesWithoutUndo();
        bike.AddComponent<BikeJump>();
        var controller = bike.AddComponent<BikeController>();

        var pivot = new GameObject("LeanPivot").transform;
        pivot.SetParent(bike.transform, false);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Motorcycle/Motorcycle.fbx"), pivot);
        model.name = "Motorcycle";
        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // the model faces -Z
        model.transform.localScale = Vector3.one * BikeScale;
        PaintBike(model, false);
        Transform front = model.transform.Find("WheelFront"), rear = model.transform.Find("WheelRear");

        Transform Anchor(string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(pivot, false);
            t.localPosition = local;
            return t;
        }
        var gripL = Anchor("GripLeft", GripLeft); var gripR = Anchor("GripRight", GripRight);
        var pegL = Anchor("PegLeft", PegLeft); var pegR = Anchor("PegRight", PegRight);
        var trailL = Anchor("HoverPointLeft", new Vector3(-0.28f, 0.22f, -0.35f));
        var trailR = Anchor("HoverPointRight", new Vector3(0.28f, 0.22f, -0.35f));

        // Headlight.
        var lamp = Anchor("Headlight", new Vector3(0f, 0.86f, 0.98f));
        var spot = lamp.gameObject.AddComponent<Light>();
        spot.type = LightType.Spot; spot.color = new Color(1f, 0.93f, 0.78f); spot.intensity = 6f; spot.range = 26f; spot.spotAngle = 55f; spot.innerSpotAngle = 25f; spot.shadows = LightShadows.None;
        lamp.localRotation = Quaternion.Euler(8f, 0f, 0f);

        // Rider: a copy of the player model, stripped to its meshes and bones, seated with IK.
        var rider = Object.Instantiate(playerTemplate, pivot);
        rider.name = "Rider";
        StripToVisual(rider);
        var anim = rider.GetComponent<Animator>();
        if (anim != null) anim.enabled = false;
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Jammo-Character/Animations/Default/a_Idle.anim");
        if (idle != null) idle.SampleAnimation(rider, 0.2f);
        var bones = new Dictionary<string, Transform>();
        foreach (var t in rider.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("mixamorig:")) bones[t.name.Substring(10)] = t;
        rider.transform.localPosition = Vector3.zero;
        rider.transform.localRotation = Quaternion.identity;
        float hipsH = bones.TryGetValue("Hips", out var hips) ? hips.position.y - rider.transform.position.y : 0.45f;
        rider.transform.localPosition = new Vector3(0f, SeatHeight - hipsH, SeatZ);
        if (bones.TryGetValue("Spine", out var sp)) sp.localRotation *= Quaternion.Euler(16f, 0f, 0f);
        if (bones.TryGetValue("Spine1", out var sp1)) sp1.localRotation *= Quaternion.Euler(8f, 0f, 0f);
        foreach (var r in rider.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
        var rig = rider.AddComponent<RiderRig>();
        var rso = new SerializedObject(rig);
        rso.FindProperty("gripLeft").objectReferenceValue = gripL;
        rso.FindProperty("gripRight").objectReferenceValue = gripR;
        rso.FindProperty("pegLeft").objectReferenceValue = pegL;
        rso.FindProperty("pegRight").objectReferenceValue = pegR;
        rso.ApplyModifiedPropertiesWithoutUndo();

        var visual = bike.AddComponent<BikeVisual>();
        var vso = new SerializedObject(visual);
        vso.FindProperty("bike").objectReferenceValue = controller;
        vso.FindProperty("leanPivot").objectReferenceValue = pivot;
        vso.FindProperty("frontWheel").objectReferenceValue = front;
        vso.FindProperty("rearWheel").objectReferenceValue = rear;
        vso.FindProperty("wheelRadius").floatValue = 0.155f * BikeScale;
        vso.FindProperty("rider").objectReferenceValue = rig;
        var blink = new List<Renderer>();
        blink.AddRange(model.GetComponentsInChildren<Renderer>(true));
        blink.AddRange(rider.GetComponentsInChildren<Renderer>(true));
        var blinkProp = vso.FindProperty("blinkRenderers");
        blinkProp.arraySize = blink.Count;
        for (int i = 0; i < blink.Count; i++) blinkProp.GetArrayElementAtIndex(i).objectReferenceValue = blink[i];
        vso.ApplyModifiedPropertiesWithoutUndo();

        // Hover trails: the player's own hover trail style, streaming from two points under the bike.
        var trails = bike.AddComponent<BikeHoverTrails>();
        var hoverAudio = bike.AddComponent<AudioSource>();
        hoverAudio.clip = Clip("player_hover_loop");
        hoverAudio.loop = true; hoverAudio.playOnAwake = false; hoverAudio.spatialBlend = 0f; hoverAudio.volume = 0f;
        var trso = new SerializedObject(trails);
        trso.FindProperty("bike").objectReferenceValue = controller;
        trso.FindProperty("hoverLoop").objectReferenceValue = hoverAudio;
        if (hoverSource != null)
        {
            var src = new SerializedObject(hoverSource);
            trso.CopyFromSerializedProperty(src.FindProperty("trails"));
            trso.CopyFromSerializedProperty(src.FindProperty("trailMaterial"));
        }
        var tp = trso.FindProperty("trails");
        if (tp.arraySize < 2) tp.arraySize = 2;
        tp.GetArrayElementAtIndex(0).FindPropertyRelative("bone").objectReferenceValue = trailL;
        tp.GetArrayElementAtIndex(1).FindPropertyRelative("bone").objectReferenceValue = trailR;
        for (int i = 0; i < 2; i++)
        {
            var el = tp.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("offset").vector3Value = Vector3.zero;
            el.FindPropertyRelative("width").floatValue = 0.16f;
            el.FindPropertyRelative("duration").floatValue = 0.3f;
        }
        trso.ApplyModifiedPropertiesWithoutUndo();

        // Sound.
        var engine = bike.AddComponent<AudioSource>();
        engine.clip = Clip("chase_engine_loop"); engine.loop = true; engine.playOnAwake = false; engine.spatialBlend = 0f; engine.volume = 0.4f;
        var effects = bike.AddComponent<AudioSource>();
        effects.playOnAwake = false; effects.spatialBlend = 0f;
        var audio = bike.AddComponent<BikeAudio>();
        var aso = new SerializedObject(audio);
        aso.FindProperty("bike").objectReferenceValue = controller;
        aso.FindProperty("engine").objectReferenceValue = engine;
        aso.FindProperty("effects").objectReferenceValue = effects;
        SetCue(aso, "jump", 0.7f, "player_jump_01", "player_jump_02");
        SetCue(aso, "land", 0.8f, "player_land_soft_01", "player_land_soft_02");
        SetCue(aso, "hit", 0.9f, "hit_heavy_01", "hit_heavy_02");
        SetCue(aso, "scrape", 0.5f, "hit_light_01", "hit_light_02");
        SetCue(aso, "fall", 0.9f, "player_land_hard");
        SetCue(aso, "crash", 1f, "player_death");
        aso.ApplyModifiedPropertiesWithoutUndo();

        report.AppendLine($"  Bike: tag Player, kinematic Rigidbody + trigger capsule (r 0.42, h 2.3), PlayerHealth 100 (i-frames 0.2; the bike blinks 1.4 s after a hit), BikeJump, BikeController; " +
                          $"LeanPivot > Motorcycle (CC0 Poly Pizza model x{BikeScale}, turned 180, recoloured Bike_Frame red / Bike_Dark / Bike_Lamp emissive; wheels split for spinning), grip / peg / hover anchors, " +
                          "Headlight spot (warm white 6, range 26); Rider = the player model stripped to meshes and bones, a_Idle base pose + spine lean, seat at y 0.90 z -0.38, RiderRig IK to the grips and pegs; " +
                          "BikeVisual (lean 26 deg, wheel radius 0.37, air pitch, suspension, blink); BikeHoverTrails (the player's HoverTrails style copied: VFX_Trail, from two points under the bike, + player_hover_loop); " +
                          "BikeAudio (chase_engine_loop + jump / land / hit / scrape / fall / crash one-shots)");
        return bike;
    }

    /// <summary>
    /// The small blaster on the bike: the self-made blaster model (x1.8) beside the right grip, pointing down the road,
    /// with <see cref="BikeBlaster"/> (bolt, effects and sounds copied from the on-foot blaster) and a muzzle light.
    /// </summary>
    private static BikeBlaster MountBlaster(GameObject bike, PlayerGun gunSource)
    {
        var pivot = bike.transform.Find("LeanPivot");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(BlasterModelPath);
        var mount = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot);
        mount.name = "BikeBlaster";
        mount.transform.localPosition = new Vector3(0.40f, 0.90f, 0.62f);
        mount.transform.localRotation = Quaternion.identity;
        mount.transform.localScale = Vector3.one * 1.8f;
        foreach (var c in mount.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var muzzle = mount.transform.Find("Muzzle");
        var lightGo = new GameObject("MuzzleLight");
        lightGo.transform.SetParent(muzzle != null ? muzzle : mount.transform, false);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(0.45f, 0.85f, 1f); l.intensity = 3f; l.range = 4f; l.shadows = LightShadows.None; l.enabled = false;
        var audio = mount.AddComponent<AudioSource>();
        audio.playOnAwake = false; audio.spatialBlend = 0f; audio.volume = 0.8f;
        var blaster = mount.AddComponent<BikeBlaster>();
        var so = new SerializedObject(blaster);
        so.FindProperty("bike").objectReferenceValue = bike.GetComponent<BikeController>();
        so.FindProperty("muzzle").objectReferenceValue = muzzle;
        so.FindProperty("muzzleLight").objectReferenceValue = l;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        var energy = new List<Renderer>();
        foreach (var r in mount.GetComponentsInChildren<Renderer>(true))
            if (r.name.StartsWith("Coil") || r.name == "EnergyCell") energy.Add(r);
        var ep = so.FindProperty("energyRenderers");
        ep.arraySize = energy.Count;
        for (int i = 0; i < energy.Count; i++) ep.GetArrayElementAtIndex(i).objectReferenceValue = energy[i];
        if (gunSource != null)
        {
            var g = new SerializedObject(gunSource);
            foreach (var f in new[] { "boltPrefab", "impact", "muzzleBurst", "overheatBurst", "hotColor", "fireSound", "overheatSound", "cooledSound" })
                so.CopyFromSerializedProperty(g.FindProperty(f));
            var fx = g.FindProperty("impactSoundPrefab").objectReferenceValue as PooledEffect;
            if (fx != null)
            {
                var clips = new SerializedObject(fx).FindProperty("clips");
                var dst = so.FindProperty("impactClips");
                dst.arraySize = clips.arraySize;
                for (int i = 0; i < clips.arraySize; i++) dst.GetArrayElementAtIndex(i).objectReferenceValue = clips.GetArrayElementAtIndex(i).objectReferenceValue;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"  Bike/LeanPivot/BikeBlaster: Blaster model x1.8 at (0.40, 0.90, 0.62) beside the right grip; BikeBlaster (Attack input, 0.13 s between bolts at 120 m/s + the bike's speed, 20 damage, aim assist 85 m ahead in a 2.2 m corridor, leads moving targets; " +
                          $"heat 0.075 per shot, overheat lock; bolt, effects and sounds copied from the on-foot blaster {(gunSource != null ? "(found)" : "(NOT FOUND)")}; {energy.Count} glowing parts; MuzzleLight cyan 3 / range 4)");
        return blaster;
    }

    /// <summary>Removes every gameplay component from a copy of the player, leaving its meshes, bones and Animator.</summary>
    public static void StripToVisual(GameObject go)
    {
        // Removed in dependency order: a component goes only once nothing left on its object [RequireComponent]s it
        // (Unity refuses, with an error, to remove a component another one still requires).
        for (int pass = 0; pass < 12; pass++)
        {
            bool removed = false, pending = false;
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (!IsGameplayComponent(c)) continue;
                if (IsRequiredByOther(c)) { pending = true; continue; }
                Object.DestroyImmediate(c);
                removed = true;
            }
            if (!pending || !removed) break;
        }
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            if (t != null && (t.name.Contains("Blaster") || t.name.Contains("Gun"))) t.gameObject.SetActive(false);
    }

    private static bool IsGameplayComponent(Component c) =>
        c != null && !(c is Transform || c is Renderer || c is MeshFilter || c is Animator)
        && (c is MonoBehaviour || c is CharacterController || c is AudioSource || c is Collider || c is Rigidbody || c is Light);

    private static bool IsRequiredByOther(Component c)
    {
        var type = c.GetType();
        foreach (var other in c.GetComponents<Component>())
        {
            if (other == null || other == c) continue;
            foreach (RequireComponent req in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                foreach (var t in new[] { req.m_Type0, req.m_Type1, req.m_Type2 })
                    if (t != null && t.IsAssignableFrom(type)) return true;
        }
        return false;
    }

    private static ChaseTrack BuildTrack()
    {
        var go = new GameObject("Track");
        var track = go.AddComponent<ChaseTrack>();
        var so = new SerializedObject(track);
        so.FindProperty("roadMaterial").objectReferenceValue = Ground("ChaseRoad", "forest_ground_04", new Color(0.92f, 0.88f, 0.82f), 0.12f);
        so.FindProperty("vergeMaterial").objectReferenceValue = Ground("ChaseVerge", "leafy_grass", new Color(0.86f, 0.95f, 0.8f), 0.1f);
        var trees = so.FindProperty("treePrefabs");
        trees.arraySize = 1;
        trees.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Level/Forest/Prefabs/ForestTree.prefab");
        var rocks = so.FindProperty("rockPrefabs");
        rocks.arraySize = 4;
        for (int i = 0; i < 4; i++) rocks.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/ChaseSceneryRock_{i + 1}.prefab");
        var bushes = so.FindProperty("bushPrefabs");
        bushes.arraySize = 3;
        for (int i = 0; i < 3; i++) bushes.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/ChaseBush_{i}.prefab");
        so.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine("  Track: ChaseTrack (11 segments of 30 m, 2 behind; road 9 m (forest_ground_04 CC0), grass verges (leafy_grass CC0) rising into hills, ravine gaps 7 m long / 9 m deep; " +
                          "per segment 18 Jermesa trees (ForestTree), 3 scenery rocks, 12 leaf-card bushes, re-scattered on every recycle; ground colliders for the walkers)");
        return track;
    }

    private static void SkyAndSun()
    {
        var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/Level/Forest/ForestSky.mat");
        if (sky != null) RenderSettings.skybox = sky;
        var sun = GameObject.Find("Directional Light");
        if (sun != null)
        {
            sun.name = "Sun";
            float az = 120f * Mathf.Deg2Rad, el = 44f * Mathf.Deg2Rad;
            Vector3 toSun = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
            var l = sun.GetComponent<Light>();
            l.color = new Color(1f, 0.95f, 0.87f); l.intensity = 1.7f; l.shadows = LightShadows.Soft; l.shadowStrength = 0.85f;
            RenderSettings.sun = l;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.60f, 0.67f, 0.80f);
        RenderSettings.ambientEquatorColor = new Color(0.50f, 0.54f, 0.56f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.25f, 0.20f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 40f;
        RenderSettings.fogEndDistance = 240f;
        RenderSettings.fogColor = new Color(0.69f, 0.74f, 0.81f);
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Level/Forest/Textures/Sky/kloofendal_48d_partly_cloudy_puresky_4k.hdr");
        if (cube != null) { RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = cube; RenderSettings.reflectionIntensity = 0.8f; }
        report.AppendLine("  sky and light: the forest's HDRI sky (ForestSky.mat), sun at azimuth 120 / elevation 44 (warm white 1.7, soft shadows), Trilight ambient, linear fog 40-240 m (the track ends in the fog)");
    }

    // =================================================================================================
    // Flow: forest -> chase, build list
    // =================================================================================================

    /// <summary>ForestEscape's cave ending now continues straight into the chase (its story comic starts in the cave).</summary>
    public static string LinkForestToChase()
    {
        var sb = new StringBuilder("ForestChaseBuilder.LinkForestToChase\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previous = active.path;
        var forest = EditorSceneManager.OpenScene(ForestPath, OpenSceneMode.Single);
        var game = Object.FindAnyObjectByType<GameStateManager>();
        var so = new SerializedObject(game);
        so.FindProperty("nextLevelScene").stringValue = SceneName;
        so.ApplyModifiedPropertiesWithoutUndo();
        var ending = Object.FindAnyObjectByType<EscapeEnding>();
        if (ending != null)
        {
            var eso = new SerializedObject(ending);
            eso.FindProperty("continueToNextLevel").boolValue = true;
            eso.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorSceneManager.MarkSceneDirty(forest);
        bool saved = EditorSceneManager.SaveScene(forest);
        sb.AppendLine($"  {ForestPath}: GameStateManager.nextLevelScene -> '{SceneName}', EscapeEnding.continueToNextLevel = true (the black cave fade goes straight into Chapter 02); saved={saved}");
        if (!string.IsNullOrEmpty(previous) && previous != ForestPath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    private static void AddToBuildSettings()
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (scenes.Exists(s => s.path == ScenePath)) return;
        int forest = scenes.FindIndex(s => s.path == ForestPath);
        var entry = new EditorBuildSettingsScene(ScenePath, true);
        if (forest >= 0) scenes.Insert(forest + 1, entry); else scenes.Add(entry);
        EditorBuildSettings.scenes = scenes.ToArray();
        report.AppendLine($"  added {ScenePath} to the build scene list after ForestEscape");
    }

    // =================================================================================================
    // Helpers
    // =================================================================================================

    private static AudioClip Clip(string name)
    {
        foreach (var dir in new[] { Sfx, "Assets/Audio/Story/" })
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{dir}{name}.wav");
            if (c != null) return c;
        }
        return null;
    }

    private static void SetCue(SerializedObject so, string cue, float volume, params string[] clips)
    {
        var p = so.FindProperty(cue + ".clips");
        p.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = Clip(clips[i]);
        so.FindProperty(cue + ".volume").floatValue = volume;
    }

    private static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}
