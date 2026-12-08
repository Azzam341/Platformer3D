using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the bat enemy (Assets/Prefabs/EnemyBat.prefab). No bat model exists in the project, so the model is
/// a stand-in generated here: flat-shaded low-poly meshes (body, head, ears, eyes, fangs, feet, two wing
/// membranes with arm and finger bones, dizzy stars) under Assets/Models/EnemyBat. It is animated by
/// <see cref="BatVisual"/>, so a rigged model can replace the "Model" child later.
///
/// Root: EnemyHealth (36 HP), EnemyBat, AudioSource (settings copied from the walker), BatAudio.
/// Children: Model, Hitbox (contact damage, swoop only), Hurtbox, HealthBarCanvas (copied from the walker).
///
/// Re-runnable: meshes and materials are updated in place (GUIDs kept), and an existing prefab is patched in
/// place (its root components keep their IDs; the four children are rebuilt).
/// <see cref="PlaceDemoTestBats"/> is a separate step that adds a tree with a perched bat and a patrolling bat
/// to the Demo scene under "BatTest".
/// Menu: Tools/Platformer3D/Bat/...
/// </summary>
public static class BatPrefabBuilder
{
    public const string PrefabPath = "Assets/Prefabs/EnemyBat.prefab";
    private const string ModelRoot = "Assets/Models/EnemyBat";
    private const string MeshDir = ModelRoot + "/Meshes";
    private const string MatDir = ModelRoot + "/Materials";
    private const string WalkerPath = "Assets/Prefabs/EnemyWalker.prefab";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string DemoScene = "Assets/Scenes/Demo.unity";

    [MenuItem("Tools/Platformer3D/Bat/Build Bat Prefab")]
    public static void MenuBuild() => Debug.Log(BuildPrefab());

    [MenuItem("Tools/Platformer3D/Bat/Place Test Bats In Demo")]
    public static void MenuPlace() => Debug.Log(PlaceDemoTestBats());

    // ============================================================================ prefab

    public static string BuildPrefab()
    {
        var sb = new StringBuilder("BatPrefabBuilder.BuildPrefab\n");
        EnsureFolder("Assets/Models", "EnemyBat");
        EnsureFolder(ModelRoot, "Meshes");
        EnsureFolder(ModelRoot, "Materials");
        sb.Append(SciFiFacilityAdditions.ConfigureAudioImport()); // the new bat_*.wav clips: Vorbis, mono

        var mats = Materials(sb);
        var meshes = Meshes(sb);

        bool created = false;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            var empty = new GameObject("EnemyBat");
            SceneManager.MoveGameObjectToScene(empty, preview);
            PrefabUtility.SaveAsPrefabAsset(empty, PrefabPath);
            EditorSceneManager.ClosePreviewScene(preview);
            created = true;
        }

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Populate(root, mats, meshes, sb);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            sb.AppendLine($"  {(created ? "created" : "patched")} {PrefabPath}: saved={ok}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    private static void Populate(GameObject root, Dictionary<string, Material> m, Dictionary<string, Mesh> mesh, StringBuilder sb)
    {
        root.layer = 0;
        root.tag = "Untagged";
        foreach (var name in new[] { "Model", "Hitbox", "Hurtbox", "HealthBarCanvas" })
        {
            var old = root.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        // ---- root components
        var health = Get<EnemyHealth>(root);
        var hso = new SerializedObject(health);
        hso.FindProperty("maxHealth").floatValue = 36f;      // 3 blaster bolts (12) or one full punch combo (10+12+20)
        hso.FindProperty("iFrameDuration").floatValue = 0.15f; // short, so held fire (~6/s) and combo hits all land
        hso.ApplyModifiedPropertiesWithoutUndo();
        var bat = Get<EnemyBat>(root);
        var source = Get<AudioSource>(root);
        var walker = PrefabUtility.LoadPrefabContents(WalkerPath);
        GameObject bar;
        try
        {
            var walkerSource = walker.GetComponent<AudioSource>();
            if (walkerSource != null) EditorUtility.CopySerialized(walkerSource, source);
            bar = Object.Instantiate(walker.transform.Find("HealthBarCanvas").gameObject, root.transform);
            bar.name = "HealthBarCanvas";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(walker);
        }
        source.playOnAwake = false;
        source.clip = null;
        var audio = Get<BatAudio>(root);

        // ---- model
        var model = Node("Model", root.transform, Vector3.zero);
        var visual = model.AddComponent<BatVisual>();
        var body = Node("Body", model.transform, Vector3.zero).transform;
        Piece("Torso", body, mesh["Bat_Torso"], m["Fur"]);
        Piece("Head", body, mesh["Bat_Head"], m["Fur"]);
        Piece("Ears", body, mesh["Bat_Ears"], m["Fur"]);
        Piece("EarsInner", body, mesh["Bat_EarsInner"], m["EarInner"], false);
        var eyeL = Piece("EyeL", body, mesh["Bat_Eye"], m["Eye"], false);
        eyeL.transform.localPosition = new Vector3(-0.042f, 0.075f, 0.268f);
        var eyeR = Piece("EyeR", body, mesh["Bat_Eye"], m["Eye"], false);
        eyeR.transform.localPosition = new Vector3(0.042f, 0.075f, 0.268f);
        Piece("Fangs", body, mesh["Bat_Fangs"], m["Fang"], false);
        Piece("Feet", body, mesh["Bat_Feet"], m["Bone"], false);
        var wingL = Node("WingL", body, new Vector3(-0.08f, 0.04f, 0.05f)).transform;
        Piece("Membrane", wingL, mesh["Bat_WingL"], m["Membrane"]);
        Piece("Bones", wingL, mesh["Bat_WingBonesL"], m["Bone"]);
        var wingR = Node("WingR", body, new Vector3(0.08f, 0.04f, 0.05f)).transform;
        Piece("Membrane", wingR, mesh["Bat_WingR"], m["Membrane"]);
        Piece("Bones", wingR, mesh["Bat_WingBonesR"], m["Bone"]);
        var stars = Node("DizzyStars", model.transform, new Vector3(0f, 0.36f, 0.1f)).transform;
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f;
            var star = Piece("Star" + (i + 1), stars, mesh["Bat_Star"], m["Star"], false);
            star.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.2f, 0.03f * (i - 1), Mathf.Sin(a) * 0.2f);
            star.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
        }
        stars.gameObject.SetActive(false);

        var vso = new SerializedObject(visual);
        vso.FindProperty("body").objectReferenceValue = body;
        vso.FindProperty("wingLeft").objectReferenceValue = wingL;
        vso.FindProperty("wingRight").objectReferenceValue = wingR;
        var eyes = vso.FindProperty("eyes");
        eyes.arraySize = 2;
        eyes.GetArrayElementAtIndex(0).objectReferenceValue = eyeL.GetComponent<Renderer>();
        eyes.GetArrayElementAtIndex(1).objectReferenceValue = eyeR.GetComponent<Renderer>();
        vso.FindProperty("dizzyStars").objectReferenceValue = stars;
        vso.ApplyModifiedPropertiesWithoutUndo();

        // ---- hitbox: contact damage, enabled by EnemyBat only during the swoop
        var hitboxGo = Node("Hitbox", root.transform, Vector3.zero);
        var hitCol = hitboxGo.AddComponent<SphereCollider>();
        hitCol.isTrigger = true;
        hitCol.radius = 0.5f;
        hitCol.center = new Vector3(0f, 0f, 0.08f);
        var hitBody = hitboxGo.AddComponent<Rigidbody>();
        hitBody.isKinematic = true;
        hitBody.useGravity = false;
        var damage = hitboxGo.AddComponent<DamageSource>();
        var dso = new SerializedObject(damage);
        dso.FindProperty("mode").enumValueIndex = (int)DamageSource.Mode.Contact;
        dso.FindProperty("damage").floatValue = 10f;           // same as a walker hit
        dso.FindProperty("contactInterval").floatValue = 0.5f;
        dso.FindProperty("knockback").floatValue = 9f;
        dso.FindProperty("targetTag").stringValue = "Player";
        dso.FindProperty("owner").objectReferenceValue = root;  // knockback pushes away from the bat even inside a group
        dso.ApplyModifiedPropertiesWithoutUndo();
        damage.enabled = false;
        hitCol.enabled = false;

        // ---- hurtbox: what punches, bolts and the crosshair find
        var hurtGo = Node("Hurtbox", root.transform, Vector3.zero);
        var hurtCol = hurtGo.AddComponent<SphereCollider>();
        hurtCol.isTrigger = true;
        hurtCol.radius = 0.55f;
        hurtCol.center = new Vector3(0f, 0f, 0.05f);
        hurtGo.AddComponent<Hurtbox>();
        var hurtBody = hurtGo.AddComponent<Rigidbody>();
        hurtBody.isKinematic = true;
        hurtBody.useGravity = false;

        // ---- health bar (the walker's, re-pointed)
        bar.transform.SetAsLastSibling();
        bar.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        var hb = bar.GetComponent<HealthBar>();
        var hbso = new SerializedObject(hb);
        hbso.FindProperty("healthSource").objectReferenceValue = health;
        hbso.ApplyModifiedPropertiesWithoutUndo();
        var bb = bar.GetComponent<Billboard>();
        var bbso = new SerializedObject(bb);
        bbso.FindProperty("worldOffset").vector3Value = new Vector3(0f, 0.7f, 0f);
        bbso.ApplyModifiedPropertiesWithoutUndo();

        // ---- EnemyBat references and knockback feel
        var bso = new SerializedObject(bat);
        bso.FindProperty("visual").objectReferenceValue = visual;
        bso.FindProperty("hitbox").objectReferenceValue = damage;
        bso.FindProperty("hurtbox").objectReferenceValue = hurtCol;
        var kb = bso.FindProperty("knockback");
        kb.FindPropertyRelative("strength").floatValue = 0.7f;
        kb.FindPropertyRelative("upwardSpeed").floatValue = 0f;
        kb.FindPropertyRelative("deceleration").floatValue = 25f;
        kb.FindPropertyRelative("stunDuration").floatValue = 0.25f;
        bso.ApplyModifiedPropertiesWithoutUndo();

        // ---- sounds
        var aso = new SerializedObject(audio);
        aso.FindProperty("source").objectReferenceValue = source;
        Cue(aso, "flap", 0.35f, 0.05f, new Vector2(0.9f, 1.12f), "bat_flap_01", "bat_flap_02", "bat_flap_03");
        Cue(aso, "screech", 0.9f, 0.5f, new Vector2(0.95f, 1.08f), "bat_screech_01", "bat_screech_02");
        Cue(aso, "swoop", 0.75f, 0.5f, new Vector2(0.95f, 1.05f), "bat_swoop");
        Cue(aso, "land", 0.7f, 0.3f, new Vector2(0.9f, 1.05f), "bat_land");
        Cue(aso, "bite", 0.9f, 0.3f, new Vector2(0.95f, 1.08f), "bat_bite");
        Cue(aso, "hurt", 0.85f, 0.1f, new Vector2(0.92f, 1.1f), "bat_hurt_01", "bat_hurt_02");
        Cue(aso, "death", 1f, 1f, new Vector2(0.97f, 1.03f), "bat_death");
        aso.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine("  root: EnemyHealth 36 HP / 0.15 s i-frames, EnemyBat (knockback 0.7, no pop, stun 0.25 s), AudioSource (walker settings), BatAudio (7 cues, 11 clips)");
        sb.AppendLine("  Model: BatVisual + Body (torso, head, ears, eyes, fangs, feet, WingL/WingR pivots at ±0.08,0.04,0.05) + DizzyStars (3, hidden)");
        sb.AppendLine("  Hitbox: sphere trigger r0.5, kinematic Rigidbody, DamageSource 10 dmg / 9 knockback / 0.5 s, owner = root, off until a swoop");
        sb.AppendLine("  Hurtbox: sphere trigger r0.55, Hurtbox, kinematic Rigidbody; HealthBarCanvas from the walker at +0.7 m");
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
            if (clip == null) Debug.LogWarning("BatPrefabBuilder: missing clip " + clips[i]);
            arr.GetArrayElementAtIndex(i).objectReferenceValue = clip;
        }
    }

    private static T Get<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    private static GameObject Node(string name, Transform parent, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go;
    }

    private static GameObject Piece(string name, Transform parent, Mesh mesh, Material mat, bool castShadows = true)
    {
        var go = Node(name, parent, Vector3.zero);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }

    // ============================================================================ materials

    private static Dictionary<string, Material> Materials(StringBuilder sb)
    {
        var d = new Dictionary<string, Material>
        {
            ["Fur"] = Lit("Bat_Fur", new Color(0.27f, 0.19f, 0.31f), 0.15f),
            ["Membrane"] = Lit("Bat_Membrane", new Color(0.48f, 0.30f, 0.44f), 0.25f),
            ["Bone"] = Lit("Bat_Bone", new Color(0.13f, 0.09f, 0.14f), 0.2f),
            ["EarInner"] = Lit("Bat_EarInner", new Color(0.85f, 0.47f, 0.55f), 0.2f),
            ["Fang"] = Lit("Bat_Fang", new Color(0.95f, 0.93f, 0.86f), 0.5f),
        };
        var eye = Lit("Bat_Eye", new Color(0.9f, 0.1f, 0.05f), 0.6f);
        eye.EnableKeyword("_EMISSION");
        eye.SetColor("_EmissionColor", new Color(1.4f, 0.18f, 0.06f));
        eye.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(eye);
        d["Eye"] = eye;

        var starPath = MatDir + "/Bat_Star.mat";
        var star = AssetDatabase.LoadAssetAtPath<Material>(starPath);
        if (star == null) { star = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(star, starPath); }
        star.SetColor("_BaseColor", new Color(2.2f, 1.8f, 0.35f, 1f)); // HDR: catches the bloom
        EditorUtility.SetDirty(star);
        d["Star"] = star;
        AssetDatabase.SaveAssets();
        sb.AppendLine($"  materials in {MatDir}: Fur, Membrane, Bone, EarInner, Fang (URP Lit), Eye (Lit + emission), Star (URP Unlit HDR)");
        return d;
    }

    private static Material Lit(string name, Color color, float smoothness)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ============================================================================ meshes (flat-shaded low poly)

    private sealed class MeshData
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<int> T = new List<int>();

        /// <summary>One triangle with its own vertices and face normal (Unity front face = clockwise).</summary>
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

        /// <summary>Triangle facing away from <paramref name="inside"/> (closed convex pieces).</summary>
        public void TriOut(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) Tri(a, c, b);
            else Tri(a, b, c);
        }

        /// <summary>Visible from both sides (wing membranes, stars).</summary>
        public void TwoSided(Vector3 a, Vector3 b, Vector3 c)
        {
            Tri(a, b, c);
            Tri(a, c, b);
        }

        public void Ellipsoid(Vector3 centre, Vector3 radii, int segments, int rings)
        {
            for (int r = 0; r < rings; r++)
            {
                float t0 = Mathf.PI * r / rings, t1 = Mathf.PI * (r + 1) / rings;
                for (int s = 0; s < segments; s++)
                {
                    float p0 = 2f * Mathf.PI * s / segments, p1 = 2f * Mathf.PI * (s + 1) / segments;
                    Vector3 a = P(centre, radii, t0, p0), b = P(centre, radii, t0, p1);
                    Vector3 c = P(centre, radii, t1, p0), d = P(centre, radii, t1, p1);
                    if (r > 0) TriOut(a, b, c, centre);
                    if (r < rings - 1) TriOut(b, d, c, centre);
                }
            }
        }

        private static Vector3 P(Vector3 c, Vector3 r, float theta, float phi) =>
            c + new Vector3(r.x * Mathf.Sin(theta) * Mathf.Cos(phi), r.y * Mathf.Cos(theta), r.z * Mathf.Sin(theta) * Mathf.Sin(phi));

        /// <summary>Pyramid from a triangular base to an apex.</summary>
        public void Pyramid(Vector3 b0, Vector3 b1, Vector3 b2, Vector3 apex)
        {
            Vector3 inside = (b0 + b1 + b2 + apex) * 0.25f;
            TriOut(b0, b1, b2, inside);
            TriOut(b0, b1, apex, inside);
            TriOut(b1, b2, apex, inside);
            TriOut(b2, b0, apex, inside);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            mesh.SetTriangles(T, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static Dictionary<string, Mesh> Meshes(StringBuilder sb)
    {
        var d = new Dictionary<string, Mesh>();

        var torso = new MeshData();
        torso.Ellipsoid(Vector3.zero, new Vector3(0.12f, 0.11f, 0.18f), 8, 6);
        d["Bat_Torso"] = Save("Bat_Torso", torso);

        var head = new MeshData();
        head.Ellipsoid(new Vector3(0f, 0.05f, 0.19f), new Vector3(0.10f, 0.09f, 0.095f), 8, 5);
        head.Pyramid(new Vector3(-0.035f, 0.06f, 0.27f), new Vector3(0.035f, 0.06f, 0.27f), new Vector3(0f, 0.0f, 0.27f), new Vector3(0f, 0.03f, 0.33f)); // snout
        d["Bat_Head"] = Save("Bat_Head", head);

        var ears = new MeshData();
        var inner = new MeshData();
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 b0 = new Vector3(side * 0.025f, 0.12f, 0.21f), b1 = new Vector3(side * 0.085f, 0.10f, 0.20f);
            Vector3 b2 = new Vector3(side * 0.055f, 0.11f, 0.15f), apex = new Vector3(side * 0.10f, 0.27f, 0.17f);
            ears.Pyramid(b0, b1, b2, apex);
            // Pink inner ear: a slightly smaller triangle just in front of the ear's front face.
            Vector3 f = new Vector3(0f, 0f, 0.006f);
            inner.TwoSided(Vector3.Lerp(b0, apex, 0.12f) + f, Vector3.Lerp(b1, apex, 0.12f) + f, Vector3.Lerp((b0 + b1) * 0.5f, apex, 0.8f) + f);
        }
        d["Bat_Ears"] = Save("Bat_Ears", ears);
        d["Bat_EarsInner"] = Save("Bat_EarsInner", inner);

        var eye = new MeshData();
        eye.Ellipsoid(Vector3.zero, new Vector3(0.024f, 0.024f, 0.018f), 6, 4);
        d["Bat_Eye"] = Save("Bat_Eye", eye);

        var fangs = new MeshData();
        foreach (float side in new[] { -1f, 1f })
            fangs.Pyramid(new Vector3(side * 0.012f, 0.0f, 0.292f), new Vector3(side * 0.026f, 0.0f, 0.292f),
                          new Vector3(side * 0.019f, 0.0f, 0.28f), new Vector3(side * 0.019f, -0.045f, 0.29f));
        d["Bat_Fangs"] = Save("Bat_Fangs", fangs);

        var feet = new MeshData();
        foreach (float side in new[] { -1f, 1f })
            feet.Pyramid(new Vector3(side * 0.02f, -0.03f, -0.16f), new Vector3(side * 0.06f, -0.03f, -0.16f),
                         new Vector3(side * 0.04f, -0.07f, -0.15f), new Vector3(side * 0.045f, -0.03f, -0.25f));
        d["Bat_Feet"] = Save("Bat_Feet", feet);

        d["Bat_WingR"] = Save("Bat_WingR", Wing(1f));
        d["Bat_WingL"] = Save("Bat_WingL", Wing(-1f));
        d["Bat_WingBonesR"] = Save("Bat_WingBonesR", WingBones(1f));
        d["Bat_WingBonesL"] = Save("Bat_WingBonesL", WingBones(-1f));

        var star = new MeshData();
        for (int plane = 0; plane < 2; plane++) // two crossed flat stars: readable from every side
        {
            Quaternion rot = Quaternion.Euler(0f, plane * 90f, 0f);
            for (int i = 0; i < 10; i++)
            {
                float a0 = Mathf.PI * 2f * i / 10f + Mathf.PI * 0.5f, a1 = Mathf.PI * 2f * (i + 1) / 10f + Mathf.PI * 0.5f;
                float r0 = i % 2 == 0 ? 0.06f : 0.025f, r1 = i % 2 == 0 ? 0.025f : 0.06f;
                star.TwoSided(Vector3.zero, rot * new Vector3(Mathf.Cos(a0) * r0, Mathf.Sin(a0) * r0, 0f),
                              rot * new Vector3(Mathf.Cos(a1) * r1, Mathf.Sin(a1) * r1, 0f));
            }
        }
        d["Bat_Star"] = Save("Bat_Star", star);

        AssetDatabase.SaveAssets();
        int tris = 0;
        foreach (var kv in d) tris += kv.Value.triangles.Length / 3;
        sb.AppendLine($"  {d.Count} meshes in {MeshDir} ({tris} triangles in total, flat shaded)");
        return d;
    }

    // Right wing outline in the shoulder pivot's space (+X outwards, +Z forwards), mirrored for the left wing.
    private static readonly Vector3[] WingOutline =
    {
        new Vector3(0.00f, 0.00f, 0.02f),   // shoulder
        new Vector3(0.30f, 0.03f, 0.09f),   // wrist
        new Vector3(0.74f, 0.00f, 0.00f),   // first finger tip
        new Vector3(0.52f, 0.00f, -0.10f),  // scallop
        new Vector3(0.60f, 0.00f, -0.30f),  // second finger tip
        new Vector3(0.40f, 0.00f, -0.22f),  // scallop
        new Vector3(0.34f, 0.00f, -0.42f),  // third finger tip
        new Vector3(0.18f, 0.00f, -0.26f),  // scallop
        new Vector3(0.00f, 0.00f, -0.20f),  // body attachment
    };
    private static readonly Vector3 WingCentre = new Vector3(0.30f, 0.02f, -0.10f);

    private static Vector3 Mirror(Vector3 p, float side) => new Vector3(p.x * side, p.y, p.z);

    private static MeshData Wing(float side)
    {
        var w = new MeshData();
        for (int i = 0; i < WingOutline.Length; i++)
        {
            Vector3 a = WingOutline[i], b = WingOutline[(i + 1) % WingOutline.Length];
            w.TwoSided(Mirror(WingCentre, side), Mirror(a, side), Mirror(b, side));
        }
        return w;
    }

    private static MeshData WingBones(float side)
    {
        var w = new MeshData();
        var o = WingOutline;
        Strip(w, o[0], o[1], 0.03f, side);  // arm
        Strip(w, o[1], o[2], 0.016f, side); // fingers
        Strip(w, o[1], o[4], 0.016f, side);
        Strip(w, o[1], o[6], 0.016f, side);
        return w;
    }

    /// <summary>Thin flat strip from a to b, just above and just below the membrane, visible from both sides.</summary>
    private static void Strip(MeshData w, Vector3 a, Vector3 b, float width, float side)
    {
        Vector3 dir = (b - a).normalized;
        Vector3 across = Vector3.Cross(dir, Vector3.up).normalized * (width * 0.5f);
        foreach (float y in new[] { 0.006f, -0.006f })
        {
            Vector3 up = Vector3.up * y;
            Vector3 p0 = Mirror(a + across + up, side), p1 = Mirror(b + across + up, side);
            Vector3 p2 = Mirror(b - across + up, side), p3 = Mirror(a - across + up, side);
            w.TwoSided(p0, p1, p2);
            w.TwoSided(p0, p2, p3);
        }
    }

    private static Mesh Save(string name, MeshData data)
    {
        string path = MeshDir + "/" + name + ".asset";
        var fresh = data.ToMesh(name);
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(fresh, path);
            return fresh;
        }
        existing.Clear();
        existing.SetVertices(data.V);
        existing.SetNormals(data.N);
        existing.SetTriangles(data.T, 0);
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(fresh);
        return existing;
    }

    private static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    // ============================================================================ Demo test placement

    /// <summary>
    /// Adds "BatTest" to the Demo scene (replacing an earlier one): a low-poly fruit tree with a bat hanging under
    /// its crown, and a second bat flying a loop over the open ground north of the walkers. Saves the scene.
    /// </summary>
    public static string PlaceDemoTestBats()
    {
        var sb = new StringBuilder("BatPrefabBuilder.PlaceDemoTestBats\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.path != DemoScene)
        {
            if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
            active = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
        }
        var batPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (batPrefab == null) return sb.Append("  STOP: build the bat prefab first.").ToString();
        string[] treeGuids = AssetDatabase.FindAssets("PT_Fruit_Tree_01_green t:Prefab");
        GameObject treePrefab = null;
        foreach (var g in treeGuids)
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.EndsWith("/PT_Fruit_Tree_01_green.prefab")) treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        if (treePrefab == null) return sb.Append("  STOP: PT_Fruit_Tree_01_green.prefab (Polytope) not found.").ToString();

        foreach (var go in active.GetRootGameObjects())
            if (go.name == "BatTest") { Object.DestroyImmediate(go); sb.AppendLine("  removed the previous BatTest"); }

        var group = new GameObject("BatTest");
        var player = Object.FindAnyObjectByType<PlayerController>();
        Vector3 playerStart = player != null ? player.transform.position : new Vector3(605.22f, 0f, 455.9f);

        // ---- tree with a perched bat
        Vector3 treePos = Ground(new Vector3(594f, 0f, 468f));
        var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, group.transform);
        tree.name = "BatTree";
        tree.transform.SetPositionAndRotation(treePos, Quaternion.Euler(0f, 30f, 0f));

        Vector3 toPlayer = playerStart - treePos;
        toPlayer.y = 0f;
        toPlayer.Normalize();
        float crown = CrownUnderside(tree, treePos, toPlayer, out Vector3 perchXZ, sb);
        var trunk = tree.AddComponent<CapsuleCollider>();
        trunk.radius = 0.28f;
        trunk.height = Mathf.Max(1f, crown - treePos.y);
        trunk.center = new Vector3(0f, trunk.height * 0.5f, 0f);

        var perched = (GameObject)PrefabUtility.InstantiatePrefab(batPrefab, group.transform);
        perched.name = "Bat_Perched";
        Vector3 perch = new Vector3(perchXZ.x, crown - 0.24f, perchXZ.z); // feet just under the leaves
        perched.transform.SetPositionAndRotation(perch, Quaternion.LookRotation(toPlayer, Vector3.up));
        SetStartMode(perched, EnemyBat.StartMode.Perched);
        ApplyEditorPose(perched, BatVisual.Mode.Perched);

        // ---- patrolling bat
        Vector3 patrolCentre = Ground(new Vector3(600f, 0f, 482f)) + Vector3.up * 4.5f;
        var patrol = (GameObject)PrefabUtility.InstantiatePrefab(batPrefab, group.transform);
        patrol.name = "Bat_Patrolling";
        patrol.transform.SetPositionAndRotation(patrolCentre, Quaternion.Euler(0f, 180f, 0f));
        SetStartMode(patrol, EnemyBat.StartMode.Patrolling);
        ApplyEditorPose(patrol, BatVisual.Mode.Flying);

        sb.AppendLine($"  BatTree (PT_Fruit_Tree_01_green) at {treePos}, yaw 30; trunk CapsuleCollider r0.28 h{trunk.height:F2}");
        sb.AppendLine($"  Bat_Perched at {perch} (crown underside {crown:F2}), facing the player start; {Vector3.Distance(Flat(perch), Flat(playerStart)):F1} m from it");
        sb.AppendLine($"  Bat_Patrolling centred at {patrolCentre}, radius 4 m loop");
        EditorSceneManager.MarkSceneDirty(active);
        sb.AppendLine($"  saved Demo={EditorSceneManager.SaveScene(active)}");
        return sb.ToString();
    }

    /// <summary>
    /// Poses a bat's model in the Editor (BatVisual only animates in Play Mode), so a perched bat already hangs
    /// head-down with folded wings in the Scene view. Play Mode snaps to the live pose on the first frame anyway.
    /// The angles match BatVisual's poses.
    /// </summary>
    public static void ApplyEditorPose(GameObject bat, BatVisual.Mode mode)
    {
        var body = bat.transform.Find("Model/Body");
        var wingL = bat.transform.Find("Model/Body/WingL");
        var wingR = bat.transform.Find("Model/Body/WingR");
        var stars = bat.transform.Find("Model/DizzyStars");
        if (body == null || wingL == null || wingR == null) return;
        float pitch = 0f, roll = 0f, z = 10f, y = 8f, fold = 0f;
        switch (mode)
        {
            case BatVisual.Mode.Perched: pitch = 90f; z = 0f; y = 0f; fold = 1f; break;
            case BatVisual.Mode.Flying: z = 10f + 0.7f * 55f; y = 8f; break;      // upstroke
            case BatVisual.Mode.Screech: pitch = -15f; z = 15f + 0.6f * 44f; y = 0f; break;
            case BatVisual.Mode.Swoop: pitch = 45f; z = -5f; y = 40f; break;
            case BatVisual.Mode.Grounded: roll = 8f; z = -22f; y = 15f; break;
            case BatVisual.Mode.Dead: roll = 180f; z = -10f; y = 20f; fold = 0.35f; break;
        }
        body.localRotation = Quaternion.Euler(pitch, 0f, roll);
        BatVisual.PoseWing(wingR, 1f, y, z, fold);
        BatVisual.PoseWing(wingL, -1f, y, z, fold);
        if (stars != null) stars.gameObject.SetActive(mode == BatVisual.Mode.Grounded);
    }

    private static void SetStartMode(GameObject bat, EnemyBat.StartMode mode)
    {
        var so = new SerializedObject(bat.GetComponent<EnemyBat>());
        so.FindProperty("startMode").enumValueIndex = (int)mode;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Vector3 Ground(Vector3 p)
    {
        var terrain = Terrain.activeTerrain;
        if (terrain != null) p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        return p;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>
    /// Finds the underside of the tree's crown on the side facing the player by raycasting up against temporary
    /// mesh colliders (the pack's trees have none). Returns its world height and the chosen perch spot.
    /// </summary>
    private static float CrownUnderside(GameObject tree, Vector3 treePos, Vector3 towards, out Vector3 spot, StringBuilder sb)
    {
        var temp = new List<MeshCollider>();
        var lod = tree.GetComponentInChildren<LODGroup>();
        var renderers = lod != null && lod.GetLODs().Length > 0 ? lod.GetLODs()[0].renderers : tree.GetComponentsInChildren<Renderer>();
        foreach (var r in renderers)
        {
            if (r == null) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mc = r.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            temp.Add(mc);
        }
        Physics.SyncTransforms();

        float best = float.NaN;
        spot = treePos + towards * 1.3f;
        foreach (float offset in new[] { 1.3f, 1.0f, 1.6f, 0.8f, 1.9f })
        {
            Vector3 p = treePos + towards * offset;
            var hits = Physics.RaycastAll(p + Vector3.up * 0.3f, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore);
            float lowest = float.PositiveInfinity;
            foreach (var h in hits)
                if (temp.Contains(h.collider as MeshCollider)) lowest = Mathf.Min(lowest, h.point.y);
            if (float.IsInfinity(lowest) || lowest - treePos.y < 1.9f) continue; // trunk fork too low: try further out
            best = lowest;
            spot = p;
            sb.AppendLine($"  crown found {offset:F1} m from the trunk, underside {lowest - treePos.y:F2} m above the ground");
            break;
        }
        foreach (var mc in temp) Object.DestroyImmediate(mc);
        Physics.SyncTransforms();
        if (float.IsNaN(best))
        {
            best = treePos.y + 2.6f;
            sb.AppendLine("  crown underside not found by raycast: using 2.6 m");
        }
        return best;
    }
}
