using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the two pickup prefabs (2026-12-14) from primitives (no asset pack has pickups), in the style of the
/// self-made blaster and bat:
///   • Assets/Prefabs/Pickups/HealthPickup.prefab: a white repair canister with a green glowing band and crosses,
///     inside a soft green energy bubble (VFX Additive, Fresnel shape). HealthPickup heals 35% of max health.
///   • Assets/Prefabs/Pickups/AmmoPickup.prefab: a blaster energy cell (dark caps and rails, glowing cyan core),
///     tilted, in a cyan bubble. AmmoPickup gives energy cells (10 placed; drops set their own amount).
/// Both: trigger sphere r 0.8 on the root (pivot = pickup centre, place 0.5 m above the ground), a 3D AudioSource
/// for the collect sound, VFX_Particle for the collect burst. Re-run to rebuild (existing prefabs are patched in
/// place, keeping their GUIDs and scene references).
/// </summary>
public static class PickupPrefabBuilder
{
    public const string Folder = "Assets/Prefabs/Pickups";
    public const string HealthPath = Folder + "/HealthPickup.prefab";
    public const string AmmoPath = Folder + "/AmmoPickup.prefab";
    private const string MatFolder = Folder + "/Materials";
    private const string ParticleMaterialPath = "Assets/VFX/VFX_Particle.mat";

    [MenuItem("Platformer3D/Pickups/Build Pickup Prefabs")]
    public static void BuildMenu() => Debug.Log(Build());

    public static string Build()
    {
        var sb = new StringBuilder("PickupPrefabBuilder.Build\n");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Prefabs", "Pickups");
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder(Folder, "Materials");

        var white = Lit("PickupShell", new Color(0.86f, 0.88f, 0.9f), 0.65f, 0.3f, Color.black);
        var dark = Lit("PickupDarkMetal", new Color(0.16f, 0.18f, 0.2f), 0.55f, 0.7f, Color.black);
        var green = Lit("PickupHealthGlow", new Color(0.2f, 1f, 0.45f), 0.6f, 0f, new Color(0.25f, 2.6f, 0.7f));
        var cyan = Lit("PickupCellGlow", new Color(0.3f, 0.9f, 1f), 0.7f, 0f, new Color(0.3f, 1.9f, 3.2f));
        var greenBubble = Bubble("PickupHealthBubble", new Color(0.3f, 1.6f, 0.6f, 1f));
        var cyanBubble = Bubble("PickupCellBubble", new Color(0.35f, 1.3f, 2.2f, 1f));
        var particles = AssetDatabase.LoadAssetAtPath<Material>(ParticleMaterialPath);
        var healthClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/pickup_health.wav");
        var ammoClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/pickup_ammo.wav");

        BuildPrefab<HealthPickup>(HealthPath, "HealthPickup", visual =>
        {
            Prim(PrimitiveType.Cylinder, "Canister", visual, Vector3.zero, new Vector3(0.34f, 0.2f, 0.34f), white);
            Prim(PrimitiveType.Cylinder, "Band", visual, Vector3.zero, new Vector3(0.36f, 0.07f, 0.36f), green);
            Prim(PrimitiveType.Cylinder, "CapTop", visual, new Vector3(0f, 0.21f, 0f), new Vector3(0.26f, 0.025f, 0.26f), dark);
            Prim(PrimitiveType.Cylinder, "CapBottom", visual, new Vector3(0f, -0.21f, 0f), new Vector3(0.26f, 0.025f, 0.26f), dark);
            foreach (float side in new[] { 1f, -1f })
            {
                Prim(PrimitiveType.Cube, "CrossH", visual, new Vector3(0f, 0f, 0.175f * side), new Vector3(0.2f, 0.065f, 0.03f), green);
                Prim(PrimitiveType.Cube, "CrossV", visual, new Vector3(0f, 0f, 0.175f * side), new Vector3(0.065f, 0.2f, 0.03f), green);
            }
            var bubble = Prim(PrimitiveType.Sphere, "Bubble", visual, Vector3.zero, Vector3.one * 0.78f, greenBubble);
            bubble.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }, new Color(0.35f, 1f, 0.5f), particles, healthClip, sb);

        BuildPrefab<AmmoPickup>(AmmoPath, "AmmoPickup", visual =>
        {
            var cell = new GameObject("Cell").transform;
            cell.SetParent(visual, false);
            cell.localRotation = Quaternion.Euler(0f, 0f, 18f);
            Prim(PrimitiveType.Cylinder, "Core", cell, Vector3.zero, new Vector3(0.15f, 0.17f, 0.15f), cyan);
            Prim(PrimitiveType.Cylinder, "CapTop", cell, new Vector3(0f, 0.19f, 0f), new Vector3(0.22f, 0.04f, 0.22f), dark);
            Prim(PrimitiveType.Cylinder, "CapBottom", cell, new Vector3(0f, -0.19f, 0f), new Vector3(0.22f, 0.04f, 0.22f), dark);
            Prim(PrimitiveType.Cylinder, "Contact", cell, new Vector3(0f, 0.245f, 0f), new Vector3(0.08f, 0.025f, 0.08f), white);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Prim(PrimitiveType.Cube, "Rail", cell, new Vector3(Mathf.Cos(a) * 0.095f, 0f, Mathf.Sin(a) * 0.095f), new Vector3(0.03f, 0.36f, 0.03f), dark);
            }
            var bubble = Prim(PrimitiveType.Sphere, "Bubble", visual, Vector3.zero, Vector3.one * 0.7f, cyanBubble);
            bubble.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }, new Color(0.45f, 0.9f, 1f), particles, ammoClip, sb);

        AssetDatabase.SaveAssets();
        return sb.ToString();
    }

    private static void BuildPrefab<T>(string path, string name, System.Action<Transform> buildVisual, Color burst, Material particles, AudioClip clip, StringBuilder sb) where T : Pickup
    {
        bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = existing ? PrefabUtility.LoadPrefabContents(path) : new GameObject(name);
        // Fresh visual each build (children only; the root keeps its components and GUID).
        var old = root.transform.Find("Visual");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var visual = new GameObject("Visual").transform;
        visual.SetParent(root.transform, false);
        buildVisual(visual);

        // (TryGetComponent, not ??: the Editor's GetComponent returns a fake-null object for missing components.)
        if (!root.TryGetComponent(out SphereCollider sphere)) sphere = root.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 0.8f;
        sphere.center = Vector3.zero;
        if (!root.TryGetComponent(out AudioSource audio)) audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0.6f;
        audio.rolloffMode = AudioRolloffMode.Linear;
        audio.minDistance = 2f;
        audio.maxDistance = 30f;
        audio.dopplerLevel = 0f;
        if (!root.TryGetComponent(out T pickup)) pickup = root.AddComponent<T>();
        var so = new SerializedObject(pickup);
        so.FindProperty("visual").objectReferenceValue = visual;
        so.FindProperty("particleMaterial").objectReferenceValue = particles;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        so.FindProperty("collectSound").objectReferenceValue = clip;
        so.FindProperty("collectBurst.color").colorValue = burst;
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (existing) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root);
        sb.AppendLine($"  {path}: {(existing ? "rebuilt in place" : "created")}: root SphereCollider trigger r 0.8, AudioSource (3D 0.6, 2-30 m, {clip?.name}), {typeof(T).Name}; Visual from primitives (no colliders), bubble in VFX Additive Fresnel; collect burst colour {burst}");
    }

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    private static Material Lit(string name, Color color, float smoothness, float metallic, Color emission)
    {
        string path = $"{MatFolder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else m.DisableKeyword("_EMISSION");
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Bubble(string name, Color color)
    {
        string path = $"{MatFolder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Platformer/VFX Additive")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_Color", color);
        m.SetFloat("_Shape", 2f);          // Fresnel: rim-lit volume
        m.SetFloat("_FresnelPower", 2.2f);
        m.SetFloat("_FillAlpha", 0.06f);
        m.SetFloat("_Opacity", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
