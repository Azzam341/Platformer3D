using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the cannon turret enemy and its pooled shell.
///
/// Model: Kenney Space Kit "turret_single" (CC0, restored from the pre-rollback backup branch into
/// Assets/Models/Turret with its four Turret_* materials). The FBX root bakes a kit-grid offset, so the model is
/// recentred on the prefab root and scaled to 1.6 m. Its head node "turret" is moved under YawPivot (child of the
/// prefab root, so it turns about world up) > PitchPivot; one muzzle is placed at the tip of each barrel.
///
/// Assets/Prefabs/TurretShell.prefab: CannonShell with a generated low-poly slug (brass body, glowing tip), a fiery
/// trail (VFX_Trail) and an AudioSource for its explosion.
/// Assets/Prefabs/EnemyTurret.prefab: EnemyHealth 60, TurretEnemy, AudioSource, TurretAudio, solid capsule, Hurtbox,
/// health bar (copied from the walker), status light + lamp, muzzle light, ground range ring.
///
/// Re-runnable: materials and meshes are updated in place; existing prefabs are patched in place (root components
/// keep their IDs, children are rebuilt). <see cref="PlaceDemoTestTurret"/> adds one turret to Demo under "TurretTest".
/// Menu: Tools/Platformer3D/Turret/...
/// </summary>
public static class TurretPrefabBuilder
{
    public const string TurretPath = "Assets/Prefabs/EnemyTurret.prefab";
    public const string ShellPath = "Assets/Prefabs/TurretShell.prefab";
    private const string Fbx = "Assets/Models/Turret/turret_single.fbx";
    private const string MatDir = "Assets/Materials/Enemies";
    private const string MeshDir = "Assets/Models/Turret/Meshes";
    private const string WalkerPath = "Assets/Prefabs/EnemyWalker.prefab";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string DemoScene = "Assets/Scenes/Demo.unity";
    private const float Height = 1.6f;
    private const float DetectionRange = 12f; // keep in step with TurretEnemy's default (the ground ring is drawn at it)

    [MenuItem("Tools/Platformer3D/Turret/Build Turret And Shell Prefabs")]
    public static void MenuBuild() => Debug.Log(Build());

    [MenuItem("Tools/Platformer3D/Turret/Place Test Turret In Demo")]
    public static void MenuPlace() => Debug.Log(PlaceDemoTestTurret());

    public static string Build()
    {
        var sb = new StringBuilder("TurretPrefabBuilder.Build\n");
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Models/Turret", "Meshes");
        sb.Append(SciFiFacilityAdditions.ConfigureAudioImport());
        var m = Materials(sb);
        var shell = BuildShell(m, sb);
        BuildTurret(m, shell, sb);
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    // ============================================================================ materials

    private static Dictionary<string, Material> Materials(StringBuilder sb)
    {
        var d = new Dictionary<string, Material>
        {
            // The model's four slots (restored files), restyled: gunmetal body with red accents.
            ["metal"] = Lit("Turret_Metal", new Color(0.62f, 0.65f, 0.70f), 0.55f, 0.5f),
            ["metalDark"] = Lit("Turret_MetalDark", new Color(0.36f, 0.38f, 0.43f), 0.55f, 0.45f),
            ["dark"] = Lit("Turret_Dark", new Color(0.17f, 0.18f, 0.21f), 0.3f, 0.35f),
            ["metalRed"] = Lit("Turret_MetalRed", new Color(0.85f, 0.18f, 0.11f), 0.3f, 0.5f),
            ["shell"] = Lit("Turret_Shell", new Color(0.58f, 0.44f, 0.2f), 0.85f, 0.6f),
            ["glow"] = Unlit("Turret_ShellGlow", new Color(4f, 1.7f, 0.35f, 1f)),
            ["lamp"] = Unlit("Turret_StatusLamp", new Color(0.75f, 3f, 1.05f, 1f)), // idle green; tinted per state at runtime
            ["particle"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Particle.mat"),
            ["trail"] = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Trail.mat"),
        };
        AssetDatabase.SaveAssets();
        sb.AppendLine($"  materials: Turret_Metal/MetalDark/Dark/MetalRed restyled (gunmetal + red), Turret_Shell (brass Lit), Turret_ShellGlow (HDR orange Unlit), Turret_StatusLamp (Unlit); VFX_Particle={(d["particle"] != null)}, VFX_Trail={(d["trail"] != null)}");
        return d;
    }

    private static Material Lit(string name, Color color, float metallic, float smoothness)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Unlit(string name, Color hdr)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", hdr);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ============================================================================ shell

    private static CannonShell BuildShell(Dictionary<string, Material> m, StringBuilder sb)
    {
        var bodyMesh = SaveMesh("Shell_Body", ShellBody());
        var tipMesh = SaveMesh("Shell_Tip", ShellTip());
        var root = OpenOrCreate(ShellPath, "TurretShell");
        try
        {
            foreach (var n in new[] { "Body", "Tip", "Trail" }) { var old = root.transform.Find(n); if (old != null) Object.DestroyImmediate(old.gameObject); }
            var shell = Get<CannonShell>(root);
            var source = Get<AudioSource>(root);
            CopyWalkerAudio(source);
            var body = Piece("Body", root.transform, bodyMesh, m["shell"], true);
            var tip = Piece("Tip", root.transform, tipMesh, m["glow"], false);
            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(root.transform, false);
            trailGo.transform.localPosition = new Vector3(0f, 0f, -0.16f);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.sharedMaterial = m["trail"];
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.minVertexDistance = 0.05f;
            trail.emitting = false;

            var so = new SerializedObject(shell);
            var bodyArr = so.FindProperty("body");
            bodyArr.arraySize = 2;
            bodyArr.GetArrayElementAtIndex(0).objectReferenceValue = body.GetComponent<Renderer>();
            bodyArr.GetArrayElementAtIndex(1).objectReferenceValue = tip.GetComponent<Renderer>();
            so.FindProperty("trail").objectReferenceValue = trail;
            var ts = so.FindProperty("trailStyle");
            ts.FindPropertyRelative("enabled").boolValue = true;
            ts.FindPropertyRelative("duration").floatValue = 0.22f;
            ts.FindPropertyRelative("width").floatValue = 0.16f;
            ts.FindPropertyRelative("widthOverLength").animationCurveValue = AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f);
            ts.FindPropertyRelative("color").gradientValue = PlayerAttackEffects.FadeGradient(new Color(1f, 0.75f, 0.35f), new Color(0.45f, 0.4f, 0.38f));
            ts.FindPropertyRelative("glow").floatValue = 2.2f;
            so.FindProperty("radius").floatValue = 0.12f;
            so.FindProperty("spin").floatValue = 720f;
            so.FindProperty("knockbackUp").floatValue = 2.5f;
            so.FindProperty("audioSource").objectReferenceValue = source;
            Cue(so, "explosion", 0.8f, 0.05f, new Vector2(0.9f, 1.08f), "shell_explode_01", "shell_explode_02");
            so.FindProperty("linger").floatValue = 0.8f;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ShellPath, out bool ok);
            sb.AppendLine($"  {ShellPath}: CannonShell (hit radius 0.12, spin 720, up-knock 2.5, linger 0.8), Body (brass) + Tip (HDR glow), Trail (VFX_Trail, 0.22 s, 0.16 m, orange to smoke), AudioSource (walker settings) + 2 explosion clips; saved={ok}");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return AssetDatabase.LoadAssetAtPath<GameObject>(ShellPath).GetComponent<CannonShell>();
    }

    // Slug along +Z: 8-sided body from z -0.16 to 0.08 (radius 0.075), glowing cone nose to z 0.2.
    private static MeshData ShellBody()
    {
        var d = new MeshData();
        const int sides = 8;
        const float r = 0.075f, back = -0.16f, front = 0.08f;
        Vector3 inside = new Vector3(0f, 0f, (back + front) * 0.5f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
            Vector3 p0 = new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0f), p1 = new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0f);
            d.Quad(p0 + Vector3.forward * back, p1 + Vector3.forward * back, p1 + Vector3.forward * front, p0 + Vector3.forward * front, inside);
            d.TriOut(new Vector3(0f, 0f, back), p0 + Vector3.forward * back, p1 + Vector3.forward * back, inside); // base
        }
        return d;
    }

    private static MeshData ShellTip()
    {
        var d = new MeshData();
        const int sides = 8;
        const float r = 0.077f, start = 0.08f, apex = 0.2f;
        Vector3 inside = new Vector3(0f, 0f, 0.12f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = Mathf.PI * 2f * i / sides, a1 = Mathf.PI * 2f * (i + 1) / sides;
            Vector3 p0 = new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, start), p1 = new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, start);
            d.TriOut(p0, p1, new Vector3(0f, 0f, apex), inside);
        }
        return d;
    }

    private static MeshData Lamp()
    {
        var d = new MeshData();
        const int seg = 8, rings = 5;
        const float r = 0.06f;
        for (int ri = 0; ri < rings; ri++)
            for (int s = 0; s < seg; s++)
            {
                float t0 = Mathf.PI * ri / rings, t1 = Mathf.PI * (ri + 1) / rings;
                float p0 = Mathf.PI * 2f * s / seg, p1 = Mathf.PI * 2f * (s + 1) / seg;
                Vector3 a = S(r, t0, p0), b = S(r, t0, p1), c = S(r, t1, p0), e = S(r, t1, p1);
                if (ri > 0) d.TriOut(a, b, c, Vector3.zero);
                if (ri < rings - 1) d.TriOut(b, e, c, Vector3.zero);
            }
        return d;
    }

    private static Vector3 S(float r, float theta, float phi) =>
        new Vector3(r * Mathf.Sin(theta) * Mathf.Cos(phi), r * Mathf.Cos(theta), r * Mathf.Sin(theta) * Mathf.Sin(phi));

    // ============================================================================ turret

    private static void BuildTurret(Dictionary<string, Material> m, CannonShell shell, StringBuilder sb)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        if (fbx == null) { sb.AppendLine("  STOP: " + Fbx + " not found"); return; }
        var lampMesh = SaveMesh("Turret_Lamp", Lamp());
        var root = OpenOrCreate(TurretPath, "EnemyTurret");
        try
        {
            foreach (var n in new[] { "Model", "YawPivot", "Hurtbox", "HealthBarCanvas", "RangeRing" })
            { var old = root.transform.Find(n); if (old != null) Object.DestroyImmediate(old.gameObject); }
            root.layer = 0;
            root.tag = "Untagged";

            // ---- model, recentred and scaled
            var model = (GameObject)Object.Instantiate(fbx);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            Bounds raw = RendererBounds(model);
            float scale = raw.size.y > 1e-4f ? Height / raw.size.y : 1f;
            model.transform.localScale = model.transform.localScale * scale;
            Bounds b = RendererBounds(model);
            model.transform.position += new Vector3(root.transform.position.x - b.center.x, root.transform.position.y - b.min.y, root.transform.position.z - b.center.z);
            foreach (var col in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.On;

            // ---- head pivots: YawPivot directly under the root (turns about world up), head under PitchPivot
            Transform head = FindDeep(model.transform, "turret");
            if (head == null) { sb.AppendLine("  STOP: head node 'turret' not found"); return; }
            var barrels = new List<Renderer>();
            foreach (var r in head.GetComponentsInChildren<Renderer>(true)) if (r.transform != head) barrels.Add(r);
            var yaw = new GameObject("YawPivot").transform;
            yaw.SetParent(root.transform, false);
            yaw.position = head.position; // swivel about the head's own pivot
            yaw.localRotation = Quaternion.identity;
            var pitch = new GameObject("PitchPivot").transform;
            pitch.SetParent(yaw, false);
            head.SetParent(pitch, true);
            Bounds barrelBounds = Union(barrels);
            bool flipped = pitch.InverseTransformPoint(barrelBounds.center).z < 0f;
            if (flipped) head.RotateAround(pitch.position, Vector3.up, 180f); // barrels must point along +Z

            // ---- one muzzle per barrel, at its tip
            var muzzles = new List<Transform>();
            foreach (var r in barrels)
            {
                Bounds rb = r.bounds;
                float maxZ = float.MinValue;
                foreach (var c in Corners(rb)) maxZ = Mathf.Max(maxZ, pitch.InverseTransformPoint(c).z);
                Vector3 centre = pitch.InverseTransformPoint(rb.center);
                var mz = new GameObject("Muzzle" + (muzzles.Count + 1)).transform;
                mz.SetParent(pitch, false);
                mz.localPosition = new Vector3(centre.x, centre.y, maxZ + 0.04f);
                mz.localRotation = Quaternion.identity;
                muzzles.Add(mz);
            }
            muzzles.Sort((a, c) => a.localPosition.x.CompareTo(c.localPosition.x));

            // ---- lights and lamp
            var lamp = Piece("StatusLamp", yaw, lampMesh, m["lamp"], false);
            lamp.transform.position = HighestVertex(head) + Vector3.up * 0.03f; // a beacon on the antenna tip
            var statusGo = new GameObject("StatusLight");
            statusGo.transform.SetParent(yaw, false);
            statusGo.transform.position = lamp.transform.position + Vector3.up * 0.1f;
            var status = statusGo.AddComponent<Light>();
            status.type = LightType.Point; status.range = 3f; status.intensity = 2.5f; status.shadows = LightShadows.None;
            status.color = new Color(0.25f, 1f, 0.35f);
            var muzzleLightGo = new GameObject("MuzzleLight");
            muzzleLightGo.transform.SetParent(pitch, false);
            muzzleLightGo.transform.localPosition = muzzles.Count > 0 ? muzzles[0].localPosition : Vector3.forward;
            var muzzleLight = muzzleLightGo.AddComponent<Light>();
            muzzleLight.type = LightType.Point; muzzleLight.range = 4.5f; muzzleLight.intensity = 6f; muzzleLight.shadows = LightShadows.None;
            muzzleLight.color = new Color(1f, 0.62f, 0.25f);
            muzzleLight.enabled = false;

            // ---- colliders (base + head: the head now lives under YawPivot, outside Model)
            Bounds fb = RendererBounds(model);
            fb.Encapsulate(RendererBoundsOf(head));
            Vector3 lc = root.transform.InverseTransformPoint(fb.center);
            float radius = Mathf.Max(fb.extents.x, fb.extents.z) * 0.85f;
            var solid = Get<CapsuleCollider>(root);
            solid.isTrigger = false;
            solid.radius = radius;
            solid.height = Mathf.Max(fb.size.y, radius * 2f);
            solid.center = new Vector3(0f, lc.y, 0f);
            var hurt = new GameObject("Hurtbox");
            hurt.transform.SetParent(root.transform, false);
            var hc = hurt.AddComponent<CapsuleCollider>();
            hc.isTrigger = true; hc.radius = radius * 1.15f; hc.height = solid.height * 1.1f; hc.center = solid.center;
            hurt.AddComponent<Hurtbox>();
            var hrb = hurt.AddComponent<Rigidbody>(); hrb.isKinematic = true; hrb.useGravity = false;

            // ---- 360° range ring on the ground
            var ringGo = new GameObject("RangeRing");
            ringGo.transform.SetParent(root.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // TransformZ alignment: the strip lies flat
            var ring = ringGo.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.alignment = LineAlignment.TransformZ;
            ring.positionCount = 96;
            for (int i = 0; i < 96; i++)
            {
                float a = Mathf.PI * 2f * i / 96f;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * DetectionRange, Mathf.Sin(a) * DetectionRange, 0f));
            }
            ring.widthMultiplier = 0.14f;
            ring.startColor = ring.endColor = new Color(0.3f, 1f, 0.4f, 0.55f); // idle colour, so the Scene view matches play
            ring.sharedMaterial = m["trail"];
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.numCornerVertices = 0;

            // ---- root components
            var health = Get<EnemyHealth>(root);
            var hso = new SerializedObject(health);
            hso.FindProperty("maxHealth").floatValue = 60f;       // like the walker: 5 bolts, or a combo and a half
            hso.FindProperty("iFrameDuration").floatValue = 0.2f;
            hso.ApplyModifiedPropertiesWithoutUndo();
            var turret = Get<TurretEnemy>(root);
            var source = Get<AudioSource>(root);
            CopyWalkerAudio(source);
            var audio = Get<TurretAudio>(root);

            // ---- health bar (the walker's, re-pointed)
            var walker = PrefabUtility.LoadPrefabContents(WalkerPath);
            GameObject bar;
            try
            {
                bar = Object.Instantiate(walker.transform.Find("HealthBarCanvas").gameObject, root.transform);
                bar.name = "HealthBarCanvas";
            }
            finally { PrefabUtility.UnloadPrefabContents(walker); }
            float barHeight = fb.max.y - root.transform.position.y + 0.35f;
            bar.transform.localPosition = new Vector3(0f, barHeight, 0f);
            var hbso = new SerializedObject(bar.GetComponent<HealthBar>());
            hbso.FindProperty("healthSource").objectReferenceValue = health;
            hbso.ApplyModifiedPropertiesWithoutUndo();
            var bbso = new SerializedObject(bar.GetComponent<Billboard>());
            bbso.FindProperty("worldOffset").vector3Value = new Vector3(0f, barHeight, 0f);
            bbso.ApplyModifiedPropertiesWithoutUndo();

            // ---- TurretEnemy wiring
            var t = new SerializedObject(turret);
            t.FindProperty("yawPivot").objectReferenceValue = yaw;
            t.FindProperty("pitchPivot").objectReferenceValue = pitch;
            var mzArr = t.FindProperty("muzzles");
            mzArr.arraySize = muzzles.Count;
            for (int i = 0; i < muzzles.Count; i++) mzArr.GetArrayElementAtIndex(i).objectReferenceValue = muzzles[i];
            t.FindProperty("detectionRange").floatValue = DetectionRange;
            t.FindProperty("shellPrefab").objectReferenceValue = shell;
            t.FindProperty("statusLight").objectReferenceValue = status;
            t.FindProperty("statusLamp").objectReferenceValue = lamp.GetComponent<Renderer>();
            t.FindProperty("rangeRing").objectReferenceValue = ring;
            t.FindProperty("ringIdleColor").colorValue = new Color(0.3f, 1f, 0.4f, 0.55f);
            t.FindProperty("ringAlertColor").colorValue = new Color(1f, 0.2f, 0.1f, 0.95f);
            t.FindProperty("muzzleLight").objectReferenceValue = muzzleLight;
            t.FindProperty("particleMaterial").objectReferenceValue = m["particle"];
            Impact(t.FindProperty("muzzleFlash"), new Color(1f, 0.7f, 0.3f), 1f, 6, new Vector2(3f, 6f), new Vector2(0.03f, 0.07f), new Vector2(0.08f, 0.18f), 0.85f, 0f, 0, 0f, 0.55f, 0.06f);
            Impact(t.FindProperty("explosionEffect"), new Color(1f, 0.5f, 0.15f), 1.4f, 18, new Vector2(2.5f, 6f), new Vector2(0.05f, 0.12f), new Vector2(0.2f, 0.45f), 0.3f, 1.5f, 14, 5f, 1.1f, 0.12f);
            Impact(t.FindProperty("deathBurst"), new Color(1f, 0.45f, 0.12f), 2f, 30, new Vector2(3f, 8f), new Vector2(0.06f, 0.14f), new Vector2(0.3f, 0.7f), 0.2f, 3f, 24, 6f, 1.8f, 0.18f);
            t.ApplyModifiedPropertiesWithoutUndo();

            var a2 = new SerializedObject(audio);
            a2.FindProperty("source").objectReferenceValue = source;
            Cue(a2, "lockOn", 0.6f, 0.5f, new Vector2(0.98f, 1.02f), "turret_lock");
            Cue(a2, "fire", 0.75f, 0.05f, new Vector2(0.92f, 1.06f), "turret_fire_01", "turret_fire_02");
            Cue(a2, "reload", 0.7f, 0.3f, new Vector2(0.97f, 1.03f), "turret_reload");
            Cue(a2, "hurt", 0.7f, 0.08f, new Vector2(0.92f, 1.08f), "turret_hurt_01", "turret_hurt_02");
            Cue(a2, "death", 1f, 1f, new Vector2(0.97f, 1.03f), "turret_death");
            a2.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, TurretPath, out bool ok);
            sb.AppendLine($"  model: raw height {raw.size.y:F3} -> scale {scale:F3} ({Height} m); head 'turret' {(flipped ? "turned 180° so the barrels face +Z" : "already faces +Z")}; {barrels.Count} barrels -> {muzzles.Count} muzzles at {string.Join(", ", muzzles.ConvertAll(x => x.localPosition.ToString("F2")))} (PitchPivot space); YawPivot at {yaw.localPosition.y:F2} m");
            sb.AppendLine($"  colliders: solid capsule r{radius:F2} h{solid.height:F2}, hurtbox r{hc.radius:F2} h{hc.height:F2}; health bar at {barHeight:F2} m; range ring r{DetectionRange} m");
            sb.AppendLine($"  {TurretPath}: EnemyHealth 60 / 0.2 s, TurretEnemy (refs, effects, shell prefab), AudioSource (walker settings), TurretAudio (5 cues, 8 clips); saved={ok}");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ============================================================================ Demo test placement

    /// <summary>Adds "TurretTest" to Demo (replacing an earlier one): one turret east of the obstacle course. Saves the scene.</summary>
    public static string PlaceDemoTestTurret()
    {
        var sb = new StringBuilder("TurretPrefabBuilder.PlaceDemoTestTurret\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.path != DemoScene)
        {
            if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
            active = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TurretPath);
        if (prefab == null) return sb.Append("  STOP: build the turret prefab first.").ToString();
        foreach (var go in active.GetRootGameObjects())
            if (go.name == "TurretTest") { Object.DestroyImmediate(go); sb.AppendLine("  removed the previous TurretTest"); }

        var group = new GameObject("TurretTest");
        var player = Object.FindAnyObjectByType<PlayerController>();
        Vector3 start = player != null ? player.transform.position : new Vector3(605.22f, 0f, 455.9f);
        Vector3 pos = new Vector3(618f, 0f, 462f);
        var terrain = Terrain.activeTerrain;
        if (terrain != null) pos.y = terrain.SampleHeight(pos) + terrain.transform.position.y;
        Vector3 face = start - pos;
        face.y = 0f;
        var turret = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
        turret.name = "Turret";
        turret.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(face.normalized, Vector3.up));
        float d = new Vector2(start.x - pos.x, start.z - pos.z).magnitude;
        sb.AppendLine($"  Turret at {pos}, resting towards the player start ({d:F1} m away, vision {DetectionRange} m)");
        EditorSceneManager.MarkSceneDirty(active);
        sb.AppendLine($"  saved Demo={EditorSceneManager.SaveScene(active)}");
        return sb.ToString();
    }

    // ============================================================================ helpers

    private static GameObject OpenOrCreate(string path, string name)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            var empty = new GameObject(name);
            SceneManager.MoveGameObjectToScene(empty, preview);
            PrefabUtility.SaveAsPrefabAsset(empty, path);
            EditorSceneManager.ClosePreviewScene(preview);
        }
        return PrefabUtility.LoadPrefabContents(path);
    }

    private static void CopyWalkerAudio(AudioSource target)
    {
        var walker = PrefabUtility.LoadPrefabContents(WalkerPath);
        try
        {
            var src = walker.GetComponent<AudioSource>();
            if (src != null) EditorUtility.CopySerialized(src, target);
        }
        finally { PrefabUtility.UnloadPrefabContents(walker); }
        target.playOnAwake = false;
        target.clip = null;
    }

    private static void Impact(SerializedProperty p, Color color, float intensity, int sparks, Vector2 speed, Vector2 size, Vector2 life,
                               float forwardBias, float upwardBias, int ring, float ringSpeed, float flash, float flashLife)
    {
        p.FindPropertyRelative("enabled").boolValue = true;
        p.FindPropertyRelative("color").colorValue = color;
        p.FindPropertyRelative("intensity").floatValue = intensity;
        p.FindPropertyRelative("sparkCount").intValue = sparks;
        p.FindPropertyRelative("sparkSpeed").vector2Value = speed;
        p.FindPropertyRelative("sparkSize").vector2Value = size;
        p.FindPropertyRelative("sparkLifetime").vector2Value = life;
        p.FindPropertyRelative("forwardBias").floatValue = forwardBias;
        p.FindPropertyRelative("upwardBias").floatValue = upwardBias;
        p.FindPropertyRelative("ringCount").intValue = ring;
        p.FindPropertyRelative("ringSpeed").floatValue = ringSpeed;
        p.FindPropertyRelative("flashSize").floatValue = flash;
        p.FindPropertyRelative("flashLifetime").floatValue = flashLife;
    }

    private static void Cue(SerializedObject so, string name, float volume, float cooldown, Vector2 pitch, params string[] clips)
    {
        var p = so.FindProperty(name);
        p.FindPropertyRelative("volume").floatValue = volume;
        p.FindPropertyRelative("cooldown").floatValue = cooldown;
        p.FindPropertyRelative("pitch").vector2Value = pitch;
        var arr = p.FindPropertyRelative("clips");
        arr.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + clips[i] + ".wav");
            if (clip == null) Debug.LogWarning("TurretPrefabBuilder: missing clip " + clips[i]);
            arr.GetArrayElementAtIndex(i).objectReferenceValue = clip;
        }
    }

    private static T Get<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    private static GameObject Piece(string name, Transform parent, Mesh mesh, Material mat, bool shadows)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }

    private static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var f = FindDeep(c, name);
            if (f != null) return f;
        }
        return null;
    }

    private static Vector3 HighestVertex(Transform t)
    {
        Vector3 best = t.position;
        float top = float.MinValue;
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            foreach (var v in mf.sharedMesh.vertices)
            {
                Vector3 w = mf.transform.TransformPoint(v);
                if (w.y > top) { top = w.y; best = w; }
            }
        }
        return best;
    }

    private static Bounds RendererBounds(GameObject go) => Union(new List<Renderer>(go.GetComponentsInChildren<Renderer>(true)));
    private static Bounds RendererBoundsOf(Transform t) => Union(new List<Renderer>(t.GetComponentsInChildren<Renderer>(true)));

    private static Bounds Union(List<Renderer> rs)
    {
        if (rs.Count == 0) return new Bounds();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
    }

    // ---- flat-shaded mesh helper
    private sealed class MeshData
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<int> T = new List<int>();

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
        }

        public void TriOut(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) < 0f) Tri(a, c, b);
            else Tri(a, b, c);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside)
        {
            TriOut(a, b, c, inside);
            TriOut(a, c, d, inside);
        }
    }

    private static Mesh SaveMesh(string name, MeshData data)
    {
        string path = MeshDir + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool fresh = mesh == null;
        if (fresh) mesh = new Mesh { name = name };
        else mesh.Clear();
        mesh.SetVertices(data.V);
        mesh.SetNormals(data.N);
        mesh.SetTriangles(data.T, 0);
        mesh.RecalculateBounds();
        if (fresh) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }
}
