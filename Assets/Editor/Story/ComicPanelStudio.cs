using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>One staged illustration: where it is shot, how it is framed and what is placed in it.</summary>
public class ComicStudioShot
{
    public string id;
    public int width = 2048, height = 1152;
    [Tooltip("Scene loaded into a hidden preview scene as the set (lab or forest), or null for an empty studio.")]
    public string environment;
    public string palette = "lab";
    public Vector3 camPos, camTarget;
    public float fov = 40f, roll;
    public float far = 220f;
    public Color clear = new Color(0.02f, 0.03f, 0.05f);
    [Tooltip("Multiplies the intensity of the set's own lights (0 = only the shot's lights).")]
    public float sceneLights = 1f;
    public bool grass = true;
    [Tooltip("Clear the depth pass to 'beyond the far plane', so the stylizer finds the open sky and paints it (off: the old behaviour, kept for Chapter 01's art).")]
    public bool skyFromDepth;
    public Action<ComicStudio> stage;
}

/// <summary>
/// Editor-only "photo studio" for comic panels: loads a level into a hidden preview scene (the user's open scene is
/// never touched), places posed copies of the game's robot (protagonist, or the companion with the pack's yellow
/// texture), X Bot guards, lab-kit props, primitives and lights, and renders four passes per shot to
/// Library/StoryRenders: colour, view normals, depth and an object mask, plus a JSON with projected anchor points
/// (eyes, muzzle, impact...). Docs/tools/comic_stylize.py turns them into the finished comic illustrations.
/// </summary>
public class ComicStudio
{
    public const string OutDir = "Library/StoryRenders";
    private const string PassShaderName = "Hidden/Platformer3D/ComicPass";

    public Scene scene;
    public Camera cam;
    public ComicStudioShot shot;
    public GameObject root;
    public readonly List<Renderer> character = new List<Renderer>();
    public readonly List<Renderer> weapon = new List<Renderer>();
    public readonly List<Renderer> guards = new List<Renderer>();
    public readonly List<Renderer> excluded = new List<Renderer>();   // drawn in colour only (glass)
    public readonly Dictionary<string, Vector3> anchors = new Dictionary<string, Vector3>();
    private GameObject robotTemplate;
    private static readonly Dictionary<string, Material> litCache = new Dictionary<string, Material>();

    public ComicStudio(Scene scene, ComicStudioShot shot, GameObject robotTemplate)
    {
        this.scene = scene;
        this.shot = shot;
        this.robotTemplate = robotTemplate;
        root = new GameObject("StudioShot");
        SceneManager.MoveGameObjectToScene(root, scene);
    }

    // ---------------------------------------------------------------- set dressing

    /// <summary>Hides set objects whose name contains any of the given words (gameplay objects, things in the way).</summary>
    public void HideByName(params string[] words)
    {
        foreach (var go in scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                foreach (var w in words)
                    if (t.name.Contains(w)) { t.gameObject.SetActive(false); break; }
    }

    /// <summary>Hides set renderers inside a world box (walls between the camera and the subject).</summary>
    public void HideInBox(Vector3 centre, Vector3 size)
    {
        var b = new Bounds(centre, size);
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go == root) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (b.Contains(r.bounds.center)) r.enabled = false;
        }
    }

    public struct RobotPose
    {
        public string clip;
        public float time;
        public bool companion;
        public bool gun;
        public bool eyes;
        public Dictionary<string, Vector3> bones;   // extra local rotation (degrees) per bone, after the clip
        public Dictionary<string, Vector3> offsets; // extra local position per bone (detached parts)
        public string[] hideParts;                  // SkinnedMeshRenderer names to hide
        public float scale;
    }

    public static RobotPose Pose(string clip, float time = 0f, bool gun = false, bool eyes = true) =>
        new RobotPose { clip = clip, time = time, gun = gun, eyes = eyes, bones = new Dictionary<string, Vector3>(), offsets = new Dictionary<string, Vector3>(), scale = 1f };

    /// <summary>A posed copy of the game's robot.</summary>
    public GameObject Robot(Vector3 pos, float yaw, RobotPose pose, Vector3 tilt = default)
    {
        var go = Object.Instantiate(robotTemplate, root.transform);
        go.name = pose.companion ? "Companion" : "Protagonist";
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(tilt.x, yaw, tilt.z));
        go.transform.localScale = Vector3.one * (pose.scale <= 0f ? 1f : pose.scale);
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
        foreach (var tr in go.GetComponentsInChildren<TrailRenderer>(true)) tr.enabled = false;
        foreach (var p in go.GetComponentsInChildren<ParticleSystemRenderer>(true)) p.enabled = false;
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (var lr in go.GetComponentsInChildren<LineRenderer>(true)) lr.enabled = false;
        var anim = go.GetComponentInChildren<Animator>();
        if (anim != null) anim.enabled = false;
        if (!string.IsNullOrEmpty(pose.clip))
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(pose.clip);
            if (clip == null) Debug.LogWarning("Studio: clip not found " + pose.clip);
            else clip.SampleAnimation(anim != null ? anim.gameObject : go, pose.time);
        }
        var bones = new Dictionary<string, Transform>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("mixamorig:")) bones[t.name.Substring(10)] = t;
        if (pose.bones != null)
            foreach (var kv in pose.bones) if (bones.TryGetValue(kv.Key, out var b)) b.localRotation *= Quaternion.Euler(kv.Value);
        if (pose.offsets != null)
            foreach (var kv in pose.offsets) if (bones.TryGetValue(kv.Key, out var b)) b.position += kv.Value;

        Transform blaster = null;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("Blaster")) { blaster = t; break; }
        if (blaster != null) blaster.gameObject.SetActive(pose.gun);
        var yellow = pose.companion ? AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Jammo-Character/Textures/Alternates/t_jammo_yellow.psd") : null;
        foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (pose.hideParts != null && Array.IndexOf(pose.hideParts, r.name) >= 0) { r.enabled = false; continue; }
            if (r.name == "head_eyes_low" && !pose.eyes) { r.enabled = false; continue; }
            if (yellow != null)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.Contains("metal")) { var m = new Material(mats[i]); m.SetTexture("_BaseMap", yellow); mats[i] = m; }
                r.sharedMaterials = mats;
            }
            r.updateWhenOffscreen = true;
            character.Add(r);
        }
        if (blaster != null && pose.gun) foreach (var r in blaster.GetComponentsInChildren<Renderer>(true)) { character.Remove(r); weapon.Add(r); }
        return go;
    }

    /// <summary>World position of a robot bone (for anchors such as the eyes or the muzzle).</summary>
    public static Vector3 Bone(GameObject robot, string bone, Vector3 localOffset = default)
    {
        foreach (var t in robot.GetComponentsInChildren<Transform>(true))
            if (t.name == "mixamorig:" + bone || t.name == bone) return t.TransformPoint(localOffset);
        return robot.transform.position;
    }

    /// <summary>World position of the blaster's muzzle (front end of the gun model along its long axis).</summary>
    public static Vector3 Muzzle(GameObject robot)
    {
        foreach (var t in robot.GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Blaster"))
            {
                Bounds b = new Bounds(t.position, Vector3.zero); bool first = true;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true)) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
                Vector3 fwd = robot.transform.forward;
                return b.center + fwd * Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z)));
            }
        return robot.transform.position;
    }

    /// <summary>An X Bot figure as an armed lab guard (rendered as a silhouette).</summary>
    public GameObject Guard(Vector3 pos, float yaw, float time = 0.3f, string clipFbx = "Assets/Animations/Player/pistol idle.fbx")
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Animations/Player/X Bot.fbx");
        var go = Object.Instantiate(model, root.transform);
        go.name = "Guard";
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        AnimationClip clip = null;
        foreach (var a in AssetDatabase.LoadAllAssetsAtPath(clipFbx))
            if (a is AnimationClip c && !c.name.StartsWith("__preview")) { clip = c; break; }
        if (clip != null) clip.SampleAnimation(go, time);
        Transform hand = null;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith("RightHand")) { hand = t; break; }
        if (hand != null)
        {
            // A rifle: long box with a stock and a scope, held forward from the hand.
            var rifle = new GameObject("Rifle").transform;
            rifle.SetParent(root.transform, false);
            rifle.position = hand.position;
            rifle.rotation = Quaternion.LookRotation(go.transform.forward, Vector3.up);
            Box(rifle, new Vector3(0f, 0.02f, 0.35f), new Vector3(0.07f, 0.1f, 0.85f), Color.black);
            Box(rifle, new Vector3(0f, -0.08f, 0.05f), new Vector3(0.05f, 0.16f, 0.06f), Color.black);
            Box(rifle, new Vector3(0f, 0.09f, 0.3f), new Vector3(0.04f, 0.05f, 0.22f), Color.black);
            foreach (var r in rifle.GetComponentsInChildren<Renderer>()) guards.Add(r);
        }
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            guards.Add(r);
        }
        return go;
    }

    /// <summary>Instantiates a prefab or model by asset name (searched in the project) or path.</summary>
    public GameObject Prop(string nameOrPath, Vector3 pos, Vector3 euler, Vector3 scale = default)
    {
        string path = nameOrPath.StartsWith("Assets/") ? nameOrPath : null;
        if (path == null)
            foreach (var g in AssetDatabase.FindAssets(nameOrPath + " t:Prefab"))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p) == nameOrPath) { path = p; break; }
            }
        var asset = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (asset == null) { Debug.LogWarning("Studio: prop not found " + nameOrPath); return null; }
        var go = Object.Instantiate(asset, root.transform);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
        if (scale != default) go.transform.localScale = scale;
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        return go;
    }

    public GameObject Box(Transform parent, Vector3 localPos, Vector3 size, Color color, float metallic = 0.3f, float smooth = 0.4f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent != null ? parent : root.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = Lit(color, metallic, smooth);
        return go;
    }

    public GameObject Cylinder(Transform parent, Vector3 localPos, Vector3 size, Color color, float metallic = 0.5f, float smooth = 0.5f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent != null ? parent : root.transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = Lit(color, metallic, smooth);
        return go;
    }

    public static Material Lit(Color color, float metallic, float smooth, bool transparent = false)
    {
        string key = $"{color}{metallic}{smooth}{transparent}";
        if (litCache.TryGetValue(key, out var cached) && cached != null) return cached;
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
        }
        litCache[key] = m;
        return m;
    }

    public static Material Emissive(Color color, float intensity)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", color * intensity);
        return m;
    }

    /// <summary>A containment chamber: metal base and cap, frame struts, a glass tube (glass is drawn in colour only).</summary>
    public Transform Chamber(Vector3 pos, float yaw, float radius = 0.75f, float height = 2.5f, bool broken = false, Color? rim = null)
    {
        var t = new GameObject("Chamber").transform;
        t.SetParent(root.transform, false);
        t.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var metal = new Color(0.32f, 0.35f, 0.4f);
        Cylinder(t, new Vector3(0f, 0.12f, 0f), new Vector3(radius * 2.3f, 0.12f, radius * 2.3f), metal, 0.7f, 0.55f);
        Cylinder(t, new Vector3(0f, height + 0.15f, 0f), new Vector3(radius * 2.3f, 0.15f, radius * 2.3f), metal, 0.7f, 0.55f);
        var ring = Cylinder(t, new Vector3(0f, 0.26f, 0f), new Vector3(radius * 2.05f, 0.02f, radius * 2.05f), rim ?? new Color(0.35f, 0.8f, 1f), 0f, 0.9f);
        ring.GetComponent<Renderer>().sharedMaterial = Emissive(rim ?? new Color(0.35f, 0.8f, 1f), 3f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f + 45f;
            var p = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, radius * 1.02f);
            var strut = Box(t, p + Vector3.up * (height * 0.5f + 0.2f), new Vector3(0.07f, height, 0.07f), metal, 0.7f, 0.5f);
            strut.transform.localRotation = Quaternion.Euler(0f, a, 0f);
            if (broken && i == 1) { strut.transform.localRotation = Quaternion.Euler(28f, a, 12f); strut.transform.localPosition += new Vector3(0.2f, -0.3f, 0.3f); }
        }
        if (!broken)
        {
            var glass = Cylinder(t, new Vector3(0f, height * 0.5f + 0.2f, 0f), new Vector3(radius * 2f, height * 0.5f, radius * 2f), new Color(0.6f, 0.8f, 0.95f, 0.18f), 0f, 0.95f);
            glass.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.6f, 0.8f, 0.95f, 0.16f), 0f, 0.95f, true);
            excluded.Add(glass.GetComponent<Renderer>());
        }
        else
        {
            // Jagged glass shards still standing around the base.
            for (int i = 0; i < 9; i++)
            {
                float a = i * 40f + UnityEngine.Random.Range(-10f, 10f);
                var p = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, radius);
                var shard = Box(t, p + Vector3.up * 0.5f, new Vector3(0.18f, UnityEngine.Random.Range(0.3f, 1.1f), 0.02f), new Color(0.7f, 0.85f, 1f), 0f, 0.95f);
                shard.transform.localRotation = Quaternion.Euler(UnityEngine.Random.Range(-25f, 25f), a, UnityEngine.Random.Range(-20f, 20f));
            }
        }
        return t;
    }

    public Light AddLight(LightType type, Vector3 pos, Vector3 lookAt, Color color, float intensity, float range = 10f, float angle = 50f, bool shadows = true)
    {
        var go = new GameObject("Light " + type);
        go.transform.SetParent(root.transform, false);
        go.transform.position = pos;
        if (lookAt != pos) go.transform.rotation = Quaternion.LookRotation(lookAt - pos);
        var l = go.AddComponent<Light>();
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.spotAngle = angle;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        return l;
    }

    public void Anchor(string name, Vector3 world) => anchors[name] = world;

    /// <summary>Ground height of the set at (x, z): terrain if there is one, else a ray down through the set's own physics.</summary>
    public float GroundY(float x, float z, float fallback = 0f)
    {
        foreach (var go in scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<Terrain>(true))
            {
                var p = t.transform.position;
                var size = t.terrainData.size;
                if (x >= p.x && x <= p.x + size.x && z >= p.z && z <= p.z + size.z)
                    return p.y + t.terrainData.GetInterpolatedHeight((x - p.x) / size.x, (z - p.z) / size.z);
            }
        if (scene.GetPhysicsScene().Raycast(new Vector3(x, 200f, z), Vector3.down, out RaycastHit hit, 400f)) return hit.point.y;
        return fallback;
    }

    /// <summary>Anchors 'eyeL'/'eyeR' (and 'eyes') at the robot's eye lights, from the skinned eye mesh.</summary>
    public void EyeAnchors(GameObject robot, string prefix = "")
    {
        foreach (var r in robot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.name != "head_eyes_low") continue;
            var mesh = new Mesh();
            r.BakeMesh(mesh); // unscaled local space: place with position + rotation only
            var toWorld = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
            var verts = mesh.vertices;
            Transform head = null;
            foreach (var t in robot.GetComponentsInChildren<Transform>(true)) if (t.name == "mixamorig:Head") head = t;
            Vector3 l = Vector3.zero, rr = Vector3.zero; int nl = 0, nr = 0;
            foreach (var v in verts)
            {
                Vector3 w = toWorld.MultiplyPoint3x4(v);
                float side = head != null ? Vector3.Dot(w - head.position, robot.transform.right) : 0f;
                if (side < 0f) { l += w; nl++; } else { rr += w; nr++; }
            }
            Object.DestroyImmediate(mesh);
            if (nl > 0) anchors[prefix + "eyeL"] = l / nl;
            if (nr > 0) anchors[prefix + "eyeR"] = rr / nr;
            if (nl + nr > 0) anchors[prefix + "eyes"] = (l + rr) / (nl + nr);
            return;
        }
    }

    /// <summary>A free-standing copy of the blaster (lying on the ground).</summary>
    public GameObject Blaster(Vector3 pos, Vector3 euler, float scale = 1f)
    {
        var go = Prop("Assets/Weapons/Prefabs/Blaster.prefab", pos, euler, Vector3.one * scale);
        if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) weapon.Add(r);
        return go;
    }

    // ---------------------------------------------------------------- Chapter 02 cast: the giant, the motorcycle, the chase road

    /// <summary>
    /// A posed, static copy of the awakened giant (Colossus prefab, Quaternius mech): <paramref name="clip"/> sampled at
    /// <paramref name="time"/>, extra bone rotations (degrees by bone name: x = pitch forward round the giant's right
    /// axis, y = turn round its up axis, z = roll round its forward axis, whatever the rig's bone axes), red eyes on or dark, and an optional
    /// weathered finish (dull, dusty) for the years it stood dormant. Anchors 'eyeL'/'eyeR'/'eyes'/'head' (with prefix).
    /// </summary>
    public GameObject Colossus(Vector3 pos, float yaw, string clip, float time, bool eyesOn, bool weathered = false,
                               Dictionary<string, Vector3> bones = null, string anchorPrefix = "")
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ForestChaseBuilder.ColossusPath);
        var go = Object.Instantiate(prefab, root.transform);
        go.name = "Colossus";
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
        foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        var anim = go.GetComponentInChildren<Animator>();
        if (anim != null) anim.enabled = false;
        var clips = ForestChaseBuilder.MechClips();
        if (!string.IsNullOrEmpty(clip) && clips.TryGetValue(clip, out var c)) c.SampleAnimation(anim != null ? anim.gameObject : go, time);
        else if (!string.IsNullOrEmpty(clip)) Debug.LogWarning("Studio: mech clip not found " + clip);
        if (bones != null)
        {
            Vector3 right = go.transform.right, up = go.transform.up, fwd = go.transform.forward;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) // parents before children
                if (bones.TryGetValue(t.name, out var e))
                    t.rotation = Quaternion.AngleAxis(e.y, up) * Quaternion.AngleAxis(e.x, right) * Quaternion.AngleAxis(e.z, fwd) * t.rotation;
        }
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "EyeL" || t.name == "EyeR") t.gameObject.SetActive(eyesOn);
            if (t.name == "EyeLight") t.gameObject.SetActive(false); // the shot adds its own red light where it wants one
        }
        Material dusty = null;
        if (weathered)
        {
            dusty = new Material(ForestChaseBuilder.MechMaterial());
            dusty.SetColor("_BaseColor", new Color(0.5f, 0.47f, 0.42f));
            dusty.SetFloat("_Smoothness", 0.08f);
            dusty.SetFloat("_Metallic", 0.15f);
        }
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
                if (dusty != null) smr.sharedMaterial = dusty;
                character.Add(r);
            }
            else if (eyesOn && (r.name == "EyeL" || r.name == "EyeR")) character.Add(r);
        }
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "EyeL") anchors[anchorPrefix + "eyeL"] = t.position;
            if (t.name == "EyeR") anchors[anchorPrefix + "eyeR"] = t.position;
            if (t.name == "Eyes") anchors[anchorPrefix + "eyes"] = t.position;
            if (t.name == "Head") anchors[anchorPrefix + "head"] = t.position;
        }
        return go;
    }

    /// <summary>A free-standing motorcycle (the CC0 model, turned to face +Z of its holder): broken (dull, dead lamp) or working.</summary>
    public GameObject Motorcycle(Vector3 pos, Vector3 euler, bool broken, bool lampOn = false)
    {
        var holder = new GameObject(broken ? "BrokenMotorcycle" : "Motorcycle");
        holder.transform.SetParent(root.transform, false);
        holder.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Motorcycle/Motorcycle.fbx");
        var model = Object.Instantiate(fbx, holder.transform);
        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        model.transform.localScale = Vector3.one * ForestChaseBuilder.BikeScale;
        ForestChaseBuilder.PaintBike(model, broken);
        if (broken && lampOn)
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name.Contains("Lamp")) mats[i] = ForestChaseBuilder.BikeMaterials(false)[2];
                r.sharedMaterials = mats;
            }
        foreach (var r in model.GetComponentsInChildren<Renderer>(true)) weapon.Add(r);
        anchors["lamp"] = holder.transform.TransformPoint(new Vector3(0f, 0.86f, 0.98f));
        anchors["tank"] = holder.transform.TransformPoint(new Vector3(0f, 0.95f, 0.15f));
        anchors["engine"] = holder.transform.TransformPoint(new Vector3(0f, 0.55f, -0.05f));
        anchors["seat"] = holder.transform.TransformPoint(new Vector3(0f, 0.9f, -0.38f));
        anchors["exhaust"] = holder.transform.TransformPoint(new Vector3(0.22f, 0.4f, -1.2f));
        return holder;
    }

    /// <summary>Builds the chase road in a ForestChase set (the same segments, trees and bushes the level shows at its start).</summary>
    public ChaseTrack BuildChaseTrack()
    {
        foreach (var go in scene.GetRootGameObjects())
        {
            var track = go.GetComponentInChildren<ChaseTrack>(true);
            if (track == null) continue;
            track.Build(null);
            foreach (var r in track.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
            return track;
        }
        Debug.LogWarning("Studio: no ChaseTrack in the set");
        return null;
    }

    /// <summary>The set's own bike rig with the rider seated by its IK (as in the first frame of the chase).</summary>
    public GameObject SetBike(bool lampOn = true)
    {
        foreach (var go in scene.GetRootGameObjects())
        {
            var bike = go.GetComponent<BikeController>();
            if (bike == null) continue;
            go.SetActive(true);
            var rig = go.GetComponentInChildren<RiderRig>(true);
            if (rig != null) rig.ApplyPose();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.gameObject.activeInHierarchy) continue;
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = true; character.Add(r); }
                else weapon.Add(r);
            }
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = lampOn;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Headlight") anchors["lamp"] = t.position;
                if (t.name == "mixamorig:Head") anchors["riderHead"] = t.position;
            }
            return go;
        }
        Debug.LogWarning("Studio: no Bike in the set");
        return null;
    }

    /// <summary>A copy of a material with its base map tiled (for big set pieces made from primitives).</summary>
    public static Material Tiled(Material src, Vector2 tiling, Color? tint = null)
    {
        if (src == null) return Lit(new Color(0.3f, 0.3f, 0.3f), 0f, 0.2f);
        var m = new Material(src);
        if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", tiling);
        if (m.HasProperty("_BumpMap")) m.SetTextureScale("_BumpMap", tiling);
        if (tint.HasValue && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint.Value);
        return m;
    }

    /// <summary>World centre of a robot's renderer bounds by part name (e.g. torso_mid_low).</summary>
    public static Vector3 PartCentre(GameObject robot, string part)
    {
        foreach (var r in robot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == part)
            {
                var mesh = new Mesh();
                r.BakeMesh(mesh);
                var b = mesh.bounds;
                Object.DestroyImmediate(mesh);
                return Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one).MultiplyPoint3x4(b.center);
            }
        return robot.transform.position;
    }

    // ---------------------------------------------------------------- rendering

    public string RenderPasses()
    {
        Directory.CreateDirectory(OutDir);
        string prefix = Path.Combine(OutDir, shot.id).Replace('\\', '/');
        var sb = new StringBuilder();

        // Gameplay leftovers and particles never belong in an illustration.
        foreach (var go in scene.GetRootGameObjects())
        {
            foreach (var p in go.GetComponentsInChildren<ParticleSystemRenderer>(true)) p.enabled = false;
            foreach (var c in go.GetComponentsInChildren<Canvas>(true)) c.enabled = false;
            foreach (var l in go.GetComponentsInChildren<Light>(true))
                if (!l.transform.IsChildOf(root.transform)) l.intensity *= shot.sceneLights;
        }
        var terrains = new List<Terrain>();
        foreach (var go in scene.GetRootGameObjects()) terrains.AddRange(go.GetComponentsInChildren<Terrain>(true));
        foreach (var t in terrains) { t.detailObjectDistance = shot.grass ? 60f : 0f; t.treeDistance = 0f; }

        var camGo = new GameObject("StudioCamera");
        SceneManager.MoveGameObjectToScene(camGo, scene);
        cam = camGo.AddComponent<Camera>();
        cam.scene = scene;
        cam.transform.position = shot.camPos;
        cam.transform.rotation = Quaternion.LookRotation(shot.camTarget - shot.camPos, Vector3.up) * Quaternion.Euler(0f, 0f, shot.roll);
        cam.fieldOfView = shot.fov;
        cam.aspect = (float)shot.width / shot.height; // fixed, so the anchor projection matches the images
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = shot.far;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = shot.clear;

        // Colour.
        Save(cam, prefix + "_color.png", false);

        // Replacement passes.
        var shader = Shader.Find(PassShaderName);
        var all = new List<Renderer>();
        foreach (var go in scene.GetRootGameObjects())
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if ((r is MeshRenderer || r is SkinnedMeshRenderer) && r.enabled && r.gameObject.activeInHierarchy) all.Add(r);
        var cache = new Dictionary<Material, Material>();
        var created = new List<Material>();
        foreach (var r in all)
        {
            if (excluded.Contains(r)) { r.enabled = false; continue; }
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = PassMaterial(mats[i], shader, cache, created);
            r.sharedMaterials = mats;
        }
        var terrainPass = new Material(shader);
        created.Add(terrainPass);
        foreach (var t in terrains) { t.materialTemplate = terrainPass; t.drawInstanced = false; t.detailObjectDistance = 0f; }

        SetMode(created, 0f);
        Save(cam, prefix + "_normal.png", true);
        SetMode(created, 1f);
        if (shot.skyFromDepth) cam.backgroundColor = Color.white; // decodes past the far plane: open sky
        Save(cam, prefix + "_depth.png", true);
        cam.backgroundColor = shot.clear;

        SetMode(created, 2f);
        var block = new MaterialPropertyBlock();
        foreach (var r in all)
        {
            if (!r.enabled) continue;
            Color c = character.Contains(r) ? Color.red : weapon.Contains(r) ? Color.green : guards.Contains(r) ? Color.blue : Color.black;
            block.Clear();
            block.SetColor("_MaskColor", c);
            r.SetPropertyBlock(block);
        }
        cam.backgroundColor = Color.black;
        Save(cam, prefix + "_mask.png", true);

        // Anchors in image pixels (x right, y down) for the stylizer and the storyboard glows.
        var meta = new StringBuilder();
        meta.Append("{\"id\":\"").Append(shot.id).Append("\",\"palette\":\"").Append(shot.palette).Append("\",\"far\":").Append(shot.far.ToString(System.Globalization.CultureInfo.InvariantCulture));
        meta.Append(",\"width\":").Append(shot.width).Append(",\"height\":").Append(shot.height).Append(",\"anchors\":{");
        bool firstA = true;
        foreach (var kv in anchors)
        {
            Vector3 v = cam.WorldToViewportPoint(kv.Value);
            if (!firstA) meta.Append(',');
            firstA = false;
            meta.Append('"').Append(kv.Key).Append("\":[")
                .Append((v.x).ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append((1f - v.y).ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                .Append(v.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append(']');
        }
        meta.Append("}}");
        File.WriteAllText(prefix + "_meta.json", meta.ToString());
        foreach (var m in created) Object.DestroyImmediate(m);
        sb.Append($"{shot.id}: rendered {shot.width}x{shot.height}, {all.Count} renderers, {character.Count} robot parts, {guards.Count} guard parts, anchors {anchors.Count}");
        return sb.ToString();
    }

    private Material PassMaterial(Material src, Shader shader, Dictionary<Material, Material> cache, List<Material> created)
    {
        if (src != null && cache.TryGetValue(src, out var m)) return m;
        m = new Material(shader);
        m.SetFloat("_Far", shot.far);
        if (src != null)
        {
            Texture tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
            bool clip = src.IsKeywordEnabled("_ALPHATEST_ON") || (src.HasProperty("_AlphaClip") && src.GetFloat("_AlphaClip") > 0.5f) ||
                        (src.renderQueue >= 2400 && src.renderQueue < 2600);
            if (clip && tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                if (src.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap"));
                m.SetFloat("_Clip", 1f);
                m.SetFloat("_Cutoff", src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.5f);
            }
            cache[src] = m;
        }
        created.Add(m);
        return m;
    }

    private static void SetMode(List<Material> mats, float mode)
    {
        foreach (var m in mats) m.SetFloat("_Mode", mode);
    }

    private void Save(Camera c, string path, bool linear)
    {
        var rt = new RenderTexture(shot.width, shot.height, 24, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        rt.antiAliasing = linear ? 1 : 8;
        c.targetTexture = rt;
        c.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(shot.width, shot.height, TextureFormat.RGB24, false, linear);
        tex.ReadPixels(new Rect(0, 0, shot.width, shot.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        c.targetTexture = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }
}

/// <summary>Runs shots: one preview scene per shot, then closes it. The user's open scenes are never changed.</summary>
public static class ComicPanelStudio
{
    public static string Render(IEnumerable<ComicStudioShot> shots, Func<ComicStudioShot, bool> filter = null)
    {
        var sb = new StringBuilder();
        Scene templateScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/ForestEscape.unity");
        try
        {
            GameObject template = null;
            foreach (var go in templateScene.GetRootGameObjects()) if (go.GetComponent<PlayerController>() != null) template = go;
            if (template == null) return "Studio: no Player in ForestEscape to copy the robot from.";
            foreach (var shot in shots)
            {
                if (filter != null && !filter(shot)) continue;
                Scene set = string.IsNullOrEmpty(shot.environment) ? EditorSceneManager.NewPreviewScene() : EditorSceneManager.OpenPreviewScene(shot.environment);
                try
                {
                    var studio = new ComicStudio(set, shot, template);
                    UnityEngine.Random.InitState(shot.id.GetHashCode());
                    shot.stage?.Invoke(studio);
                    sb.AppendLine(studio.RenderPasses());
                }
                catch (Exception e) { sb.AppendLine($"{shot.id}: FAILED {e.Message}"); Debug.LogException(e); }
                finally { EditorSceneManager.ClosePreviewScene(set); }
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(templateScene); }
        return sb.ToString();
    }
}
